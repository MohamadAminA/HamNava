using System.Data;
using System.Globalization;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Infrastructure.Persistence;

namespace HamNavaMusic.Infrastructure.Services;

public partial class SchedulingService
{
    public const int StudentBookingSlotMinutes = 20;
    private const int MaxBookingMonthsAhead = 6;

    private const string ConcurrentConflictMessage =
        "متأسفانه این زمان توسط هنرجوی دیگری انتخاب شده است. لطفاً زمان دیگری را انتخاب کنید.";

    private static int GetEffectiveBookingDurationMinutes(StudentEnrollment? enrollment)
        => enrollment?.EnrollmentPlanId != null && enrollment.DurationMinutes > 0
            ? enrollment.DurationMinutes
            : StudentBookingSlotMinutes;

    private sealed record EffectiveAvailabilityWindow(
        int? TeacherAvailabilityId,
        TimeOnly StartTime,
        TimeOnly EndTime,
        int? RoomId,
        Room? Room);

    private sealed record ResolvedStudentEnrollmentContext(
        bool HasAssignedTeacher,
        StudentEnrollment? ActiveEnrollment,
        List<SelectClassTimeEnrollmentOptionViewModel> Enrollments,
        int? FallbackInstrumentId,
        string? FallbackInstrumentName);

    public async Task<SelectClassTimeViewModel> BuildSelectClassTimePageAsync(
        int studentId,
        int? enrollmentId = null,
        int? jalaliYear = null,
        int? jalaliMonth = null,
        DateOnly? selectedDate = null,
        CancellationToken ct = default)
    {
        var nowIran = _jalali.NowIran();
        var todayIran = DateOnly.FromDateTime(nowIran.DateTime);
        var todayJalali = _jalali.ToJalali(todayIran);

        var ctx = await ResolveStudentEnrollmentContextAsync(studentId, enrollmentId, ct);

        var targetYear = jalaliYear ?? todayJalali.Year;
        var targetMonth = jalaliMonth ?? todayJalali.Month;
        (targetYear, targetMonth) =
            ClampTargetJalaliMonth(todayJalali.Year, todayJalali.Month, targetYear, targetMonth);

        var calendar = ctx.HasAssignedTeacher && ctx.ActiveEnrollment is not null
            ? await BuildCalendarMonthInternalAsync(
                studentId,
                ctx.ActiveEnrollment,
                targetYear,
                targetMonth,
                selectedDate,
                nowIran,
                ct)
            : BuildEmptyCalendarMonth(todayJalali.Year, todayJalali.Month, targetYear, targetMonth);

        // If the page opened without an explicit month/date and the current month has no open days,
        // advance automatically to the nearest upcoming month (up to 2 months ahead) that has free slots.
        if (ctx.HasAssignedTeacher
            && ctx.ActiveEnrollment is not null
            && !jalaliYear.HasValue
            && !jalaliMonth.HasValue
            && !selectedDate.HasValue
            && string.IsNullOrEmpty(calendar.FirstAvailableDateIso))
        {
            for (var ahead = 1; ahead <= 2; ahead++)
            {
                var (nextY, nextM) = _jalali.AddPersianMonths(todayJalali.Year, todayJalali.Month, ahead);
                var candidate = await BuildCalendarMonthInternalAsync(
                    studentId,
                    ctx.ActiveEnrollment,
                    nextY,
                    nextM,
                    null,
                    nowIran,
                    ct);
                if (!string.IsNullOrEmpty(candidate.FirstAvailableDateIso))
                {
                    calendar = candidate;
                    break;
                }
            }
        }

        DateOnly? effectiveSelectedDate = null;
        if (selectedDate.HasValue
            && calendar.Days.Any(d => d.IsCurrentMonth && d.IsSelectable && d.GregorianDateIso ==
                selectedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
        {
            effectiveSelectedDate = selectedDate.Value;
        }
        else if (!string.IsNullOrEmpty(calendar.FirstAvailableDateIso)
                 && DateOnly.TryParseExact(calendar.FirstAvailableDateIso, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                     DateTimeStyles.None, out var firstAvail))
        {
            effectiveSelectedDate = firstAvail;
        }

        List<TwentyMinuteSlotViewModel> selectedDaySlots = [];
        string? selectedDateLongFa = null;

        if (effectiveSelectedDate.HasValue && ctx.HasAssignedTeacher && ctx.ActiveEnrollment is not null)
        {
            foreach (var day in calendar.Days)
                day.IsSelected = day.IsCurrentMonth && day.GregorianDateIso ==
                    effectiveSelectedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            selectedDateLongFa = _jalali.ToJalali(effectiveSelectedDate.Value).LongFormattedPersian;
            selectedDaySlots = await ComputeSingleDaySlotsAsync(
                studentId,
                ctx.ActiveEnrollment,
                effectiveSelectedDate.Value,
                nowIran,
                ct);
        }

        var existingBooking =
            await GetExistingUpcomingBookingSummaryAsync(studentId, ctx.ActiveEnrollment?.Id, todayIran, ct);

        return new SelectClassTimeViewModel
        {
            EnrollmentId = ctx.ActiveEnrollment?.Id,
            HasAssignedTeacher = ctx.HasAssignedTeacher,
            TeacherId = ctx.ActiveEnrollment?.TeacherId,
            TeacherName = ctx.ActiveEnrollment?.Teacher.FullName,
            TeacherImagePath = ctx.ActiveEnrollment?.Teacher.ProfileImagePath,
            InstrumentId = ctx.ActiveEnrollment?.InstrumentId ?? ctx.FallbackInstrumentId,
            InstrumentName = ctx.ActiveEnrollment?.Instrument.Name ?? ctx.FallbackInstrumentName,
            RemainingSessions = ctx.ActiveEnrollment?.RemainingSessions ?? 0,
            Enrollments = ctx.Enrollments,
            SlotDurationMinutes = GetEffectiveBookingDurationMinutes(ctx.ActiveEnrollment),
            TodayDateIso = todayIran.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TodayJalaliFa = todayJalali.LongFormattedPersian,
            CurrentJalaliYear = todayJalali.Year,
            CurrentJalaliMonth = todayJalali.Month,
            Calendar = calendar,
            SelectedDateIso = effectiveSelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            SelectedDateLongFa = selectedDateLongFa,
            SelectedDaySlots = selectedDaySlots,
            ExistingBookingSummaryFa = existingBooking
        };
    }

    public async Task<JalaliCalendarMonthViewModel> GetStudentCalendarMonthAsync(
        int studentId,
        int jalaliYear,
        int jalaliMonth,
        int? enrollmentId = null,
        DateOnly? selectedDate = null,
        CancellationToken ct = default)
    {
        var nowIran = _jalali.NowIran();
        var todayIran = DateOnly.FromDateTime(nowIran.DateTime);
        var todayJalali = _jalali.ToJalali(todayIran);

        var (clampedYear, clampedMonth) =
            ClampTargetJalaliMonth(todayJalali.Year, todayJalali.Month, jalaliYear, jalaliMonth);
        var ctx = await ResolveStudentEnrollmentContextAsync(studentId, enrollmentId, ct);

        if (!ctx.HasAssignedTeacher || ctx.ActiveEnrollment is null)
            return BuildEmptyCalendarMonth(todayJalali.Year, todayJalali.Month, clampedYear, clampedMonth);

        return await BuildCalendarMonthInternalAsync(
            studentId,
            ctx.ActiveEnrollment,
            clampedYear,
            clampedMonth,
            selectedDate,
            nowIran,
            ct);
    }

    public async Task<StudentDaySlotsResponseDto> GetStudentDayTwentyMinuteSlotsAsync(
        int studentId,
        DateOnly date,
        int? enrollmentId = null,
        CancellationToken ct = default)
    {
        var nowIran = _jalali.NowIran();
        var todayIran = DateOnly.FromDateTime(nowIran.DateTime);
        var dateIso = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var dateLongFa = _jalali.ToJalali(date).LongFormattedPersian;

        var ctx = await ResolveStudentEnrollmentContextAsync(studentId, enrollmentId, ct);
        if (!ctx.HasAssignedTeacher || ctx.ActiveEnrollment is null)
        {
            return new StudentDaySlotsResponseDto(
                false,
                false,
                dateIso,
                dateLongFa,
                "هنوز مدرس فعالی برای ثبت‌نام شما تعیین نشده است.",
                []);
        }

        if (date < todayIran)
        {
            return new StudentDaySlotsResponseDto(
                true,
                true,
                dateIso,
                dateLongFa,
                "امکان انتخاب تاریخ‌های گذشته وجود ندارد.",
                []);
        }

        var slots = await ComputeSingleDaySlotsAsync(studentId, ctx.ActiveEnrollment, date, nowIran, ct);
        var msg = slots.Count == 0
            ? "در این روز هیچ بازه ۲۰ دقیقه‌ای در برنامه مدرس تعریف نشده است."
            : slots.All(s => !s.IsSelectable)
                ? "تمامی زمان‌های این روز تکمیل یا رزرو شده‌اند."
                : null;

        return new StudentDaySlotsResponseDto(true, true, dateIso, dateLongFa, msg, slots);
    }

    public async Task<ClassTimeBookingResult> BookStudentTwentyMinuteClassTimeAsync(
        int studentId,
        DateOnly? sessionDate,
        TimeOnly? startTime,
        int? enrollmentId,
        bool skip,
        CancellationToken ct = default)
    {
        if (skip)
        {
            _db.StudentClassTimeSelections.Add(new StudentClassTimeSelection
            {
                StudentId = studentId,
                AvailableClassTimeId = null,
                Status = ClassTimeSelectionStatus.Skipped,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            return new ClassTimeBookingResult(true, false, "انتخاب زمان کلاس به بعد موکول شد.");
        }

        if (!sessionDate.HasValue || !startTime.HasValue)
        {
            return new ClassTimeBookingResult(false, false,
                "لطفاً ابتدا یک روز و یک بازه ۲۰ دقیقه‌ای آزاد را از تقویم انتخاب کنید.");
        }

        var targetDate = sessionDate.Value;
        var targetStart = startTime.Value;
        var initialEnd = targetStart.AddMinutes(StudentBookingSlotMinutes);
        if (initialEnd <= targetStart)
        {
            return new ClassTimeBookingResult(false, false, "ساعت انتخاب‌شده معتبر نیست.");
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var nowIran = _jalali.NowIran();
            var todayIran = DateOnly.FromDateTime(nowIran.DateTime);
            var currentTimeIran = TimeOnly.FromDateTime(nowIran.DateTime);

            if (targetDate < todayIran || (targetDate == todayIran && targetStart <= currentTimeIran))
            {
                return new ClassTimeBookingResult(false, false,
                    "امکان رزرو زمان در گذشته وجود ندارد. لطفاً زمان دیگری انتخاب کنید.");
            }

            await using var tx = _db.Database.IsRelational()
                ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : null;

            try
            {
                var enrollmentQuery = _db.StudentEnrollments
                    .Include(e => e.Teacher)
                    .Include(e => e.Instrument)
                    .Where(e => e.StudentId == studentId && e.IsActive && e.Teacher.IsActive);

                var enrollment = enrollmentId.HasValue
                    ? await enrollmentQuery.FirstOrDefaultAsync(e => e.Id == enrollmentId.Value, ct)
                    : await enrollmentQuery.OrderByDescending(e => e.UpdatedAt).FirstOrDefaultAsync(ct);

                if (enrollment is null)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, false, "ثبت‌نام فعالی با مدرس برای حساب شما یافت نشد.");
                }

                var slotMinutes = GetEffectiveBookingDurationMinutes(enrollment);
                var targetEnd = targetStart.AddMinutes(slotMinutes);
                if (targetEnd <= targetStart)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, false, "ساعت انتخاب‌شده معتبر نیست.");
                }

                if (enrollment.RemainingSessions <= 0)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, false,
                        "تعداد جلسات باقی‌مانده در ثبت‌نام شما به پایان رسیده است.");
                }

                var pendingBookedCount = await _db.ClassSessions.CountAsync(s =>
                    s.EnrollmentId == enrollment.Id
                    && s.BookingStatus == SessionBookingStatus.Booked
                    && s.AttendanceStatus == AttendanceStatus.Pending, ct);

                if (pendingBookedCount >= enrollment.RemainingSessions)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, false,
                        "تمامی جلسات باقی‌مانده ثبت‌نام فعلی شما قبلاً زمان‌بندی شده‌اند.");
                }

                // Recompute slots directly from DB inside the serializable transaction
                var daySlots = await ComputeSingleDaySlotsAsync(studentId, enrollment, targetDate, nowIran, ct);
                var matchedSlot = daySlots.FirstOrDefault(s =>
                    s.StartTime == targetStart.ToString("HH:mm", CultureInfo.InvariantCulture)
                    && s.EndTime == targetEnd.ToString("HH:mm", CultureInfo.InvariantCulture));

                if (matchedSlot is null)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, false,
                        "بازه انتخاب‌شده در ساعات آزاد اعلام‌شده مدرس وجود ندارد.");
                }

                if (matchedSlot.Status == SlotSelectionStatus.SelectedByCurrentStudent)
                {
                    if (tx is not null) await tx.CommitAsync(ct);
                    return new ClassTimeBookingResult(
                        true,
                        false,
                        "این زمان کلاس قبلاً برای شما ثبت شده است.",
                        SessionDate: targetDate,
                        StartTime: targetStart,
                        EndTime: targetEnd);
                }

                if (matchedSlot.Status == SlotSelectionStatus.BookedByOther)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, true, ConcurrentConflictMessage);
                }

                if (matchedSlot.Status == SlotSelectionStatus.StudentConflict)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, true,
                        "شما در این تاریخ و ساعت کلاس دیگری دارید و امکان رزرو هم‌زمان وجود ندارد.");
                }

                // Explicit defensive overlap checks against committed sessions inside the transaction
                var teacherOverlap = await _db.ClassSessions.AnyAsync(s =>
                    s.TeacherId == enrollment.TeacherId
                    && s.SessionDate == targetDate
                    && s.BookingStatus == SessionBookingStatus.Booked
                    && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                    && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                    && s.StartTime < targetEnd
                    && s.EndTime > targetStart, ct);

                if (teacherOverlap)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, true, ConcurrentConflictMessage);
                }

                var studentOverlap = await _db.ClassSessions.AnyAsync(s =>
                    s.StudentId == studentId
                    && s.SessionDate == targetDate
                    && s.BookingStatus == SessionBookingStatus.Booked
                    && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                    && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                    && s.StartTime < targetEnd
                    && s.EndTime > targetStart, ct);

                if (studentOverlap)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return new ClassTimeBookingResult(false, true,
                        "شما در این تاریخ و ساعت کلاس دیگری دارید و امکان رزرو هم‌زمان وجود ندارد.");
                }

                if (matchedSlot.RoomId.HasValue)
                {
                    var room = await _db.Rooms.AsNoTracking()
                        .FirstOrDefaultAsync(r => r.Id == matchedSlot.RoomId.Value && r.IsActive, ct);

                    if (room is null)
                    {
                        if (tx is not null) await tx.RollbackAsync(ct);
                        return new ClassTimeBookingResult(false, false,
                            "اتاق مرتبط با این زمان در حال حاضر فعال نیست.");
                    }

                    var roomOccupied = await _db.ClassSessions.CountAsync(s =>
                        s.RoomId == room.Id
                        && s.SessionDate == targetDate
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                        && s.StartTime < targetEnd
                        && s.EndTime > targetStart, ct);

                    if (roomOccupied >= room.Capacity)
                    {
                        if (tx is not null) await tx.RollbackAsync(ct);
                        return new ClassTimeBookingResult(false, true, ConcurrentConflictMessage);
                    }
                }

                var nowUtc = DateTimeOffset.UtcNow;
                var openSession = await _db.ClassSessions.FirstOrDefaultAsync(s =>
                    s.TeacherId == enrollment.TeacherId
                    && s.SessionDate == targetDate
                    && s.StartTime == targetStart
                    && s.EndTime == targetEnd
                    && s.BookingStatus == SessionBookingStatus.Open
                    && s.StudentId == null, ct);

                ClassSession session;
                if (openSession is not null)
                {
                    openSession.StudentId = studentId;
                    openSession.EnrollmentId = enrollment.Id;
                    openSession.InstrumentId = enrollment.InstrumentId;
                    openSession.RoomId = matchedSlot.RoomId ?? openSession.RoomId;
                    openSession.SessionFee = enrollment.SessionFee;
                    openSession.BookingStatus = SessionBookingStatus.Booked;
                    openSession.AttendanceStatus = AttendanceStatus.Pending;
                    openSession.ConcurrencyStamp = Guid.NewGuid();
                    openSession.UpdatedAt = nowUtc;
                    session = openSession;
                }
                else
                {
                    session = new ClassSession
                    {
                        TeacherId = enrollment.TeacherId,
                        StudentId = studentId,
                        EnrollmentId = enrollment.Id,
                        RoomId = matchedSlot.RoomId,
                        InstrumentId = enrollment.InstrumentId,
                        TeacherAvailabilityId = matchedSlot.TeacherAvailabilityId,
                        SessionDate = targetDate,
                        StartTime = targetStart,
                        EndTime = targetEnd,
                        DurationMinutes = slotMinutes,
                        SessionType = SessionType.Regular,
                        BookingStatus = SessionBookingStatus.Booked,
                        AttendanceStatus = AttendanceStatus.Pending,
                        SessionFee = enrollment.SessionFee,
                        ConcurrencyStamp = Guid.NewGuid(),
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc
                    };
                    _db.ClassSessions.Add(session);
                }

                await _db.SaveChangesAsync(ct);

                _db.SchedulingHistories.Add(new SchedulingHistory
                {
                    ClassSessionId = session.Id,
                    ActionType = "StudentSelfBook",
                    NewDate = targetDate,
                    NewStartTime = targetStart,
                    NewEndTime = targetEnd,
                    NewRoomId = session.RoomId,
                    NewStudentId = studentId,
                    ChangedByUserId = studentId,
                    ChangedByRole = UserRole.Student,
                    Reason = "رزرو بازه ۲۰ دقیقه‌ای از تقویم انتخاب زمان کلاس",
                    CreatedAt = nowUtc
                });

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = studentId,
                    UserRole = UserRole.Student,
                    Action = "SelectClassTimeBook",
                    EntityName = nameof(ClassSession),
                    EntityId = session.Id.ToString(CultureInfo.InvariantCulture),
                    Details =
                        $"Enrollment={enrollment.Id}, Teacher={enrollment.TeacherId}, Date={targetDate:yyyy-MM-dd}, {targetStart:HH\\:mm}-{targetEnd:HH\\:mm}",
                    CreatedAt = nowUtc
                });

                _db.UserNotifications.Add(new UserNotification
                {
                    UserId = enrollment.TeacherId,
                    Title = "رزرو زمان جدید کلاس",
                    Message =
                        $"هنرجو بازه {_jalali.FormatJalaliDate(targetDate)} ساعت {_jalali.FormatTime(targetStart)} تا {_jalali.FormatTime(targetEnd)} را انتخاب کرد.",
                    Category = "Scheduling",
                    ActionUrl = "/Calendar",
                    IsRead = false,
                    CreatedAt = nowUtc
                });

                await _db.SaveChangesAsync(ct);
                if (tx is not null) await tx.CommitAsync(ct);

                var successMsg =
                    $"زمان کلاس شما برای {_jalali.ToJalali(targetDate).LongFormattedPersian} ساعت {_jalali.FormatTime(targetStart)} تا {_jalali.FormatTime(targetEnd)} با موفقیت ثبت شد.";
                return new ClassTimeBookingResult(true, false, successMsg, session.Id, targetDate, targetStart,
                    targetEnd);
            }
            catch (DbUpdateConcurrencyException)
            {
                if (tx is not null) await tx.RollbackAsync(ct);
                _db.ChangeTracker.Clear();
                return new ClassTimeBookingResult(false, true, ConcurrentConflictMessage);
            }
            catch (Exception ex) when (IsPostgresConflictOrSerializationError(ex, out var sqlState,
                                           out var constraintName))
            {
                if (tx is not null) await tx.RollbackAsync(ct);
                _db.ChangeTracker.Clear();

                if (sqlState == PostgresErrorCodes.SerializationFailure && attempt < 2)
                    continue;

                if (sqlState == PostgresErrorCodes.UniqueViolation
                    && string.Equals(constraintName, "UX_ClassSessions_Student_ActiveSlot",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return new ClassTimeBookingResult(false, true,
                        "شما در این تاریخ و ساعت کلاس دیگری دارید و امکان رزرو هم‌زمان وجود ندارد.");
                }

                return new ClassTimeBookingResult(false, true, ConcurrentConflictMessage);
            }
        }

        return new ClassTimeBookingResult(false, true, ConcurrentConflictMessage);
    }

    private async Task<ResolvedStudentEnrollmentContext> ResolveStudentEnrollmentContextAsync(
        int studentId,
        int? enrollmentId,
        CancellationToken ct)
    {
        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId && e.IsActive && e.Teacher.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .ToListAsync(ct);

        if (enrollments.Count > 0)
        {
            var active = enrollmentId.HasValue
                ? enrollments.FirstOrDefault(e => e.Id == enrollmentId.Value) ?? enrollments[0]
                : enrollments[0];

            var options = enrollments.Select(e => new SelectClassTimeEnrollmentOptionViewModel
            {
                EnrollmentId = e.Id,
                TeacherId = e.TeacherId,
                TeacherName = e.Teacher.FullName,
                TeacherImagePath = e.Teacher.ProfileImagePath,
                InstrumentId = e.InstrumentId,
                InstrumentName = e.Instrument.Name,
                RemainingSessions = e.RemainingSessions
            }).ToList();

            return new ResolvedStudentEnrollmentContext(true, active, options, active.InstrumentId,
                active.Instrument.Name);
        }

        var studentInstrument = await _db.StudentInstruments
            .AsNoTracking()
            .Include(si => si.Instrument)
            .Where(si => si.StudentId == studentId)
            .OrderByDescending(si => si.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return new ResolvedStudentEnrollmentContext(
            false,
            null,
            [],
            studentInstrument?.InstrumentId,
            studentInstrument?.Instrument.Name);
    }

    private async Task<JalaliCalendarMonthViewModel> BuildCalendarMonthInternalAsync(
        int studentId,
        StudentEnrollment enrollment,
        int jalaliYear,
        int jalaliMonth,
        DateOnly? selectedDate,
        DateTimeOffset nowIran,
        CancellationToken ct)
    {
        var todayIran = DateOnly.FromDateTime(nowIran.DateTime);
        var todayJalali = _jalali.ToJalali(todayIran);

        var monthStart = _jalali.GetStartOfPersianMonth(jalaliYear, jalaliMonth);
        var monthEnd = _jalali.GetEndOfPersianMonth(jalaliYear, jalaliMonth);
        var gridStart = _jalali.GetStartOfPersianWeek(monthStart);
        var gridEnd = _jalali.GetStartOfPersianWeek(monthEnd).AddDays(6);

        var rangeSlots = await ComputeSlotsForDateRangeAsync(
            studentId,
            enrollment,
            monthStart,
            monthEnd,
            nowIran,
            ct);

        var vm = BuildCalendarShell(todayJalali.Year, todayJalali.Month, jalaliYear, jalaliMonth);
        var selectedIso = selectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        for (var d = gridStart; d <= gridEnd; d = d.AddDays(1))
        {
            var jd = _jalali.ToJalali(d);
            var isCurrentMonth = jd.Year == jalaliYear && jd.Month == jalaliMonth;
            var iso = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            if (!isCurrentMonth)
            {
                vm.Days.Add(new JalaliCalendarDayViewModel
                {
                    GregorianDateIso = iso,
                    JalaliDate = jd.Formatted,
                    JalaliDateFa = jd.FormattedPersianDigits,
                    JalaliDay = jd.Day,
                    JalaliDayFa = JalaliDateService.ToPersianDigits(jd.Day),
                    DayOfWeekName = jd.DayOfWeekName,
                    IsCurrentMonth = false,
                    IsToday = d == todayIran,
                    IsSelectable = false,
                    Status = CalendarDayStatus.OutOfMonth
                });
                continue;
            }

            rangeSlots.TryGetValue(d, out var daySlots);
            daySlots ??= [];

            var availableCount = daySlots.Count(s => s.Status == SlotSelectionStatus.Available);
            var bookedCount = daySlots.Count(s =>
                s.Status is SlotSelectionStatus.BookedByOther or SlotSelectionStatus.SelectedByCurrentStudent
                    or SlotSelectionStatus.StudentConflict);
            var hasStudentBooking = daySlots.Any(s => s.IsCurrentStudentBooking);

            CalendarDayStatus status;
            if (d < todayIran)
            {
                status = CalendarDayStatus.Past;
            }
            else if (daySlots.Count == 0)
            {
                status = CalendarDayStatus.NoAvailability;
            }
            else if (availableCount == 0)
            {
                status = CalendarDayStatus.FullCapacity;
            }
            else
            {
                status = CalendarDayStatus.Available;
            }

            var isSelectable = status == CalendarDayStatus.Available;
            if (isSelectable && vm.FirstAvailableDateIso is null)
            {
                vm.FirstAvailableDateIso = iso;
                vm.FirstAvailableDateFa = jd.LongFormattedPersian;
            }

            vm.Days.Add(new JalaliCalendarDayViewModel
            {
                GregorianDateIso = iso,
                JalaliDate = jd.Formatted,
                JalaliDateFa = jd.FormattedPersianDigits,
                JalaliDay = jd.Day,
                JalaliDayFa = JalaliDateService.ToPersianDigits(jd.Day),
                DayOfWeekName = jd.DayOfWeekName,
                IsCurrentMonth = true,
                IsToday = d == todayIran,
                IsSelected = isSelectable && selectedIso == iso,
                IsSelectable = isSelectable,
                Status = status,
                AvailableSlotsCount = availableCount,
                BookedSlotsCount = bookedCount,
                HasStudentBooking = hasStudentBooking
            });
        }

        return vm;
    }

    private JalaliCalendarMonthViewModel BuildEmptyCalendarMonth(
        int currentJalaliYear,
        int currentJalaliMonth,
        int jalaliYear,
        int jalaliMonth)
    {
        var todayIran = _jalali.TodayIran();
        var monthStart = _jalali.GetStartOfPersianMonth(jalaliYear, jalaliMonth);
        var monthEnd = _jalali.GetEndOfPersianMonth(jalaliYear, jalaliMonth);
        var gridStart = _jalali.GetStartOfPersianWeek(monthStart);
        var gridEnd = _jalali.GetStartOfPersianWeek(monthEnd).AddDays(6);

        var vm = BuildCalendarShell(currentJalaliYear, currentJalaliMonth, jalaliYear, jalaliMonth);
        for (var d = gridStart; d <= gridEnd; d = d.AddDays(1))
        {
            var jd = _jalali.ToJalali(d);
            var isCurrentMonth = jd.Year == jalaliYear && jd.Month == jalaliMonth;
            vm.Days.Add(new JalaliCalendarDayViewModel
            {
                GregorianDateIso = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                JalaliDate = jd.Formatted,
                JalaliDateFa = jd.FormattedPersianDigits,
                JalaliDay = jd.Day,
                JalaliDayFa = JalaliDateService.ToPersianDigits(jd.Day),
                DayOfWeekName = jd.DayOfWeekName,
                IsCurrentMonth = isCurrentMonth,
                IsToday = d == todayIran,
                IsSelectable = false,
                Status = !isCurrentMonth
                    ? CalendarDayStatus.OutOfMonth
                    : d < todayIran
                        ? CalendarDayStatus.Past
                        : CalendarDayStatus.NoAvailability
            });
        }

        return vm;
    }

    private JalaliCalendarMonthViewModel BuildCalendarShell(
        int currentJalaliYear,
        int currentJalaliMonth,
        int targetYear,
        int targetMonth)
    {
        var (prevY, prevM) = _jalali.AddPersianMonths(targetYear, targetMonth, -1);
        var (nextY, nextM) = _jalali.AddPersianMonths(targetYear, targetMonth, 1);
        var monthDiff = ((targetYear - currentJalaliYear) * 12) + (targetMonth - currentJalaliMonth);

        var monthOptions = new List<JalaliCalendarMonthOptionViewModel>(MaxBookingMonthsAhead + 1);
        for (var i = 0; i <= MaxBookingMonthsAhead; i++)
        {
            var (y, m) = _jalali.AddPersianMonths(currentJalaliYear, currentJalaliMonth, i);
            monthOptions.Add(new JalaliCalendarMonthOptionViewModel
            {
                Year = y,
                Month = m,
                LabelFa = $"{_jalali.GetPersianMonthName(m)} {JalaliDateService.ToPersianDigits(y)}"
            });
        }

        var monthName = _jalali.GetPersianMonthName(targetMonth);
        var yearFa = JalaliDateService.ToPersianDigits(targetYear);

        return new JalaliCalendarMonthViewModel
        {
            JalaliYear = targetYear,
            JalaliMonth = targetMonth,
            JalaliYearFa = yearFa,
            JalaliMonthName = monthName,
            MonthTitleFa = $"{monthName} {yearFa}",
            CanGoPrevMonth = monthDiff > 0,
            CanGoNextMonth = monthDiff < MaxBookingMonthsAhead,
            PrevYear = prevY,
            PrevMonth = prevM,
            NextYear = nextY,
            NextMonth = nextM,
            MonthOptions = monthOptions
        };
    }

    private async Task<List<TwentyMinuteSlotViewModel>> ComputeSingleDaySlotsAsync(
        int studentId,
        StudentEnrollment enrollment,
        DateOnly date,
        DateTimeOffset nowIran,
        CancellationToken ct)
    {
        var map = await ComputeSlotsForDateRangeAsync(studentId, enrollment, date, date, nowIran, ct);
        return map.TryGetValue(date, out var list) ? list : [];
    }

    private async Task<Dictionary<DateOnly, List<TwentyMinuteSlotViewModel>>> ComputeSlotsForDateRangeAsync(
        int studentId,
        StudentEnrollment enrollment,
        DateOnly startDate,
        DateOnly endDate,
        DateTimeOffset nowIran,
        CancellationToken ct)
    {
        var teacherId = enrollment.TeacherId;
        var instrumentId = enrollment.InstrumentId;
        var todayIran = DateOnly.FromDateTime(nowIran.DateTime);
        var currentTimeIran = TimeOnly.FromDateTime(nowIran.DateTime);

        var rules = await _db.TeacherAvailabilities
            .AsNoTracking()
            .Include(a => a.Room)
            .ThenInclude(r => r!.RoomInstruments)
            .Where(a => a.TeacherId == teacherId && a.IsActive)
            .OrderBy(a => a.StartTime)
            .ToListAsync(ct);

        var exceptions = await _db.TeacherAvailabilityExceptions
            .AsNoTracking()
            .Include(e => e.Room)
            .ThenInclude(r => r!.RoomInstruments)
            .Where(e => e.TeacherId == teacherId && e.ExceptionDate >= startDate && e.ExceptionDate <= endDate)
            .ToListAsync(ct);

        var activeRooms = await _db.Rooms
            .AsNoTracking()
            .Include(r => r.RoomInstruments)
            .Where(r => r.IsActive && r.Capacity >= 1)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        var sessions = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.SessionDate >= startDate
                        && s.SessionDate <= endDate
                        && s.BookingStatus != SessionBookingStatus.Cancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday)
            .ToListAsync(ct);

        var exceptionsByDate = exceptions.GroupBy(e => e.ExceptionDate).ToDictionary(g => g.Key, g => g.ToList());
        var sessionsByDate = sessions.GroupBy(s => s.SessionDate).ToDictionary(g => g.Key, g => g.ToList());

        var result = new Dictionary<DateOnly, List<TwentyMinuteSlotViewModel>>();

        for (var date = startDate; date <= endDate; date = date.AddDays(1))
        {
            if (date < todayIran)
            {
                result[date] = [];
                continue;
            }

            exceptionsByDate.TryGetValue(date, out var dayExceptions);
            dayExceptions ??= [];

            if (dayExceptions.Any(e =>
                    e.ExceptionType == AvailabilityExceptionType.Unavailable && !e.StartTime.HasValue &&
                    !e.EndTime.HasValue))
            {
                result[date] = [];
                continue;
            }

            var baseWindows = new List<EffectiveAvailabilityWindow>();
            var customHours = dayExceptions
                .Where(e => e.ExceptionType == AvailabilityExceptionType.CustomHours
                            && e.StartTime.HasValue
                            && e.EndTime.HasValue
                            && e.StartTime.Value < e.EndTime.Value)
                .OrderBy(e => e.StartTime!.Value)
                .ToList();

            if (customHours.Count > 0)
            {
                foreach (var ch in customHours)
                {
                    baseWindows.Add(new EffectiveAvailabilityWindow(null, ch.StartTime!.Value, ch.EndTime!.Value,
                        ch.RoomId, ch.Room));
                }
            }
            else
            {
                foreach (var rule in rules.Where(r =>
                             r.DayOfWeek == date.DayOfWeek
                             && r.StartTime < r.EndTime
                             && (!r.EffectiveStartDate.HasValue || r.EffectiveStartDate.Value <= date)
                             && (!r.EffectiveEndDate.HasValue || r.EffectiveEndDate.Value >= date)))
                {
                    baseWindows.Add(new EffectiveAvailabilityWindow(rule.Id, rule.StartTime, rule.EndTime, rule.RoomId,
                        rule.Room));
                }
            }

            var partialUnavailabilities = dayExceptions
                .Where(e => e.ExceptionType == AvailabilityExceptionType.Unavailable
                            && e.StartTime.HasValue
                            && e.EndTime.HasValue
                            && e.StartTime.Value < e.EndTime.Value)
                .Select(e => (Start: e.StartTime!.Value, End: e.EndTime!.Value))
                .ToList();

            var effectiveWindows = SubtractUnavailableRanges(baseWindows, partialUnavailabilities);

            sessionsByDate.TryGetValue(date, out var dateSessions);
            dateSessions ??= [];

            var daySlots = new List<TwentyMinuteSlotViewModel>();
            var seenStarts = new HashSet<TimeOnly>();
            var slotMinutes = GetEffectiveBookingDurationMinutes(enrollment);

            foreach (var win in effectiveWindows)
            {
                var cursor = win.StartTime;
                while (true)
                {
                    var slotEnd = cursor.AddMinutes(slotMinutes);
                    if (slotEnd <= cursor || slotEnd > win.EndTime)
                        break;

                    if (date == todayIran && cursor <= currentTimeIran)
                    {
                        cursor = slotEnd;
                        continue;
                    }

                    if (!seenStarts.Add(cursor))
                    {
                        cursor = slotEnd;
                        continue;
                    }

                    var slotVm = EvaluateTwentyMinuteSlot(
                        studentId,
                        enrollment,
                        teacherId,
                        instrumentId,
                        win.TeacherAvailabilityId,
                        win.RoomId,
                        cursor,
                        slotEnd,
                        activeRooms,
                        dateSessions);

                    if (slotVm is not null)
                        daySlots.Add(slotVm);

                    cursor = slotEnd;
                }
            }

            // Include manually created Open sessions on this date that fall outside recurring rules
            var openManualSlots = dateSessions
                .Where(s => s.TeacherId == teacherId
                            && s.BookingStatus == SessionBookingStatus.Open
                            && s.StudentId is null
                            && s.DurationMinutes == slotMinutes
                            && (!s.InstrumentId.HasValue || s.InstrumentId.Value == instrumentId)
                            && (date > todayIran || s.StartTime > currentTimeIran)
                            && !seenStarts.Contains(s.StartTime))
                .OrderBy(s => s.StartTime)
                .ToList();

            foreach (var open in openManualSlots)
            {
                if (!seenStarts.Add(open.StartTime))
                    continue;

                var slotVm = EvaluateTwentyMinuteSlot(
                    studentId,
                    enrollment,
                    teacherId,
                    instrumentId,
                    open.TeacherAvailabilityId,
                    open.RoomId,
                    open.StartTime,
                    open.EndTime,
                    activeRooms,
                    dateSessions);

                if (slotVm is not null)
                    daySlots.Add(slotVm);
            }

            result[date] = daySlots.OrderBy(s => s.StartTime, StringComparer.Ordinal).ToList();
        }

        return result;
    }

    private TwentyMinuteSlotViewModel? EvaluateTwentyMinuteSlot(
        int studentId,
        StudentEnrollment enrollment,
        int teacherId,
        int instrumentId,
        int? availabilityId,
        int? preferredRoomId,
        TimeOnly slotStart,
        TimeOnly slotEnd,
        List<Room> activeRooms,
        List<ClassSession> dateSessions)
    {
        Room? selectedRoom = null;
        var roomFull = false;

        if (preferredRoomId.HasValue)
        {
            selectedRoom = activeRooms.FirstOrDefault(r => r.Id == preferredRoomId.Value);
            if (selectedRoom is null)
                return null;

            if (selectedRoom.RoomInstruments.Count > 0 &&
                !selectedRoom.RoomInstruments.Any(ri => ri.InstrumentId == instrumentId))
                return null;

            var roomOccupied = dateSessions.Count(s =>
                s.RoomId == selectedRoom.Id
                && s.BookingStatus == SessionBookingStatus.Booked
                && s.StartTime < slotEnd
                && s.EndTime > slotStart
                && !(s.StudentId == studentId && s.TeacherId == teacherId && s.StartTime == slotStart &&
                     s.EndTime == slotEnd));

            if (roomOccupied >= selectedRoom.Capacity)
                roomFull = true;
        }
        else if (activeRooms.Count > 0)
        {
            var compatibleRooms = activeRooms
                .Where(r => r.RoomInstruments.Count == 0 ||
                            r.RoomInstruments.Any(ri => ri.InstrumentId == instrumentId))
                .ToList();

            if (compatibleRooms.Count > 0)
            {
                selectedRoom = compatibleRooms.FirstOrDefault(r =>
                    dateSessions.Count(s =>
                        s.RoomId == r.Id
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.StartTime < slotEnd
                        && s.EndTime > slotStart) < r.Capacity);

                if (selectedRoom is null)
                    roomFull = true;
            }
        }

        var teacherBooked = dateSessions.FirstOrDefault(s =>
            s.TeacherId == teacherId
            && s.BookingStatus == SessionBookingStatus.Booked
            && s.StartTime < slotEnd
            && s.EndTime > slotStart);

        var studentBooked = dateSessions.FirstOrDefault(s =>
            s.StudentId == studentId
            && s.BookingStatus == SessionBookingStatus.Booked
            && s.StartTime < slotEnd
            && s.EndTime > slotStart);

        SlotSelectionStatus status;
        string statusLabel;
        bool isSelectable;
        bool isCurrentStudentBooking = false;

        if (teacherBooked is not null)
        {
            if (teacherBooked.StudentId == studentId
                && teacherBooked.EnrollmentId == enrollment.Id
                && teacherBooked.StartTime == slotStart
                && teacherBooked.EndTime == slotEnd)
            {
                status = SlotSelectionStatus.SelectedByCurrentStudent;
                statusLabel = "رزرو فعلی شما";
                isSelectable = false;
                isCurrentStudentBooking = true;
            }
            else if (teacherBooked.StudentId == studentId)
            {
                status = SlotSelectionStatus.StudentConflict;
                statusLabel = "تداخل با کلاس دیگر شما";
                isSelectable = false;
            }
            else
            {
                status = SlotSelectionStatus.BookedByOther;
                statusLabel = "رزرو شده";
                isSelectable = false;
            }
        }
        else if (studentBooked is not null)
        {
            status = SlotSelectionStatus.StudentConflict;
            statusLabel = "تداخل با کلاس دیگر شما";
            isSelectable = false;
        }
        else if (roomFull)
        {
            status = SlotSelectionStatus.BookedByOther;
            statusLabel = "رزرو شده";
            isSelectable = false;
        }
        else
        {
            status = SlotSelectionStatus.Available;
            statusLabel = "زمان آزاد";
            isSelectable = true;
        }

        var startFa = _jalali.FormatTime(slotStart);
        var endFa = _jalali.FormatTime(slotEnd);

        return new TwentyMinuteSlotViewModel
        {
            StartTime = slotStart.ToString("HH:mm", CultureInfo.InvariantCulture),
            EndTime = slotEnd.ToString("HH:mm", CultureInfo.InvariantCulture),
            StartTimeFa = startFa,
            EndTimeFa = endFa,
            TimeRangeFa = $"{startFa} تا {endFa}",
            RoomId = selectedRoom?.Id,
            RoomName = selectedRoom?.Name,
            TeacherAvailabilityId = availabilityId,
            Status = status,
            StatusLabel = statusLabel,
            IsSelectable = isSelectable,
            IsCurrentStudentBooking = isCurrentStudentBooking
        };
    }

    private static List<EffectiveAvailabilityWindow> SubtractUnavailableRanges(
        List<EffectiveAvailabilityWindow> baseWindows,
        List<(TimeOnly Start, TimeOnly End)> unavailabilities)
    {
        if (unavailabilities.Count == 0 || baseWindows.Count == 0)
            return baseWindows;

        var current = baseWindows;
        foreach (var (uStart, uEnd) in unavailabilities)
        {
            var next = new List<EffectiveAvailabilityWindow>();
            foreach (var win in current)
            {
                if (uEnd <= win.StartTime || uStart >= win.EndTime)
                {
                    next.Add(win);
                    continue;
                }

                if (uStart > win.StartTime)
                    next.Add(win with { EndTime = uStart });

                if (uEnd < win.EndTime)
                    next.Add(win with { StartTime = uEnd });
            }

            current = next;
        }

        return current;
    }

    private async Task<string?> GetExistingUpcomingBookingSummaryAsync(
        int studentId,
        int? enrollmentId,
        DateOnly todayIran,
        CancellationToken ct)
    {
        var query = _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.StudentId == studentId
                        && s.SessionDate >= todayIran
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus == AttendanceStatus.Pending);

        if (enrollmentId.HasValue)
            query = query.Where(s => s.EnrollmentId == enrollmentId.Value);

        var session = await query
            .OrderBy(s => s.SessionDate)
            .ThenBy(s => s.StartTime)
            .FirstOrDefaultAsync(ct);

        if (session is null)
            return null;

        var jalaliLong = _jalali.ToJalali(session.SessionDate).LongFormattedPersian;
        return $"{jalaliLong} — ساعت {_jalali.FormatTime(session.StartTime)} تا {_jalali.FormatTime(session.EndTime)}";
    }

    private (int Year, int Month) ClampTargetJalaliMonth(int currentYear, int currentMonth, int requestedYear,
        int requestedMonth)
    {
        if (requestedMonth is < 1 or > 12 || requestedYear < 1300 || requestedYear > 1500)
            return (currentYear, currentMonth);

        var diff = ((requestedYear - currentYear) * 12) + (requestedMonth - currentMonth);
        if (diff < 0)
            return (currentYear, currentMonth);

        if (diff > MaxBookingMonthsAhead)
            return _jalali.AddPersianMonths(currentYear, currentMonth, MaxBookingMonthsAhead);

        return (requestedYear, requestedMonth);
    }

    private static bool IsPostgresConflictOrSerializationError(Exception ex, out string sqlState,
        out string? constraintName)
    {
        sqlState = string.Empty;
        constraintName = null;

        Exception? cur = ex;
        while (cur is not null)
        {
            if (cur is PostgresException pgEx)
            {
                sqlState = pgEx.SqlState;
                constraintName = pgEx.ConstraintName;
                return pgEx.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.SerializationFailure;
            }

            cur = cur.InnerException;
        }

        return false;
    }
}
