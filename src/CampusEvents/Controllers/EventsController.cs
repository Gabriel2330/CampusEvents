using System.Globalization;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Services;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

public class EventsController(
    ApplicationDbContext db,
    TimeProvider timeProvider,
    ILogger<EventsController> logger,
    UserManager<ApplicationUser> userManager) : Controller
{
    private const int DefaultPageSize = 10;
    private static readonly IReadOnlyList<int> AllowedPageSizes = Array.AsReadOnly(new[] { 10, 25, 50 });

    [HttpGet]
    public async Task<IActionResult> Index(
        [FromQuery] string? search = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] string? page = null,
        [FromQuery] string? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var selectedPageSize = DefaultPageSize;
        if (pageSize is not null || Request?.Query.ContainsKey(nameof(pageSize)) == true)
        {
            if (!int.TryParse(pageSize, NumberStyles.None, CultureInfo.InvariantCulture, out selectedPageSize) ||
                !AllowedPageSizes.Contains(selectedPageSize) || Request?.Query[nameof(pageSize)].Count > 1)
            {
                var error = View("BadRequest", new ErrorPageViewModel
                {
                    Message = $"Choose a page size of {string.Join(", ", AllowedPageSizes)}."
                });
                error.StatusCode = StatusCodes.Status400BadRequest;
                return error;
            }
        }

        search = search?.Trim();
        var filteredEvents = UpcomingPublishedEvents();

        if (!string.IsNullOrEmpty(search))
        {
            filteredEvents = filteredEvents.Where(campusEvent =>
                campusEvent.Title.Contains(search) || campusEvent.Location.Contains(search));
        }

        if (categoryId.HasValue)
        {
            filteredEvents = filteredEvents.Where(campusEvent => campusEvent.CategoryId == categoryId.Value);
        }

        var totalResults = await filteredEvents.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalResults / (double)selectedPageSize);
        var requestedPage = int.TryParse(page, out var parsedPage) ? parsedPage : 1;
        var currentPage = Math.Clamp(requestedPage, 1, Math.Max(1, totalPages));
        var offset = (currentPage - 1) * selectedPageSize;

        var query = filteredEvents
            .OrderBy(campusEvent => campusEvent.StartDateTime)
            .ThenBy(campusEvent => campusEvent.Id)
            .Skip(offset)
            .Take(selectedPageSize);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Upcoming events query:{NewLine}{Sql}", Environment.NewLine, query.ToQueryString());
        }

        var events = await query.ToListAsync(cancellationToken);
        var categories = await db.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .ToListAsync(cancellationToken);

        return View(new EventSearchViewModel
        {
            Events = events,
            Categories = categories,
            Search = search,
            CategoryId = categoryId,
            PageSize = selectedPageSize,
            AllowedPageSizes = AllowedPageSizes,
            TotalResults = totalResults,
            CurrentPage = currentPage,
            TotalPages = totalPages,
            FirstResult = events.Count == 0 ? 0 : offset + 1,
            LastResult = events.Count == 0 ? 0 : offset + events.Count
        });
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Manage(CancellationToken cancellationToken)
    {
        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        var events = await db.Events
            .AsNoTracking()
            .Include(campusEvent => campusEvent.Category)
            .Where(campusEvent => campusEvent.OrganizerId == organizer.Id)
            .OrderBy(campusEvent => campusEvent.StartDateTime)
            .ThenBy(campusEvent => campusEvent.Id)
            .ToListAsync(cancellationToken);

        return View(events);
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Registrations([FromRoute] int id, CancellationToken cancellationToken = default)
    {
        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        var isAdministrator = User.IsInRole(RoleNames.Administrator);
        var model = await db.Events
            .AsNoTracking()
            .Where(campusEvent => campusEvent.Id == id &&
                (campusEvent.OrganizerId == organizer.Id || isAdministrator))
            .Select(campusEvent => new OrganizerRegistrationViewModel(
                campusEvent.Id,
                campusEvent.Title,
                campusEvent.Capacity,
                campusEvent.Registrations
                    .OrderBy(row => row.CreatedAt)
                    .ThenBy(row => row.Id)
                    .Select(row => new OrganizerRegistrationParticipantViewModel(
                        row.User.DisplayName, row.User.Email ?? string.Empty, row.CreatedAt))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

        if (model is null)
        {
            logger.LogInformation("Security action {Action} by {ActorId} on Event/{TargetId}: {Outcome}; trace {TraceId}; at {OccurredAtUtc}",
                "RosterRead", organizer.Id, id, "NotFoundOrOutOfScope", HttpContext.TraceIdentifier, timeProvider.GetUtcNow());
            return EventNotFound();
        }

        logger.LogInformation("Security action {Action} by {ActorId} on Event/{TargetId}: {Outcome}; trace {TraceId}; at {OccurredAtUtc}",
            "RosterRead", organizer.Id, id, "Succeeded", HttpContext.TraceIdentifier, timeProvider.GetUtcNow());
        return View(model);
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var model = new EventInputModel();
        await PopulateCategoryOptionsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(EventInputModel model, CancellationToken cancellationToken)
    {
        await ValidateCategoryAsync(model, cancellationToken);
        if (!ModelState.IsValid)
        {
            await PopulateCategoryOptionsAsync(model, cancellationToken);
            return View(model);
        }

        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        db.Events.Add(new Event
        {
            Title = model.Title.Trim(),
            Description = model.Description.Trim(),
            CategoryId = model.CategoryId!.Value,
            Location = model.Location.Trim(),
            StartDateTime = model.StartDateTime!.Value,
            EndDateTime = model.EndDateTime!.Value,
            Capacity = model.Capacity!.Value,
            OrganizerId = organizer.Id,
            Status = EventStatus.Draft,
            CreatedAt = timeProvider.GetLocalNow().DateTime
        });
        await db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Edit([FromRoute] int id, CancellationToken cancellationToken)
    {
        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        var campusEvent = await db.Events
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id && candidate.OrganizerId == organizer.Id,
                cancellationToken);
        if (campusEvent is null)
        {
            return EventNotFound();
        }

        if (campusEvent.Status == EventStatus.Cancelled)
        {
            return RejectCancelledEdit();
        }

        if (campusEvent.Status is not (EventStatus.Draft or EventStatus.Published))
        {
            return EventNotFound();
        }

        var model = new EventInputModel
        {
            Title = campusEvent.Title,
            Description = campusEvent.Description,
            CategoryId = campusEvent.CategoryId,
            Location = campusEvent.Location,
            StartDateTime = campusEvent.StartDateTime,
            EndDateTime = campusEvent.EndDateTime,
            Capacity = campusEvent.Capacity
        };
        await PopulateCategoryOptionsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int id, EventInputModel model, CancellationToken cancellationToken)
    {
        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var campusEvent = await FindOwnedEventForUpdateAsync(id, organizer.Id, cancellationToken);
        if (campusEvent is null)
        {
            return EventNotFound();
        }

        if (campusEvent.Status == EventStatus.Cancelled)
        {
            return RejectCancelledEdit();
        }

        if (campusEvent.Status is not (EventStatus.Draft or EventStatus.Published))
        {
            return EventNotFound();
        }

        await ValidateCategoryAsync(model, cancellationToken);
        if (campusEvent.Status == EventStatus.Published && model.Capacity is int capacity)
        {
            var count = await db.Registrations.CountAsync(row => row.EventId == id, cancellationToken);
            if (capacity < count)
                ModelState.AddModelError(nameof(model.Capacity),
                    $"Capacity cannot be lower than the current registration count ({count}).");
        }
        if (!ModelState.IsValid)
        {
            await transaction.RollbackAsync(cancellationToken);
            await PopulateCategoryOptionsAsync(model, cancellationToken);
            return View(model);
        }

        campusEvent.Title = model.Title.Trim();
        campusEvent.Description = model.Description.Trim();
        campusEvent.CategoryId = model.CategoryId!.Value;
        campusEvent.Location = model.Location.Trim();
        campusEvent.StartDateTime = model.StartDateTime!.Value;
        campusEvent.EndDateTime = model.EndDateTime!.Value;
        campusEvent.Capacity = model.Capacity!.Value;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        TempData["StatusMessage"] = "Event updated successfully.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish([FromRoute] int id, CancellationToken cancellationToken)
    {
        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var campusEvent = await FindOwnedEventForUpdateAsync(id, organizer.Id, cancellationToken);
        if (campusEvent is null)
        {
            return EventNotFound();
        }

        if (campusEvent.Status != EventStatus.Draft)
        {
            TempData["ErrorMessage"] = "Only draft events can be published.";
            return RedirectToAction(nameof(Manage));
        }

        var now = timeProvider.GetLocalNow().DateTime;
        if (campusEvent.StartDateTime <= now)
        {
            TempData["ErrorMessage"] = "The event must start in the future to be published.";
            return RedirectToAction(nameof(Manage));
        }

        campusEvent.Status = EventStatus.Published;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        TempData["StatusMessage"] = "Event published successfully.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel([FromRoute] int id, CancellationToken cancellationToken)
    {
        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var campusEvent = await FindOwnedEventForUpdateAsync(id, organizer.Id, cancellationToken);
        if (campusEvent is null)
        {
            return EventNotFound();
        }

        if (campusEvent.Status != EventStatus.Published)
        {
            TempData["ErrorMessage"] = "Only published events can be cancelled.";
            return RedirectToAction(nameof(Manage));
        }

        var now = timeProvider.GetLocalNow().DateTime;
        if (campusEvent.StartDateTime <= now)
        {
            TempData["ErrorMessage"] = "The event must start in the future to be cancelled.";
            return RedirectToAction(nameof(Manage));
        }

        campusEvent.Status = EventStatus.Cancelled;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        TempData["StatusMessage"] = "Event cancelled successfully.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Organizer)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        var draft = await OwnedDraft(id, organizer.Id)
            .AsNoTracking()
            .Include(campusEvent => campusEvent.Category)
            .SingleOrDefaultAsync(cancellationToken);

        return draft is null ? EventNotFound() : View(draft);
    }

    [HttpGet("Events/DeleteConfirmed/{id:int}")]
    public IActionResult RejectDeleteConfirmationGet()
    {
        Response.Headers.Allow = "POST";
        return StatusCode(StatusCodes.Status405MethodNotAllowed);
    }

    [HttpPost("Events/DeleteConfirmed/{id:int}")]
    [Authorize(Roles = RoleNames.Organizer)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed([FromRoute] int id, CancellationToken cancellationToken)
    {
        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var campusEvent = await FindOwnedEventForUpdateAsync(id, organizer.Id, cancellationToken);
        if (campusEvent is null)
        {
            return EventNotFound();
        }

        if (campusEvent.Status != EventStatus.Draft)
        {
            TempData["ErrorMessage"] = "Only draft events can be deleted.";
            return RedirectToAction(nameof(Manage));
        }

        if (await db.Registrations.AnyAsync(row => row.EventId == id, cancellationToken))
        {
            TempData["ErrorMessage"] = "This Draft Event cannot be deleted while current Registrations exist.";
            return RedirectToAction(nameof(Manage));
        }

        db.Events.Remove(campusEvent);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        TempData["StatusMessage"] = "Draft event permanently deleted.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken = default)
    {
        var campusEvent = await db.Events
            .AsNoTracking()
            .Include(campusEvent => campusEvent.Category)
            .Include(campusEvent => campusEvent.Organizer)
            .SingleOrDefaultAsync(campusEvent => campusEvent.Id == id &&
                (campusEvent.Status == EventStatus.Published || campusEvent.Status == EventStatus.Cancelled),
                cancellationToken);

        if (campusEvent is null)
            return EventNotFound();

        var registrations = db.Registrations.Where(row => row.EventId == id);
        var count = await registrations.CountAsync(cancellationToken);
        var userId = User?.Identity?.IsAuthenticated == true ? userManager.GetUserId(User) : null;
        var registered = userId is not null &&
            await registrations.AnyAsync(row => row.UserId == userId, cancellationToken);
        return View(new EventDetailsViewModel(campusEvent, count, Math.Max(0, campusEvent.Capacity - count), registered));
    }

    private NotFoundResult EventNotFound() => NotFound();

    private IActionResult RejectCancelledEdit()
    {
        TempData["ErrorMessage"] = "Cancelled events cannot be edited.";
        return RedirectToAction(nameof(Manage));
    }

    // The caller holds a transaction so the event stays eligible through the write.
    private async Task<Event?> FindOwnedEventForUpdateAsync(int id, string organizerId, CancellationToken cancellationToken)
    {
        var campusEvent = await EventWriteLock.LoadAsync(db, id, cancellationToken);
        return campusEvent?.OrganizerId == organizerId ? campusEvent : null;
    }

    private IQueryable<Event> OwnedDraft(int id, string organizerId) =>
        db.Events.Where(campusEvent => campusEvent.Id == id &&
            campusEvent.OrganizerId == organizerId && campusEvent.Status == EventStatus.Draft);

    private async Task PopulateCategoryOptionsAsync(EventInputModel model, CancellationToken cancellationToken)
    {
        var categories = await db.Categories.AsNoTracking()
            .OrderBy(category => category.Name)
            .ThenBy(category => category.Id)
            .Select(category => new { category.Id, category.Name })
            .ToListAsync(cancellationToken);

        model.CategoryOptions = categories.Select(category => new SelectListItem(
            category.Name, category.Id.ToString(CultureInfo.InvariantCulture))).ToArray();
    }

    private async Task ValidateCategoryAsync(EventInputModel model, CancellationToken cancellationToken)
    {
        if (model.CategoryId is > 0 and var id &&
            !await db.Categories.AnyAsync(category => category.Id == id, cancellationToken))
        {
            ModelState.AddModelError(nameof(EventInputModel.CategoryId), "Select an existing category.");
        }
    }

    private IQueryable<Event> UpcomingPublishedEvents()
    {
        var now = timeProvider.GetLocalNow().DateTime;
        return db.Events
            .AsNoTracking()
            .Include(campusEvent => campusEvent.Category)
            .Where(campusEvent => campusEvent.Status == EventStatus.Published && campusEvent.StartDateTime > now);
    }
}
