using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class RentalsController(
    IRentalService rentals,
    IAcademyManagementService management,
    IPublicContentService content,
    IWebHostEnvironment env) : BaseDashboardController
{
    private readonly IRentalService _rentals = rentals;
    private readonly IAcademyManagementService _management = management;
    private readonly IPublicContentService _content = content;
    private readonly IWebHostEnvironment _env = env;

    [HttpGet]
    public async Task<IActionResult> Index(string tab = "inventory", RentalRequestStatus? status = null, CancellationToken ct = default)
    {
        ViewBag.ActiveTab = tab;
        ViewBag.StatusFilter = status;
        ViewBag.Catalog = await _rentals.GetRentalCatalogAsync(false, null, null, ct);
        ViewBag.Rentals = await _rentals.GetRentalsAsync(CurrentUserId, UserRole.Admin, status, ct);
        ViewBag.Instruments = await _management.GetInstrumentsAsync(ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveInstrument(
        int? id,
        int? instrumentId,
        string title,
        string? brandModel,
        string? description,
        string? imagePath,
        decimal dailyRate,
        decimal monthlyRate,
        decimal depositAmount,
        int minRentalDays,
        int maxRentalDays,
        string? conditionsText,
        bool isActive,
        IFormFile? imageFile,
        CancellationToken ct)
    {
        var finalImagePath = imagePath;
        if (imageFile is not null && imageFile.Length > 0)
        {
            await using var s = imageFile.OpenReadStream();
            var up = await _content.UploadPublicMediaAsync(s, imageFile.FileName, imageFile.Length, _env.WebRootPath, "rentals", isVideo: false, ct);
            if (!up.Success)
            {
                TempData["ErrorMessage"] = up.Message;
                return RedirectToAction(nameof(Index), new { tab = "inventory" });
            }
            finalImagePath = up.RelativePath;
        }

        var res = await _rentals.SaveRentalInstrumentAsync(CurrentUserId, new SaveRentalInstrumentRequestDto(
            id, instrumentId, title, brandModel, description, finalImagePath,
            dailyRate, monthlyRate, depositAmount, minRentalDays, maxRentalDays, conditionsText, isActive), ct);

        if (res.Success) TempData["SuccessMessage"] = res.Message;
        else TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index), new { tab = "inventory" });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveUnit([FromBody] SaveRentalUnitRequestDto req, CancellationToken ct)
    {
        var res = await _rentals.SaveRentalUnitAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProcessRental([FromBody] ReviewRentalRequestDto req, CancellationToken ct)
    {
        var res = await _rentals.ProcessRentalActionAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }
}
