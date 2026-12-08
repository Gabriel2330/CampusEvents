using System.Globalization;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

public class EventsController(
    ApplicationDbContext db,
    TimeProvider timeProvider,
    ILogger<EventsController> logger) : Controller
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

    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken = default)
    {
        var campusEvent = await UpcomingPublishedEvents()
            .Include(campusEvent => campusEvent.Organizer)
            .SingleOrDefaultAsync(campusEvent => campusEvent.Id == id, cancellationToken);

        return campusEvent is null ? NotFound() : View(campusEvent);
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
