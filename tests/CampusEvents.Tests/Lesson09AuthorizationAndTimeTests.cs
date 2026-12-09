using System.Net;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static CampusEvents.Tests.AuthenticationHttpTests;

namespace CampusEvents.Tests;

public class Lesson09AuthorizationAndTimeTests
{
    [Fact]
    public async Task DualRoleCanCancelThroughAdminButCannotMutateForeignEventsThroughOrganizer()
    {
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = (await users.FindByEmailAsync(AuthenticationHttpFixture.AdministratorEmail))!;
        Assert.True((await users.AddToRoleAsync(admin, RoleNames.Organizer)).Succeeded);
        var published = await db.Events.AsNoTracking().SingleAsync(row => row.Id == fixture.PublicEventId);
        var draft = await db.Events.AsNoTracking().FirstAsync(row => row.Status == EventStatus.Draft);
        Assert.NotEqual(admin.Id, draft.OrganizerId);
        Assert.NotEqual(admin.Id, published.OrganizerId);
        db.Registrations.Add(new Registration { EventId = published.Id, UserId = admin.Id, CreatedAt = published.CreatedAt });
        await db.SaveChangesAsync();
        var snapshot = await db.Registrations.AsNoTracking().ToListAsync();

        using var client = fixture.CreateClient();
        using var login = await LoginAsync(client, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var editGet = await client.GetAsync($"/Events/Edit/{draft.Id}");
        using var deleteGet = await client.GetAsync($"/Events/Delete/{draft.Id}");
        Assert.Equal(HttpStatusCode.NotFound, editGet.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deleteGet.StatusCode);
        var token = ReadToken(await client.GetStringAsync("/Events/Create"));
        foreach (var command in new[] { $"Edit/{draft.Id}", $"Publish/{draft.Id}",
            $"Cancel/{published.Id}", $"DeleteConfirmed/{draft.Id}" })
        {
            using var denied = await PostAsync(client, "/Events/" + command,
                new() { ["__RequestVerificationToken"] = token, ["Title"] = "Forbidden replacement" });
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
            Assert.DoesNotContain("Forbidden replacement", await denied.Content.ReadAsStringAsync());
            Assert.Equivalent(draft, await db.Events.AsNoTracking().SingleAsync(row => row.Id == draft.Id), strict: true);
            Assert.Equivalent(published, await db.Events.AsNoTracking().SingleAsync(row => row.Id == published.Id), strict: true);
            Assert.Equivalent(snapshot, await db.Registrations.AsNoTracking().ToListAsync(), strict: true);
        }

        using var allowed = await PostAsync(client, $"/Admin/CancelEvent/{published.Id}?page=1&pageSize=25",
            new() { ["__RequestVerificationToken"] = token });
        Assert.Equal(HttpStatusCode.Redirect, allowed.StatusCode);
        Assert.Equal("/Admin/Events?page=1&pageSize=25", allowed.Headers.Location?.OriginalString);
        published.Status = EventStatus.Cancelled;
        Assert.Equivalent(published, await db.Events.AsNoTracking().SingleAsync(row => row.Id == published.Id), strict: true);
        Assert.Equivalent(snapshot, await db.Registrations.AsNoTracking().ToListAsync(), strict: true);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public async Task RegistrationDeadlineUsesApplicationZoneRatherThanHostZone(int secondsFromStart, bool permitted)
    {
        var opening = new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero);
        var hostClock = new FakeTimeProvider(opening.AddSeconds(secondsFromStart));
        hostClock.SetLocalTimeZone(TimeZoneInfo.Utc);
        var appZone = TimeZoneInfo.CreateCustomTimeZone("Test UTC-04", TimeSpan.FromHours(-4), "Test UTC-04", "Test UTC-04");
        var appClock = new SchedulingTimeProvider(hostClock, appZone);
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync(services => services.AddSingleton<TimeProvider>(appClock));
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.Events.SingleAsync(row => row.Id == fixture.PublicEventId);
        item.StartDateTime = TimeZoneInfo.ConvertTime(opening, appZone).DateTime;
        item.EndDateTime = item.StartDateTime.AddHours(1);
        await db.SaveChangesAsync();
        var participant = await db.Users.FirstAsync();
        Assert.NotEqual(hostClock.GetLocalNow().DateTime, appClock.GetLocalNow().DateTime);
        var service = scope.ServiceProvider.GetRequiredService<RegistrationService>();
        Assert.Equal(permitted ? RegistrationAttemptStatus.Success : RegistrationAttemptStatus.Unavailable,
            await service.TryRegisterAsync(participant.Id, item.Id));
        Assert.Equal(permitted ? 1 : 0, await db.Registrations.CountAsync(row => row.EventId == item.Id));
    }
}
