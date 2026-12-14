using System.Data;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Infrastructure.Services;

public class StudentRequestService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    ITeacherAvailabilityService availability,
    ISchedulingService scheduling,
    IAttendanceService attendance,
    IDashboardNavigationService nav) : IStudentRequestService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly ITeacherAvailabilityService _availability = availability;
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly IAttendanceService _attendance = attendance;
    private readonly IDashboardNavigationService _nav = nav;

    public async Task<List<StudentRequestItemDto>> GetRequestsAsync(
        int currentUserId,
        UserRole currentRole,
        StudentRequestStatus? statusFilter = null,
        CancellationToken ct = default)
    {
        var query = _db.StudentRequests
            .AsNoTracking()
            .Include(r => r.Student)
            .Include(r => r.Teacher)
            .Include(r => r.ProposedTeacher)
            .Include(r => r.ClassSession)
                .ThenInclude(s => s.Instrument)
            .Include(r => r.ProposedRoom)
            .AsQueryable();

        query = currentRole switch
        {
            UserRole.Admin => query,
            UserRole.Teacher => query.Where(r => r.TeacherId == currentUserId || r.ProposedTeacherId == currentUserId),
            UserRole.Student => query.Where(r => r.StudentId == currentUserId),
            _ => query.Where(_ => false)
        };

        if (statusFilter.HasValue)
            query = query.Where(r => r.Status == statusFilter.Value);

        var orderedQuery = query.OrderByDescending(r => r.CreatedAt);
        var list = currentRole == UserRole.Student
            ? await orderedQuery.ToListAsync(ct)
            : await orderedQuery.Take(150).ToListAsync(ct);

        var nowIran = _jalali.NowIran();
        return list.Select(r =>
        {
            var targetTeacherId = r.ProposedTeacherId ?? r.TeacherId;
            var sessionStartIran = new DateTimeOffset(r.ClassSession.SessionDate.ToDateTime(r.ClassSession.StartTime), nowIran.Offset);
            var isBeforeClassStart = sessionStartIran > nowIran;
            var canCancel = currentRole == UserRole.Student
                && r.StudentId == currentUserId
                && isBeforeClassStart
                && (r.Status == StudentRequestStatus.PendingReview
                    || (r.RequestType == StudentRequestType.AuthorizedAbsence
                        && (r.Status == StudentRequestStatus.Approved || r.Status == StudentRequestStatus.Completed)));

            return new StudentRequestItemDto(
                r.Id,
                r.StudentId,
                r.Student.FullName,
                r.TeacherId,
                r.Teacher.FullName,
                r.ProposedTeacherId,
                r.ProposedTeacher?.FullName,
                r.ClassSessionId,
                r.ClassSession.Instrument?.Name,
                _jalali.FormatJalaliDate(r.ClassSession.SessionDate),
                r.ClassSession.StartTime,
                r.ClassSession.EndTime,
                r.RequestType,
                r.RequestType == StudentRequestType.AuthorizedAbsence ? "درخواست غیبت موجه" : "درخواست تغییر زمان کلاس",
                r.Status,
                GetRequestStatusLabel(r.Status),
                r.ProposedDate,
                r.ProposedDate.HasValue ? _jalali.FormatJalaliDate(r.ProposedDate.Value) : null,
                r.ProposedStartTime,
                r.ProposedEndTime,
                r.ProposedRoom?.Name,
                r.Reason,
                r.ReviewerNotes,
                _jalali.FormatJalaliDateTime(r.CreatedAt),
                r.ReviewedAt.HasValue ? _jalali.FormatJalaliDateTime(r.ReviewedAt.Value) : null,
                canCancel,
                (currentRole == UserRole.Admin || (currentRole == UserRole.Teacher && targetTeacherId == currentUserId))
                    && r.Status == StudentRequestStatus.PendingReview
                    && r.SupersededByRequestId is null,
                r.ClassSession.SessionDate
            );
        }).ToList();
    }

    public async Task<List<AbsenceEligibleSessionDto>> GetAbsenceSessionsForNextMonthAsync(
        int studentId,
        CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var nextMonthEnd = today.AddDays(30);
        var nowIran = _jalali.NowIran();

        var sessions = await _db.ClassSessions
            .AsNoTracking()
            .Include(s => s.Teacher)
            .Include(s => s.Instrument)
            .Include(s => s.Enrollment)
            .Where(s => s.StudentId == studentId
                        && s.SessionDate >= today
                        && s.SessionDate <= nextMonthEnd
                        && s.BookingStatus != SessionBookingStatus.Cancelled)
            .OrderBy(s => s.SessionDate)
            .ThenBy(s => s.StartTime)
            .ToListAsync(ct);

        var activeWeeklySchedules = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Include(ws => ws.Teacher)
            .Include(ws => ws.Instrument)
            .Include(ws => ws.Enrollment)
            .Where(ws => ws.StudentId == studentId && ws.IsActive)
            .ToListAsync(ct);

        if (activeWeeklySchedules.Count > 0)
        {
            var materializedKeys = sessions
                .Where(s => s.WeeklyScheduleId.HasValue)
                .Select(s => (s.WeeklyScheduleId!.Value, s.SessionDate))
                .ToHashSet();

            var wsIds = activeWeeklySchedules.Select(ws => ws.Id).ToList();
            var rescheduledKeys = await SchedulingService.GetRescheduledWeeklyOccurrenceKeysAsync(
                _db, wsIds, today, nextMonthEnd, ct);
            materializedKeys.UnionWith(rescheduledKeys);

            for (var d = today; d <= nextMonthEnd; d = d.AddDays(1))
            {
                foreach (var ws in activeWeeklySchedules)
                {
                    if (ws.DayOfWeek != d.DayOfWeek || d < ws.StartDate || (ws.EndDate.HasValue && d > ws.EndDate.Value))
                        continue;

                    if (materializedKeys.Contains((ws.Id, d)))
                        continue;

                    var alreadyExists = sessions.Any(s => s.SessionDate == d && s.TeacherId == ws.TeacherId && s.StartTime == ws.StartTime);
                    if (alreadyExists)
                        continue;

                    sessions.Add(new ClassSession
                    {
                        Id = SchedulingService.EncodeProjectedSessionId(ws.Id, d),
                        TeacherId = ws.TeacherId,
                        Teacher = ws.Teacher,
                        StudentId = ws.StudentId,
                        EnrollmentId = ws.EnrollmentId,
                        Enrollment = ws.Enrollment,
                        RoomId = ws.RoomId,
                        InstrumentId = ws.InstrumentId,
                        Instrument = ws.Instrument,
                        WeeklyScheduleId = ws.Id,
                        SessionDate = d,
                        StartTime = ws.StartTime,
                        EndTime = ws.EndTime,
                        DurationMinutes = ws.DurationMinutes,
                        SessionType = SessionType.Regular,
                        BookingStatus = SessionBookingStatus.Booked,
                        AttendanceStatus = AttendanceStatus.Pending
                    });
                }
            }

            sessions = sessions
                .OrderBy(s => s.SessionDate)
                .ThenBy(s => s.StartTime)
                .Take(4)
                .ToList();
        }
        else
        {
            sessions = sessions.Take(4).ToList();
        }

        if (sessions.Count == 0)
            return [];

        var realSessionIds = sessions.Where(s => s.Id > 0).Select(s => s.Id).ToList();
        var activeRequestSessionIds = realSessionIds.Count > 0
            ? await _db.StudentRequests
                .AsNoTracking()
                .Where(r => realSessionIds.Contains(r.ClassSessionId)
                            && (r.Status == StudentRequestStatus.PendingReview
                                || (r.RequestType == StudentRequestType.AuthorizedAbsence
                                    && (r.Status == StudentRequestStatus.Approved || r.Status == StudentRequestStatus.Completed))))
                .Select(r => r.ClassSessionId)
                .Distinct()
                .ToListAsync(ct)
            : [];

        var activeSet = activeRequestSessionIds.ToHashSet();
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId && e.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .ToListAsync(ct);

        return sessions.Select(s =>
        {
            var hasActive = activeSet.Contains(s.Id);
            var sessionStartIran = new DateTimeOffset(s.SessionDate.ToDateTime(s.StartTime), nowIran.Offset);
            var hoursRemaining = (sessionStartIran - nowIran).TotalHours;

            var enrollment = s.Enrollment
                             ?? enrollments.FirstOrDefault(e => e.TeacherId == s.TeacherId)
                             ?? enrollments.FirstOrDefault();
            var maxQuota = enrollment?.MaxAuthorizedAbsences ?? setting.DefaultAuthorizedAbsenceQuota;
            var usedQuota = enrollment?.UsedAuthorizedAbsences ?? 0;

            string? ineligibleReason = null;
            if (hasActive || s.AttendanceStatus == AttendanceStatus.AuthorizedAbsence)
                ineligibleReason = "درخواست غیبت برای این جلسه ثبت شده است";
            else if (s.BookingStatus != SessionBookingStatus.Booked || s.AttendanceStatus != AttendanceStatus.Pending)
                ineligibleReason = "وضعیت جلسه قابل انتخاب نیست";
            else if (sessionStartIran <= nowIran)
                ineligibleReason = "زمان این جلسه گذشته است";
            else if (hoursRemaining < setting.AbsenceNoticeDeadlineHours)
                ineligibleReason = $"کمتر از {JalaliDateService.ToPersianDigits(setting.AbsenceNoticeDeadlineHours)} ساعت تا شروع کلاس";
            else if (usedQuota >= maxQuota)
                ineligibleReason = "سهمیه غیبت موجه دوره تکمیل شده است";

            return new AbsenceEligibleSessionDto(
                s.Id,
                s.SessionDate,
                _jalali.FormatJalaliDate(s.SessionDate),
                _jalali.GetPersianDayOfWeekName(s.SessionDate.DayOfWeek),
                s.StartTime,
                s.EndTime,
                s.DurationMinutes,
                s.Instrument?.Name ?? "ساز نامشخص",
                s.Teacher.FullName,
                s.AttendanceStatus,
                SchedulingService.GetAttendanceStatusLabel(s.AttendanceStatus),
                s.BookingStatus,
                ineligibleReason is null,
                ineligibleReason,
                hasActive);
        }).ToList();
    }

    public Task<ServiceResult> SubmitAuthorizedAbsenceRequestAsync(
        int studentId,
        int sessionId,
        string? reason,
        CancellationToken ct = default)
        => SubmitAuthorizedAbsenceRequestsAsync(studentId, [sessionId], reason, ct);

    public async Task<ServiceResult> SubmitAuthorizedAbsenceRequestsAsync(
        int studentId,
        IReadOnlyList<int> sessionIds,
        string? reason,
        CancellationToken ct = default)
    {
        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var rawIds = sessionIds?.Where(id => id != 0).Distinct().ToList() ?? [];
        if (rawIds.Count == 0)
            return new ServiceResult(false, "لطفاً یک جلسه واجد شرایط را انتخاب کنید.");

        var resolvedIds = new List<int>();
        foreach (var rawId in rawIds)
        {
            if (rawId > 0)
            {
                resolvedIds.Add(rawId);
            }
            else if (SchedulingService.TryDecodeProjectedSessionId(rawId, out var wsId, out var occDate))
            {
                var mat = await _scheduling.EnsureWeeklyOccurrenceSessionAsync(wsId, occDate, ct);
                if (mat is null || mat.StudentId != studentId)
                    return new ServiceResult(false, "جلسه هفتگی انتخاب‌شده معتبر نیست یا متعلق به شما نیست.");
                resolvedIds.Add(mat.Id);
            }
        }

        var distinctIds = resolvedIds.Distinct().ToList();
        if (distinctIds.Count == 0)
            return new ServiceResult(false, "لطفاً یک جلسه واجد شرایط را انتخاب کنید.");

        var sessions = await _db.ClassSessions
            .Include(s => s.Enrollment)
            .Include(s => s.Student)
            .Include(s => s.Instrument)
            .Where(s => distinctIds.Contains(s.Id))
            .ToListAsync(ct);

        if (sessions.Count != distinctIds.Count || sessions.Any(s => s.StudentId != studentId))
            return new ServiceResult(false, "جلسه انتخاب‌شده متعلق به شما نیست یا یافت نشد.");

        var nowIran = _jalali.NowIran();
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var activeEnrollments = await _db.StudentEnrollments
            .Where(e => e.StudentId == studentId && e.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .ToListAsync(ct);

        var existingActiveIds = await _db.StudentRequests
            .Where(r => distinctIds.Contains(r.ClassSessionId)
                        && (r.Status == StudentRequestStatus.PendingReview
                            || (r.RequestType == StudentRequestType.AuthorizedAbsence
                                && (r.Status == StudentRequestStatus.Approved || r.Status == StudentRequestStatus.Completed))))
            .Select(r => r.ClassSessionId)
            .ToListAsync(ct);

        if (existingActiveIds.Count > 0)
            return new ServiceResult(false, "برای جلسه انتخاب‌شده قبلاً درخواست غیبت ثبت شده است.");

        var enrollmentUsageCount = new Dictionary<int, int>();
        foreach (var session in sessions)
        {
            if (session.AttendanceStatus == AttendanceStatus.AuthorizedAbsence)
                return new ServiceResult(false, $"برای جلسه تاریخ {_jalali.FormatJalaliDate(session.SessionDate)} قبلاً غیبت موجه ثبت شده است.");

            if (session.BookingStatus != SessionBookingStatus.Booked || session.AttendanceStatus != AttendanceStatus.Pending)
                return new ServiceResult(false, $"جلسه تاریخ {_jalali.FormatJalaliDate(session.SessionDate)} قبلاً پردازش شده است و قابل انتخاب نیست.");

            var sessionStartIran = new DateTimeOffset(session.SessionDate.ToDateTime(session.StartTime), nowIran.Offset);
            if (sessionStartIran <= nowIran)
                return new ServiceResult(false, "ثبت درخواست غیبت موجه فقط برای جلسات آینده امکان‌پذیر است.");

            var hoursRemaining = (sessionStartIran - nowIran).TotalHours;
            if (hoursRemaining < setting.AbsenceNoticeDeadlineHours)
                return new ServiceResult(false, $"مهلت مجاز اعلام غیبت موجه (حداقل {JalaliDateService.ToPersianDigits(setting.AbsenceNoticeDeadlineHours)} ساعت قبل از کلاس) برای جلسه {_jalali.FormatJalaliDate(session.SessionDate)} به پایان رسیده است.");

            var enrollment = session.Enrollment
                             ?? activeEnrollments.FirstOrDefault(e => e.TeacherId == session.TeacherId)
                             ?? activeEnrollments.FirstOrDefault();
            var maxQuota = enrollment?.MaxAuthorizedAbsences ?? setting.DefaultAuthorizedAbsenceQuota;
            var usedQuota = enrollment?.UsedAuthorizedAbsences ?? 0;
            var key = enrollment?.Id ?? -session.TeacherId;
            enrollmentUsageCount[key] = enrollmentUsageCount.GetValueOrDefault(key) + 1;

            if (usedQuota + enrollmentUsageCount[key] > maxQuota)
                return new ServiceResult(false, "سهمیه غیبت موجه باقی‌مانده شما به پایان رسیده است.");
        }

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? string.Empty : reason.Trim();
        var createdRequests = new List<StudentRequest>();
        var nowUtc = DateTimeOffset.UtcNow;

        foreach (var session in sessions.OrderBy(s => s.SessionDate).ThenBy(s => s.StartTime))
        {
            var attReason = string.IsNullOrWhiteSpace(normalizedReason)
                ? "ثبت غیبت موجه توسط هنرجو"
                : $"ثبت غیبت موجه توسط هنرجو: {normalizedReason}";

            var attResult = await _attendance.ApplyStudentAuthorizedAbsenceChangeAsync(
                studentId,
                session.Id,
                AttendanceStatus.AuthorizedAbsence,
                attReason,
                null,
                ct);

            if (!attResult.Success)
                return attResult;

            var req = new StudentRequest
            {
                StudentId = studentId,
                TeacherId = session.TeacherId,
                ClassSessionId = session.Id,
                RequestType = StudentRequestType.AuthorizedAbsence,
                Status = StudentRequestStatus.Completed,
                Reason = normalizedReason,
                ReviewedByUserId = studentId,
                ReviewedAt = nowUtc,
                ReviewerNotes = "تأیید خودکار بدون نیاز به بررسی",
                CreatedAt = nowUtc
            };
            _db.StudentRequests.Add(req);
            createdRequests.Add(req);
        }

        await _db.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        var studentName = sessions[0].Student?.FullName ?? "هنرجو";
        foreach (var group in sessions.GroupBy(s => s.TeacherId))
        {
            var datesText = string.Join("، ", group.Select(s => _jalali.FormatJalaliDate(s.SessionDate)));
            await _nav.NotifyUserAsync(
                group.Key,
                "ثبت غیبت موجه توسط هنرجو",
                $"{studentName} برای جلسه/جلسات تاریخ {datesText} غیبت موجه ثبت کرد.",
                "Request",
                "/Requests",
                ct);
        }

        var firstId = createdRequests[0].Id;
        var msg = createdRequests.Count == 1
            ? "درخواست غیبت موجه شما با موفقیت ثبت و تأیید شد."
            : $"{JalaliDateService.ToPersianDigits(createdRequests.Count)} درخواست غیبت موجه با موفقیت ثبت و تأیید شد.";

        return new ServiceResult(true, msg, firstId);
    }

    public Task<List<RescheduleAvailableSlotDto>> GetAvailableRescheduleSlotsAsync(
        int studentId,
        int sessionId,
        DateOnly date,
        CancellationToken ct = default)
        => GetAvailableRescheduleSlotsAsync(studentId, sessionId, date, ownTeacherOnly: false, ct);

    public async Task<List<RescheduleAvailableSlotDto>> GetAvailableRescheduleSlotsAsync(
        int studentId,
        int sessionId,
        DateOnly date,
        bool ownTeacherOnly,
        CancellationToken ct = default)
    {
        ClassSession? session;
        if (sessionId < 0 && SchedulingService.TryDecodeProjectedSessionId(sessionId, out var wsId, out var occDate))
        {
            var ws = await _db.StudentWeeklySchedules
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == wsId && x.StudentId == studentId && x.IsActive, ct);
            if (ws is null || ws.DayOfWeek != occDate.DayOfWeek || occDate < ws.StartDate)
                return [];

            session = new ClassSession
            {
                Id = 0,
                TeacherId = ws.TeacherId,
                StudentId = ws.StudentId,
                InstrumentId = ws.InstrumentId,
                DurationMinutes = ws.DurationMinutes,
                SessionDate = occDate,
                StartTime = ws.StartTime,
                EndTime = ws.EndTime,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending
            };
        }
        else
        {
            session = await _db.ClassSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == sessionId && s.StudentId == studentId, ct);
        }

        if (session is null
            || session.BookingStatus != SessionBookingStatus.Booked
            || session.AttendanceStatus != AttendanceStatus.Pending)
            return [];

        var today = _jalali.TodayIran();
        if (date <= today)
            return [];

        List<int> teacherIds;
        if (ownTeacherOnly)
        {
            var ownTeacherId = await _db.StudentEnrollments
                .AsNoTracking()
                .Where(e => e.StudentId == studentId && e.IsActive)
                .OrderByDescending(e => e.UpdatedAt)
                .Select(e => (int?)e.TeacherId)
                .FirstOrDefaultAsync(ct) ?? session.TeacherId;
            teacherIds = [ownTeacherId];
        }
        else
        {
            teacherIds = await GetQualifiedTeacherIdsForSessionAsync(session, ct);
        }

        if (teacherIds.Count == 0)
            return [];

        var studentBusy = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.Id != session.Id
                        && s.StudentId == studentId
                        && s.SessionDate == date
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled)
            .Select(s => new { s.StartTime, s.EndTime })
            .ToListAsync(ct);

        var result = new List<RescheduleAvailableSlotDto>();

        foreach (var teacherId in teacherIds)
        {
            var slots = await _availability.GenerateRescheduleTwentyMinuteSlotsAsync(
                teacherId, date, session.InstrumentId, session.DurationMinutes, session.Id, ct);

            foreach (var slot in slots)
            {
                if (date == session.SessionDate
                    && slot.TeacherId == session.TeacherId
                    && slot.StartTime == session.StartTime)
                    continue;

                var hasStudentConflict = studentBusy.Any(b => b.StartTime < slot.EndTime && b.EndTime > slot.StartTime);
                if (hasStudentConflict)
                    continue;

                var intervalEnd = slot.StartTime.AddMinutes(20);
                result.Add(new RescheduleAvailableSlotDto(
                    slot.TeacherId,
                    slot.TeacherName,
                    date,
                    slot.JalaliDate,
                    slot.DayOfWeekName,
                    slot.StartTime,
                    intervalEnd,
                    slot.EndTime,
                    slot.DurationMinutes,
                    slot.RoomId,
                    slot.RoomName));
            }
        }

        return result
            .OrderBy(r => r.IntervalStart)
            .ThenBy(r => r.TeacherName)
            .ToList();
    }

    public async Task<Dictionary<string, int>> GetRescheduleSlotCountsByDateAsync(
        int studentId,
        int sessionId,
        DateOnly rangeStart,
        DateOnly rangeEnd,
        CancellationToken ct = default)
    {
        var counts = new Dictionary<string, int>();
        var today = _jalali.TodayIran();
        var minFuture = today.AddDays(1);
        var start = rangeStart < minFuture ? minFuture : rangeStart;

        for (var d = start; d <= rangeEnd; d = d.AddDays(1))
        {
            var slots = await GetAvailableRescheduleSlotsAsync(studentId, sessionId, d, ct);
            if (slots.Count > 0)
                counts[_jalali.FormatJalaliDate(d, persianDigits: false)] = slots.Count;
        }

        return counts;
    }

    public Task<ServiceResult> SubmitRescheduleRequestAsync(
        int studentId,
        int sessionId,
        DateOnly proposedDate,
        TimeOnly proposedStartTime,
        int? proposedRoomId,
        string? reason,
        CancellationToken ct = default)
        => SubmitRescheduleRequestAsync(studentId, sessionId, null, proposedDate, proposedStartTime, proposedRoomId, reason, ct);

    public async Task<ServiceResult> SubmitRescheduleRequestAsync(
        int studentId,
        int sessionId,
        int? proposedTeacherId,
        DateOnly proposedDate,
        TimeOnly proposedStartTime,
        int? proposedRoomId,
        string? reason,
        CancellationToken ct = default)
    {
        if (sessionId < 0 && SchedulingService.TryDecodeProjectedSessionId(sessionId, out var wsId, out var occDate))
        {
            var mat = await _scheduling.EnsureWeeklyOccurrenceSessionAsync(wsId, occDate, ct);
            if (mat is null || mat.StudentId != studentId)
                return new ServiceResult(false, "جلسه هفتگی انتخاب‌شده متعلق به شما نیست.");
            sessionId = mat.Id;
        }

        var session = await _db.ClassSessions
            .Include(s => s.Enrollment)
            .Include(s => s.Student)
            .Include(s => s.Instrument)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null || session.StudentId != studentId)
            return new ServiceResult(false, "جلسه انتخاب‌شده متعلق به شما نیست.");

        if (session.BookingStatus != SessionBookingStatus.Booked || session.AttendanceStatus != AttendanceStatus.Pending)
            return new ServiceResult(false, "این جلسه دیگر قابل جابه‌جایی نیست.");

        var nowIran = _jalali.NowIran();
        var sessionStartIran = new DateTimeOffset(session.SessionDate.ToDateTime(session.StartTime), nowIran.Offset);
        if (sessionStartIran <= nowIran)
            return new ServiceResult(false, "تنها جلسات آینده قابل تغییر زمان هستند.");

        var today = _jalali.TodayIran();
        if (proposedDate <= today)
            return new ServiceResult(false, "تاریخ پیشنهادی جدید باید از روزهای آینده (غیر از امروز و روزهای گذشته) باشد.");

        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var enrollment = session.Enrollment ?? await _db.StudentEnrollments
            .FirstOrDefaultAsync(e => e.StudentId == studentId && e.TeacherId == session.TeacherId && e.IsActive, ct);

        var maxReschedules = enrollment?.MaxReschedules ?? setting.DefaultRescheduleQuota;
        var usedReschedules = enrollment?.UsedReschedules ?? 0;
        if (usedReschedules >= maxReschedules)
            return new ServiceResult(false, "سهمیه تغییر زمان کلاس شما در این دوره تکمیل شده است.");

        var targetTeacherId = proposedTeacherId ?? session.TeacherId;
        if (targetTeacherId != session.TeacherId && targetTeacherId != enrollment?.TeacherId)
        {
            var qualifiedTeacherIds = await GetQualifiedTeacherIdsForSessionAsync(session, ct);
            if (!qualifiedTeacherIds.Contains(targetTeacherId))
                return new ServiceResult(false, "استاد انتخاب‌شده مدرس ساز این کلاس نیست.");
        }

        var availableSlots = await GetAvailableRescheduleSlotsAsync(studentId, sessionId, proposedDate, ct);
        var matchingSlot = availableSlots.FirstOrDefault(s =>
            s.TeacherId == targetTeacherId && s.IntervalStart == proposedStartTime);

        var proposedEndTime = proposedStartTime.AddMinutes(session.DurationMinutes);
        int? effectiveRoomId = proposedRoomId ?? matchingSlot?.RoomId;

        if (matchingSlot is null)
        {
            if (proposedEndTime <= proposedStartTime)
                return new ServiceResult(false, "ساعت پیشنهادی نامعتبر است.");

            var withinAvailability = await _availability.IsTimeWithinTeacherAvailabilityAsync(
                targetTeacherId, proposedDate, proposedStartTime, proposedEndTime, effectiveRoomId, session.Id, ct);
            if (!withinAvailability)
                return new ServiceResult(false, "زمان پیشنهادی در برنامه آزاد اساتید واجد شرایط موجود نیست یا با کلاس دیگری تداخل دارد.");

            var teacherConflict = await _db.ClassSessions.AnyAsync(s =>
                s.Id != session.Id
                && s.TeacherId == targetTeacherId
                && s.SessionDate == proposedDate
                && s.BookingStatus != SessionBookingStatus.Cancelled
                && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                && s.StartTime < proposedEndTime
                && s.EndTime > proposedStartTime, ct);
            if (teacherConflict)
                return new ServiceResult(false, "استاد انتخاب‌شده در این زمان کلاس دیگری دارد.");

            var studentConflict = await _db.ClassSessions.AnyAsync(s =>
                s.Id != session.Id
                && s.StudentId == studentId
                && s.SessionDate == proposedDate
                && s.BookingStatus == SessionBookingStatus.Booked
                && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                && s.StartTime < proposedEndTime
                && s.EndTime > proposedStartTime, ct);
            if (studentConflict)
                return new ServiceResult(false, "شما در زمان پیشنهادی جدید کلاس هم‌زمان دیگری دارید.");
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? "تغییر زمان کلاس توسط هنرجو" : reason.Trim();

        // Execute reschedule immediately without requiring teacher/admin approval
        var moveResult = await _scheduling.RescheduleSessionAsync(
            studentId,
            UserRole.Student,
            session.Id,
            proposedDate,
            proposedStartTime,
            effectiveRoomId,
            normalizedReason,
            requireTeacherAvailability: true,
            ct,
            targetTeacherId: targetTeacherId);

        if (!moveResult.Success)
            return moveResult;

        if (enrollment is not null)
        {
            enrollment.UsedReschedules += 1;
            enrollment.UpdatedAt = nowUtc;
        }

        // Supersede any legacy pending reschedule request(s) if present
        var previousPending = await _db.StudentRequests
            .Where(r => r.StudentId == studentId
                        && r.RequestType == StudentRequestType.Reschedule
                        && r.Status == StudentRequestStatus.PendingReview)
            .ToListAsync(ct);

        var req = new StudentRequest
        {
            StudentId = studentId,
            TeacherId = session.TeacherId,
            ProposedTeacherId = targetTeacherId,
            ClassSessionId = session.Id,
            RequestType = StudentRequestType.Reschedule,
            Status = StudentRequestStatus.Completed,
            ProposedDate = proposedDate,
            ProposedStartTime = proposedStartTime,
            ProposedEndTime = proposedEndTime,
            ProposedRoomId = effectiveRoomId,
            Reason = normalizedReason,
            ReviewedByUserId = studentId,
            ReviewedAt = nowUtc,
            ReviewerNotes = "اعمال خودکار بدون نیاز به تأیید",
            CreatedAt = nowUtc
        };

        _db.StudentRequests.Add(req);
        await _db.SaveChangesAsync(ct);

        if (previousPending.Count > 0)
        {
            foreach (var prev in previousPending)
            {
                prev.Status = StudentRequestStatus.Superseded;
                prev.SupersededByRequestId = req.Id;
                prev.ReviewedAt = nowUtc;
                prev.ReviewerNotes = "جایگزین‌شده با تغییر زمان جدید هنرجو";
            }
            await _db.SaveChangesAsync(ct);
        }

        // Notify relevant teacher(s) and manager(s) for awareness
        var studentName = session.Student?.FullName ?? "هنرجو";
        var instrumentName = session.Instrument?.Name ?? "کلاس موسیقی";
        var origDateFa = _jalali.FormatJalaliDate(session.SessionDate);
        var origTimeFa = _jalali.FormatTime(session.StartTime);
        var newDateFa = _jalali.FormatJalaliDate(proposedDate);
        var newTimeFa = _jalali.FormatTime(proposedStartTime);

        var notifMessage = $"هنرجو {studentName} ({instrumentName}) زمان جلسه خود را از {origDateFa} ساعت {origTimeFa} به {newDateFa} ساعت {newTimeFa} تغییر داد.";

        await _nav.NotifyUserAsync(
            targetTeacherId,
            "تغییر زمان کلاس توسط هنرجو",
            notifMessage,
            "Scheduling",
            "/Calendar",
            ct);

        if (session.TeacherId != targetTeacherId)
        {
            await _nav.NotifyUserAsync(
                session.TeacherId,
                "تغییر زمان کلاس توسط هنرجو",
                notifMessage,
                "Scheduling",
                "/Calendar",
                ct);
        }

        return new ServiceResult(true, "زمان کلاس شما با موفقیت تغییر یافت.", req.Id);
    }

    public async Task<ServiceResult> CancelRequestAsync(int studentId, int requestId, CancellationToken ct = default)
    {
        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var req = await _db.StudentRequests
            .Include(r => r.ClassSession)
            .Include(r => r.Student)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (req is null || req.StudentId != studentId)
            return new ServiceResult(false, "درخواست یافت نشد یا متعلق به شما نیست.");

        var nowIran = _jalali.NowIran();
        var sessionStartIran = new DateTimeOffset(req.ClassSession.SessionDate.ToDateTime(req.ClassSession.StartTime), nowIran.Offset);
        if (sessionStartIran <= nowIran)
            return new ServiceResult(false, "زمان برگزاری این کلاس فرارسیده یا گذشته است و درخواست دیگر قابل لغو نیست.");

        var isCancellableAbsence = req.RequestType == StudentRequestType.AuthorizedAbsence
            && (req.Status == StudentRequestStatus.PendingReview
                || req.Status == StudentRequestStatus.Approved
                || req.Status == StudentRequestStatus.Completed);

        if (!isCancellableAbsence && req.Status != StudentRequestStatus.PendingReview)
            return new ServiceResult(false, "این درخواست قابل لغو نیست.");

        var wasAppliedAbsence = req.RequestType == StudentRequestType.AuthorizedAbsence
            && (req.Status == StudentRequestStatus.Approved || req.Status == StudentRequestStatus.Completed);

        if (wasAppliedAbsence && req.ClassSession.AttendanceStatus == AttendanceStatus.AuthorizedAbsence)
        {
            var revertResult = await _attendance.ApplyStudentAuthorizedAbsenceChangeAsync(
                studentId,
                req.ClassSessionId,
                AttendanceStatus.Pending,
                $"لغو درخواست غیبت موجه #{req.Id} توسط هنرجو",
                null,
                ct);

            if (!revertResult.Success)
                return revertResult;
        }

        req.Status = StudentRequestStatus.Cancelled;
        req.ReviewedAt = DateTimeOffset.UtcNow;
        req.ReviewerNotes = "لغوشده توسط هنرجو";
        await _db.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        if (wasAppliedAbsence)
        {
            var studentName = req.Student?.FullName ?? "هنرجو";
            await _nav.NotifyUserAsync(
                req.TeacherId,
                "لغو غیبت موجه توسط هنرجو",
                $"{studentName} درخواست غیبت موجه جلسه تاریخ {_jalali.FormatJalaliDate(req.ClassSession.SessionDate)} را لغو کرد.",
                "Request",
                "/Requests",
                ct);
        }

        return new ServiceResult(true, wasAppliedAbsence
            ? "درخواست غیبت موجه شما با موفقیت لغو شد و سهمیه شما بازگشت."
            : "درخواست شما با موفقیت لغو شد.");
    }

    public async Task<ServiceResult> ReviewRequestAsync(
        int reviewerUserId,
        UserRole reviewerRole,
        int requestId,
        bool approve,
        string? reviewerNotes,
        CancellationToken ct = default)
    {
        if (reviewerRole != UserRole.Admin && reviewerRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به بررسی درخواست‌های هنرجویان نیستید.");

        await using var tx = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var req = await _db.StudentRequests
            .Include(r => r.ClassSession)
                .ThenInclude(s => s.Enrollment)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);

        if (req is null)
            return new ServiceResult(false, "درخواست مورد نظر یافت نشد.");

        var targetTeacherId = req.ProposedTeacherId ?? req.TeacherId;
        if (reviewerRole == UserRole.Teacher && targetTeacherId != reviewerUserId)
            return new ServiceResult(false, "شما فقط مجاز به بررسی درخواست‌های مربوط به خودتان هستید.");

        if (req.Status != StudentRequestStatus.PendingReview || req.SupersededByRequestId is not null)
            return new ServiceResult(false, "این درخواست قبلاً تعیین تکلیف یا جایگزین شده است.");

        var now = DateTimeOffset.UtcNow;

        if (!approve)
        {
            req.Status = StudentRequestStatus.Rejected;
            req.ReviewerNotes = reviewerNotes?.Trim();
            req.ReviewedByUserId = reviewerUserId;
            req.ReviewedAt = now;
            await _db.SaveChangesAsync(ct);

            if (tx is not null)
                await tx.CommitAsync(ct);

            var studentLink = req.RequestType == StudentRequestType.AuthorizedAbsence
                ? "/Requests/Absence"
                : "/Requests/Reschedule";

            await _nav.NotifyUserAsync(
                req.StudentId,
                "نتیجه بررسی درخواست",
                $"درخواست شما برای جلسه {_jalali.FormatJalaliDate(req.ClassSession.SessionDate)} رد شد.",
                "Request",
                studentLink,
                ct);

            return new ServiceResult(true, "درخواست با موفقیت رد شد.");
        }

        if (req.RequestType == StudentRequestType.AuthorizedAbsence)
        {
            var attResult = await _attendance.RecordOrUpdateAttendanceAsync(
                reviewerUserId,
                reviewerRole,
                req.ClassSessionId,
                AttendanceStatus.AuthorizedAbsence,
                $"تأیید درخواست غیبت موجه #{req.Id}: {req.Reason}",
                reviewerNotes,
                ct);

            if (!attResult.Success)
                return attResult;

            req.Status = StudentRequestStatus.Completed;
            req.ReviewerNotes = reviewerNotes?.Trim();
            req.ReviewedByUserId = reviewerUserId;
            req.ReviewedAt = now;
            await _db.SaveChangesAsync(ct);

            if (tx is not null)
                await tx.CommitAsync(ct);

            await _nav.NotifyUserAsync(
                req.StudentId,
                "تأیید درخواست غیبت موجه",
                $"درخواست غیبت موجه شما برای جلسه {_jalali.FormatJalaliDate(req.ClassSession.SessionDate)} تأیید شد.",
                "Request",
                "/Requests/Absence",
                ct);

            return new ServiceResult(true, "درخواست غیبت موجه تأیید و وضعیت جلسه به غیبت موجه تغییر یافت.");
        }

        // Reschedule Request approval
        if (!req.ProposedDate.HasValue || !req.ProposedStartTime.HasValue)
            return new ServiceResult(false, "زمان پیشنهادی در درخواست نامعتبر است.");

        var moveResult = await _scheduling.RescheduleSessionAsync(
            reviewerUserId,
            reviewerRole,
            req.ClassSessionId,
            req.ProposedDate.Value,
            req.ProposedStartTime.Value,
            req.ProposedRoomId,
            $"تأیید درخواست تغییر زمان #{req.Id}: {req.Reason}",
            requireTeacherAvailability: true,
            ct,
            targetTeacherId: targetTeacherId);

        if (!moveResult.Success)
            return moveResult;

        if (req.ClassSession.Enrollment is not null)
        {
            req.ClassSession.Enrollment.UsedReschedules += 1;
            req.ClassSession.Enrollment.UpdatedAt = now;
        }

        req.Status = StudentRequestStatus.Completed;
        req.ReviewerNotes = reviewerNotes?.Trim();
        req.ReviewedByUserId = reviewerUserId;
        req.ReviewedAt = now;
        await _db.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        await _nav.NotifyUserAsync(
            req.StudentId,
            "تأیید درخواست تغییر زمان کلاس",
            $"درخواست تغییر زمان کلاس شما به تاریخ {_jalali.FormatJalaliDate(req.ProposedDate.Value)} ساعت {_jalali.FormatTime(req.ProposedStartTime.Value)} تأیید شد.",
            "Request",
            "/Requests/Reschedule",
            ct);

        return new ServiceResult(true, "درخواست تغییر زمان تأیید و جلسه به زمان جدید منتقل شد.");
    }

    public async Task<List<RescheduleAvailableSlotDto>> GetAvailableMakeupSlotsAsync(
        int studentId,
        DateOnly date,
        CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        if (date <= today)
            return [];

        var enrollment = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Teacher)
            .Where(e => e.StudentId == studentId && e.IsActive && e.Teacher.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        if (enrollment is null)
            return [];

        var duration = enrollment.DurationMinutes > 0 ? enrollment.DurationMinutes : 20;
        var slots = await _availability.GenerateRescheduleTwentyMinuteSlotsAsync(
            enrollment.TeacherId, date, enrollment.InstrumentId, duration, null, ct);

        if (slots.Count == 0)
            return [];

        var studentBusySessions = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.StudentId == studentId
                        && s.SessionDate == date
                        && s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled)
            .Select(s => new { s.StartTime, s.EndTime })
            .ToListAsync(ct);

        var studentWeeklySchedules = await GetActiveWeeklySchedulesOnDateAsync(studentId, isTeacher: false, date, ct);

        var result = new List<RescheduleAvailableSlotDto>();
        foreach (var slot in slots)
        {
            var hasSessionConflict = studentBusySessions.Any(b => b.StartTime < slot.EndTime && b.EndTime > slot.StartTime);
            if (hasSessionConflict)
                continue;

            var hasWeeklyConflict = studentWeeklySchedules.Any(ws => ws.StartTime < slot.EndTime && ws.EndTime > slot.StartTime);
            if (hasWeeklyConflict)
                continue;

            var intervalEnd = slot.StartTime.AddMinutes(20);
            result.Add(new RescheduleAvailableSlotDto(
                slot.TeacherId,
                slot.TeacherName,
                date,
                slot.JalaliDate,
                slot.DayOfWeekName,
                slot.StartTime,
                intervalEnd,
                slot.EndTime,
                slot.DurationMinutes,
                slot.RoomId,
                slot.RoomName));
        }

        return result.OrderBy(r => r.IntervalStart).ToList();
    }

    public async Task<List<MakeupClassItemDto>> GetStudentMakeupClassesAsync(
        int studentId,
        CancellationToken ct = default)
    {
        var nowIran = _jalali.NowIran();
        var sessions = await _db.ClassSessions
            .AsNoTracking()
            .Include(s => s.Teacher)
            .Include(s => s.Instrument)
            .Include(s => s.Room)
            .Where(s => s.StudentId == studentId && s.SessionType == SessionType.MakeUp)
            .OrderByDescending(s => s.SessionDate)
            .ThenByDescending(s => s.StartTime)
            .ThenByDescending(s => s.Id)
            .ToListAsync(ct);

        return sessions.Select(s =>
        {
            var startIran = new DateTimeOffset(s.SessionDate.ToDateTime(s.StartTime), nowIran.Offset);
            var isCancelled = s.BookingStatus == SessionBookingStatus.Cancelled || s.AttendanceStatus == AttendanceStatus.ClassCancelled;
            var canCancel = !isCancelled
                            && s.BookingStatus == SessionBookingStatus.Booked
                            && s.AttendanceStatus == AttendanceStatus.Pending
                            && startIran > nowIran;

            var statusLabel = isCancelled
                ? "لغوشده"
                : s.AttendanceStatus == AttendanceStatus.Pending
                    ? "برنامه‌ریزی‌شده"
                    : SchedulingService.GetAttendanceStatusLabel(s.AttendanceStatus);

            return new MakeupClassItemDto(
                s.Id,
                s.TeacherId,
                s.Teacher.FullName,
                s.Instrument?.Name,
                s.SessionDate,
                _jalali.FormatJalaliDate(s.SessionDate),
                _jalali.GetPersianDayOfWeekName(s.SessionDate.DayOfWeek),
                s.StartTime,
                s.EndTime,
                s.DurationMinutes,
                s.RoomId,
                s.Room?.Name,
                s.BookingStatus,
                s.AttendanceStatus,
                statusLabel,
                canCancel);
        }).ToList();
    }

    public async Task<ServiceResult> BookMakeupClassAsync(
        int studentId,
        DateOnly proposedDate,
        TimeOnly proposedStartTime,
        int? proposedRoomId,
        CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        if (proposedDate <= today)
            return new ServiceResult(false, "تاریخ انتخاب‌شده باید از روزهای آینده (غیر از امروز و روزهای گذشته) باشد.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var enrollment = await _db.StudentEnrollments
            .Include(e => e.Teacher)
            .Include(e => e.Student)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId && e.IsActive && e.Teacher.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        if (enrollment is null)
            return new ServiceResult(false, "ثبت‌نام فعالی برای شما یافت نشد.");

        if (enrollment.UsedReschedules >= enrollment.MaxReschedules)
            return new ServiceResult(false, "سهمیه انتخاب کلاس جبرانی شما در این دوره تکمیل شده است.");

        var duration = enrollment.DurationMinutes > 0 ? enrollment.DurationMinutes : 20;
        var endTime = proposedStartTime.AddMinutes(duration);
        if (endTime <= proposedStartTime)
            return new ServiceResult(false, "ساعت انتخاب‌شده نامعتبر است.");

        var availableSlots = await GetAvailableMakeupSlotsAsync(studentId, proposedDate, ct);
        var matchingSlot = availableSlots.FirstOrDefault(s => s.IntervalStart == proposedStartTime);
        if (matchingSlot is null)
            return new ServiceResult(false, "این زمان دیگر آزاد نیست یا با برنامه کلاسی تداخل دارد.");

        var effectiveRoomId = proposedRoomId ?? matchingSlot.RoomId;
        var withinAvailability = await _availability.IsTimeWithinTeacherAvailabilityAsync(
            enrollment.TeacherId, proposedDate, proposedStartTime, endTime, effectiveRoomId, null, ct);
        if (!withinAvailability)
            return new ServiceResult(false, "این بازه زمانی در برنامه آزاد استاد شما موجود نیست.");

        var conflictError = await CheckSessionAndWeeklyConflictsAsync(
            enrollment.TeacherId, studentId, proposedDate, proposedStartTime, endTime, ct);
        if (conflictError is not null)
            return new ServiceResult(false, conflictError);

        var nowUtc = DateTimeOffset.UtcNow;
        var session = new ClassSession
        {
            TeacherId = enrollment.TeacherId,
            StudentId = studentId,
            EnrollmentId = enrollment.Id,
            RoomId = effectiveRoomId,
            InstrumentId = enrollment.InstrumentId,
            SessionDate = proposedDate,
            StartTime = proposedStartTime,
            EndTime = endTime,
            DurationMinutes = duration,
            SessionType = SessionType.MakeUp,
            BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending,
            SessionFee = enrollment.SessionFee,
            ConcurrencyStamp = Guid.NewGuid(),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        _db.ClassSessions.Add(session);
        enrollment.UsedReschedules += 1;
        enrollment.UpdatedAt = nowUtc;
        await _db.SaveChangesAsync(ct);

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "BookMakeupByStudent",
            NewDate = proposedDate,
            NewStartTime = proposedStartTime,
            NewEndTime = endTime,
            NewRoomId = effectiveRoomId,
            NewStudentId = studentId,
            ChangedByUserId = studentId,
            ChangedByRole = UserRole.Student,
            Reason = "انتخاب کلاس جبرانی توسط هنرجو",
            CreatedAt = nowUtc
        });
        await _db.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        var studentName = enrollment.Student?.FullName ?? "هنرجو";
        var teacherName = enrollment.Teacher?.FullName ?? "استاد";
        var instrumentName = enrollment.Instrument?.Name ?? "موسیقی";
        var dateFa = _jalali.FormatJalaliDate(proposedDate);
        var startFa = _jalali.FormatTime(proposedStartTime);
        var endFa = _jalali.FormatTime(endTime);

        await _nav.NotifyUserAsync(
            studentId,
            "ثبت کلاس جبرانی",
            $"کلاس جبرانی شما برای تاریخ {dateFa} ساعت {startFa} تا {endFa} با استاد {teacherName} ثبت شد.",
            "Scheduling",
            "/Requests/Reschedule",
            ct);

        var staffMsg = $"هنرجو {studentName} ({instrumentName}) یک کلاس جبرانی در تاریخ {dateFa} ساعت {startFa} تا {endFa} انتخاب کرد.";
        await _nav.NotifyUserAsync(
            enrollment.TeacherId,
            "انتخاب کلاس جبرانی توسط هنرجو",
            staffMsg,
            "Scheduling",
            "/Teacher/Dashboard/MakeUpClasses",
            ct);

        await NotifyActiveAdminsAsync("انتخاب کلاس جبرانی توسط هنرجو", staffMsg, "/Attendance", enrollment.TeacherId, studentId, ct);

        return new ServiceResult(true, $"کلاس جبرانی شما برای تاریخ {dateFa} ساعت {startFa} با موفقیت ثبت شد.", session.Id);
    }

    public async Task<ServiceResult> CancelMakeupClassAsync(
        int studentId,
        int sessionId,
        CancellationToken ct = default)
    {
        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var session = await _db.ClassSessions
            .Include(s => s.Enrollment)
            .Include(s => s.Student)
            .Include(s => s.Teacher)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.StudentId == studentId && s.SessionType == SessionType.MakeUp, ct);

        if (session is null)
            return new ServiceResult(false, "کلاس جبرانی مورد نظر یافت نشد.");

        if (session.BookingStatus != SessionBookingStatus.Booked || session.AttendanceStatus != AttendanceStatus.Pending)
            return new ServiceResult(false, "این کلاس جبرانی قابل لغو نیست.");

        var nowIran = _jalali.NowIran();
        var startIran = new DateTimeOffset(session.SessionDate.ToDateTime(session.StartTime), nowIran.Offset);
        if (startIran <= nowIran)
            return new ServiceResult(false, "زمان شروع این کلاس جبرانی فرا رسیده یا گذشته است و قابل لغو نیست.");

        var wasBookedByStudent = await _db.SchedulingHistories
            .AnyAsync(h => h.ClassSessionId == session.Id && h.ActionType == "BookMakeupByStudent", ct);

        var nowUtc = DateTimeOffset.UtcNow;
        session.BookingStatus = SessionBookingStatus.Cancelled;
        session.AttendanceStatus = AttendanceStatus.ClassCancelled;
        session.ConcurrencyStamp = Guid.NewGuid();
        session.UpdatedAt = nowUtc;

        if (wasBookedByStudent && session.Enrollment is not null && session.Enrollment.UsedReschedules > 0)
        {
            session.Enrollment.UsedReschedules -= 1;
            session.Enrollment.UpdatedAt = nowUtc;
        }

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "CancelMakeupByStudent",
            PreviousDate = session.SessionDate,
            PreviousStartTime = session.StartTime,
            PreviousEndTime = session.EndTime,
            PreviousRoomId = session.RoomId,
            PreviousStudentId = studentId,
            ChangedByUserId = studentId,
            ChangedByRole = UserRole.Student,
            Reason = "لغو کلاس جبرانی توسط هنرجو",
            CreatedAt = nowUtc
        });
        await _db.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        var dateFa = _jalali.FormatJalaliDate(session.SessionDate);
        var startFa = _jalali.FormatTime(session.StartTime);
        var studentName = session.Student?.FullName ?? "هنرجو";
        var staffMsg = $"هنرجو {studentName} کلاس جبرانی تاریخ {dateFa} ساعت {startFa} را لغو کرد.";

        await _nav.NotifyUserAsync(session.TeacherId, "لغو کلاس جبرانی توسط هنرجو", staffMsg, "Scheduling", "/Teacher/Dashboard/MakeUpClasses", ct);
        await NotifyActiveAdminsAsync("لغو کلاس جبرانی توسط هنرجو", staffMsg, "/Attendance", session.TeacherId, studentId, ct);

        return new ServiceResult(true, "کلاس جبرانی شما با موفقیت لغو شد.");
    }

    public async Task<ServiceResult> TeacherAddMakeupClassAsync(
        int actorUserId,
        UserRole actorRole,
        int studentId,
        DateOnly date,
        TimeOnly startTime,
        int? durationMinutes,
        int? roomId,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Teacher && actorRole != UserRole.Admin)
            return new ServiceResult(false, "شما مجاز به افزودن جلسه جبرانی نیستید.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var enrollmentQuery = _db.StudentEnrollments
            .Include(e => e.Teacher)
            .Include(e => e.Student)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId && e.IsActive);

        if (actorRole == UserRole.Teacher)
            enrollmentQuery = enrollmentQuery.Where(e => e.TeacherId == actorUserId);

        var enrollment = await enrollmentQuery
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        if (enrollment is null)
            return new ServiceResult(false, "ثبت‌نام فعالی برای این هنرجو نزد شما یافت نشد.");

        var duration = durationMinutes ?? (enrollment.DurationMinutes > 0 ? enrollment.DurationMinutes : 20);
        if (duration < 15 || duration > 180)
            return new ServiceResult(false, "مدت جلسه باید بین ۱۵ تا ۱۸۰ دقیقه باشد.");

        var endTime = startTime.AddMinutes(duration);
        if (endTime <= startTime)
            return new ServiceResult(false, "ساعت شروع و مدت جلسه نامعتبر است.");

        var conflictError = await CheckSessionAndWeeklyConflictsAsync(
            enrollment.TeacherId, studentId, date, startTime, endTime, ct);
        if (conflictError is not null)
            return new ServiceResult(false, conflictError);

        if (roomId.HasValue)
        {
            var room = await _db.Rooms
                .AsNoTracking()
                .Include(r => r.RoomInstruments)
                .FirstOrDefaultAsync(r => r.Id == roomId.Value && r.IsActive, ct);

            if (room is null)
                return new ServiceResult(false, "اتاق انتخاب‌شده یافت نشد یا غیرفعال است.");

            if (room.RoomInstruments.Count > 0 && !room.RoomInstruments.Any(ri => ri.InstrumentId == enrollment.InstrumentId))
                return new ServiceResult(false, "اتاق انتخاب‌شده برای ساز این هنرجو مناسب نیست.");

            var roomSessionOcc = await _db.ClassSessions.CountAsync(s =>
                s.RoomId == roomId.Value
                && s.SessionDate == date
                && s.BookingStatus != SessionBookingStatus.Cancelled
                && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                && s.StartTime < endTime
                && s.EndTime > startTime, ct);

            if (roomSessionOcc >= room.Capacity)
                return new ServiceResult(false, "ظرفیت اتاق انتخاب‌شده در این ساعت تکمیل است.");
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var session = new ClassSession
        {
            TeacherId = enrollment.TeacherId,
            StudentId = studentId,
            EnrollmentId = enrollment.Id,
            RoomId = roomId,
            InstrumentId = enrollment.InstrumentId,
            SessionDate = date,
            StartTime = startTime,
            EndTime = endTime,
            DurationMinutes = duration,
            SessionType = SessionType.MakeUp,
            BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending,
            SessionFee = enrollment.SessionFee,
            ConcurrencyStamp = Guid.NewGuid(),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        _db.ClassSessions.Add(session);
        await _db.SaveChangesAsync(ct);

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "AddMakeupByTeacher",
            NewDate = date,
            NewStartTime = startTime,
            NewEndTime = endTime,
            NewRoomId = roomId,
            NewStudentId = studentId,
            ChangedByUserId = actorUserId,
            ChangedByRole = actorRole,
            Reason = "ثبت جلسه جبرانی توسط استاد",
            CreatedAt = nowUtc
        });
        await _db.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        var dateFa = _jalali.FormatJalaliDate(date);
        var startFa = _jalali.FormatTime(startTime);
        var endFa = _jalali.FormatTime(endTime);
        var teacherName = enrollment.Teacher?.FullName ?? "استاد";
        var studentName = enrollment.Student?.FullName ?? "هنرجو";

        await _nav.NotifyUserAsync(
            studentId,
            "ثبت جلسه جبرانی جدید",
            $"استاد {teacherName} یک جلسه جبرانی در تاریخ {dateFa} ساعت {startFa} تا {endFa} برای شما ثبت کرد.",
            "Scheduling",
            "/Requests/Reschedule",
            ct);

        await NotifyActiveAdminsAsync(
            "ثبت جلسه جبرانی توسط استاد",
            $"استاد {teacherName} برای هنرجو {studentName} در تاریخ {dateFa} ساعت {startFa} تا {endFa} جلسه جبرانی ثبت کرد.",
            "/Attendance",
            enrollment.TeacherId,
            studentId,
            ct);

        return new ServiceResult(true, $"جلسه جبرانی برای تاریخ {dateFa} ساعت {startFa} با موفقیت ثبت شد.", session.Id);
    }

    public async Task<ServiceResult> TeacherDeleteMakeupClassAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Teacher && actorRole != UserRole.Admin)
            return new ServiceResult(false, "شما مجاز به حذف جلسه جبرانی نیستید.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var session = await _db.ClassSessions
            .Include(s => s.Enrollment)
            .Include(s => s.Teacher)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.SessionType == SessionType.MakeUp, ct);

        if (session is null)
            return new ServiceResult(false, "جلسه جبرانی مورد نظر یافت نشد.");

        if (actorRole == UserRole.Teacher && session.TeacherId != actorUserId)
            return new ServiceResult(false, "این جلسه متعلق به شما نیست.");

        if (session.BookingStatus == SessionBookingStatus.Cancelled)
            return new ServiceResult(false, "این جلسه جبرانی قبلاً حذف شده است.");

        if (session.AttendanceStatus != AttendanceStatus.Pending)
            return new ServiceResult(false, "برای جلسه‌ای که حضور و غیاب آن ثبت شده امکان حذف وجود ندارد.");

        var wasBookedByStudent = await _db.SchedulingHistories
            .AnyAsync(h => h.ClassSessionId == session.Id && h.ActionType == "BookMakeupByStudent", ct);

        var nowUtc = DateTimeOffset.UtcNow;
        session.BookingStatus = SessionBookingStatus.Cancelled;
        session.AttendanceStatus = AttendanceStatus.ClassCancelled;
        session.ConcurrencyStamp = Guid.NewGuid();
        session.UpdatedAt = nowUtc;

        if (wasBookedByStudent && session.Enrollment is not null && session.Enrollment.UsedReschedules > 0)
        {
            session.Enrollment.UsedReschedules -= 1;
            session.Enrollment.UpdatedAt = nowUtc;
        }

        _db.SchedulingHistories.Add(new SchedulingHistory
        {
            ClassSessionId = session.Id,
            ActionType = "DeleteMakeupByTeacher",
            PreviousDate = session.SessionDate,
            PreviousStartTime = session.StartTime,
            PreviousEndTime = session.EndTime,
            PreviousRoomId = session.RoomId,
            PreviousStudentId = session.StudentId,
            ChangedByUserId = actorUserId,
            ChangedByRole = actorRole,
            Reason = "حذف جلسه جبرانی توسط استاد",
            CreatedAt = nowUtc
        });
        await _db.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        if (session.StudentId.HasValue)
        {
            var dateFa = _jalali.FormatJalaliDate(session.SessionDate);
            var startFa = _jalali.FormatTime(session.StartTime);
            await _nav.NotifyUserAsync(
                session.StudentId.Value,
                "حذف جلسه جبرانی",
                $"جلسه جبرانی تاریخ {dateFa} ساعت {startFa} توسط استاد حذف شد.",
                "Scheduling",
                "/Requests/Reschedule",
                ct);
        }

        return new ServiceResult(true, "جلسه جبرانی با موفقیت حذف شد.");
    }

    private async Task<List<StudentWeeklySchedule>> GetActiveWeeklySchedulesOnDateAsync(
        int userId,
        bool isTeacher,
        DateOnly date,
        CancellationToken ct)
    {
        var schedules = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Where(ws => ws.IsActive
                         && (isTeacher ? ws.TeacherId == userId : ws.StudentId == userId)
                         && ws.DayOfWeek == date.DayOfWeek
                         && ws.StartDate <= date
                         && (!ws.EndDate.HasValue || ws.EndDate.Value >= date))
            .ToListAsync(ct);

        if (schedules.Count == 0)
            return schedules;

        var wsIds = schedules.Select(ws => ws.Id).ToList();
        var movedAway = await SchedulingService.GetRescheduledWeeklyOccurrenceKeysAsync(_db, wsIds, date, date, ct);
        return schedules.Where(ws => !movedAway.Contains((ws.Id, date))).ToList();
    }

    private async Task<string?> CheckSessionAndWeeklyConflictsAsync(
        int teacherId,
        int studentId,
        DateOnly date,
        TimeOnly startTime,
        TimeOnly endTime,
        CancellationToken ct)
    {
        var teacherSessionConflict = await _db.ClassSessions.AnyAsync(s =>
            s.TeacherId == teacherId
            && s.SessionDate == date
            && s.BookingStatus != SessionBookingStatus.Cancelled
            && s.AttendanceStatus != AttendanceStatus.ClassCancelled
            && s.StartTime < endTime
            && s.EndTime > startTime, ct);
        if (teacherSessionConflict)
            return "استاد در این تاریخ و ساعت جلسه دیگری دارد.";

        var teacherWeekly = await GetActiveWeeklySchedulesOnDateAsync(teacherId, isTeacher: true, date, ct);
        if (teacherWeekly.Any(ws => ws.StartTime < endTime && ws.EndTime > startTime))
            return "استاد در این تاریخ و ساعت برنامه هفتگی دیگری دارد.";

        var studentSessionConflict = await _db.ClassSessions.AnyAsync(s =>
            s.StudentId == studentId
            && s.SessionDate == date
            && s.BookingStatus == SessionBookingStatus.Booked
            && s.AttendanceStatus != AttendanceStatus.ClassCancelled
            && s.StartTime < endTime
            && s.EndTime > startTime, ct);
        if (studentSessionConflict)
            return "هنرجو در این تاریخ و ساعت جلسه هم‌زمان دیگری دارد.";

        var studentWeekly = await GetActiveWeeklySchedulesOnDateAsync(studentId, isTeacher: false, date, ct);
        if (studentWeekly.Any(ws => ws.StartTime < endTime && ws.EndTime > startTime))
            return "هنرجو در این تاریخ و ساعت برنامه هفتگی هم‌زمان دیگری دارد.";

        return null;
    }

    private async Task NotifyActiveAdminsAsync(
        string title,
        string message,
        string link,
        int excludeUserId1,
        int excludeUserId2,
        CancellationToken ct)
    {
        var adminIds = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Admin && u.IsActive && u.Id != excludeUserId1 && u.Id != excludeUserId2)
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var adminId in adminIds)
        {
            await _nav.NotifyUserAsync(adminId, title, message, "Scheduling", link, ct);
        }
    }

    private async Task<List<int>> GetQualifiedTeacherIdsForSessionAsync(ClassSession session, CancellationToken ct)
    {
        if (!session.InstrumentId.HasValue)
            return [session.TeacherId];

        var qualified = await _db.TeacherInstruments
            .AsNoTracking()
            .Where(ti => ti.InstrumentId == session.InstrumentId.Value
                         && ti.Teacher.Role == UserRole.Teacher
                         && ti.Teacher.IsActive)
            .Select(ti => ti.TeacherId)
            .Distinct()
            .ToListAsync(ct);

        if (qualified.Count == 0)
            return [session.TeacherId];

        return qualified;
    }

    public static string GetRequestStatusLabel(StudentRequestStatus status) => status switch
    {
        StudentRequestStatus.PendingReview => "در انتظار بررسی",
        StudentRequestStatus.Approved => "تأییدشده",
        StudentRequestStatus.Rejected => "ردشده",
        StudentRequestStatus.Cancelled => "لغوشده توسط هنرجو",
        StudentRequestStatus.Completed => "تکمیل‌شده",
        StudentRequestStatus.Superseded => "جایگزین‌شده",
        _ => ""
    };
}
