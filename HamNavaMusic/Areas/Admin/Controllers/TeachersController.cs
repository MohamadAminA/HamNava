using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class TeachersController(IAcademyManagementService management) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var vm = new AdminTeachersPageViewModel
        {
            Teachers = await _management.GetUsersByRoleAsync(UserRole.Teacher, ct),
            Rooms = await _management.GetRoomsAsync(ct),
            Instruments = await _management.GetInstrumentsAsync(ct),
            TeacherInstrumentIds = await _management.GetTeacherInstrumentIdsMapAsync(ct)
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateTeacher(string phoneNumber, string firstName, string lastName, string? email, Gender gender, int[]? instrumentIds, CancellationToken ct)
    {
        var res = await _management.CreateUserAsync(CurrentUserId, phoneNumber, firstName, lastName, UserRole.Teacher, email, gender, ct);
        if (res.Success && res.CreatedId.HasValue && instrumentIds is { Length: > 0 })
        {
            await _management.SaveTeacherInstrumentsAsync(CurrentUserId, res.CreatedId.Value, instrumentIds, ct);
        }
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTeacherInstruments(int teacherId, int[]? instrumentIds, CancellationToken ct)
    {
        var res = await _management.SaveTeacherInstrumentsAsync(CurrentUserId, teacherId, instrumentIds ?? [], ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRoom(int? roomId, string name, string code, int capacity, bool isActive, int[] instrumentIds, string? notes, CancellationToken ct)
    {
        var res = await _management.SaveRoomAsync(CurrentUserId, roomId, name, code, capacity, isActive, instrumentIds ?? [], notes, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRoom(int roomId, CancellationToken ct)
    {
        var res = await _management.DeleteRoomAsync(CurrentUserId, roomId, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }
}
