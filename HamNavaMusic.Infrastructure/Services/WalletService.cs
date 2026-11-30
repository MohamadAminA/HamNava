using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class WalletService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IAcademyManagementService management,
    IDashboardNavigationService nav) : IWalletService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IAcademyManagementService _management = management;
    private readonly IDashboardNavigationService _nav = nav;

    public async Task<UserWalletOverviewDto> GetWalletOverviewAsync(
        int userId,
        UserRole role,
        CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();

        var transactions = await _management.GetFinancialTransactionsAsync(userId, ct);

        decimal totalEarned = await _db.FinancialTransactions
            .Where(f => f.RecipientUserId == userId)
            .SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;

        decimal totalSettled;
        List<TeacherPayoutItemDto> teacherPayouts = [];
        List<ReferrerPayoutItemDto> referrerPayouts = [];
        List<EligibleSessionIncomeDto> eligibleSessions = [];
        decimal pendingProjected = 0m;

        if (role == UserRole.Teacher)
        {
            teacherPayouts = await _management.GetTeacherPayoutsAsync(userId, ct);
            totalSettled = await _db.TeacherPayouts
                .Where(p => p.TeacherId == userId)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

            // Pending projected teacher share from booked future/pending sessions
            var pendingBooked = await _db.ClassSessions
                .AsNoTracking()
                .Where(s => s.TeacherId == userId
                            && s.BookingStatus == SessionBookingStatus.Booked
                            && s.AttendanceStatus == AttendanceStatus.Pending)
                .Select(s => s.SessionFee)
                .ToListAsync(ct);

            pendingProjected = Math.Round(
                pendingBooked.Sum(fee => fee * (setting.TeacherSharePercent / 100m)),
                2, MidpointRounding.AwayFromZero);

            // Eligible settled sessions breakdown
            var settledTxs = await _db.FinancialTransactions
                .AsNoTracking()
                .Include(f => f.ClassSession).ThenInclude(s => s.Student)
                .Include(f => f.ClassSession).ThenInclude(s => s.Instrument)
                .Where(f => f.RecipientUserId == userId &&
                            (f.TransactionType == FinancialTransactionType.TeacherShare || f.TransactionType == FinancialTransactionType.AdjustmentReversal))
                .OrderByDescending(f => f.ClassSession.SessionDate)
                .ThenByDescending(f => f.CreatedAt)
                .Take(100)
                .ToListAsync(ct);

            eligibleSessions = settledTxs
                .GroupBy(f => f.ClassSessionId)
                .Select(g =>
                {
                    var s = g.First().ClassSession;
                    var net = g.Sum(x => x.Amount);
                    return new EligibleSessionIncomeDto(
                        s.Id,
                        _jalali.FormatJalaliDate(s.SessionDate),
                        PersianTextHelper.ToPersianDigits($"{s.StartTime:HH:mm} - {s.EndTime:HH:mm}"),
                        s.Student?.FullName ?? "هنرجو",
                        s.Instrument?.Name ?? "—",
                        GetAttendanceLabel(s.AttendanceStatus),
                        s.SessionFee,
                        net);
                })
                .Where(x => x.TeacherShareAmount != 0)
                .ToList();
        }
        else
        {
            totalSettled = await _db.ReferrerPayouts
                .Where(p => p.ReferrerId == userId)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

            referrerPayouts = await GetReferrerPayoutsAsync(userId, ct);

            // Pending referral rewards = referred students with enrollment who have not triggered ReferrerShare yet
            var referredStudents = await _db.Users
                .AsNoTracking()
                .Where(u => u.ReferredByUserId == userId)
                .Select(u => u.Id)
                .ToListAsync(ct);

            if (referredStudents.Count > 0)
            {
                var rewardedStudentIds = await _db.FinancialTransactions
                    .AsNoTracking()
                    .Where(f => f.RecipientUserId == userId && f.TransactionType == FinancialTransactionType.ReferrerShare)
                    .GroupBy(f => f.ClassSession.StudentId)
                    .Where(g => g.Sum(x => x.Amount) > 0)
                    .Select(g => g.Key)
                    .ToListAsync(ct);

                var pendingCount = await _db.StudentEnrollments
                    .Where(e => referredStudents.Contains(e.StudentId) && !rewardedStudentIds.Contains(e.StudentId))
                    .Select(e => e.StudentId)
                    .Distinct()
                    .CountAsync(ct);

                var perReferralEstimate = user.CustomReferrerFixedAmount
                    ?? (setting.ReferrerShareType == ReferrerShareType.FixedAmount ? setting.ReferrerShareFixedAmount : 0m);
                pendingProjected = pendingCount * perReferralEstimate;
            }
        }

        var reservedAmount = await _db.WithdrawalRequests
            .Where(w => w.UserId == userId &&
                        (w.Status == WithdrawalRequestStatus.Pending || w.Status == WithdrawalRequestStatus.Approved))
            .SumAsync(w => (decimal?)w.RequestedAmount, ct) ?? 0m;

        var availableBalance = Math.Max(0m, totalEarned - totalSettled - reservedAmount);

        var withdrawals = await GetUserWithdrawalsAsync(userId, ct);
        var minAmount = role == UserRole.Teacher ? setting.MinTeacherWithdrawalAmount : setting.MinReferrerWithdrawalAmount;
        var canRequest = role == UserRole.Teacher ? setting.AllowTeacherWithdrawalRequests : setting.AllowReferrerWithdrawalRequests;

        return new UserWalletOverviewDto(
            userId,
            role,
            totalEarned,
            pendingProjected,
            totalSettled,
            reservedAmount,
            availableBalance,
            minAmount,
            canRequest,
            user.BankCardNumber,
            user.BankIban,
            user.BankAccountHolderName,
            transactions,
            teacherPayouts,
            referrerPayouts,
            withdrawals,
            eligibleSessions,
            setting.TeacherSharePercent);
    }

    public async Task<ServiceResult> SubmitWithdrawalRequestAsync(
        int userId,
        UserRole role,
        SubmitWithdrawalRequestDto req,
        CancellationToken ct = default)
    {
        if (role != UserRole.Teacher && role != UserRole.Referrer)
            return new ServiceResult(false, "فقط اساتید و همکاران معرف مجاز به ثبت درخواست برداشت هستند.");

        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        var allowed = role == UserRole.Teacher ? setting.AllowTeacherWithdrawalRequests : setting.AllowReferrerWithdrawalRequests;
        if (!allowed)
            return new ServiceResult(false, "ثبت درخواست برداشت در حال حاضر توسط مدیریت غیرفعال شده است.");

        var minAmount = role == UserRole.Teacher ? setting.MinTeacherWithdrawalAmount : setting.MinReferrerWithdrawalAmount;
        var amount = Math.Round(req.Amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
            return new ServiceResult(false, "مبلغ درخواست برداشت باید بزرگتر از صفر باشد.");

        if (amount < minAmount)
            return new ServiceResult(false,
                $"حداقل مبلغ قابل برداشت {PersianTextHelper.ToPersianDigits(minAmount.ToString("N0"))} تومان است.");

        var overview = await GetWalletOverviewAsync(userId, role, ct);
        if (amount > overview.AvailableBalance)
            return new ServiceResult(false,
                $"موجودی قابل برداشت شما ({PersianTextHelper.ToPersianDigits(overview.AvailableBalance.ToString("N0"))} تومان پس از کسر درخواست‌های در جریان) کافی نیست.");

        var card = PhoneNumberNormalizer.ToEnglishDigits(req.BankCardNumber ?? overview.BankCardNumber ?? string.Empty).Trim();
        var iban = PhoneNumberNormalizer.ToEnglishDigits(req.BankIban ?? overview.BankIban ?? string.Empty).Trim().ToUpperInvariant();
        var holder = (req.AccountHolderName ?? overview.BankAccountHolderName ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(card) && string.IsNullOrWhiteSpace(iban))
            return new ServiceResult(false, "وارد کردن شماره کارت یا شماره شبا برای واریز الزامی است.");

        var user = await _db.Users.FirstAsync(u => u.Id == userId, ct);
        if (!string.IsNullOrWhiteSpace(card)) user.BankCardNumber = card;
        if (!string.IsNullOrWhiteSpace(iban)) user.BankIban = iban;
        if (!string.IsNullOrWhiteSpace(holder)) user.BankAccountHolderName = holder;

        var now = DateTimeOffset.UtcNow;
        var entity = new WithdrawalRequest
        {
            UserId = userId,
            UserRole = role,
            RequestedAmount = amount,
            BankCardNumber = string.IsNullOrWhiteSpace(card) ? null : card,
            BankIban = string.IsNullOrWhiteSpace(iban) ? null : iban,
            AccountHolderName = string.IsNullOrWhiteSpace(holder) ? user.FullName : holder,
            Description = req.Description?.Trim(),
            Status = WithdrawalRequestStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.WithdrawalRequests.Add(entity);
        await _db.SaveChangesAsync(ct);

        var admins = await _db.Users.Where(u => u.Role == UserRole.Admin && u.IsActive).Select(u => u.Id).ToListAsync(ct);
        foreach (var adminId in admins)
        {
            await _nav.NotifyUserAsync(adminId, "درخواست برداشت وجه جدید",
                $"{user.FullName} درخواست برداشت به مبلغ {PersianTextHelper.ToPersianDigits(amount.ToString("N0"))} تومان ثبت کرده است.",
                "Finance", "/Admin/Finance", ct);
        }

        await _nav.LogAuditAsync(userId, role, "SubmitWithdrawalRequest", nameof(WithdrawalRequest),
            entity.Id.ToString(), $"Amount={amount}", null, ct);

        return new ServiceResult(true,
            $"درخواست برداشت به مبلغ {PersianTextHelper.ToPersianDigits(amount.ToString("N0"))} تومان با موفقیت ثبت شد.",
            entity.Id);
    }

    public async Task<ServiceResult> CancelWithdrawalRequestAsync(int userId, int requestId, CancellationToken ct = default)
    {
        var entity = await _db.WithdrawalRequests.FirstOrDefaultAsync(w => w.Id == requestId && w.UserId == userId, ct);
        if (entity is null)
            return new ServiceResult(false, "درخواست برداشت یافت نشد.");

        if (entity.Status != WithdrawalRequestStatus.Pending)
            return new ServiceResult(false, "فقط درخواست‌های در انتظار بررسی قابل لغو هستند.");

        entity.Status = WithdrawalRequestStatus.Cancelled;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new ServiceResult(true, "درخواست برداشت لغو و مبلغ به موجودی قابل برداشت بازگردانده شد.");
    }

    public async Task<List<WithdrawalRequestItemDto>> GetAllWithdrawalRequestsAsync(
        UserRole? roleFilter = null,
        WithdrawalRequestStatus? statusFilter = null,
        CancellationToken ct = default)
    {
        var query = _db.WithdrawalRequests
            .AsNoTracking()
            .Include(w => w.User)
            .Include(w => w.ProcessedByUser)
            .AsQueryable();

        if (roleFilter.HasValue)
            query = query.Where(w => w.UserRole == roleFilter.Value);
        if (statusFilter.HasValue)
            query = query.Where(w => w.Status == statusFilter.Value);

        var items = await query.OrderByDescending(w => w.CreatedAt).Take(250).ToListAsync(ct);
        return items.Select(MapWithdrawalDto).ToList();
    }

    public async Task<ServiceResult> ProcessWithdrawalRequestAsync(
        int adminUserId,
        ProcessWithdrawalRequestDto req,
        CancellationToken ct = default)
    {
        var entity = await _db.WithdrawalRequests
            .Include(w => w.User)
            .FirstOrDefaultAsync(w => w.Id == req.RequestId, ct);

        if (entity is null)
            return new ServiceResult(false, "درخواست برداشت یافت نشد.");

        var action = (req.Action ?? string.Empty).Trim().ToLowerInvariant();
        var now = DateTimeOffset.UtcNow;

        switch (action)
        {
            case "approve":
            {
                if (entity.Status != WithdrawalRequestStatus.Pending)
                    return new ServiceResult(false, "فقط درخواست‌های در انتظار قابل تأیید هستند.");
                entity.Status = WithdrawalRequestStatus.Approved;
                entity.AdminNotes = req.Notes?.Trim();
                entity.ProcessedByUserId = adminUserId;
                entity.ProcessedAt = now;
                entity.UpdatedAt = now;
                await _db.SaveChangesAsync(ct);
                return new ServiceResult(true, "درخواست برداشت تأیید شد و آماده واریز است.");
            }

            case "pay":
            {
                if (entity.Status is not (WithdrawalRequestStatus.Pending or WithdrawalRequestStatus.Approved))
                    return new ServiceResult(false, "این درخواست قبلاً پردازش یا لغو شده است.");

                if (entity.UserRole == UserRole.Teacher)
                {
                    var payout = new TeacherPayout
                    {
                        TeacherId = entity.UserId,
                        Amount = entity.RequestedAmount,
                        IsFullSettlement = false,
                        Description = string.IsNullOrWhiteSpace(req.Notes)
                            ? $"تسویه درخواست برداشت شماره {entity.Id}"
                            : req.Notes.Trim(),
                        PaidByUserId = adminUserId,
                        PaidAt = now
                    };
                    _db.TeacherPayouts.Add(payout);
                    await _db.SaveChangesAsync(ct);
                    entity.TeacherPayoutId = payout.Id;
                }
                else
                {
                    var payout = new ReferrerPayout
                    {
                        ReferrerId = entity.UserId,
                        Amount = entity.RequestedAmount,
                        IsFullSettlement = false,
                        Description = string.IsNullOrWhiteSpace(req.Notes)
                            ? $"تسویه درخواست برداشت معرف شماره {entity.Id}"
                            : req.Notes.Trim(),
                        PaidByUserId = adminUserId,
                        PaidAt = now
                    };
                    _db.ReferrerPayouts.Add(payout);
                    await _db.SaveChangesAsync(ct);
                    entity.ReferrerPayoutId = payout.Id;
                }

                entity.Status = WithdrawalRequestStatus.Paid;
                entity.AdminNotes = req.Notes?.Trim();
                entity.ProcessedByUserId = adminUserId;
                entity.ProcessedAt = now;
                entity.UpdatedAt = now;
                await _db.SaveChangesAsync(ct);

                var actionUrl = entity.UserRole == UserRole.Teacher ? "/Teacher/Dashboard/Wallet" : "/Referrer/Dashboard/Wallet";
                await _nav.NotifyUserAsync(entity.UserId, "واریز درخواست برداشت",
                    $"درخواست برداشت شما به مبلغ {PersianTextHelper.ToPersianDigits(entity.RequestedAmount.ToString("N0"))} تومان واریز و تسویه شد.",
                    "Finance", actionUrl, ct);

                return new ServiceResult(true, "واریز و تسویه درخواست برداشت با موفقیت ثبت شد.");
            }

            case "reject":
            {
                if (entity.Status is not (WithdrawalRequestStatus.Pending or WithdrawalRequestStatus.Approved))
                    return new ServiceResult(false, "در این وضعیت امکان رد درخواست نیست.");

                if (string.IsNullOrWhiteSpace(req.Notes))
                    return new ServiceResult(false, "لطفاً دلیل رد درخواست برداشت را وارد کنید.");

                entity.Status = WithdrawalRequestStatus.Rejected;
                entity.RejectionReason = req.Notes.Trim();
                entity.ProcessedByUserId = adminUserId;
                entity.ProcessedAt = now;
                entity.UpdatedAt = now;
                await _db.SaveChangesAsync(ct);

                var actionUrl = entity.UserRole == UserRole.Teacher ? "/Teacher/Dashboard/Wallet" : "/Referrer/Dashboard/Wallet";
                await _nav.NotifyUserAsync(entity.UserId, "رد درخواست برداشت",
                    $"درخواست برداشت شما به مبلغ {PersianTextHelper.ToPersianDigits(entity.RequestedAmount.ToString("N0"))} تومان رد شد: {entity.RejectionReason}",
                    "Finance", actionUrl, ct);

                return new ServiceResult(true, "درخواست برداشت رد شد.");
            }

            default:
                return new ServiceResult(false, "عملیات نامعتبر است.");
        }
    }

    public async Task<ServiceResult> RecordReferrerPayoutAsync(
        int adminUserId,
        int referrerId,
        decimal? amount,
        bool fullSettlement,
        string? description,
        CancellationToken ct = default)
    {
        var referrer = await _db.Users.FirstOrDefaultAsync(u => u.Id == referrerId && u.Role == UserRole.Referrer, ct);
        if (referrer is null)
            return new ServiceResult(false, "همکار معرف یافت نشد.");

        var earned = await _db.FinancialTransactions
            .Where(f => f.RecipientUserId == referrerId)
            .SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;
        var paid = await _db.ReferrerPayouts
            .Where(p => p.ReferrerId == referrerId)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var remaining = earned - paid;

        decimal payoutAmount;
        if (fullSettlement)
        {
            if (remaining <= 0)
                return new ServiceResult(false, "برای این معرف مانده قابل تسویه وجود ندارد.");
            payoutAmount = remaining;
        }
        else
        {
            if (!amount.HasValue || amount.Value <= 0)
                return new ServiceResult(false, "مبلغ واریزی باید بزرگتر از صفر باشد.");
            payoutAmount = Math.Round(amount.Value, 2);
        }

        var now = DateTimeOffset.UtcNow;
        var payout = new ReferrerPayout
        {
            ReferrerId = referrerId,
            Amount = payoutAmount,
            IsFullSettlement = fullSettlement,
            Description = string.IsNullOrWhiteSpace(description) ? "واریز پورسانت معرف" : description.Trim(),
            PaidByUserId = adminUserId,
            PaidAt = now
        };
        _db.ReferrerPayouts.Add(payout);
        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(referrerId, "واریز پورسانت معرفی",
            $"مبلغ {PersianTextHelper.ToPersianDigits(payoutAmount.ToString("N0"))} تومان بابت پورسانت معرفی برای شما واریز شد.",
            "Finance", "/Referrer/Dashboard/Wallet", ct);

        return new ServiceResult(true, $"واریزی به مبلغ {PersianTextHelper.ToPersianDigits(payoutAmount.ToString("N0"))} تومان برای معرف ثبت شد.", payout.Id);
    }

    private async Task<List<ReferrerPayoutItemDto>> GetReferrerPayoutsAsync(int referrerId, CancellationToken ct)
    {
        var items = await _db.ReferrerPayouts
            .AsNoTracking()
            .Include(p => p.Referrer)
            .Include(p => p.PaidByUser)
            .Where(p => p.ReferrerId == referrerId)
            .OrderByDescending(p => p.PaidAt)
            .Take(100)
            .ToListAsync(ct);

        return items.Select(p => new ReferrerPayoutItemDto(
            p.Id,
            p.ReferrerId,
            p.Referrer.FullName,
            p.Amount,
            p.IsFullSettlement,
            p.Description,
            p.PaidByUser.FullName,
            _jalali.FormatJalaliDateTime(p.PaidAt))).ToList();
    }

    private async Task<List<WithdrawalRequestItemDto>> GetUserWithdrawalsAsync(int userId, CancellationToken ct)
    {
        var items = await _db.WithdrawalRequests
            .AsNoTracking()
            .Include(w => w.User)
            .Include(w => w.ProcessedByUser)
            .Where(w => w.UserId == userId)
            .OrderByDescending(w => w.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        return items.Select(MapWithdrawalDto).ToList();
    }

    private WithdrawalRequestItemDto MapWithdrawalDto(WithdrawalRequest w) => new(
        w.Id,
        w.UserId,
        w.User.FullName,
        w.UserRole,
        DashboardNavigationService.GetRoleDisplayName(w.UserRole),
        w.RequestedAmount,
        w.BankCardNumber,
        w.BankIban,
        w.AccountHolderName,
        w.Description,
        w.Status,
        w.Status switch
        {
            WithdrawalRequestStatus.Pending => "در انتظار بررسی",
            WithdrawalRequestStatus.Approved => "تأییدشده (در صف واریز)",
            WithdrawalRequestStatus.Paid => "واریز و تسویه‌شده",
            WithdrawalRequestStatus.Rejected => "ردشده",
            WithdrawalRequestStatus.Cancelled => "لغوشده",
            _ => "نامشخص"
        },
        w.RejectionReason,
        w.AdminNotes,
        w.ProcessedByUser?.FullName,
        w.ProcessedAt.HasValue ? _jalali.FormatJalaliDateTime(w.ProcessedAt.Value) : null,
        _jalali.FormatJalaliDateTime(w.CreatedAt));

    private static string GetAttendanceLabel(AttendanceStatus s) => s switch
    {
        AttendanceStatus.Present => "حاضر",
        AttendanceStatus.AuthorizedAbsence => "غیبت موجه",
        AttendanceStatus.UnauthorizedAbsence => "غیبت غیرموجه",
        AttendanceStatus.ClassHoliday => "تعطیلی کلاس",
        AttendanceStatus.ClassCancelled => "لغو شده",
        _ => "در انتظار"
    };
}
