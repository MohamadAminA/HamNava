using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Referrer.Controllers;

[Area("Referrer")]
[Authorize(Roles = nameof(UserRole.Referrer))]
public class DashboardController(IAcademyManagementService management) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;

    public async Task<IActionResult> Index(CancellationToken ct)
        => View(await _management.GetReferrerOverviewAsync(CurrentUserId, ct));

    public async Task<IActionResult> Students(CancellationToken ct)
        => View(await _management.GetReferrerOverviewAsync(CurrentUserId, ct));

    public async Task<IActionResult> Commissions(CancellationToken ct)
        => View(await _management.GetReferrerOverviewAsync(CurrentUserId, ct));
}
