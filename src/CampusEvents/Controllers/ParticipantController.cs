using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusEvents.Controllers;

[Authorize]
public class ParticipantController : Controller
{
    [HttpGet]
    public IActionResult Index() => View();
}
