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
    IOptions<SmsSettings> smsSettings,
    IOptions<EmailSettings> emailSettings,
    IOptions<OtpOptions> otpOptions,
    ILogger<AccountController> logger) : Controller
{
    private readonly IAuthService _authService = authService;
    private readonly ISchedulingService _schedulingService = schedulingService;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly SmsSettings _smsSettings = smsSettings.Value;
    private readonly EmailSettings _emailSettings = emailSettings.Value;
    private readonly OtpOptions _otpOptions = otpOptions.Value;
    private readonly ILogger<AccountController> _logger = logger;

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
    public async Task<IActionResult> Login(string? returnUrl = null, [FromQuery(Name = "ref")] string? refCode = null,
        CancellationToken ct = default)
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

            if (await _authService.RecordReferralLinkVisitAsync(normalized, visitorKey,
                    HttpContext.Connection.RemoteIpAddress?.ToString(), ct))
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
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) &&
                User.IsInRole(nameof(UserRole.Student)))
                return LocalRedirect(returnUrl);
            return Redirect(GetPanelUrlForCurrentUser());
        }

        ViewData["SmsEnabled"] = _smsSettings.Enabled;
        ViewData["EmailEnabled"] = _emailSettings.Enabled;
        ViewData["OtpRequired"] = _otpOptions.ValidateCode && (_smsSettings.Enabled || _emailSettings.Enabled);
        ViewData["ReturnUrl"] = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        return View();
    }

    [HttpGet]
    public IActionResult VerifyOtp() => RedirectToAction(nameof(Login));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestOtp([FromBody] AuthIdentifierStepViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new
            {
                success = false,
                errorKind = nameof(OtpErrorKind.InvalidPhone),
                message = "لطفاً اطلاعات ورود معتبر وارد کنید."
            });
        }

        var result = await _authService.RequestOtpAsync(model.Identifier, ct);
        if (!result.Success)
        {
            _logger.LogWarning(
                "OTP request failed {EventKind} Identifier={Identifier} Channel={Channel} ErrorKind={ErrorKind} Reason={Reason}",
                "OtpRequestFailed",
                model.Identifier,
                result.Channel.ToString(),
                result.ErrorKind.ToString(),
                result.Message);

            return StatusCode(result.ErrorKind == OtpErrorKind.ServerError ? 500 : 400, new
            {
                success = false,
                errorKind = result.ErrorKind.ToString(),
                cooldownSeconds = result.CooldownSeconds,
                message = result.Message
            });
        }

        if (!result.RequiresOtp)
            return await CompleteAuthenticationAsync(result.Channel, result.NormalizedTarget, result.NeedsRegistration, result.User,
                result.Message, requiresOtp: false, model.ReturnUrl);

        return Ok(new
        {
            success = true,
            requiresOtp = true,
            target = result.NormalizedTarget,
            channel = result.Channel == OtpChannel.Email ? "email" : "sms",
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

        var result = await _authService.VerifyOtpAsync(model.Identifier, model.Code, ct);
        if (!result.Success)
        {
            _logger.LogWarning(
                "User login failed {EventKind} Identifier={Identifier} Channel={Channel} ErrorKind={ErrorKind} Reason={Reason}",
                "UserLoginFailed",
                model.Identifier,
                result.Channel.ToString(),
                result.ErrorKind.ToString(),
                result.Message);

            return BadRequest(new
            {
                success = false,
                errorKind = result.ErrorKind.ToString(),
                message = result.Message
            });
        }

        return await CompleteAuthenticationAsync(result.Channel, result.NormalizedTarget, result.NeedsRegistration, result.User,
            result.Message, requiresOtp: true, model.ReturnUrl);
    }

    private async Task<IActionResult> CompleteAuthenticationAsync(
        OtpChannel channel,
        string normalizedTarget,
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
            var token = _authService.CreateRegistrationToken(channel, normalizedTarget);
            var cookieRef = Request.Cookies[ReferralCookieName];
            return Ok(new
            {
                success = true,
                requiresOtp,
                needsRegistration = true,
                target = normalizedTarget,
                channel = channel == OtpChannel.Email ? "email" : "sms",
                registrationToken = token,
                redirectUrl = Url.Action(nameof(Register), new { token, refCode = cookieRef }),
                message
            });
        }

        await SignInUserAsync(user!);
        _logger.LogInformation(
            "User login succeeded {EventKind} UserId={UserId} UserRole={UserRole} PhoneNumber={PhoneNumber} AuthChannel={AuthChannel} AuthFlow={AuthFlow}",
            "UserLogin",
            user!.Id,
            user.Role.ToString(),
            user.PhoneNumber,
            channel.ToString(),
            requiresOtp ? "Otp" : "Direct");

        var targetUrl = user!.Role == UserRole.Student && safeReturnUrl is not null
            ? safeReturnUrl
            : GetPanelUrlForRole(user.Role);

        return Ok(new
        {
            success = true,
            requiresOtp,
            needsRegistration = false,
            target = normalizedTarget,
            channel = channel == OtpChannel.Email ? "email" : "sms",
            redirectUrl = targetUrl,
            message
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestSecondaryOtp([FromBody] SecondaryOtpRequestViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid || !_authService.ValidateRegistrationToken(model.RegistrationToken, out var primaryChannel, out _))
        {
            return BadRequest(new
            {
                success = false,
                errorKind = nameof(OtpErrorKind.Expired),
                message = "نشست ثبت‌نام معتبر نیست یا منقضی شده است."
            });
        }

        var expectedChannel = primaryChannel == OtpChannel.Sms ? OtpChannel.Email : OtpChannel.Sms;
        var result = await _authService.RequestSecondaryOtpAsync(model.RegistrationToken, model.Target, expectedChannel, ct);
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
            requiresOtp = result.RequiresOtp,
            target = result.NormalizedTarget,
            channel = result.Channel == OtpChannel.Email ? "email" : "sms",
            cooldownSeconds = result.CooldownSeconds,
            verificationToken = result.VerificationToken,
            message = result.Message
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifySecondaryOtp([FromBody] SecondaryOtpVerifyViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid || !_authService.ValidateRegistrationToken(model.RegistrationToken, out var primaryChannel, out _))
        {
            return BadRequest(new
            {
                success = false,
                errorKind = nameof(OtpErrorKind.InvalidCode),
                message = "لطفاً کد تأیید ۴ رقمی را وارد کنید."
            });
        }

        var expectedChannel = primaryChannel == OtpChannel.Sms ? OtpChannel.Email : OtpChannel.Sms;
        var result = await _authService.VerifySecondaryOtpAsync(model.RegistrationToken, model.Target, expectedChannel, model.Code, ct);
        if (!result.Success)
        {
            return BadRequest(new
            {
                success = false,
                errorKind = result.ErrorKind.ToString(),
                message = result.Message
            });
        }

        return Ok(new
        {
            success = true,
            target = result.NormalizedTarget,
            channel = result.Channel == OtpChannel.Email ? "email" : "sms",
            verificationToken = result.VerificationToken,
            message = result.Message
        });
    }

    [HttpGet]
    public async Task<IActionResult> Register(string? token, string? refCode = null, CancellationToken ct = default)
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(GetPanelUrlForCurrentUser());

        if (string.IsNullOrWhiteSpace(token) || !_authService.ValidateRegistrationToken(token, out var primaryChannel, out var verifiedTarget))
            return RedirectToAction(nameof(Login));

        var effectiveRef = !string.IsNullOrWhiteSpace(refCode)
            ? refCode.Trim().ToUpperInvariant()
            : Request.Cookies[ReferralCookieName];

        ViewBag.RegistrationToken = token;
        ViewBag.ReferralFromLink = !string.IsNullOrWhiteSpace(effectiveRef);
        ViewBag.OtpRequired = _otpOptions.ValidateCode && (_smsSettings.Enabled || _emailSettings.Enabled);
        var model = new RegisterViewModel
        {
            PrimaryChannel = primaryChannel,
            PhoneNumber = primaryChannel == OtpChannel.Sms ? verifiedTarget : string.Empty,
            Email = primaryChannel == OtpChannel.Email ? verifiedTarget : null,
            SmsVerificationEnabled = _otpOptions.ValidateCode && _smsSettings.Enabled,
            EmailVerificationEnabled = _otpOptions.ValidateCode && _emailSettings.Enabled,
            ReferralCode = effectiveRef,
            Instruments = await _authService.GetActiveInstrumentsAsync(null, ct)
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model, string registrationToken, CancellationToken ct)
    {
        if (!_authService.ValidateRegistrationToken(registrationToken, out var primaryChannel, out var verifiedTarget))
        {
            ModelState.AddModelError(string.Empty, "نشست تأیید هویت منقضی شده است. لطفاً دوباره وارد شوید.");
            return RedirectToAction(nameof(Login));
        }

        model.PrimaryChannel = primaryChannel;
        model.SmsVerificationEnabled = _otpOptions.ValidateCode && _smsSettings.Enabled;
        model.EmailVerificationEnabled = _otpOptions.ValidateCode && _emailSettings.Enabled;
        if (primaryChannel == OtpChannel.Sms)
        {
            model.PhoneNumber = verifiedTarget;
            ModelState.Remove(nameof(model.PhoneNumber));
        }
        else
        {
            model.Email = verifiedTarget;
            ModelState.Remove(nameof(model.Email));
            if (string.IsNullOrWhiteSpace(model.PhoneNumber))
                ModelState.AddModelError(nameof(model.PhoneNumber), "لطفاً شماره موبایل خود را وارد کنید.");
        }

        model.Instruments = await _authService.GetActiveInstrumentsAsync(null, ct);
        ViewBag.RegistrationToken = registrationToken;
        ViewBag.OtpRequired = _otpOptions.ValidateCode && (_smsSettings.Enabled || _emailSettings.Enabled);

        if (!ModelState.IsValid)
            return View(model);

        if (string.IsNullOrWhiteSpace(model.ReferralCode) &&
            Request.Cookies.TryGetValue(ReferralCookieName, out var cookieRefCode))
            model.ReferralCode = cookieRefCode;

        var result = await _authService.RegisterStudentAsync(
            model,
            primaryChannel,
            verifiedTarget,
            model.SecondaryVerificationToken,
            ct);

        if (!result.Success || result.User is null)
        {
            _logger.LogWarning(
                "User registration failed {EventKind} PrimaryChannel={PrimaryChannel} PrimaryTarget={PrimaryTarget} Reason={Reason}",
                "UserRegistrationFailed",
                primaryChannel.ToString(),
                verifiedTarget,
                result.Message);
            ModelState.AddModelError(string.Empty, result.Message);
            return View(model);
        }

        Response.Cookies.Delete(ReferralCookieName);
        await SignInUserAsync(result.User);
        _logger.LogInformation(
            "User login succeeded {EventKind} UserId={UserId} UserRole={UserRole} PhoneNumber={PhoneNumber} AuthFlow={AuthFlow}",
            "UserLogin",
            result.User.Id,
            result.User.Role.ToString(),
            result.User.PhoneNumber,
            "Registration");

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
    public async Task<IActionResult> SelectInstrument(SelectInstrumentViewModel model, string? actionType,
        CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (actionType == "skip" || !model.SelectedInstrumentId.HasValue)
            return RedirectToAction("Index", "Dashboard", new { area = "Student" });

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
    public async Task<IActionResult> SelectClassTime(CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        var vm = await _schedulingService.BuildOnboardingWeeklySelectTimeAsync(userId, ct);
        if (!vm.HasSelectedInstrument)
            return RedirectToAction("Index", "Dashboard", new { area = "Student" });

        return View(vm);
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BookOnboardingClassTime([FromBody] BookOnboardingClassTimeRequestDto req,
        CancellationToken ct = default)
    {
        if (req.TeacherId <= 0)
            return BadRequest(new { success = false, message = "لطفاً یک زمان آزاد از برنامه مدرس انتخاب کنید." });

        var normalizedTime = PhoneNumberNormalizer.ToEnglishDigits(req.StartTime).Trim();
        if (!TimeOnly.TryParseExact(normalizedTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var parsedStart))
            return BadRequest(new { success = false, message = "ساعت انتخاب‌شده معتبر نیست." });

        var res = await _schedulingService.BookOnboardingWeeklyClassTimeAsync(
            GetCurrentUserId(),
            req.TeacherId,
            req.DayOfWeek,
            parsedStart,
            req.RoomId,
            ct);

        if (!res.Success)
            return BadRequest(new { success = false, message = res.Message });

        TempData["SuccessMessage"] = res.Message;
        return Ok(new
        {
            success = true,
            message = res.Message,
            redirectUrl = Url.Action("Index", "Dashboard", new { area = "Student" })
        });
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
        DateOnly? requestedDate = DateOnly.TryParseExact(selectedDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var d)
            ? d
            : null;

        var calendar =
            await _schedulingService.GetStudentCalendarMonthAsync(userId, year, month, enrollmentId, requestedDate, ct);

        var activeDayIso = calendar.Days.FirstOrDefault(day => day.IsCurrentMonth && day.IsSelected)?.GregorianDateIso
                           ?? calendar.FirstAvailableDateIso;

        StudentDaySlotsResponseDto? daySlots = null;
        if (!string.IsNullOrEmpty(activeDayIso)
            && DateOnly.TryParseExact(activeDayIso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var activeDate))
        {
            foreach (var day in calendar.Days)
                day.IsSelected = day.IsCurrentMonth && day.GregorianDateIso == activeDayIso;

            daySlots = await _schedulingService.GetStudentDayTwentyMinuteSlotsAsync(userId, activeDate, enrollmentId,
                ct);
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
    public async Task<IActionResult> GetDayTimeSlots(string date, int? enrollmentId = null,
        CancellationToken ct = default)
    {
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var parsedDate)
            && !_jalali.TryParseJalali(date, out parsedDate))
        {
            return BadRequest(new { success = false, message = "تاریخ انتخاب‌شده معتبر نیست." });
        }

        var response =
            await _schedulingService.GetStudentDayTwentyMinuteSlotsAsync(GetCurrentUserId(), parsedDate, enrollmentId,
                ct);
        return Ok(response);
    }

    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BookClassTime([FromBody] BookTwentyMinuteClassTimeRequestDto req,
        CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(req.SelectedDateIso, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsedDate))
            return BadRequest(new
                { success = false, isConflict = false, message = "لطفاً ابتدا یک روز معتبر را از تقویم انتخاب کنید." });

        var normalizedTime = PhoneNumberNormalizer.ToEnglishDigits(req.SelectedStartTime).Trim();
        if (!TimeOnly.TryParseExact(normalizedTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var parsedStart))
            return BadRequest(new
                { success = false, isConflict = false, message = "لطفاً یک بازه ۲۰ دقیقه‌ای معتبر انتخاب کنید." });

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
    public async Task<IActionResult> SelectClassTime(
        int? TeacherId,
        DayOfWeek? DayOfWeek,
        string? StartTime,
        int? RoomId,
        string? actionType,
        CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (string.Equals(actionType, "skip", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction("Index", "Dashboard", new { area = "Student" });

        var normalizedTime = PhoneNumberNormalizer.ToEnglishDigits(StartTime).Trim();
        if (!TeacherId.HasValue || TeacherId.Value <= 0 || !DayOfWeek.HasValue ||
            !TimeOnly.TryParseExact(normalizedTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedStart))
        {
            var reloaded = await _schedulingService.BuildOnboardingWeeklySelectTimeAsync(userId, ct);
            if (!reloaded.HasSelectedInstrument)
                return RedirectToAction("Index", "Dashboard", new { area = "Student" });
            reloaded.ErrorMessage = "لطفاً ابتدا یک زمان آزاد را از جدول انتخاب کنید.";
            return View(reloaded);
        }

        var result = await _schedulingService.BookOnboardingWeeklyClassTimeAsync(
            userId,
            TeacherId.Value,
            DayOfWeek.Value,
            parsedStart,
            RoomId,
            ct);

        if (!result.Success)
        {
            var reloaded = await _schedulingService.BuildOnboardingWeeklySelectTimeAsync(userId, ct);
            if (!reloaded.HasSelectedInstrument)
                return RedirectToAction("Index", "Dashboard", new { area = "Student" });
            reloaded.ErrorMessage = result.Message;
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

        await _authService.RecordUserLoginAsync(user.Id, user.Role);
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
        if (User.IsInRole(nameof(UserRole.Referrer)))
            return Url.Action("Index", "Dashboard", new { area = "Referrer" })!;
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
