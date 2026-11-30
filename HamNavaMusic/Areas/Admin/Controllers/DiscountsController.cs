using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class DiscountsController(
    IDiscountService discounts,
    IAcademyManagementService management,
    IPricingService pricing,
    IJalaliDateService jalali) : BaseDashboardController
{
    private readonly IDiscountService _discounts = discounts;
    private readonly IAcademyManagementService _management = management;
    private readonly IPricingService _pricing = pricing;
    private readonly IJalaliDateService _jalali = jalali;

    [HttpGet]
    public async Task<IActionResult> Index(string tab = "codes", CancellationToken ct = default)
    {
        ViewBag.ActiveTab = tab;
        ViewBag.Codes = await _discounts.GetDiscountCodesAsync(null, false, ct);
        ViewBag.Redemptions = await _discounts.GetRedemptionsAsync(null, null, ct);
        ViewBag.BirthdayOverview = await _discounts.GetBirthdayDiscountOverviewAsync(ct);
        ViewBag.Plans = await _pricing.GetAllPlansAsync(true, ct);
        ViewBag.Instruments = await _management.GetInstrumentsAsync(ct);
        ViewBag.Students = await _management.GetUsersByRoleAsync(UserRole.Student, ct);
        ViewBag.Settings = await _management.GetSettingsAsync(ct);
        ViewBag.TodayJalali = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveCode([FromBody] SaveDiscountCodeRequestDto req, CancellationToken ct)
    {
        var res = await _discounts.SaveAdminDiscountCodeAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive([FromBody] IdRequestDto req, CancellationToken ct)
    {
        var res = await _discounts.ToggleDiscountCodeActiveAsync(CurrentUserId, UserRole.Admin, req.Id, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveCode([FromBody] ApproveCodeDto req, CancellationToken ct)
    {
        var res = await _discounts.SetDiscountCodeApprovalAsync(CurrentUserId, req.Id, req.Approved, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateBirthdays(CancellationToken ct)
    {
        var res = await _discounts.GenerateDueBirthdayDiscountsAsync(CurrentUserId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    public record IdRequestDto(int Id);
    public record ApproveCodeDto(int Id, bool Approved);
}
