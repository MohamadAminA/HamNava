using System.Security.Claims;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

[Authorize]
public class DashboardController(
    IAcademyManagementService management,
    IDashboardNavigationService nav) : Controller
{
    private readonly IAcademyManagementService _management = management;
    private readonly IDashboardNavigationService _nav = nav;

    [HttpGet]
    public async Task<IActionResult> AccountSettings(CancellationToken ct)
    {
        var userId = GetUserId();
        var user = await _management.GetUserProfileAsync(userId, ct);
        if (user is null) return RedirectToAction("Login", "Account");

        var vm = new AccountSettingsViewModel
        {
            PhoneNumber = PersianTextHelper.ToPersianDigits(user.PhoneNumber),
            RoleDisplayName = HamNavaMusic.Infrastructure.Services.DashboardNavigationService.GetRoleDisplayName(user.Role),
            ReferralCode = user.ReferralCode,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email,
            Gender = user.Gender,
            Bio = user.Bio
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AccountSettings(AccountSettingsViewModel model, CancellationToken ct)
    {
        var userId = GetUserId();
        var user = await _management.GetUserProfileAsync(userId, ct);
        if (user is null) return RedirectToAction("Login", "Account");

        model.PhoneNumber = PersianTextHelper.ToPersianDigits(user.PhoneNumber);
        model.RoleDisplayName = HamNavaMusic.Infrastructure.Services.DashboardNavigationService.GetRoleDisplayName(user.Role);
        model.ReferralCode = user.ReferralCode;

        if (!ModelState.IsValid)
            return View(model);

        var res = await _management.UpdateUserProfileAsync(userId, model.FirstName, model.LastName, model.Email, model.Gender, model.Bio, ct);
        if (res.Success)
            TempData["SuccessMessage"] = res.Message;
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(AccountSettings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllNotificationsRead(CancellationToken ct)
    {
        await _nav.MarkAllNotificationsReadAsync(GetUserId(), ct);
        return Ok(new { success = true });
    }

    private int GetUserId()
        => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
}
