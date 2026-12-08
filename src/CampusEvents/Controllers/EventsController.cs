using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

public class EventsController(
    ApplicationDbContext db,
    TimeProvider timeProvider,
    ILogger<EventsController> logger) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        var query = UpcomingPublishedEvents()
            .OrderBy(campusEvent => campusEvent.StartDateTime)
            .ThenBy(campusEvent => campusEvent.Id);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Upcoming events query:{NewLine}{Sql}", Environment.NewLine, query.ToQueryString());
        }

        var events = await query.ToListAsync(cancellationToken);
        return View(events);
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
