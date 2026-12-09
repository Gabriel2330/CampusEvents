using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

[Authorize]
public class RegistrationsController(
    ApplicationDbContext db, UserManager<ApplicationUser> users, RegistrationService service, TimeProvider clock) : Controller
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register([FromRoute] int id, CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(User);
        if (user is null)
            return Challenge();

        switch (await service.TryRegisterAsync(user.Id, id, cancellationToken))
        {
            case RegistrationAttemptStatus.Success:
                TempData["StatusMessage"] = "Registration confirmed.";
                break;
            case RegistrationAttemptStatus.Duplicate:
                TempData["ErrorMessage"] = "You are already registered for this Event.";
                break;
            case RegistrationAttemptStatus.Full:
                TempData["ErrorMessage"] = "No places are currently available.";
                break;
            case RegistrationAttemptStatus.Unavailable:
                TempData["ErrorMessage"] = "Registration is unavailable for this Event.";
                return RedirectToAction("Index", "Events");
            default:
                return NotFound();
        }

        return RedirectToAction("Details", "Events", new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(User);
        if (user is null)
            return Challenge();

        return View(await db.Registrations.AsNoTracking()
            .Include(row => row.Event).ThenInclude(item => item.Category)
            .Where(row => row.UserId == user.Id)
            .OrderBy(row => row.Event.StartDateTime).ThenBy(row => row.Id)
            .ToListAsync(cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel([FromRoute] int id, CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(User);
        if (user is null)
            return Challenge();

        var registration = await db.Registrations.AsNoTracking()
            .Where(row => row.Id == id && row.UserId == user.Id)
            .Select(row => new { row.Event.StartDateTime })
            .SingleOrDefaultAsync(cancellationToken);
        if (registration is null)
            return NotFound();

        var now = clock.GetLocalNow().DateTime;
        if (registration.StartDateTime <= now)
        {
            TempData["ErrorMessage"] = "A Registration can be cancelled only before the Event begins.";
            return RedirectToAction(nameof(Mine));
        }

        var deleted = await db.Registrations
            .Where(row => row.Id == id && row.UserId == user.Id && row.Event.StartDateTime > now)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
            return NotFound();

        TempData["StatusMessage"] = "Your Registration was cancelled and the place is available again.";
        return RedirectToAction(nameof(Mine));
    }
}
