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
    IJalaliDateService jalali) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly ITeacherAvailabilityService _availability = availability;
    private readonly IAttendanceService _attendance = attendance;
    private readonly IJalaliDateService _jalali = jalali;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var overview = await _management.GetStudentOverviewAsync(CurrentUserId, ct);
        return View(overview);
    }

    [HttpGet]
    public async Task<IActionResult> SelectTime(string? date = null, CancellationToken ct = default)
    {
        var weekModel = await _scheduling.GetStudentWeeklySelectTimeAsync(CurrentUserId, date, ct);
        return View(weekModel);
    }

    [HttpGet]
    public async Task<IActionResult> GetWeeklySchedule(string? jalaliDate = null, CancellationToken ct = default)
    {
        var weekModel = await _scheduling.GetStudentWeeklySelectTimeAsync(CurrentUserId, jalaliDate, ct);
        return Ok(weekModel);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterWeeklySchedule([FromBody] RegisterWeeklyScheduleRequestDto req, CancellationToken ct = default)
    {
        if (!_jalali.TryParseJalali(req.JalaliDate, out var startDate))
            return BadRequest(new { success = false, message = "تاریخ شروع انتخاب‌شده معتبر نیست." });

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.StartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
            return BadRequest(new { success = false, message = "ساعت انتخاب‌شده معتبر نیست." });

        var res = await _scheduling.RegisterStudentWeeklyScheduleAsync(CurrentUserId, startDate, startTime, req.RoomId, ct);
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
            return Ok(new { success = false, message = "استاد فعالی برای شما تخصیص داده نشده است.", slots = Array.Empty<object>() });

        if (!_jalali.TryParseJalali(jalaliDate, out var date))
            return BadRequest(new { success = false, message = "فرمت تاریخ جلالی معتبر نیست." });

        if (date < _jalali.TodayIran())
            return Ok(new { success = true, slots = Array.Empty<object>(), message = "برای تاریخ‌های گذشته امکان رزرو وجود ندارد." });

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

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.StartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
            return BadRequest(new { success = false, message = "ساعت انتخاب‌شده معتبر نیست." });

        var res = await _scheduling.BookStudentSlotAsync(CurrentUserId, date, startTime, req.RoomId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, sessionId = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpGet]
    public async Task<IActionResult> AttendanceHistory(CancellationToken ct)
    {
        var items = await _attendance.GetAttendanceSessionsAsync(CurrentUserId, UserRole.Student, "all", false, null, null, null, ct);
        return View(items);
    }
}
