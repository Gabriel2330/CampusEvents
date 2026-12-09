using CampusEvents.Controllers;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CampusEvents.Tests;

public class EventsControllerTests
{
    private static readonly DateTimeOffset UtcNow = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateTime LocalNow = UtcNow.AddHours(-4).DateTime;

    [Fact]
    public async Task Index_ReturnsOnlyUpcomingPublishedEventsInStartAndIdOrder()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var category = new Category { Name = "Academic" };
        var organizer = new ApplicationUser { Id = "test-organizer", DisplayName = "Events Office" };
        var later = CreateEvent("Later event", EventStatus.Published, LocalNow.AddDays(2));
        var firstAtSameTime = CreateEvent("First event at same time", EventStatus.Published, LocalNow.AddHours(1));
        db.Events.AddRange(later, firstAtSameTime);
        await db.SaveChangesAsync();

        var secondAtSameTime = CreateEvent("Second event at same time", EventStatus.Published, LocalNow.AddHours(1));
        db.AddRange(
            secondAtSameTime,
            CreateEvent("Starts now", EventStatus.Published, LocalNow),
            CreateEvent("Past event", EventStatus.Published, LocalNow.AddHours(-1)),
            CreateEvent("Draft event", EventStatus.Draft, LocalNow.AddHours(1)),
            CreateEvent("Cancelled event", EventStatus.Cancelled, LocalNow.AddHours(1)));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var view = Assert.IsType<ViewResult>(await CreateController(db).Index());
        var model = Assert.IsType<EventSearchViewModel>(view.Model);
        var events = model.Events;

        Assert.Equal(new[] { firstAtSameTime.Id, secondAtSameTime.Id, later.Id },
            events.Select(campusEvent => campusEvent.Id));
        Assert.All(events, campusEvent => Assert.Equal("Academic", campusEvent.Category.Name));
        Assert.Empty(db.ChangeTracker.Entries());

        Event CreateEvent(string title, EventStatus status, DateTime start) => new()
        {
            Title = title,
            Description = "An event for testing the catalog.",
            Location = "Campus",
            StartDateTime = start,
            EndDateTime = start.AddHours(2),
            Capacity = 20,
            Status = status,
            CreatedAt = LocalNow.AddDays(-1),
            Category = category,
            Organizer = organizer
        };
    }

    [Fact]
    public async Task Index_ReturnsAnEmptyListWhenNoEventsQualify()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;

        var view = Assert.IsType<ViewResult>(await CreateController(db).Index(page: "99", pageSize: "50"));
        var model = Assert.IsType<EventSearchViewModel>(view.Model);
        Assert.Empty(model.Events);
        Assert.Empty(model.Categories);
        Assert.Equal(1, model.CurrentPage);
        Assert.Equal(0, model.TotalPages);
        Assert.Equal(0, model.TotalResults);
        Assert.Equal(0, model.FirstResult);
        Assert.Equal(0, model.LastResult);
        Assert.Equal(50, model.PageSize);
    }

    [Theory]
    [InlineData("  Skills  ", null, "Study Skills Workshop")]
    [InlineData("  Library  ", null, "Study Skills Workshop", "Library Research Night", "Career Networking Lunch")]
    [InlineData(null, "Academic", "Study Skills Workshop", "Library Research Night")]
    [InlineData("Library", "Career", "Career Networking Lunch")]
    [InlineData("Skills", "Career")]
    [InlineData("No match", null)]
    [InlineData("   ", "Academic", "Study Skills Workshop", "Library Research Night")]
    public async Task Index_AppliesSearchAndCategoryFilters(
        string? search, string? categoryName, params string[] expectedTitles)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var career = new Category { Name = "Career" };
        var academic = new Category { Name = "Academic" };
        var social = new Category { Name = "Social" };
        var organizer = new ApplicationUser { Id = "filter-organizer", DisplayName = "Events Office" };
        db.Categories.AddRange(career, social, academic);
        db.Events.AddRange(
            CreateEvent("Career Networking Lunch", "Campus Library", career, 3),
            CreateEvent("Library Research Night", "Research Hall", academic, 2),
            CreateEvent("Study Skills Workshop", "Campus Library", academic, 1));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        int? categoryId = categoryName switch
        {
            "Academic" => academic.Id,
            "Career" => career.Id,
            _ => null
        };
        var view = Assert.IsType<ViewResult>(await CreateController(db).Index(search, categoryId));
        var model = Assert.IsType<EventSearchViewModel>(view.Model);

        Assert.Equal(expectedTitles, model.Events.Select(campusEvent => campusEvent.Title));
        Assert.Equal(expectedTitles.Length, model.TotalResults);
        Assert.Equal(expectedTitles.Length > 0 ? 1 : 0, model.TotalPages);
        Assert.Equal(new[] { "Academic", "Career", "Social" }, model.Categories.Select(category => category.Name));
        Assert.Equal(search?.Trim(), model.Search);
        Assert.Equal(categoryId, model.CategoryId);
        Assert.Empty(db.ChangeTracker.Entries());

        Event CreateEvent(string title, string location, Category category, int daysFromNow) => new()
        {
            Title = title,
            Description = "An event for testing catalog filters.",
            Location = location,
            StartDateTime = LocalNow.AddDays(daysFromNow),
            EndDateTime = LocalNow.AddDays(daysFromNow).AddHours(1),
            Capacity = 40,
            Status = EventStatus.Published,
            CreatedAt = LocalNow.AddDays(-1),
            Category = category,
            Organizer = organizer
        };
    }

    [Fact]
    public async Task Index_PaginatesFilteredEventsInStartAndIdOrder()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var academic = new Category { Name = "Academic" };
        var career = new Category { Name = "Career" };
        var organizer = new ApplicationUser { Id = "paging-organizer", DisplayName = "Events Office" };
        var matchingEvents = Enumerable.Range(0, 52)
            .Reverse()
            .Select(index => CreateEvent($"Workshop {index}", academic, LocalNow.AddDays(1 + index / 3)))
            .ToArray();
        db.Events.AddRange(matchingEvents);
        db.Events.AddRange(
            CreateEvent("Workshop in another category", career, LocalNow.AddHours(1)),
            CreateEvent("Research Night", academic, LocalNow.AddHours(1)),
            CreateEvent("Workshop starting now", academic, LocalNow),
            CreateEvent("Workshop draft", academic, LocalNow.AddHours(1), EventStatus.Draft));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var orderedIds = matchingEvents
            .OrderBy(campusEvent => campusEvent.StartDateTime)
            .ThenBy(campusEvent => campusEvent.Id)
            .Select(campusEvent => campusEvent.Id)
            .ToArray();
        var controller = CreateController(db);
        (string? Page, string? Size, int CurrentPage, int PageSize, int TotalPages)[] cases =
        [
            (null, null, 1, 10, 6),
            ("invalid", null, 1, 10, 6),
            ("2147483648", null, 1, 10, 6),
            ("", null, 1, 10, 6),
            ("0", null, 1, 10, 6),
            ("-1", null, 1, 10, 6),
            ("2", "10", 2, 10, 6),
            ("2147483647", "10", 6, 10, 6),
            ("2", "25", 2, 25, 3),
            ("99", "25", 3, 25, 3),
            ("1", "50", 1, 50, 2),
            ("99", "50", 2, 50, 2)
        ];

        foreach (var (page, size, currentPage, pageSize, totalPages) in cases)
        {
            var view = Assert.IsType<ViewResult>(await controller.Index("  Workshop  ", academic.Id, page, size));
            var model = Assert.IsType<EventSearchViewModel>(view.Model);
            var offset = (currentPage - 1) * pageSize;
            var expectedIds = orderedIds.Skip(offset).Take(pageSize).ToArray();

            Assert.Equal(52, model.TotalResults);
            Assert.Equal(totalPages, model.TotalPages);
            Assert.Equal(currentPage, model.CurrentPage);
            Assert.Equal(pageSize, model.PageSize);
            Assert.Equal(new[] { 10, 25, 50 }, model.AllowedPageSizes);
            Assert.Equal(offset + 1, model.FirstResult);
            Assert.Equal(offset + expectedIds.Length, model.LastResult);
            Assert.Equal(expectedIds, model.Events.Select(campusEvent => campusEvent.Id));
            Assert.Equal("Workshop", model.Search);
            Assert.Equal(academic.Id, model.CategoryId);
        }

        Assert.Empty(db.ChangeTracker.Entries());

        Event CreateEvent(string title, Category category, DateTime start, EventStatus status = EventStatus.Published)
            => new()
            {
                Title = title,
                Description = "An event for testing pagination.",
                Location = "Campus Library",
                StartDateTime = start,
                EndDateTime = start.AddHours(1),
                Capacity = 40,
                Status = status,
                CreatedAt = LocalNow.AddDays(-1),
                Category = category,
                Organizer = organizer
            };
    }

    [Fact]
    public async Task Index_UsesDefaultPageSizeWhenPageTwoOmitsPageSize()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var category = new Category { Name = "Academic" };
        var organizer = new ApplicationUser { Id = "default-size-organizer", DisplayName = "Events Office" };
        var events = Enumerable.Range(1, 12).Select(day => new Event
        {
            Title = $"Workshop {day:D2}",
            Description = "An event for testing the default page size.",
            Location = "Campus Library",
            StartDateTime = LocalNow.AddDays(day),
            EndDateTime = LocalNow.AddDays(day).AddHours(1),
            Capacity = 40,
            Status = EventStatus.Published,
            CreatedAt = LocalNow.AddDays(-1),
            Category = category,
            Organizer = organizer
        }).ToArray();
        db.Events.AddRange(events.Reverse());
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var view = Assert.IsType<ViewResult>(await CreateController(db).Index(page: "2"));
        var model = Assert.IsType<EventSearchViewModel>(view.Model);

        Assert.Equal(12, model.TotalResults);
        Assert.Equal(2, model.CurrentPage);
        Assert.Equal(10, model.PageSize);
        Assert.Equal(new[] { events[10].Id, events[11].Id }, model.Events.Select(campusEvent => campusEvent.Id));
    }

    [Theory]
    [InlineData("?pageSize=1", "1")]
    [InlineData("?pageSize=abc", "abc")]
    [InlineData("?pageSize=", null)]
    [InlineData("?pageSize=%20", null)]
    [InlineData("?pageSize=2147483648", "2147483648")]
    [InlineData("?pageSize=10&pageSize=25", "10")]
    public async Task Index_ReturnsBadRequestViewForInvalidPageSize(string query, string? boundPageSize)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var controller = CreateController(database.Context);
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString(query);
        controller.ControllerContext = new ControllerContext { HttpContext = context };

        var view = Assert.IsType<ViewResult>(await controller.Index(pageSize: boundPageSize));

        Assert.Equal(StatusCodes.Status400BadRequest, view.StatusCode);
        Assert.Equal("BadRequest", view.ViewName);
        Assert.Contains("10, 25, 50", Assert.IsType<ErrorPageViewModel>(view.Model).Message);
    }

    [Theory]
    [InlineData(EventStatus.Published, 1, true, true)]
    [InlineData(EventStatus.Draft, 1, true, false)]
    [InlineData(EventStatus.Cancelled, 1, true, true)]
    [InlineData(EventStatus.Published, -1, true, true)]
    [InlineData(EventStatus.Published, 0, true, true)]
    [InlineData(EventStatus.Published, 1, false, false)]
    public async Task Details_ReturnsExistingPublishedOrCancelledEvents(
        EventStatus status, int hoursFromNow, bool requestExistingId, bool visible)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var start = LocalNow.AddHours(hoursFromNow);
        var seededEvent = new Event
        {
            Title = "Research Night",
            Description = "An evening of research.",
            Location = "Library",
            StartDateTime = start,
            EndDateTime = start.AddHours(2),
            Capacity = 60,
            Status = status,
            CreatedAt = LocalNow.AddDays(-1),
            Category = new Category { Name = "Academic" },
            Organizer = new ApplicationUser { Id = "test-organizer", DisplayName = "Events Office" }
        };
        db.Events.Add(seededEvent);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var requestedId = requestExistingId ? seededEvent.Id : seededEvent.Id + 1;
        var result = await CreateController(db).Details(requestedId);

        if (visible)
        {
            var view = Assert.IsType<ViewResult>(result);
            var details = Assert.IsType<EventDetailsViewModel>(view.Model);
            var campusEvent = details.EventItem;
            Assert.Equal(0, details.CurrentRegistrationCount);
            Assert.Equal(campusEvent.Capacity, details.RemainingCapacity);
            Assert.False(details.IsCurrentUserRegistered);
            Assert.Equal(requestedId, campusEvent.Id);
            Assert.Equal("Academic", campusEvent.Category.Name);
            Assert.Equal("Events Office", campusEvent.Organizer.DisplayName);
        }
        else
        {
            Assert.Equal(404, Assert.IsType<NotFoundResult>(result).StatusCode);
        }

        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Details_PublishedEvent_ProvidesCurrentAvailabilityModel()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var item = new Event
        {
            Title = "Live availability", Description = "Fixture", Location = "Hall",
            StartDateTime = LocalNow.AddHours(1), EndDateTime = LocalNow.AddHours(2),
            CreatedAt = LocalNow, Capacity = 2, Status = EventStatus.Published,
            Category = new Category { Name = "Academic" },
            Organizer = new ApplicationUser { Id = "capacity-owner", DisplayName = "Events Office" }
        };
        item.Registrations.Add(new Registration { User = new ApplicationUser { Id = "capacity-participant",
            DisplayName = "Participant" }, CreatedAt = LocalNow });
        db.Events.Add(item);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var view = Assert.IsType<ViewResult>(await CreateController(db).Details(item.Id));
        var details = Assert.IsType<EventDetailsViewModel>(view.Model);
        Assert.Equal(item.Id, details.EventItem.Id);
        Assert.Equal(1, details.CurrentRegistrationCount);
        Assert.Equal(1, details.RemainingCapacity);
        Assert.False(details.IsCurrentUserRegistered);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    private static EventsController CreateController(ApplicationDbContext db)
    {
        var timeProvider = new FakeTimeProvider(UtcNow);
        timeProvider.SetLocalTimeZone(
            TimeZoneInfo.CreateCustomTimeZone("Test Local", TimeSpan.FromHours(-4), "Test Local", "Test Local"));
        // These tests call only the public catalog actions, which do not resolve a user.
        return new EventsController(db, timeProvider, NullLogger<EventsController>.Instance, userManager: null!);
    }
}
