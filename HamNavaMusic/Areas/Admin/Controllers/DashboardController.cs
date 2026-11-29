using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class DashboardController(IAcademyManagementService management) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var overview = await _management.GetAdminOverviewAsync(ct);
        return View(overview);
    }
}
