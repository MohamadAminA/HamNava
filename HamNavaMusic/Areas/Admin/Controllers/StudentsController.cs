using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class StudentsController(
    IAcademyManagementService management,
    IPricingService pricing,
    ITeacherAvailabilityService availability,
    IJalaliDateService jalali,
    ICertificateService certificates,
    ITermPaymentService termPayments) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;
    private readonly IPricingService _pricing = pricing;
    private readonly ITeacherAvailabilityService _availability = availability;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly ICertificateService _certificates = certificates;
    private readonly ITermPaymentService _termPayments = termPayments;

    public sealed record AdminQuotePreviewRequestDto(
        int PlanId,
        int? TeacherId,
        int? PeriodMonths,
        string? PeriodStartJalali,
        List<DayOfWeek>? ScheduledDaysOfWeek,
        int? ManualTotalSessions,
        EnrollmentPaymentType PaymentType = EnrollmentPaymentType.Standard);

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var vm = new AdminStudentsPageViewModel
        {
            Students = await _management.GetUsersByRoleAsync(UserRole.Student, ct),
            Teachers = await _management.GetUsersByRoleAsync(UserRole.Teacher, ct),
            Instruments = await _management.GetInstrumentsAsync(ct),
            Enrollments = await _management.GetEnrollmentsAsync(null, ct),
            Plans = await _pricing.GetAllPlansAsync(includeInactive: false, ct),
            TeacherInstrumentIds = await _management.GetTeacherInstrumentIdsMapAsync(ct),
            Settings = await _management.GetSettingsAsync(ct),
            TodayJalali = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false)
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> GetTeacherPlans(int teacherId, CancellationToken ct)
    {
        var plans = await _pricing.GetActivePlansForTeacherAsync(teacherId > 0 ? teacherId : null, ct);
        var rules = teacherId > 0
            ? (await _availability.GetRulesAsync(teacherId, ct))
                .Where(r => r.IsActive && r.DayOfWeek != DayOfWeek.Friday)
                .Select(r => new
                {
                    dayOfWeek = (int)r.DayOfWeek,
                    r.DayOfWeekName,
                    startTime = r.StartTime.ToString("HH:mm"),
                    endTime = r.EndTime.ToString("HH:mm"),
                    r.RoomName
                })
                .ToList()
            : [];
        return Ok(new { success = true, plans, availabilities = rules });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CalculateQuote([FromBody] AdminQuotePreviewRequestDto req, CancellationToken ct)
    {
        var startDate = _jalali.TodayIran();
        if (!string.IsNullOrWhiteSpace(req.PeriodStartJalali) &&
            !_jalali.TryParseJalali(req.PeriodStartJalali, out startDate))
            return BadRequest(new { success = false, message = "تاریخ شروع دوره معتبر نیست." });

        var quote = await _pricing.CalculateEnrollmentQuoteAsync(
            new EnrollmentQuoteRequestDto(
                req.PlanId,
                req.TeacherId,
                EnrollmentPaymentType.Standard,
                req.PeriodMonths,
                startDate,
                req.ScheduledDaysOfWeek,
                req.ManualTotalSessions),
            allowManualSessionCount: true,
            ct);

        return quote.Success
            ? Ok(quote)
            : BadRequest(new { success = false, message = quote.ErrorMessage });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStudent(string phoneNumber, string firstName, string lastName, string? email,
        Gender gender = Gender.Unspecified, CancellationToken ct = default)
    {
        var res = await _management.CreateUserAsync(CurrentUserId, phoneNumber, firstName, lastName, UserRole.Student,
            email, gender, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        if (res.Success && res.CreatedId.HasValue)
            TempData["CreatedStudentId"] = res.CreatedId.Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveEnrollment(
        int? enrollmentId,
        int studentId,
        int teacherId,
        int instrumentId,
        int planId,
        int? periodMonths,
        string? periodStartJalali,
        List<DayOfWeek>? scheduledDaysOfWeek,
        int? manualTotalSessions,
        int maxAbsences,
        int maxReschedules,
        decimal? initialPaidAmount,
        string? paymentMethod,
        string? referenceCode,
        string? notes,
        string? weeklyStartTime = null,
        int? weeklyRoomId = null,
        bool isActive = true,
        string? discountCode = null,
        EnrollmentPaymentType paymentType = EnrollmentPaymentType.Standard,
        CancellationToken ct = default)
    {
        var dto = new SaveStudentEnrollmentRequestDto(
            enrollmentId,
            studentId,
            teacherId,
            instrumentId,
            planId,
            paymentType,
            periodMonths,
            periodStartJalali,
            scheduledDaysOfWeek,
            manualTotalSessions,
            maxAbsences,
            maxReschedules,
            isActive,
            initialPaidAmount,
            paymentMethod,
            referenceCode,
            notes,
            weeklyStartTime,
            weeklyRoomId,
            discountCode);

        var res = await _management.CreateOrUpdateEnrollmentAsync(CurrentUserId, dto, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleEnrollmentActive(int enrollmentId, bool isActive, CancellationToken ct)
    {
        var res = await _management.SetEnrollmentActiveAsync(CurrentUserId, UserRole.Admin, enrollmentId, isActive, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayment([FromBody] RecordEnrollmentPaymentRequestDto req,
        CancellationToken ct)
    {
        var res = await _management.RecordEnrollmentPaymentAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpGet]
    public async Task<IActionResult> GetPayments(int enrollmentId, CancellationToken ct)
    {
        var payments = await _management.GetEnrollmentPaymentsAsync(null, enrollmentId, ct);
        return Ok(new { success = true, payments });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IssueCertificate(int enrollmentId, CancellationToken ct)
    {
        var res = await _certificates.IssueCertificateAsync(CurrentUserId, UserRole.Admin, enrollmentId, null, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdjustStudentSessions([FromBody] AdjustStudentSessionsRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AdjustStudentSessionsAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddStudentWalletCredit([FromBody] AddStudentWalletCreditRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AddStudentWalletCreditAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddManualStudentPayment([FromBody] AddManualStudentPaymentRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AddManualStudentPaymentAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }
}
