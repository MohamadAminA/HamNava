using System.Security.Claims;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

[Authorize(Roles = "Admin,Teacher")]
public class AttendanceController(
    IAttendanceService attendance,
    ISchedulingService scheduling) : Controller
{
    private readonly IAttendanceService _attendance = attendance;
    private readonly ISchedulingService _scheduling = scheduling;

    [HttpGet]
    public async Task<IActionResult> Index(
        string scope = "all",
        bool onlyUnrecorded = false,
        int? teacherId = null,
        int? studentId = null,
        AttendanceStatus? status = null,
        CancellationToken ct = default)
    {
        var role = GetUserRole();
        var userId = GetUserId();

        var vm = new AttendancePageViewModel
        {
            CurrentRole = role,
            Scope = scope,
            OnlyUnrecorded = onlyUnrecorded,
            TeacherIdFilter = role == UserRole.Admin ? teacherId : null,
            StudentIdFilter = studentId,
            StatusFilter = status,
            Filters = await _scheduling.GetFilterOptionsAsync(userId, role, ct),
            Sessions = await _attendance.GetAttendanceSessionsAsync(userId, role, scope, onlyUnrecorded, teacherId, studentId, status, ct)
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> GetSessionHistory(int sessionId, CancellationToken ct)
    {
        var history = await _attendance.GetSessionHistoryAsync(sessionId, GetUserId(), GetUserRole(), ct);
        return Ok(new { success = true, history });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Record([FromBody] RecordAttendanceRequestDto req, CancellationToken ct)
    {
        var res = await _attendance.RecordOrUpdateAttendanceAsync(
            GetUserId(), GetUserRole(), req.SessionId, req.NewStatus, req.Reason, req.Notes, ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    private int GetUserId()
        => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private UserRole GetUserRole()
        => Enum.TryParse<UserRole>(User.FindFirstValue(ClaimTypes.Role), out var r) ? r : UserRole.Teacher;
}
