using System.Security.Claims;
using HamNavaMusic.Models.Entities;
using HamNavaMusic.Models.ViewModels;
using HamNavaMusic.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

public class AccountController(IAuthService authService) : Controller
{
    private readonly IAuthService _authService = authService;

    [HttpGet]
    public IActionResult Login()
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(GetPanelUrlForCurrentUser());

        return View();
    }

    [HttpGet]
    public IActionResult VerifyOtp() => RedirectToAction(nameof(Login));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestOtp([FromBody] PhoneStepViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new
            {
                success = false,
                errorKind = nameof(OtpErrorKind.InvalidPhone),
                message = "لطفاً شماره موبایل معتبر وارد کنید."
            });
        }

        var result = await _authService.RequestOtpAsync(model.PhoneNumber, ct);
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

        return Ok(new
        {
            success = true,
            phoneNumber = result.NormalizedPhone,
            isExistingUser = result.IsExistingUser,
            cooldownSeconds = result.CooldownSeconds,
            message = result.Message
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new
            {
                success = false,
                errorKind = nameof(OtpErrorKind.InvalidCode),
                message = "لطفاً کد تأیید ۴ رقمی را وارد کنید."
            });
        }

        var result = await _authService.VerifyOtpAsync(model.PhoneNumber, model.Code, ct);
        if (!result.Success)
        {
            return BadRequest(new
            {
                success = false,
                errorKind = result.ErrorKind.ToString(),
                message = result.Message
            });
        }

        if (result.NeedsRegistration)
        {
            var token = _authService.CreateRegistrationToken(result.NormalizedPhone);
            return Ok(new
            {
                success = true,
                needsRegistration = true,
                phoneNumber = result.NormalizedPhone,
                registrationToken = token,
                redirectUrl = Url.Action(nameof(Register), new { token }),
                message = result.Message
            });
        }

        await SignInUserAsync(result.User!);
        return Ok(new
        {
            success = true,
            needsRegistration = false,
            redirectUrl = GetPanelUrlForRole(result.User!.Role),
            message = result.Message
        });
    }

    [HttpGet]
    public async Task<IActionResult> Register(string? token, CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(GetPanelUrlForCurrentUser());

        if (string.IsNullOrWhiteSpace(token) || !_authService.ValidateRegistrationToken(token, out var phone))
            return RedirectToAction(nameof(Login));

        ViewBag.RegistrationToken = token;
        var model = new RegisterViewModel
        {
            PhoneNumber = phone,
            Instruments = await _authService.GetActiveInstrumentsAsync(null, ct)
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model, string registrationToken, CancellationToken ct)
    {
        if (!_authService.ValidateRegistrationToken(registrationToken, out var verifiedPhone))
        {
            ModelState.AddModelError(string.Empty, "نشست تأیید شماره موبایل منقضی شده است. لطفاً دوباره وارد شوید.");
            return RedirectToAction(nameof(Login));
        }

        model.PhoneNumber = verifiedPhone;
        model.Instruments = await _authService.GetActiveInstrumentsAsync(null, ct);

        if (!ModelState.IsValid)
        {
            ViewBag.RegistrationToken = registrationToken;
            return View(model);
        }

        var result = await _authService.RegisterStudentAsync(model, verifiedPhone, ct);
        if (!result.Success || result.User is null)
        {
            ModelState.AddModelError(string.Empty, result.Message);
            ViewBag.RegistrationToken = registrationToken;
            return View(model);
        }

        await SignInUserAsync(result.User);

        if (model.PreferredInstrumentId.HasValue)
            return RedirectToAction(nameof(SelectClassTime));

        return RedirectToAction(nameof(SelectInstrument));
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpGet]
    public async Task<IActionResult> SelectInstrument(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var instruments = await _authService.GetActiveInstrumentsAsync(userId, ct);
        return View(new SelectInstrumentViewModel
        {
            SelectedInstrumentId = instruments.FirstOrDefault(i => i.IsSelected)?.Id,
            Instruments = instruments
        });
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SelectInstrument(SelectInstrumentViewModel model, string? actionType, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (actionType == "skip")
            return RedirectToAction(nameof(SelectClassTime));

        var result = await _authService.SaveStudentInstrumentAsync(userId, model.SelectedInstrumentId, ct);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message);
            model.Instruments = await _authService.GetActiveInstrumentsAsync(userId, ct);
            return View(model);
        }

        return RedirectToAction(nameof(SelectClassTime));
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpGet]
    public async Task<IActionResult> SelectClassTime(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var slots = await _authService.GetAvailableClassTimesAsync(userId, ct);
        return View(new SelectClassTimeViewModel
        {
            SelectedClassTimeId = slots.FirstOrDefault(s => s.IsSelected)?.Id,
            Slots = slots
        });
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SelectClassTime(SelectClassTimeViewModel model, string? actionType, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var skip = actionType == "skip";
        var result = await _authService.SaveStudentClassTimeAsync(userId, model.SelectedClassTimeId, skip, ct);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message);
            model.Slots = await _authService.GetAvailableClassTimesAsync(userId, ct);
            return View(model);
        }

        return RedirectToAction("Index", "Student");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied() => View();

    private async Task SignInUserAsync(User user)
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

    private int GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(raw, out var id) ? id : 0;
    }

    private string GetPanelUrlForCurrentUser()
    {
        if (User.IsInRole(nameof(UserRole.Admin))) return Url.Action("Index", "Admin")!;
        if (User.IsInRole(nameof(UserRole.Teacher))) return Url.Action("Index", "Teacher")!;
        return Url.Action("Index", "Student")!;
    }

    private string GetPanelUrlForRole(UserRole role) => role switch
    {
        UserRole.Admin => Url.Action("Index", "Admin")!,
        UserRole.Teacher => Url.Action("Index", "Teacher")!,
        _ => Url.Action("Index", "Student")!
    };
}
