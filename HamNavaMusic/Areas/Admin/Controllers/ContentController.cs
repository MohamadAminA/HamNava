using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class ContentController(
    IPublicContentService content,
    IWebHostEnvironment env) : BaseDashboardController
{
    private readonly IPublicContentService _content = content;
    private readonly IWebHostEnvironment _env = env;

    [HttpGet]
    public async Task<IActionResult> Index(string tab = "items", PublicContentSectionType? section = null, CancellationToken ct = default)
    {
        ViewBag.ActiveTab = tab;
        ViewBag.SelectedSection = section;
        ViewBag.SiteSetting = await _content.GetSiteSettingAsync(ct);
        ViewBag.Items = await _content.GetContentItemsAsync(section, false, ct);
        ViewBag.ContactMessages = await _content.GetContactMessagesAsync(ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSiteSettings(PublicSiteSetting model, IFormFile? heroBgFile, CancellationToken ct)
    {
        if (heroBgFile is not null && heroBgFile.Length > 0)
        {
            await using var stream = heroBgFile.OpenReadStream();
            var up = await _content.UploadPublicMediaAsync(stream, heroBgFile.FileName, heroBgFile.Length, _env.WebRootPath, "cms", isVideo: false, ct);
            if (!up.Success)
            {
                TempData["ErrorMessage"] = up.Message;
                return RedirectToAction(nameof(Index), new { tab = "settings" });
            }
            model.HeroBackgroundImagePath = up.RelativePath!;
        }

        var res = await _content.UpdateSiteSettingAsync(CurrentUserId, model, ct);
        if (res.Success) TempData["SuccessMessage"] = res.Message;
        else TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index), new { tab = "settings" });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(130 * 1024 * 1024)]
    public async Task<IActionResult> SaveItem(
        int? id,
        PublicContentSectionType sectionType,
        string title,
        string? subtitle,
        string? description,
        string? badgeText,
        string? imagePath,
        string? videoPath,
        string? altText,
        string? linkUrl,
        string? category,
        int displayOrder,
        bool isVisible,
        IFormFile? imageFile,
        IFormFile? videoFile,
        CancellationToken ct)
    {
        var finalImagePath = imagePath;
        var finalVideoPath = videoPath;

        if (imageFile is not null && imageFile.Length > 0)
        {
            await using var s = imageFile.OpenReadStream();
            var up = await _content.UploadPublicMediaAsync(s, imageFile.FileName, imageFile.Length, _env.WebRootPath, "cms", isVideo: false, ct);
            if (!up.Success)
            {
                TempData["ErrorMessage"] = up.Message;
                return RedirectToAction(nameof(Index), new { tab = "items" });
            }
            finalImagePath = up.RelativePath;
        }

        if (videoFile is not null && videoFile.Length > 0)
        {
            await using var s = videoFile.OpenReadStream();
            var up = await _content.UploadPublicMediaAsync(s, videoFile.FileName, videoFile.Length, _env.WebRootPath, "cms-video", isVideo: true, ct);
            if (!up.Success)
            {
                TempData["ErrorMessage"] = up.Message;
                return RedirectToAction(nameof(Index), new { tab = "items" });
            }
            finalVideoPath = up.RelativePath;
        }

        var res = await _content.SaveContentItemAsync(CurrentUserId, new SavePublicContentItemRequestDto(
            id, sectionType, title, subtitle, description, badgeText,
            finalImagePath, finalVideoPath, altText, linkUrl, category, displayOrder, isVisible), ct);

        if (res.Success) TempData["SuccessMessage"] = res.Message;
        else TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index), new { tab = "items", section = sectionType });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleVisibility([FromBody] ItemIdDto req, CancellationToken ct)
    {
        var res = await _content.ToggleContentVisibilityAsync(CurrentUserId, req.Id, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MoveOrder([FromBody] MoveOrderDto req, CancellationToken ct)
    {
        var res = await _content.MoveContentOrderAsync(CurrentUserId, req.Id, req.Delta, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteItem([FromBody] ItemIdDto req, CancellationToken ct)
    {
        var res = await _content.DeleteContentItemAsync(CurrentUserId, req.Id, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleMessageReviewed([FromBody] ItemIdDto req, CancellationToken ct)
    {
        var res = await _content.MarkContactMessageReviewedAsync(CurrentUserId, req.Id, ct);
        return res.Success ? Ok(new { success = true, message = res.Message }) : BadRequest(new { success = false, message = res.Message });
    }

    public record ItemIdDto(int Id);
    public record MoveOrderDto(int Id, int Delta);
}
