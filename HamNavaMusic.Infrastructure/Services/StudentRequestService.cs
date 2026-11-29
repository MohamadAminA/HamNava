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

        return list.Select(r =>
        {
            var targetTeacherId = r.ProposedTeacherId ?? r.TeacherId;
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
                currentRole == UserRole.Student && r.StudentId == currentUserId && r.Status == StudentRequestStatus.PendingReview,
                (currentRole == UserRole.Admin || (currentRole == UserRole.Teacher && targetTeacherId == currentUserId))
                    && r.Status == StudentRequestStatus.PendingReview
                    && r.SupersededByRequestId is null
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
                .Where(r => realSessionIds.Contains(r.ClassSessionId) && r.Status == StudentRequestStatus.PendingReview)
                .Select(r => r.ClassSessionId)
                .Distinct()
                .ToListAsync(ct)
            : [];

        var activeSet = activeRequestSessionIds.ToHashSet();
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId && e.IsActive)
            .ToListAsync(ct);

        return sessions.Select(s =>
        {
            var hasActive = activeSet.Contains(s.Id);
            var sessionStartIran = new DateTimeOffset(s.SessionDate.ToDateTime(s.StartTime), nowIran.Offset);
            var hoursRemaining = (sessionStartIran - nowIran).TotalHours;

            var enrollment = s.Enrollment ?? enrollments.FirstOrDefault(e => e.TeacherId == s.TeacherId);
            var maxQuota = enrollment?.MaxAuthorizedAbsences ?? setting.DefaultAuthorizedAbsenceQuota;
            var usedQuota = enrollment?.UsedAuthorizedAbsences ?? 0;

            string? ineligibleReason = null;
            if (s.BookingStatus != SessionBookingStatus.Booked || s.AttendanceStatus != AttendanceStatus.Pending)
                ineligibleReason = "وضعیت جلسه قابل انتخاب نیست";
            else if (sessionStartIran <= nowIran)
                ineligibleReason = "زمان این جلسه گذشته است";
            else if (hasActive)
                ineligibleReason = "درخواست فعال برای این جلسه ثبت شده است";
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
        var rawIds = sessionIds?.Where(id => id != 0).Distinct().ToList() ?? [];
        if (rawIds.Count == 0)
            return new ServiceResult(false, "لطفاً حداقل یک جلسه واجد شرایط را انتخاب کنید.");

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
            return new ServiceResult(false, "لطفاً حداقل یک جلسه واجد شرایط را انتخاب کنید.");

        var sessions = await _db.ClassSessions
            .Include(s => s.Enrollment)
            .Include(s => s.Student)
            .Include(s => s.Instrument)
            .Where(s => distinctIds.Contains(s.Id))
            .ToListAsync(ct);

        if (sessions.Count != distinctIds.Count || sessions.Any(s => s.StudentId != studentId))
            return new ServiceResult(false, "یک یا چند جلسه انتخاب‌شده متعلق به شما نیست یا یافت نشد.");

        var nowIran = _jalali.NowIran();
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var activeEnrollments = await _db.StudentEnrollments
            .Where(e => e.StudentId == studentId && e.IsActive)
            .ToListAsync(ct);

        var existingPendingIds = await _db.StudentRequests
            .Where(r => distinctIds.Contains(r.ClassSessionId) && r.Status == StudentRequestStatus.PendingReview)
            .Select(r => r.ClassSessionId)
            .ToListAsync(ct);

        if (existingPendingIds.Count > 0)
            return new ServiceResult(false, "برای یکی از جلسات انتخاب‌شده هم‌اکنون یک درخواست فعال در حال بررسی وجود دارد.");

        var enrollmentUsageCount = new Dictionary<int, int>();
        foreach (var session in sessions)
        {
            if (session.BookingStatus != SessionBookingStatus.Booked || session.AttendanceStatus != AttendanceStatus.Pending)
                return new ServiceResult(false, $"جلسه تاریخ {_jalali.FormatJalaliDate(session.SessionDate)} قبلاً پردازش شده است و قابل انتخاب نیست.");

            var sessionStartIran = new DateTimeOffset(session.SessionDate.ToDateTime(session.StartTime), nowIran.Offset);
            if (sessionStartIran <= nowIran)
                return new ServiceResult(false, "ثبت درخواست غیبت موجه فقط برای جلسات آینده امکان‌پذیر است.");

            var hoursRemaining = (sessionStartIran - nowIran).TotalHours;
            if (hoursRemaining < setting.AbsenceNoticeDeadlineHours)
                return new ServiceResult(false, $"مهلت مجاز اعلام غیبت موجه (حداقل {JalaliDateService.ToPersianDigits(setting.AbsenceNoticeDeadlineHours)} ساعت قبل از کلاس) برای جلسه {_jalali.FormatJalaliDate(session.SessionDate)} به پایان رسیده است.");

            var enrollment = session.Enrollment ?? activeEnrollments.FirstOrDefault(e => e.TeacherId == session.TeacherId);
            var maxQuota = enrollment?.MaxAuthorizedAbsences ?? setting.DefaultAuthorizedAbsenceQuota;
            var usedQuota = enrollment?.UsedAuthorizedAbsences ?? 0;
            var key = enrollment?.Id ?? -session.TeacherId;
            enrollmentUsageCount[key] = enrollmentUsageCount.GetValueOrDefault(key) + 1;

            if (usedQuota + enrollmentUsageCount[key] > maxQuota)
                return new ServiceResult(false, "تعداد جلسات انتخاب‌شده از سهمیه غیبت موجه باقی‌مانده شما در این دوره بیشتر است.");
        }

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? string.Empty : reason.Trim();
        var createdRequests = new List<StudentRequest>();
        var nowUtc = DateTimeOffset.UtcNow;

        foreach (var session in sessions.OrderBy(s => s.SessionDate).ThenBy(s => s.StartTime))
        {
            var req = new StudentRequest
            {
                StudentId = studentId,
                TeacherId = session.TeacherId,
                ClassSessionId = session.Id,
                RequestType = StudentRequestType.AuthorizedAbsence,
                Status = StudentRequestStatus.PendingReview,
                Reason = normalizedReason,
                CreatedAt = nowUtc
            };
            _db.StudentRequests.Add(req);
            createdRequests.Add(req);
        }

        await _db.SaveChangesAsync(ct);

        var studentName = sessions[0].Student?.FullName ?? "هنرجو";
        foreach (var group in sessions.GroupBy(s => s.TeacherId))
        {
            var datesText = string.Join("، ", group.Select(s => _jalali.FormatJalaliDate(s.SessionDate)));
            await _nav.NotifyUserAsync(
                group.Key,
                "درخواست غیبت موجه جدید",
                $"{studentName} درخواست غیبت موجه برای جلسه/جلسات تاریخ {datesText} ثبت کرد.",
                "Request",
                "/Requests",
                ct);
        }

        var firstId = createdRequests[0].Id;
        var msg = createdRequests.Count == 1
            ? "درخواست غیبت موجه شما با موفقیت ثبت شد و در انتظار بررسی است."
            : $"{JalaliDateService.ToPersianDigits(createdRequests.Count)} درخواست غیبت موجه با موفقیت ثبت شد و در انتظار بررسی است.";

        return new ServiceResult(true, msg, firstId);
    }

    public async Task<List<RescheduleAvailableSlotDto>> GetAvailableRescheduleSlotsAsync(
        int studentId,
        int sessionId,
        DateOnly date,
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
        if (date < today)
            return [];

        var teacherIds = await GetQualifiedTeacherIdsForSessionAsync(session, ct);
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

        var nowIran = _jalali.NowIran();
        var result = new List<RescheduleAvailableSlotDto>();

        foreach (var teacherId in teacherIds)
        {
            var slots = await _availability.GenerateRescheduleTwentyMinuteSlotsAsync(
                teacherId, date, session.InstrumentId, session.DurationMinutes, session.Id, ct);

            foreach (var slot in slots)
            {
                if (date == today)
                {
                    var slotStartIran = new DateTimeOffset(date.ToDateTime(slot.StartTime), nowIran.Offset);
                    if (slotStartIran <= nowIran)
                        continue;
                }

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
        var start = rangeStart < today ? today : rangeStart;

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
        if (proposedDate < today)
            return new ServiceResult(false, "تاریخ پیشنهادی جدید نمی‌تواند در گذشته باشد.");

        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var enrollment = session.Enrollment ?? await _db.StudentEnrollments
            .FirstOrDefaultAsync(e => e.StudentId == studentId && e.TeacherId == session.TeacherId && e.IsActive, ct);

        var maxReschedules = enrollment?.MaxReschedules ?? setting.DefaultRescheduleQuota;
        var usedReschedules = enrollment?.UsedReschedules ?? 0;
        if (usedReschedules >= maxReschedules)
            return new ServiceResult(false, "سهمیه تغییر زمان کلاس شما در این دوره تکمیل شده است.");

        var targetTeacherId = proposedTeacherId ?? session.TeacherId;
        var qualifiedTeacherIds = await GetQualifiedTeacherIdsForSessionAsync(session, ct);
        if (!qualifiedTeacherIds.Contains(targetTeacherId))
            return new ServiceResult(false, "استاد انتخاب‌شده مدرس ساز این کلاس نیست.");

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
        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? "درخواست تغییر زمان کلاس" : reason.Trim();

        // Step 5: Find student's existing pending rescheduling request(s) and mark as Superseded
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
            Status = StudentRequestStatus.PendingReview,
            ProposedDate = proposedDate,
            ProposedStartTime = proposedStartTime,
            ProposedEndTime = proposedEndTime,
            ProposedRoomId = effectiveRoomId,
            Reason = normalizedReason,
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
                prev.ReviewerNotes = "جایگزین‌شده با درخواست جدید هنرجو";
            }
            await _db.SaveChangesAsync(ct);
        }

        // Step 6: Notify relevant teacher and manager(s)
        var studentName = session.Student?.FullName ?? "هنرجو";
        var instrumentName = session.Instrument?.Name ?? "کلاس موسیقی";
        var origDateFa = _jalali.FormatJalaliDate(session.SessionDate);
        var origTimeFa = _jalali.FormatTime(session.StartTime);
        var newDateFa = _jalali.FormatJalaliDate(proposedDate);
        var newTimeFa = _jalali.FormatTime(proposedStartTime);
        var submittedAtFa = _jalali.FormatJalaliDateTime(nowUtc);

        var notifMessage = $"هنرجو {studentName} ({instrumentName}) درخواست تغییر زمان از {origDateFa} ساعت {origTimeFa} به {newDateFa} ساعت {newTimeFa} را در تاریخ {submittedAtFa} ثبت کرد.";

        await _nav.NotifyUserAsync(
            targetTeacherId,
            "درخواست تغییر زمان کلاس",
            notifMessage,
            "Request",
            "/Requests",
            ct);

        var adminIds = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Admin && u.IsActive && u.Id != targetTeacherId)
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var adminId in adminIds)
        {
            await _nav.NotifyUserAsync(
                adminId,
                "درخواست تغییر زمان کلاس",
                notifMessage,
                "Request",
                "/Requests",
                ct);
        }

        var successMsg = previousPending.Count > 0
            ? "درخواست جدید تغییر زمان ثبت شد و درخواست در انتظار قبلی شما جایگزین گردید."
            : "درخواست تغییر زمان کلاس با موفقیت ثبت شد و برای بررسی به استاد و مدیر ارسال گردید.";

        return new ServiceResult(true, successMsg, req.Id);
    }

    public async Task<ServiceResult> CancelRequestAsync(int studentId, int requestId, CancellationToken ct = default)
    {
        var req = await _db.StudentRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (req is null || req.StudentId != studentId)
            return new ServiceResult(false, "درخواست یافت نشد یا متعلق به شما نیست.");

        if (req.Status != StudentRequestStatus.PendingReview)
            return new ServiceResult(false, "فقط درخواست‌های در حال بررسی قابل لغو هستند.");

        req.Status = StudentRequestStatus.Cancelled;
        req.ReviewedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, "درخواست شما با موفقیت لغو شد.");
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
