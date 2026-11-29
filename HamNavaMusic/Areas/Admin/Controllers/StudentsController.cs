using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class StudentsController(IAcademyManagementService management) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var vm = new AdminStudentsPageViewModel
        {
            Students = await _management.GetUsersByRoleAsync(UserRole.Student, ct),
            Teachers = await _management.GetUsersByRoleAsync(UserRole.Teacher, ct),
            Instruments = await _management.GetInstrumentsAsync(ct),
            Enrollments = await _management.GetEnrollmentsAsync(null, ct),
            Settings = await _management.GetSettingsAsync(ct)
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStudent(string phoneNumber, string firstName, string lastName, string? email, Gender gender, CancellationToken ct)
    {
        var res = await _management.CreateUserAsync(CurrentUserId, phoneNumber, firstName, lastName, UserRole.Student, email, gender, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveEnrollment(int? enrollmentId, int studentId, int teacherId, int instrumentId, int totalSessions, decimal sessionFee, int maxAbsences, int maxReschedules, bool isActive = true, CancellationToken ct = default)
    {
        var res = await _management.CreateOrUpdateEnrollmentAsync(CurrentUserId, enrollmentId, studentId, teacherId, instrumentId, totalSessions, sessionFee, maxAbsences, maxReschedules, isActive, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index));
    }
}
