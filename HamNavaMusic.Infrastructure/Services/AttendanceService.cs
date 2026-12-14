using System.Data;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Infrastructure.Services;

public class AttendanceService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav,
    IPricingService? pricing = null) : IAttendanceService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;
    private readonly IPricingService _pricing = pricing ?? new PricingService(db, jalali, nav);

    public async Task<List<AttendanceSessionItemDto>> GetAttendanceSessionsAsync(
        int currentUserId,
        UserRole currentRole,
        string scope = "all",
        bool onlyUnrecorded = false,
        int? teacherIdFilter = null,
        int? studentIdFilter = null,
        AttendanceStatus? statusFilter = null,
        CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();

        var query = _db.ClassSessions
            .AsNoTracking()
            .Include(s => s.Teacher)
            .Include(s => s.Student)
            .Include(s => s.Instrument)
            .Where(s => s.StudentId != null);

        query = currentRole switch
        {
            UserRole.Admin => teacherIdFilter.HasValue ? query.Where(s => s.TeacherId == teacherIdFilter.Value) : query,
            UserRole.Teacher => query.Where(s => s.TeacherId == currentUserId),
            UserRole.Student => query.Where(s => s.StudentId == currentUserId),
            _ => query.Where(_ => false)
        };

        query = scope.ToLowerInvariant() switch
        {
            "today" => query.Where(s => s.SessionDate == today),
            "past" => query.Where(s => s.SessionDate < today),
            "upcoming" => query.Where(s => s.SessionDate > today),
            _ => query
        };

        if (onlyUnrecorded)
            query = query.Where(s => s.AttendanceStatus == AttendanceStatus.Pending);

        if (studentIdFilter.HasValue && currentRole != UserRole.Student)
            query = query.Where(s => s.StudentId == studentIdFilter.Value);

        if (statusFilter.HasValue)
            query = query.Where(s => s.AttendanceStatus == statusFilter.Value);
        else
            query = query.Where(s => s.BookingStatus != SessionBookingStatus.Cancelled);

        var rows = await query
            .OrderByDescending(s => s.SessionDate)
            .ThenBy(s => s.StartTime)
            .Take(200)
            .ToListAsync(ct);

        if (!statusFilter.HasValue || statusFilter.Value == AttendanceStatus.Pending)
        {
            var rangeStart = scope.ToLowerInvariant() switch
            {
                "today" => today,
                "upcoming" => today.AddDays(1),
                _ => today.AddDays(-30)
            };
            var rangeEnd = scope.ToLowerInvariant() switch
            {
                "today" => today,
                "past" => today.AddDays(-1),
                _ => today.AddDays(14)
            };

            if (rangeStart <= rangeEnd)
            {
                var wsQuery = _db.StudentWeeklySchedules
                    .AsNoTracking()
                    .Include(ws => ws.Teacher)
                    .Include(ws => ws.Student)
                    .Include(ws => ws.Instrument)
                    .Where(ws => ws.IsActive
                                 && ws.StartDate <= rangeEnd
                                 && (!ws.EndDate.HasValue || ws.EndDate.Value >= rangeStart));

                wsQuery = currentRole switch
                {
                    UserRole.Admin => teacherIdFilter.HasValue
                        ? wsQuery.Where(ws => ws.TeacherId == teacherIdFilter.Value)
                        : wsQuery,
                    UserRole.Teacher => wsQuery.Where(ws => ws.TeacherId == currentUserId),
                    UserRole.Student => wsQuery.Where(ws => ws.StudentId == currentUserId),
                    _ => wsQuery.Where(_ => false)
                };

                if (studentIdFilter.HasValue && currentRole != UserRole.Student)
                    wsQuery = wsQuery.Where(ws => ws.StudentId == studentIdFilter.Value);

                var weeklySchedules = await wsQuery.ToListAsync(ct);
                if (weeklySchedules.Count > 0)
                {
                    var materializedKeys = rows
                        .Where(s => s.WeeklyScheduleId.HasValue)
                        .Select(s => (s.WeeklyScheduleId!.Value, s.SessionDate))
                        .ToHashSet();

                    var wsIds = weeklySchedules.Select(ws => ws.Id).ToList();
                    var rescheduledKeys = await SchedulingService.GetRescheduledWeeklyOccurrenceKeysAsync(
                        _db, wsIds, rangeStart, rangeEnd, ct);
                    materializedKeys.UnionWith(rescheduledKeys);

                    for (var d = rangeStart; d <= rangeEnd; d = d.AddDays(1))
                    {
                        foreach (var ws in weeklySchedules)
                        {
                            if (ws.DayOfWeek != d.DayOfWeek || d < ws.StartDate ||
                                (ws.EndDate.HasValue && d > ws.EndDate.Value))
                                continue;

                            if (materializedKeys.Contains((ws.Id, d)))
                                continue;

                            var alreadyExists = rows.Any(s =>
                                s.SessionDate == d && s.TeacherId == ws.TeacherId && s.StudentId == ws.StudentId &&
                                s.StartTime == ws.StartTime);
                            if (alreadyExists)
                                continue;

                            rows.Add(new ClassSession
                            {
                                Id = SchedulingService.EncodeProjectedSessionId(ws.Id, d),
                                TeacherId = ws.TeacherId,
                                Teacher = ws.Teacher,
                                StudentId = ws.StudentId,
                                Student = ws.Student,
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

                    rows = rows
                        .OrderByDescending(s => s.SessionDate)
                        .ThenBy(s => s.StartTime)
                        .Take(200)
                        .ToList();
                }
            }
        }

        return rows.Select(s => new AttendanceSessionItemDto(
            s.Id,
            s.TeacherId,
            s.Teacher.FullName,
            s.StudentId,
            s.Student?.FullName ?? "بدون هنرجو",
            s.Instrument?.Name ?? "تعیین‌نشده",
            s.SessionDate,
            _jalali.FormatJalaliDate(s.SessionDate),
            _jalali.GetPersianDayOfWeekName(s.SessionDate.DayOfWeek),
            s.StartTime,
            s.EndTime,
            s.DurationMinutes,
            s.SessionType,
            SchedulingService.GetSessionTypeLabel(s.SessionType),
            s.BookingStatus,
            s.AttendanceStatus,
            SchedulingService.GetAttendanceStatusLabel(s.AttendanceStatus),
            s.AttendanceStatus != AttendanceStatus.Pending,
            s.AttendanceUpdatedAt.HasValue ? _jalali.FormatJalaliDateTime(s.AttendanceUpdatedAt.Value) : null,
            s.AttendanceNotes,
            s.IsFinanciallySettled,
            s.SessionConsumed,
            s.AbsenceQuotaConsumed)).ToList();
    }

    public async Task<List<AttendanceHistoryItemDto>> GetSessionHistoryAsync(
        int sessionId,
        int currentUserId,
        UserRole currentRole,
        CancellationToken ct = default)
    {
        var session = await _db.ClassSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null)
            return [];

        if (currentRole == UserRole.Teacher && session.TeacherId != currentUserId)
            return [];
        if (currentRole == UserRole.Student && session.StudentId != currentUserId)
            return [];
        if (currentRole == UserRole.Referrer)
            return [];

        var histories = await _db.AttendanceHistories
            .AsNoTracking()
            .Include(h => h.ChangedByUser)
            .Where(h => h.ClassSessionId == sessionId)
            .OrderByDescending(h => h.ChangedAt)
            .ToListAsync(ct);

        return histories.Select(h => new AttendanceHistoryItemDto(
            h.Id,
            h.ClassSessionId,
            h.PreviousStatus,
            SchedulingService.GetAttendanceStatusLabel(h.PreviousStatus),
            h.NewStatus,
            SchedulingService.GetAttendanceStatusLabel(h.NewStatus),
            h.ChangedByUser.FullName,
            DashboardNavigationService.GetRoleDisplayName(h.ChangedByRole),
            _jalali.FormatJalaliDateTime(h.ChangedAt),
            h.Reason)).ToList();
    }

    public Task<ServiceResult> RecordOrUpdateAttendanceAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        AttendanceStatus newStatus,
        string? reason,
        string? notes,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return Task.FromResult(new ServiceResult(false, "شما مجاز به ثبت یا ویرایش حضور و غیاب نیستید."));

        return RecordOrUpdateAttendanceCoreAsync(
            actorUserId,
            actorRole,
            sessionId,
            newStatus,
            reason,
            notes,
            notifyStudent: true,
            ct);
    }

    public Task<ServiceResult> ApplyStudentAuthorizedAbsenceChangeAsync(
        int studentId,
        int sessionId,
        AttendanceStatus newStatus,
        string? reason,
        string? notes,
        CancellationToken ct = default)
    {
        if (newStatus != AttendanceStatus.AuthorizedAbsence && newStatus != AttendanceStatus.Pending)
            return Task.FromResult(new ServiceResult(false, "تغییر وضعیت درخواستی مجاز نیست."));

        return RecordOrUpdateAttendanceCoreAsync(
            studentId,
            UserRole.Student,
            sessionId,
            newStatus,
            reason,
            notes,
            notifyStudent: false,
            ct);
    }

    private async Task<ServiceResult> RecordOrUpdateAttendanceCoreAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        AttendanceStatus newStatus,
        string? reason,
        string? notes,
        bool notifyStudent,
        CancellationToken ct)
    {

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        if (sessionId < 0 && SchedulingService.TryDecodeProjectedSessionId(sessionId, out var wsId, out var occDate))
        {
            var ws = await _db.StudentWeeklySchedules
                .Include(x => x.Enrollment)
                .FirstOrDefaultAsync(x => x.Id == wsId && x.IsActive, ct);

            if (ws is null || ws.DayOfWeek != occDate.DayOfWeek || occDate < ws.StartDate ||
                (ws.EndDate.HasValue && occDate > ws.EndDate.Value))
                return new ServiceResult(false, "جلسه هفتگی مورد نظر یافت نشد.");

            var existing = await _db.ClassSessions.FirstOrDefaultAsync(s =>
                (s.WeeklyScheduleId == ws.Id && s.SessionDate == occDate)
                || (s.StudentId == ws.StudentId && s.TeacherId == ws.TeacherId && s.SessionDate == occDate &&
                    s.StartTime == ws.StartTime), ct);

            if (existing is null)
            {
                var nowMat = DateTimeOffset.UtcNow;
                var fallbackFee = ws.Enrollment?.SessionFee > 0
                    ? ws.Enrollment.SessionFee
                    : await _pricing.GetFallbackSessionFeeAsync(ws.TeacherId, ct);
                existing = new ClassSession
                {
                    TeacherId = ws.TeacherId,
                    StudentId = ws.StudentId,
                    EnrollmentId = ws.EnrollmentId,
                    RoomId = ws.RoomId,
                    InstrumentId = ws.InstrumentId,
                    TeacherAvailabilityId = ws.TeacherAvailabilityId,
                    WeeklyScheduleId = ws.Id,
                    SessionDate = occDate,
                    StartTime = ws.StartTime,
                    EndTime = ws.EndTime,
                    DurationMinutes = ws.DurationMinutes,
                    SessionType = SessionType.Regular,
                    BookingStatus = SessionBookingStatus.Booked,
                    AttendanceStatus = AttendanceStatus.Pending,
                    SessionFee = fallbackFee,
                    CreatedAt = nowMat,
                    UpdatedAt = nowMat
                };
                _db.ClassSessions.Add(existing);
                await _db.SaveChangesAsync(ct);
            }

            sessionId = existing.Id;
        }

        var session = await _db.ClassSessions
            .Include(s => s.Enrollment)
            .Include(s => s.Student)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null)
            return new ServiceResult(false, "جلسه مورد نظر یافت نشد.");

        if (actorRole == UserRole.Teacher && session.TeacherId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به ثبت حضور و غیاب برای کلاس‌های خودتان هستید.");

        if (actorRole == UserRole.Student && session.StudentId != actorUserId)
            return new ServiceResult(false, "این جلسه متعلق به شما نیست.");

        if (!session.StudentId.HasValue && newStatus is AttendanceStatus.Present or AttendanceStatus.AuthorizedAbsence
                or AttendanceStatus.UnauthorizedAbsence)
            return new ServiceResult(false, "برای کلاس بدون هنرجو نمی‌توان وضعیت حضور یا غیبت ثبت کرد.");

        var previousStatus = session.AttendanceStatus;
        var cleanReason = reason?.Trim();
        var cleanNotes = notes?.Trim();

        // Idempotent check if status hasn't changed
        if (previousStatus == newStatus)
        {
            if (session.AttendanceNotes != cleanNotes)
            {
                session.AttendanceNotes = cleanNotes;
                session.AttendanceUpdatedAt = DateTimeOffset.UtcNow;
                session.UpdatedAt = DateTimeOffset.UtcNow;
                await _db.SaveChangesAsync(ct);
            }

            if (tx is not null) await tx.CommitAsync(ct);
            return new ServiceResult(true, "وضعیت حضور و غیاب بدون تغییر باقی ماند (تراکنش تکراری ایجاد نشد).",
                session.Id);
        }

        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();

        var (desiredConsumeSession, desiredConsumeAbsenceQuota, desiredSettleFinance) =
            EvaluateEffects(newStatus, setting);
        var affectsRecords = previousStatus != AttendanceStatus.Pending
                             && (desiredConsumeSession != session.SessionConsumed
                                 || desiredConsumeAbsenceQuota != session.AbsenceQuotaConsumed
                                 || desiredSettleFinance != session.IsFinanciallySettled
                                 || previousStatus != newStatus);

        if (affectsRecords && string.IsNullOrWhiteSpace(cleanReason))
            return new ServiceResult(false,
                "هنگام اصلاح حضور و غیاب ثبت‌شده که بر سوابق آموزشی یا مالی اثر دارد، ذکر دلیل الزامی است.");

        var now = DateTimeOffset.UtcNow;

        var history = new AttendanceHistory
        {
            ClassSessionId = session.Id,
            PreviousStatus = previousStatus,
            NewStatus = newStatus,
            ChangedByUserId = actorUserId,
            ChangedByRole = actorRole,
            ChangedAt = now,
            Reason = cleanReason ?? (previousStatus == AttendanceStatus.Pending ? "ثبت اولیه حضور و غیاب" : null)
        };
        _db.AttendanceHistories.Add(history);
        await _db.SaveChangesAsync(ct);

        // Apply enrollment session count & quota deltas idempotently
        var targetEnrollment = session.Enrollment;
        if (targetEnrollment is null && session.StudentId.HasValue)
        {
            targetEnrollment = await _db.StudentEnrollments
                .Where(e => e.StudentId == session.StudentId.Value && e.IsActive)
                .OrderByDescending(e => e.TeacherId == session.TeacherId)
                .ThenByDescending(e => e.UpdatedAt)
                .FirstOrDefaultAsync(ct);
        }

        if (targetEnrollment is not null)
        {
            if (desiredConsumeSession && !session.SessionConsumed)
            {
                targetEnrollment.RemainingSessions = Math.Max(0, targetEnrollment.RemainingSessions - 1);
                targetEnrollment.UpdatedAt = now;
            }
            else if (!desiredConsumeSession && session.SessionConsumed)
            {
                targetEnrollment.RemainingSessions = Math.Min(targetEnrollment.TotalSessions,
                    targetEnrollment.RemainingSessions + 1);
                targetEnrollment.UpdatedAt = now;
            }

            if (desiredConsumeAbsenceQuota && !session.AbsenceQuotaConsumed)
            {
                targetEnrollment.UsedAuthorizedAbsences += 1;
                targetEnrollment.UpdatedAt = now;
            }
            else if (!desiredConsumeAbsenceQuota && session.AbsenceQuotaConsumed)
            {
                targetEnrollment.UsedAuthorizedAbsences = Math.Max(0, targetEnrollment.UsedAuthorizedAbsences - 1);
                targetEnrollment.UpdatedAt = now;
            }
        }

        // Apply idempotent append-only financial transactions or compensating adjustments
        if (desiredSettleFinance && !session.IsFinanciallySettled)
        {
            await CreateSettlementTransactionsAsync(session, newStatus, setting, history.Id, now, ct);
        }
        else if (!desiredSettleFinance && session.IsFinanciallySettled)
        {
            await CreateCompensatingReversalTransactionsAsync(session, history.Id, cleanReason, now, ct);
        }

        session.SessionConsumed = desiredConsumeSession;
        session.AbsenceQuotaConsumed = desiredConsumeAbsenceQuota;
        session.IsFinanciallySettled = desiredSettleFinance;
        session.AttendanceStatus = newStatus;
        session.AttendanceNotes = cleanNotes;
        if (!session.AttendanceRecordedAt.HasValue)
            session.AttendanceRecordedAt = now;
        session.AttendanceRecordedByUserId = actorUserId;
        session.AttendanceUpdatedAt = now;
        session.UpdatedAt = now;
        session.ConcurrencyStamp = Guid.NewGuid();

        if (newStatus == AttendanceStatus.ClassCancelled)
        {
            session.BookingStatus = SessionBookingStatus.Cancelled;
        }
        else if (session.BookingStatus == SessionBookingStatus.Cancelled)
        {
            session.BookingStatus =
                session.StudentId.HasValue ? SessionBookingStatus.Booked : SessionBookingStatus.Open;
        }

        try
        {
            await _db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ServiceResult(false, "این جلسه هم‌زمان ویرایش شده است. لطفاً صفحه را بروزرسانی کنید.");
        }

        await _nav.LogAuditAsync(actorUserId, actorRole, "RecordAttendance", nameof(ClassSession),
            session.Id.ToString(),
            $"{previousStatus} -> {newStatus} | Reason={cleanReason}", null, ct);

        if (notifyStudent && session.StudentId.HasValue)
        {
            await _nav.NotifyUserAsync(
                session.StudentId.Value,
                "ثبت وضعیت حضور و غیاب",
                $"وضعیت جلسه تاریخ {_jalali.FormatJalaliDate(session.SessionDate)} به «{SchedulingService.GetAttendanceStatusLabel(newStatus)}» تغییر یافت.",
                "Attendance",
                "/Student/AttendanceHistory",
                ct);
        }

        return new ServiceResult(true,
            $"وضعیت جلسه با موفقیت به «{SchedulingService.GetAttendanceStatusLabel(newStatus)}» ثبت شد.", session.Id);
    }

    private static (bool ConsumeSession, bool ConsumeAbsenceQuota, bool SettleFinance) EvaluateEffects(
        AttendanceStatus status,
        AcademySetting setting) => status switch
    {
        AttendanceStatus.Present => (true, false, true),
        AttendanceStatus.UnauthorizedAbsence => (true, false, setting.ChargeTeacherOnUnauthorizedAbsence),
        AttendanceStatus.AuthorizedAbsence => (false, true, setting.PayTeacherOnAuthorizedAbsence),
        AttendanceStatus.ClassHoliday => (false, false, false),
        AttendanceStatus.ClassCancelled => (false, false, false),
        _ => (false, false, false)
    };

    private async Task CreateSettlementTransactionsAsync(
        ClassSession session,
        AttendanceStatus newStatus,
        AcademySetting setting,
        int historyId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var fee = session.SessionFee > 0
            ? session.SessionFee
            : (session.Enrollment?.SessionFee > 0 ? session.Enrollment.SessionFee : setting.DefaultSessionFee);
        if (fee <= 0) return;

        var teacherShare = Math.Round(fee * setting.TeacherSharePercent / 100m, 2);
        var referrerId = session.Student?.ReferredByUserId;
        var referrerShare = 0m;

        // Referrer commission is awarded once, on the referred student's first Present session
        if (referrerId.HasValue && session.StudentId.HasValue && newStatus == AttendanceStatus.Present)
        {
            var netReferralPaid = await _db.FinancialTransactions
                .Where(f => f.ClassSession.StudentId == session.StudentId.Value
                            && f.RecipientUserId == referrerId.Value
                            && (f.TransactionType == FinancialTransactionType.ReferrerShare
                                || f.TransactionType == FinancialTransactionType.AdjustmentReversal))
                .SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;

            if (netReferralPaid <= 0m)
            {
                var customFixed = await _db.Users.AsNoTracking()
                    .Where(u => u.Id == referrerId.Value)
                    .Select(u => u.CustomReferrerFixedAmount)
                    .FirstOrDefaultAsync(ct);

                referrerShare = customFixed.HasValue
                    ? Math.Max(0m, customFixed.Value)
                    : (setting.ReferrerShareType == ReferrerShareType.FixedAmount
                        ? Math.Max(0m, setting.ReferrerShareFixedAmount)
                        : Math.Round(fee * setting.ReferrerSharePercent / 100m, 2));
            }
        }

        var academyShare = Math.Max(0m, fee - teacherShare - referrerShare);

        if (teacherShare > 0)
        {
            _db.FinancialTransactions.Add(new FinancialTransaction
            {
                ClassSessionId = session.Id,
                RecipientUserId = session.TeacherId,
                TransactionType = FinancialTransactionType.TeacherShare,
                Amount = teacherShare,
                IsAdjustment = false,
                RelatedAttendanceHistoryId = historyId,
                Description = $"سهم استاد بابت جلسه #{session.Id} ({_jalali.FormatJalaliDate(session.SessionDate)})",
                CreatedAt = now
            });
        }

        if (academyShare > 0)
        {
            _db.FinancialTransactions.Add(new FinancialTransaction
            {
                ClassSessionId = session.Id,
                RecipientUserId = null,
                TransactionType = FinancialTransactionType.AcademyShare,
                Amount = academyShare,
                IsAdjustment = false,
                RelatedAttendanceHistoryId = historyId,
                Description = $"سهم آموزشگاه بابت جلسه #{session.Id} ({_jalali.FormatJalaliDate(session.SessionDate)})",
                CreatedAt = now
            });
        }

        if (referrerId.HasValue && referrerShare > 0)
        {
            _db.FinancialTransactions.Add(new FinancialTransaction
            {
                ClassSessionId = session.Id,
                RecipientUserId = referrerId.Value,
                TransactionType = FinancialTransactionType.ReferrerShare,
                Amount = referrerShare,
                IsAdjustment = false,
                RelatedAttendanceHistoryId = historyId,
                Description = $"پاداش معرف بابت اولین حضور هنرجو در جلسه #{session.Id} ({_jalali.FormatJalaliDate(session.SessionDate)})",
                CreatedAt = now
            });
        }
    }

    private async Task CreateCompensatingReversalTransactionsAsync(
        ClassSession session,
        int historyId,
        string? reason,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var netByKey = await _db.FinancialTransactions
            .Where(f => f.ClassSessionId == session.Id)
            .GroupBy(f => new
            {
                f.RecipientUserId,
                OriginalType = f.TransactionType == FinancialTransactionType.AdjustmentReversal
                    ? FinancialTransactionType.AdjustmentReversal
                    : f.TransactionType
            })
            .Select(g => new { g.Key.RecipientUserId, NetAmount = g.Sum(x => x.Amount) })
            .ToListAsync(ct);

        foreach (var item in netByKey.Where(x => x.NetAmount > 0))
        {
            _db.FinancialTransactions.Add(new FinancialTransaction
            {
                ClassSessionId = session.Id,
                RecipientUserId = item.RecipientUserId,
                TransactionType = FinancialTransactionType.AdjustmentReversal,
                Amount = -item.NetAmount,
                IsAdjustment = true,
                RelatedAttendanceHistoryId = historyId,
                Description = $"تراکنش تعدیلی برگشت بابت اصلاح حضور و غیاب جلسه #{session.Id}: {reason}",
                CreatedAt = now
            });
        }
    }
}