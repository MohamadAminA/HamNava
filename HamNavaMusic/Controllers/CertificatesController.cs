using HamNavaMusic.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

public class CertificatesController(ICertificateService certificates) : Controller
{
    private readonly ICertificateService _certificates = certificates;

    [HttpGet("/Certificates/Verify")]
    public async Task<IActionResult> Verify(string? code = null, CancellationToken ct = default)
    {
        ViewBag.QueryCode = code;
        var result = string.IsNullOrWhiteSpace(code)
            ? null
            : await _certificates.VerifyByCodeAsync(code, ct);
        return View(result);
    }
}
