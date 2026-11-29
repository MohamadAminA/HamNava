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
        var weekTitle = $"هفته {PersianTextHelper.ToPersianDigits(jStart.Day)} {jStart.MonthName} تا {PersianTextHelper.ToPersianDigits(jEnd.Day)} {jEnd.MonthName} {PersianTextHelper.ToPersianDigits(jEnd.Year)}";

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

            var rawSlots = await _availability.GenerateBookableSlotsAsync(
                enrollment.TeacherId,
                d,
                enrollment.InstrumentId,
                null,
                includeBooked: true,
                ct);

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
            days);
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
        var rawSlots = await _availability.GenerateBookableSlotsAsync(
            enrollment.TeacherId, startDate, enrollment.InstrumentId, null, includeBooked: true, ct);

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

            if (room.RoomInstruments.Count > 0 && !room.RoomInstruments.Any(ri => ri.InstrumentId == enrollment.InstrumentId))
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
        await _nav.LogAuditAsync(studentId, UserRole.Student, "RegisterWeeklySchedule", nameof(StudentWeeklySchedule), schedule.Id.ToString(),
            $"Teacher={enrollment.TeacherId}, Day={startDate.DayOfWeek}, {startTime}-{endTime}, StartDate={startDate}", null, ct);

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

        if (ws is null || ws.DayOfWeek != sessionDate.DayOfWeek || sessionDate < ws.StartDate || (ws.EndDate.HasValue && sessionDate > ws.EndDate.Value))
            return null;

        var existing = await _db.ClassSessions.FirstOrDefaultAsync(s =>
            (s.WeeklyScheduleId == ws.Id && s.SessionDate == sessionDate)
            || (s.StudentId == ws.StudentId && s.TeacherId == ws.TeacherId && s.SessionDate == sessionDate && s.StartTime == ws.StartTime), ct);

        if (existing is not null)
            return existing;

        var now = DateTimeOffset.UtcNow;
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
            SessionFee = ws.Enrollment?.SessionFee ?? 450000m,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.ClassSessions.Add(session);
        await _db.SaveChangesAsync(ct);
        return session;
    }

    private CalendarSessionDto MapProjectedWeeklyToDto(StudentWeeklySchedule ws, DateOnly date, int currentUserId, UserRole currentRole)
    {
        var canManage = currentRole == UserRole.Admin || (currentRole == UserRole.Teacher && ws.TeacherId == currentUserId);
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
}
