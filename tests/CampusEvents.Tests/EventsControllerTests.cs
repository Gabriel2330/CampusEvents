using CampusEvents.Controllers;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CampusEvents.Tests;

public class EventsControllerTests
{
    private static readonly DateTimeOffset UtcNow = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateTime LocalNow = UtcNow.AddHours(-4).DateTime;

    [Fact]
    public async Task Index_ReturnsOnlyUpcomingPublishedEventsInStartAndIdOrder()
    {
        await using var db = CreateDbContext();
        var category = new Category { Name = "Academic" };
        var organizer = new ApplicationUser { Id = "test-organizer", DisplayName = "Events Office" };
        db.AddRange(
            CreateEvent(30, EventStatus.Published, LocalNow.AddDays(2)),
            CreateEvent(20, EventStatus.Published, LocalNow.AddHours(1)),
            CreateEvent(10, EventStatus.Published, LocalNow.AddHours(1)),
            CreateEvent(40, EventStatus.Published, LocalNow),
            CreateEvent(50, EventStatus.Published, LocalNow.AddHours(-1)),
            CreateEvent(60, EventStatus.Draft, LocalNow.AddHours(1)),
            CreateEvent(70, EventStatus.Cancelled, LocalNow.AddHours(1)));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var view = Assert.IsType<ViewResult>(await CreateController(db).Index());
        var events = Assert.IsAssignableFrom<IReadOnlyList<Event>>(view.Model);

        Assert.Equal(new[] { 10, 20, 30 }, events.Select(campusEvent => campusEvent.Id));
        Assert.All(events, campusEvent => Assert.Equal("Academic", campusEvent.Category.Name));
        Assert.Empty(db.ChangeTracker.Entries());

        Event CreateEvent(int id, EventStatus status, DateTime start) => new()
        {
            Id = id,
            Title = $"Event {id}",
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
        await using var db = CreateDbContext();

        var view = Assert.IsType<ViewResult>(await CreateController(db).Index());

        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<Event>>(view.Model));
    }

    [Theory]
    [InlineData(EventStatus.Published, 1, 1, true)]
    [InlineData(EventStatus.Draft, 1, 1, false)]
    [InlineData(EventStatus.Cancelled, 1, 1, false)]
    [InlineData(EventStatus.Published, -1, 1, false)]
    [InlineData(EventStatus.Published, 0, 1, false)]
    [InlineData(EventStatus.Published, 1, 99, false)]
    public async Task Details_OnlyReturnsAnExistingUpcomingPublishedEvent(
        EventStatus status, int hoursFromNow, int requestedId, bool visible)
    {
        await using var db = CreateDbContext();
        var start = LocalNow.AddHours(hoursFromNow);
        db.Events.Add(new Event
        {
            Id = 1,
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
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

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
            Assert.IsType<NotFoundResult>(result);
        }

        Assert.Empty(db.ChangeTracker.Entries());
    }

    private static ApplicationDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static EventsController CreateController(ApplicationDbContext db) =>
        new(db, new FixedTimeProvider(), NullLogger<EventsController>.Instance);

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => UtcNow;

        public override TimeZoneInfo LocalTimeZone { get; } =
            TimeZoneInfo.CreateCustomTimeZone("Test Local", TimeSpan.FromHours(-4), "Test Local", "Test Local");
    }
}
