using System.Globalization;
using System.Security.Claims;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace HamNavaMusic.Controllers;

public class AccountController(
    IAuthService authService,
    ISchedulingService schedulingService,
    IJalaliDateService jalali,
    IOptions<SmsSettings> smsSettings) : Controller
{
    private readonly IAuthService _authService = authService;
    private readonly ISchedulingService _schedulingService = schedulingService;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly SmsSettings _smsSettings = smsSettings.Value;

    private const string ReferralCookieName = "hn_ref_code";

    [HttpGet("/ref/{code}")]
    public async Task<IActionResult> ReferralLanding(string code, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(code))
        {
            var normalized = code.Trim().ToUpperInvariant();
            var visitorKey = Request.Cookies["hn_visitor_id"] ?? Guid.NewGuid().ToString("N");
            Response.Cookies.Append("hn_visitor_id", visitorKey, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddDays(30)
            });

            var valid = await _authService.RecordReferralLinkVisitAsync(
                normalized,
                visitorKey,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                ct);

            if (valid)
            {
                Response.Cookies.Append(ReferralCookieName, normalized, new CookieOptions
                {
                    HttpOnly = true,
                    SameSite = SameSiteMode.Lax,
                    Expires = DateTimeOffset.UtcNow.AddDays(30)
                });
            }
        }

        return RedirectToAction(nameof(Login), new { @ref = code });
    }

    [HttpGet]
    public async Task<IActionResult> Login(string? returnUrl = null, [FromQuery(Name = "ref")] string? refCode = null, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(refCode))
        {
            var normalized = refCode.Trim().ToUpperInvariant();
            var visitorKey = Request.Cookies["hn_visitor_id"] ?? Guid.NewGuid().ToString("N");
            Response.Cookies.Append("hn_visitor_id", visitorKey, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddDays(30)
            });

            if (await _authService.RecordReferralLinkVisitAsync(normalized, visitorKey, HttpContext.Connection.RemoteIpAddress?.ToString(), ct))
            {
                Response.Cookies.Append(ReferralCookieName, normalized, new CookieOptions
                {
                    HttpOnly = true,
                    SameSite = SameSiteMode.Lax,
                    Expires = DateTimeOffset.UtcNow.AddDays(30)
                });
            }
        }

        if (User.Identity?.IsAuthenticated == true)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) && User.IsInRole(nameof(UserRole.Student)))
                return LocalRedirect(returnUrl);
            return Redirect(GetPanelUrlForCurrentUser());
        }

        ViewData["SmsEnabled"] = _smsSettings.Enabled;
        ViewData["ReturnUrl"] = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : null;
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

        if (!result.RequiresOtp)
            return await CompletePhoneAuthenticationAsync(result.NormalizedPhone, result.NeedsRegistration, result.User, result.Message, requiresOtp: false, model.ReturnUrl);

        return Ok(new
        {
            success = true,
            requiresOtp = true,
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

        return await CompletePhoneAuthenticationAsync(result.NormalizedPhone, result.NeedsRegistration, result.User, result.Message, requiresOtp: true, model.ReturnUrl);
    }

    private async Task<IActionResult> CompletePhoneAuthenticationAsync(
        string normalizedPhone,
        bool needsRegistration,
        User? user,
        string message,
        bool requiresOtp,
        string? returnUrl = null)
    {
        var safeReturnUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : null;

        if (needsRegistration)
        {
            var token = _authService.CreateRegistrationToken(normalizedPhone);
            var cookieRef = Request.Cookies[ReferralCookieName];
            return Ok(new
            {
                success = true,
                requiresOtp,
                needsRegistration = true,
                phoneNumber = normalizedPhone,
                registrationToken = token,
                redirectUrl = Url.Action(nameof(Register), new { token, refCode = cookieRef }),
                message
            });
        }

        await SignInUserAsync(user!);
        var targetUrl = user!.Role == UserRole.Student && safeReturnUrl is not null
            ? safeReturnUrl
            : GetPanelUrlForRole(user.Role);

        return Ok(new
        {
            success = true,
            requiresOtp,
            needsRegistration = false,
            phoneNumber = normalizedPhone,
            redirectUrl = targetUrl,
            message
        });
    }

    [HttpGet]
    public async Task<IActionResult> Register(string? token, string? refCode = null, CancellationToken ct = default)
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(GetPanelUrlForCurrentUser());

        if (string.IsNullOrWhiteSpace(token) || !_authService.ValidateRegistrationToken(token, out var phone))
            return RedirectToAction(nameof(Login));

        var effectiveRef = !string.IsNullOrWhiteSpace(refCode)
            ? refCode.Trim().ToUpperInvariant()
            : Request.Cookies[ReferralCookieName];

        ViewBag.RegistrationToken = token;
        ViewBag.ReferralFromLink = !string.IsNullOrWhiteSpace(effectiveRef);
        var model = new RegisterViewModel
        {
            PhoneNumber = phone,
            ReferralCode = effectiveRef,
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

        if (string.IsNullOrWhiteSpace(model.ReferralCode) && Request.Cookies.TryGetValue(ReferralCookieName, out var cookieRefCode))
            model.ReferralCode = cookieRefCode;

        var result = await _authService.RegisterStudentAsync(model, verifiedPhone, ct);
        if (!result.Success || result.User is null)
        {
            ModelState.AddModelError(string.Empty, result.Message);
            ViewBag.RegistrationToken = registrationToken;
            return View(model);
        }

        Response.Cookies.Delete(ReferralCookieName);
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
    public async Task<IActionResult> SelectClassTime(
        int? enrollmentId = null,
        int? year = null,
        int? month = null,
        string? date = null,
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        DateOnly? parsedDate = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;

        var vm = await _schedulingService.BuildSelectClassTimePageAsync(userId, enrollmentId, year, month, parsedDate, ct);
        return View(vm);
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpGet]
    public async Task<IActionResult> GetClassTimeCalendarMonth(
        int year,
        int month,
        int? enrollmentId = null,
        string? selectedDate = null,
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        DateOnly? requestedDate = DateOnly.TryParseExact(selectedDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;

        var calendar = await _schedulingService.GetStudentCalendarMonthAsync(userId, year, month, enrollmentId, requestedDate, ct);

        var activeDayIso = calendar.Days.FirstOrDefault(day => day.IsCurrentMonth && day.IsSelected)?.GregorianDateIso
                           ?? calendar.FirstAvailableDateIso;

        StudentDaySlotsResponseDto? daySlots = null;
        if (!string.IsNullOrEmpty(activeDayIso)
            && DateOnly.TryParseExact(activeDayIso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var activeDate))
        {
            foreach (var day in calendar.Days)
                day.IsSelected = day.IsCurrentMonth && day.GregorianDateIso == activeDayIso;

            daySlots = await _schedulingService.GetStudentDayTwentyMinuteSlotsAsync(userId, activeDate, enrollmentId, ct);
        }

        return Ok(new
        {
            success = true,
            calendar,
            selectedDateIso = daySlots?.DateIso,
            selectedDateLongFa = daySlots?.DateLongFa,
            dayMessage = daySlots?.Message,
            slots = daySlots?.Slots ?? []
        });
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpGet]
    public async Task<IActionResult> GetDayTimeSlots(string date, int? enrollmentId = null, CancellationToken ct = default)
    {
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate)
            && !_jalali.TryParseJalali(date, out parsedDate))
        {
            return BadRequest(new { success = false, message = "تاریخ انتخاب‌شده معتبر نیست." });
        }

        var response = await _schedulingService.GetStudentDayTwentyMinuteSlotsAsync(GetCurrentUserId(), parsedDate, enrollmentId, ct);
        return Ok(response);
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BookClassTime([FromBody] BookTwentyMinuteClassTimeRequestDto req, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(req.SelectedDateIso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
            return BadRequest(new { success = false, isConflict = false, message = "لطفاً ابتدا یک روز معتبر را از تقویم انتخاب کنید." });

        var normalizedTime = PhoneNumberNormalizer.ToEnglishDigits(req.SelectedStartTime).Trim();
        if (!TimeOnly.TryParseExact(normalizedTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedStart))
            return BadRequest(new { success = false, isConflict = false, message = "لطفاً یک بازه ۲۰ دقیقه‌ای معتبر انتخاب کنید." });

        var result = await _schedulingService.BookStudentTwentyMinuteClassTimeAsync(
            GetCurrentUserId(),
            parsedDate,
            parsedStart,
            req.EnrollmentId,
            skip: false,
            ct);

        if (!result.Success)
        {
            var payload = new
            {
                success = false,
                isConflict = result.IsConflict,
                message = result.Message
            };
            return result.IsConflict ? Conflict(payload) : BadRequest(payload);
        }

        TempData["SuccessMessage"] = result.Message;
        return Ok(new
        {
            success = true,
            message = result.Message,
            sessionId = result.SessionId,
            redirectUrl = Url.Action("Index", "Student")
        });
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SelectClassTime(SelectClassTimeViewModel model, string? actionType, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var skip = string.Equals(actionType, "skip", StringComparison.OrdinalIgnoreCase);

        DateOnly? parsedDate = DateOnly.TryParseExact(model.SelectedDateIso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;
        var normalizedTime = PhoneNumberNormalizer.ToEnglishDigits(model.SelectedStartTime).Trim();
        TimeOnly? parsedStart = TimeOnly.TryParseExact(normalizedTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t
            : null;

        var result = await _schedulingService.BookStudentTwentyMinuteClassTimeAsync(
            userId,
            parsedDate,
            parsedStart,
            model.EnrollmentId,
            skip,
            ct);

        if (!result.Success)
        {
            int? targetYear = null;
            int? targetMonth = null;
            if (parsedDate.HasValue)
            {
                var j = _jalali.ToJalali(parsedDate.Value);
                targetYear = j.Year;
                targetMonth = j.Month;
            }

            var reloaded = await _schedulingService.BuildSelectClassTimePageAsync(userId, model.EnrollmentId, targetYear, targetMonth, parsedDate, ct);
            reloaded.ErrorMessage = result.Message;
            ModelState.AddModelError(string.Empty, result.Message);
            return View(reloaded);
        }

        TempData["SuccessMessage"] = result.Message;
        return RedirectToAction("Index", "Dashboard", new { area = "Student" });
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
        if (User.IsInRole(nameof(UserRole.Admin))) return Url.Action("Index", "Dashboard", new { area = "Admin" })!;
        if (User.IsInRole(nameof(UserRole.Teacher))) return Url.Action("Index", "Dashboard", new { area = "Teacher" })!;
        if (User.IsInRole(nameof(UserRole.Referrer))) return Url.Action("Index", "Dashboard", new { area = "Referrer" })!;
        return Url.Action("Index", "Dashboard", new { area = "Student" })!;
    }

    private string GetPanelUrlForRole(UserRole role) => role switch
    {
        UserRole.Admin => Url.Action("Index", "Dashboard", new { area = "Admin" })!,
        UserRole.Teacher => Url.Action("Index", "Dashboard", new { area = "Teacher" })!,
        UserRole.Referrer => Url.Action("Index", "Dashboard", new { area = "Referrer" })!,
        _ => Url.Action("Index", "Dashboard", new { area = "Student" })!
    };
}
