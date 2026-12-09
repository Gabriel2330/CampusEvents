using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Time.Testing;

namespace CampusEvents.Tests;

public class RegistrationServiceTests
{
    private static readonly FakeTimeProvider Clock = CreateClock();

    private static FakeTimeProvider CreateClock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("CEMS UTC-04", TimeSpan.FromHours(-4), "UTC-04", "UTC-04"));
        return clock;
    }

    [Fact]
    public Task DraftEvent_IsUnavailable() => AssertUnavailableAsync(EventStatus.Draft);

    [Fact]
    public Task CancelledEvent_IsUnavailable() => AssertUnavailableAsync(EventStatus.Cancelled);

    [Fact]
    public async Task RegistrationMigration_PreservesExistingEventsAndUsers()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261208161444_AddIdentityAuthentication");
        var item = await SeedAsync(db, EventStatus.Published);
        var eventBefore = await db.Events.AsNoTracking().SingleAsync();
        var usersBefore = await db.Users.OrderBy(user => user.Id).Select(user => user.Id).ToArrayAsync();
        await migrator.MigrateAsync();
        await using var fresh = NewContext(db);
        Assert.Contains("20261209041848_AddParticipantRegistrations", await fresh.Database.GetAppliedMigrationsAsync());
        Assert.Equivalent(eventBefore, await fresh.Events.AsNoTracking().SingleAsync(row => row.Id == item.Id), strict: true);
        Assert.Equal(usersBefore, await fresh.Users.OrderBy(user => user.Id).Select(user => user.Id).ToArrayAsync());
        Assert.Empty(await fresh.Registrations.ToListAsync());
    }

    [Fact]
    public async Task SameUser_CannotRegisterTwice()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var item = await SeedAsync(database.Context, EventStatus.Published);
        var service = new RegistrationService(database.Context, Clock);
        Assert.Equal(RegistrationAttemptStatus.Success, await service.TryRegisterAsync("a", item.Id));
        Assert.Equal(RegistrationAttemptStatus.Duplicate, await service.TryRegisterAsync("a", item.Id));
        var row = await database.Context.Registrations.AsNoTracking().SingleAsync();
        Assert.Equal("a", row.UserId);
        Assert.Equal(Clock.GetLocalNow().DateTime, row.CreatedAt);
    }

    [Fact]
    public async Task CompetingRequests_ForLastSeat_OnlyOnePersists()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var item = await SeedAsync(database.Context, EventStatus.Published);
        await using var first = NewContext(database.Context);
        await using var second = NewContext(database.Context);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<RegistrationAttemptStatus> RegisterAsync(ApplicationDbContext db, string id)
        {
            await start.Task;
            return await new RegistrationService(db, Clock).TryRegisterAsync(id, item.Id);
        }
        var a = RegisterAsync(first, "a");
        var b = RegisterAsync(second, "b");
        start.SetResult();
        var outcomes = await Task.WhenAll(a, b);
        Assert.Contains(RegistrationAttemptStatus.Success, outcomes);
        Assert.Contains(RegistrationAttemptStatus.Full, outcomes);
        Assert.Equal(1, await database.Context.Registrations.CountAsync());
    }

    [Theory]
    [InlineData("duplicate", 2601)]
    [InlineData("missing-event", 547)]
    [InlineData("delete-parent", 547)]
    public async Task DatabaseConstraints_RejectInvalidWrites(string operation, int error)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var item = await SeedAsync(db, EventStatus.Published);
        Assert.Equal(RegistrationAttemptStatus.Success, await new RegistrationService(db, Clock).TryRegisterAsync("a", item.Id));
        await using var probe = NewContext(db);
        if (operation == "delete-parent")
        {
            probe.Events.Remove(await probe.Events.SingleAsync());
        }
        else
        {
            probe.Registrations.Add(new Registration { UserId = "a",
                EventId = operation == "duplicate" ? item.Id : int.MaxValue, CreatedAt = Clock.GetLocalNow().DateTime });
        }
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => probe.SaveChangesAsync());
        Assert.Equal(error, Assert.IsType<SqlException>(exception.InnerException).Number);
        Assert.Equal(item.Id, (await db.Registrations.AsNoTracking().SingleAsync()).EventId);
        Assert.True(await db.Events.AnyAsync(row => row.Id == item.Id));
    }

    private static async Task AssertUnavailableAsync(EventStatus status)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var item = await SeedAsync(database.Context, status);
        Assert.Equal(RegistrationAttemptStatus.Unavailable,
            await new RegistrationService(database.Context, Clock).TryRegisterAsync("a", item.Id));
        await using var fresh = NewContext(database.Context);
        Assert.Empty(await fresh.Registrations.ToListAsync());
    }

    private static ApplicationDbContext NewContext(ApplicationDbContext db) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(db.Database.GetConnectionString()).Options);

    private static async Task<Event> SeedAsync(ApplicationDbContext db, EventStatus status)
    {
        var owner = new ApplicationUser { Id = "a", DisplayName = "First" };
        db.Users.Add(new ApplicationUser { Id = "b", DisplayName = "Second" });
        var start = Clock.GetLocalNow().DateTime.AddDays(1);
        var item = new Event
        {
            Title = "Registration fixture", Description = "Fixture", Location = "Hall",
            StartDateTime = start, EndDateTime = start.AddHours(1), Capacity = 1, Status = status,
            Category = new Category { Name = "Fixture" }, Organizer = owner, CreatedAt = start.AddDays(-2)
        };
        db.Add(item);
        await db.SaveChangesAsync();
        return item;
    }
}
