using System.Security.Claims;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

[Authorize]
public class DashboardController(
    IAcademyManagementService management,
    IDashboardNavigationService nav,
    IProfileImageService profileImages,
    IJalaliDateService jalali,
    IWebHostEnvironment env,
    IAuthService authService) : Controller
{
    private readonly IAcademyManagementService _management = management;
    private readonly IDashboardNavigationService _nav = nav;
    private readonly IProfileImageService _profileImages = profileImages;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IWebHostEnvironment _env = env;
    private readonly IAuthService _authService = authService;

    [HttpGet]
    public async Task<IActionResult> AccountSettings(CancellationToken ct)
    {
        var userId = GetUserId();
        var user = await _management.GetUserProfileAsync(userId, ct);
        if (user is null) return RedirectToAction("Login", "Account");

        var vm = new AccountSettingsViewModel
        {
            PhoneNumber = user.PhoneNumber,
            SavedPhoneNumber = user.PhoneNumber,
            SavedEmail = user.Email,
            CanEditBankInfo = user.Role is UserRole.Teacher or UserRole.Referrer,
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

        model.SavedPhoneNumber = user.PhoneNumber;
        model.SavedEmail = user.Email;
        model.CanEditBankInfo = user.Role is UserRole.Teacher or UserRole.Referrer;
        model.RoleDisplayName = HamNavaMusic.Infrastructure.Services.DashboardNavigationService.GetRoleDisplayName(user.Role);
        model.ReferralCode = user.ReferralCode;
        model.ProfileImagePath = user.ProfileImagePath;

        var normalizedPhone = PhoneNumberNormalizer.Normalize(model.PhoneNumber);
        if (!PhoneNumberNormalizer.IsValidIranianMobile(normalizedPhone))
        {
            ModelState.AddModelError(nameof(model.PhoneNumber), "فرمت شماره موبایل معتبر نیست (مثال: 09123456789).");
        }
        else if (!string.Equals(normalizedPhone, user.PhoneNumber, StringComparison.Ordinal))
        {
            ModelState.AddModelError(nameof(model.PhoneNumber), "برای تغییر شماره موبایل، ابتدا کد تأیید را دریافت و تأیید کنید.");
        }

        var normalizedSubmittedEmail = string.IsNullOrWhiteSpace(model.Email)
            ? null
            : AuthIdentifierHelper.NormalizeEmail(model.Email);
        var currentEmail = string.IsNullOrWhiteSpace(user.Email)
            ? null
            : AuthIdentifierHelper.NormalizeEmail(user.Email);
        if (normalizedSubmittedEmail is not null &&
            !string.Equals(normalizedSubmittedEmail, currentEmail, StringComparison.Ordinal))
        {
            ModelState.AddModelError(nameof(model.Email), "برای تغییر ایمیل، ابتدا کد تأیید را دریافت و تأیید کنید.");
        }

        DateOnly? parsedBirthDate = null;
        if (!string.IsNullOrWhiteSpace(model.BirthDateJalali))
        {
            if (!_jalali.TryParseJalali(model.BirthDateJalali, out var bd))
            {
                ModelState.AddModelError(nameof(model.BirthDateJalali), "فرمت تاریخ تولد  معتبر نیست (مثال: 1380/05/14).");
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
            normalizedSubmittedEmail,
            model.Gender,
            model.Bio,
            parsedBirthDate,
            model.CanEditBankInfo ? model.BankCardNumber : null,
            model.CanEditBankInfo ? model.BankIban : null,
            model.CanEditBankInfo ? model.BankAccountHolderName : null,
            ct);
        if (res.Success)
        {
            var refreshedUser = await _management.GetUserProfileAsync(userId, ct);
            if (refreshedUser is not null)
                await RefreshSignInClaimsAsync(refreshedUser);
            TempData["SuccessMessage"] = res.Message;
        }
        else
        {
            TempData["ErrorMessage"] = res.Message;
        }

        return RedirectToAction(nameof(AccountSettings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestContactChangeOtp([FromBody] ContactChangeOtpRequestViewModel model, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId <= 0)
            return Unauthorized(new { success = false, message = "لطفاً ابتدا وارد شوید." });

        if (!ModelState.IsValid || !TryParseContactChannel(model.Channel, out var channel))
        {
            return BadRequest(new
            {
                success = false,
                errorKind = nameof(OtpErrorKind.ServerError),
                message = "اطلاعات ارسالی معتبر نیست."
            });
        }

        var result = await _authService.RequestContactChangeOtpAsync(userId, model.Target, channel, ct);
        if (!result.Success)
        {
            return StatusCode(result.ErrorKind == OtpErrorKind.ServerError ? 500 : 400, new
            {
                success = false,
                errorKind = result.ErrorKind.ToString(),
                cooldownSeconds = result.CooldownSeconds,
                message = result.Message
            });
        }

        if (!result.RequiresOtp && result.User is not null && channel == OtpChannel.Sms)
            await RefreshSignInClaimsAsync(result.User);

        return Ok(new
        {
            success = true,
            requiresOtp = result.RequiresOtp,
            target = result.NormalizedTarget,
            channel = channel == OtpChannel.Email ? "email" : "sms",
            cooldownSeconds = result.CooldownSeconds,
            message = result.Message
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyContactChangeOtp([FromBody] ContactChangeOtpVerifyViewModel model, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId <= 0)
            return Unauthorized(new { success = false, message = "لطفاً ابتدا وارد شوید." });

        if (!ModelState.IsValid || !TryParseContactChannel(model.Channel, out var channel))
        {
            return BadRequest(new
            {
                success = false,
                errorKind = nameof(OtpErrorKind.InvalidCode),
                message = "لطفاً کد تأیید ۴ رقمی را وارد کنید."
            });
        }

        var result = await _authService.VerifyContactChangeOtpAsync(userId, model.Target, channel, model.Code, ct);
        if (!result.Success)
        {
            return BadRequest(new
            {
                success = false,
                errorKind = result.ErrorKind.ToString(),
                message = result.Message
            });
        }

        if (channel == OtpChannel.Sms && result.User is not null)
            await RefreshSignInClaimsAsync(result.User);

        return Ok(new
        {
            success = true,
            target = result.NormalizedTarget,
            channel = channel == OtpChannel.Email ? "email" : "sms",
            message = result.Message
        });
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

    private static bool TryParseContactChannel(string? rawChannel, out OtpChannel channel)
    {
        if (string.Equals(rawChannel?.Trim(), "email", StringComparison.OrdinalIgnoreCase))
        {
            channel = OtpChannel.Email;
            return true;
        }
        if (string.Equals(rawChannel?.Trim(), "sms", StringComparison.OrdinalIgnoreCase))
        {
            channel = OtpChannel.Sms;
            return true;
        }
        channel = OtpChannel.Sms;
        return false;
    }

    private async Task RefreshSignInClaimsAsync(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.MobilePhone, user.PhoneNumber),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(ClaimTypes.Name, $"{user.FirstName} {user.LastName}".Trim())
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = true });
    }
}
