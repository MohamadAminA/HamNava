using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Infrastructure.Services;

public class TeacherAvailabilityService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav) : ITeacherAvailabilityService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;

    public async Task<List<AvailabilityRuleDto>> GetRulesAsync(int? teacherId, CancellationToken ct = default)
    {
        var query = _db.TeacherAvailabilities
            .AsNoTracking()
            .Include(a => a.Teacher)
            .Include(a => a.Room)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(a => a.TeacherId == teacherId.Value);

        var rules = await query
            .OrderBy(a => a.TeacherId)
            .ThenBy(a => ((int)a.DayOfWeek + 1) % 7)
            .ThenBy(a => a.StartTime)
            .ToListAsync(ct);

        var today = _jalali.TodayIran();
        var teacherIds = rules.Select(r => r.TeacherId).Distinct().ToList();
        var futureBooked = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => teacherIds.Contains(s.TeacherId)
                        && s.SessionDate >= today
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled)
            .ToListAsync(ct);

        return rules.Select(r =>
        {
            var bookedCount = futureBooked.Count(s =>
                s.TeacherId == r.TeacherId
                && s.SessionDate.DayOfWeek == r.DayOfWeek
                && s.StartTime < r.EndTime
                && s.EndTime > r.StartTime);

            return new AvailabilityRuleDto(
                r.Id,
                r.TeacherId,
                r.Teacher.FullName,
                r.DayOfWeek,
                _jalali.GetPersianDayOfWeekName(r.DayOfWeek),
                r.StartTime,
                r.EndTime,
                r.SessionDurationMinutes,
                r.RoomId,
                r.Room?.Name,
                r.IsActive,
                r.EffectiveStartDate.HasValue ? _jalali.FormatJalaliDate(r.EffectiveStartDate.Value) : null,
                r.EffectiveEndDate.HasValue ? _jalali.FormatJalaliDate(r.EffectiveEndDate.Value) : null,
                bookedCount);
        }).ToList();
    }

    public async Task<List<AvailabilityExceptionDto>> GetExceptionsAsync(int? teacherId, CancellationToken ct = default)
    {
        var query = _db.TeacherAvailabilityExceptions
            .AsNoTracking()
            .Include(e => e.Teacher)
            .Include(e => e.Room)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(e => e.TeacherId == teacherId.Value);

        var items = await query
            .OrderByDescending(e => e.ExceptionDate)
            .ThenBy(e => e.StartTime)
            .ToListAsync(ct);

        return items.Select(e => new AvailabilityExceptionDto(
            e.Id,
            e.TeacherId,
            e.Teacher.FullName,
            e.ExceptionDate,
            _jalali.FormatJalaliDate(e.ExceptionDate),
            _jalali.GetPersianDayOfWeekName(e.ExceptionDate.DayOfWeek),
            e.StartTime,
            e.EndTime,
            e.ExceptionType,
            e.RoomId,
            e.Room?.Name,
            e.Description)).ToList();
    }

    public async Task<ServiceResult> SaveRuleAsync(
        int actorUserId,
        UserRole actorRole,
        int teacherId,
        int? ruleId,
        DayOfWeek dayOfWeek,
        TimeOnly startTime,
        TimeOnly endTime,
        int durationMinutes,
        int? roomId,
        bool isActive,
        DateOnly? effectiveStart,
        DateOnly? effectiveEnd,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorUserId != teacherId)
            return new ServiceResult(false, "شما مجاز به ویرایش برنامه زمانی استاد دیگری نیستید.");

        if (startTime >= endTime)
            return new ServiceResult(false, "ساعت پایان باید بعد از ساعت شروع باشد.");

        if (durationMinutes < 15 || durationMinutes > 180)
            return new ServiceResult(false, "مدت هر جلسه باید بین ۱۵ تا ۱۸۰ دقیقه باشد.");

        if ((endTime - startTime).TotalMinutes < durationMinutes)
            return new ServiceResult(false, "بازه زمانی انتخاب‌شده از مدت یک جلسه کوتاه‌تر است.");

        if (effectiveStart.HasValue && effectiveEnd.HasValue && effectiveStart > effectiveEnd)
            return new ServiceResult(false, "تاریخ شروع اعتبار نمی‌تواند بعد از تاریخ پایان باشد.");

        var teacherExists =
            await _db.Users.AnyAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher && u.IsActive, ct);
        if (!teacherExists)
            return new ServiceResult(false, "استاد انتخاب‌شده در سیستم یافت نشد یا غیرفعال است.");

        if (roomId.HasValue)
        {
            var roomActive = await _db.Rooms.AnyAsync(r => r.Id == roomId.Value && r.IsActive, ct);
            if (!roomActive)
                return new ServiceResult(false, "اتاق انتخاب‌شده معتبر یا فعال نیست.");
        }

        // Prevent overlapping rules for the same teacher on the same day
        var overlappingRule = await _db.TeacherAvailabilities.AnyAsync(a =>
            a.TeacherId == teacherId
            && a.DayOfWeek == dayOfWeek
            && a.Id != (ruleId ?? 0)
            && a.IsActive
            && a.StartTime < endTime
            && a.EndTime > startTime, ct);

        if (overlappingRule && isActive)
            return new ServiceResult(false,
                "این بازه زمانی با یکی از زمان‌های فعال دیگر شما در همین روز هم‌پوشانی دارد.");

        var now = DateTimeOffset.UtcNow;
        var today = _jalali.TodayIran();

        if (ruleId.HasValue && ruleId.Value > 0)
        {
            var existing = await _db.TeacherAvailabilities.FirstOrDefaultAsync(a => a.Id == ruleId.Value, ct);
            if (existing is null)
                return new ServiceResult(false, "بازه زمانی مورد نظر یافت نشد.");

            if (actorRole != UserRole.Admin && existing.TeacherId != actorUserId)
                return new ServiceResult(false, "شما مجاز به تغییر این بازه زمانی نیستید.");

            var bookedConflict = await HasBookedSessionsOutsideWindowAsync(
                existing.TeacherId,
                existing.DayOfWeek,
                existing.StartTime,
                existing.EndTime,
                existing.EffectiveStartDate,
                existing.EffectiveEndDate,
                today,
                isActive ? dayOfWeek : null,
                isActive ? startTime : null,
                isActive ? endTime : null,
                isActive ? effectiveStart : null,
                isActive ? effectiveEnd : null,
                ct);

            if (bookedConflict)
                return new ServiceResult(false,
                    "این بازه دارای جلسات رزروشده برای هنرجویان است. ابتدا هنرجویان را از تقویم جابه‌جا کنید و سپس بازه را تغییر دهید.");

            existing.DayOfWeek = dayOfWeek;
            existing.StartTime = startTime;
            existing.EndTime = endTime;
            existing.SessionDurationMinutes = durationMinutes;
            existing.RoomId = roomId;
            existing.IsActive = isActive;
            existing.EffectiveStartDate = effectiveStart;
            existing.EffectiveEndDate = effectiveEnd;
            existing.UpdatedAt = now;

            await _db.SaveChangesAsync(ct);
            await _nav.LogAuditAsync(actorUserId, actorRole, "UpdateTeacherAvailability", nameof(TeacherAvailability),
                existing.Id.ToString(),
                $"Teacher={teacherId}, Day={dayOfWeek}, {startTime}-{endTime}, Dur={durationMinutes}", null, ct);
            return new ServiceResult(true, "برنامه زمانی با موفقیت به‌روزرسانی شد.", existing.Id);
        }

        var entity = new TeacherAvailability
        {
            TeacherId = teacherId,
            DayOfWeek = dayOfWeek,
            StartTime = startTime,
            EndTime = endTime,
            SessionDurationMinutes = durationMinutes,
            RoomId = roomId,
            IsActive = isActive,
            EffectiveStartDate = effectiveStart,
            EffectiveEndDate = effectiveEnd,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.TeacherAvailabilities.Add(entity);
        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(actorUserId, actorRole, "CreateTeacherAvailability", nameof(TeacherAvailability),
            entity.Id.ToString(), $"Teacher={teacherId}, Day={dayOfWeek}, {startTime}-{endTime}, Dur={durationMinutes}",
            null, ct);
        return new ServiceResult(true, "زمان آزاد هفتگی با موفقیت ثبت شد.", entity.Id);
    }

    public async Task<ServiceResult> ToggleRuleActiveAsync(int actorUserId, UserRole actorRole, int ruleId,
        CancellationToken ct = default)
    {
        var rule = await _db.TeacherAvailabilities.FirstOrDefaultAsync(a => a.Id == ruleId, ct);
        if (rule is null)
            return new ServiceResult(false, "بازه زمانی یافت نشد.");

        if (actorRole != UserRole.Admin && rule.TeacherId != actorUserId)
            return new ServiceResult(false, "دسترسی غیرمجاز برای تغییر وضعیت برنامه استاد دیگر.");

        if (rule.IsActive)
        {
            var today = _jalali.TodayIran();
            var hasBooked = await HasAnyFutureBookedInWindowAsync(rule.TeacherId, rule.DayOfWeek, rule.StartTime,
                rule.EndTime, rule.EffectiveStartDate, rule.EffectiveEndDate, today, ct);
            if (hasBooked)
                return new ServiceResult(false,
                    "به دلیل وجود کلاس رزروشده در این بازه، امکان غیرفعال‌سازی مستقیم وجود ندارد. ابتدا هنرجو را جابه‌جا کنید.");
        }

        rule.IsActive = !rule.IsActive;
        rule.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, rule.IsActive ? "برنامه زمانی فعال شد." : "برنامه زمانی غیرفعال شد.");
    }

    public async Task<ServiceResult> DeleteRuleAsync(int actorUserId, UserRole actorRole, int ruleId,
        CancellationToken ct = default)
    {
        var rule = await _db.TeacherAvailabilities.FirstOrDefaultAsync(a => a.Id == ruleId, ct);
        if (rule is null)
            return new ServiceResult(false, "بازه زمانی یافت نشد.");

        if (actorRole != UserRole.Admin && rule.TeacherId != actorUserId)
            return new ServiceResult(false, "دسترسی غیرمجاز برای حذف برنامه استاد دیگر.");

        var today = _jalali.TodayIran();
        var hasBooked = await HasAnyFutureBookedInWindowAsync(rule.TeacherId, rule.DayOfWeek, rule.StartTime,
            rule.EndTime, rule.EffectiveStartDate, rule.EffectiveEndDate, today, ct);
        if (hasBooked)
            return new ServiceResult(false,
                "این بازه زمانی دارای نوبت رزروشده برای هنرجو است و قابل حذف نیست. ابتدا جلسه هنرجو را به زمان دیگری منتقل کنید.");

        _db.TeacherAvailabilities.Remove(rule);
        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(actorUserId, actorRole, "DeleteTeacherAvailability", nameof(TeacherAvailability),
            ruleId.ToString(), $"Teacher={rule.TeacherId}", null, ct);
        return new ServiceResult(true, "بازه زمانی با موفقیت حذف شد.");
    }

    public async Task<ServiceResult> AddExceptionAsync(
        int actorUserId,
        UserRole actorRole,
        int teacherId,
        DateOnly exceptionDate,
        AvailabilityExceptionType exceptionType,
        TimeOnly? startTime,
        TimeOnly? endTime,
        int? roomId,
        string? description,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorUserId != teacherId)
            return new ServiceResult(false, "شما مجاز به ثبت استثنا برای استاد دیگری نیستید.");

        if (exceptionType == AvailabilityExceptionType.CustomHours && (!startTime.HasValue || !endTime.HasValue))
            return new ServiceResult(false, "برای تعریف ساعت ویژه در یک تاریخ خاص، ساعت شروع و پایان الزامی است.");

        if (startTime.HasValue && endTime.HasValue && startTime >= endTime)
            return new ServiceResult(false, "ساعت پایان استثنا باید بعد از ساعت شروع باشد.");

        if (exceptionType == AvailabilityExceptionType.Unavailable)
        {
            var bookedConflicts = await _db.ClassSessions
                .Where(s => s.TeacherId == teacherId
                            && s.SessionDate == exceptionDate
                            && s.BookingStatus == SessionBookingStatus.Booked
                            && s.AttendanceStatus != AttendanceStatus.ClassCancelled)
                .ToListAsync(ct);

            var hasCollision = bookedConflicts.Any(s =>
                !startTime.HasValue || !endTime.HasValue ||
                (s.StartTime < endTime.Value && s.EndTime > startTime.Value));

            if (hasCollision)
                return new ServiceResult(false,
                    "در تاریخ و ساعت انتخاب‌شده کلاس رزروشده وجود دارد. ابتدا هنرجو را جابه‌جا یا جلسه را مدیریت کنید.");
        }

        var ex = new TeacherAvailabilityException
        {
            TeacherId = teacherId,
            ExceptionDate = exceptionDate,
            ExceptionType = exceptionType,
            StartTime = startTime,
            EndTime = endTime,
            RoomId = roomId,
            Description = description?.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        _db.TeacherAvailabilityExceptions.Add(ex);
        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, "استثنای تقویم با موفقیت ثبت شد.", ex.Id);
    }

    public async Task<ServiceResult> DeleteExceptionAsync(int actorUserId, UserRole actorRole, int exceptionId,
        CancellationToken ct = default)
    {
        var ex = await _db.TeacherAvailabilityExceptions.FirstOrDefaultAsync(e => e.Id == exceptionId, ct);
        if (ex is null)
            return new ServiceResult(false, "مورد استثنا یافت نشد.");

        if (actorRole != UserRole.Admin && ex.TeacherId != actorUserId)
            return new ServiceResult(false, "دسترسی غیرمجاز برای حذف استثنای استاد دیگر.");

        _db.TeacherAvailabilityExceptions.Remove(ex);
        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, "استثنا حذف شد و برنامه هفتگی عادی اعمال می‌شود.");
    }

    public async Task<List<GeneratedSlotDto>> GenerateBookableSlotsAsync(
        int teacherId,
        DateOnly date,
        int? instrumentId = null,
        int? requiredDurationMinutes = null,
        bool includeBooked = false,
        CancellationToken ct = default,
        int? sliceDurationMinutes = null)
    {
        var teacher = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == teacherId && u.IsActive, ct);
        if (teacher is null)
            return [];

        var rules = await _db.TeacherAvailabilities
            .AsNoTracking()
            .Include(a => a.Room)
            .ThenInclude(r => r!.RoomInstruments)
            .Where(a => a.TeacherId == teacherId
                        && a.IsActive
                        && a.DayOfWeek == date.DayOfWeek
                        && (!a.EffectiveStartDate.HasValue || a.EffectiveStartDate.Value <= date)
                        && (!a.EffectiveEndDate.HasValue || a.EffectiveEndDate.Value >= date))
            .OrderBy(a => a.StartTime)
            .ToListAsync(ct);

        var exceptions = await _db.TeacherAvailabilityExceptions
            .AsNoTracking()
            .Include(e => e.Room)
            .ThenInclude(r => r!.RoomInstruments)
            .Where(e => e.TeacherId == teacherId && e.ExceptionDate == date)
            .ToListAsync(ct);

        // Full-day unavailable exception blocks all weekly rules
        var fullDayUnavailable = exceptions.Any(e =>
            e.ExceptionType == AvailabilityExceptionType.Unavailable
            && !e.StartTime.HasValue
            && !e.EndTime.HasValue);

        var partialUnavailable = exceptions
            .Where(e => e.ExceptionType == AvailabilityExceptionType.Unavailable && e.StartTime.HasValue &&
                        e.EndTime.HasValue)
            .ToList();

        var customHours = exceptions
            .Where(e => e.ExceptionType == AvailabilityExceptionType.CustomHours && e.StartTime.HasValue &&
                        e.EndTime.HasValue)
            .ToList();

        var existingSessions = await _db.ClassSessions
            .AsNoTracking()
            .Include(s => s.Student)
            .Where(s => s.SessionDate == date
                        && s.BookingStatus != SessionBookingStatus.Cancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled)
            .ToListAsync(ct);

        var materializedWeeklyIds = existingSessions
            .Where(s => s.WeeklyScheduleId.HasValue)
            .Select(s => s.WeeklyScheduleId!.Value)
            .ToHashSet();

        var activeWeeklySchedules = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Include(ws => ws.Student)
            .Where(ws => ws.IsActive
                         && ws.DayOfWeek == date.DayOfWeek
                         && ws.StartDate <= date
                         && (!ws.EndDate.HasValue || ws.EndDate.Value >= date)
                         && !materializedWeeklyIds.Contains(ws.Id))
            .ToListAsync(ct);

        var defaultSettings = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var defaultDuration = defaultSettings?.DefaultSessionDurationMinutes ?? 45;

        var activeRooms = await _db.Rooms
            .AsNoTracking()
            .Include(r => r.RoomInstruments)
            .Where(r => r.IsActive && r.Capacity >= 1)
            .ToListAsync(ct);

        var windows = new List<(int? RuleId, TimeOnly Start, TimeOnly End, int Duration, int? RoomId, Room? Room)>();

        if (!fullDayUnavailable)
        {
            if (customHours.Count > 0)
            {
                var baseDuration = rules.FirstOrDefault()?.SessionDurationMinutes ?? defaultDuration;
                foreach (var ch in customHours)
                    windows.Add((null, ch.StartTime!.Value, ch.EndTime!.Value, baseDuration, ch.RoomId, ch.Room));
            }
            else
            {
                foreach (var rule in rules)
                    windows.Add((rule.Id, rule.StartTime, rule.EndTime, rule.SessionDurationMinutes, rule.RoomId,
                        rule.Room));
            }
        }

        var result = new List<GeneratedSlotDto>();
        var jalaliDate = _jalali.FormatJalaliDate(date);
        var dayName = _jalali.GetPersianDayOfWeekName(date.DayOfWeek);

        foreach (var win in windows)
        {
            var slotDuration = sliceDurationMinutes is > 0 ? sliceDurationMinutes.Value : win.Duration;
            if (requiredDurationMinutes.HasValue && slotDuration != requiredDurationMinutes.Value)
                continue;

            var cursor = win.Start;
            while (cursor.AddMinutes(slotDuration) <= win.End)
            {
                var slotEnd = cursor.AddMinutes(slotDuration);

                var blockedByPartial =
                    partialUnavailable.Any(ex => cursor < ex.EndTime!.Value && slotEnd > ex.StartTime!.Value);
                if (!blockedByPartial)
                {
                    var room = ResolveCompatibleRoom(win.Room, activeRooms, instrumentId, existingSessions,
                        activeWeeklySchedules, cursor, slotEnd);
                    if (room is not null || !instrumentId.HasValue)
                    {
                        var teacherCollision = existingSessions.FirstOrDefault(s =>
                            s.TeacherId == teacherId && s.StartTime < slotEnd && s.EndTime > cursor);

                        var weeklyCollision = activeWeeklySchedules.FirstOrDefault(ws =>
                            ws.TeacherId == teacherId && ws.StartTime < slotEnd && ws.EndTime > cursor);

                        var isBooked = (teacherCollision is not null &&
                                        teacherCollision.BookingStatus == SessionBookingStatus.Booked)
                                       || weeklyCollision is not null;

                        if ((teacherCollision is null && weeklyCollision is null)
                            || (teacherCollision is not null &&
                                teacherCollision.BookingStatus == SessionBookingStatus.Open &&
                                teacherCollision.StudentId is null && weeklyCollision is null)
                            || (includeBooked && isBooked))
                        {
                            result.Add(new GeneratedSlotDto(
                                win.RuleId,
                                teacherId,
                                teacher.FullName,
                                date,
                                jalaliDate,
                                dayName,
                                cursor,
                                slotEnd,
                                slotDuration,
                                room?.Id ?? win.RoomId,
                                room?.Name ?? win.Room?.Name,
                                isBooked,
                                teacherCollision?.Id,
                                teacherCollision?.Student?.FullName ?? weeklyCollision?.Student?.FullName));
                        }
                    }
                }

                cursor = slotEnd;
            }
        }

        // Also include manually created Open sessions on this date that might not align to a rule
        var openManualSessions = existingSessions
            .Where(s => s.TeacherId == teacherId
                        && s.BookingStatus == SessionBookingStatus.Open
                        && s.StudentId is null
                        && (!instrumentId.HasValue || s.InstrumentId == null || s.InstrumentId == instrumentId.Value)
                        && (!requiredDurationMinutes.HasValue || s.DurationMinutes == requiredDurationMinutes.Value)
                        && !result.Any(r => r.StartTime == s.StartTime && r.EndTime == s.EndTime))
            .ToList();

        foreach (var open in openManualSessions)
        {
            var roomObj = activeRooms.FirstOrDefault(r => r.Id == open.RoomId);
            if (instrumentId.HasValue && roomObj is not null &&
                !IsRoomCompatibleWithInstrument(roomObj, instrumentId.Value))
                continue;

            result.Add(new GeneratedSlotDto(
                open.TeacherAvailabilityId,
                teacherId,
                teacher.FullName,
                date,
                jalaliDate,
                dayName,
                open.StartTime,
                open.EndTime,
                open.DurationMinutes,
                open.RoomId,
                roomObj?.Name,
                false,
                open.Id,
                null));
        }

        return result.OrderBy(s => s.StartTime).ToList();
    }

    public async Task<List<GeneratedSlotDto>> GenerateRescheduleTwentyMinuteSlotsAsync(
        int teacherId,
        DateOnly date,
        int? instrumentId,
        int requiredDurationMinutes,
        int? excludeSessionId = null,
        CancellationToken ct = default)
    {
        if (requiredDurationMinutes <= 0)
            return [];

        var teacher = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher && u.IsActive, ct);

        if (teacher is null)
            return [];

        var rules = await _db.TeacherAvailabilities
            .AsNoTracking()
            .Include(a => a.Room)
            .ThenInclude(r => r!.RoomInstruments)
            .Where(a => a.TeacherId == teacherId
                        && a.IsActive
                        && a.DayOfWeek == date.DayOfWeek
                        && (!a.EffectiveStartDate.HasValue || a.EffectiveStartDate.Value <= date)
                        && (!a.EffectiveEndDate.HasValue || a.EffectiveEndDate.Value >= date))
            .OrderBy(a => a.StartTime)
            .ToListAsync(ct);

        var exceptions = await _db.TeacherAvailabilityExceptions
            .AsNoTracking()
            .Include(e => e.Room)
            .ThenInclude(r => r!.RoomInstruments)
            .Where(e => e.TeacherId == teacherId && e.ExceptionDate == date)
            .ToListAsync(ct);

        var fullDayUnavailable = exceptions.Any(e =>
            e.ExceptionType == AvailabilityExceptionType.Unavailable
            && !e.StartTime.HasValue
            && !e.EndTime.HasValue);

        var partialUnavailable = exceptions
            .Where(e => e.ExceptionType == AvailabilityExceptionType.Unavailable && e.StartTime.HasValue &&
                        e.EndTime.HasValue)
            .ToList();

        var customHours = exceptions
            .Where(e => e.ExceptionType == AvailabilityExceptionType.CustomHours && e.StartTime.HasValue &&
                        e.EndTime.HasValue)
            .ToList();

        var existingSessions = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.SessionDate == date
                        && s.Id != (excludeSessionId ?? 0)
                        && s.BookingStatus != SessionBookingStatus.Cancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled)
            .ToListAsync(ct);

        var materializedWeeklyIds = existingSessions
            .Where(s => s.WeeklyScheduleId.HasValue)
            .Select(s => s.WeeklyScheduleId!.Value)
            .ToHashSet();

        var activeWeeklySchedules = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Where(ws => ws.IsActive
                         && ws.DayOfWeek == date.DayOfWeek
                         && ws.StartDate <= date
                         && (!ws.EndDate.HasValue || ws.EndDate.Value >= date)
                         && !materializedWeeklyIds.Contains(ws.Id))
            .ToListAsync(ct);

        var activeRooms = await _db.Rooms
            .AsNoTracking()
            .Include(r => r.RoomInstruments)
            .Where(r => r.IsActive && r.Capacity >= 1)
            .ToListAsync(ct);

        var windows = new List<(int? RuleId, TimeOnly Start, TimeOnly End, int? RoomId, Room? Room)>();
        if (!fullDayUnavailable)
        {
            if (customHours.Count > 0)
            {
                foreach (var ch in customHours)
                    windows.Add((null, ch.StartTime!.Value, ch.EndTime!.Value, ch.RoomId, ch.Room));
            }
            else
            {
                foreach (var rule in rules)
                    windows.Add((rule.Id, rule.StartTime, rule.EndTime, rule.RoomId, rule.Room));
            }
        }

        var result = new List<GeneratedSlotDto>();
        var jalaliDate = _jalali.FormatJalaliDate(date);
        var dayName = _jalali.GetPersianDayOfWeekName(date.DayOfWeek);

        foreach (var win in windows)
        {
            var cursor = win.Start;
            while (cursor.AddMinutes(requiredDurationMinutes) <= win.End &&
                   cursor.AddMinutes(requiredDurationMinutes) > cursor)
            {
                var actualEnd = cursor.AddMinutes(requiredDurationMinutes);
                if (actualEnd <= cursor)
                    break;

                var blockedByPartial =
                    partialUnavailable.Any(ex => cursor < ex.EndTime!.Value && actualEnd > ex.StartTime!.Value);
                if (!blockedByPartial)
                {
                    var room = ResolveCompatibleRoom(win.Room, activeRooms, instrumentId, existingSessions,
                        activeWeeklySchedules, cursor, actualEnd);
                    if (room is not null || !instrumentId.HasValue)
                    {
                        var teacherCollision = existingSessions.FirstOrDefault(s =>
                            s.TeacherId == teacherId && s.StartTime < actualEnd && s.EndTime > cursor);

                        var weeklyCollision = activeWeeklySchedules.Any(ws =>
                            ws.TeacherId == teacherId && ws.StartTime < actualEnd && ws.EndTime > cursor);

                        if (!weeklyCollision && (teacherCollision is null ||
                                                 (teacherCollision.BookingStatus == SessionBookingStatus.Open &&
                                                  teacherCollision.StudentId is null)))
                        {
                            result.Add(new GeneratedSlotDto(
                                win.RuleId,
                                teacherId,
                                teacher.FullName,
                                date,
                                jalaliDate,
                                dayName,
                                cursor,
                                actualEnd,
                                requiredDurationMinutes,
                                room?.Id ?? win.RoomId,
                                room?.Name ?? win.Room?.Name,
                                false,
                                teacherCollision?.Id,
                                null));
                        }
                    }
                }

                cursor = cursor.AddMinutes(requiredDurationMinutes);
            }
        }

        var openManualSessions = existingSessions
            .Where(s => s.TeacherId == teacherId
                        && s.BookingStatus == SessionBookingStatus.Open
                        && s.StudentId is null
                        && (!instrumentId.HasValue || s.InstrumentId == null || s.InstrumentId == instrumentId.Value)
                        && s.DurationMinutes == requiredDurationMinutes
                        && !result.Any(r => r.StartTime == s.StartTime))
            .ToList();

        foreach (var open in openManualSessions)
        {
            var roomObj = activeRooms.FirstOrDefault(r => r.Id == open.RoomId);
            if (instrumentId.HasValue && roomObj is not null &&
                !IsRoomCompatibleWithInstrument(roomObj, instrumentId.Value))
                continue;

            result.Add(new GeneratedSlotDto(
                open.TeacherAvailabilityId,
                teacherId,
                teacher.FullName,
                date,
                jalaliDate,
                dayName,
                open.StartTime,
                open.EndTime,
                open.DurationMinutes,
                open.RoomId,
                roomObj?.Name,
                false,
                open.Id,
                null));
        }

        return result.OrderBy(s => s.StartTime).ToList();
    }

    public async Task<bool> IsTimeWithinTeacherAvailabilityAsync(
        int teacherId,
        DateOnly date,
        TimeOnly startTime,
        TimeOnly endTime,
        int? roomId,
        int? excludeSessionId = null,
        CancellationToken ct = default)
    {
        if (endTime <= startTime)
            return false;

        var rules = await _db.TeacherAvailabilities
            .AsNoTracking()
            .Where(a => a.TeacherId == teacherId
                        && a.IsActive
                        && a.DayOfWeek == date.DayOfWeek
                        && (!a.EffectiveStartDate.HasValue || a.EffectiveStartDate.Value <= date)
                        && (!a.EffectiveEndDate.HasValue || a.EffectiveEndDate.Value >= date))
            .ToListAsync(ct);

        var exceptions = await _db.TeacherAvailabilityExceptions
            .AsNoTracking()
            .Where(e => e.TeacherId == teacherId && e.ExceptionDate == date)
            .ToListAsync(ct);

        var fullDayUnavailable = exceptions.Any(e =>
            e.ExceptionType == AvailabilityExceptionType.Unavailable
            && !e.StartTime.HasValue
            && !e.EndTime.HasValue);

        if (fullDayUnavailable)
            return false;

        var partialUnavailable = exceptions
            .Where(e => e.ExceptionType == AvailabilityExceptionType.Unavailable && e.StartTime.HasValue &&
                        e.EndTime.HasValue)
            .ToList();

        if (partialUnavailable.Any(ex => startTime < ex.EndTime!.Value && endTime > ex.StartTime!.Value))
            return false;

        var customHours = exceptions
            .Where(e => e.ExceptionType == AvailabilityExceptionType.CustomHours && e.StartTime.HasValue &&
                        e.EndTime.HasValue)
            .ToList();

        var fitsInWindow = customHours.Count > 0
            ? customHours.Any(ch => ch.StartTime!.Value <= startTime && endTime <= ch.EndTime!.Value)
            : rules.Any(r => r.StartTime <= startTime && endTime <= r.EndTime);

        if (fitsInWindow)
            return true;

        var duration = (int)(endTime - startTime).TotalMinutes;
        return await _db.ClassSessions.AsNoTracking().AnyAsync(s =>
            s.TeacherId == teacherId
            && s.Id != (excludeSessionId ?? 0)
            && s.SessionDate == date
            && s.BookingStatus == SessionBookingStatus.Open
            && s.StudentId == null
            && s.StartTime == startTime
            && s.DurationMinutes == duration, ct);
    }

    private static Room? ResolveCompatibleRoom(
        Room? preferredRoom,
        List<Room> activeRooms,
        int? instrumentId,
        List<ClassSession> sameDateSessions,
        List<StudentWeeklySchedule> sameDayWeeklySchedules,
        TimeOnly start,
        TimeOnly end)
    {
        bool IsRoomFree(Room r)
        {
            if (!r.IsActive || r.Capacity < 1) return false;
            if (instrumentId.HasValue && !IsRoomCompatibleWithInstrument(r, instrumentId.Value)) return false;
            var occupiedCount = sameDateSessions.Count(s => s.RoomId == r.Id && s.StartTime < end && s.EndTime > start)
                                + sameDayWeeklySchedules.Count(ws =>
                                    ws.RoomId == r.Id && ws.StartTime < end && ws.EndTime > start);
            return occupiedCount < r.Capacity;
        }

        if (preferredRoom is not null)
        {
            var hydrated = activeRooms.FirstOrDefault(r => r.Id == preferredRoom.Id) ?? preferredRoom;
            return IsRoomFree(hydrated) ? hydrated : null;
        }

        return activeRooms.FirstOrDefault(IsRoomFree);
    }

    private static bool IsRoomCompatibleWithInstrument(Room room, int instrumentId)
        => room.RoomInstruments.Count == 0 || room.RoomInstruments.Any(ri => ri.InstrumentId == instrumentId);

    private async Task<bool> HasAnyFutureBookedInWindowAsync(
        int teacherId,
        DayOfWeek dayOfWeek,
        TimeOnly start,
        TimeOnly end,
        DateOnly? effectiveStart,
        DateOnly? effectiveEnd,
        DateOnly fromDate,
        CancellationToken ct)
    {
        var candidates = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.TeacherId == teacherId
                        && s.SessionDate >= fromDate
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday)
            .ToListAsync(ct);

        var hasSession = candidates.Any(s =>
            s.SessionDate.DayOfWeek == dayOfWeek
            && (!effectiveStart.HasValue || s.SessionDate >= effectiveStart.Value)
            && (!effectiveEnd.HasValue || s.SessionDate <= effectiveEnd.Value)
            && s.StartTime < end
            && s.EndTime > start);

        if (hasSession)
            return true;

        var weeklyCandidates = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Where(ws => ws.TeacherId == teacherId
                         && ws.IsActive
                         && ws.DayOfWeek == dayOfWeek
                         && (!ws.EndDate.HasValue || ws.EndDate.Value >= fromDate))
            .ToListAsync(ct);

        return weeklyCandidates.Any(ws =>
            ws.StartTime < end
            && ws.EndTime > start
            && (!effectiveEnd.HasValue || ws.StartDate <= effectiveEnd.Value));
    }

    private async Task<bool> HasBookedSessionsOutsideWindowAsync(
        int teacherId,
        DayOfWeek oldDay,
        TimeOnly oldStart,
        TimeOnly oldEnd,
        DateOnly? oldEffectiveStart,
        DateOnly? oldEffectiveEnd,
        DateOnly fromDate,
        DayOfWeek? newDay,
        TimeOnly? newStart,
        TimeOnly? newEnd,
        DateOnly? newEffectiveStart,
        DateOnly? newEffectiveEnd,
        CancellationToken ct)
    {
        var candidates = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.TeacherId == teacherId
                        && s.SessionDate >= fromDate
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday)
            .ToListAsync(ct);

        var affected = candidates.Where(s =>
            s.SessionDate.DayOfWeek == oldDay
            && (!oldEffectiveStart.HasValue || s.SessionDate >= oldEffectiveStart.Value)
            && (!oldEffectiveEnd.HasValue || s.SessionDate <= oldEffectiveEnd.Value)
            && s.StartTime < oldEnd
            && s.EndTime > oldStart).ToList();

        var weeklyCandidates = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Where(ws => ws.TeacherId == teacherId
                         && ws.IsActive
                         && ws.DayOfWeek == oldDay
                         && (!ws.EndDate.HasValue || ws.EndDate.Value >= fromDate))
            .ToListAsync(ct);

        var affectedWeekly = weeklyCandidates.Where(ws =>
            ws.StartTime < oldEnd
            && ws.EndTime > oldStart
            && (!oldEffectiveEnd.HasValue || ws.StartDate <= oldEffectiveEnd.Value)).ToList();

        if (affected.Count == 0 && affectedWeekly.Count == 0)
            return false;

        if (!newDay.HasValue || !newStart.HasValue || !newEnd.HasValue)
            return true;

        if (newDay.Value != oldDay)
            return true;

        var sessionOutside = affected.Any(s =>
            s.StartTime < newStart.Value
            || s.EndTime > newEnd.Value
            || (newEffectiveStart.HasValue && s.SessionDate < newEffectiveStart.Value)
            || (newEffectiveEnd.HasValue && s.SessionDate > newEffectiveEnd.Value));

        if (sessionOutside)
            return true;

        return affectedWeekly.Any(ws =>
            ws.StartTime < newStart.Value
            || ws.EndTime > newEnd.Value);
    }
}