using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

public abstract class BaseDashboardController : Controller
{
    protected int CurrentUserId
        => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
}
