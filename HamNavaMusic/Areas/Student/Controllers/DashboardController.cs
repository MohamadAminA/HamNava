using System.Globalization;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Student.Controllers;

[Area("Student")]
[Authorize(Roles = nameof(UserRole.Student))]
public class DashboardController(
    IAcademyManagementService management,
    ISchedulingService scheduling,
    ITeacherAvailabilityService availability,
    IAttendanceService attendance,
    IJalaliDateService jalali,
    IPricingService pricing,
    IDiscountService discounts,
    IPracticeNotebookService practice,
    IRentalService rentals,
    ICertificateService certificates) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly ITeacherAvailabilityService _availability = availability;
    private readonly IAttendanceService _attendance = attendance;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IPricingService _pricing = pricing;
    private readonly IDiscountService _discounts = discounts;
    private readonly IPracticeNotebookService _practice = practice;
    private readonly IRentalService _rentals = rentals;
    private readonly ICertificateService _certificates = certificates;

    public sealed record StudentQuoteRequestDto(
        int PlanId,
        int? TeacherId,
        EnrollmentPaymentType PaymentType,
        int? PeriodMonths,
        string? PeriodStartJalali,
        List<DayOfWeek>? ScheduledDaysOfWeek);

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var overview = await _management.GetStudentOverviewAsync(CurrentUserId, ct);
        return View(overview);
    }

    [HttpGet]
    public async Task<IActionResult> Enroll(int? teacherId = null, int? planId = null, int? paymentType = null, CancellationToken ct = default)
    {
        var teachers = (await _management.GetUsersByRoleAsync(UserRole.Teacher, ct))
            .Where(t => t.IsActive)
            .ToList();
        var instruments = await _management.GetInstrumentsAsync(ct);
        var teacherInstruments = await _management.GetTeacherInstrumentIdsMapAsync(ct);
        var enrollments = await _management.GetEnrollmentsAsync(null, ct);
        var currentEnrollment = enrollments.FirstOrDefault(e => e.StudentId == CurrentUserId && e.IsActive);

        var selectedTeacherId = teacherId ?? currentEnrollment?.TeacherId ?? teachers.FirstOrDefault()?.Id;
        var initialPlans = await _pricing.GetActivePlansForTeacherAsync(selectedTeacherId, ct);

        var allRules = await _availability.GetRulesAsync(null, ct);
        var availableDaysMap = allRules
            .Where(r => r.IsActive)
            .GroupBy(r => r.TeacherId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.DayOfWeek).Distinct().ToList());

        var vm = new StudentEnrollmentPageViewModel
        {
            Teachers = teachers,
            Instruments = instruments,
            TeacherInstrumentIds = teacherInstruments,
            TeacherAvailableDays = availableDaysMap,
            InitialPlans = initialPlans,
            SelectedTeacherId = selectedTeacherId,
            SelectedInstrumentId = currentEnrollment?.InstrumentId,
            SelectedPlanId = planId,
            SelectedPaymentType = paymentType is 1 or 2 ? paymentType : null,
            TodayJalali = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false),
            CurrentEnrollment = currentEnrollment
        };

        ViewBag.BirthdayDiscount = await _discounts.EnsureStudentBirthdayDiscountAsync(CurrentUserId, ct);
        return View(vm);
    }

    public sealed record StudentDiscountPreviewDto(string? Code, int PlanId, int InstrumentId, decimal OriginalAmount);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PreviewDiscount([FromBody] StudentDiscountPreviewDto req, CancellationToken ct = default)
    {
        var preview = await _discounts.PreviewDiscountAsync(req.Code, CurrentUserId, req.PlanId, req.InstrumentId, req.OriginalAmount, ct);
        return preview.Success
            ? Ok(preview)
            : BadRequest(new { success = false, message = preview.ErrorMessage });
    }

    [HttpGet]
    public async Task<IActionResult> GetTeacherPlans(int teacherId, CancellationToken ct = default)
    {
        var plans = await _pricing.GetActivePlansForTeacherAsync(teacherId > 0 ? teacherId : null, ct);
        var rules = teacherId > 0 ? await _availability.GetRulesAsync(teacherId, ct) : [];
        var availableDays = rules.Where(r => r.IsActive).Select(r => (int)r.DayOfWeek).Distinct().ToList();
        var teacherInstruments = await _management.GetTeacherInstrumentIdsMapAsync(ct);
        var instIds = teacherId > 0 && teacherInstruments.TryGetValue(teacherId, out var list) ? list : [];

        return Ok(new { success = true, plans, availableDays, instrumentIds = instIds });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CalculateEnrollmentQuote([FromBody] StudentQuoteRequestDto req,
        CancellationToken ct = default)
    {
        var startDate = _jalali.TodayIran();
        if (!string.IsNullOrWhiteSpace(req.PeriodStartJalali) &&
            !_jalali.TryParseJalali(req.PeriodStartJalali, out startDate))
            return BadRequest(new { success = false, message = "تاریخ شروع دوره معتبر نیست." });

        var quote = await _pricing.CalculateEnrollmentQuoteAsync(
            new EnrollmentQuoteRequestDto(
                req.PlanId,
                req.TeacherId,
                req.PaymentType,
                req.PeriodMonths,
                startDate,
                req.ScheduledDaysOfWeek),
            allowManualSessionCount: false,
            ct);

        return quote.Success
            ? Ok(quote)
            : BadRequest(new { success = false, message = quote.ErrorMessage });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Enroll([FromBody] StudentSelfEnrollRequestDto req, CancellationToken ct = default)
    {
        var res = await _management.StudentSelfEnrollAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, enrollmentId = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PayBalance([FromBody] RecordEnrollmentPaymentRequestDto req,
        CancellationToken ct = default)
    {
        var res = await _management.RecordEnrollmentPaymentAsync(CurrentUserId, UserRole.Student, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, paymentId = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpGet]
    public async Task<IActionResult> SelectTime(CancellationToken ct = default)
    {
        var vm = await _scheduling.BuildOnboardingWeeklySelectTimeAsync(CurrentUserId, ct);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeWeeklyClassTime([FromBody] BookOnboardingClassTimeRequestDto req,
        CancellationToken ct = default)
    {
        if (req.TeacherId <= 0)
            return BadRequest(new { success = false, message = "لطفاً یک زمان آزاد از برنامه مدرس انتخاب کنید." });

        var normalizedTime = PhoneNumberNormalizer.ToEnglishDigits(req.StartTime).Trim();
        if (!TimeOnly.TryParseExact(normalizedTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var parsedStart))
            return BadRequest(new { success = false, message = "ساعت انتخاب‌شده معتبر نیست." });

        var res = await _scheduling.BookOnboardingWeeklyClassTimeAsync(
            CurrentUserId,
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
            redirectUrl = Url.Action(nameof(SelectTime))
        });
    }

    [HttpGet]
    public async Task<IActionResult> GetWeeklySchedule(string? jalaliDate = null, CancellationToken ct = default)
    {
        var weekModel = await _scheduling.GetStudentWeeklySelectTimeAsync(CurrentUserId, jalaliDate, ct);
        return Ok(weekModel);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterWeeklySchedule([FromBody] RegisterWeeklyScheduleRequestDto req,
        CancellationToken ct = default)
    {
        if (!_jalali.TryParseJalali(req.JalaliDate, out var startDate))
            return BadRequest(new { success = false, message = "تاریخ شروع انتخاب‌شده معتبر نیست." });

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.StartTime), "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
            return BadRequest(new { success = false, message = "ساعت انتخاب‌شده معتبر نیست." });

        var res = await _scheduling.RegisterStudentWeeklyScheduleAsync(CurrentUserId, startDate, startTime, req.RoomId,
            ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, scheduleId = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpGet]
    public async Task<IActionResult> GetAvailableSlots(string jalaliDate, CancellationToken ct)
    {
        var studentId = CurrentUserId;
        var context = await _scheduling.GetStudentBookingContextAsync(studentId, ct);
        if (!context.HasActiveEnrollment || !context.TeacherId.HasValue)
            return Ok(new
            {
                success = false, message = "استاد فعالی برای شما تخصیص داده نشده است.", slots = Array.Empty<object>()
            });

        if (!_jalali.TryParseJalali(jalaliDate, out var date))
            return BadRequest(new { success = false, message = "فرمت تاریخ  معتبر نیست." });

        if (date < _jalali.TodayIran())
            return Ok(new
            {
                success = true, slots = Array.Empty<object>(), message = "برای تاریخ‌های گذشته امکان رزرو وجود ندارد."
            });

        var slots = await _availability.GenerateBookableSlotsAsync(
            context.TeacherId.Value,
            date,
            context.InstrumentId,
            null,
            includeBooked: false,
            ct);

        var dto = slots.Select(s => new
        {
            s.TeacherId,
            s.TeacherName,
            jalaliDate = s.JalaliDate,
            s.DayOfWeekName,
            startTime = s.StartTime.ToString("HH:mm"),
            endTime = s.EndTime.ToString("HH:mm"),
            startTimeFa = _jalali.FormatTime(s.StartTime),
            endTimeFa = _jalali.FormatTime(s.EndTime),
            s.DurationMinutes,
            s.RoomId,
            s.RoomName
        });

        return Ok(new { success = true, slots = dto });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BookTime([FromBody] BookSlotRequestDto req, CancellationToken ct)
    {
        if (!_jalali.TryParseJalali(req.JalaliDate, out var date))
            return BadRequest(new { success = false, message = "تاریخ انتخاب‌شده معتبر نیست." });

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.StartTime), "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
            return BadRequest(new { success = false, message = "ساعت انتخاب‌شده معتبر نیست." });

        var res = await _scheduling.BookStudentSlotAsync(CurrentUserId, date, startTime, req.RoomId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, sessionId = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpGet]
    public async Task<IActionResult> AttendanceHistory(CancellationToken ct)
    {
        var items = await _attendance.GetAttendanceSessionsAsync(CurrentUserId, UserRole.Student, "all", false, null,
            null, null, ct);
        return View(items);
    }

    // 4.1 Assignments & Practice Exercises
    [HttpGet]
    public async Task<IActionResult> Practice(PracticeAssignmentStatus? status = null, CancellationToken ct = default)
    {
        ViewBag.Assignments = await _practice.GetAssignmentsAsync(CurrentUserId, UserRole.Student, null, status, ct);
        ViewBag.StatusFilter = status;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitPracticeProgress([FromBody] SubmitStudentPracticeProgressDto req, CancellationToken ct)
    {
        var res = await _practice.SubmitProgressByStudentAsync(CurrentUserId, req, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    // 4.3 Instrument Rental Requests
    [HttpGet]
    public async Task<IActionResult> Rentals(string? startJalali = null, int? days = null, CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var checkStart = today;
        if (!string.IsNullOrWhiteSpace(startJalali) && _jalali.TryParseJalali(startJalali, out var parsedStart) && parsedStart >= today)
            checkStart = parsedStart;
        var checkDays = days is > 0 and <= 180 ? days.Value : 30;
        var checkEnd = checkStart.AddDays(checkDays);

        ViewBag.Catalog = await _rentals.GetRentalCatalogAsync(true, checkStart, checkEnd, ct);
        ViewBag.MyRentals = await _rentals.GetRentalsAsync(CurrentUserId, UserRole.Student, null, ct);
        ViewBag.TodayJalali = _jalali.FormatJalaliDate(checkStart, persianDigits: false);
        ViewBag.CheckDays = checkDays;
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> CheckRentalAvailability(string startJalali, int days, CancellationToken ct = default)
    {
        if (!_jalali.TryParseJalali(startJalali, out var startDate))
            return BadRequest(new { success = false, message = "تاریخ شروع معتبر نیست." });
        var endDate = startDate.AddDays(Math.Max(1, days));
        var catalog = await _rentals.GetRentalCatalogAsync(true, startDate, endDate, ct);
        return Ok(new { success = true, catalog });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitRentalRequest([FromBody] SubmitRentalRequestDto req, CancellationToken ct)
    {
        var res = await _rentals.SubmitStudentRentalRequestAsync(CurrentUserId, req, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    public sealed record RenewalRequestInputDto(int RentalId, int ExtraDays, string? Note);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestRentalRenewal([FromBody] RenewalRequestInputDto req, CancellationToken ct)
    {
        var res = await _rentals.RequestRentalRenewalAsync(CurrentUserId, req.RentalId, req.ExtraDays, req.Note, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    public sealed record CancelRentalInputDto(int RentalId);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelRentalRequest([FromBody] CancelRentalInputDto req, CancellationToken ct)
    {
        var res = await _rentals.ProcessRentalActionAsync(CurrentUserId, UserRole.Student,
            new ReviewRentalRequestDto(req.RentalId, "cancel"), ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    // 4.4 Payments & Financial History
    [HttpGet]
    public async Task<IActionResult> Payments(CancellationToken ct)
    {
        ViewBag.Overview = await _management.GetStudentOverviewAsync(CurrentUserId, ct);
        var allEnrollments = await _management.GetEnrollmentsAsync(null, ct);
        ViewBag.MyEnrollments = allEnrollments.Where(e => e.StudentId == CurrentUserId).ToList();
        return View();
    }

    // 4.5 Course Completion Certificates
    [HttpGet]
    public async Task<IActionResult> Certificates(CancellationToken ct)
    {
        ViewBag.Certificates = await _certificates.GetStudentCertificatesAsync(CurrentUserId, ct);
        ViewBag.Eligibility = await _certificates.GetStudentEligibilityAsync(CurrentUserId, ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClaimCertificate(int enrollmentId, CancellationToken ct)
    {
        var res = await _certificates.IssueCertificateAsync(CurrentUserId, UserRole.Student, enrollmentId, null, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Certificates));
    }

    [HttpGet("/Student/Dashboard/CertificatePdf/{id:int}")]
    public async Task<IActionResult> CertificatePdf(int id, CancellationToken ct)
    {
        var (success, fileName, pdfBytes, error) = await _certificates.GenerateCertificatePdfAsync(id, CurrentUserId, UserRole.Student, ct);
        if (!success || pdfBytes is null)
        {
            TempData["ErrorMessage"] = error ?? "خطا در تولید فایل PDF گواهینامه.";
            return RedirectToAction(nameof(Certificates));
        }
        return File(pdfBytes, "application/pdf", fileName ?? $"Certificate-{id}.pdf");
    }
}
