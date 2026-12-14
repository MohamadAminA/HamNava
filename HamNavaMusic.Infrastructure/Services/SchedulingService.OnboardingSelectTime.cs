using System.Data;
using System.Globalization;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public partial class SchedulingService
{
    public async Task<SelectClassTimeWeeklyViewModel> BuildOnboardingWeeklySelectTimeAsync(
        int studentId,
        CancellationToken ct = default)
    {
        var nowIran = _jalali.NowIran();
        var todayIran = DateOnly.FromDateTime(nowIran.DateTime);
        var currentTimeIran = TimeOnly.FromDateTime(nowIran.DateTime);

        var (hasInstrument, instrumentId, instrumentName, activeEnrollment, _) =
            await ResolveOnboardingInstrumentAsync(studentId, ct);

        if (!hasInstrument || !instrumentId.HasValue)
        {
            return new SelectClassTimeWeeklyViewModel
            {
                HasSelectedInstrument = false
            };
        }

        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var slotMinutes = activeEnrollment is not null && activeEnrollment.EnrollmentPlanId.HasValue && activeEnrollment.DurationMinutes > 0
            ? activeEnrollment.DurationMinutes
            : StudentBookingSlotMinutes;

        var qualifiedTeachers = await _db.TeacherInstruments
            .AsNoTracking()
            .Where(ti => ti.InstrumentId == instrumentId.Value
                         && ti.Teacher.Role == UserRole.Teacher
                         && ti.Teacher.IsActive)
            .Select(ti => new
            {
                ti.TeacherId,
                FullName = (ti.Teacher.FirstName + " " + ti.Teacher.LastName).Trim(),
                ti.Teacher.ProfileImagePath
            })
            .Distinct()
            .OrderBy(t => t.FullName)
            .ToListAsync(ct);

        var teacherIds = qualifiedTeachers.Select(t => t.TeacherId).ToList();
        var currentSchedule = activeEnrollment is not null
            ? await _db.StudentWeeklySchedules
                .AsNoTracking()
                .Include(ws => ws.Teacher)
                .Where(ws => ws.StudentId == studentId && ws.EnrollmentId == activeEnrollment.Id && ws.IsActive)
                .OrderByDescending(ws => ws.CreatedAt)
                .FirstOrDefaultAsync(ct)
            : null;

        var freeSlotsMap = teacherIds.Count > 0
            ? await ComputeOnboardingFreeSlotsAsync(
                studentId,
                instrumentId.Value,
                teacherIds,
                slotMinutes,
                todayIran,
                currentTimeIran,
                currentSchedule?.Id,
                ct)
            : new Dictionary<(DayOfWeek DayOfWeek, int TeacherId), List<OnboardingFreeSlotViewModel>>();

        var weekdays = new List<OnboardingWeekdayColumnViewModel>(InstituteWeekdays.Length);
        var teachersWithSlots = new HashSet<int>();

        foreach (var dow in InstituteWeekdays)
        {
            var teacherGroups = new List<OnboardingTeacherDayGroupViewModel>();
            foreach (var teacher in qualifiedTeachers)
            {
                if (!freeSlotsMap.TryGetValue((dow, teacher.TeacherId), out var slots) || slots.Count == 0)
                    continue;

                teachersWithSlots.Add(teacher.TeacherId);
                foreach (var s in slots)
                {
                    s.TeacherName = teacher.FullName;
                    s.DayOfWeekName = _jalali.GetPersianDayOfWeekName(dow);
                    if (currentSchedule is not null
                        && currentSchedule.TeacherId == teacher.TeacherId
                        && currentSchedule.DayOfWeek == dow
                        && currentSchedule.StartTime == TimeOnly.ParseExact(s.StartTime, "HH:mm", CultureInfo.InvariantCulture))
                    {
                        s.IsCurrentSelection = true;
                    }
                }

                teacherGroups.Add(new OnboardingTeacherDayGroupViewModel
                {
                    TeacherId = teacher.TeacherId,
                    TeacherName = teacher.FullName,
                    TeacherImagePath = teacher.ProfileImagePath,
                    Slots = slots
                });
            }

            weekdays.Add(new OnboardingWeekdayColumnViewModel
            {
                DayOfWeek = dow,
                DayOfWeekName = _jalali.GetPersianDayOfWeekName(dow),
                TeacherGroups = teacherGroups
            });
        }

        var teacherFilters = qualifiedTeachers
            .Where(t => teachersWithSlots.Contains(t.TeacherId))
            .Select(t => new OnboardingTeacherFilterOptionViewModel
            {
                TeacherId = t.TeacherId,
                TeacherName = t.FullName
            })
            .ToList();

        var currentScheduleVm = currentSchedule is null
            ? null
            : new OnboardingCurrentScheduleViewModel
            {
                TeacherId = currentSchedule.TeacherId,
                TeacherName = currentSchedule.Teacher.FullName,
                DayOfWeek = currentSchedule.DayOfWeek,
                DayOfWeekName = _jalali.GetPersianDayOfWeekName(currentSchedule.DayOfWeek),
                TimeRangeFa = $"{_jalali.FormatTime(currentSchedule.StartTime)} تا {_jalali.FormatTime(currentSchedule.EndTime)}"
            };

        return new SelectClassTimeWeeklyViewModel
        {
            HasSelectedInstrument = true,
            InstrumentId = instrumentId.Value,
            InstrumentName = instrumentName,
            SlotDurationMinutes = slotMinutes,
            FreeSessionsCount = Math.Max(0, setting.NewStudentFreeSessionsCount),
            HasActiveEnrollment = activeEnrollment is not null,
            SelectedTeacherId = currentSchedule?.TeacherId,
            SelectedDayOfWeek = currentSchedule?.DayOfWeek,
            SelectedStartTime = currentSchedule?.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            CurrentSchedule = currentScheduleVm,
            Teachers = teacherFilters,
            Weekdays = weekdays
        };
    }

    public async Task<ServiceResult> BookOnboardingWeeklyClassTimeAsync(
        int studentId,
        int teacherId,
        DayOfWeek dayOfWeek,
        TimeOnly startTime,
        int? roomId = null,
        CancellationToken ct = default)
    {
        if (dayOfWeek == DayOfWeek.Friday)
            return new ServiceResult(false, "برنامه کلاس هفتگی در روز جمعه قابل ثبت نیست.");

        var nowIran = _jalali.NowIran();
        var todayIran = DateOnly.FromDateTime(nowIran.DateTime);
        var currentTimeIran = TimeOnly.FromDateTime(nowIran.DateTime);

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var (hasInstrument, instrumentId, instrumentName, activeEnrollmentSnapshot, _) =
            await ResolveOnboardingInstrumentAsync(studentId, ct);

        if (!hasInstrument || !instrumentId.HasValue)
            return new ServiceResult(false, "لطفاً ابتدا ساز مورد نظر خود را انتخاب کنید.");

        var teacher = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher && u.IsActive, ct);

        if (teacher is null)
            return new ServiceResult(false, "مدرس انتخاب‌شده یافت نشد یا غیرفعال است.");

        var teachesInstrument = await _db.TeacherInstruments
            .AnyAsync(ti => ti.TeacherId == teacherId && ti.InstrumentId == instrumentId.Value, ct);
        if (!teachesInstrument)
            return new ServiceResult(false, "مدرس انتخاب‌شده ساز مورد نظر شما را تدریس نمی‌کند.");

        var activeEnrollment = activeEnrollmentSnapshot is not null
            ? await _db.StudentEnrollments
                .Include(e => e.Teacher)
                .Include(e => e.Instrument)
                .FirstOrDefaultAsync(e => e.Id == activeEnrollmentSnapshot.Id, ct)
            : null;

        var slotMinutes = activeEnrollment is not null && activeEnrollment.EnrollmentPlanId.HasValue && activeEnrollment.DurationMinutes > 0
            ? activeEnrollment.DurationMinutes
            : StudentBookingSlotMinutes;

        var endTime = startTime.AddMinutes(slotMinutes);
        if (endTime <= startTime)
            return new ServiceResult(false, "ساعت انتخاب‌شده نامعتبر است.");

        var previousSchedules = activeEnrollment is not null
            ? await _db.StudentWeeklySchedules
                .Where(ws => ws.StudentId == studentId && ws.EnrollmentId == activeEnrollment.Id && ws.IsActive)
                .ToListAsync(ct)
            : [];

        var replaceableScheduleId = previousSchedules.Count == 1 ? previousSchedules[0].Id : (int?)null;

        var freeSlotsMap = await ComputeOnboardingFreeSlotsAsync(
            studentId,
            instrumentId.Value,
            [teacherId],
            slotMinutes,
            todayIran,
            currentTimeIran,
            replaceableScheduleId,
            ct);

        freeSlotsMap.TryGetValue((dayOfWeek, teacherId), out var daySlots);
        var startIso = startTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        var matchedSlot = daySlots?.FirstOrDefault(s =>
            s.StartTime == startIso && (!roomId.HasValue || s.RoomId == roomId.Value))
            ?? daySlots?.FirstOrDefault(s => s.StartTime == startIso);

        if (matchedSlot is null)
            return new ServiceResult(false, "این زمان دیگر آزاد نیست یا با برنامه دیگری تداخل دارد. لطفاً زمان دیگری انتخاب کنید.");

        var startDate = todayIran;
        while (startDate.DayOfWeek != dayOfWeek)
            startDate = startDate.AddDays(1);
        if (startDate == todayIran && startTime <= currentTimeIran)
            startDate = startDate.AddDays(7);

        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var nowUtc = DateTimeOffset.UtcNow;

        var isScheduleChange = previousSchedules.Count > 0;
        var previousTeacherId = activeEnrollment?.TeacherId;

        if (activeEnrollment is null)
        {
            var anyPriorEnrollment = await _db.StudentEnrollments.AnyAsync(e => e.StudentId == studentId, ct);
            var freeSessions = !anyPriorEnrollment ? Math.Max(0, setting.NewStudentFreeSessionsCount) : 0;
            var twentyMinPlan = await _db.EnrollmentPlans
                .AsNoTracking()
                .Where(p => !p.IsDeleted && p.IsActive && p.DurationMinutes == StudentBookingSlotMinutes)
                .OrderBy(p => p.DisplayOrder)
                .FirstOrDefaultAsync(ct);

            activeEnrollment = new StudentEnrollment
            {
                StudentId = studentId,
                TeacherId = teacherId,
                InstrumentId = instrumentId.Value,
                EnrollmentPlanId = twentyMinPlan?.Id,
                PlanNameSnapshot = freeSessions > 0
                    ? "جلسه ۲۰ دقیقه‌ای (رایگان)"
                    : (twentyMinPlan?.Name ?? "جلسه ۲۰ دقیقه‌ای"),
                DurationMinutes = StudentBookingSlotMinutes,
                PaymentType = EnrollmentPaymentType.Standard,
                PeriodMonths = 1,
                TotalSessions = freeSessions,
                RemainingSessions = freeSessions,
                StandardPricePerSessionSnapshot = 0m,
                DiscountedPricePerSessionSnapshot = 0m,
                SessionFee = 0m,
                TotalAmount = 0m,
                DiscountAmount = 0m,
                PaidAmount = 0m,
                MaxAuthorizedAbsences = setting.DefaultAuthorizedAbsenceQuota,
                MaxReschedules = setting.DefaultRescheduleQuota,
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            _db.StudentEnrollments.Add(activeEnrollment);
            await _db.SaveChangesAsync(ct);
        }
        else if (activeEnrollment.TeacherId != teacherId)
        {
            activeEnrollment.TeacherId = teacherId;
            activeEnrollment.InstrumentId = instrumentId.Value;
            activeEnrollment.UpdatedAt = nowUtc;
        }

        foreach (var prev in previousSchedules)
        {
            prev.IsActive = false;
            prev.EndDate = startDate.AddDays(-1);
            prev.UpdatedAt = nowUtc;
        }

        if (previousSchedules.Count > 0)
        {
            var prevIds = previousSchedules.Select(p => p.Id).ToList();
            var orphanedPendingSessions = await _db.ClassSessions
                .Where(s => s.WeeklyScheduleId.HasValue
                            && prevIds.Contains(s.WeeklyScheduleId.Value)
                            && s.SessionDate >= startDate
                            && s.AttendanceStatus == AttendanceStatus.Pending
                            && s.BookingStatus == SessionBookingStatus.Booked)
                .ToListAsync(ct);

            foreach (var sess in orphanedPendingSessions)
            {
                sess.BookingStatus = SessionBookingStatus.Cancelled;
                sess.AttendanceStatus = AttendanceStatus.ClassCancelled;
                sess.AttendanceNotes = "تغییر برنامه هفتگی توسط هنرجو";
                sess.UpdatedAt = nowUtc;
            }
        }

        var schedule = new StudentWeeklySchedule
        {
            StudentId = studentId,
            TeacherId = teacherId,
            InstrumentId = instrumentId.Value,
            EnrollmentId = activeEnrollment.Id,
            RoomId = matchedSlot.RoomId,
            TeacherAvailabilityId = matchedSlot.TeacherAvailabilityId,
            DayOfWeek = dayOfWeek,
            StartTime = startTime,
            EndTime = endTime,
            DurationMinutes = slotMinutes,
            StartDate = startDate,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        _db.StudentWeeklySchedules.Add(schedule);
        await _db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        var dayName = _jalali.GetPersianDayOfWeekName(dayOfWeek);
        var startFa = _jalali.FormatTime(startTime);
        var endFa = _jalali.FormatTime(endTime);
        var studentFullName = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == studentId)
            .Select(u => (u.FirstName + " " + u.LastName).Trim())
            .FirstOrDefaultAsync(ct) ?? "هنرجو";

        await _nav.LogAuditAsync(studentId, UserRole.Student, "OnboardingSelectWeeklyClassTime",
            nameof(StudentWeeklySchedule), schedule.Id.ToString(CultureInfo.InvariantCulture),
            $"Enrollment={activeEnrollment.Id}, Teacher={teacherId}, Day={dayOfWeek}, {startTime}-{endTime}, StartDate={startDate}",
            null, ct);

        var actionTitle = isScheduleChange ? "تغییر زمان کلاس" : "ثبت زمان کلاس";
        var staffNotifTitle = isScheduleChange ? "تغییر زمان کلاس هنرجو" : "ثبت برنامه هفتگی هنرجوی جدید";
        var staffMessage = isScheduleChange
            ? $"هنرجو {studentFullName} ({instrumentName ?? "موسیقی"}) زمان کلاس هفتگی خود را به هر {dayName} ساعت {startFa} تا {endFa} با استاد {teacher.FullName} تغییر داد."
            : $"هنرجو {studentFullName} ({instrumentName ?? "موسیقی"}) زمان کلاس هفتگی هر {dayName} ساعت {startFa} تا {endFa} با استاد {teacher.FullName} را ثبت کرد.";

        // 1. Notification for student
        await _nav.NotifyUserAsync(
            studentId,
            actionTitle,
            $"زمان کلاس هفتگی شما به هر {dayName} ساعت {startFa} تا {endFa} با استاد {teacher.FullName} ثبت شد.",
            "Scheduling",
            "/Student/Dashboard/SelectTime",
            ct);

        // 2. Notification for target teacher (and previous teacher if switched)
        await _nav.NotifyUserAsync(
            teacherId,
            staffNotifTitle,
            staffMessage,
            "Scheduling",
            "/Calendar",
            ct);

        if (previousTeacherId.HasValue && previousTeacherId.Value != teacherId)
        {
            await _nav.NotifyUserAsync(
                previousTeacherId.Value,
                "تغییر استاد/زمان کلاس هنرجو",
                staffMessage,
                "Scheduling",
                "/Calendar",
                ct);
        }

        // 3. Notification for all active admins
        var adminIds = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Admin && u.IsActive && u.Id != teacherId && u.Id != studentId)
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var adminId in adminIds)
        {
            await _nav.NotifyUserAsync(
                adminId,
                staffNotifTitle,
                staffMessage,
                "Scheduling",
                "/Calendar",
                ct);
        }

        return new ServiceResult(
            true,
            $"زمان کلاس شما برای هر {dayName} ساعت {startFa} تا {endFa} با استاد {teacher.FullName} ثبت شد.");
    }

    private async Task<(bool HasInstrument, int? InstrumentId, string? InstrumentName, StudentEnrollment? ActiveEnrollment, StudentEnrollment? PaidEnrollment)>
        ResolveOnboardingInstrumentAsync(int studentId, CancellationToken ct)
    {
        var activeEnrollment = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId && e.IsActive && e.Teacher.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        var paidEnrollment = activeEnrollment is not null && activeEnrollment.TotalAmount > 0m
            ? activeEnrollment
            : null;

        if (paidEnrollment is not null)
        {
            return (true, paidEnrollment.InstrumentId, paidEnrollment.Instrument.Name, activeEnrollment, paidEnrollment);
        }

        var studentInstrument = await _db.StudentInstruments
            .AsNoTracking()
            .Include(si => si.Instrument)
            .Where(si => si.StudentId == studentId && si.Instrument.IsActive)
            .OrderByDescending(si => si.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (studentInstrument is not null)
        {
            return (true, studentInstrument.InstrumentId, studentInstrument.Instrument.Name, activeEnrollment, null);
        }

        if (activeEnrollment is not null)
        {
            return (true, activeEnrollment.InstrumentId, activeEnrollment.Instrument.Name, activeEnrollment, null);
        }

        return (false, null, null, null, null);
    }

    private async Task<Dictionary<(DayOfWeek DayOfWeek, int TeacherId), List<OnboardingFreeSlotViewModel>>>
        ComputeOnboardingFreeSlotsAsync(
            int studentId,
            int instrumentId,
            IReadOnlyCollection<int> teacherIds,
            int slotMinutes,
            DateOnly todayIran,
            TimeOnly currentTimeIran,
            int? excludedScheduleId,
            CancellationToken ct)
    {
        var rules = await _db.TeacherAvailabilities
            .AsNoTracking()
            .Include(a => a.Room)
            .ThenInclude(r => r!.RoomInstruments)
            .Where(a => teacherIds.Contains(a.TeacherId)
                        && a.IsActive
                        && a.DayOfWeek != DayOfWeek.Friday
                        && a.StartTime < a.EndTime
                        && (!a.EffectiveEndDate.HasValue || a.EffectiveEndDate.Value >= todayIran))
            .OrderBy(a => a.StartTime)
            .ToListAsync(ct);

        var activeRooms = await _db.Rooms
            .AsNoTracking()
            .Include(r => r.RoomInstruments)
            .Where(r => r.IsActive && r.Capacity >= 1)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        var activeWeeklySchedules = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Where(ws => ws.IsActive
                         && ws.DayOfWeek != DayOfWeek.Friday
                         && (!excludedScheduleId.HasValue || ws.Id != excludedScheduleId.Value))
            .ToListAsync(ct);

        var futureBookedSessions = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.SessionDate >= todayIran
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday
                        && (!excludedScheduleId.HasValue || s.WeeklyScheduleId != excludedScheduleId.Value))
            .ToListAsync(ct);

        var result = new Dictionary<(DayOfWeek DayOfWeek, int TeacherId), List<OnboardingFreeSlotViewModel>>();

        foreach (var dow in InstituteWeekdays)
        {
            var nextOcc = todayIran;
            while (nextOcc.DayOfWeek != dow)
                nextOcc = nextOcc.AddDays(1);

            var dowWeekly = activeWeeklySchedules.Where(ws => ws.DayOfWeek == dow).ToList();
            var dowFutureSessions = futureBookedSessions.Where(s => s.SessionDate.DayOfWeek == dow).ToList();

            foreach (var teacherId in teacherIds)
            {
                var teacherRules = rules.Where(r => r.TeacherId == teacherId && r.DayOfWeek == dow).ToList();
                if (teacherRules.Count == 0)
                    continue;

                var daySlots = new List<OnboardingFreeSlotViewModel>();
                var seenStarts = new HashSet<TimeOnly>();

                foreach (var rule in teacherRules)
                {
                    var cursor = rule.StartTime;
                    while (true)
                    {
                        var slotEnd = cursor.AddMinutes(slotMinutes);
                        if (slotEnd <= cursor || slotEnd > rule.EndTime)
                            break;

                        var effectiveStartDate = nextOcc == todayIran && cursor <= currentTimeIran
                            ? nextOcc.AddDays(7)
                            : nextOcc;

                        if ((rule.EffectiveStartDate.HasValue && rule.EffectiveStartDate.Value > effectiveStartDate)
                            || (rule.EffectiveEndDate.HasValue && rule.EffectiveEndDate.Value < effectiveStartDate))
                        {
                            cursor = slotEnd;
                            continue;
                        }

                        if (seenStarts.Contains(cursor))
                        {
                            cursor = slotEnd;
                            continue;
                        }

                        var teacherWeeklyConflict = dowWeekly.Any(ws =>
                            ws.TeacherId == teacherId && ws.StartTime < slotEnd && ws.EndTime > cursor);
                        if (teacherWeeklyConflict)
                        {
                            cursor = slotEnd;
                            continue;
                        }

                        var studentWeeklyConflict = dowWeekly.Any(ws =>
                            ws.StudentId == studentId && ws.StartTime < slotEnd && ws.EndTime > cursor);
                        if (studentWeeklyConflict)
                        {
                            cursor = slotEnd;
                            continue;
                        }

                        var teacherSessionConflict = dowFutureSessions.Any(s =>
                            s.TeacherId == teacherId
                            && s.SessionDate >= effectiveStartDate
                            && s.StartTime < slotEnd
                            && s.EndTime > cursor);
                        if (teacherSessionConflict)
                        {
                            cursor = slotEnd;
                            continue;
                        }

                        var studentSessionConflict = dowFutureSessions.Any(s =>
                            s.StudentId == studentId
                            && s.SessionDate >= effectiveStartDate
                            && s.StartTime < slotEnd
                            && s.EndTime > cursor);
                        if (studentSessionConflict)
                        {
                            cursor = slotEnd;
                            continue;
                        }

                        var resolvedRoom = ResolveAvailableRoomForSlot(
                            rule.RoomId,
                            instrumentId,
                            effectiveStartDate,
                            cursor,
                            slotEnd,
                            activeRooms,
                            dowWeekly,
                            dowFutureSessions,
                            out var roomBlocked);

                        if (roomBlocked)
                        {
                            cursor = slotEnd;
                            continue;
                        }

                        seenStarts.Add(cursor);
                        var startFa = _jalali.FormatTime(cursor);
                        var endFa = _jalali.FormatTime(slotEnd);

                        daySlots.Add(new OnboardingFreeSlotViewModel
                        {
                            TeacherId = teacherId,
                            DayOfWeek = dow,
                            StartTime = cursor.ToString("HH:mm", CultureInfo.InvariantCulture),
                            EndTime = slotEnd.ToString("HH:mm", CultureInfo.InvariantCulture),
                            StartTimeFa = startFa,
                            EndTimeFa = endFa,
                            TimeRangeFa = $"{startFa} تا {endFa}",
                            RoomId = resolvedRoom?.Id,
                            RoomName = resolvedRoom?.Name,
                            TeacherAvailabilityId = rule.Id
                        });

                        cursor = slotEnd;
                    }
                }

                if (daySlots.Count > 0)
                {
                    result[(dow, teacherId)] = daySlots
                        .OrderBy(s => s.StartTime, StringComparer.Ordinal)
                        .ToList();
                }
            }
        }

        return result;
    }

    private static Room? ResolveAvailableRoomForSlot(
        int? preferredRoomId,
        int instrumentId,
        DateOnly effectiveStartDate,
        TimeOnly slotStart,
        TimeOnly slotEnd,
        List<Room> activeRooms,
        List<StudentWeeklySchedule> dowWeekly,
        List<ClassSession> dowFutureSessions,
        out bool blocked)
    {
        blocked = false;

        if (preferredRoomId.HasValue)
        {
            var room = activeRooms.FirstOrDefault(r => r.Id == preferredRoomId.Value);
            if (room is null || (room.RoomInstruments.Count > 0 && !room.RoomInstruments.Any(ri => ri.InstrumentId == instrumentId)))
            {
                blocked = true;
                return null;
            }

            if (!HasRoomCapacity(room, effectiveStartDate, slotStart, slotEnd, dowWeekly, dowFutureSessions))
            {
                blocked = true;
                return null;
            }

            return room;
        }

        if (activeRooms.Count == 0)
            return null;

        var compatible = activeRooms
            .Where(r => r.RoomInstruments.Count == 0 || r.RoomInstruments.Any(ri => ri.InstrumentId == instrumentId))
            .ToList();

        if (compatible.Count == 0)
        {
            blocked = true;
            return null;
        }

        var available = compatible.FirstOrDefault(r =>
            HasRoomCapacity(r, effectiveStartDate, slotStart, slotEnd, dowWeekly, dowFutureSessions));

        if (available is null)
        {
            blocked = true;
            return null;
        }

        return available;
    }

    private static bool HasRoomCapacity(
        Room room,
        DateOnly effectiveStartDate,
        TimeOnly slotStart,
        TimeOnly slotEnd,
        List<StudentWeeklySchedule> dowWeekly,
        List<ClassSession> dowFutureSessions)
    {
        var weeklyOcc = dowWeekly.Count(ws =>
            ws.RoomId == room.Id && ws.StartTime < slotEnd && ws.EndTime > slotStart);
        if (weeklyOcc >= room.Capacity)
            return false;

        var sessionOcc = dowFutureSessions.Count(s =>
            s.RoomId == room.Id
            && s.SessionDate >= effectiveStartDate
            && s.StartTime < slotEnd
            && s.EndTime > slotStart);
        return sessionOcc < room.Capacity;
    }
}
