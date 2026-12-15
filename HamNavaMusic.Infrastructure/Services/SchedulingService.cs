using System.Data;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Infrastructure.Services;

public partial class SchedulingService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    ITeacherAvailabilityService availability,
    IDashboardNavigationService nav,
    IPricingService? pricing = null) : ISchedulingService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly ITeacherAvailabilityService _availability = availability;
    private readonly IDashboardNavigationService _nav = nav;
    private readonly IPricingService _pricing = pricing ?? new PricingService(db, jalali, nav);

    public async Task<List<CalendarSessionDto>> GetCalendarSessionsAsync(
        int currentUserId,
        UserRole currentRole,
        DateOnly startDate,
        DateOnly endDate,
        int? teacherId = null,
        int? studentId = null,
        int? instrumentId = null,
        AttendanceStatus? attendanceStatus = null,
        SessionType? sessionType = null,
        CancellationToken ct = default)
    {
        var query = _db.ClassSessions
            .AsNoTracking()
            .Include(s => s.Teacher)
            .Include(s => s.Student)
            .Include(s => s.Room)
            .Include(s => s.Instrument)
            .Where(s => s.SessionDate >= startDate && s.SessionDate <= endDate);

        query = currentRole switch
        {
            UserRole.Admin => teacherId.HasValue ? query.Where(s => s.TeacherId == teacherId.Value) : query,
            UserRole.Teacher => query.Where(s => s.TeacherId == currentUserId),
            UserRole.Student => query.Where(s => s.StudentId == currentUserId),
            _ => query.Where(_ => false)
        };

        if (studentId.HasValue && currentRole != UserRole.Student)
            query = query.Where(s => s.StudentId == studentId.Value);

        if (instrumentId.HasValue)
            query = query.Where(s => s.InstrumentId == instrumentId.Value);

        if (attendanceStatus.HasValue)
            query = query.Where(s => s.AttendanceStatus == attendanceStatus.Value);

        if (sessionType.HasValue)
            query = query.Where(s => s.SessionType == sessionType.Value);

        var items = await query
            .OrderBy(s => s.SessionDate)
            .ThenBy(s => s.StartTime)
            .ToListAsync(ct);

        var result = items.Select(s => MapToDto(s, currentUserId, currentRole)).ToList();

        // Project recurring StudentWeeklySchedules that do not yet have a materialized ClassSession on a given date
        if ((!attendanceStatus.HasValue || attendanceStatus.Value == AttendanceStatus.Pending)
            && (!sessionType.HasValue || sessionType.Value == SessionType.Regular))
        {
            var wsQuery = _db.StudentWeeklySchedules
                .AsNoTracking()
                .Include(ws => ws.Teacher)
                .Include(ws => ws.Student)
                .Include(ws => ws.Room)
                .Include(ws => ws.Instrument)
                .Where(ws => ws.IsActive
                             && ws.StartDate <= endDate
                             && (!ws.EndDate.HasValue || ws.EndDate.Value >= startDate));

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

            var weeklySchedules = await wsQuery.ToListAsync(ct);
            if (weeklySchedules.Count > 0)
            {
                var existingKeys = items
                    .Where(s => s.WeeklyScheduleId.HasValue)
                    .Select(s => (s.WeeklyScheduleId!.Value, s.SessionDate))
                    .ToHashSet();

                var wsIds = weeklySchedules.Select(ws => ws.Id).ToList();
                var rescheduledKeys = await GetRescheduledWeeklyOccurrenceKeysAsync(_db, wsIds, startDate, endDate, ct);
                existingKeys.UnionWith(rescheduledKeys);

                for (var d = startDate; d <= endDate; d = d.AddDays(1))
                {
                    foreach (var ws in weeklySchedules)
                    {
                        if (ws.DayOfWeek != d.DayOfWeek || d < ws.StartDate ||
                            (ws.EndDate.HasValue && d > ws.EndDate.Value))
                            continue;

                        if (existingKeys.Contains((ws.Id, d)))
                            continue;

                        var alreadyHasSession = items.Any(s =>
                            s.SessionDate == d
                            && s.StudentId == ws.StudentId
                            && s.TeacherId == ws.TeacherId
                            && s.StartTime == ws.StartTime);

                        if (alreadyHasSession)
                            continue;

                        result.Add(MapProjectedWeeklyToDto(ws, d, currentUserId, currentRole));
                    }
                }
            }
        }

        return result
            .OrderBy(r => r.SessionDate)
            .ThenBy(r => r.StartTime)
            .ToList();
    }

    public async Task<CalendarFilterOptionsDto> GetFilterOptionsAsync(int currentUserId, UserRole currentRole,
        CancellationToken ct = default)
    {
        var teachers = currentRole == UserRole.Admin
            ? await _db.Users.AsNoTracking()
                .Where(u => u.Role == UserRole.Teacher && u.IsActive)
                .OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
                .Select(u => new LookupItemDto(u.Id, $"{u.FirstName} {u.LastName}", u.PhoneNumber))
                .ToListAsync(ct)
            : [];

        List<LookupItemDto> students = [];
        if (currentRole == UserRole.Admin)
        {
            students = await _db.Users.AsNoTracking()
                .Where(u => u.Role == UserRole.Student && u.IsActive)
                .OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
                .Select(u => new LookupItemDto(u.Id, $"{u.FirstName} {u.LastName}", u.PhoneNumber))
                .ToListAsync(ct);
        }
        else if (currentRole == UserRole.Teacher)
        {
            students = await _db.StudentEnrollments.AsNoTracking()
                .Where(e => e.TeacherId == currentUserId && e.IsActive)
                .Include(e => e.Student)
                .Select(e =>
                    new LookupItemDto(e.StudentId, $"{e.Student.FirstName} {e.Student.LastName}", e.Instrument.Name))
                .Distinct()
                .ToListAsync(ct);
        }

        IQueryable<Instrument> instrumentQuery = _db.Instruments.AsNoTracking().Where(i => i.IsActive);
        if (currentRole == UserRole.Teacher)
        {
            var teacherInstrumentIds = _db.TeacherInstruments
                .Where(ti => ti.TeacherId == currentUserId)
                .Select(ti => ti.InstrumentId)
                .Union(_db.StudentEnrollments
                    .Where(e => e.TeacherId == currentUserId && e.IsActive)
                    .Select(e => e.InstrumentId))
                .Union(_db.ClassSessions
                    .Where(s => s.TeacherId == currentUserId && s.InstrumentId.HasValue)
                    .Select(s => s.InstrumentId!.Value));

            instrumentQuery = instrumentQuery.Where(i => teacherInstrumentIds.Contains(i.Id));
        }
        else if (currentRole == UserRole.Student)
        {
            var studentInstrumentIds = _db.StudentInstruments
                .Where(si => si.StudentId == currentUserId)
                .Select(si => si.InstrumentId)
                .Union(_db.StudentEnrollments
                    .Where(e => e.StudentId == currentUserId && e.IsActive)
                    .Select(e => e.InstrumentId))
                .Union(_db.ClassSessions
                    .Where(s => s.StudentId == currentUserId && s.InstrumentId.HasValue)
                    .Select(s => s.InstrumentId!.Value));

            instrumentQuery = instrumentQuery.Where(i => studentInstrumentIds.Contains(i.Id));
        }

        var instruments = await instrumentQuery
            .OrderBy(i => i.SortOrder)
            .Select(i => new LookupItemDto(i.Id, i.Name, i.EnglishName))
            .ToListAsync(ct);

        var rooms = await _db.Rooms.AsNoTracking()
            .Where(r => r.IsActive)
            .OrderBy(r => r.Code)
            .Select(r => new LookupItemDto(r.Id, r.Name, r.Code))
            .ToListAsync(ct);

        return new CalendarFilterOptionsDto(teachers, students, instruments, rooms);
    }

    public async Task<CalendarSessionDto?> GetSessionDetailsAsync(int sessionId, int currentUserId,
        UserRole currentRole, CancellationToken ct = default)
    {
        if (sessionId < 0 && TryDecodeProjectedSessionId(sessionId, out var wsId, out var occDate))
        {
            var ws = await _db.StudentWeeklySchedules
                .AsNoTracking()
                .Include(x => x.Teacher)
                .Include(x => x.Student)
                .Include(x => x.Room)
                .Include(x => x.Instrument)
                .FirstOrDefaultAsync(x => x.Id == wsId && x.IsActive, ct);

            if (ws is null)
                return null;

            var allowed = currentRole switch
            {
                UserRole.Admin => true,
                UserRole.Teacher => ws.TeacherId == currentUserId,
                UserRole.Student => ws.StudentId == currentUserId,
                _ => false
            };

            return allowed ? MapProjectedWeeklyToDto(ws, occDate, currentUserId, currentRole) : null;
        }

        var s = await _db.ClassSessions
            .AsNoTracking()
            .Include(x => x.Teacher)
            .Include(x => x.Student)
            .Include(x => x.Room)
            .Include(x => x.Instrument)
            .FirstOrDefaultAsync(x => x.Id == sessionId, ct);

        if (s is null)
            return null;

        if (!CanViewSession(s, currentUserId, currentRole))
            return null;

        return MapToDto(s, currentUserId, currentRole);
    }

    public async Task<ServiceResult> RescheduleSessionAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        DateOnly targetDate,
        TimeOnly targetStartTime,
        int? targetRoomId,
        string? reason,
        bool requireTeacherAvailability = true,
        CancellationToken ct = default,
        int? targetTeacherId = null)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher && actorRole != UserRole.Student)
            return new ServiceResult(false, "شما مجاز به جابه‌جایی جلسات نیستید.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        if (sessionId < 0 && TryDecodeProjectedSessionId(sessionId, out var projectedWsId, out var projectedDate))
        {
            var materialized = await EnsureWeeklyOccurrenceSessionAsync(projectedWsId, projectedDate, ct);
            if (materialized is null)
                return new ServiceResult(false, "جلسه هفتگی مورد نظر یافت نشد.");
            sessionId = materialized.Id;
        }

        var session = await _db.ClassSessions
            .Include(s => s.Enrollment)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null)
            return new ServiceResult(false, "جلسه مورد نظر یافت نشد.");

        if (actorRole == UserRole.Student && session.StudentId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به تغییر زمان جلسات خودتان هستید.");

        var effectiveTeacherId = targetTeacherId ?? session.TeacherId;

        if (actorRole == UserRole.Teacher && session.TeacherId != actorUserId && effectiveTeacherId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به مدیریت جلسات خودتان هستید.");

        if (session.BookingStatus == SessionBookingStatus.Cancelled ||
            session.AttendanceStatus == AttendanceStatus.ClassCancelled)
            return new ServiceResult(false, "جلسات لغوشده قابل جابه‌جایی نیستند.");

        if (session.AttendanceStatus != AttendanceStatus.Pending)
            return new ServiceResult(false, "این جلسه قبلاً ثبت حضور و غیاب شده است و امکان جابه‌جایی آن وجود ندارد.");

        if (effectiveTeacherId != session.TeacherId)
        {
            var teacherValid = await _db.Users.AnyAsync(u =>
                u.Id == effectiveTeacherId && u.Role == UserRole.Teacher && u.IsActive, ct);
            if (!teacherValid)
                return new ServiceResult(false, "استاد انتخاب‌شده در سیستم یافت نشد یا غیرفعال است.");

            if (session.InstrumentId.HasValue)
            {
                var teachesInstrument = await _db.TeacherInstruments.AnyAsync(ti =>
                    ti.TeacherId == effectiveTeacherId && ti.InstrumentId == session.InstrumentId.Value, ct);
                if (!teachesInstrument)
                    return new ServiceResult(false, "استاد انتخاب‌شده مدرس ساز این کلاس نیست.");
            }
        }
        else if (session.StudentId.HasValue && actorRole == UserRole.Teacher)
        {
            var belongsToTeacher = await _db.StudentEnrollments.AnyAsync(e =>
                e.StudentId == session.StudentId.Value && e.TeacherId == actorUserId && e.IsActive, ct);
            if (!belongsToTeacher && session.TeacherId != actorUserId)
                return new ServiceResult(false, "این هنرجو متعلق به شما نیست.");
        }

        if (session.EnrollmentId.HasValue && session.Enrollment is not null && !session.Enrollment.IsActive)
            return new ServiceResult(false, "ثبت‌نام هنرجو غیرفعال است.");

        var targetEndTime = targetStartTime.AddMinutes(session.DurationMinutes);
        if (targetEndTime <= targetStartTime)
            return new ServiceResult(false, "ساعت انتخاب‌شده نامعتبر است و از نیمه‌شب عبور می‌کند.");

        if (requireTeacherAvailability)
        {
            var isWithinAvailability = await _availability.IsTimeWithinTeacherAvailabilityAsync(
                effectiveTeacherId, targetDate, targetStartTime, targetEndTime, targetRoomId ?? session.RoomId,
                session.Id, ct);

            if (!isWithinAvailability)
                return new ServiceResult(false,
                    "زمان انتخاب‌شده در برنامه زمان‌های آزاد و بدون استثنای استاد قرار ندارد.");
        }

        // Teacher conflict check
        var teacherConflict = await _db.ClassSessions.AnyAsync(s =>
            s.Id != session.Id
            && s.TeacherId == effectiveTeacherId
            && s.SessionDate == targetDate
            && s.BookingStatus != SessionBookingStatus.Cancelled
            && s.AttendanceStatus != AttendanceStatus.ClassCancelled
            && s.StartTime < targetEndTime
            && s.EndTime > targetStartTime, ct);

        if (teacherConflict)
            return new ServiceResult(false, "استاد در تاریخ و ساعت انتخاب‌شده جلسه دیگری دارد.");

        var teacherWeeklyConflicts = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Where(ws => ws.IsActive
                         && ws.Id != session.WeeklyScheduleId
                         && ws.TeacherId == effectiveTeacherId
                         && ws.DayOfWeek == targetDate.DayOfWeek
                         && ws.StartDate <= targetDate
                         && (!ws.EndDate.HasValue || ws.EndDate.Value >= targetDate)
                         && ws.StartTime < targetEndTime
                         && ws.EndTime > targetStartTime)
            .Select(ws => ws.Id)
            .ToListAsync(ct);

        if (teacherWeeklyConflicts.Count > 0)
        {
            var movedAway = await GetRescheduledWeeklyOccurrenceKeysAsync(_db, teacherWeeklyConflicts, targetDate, targetDate, ct);
            if (teacherWeeklyConflicts.Any(wsId => !movedAway.Contains((wsId, targetDate))))
                return new ServiceResult(false, "استاد در تاریخ و ساعت انتخاب‌شده برنامه هفتگی دیگری دارد.");
        }

        // Student conflict check
        if (session.StudentId.HasValue)
        {
            var studentConflict = await _db.ClassSessions.AnyAsync(s =>
                s.Id != session.Id
                && s.StudentId == session.StudentId.Value
                && s.SessionDate == targetDate
                && s.BookingStatus != SessionBookingStatus.Cancelled
                && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                && s.StartTime < targetEndTime
                && s.EndTime > targetStartTime, ct);

            if (studentConflict)
                return new ServiceResult(false, "هنرجو در این تاریخ و ساعت کلاس هم‌زمان دیگری دارد.");

            var studentWeeklyConflicts = await _db.StudentWeeklySchedules
                .AsNoTracking()
                .Where(ws => ws.IsActive
                             && ws.Id != session.WeeklyScheduleId
                             && ws.StudentId == session.StudentId.Value
                             && ws.DayOfWeek == targetDate.DayOfWeek
                             && ws.StartDate <= targetDate
                             && (!ws.EndDate.HasValue || ws.EndDate.Value >= targetDate)
                             && ws.StartTime < targetEndTime
                             && ws.EndTime > targetStartTime)
                .Select(ws => ws.Id)
                .ToListAsync(ct);

            if (studentWeeklyConflicts.Count > 0)
            {
                var movedAway = await GetRescheduledWeeklyOccurrenceKeysAsync(_db, studentWeeklyConflicts, targetDate, targetDate, ct);
                if (studentWeeklyConflicts.Any(wsId => !movedAway.Contains((wsId, targetDate))))
                    return new ServiceResult(false, "هنرجو در این تاریخ و ساعت برنامه هفتگی هم‌زمان دیگری دارد.");
            }
        }

        // Room validation
        var effectiveRoomId = targetRoomId ?? session.RoomId;
        if (effectiveRoomId.HasValue)
        {
            var roomCheck = await ValidateRoomAsync(effectiveRoomId.Value, session.InstrumentId, targetDate,
                targetStartTime, targetEndTime, session.Id, ct);
            if (!roomCheck.Success)
                return roomCheck;
        }

        var prevDate = session.SessionDate;
        var prevStart = session.StartTime;
        var prevEnd = session.EndTime;
        var prevRoomId = session.RoomId;

        session.TeacherId = effectiveTeacherId;
        session.SessionDate = targetDate;
        session.StartTime = targetStartTime;
        session.EndTime = targetEndTime;
        session.RoomId = effectiveRoomId;
        session.ConcurrencyStamp = Guid.NewGuid();
        session.UpdatedAt = DateTimeOffset.UtcNow;

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "Rescheduled",
            PreviousDate = prevDate,
            PreviousStartTime = prevStart,
            PreviousEndTime = prevEnd,
            PreviousRoomId = prevRoomId,
            PreviousStudentId = session.StudentId,
            NewDate = targetDate,
            NewStartTime = targetStartTime,
            NewEndTime = targetEndTime,
            NewRoomId = effectiveRoomId,
            NewStudentId = session.StudentId,
            ChangedByUserId = actorUserId,
            ChangedByRole = actorRole,
            Reason = string.IsNullOrWhiteSpace(reason) ? "جابه‌جایی در تقویم" : reason.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        });

        try
        {
            await _db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ServiceResult(false,
                "این جلسه هم‌زمان توسط کاربر دیگری تغییر داده شده است. لطفاً تقویم را بروزرسانی کنید.");
        }

        await _nav.LogAuditAsync(actorUserId, actorRole, "RescheduleSession", nameof(ClassSession),
            session.Id.ToString(),
            $"{prevDate} {prevStart} -> {targetDate} {targetStartTime}", null, ct);

        if (session.StudentId.HasValue)
        {
            await _nav.NotifyUserAsync(
                session.StudentId.Value,
                "تغییر زمان جلسه کلاس",
                $"زمان جلسه شما به تاریخ {_jalali.FormatJalaliDate(targetDate)} ساعت {_jalali.FormatTime(targetStartTime)} منتقل شد.",
                "Scheduling",
                "/Calendar",
                ct);
        }

        return new ServiceResult(true, "جلسه با موفقیت به زمان جدید منتقل شد.", session.Id);
    }

    public async Task<ServiceResult> CreateOpenSessionAsync(
        int actorUserId,
        UserRole actorRole,
        int teacherId,
        DateOnly date,
        TimeOnly startTime,
        int durationMinutes,
        int? roomId,
        int? instrumentId,
        SessionType sessionType = SessionType.Regular,
        int? originalSessionId = null,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorUserId != teacherId)
            return new ServiceResult(false, "شما مجاز به ایجاد جلسه برای استاد دیگری نیستید.");

        if (durationMinutes < 15 || durationMinutes > 180)
            return new ServiceResult(false, "مدت جلسه نامعتبر است.");

        var endTime = startTime.AddMinutes(durationMinutes);
        if (endTime <= startTime)
            return new ServiceResult(false, "ساعت شروع و پایان جلسه نامعتبر است.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var teacherConflict = await _db.ClassSessions.AnyAsync(s =>
            s.TeacherId == teacherId
            && s.SessionDate == date
            && s.BookingStatus != SessionBookingStatus.Cancelled
            && s.AttendanceStatus != AttendanceStatus.ClassCancelled
            && s.StartTime < endTime
            && s.EndTime > startTime, ct);

        if (teacherConflict)
            return new ServiceResult(false, "استاد در این بازه زمانی جلسه فعال دیگری دارد.");

        if (roomId.HasValue)
        {
            var roomCheck = await ValidateRoomAsync(roomId.Value, instrumentId, date, startTime, endTime, null, ct);
            if (!roomCheck.Success)
                return roomCheck;
        }

        var fallbackFee = await _pricing.GetFallbackSessionFeeAsync(teacherId, ct);
        var now = DateTimeOffset.UtcNow;

        var session = new ClassSession
        {
            TeacherId = teacherId,
            StudentId = null,
            EnrollmentId = null,
            RoomId = roomId,
            InstrumentId = instrumentId,
            SessionDate = date,
            StartTime = startTime,
            EndTime = endTime,
            DurationMinutes = durationMinutes,
            SessionType = sessionType,
            BookingStatus = SessionBookingStatus.Open,
            AttendanceStatus = AttendanceStatus.Pending,
            OriginalSessionId = originalSessionId,
            SessionFee = fallbackFee,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.ClassSessions.Add(session);
        await _db.SaveChangesAsync(ct);

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "CreateOpenSlot",
            NewDate = date,
            NewStartTime = startTime,
            NewEndTime = endTime,
            NewRoomId = roomId,
            ChangedByUserId = actorUserId,
            ChangedByRole = actorRole,
            Reason = "ایجاد کلاس خالی",
            CreatedAt = now
        });
        await _db.SaveChangesAsync(ct);

        if (tx is not null) await tx.CommitAsync(ct);
        return new ServiceResult(true, "کلاس خالی با موفقیت در تقویم ثبت شد.", session.Id);
    }

    public async Task<ServiceResult> AssignStudentToSessionAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        int studentId,
        SessionType? sessionType = null,
        int? originalSessionId = null,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به تخصیص هنرجو به کلاس نیستید.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var session = await _db.ClassSessions.FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null)
            return new ServiceResult(false, "کلاس مورد نظر یافت نشد.");

        if (actorRole == UserRole.Teacher && session.TeacherId != actorUserId)
            return new ServiceResult(false, "این کلاس متعلق به شما نیست.");

        if (session.BookingStatus != SessionBookingStatus.Open || session.StudentId.HasValue)
            return new ServiceResult(false,
                "هر کلاس دقیقاً ظرفیت یک هنرجو را دارد و این کلاس قبلاً به هنرجوی دیگری اختصاص یافته است.");

        var enrollment = await _db.StudentEnrollments
            .FirstOrDefaultAsync(e => e.StudentId == studentId && e.TeacherId == session.TeacherId && e.IsActive, ct);

        if (enrollment is null)
            return new ServiceResult(false, "این هنرجو ثبت‌نام فعالی نزد استاد مربوطه ندارد.");

        if (enrollment.RemainingSessions <= 0)
            return new ServiceResult(false, "تعداد جلسات باقی‌مانده در ثبت‌نام این هنرجو به پایان رسیده است.");

        if (session.RoomId.HasValue)
        {
            var roomCheck = await ValidateRoomAsync(session.RoomId.Value, enrollment.InstrumentId, session.SessionDate,
                session.StartTime, session.EndTime, session.Id, ct);
            if (!roomCheck.Success)
                return roomCheck;
        }

        var studentConflict = await _db.ClassSessions.AnyAsync(s =>
            s.Id != session.Id
            && s.StudentId == studentId
            && s.SessionDate == session.SessionDate
            && s.BookingStatus != SessionBookingStatus.Cancelled
            && s.AttendanceStatus != AttendanceStatus.ClassCancelled
            && s.StartTime < session.EndTime
            && s.EndTime > session.StartTime, ct);

        if (studentConflict)
            return new ServiceResult(false, "هنرجو در این ساعت کلاس هم‌زمان دیگری دارد.");

        session.StudentId = studentId;
        session.EnrollmentId = enrollment.Id;
        session.InstrumentId = enrollment.InstrumentId;
        session.SessionFee = enrollment.SessionFee;
        session.BookingStatus = SessionBookingStatus.Booked;
        if (sessionType.HasValue) session.SessionType = sessionType.Value;
        if (originalSessionId.HasValue) session.OriginalSessionId = originalSessionId.Value;
        session.ConcurrencyStamp = Guid.NewGuid();
        session.UpdatedAt = DateTimeOffset.UtcNow;

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "AssignStudent",
            NewDate = session.SessionDate,
            NewStartTime = session.StartTime,
            NewEndTime = session.EndTime,
            NewRoomId = session.RoomId,
            NewStudentId = studentId,
            ChangedByUserId = actorUserId,
            ChangedByRole = actorRole,
            Reason = "تخصیص هنرجو به کلاس خالی",
            CreatedAt = DateTimeOffset.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        await _nav.NotifyUserAsync(
            studentId,
            "ثبت کلاس جدید",
            $"کلاس شما در تاریخ {_jalali.FormatJalaliDate(session.SessionDate)} ساعت {_jalali.FormatTime(session.StartTime)} ثبت شد.",
            "Scheduling",
            "/Calendar",
            ct);

        return new ServiceResult(true, "هنرجو با موفقیت به کلاس اضافه شد.", session.Id);
    }

    public async Task<ServiceResult> RemoveStudentFromSessionAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        string? reason,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به خارج کردن هنرجو از جلسه نیستید.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var session = await _db.ClassSessions.FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null)
            return new ServiceResult(false, "جلسه یافت نشد.");

        if (actorRole == UserRole.Teacher && session.TeacherId != actorUserId)
            return new ServiceResult(false, "این کلاس متعلق به شما نیست.");

        if (!session.StudentId.HasValue)
            return new ServiceResult(false, "این کلاس در حال حاضر خالی است.");

        if (session.AttendanceStatus != AttendanceStatus.Pending)
            return new ServiceResult(false, "برای جلساتی که حضور و غیاب آن‌ها ثبت شده، نمی‌توان هنرجو را حذف کرد.");

        var prevStudentId = session.StudentId;
        session.StudentId = null;
        session.EnrollmentId = null;
        session.BookingStatus = SessionBookingStatus.Open;
        session.ConcurrencyStamp = Guid.NewGuid();
        session.UpdatedAt = DateTimeOffset.UtcNow;

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "RemoveStudent",
            PreviousDate = session.SessionDate,
            PreviousStartTime = session.StartTime,
            PreviousEndTime = session.EndTime,
            PreviousRoomId = session.RoomId,
            PreviousStudentId = prevStudentId,
            NewDate = session.SessionDate,
            NewStartTime = session.StartTime,
            NewEndTime = session.EndTime,
            NewRoomId = session.RoomId,
            NewStudentId = null,
            ChangedByUserId = actorUserId,
            ChangedByRole = actorRole,
            Reason = string.IsNullOrWhiteSpace(reason) ? "آزادسازی کلاس و حذف هنرجو از نوبت" : reason.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        if (prevStudentId.HasValue)
        {
            await _nav.NotifyUserAsync(
                prevStudentId.Value,
                "آزادسازی نوبت کلاس",
                $"نوبت کلاس تاریخ {_jalali.FormatJalaliDate(session.SessionDate)} ساعت {_jalali.FormatTime(session.StartTime)} تغییر وضعیت یافت.",
                "Scheduling",
                "/Calendar",
                ct);
        }

        return new ServiceResult(true, "هنرجو بدون حذف سوابق، از این نوبت خارج شد و کلاس به حالت خالی برگشت.");
    }

    public async Task<StudentBookingContextDto> GetStudentBookingContextAsync(int studentId,
        CancellationToken ct = default)
    {
        var enrollment = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId && e.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        var today = _jalali.TodayIran();
        var twoWeeksEnd = today.AddDays(14);
        var upcoming = await _db.ClassSessions
            .AsNoTracking()
            .Include(s => s.Teacher)
            .Include(s => s.Student)
            .Include(s => s.Room)
            .Include(s => s.Instrument)
            .Where(s => s.StudentId == studentId &&
                        s.SessionDate >= today &&
                        s.SessionDate <= twoWeeksEnd &&
                        s.BookingStatus == SessionBookingStatus.Booked)
            .OrderBy(s => s.SessionDate)
            .ThenBy(s => s.StartTime)
            .ToListAsync(ct);

        var upcomingDtos = upcoming.Select(s => MapToDto(s, studentId, UserRole.Student)).ToList();

        // Also include upcoming occurrences from active StudentWeeklySchedules for the next 2 weeks
        var activeSchedules = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Include(ws => ws.Teacher)
            .Include(ws => ws.Student)
            .Include(ws => ws.Room)
            .Include(ws => ws.Instrument)
            .Where(ws => ws.StudentId == studentId && ws.IsActive)
            .ToListAsync(ct);

        if (activeSchedules.Count > 0)
        {
            var materializedKeys = upcoming
                .Where(s => s.WeeklyScheduleId.HasValue)
                .Select(s => (s.WeeklyScheduleId!.Value, s.SessionDate))
                .ToHashSet();

            var endHorizon = twoWeeksEnd;
            for (var d = today; d <= endHorizon; d = d.AddDays(1))
            {
                foreach (var ws in activeSchedules)
                {
                    if (ws.DayOfWeek != d.DayOfWeek || d < ws.StartDate ||
                        (ws.EndDate.HasValue && d > ws.EndDate.Value))
                        continue;

                    if (materializedKeys.Contains((ws.Id, d)))
                        continue;

                    var alreadyReal = upcoming.Any(s =>
                        s.SessionDate == d && s.TeacherId == ws.TeacherId && s.StartTime == ws.StartTime);
                    if (alreadyReal)
                        continue;

                    upcomingDtos.Add(MapProjectedWeeklyToDto(ws, d, studentId, UserRole.Student));
                }
            }

            upcomingDtos = upcomingDtos
                .OrderBy(s => s.SessionDate)
                .ThenBy(s => s.StartTime)
                .ToList();
        }

        if (enrollment is null)
        {
            var studentInst = await _db.StudentInstruments
                .AsNoTracking()
                .Include(si => si.Instrument)
                .Where(si => si.StudentId == studentId && si.Instrument.IsActive)
                .OrderByDescending(si => si.CreatedAt)
                .FirstOrDefaultAsync(ct);

            return new StudentBookingContextDto(
                false, null, null, null, studentInst?.InstrumentId, studentInst?.Instrument.Name,
                0, 0, 0, 0, 0, upcomingDtos);
        }

        var totalAmount = enrollment.TotalAmount > 0
            ? enrollment.TotalAmount
            : enrollment.SessionFee * enrollment.TotalSessions;
        var planDur = enrollment.DurationMinutes > 0 ? enrollment.DurationMinutes : 20;
        var planName = !string.IsNullOrWhiteSpace(enrollment.PlanNameSnapshot)
            ? enrollment.PlanNameSnapshot
            : $"{JalaliDateService.ToPersianDigits(planDur)} دقیقه‌ای";

        return new StudentBookingContextDto(
            true,
            enrollment.Id,
            enrollment.TeacherId,
            enrollment.Teacher.FullName,
            enrollment.InstrumentId,
            enrollment.Instrument.Name,
            enrollment.RemainingSessions,
            enrollment.MaxAuthorizedAbsences,
            enrollment.UsedAuthorizedAbsences,
            enrollment.MaxReschedules,
            enrollment.UsedReschedules,
            upcomingDtos,
            planName,
            planDur,
            enrollment.SessionFee,
            totalAmount,
            enrollment.PaidAmount);
    }

    public async Task<ServiceResult> BookStudentSlotAsync(
        int studentId,
        DateOnly date,
        TimeOnly startTime,
        int? preferredRoomId = null,
        CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        if (date < today)
            return new ServiceResult(false, "امکان رزرو زمان در تاریخ گذشته وجود ندارد.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var enrollment = await _db.StudentEnrollments
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId && e.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        if (enrollment is null)
            return new ServiceResult(false,
                "شما هنوز ثبت‌نام فعالی نزد استاد ندارید. لطفاً با مدیریت آموزشگاه هماهنگ کنید.");

        if (enrollment.RemainingSessions <= 0)
            return new ServiceResult(false, "تعداد جلسات باقی‌مانده شما به پایان رسیده است.");

        var slots = await _availability.GenerateBookableSlotsAsync(
            enrollment.TeacherId, date, enrollment.InstrumentId, null, includeBooked: false, ct);

        var targetSlot = slots.FirstOrDefault(s => s.StartTime == startTime && !s.IsBooked);
        if (targetSlot is null)
            return new ServiceResult(false, "این بازه زمانی دیگر در دسترس نیست یا توسط هنرجوی دیگری رزرو شده است.");

        var endTime = targetSlot.EndTime;
        var roomId = preferredRoomId ?? targetSlot.RoomId;

        if (roomId.HasValue)
        {
            var roomCheck = await ValidateRoomAsync(roomId.Value, enrollment.InstrumentId, date, startTime, endTime,
                targetSlot.ExistingSessionId, ct);
            if (!roomCheck.Success)
                return roomCheck;
        }

        // Prevent simultaneous double booking on teacher or student
        var teacherCollision = await _db.ClassSessions.AnyAsync(s =>
            s.TeacherId == enrollment.TeacherId
            && s.SessionDate == date
            && s.BookingStatus == SessionBookingStatus.Booked
            && s.AttendanceStatus != AttendanceStatus.ClassCancelled
            && s.StartTime < endTime
            && s.EndTime > startTime, ct);

        if (teacherCollision)
            return new ServiceResult(false,
                "این ساعت هم‌اکنون توسط هنرجوی دیگری رزرو شد. لطفاً ساعت دیگری انتخاب کنید.");

        var studentCollision = await _db.ClassSessions.AnyAsync(s =>
            s.StudentId == studentId
            && s.SessionDate == date
            && s.BookingStatus == SessionBookingStatus.Booked
            && s.AttendanceStatus != AttendanceStatus.ClassCancelled
            && s.StartTime < endTime
            && s.EndTime > startTime, ct);

        if (studentCollision)
            return new ServiceResult(false, "شما در این تاریخ و ساعت کلاس هم‌زمان دیگری دارید.");

        var now = DateTimeOffset.UtcNow;
        ClassSession session;

        if (targetSlot.ExistingSessionId.HasValue)
        {
            session = await _db.ClassSessions.FirstAsync(s => s.Id == targetSlot.ExistingSessionId.Value, ct);
            if (session.BookingStatus != SessionBookingStatus.Open || session.StudentId.HasValue)
                return new ServiceResult(false, "این کلاس هم‌اکنون رزرو شده است.");

            session.StudentId = studentId;
            session.EnrollmentId = enrollment.Id;
            session.InstrumentId = enrollment.InstrumentId;
            session.RoomId = roomId ?? session.RoomId;
            session.SessionFee = enrollment.SessionFee;
            session.BookingStatus = SessionBookingStatus.Booked;
            session.ConcurrencyStamp = Guid.NewGuid();
            session.UpdatedAt = now;
        }
        else
        {
            session = new ClassSession
            {
                TeacherId = enrollment.TeacherId,
                StudentId = studentId,
                EnrollmentId = enrollment.Id,
                RoomId = roomId,
                InstrumentId = enrollment.InstrumentId,
                TeacherAvailabilityId = targetSlot.TeacherAvailabilityId,
                SessionDate = date,
                StartTime = startTime,
                EndTime = endTime,
                DurationMinutes = targetSlot.DurationMinutes,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                SessionFee = enrollment.SessionFee,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.ClassSessions.Add(session);
        }

        await _db.SaveChangesAsync(ct);

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "StudentSelfBook",
            NewDate = date,
            NewStartTime = startTime,
            NewEndTime = endTime,
            NewRoomId = session.RoomId,
            NewStudentId = studentId,
            ChangedByUserId = studentId,
            ChangedByRole = UserRole.Student,
            Reason = "رزرو زمان کلاس توسط هنرجو از برنامه استاد",
            CreatedAt = now
        });

        await _db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        await _nav.NotifyUserAsync(
            enrollment.TeacherId,
            "رزرو کلاس جدید توسط هنرجو",
            $"هنرجو نوبت تاریخ {_jalali.FormatJalaliDate(date)} ساعت {_jalali.FormatTime(startTime)} را رزرو کرد.",
            "Scheduling",
            "/Calendar",
            ct);

        return new ServiceResult(true,
            $"جلسه کلاس شما برای تاریخ {_jalali.FormatJalaliDate(date)} ساعت {_jalali.FormatTime(startTime)} با موفقیت رزرو شد.",
            session.Id);
    }

    private async Task<ServiceResult> ValidateRoomAsync(
        int roomId,
        int? instrumentId,
        DateOnly date,
        TimeOnly startTime,
        TimeOnly endTime,
        int? ignoreSessionId,
        CancellationToken ct)
    {
        var room = await _db.Rooms
            .AsNoTracking()
            .Include(r => r.RoomInstruments)
            .FirstOrDefaultAsync(r => r.Id == roomId && r.IsActive, ct);

        if (room is null)
            return new ServiceResult(false, "اتاق انتخاب‌شده یافت نشد یا غیرفعال است.");

        if (instrumentId.HasValue && room.RoomInstruments.Count > 0 &&
            !room.RoomInstruments.Any(ri => ri.InstrumentId == instrumentId.Value))
            return new ServiceResult(false, $"اتاق «{room.Name}» با ساز انتخاب‌شده سازگار نیست.");

        var occupied = await _db.ClassSessions.CountAsync(s =>
            s.Id != (ignoreSessionId ?? 0)
            && s.RoomId == roomId
            && s.SessionDate == date
            && s.BookingStatus != SessionBookingStatus.Cancelled
            && s.AttendanceStatus != AttendanceStatus.ClassCancelled
            && s.StartTime < endTime
            && s.EndTime > startTime, ct);

        if (occupied >= room.Capacity)
            return new ServiceResult(false, $"ظرفیت اتاق «{room.Name}» در این ساعت تکمیل است.");

        return new ServiceResult(true, string.Empty);
    }

    private static bool CanViewSession(ClassSession s, int userId, UserRole role) => role switch
    {
        UserRole.Admin => true,
        UserRole.Teacher => s.TeacherId == userId,
        UserRole.Student => s.StudentId == userId,
        _ => false
    };

    private CalendarSessionDto MapToDto(ClassSession s, int currentUserId, UserRole currentRole)
    {
        var canManage = currentRole == UserRole.Admin ||
                        (currentRole == UserRole.Teacher && s.TeacherId == currentUserId);
        return new CalendarSessionDto(
            s.Id,
            s.TeacherId,
            s.Teacher.FullName,
            s.StudentId,
            s.Student?.FullName,
            s.EnrollmentId,
            s.RoomId,
            s.Room?.Name,
            s.InstrumentId,
            s.Instrument?.Name,
            s.SessionDate,
            _jalali.FormatJalaliDate(s.SessionDate),
            _jalali.GetPersianDayOfWeekName(s.SessionDate.DayOfWeek),
            s.StartTime,
            s.EndTime,
            s.DurationMinutes,
            s.SessionType,
            GetSessionTypeLabel(s.SessionType),
            s.BookingStatus,
            GetBookingStatusLabel(s.BookingStatus),
            s.AttendanceStatus,
            GetAttendanceStatusLabel(s.AttendanceStatus),
            s.OriginalSessionId,
            s.AttendanceNotes,
            _jalali.FormatJalaliDateTime(s.UpdatedAt),
            canManage,
            canManage && s.AttendanceStatus == AttendanceStatus.Pending &&
            s.BookingStatus != SessionBookingStatus.Cancelled);
    }

    public static string GetSessionTypeLabel(SessionType type) => type switch
    {
        SessionType.Regular => "جلسه عادی",
        SessionType.MakeUp => "جلسه جبرانی",
        SessionType.Trial => "جلسه تعیین سطح",
        _ => ""
    };

    public static string GetBookingStatusLabel(SessionBookingStatus status) => status switch
    {
        SessionBookingStatus.Open => "کلاس خالی",
        SessionBookingStatus.Booked => "رزروشده",
        SessionBookingStatus.Cancelled => "لغوشده",
        _ => ""
    };

    public static string GetAttendanceStatusLabel(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Pending => "در انتظار ثبت",
        AttendanceStatus.Present => "حاضر",
        AttendanceStatus.AuthorizedAbsence => "غیبت موجه",
        AttendanceStatus.UnauthorizedAbsence => "غیبت غیرموجه",
        AttendanceStatus.ClassHoliday => "تعطیلی کلاس",
        AttendanceStatus.ClassCancelled => "لغو جلسه",
        _ => ""
    };
}