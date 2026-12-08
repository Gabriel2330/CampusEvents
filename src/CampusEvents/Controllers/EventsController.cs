using System.Globalization;
using CampusEvents.Data;
using CampusEvents.Models;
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

        var model = await OwnedDraft(id, organizer.Id)
            .AsNoTracking()
            .Select(campusEvent => new EventInputModel
            {
                Title = campusEvent.Title,
                Description = campusEvent.Description,
                CategoryId = campusEvent.CategoryId,
                Location = campusEvent.Location,
                StartDateTime = campusEvent.StartDateTime,
                EndDateTime = campusEvent.EndDateTime,
                Capacity = campusEvent.Capacity
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (model is null)
        {
            return EventNotFound();
        }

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

        var draft = OwnedDraft(id, organizer.Id);
        if (!await draft.AnyAsync(cancellationToken))
        {
            return EventNotFound();
        }

        await ValidateCategoryAsync(model, cancellationToken);
        if (!ModelState.IsValid)
        {
            await PopulateCategoryOptionsAsync(model, cancellationToken);
            return View(model);
        }

        // Keep ownership and Draft status in the SQL update predicate as well as the eligibility check.
        var updated = await draft.ExecuteUpdateAsync(setters => setters
            .SetProperty(campusEvent => campusEvent.Title, model.Title.Trim())
            .SetProperty(campusEvent => campusEvent.Description, model.Description.Trim())
            .SetProperty(campusEvent => campusEvent.CategoryId, model.CategoryId!.Value)
            .SetProperty(campusEvent => campusEvent.Location, model.Location.Trim())
            .SetProperty(campusEvent => campusEvent.StartDateTime, model.StartDateTime!.Value)
            .SetProperty(campusEvent => campusEvent.EndDateTime, model.EndDateTime!.Value)
            .SetProperty(campusEvent => campusEvent.Capacity, model.Capacity!.Value), cancellationToken);

        return updated == 0 ? EventNotFound() : RedirectToAction(nameof(Manage));
    }

    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken = default)
    {
        var campusEvent = await UpcomingPublishedEvents()
            .Include(campusEvent => campusEvent.Organizer)
            .SingleOrDefaultAsync(campusEvent => campusEvent.Id == id, cancellationToken);

        return campusEvent is null ? EventNotFound() : View(campusEvent);
    }

    private NotFoundResult EventNotFound() => NotFound();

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
