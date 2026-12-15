using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Infrastructure.Services;

public class AcademyManagementService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    ISchedulingService scheduling,
    IStudentRequestService requests,
    IDashboardNavigationService nav,
    IPricingService? pricing = null,
    IDiscountService? discountService = null) : IAcademyManagementService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly IStudentRequestService _requests = requests;
    private readonly IDashboardNavigationService _nav = nav;
    private readonly IPricingService _pricing = pricing ?? new PricingService(db, jalali, nav);
    private readonly IDiscountService _discount = discountService ?? new DiscountService(db, jalali, nav);

    public async Task<AdminOverviewDto> GetAdminOverviewAsync(CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var todayParts = _jalali.ToJalali(today);
        var monthStart = _jalali.GetStartOfPersianMonth(todayParts.Year, todayParts.Month);
        var monthEnd = _jalali.GetEndOfPersianMonth(todayParts.Year, todayParts.Month);
        var monthName = _jalali.GetPersianMonthName(todayParts.Month);

        var totalStudents = await _db.Users.CountAsync(u => u.Role == UserRole.Student && u.IsActive, ct);
        var totalTeachers = await _db.Users.CountAsync(u => u.Role == UserRole.Teacher && u.IsActive, ct);
        var todaySessions = await _scheduling.GetCalendarSessionsAsync(0, UserRole.Admin, today, today, ct: ct);
        var pendingAttendance = await _db.ClassSessions.CountAsync(
            s => s.BookingStatus == SessionBookingStatus.Booked && s.AttendanceStatus == AttendanceStatus.Pending &&
                 s.SessionDate <= today, ct);
        var pendingReq = await _db.StudentRequests.CountAsync(r => r.Status == StudentRequestStatus.PendingReview, ct);
        var totalRevenue = await _db.FinancialTransactions.SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;

        var monthlyCompleted = await _db.ClassSessions.CountAsync(
            s => s.SessionDate >= monthStart
                 && s.SessionDate <= monthEnd
                 && s.BookingStatus != SessionBookingStatus.Cancelled
                 && s.AttendanceStatus == AttendanceStatus.Present,
            ct);

        var monthlyAuthAbs = await _db.ClassSessions.CountAsync(
            s => s.SessionDate >= monthStart
                 && s.SessionDate <= monthEnd
                 && s.BookingStatus != SessionBookingStatus.Cancelled
                 && s.AttendanceStatus == AttendanceStatus.AuthorizedAbsence,
            ct);

        var monthlyUnauthAbs = await _db.ClassSessions.CountAsync(
            s => s.SessionDate >= monthStart
                 && s.SessionDate <= monthEnd
                 && s.BookingStatus != SessionBookingStatus.Cancelled
                 && s.AttendanceStatus == AttendanceStatus.UnauthorizedAbsence,
            ct);

        var teachersEarned = await _db.FinancialTransactions
            .Where(f => f.RecipientUserId != null && f.RecipientUser!.Role == UserRole.Teacher)
            .SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;
        var teachersPaid = await _db.TeacherPayouts.SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var teachersPayable = teachersEarned - teachersPaid;

        var enrollmentAgg = await _db.StudentEnrollments
            .AsNoTracking()
            .Select(e => new
            {
                Total = e.TotalAmount > 0 ? e.TotalAmount : e.SessionFee * e.TotalSessions,
                e.PaidAmount,
                e.DiscountAmount
            })
            .ToListAsync(ct);

        var totalEnrolledTuition = enrollmentAgg.Sum(x => x.Total);
        var totalCollectedTuition = enrollmentAgg.Sum(x => x.PaidAmount);
        var totalStudentOutstanding = Math.Max(0m, totalEnrolledTuition - totalCollectedTuition);
        var totalDiscountsGranted = enrollmentAgg.Sum(x => x.DiscountAmount);

        var recentReq = (await _requests.GetRequestsAsync(0, UserRole.Admin, StudentRequestStatus.PendingReview, ct))
            .Take(5).ToList();

        return new AdminOverviewDto(
            totalStudents,
            totalTeachers,
            todaySessions.Count,
            pendingAttendance,
            pendingReq,
            totalRevenue,
            monthlyCompleted,
            monthlyAuthAbs,
            monthlyUnauthAbs,
            monthlyAuthAbs + monthlyUnauthAbs,
            teachersPayable,
            monthName,
            todaySessions,
            recentReq,
            totalEnrolledTuition,
            totalCollectedTuition,
            totalStudentOutstanding,
            totalDiscountsGranted);
    }

    public async Task<TeacherOverviewDto> GetTeacherOverviewAsync(int teacherId, CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var activeStudents = await _db.StudentEnrollments
            .Where(e => e.TeacherId == teacherId && e.IsActive)
            .Select(e => e.StudentId)
            .Distinct()
            .CountAsync(ct);

        var todaySessions =
            await _scheduling.GetCalendarSessionsAsync(teacherId, UserRole.Teacher, today, today, ct: ct);
        var pendingAttendance = await _db.ClassSessions.CountAsync(
            s => s.TeacherId == teacherId && s.BookingStatus == SessionBookingStatus.Booked &&
                 s.AttendanceStatus == AttendanceStatus.Pending && s.SessionDate <= today, ct);
        var pendingReq =
            await _db.StudentRequests.CountAsync(
                r => r.TeacherId == teacherId && r.Status == StudentRequestStatus.PendingReview, ct);
        var earned = await _db.FinancialTransactions.Where(f => f.RecipientUserId == teacherId)
            .SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;
        var settledPayouts =
            await _db.TeacherPayouts.Where(p => p.TeacherId == teacherId).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var recentReq =
            (await _requests.GetRequestsAsync(teacherId, UserRole.Teacher, StudentRequestStatus.PendingReview, ct))
            .Take(5).ToList();

        return new TeacherOverviewDto(
            activeStudents,
            todaySessions.Count,
            pendingAttendance,
            pendingReq,
            earned,
            settledPayouts,
            earned - settledPayouts,
            todaySessions,
            recentReq);
    }

    public async Task<StudentOverviewDto> GetStudentOverviewAsync(int studentId, CancellationToken ct = default)
    {
        var bookingContext = await _scheduling.GetStudentBookingContextAsync(studentId, ct);
        var present =
            await _db.ClassSessions.CountAsync(
                s => s.StudentId == studentId && s.AttendanceStatus == AttendanceStatus.Present, ct);
        var authAbs =
            await _db.ClassSessions.CountAsync(
                s => s.StudentId == studentId && s.AttendanceStatus == AttendanceStatus.AuthorizedAbsence, ct);
        var unauthAbs = await _db.ClassSessions.CountAsync(
            s => s.StudentId == studentId && s.AttendanceStatus == AttendanceStatus.UnauthorizedAbsence, ct);
        var pendingReq =
            await _db.StudentRequests.CountAsync(
                r => r.StudentId == studentId && r.Status == StudentRequestStatus.PendingReview, ct);
        var recentReq = (await _requests.GetRequestsAsync(studentId, UserRole.Student, null, ct)).Take(5).ToList();

        var studentEnrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId)
            .OrderByDescending(e => e.IsActive)
            .ThenByDescending(e => e.UpdatedAt)
            .ToListAsync(ct);

        var currentEnrollment =
            studentEnrollments.FirstOrDefault(e => e.IsActive) ?? studentEnrollments.FirstOrDefault();
        var currentDto = currentEnrollment is null ? null : MapEnrollmentDto(currentEnrollment);
        var paymentHistory = await GetEnrollmentPaymentsAsync(studentId, null, ct);

        var totalTuition =
            studentEnrollments.Sum(e => e.TotalAmount > 0 ? e.TotalAmount : e.SessionFee * e.TotalSessions);
        var standalonePaid = paymentHistory.Where(p => p.EnrollmentId == 0).Sum(p => p.Amount);
        var totalPaid = studentEnrollments.Sum(e => e.PaidAmount) + standalonePaid;
        var totalRemaining = Math.Max(0m, totalTuition - studentEnrollments.Sum(e => e.PaidAmount));
        var totalDiscount = studentEnrollments.Sum(e => e.DiscountAmount);

        var walletBalance = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == studentId)
            .Select(u => u.WalletBalance)
            .FirstOrDefaultAsync(ct);

        var walletTxEntities = await _db.StudentWalletTransactions
            .AsNoTracking()
            .Include(t => t.CreatedByUser)
            .Where(t => t.StudentId == studentId)
            .OrderByDescending(t => t.CreatedAt)
            .Take(25)
            .ToListAsync(ct);

        var walletTransactions = walletTxEntities.Select(t => new StudentWalletTransactionDto(
            t.Id,
            t.TransactionType,
            t.TransactionType switch
            {
                StudentWalletTransactionType.ManualCredit => "شارژ کیف پول",
                StudentWalletTransactionType.TermPaymentDebit => "پرداخت شهریه ترم از کیف پول",
                StudentWalletTransactionType.Adjustment => "تعدیل کیف پول",
                _ => "تراکنش"
            },
            t.Amount,
            t.BalanceAfter,
            t.Description,
            t.CreatedByUser?.FullName ?? "سیستم",
            _jalali.FormatJalaliDateTime(t.CreatedAt))).ToList();

        var today = _jalali.TodayIran();
        var practiceEntities = await _db.PracticeAssignments
            .AsNoTracking()
            .Include(a => a.Teacher)
            .Include(a => a.Student)
            .Include(a => a.Instrument)
            .Where(a => a.StudentId == studentId && a.Status != PracticeAssignmentStatus.Completed)
            .OrderByDescending(a => a.CreatedAt)
            .Take(10)
            .ToListAsync(ct);

        var upcomingPractices = practiceEntities.Select(a => new PracticeAssignmentItemDto(
            a.Id,
            a.TeacherId,
            a.Teacher.FullName,
            a.StudentId,
            a.Student.FullName,
            a.EnrollmentId,
            a.InstrumentId,
            a.Instrument?.Name,
            a.ClassSessionId,
            a.Title,
            a.LessonTopic,
            a.Instructions,
            a.PracticeNotes,
            a.DueDate.HasValue ? _jalali.FormatJalaliDate(a.DueDate.Value) : null,
            a.DueDate.HasValue && a.DueDate.Value < today && a.Status != PracticeAssignmentStatus.Completed,
            a.Status,
            a.Status switch
            {
                PracticeAssignmentStatus.Pending => "در انتظار شروع",
                PracticeAssignmentStatus.InProgress => "در حال تمرین",
                PracticeAssignmentStatus.Submitted => "ارسال‌شده برای بررسی استاد",
                PracticeAssignmentStatus.NeedsRevision => "نیازمند تمرین بیشتر",
                PracticeAssignmentStatus.Completed => "تکمیل و تأییدشده",
                _ => "نامشخص"
            },
            a.StudentProgressPercent,
            a.StudentNotes,
            a.StudentSubmittedAt.HasValue ? _jalali.FormatJalaliDateTime(a.StudentSubmittedAt.Value) : null,
            a.TeacherFeedback,
            a.TeacherReviewedAt.HasValue ? _jalali.FormatJalaliDateTime(a.TeacherReviewedAt.Value) : null,
            _jalali.FormatJalaliDateTime(a.CreatedAt))).ToList();

        var termOrders = await _db.TermPaymentOrders
            .AsNoTracking()
            .Include(o => o.Student)
            .Include(o => o.Teacher)
            .Include(o => o.Instrument)
            .Include(o => o.ReviewerUser)
            .Where(o => o.StudentId == studentId && o.Status != TermPaymentOrderStatus.AwaitingPaymentMethod)
            .OrderByDescending(o => o.CreatedAt)
            .Take(10)
            .ToListAsync(ct);

        var myTermOrders = termOrders.Select(o => new TermOrderReviewItemDto(
            o.Id,
            o.OrderNumber,
            o.StudentId,
            o.Student.FullName,
            JalaliDateService.ToPersianDigits(o.Student.PhoneNumber),
            o.TeacherId,
            o.Teacher.FullName,
            o.Instrument.Name,
            o.PlanNameSnapshot,
            o.DurationMinutes,
            o.PaymentType,
            o.PeriodMonths,
            o.CalculatedSessions,
            o.ApprovedSessions,
            o.TotalAmount,
            o.WalletUsedAmount,
            o.PayableAmount,
            o.Status,
            o.Status switch
            {
                TermPaymentOrderStatus.PendingGateway => "در انتظار درگاه",
                TermPaymentOrderStatus.PendingCardReview => "در انتظار بررسی فیش",
                TermPaymentOrderStatus.Approved => "تأیید و فعال‌شده",
                TermPaymentOrderStatus.Rejected => "فیش رد شده",
                TermPaymentOrderStatus.Cancelled => "لغو شده",
                _ => "در انتظار پرداخت"
            },
            o.ReceiptImagePath,
            o.ReceiptUploadedAt.HasValue ? _jalali.FormatJalaliDateTime(o.ReceiptUploadedAt.Value) : null,
            o.ReviewerUser?.FullName,
            o.ReviewedAt.HasValue ? _jalali.FormatJalaliDateTime(o.ReviewedAt.Value) : null,
            o.ReviewerNotes,
            _jalali.FormatJalaliDateTime(o.CreatedAt))).ToList();

        return new StudentOverviewDto(
            bookingContext,
            present,
            authAbs,
            unauthAbs,
            pendingReq,
            recentReq,
            currentDto,
            paymentHistory,
            totalTuition,
            totalPaid,
            totalRemaining,
            totalDiscount,
            walletBalance,
            walletTransactions,
            upcomingPractices,
            myTermOrders);
    }

    public async Task<ReferrerOverviewDto> GetReferrerOverviewAsync(int referrerId, CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == referrerId, ct);
        var setting = await GetSettingsAsync(ct);

        var referred = await _db.Users
            .AsNoTracking()
            .Where(u => u.ReferredByUserId == referrerId)
            .Include(u => u.StudentEnrollments)
            .ThenInclude(e => e.Instrument)
            .Include(u => u.StudentEnrollments)
            .ThenInclude(e => e.Teacher)
            .OrderByDescending(u => u.CreatedAt)
            .ToListAsync(ct);

        var txs = await _db.FinancialTransactions
            .AsNoTracking()
            .Include(f => f.ClassSession)
            .ThenInclude(s => s.Student)
            .Where(f => f.RecipientUserId == referrerId)
            .OrderByDescending(f => f.CreatedAt)
            .ToListAsync(ct);

        var rewardedStudentIds = txs
            .Where(f => f.ClassSession.StudentId.HasValue)
            .GroupBy(f => f.ClassSession.StudentId!.Value)
            .Where(g => g.Sum(x => x.Amount) > 0)
            .Select(g => g.Key)
            .ToHashSet();

        var invitedClicks = await _db.ReferralLinkVisits.CountAsync(v => v.ReferrerUserId == referrerId, ct);
        var settledPayouts = await _db.ReferrerPayouts.Where(p => p.ReferrerId == referrerId).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var reservedWithdrawal = await _db.WithdrawalRequests
            .Where(w => w.UserId == referrerId && (w.Status == WithdrawalRequestStatus.Pending || w.Status == WithdrawalRequestStatus.Approved))
            .SumAsync(w => (decimal?)w.RequestedAmount, ct) ?? 0m;

        var totalEarned = txs.Sum(t => t.Amount);
        var availableWallet = Math.Max(0m, totalEarned - settledPayouts - reservedWithdrawal);

        var enrolledCount = 0;
        var paidCount = 0;
        var rewardPendingCount = 0;
        var rewardEligibleCount = 0;

        var studentDtos = referred.Select(u =>
        {
            var active = u.StudentEnrollments.FirstOrDefault(e => e.IsActive)
                         ?? u.StudentEnrollments.OrderByDescending(e => e.UpdatedAt).FirstOrDefault();
            var hasEnrollment = u.StudentEnrollments.Count > 0;
            var hasPaid = u.StudentEnrollments.Any(e => e.PaidAmount > 0);
            var hasReward = rewardedStudentIds.Contains(u.Id);

            if (hasEnrollment) enrolledCount++;
            if (hasPaid) paidCount++;
            if (hasReward) rewardEligibleCount++;
            else if (hasEnrollment) rewardPendingCount++;

            var stageLabel = hasReward
                ? "واجد پاداش (حضور تأییدشده)"
                : hasPaid
                    ? "ثبت‌نام و پرداخت‌شده"
                    : hasEnrollment
                        ? "ثبت‌نام دوره انجام‌شده"
                        : "ثبت‌نام اولیه (بدون دوره)";

            var rewardLabel = hasReward
                ? "پاداش محاسبه‌شده"
                : hasEnrollment
                    ? "در انتظار اولین جلسه حضور"
                    : "در انتظار ثبت‌نام و حضور";

            var maskedPhone = u.PhoneNumber.Length >= 7
                ? $"{u.PhoneNumber[..4]}***{u.PhoneNumber[^4..]}"
                : u.PhoneNumber;

            return new ReferredStudentItemDto(
                u.Id,
                u.FullName,
                JalaliDateService.ToPersianDigits(maskedPhone),
                _jalali.FormatJalaliDate(DateOnly.FromDateTime(_jalali.ToIranTime(u.CreatedAt).DateTime)),
                u.IsActive,
                active?.Instrument.Name,
                active?.Teacher.FullName,
                hasEnrollment,
                hasPaid,
                stageLabel,
                rewardLabel);
        }).ToList();

        var commissionDtos = txs.Select(t => new ReferrerCommissionItemDto(
            t.Id,
            t.ClassSessionId,
            _jalali.FormatJalaliDate(t.ClassSession.SessionDate),
            t.ClassSession.Student?.FullName ?? "هنرجو",
            t.Amount,
            t.IsAdjustment,
            _jalali.FormatJalaliDateTime(t.CreatedAt),
            t.Description)).ToList();

        var policySummary = user.CustomReferrerFixedAmount.HasValue
            ? $"مبلغ ثابت اختصاصی شما: {PersianTextHelper.ToPersianDigits(user.CustomReferrerFixedAmount.Value.ToString("N0"))} تومان به ازای اولین حضور موفق هر هنرجوی معرفی‌شده"
            : setting.ReferrerShareType == ReferrerShareType.Percent
                ? $"سهم معرفی: {PersianTextHelper.ToPersianDigits(setting.ReferrerSharePercent.ToString("0.#"))}٪ از اولین جلسه حضور هر هنرجوی معرفی‌شده"
                : $"سهم معرفی: {PersianTextHelper.ToPersianDigits(setting.ReferrerShareFixedAmount.ToString("N0"))} تومان به ازای اولین حضور موفق هر هنرجوی معرفی‌شده";

        return new ReferrerOverviewDto(
            user.ReferralCode,
            referred.Count,
            totalEarned,
            studentDtos,
            commissionDtos,
            invitedClicks,
            enrolledCount,
            paidCount,
            rewardPendingCount,
            rewardEligibleCount,
            settledPayouts,
            reservedWithdrawal,
            availableWallet,
            policySummary);
    }

    public async Task<List<AdminEnrollmentListItemDto>> GetEnrollmentsAsync(int? teacherId = null,
        CancellationToken ct = default)
    {
        var query = _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(e => e.TeacherId == teacherId.Value && e.IsActive);

        var items = await query.OrderByDescending(e => e.UpdatedAt).ToListAsync(ct);
        return items.Select(MapEnrollmentDto).ToList();
    }

    private AdminEnrollmentListItemDto MapEnrollmentDto(StudentEnrollment e)
    {
        var totalAmount = e.TotalAmount > 0
            ? e.TotalAmount
            : Math.Round(e.SessionFee * e.TotalSessions, 2, MidpointRounding.AwayFromZero);
        var remaining = Math.Max(0m, totalAmount - e.PaidAmount);
        var stdPrice = e.StandardPricePerSessionSnapshot > 0 ? e.StandardPricePerSessionSnapshot : e.SessionFee;
        var discPrice = e.DiscountedPricePerSessionSnapshot > 0 ? e.DiscountedPricePerSessionSnapshot : e.SessionFee;
        var paymentLabel = e.PaymentType == EnrollmentPaymentType.Upfront ? "پرداخت یکجا (تخفیف‌دار)" : "پرداخت عادی";

        return new AdminEnrollmentListItemDto(
            e.Id,
            e.StudentId,
            e.Student.FullName,
            JalaliDateService.ToPersianDigits(e.Student.PhoneNumber),
            e.TeacherId,
            e.Teacher.FullName,
            e.InstrumentId,
            e.Instrument.Name,
            e.TotalSessions,
            e.RemainingSessions,
            e.UsedAuthorizedAbsences,
            e.MaxAuthorizedAbsences,
            e.UsedReschedules,
            e.MaxReschedules,
            e.SessionFee,
            e.IsActive,
            e.EnrollmentPlanId,
            string.IsNullOrWhiteSpace(e.PlanNameSnapshot)
                ? $"{JalaliDateService.ToPersianDigits(e.DurationMinutes > 0 ? e.DurationMinutes : 20)} دقیقه‌ای"
                : e.PlanNameSnapshot,
            e.DurationMinutes > 0 ? e.DurationMinutes : 20,
            e.PaymentType,
            paymentLabel,
            e.PeriodMonths > 0 ? e.PeriodMonths : 1,
            e.PeriodStartDate.HasValue ? _jalali.FormatJalaliDate(e.PeriodStartDate.Value) : null,
            e.PeriodEndDate.HasValue ? _jalali.FormatJalaliDate(e.PeriodEndDate.Value) : null,
            stdPrice,
            discPrice,
            totalAmount,
            e.DiscountAmount,
            e.PaidAmount,
            remaining);
    }

    public Task<List<User>> GetUsersByRoleAsync(UserRole role, CancellationToken ct = default)
        => _db.Users.AsNoTracking().Where(u => u.Role == role).OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
            .ToListAsync(ct);

    public Task<List<Room>> GetRoomsAsync(CancellationToken ct = default)
        => _db.Rooms.AsNoTracking().Include(r => r.RoomInstruments).ThenInclude(ri => ri.Instrument)
            .OrderBy(r => r.Code).ToListAsync(ct);

    public Task<List<Instrument>> GetInstrumentsAsync(CancellationToken ct = default)
        => _db.Instruments.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.SortOrder).ToListAsync(ct);

    public async Task<AcademySetting> GetSettingsAsync(CancellationToken ct = default)
        => await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();

    public async Task<ServiceResult> UpdateSettingsAsync(int adminUserId, AcademySetting updated,
        CancellationToken ct = default)
    {
        if (updated.TeacherSharePercent + updated.AcademySharePercent != 100m)
            return new ServiceResult(false, "مجموع درصد سهم استاد و سهم آموزشگاه باید برابر ۱۰۰٪ باشد.");

        if (updated.ReferrerShareType == ReferrerShareType.Percent)
        {
            if (updated.ReferrerSharePercent < 0 || updated.ReferrerSharePercent > updated.AcademySharePercent)
                return new ServiceResult(false, "درصد سهم معرف نمی‌تواند منفی یا بیشتر از سهم آموزشگاه باشد.");
        }
        else if (updated.ReferrerShareType == ReferrerShareType.FixedAmount)
        {
            if (updated.ReferrerShareFixedAmount < 0)
                return new ServiceResult(false, "مبلغ ثابت سهم معرف نمی‌تواند منفی باشد.");
        }
        else
        {
            return new ServiceResult(false, "نوع محاسبه سهم معرف معتبر نیست.");
        }

        if (updated.AbsenceNoticeDeadlineHours < 0 || updated.DefaultSessionDurationMinutes < 15 || updated.NewStudentFreeSessionsCount < 0)
            return new ServiceResult(false, "مقادیر مهلت اعلام غیبت، مدت پیش‌فرض جلسه یا تعداد جلسات رایگان نامعتبر است.");

        var current = await _db.AcademySettings.FirstOrDefaultAsync(ct);
        if (current is null)
        {
            updated.Id = 1;
            updated.UpdatedAt = DateTimeOffset.UtcNow;
            _db.AcademySettings.Add(updated);
        }
        else
        {
            current.AbsenceNoticeDeadlineHours = updated.AbsenceNoticeDeadlineHours;
            current.DefaultAuthorizedAbsenceQuota = updated.DefaultAuthorizedAbsenceQuota;
            current.DefaultRescheduleQuota = updated.DefaultRescheduleQuota;
            current.NewStudentFreeSessionsCount = Math.Max(0, updated.NewStudentFreeSessionsCount);
            current.DefaultSessionDurationMinutes = updated.DefaultSessionDurationMinutes;
            current.DefaultSessionFee = updated.DefaultSessionFee;
            current.TeacherSharePercent = updated.TeacherSharePercent;
            current.AcademySharePercent = updated.AcademySharePercent;
            current.ReferrerShareType = updated.ReferrerShareType;
            current.ReferrerSharePercent = updated.ReferrerSharePercent;
            current.ReferrerShareFixedAmount = updated.ReferrerShareFixedAmount;
            current.ChargeTeacherOnUnauthorizedAbsence = updated.ChargeTeacherOnUnauthorizedAbsence;
            current.PayTeacherOnAuthorizedAbsence = updated.PayTeacherOnAuthorizedAbsence;
            current.BirthdayDiscountEnabled = updated.BirthdayDiscountEnabled;
            current.BirthdayDiscountType = updated.BirthdayDiscountType;
            current.BirthdayDiscountValue = Math.Max(0m, updated.BirthdayDiscountValue);
            current.BirthdayDiscountMaxAmount = updated.BirthdayDiscountMaxAmount is > 0 ? updated.BirthdayDiscountMaxAmount : null;
            current.BirthdayDiscountMinPurchaseAmount = Math.Max(0m, updated.BirthdayDiscountMinPurchaseAmount);
            current.BirthdayDiscountValidDaysBefore = Math.Max(0, updated.BirthdayDiscountValidDaysBefore);
            current.BirthdayDiscountValidDaysAfter = Math.Max(0, updated.BirthdayDiscountValidDaysAfter);
            current.BirthdayDiscountActiveStudentsOnly = updated.BirthdayDiscountActiveStudentsOnly;
            current.AllowTeacherDiscountCodes = updated.AllowTeacherDiscountCodes;
            current.TeacherDiscountRequireApproval = updated.TeacherDiscountRequireApproval;
            current.TeacherDiscountMaxPercent = Math.Clamp(updated.TeacherDiscountMaxPercent, 0m, 100m);
            current.TeacherDiscountMaxFixedAmount = Math.Max(0m, updated.TeacherDiscountMaxFixedAmount);
            current.TeacherDiscountMaxUsageLimit = Math.Max(1, updated.TeacherDiscountMaxUsageLimit);
            current.TeacherDiscountCommissionPercent = Math.Clamp(updated.TeacherDiscountCommissionPercent, 0m, 100m);
            current.TeacherSmsEnabled = updated.TeacherSmsEnabled;
            current.TeacherSmsMaxRecipientsPerBatch = Math.Clamp(updated.TeacherSmsMaxRecipientsPerBatch, 1, 500);
            current.TeacherSmsDailyLimit = Math.Clamp(updated.TeacherSmsDailyLimit, 1, 5000);
            current.AllowTeacherWithdrawalRequests = updated.AllowTeacherWithdrawalRequests;
            current.MinTeacherWithdrawalAmount = Math.Max(0m, updated.MinTeacherWithdrawalAmount);
            current.AllowReferrerWithdrawalRequests = updated.AllowReferrerWithdrawalRequests;
            current.MinReferrerWithdrawalAmount = Math.Max(0m, updated.MinReferrerWithdrawalAmount);
            current.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "UpdateSettings", nameof(AcademySetting), "1",
            "Updated academy settings", null, ct);
        return new ServiceResult(true, "تنظیمات سیستم با موفقیت ذخیره شد.");
    }

    public async Task<ServiceResult> CreateOrUpdateEnrollmentAsync(
        int adminUserId,
        SaveStudentEnrollmentRequestDto request,
        CancellationToken ct = default)
    {
        var studentOk = await _db.Users.AnyAsync(u => u.Id == request.StudentId && u.Role == UserRole.Student, ct);
        var teacherOk = await _db.Users.AnyAsync(u => u.Id == request.TeacherId && u.Role == UserRole.Teacher, ct);
        var instOk = await _db.Instruments.AnyAsync(i => i.Id == request.InstrumentId && i.IsActive, ct);
        if (!studentOk || !teacherOk || !instOk)
            return new ServiceResult(false, "هنرجو، استاد یا ساز انتخاب‌شده معتبر نیست.");

        var now = DateTimeOffset.UtcNow;
        if (request.EnrollmentId.HasValue && request.EnrollmentId.Value > 0)
        {
            var e = await _db.StudentEnrollments.FirstOrDefaultAsync(x => x.Id == request.EnrollmentId.Value, ct);
            if (e is null) return new ServiceResult(false, "ثبت‌نام یافت نشد.");

            // Preserve historical pricing snapshots once enrollment is created!
            e.MaxAuthorizedAbsences = Math.Max(0, request.MaxAbsences);
            e.MaxReschedules = Math.Max(0, request.MaxReschedules);
            e.IsActive = request.IsActive;
            if (!string.IsNullOrWhiteSpace(request.Notes))
                e.Notes = request.Notes.Trim();
            e.UpdatedAt = now;

            await _db.SaveChangesAsync(ct);
            await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "UpdateEnrollment", nameof(StudentEnrollment),
                e.Id.ToString(), $"IsActive={e.IsActive}", null, ct);
            return new ServiceResult(true,
                "ثبت‌نام هنرجو با موفقیت به‌روزرسانی شد (سوابق تعرفه و قیمت‌گذاری قبلی حفظ شدند).", e.Id);
        }

        DateOnly periodStart = _jalali.TodayIran();
        if (!string.IsNullOrWhiteSpace(request.PeriodStartJalali))
        {
            if (!_jalali.TryParseJalali(request.PeriodStartJalali, out periodStart))
                return new ServiceResult(false, "تاریخ شروع دوره  معتبر نیست.");
        }

        var quote = await _pricing.CalculateEnrollmentQuoteAsync(
            new EnrollmentQuoteRequestDto(
                request.PlanId,
                request.TeacherId,
                request.PaymentType,
                request.PeriodMonths,
                periodStart,
                request.ScheduledDaysOfWeek,
                request.ManualTotalSessions),
            allowManualSessionCount: true,
            ct);

        if (!quote.Success)
            return new ServiceResult(false, quote.ErrorMessage ?? "خطا در محاسبه تعرفه ثبت‌نام.");

        int? appliedDiscountCodeId = null;
        string? appliedDiscountCodeText = null;
        decimal promoDiscountAmount = 0m;
        var finalTotalAmount = quote.FinalTotalAmount;
        if (!string.IsNullOrWhiteSpace(request.DiscountCode))
        {
            var preview = await _discount.PreviewDiscountAsync(
                request.DiscountCode, request.StudentId, quote.PlanId, request.InstrumentId, quote.FinalTotalAmount, ct);
            if (!preview.Success)
                return new ServiceResult(false, preview.ErrorMessage ?? "کد تخفیف معتبر نیست.");
            appliedDiscountCodeId = preview.DiscountCodeId;
            appliedDiscountCodeText = preview.NormalizedCode;
            promoDiscountAmount = preview.DiscountAmount;
            finalTotalAmount = preview.FinalAmount;
        }

        var initialPaid = request.InitialPaidAmount ?? 0m;
        if (initialPaid < 0 || initialPaid > finalTotalAmount)
            return new ServiceResult(false, "مبلغ پرداخت اولیه نمی‌تواند منفی یا بیشتر از مبلغ کل قابل پرداخت باشد.");

        if (request.IsActive)
        {
            var prev = await _db.StudentEnrollments.Where(x => x.StudentId == request.StudentId && x.IsActive)
                .ToListAsync(ct);
            var prevIds = prev.Select(p => p.Id).ToList();
            foreach (var p in prev)
            {
                p.IsActive = false;
                p.UpdatedAt = now;
            }
            if (prevIds.Count > 0)
            {
                var prevSchedules = await _db.StudentWeeklySchedules
                    .Where(ws => ws.EnrollmentId.HasValue && prevIds.Contains(ws.EnrollmentId.Value) && ws.IsActive)
                    .ToListAsync(ct);
                foreach (var pws in prevSchedules)
                {
                    pws.IsActive = false;
                    pws.EndDate = periodStart.AddDays(-1);
                    pws.UpdatedAt = now;
                }
            }
        }

        // Validate optional WeeklyStartTime + ScheduledDaysOfWeek before creating enrollment
        TimeOnly? parsedWeeklyStart = null;
        var weeklyAssignments = new List<(DayOfWeek Day, TimeOnly Start, TimeOnly End, int AvailabilityId, int? RoomId)>();
        if (!string.IsNullOrWhiteSpace(request.WeeklyStartTime) && request.ScheduledDaysOfWeek is { Count: > 0 })
        {
            if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(request.WeeklyStartTime.Trim()), "HH:mm",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var st))
            {
                return new ServiceResult(false, "فرمت ساعت شروع کلاس هفتگی نامعتبر است (مثال 14:00).");
            }

            var endT = st.AddMinutes(quote.DurationMinutes);
            if (endT <= st)
                return new ServiceResult(false, "ساعت انتخاب‌شده نامعتبر است.");

            parsedWeeklyStart = st;
            foreach (var dow in request.ScheduledDaysOfWeek.Distinct())
            {
                if (dow == DayOfWeek.Friday)
                    return new ServiceResult(false, "روز جمعه برای کلاس هفتگی مجاز نیست.");

                var matchingAvail = await _db.TeacherAvailabilities.AsNoTracking()
                    .Where(a => a.TeacherId == request.TeacherId
                                && a.DayOfWeek == dow
                                && a.IsActive
                                && a.StartTime <= st
                                && a.EndTime >= endT)
                    .OrderBy(a => a.StartTime)
                    .FirstOrDefaultAsync(ct);

                if (matchingAvail is null)
                {
                    var dayName = _jalali.GetPersianDayOfWeekName(dow);
                    return new ServiceResult(false, $"ساعت {PhoneNumberNormalizer.ToEnglishDigits(request.WeeklyStartTime)} در بازه حضور فعال استاد برای روز {dayName} قرار ندارد.");
                }

                var teacherBusy = await _db.StudentWeeklySchedules.AnyAsync(ws =>
                    ws.IsActive && ws.TeacherId == request.TeacherId && ws.DayOfWeek == dow && ws.StartTime < endT && ws.EndTime > st, ct);
                if (teacherBusy)
                {
                    var dayName = _jalali.GetPersianDayOfWeekName(dow);
                    return new ServiceResult(false, $"استاد در روز {dayName} ساعت {request.WeeklyStartTime} کلاس هفتگی دیگری دارد.");
                }

                var studentBusy = await _db.StudentWeeklySchedules.AnyAsync(ws =>
                    ws.IsActive && ws.StudentId == request.StudentId && ws.DayOfWeek == dow && ws.StartTime < endT && ws.EndTime > st, ct);
                if (studentBusy)
                {
                    var dayName = _jalali.GetPersianDayOfWeekName(dow);
                    return new ServiceResult(false, $"هنرجو در روز {dayName} ساعت {request.WeeklyStartTime} برنامه هفتگی دیگری دارد.");
                }

                weeklyAssignments.Add((dow, st, endT, matchingAvail.Id, request.WeeklyRoomId ?? matchingAvail.RoomId));
            }
        }

        var enrollment = new StudentEnrollment
        {
            StudentId = request.StudentId,
            TeacherId = request.TeacherId,
            InstrumentId = request.InstrumentId,
            EnrollmentPlanId = quote.PlanId,
            PlanNameSnapshot = quote.PlanName,
            DurationMinutes = quote.DurationMinutes,
            PaymentType = quote.PaymentType,
            PeriodMonths = quote.PeriodMonths,
            PeriodStartDate = quote.PeriodStartDate,
            PeriodEndDate = quote.PeriodEndDate,
            TotalSessions = quote.SessionCount,
            RemainingSessions = quote.SessionCount,
            StandardPricePerSessionSnapshot = quote.StandardPricePerSession,
            DiscountedPricePerSessionSnapshot = quote.DiscountedPricePerSession,
            SessionFee = quote.AppliedPricePerSession,
            TotalAmount = finalTotalAmount,
            DiscountAmount = quote.DiscountAmount + promoDiscountAmount,
            PaidAmount = Math.Round(initialPaid, 2, MidpointRounding.AwayFromZero),
            AppliedDiscountCodeId = appliedDiscountCodeId,
            PromoDiscountAmount = promoDiscountAmount,
            MaxAuthorizedAbsences = Math.Max(0, request.MaxAbsences),
            MaxReschedules = Math.Max(0, request.MaxReschedules),
            IsActive = request.IsActive,
            Notes = request.Notes?.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.StudentEnrollments.Add(enrollment);
        await _db.SaveChangesAsync(ct);

        if (appliedDiscountCodeId.HasValue)
        {
            await _discount.RecordRedemptionAsync(appliedDiscountCodeId.Value, request.StudentId, enrollment.Id,
                quote.FinalTotalAmount, promoDiscountAmount, ct);
        }

        if (weeklyAssignments.Count > 0 && request.IsActive)
        {
            foreach (var wa in weeklyAssignments)
            {
                _db.StudentWeeklySchedules.Add(new StudentWeeklySchedule
                {
                    StudentId = request.StudentId,
                    TeacherId = request.TeacherId,
                    InstrumentId = request.InstrumentId,
                    EnrollmentId = enrollment.Id,
                    RoomId = wa.RoomId,
                    TeacherAvailabilityId = wa.AvailabilityId,
                    DayOfWeek = wa.Day,
                    StartTime = wa.Start,
                    EndTime = wa.End,
                    DurationMinutes = quote.DurationMinutes,
                    StartDate = periodStart,
                    EndDate = quote.PeriodEndDate,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
            await _db.SaveChangesAsync(ct);
        }

        if (initialPaid > 0)
        {
            await CreatePaymentEntityAsync(
                enrollment,
                initialPaid,
                request.PaymentMethod,
                request.ReferenceCode,
                "پرداخت هم‌زمان با ثبت‌نام",
                adminUserId,
                now,
                ct);
            await _db.SaveChangesAsync(ct);
        }

        await _nav.NotifyUserAsync(
            request.StudentId,
            "تخصیص استاد و ثبت‌نام جدید",
            $"ثبت‌نام شما در پلن «{quote.PlanName}» ({PersianTextHelper.ToPersianDigits(quote.SessionCount)} جلسه) با موفقیت فعال شد. اکنون می‌توانید زمان کلاس خود را انتخاب کنید.",
            "Enrollment",
            "/Student/Dashboard/SelectTime",
            ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "CreateEnrollment", nameof(StudentEnrollment),
            enrollment.Id.ToString(),
            $"Student={request.StudentId}, Teacher={request.TeacherId}, Plan={quote.PlanId}, Fee={quote.AppliedPricePerSession}, Sessions={quote.SessionCount}, Total={quote.FinalTotalAmount}",
            null, ct);
        return new ServiceResult(true, "ثبت‌نام و محاسبه مالی دوره با موفقیت انجام شد.", enrollment.Id);
    }

    public async Task<ServiceResult> SetEnrollmentActiveAsync(
        int actorUserId,
        UserRole actorRole,
        int enrollmentId,
        bool isActive,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به تغییر وضعیت ثبت‌نام هنرجو نیستید.");

        var enrollment = await _db.StudentEnrollments
            .Include(e => e.Student)
            .FirstOrDefaultAsync(e => e.Id == enrollmentId, ct);

        if (enrollment is null)
            return new ServiceResult(false, "ثبت‌نام مورد نظر یافت نشد.");

        if (actorRole == UserRole.Teacher && enrollment.TeacherId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به آرشیو یا فعال‌سازی هنرجویان خودتان هستید.");

        var now = DateTimeOffset.UtcNow;
        var today = _jalali.TodayIran();

        enrollment.IsActive = isActive;
        enrollment.UpdatedAt = now;

        var linkedSchedules = await _db.StudentWeeklySchedules
            .Where(ws => ws.EnrollmentId == enrollment.Id)
            .ToListAsync(ct);

        if (!isActive)
        {
            foreach (var ws in linkedSchedules.Where(x => x.IsActive))
            {
                ws.IsActive = false;
                ws.EndDate = today;
                ws.UpdatedAt = now;
            }
        }
        else
        {
            // Reactivate the latest weekly schedule if no conflict exists
            var latestWs = linkedSchedules.OrderByDescending(x => x.UpdatedAt).FirstOrDefault();
            if (latestWs is not null && !latestWs.IsActive)
            {
                var hasConflict = await _db.StudentWeeklySchedules.AnyAsync(other =>
                    other.IsActive
                    && other.Id != latestWs.Id
                    && other.DayOfWeek == latestWs.DayOfWeek
                    && other.StartTime < latestWs.EndTime
                    && other.EndTime > latestWs.StartTime
                    && (other.TeacherId == latestWs.TeacherId || other.StudentId == latestWs.StudentId), ct);

                if (!hasConflict)
                {
                    latestWs.IsActive = true;
                    latestWs.EndDate = enrollment.PeriodEndDate;
                    latestWs.UpdatedAt = now;
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(
            actorUserId,
            actorRole,
            isActive ? "ReactivateEnrollment" : "ArchiveEnrollment",
            nameof(StudentEnrollment),
            enrollment.Id.ToString(),
            $"Student={enrollment.StudentId}, IsActive={isActive}",
            null,
            ct);

        var msg = isActive
            ? $"ثبت‌نام «{enrollment.Student.FullName}» مجدداً فعال شد."
            : $"هنرجو «{enrollment.Student.FullName}» آرشیو و غیرفعال شد و زمان هفتگی او از لیست‌ها حذف گردید.";

        return new ServiceResult(true, msg, enrollment.Id);
    }

    public async Task<List<User>> GetAllActiveUsersAsync(CancellationToken ct = default)
        => await _db.Users.AsNoTracking()
            .Where(u => u.IsActive)
            .OrderBy(u => u.Role)
            .ThenBy(u => u.FirstName)
            .ThenBy(u => u.LastName)
            .ToListAsync(ct);

    public async Task<ServiceResult> SetUserCustomReferrerAmountAsync(
        int adminUserId,
        int targetUserId,
        decimal? fixedAmount,
        CancellationToken ct = default)
    {
        if (fixedAmount.HasValue && fixedAmount.Value < 0)
            return new ServiceResult(false, "مبلغ ثابت معرف نمی‌تواند منفی باشد.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct);
        if (user is null)
            return new ServiceResult(false, "کاربر مورد نظر یافت نشد.");

        user.CustomReferrerFixedAmount = fixedAmount.HasValue
            ? Math.Round(fixedAmount.Value, 2, MidpointRounding.AwayFromZero)
            : null;
        user.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SetUserReferrerAmount", nameof(User),
            user.Id.ToString(), $"CustomReferrerFixedAmount={user.CustomReferrerFixedAmount}", null, ct);

        return new ServiceResult(true, fixedAmount.HasValue
            ? $"مبلغ ثابت کد معرف برای «{user.FullName}» به {PersianTextHelper.ToPersianDigits(fixedAmount.Value.ToString("N0"))} تومان تغییر یافت."
            : $"مبلغ کد معرف برای «{user.FullName}» به مقدار پیش‌فرض سیستم بازگردانده شد.");
    }

    public async Task<ServiceResult> StudentSelfEnrollAsync(
        int studentId,
        StudentSelfEnrollRequestDto request,
        CancellationToken ct = default)
    {
        var student = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == studentId && u.Role == UserRole.Student && u.IsActive, ct);
        if (student is null)
            return new ServiceResult(false, "حساب کاربری هنرجو یافت نشد یا غیرفعال است.");

        var teacher = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.TeacherId && u.Role == UserRole.Teacher && u.IsActive, ct);
        if (teacher is null)
            return new ServiceResult(false, "استاد انتخاب‌شده یافت نشد یا غیرفعال است.");

        var instrument = await _db.Instruments.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == request.InstrumentId && i.IsActive, ct);
        if (instrument is null)
            return new ServiceResult(false, "ساز انتخاب‌شده معتبر نیست.");

        var teacherHasInstruments = await _db.TeacherInstruments.AnyAsync(ti => ti.TeacherId == request.TeacherId, ct);
        if (teacherHasInstruments)
        {
            var teachesInstrument =
                await _db.TeacherInstruments.AnyAsync(
                    ti => ti.TeacherId == request.TeacherId && ti.InstrumentId == request.InstrumentId, ct);
            if (!teachesInstrument)
                return new ServiceResult(false, "استاد انتخاب‌شده ساز مورد نظر را تدریس نمی‌کند.");
        }

        var today = _jalali.TodayIran();
        var periodStart = today;
        if (!string.IsNullOrWhiteSpace(request.PeriodStartJalali))
        {
            if (!_jalali.TryParseJalali(request.PeriodStartJalali, out periodStart))
                return new ServiceResult(false, "تاریخ شروع دوره معتبر نیست.");
            if (periodStart < today)
                return new ServiceResult(false, "تاریخ شروع ثبت‌نام نمی‌تواند در گذشته باشد.");
        }

        var quote = await _pricing.CalculateEnrollmentQuoteAsync(
            new EnrollmentQuoteRequestDto(
                request.PlanId,
                request.TeacherId,
                request.PaymentType,
                request.PeriodMonths,
                periodStart,
                request.ScheduledDaysOfWeek),
            allowManualSessionCount: false,
            ct);

        if (!quote.Success)
            return new ServiceResult(false, quote.ErrorMessage ?? "خطا در محاسبه مبلغ ثبت‌نام.");

        int? appliedDiscountCodeId = null;
        decimal promoDiscountAmount = 0m;
        var finalTotalAmount = quote.FinalTotalAmount;
        if (!string.IsNullOrWhiteSpace(request.DiscountCode))
        {
            var preview = await _discount.PreviewDiscountAsync(
                request.DiscountCode, studentId, quote.PlanId, request.InstrumentId, quote.FinalTotalAmount, ct);
            if (!preview.Success)
                return new ServiceResult(false, preview.ErrorMessage ?? "کد تخفیف واردشده معتبر نیست.");
            appliedDiscountCodeId = preview.DiscountCodeId;
            promoDiscountAmount = preview.DiscountAmount;
            finalTotalAmount = preview.FinalAmount;
        }

        var setting = await GetSettingsAsync(ct);
        var now = DateTimeOffset.UtcNow;

        var prevActive =
            await _db.StudentEnrollments.Where(x => x.StudentId == studentId && x.IsActive).ToListAsync(ct);
        foreach (var p in prevActive)
        {
            p.IsActive = false;
            p.UpdatedAt = now;
        }

        var paidNow = request.RecordInitialPayment ? finalTotalAmount : 0m;
        var enrollment = new StudentEnrollment
        {
            StudentId = studentId,
            TeacherId = request.TeacherId,
            InstrumentId = request.InstrumentId,
            EnrollmentPlanId = quote.PlanId,
            PlanNameSnapshot = quote.PlanName,
            DurationMinutes = quote.DurationMinutes,
            PaymentType = quote.PaymentType,
            PeriodMonths = quote.PeriodMonths,
            PeriodStartDate = quote.PeriodStartDate,
            PeriodEndDate = quote.PeriodEndDate,
            TotalSessions = quote.SessionCount,
            RemainingSessions = quote.SessionCount,
            StandardPricePerSessionSnapshot = quote.StandardPricePerSession,
            DiscountedPricePerSessionSnapshot = quote.DiscountedPricePerSession,
            SessionFee = quote.AppliedPricePerSession,
            TotalAmount = finalTotalAmount,
            DiscountAmount = quote.DiscountAmount + promoDiscountAmount,
            PaidAmount = paidNow,
            AppliedDiscountCodeId = appliedDiscountCodeId,
            PromoDiscountAmount = promoDiscountAmount,
            MaxAuthorizedAbsences = setting.DefaultAuthorizedAbsenceQuota,
            MaxReschedules = setting.DefaultRescheduleQuota,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.StudentEnrollments.Add(enrollment);
        await _db.SaveChangesAsync(ct);

        if (appliedDiscountCodeId.HasValue)
        {
            await _discount.RecordRedemptionAsync(appliedDiscountCodeId.Value, studentId, enrollment.Id,
                quote.FinalTotalAmount, promoDiscountAmount, ct);
        }

        if (request.RecordInitialPayment && paidNow > 0)
        {
            await CreatePaymentEntityAsync(
                enrollment,
                paidNow,
                request.PaymentMethod,
                request.ReferenceCode,
                "پرداخت ثبت‌نام توسط هنرجو",
                studentId,
                now,
                ct);
            await _db.SaveChangesAsync(ct);
        }

        await _nav.NotifyUserAsync(
            request.TeacherId,
            "ثبت‌نام جدید هنرجو",
            $"{student.FullName} در پلن «{quote.PlanName}» برای ساز {instrument.Name} ({PersianTextHelper.ToPersianDigits(quote.SessionCount)} جلسه) ثبت‌نام کرد.",
            "Enrollment",
            "/Teacher/Dashboard/Students",
            ct);

        await _nav.LogAuditAsync(studentId, UserRole.Student, "StudentSelfEnroll", nameof(StudentEnrollment),
            enrollment.Id.ToString(),
            $"Teacher={request.TeacherId}, Plan={quote.PlanId}, PaymentType={quote.PaymentType}, Sessions={quote.SessionCount}, Total={quote.FinalTotalAmount}",
            null, ct);

        return new ServiceResult(true,
            $"ثبت‌نام شما در پلن «{quote.PlanName}» با موفقیت ثبت شد. اکنون می‌توانید ساعت هفتگی کلاس را انتخاب کنید.",
            enrollment.Id);
    }

    public async Task<ServiceResult> RecordEnrollmentPaymentAsync(
        int actorUserId,
        UserRole actorRole,
        RecordEnrollmentPaymentRequestDto request,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Student)
            return new ServiceResult(false, "شما مجاز به ثبت پرداخت شهریه نیستید.");

        var enrollment = await _db.StudentEnrollments
            .Include(e => e.Student)
            .FirstOrDefaultAsync(e => e.Id == request.EnrollmentId, ct);

        if (enrollment is null)
            return new ServiceResult(false, "ثبت‌نام مورد نظر یافت نشد.");

        if (actorRole == UserRole.Student && enrollment.StudentId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به پرداخت شهریه ثبت‌نام خودتان هستید.");

        var totalAmount = enrollment.TotalAmount > 0
            ? enrollment.TotalAmount
            : Math.Round(enrollment.SessionFee * enrollment.TotalSessions, 2, MidpointRounding.AwayFromZero);

        var remainingBalance = Math.Max(0m, totalAmount - enrollment.PaidAmount);
        if (remainingBalance <= 0)
            return new ServiceResult(false, "کل مبلغ این ثبت‌نام قبلاً تسویه شده است.");

        var amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
            return new ServiceResult(false, "مبلغ پرداختی باید بزرگتر از صفر باشد.");

        if (amount > remainingBalance)
            return new ServiceResult(false,
                $"مبلغ پرداختی نمی‌تواند از مانده بدهی ({PersianTextHelper.ToPersianDigits(remainingBalance.ToString("N0"))} تومان) بیشتر باشد.");

        var now = DateTimeOffset.UtcNow;
        if (enrollment.TotalAmount <= 0)
            enrollment.TotalAmount = totalAmount;

        var payment = await CreatePaymentEntityAsync(
            enrollment,
            amount,
            request.PaymentMethod,
            request.ReferenceCode,
            request.Notes,
            actorUserId,
            now,
            ct);

        enrollment.PaidAmount = Math.Round(enrollment.PaidAmount + amount, 2, MidpointRounding.AwayFromZero);
        enrollment.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(
            enrollment.StudentId,
            "ثبت پرداخت شهریه",
            $"پرداخت به مبلغ {PersianTextHelper.ToPersianDigits(amount.ToString("N0"))} تومان با شماره فاکتور {payment.InvoiceNumber} ثبت شد.",
            "Finance",
            "/Student/Dashboard",
            ct);

        await _nav.LogAuditAsync(actorUserId, actorRole, "RecordEnrollmentPayment", nameof(EnrollmentPayment),
            payment.Id.ToString(),
            $"Enrollment={enrollment.Id}, Amount={amount}, Invoice={payment.InvoiceNumber}", null, ct);

        return new ServiceResult(true,
            $"پرداخت به مبلغ {PersianTextHelper.ToPersianDigits(amount.ToString("N0"))} تومان با شماره فاکتور {payment.InvoiceNumber} ثبت شد.",
            payment.Id);
    }

    public async Task<List<EnrollmentPaymentItemDto>> GetEnrollmentPaymentsAsync(
        int? studentId = null,
        int? enrollmentId = null,
        CancellationToken ct = default)
    {
        var query = _db.EnrollmentPayments
            .AsNoTracking()
            .Include(p => p.Student)
            .Include(p => p.RecordedByUser)
            .Include(p => p.Enrollment)
            .ThenInclude(e => e!.Teacher)
            .Include(p => p.Enrollment)
            .ThenInclude(e => e!.Instrument)
            .AsQueryable();

        if (studentId.HasValue)
            query = query.Where(p => p.StudentId == studentId.Value);

        if (enrollmentId.HasValue)
            query = query.Where(p => p.EnrollmentId == enrollmentId.Value);

        var items = await query
            .OrderByDescending(p => p.PaidAt)
            .Take(200)
            .ToListAsync(ct);

        return items.Select(p => new EnrollmentPaymentItemDto(
            p.Id,
            p.InvoiceNumber,
            p.EnrollmentId ?? 0,
            p.StudentId,
            p.Student.FullName,
            p.Enrollment?.Teacher?.FullName ?? "—",
            p.Enrollment?.Instrument?.Name ?? "—",
            p.Amount,
            p.PaymentTypeSnapshot,
            p.PaymentTypeSnapshot == EnrollmentPaymentType.Upfront ? "پرداخت یکجا (تخفیف‌دار)" : "پرداخت عادی",
            p.PlanNameSnapshot,
            p.DurationMinutesSnapshot,
            p.PeriodMonthsSnapshot,
            p.SessionCountSnapshot,
            p.PricePerSessionSnapshot,
            p.TotalEnrollmentAmountSnapshot,
            p.DiscountAmountSnapshot,
            p.PaymentMethod,
            p.ReferenceCode,
            p.Notes,
            p.RecordedByUser?.FullName ?? p.Student.FullName,
            _jalali.FormatJalaliDateTime(p.PaidAt),
            p.AppliedDiscountCode,
            p.PromoDiscountAmountSnapshot)).ToList();
    }

    public async Task<List<StudentBalanceSummaryDto>> GetStudentBalanceSummariesAsync(CancellationToken ct = default)
    {
        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Student)
            .ToListAsync(ct);

        return enrollments
            .GroupBy(e => new { e.StudentId, e.Student.FullName, e.Student.PhoneNumber })
            .Select(g =>
            {
                var totalEnrolled = g.Sum(e => e.TotalAmount > 0 ? e.TotalAmount : e.SessionFee * e.TotalSessions);
                var totalDiscount = g.Sum(e => e.DiscountAmount);
                var totalPaid = g.Sum(e => e.PaidAmount);
                var remaining = Math.Max(0m, totalEnrolled - totalPaid);
                return new StudentBalanceSummaryDto(
                    g.Key.StudentId,
                    g.Key.FullName,
                    JalaliDateService.ToPersianDigits(g.Key.PhoneNumber),
                    g.Count(e => e.IsActive),
                    totalEnrolled,
                    totalDiscount,
                    totalPaid,
                    remaining);
            })
            .OrderByDescending(x => x.RemainingBalance)
            .ThenBy(x => x.StudentName)
            .ToList();
    }

    private async Task<EnrollmentPayment> CreatePaymentEntityAsync(
        StudentEnrollment enrollment,
        decimal amount,
        string? paymentMethod,
        string? referenceCode,
        string? notes,
        int? recordedByUserId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var jNow = _jalali.ToJalali(now);
        var existingCount = await _db.EnrollmentPayments.CountAsync(ct);
        var invoiceNumber =
            $"HN-{jNow.Year}{jNow.Month:D2}-{(existingCount + 1):D4}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";

        var totalAmount = enrollment.TotalAmount > 0
            ? enrollment.TotalAmount
            : Math.Round(enrollment.SessionFee * enrollment.TotalSessions, 2, MidpointRounding.AwayFromZero);

        string? appliedCodeText = null;
        if (enrollment.AppliedDiscountCodeId.HasValue)
        {
            appliedCodeText = await _db.DiscountCodes
                .Where(d => d.Id == enrollment.AppliedDiscountCodeId.Value)
                .Select(d => d.Code)
                .FirstOrDefaultAsync(ct);
        }

        var payment = new EnrollmentPayment
        {
            InvoiceNumber = invoiceNumber,
            EnrollmentId = enrollment.Id,
            StudentId = enrollment.StudentId,
            Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero),
            PaymentTypeSnapshot = enrollment.PaymentType,
            PlanNameSnapshot = string.IsNullOrWhiteSpace(enrollment.PlanNameSnapshot)
                ? $"{enrollment.DurationMinutes} دقیقه"
                : enrollment.PlanNameSnapshot,
            DurationMinutesSnapshot = enrollment.DurationMinutes > 0 ? enrollment.DurationMinutes : 20,
            PeriodMonthsSnapshot = enrollment.PeriodMonths > 0 ? enrollment.PeriodMonths : 1,
            SessionCountSnapshot = enrollment.TotalSessions,
            PricePerSessionSnapshot = enrollment.SessionFee,
            TotalEnrollmentAmountSnapshot = totalAmount,
            DiscountAmountSnapshot = enrollment.DiscountAmount,
            AppliedDiscountCode = appliedCodeText,
            PromoDiscountAmountSnapshot = enrollment.PromoDiscountAmount,
            PaymentMethod = string.IsNullOrWhiteSpace(paymentMethod) ? "کارت به کارت / نقدی" : paymentMethod.Trim(),
            ReferenceCode = string.IsNullOrWhiteSpace(referenceCode) ? null : referenceCode.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            RecordedByUserId = recordedByUserId,
            PaidAt = now
        };
        _db.EnrollmentPayments.Add(payment);
        return payment;
    }

    public async Task<ServiceResult> CreateUserAsync(
        int adminUserId,
        string phone,
        string firstName,
        string lastName,
        UserRole role,
        string? email,
        Gender gender,
        CancellationToken ct = default)
    {
        var normalized = PhoneNumberNormalizer.Normalize(phone);
        if (!PhoneNumberNormalizer.IsValidIranianMobile(normalized))
            return new ServiceResult(false, "شماره موبایل واردشده معتبر نیست.");

        if (await _db.Users.AnyAsync(u => u.PhoneNumber == normalized, ct))
            return new ServiceResult(false, "کاربری با این شماره موبایل قبلاً ثبت شده است.");

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            PhoneNumber = normalized,
            FirstName = firstName.Trim(),
            LastName = lastName.Trim(),
            Role = role,
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            Gender = gender,
            IsActive = true,
            ReferralCode = $"HN{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "CreateUser", nameof(User), user.Id.ToString(),
            $"Role={role}, Phone={normalized}", null, ct);
        return new ServiceResult(true, "کاربر جدید با موفقیت ایجاد شد.", user.Id);
    }

    public async Task<ServiceResult> SaveRoomAsync(
        int adminUserId,
        int? roomId,
        string name,
        string code,
        int capacity,
        bool isActive,
        int[] instrumentIds,
        string? notes,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(code))
            return new ServiceResult(false, "نام و کد اتاق الزامی است.");

        var cleanCode = code.Trim().ToUpperInvariant();
        if (await _db.Rooms.AnyAsync(r => r.Code == cleanCode && r.Id != (roomId ?? 0), ct))
            return new ServiceResult(false, "کد اتاق تکراری است.");

        Room? room;
        if (roomId.HasValue && roomId.Value > 0)
        {
            room = await _db.Rooms.Include(r => r.RoomInstruments).FirstOrDefaultAsync(r => r.Id == roomId.Value, ct);
            if (room is null)
                return new ServiceResult(false, "اتاق مورد نظر یافت نشد.");
            room.Name = name.Trim();
            room.Code = cleanCode;
            room.Capacity = Math.Max(1, capacity);
            room.IsActive = isActive;
            room.Notes = notes?.Trim();
            _db.RoomInstruments.RemoveRange(room.RoomInstruments);
        }
        else
        {
            room = new Room
            {
                Name = name.Trim(),
                Code = cleanCode,
                Capacity = Math.Max(1, capacity),
                IsActive = isActive,
                Notes = notes?.Trim()
            };
            _db.Rooms.Add(room);
            await _db.SaveChangesAsync(ct);
        }

        foreach (var instId in instrumentIds.Distinct())
            _db.RoomInstruments.Add(new RoomInstrument { RoomId = room.Id, InstrumentId = instId });

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SaveRoom", nameof(Room), room.Id.ToString(),
            $"Code={cleanCode}", null, ct);
        return new ServiceResult(true, "اطلاعات اتاق با موفقیت ذخیره شد.", room.Id);
    }

    public async Task<ServiceResult> DeleteRoomAsync(int adminUserId, int roomId, CancellationToken ct = default)
    {
        var room = await _db.Rooms
            .Include(r => r.RoomInstruments)
            .FirstOrDefaultAsync(r => r.Id == roomId, ct);

        if (room is null)
            return new ServiceResult(false, "اتاق مورد نظر یافت نشد.");

        var sessions = await _db.ClassSessions.Where(s => s.RoomId == roomId).ToListAsync(ct);
        foreach (var session in sessions)
            session.RoomId = null;

        var availabilities = await _db.TeacherAvailabilities.Where(a => a.RoomId == roomId).ToListAsync(ct);
        foreach (var availability in availabilities)
            availability.RoomId = null;

        var exceptions = await _db.TeacherAvailabilityExceptions.Where(e => e.RoomId == roomId).ToListAsync(ct);
        foreach (var exception in exceptions)
            exception.RoomId = null;

        var weeklySchedules = await _db.StudentWeeklySchedules.Where(w => w.RoomId == roomId).ToListAsync(ct);
        foreach (var schedule in weeklySchedules)
            schedule.RoomId = null;

        var requests = await _db.StudentRequests.Where(r => r.ProposedRoomId == roomId).ToListAsync(ct);
        foreach (var request in requests)
            request.ProposedRoomId = null;

        var roomName = room.Name;
        var roomCode = room.Code;

        _db.RoomInstruments.RemoveRange(room.RoomInstruments);
        _db.Rooms.Remove(room);
        await _db.SaveChangesAsync(ct);

        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "DeleteRoom", nameof(Room), roomId.ToString(),
            $"Code={roomCode}, Name={roomName}", null, ct);

        return new ServiceResult(true, $"اتاق «{roomName}» با موفقیت حذف شد.");
    }

    public async Task<Dictionary<int, List<int>>> GetTeacherInstrumentIdsMapAsync(CancellationToken ct = default)
    {
        var items = await _db.TeacherInstruments
            .AsNoTracking()
            .ToListAsync(ct);

        return items
            .GroupBy(ti => ti.TeacherId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.InstrumentId).Distinct().ToList());
    }

    public async Task<ServiceResult> SaveTeacherInstrumentsAsync(int adminUserId, int teacherId, int[] instrumentIds,
        CancellationToken ct = default)
    {
        var teacherExists = await _db.Users.AnyAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher, ct);
        if (!teacherExists)
            return new ServiceResult(false, "استاد مورد نظر یافت نشد.");

        var existing = await _db.TeacherInstruments
            .Where(ti => ti.TeacherId == teacherId)
            .ToListAsync(ct);

        _db.TeacherInstruments.RemoveRange(existing);

        var now = DateTimeOffset.UtcNow;
        var validInstrumentIds = await _db.Instruments
            .Where(i => i.IsActive && instrumentIds.Contains(i.Id))
            .Select(i => i.Id)
            .ToListAsync(ct);

        foreach (var instId in validInstrumentIds.Distinct())
        {
            _db.TeacherInstruments.Add(new TeacherInstrument
            {
                TeacherId = teacherId,
                InstrumentId = instId,
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SaveTeacherInstruments", nameof(User),
            teacherId.ToString(), $"Instruments={string.Join(",", validInstrumentIds)}", null, ct);
        return new ServiceResult(true, "سازهای تدریسی استاد با موفقیت ذخیره شد.", teacherId);
    }

    public async Task<List<FinancialTransactionItemDto>> GetFinancialTransactionsAsync(int? userId = null,
        CancellationToken ct = default)
    {
        var query = _db.FinancialTransactions
            .AsNoTracking()
            .Include(f => f.ClassSession)
            .Include(f => f.RecipientUser)
            .AsQueryable();

        if (userId.HasValue)
            query = query.Where(f => f.RecipientUserId == userId.Value);

        var items = await query.OrderByDescending(f => f.CreatedAt).Take(200).ToListAsync(ct);
        return items.Select(f => new FinancialTransactionItemDto(
            f.Id,
            f.ClassSessionId,
            _jalali.FormatJalaliDate(f.ClassSession.SessionDate),
            f.RecipientUser?.FullName ?? "آموزشگاه هم‌نوا",
            f.TransactionType,
            f.TransactionType switch
            {
                FinancialTransactionType.TeacherShare => "سهم استاد",
                FinancialTransactionType.AcademyShare => "سهم آموزشگاه",
                FinancialTransactionType.ReferrerShare => "سهم معرف",
                FinancialTransactionType.AdjustmentReversal => "تعدیل / برگشت مالی",
                _ => ""
            },
            f.Amount,
            f.IsAdjustment,
            f.Description,
            _jalali.FormatJalaliDateTime(f.CreatedAt))).ToList();
    }

    public async Task<List<TeacherBalanceSummaryDto>> GetTeacherBalanceSummariesAsync(CancellationToken ct = default)
    {
        var teachers = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Teacher)
            .OrderBy(u => u.FirstName)
            .ThenBy(u => u.LastName)
            .Select(u => new { u.Id, u.FullName })
            .ToListAsync(ct);

        var earnedByTeacher = await _db.FinancialTransactions
            .AsNoTracking()
            .Where(f => f.RecipientUserId != null && f.RecipientUser!.Role == UserRole.Teacher)
            .GroupBy(f => f.RecipientUserId!.Value)
            .Select(g => new { TeacherId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.TeacherId, x => x.Total, ct);

        var paidByTeacher = await _db.TeacherPayouts
            .AsNoTracking()
            .GroupBy(p => p.TeacherId)
            .Select(g => new { TeacherId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.TeacherId, x => x.Total, ct);

        return teachers
            .Select(t =>
            {
                var earned = earnedByTeacher.GetValueOrDefault(t.Id, 0m);
                var paid = paidByTeacher.GetValueOrDefault(t.Id, 0m);
                return new TeacherBalanceSummaryDto(t.Id, t.FullName, earned, paid, earned - paid);
            })
            .OrderByDescending(x => x.RemainingBalance)
            .ThenBy(x => x.TeacherName)
            .ToList();
    }

    public async Task<List<TeacherPayoutItemDto>> GetTeacherPayoutsAsync(int? teacherId = null,
        CancellationToken ct = default)
    {
        var query = _db.TeacherPayouts
            .AsNoTracking()
            .Include(p => p.Teacher)
            .Include(p => p.PaidByUser)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(p => p.TeacherId == teacherId.Value);

        var items = await query
            .OrderByDescending(p => p.PaidAt)
            .Take(200)
            .ToListAsync(ct);

        return items.Select(p => new TeacherPayoutItemDto(
            p.Id,
            p.TeacherId,
            p.Teacher.FullName,
            p.Amount,
            p.IsFullSettlement,
            p.Description,
            p.PaidByUser.FullName,
            _jalali.FormatJalaliDateTime(p.PaidAt))).ToList();
    }

    public async Task<ServiceResult> RecordTeacherPayoutAsync(
        int adminUserId,
        int teacherId,
        decimal? amount,
        bool fullSettlement,
        string? description,
        CancellationToken ct = default)
    {
        var teacher = await _db.Users.FirstOrDefaultAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher, ct);
        if (teacher is null)
            return new ServiceResult(false, "استاد مورد نظر یافت نشد.");

        var earned = await _db.FinancialTransactions
            .Where(f => f.RecipientUserId == teacherId)
            .SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;
        var paid = await _db.TeacherPayouts
            .Where(p => p.TeacherId == teacherId)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var remaining = earned - paid;

        decimal payoutAmount;
        if (fullSettlement)
        {
            if (remaining <= 0)
                return new ServiceResult(false, "برای این استاد مانده طلب قابل تسویه وجود ندارد.");
            payoutAmount = remaining;
        }
        else
        {
            if (!amount.HasValue || amount.Value <= 0)
                return new ServiceResult(false, "مبلغ واریزی باید بزرگتر از صفر باشد.");
            payoutAmount = Math.Round(amount.Value, 2);
        }

        var now = DateTimeOffset.UtcNow;
        var cleanDesc = string.IsNullOrWhiteSpace(description)
            ? (fullSettlement ? "تسویه کامل تا این تاریخ" : "واریز نقدی به استاد")
            : description.Trim();

        var payout = new TeacherPayout
        {
            TeacherId = teacherId,
            Amount = payoutAmount,
            IsFullSettlement = fullSettlement,
            Description = cleanDesc,
            PaidByUserId = adminUserId,
            PaidAt = now
        };
        _db.TeacherPayouts.Add(payout);

        _db.UserNotifications.Add(new UserNotification
        {
            UserId = teacherId,
            Title = "ثبت واریز مالی",
            Message =
                $"مبلغ {PersianTextHelper.ToPersianDigits(payoutAmount.ToString("N0"))} تومان بابت سهم تدریس برای شما ثبت و به سهم تسویه‌شده اضافه شد.",
            Category = "Finance",
            ActionUrl = "/Teacher/Dashboard",
            CreatedAt = now
        });

        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true,
            $"واریزی به مبلغ {PersianTextHelper.ToPersianDigits(payoutAmount.ToString("N0"))} تومان برای {teacher.FullName} ثبت شد.",
            payout.Id);
    }

    public Task<User?> GetUserProfileAsync(int userId, CancellationToken ct = default)
        => _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);

    public async Task<ServiceResult> UpdateUserProfileAsync(int userId, string firstName, string lastName,
        string? email, Gender gender, string? bio, DateOnly? birthDate = null, string? bankCardNumber = null,
        string? bankIban = null, string? bankAccountHolderName = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
            return new ServiceResult(false, "نام و نام خانوادگی الزامی است.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return new ServiceResult(false, "کاربر یافت نشد.");

        var normalizedEmail = string.IsNullOrWhiteSpace(email)
            ? null
            : AuthIdentifierHelper.NormalizeEmail(email);

        if (normalizedEmail is not null)
        {
            if (!AuthIdentifierHelper.IsValidEmail(normalizedEmail))
                return new ServiceResult(false, "فرمت ایمیل واردشده معتبر نیست.");

            var emailTaken = await _db.Users.AnyAsync(
                u => u.Id != userId && u.Email != null && u.Email.ToLower() == normalizedEmail,
                ct);
            if (emailTaken)
                return new ServiceResult(false, "این ایمیل قبلاً برای کاربر دیگری ثبت شده است.");
        }

        user.FirstName = firstName.Trim();
        user.LastName = lastName.Trim();
        user.Email = normalizedEmail;
        user.Gender = gender;
        user.Bio = bio?.Trim();
        if (birthDate.HasValue)
            user.BirthDate = birthDate.Value;
        if (bankCardNumber is not null)
            user.BankCardNumber = string.IsNullOrWhiteSpace(bankCardNumber) ? null : PhoneNumberNormalizer.ToEnglishDigits(bankCardNumber).Trim();
        if (bankIban is not null)
            user.BankIban = string.IsNullOrWhiteSpace(bankIban) ? null : PhoneNumberNormalizer.ToEnglishDigits(bankIban).Trim().ToUpperInvariant();
        if (bankAccountHolderName is not null)
            user.BankAccountHolderName = string.IsNullOrWhiteSpace(bankAccountHolderName) ? null : bankAccountHolderName.Trim();
        user.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, "اطلاعات پروفایل با موفقیت به‌روزرسانی شد.");
    }
}