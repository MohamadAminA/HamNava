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
    IStudentRequestService requests) : BaseDashboardController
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

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var overview = await _management.GetTeacherOverviewAsync(CurrentUserId, ct);
        return View(overview);
    }

    [HttpGet]
    public async Task<IActionResult> Students(CancellationToken ct)
    {
        var enrollments = await _management.GetEnrollmentsAsync(CurrentUserId, ct);
        ViewData["Rooms"] = await _management.GetRoomsAsync(ct);
        ViewData["TodayJalali"] = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false);
        return View(enrollments);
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
        ViewBag.Assignments = await _practice.GetAssignmentsAsync(CurrentUserId, UserRole.Teacher, studentId, status, ct);
        ViewBag.Enrollments = await _management.GetEnrollmentsAsync(CurrentUserId, ct);
        ViewBag.Instruments = await _management.GetInstrumentsAsync(ct);
        ViewBag.StudentFilter = studentId;
        ViewBag.StatusFilter = status;
        ViewBag.TodayJalali = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false);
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
        ViewBag.Templates = await _sms.GetTemplatesForTeacherAsync(CurrentUserId, ct);
        ViewBag.History = await _sms.GetTeacherSmsHistoryAsync(CurrentUserId, ct);
        ViewBag.Settings = await _management.GetSettingsAsync(ct);
        return View();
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
