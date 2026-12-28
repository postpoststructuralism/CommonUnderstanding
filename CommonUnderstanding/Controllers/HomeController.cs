using System.Diagnostics;
using CommonUnderstanding.Authentication;
using Microsoft.AspNetCore.Mvc;
using CommonUnderstanding.Models;

namespace CommonUnderstanding.Controllers;

public class HomeController : Controller
{
    [RenderAsGuestWhileSqlResumes]
    public IActionResult Index()
    {
        ViewBag.IsHomePage = true;  // Hide sidebar when served as homepage
        return View("~/Views/UnderstandingGraph/Index.cshtml");
    }

    public IActionResult Privacy()
    {
        return View();
    }

    public IActionResult Components()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
