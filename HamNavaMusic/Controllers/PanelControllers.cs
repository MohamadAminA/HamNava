using HamNavaMusic.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

[Authorize(Roles = nameof(UserRole.Student))]
public class StudentController : Controller
{
    public IActionResult Index() => View();
}

[Authorize(Roles = nameof(UserRole.Teacher))]
public class TeacherController : Controller
{
    public IActionResult Index() => View();
}

[Authorize(Roles = nameof(UserRole.Admin))]
public class AdminController : Controller
{
    public IActionResult Index() => View();
}
