using CampusEvents.Models;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

[Authorize(Roles = RoleNames.Administrator)]
public class AdminUsersController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<AdminUsersController> _logger;
    private readonly TimeProvider _clock;

    public AdminUsersController(UserManager<ApplicationUser> userManager,
        ILogger<AdminUsersController> logger, TimeProvider clock)
    {
        _userManager = userManager;
        _logger = logger;
        _clock = clock;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var users = await _userManager.Users.AsNoTracking().OrderBy(user => user.Email).ThenBy(user => user.Id)
            .Select(user => new { user.Id, user.DisplayName, user.Email }).ToListAsync();

        var organizers = await _userManager.GetUsersInRoleAsync(RoleNames.Organizer);

        var organizerIds = organizers.Select(user => user.Id).ToHashSet();

        var model = users.Select(user => new AdminUserViewModel
                {
                    Id = user.Id, DisplayName = user.DisplayName, Email = user.Email ?? string.Empty,
                    IsOrganizer = organizerIds.Contains(user.Id)
                }).ToList();

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GrantOrganizer([FromRoute] string? id)
    {
        var user = id is null ? null : await _userManager.FindByIdAsync(id);

        if (user is null)
        {
            LogRoleChange("OrganizerGrant", null, "NotFound");
            return NotFound();
        }

        if (await _userManager.IsInRoleAsync(user, RoleNames.Organizer))
        {
            LogRoleChange("OrganizerGrant", user.Id, "AlreadyAssigned");
            TempData["ErrorMessage"] = "This user already has Organizer access.";

            return RedirectToAction(nameof(Index));
        }

        var result = await _userManager.AddToRoleAsync(user, RoleNames.Organizer);

        if (!result.Succeeded)
        {
            LogRoleChange("OrganizerGrant", user.Id, "Rejected");
            TempData["ErrorMessage"] = "Organizer access could not be granted.";

            return RedirectToAction(nameof(Index));
        }

        LogRoleChange("OrganizerGrant", user.Id, "Succeeded");
        TempData["StatusMessage"] = $"Organizer access was granted to {user.DisplayName}.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveOrganizer([FromRoute] string? id)
    {
        var user = id is null ? null : await _userManager.FindByIdAsync(id);

        if (user is null)
        {
            LogRoleChange("OrganizerRemove", null, "NotFound");
            return NotFound();
        }

        if (!await _userManager.IsInRoleAsync(user, RoleNames.Organizer))
        {
            LogRoleChange("OrganizerRemove", user.Id, "NotAssigned");
            TempData["ErrorMessage"] = "This user does not currently have Organizer access.";

            return RedirectToAction(nameof(Index));
        }

        var result = await _userManager.RemoveFromRoleAsync(user, RoleNames.Organizer);

        if (!result.Succeeded)
        {
            LogRoleChange("OrganizerRemove", user.Id, "Rejected");
            TempData["ErrorMessage"] = "Organizer access could not be removed.";

            return RedirectToAction(nameof(Index));
        }

        LogRoleChange("OrganizerRemove", user.Id, "Succeeded");
        TempData["StatusMessage"] = $"Organizer access was removed from {user.DisplayName}.";

        return RedirectToAction(nameof(Index));
    }

    private void LogRoleChange(string action, string? targetId, string outcome)
    {
        _logger.LogInformation("Security action {Action} by {ActorId} on User/{TargetId}: {Outcome}; trace {TraceId}; at {OccurredAtUtc}",
            action, _userManager.GetUserId(User), targetId, outcome, HttpContext.TraceIdentifier, _clock.GetUtcNow());
    }
}
