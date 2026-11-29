using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Teacher.Controllers;

[Area("Teacher")]
[Authorize(Roles = nameof(UserRole.Teacher))]
public class DashboardController(
    IAcademyManagementService management,
    IAttendanceService attendance) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;
    private readonly IAttendanceService _attendance = attendance;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var overview = await _management.GetTeacherOverviewAsync(CurrentUserId, ct);
        return View(overview);
    }

    [HttpGet]
    public async Task<IActionResult> Students(CancellationToken ct)
    {
        var enrollments = await _management.GetEnrollmentsAsync(CurrentUserId, ct);
        return View(enrollments);
    }

    [HttpGet]
    public async Task<IActionResult> MakeUpClasses(CancellationToken ct)
    {
        var teacherId = CurrentUserId;
        var missedSessions = await _attendance.GetAttendanceSessionsAsync(teacherId, UserRole.Teacher, "all", false, null, null, AttendanceStatus.AuthorizedAbsence, ct);
        var holidaySessions = await _attendance.GetAttendanceSessionsAsync(teacherId, UserRole.Teacher, "all", false, null, null, AttendanceStatus.ClassHoliday, ct);
        var rooms = await _management.GetRoomsAsync(ct);
        ViewData["Rooms"] = rooms;
        ViewData["EligibleOriginals"] = missedSessions.Concat(holidaySessions).OrderByDescending(s => s.SessionDate).ToList();
        var all = await _attendance.GetAttendanceSessionsAsync(teacherId, UserRole.Teacher, "all", false, null, null, null, ct);
        return View(all.Where(s => s.SessionType == SessionType.MakeUp).ToList());
    }
}
