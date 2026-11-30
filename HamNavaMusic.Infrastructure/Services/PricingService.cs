using System.Globalization;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class PricingService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav) : IPricingService
{
    private static readonly PersianCalendar PersianCal = new();

    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;

    public async Task<List<EnrollmentPlanDto>> GetAllPlansAsync(bool includeInactive = true, CancellationToken ct = default)
    {
        var query = _db.EnrollmentPlans
            .AsNoTracking()
            .Where(p => !p.IsDeleted);

        if (!includeInactive)
            query = query.Where(p => p.IsActive);

        var plans = await query
            .OrderBy(p => p.DisplayOrder)
            .ThenBy(p => p.DurationMinutes)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);

        var usageCounts = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.EnrollmentPlanId != null)
            .GroupBy(e => e.EnrollmentPlanId!.Value)
            .Select(g => new { PlanId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PlanId, x => x.Count, ct);

        return plans.Select(p => new EnrollmentPlanDto(
            p.Id,
            p.Name,
            p.DurationMinutes,
            p.StandardPricePerSession,
            p.DiscountedPricePerSession,
            p.UpfrontPaymentPeriodMonths,
            p.DisplayOrder,
            p.IsActive,
            usageCounts.GetValueOrDefault(p.Id, 0),
            p.Description,
            p.FeaturesText,
            ParseFeatures(p.FeaturesText),
            p.IsPopular,
            p.PopularBadgeText,
            CalculateUpperDiscountPercent(p.StandardPricePerSession, p.DiscountedPricePerSession))).ToList();
    }

    public async Task<List<ResolvedTeacherPlanDto>> GetActivePlansForTeacherAsync(int? teacherId, CancellationToken ct = default)
    {
        var plans = await _db.EnrollmentPlans
            .AsNoTracking()
            .Where(p => !p.IsDeleted && p.IsActive)
            .OrderBy(p => p.DisplayOrder)
            .ThenBy(p => p.DurationMinutes)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);

        Dictionary<int, TeacherPlanPricing> overrides = [];
        if (teacherId.HasValue && teacherId.Value > 0)
        {
            overrides = await _db.TeacherPlanPricings
                .AsNoTracking()
                .Where(tp => tp.TeacherId == teacherId.Value && tp.IsActive)
                .ToDictionaryAsync(tp => tp.EnrollmentPlanId, ct);
        }

        return plans.Select(p => MapResolvedPlan(p, overrides.GetValueOrDefault(p.Id))).ToList();
    }

    public async Task<ResolvedTeacherPlanDto?> ResolvePlanForTeacherAsync(int planId, int? teacherId, CancellationToken ct = default)
    {
        var plan = await _db.EnrollmentPlans
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == planId && !p.IsDeleted && p.IsActive, ct);

        if (plan is null)
            return null;

        TeacherPlanPricing? ov = null;
        if (teacherId.HasValue && teacherId.Value > 0)
        {
            ov = await _db.TeacherPlanPricings
                .AsNoTracking()
                .FirstOrDefaultAsync(tp => tp.TeacherId == teacherId.Value && tp.EnrollmentPlanId == planId && tp.IsActive, ct);
        }

        return MapResolvedPlan(plan, ov);
    }

    public async Task<List<TeacherPlanPricingOverrideDto>> GetTeacherPricingOverridesAsync(int? teacherId = null, CancellationToken ct = default)
    {
        var query = _db.TeacherPlanPricings
            .AsNoTracking()
            .Include(tp => tp.Teacher)
            .Include(tp => tp.EnrollmentPlan)
            .Where(tp => !tp.EnrollmentPlan.IsDeleted);

        if (teacherId.HasValue && teacherId.Value > 0)
            query = query.Where(tp => tp.TeacherId == teacherId.Value);

        var items = await query
            .OrderBy(tp => tp.Teacher.FirstName)
            .ThenBy(tp => tp.Teacher.LastName)
            .ThenBy(tp => tp.EnrollmentPlan.DisplayOrder)
            .ToListAsync(ct);

        return items.Select(tp => new TeacherPlanPricingOverrideDto(
            tp.Id,
            tp.TeacherId,
            tp.Teacher.FullName,
            tp.EnrollmentPlanId,
            tp.EnrollmentPlan.Name,
            tp.EnrollmentPlan.DurationMinutes,
            tp.EnrollmentPlan.StandardPricePerSession,
            tp.EnrollmentPlan.DiscountedPricePerSession,
            tp.EnrollmentPlan.UpfrontPaymentPeriodMonths,
            tp.CustomDurationMinutes,
            tp.CustomStandardPricePerSession,
            tp.CustomDiscountedPricePerSession,
            tp.CustomUpfrontPaymentPeriodMonths,
            tp.CustomDurationMinutes ?? tp.EnrollmentPlan.DurationMinutes,
            tp.CustomStandardPricePerSession ?? tp.EnrollmentPlan.StandardPricePerSession,
            tp.CustomDiscountedPricePerSession ?? tp.EnrollmentPlan.DiscountedPricePerSession,
            tp.CustomUpfrontPaymentPeriodMonths ?? tp.EnrollmentPlan.UpfrontPaymentPeriodMonths,
            tp.IsActive)).ToList();
    }

    public async Task<ServiceResult> SavePlanAsync(int adminUserId, SaveEnrollmentPlanRequestDto req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return new ServiceResult(false, "نام پلن الزامی است.");

        if (req.DurationMinutes is < 5 or > 300)
            return new ServiceResult(false, "مدت زمان جلسه باید بین ۵ تا ۳۰۰ دقیقه باشد.");

        if (req.StandardPricePerSession < 0 || req.DiscountedPricePerSession < 0)
            return new ServiceResult(false, "قیمت هر جلسه نمی‌تواند منفی باشد.");

        if (req.DiscountedPricePerSession > req.StandardPricePerSession)
            return new ServiceResult(false, "قیمت تخفیف‌خورده پرداخت یکجا نمی‌تواند از قیمت عادی بیشتر باشد.");

        if (req.UpfrontPaymentPeriodMonths is < 1 or > 36)
            return new ServiceResult(false, "دوره پرداخت یکجا باید بین ۱ تا ۳۶ ماه باشد.");

        if (req.DisplayOrder < 0)
            return new ServiceResult(false, "ترتیب نمایش نمی‌تواند منفی باشد.");

        var cleanName = req.Name.Trim();
        var cleanDescription = NormalizeOptionalText(req.Description, 400);
        var cleanFeatures = NormalizeFeaturesText(req.FeaturesText, 1500);
        var cleanBadge = req.IsPopular
            ? (NormalizeOptionalText(req.PopularBadgeText, 60) ?? "محبوب‌ترین انتخاب")
            : NormalizeOptionalText(req.PopularBadgeText, 60);
        var now = DateTimeOffset.UtcNow;

        if (req.Id.HasValue && req.Id.Value > 0)
        {
            var existing = await _db.EnrollmentPlans.FirstOrDefaultAsync(p => p.Id == req.Id.Value && !p.IsDeleted, ct);
            if (existing is null)
                return new ServiceResult(false, "پلن مورد نظر یافت نشد.");

            existing.Name = cleanName;
            existing.DurationMinutes = req.DurationMinutes;
            existing.StandardPricePerSession = Math.Round(req.StandardPricePerSession, 2, MidpointRounding.AwayFromZero);
            existing.DiscountedPricePerSession = Math.Round(req.DiscountedPricePerSession, 2, MidpointRounding.AwayFromZero);
            existing.UpfrontPaymentPeriodMonths = req.UpfrontPaymentPeriodMonths;
            existing.Description = cleanDescription;
            existing.FeaturesText = cleanFeatures;
            existing.IsPopular = req.IsPopular;
            existing.PopularBadgeText = cleanBadge;
            existing.DisplayOrder = req.DisplayOrder;
            existing.IsActive = req.IsActive;
            existing.UpdatedAt = now;

            await _db.SaveChangesAsync(ct);
            await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "UpdateEnrollmentPlan", nameof(EnrollmentPlan), existing.Id.ToString(),
                $"Name={cleanName}, Dur={req.DurationMinutes}, Std={req.StandardPricePerSession}, Disc={req.DiscountedPricePerSession}, Months={req.UpfrontPaymentPeriodMonths}", null, ct);
            return new ServiceResult(true, "پلن ثبت‌نام با موفقیت به‌روزرسانی شد.", existing.Id);
        }

        var plan = new EnrollmentPlan
        {
            Name = cleanName,
            DurationMinutes = req.DurationMinutes,
            StandardPricePerSession = Math.Round(req.StandardPricePerSession, 2, MidpointRounding.AwayFromZero),
            DiscountedPricePerSession = Math.Round(req.DiscountedPricePerSession, 2, MidpointRounding.AwayFromZero),
            UpfrontPaymentPeriodMonths = req.UpfrontPaymentPeriodMonths,
            Description = cleanDescription,
            FeaturesText = cleanFeatures,
            IsPopular = req.IsPopular,
            PopularBadgeText = cleanBadge,
            DisplayOrder = req.DisplayOrder > 0 ? req.DisplayOrder : (await _db.EnrollmentPlans.CountAsync(p => !p.IsDeleted, ct) + 1),
            IsActive = req.IsActive,
            IsDeleted = false,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.EnrollmentPlans.Add(plan);
        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "CreateEnrollmentPlan", nameof(EnrollmentPlan), plan.Id.ToString(),
            $"Name={cleanName}, Dur={req.DurationMinutes}, Std={req.StandardPricePerSession}, Disc={req.DiscountedPricePerSession}", null, ct);
        return new ServiceResult(true, "پلن جدید با موفقیت ایجاد شد.", plan.Id);
    }

    public async Task<ServiceResult> TogglePlanActiveAsync(int adminUserId, int planId, CancellationToken ct = default)
    {
        var plan = await _db.EnrollmentPlans.FirstOrDefaultAsync(p => p.Id == planId && !p.IsDeleted, ct);
        if (plan is null)
            return new ServiceResult(false, "پلن مورد نظر یافت نشد.");

        plan.IsActive = !plan.IsActive;
        plan.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "ToggleEnrollmentPlan", nameof(EnrollmentPlan), plan.Id.ToString(),
            $"IsActive={plan.IsActive}", null, ct);

        return new ServiceResult(true, plan.IsActive ? "پلن فعال شد." : "پلن غیرفعال شد. ثبت‌نام‌های قبلی بدون تغییر باقی می‌مانند.");
    }

    public async Task<ServiceResult> DeletePlanAsync(int adminUserId, int planId, CancellationToken ct = default)
    {
        var plan = await _db.EnrollmentPlans.FirstOrDefaultAsync(p => p.Id == planId && !p.IsDeleted, ct);
        if (plan is null)
            return new ServiceResult(false, "پلن مورد نظر یافت نشد.");

        var hasHistoricalEnrollments = await _db.StudentEnrollments.AnyAsync(e => e.EnrollmentPlanId == planId, ct);
        if (hasHistoricalEnrollments)
        {
            plan.IsActive = false;
            plan.IsDeleted = true;
            plan.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);

            await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SoftDeleteEnrollmentPlan", nameof(EnrollmentPlan), plan.Id.ToString(),
                "Soft deleted due to historical enrollment usage", null, ct);

            return new ServiceResult(true, "این پلن در سوابق ثبت‌نام استفاده شده است؛ بنابراین به‌صورت غیرفعال بایگانی (حذف نرم) شد تا سوابق مالی و ثبت‌نام‌ها کاملاً حفظ شوند.");
        }

        var teacherOverrides = await _db.TeacherPlanPricings.Where(tp => tp.EnrollmentPlanId == planId).ToListAsync(ct);
        if (teacherOverrides.Count > 0)
            _db.TeacherPlanPricings.RemoveRange(teacherOverrides);

        _db.EnrollmentPlans.Remove(plan);
        await _db.SaveChangesAsync(ct);

        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "DeleteEnrollmentPlan", nameof(EnrollmentPlan), planId.ToString(),
            $"Hard deleted unused plan {plan.Name}", null, ct);

        return new ServiceResult(true, "پلن با موفقیت حذف شد.");
    }

    public async Task<ServiceResult> SaveTeacherPlanPricingAsync(int adminUserId, SaveTeacherPlanPricingRequestDto req, CancellationToken ct = default)
    {
        var teacherExists = await _db.Users.AnyAsync(u => u.Id == req.TeacherId && u.Role == UserRole.Teacher, ct);
        if (!teacherExists)
            return new ServiceResult(false, "استاد انتخاب‌شده یافت نشد.");

        var plan = await _db.EnrollmentPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.EnrollmentPlanId && !p.IsDeleted, ct);
        if (plan is null)
            return new ServiceResult(false, "پلن انتخاب‌شده یافت نشد.");

        if (req.CustomDurationMinutes is < 5 or > 300)
            return new ServiceResult(false, "مدت زمان اختصاصی جلسه باید بین ۵ تا ۳۰۰ دقیقه باشد.");

        if (req.CustomStandardPricePerSession is < 0 || req.CustomDiscountedPricePerSession is < 0)
            return new ServiceResult(false, "تعرفه اختصاصی نمی‌تواند منفی باشد.");

        if (req.CustomUpfrontPaymentPeriodMonths is < 1 or > 36)
            return new ServiceResult(false, "دوره پرداخت یکجای اختصاصی باید بین ۱ تا ۳۶ ماه باشد.");

        var effectiveStandard = req.CustomStandardPricePerSession ?? plan.StandardPricePerSession;
        var effectiveDiscounted = req.CustomDiscountedPricePerSession ?? plan.DiscountedPricePerSession;
        if (effectiveDiscounted > effectiveStandard)
            return new ServiceResult(false, "قیمت تخفیف‌خورده مؤثر نمی‌تواند از قیمت عادی مؤثر بیشتر باشد.");

        var now = DateTimeOffset.UtcNow;
        var existing = await _db.TeacherPlanPricings
            .FirstOrDefaultAsync(tp => tp.TeacherId == req.TeacherId && tp.EnrollmentPlanId == req.EnrollmentPlanId, ct);

        if (existing is null)
        {
            existing = new TeacherPlanPricing
            {
                TeacherId = req.TeacherId,
                EnrollmentPlanId = req.EnrollmentPlanId,
                CustomDurationMinutes = req.CustomDurationMinutes,
                CustomStandardPricePerSession = req.CustomStandardPricePerSession.HasValue
                    ? Math.Round(req.CustomStandardPricePerSession.Value, 2, MidpointRounding.AwayFromZero)
                    : null,
                CustomDiscountedPricePerSession = req.CustomDiscountedPricePerSession.HasValue
                    ? Math.Round(req.CustomDiscountedPricePerSession.Value, 2, MidpointRounding.AwayFromZero)
                    : null,
                CustomUpfrontPaymentPeriodMonths = req.CustomUpfrontPaymentPeriodMonths,
                IsActive = req.IsActive,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.TeacherPlanPricings.Add(existing);
        }
        else
        {
            existing.CustomDurationMinutes = req.CustomDurationMinutes;
            existing.CustomStandardPricePerSession = req.CustomStandardPricePerSession.HasValue
                ? Math.Round(req.CustomStandardPricePerSession.Value, 2, MidpointRounding.AwayFromZero)
                : null;
            existing.CustomDiscountedPricePerSession = req.CustomDiscountedPricePerSession.HasValue
                ? Math.Round(req.CustomDiscountedPricePerSession.Value, 2, MidpointRounding.AwayFromZero)
                : null;
            existing.CustomUpfrontPaymentPeriodMonths = req.CustomUpfrontPaymentPeriodMonths;
            existing.IsActive = req.IsActive;
            existing.UpdatedAt = now;
        }

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SaveTeacherPlanPricing", nameof(TeacherPlanPricing), existing.Id.ToString(),
            $"Teacher={req.TeacherId}, Plan={req.EnrollmentPlanId}", null, ct);

        return new ServiceResult(true, "تعرفه اختصاصی استاد با موفقیت ذخیره شد.", existing.Id);
    }

    public async Task<ServiceResult> DeleteTeacherPlanPricingAsync(int adminUserId, int teacherId, int planId, CancellationToken ct = default)
    {
        var existing = await _db.TeacherPlanPricings
            .FirstOrDefaultAsync(tp => tp.TeacherId == teacherId && tp.EnrollmentPlanId == planId, ct);

        if (existing is null)
            return new ServiceResult(false, "تعرفه اختصاصی برای این استاد و پلن یافت نشد.");

        _db.TeacherPlanPricings.Remove(existing);
        await _db.SaveChangesAsync(ct);

        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "DeleteTeacherPlanPricing", nameof(TeacherPlanPricing), existing.Id.ToString(),
            $"Teacher={teacherId}, Plan={planId} reverted to system default", null, ct);

        return new ServiceResult(true, "تعرفه اختصاصی حذف شد و پیش‌فرض سیستم اعمال خواهد شد.");
    }

    public (DateOnly PeriodStart, DateOnly PeriodEnd, int SessionCount, List<DateOnly> Dates) CalculateScheduledSessionsForPeriod(
        DateOnly startDate,
        int periodMonths,
        IReadOnlyCollection<DayOfWeek> scheduledDaysOfWeek)
    {
        var safeMonths = Math.Clamp(periodMonths, 1, 36);
        var startDt = startDate.ToDateTime(TimeOnly.MinValue);
        var nextPeriodDt = PersianCal.AddMonths(startDt, safeMonths);
        var periodEnd = DateOnly.FromDateTime(nextPeriodDt).AddDays(-1);
        if (periodEnd < startDate)
            periodEnd = startDate;

        var daySet = scheduledDaysOfWeek.ToHashSet();
        var dates = new List<DateOnly>();

        if (daySet.Count > 0)
        {
            for (var d = startDate; d <= periodEnd; d = d.AddDays(1))
            {
                if (daySet.Contains(d.DayOfWeek))
                    dates.Add(d);
            }
        }

        return (startDate, periodEnd, dates.Count, dates);
    }

    public async Task<EnrollmentQuoteDto> CalculateEnrollmentQuoteAsync(
        EnrollmentQuoteRequestDto req,
        bool allowManualSessionCount = false,
        CancellationToken ct = default)
    {
        EnrollmentQuoteDto Fail(string message) => new(
            false, message, req.PlanId, string.Empty, req.TeacherId, false, 0,
            req.PaymentType, 0, default, default, string.Empty, string.Empty,
            0, 0m, 0m, 0m, 0m, 0m, 0m, []);

        if (req.TeacherId.HasValue && req.TeacherId.Value > 0)
        {
            var teacherValid = await _db.Users.AsNoTracking()
                .AnyAsync(u => u.Id == req.TeacherId.Value && u.Role == UserRole.Teacher && u.IsActive, ct);
            if (!teacherValid)
                return Fail("استاد انتخاب‌شده یافت نشد یا غیرفعال است.");
        }

        var resolved = await ResolvePlanForTeacherAsync(req.PlanId, req.TeacherId, ct);
        if (resolved is null)
            return Fail("پلن انتخاب‌شده معتبر نیست یا غیرفعال شده است.");

        var periodMonths = req.PaymentType == EnrollmentPaymentType.Upfront
            ? resolved.UpfrontPaymentPeriodMonths
            : (req.PeriodMonths is >= 1 and <= 36 ? req.PeriodMonths.Value : 1);

        var startDate = req.PeriodStartDate ?? _jalali.TodayIran();
        var distinctDays = req.ScheduledDaysOfWeek?.Distinct().ToList() ?? [];

        DateOnly periodStart;
        DateOnly periodEnd;
        int sessionCount;
        List<DateOnly> scheduledDates;

        if (distinctDays.Count > 0)
        {
            (periodStart, periodEnd, sessionCount, scheduledDates) =
                CalculateScheduledSessionsForPeriod(startDate, periodMonths, distinctDays);

            if (sessionCount <= 0)
                return Fail("در بازه زمانی انتخاب‌شده هیچ جلسه‌ای برای روزهای هفتگی مشخص‌شده یافت نشد.");
        }
        else if (allowManualSessionCount && req.ManualSessionCount is >= 1 and <= 500)
        {
            (periodStart, periodEnd, _, scheduledDates) =
                CalculateScheduledSessionsForPeriod(startDate, periodMonths, []);
            sessionCount = req.ManualSessionCount.Value;
        }
        else
        {
            return Fail("لطفاً روزهای هفتگی کلاس را برای محاسبه دقیق تعداد جلسات انتخاب کنید.");
        }

        var appliedPrice = req.PaymentType == EnrollmentPaymentType.Upfront
            ? resolved.DiscountedPricePerSession
            : resolved.StandardPricePerSession;

        var standardTotal = Math.Round(resolved.StandardPricePerSession * sessionCount, 2, MidpointRounding.AwayFromZero);
        var finalTotal = Math.Round(appliedPrice * sessionCount, 2, MidpointRounding.AwayFromZero);
        var discountAmount = Math.Max(0m, standardTotal - finalTotal);

        return new EnrollmentQuoteDto(
            true,
            null,
            resolved.PlanId,
            resolved.PlanName,
            req.TeacherId,
            resolved.HasTeacherOverride,
            resolved.DurationMinutes,
            req.PaymentType,
            periodMonths,
            periodStart,
            periodEnd,
            _jalali.FormatJalaliDate(periodStart),
            _jalali.FormatJalaliDate(periodEnd),
            sessionCount,
            resolved.StandardPricePerSession,
            resolved.DiscountedPricePerSession,
            appliedPrice,
            standardTotal,
            discountAmount,
            finalTotal,
            scheduledDates.Select(d => _jalali.FormatJalaliDate(d)).ToList());
    }

    public async Task<decimal> GetFallbackSessionFeeAsync(int? teacherId = null, CancellationToken ct = default)
    {
        var plans = await GetActivePlansForTeacherAsync(teacherId, ct);
        if (plans.Count > 0)
            return plans[0].StandardPricePerSession;

        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return setting?.DefaultSessionFee ?? 450000m;
    }

    public async Task<int> GetFallbackDurationMinutesAsync(int? teacherId = null, CancellationToken ct = default)
    {
        var plans = await GetActivePlansForTeacherAsync(teacherId, ct);
        if (plans.Count > 0)
            return plans[0].DurationMinutes;

        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return setting?.DefaultSessionDurationMinutes ?? 20;
    }

    private static ResolvedTeacherPlanDto MapResolvedPlan(EnrollmentPlan plan, TeacherPlanPricing? ov)
    {
        var hasOverride = ov is not null && (
            ov.CustomDurationMinutes.HasValue ||
            ov.CustomStandardPricePerSession.HasValue ||
            ov.CustomDiscountedPricePerSession.HasValue ||
            ov.CustomUpfrontPaymentPeriodMonths.HasValue);

        var effectiveStandard = ov?.CustomStandardPricePerSession ?? plan.StandardPricePerSession;
        var effectiveDiscounted = ov?.CustomDiscountedPricePerSession ?? plan.DiscountedPricePerSession;

        return new ResolvedTeacherPlanDto(
            plan.Id,
            plan.Name,
            ov?.CustomDurationMinutes ?? plan.DurationMinutes,
            effectiveStandard,
            effectiveDiscounted,
            ov?.CustomUpfrontPaymentPeriodMonths ?? plan.UpfrontPaymentPeriodMonths,
            plan.DisplayOrder,
            hasOverride,
            plan.DurationMinutes,
            plan.StandardPricePerSession,
            plan.DiscountedPricePerSession,
            plan.UpfrontPaymentPeriodMonths,
            plan.Description,
            ParseFeatures(plan.FeaturesText),
            plan.IsPopular,
            plan.IsPopular ? (string.IsNullOrWhiteSpace(plan.PopularBadgeText) ? "محبوب‌ترین انتخاب" : plan.PopularBadgeText) : plan.PopularBadgeText,
            CalculateUpperDiscountPercent(effectiveStandard, effectiveDiscounted));
    }

    public static int CalculateUpperDiscountPercent(decimal standardPrice, decimal discountedPrice)
    {
        if (standardPrice <= 0m || discountedPrice >= standardPrice)
            return 0;

        var rawPercent = ((standardPrice - discountedPrice) / standardPrice) * 100m;
        return (int)Math.Ceiling(rawPercent);
    }

    public static IReadOnlyList<string> ParseFeatures(string? featuresText)
    {
        if (string.IsNullOrWhiteSpace(featuresText))
            return Array.Empty<string>();

        return featuresText
            .Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();
    }

    private static string? NormalizeOptionalText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    private static string? NormalizeFeaturesText(string? value, int maxLength)
    {
        var lines = ParseFeatures(value);
        if (lines.Count == 0)
            return null;

        var joined = string.Join('\n', lines);
        return joined.Length > maxLength ? joined[..maxLength] : joined;
    }
}
