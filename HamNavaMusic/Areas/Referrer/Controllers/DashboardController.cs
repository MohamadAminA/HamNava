using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Referrer.Controllers;

[Area("Referrer")]
[Authorize(Roles = nameof(UserRole.Referrer))]
public class DashboardController(
    IAcademyManagementService management,
    IWalletService wallet) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;
    private readonly IWalletService _wallet = wallet;

    public async Task<IActionResult> Index(CancellationToken ct)
        => View(await _management.GetReferrerOverviewAsync(CurrentUserId, ct));

    public async Task<IActionResult> Students(CancellationToken ct)
        => View(await _management.GetReferrerOverviewAsync(CurrentUserId, ct));

    public async Task<IActionResult> Commissions(CancellationToken ct)
        => View(await _management.GetReferrerOverviewAsync(CurrentUserId, ct));

    [HttpGet]
    public async Task<IActionResult> Wallet(CancellationToken ct)
        => View(await _wallet.GetWalletOverviewAsync(CurrentUserId, UserRole.Referrer, ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitWithdrawal([FromBody] SubmitWithdrawalRequestDto req, CancellationToken ct)
    {
        var res = await _wallet.SubmitWithdrawalRequestAsync(CurrentUserId, UserRole.Referrer, req, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelWithdrawal([FromBody] IdDto req, CancellationToken ct)
    {
        var res = await _wallet.CancelWithdrawalRequestAsync(CurrentUserId, req.Id, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    public sealed record IdDto(int Id);
}
