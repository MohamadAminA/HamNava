using System.Data;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public partial class SchedulingService
{
    private const int ProjectedBaseDayNumber = 737425; // 2020-01-01

    public static int EncodeProjectedSessionId(int weeklyScheduleId, DateOnly date)
    {
        var dayOffset = date.DayNumber - ProjectedBaseDayNumber;
        return -((weeklyScheduleId * 100000) + dayOffset);
    }

    public static bool TryDecodeProjectedSessionId(int encodedId, out int weeklyScheduleId, out DateOnly date)
    {
        weeklyScheduleId = 0;
        date = default;
        if (encodedId >= 0)
            return false;

        var abs = -encodedId;
        var dayOffset = abs % 100000;
        weeklyScheduleId = abs / 100000;
        if (weeklyScheduleId <= 0)
            return false;

        date = DateOnly.FromDayNumber(ProjectedBaseDayNumber + dayOffset);
        return true;
    }

    internal static async Task<HashSet<(int WeeklyScheduleId, DateOnly Date)>> GetRescheduledWeeklyOccurrenceKeysAsync(
        Persistence.HamNavaDbContext db,
        IReadOnlyCollection<int> weeklyScheduleIds,
        DateOnly rangeStart,
        DateOnly rangeEnd,
        CancellationToken ct = default)
    {
        if (weeklyScheduleIds.Count == 0)
            return [];

        var movedPairs = await db.SchedulingHistories
            .AsNoTracking()
            .Where(h => h.PreviousDate.HasValue
                        && h.PreviousDate.Value >= rangeStart
                        && h.PreviousDate.Value <= rangeEnd
                        && h.ClassSession.WeeklyScheduleId.HasValue
                        && weeklyScheduleIds.Contains(h.ClassSession.WeeklyScheduleId.Value)
                        && h.ClassSession.SessionDate != h.PreviousDate.Value)
            .Select(h => new
            {
                WeeklyScheduleId = h.ClassSession.WeeklyScheduleId!.Value,
                Date = h.PreviousDate!.Value
            })
            .ToListAsync(ct);

        return movedPairs.Select(x => (x.WeeklyScheduleId, x.Date)).ToHashSet();
    }

    public async Task<WeeklySelectTimeWeekResponseDto> GetStudentWeeklySelectTimeAsync(
        int studentId,
        string? jalaliDate = null,
        CancellationToken ct = default)
    {
        var nowIran = _jalali.NowIran();
        var today = DateOnly.FromDateTime(nowIran.DateTime);
        var currentTime = TimeOnly.FromDateTime(nowIran.DateTime);
        var currentWeekStart = _jalali.GetStartOfPersianWeek(today);

        var enrollment = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId && e.IsActive && e.Teacher.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        if (enrollment is null)
        {
            return new WeeklySelectTimeWeekResponseDto(
                false, false, null, null, null, null, 0, null,
                string.Empty,
                _jalali.FormatJalaliDate(today, persianDigits: false),
                _jalali.FormatJalaliDate(today, persianDigits: false),
                _jalali.FormatJalaliDate(currentWeekStart, persianDigits: false),
                _jalali.FormatJalaliDate(currentWeekStart.AddDays(7), persianDigits: false),
                false,
                []);
        }

        var existingSchedule = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Include(ws => ws.Teacher)
            .Include(ws => ws.Instrument)
            .Include(ws => ws.Room)
            .Where(ws => ws.StudentId == studentId && ws.EnrollmentId == enrollment.Id && ws.IsActive)
            .OrderByDescending(ws => ws.CreatedAt)
            .FirstOrDefaultAsync(ct);

        ActiveWeeklyScheduleDto? activeScheduleDto = existingSchedule is null
            ? null
            : new ActiveWeeklyScheduleDto(
                existingSchedule.Id,
                existingSchedule.TeacherId,
                existingSchedule.Teacher.FullName,
                existingSchedule.Instrument.Name,
                existingSchedule.DayOfWeek,
                _jalali.GetPersianDayOfWeekName(existingSchedule.DayOfWeek),
                existingSchedule.StartTime,
                existingSchedule.EndTime,
                existingSchedule.DurationMinutes,
                existingSchedule.StartDate,
                _jalali.FormatJalaliDate(existingSchedule.StartDate),
                existingSchedule.Room?.Name);

        var anchor = _jalali.TryParseJalali(jalaliDate, out var parsed) ? parsed : today;
        var weekStart = _jalali.GetStartOfPersianWeek(anchor);
        if (weekStart < currentWeekStart)
            weekStart = currentWeekStart;

        var weekThursday = weekStart.AddDays(5);
        var jStart = _jalali.ToJalali(weekStart);
        var jEnd = _jalali.ToJalali(weekThursday);
        var weekTitle =
            $"هفته {PersianTextHelper.ToPersianDigits(jStart.Day)} {jStart.MonthName} تا {PersianTextHelper.ToPersianDigits(jEnd.Day)} {jEnd.MonthName} {PersianTextHelper.ToPersianDigits(jEnd.Year)}";

        var otherWeeklySchedules = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Where(ws => ws.IsActive
                         && ws.Id != (existingSchedule != null ? existingSchedule.Id : 0)
                         && (ws.TeacherId == enrollment.TeacherId || ws.StudentId == studentId))
            .ToListAsync(ct);

        var futureBookedSessions = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.SessionDate >= today
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                        && (s.TeacherId == enrollment.TeacherId || s.StudentId == studentId))
            .ToListAsync(ct);

        var days = new List<WeeklySelectTimeDayDto>();

        // Only Saturday (0) through Thursday (5) — Friday is excluded
        for (var i = 0; i < 6; i++)
        {
            var d = weekStart.AddDays(i);
            var jd = _jalali.ToJalali(d);
            var isPast = d < today;

            if (isPast)
            {
                days.Add(new WeeklySelectTimeDayDto(
                    d,
                    jd.Formatted,
                    jd.FormattedPersianDigits,
                    PersianTextHelper.ToPersianDigits(jd.Day),
                    jd.DayOfWeekName,
                    jd.MonthName,
                    false,
                    true,
                    false,
                    "تاریخ گذشته",
                    []));
                continue;
            }

            var sliceDuration = enrollment.EnrollmentPlanId.HasValue && enrollment.DurationMinutes > 0
                ? enrollment.DurationMinutes
                : (int?)null;

            var rawSlots = await _availability.GenerateBookableSlotsAsync(
                enrollment.TeacherId,
                d,
                enrollment.InstrumentId,
                null,
                includeBooked: true,
                ct,
                sliceDuration);

            var validSlots = new List<WeeklySelectTimeSlotDto>();
            foreach (var slot in rawSlots)
            {
                if (d == today && slot.StartTime <= currentTime)
                    continue;

                // Allow the slot if it's currently only occupied by this student's own schedule that will be replaced
                var occupiedByOtherWeekly = otherWeeklySchedules.Any(ws =>
                    ws.DayOfWeek == d.DayOfWeek
                    && ws.StartTime < slot.EndTime
                    && ws.EndTime > slot.StartTime);

                if (occupiedByOtherWeekly)
                    continue;

                var occupiedByFutureSession = futureBookedSessions.Any(s =>
                    s.SessionDate >= d
                    && s.SessionDate.DayOfWeek == d.DayOfWeek
                    && s.StartTime < slot.EndTime
                    && s.EndTime > slot.StartTime);

                if (occupiedByFutureSession)
                    continue;

                if (slot.IsBooked && existingSchedule is null)
                    continue;

                if (slot.IsBooked && existingSchedule is not null)
                {
                    var isSameOwnSlot = existingSchedule.DayOfWeek == d.DayOfWeek
                                        && existingSchedule.StartTime < slot.EndTime
                                        && existingSchedule.EndTime > slot.StartTime;
                    if (!isSameOwnSlot)
                        continue;
                }

                validSlots.Add(new WeeklySelectTimeSlotDto(
                    slot.TeacherId,
                    slot.TeacherName,
                    slot.StartTime,
                    slot.EndTime,
                    _jalali.FormatTime(slot.StartTime),
                    _jalali.FormatTime(slot.EndTime),
                    slot.DurationMinutes,
                    slot.RoomId,
                    slot.RoomName,
                    slot.TeacherAvailabilityId));
            }

            days.Add(new WeeklySelectTimeDayDto(
                d,
                jd.Formatted,
                jd.FormattedPersianDigits,
                PersianTextHelper.ToPersianDigits(jd.Day),
                jd.DayOfWeekName,
                jd.MonthName,
                d == today,
                false,
                validSlots.Count > 0,
                validSlots.Count == 0 ? "بدون ظرفیت" : null,
                validSlots));
        }

        var totalAmount = enrollment.TotalAmount > 0
            ? enrollment.TotalAmount
            : enrollment.SessionFee * enrollment.TotalSessions;
        var effectiveDur = enrollment.DurationMinutes > 0 ? enrollment.DurationMinutes : 20;
        var planName = !string.IsNullOrWhiteSpace(enrollment.PlanNameSnapshot)
            ? enrollment.PlanNameSnapshot
            : $"{JalaliDateService.ToPersianDigits(effectiveDur)} دقیقه‌ای";
        var paymentLabel = enrollment.PaymentType == EnrollmentPaymentType.Upfront
            ? "پرداخت یکجا (تخفیف‌دار)"
            : "پرداخت عادی";

        return new WeeklySelectTimeWeekResponseDto(
            true,
            true,
            enrollment.TeacherId,
            enrollment.Teacher.FullName,
            enrollment.InstrumentId,
            enrollment.Instrument.Name,
            enrollment.RemainingSessions,
            activeScheduleDto,
            weekTitle,
            _jalali.FormatJalaliDate(weekStart, persianDigits: false),
            _jalali.FormatJalaliDate(today, persianDigits: false),
            _jalali.FormatJalaliDate(weekStart.AddDays(-7), persianDigits: false),
            _jalali.FormatJalaliDate(weekStart.AddDays(7), persianDigits: false),
            weekStart > currentWeekStart,
            days,
            planName,
            effectiveDur,
            enrollment.SessionFee,
            paymentLabel,
            totalAmount,
            enrollment.PaidAmount);
    }

    public async Task<ServiceResult> RegisterStudentWeeklyScheduleAsync(
        int studentId,
        DateOnly startDate,
        TimeOnly startTime,
        int? preferredRoomId = null,
        CancellationToken ct = default)
    {
        var nowIran = _jalali.NowIran();
        var today = DateOnly.FromDateTime(nowIran.DateTime);
        var currentTime = TimeOnly.FromDateTime(nowIran.DateTime);

        if (startDate < today || (startDate == today && startTime <= currentTime))
            return new ServiceResult(false, "تاریخ و ساعت شروع برنامه هفتگی نمی‌تواند در گذشته باشد.");

        if (startDate.DayOfWeek == DayOfWeek.Friday)
            return new ServiceResult(false, "برنامه کلاس هفتگی در روز جمعه قابل ثبت نیست.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var enrollment = await _db.StudentEnrollments
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId && e.IsActive && e.Teacher.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        if (enrollment is null)
            return new ServiceResult(false, "ثبت‌نام فعالی با استاد برای شما یافت نشد.");

        var previousSchedules = await _db.StudentWeeklySchedules
            .Where(ws => ws.StudentId == studentId && ws.EnrollmentId == enrollment.Id && ws.IsActive)
            .ToListAsync(ct);

        var previousIds = previousSchedules.Select(p => p.Id).ToHashSet();

        // Recompute real availability on startDate
        var sliceDuration = enrollment.EnrollmentPlanId.HasValue && enrollment.DurationMinutes > 0
            ? enrollment.DurationMinutes
            : (int?)null;
        var rawSlots = await _availability.GenerateBookableSlotsAsync(
            enrollment.TeacherId, startDate, enrollment.InstrumentId, null, includeBooked: true, ct, sliceDuration);

        var targetSlot = rawSlots.FirstOrDefault(s => s.StartTime == startTime);
        if (targetSlot is null)
            return new ServiceResult(false, "زمان انتخاب‌شده در برنامه آزاد فعلی استاد موجود نیست.");

        var endTime = targetSlot.EndTime;
        var roomId = preferredRoomId ?? targetSlot.RoomId;

        // 1. Check teacher recurring schedules (excluding the student's replaced schedule)
        var teacherWeeklyConflict = await _db.StudentWeeklySchedules.AnyAsync(ws =>
            ws.IsActive
            && !previousIds.Contains(ws.Id)
            && ws.TeacherId == enrollment.TeacherId
            && ws.DayOfWeek == startDate.DayOfWeek
            && ws.StartTime < endTime
            && ws.EndTime > startTime, ct);

        if (teacherWeeklyConflict)
            return new ServiceResult(false, "این زمان هفتگی با برنامه ثابت هنرجوی دیگری برای استاد تداخل دارد.");

        // 2. Check teacher future booked sessions on that weekday
        var teacherFutureCandidates = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.TeacherId == enrollment.TeacherId
                        && s.SessionDate >= startDate
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                        && s.StartTime < endTime
                        && s.EndTime > startTime)
            .ToListAsync(ct);

        if (teacherFutureCandidates.Any(s => s.SessionDate.DayOfWeek == startDate.DayOfWeek))
            return new ServiceResult(false, "این زمان با جلسات آتی استاد در هفته‌های پیشِ رو تداخل دارد.");

        // 3. Check student recurring schedules & future sessions
        var studentWeeklyConflict = await _db.StudentWeeklySchedules.AnyAsync(ws =>
            ws.IsActive
            && !previousIds.Contains(ws.Id)
            && ws.StudentId == studentId
            && ws.DayOfWeek == startDate.DayOfWeek
            && ws.StartTime < endTime
            && ws.EndTime > startTime, ct);

        if (studentWeeklyConflict)
            return new ServiceResult(false, "شما در این روز و ساعت برنامه هفتگی دیگری دارید.");

        var studentFutureCandidates = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.StudentId == studentId
                        && s.SessionDate >= startDate
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                        && s.StartTime < endTime
                        && s.EndTime > startTime)
            .ToListAsync(ct);

        if (studentFutureCandidates.Any(s => s.SessionDate.DayOfWeek == startDate.DayOfWeek))
            return new ServiceResult(false, "شما در این روز و ساعت کلاس هم‌زمان دیگری دارید.");

        // 4. Room validation against both sessions & weekly schedules
        if (roomId.HasValue)
        {
            var room = await _db.Rooms.AsNoTracking()
                .Include(r => r.RoomInstruments)
                .FirstOrDefaultAsync(r => r.Id == roomId.Value && r.IsActive, ct);

            if (room is null)
                return new ServiceResult(false, "اتاق انتخاب‌شده یافت نشد یا غیرفعال است.");

            if (room.RoomInstruments.Count > 0 &&
                !room.RoomInstruments.Any(ri => ri.InstrumentId == enrollment.InstrumentId))
                return new ServiceResult(false, $"اتاق «{room.Name}» با ساز انتخاب‌شده سازگار نیست.");

            var weeklyRoomCount = await _db.StudentWeeklySchedules.CountAsync(ws =>
                ws.IsActive
                && !previousIds.Contains(ws.Id)
                && ws.RoomId == room.Id
                && ws.DayOfWeek == startDate.DayOfWeek
                && ws.StartTime < endTime
                && ws.EndTime > startTime, ct);

            if (weeklyRoomCount >= room.Capacity)
                return new ServiceResult(false, $"ظرفیت اتاق «{room.Name}» در این روز و ساعت تکمیل است.");
        }

        var nowUtc = DateTimeOffset.UtcNow;
        foreach (var prev in previousSchedules)
        {
            prev.IsActive = false;
            prev.EndDate = startDate.AddDays(-1);
            prev.UpdatedAt = nowUtc;
        }

        var schedule = new StudentWeeklySchedule
        {
            StudentId = studentId,
            TeacherId = enrollment.TeacherId,
            InstrumentId = enrollment.InstrumentId,
            EnrollmentId = enrollment.Id,
            RoomId = roomId,
            TeacherAvailabilityId = targetSlot.TeacherAvailabilityId,
            DayOfWeek = startDate.DayOfWeek,
            StartTime = startTime,
            EndTime = endTime,
            DurationMinutes = targetSlot.DurationMinutes,
            StartDate = startDate,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        _db.StudentWeeklySchedules.Add(schedule);
        await _db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        var dayName = _jalali.GetPersianDayOfWeekName(startDate.DayOfWeek);
        await _nav.LogAuditAsync(studentId, UserRole.Student, "RegisterWeeklySchedule", nameof(StudentWeeklySchedule),
            schedule.Id.ToString(),
            $"Teacher={enrollment.TeacherId}, Day={startDate.DayOfWeek}, {startTime}-{endTime}, StartDate={startDate}",
            null, ct);

        await _nav.NotifyUserAsync(
            enrollment.TeacherId,
            "ثبت برنامه هفتگی جدید هنرجو",
            $"برنامه هفتگی ثابت برای {enrollment.Instrument.Name} هر هفته {dayName} ساعت {_jalali.FormatTime(startTime)} (از {_jalali.FormatJalaliDate(startDate)}) ثبت شد.",
            "Scheduling",
            "/Calendar",
            ct);

        return new ServiceResult(
            true,
            $"برنامه هفتگی کلاس شما برای هر {dayName} ساعت {_jalali.FormatTime(startTime)} (شروع از {_jalali.FormatJalaliDate(startDate)}) با موفقیت ثبت شد.",
            schedule.Id);
    }

    public async Task<ClassSession?> EnsureWeeklyOccurrenceSessionAsync(
        int weeklyScheduleId,
        DateOnly sessionDate,
        CancellationToken ct = default)
    {
        var ws = await _db.StudentWeeklySchedules
            .Include(x => x.Enrollment)
            .FirstOrDefaultAsync(x => x.Id == weeklyScheduleId && x.IsActive, ct);

        if (ws is null || ws.DayOfWeek != sessionDate.DayOfWeek || sessionDate < ws.StartDate ||
            (ws.EndDate.HasValue && sessionDate > ws.EndDate.Value))
            return null;

        var existing = await _db.ClassSessions.FirstOrDefaultAsync(s =>
            (s.WeeklyScheduleId == ws.Id && s.SessionDate == sessionDate)
            || (s.StudentId == ws.StudentId && s.TeacherId == ws.TeacherId && s.SessionDate == sessionDate &&
                s.StartTime == ws.StartTime), ct);

        if (existing is not null)
            return existing;

        var now = DateTimeOffset.UtcNow;
        var resolvedFee = ws.Enrollment?.SessionFee > 0
            ? ws.Enrollment.SessionFee
            : await _pricing.GetFallbackSessionFeeAsync(ws.TeacherId, ct);
        var session = new ClassSession
        {
            TeacherId = ws.TeacherId,
            StudentId = ws.StudentId,
            EnrollmentId = ws.EnrollmentId,
            RoomId = ws.RoomId,
            InstrumentId = ws.InstrumentId,
            TeacherAvailabilityId = ws.TeacherAvailabilityId,
            WeeklyScheduleId = ws.Id,
            SessionDate = sessionDate,
            StartTime = ws.StartTime,
            EndTime = ws.EndTime,
            DurationMinutes = ws.DurationMinutes,
            SessionType = SessionType.Regular,
            BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending,
            SessionFee = resolvedFee,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.ClassSessions.Add(session);
        await _db.SaveChangesAsync(ct);
        return session;
    }

    private CalendarSessionDto MapProjectedWeeklyToDto(StudentWeeklySchedule ws, DateOnly date, int currentUserId,
        UserRole currentRole)
    {
        var canManage = currentRole == UserRole.Admin ||
                        (currentRole == UserRole.Teacher && ws.TeacherId == currentUserId);
        return new CalendarSessionDto(
            EncodeProjectedSessionId(ws.Id, date),
            ws.TeacherId,
            ws.Teacher.FullName,
            ws.StudentId,
            ws.Student.FullName,
            ws.EnrollmentId,
            ws.RoomId,
            ws.Room?.Name,
            ws.InstrumentId,
            ws.Instrument.Name,
            date,
            _jalali.FormatJalaliDate(date),
            _jalali.GetPersianDayOfWeekName(date.DayOfWeek),
            ws.StartTime,
            ws.EndTime,
            ws.DurationMinutes,
            SessionType.Regular,
            GetSessionTypeLabel(SessionType.Regular),
            SessionBookingStatus.Booked,
            GetBookingStatusLabel(SessionBookingStatus.Booked),
            AttendanceStatus.Pending,
            GetAttendanceStatusLabel(AttendanceStatus.Pending),
            null,
            null,
            _jalali.FormatJalaliDateTime(ws.UpdatedAt),
            canManage,
            canManage);
    }

    private static readonly DayOfWeek[] InstituteWeekdays =
    [
        DayOfWeek.Saturday,
        DayOfWeek.Sunday,
        DayOfWeek.Monday,
        DayOfWeek.Tuesday,
        DayOfWeek.Wednesday,
        DayOfWeek.Thursday
    ];

    public async Task<CalendarWeeklyBoardDto> GetWeeklyCalendarBoardAsync(
        int currentUserId,
        UserRole currentRole,
        int? teacherId = null,
        int? studentId = null,
        int? instrumentId = null,
        CancellationToken ct = default)
    {
        var availQuery = _db.TeacherAvailabilities
            .AsNoTracking()
            .Include(a => a.Teacher)
            .Include(a => a.Room)
            .Where(a => a.DayOfWeek != DayOfWeek.Friday && a.Teacher.IsActive);

        availQuery = currentRole switch
        {
            UserRole.Admin => teacherId.HasValue ? availQuery.Where(a => a.TeacherId == teacherId.Value) : availQuery,
            UserRole.Teacher => availQuery.Where(a => a.TeacherId == currentUserId),
            UserRole.Student => availQuery.Where(a => a.IsActive),
            _ => availQuery.Where(_ => false)
        };

        var availabilities = await availQuery
            .OrderBy(a => a.StartTime)
            .ThenBy(a => a.Teacher.FirstName)
            .ThenBy(a => a.Teacher.LastName)
            .ToListAsync(ct);

        var wsQuery = _db.StudentWeeklySchedules
            .AsNoTracking()
            .Include(ws => ws.Teacher)
            .Include(ws => ws.Student)
            .Include(ws => ws.Instrument)
            .Include(ws => ws.Room)
            .Include(ws => ws.Enrollment)
            .Where(ws => ws.IsActive
                         && ws.DayOfWeek != DayOfWeek.Friday
                         && ws.Student.IsActive
                         && ws.Teacher.IsActive
                         && (ws.Enrollment == null || ws.Enrollment.IsActive));

        wsQuery = currentRole switch
        {
            UserRole.Admin => teacherId.HasValue ? wsQuery.Where(ws => ws.TeacherId == teacherId.Value) : wsQuery,
            UserRole.Teacher => wsQuery.Where(ws => ws.TeacherId == currentUserId),
            UserRole.Student => wsQuery.Where(ws => ws.StudentId == currentUserId),
            _ => wsQuery.Where(_ => false)
        };

        if (studentId.HasValue && currentRole != UserRole.Student)
            wsQuery = wsQuery.Where(ws => ws.StudentId == studentId.Value);

        if (instrumentId.HasValue)
            wsQuery = wsQuery.Where(ws => ws.InstrumentId == instrumentId.Value);

        var schedules = await wsQuery
            .OrderBy(ws => ws.StartTime)
            .ToListAsync(ct);

        var wsIds = schedules.Select(s => s.Id).ToList();
        var latestStatuses = new Dictionary<int, AttendanceStatus>();
        if (wsIds.Count > 0)
        {
            var recentSessions = await _db.ClassSessions
                .AsNoTracking()
                .Where(s => s.WeeklyScheduleId.HasValue && wsIds.Contains(s.WeeklyScheduleId.Value))
                .OrderByDescending(s => s.SessionDate)
                .ThenByDescending(s => s.UpdatedAt)
                .Select(s => new { WeeklyScheduleId = s.WeeklyScheduleId!.Value, s.AttendanceStatus })
                .ToListAsync(ct);

            foreach (var item in recentSessions)
            {
                if (!latestStatuses.ContainsKey(item.WeeklyScheduleId))
                    latestStatuses[item.WeeklyScheduleId] = item.AttendanceStatus;
            }
        }

        var columns = new List<CalendarWeekdayColumnDto>(InstituteWeekdays.Length);

        foreach (var dow in InstituteWeekdays)
        {
            var dayAvails = availabilities.Where(a => a.DayOfWeek == dow).ToList();
            var dayLessons = schedules.Where(ws => ws.DayOfWeek == dow).ToList();

            var lessonsByAvailId = new Dictionary<int, List<CalendarWeeklyLessonDto>>();
            foreach (var av in dayAvails)
                lessonsByAvailId[av.Id] = [];

            var unmatched = new List<CalendarWeeklyLessonDto>();

            foreach (var ws in dayLessons)
            {
                var attStatus = latestStatuses.GetValueOrDefault(ws.Id, AttendanceStatus.Pending);
                var canManage = currentRole == UserRole.Admin ||
                                (currentRole == UserRole.Teacher && ws.TeacherId == currentUserId);
                var lessonDto = new CalendarWeeklyLessonDto(
                    ws.Id,
                    null,
                    ws.TeacherAvailabilityId,
                    ws.TeacherId,
                    ws.Teacher.FullName,
                    ws.StudentId,
                    ws.Student.FullName,
                    ws.InstrumentId,
                    ws.Instrument.Name,
                    ws.RoomId,
                    ws.Room?.Name,
                    ws.DayOfWeek,
                    _jalali.GetPersianDayOfWeekName(ws.DayOfWeek),
                    ws.StartTime,
                    ws.EndTime,
                    _jalali.FormatTime(ws.StartTime),
                    _jalali.FormatTime(ws.EndTime),
                    ws.DurationMinutes,
                    PersianTextHelper.ToPersianDigits(ws.DurationMinutes),
                    (int)attStatus,
                    GetAttendanceStatusLabel(attStatus),
                    canManage);

                TeacherAvailability? parent = null;
                if (lessonDto.TeacherAvailabilityId.HasValue)
                {
                    parent = dayAvails.FirstOrDefault(a =>
                        a.Id == lessonDto.TeacherAvailabilityId.Value
                        && a.StartTime <= lessonDto.StartTime
                        && a.EndTime >= lessonDto.EndTime);
                }

                parent ??= dayAvails
                    .Where(a => a.TeacherId == lessonDto.TeacherId && a.StartTime <= lessonDto.StartTime &&
                                a.EndTime >= lessonDto.EndTime)
                    .OrderByDescending(a => a.IsActive)
                    .FirstOrDefault();

                if (parent is not null)
                    lessonsByAvailId[parent.Id].Add(lessonDto);
                else
                    unmatched.Add(lessonDto);
            }

            var blockDtos = new List<CalendarAvailabilityBlockDto>();
            foreach (var av in dayAvails)
            {
                var blockLessons = lessonsByAvailId[av.Id].OrderBy(l => l.StartTime).ToList();
                if (currentRole == UserRole.Student && blockLessons.Count == 0)
                    continue;

                var blockDur = (int)(av.EndTime.ToTimeSpan() - av.StartTime.ToTimeSpan()).TotalMinutes;
                blockDtos.Add(new CalendarAvailabilityBlockDto(
                    av.Id,
                    av.TeacherId,
                    av.Teacher.FullName,
                    av.DayOfWeek,
                    _jalali.GetPersianDayOfWeekName(av.DayOfWeek),
                    av.StartTime,
                    av.EndTime,
                    _jalali.FormatTime(av.StartTime),
                    _jalali.FormatTime(av.EndTime),
                    blockDur,
                    PersianTextHelper.ToPersianDigits(blockDur),
                    av.RoomId,
                    av.Room?.Name,
                    av.IsActive,
                    blockLessons));
            }

            columns.Add(new CalendarWeekdayColumnDto(
                dow,
                _jalali.GetPersianDayOfWeekName(dow),
                blockDtos,
                unmatched));
        }

        return new CalendarWeeklyBoardDto(true, columns);
    }

    public async Task<ServiceResult> MoveWeeklyScheduleAsync(
        int actorUserId,
        UserRole actorRole,
        int weeklyScheduleId,
        DayOfWeek targetDayOfWeek,
        TimeOnly targetStartTime,
        int? targetRoomId,
        string? reason,
        CancellationToken ct = default,
        int? sessionId = null)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به جابه‌جایی برنامه هفتگی نیستید.");

        if (targetDayOfWeek == DayOfWeek.Friday)
            return new ServiceResult(false, "روز جمعه برای ثبت یا جابه‌جایی کلاس مجاز نیست.");

        if (weeklyScheduleId <= 0 && sessionId.HasValue && sessionId.Value > 0)
        {
            var sess = await _db.ClassSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == sessionId.Value, ct);
            if (sess is null)
                return new ServiceResult(false, "جلسه مورد نظر یافت نشد.");

            var todayIran = _jalali.TodayIran();
            var weekStart = _jalali.GetStartOfPersianWeek(sess.SessionDate >= todayIran ? sess.SessionDate : todayIran);
            var targetOffset = ((int)targetDayOfWeek + 1) % 7;
            var targetDate = weekStart.AddDays(targetOffset);
            if (targetDate < todayIran)
                targetDate = targetDate.AddDays(7);

            return await RescheduleSessionAsync(
                actorUserId, actorRole, sessionId.Value, targetDate, targetStartTime, targetRoomId, reason,
                requireTeacherAvailability: true, ct: ct);
        }

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var ws = await _db.StudentWeeklySchedules
            .Include(x => x.Enrollment)
            .Include(x => x.Student)
            .Include(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == weeklyScheduleId && x.IsActive, ct);

        if (ws is null)
            return new ServiceResult(false, "برنامه هفتگی مورد نظر یافت نشد یا غیرفعال است.");

        if (actorRole == UserRole.Teacher && ws.TeacherId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به جابه‌جایی برنامه‌های هنرجویان خودتان هستید.");

        if (ws.Enrollment is not null && !ws.Enrollment.IsActive)
            return new ServiceResult(false, "ثبت‌نام هنرجو غیرفعال است.");

        var targetEndTime = targetStartTime.AddMinutes(ws.DurationMinutes);
        if (targetEndTime <= targetStartTime)
            return new ServiceResult(false, "ساعت انتخاب‌شده نامعتبر است و از نیمه‌شب عبور می‌کند.");

        // 1. Validate destination falls within an active TeacherAvailability block of the same teacher
        var candidateBlocks = await _db.TeacherAvailabilities
            .AsNoTracking()
            .Where(a => a.TeacherId == ws.TeacherId
                        && a.DayOfWeek == targetDayOfWeek
                        && a.IsActive
                        && a.StartTime <= targetStartTime
                        && a.EndTime >= targetEndTime)
            .OrderBy(a => a.StartTime)
            .ToListAsync(ct);

        var matchingAvailability = targetRoomId.HasValue
            ? candidateBlocks.FirstOrDefault(a => a.RoomId == targetRoomId.Value) ?? candidateBlocks.FirstOrDefault()
            : candidateBlocks.FirstOrDefault();

        if (matchingAvailability is null)
            return new ServiceResult(false,
                "زمان انتخاب‌شده در بازه حضور فعال استاد قرار ندارد یا مدت کلاس در این بازه جا نمی‌گیرد.");

        var effectiveRoomId = targetRoomId ?? matchingAvailability.RoomId ?? ws.RoomId;
        var today = _jalali.TodayIran();

        // 2. Teacher recurring & future session conflict check
        var teacherWeeklyConflict = await _db.StudentWeeklySchedules.AnyAsync(other =>
            other.IsActive
            && other.Id != ws.Id
            && other.TeacherId == ws.TeacherId
            && other.DayOfWeek == targetDayOfWeek
            && other.StartTime < targetEndTime
            && other.EndTime > targetStartTime, ct);

        if (teacherWeeklyConflict)
            return new ServiceResult(false, "استاد در این روز و ساعت کلاس هفتگی دیگری دارد.");

        var teacherFutureSessions = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.TeacherId == ws.TeacherId
                        && s.WeeklyScheduleId != ws.Id
                        && s.SessionDate >= today
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                        && s.StartTime < targetEndTime
                        && s.EndTime > targetStartTime)
            .ToListAsync(ct);

        if (teacherFutureSessions.Any(s => s.SessionDate.DayOfWeek == targetDayOfWeek))
            return new ServiceResult(false, "استاد در این روز و ساعت جلسه ثبت‌شده دیگری دارد.");

        // 3. Student recurring & future session conflict check
        var studentWeeklyConflict = await _db.StudentWeeklySchedules.AnyAsync(other =>
            other.IsActive
            && other.Id != ws.Id
            && other.StudentId == ws.StudentId
            && other.DayOfWeek == targetDayOfWeek
            && other.StartTime < targetEndTime
            && other.EndTime > targetStartTime, ct);

        if (studentWeeklyConflict)
            return new ServiceResult(false, "هنرجو در این روز و ساعت برنامه هفتگی دیگری دارد.");

        var studentFutureSessions = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.StudentId == ws.StudentId
                        && s.WeeklyScheduleId != ws.Id
                        && s.SessionDate >= today
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                        && s.StartTime < targetEndTime
                        && s.EndTime > targetStartTime)
            .ToListAsync(ct);

        if (studentFutureSessions.Any(s => s.SessionDate.DayOfWeek == targetDayOfWeek))
            return new ServiceResult(false, "هنرجو در این روز و ساعت کلاس هم‌زمان دیگری دارد.");

        // 4. Room validation (existence, active, supported instrument, capacity)
        if (effectiveRoomId.HasValue)
        {
            var room = await _db.Rooms.AsNoTracking()
                .Include(r => r.RoomInstruments)
                .FirstOrDefaultAsync(r => r.Id == effectiveRoomId.Value && r.IsActive, ct);

            if (room is null)
                return new ServiceResult(false, "اتاق انتخاب‌شده یافت نشد یا غیرفعال است.");

            if (room.RoomInstruments.Count > 0 && !room.RoomInstruments.Any(ri => ri.InstrumentId == ws.InstrumentId))
                return new ServiceResult(false, $"اتاق «{room.Name}» با ساز این کلاس سازگار نیست.");

            var roomOccupancy = await _db.StudentWeeklySchedules.CountAsync(other =>
                other.IsActive
                && other.Id != ws.Id
                && other.RoomId == room.Id
                && other.DayOfWeek == targetDayOfWeek
                && other.StartTime < targetEndTime
                && other.EndTime > targetStartTime, ct);

            if (roomOccupancy >= room.Capacity)
                return new ServiceResult(false, $"ظرفیت اتاق «{room.Name}» در این روز و ساعت تکمیل است.");
        }

        var oldDayName = _jalali.GetPersianDayOfWeekName(ws.DayOfWeek);
        var oldTime = _jalali.FormatTime(ws.StartTime);
        var nowUtc = DateTimeOffset.UtcNow;

        ws.DayOfWeek = targetDayOfWeek;
        ws.StartTime = targetStartTime;
        ws.EndTime = targetEndTime;
        ws.RoomId = effectiveRoomId;
        ws.TeacherAvailabilityId = matchingAvailability.Id;
        ws.UpdatedAt = nowUtc;

        // Propagate to future Pending materialized sessions linked to this weekly schedule
        // (excluding sessions that were individually rescheduled or have active requests)
        var futurePendingSessions = await _db.ClassSessions
            .Where(s => s.WeeklyScheduleId == ws.Id
                        && s.SessionDate >= today
                        && s.AttendanceStatus == AttendanceStatus.Pending
                        && !s.SchedulingHistories.Any(h => h.ActionType == "Rescheduled")
                        && !s.StudentRequests.Any(r => r.Status == StudentRequestStatus.PendingReview))
            .ToListAsync(ct);

        foreach (var sess in futurePendingSessions)
        {
            var weekStart = _jalali.GetStartOfPersianWeek(sess.SessionDate);
            var targetOffset = ((int)targetDayOfWeek + 1) % 7;
            var shiftedDate = weekStart.AddDays(targetOffset);
            if (shiftedDate < today)
                shiftedDate = shiftedDate.AddDays(7);

            sess.SessionDate = shiftedDate;
            sess.StartTime = targetStartTime;
            sess.EndTime = targetEndTime;
            sess.RoomId = effectiveRoomId;
            sess.TeacherAvailabilityId = matchingAvailability.Id;
            sess.UpdatedAt = nowUtc;
        }

        await _db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        var newDayName = _jalali.GetPersianDayOfWeekName(targetDayOfWeek);
        var newTime = _jalali.FormatTime(targetStartTime);
        var newEndTime = _jalali.FormatTime(targetEndTime);

        await _nav.LogAuditAsync(actorUserId, actorRole, "MoveWeeklySchedule", nameof(StudentWeeklySchedule),
            ws.Id.ToString(),
            $"From {oldDayName} {oldTime} -> To {newDayName} {newTime}-{newEndTime}. Reason={reason}", null, ct);

        await _nav.NotifyUserAsync(
            ws.StudentId,
            "تغییر برنامه هفتگی کلاس",
            $"برنامه هفتگی کلاس شما از {oldDayName} ساعت {oldTime} به {newDayName} ساعت {newTime} تا {newEndTime} منتقل شد.",
            "Scheduling",
            "/Calendar",
            ct);

        return new ServiceResult(
            true,
            $"برنامه هفتگی {ws.Student.FullName} به {newDayName} ساعت {newTime} تا {newEndTime} منتقل شد.");
    }
}
