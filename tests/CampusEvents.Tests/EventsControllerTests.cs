using CampusEvents.Controllers;
using CampusEvents.Data;
using CampusEvents.Models;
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
        var events = Assert.IsAssignableFrom<IReadOnlyList<Event>>(view.Model);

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

        var view = Assert.IsType<ViewResult>(await CreateController(db).Index());

        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<Event>>(view.Model));
    }

    [Theory]
    [InlineData(EventStatus.Published, 1, true, true)]
    [InlineData(EventStatus.Draft, 1, true, false)]
    [InlineData(EventStatus.Cancelled, 1, true, false)]
    [InlineData(EventStatus.Published, -1, true, false)]
    [InlineData(EventStatus.Published, 0, true, false)]
    [InlineData(EventStatus.Published, 1, false, false)]
    public async Task Details_OnlyReturnsAnExistingUpcomingPublishedEvent(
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
            var campusEvent = Assert.IsType<Event>(view.Model);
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

    private static EventsController CreateController(ApplicationDbContext db)
    {
        var timeProvider = new FakeTimeProvider(UtcNow);
        timeProvider.SetLocalTimeZone(
            TimeZoneInfo.CreateCustomTimeZone("Test Local", TimeSpan.FromHours(-4), "Test Local", "Test Local"));
        return new EventsController(db, timeProvider, NullLogger<EventsController>.Instance);
    }
}
