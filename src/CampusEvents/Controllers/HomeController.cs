using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using CampusEvents.Models;
using Microsoft.AspNetCore.Diagnostics;

namespace CampusEvents.Controllers;

public class HomeController(ILogger<HomeController> logger) : Controller
{
    public IActionResult Index()
    {
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        var reference = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        if (HttpContext.Features.Get<IExceptionHandlerFeature>() is { } fault)
        {
            logger.LogError("Unexpected application fault {FaultType}; trace {TraceId}",
                fault.Error.GetType().Name, reference);
        }
        return View(new ErrorViewModel { RequestId = reference });
    }
}
