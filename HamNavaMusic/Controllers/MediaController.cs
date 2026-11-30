using System.Security.Claims;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

[Authorize]
public class MediaController(
    IEducationalMediaService mediaService,
    IWebHostEnvironment env) : Controller
{
    private readonly IEducationalMediaService _media = mediaService;
    private readonly IWebHostEnvironment _env = env;

    [HttpGet("/Media/Educational/{id:int}")]
    public async Task<IActionResult> Educational(int id, CancellationToken ct)
    {
        var userId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : 0;
        var roleStr = User.FindFirstValue(ClaimTypes.Role);
        if (userId <= 0 || !Enum.TryParse<UserRole>(roleStr, out var role))
            return Unauthorized();

        var access = await _media.AuthorizeFileAccessAsync(id, userId, role, _env.ContentRootPath, ct);
        if (!access.Authorized || string.IsNullOrWhiteSpace(access.PhysicalPath))
            return Forbid();

        return PhysicalFile(access.PhysicalPath, access.ContentType ?? "application/octet-stream", enableRangeProcessing: true);
    }
}
