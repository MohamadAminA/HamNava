using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

/// <summary>
/// Serves the Hamnava homepage, public gallery, and dynamic pricing plans.
/// </summary>
public class HomeController(
    IPricingService pricing,
    IPublicContentService? content = null) : Controller
{
    private readonly IPricingService _pricing = pricing;
    private readonly IPublicContentService? _content = content;

    [HttpGet("/")]
    [HttpGet("/home/index")]
    public async Task<IActionResult> Index(int? teacherId = null, CancellationToken ct = default)
    {
        var validTeacherId = teacherId is > 0 ? teacherId : null;
        var plans = await _pricing.GetActivePlansForTeacherAsync(validTeacherId, ct);
        var overrides = await _pricing.GetTeacherPricingOverridesAsync(null, ct);

        var teachersWithOverrides = overrides
            .Where(o => o.IsActive)
            .GroupBy(o => o.TeacherId)
            .Select(g => new LookupItemDto(g.Key, g.First().TeacherName))
            .OrderBy(t => t.Name)
            .ToList();

        var selectedTeacherName = validTeacherId.HasValue
            ? teachersWithOverrides.FirstOrDefault(t => t.Id == validTeacherId.Value)?.Name
            : null;

        var distinctMonths = plans
            .Select(p => p.UpfrontPaymentPeriodMonths)
            .Distinct()
            .OrderBy(m => m)
            .ToList();

        var siteSetting = _content is null ? new PublicSiteSetting() : await _content.GetSiteSettingAsync(ct);
        var allVisibleItems = _content is null ? [] : await _content.GetContentItemsAsync(null, onlyVisible: true, ct);

        var vm = new HomePageViewModel
        {
            Plans = plans,
            SelectedTeacherId = validTeacherId,
            SelectedTeacherName = selectedTeacherName,
            TeachersWithOverrides = teachersWithOverrides,
            UpfrontTabLabel = BuildUpfrontTabLabel(distinctMonths),
            MonthlyTabLabel = "پرداخت ماهانه",
            HasMultipleUpfrontPeriods = distinctMonths.Count > 1,
            SiteSetting = siteSetting,
            WorldItems = allVisibleItems.Where(i => i.SectionType == PublicContentSectionType.WorldShowcase).ToList(),
            TeacherItems = allVisibleItems.Where(i => i.SectionType == PublicContentSectionType.HomepageTeacher).ToList(),
            StudentItems = allVisibleItems.Where(i => i.SectionType == PublicContentSectionType.StudentShowcase).ToList(),
            BlogItems = allVisibleItems.Where(i => i.SectionType == PublicContentSectionType.BlogArticle).ToList(),
            PromoBanners = allVisibleItems.Where(i => i.SectionType == PublicContentSectionType.PromotionalBanner).ToList()
        };

        return View(vm);
    }

    [HttpGet("/Gallery")]
    public async Task<IActionResult> Gallery(string? category = null, CancellationToken ct = default)
    {
        var items = _content is null ? [] : await _content.GetContentItemsAsync(PublicContentSectionType.GalleryMedia, onlyVisible: true, ct);
        ViewBag.Categories = items.Select(i => i.Category).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
        ViewBag.SelectedCategory = category;
        if (!string.IsNullOrWhiteSpace(category))
            items = items.Where(i => string.Equals(i.Category, category, StringComparison.OrdinalIgnoreCase)).ToList();

        ViewBag.SiteSetting = _content is null ? new PublicSiteSetting() : await _content.GetSiteSettingAsync(ct);
        return View(items);
    }

    public sealed record ContactMessageSubmitDto(string Name, string Phone, string Message);

    [HttpPost("/home/contact")]
    public async Task<IActionResult> SubmitContact([FromBody] ContactMessageSubmitDto req, CancellationToken ct)
    {
        if (_content is null)
            return BadRequest(new { success = false, message = "سرویس پیام در دسترس نیست." });
        var res = await _content.SubmitContactMessageAsync(req.Name, req.Phone, req.Message, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpGet("/home/pricing-plans")]
    public async Task<IActionResult> GetPricingPlans(int? teacherId = null, CancellationToken ct = default)
    {
        var validTeacherId = teacherId is > 0 ? teacherId : null;
        var plans = await _pricing.GetActivePlansForTeacherAsync(validTeacherId, ct);
        var distinctMonths = plans
            .Select(p => p.UpfrontPaymentPeriodMonths)
            .Distinct()
            .OrderBy(m => m)
            .ToList();

        return Ok(new
        {
            success = true,
            teacherId = validTeacherId,
            upfrontTabLabel = BuildUpfrontTabLabel(distinctMonths),
            hasMultipleUpfrontPeriods = distinctMonths.Count > 1,
            plans = plans.Select(p => new
            {
                p.PlanId,
                p.PlanName,
                p.DurationMinutes,
                p.StandardPricePerSession,
                p.DiscountedPricePerSession,
                p.UpfrontPaymentPeriodMonths,
                upfrontPeriodLabel = FormatMonthsLabel(p.UpfrontPaymentPeriodMonths),
                p.HasTeacherOverride,
                p.Description,
                features = p.Features ?? Array.Empty<string>(),
                p.IsPopular,
                p.PopularBadgeText,
                p.DiscountPercentage
            })
        });
    }

    public static string BuildUpfrontTabLabel(IReadOnlyList<int> distinctMonths)
    {
        if (distinctMonths.Count == 0)
            return "پرداخت سه‌ماهه";

        if (distinctMonths.Count == 1)
            return $"پرداخت {FormatMonthsLabel(distinctMonths[0])}";

        return $"پرداخت {string.Join(" و ", distinctMonths.Select(FormatMonthsLabel))}";
    }

    public static string FormatMonthsLabel(int months) => months switch
    {
        1 => "ماهانه",
        2 => "دوماهه",
        3 => "سه‌ماهه",
        4 => "چهارماهه",
        5 => "پنج‌ماهه",
        6 => "شش‌ماهه",
        9 => "نه‌ماهه",
        12 => "سالانه",
        _ => $"{PersianTextHelper.ToPersianDigits(months)} ماهه"
    };
}
