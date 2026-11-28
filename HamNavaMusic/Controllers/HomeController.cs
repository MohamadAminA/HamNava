using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

/// <summary>
/// Minimal controller responsible solely for serving the static Hamnava homepage.
/// </summary>
public class HomeController : Controller
{
    [HttpGet("/")]
    public IActionResult Index()
    {
        return View();
    }
}
