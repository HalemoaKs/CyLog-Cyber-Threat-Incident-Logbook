using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

// Serves the Razor views in Views/Pages. Each page then loads its data
// from the /api endpoints with JavaScript (wwwroot/js). The real access
// checks (401/403) are done by the API controllers on the server.
public class PagesController : Controller
{
    [HttpGet("/")]
    public IActionResult Home()
    {
        return View();
    }

    [HttpGet("/login")]
    public IActionResult Login()
    {
        return View();
    }

    [HttpGet("/dashboard")]
    public IActionResult Dashboard()
    {
        return View();
    }

    [HttpGet("/incidents")]
    public IActionResult Incidents()
    {
        return View();
    }

    [HttpGet("/incidents/new")]
    public IActionResult NewIncident()
    {
        return View();
    }

    [HttpGet("/incidents/{id:int}")]
    public IActionResult IncidentDetails(int id)
    {
        return View(id);
    }

    [HttpGet("/notifications")]
    public IActionResult Notifications()
    {
        return View();
    }

    [HttpGet("/phishing")]
    public IActionResult Phishing()
    {
        return View();
    }

    [HttpGet("/users")]
    public IActionResult Users()
    {
        return View();
    }

    [HttpGet("/settings")]
    public IActionResult Settings()
    {
        return View();
    }
}
