using System.Globalization;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Teacher.Controllers;

[Area("Teacher")]
[Authorize(Roles = nameof(UserRole.Teacher))]
public class DashboardController(
    IAcademyManagementService management,
    IAttendanceService attendance,
    IPracticeNotebookService practice,
    IRentalService rentals,
    IWalletService wallet,
    IDiscountService discounts,
    ISmsService sms,
    IJalaliDateService jalali,
    IStudentRequestService requests,
    ITermPaymentService termPayments,
    ISchedulingService scheduling,
    IPricingService pricing,
    ITeacherAvailabilityService availability) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;
    private readonly IAttendanceService _attendance = attendance;
    private readonly IPracticeNotebookService _practice = practice;
    private readonly IRentalService _rentals = rentals;
    private readonly IWalletService _wallet = wallet;
    private readonly IDiscountService _discounts = discounts;
    private readonly ISmsService _sms = sms;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IStudentRequestService _requests = requests;
    private readonly ITermPaymentService _termPayments = termPayments;
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly IPricingService _pricing = pricing;
    private readonly ITeacherAvailabilityService _availability = availability;

    public sealed record TeacherQuotePreviewRequestDto(
        int PlanId,
        int? PeriodMonths,
        string? PeriodStartJalali,
        List<DayOfWeek>? ScheduledDaysOfWeek,
        int? ManualTotalSessions);

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var overview = await _management.GetTeacherOverviewAsync(CurrentUserId, ct);
        return View(overview);
    }

    [HttpGet]
    public async Task<IActionResult> Students(CancellationToken ct)
    {
        var enrollments = await _management.GetEnrollmentsAsync(CurrentUserId, ct);
        var studentIds = enrollments.Select(e => e.StudentId).Distinct().ToList();
        var allStudents = await _management.GetUsersByRoleAsync(UserRole.Student, ct);
        var allInstruments = await _management.GetInstrumentsAsync(ct);
        var teacherInstrumentMap = await _management.GetTeacherInstrumentIdsMapAsync(ct);
        var teacherInstruments = teacherInstrumentMap.TryGetValue(CurrentUserId, out var assignedInstrumentIds) &&
                                 assignedInstrumentIds.Count > 0
            ? allInstruments.Where(i => assignedInstrumentIds.Contains(i.Id)).ToList()
            : allInstruments;
        var plans = await _pricing.GetActivePlansForTeacherAsync(CurrentUserId, ct);
        var availabilities = (await _availability.GetRulesAsync(CurrentUserId, ct))
            .Where(r => r.IsActive && r.DayOfWeek != DayOfWeek.Friday)
            .Select(r => $"{r.DayOfWeekName} {r.StartTime:HH\\:mm}-{r.EndTime:HH\\:mm}")
            .ToList();

        ViewData["Rooms"] = await _management.GetRoomsAsync(ct);
        ViewData["TodayJalali"] = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false);
        ViewData["CardReceipts"] = await _termPayments.GetCardReceiptsForReviewerAsync(CurrentUserId, UserRole.Teacher, ct);
        ViewData["AllStudents"] = allStudents.OrderByDescending(u => u.Id).ToList();
        ViewData["TeacherInstruments"] = teacherInstruments;
        ViewData["TeacherPlans"] = plans;
        ViewData["TeacherAvailHint"] = availabilities.Count > 0
            ? "بازه‌های حضور شما: " + string.Join(" | ", availabilities)
            : "برای شما هنوز بازه حضور فعالی ثبت نشده است.";
        ViewData["StudentWallets"] = allStudents
            .Where(u => studentIds.Contains(u.Id))
            .ToDictionary(u => u.Id, u => u.WalletBalance);
        return View(enrollments);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStudent(
        string phoneNumber,
        string firstName,
        string lastName,
        Gender gender = Gender.Unspecified,
        CancellationToken ct = default)
    {
        var res = await _management.CreateUserAsync(CurrentUserId, phoneNumber, firstName, lastName, UserRole.Student,
            null, gender, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        if (res.Success && res.CreatedId.HasValue)
            TempData["CreatedStudentId"] = res.CreatedId.Value;
        return RedirectToAction(nameof(Students));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CalculateQuote([FromBody] TeacherQuotePreviewRequestDto req, CancellationToken ct)
    {
        var startDate = _jalali.TodayIran();
        if (!string.IsNullOrWhiteSpace(req.PeriodStartJalali) &&
            !_jalali.TryParseJalali(req.PeriodStartJalali, out startDate))
            return BadRequest(new { success = false, message = "تاریخ شروع دوره معتبر نیست." });

        var quote = await _pricing.CalculateEnrollmentQuoteAsync(
            new EnrollmentQuoteRequestDto(
                req.PlanId,
                CurrentUserId,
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
    public async Task<IActionResult> SaveEnrollment(
        int studentId,
        int? instrumentId = null,
        int? planId = null,
        int? periodMonths = null,
        string? periodStartJalali = null,
        List<DayOfWeek>? scheduledDaysOfWeek = null,
        int? manualTotalSessions = null,
        string? weeklyStartTime = null,
        CancellationToken ct = default)
    {
        var resolvedInstrumentId = instrumentId ?? 0;
        if (resolvedInstrumentId <= 0)
        {
            var allInstruments = await _management.GetInstrumentsAsync(ct);
            var teacherInstrumentMap = await _management.GetTeacherInstrumentIdsMapAsync(ct);
            var preferred = teacherInstrumentMap.TryGetValue(CurrentUserId, out var assignedIds) && assignedIds.Count > 0
                ? allInstruments.FirstOrDefault(i => assignedIds.Contains(i.Id))
                : allInstruments.FirstOrDefault();
            resolvedInstrumentId = preferred?.Id ?? 0;
        }

        var resolvedPlanId = planId ?? 0;
        if (resolvedPlanId <= 0)
        {
            var plans = await _pricing.GetActivePlansForTeacherAsync(CurrentUserId, ct);
            resolvedPlanId = plans.FirstOrDefault()?.PlanId ?? 0;
        }

        var settings = await _management.GetSettingsAsync(ct);
        var startJalali = string.IsNullOrWhiteSpace(periodStartJalali)
            ? _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false)
            : periodStartJalali;

        var dto = new SaveStudentEnrollmentRequestDto(
            null,
            studentId,
            CurrentUserId,
            resolvedInstrumentId,
            resolvedPlanId,
            EnrollmentPaymentType.Standard,
            periodMonths ?? 1,
            startJalali,
            scheduledDaysOfWeek,
            manualTotalSessions ?? 4,
            settings.DefaultAuthorizedAbsenceQuota,
            settings.DefaultRescheduleQuota,
            true,
            0m,
            null,
            null,
            null,
            weeklyStartTime,
            null,
            null);

        var res = await _management.CreateOrUpdateEnrollmentAsync(CurrentUserId, dto, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Students));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewCardReceipt([FromBody] ReviewCardReceiptRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.ReviewCardReceiptAsync(CurrentUserId, UserRole.Teacher, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdjustStudentSessions([FromBody] AdjustStudentSessionsRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AdjustStudentSessionsAsync(CurrentUserId, UserRole.Teacher, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddStudentWalletCredit([FromBody] AddStudentWalletCreditRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AddStudentWalletCreditAsync(CurrentUserId, UserRole.Teacher, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddManualStudentPayment([FromBody] AddManualStudentPaymentRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AddManualStudentPaymentAsync(CurrentUserId, UserRole.Teacher, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleEnrollmentActive(int enrollmentId, bool isActive, CancellationToken ct)
    {
        var res = await _management.SetEnrollmentActiveAsync(CurrentUserId, UserRole.Teacher, enrollmentId, isActive, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Students));
    }

    [HttpGet]
    public async Task<IActionResult> MakeUpClasses(int? studentId = null, CancellationToken ct = default)
    {
        var teacherId = CurrentUserId;
        var missedSessions = await _attendance.GetAttendanceSessionsAsync(teacherId, UserRole.Teacher, "all", false, null, studentId, AttendanceStatus.AuthorizedAbsence, ct);
        var holidaySessions = await _attendance.GetAttendanceSessionsAsync(teacherId, UserRole.Teacher, "all", false, null, studentId, AttendanceStatus.ClassHoliday, ct);
        var rooms = await _management.GetRoomsAsync(ct);
        var enrollments = (await _management.GetEnrollmentsAsync(teacherId, ct)).Where(e => e.IsActive).ToList();
        ViewData["Rooms"] = rooms;
        ViewData["Enrollments"] = enrollments;
        ViewData["SelectedStudentId"] = studentId;
        ViewData["TodayJalali"] = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false);
        ViewData["EligibleOriginals"] = missedSessions.Concat(holidaySessions).OrderByDescending(s => s.SessionDate).ToList();
        var all = await _attendance.GetAttendanceSessionsAsync(teacherId, UserRole.Teacher, "all", false, null, studentId, null, ct);
        return View(all.Where(s => s.SessionType == SessionType.MakeUp).ToList());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMakeup([FromBody] TeacherAddMakeupRequestDto req, CancellationToken ct)
    {
        if (!_jalali.TryParseJalali(req.JalaliDate, out var date))
            return BadRequest(new { success = false, message = "فرمت تاریخ شمسی معتبر نیست." });

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.StartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
            return BadRequest(new { success = false, message = "ساعت شروع معتبر نیست (مثال: 14:00)." });

        var res = await _requests.TeacherAddMakeupClassAsync(
            CurrentUserId, UserRole.Teacher, req.StudentId, date, startTime, req.DurationMinutes, req.RoomId, ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMakeup([FromBody] TeacherDeleteMakeupRequestDto req, CancellationToken ct)
    {
        var res = await _requests.TeacherDeleteMakeupClassAsync(CurrentUserId, UserRole.Teacher, req.SessionId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    // 3.1 Student Practice Notebook
    [HttpGet]
    public async Task<IActionResult> Practice(int? studentId = null, PracticeAssignmentStatus? status = null, CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var upcoming = await _scheduling.GetCalendarSessionsAsync(
            CurrentUserId, UserRole.Teacher, today, today.AddDays(45), null, null, null, null, null, ct);

        var nextSessionMap = upcoming
            .Where(s => s.StudentId.HasValue && s.AttendanceStatus == AttendanceStatus.Pending)
            .GroupBy(s => s.StudentId!.Value)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var next = g.Where(x => x.SessionDate > today).OrderBy(x => x.SessionDate).FirstOrDefault()
                               ?? g.OrderBy(x => x.SessionDate).First();
                    return _jalali.FormatJalaliDate(next.SessionDate, persianDigits: false);
                });

        ViewBag.Assignments = await _practice.GetAssignmentsAsync(CurrentUserId, UserRole.Teacher, studentId, status, ct);
        ViewBag.Enrollments = await _management.GetEnrollmentsAsync(CurrentUserId, ct);
        ViewBag.Instruments = await _management.GetInstrumentsAsync(ct);
        ViewBag.StudentFilter = studentId;
        ViewBag.StatusFilter = status;
        ViewBag.TodayJalali = _jalali.FormatJalaliDate(today, persianDigits: false);
        ViewBag.StudentNextSessionDates = nextSessionMap;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAssignment([FromBody] SavePracticeAssignmentRequestDto req, CancellationToken ct)
    {
        var res = await _practice.SaveAssignmentByTeacherAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewAssignment([FromBody] ReviewPracticeAssignmentDto req, CancellationToken ct)
    {
        var res = await _practice.ReviewAssignmentByTeacherAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    // 3.3 Instrument Rental Management
    [HttpGet]
    public async Task<IActionResult> Rentals(CancellationToken ct)
    {
        ViewBag.Rentals = await _rentals.GetRentalsAsync(CurrentUserId, UserRole.Teacher, null, ct);
        ViewBag.Catalog = await _rentals.GetRentalCatalogAsync(true, null, null, ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProcessRental([FromBody] ReviewRentalRequestDto req, CancellationToken ct)
    {
        var res = await _rentals.ProcessRentalActionAsync(CurrentUserId, UserRole.Teacher, req, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    // 3.4 Teacher Wallet & Income
    [HttpGet]
    public async Task<IActionResult> Wallet(CancellationToken ct)
    {
        var overview = await _wallet.GetWalletOverviewAsync(CurrentUserId, UserRole.Teacher, ct);
        return View(overview);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitWithdrawal([FromBody] SubmitWithdrawalRequestDto req, CancellationToken ct)
    {
        var res = await _wallet.SubmitWithdrawalRequestAsync(CurrentUserId, UserRole.Teacher, req, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelWithdrawal([FromBody] IdDto req, CancellationToken ct)
    {
        var res = await _wallet.CancelWithdrawalRequestAsync(CurrentUserId, req.Id, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    // 3.5 Teacher-Specific Discount Codes
    [HttpGet]
    public async Task<IActionResult> Discounts(CancellationToken ct)
    {
        ViewBag.Codes = await _discounts.GetDiscountCodesAsync(CurrentUserId, null, ct);
        ViewBag.Redemptions = await _discounts.GetRedemptionsAsync(null, CurrentUserId, ct);
        ViewBag.Settings = await _management.GetSettingsAsync(ct);
        ViewBag.Plans = await _management.GetEnrollmentsAsync(CurrentUserId, ct);
        ViewBag.Instruments = await _management.GetInstrumentsAsync(ct);
        ViewBag.TodayJalali = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDiscountCode([FromBody] SaveDiscountCodeRequestDto req, CancellationToken ct)
    {
        var res = await _discounts.SaveTeacherDiscountCodeAsync(CurrentUserId, req, ct);
        return res.Success ? Ok(new { success = true, message = res.Message, id = res.CreatedId }) : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleDiscountActive([FromBody] IdDto req, CancellationToken ct)
    {
        var res = await _discounts.ToggleDiscountCodeActiveAsync(CurrentUserId, UserRole.Teacher, req.Id, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    // 3.6 Individual & Group SMS
    [HttpGet]
    public async Task<IActionResult> Sms(CancellationToken ct)
    {
        ViewBag.Students = await _sms.GetTeacherAuthorizedStudentsAsync(CurrentUserId, ct);
        ViewBag.History = await _sms.GetTeacherSmsHistoryAsync(CurrentUserId, ct);
        ViewBag.Settings = await _management.GetSettingsAsync(ct);
        ViewBag.TodayJalali = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false);
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> StudentsWithClassOnDate(string jalaliDate, CancellationToken ct)
    {
        if (!_jalali.TryParseJalali(jalaliDate, out var targetDate))
            return BadRequest(new { success = false, message = "فرمت تاریخ شمسی معتبر نیست." });

        var sessions = await _scheduling.GetCalendarSessionsAsync(
            CurrentUserId,
            UserRole.Teacher,
            targetDate,
            targetDate,
            ct: ct);

        var studentIds = sessions
            .Where(s => s.StudentId.HasValue
                        && s.BookingStatus != SessionBookingStatus.Cancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassCancelled
                        && s.AttendanceStatus != AttendanceStatus.ClassHoliday)
            .Select(s => s.StudentId!.Value)
            .Distinct()
            .ToList();

        return Ok(new
        {
            success = true,
            jalaliDate = _jalali.FormatJalaliDate(targetDate, persianDigits: true),
            studentIds
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendSms([FromBody] SendTeacherSmsRequestDto req, CancellationToken ct)
    {
        var res = await _sms.SendTeacherSmsAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, sentCount = res.SentCount, failedCount = res.FailedCount })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSmsTemplate([FromBody] SaveSmsTemplateRequestDto req, CancellationToken ct)
    {
        var res = await _sms.SaveTemplateAsync(CurrentUserId, UserRole.Teacher, req, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    public sealed record IdDto(int Id);
}
