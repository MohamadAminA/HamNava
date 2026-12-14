using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class ReportsController(
    IAdminReportsService reports,
    IJalaliDateService jalali) : BaseDashboardController
{
    private readonly IAdminReportsService _reports = reports;
    private readonly IJalaliDateService _jalali = jalali;

    [HttpGet]
    public IActionResult Index()
    {
        var today = _jalali.TodayIran();
        var fromDefault = today.AddDays(-29);
        ViewBag.DefaultFromJalali = _jalali.FormatJalaliDate(fromDefault, persianDigits: false);
        ViewBag.DefaultToJalali = _jalali.FormatJalaliDate(today, persianDigits: false);
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Data(
        string? from,
        string? to,
        string? granularity,
        CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var toDate = _jalali.TryParseJalali(to, out var parsedTo) ? parsedTo : today;
        var fromDate = _jalali.TryParseJalali(from, out var parsedFrom) ? parsedFrom : toDate.AddDays(-29);

        if (fromDate > toDate)
            (fromDate, toDate) = (toDate, fromDate);

        var gran = (granularity ?? "daily").Trim().ToLowerInvariant() switch
        {
            "weekly" => ReportGranularity.Weekly,
            "monthly" => ReportGranularity.Monthly,
            _ => ReportGranularity.Daily
        };

        var result = await _reports.GetReportsAsync(fromDate, toDate, gran, ct);
        return Json(result);
    }
}
