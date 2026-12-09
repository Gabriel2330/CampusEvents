using System.Globalization;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Services;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

[Authorize(Roles = RoleNames.Administrator)]
public class AdminController : Controller
{
    private const int DefaultPageSize = 10;
    private static readonly int[] AllowedPageSizes = { 10, 25, 50 };
    private readonly ApplicationDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AdminController> _logger;

    public AdminController(ApplicationDbContext context, TimeProvider timeProvider, ILogger<AdminController> logger)
    {
        _context = context;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Index() => View();

    [HttpGet]
    public async Task<IActionResult> Events([FromQuery] int? page, [FromQuery] string? pageSize,
        CancellationToken cancellationToken)
    {
        var selectedPageSize = DefaultPageSize;
        if (Request.Query.ContainsKey(nameof(pageSize)) &&
            (!int.TryParse(pageSize, NumberStyles.None, CultureInfo.InvariantCulture, out selectedPageSize) ||
                !AllowedPageSizes.Contains(selectedPageSize) || Request.Query[nameof(pageSize)].Count != 1))
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View("BadRequest", new ErrorPageViewModel
            {
                Message = "Choose a page size of 10, 25, or 50.",
                ReturnController = "Admin",
                ReturnAction = nameof(Events),
                ReturnLabel = "Return to Administrator Event Oversight"
            });
        }

        var query = _context.Events.AsNoTracking();
        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)selectedPageSize);
        var currentPage = Math.Clamp(page.GetValueOrDefault(1), 1, Math.Max(1, totalPages));
        var offset = (currentPage - 1) * selectedPageSize;

        var events = await query
            .OrderBy(item => item.StartDateTime)
            .ThenBy(item => item.Id)
            .Skip(offset)
            .Take(selectedPageSize)
            .Select(item => new AdminEventRow(item.Id, item.Title, item.Organizer.DisplayName,
                item.Category.Name, item.Status, item.Location, item.StartDateTime, item.Registrations.Count))
            .ToListAsync(cancellationToken);

        return View(new AdminEventsViewModel(events, totalCount, currentPage, selectedPageSize, totalPages, AllowedPageSizes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelEvent([FromRoute] int id, [FromQuery] int? page,
        [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        // Navigation state is untrusted and never influences cancellation authorization.
        var returnPage = Math.Max(1, page.GetValueOrDefault(1));
        var returnPageSize = pageSize.HasValue && AllowedPageSizes.Contains(pageSize.Value)
            ? pageSize.Value : DefaultPageSize;
        var returnRoute = new { page = returnPage, pageSize = returnPageSize };

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var eventItem = await EventWriteLock.LoadAsync(_context, id, cancellationToken);
        if (eventItem is null)
        {
            return NotFound();
        }

        if (eventItem.Status != EventStatus.Published)
        {
            TempData["ErrorMessage"] = "Only a Published Event can be cancelled.";
            return RedirectToAction(nameof(Events), returnRoute);
        }

        if (eventItem.StartDateTime <= _timeProvider.GetLocalNow().DateTime)
        {
            TempData["ErrorMessage"] = "A Published Event can be cancelled only before it starts.";
            return RedirectToAction(nameof(Events), returnRoute);
        }

        eventItem.Status = EventStatus.Cancelled;
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Security action {Action} by {ActorId} on Event/{TargetId}: {Outcome}; trace {TraceId}; at {OccurredAtUtc}",
            "AdminEventCancel", User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, eventItem.Id,
            "Succeeded", HttpContext.TraceIdentifier, _timeProvider.GetUtcNow());
        TempData["StatusMessage"] = $"{eventItem.Title} was cancelled by an Administrator.";
        return RedirectToAction(nameof(Events), returnRoute);
    }
}
