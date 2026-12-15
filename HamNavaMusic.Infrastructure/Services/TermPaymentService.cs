using System.Data;
using System.Text.Json;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class TermPaymentService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IPricingService pricing,
    IDiscountService discounts,
    IDashboardNavigationService nav,
    IZarinpalGatewayClient zarinpal) : ITermPaymentService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IPricingService _pricing = pricing;
    private readonly IDiscountService _discounts = discounts;
    private readonly IDashboardNavigationService _nav = nav;
    private readonly IZarinpalGatewayClient _zarinpal = zarinpal;

    private static readonly HashSet<string> AllowedReceiptExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
    };

    private const long MaxReceiptBytes = 10 * 1024 * 1024; // 10 MB

    private sealed record ResolvedStudentPriorInfo(
        bool HasPriorInfo,
        string? RedirectReason,
        int? TeacherId,
        string? TeacherName,
        int? InstrumentId,
        string? InstrumentName,
        List<DayOfWeek> ScheduledDaysOfWeek,
        StudentEnrollment? LatestEnrollment);

    private async Task<ResolvedStudentPriorInfo> ResolvePriorInfoAsync(int studentId, CancellationToken ct)
    {
        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId)
            .OrderByDescending(e => e.IsActive)
            .ThenByDescending(e => e.UpdatedAt)
            .ToListAsync(ct);

        var currentEnrollment = enrollments.FirstOrDefault(e => e.IsActive) ?? enrollments.FirstOrDefault();

        var schedules = await _db.StudentWeeklySchedules
            .AsNoTracking()
            .Include(ws => ws.Teacher)
            .Include(ws => ws.Instrument)
            .Where(ws => ws.StudentId == studentId)
            .OrderByDescending(ws => ws.IsActive)
            .ThenByDescending(ws => ws.UpdatedAt)
            .ToListAsync(ct);

        var activeSchedules = schedules.Where(ws => ws.IsActive).ToList();
        var effectiveSchedules = activeSchedules.Count > 0 ? activeSchedules : schedules;

        var teacherId = currentEnrollment?.TeacherId ?? effectiveSchedules.FirstOrDefault()?.TeacherId;
        var teacherName = currentEnrollment?.Teacher?.FullName ?? effectiveSchedules.FirstOrDefault()?.Teacher?.FullName;

        var studentInstrument = await _db.StudentInstruments
            .AsNoTracking()
            .Include(si => si.Instrument)
            .Where(si => si.StudentId == studentId)
            .OrderByDescending(si => si.CreatedAt)
            .FirstOrDefaultAsync(ct);

        var instrumentId = currentEnrollment?.InstrumentId
                           ?? effectiveSchedules.FirstOrDefault()?.InstrumentId
                           ?? studentInstrument?.InstrumentId;
        var instrumentName = currentEnrollment?.Instrument?.Name
                             ?? effectiveSchedules.FirstOrDefault()?.Instrument?.Name
                             ?? studentInstrument?.Instrument?.Name;

        var scheduledDays = effectiveSchedules
            .Select(ws => ws.DayOfWeek)
            .Distinct()
            .ToList();

        if (!teacherId.HasValue || !instrumentId.HasValue || scheduledDays.Count == 0)
        {
            return new ResolvedStudentPriorInfo(
                false,
                "پیش از ثبت‌نام ترم، لطفاً ابتدا ساز، استاد و زمان هفتگی کلاس خود را انتخاب کنید.",
                teacherId,
                teacherName,
                instrumentId,
                instrumentName,
                scheduledDays,
                currentEnrollment);
        }

        return new ResolvedStudentPriorInfo(
            true,
            null,
            teacherId,
            teacherName,
            instrumentId,
            instrumentName,
            scheduledDays,
            currentEnrollment);
    }

    public async Task<StudentEnrollInitContextDto> GetStudentEnrollContextAsync(
        int studentId,
        int? preferredPlanId = null,
        int? preferredPaymentType = null,
        CancellationToken ct = default)
    {
        var prior = await ResolvePriorInfoAsync(studentId, ct);
        var student = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == studentId, ct);
        var activePlans = await _pricing.GetActivePlansForTeacherAsync(prior.TeacherId, ct);

        var currentPlanId = preferredPlanId ?? prior.LatestEnrollment?.EnrollmentPlanId;
        EnrollmentPaymentType? currentPaymentType = preferredPaymentType is 1 or 2
            ? (EnrollmentPaymentType)preferredPaymentType.Value
            : prior.LatestEnrollment?.PaymentType;

        // Build 4 cards: 2 for 3-month (Upfront: 20m & 40m) and 2 for 1-month (Standard: 20m & 40m)
        var cards = new List<TermPlanCardDto>();
        foreach (var p in activePlans)
        {
            cards.Add(new TermPlanCardDto(
                p.PlanId,
                p.PlanName,
                p.DurationMinutes,
                EnrollmentPaymentType.Upfront,
                p.UpfrontPaymentPeriodMonths,
                p.DiscountedPricePerSession,
                p.IsPopular,
                p.PopularBadgeText,
                currentPlanId == p.PlanId && currentPaymentType == EnrollmentPaymentType.Upfront));
        }
        foreach (var p in activePlans)
        {
            cards.Add(new TermPlanCardDto(
                p.PlanId,
                p.PlanName,
                p.DurationMinutes,
                EnrollmentPaymentType.Standard,
                1,
                p.StandardPricePerSession,
                false,
                null,
                currentPlanId == p.PlanId && currentPaymentType == EnrollmentPaymentType.Standard));
        }

        // If student had an enrollment planId without matching paymentType or none selected, select first matching planId or first card
        if (!cards.Any(c => c.IsCurrentPlan) && cards.Count > 0)
        {
            var idx = currentPlanId.HasValue
                ? cards.FindIndex(c => c.PlanId == currentPlanId.Value)
                : 0;
            if (idx < 0) idx = 0;
            cards[idx] = cards[idx] with { IsCurrentPlan = true };
        }

        return new StudentEnrollInitContextDto(
            prior.HasPriorInfo,
            prior.RedirectReason,
            prior.TeacherId,
            prior.TeacherName,
            prior.InstrumentId,
            prior.InstrumentName,
            prior.ScheduledDaysOfWeek,
            currentPlanId,
            currentPaymentType,
            prior.LatestEnrollment?.IsActive == true ? prior.LatestEnrollment.RemainingSessions : 0,
            cards,
            _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false),
            student?.WalletBalance ?? 0m);
    }

    private async Task<EnrollmentQuoteDto> CalculateFixedTermQuoteAsync(
        ResolvedStudentPriorInfo prior,
        int planId,
        EnrollmentPaymentType paymentType,
        CancellationToken ct)
    {
        var resolved = await _pricing.ResolvePlanForTeacherAsync(planId, prior.TeacherId, ct);
        var periodMonths = paymentType == EnrollmentPaymentType.Upfront
            ? (resolved?.UpfrontPaymentPeriodMonths ?? 3)
            : 1;
        var daysPerWeek = Math.Max(1, prior.ScheduledDaysOfWeek.Count);
        var fixedSessionCount = 4 * periodMonths * daysPerWeek;

        return await _pricing.CalculateEnrollmentQuoteAsync(
            new EnrollmentQuoteRequestDto(
                planId,
                prior.TeacherId,
                paymentType,
                paymentType == EnrollmentPaymentType.Upfront ? null : 1,
                _jalali.TodayIran(),
                null,
                fixedSessionCount),
            allowManualSessionCount: true,
            ct);
    }

    public async Task<EnrollmentQuoteDto> CalculateStudentTermQuoteAsync(
        int studentId,
        int planId,
        EnrollmentPaymentType paymentType,
        CancellationToken ct = default)
    {
        var prior = await ResolvePriorInfoAsync(studentId, ct);
        if (!prior.HasPriorInfo)
        {
            return new EnrollmentQuoteDto(
                false, prior.RedirectReason, planId, string.Empty, prior.TeacherId, false, 0,
                paymentType, 0, default, default, string.Empty, string.Empty,
                0, 0m, 0m, 0m, 0m, 0m, 0m, []);
        }

        return await CalculateFixedTermQuoteAsync(prior, planId, paymentType, ct);
    }

    public async Task<ServiceResult> CreateTermOrderAsync(
        int studentId,
        CreateTermOrderRequestDto req,
        CancellationToken ct = default)
    {
        var student = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == studentId && u.Role == UserRole.Student && u.IsActive, ct);
        if (student is null)
            return new ServiceResult(false, "حساب کاربری هنرجو یافت نشد یا غیرفعال است.");

        var prior = await ResolvePriorInfoAsync(studentId, ct);
        if (!prior.HasPriorInfo || !prior.TeacherId.HasValue || !prior.InstrumentId.HasValue)
            return new ServiceResult(false, prior.RedirectReason ?? "اطلاعات استاد یا زمان هفتگی کلاس شما تکمیل نیست.");

        var quote = await CalculateFixedTermQuoteAsync(prior, req.PlanId, req.PaymentType, ct);

        if (!quote.Success)
            return new ServiceResult(false, quote.ErrorMessage ?? "خطا در محاسبه مبلغ ترم.");

        int? appliedDiscountCodeId = null;
        string? appliedDiscountCodeText = null;
        decimal promoDiscountAmount = 0m;
        var finalTotalAmount = quote.FinalTotalAmount;

        if (!string.IsNullOrWhiteSpace(req.DiscountCode))
        {
            var preview = await _discounts.PreviewDiscountAsync(
                req.DiscountCode, studentId, quote.PlanId, prior.InstrumentId.Value, quote.FinalTotalAmount, ct);
            if (!preview.Success)
                return new ServiceResult(false, preview.ErrorMessage ?? "کد تخفیف واردشده معتبر نیست.");
            appliedDiscountCodeId = preview.DiscountCodeId;
            appliedDiscountCodeText = preview.NormalizedCode;
            promoDiscountAmount = preview.DiscountAmount;
            finalTotalAmount = preview.FinalAmount;
        }

        var now = DateTimeOffset.UtcNow;
        var jNow = _jalali.ToJalali(now);
        var orderNumber = $"TRM-{jNow.Year}{jNow.Month:D2}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        var order = new TermPaymentOrder
        {
            OrderNumber = orderNumber,
            StudentId = studentId,
            TeacherId = prior.TeacherId.Value,
            InstrumentId = prior.InstrumentId.Value,
            EnrollmentPlanId = quote.PlanId,
            PlanNameSnapshot = quote.PlanName,
            DurationMinutes = quote.DurationMinutes,
            PaymentType = quote.PaymentType,
            PeriodMonths = quote.PeriodMonths,
            PeriodStartDate = quote.PeriodStartDate,
            PeriodEndDate = quote.PeriodEndDate,
            ScheduledDaysJson = JsonSerializer.Serialize(prior.ScheduledDaysOfWeek),
            CalculatedSessions = quote.SessionCount,
            ApprovedSessions = null,
            PricePerSession = quote.AppliedPricePerSession,
            StandardTotalAmount = quote.StandardTotalAmount,
            PlanDiscountAmount = quote.DiscountAmount,
            AppliedDiscountCodeId = appliedDiscountCodeId,
            AppliedDiscountCode = appliedDiscountCodeText,
            PromoDiscountAmount = promoDiscountAmount,
            TotalAmount = finalTotalAmount,
            WalletUsedAmount = 0m,
            PayableAmount = finalTotalAmount,
            Status = TermPaymentOrderStatus.AwaitingPaymentMethod,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.TermPaymentOrders.Add(order);
        await _db.SaveChangesAsync(ct);

        return new ServiceResult(true, "پیش‌فاکتور ثبت‌نام ترم آماده پرداخت است.", order.Id);
    }

    public async Task<TermOrderCheckoutDto?> GetTermOrderForCheckoutAsync(
        int orderId,
        int studentId,
        CancellationToken ct = default)
    {
        var order = await _db.TermPaymentOrders
            .AsNoTracking()
            .Include(o => o.Student)
            .Include(o => o.Teacher)
            .Include(o => o.Instrument)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.StudentId == studentId, ct);

        if (order is null)
            return null;

        return new TermOrderCheckoutDto(
            order.Id,
            order.OrderNumber,
            order.PlanNameSnapshot,
            order.DurationMinutes,
            order.PaymentType,
            order.PeriodMonths,
            _jalali.FormatJalaliDate(order.PeriodStartDate),
            _jalali.FormatJalaliDate(order.PeriodEndDate),
            order.ApprovedSessions ?? order.CalculatedSessions,
            order.TotalAmount,
            order.PromoDiscountAmount,
            order.AppliedDiscountCode,
            order.Student.WalletBalance,
            order.WalletUsedAmount,
            order.PayableAmount,
            _zarinpal.IsEnabled,
            order.PaymentMethod,
            order.Status,
            order.ReceiptImagePath,
            order.ReviewerNotes,
            order.Teacher.FullName,
            order.Instrument.Name,
            order.ZarinpalRefId);
    }

    public async Task<ServiceResult> CompleteOrderWithWalletOnlyAsync(
        int orderId,
        int studentId,
        CancellationToken ct = default)
    {
        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var order = await _db.TermPaymentOrders
            .Include(o => o.Student)
            .Include(o => o.Teacher)
            .Include(o => o.Instrument)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.StudentId == studentId, ct);

        if (order is null)
            return new ServiceResult(false, "سفارش مورد نظر یافت نشد.");

        if (order.Status == TermPaymentOrderStatus.Approved)
            return new ServiceResult(true, "این ثبت‌نام قبلاً تکمیل و فعال شده است.", order.CreatedEnrollmentId);

        if (order.Status is TermPaymentOrderStatus.PendingCardReview or TermPaymentOrderStatus.Cancelled)
            return new ServiceResult(false, "امکان پرداخت این سفارش در وضعیت فعلی وجود ندارد.");

        if (order.Student.WalletBalance < order.TotalAmount)
            return new ServiceResult(false, "موجودی کیف پول برای پرداخت کامل این ترم کافی نیست.");

        var now = DateTimeOffset.UtcNow;
        order.PaymentMethod = TermOrderPaymentMethod.WalletOnly;
        order.WalletUsedAmount = order.TotalAmount;
        order.PayableAmount = 0m;
        order.ApprovedSessions = order.CalculatedSessions;
        order.Status = TermPaymentOrderStatus.Approved;
        order.ReviewedAt = now;
        order.UpdatedAt = now;

        await ActivateEnrollmentFromOrderAsync(order, order.CalculatedSessions, "کیف پول هنرجو", order.OrderNumber, studentId, now, ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        return new ServiceResult(true, "ثبت‌نام ترم با استفاده از موجودی کیف پول با موفقیت انجام و فعال شد.", order.CreatedEnrollmentId);
    }

    public async Task<ZarinpalRequestResult> InitiateZarinpalPaymentAsync(
        int orderId,
        int studentId,
        bool useWallet,
        string callbackUrl,
        CancellationToken ct = default)
    {
        if (!_zarinpal.IsEnabled)
            return new ZarinpalRequestResult(false, ErrorMessage: "درگاه زرین‌پال در حال حاضر فعال نیست.");

        var order = await _db.TermPaymentOrders
            .Include(o => o.Student)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.StudentId == studentId, ct);

        if (order is null)
            return new ZarinpalRequestResult(false, ErrorMessage: "سفارش مورد نظر یافت نشد.");

        if (order.Status == TermPaymentOrderStatus.Approved)
            return new ZarinpalRequestResult(false, ErrorMessage: "این سفارش قبلاً پرداخت شده است.");

        if (order.Status == TermPaymentOrderStatus.PendingCardReview)
            return new ZarinpalRequestResult(false, ErrorMessage: "برای این سفارش فیش کارت‌به‌کارت در انتظار بررسی ثبت شده است.");

        var walletToUse = useWallet && order.Student.WalletBalance > 0
            ? Math.Min(order.Student.WalletBalance, order.TotalAmount)
            : 0m;
        var payable = Math.Max(0m, order.TotalAmount - walletToUse);

        if (payable <= 0m)
        {
            var walletRes = await CompleteOrderWithWalletOnlyAsync(orderId, studentId, ct);
            return walletRes.Success
                ? new ZarinpalRequestResult(true, null, $"/Student/Dashboard/Checkout?orderId={orderId}&walletPaid=1")
                : new ZarinpalRequestResult(false, ErrorMessage: walletRes.Message);
        }

        var description = $"ثبت‌نام ترم {order.PlanNameSnapshot} - سفارش {order.OrderNumber}";
        var reqResult = await _zarinpal.RequestPaymentAsync(
            payable,
            description,
            callbackUrl,
            order.Student.PhoneNumber,
            order.Student.Email,
            ct);

        if (!reqResult.Success)
            return reqResult;

        order.PaymentMethod = TermOrderPaymentMethod.Zarinpal;
        order.WalletUsedAmount = walletToUse;
        order.PayableAmount = payable;
        order.ZarinpalAuthority = reqResult.Authority;
        order.Status = TermPaymentOrderStatus.PendingGateway;
        order.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        return reqResult;
    }

    public async Task<ServiceResult> VerifyZarinpalCallbackAsync(
        int orderId,
        int studentId,
        string authority,
        string status,
        CancellationToken ct = default)
    {
        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var order = await _db.TermPaymentOrders
            .Include(o => o.Student)
            .Include(o => o.Teacher)
            .Include(o => o.Instrument)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.StudentId == studentId, ct);

        if (order is null)
            return new ServiceResult(false, "سفارش مورد نظر یافت نشد.");

        if (order.Status == TermPaymentOrderStatus.Approved)
            return new ServiceResult(true, "این پرداخت قبلاً تأیید و ثبت‌نام شما فعال شده است.", order.CreatedEnrollmentId);

        if (!string.Equals(order.ZarinpalAuthority, authority, StringComparison.Ordinal))
            return new ServiceResult(false, "شناسه تراکنش (Authority) با سفارش مطابقت ندارد.");

        if (!string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
        {
            order.Status = TermPaymentOrderStatus.AwaitingPaymentMethod;
            order.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return new ServiceResult(false, "پرداخت در درگاه زرین‌پال لغو شد یا ناموفق بود.");
        }

        var verify = await _zarinpal.VerifyPaymentAsync(order.PayableAmount, authority, ct);
        if (!verify.Success)
        {
            order.Status = TermPaymentOrderStatus.AwaitingPaymentMethod;
            order.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return new ServiceResult(false, verify.ErrorMessage ?? "تأیید پرداخت از سوی زرین‌پال ناموفق بود.");
        }

        if (order.WalletUsedAmount > 0 && order.Student.WalletBalance < order.WalletUsedAmount)
        {
            order.Status = TermPaymentOrderStatus.AwaitingPaymentMethod;
            order.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return new ServiceResult(false, "موجودی کیف پول شما تغییر کرده است و کافی نیست.");
        }

        var now = DateTimeOffset.UtcNow;
        order.ZarinpalRefId = verify.RefId;
        order.ApprovedSessions = order.CalculatedSessions;
        order.Status = TermPaymentOrderStatus.Approved;
        order.ReviewedAt = now;
        order.UpdatedAt = now;

        await ActivateEnrollmentFromOrderAsync(
            order,
            order.CalculatedSessions,
            "درگاه زرین‌پال",
            verify.RefId ?? authority,
            studentId,
            now,
            ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        return new ServiceResult(true,
            $"پرداخت با موفقیت انجام شد (کد پیگیری: {verify.RefId}). ثبت‌نام ترم شما فعال گردید.",
            order.CreatedEnrollmentId);
    }

    public async Task<ServiceResult> SubmitCardToCardReceiptAsync(
        int orderId,
        int studentId,
        bool useWallet,
        Stream fileStream,
        string originalFileName,
        long fileLength,
        string webRootPath,
        CancellationToken ct = default)
    {
        var order = await _db.TermPaymentOrders
            .Include(o => o.Student)
            .Include(o => o.Teacher)
            .Include(o => o.Instrument)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.StudentId == studentId, ct);

        if (order is null)
            return new ServiceResult(false, "سفارش مورد نظر یافت نشد.");

        if (order.Status == TermPaymentOrderStatus.Approved)
            return new ServiceResult(false, "این سفارش قبلاً تأیید شده است.");

        var walletToUse = useWallet && order.Student.WalletBalance > 0
            ? Math.Min(order.Student.WalletBalance, order.TotalAmount)
            : 0m;
        var payable = Math.Max(0m, order.TotalAmount - walletToUse);

        if (payable <= 0m)
            return await CompleteOrderWithWalletOnlyAsync(orderId, studentId, ct);

        if (fileLength <= 0)
            return new ServiceResult(false, "لطفاً تصویر فیش واریزی را انتخاب کنید.");

        if (fileLength > MaxReceiptBytes)
            return new ServiceResult(false, "حجم تصویر فیش نباید بیشتر از ۱۰ مگابایت باشد.");

        var ext = Path.GetExtension(originalFileName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedReceiptExtensions.Contains(ext))
            return new ServiceResult(false, "فرمت تصویر مجاز نیست. فرمت‌های مجاز: JPG، PNG، WebP، GIF، BMP");

        var receiptsDir = Path.Combine(webRootPath, "uploads", "receipts");
        Directory.CreateDirectory(receiptsDir);

        var fileName = $"receipt-{order.Id}-{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var physicalPath = Path.Combine(receiptsDir, fileName);
        var relativePath = $"/uploads/receipts/{fileName}";

        await using (var fs = new FileStream(physicalPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await fileStream.CopyToAsync(fs, ct);
        }

        var now = DateTimeOffset.UtcNow;
        order.PaymentMethod = TermOrderPaymentMethod.CardToCard;
        order.WalletUsedAmount = walletToUse;
        order.PayableAmount = payable;
        order.ReceiptImagePath = relativePath;
        order.ReceiptUploadedAt = now;
        order.Status = TermPaymentOrderStatus.PendingCardReview;
        order.ReviewerNotes = null;
        order.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        var msg = $"{order.Student.FullName} فیش کارت‌به‌کارت به مبلغ {PersianTextHelper.ToPersianDigits(payable.ToString("N0"))} تومان برای پلن «{order.PlanNameSnapshot}» بارگذاری کرد.";
        await _nav.NotifyUserAsync(order.TeacherId, "فیش کارت‌به‌کارت جدید در انتظار بررسی", msg, "Finance", "/Teacher/Dashboard/Students", ct);

        var admins = await _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Admin && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync(ct);
        foreach (var adminId in admins)
        {
            await _nav.NotifyUserAsync(adminId, "فیش کارت‌به‌کارت جدید در انتظار بررسی", msg, "Finance", "/Admin/Finance", ct);
        }

        await _nav.LogAuditAsync(studentId, UserRole.Student, "UploadCardToCardReceipt", nameof(TermPaymentOrder),
            order.Id.ToString(), $"Payable={payable}, Wallet={walletToUse}, File={relativePath}", null, ct);

        return new ServiceResult(true, "تصویر فیش واریزی با موفقیت بارگذاری شد و برای بررسی به استاد و مدیر ارسال گردید.", order.Id);
    }

    public async Task<List<TermOrderReviewItemDto>> GetCardReceiptsForReviewerAsync(
        int actorUserId,
        UserRole actorRole,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return [];

        var query = _db.TermPaymentOrders
            .AsNoTracking()
            .Include(o => o.Student)
            .Include(o => o.Teacher)
            .Include(o => o.Instrument)
            .Include(o => o.ReviewerUser)
            .Where(o => o.PaymentMethod == TermOrderPaymentMethod.CardToCard
                        || o.Status == TermPaymentOrderStatus.PendingCardReview);

        if (actorRole == UserRole.Teacher)
            query = query.Where(o => o.TeacherId == actorUserId);

        var items = await query
            .OrderBy(o => o.Status == TermPaymentOrderStatus.PendingCardReview ? 0 : 1)
            .ThenByDescending(o => o.ReceiptUploadedAt ?? o.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        return items.Select(MapOrderReviewDto).ToList();
    }

    public async Task<List<TermOrderReviewItemDto>> GetStudentTermOrdersAsync(
        int studentId,
        CancellationToken ct = default)
    {
        var items = await _db.TermPaymentOrders
            .AsNoTracking()
            .Include(o => o.Student)
            .Include(o => o.Teacher)
            .Include(o => o.Instrument)
            .Include(o => o.ReviewerUser)
            .Where(o => o.StudentId == studentId)
            .OrderByDescending(o => o.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        return items.Select(MapOrderReviewDto).ToList();
    }

    public async Task<ServiceResult> ReviewCardReceiptAsync(
        int actorUserId,
        UserRole actorRole,
        ReviewCardReceiptRequestDto req,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به بررسی فیش واریزی نیستید.");

        await using var tx = _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var order = await _db.TermPaymentOrders
            .Include(o => o.Student)
            .Include(o => o.Teacher)
            .Include(o => o.Instrument)
            .FirstOrDefaultAsync(o => o.Id == req.OrderId, ct);

        if (order is null)
            return new ServiceResult(false, "سفارش فیش یافت نشد.");

        if (actorRole == UserRole.Teacher && order.TeacherId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به بررسی فیش هنرجویان خودتان هستید.");

        if (order.Status != TermPaymentOrderStatus.PendingCardReview)
            return new ServiceResult(false, "این فیش قبلاً بررسی شده است.");

        var now = DateTimeOffset.UtcNow;

        if (!req.Approve)
        {
            if (string.IsNullOrWhiteSpace(req.Notes))
                return new ServiceResult(false, "لطفاً علت رد فیش واریزی را وارد کنید.");

            order.Status = TermPaymentOrderStatus.Rejected;
            order.ReviewerUserId = actorUserId;
            order.ReviewedAt = now;
            order.ReviewerNotes = req.Notes.Trim();
            order.UpdatedAt = now;

            await _db.SaveChangesAsync(ct);
            await _nav.NotifyUserAsync(
                order.StudentId,
                "رد فیش کارت‌به‌کارت",
                $"فیش واریزی سفارش {order.OrderNumber} رد شد: {order.ReviewerNotes}. می‌توانید مجدداً فیش معتبر بارگذاری کنید.",
                "Finance",
                $"/Student/Dashboard/Checkout?orderId={order.Id}",
                ct);

            await _nav.LogAuditAsync(actorUserId, actorRole, "RejectCardReceipt", nameof(TermPaymentOrder),
                order.Id.ToString(), $"Reason={order.ReviewerNotes}", null, ct);

            if (tx is not null) await tx.CommitAsync(ct);
            return new ServiceResult(true, "فیش واریزی رد شد و به هنرجو اطلاع‌رسانی گردید.");
        }

        var approvedSessions = req.EditedSessionCount ?? order.CalculatedSessions;
        if (approvedSessions is < 1 or > 500)
            return new ServiceResult(false, "تعداد جلسات باید بین ۱ تا ۵۰۰ باشد.");

        if (order.WalletUsedAmount > 0 && order.Student.WalletBalance < order.WalletUsedAmount)
            return new ServiceResult(false, "موجودی کیف پول هنرجو برای کسر سهم کیف پول کافی نیست.");

        order.ApprovedSessions = approvedSessions;
        order.Status = TermPaymentOrderStatus.Approved;
        order.ReviewerUserId = actorUserId;
        order.ReviewedAt = now;
        order.ReviewerNotes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim();
        order.UpdatedAt = now;

        await ActivateEnrollmentFromOrderAsync(
            order,
            approvedSessions,
            "کارت به کارت",
            order.OrderNumber,
            actorUserId,
            now,
            ct);

        await _nav.LogAuditAsync(actorUserId, actorRole, "ApproveCardReceipt", nameof(TermPaymentOrder),
            order.Id.ToString(), $"ApprovedSessions={approvedSessions}, Payable={order.PayableAmount}", null, ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        return new ServiceResult(true,
            $"فیش واریزی با {PersianTextHelper.ToPersianDigits(approvedSessions)} جلسه تأیید شد و دوره هنرجو فعال گردید.",
            order.CreatedEnrollmentId);
    }

    public async Task<List<StudentWalletTransactionDto>> GetStudentWalletTransactionsAsync(
        int studentId,
        CancellationToken ct = default)
    {
        var items = await _db.StudentWalletTransactions
            .AsNoTracking()
            .Include(t => t.CreatedByUser)
            .Where(t => t.StudentId == studentId)
            .OrderByDescending(t => t.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        return items.Select(t => new StudentWalletTransactionDto(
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
    }

    public async Task<ServiceResult> AdjustStudentSessionsAsync(
        int actorUserId,
        UserRole actorRole,
        AdjustStudentSessionsRequestDto req,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به تغییر تعداد جلسات هنرجو نیستید.");

        if (req.SessionDelta == 0)
            return new ServiceResult(false, "تعداد جلسه باید مخالف صفر باشد.");

        var query = _db.StudentEnrollments
            .Include(e => e.Student)
            .Where(e => e.StudentId == req.StudentId);

        if (req.EnrollmentId.HasValue && req.EnrollmentId.Value > 0)
            query = query.Where(e => e.Id == req.EnrollmentId.Value);

        if (actorRole == UserRole.Teacher)
            query = query.Where(e => e.TeacherId == actorUserId);

        var enrollment = await query
            .OrderByDescending(e => e.IsActive)
            .ThenByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        if (enrollment is null)
            return new ServiceResult(false, actorRole == UserRole.Teacher
                ? "ثبت‌نامی برای این هنرجو نزد شما یافت نشد."
                : "ثبت‌نام فعالی برای این هنرجو یافت نشد.");

        var newRemaining = enrollment.RemainingSessions + req.SessionDelta;
        if (newRemaining < 0)
            return new ServiceResult(false, "تعداد جلسات باقی‌مانده نمی‌تواند منفی شود.");

        var now = DateTimeOffset.UtcNow;
        enrollment.RemainingSessions = newRemaining;
        enrollment.TotalSessions = Math.Max(0, enrollment.TotalSessions + req.SessionDelta);
        enrollment.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        var reasonPart = string.IsNullOrWhiteSpace(req.Reason) ? "" : $" ({req.Reason.Trim()})";
        var deltaText = req.SessionDelta > 0
            ? $"{PersianTextHelper.ToPersianDigits(req.SessionDelta)} جلسه اضافه شد"
            : $"{PersianTextHelper.ToPersianDigits(Math.Abs(req.SessionDelta))} جلسه کسر شد";

        await _nav.NotifyUserAsync(
            enrollment.StudentId,
            "به‌روزرسانی تعداد جلسات",
            $"تعداد جلسات دوره شما {deltaText}{reasonPart}. جلسات باقی‌مانده: {PersianTextHelper.ToPersianDigits(newRemaining)}.",
            "Enrollment",
            "/Student/Dashboard",
            ct);

        await _nav.LogAuditAsync(actorUserId, actorRole, "AdjustStudentSessions", nameof(StudentEnrollment),
            enrollment.Id.ToString(), $"Delta={req.SessionDelta}, NewRemaining={newRemaining}, Reason={req.Reason}", null, ct);

        return new ServiceResult(true, $"تعداد جلسات «{enrollment.Student.FullName}» به‌روزرسانی شد (باقی‌مانده: {PersianTextHelper.ToPersianDigits(newRemaining)} جلسه).");
    }

    public async Task<ServiceResult> AddStudentWalletCreditAsync(
        int actorUserId,
        UserRole actorRole,
        AddStudentWalletCreditRequestDto req,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به شارژ کیف پول هنرجو نیستید.");

        var amount = Math.Round(req.Amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
            return new ServiceResult(false, "مبلغ شارژ کیف پول باید بزرگتر از صفر باشد.");

        var student = await _db.Users.FirstOrDefaultAsync(u => u.Id == req.StudentId && u.Role == UserRole.Student, ct);
        if (student is null)
            return new ServiceResult(false, "هنرجو یافت نشد.");

        if (actorRole == UserRole.Teacher)
        {
            var isMyStudent = await _db.StudentEnrollments
                .AnyAsync(e => e.StudentId == req.StudentId && e.TeacherId == actorUserId, ct);
            if (!isMyStudent)
                return new ServiceResult(false, "شما فقط مجاز به شارژ کیف پول هنرجویان خودتان هستید.");
        }

        var now = DateTimeOffset.UtcNow;
        student.WalletBalance = Math.Round(student.WalletBalance + amount, 2, MidpointRounding.AwayFromZero);
        student.UpdatedAt = now;

        _db.StudentWalletTransactions.Add(new StudentWalletTransaction
        {
            StudentId = student.Id,
            TransactionType = StudentWalletTransactionType.ManualCredit,
            Amount = amount,
            BalanceAfter = student.WalletBalance,
            Description = string.IsNullOrWhiteSpace(req.Description)
                ? "شارژ دستی کیف پول"
                : req.Description.Trim(),
            CreatedByUserId = actorUserId,
            CreatedAt = now
        });

        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(
            student.Id,
            "شارژ کیف پول",
            $"مبلغ {PersianTextHelper.ToPersianDigits(amount.ToString("N0"))} تومان به کیف پول شما اضافه شد. موجودی فعلی: {PersianTextHelper.ToPersianDigits(student.WalletBalance.ToString("N0"))} تومان.",
            "Finance",
            "/Student/Dashboard/Payments",
            ct);

        await _nav.LogAuditAsync(actorUserId, actorRole, "AddStudentWalletCredit", nameof(User),
            student.Id.ToString(), $"Amount={amount}, BalanceAfter={student.WalletBalance}", null, ct);

        return new ServiceResult(true,
            $"مبلغ {PersianTextHelper.ToPersianDigits(amount.ToString("N0"))} تومان به کیف پول «{student.FullName}» اضافه شد.");
    }

    public async Task<ServiceResult> AddManualStudentPaymentAsync(
        int actorUserId,
        UserRole actorRole,
        AddManualStudentPaymentRequestDto req,
        CancellationToken ct = default)
    {
        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "شما مجاز به ثبت واریزی برای هنرجو نیستید.");

        var amount = Math.Round(req.Amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
            return new ServiceResult(false, "مبلغ واریزی باید بزرگتر از صفر باشد.");

        var student = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == req.StudentId && u.Role == UserRole.Student, ct);
        if (student is null)
            return new ServiceResult(false, "هنرجو یافت نشد.");

        if (actorRole == UserRole.Teacher)
        {
            var isMyStudent = await _db.StudentEnrollments
                .AnyAsync(e => e.StudentId == req.StudentId && e.TeacherId == actorUserId, ct);
            if (!isMyStudent)
                return new ServiceResult(false, "شما فقط مجاز به ثبت واریزی برای هنرجویان خودتان هستید.");
        }

        StudentEnrollment? enrollment = null;
        if (req.EnrollmentId.HasValue && req.EnrollmentId.Value > 0)
        {
            enrollment = await _db.StudentEnrollments
                .FirstOrDefaultAsync(e => e.Id == req.EnrollmentId.Value && e.StudentId == req.StudentId, ct);
        }
        else
        {
            var eq = _db.StudentEnrollments.Where(e => e.StudentId == req.StudentId);
            if (actorRole == UserRole.Teacher)
                eq = eq.Where(e => e.TeacherId == actorUserId);
            enrollment = await eq.OrderByDescending(e => e.IsActive).ThenByDescending(e => e.UpdatedAt).FirstOrDefaultAsync(ct);
        }

        var now = DateTimeOffset.UtcNow;
        var jNow = _jalali.ToJalali(now);
        var existingCount = await _db.EnrollmentPayments.CountAsync(ct);
        var invoiceNumber = $"HN-{jNow.Year}{jNow.Month:D2}-{(existingCount + 1):D4}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";

        var payment = new EnrollmentPayment
        {
            InvoiceNumber = invoiceNumber,
            EnrollmentId = enrollment?.Id,
            StudentId = req.StudentId,
            Amount = amount,
            PaymentTypeSnapshot = enrollment?.PaymentType ?? EnrollmentPaymentType.Standard,
            PlanNameSnapshot = !string.IsNullOrWhiteSpace(enrollment?.PlanNameSnapshot)
                ? enrollment.PlanNameSnapshot!
                : "واریزی دستی",
            DurationMinutesSnapshot = enrollment?.DurationMinutes > 0 ? enrollment.DurationMinutes : 20,
            PeriodMonthsSnapshot = enrollment?.PeriodMonths > 0 ? enrollment.PeriodMonths : 1,
            SessionCountSnapshot = enrollment?.TotalSessions ?? 0,
            PricePerSessionSnapshot = enrollment?.SessionFee ?? 0m,
            TotalEnrollmentAmountSnapshot = enrollment?.TotalAmount ?? amount,
            DiscountAmountSnapshot = enrollment?.DiscountAmount ?? 0m,
            PromoDiscountAmountSnapshot = enrollment?.PromoDiscountAmount ?? 0m,
            PaymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod) ? "کارت به کارت" : req.PaymentMethod.Trim(),
            ReferenceCode = string.IsNullOrWhiteSpace(req.ReferenceCode) ? null : req.ReferenceCode.Trim(),
            Notes = string.IsNullOrWhiteSpace(req.Notes) ? "واریزی ثبت‌شده در سوابق مالی" : req.Notes.Trim(),
            RecordedByUserId = actorUserId,
            PaidAt = now
        };

        _db.EnrollmentPayments.Add(payment);

        if (enrollment is not null)
        {
            enrollment.PaidAmount = Math.Round(enrollment.PaidAmount + amount, 2, MidpointRounding.AwayFromZero);
            enrollment.UpdatedAt = now;
        }

        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(
            req.StudentId,
            "ثبت واریزی جدید در سوابق مالی",
            $"واریزی به مبلغ {PersianTextHelper.ToPersianDigits(amount.ToString("N0"))} تومان (شماره فاکتور {invoiceNumber}) در سوابق مالی شما ثبت شد.",
            "Finance",
            "/Student/Dashboard/Payments",
            ct);

        await _nav.LogAuditAsync(actorUserId, actorRole, "AddManualStudentPayment", nameof(EnrollmentPayment),
            payment.Id.ToString(), $"Student={req.StudentId}, Amount={amount}, Invoice={invoiceNumber}", null, ct);

        return new ServiceResult(true,
            $"واریزی به مبلغ {PersianTextHelper.ToPersianDigits(amount.ToString("N0"))} تومان با شماره فاکتور {invoiceNumber} در سوابق مالی ثبت شد.",
            payment.Id);
    }

    private async Task ActivateEnrollmentFromOrderAsync(
        TermPaymentOrder order,
        int approvedSessions,
        string paymentMethodLabel,
        string? referenceCode,
        int actorUserId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();

        // Carry over remaining sessions from currently active enrollment(s)
        var prevActive = await _db.StudentEnrollments
            .Where(x => x.StudentId == order.StudentId && x.IsActive)
            .ToListAsync(ct);

        var carriedOverRemaining = prevActive.Sum(p => Math.Max(0, p.RemainingSessions));
        var prevIds = prevActive.Select(p => p.Id).ToList();

        foreach (var p in prevActive)
        {
            p.IsActive = false;
            p.UpdatedAt = now;
        }

        var plan = await _pricing.ResolvePlanForTeacherAsync(order.EnrollmentPlanId, order.TeacherId, ct);

        var enrollment = new StudentEnrollment
        {
            StudentId = order.StudentId,
            TeacherId = order.TeacherId,
            InstrumentId = order.InstrumentId,
            EnrollmentPlanId = order.EnrollmentPlanId,
            PlanNameSnapshot = order.PlanNameSnapshot,
            DurationMinutes = order.DurationMinutes,
            PaymentType = order.PaymentType,
            PeriodMonths = order.PeriodMonths,
            PeriodStartDate = order.PeriodStartDate,
            PeriodEndDate = order.PeriodEndDate,
            TotalSessions = approvedSessions,
            RemainingSessions = approvedSessions + carriedOverRemaining,
            StandardPricePerSessionSnapshot = plan?.StandardPricePerSession ?? order.PricePerSession,
            DiscountedPricePerSessionSnapshot = plan?.DiscountedPricePerSession ?? order.PricePerSession,
            SessionFee = order.PricePerSession,
            TotalAmount = order.TotalAmount,
            DiscountAmount = order.PlanDiscountAmount + order.PromoDiscountAmount,
            PaidAmount = order.TotalAmount,
            AppliedDiscountCodeId = order.AppliedDiscountCodeId,
            PromoDiscountAmount = order.PromoDiscountAmount,
            MaxAuthorizedAbsences = setting.DefaultAuthorizedAbsenceQuota,
            MaxReschedules = setting.DefaultRescheduleQuota,
            IsActive = true,
            Notes = carriedOverRemaining > 0
                ? $"سفارش {order.OrderNumber} (+{carriedOverRemaining} جلسه منتقل‌شده از دوره قبل)"
                : $"سفارش {order.OrderNumber}",
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.StudentEnrollments.Add(enrollment);
        await _db.SaveChangesAsync(ct);

        order.CreatedEnrollmentId = enrollment.Id;

        // Re-link active weekly schedules to new enrollment (or latest schedule if none active)
        var schedules = await _db.StudentWeeklySchedules
            .Where(ws => ws.StudentId == order.StudentId && (ws.IsActive || (prevIds.Count > 0 && ws.EnrollmentId.HasValue && prevIds.Contains(ws.EnrollmentId.Value))))
            .ToListAsync(ct);

        var activeSchedules = schedules.Where(ws => ws.IsActive).ToList();
        if (activeSchedules.Count == 0 && schedules.Count > 0)
        {
            var latest = schedules.OrderByDescending(ws => ws.UpdatedAt).First();
            latest.IsActive = true;
            activeSchedules.Add(latest);
        }

        foreach (var ws in activeSchedules)
        {
            ws.EnrollmentId = enrollment.Id;
            ws.DurationMinutes = order.DurationMinutes;
            ws.EndTime = ws.StartTime.AddMinutes(order.DurationMinutes);
            ws.EndDate = order.PeriodEndDate;
            ws.UpdatedAt = now;
        }

        if (order.AppliedDiscountCodeId.HasValue)
        {
            await _discounts.RecordRedemptionAsync(
                order.AppliedDiscountCodeId.Value,
                order.StudentId,
                enrollment.Id,
                order.TotalAmount + order.PromoDiscountAmount,
                order.PromoDiscountAmount,
                ct);
        }

        // Deduct wallet if used
        if (order.WalletUsedAmount > 0)
        {
            var student = order.Student;
            var actualWallet = Math.Min(student.WalletBalance, order.WalletUsedAmount);
            if (actualWallet > 0)
            {
                student.WalletBalance = Math.Round(student.WalletBalance - actualWallet, 2, MidpointRounding.AwayFromZero);
                student.UpdatedAt = now;

                _db.StudentWalletTransactions.Add(new StudentWalletTransaction
                {
                    StudentId = student.Id,
                    TransactionType = StudentWalletTransactionType.TermPaymentDebit,
                    Amount = -actualWallet,
                    BalanceAfter = student.WalletBalance,
                    Description = $"پرداخت بخشی از ثبت‌نام ترم ({order.OrderNumber})",
                    TermPaymentOrderId = order.Id,
                    CreatedByUserId = actorUserId,
                    CreatedAt = now
                });

                await CreateInvoicePaymentAsync(enrollment, order, actualWallet, "کیف پول هنرجو", order.OrderNumber,
                    "کسر از کیف پول برای ثبت‌نام ترم", actorUserId, now, ct);
            }
        }

        if (order.PayableAmount > 0)
        {
            await CreateInvoicePaymentAsync(enrollment, order, order.PayableAmount, paymentMethodLabel, referenceCode,
                $"پرداخت ثبت‌نام ترم ({order.OrderNumber})", actorUserId, now, ct);
        }

        await _db.SaveChangesAsync(ct);

        var sessionNote = carriedOverRemaining > 0
            ? $"{PersianTextHelper.ToPersianDigits(approvedSessions)} جلسه جدید + {PersianTextHelper.ToPersianDigits(carriedOverRemaining)} جلسه باقی‌مانده قبلی"
            : $"{PersianTextHelper.ToPersianDigits(approvedSessions)} جلسه";

        await _nav.NotifyUserAsync(
            order.StudentId,
            "ثبت‌نام ترم فعال شد",
            $"ثبت‌نام شما در پلن «{order.PlanNameSnapshot}» ({sessionNote}) تأیید و فعال شد.",
            "Enrollment",
            "/Student/Dashboard",
            ct);

        await _nav.NotifyUserAsync(
            order.TeacherId,
            "ثبت‌نام جدید هنرجو",
            $"{order.Student.FullName} در پلن «{order.PlanNameSnapshot}» برای ساز {order.Instrument.Name} ({sessionNote}) ثبت‌نام کرد.",
            "Enrollment",
            "/Teacher/Dashboard/Students",
            ct);
    }

    private async Task CreateInvoicePaymentAsync(
        StudentEnrollment enrollment,
        TermPaymentOrder order,
        decimal amount,
        string paymentMethod,
        string? referenceCode,
        string? notes,
        int actorUserId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var jNow = _jalali.ToJalali(now);
        var existingCount = await _db.EnrollmentPayments.CountAsync(ct);
        var invoiceNumber = $"HN-{jNow.Year}{jNow.Month:D2}-{(existingCount + 1):D4}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";

        _db.EnrollmentPayments.Add(new EnrollmentPayment
        {
            InvoiceNumber = invoiceNumber,
            EnrollmentId = enrollment.Id,
            StudentId = enrollment.StudentId,
            Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero),
            PaymentTypeSnapshot = enrollment.PaymentType,
            PlanNameSnapshot = order.PlanNameSnapshot,
            DurationMinutesSnapshot = order.DurationMinutes,
            PeriodMonthsSnapshot = order.PeriodMonths,
            SessionCountSnapshot = enrollment.TotalSessions,
            PricePerSessionSnapshot = order.PricePerSession,
            TotalEnrollmentAmountSnapshot = order.TotalAmount,
            DiscountAmountSnapshot = order.PlanDiscountAmount + order.PromoDiscountAmount,
            AppliedDiscountCode = order.AppliedDiscountCode,
            PromoDiscountAmountSnapshot = order.PromoDiscountAmount,
            PaymentMethod = paymentMethod,
            ReferenceCode = referenceCode,
            Notes = notes,
            RecordedByUserId = actorUserId,
            PaidAt = now
        });
    }

    private TermOrderReviewItemDto MapOrderReviewDto(TermPaymentOrder o) => new(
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
            TermPaymentOrderStatus.AwaitingPaymentMethod => "در انتظار انتخاب روش پرداخت",
            TermPaymentOrderStatus.PendingGateway => "در حال انتقال به درگاه",
            TermPaymentOrderStatus.PendingCardReview => "در انتظار بررسی فیش",
            TermPaymentOrderStatus.Approved => "تأیید و فعال‌شده",
            TermPaymentOrderStatus.Rejected => "رد شده",
            TermPaymentOrderStatus.Cancelled => "لغو شده",
            _ => "نامشخص"
        },
        o.ReceiptImagePath,
        o.ReceiptUploadedAt.HasValue ? _jalali.FormatJalaliDateTime(o.ReceiptUploadedAt.Value) : null,
        o.ReviewerUser?.FullName,
        o.ReviewedAt.HasValue ? _jalali.FormatJalaliDateTime(o.ReviewedAt.Value) : null,
        o.ReviewerNotes,
        _jalali.FormatJalaliDateTime(o.CreatedAt));
}
