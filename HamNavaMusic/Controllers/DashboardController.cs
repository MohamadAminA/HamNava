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
    IDashboardNavigationService nav,
    IProfileImageService profileImages,
    IJalaliDateService jalali,
    IWebHostEnvironment env) : Controller
{
    private readonly IAcademyManagementService _management = management;
    private readonly IDashboardNavigationService _nav = nav;
    private readonly IProfileImageService _profileImages = profileImages;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IWebHostEnvironment _env = env;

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
            ProfileImagePath = user.ProfileImagePath,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email,
            Gender = user.Gender,
            Bio = user.Bio,
            BirthDateJalali = user.BirthDate.HasValue ? _jalali.FormatJalaliDate(user.BirthDate.Value, persianDigits: false) : null,
            BankCardNumber = user.BankCardNumber,
            BankIban = user.BankIban,
            BankAccountHolderName = user.BankAccountHolderName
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
        model.ProfileImagePath = user.ProfileImagePath;

        DateOnly? parsedBirthDate = null;
        if (!string.IsNullOrWhiteSpace(model.BirthDateJalali))
        {
            if (!_jalali.TryParseJalali(model.BirthDateJalali, out var bd))
            {
                ModelState.AddModelError(nameof(model.BirthDateJalali), "فرمت تاریخ تولد جلالی معتبر نیست (مثال: 1380/05/14).");
            }
            else
            {
                parsedBirthDate = bd;
            }
        }

        if (!ModelState.IsValid)
            return View(model);

        var res = await _management.UpdateUserProfileAsync(
            userId,
            model.FirstName,
            model.LastName,
            model.Email,
            model.Gender,
            model.Bio,
            parsedBirthDate,
            model.BankCardNumber,
            model.BankIban,
            model.BankAccountHolderName,
            ct);
        if (res.Success)
            TempData["SuccessMessage"] = res.Message;
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(AccountSettings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> UploadProfileImage(IFormFile? avatarFile, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId <= 0)
            return Unauthorized(new { success = false, message = "لطفاً ابتدا وارد شوید." });

        if (avatarFile is null || avatarFile.Length == 0)
            return BadRequest(new { success = false, message = "لطفاً یک تصویر انتخاب کنید." });

        await using var stream = avatarFile.OpenReadStream();
        var res = await _profileImages.UploadProfileImageAsync(
            userId,
            stream,
            avatarFile.FileName,
            avatarFile.Length,
            _env.WebRootPath,
            ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message, imagePath = res.ImagePath })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteProfileImage(CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId <= 0)
            return Unauthorized(new { success = false, message = "لطفاً ابتدا وارد شوید." });

        var res = await _profileImages.DeleteProfileImageAsync(userId, _env.WebRootPath, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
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
