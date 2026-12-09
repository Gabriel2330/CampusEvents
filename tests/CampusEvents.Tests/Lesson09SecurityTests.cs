using System.Collections.Concurrent;
using System.Net;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;
using static CampusEvents.Tests.AuthenticationHttpTests;

namespace CampusEvents.Tests;

public class Lesson09SecurityTests(ITestOutputHelper output)
{
    [Fact]
    public async Task AccountBudgetsAndHandledFaultsLogOnlyRequestMetadata()
    {
        using var logs = new CapturingLoggerProvider();
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync(services =>
        {
            services.AddSingleton<ILoggerProvider>(logs);
            services.AddSingleton<IStartupFilter, PartitionFixture>();
            services.AddControllersWithViews().AddApplicationPart(typeof(Lesson09FaultController).Assembly);
        }, new Dictionary<string, string?>
        {
            ["AccountRateLimit:PermitLimit"] = "1",
            ["AccountRateLimit:WindowSeconds"] = "8",
            ["Logging:LogLevel:Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware"] = "Information"
        });

        using var client = fixture.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-IP", "192.0.2.10");
        const string cookieMarker = "fictional-cookie-value";
        client.DefaultRequestHeaders.Add("Cookie", "ExerciseMarker=" + cookieMarker);
        var password = AuthenticationHttpFixture.NewPassword();
        var email = NewEmail();
        var query = Guid.NewGuid().ToString("N");
        using var browse = await client.GetAsync($"/Events?search={query}");
        Assert.Equal(HttpStatusCode.OK, browse.StatusCode);

        var token = ReadToken(await client.GetStringAsync("/Account/Login"));
        var fields = new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["__RequestVerificationToken"] = token
        };
        using var allowed = await PostAsync(client, "/Account/Login", fields);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        using var rejected = await PostAsync(client, "/Account/Login", fields);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Contains("Please try again later", await rejected.Content.ReadAsStringAsync());

        using var creationAllowed = await RegisterAsync(client, NewEmail(), password, "different");
        Assert.Equal(HttpStatusCode.OK, creationAllowed.StatusCode);
        using var creationRejected = await RegisterAsync(client, email, password, password);
        Assert.Equal(HttpStatusCode.TooManyRequests, creationRejected.StatusCode);
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.Users.AnyAsync(user => user.Email == email));
        }

        using var otherClient = fixture.CreateClient();
        otherClient.DefaultRequestHeaders.Add("X-Test-IP", "192.0.2.11");
        using var otherPartition = await LoginAsync(otherClient, email, password);
        Assert.Equal(HttpStatusCode.OK, otherPartition.StatusCode);

        using var fault = await client.PostAsync("/__tests/lesson09/fault", null);
        var pathMarker = "fictional-private-segment-" + Guid.NewGuid().ToString("N");
        using var unknown = await client.GetAsync($"/unknown/{pathMarker}");
        using var routeId = await client.GetAsync($"/Events/Details/{pathMarker}");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, routeId.StatusCode);
        using var direct = await client.GetAsync("/Home/Error");
        foreach (var response in new[] { fault, direct })
        {
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains("Return to Events", html);
            Assert.DoesNotContain(Lesson09FaultController.PrivateMarker, html);
        }

        var http = logs.Messages.Where(entry => entry.Category.EndsWith("HttpLoggingMiddleware")).ToArray();
        foreach (var (method, path, status) in new[]
        {
            ("GET", "/Events/Index", "200"), ("POST", "/Account/Login", "429"),
            ("POST", "", "500"), ("GET", "unclassified", "404"), ("GET", "/Events/Details", "404")
        })
        {
            Assert.Contains(http, entry => entry.Message.Contains("Method: " + method)
                && entry.Message.Contains("Route: " + path)
                && entry.Message.Contains("StatusCode: " + status)
                && entry.Message.Contains("Duration"));
        }
        Assert.DoesNotContain(logs.Messages, entry => new[] { password, token, cookieMarker, query, email, pathMarker, Lesson09FaultController.PrivateMarker }
            .Any(entry.Message.Contains));
        Assert.Contains(logs.Messages, entry => entry.Message.Contains("Unexpected application fault"));
        output.WriteLine("HTTP 500: " + logs.Messages.Single(entry =>
            entry.Message.Contains("Unexpected application fault")).Message);

        await Task.Delay(rejected.Headers.RetryAfter!.Delta!.Value + TimeSpan.FromMilliseconds(150));
        using var replenished = await PostAsync(client, "/Account/Login", fields);
        Assert.Equal(HttpStatusCode.OK, replenished.StatusCode);
    }

    [Fact]
    public async Task AdministratorSelfGrantAndRemovalAffectForeignRosterAfterFreshSignIn()
    {
        using var logs = new CapturingLoggerProvider();
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync(services => services.AddSingleton<ILoggerProvider>(logs));
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var actor = (await users.FindByEmailAsync(AuthenticationHttpFixture.AdministratorEmail))!;
        var roster = $"/Events/Registrations/{fixture.PublicEventId}";

        using var initial = fixture.CreateClient();
        using var initialLogin = await LoginAsync(initial, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        Assert.Equal(HttpStatusCode.Redirect, initialLogin.StatusCode);
        using var restricted = await initial.GetAsync(roster);
        Assert.Equal(HttpStatusCode.Redirect, restricted.StatusCode);
        Assert.Equal("/Account/AccessDenied", new Uri(initial.BaseAddress!, restricted.Headers.Location!).AbsolutePath);
        using var deniedPage = await initial.GetAsync(restricted.Headers.Location);
        Assert.Equal(HttpStatusCode.Forbidden, deniedPage.StatusCode);
        output.WriteLine($"Roster Event {fixture.PublicEventId}; Administrator-only; 302 then HTTP 403; trace via access-denied response.");
        using var grant = await PostAsync(initial, $"/AdminUsers/GrantOrganizer/{actor.Id}",
            new() { ["__RequestVerificationToken"] = ReadToken(await initial.GetStringAsync("/AdminUsers")) });
        Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);

        using var elevated = fixture.CreateClient();
        using var elevatedLogin = await LoginAsync(elevated, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        Assert.Equal(HttpStatusCode.Redirect, elevatedLogin.StatusCode);
        using var crossOwnerRead = await elevated.GetAsync(roster);
        Assert.Equal(HttpStatusCode.OK, crossOwnerRead.StatusCode);
        using var removal = await PostAsync(elevated, $"/AdminUsers/RemoveOrganizer/{actor.Id}",
            new() { ["__RequestVerificationToken"] = ReadToken(await elevated.GetStringAsync("/AdminUsers")) });
        Assert.Equal(HttpStatusCode.Redirect, removal.StatusCode);

        using var recovered = fixture.CreateClient();
        using var recoveredLogin = await LoginAsync(recovered, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        Assert.Equal(HttpStatusCode.Redirect, recoveredLogin.StatusCode);
        using var denied = await recovered.GetAsync(roster);
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.Equal("/Account/AccessDenied", new Uri(recovered.BaseAddress!, denied.Headers.Location!).AbsolutePath);

        var evidence = logs.Messages.Select(entry => entry.Message).ToArray();
        Assert.Contains(evidence, entry => entry.Contains($"OrganizerGrant by {actor.Id} on User/{actor.Id}: Succeeded"));
        Assert.Contains(evidence, entry => entry.Contains($"RosterRead by {actor.Id} on Event/{fixture.PublicEventId}: Succeeded"));
        Assert.Contains(evidence, entry => entry.Contains($"OrganizerRemove by {actor.Id} on User/{actor.Id}: Succeeded"));
    }

    [Fact]
    public async Task RoleGrantAndDeniedRosterLogOnlyTrustedIdentifiers()
    {
        using var logs = new CapturingLoggerProvider();
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync(services => services.AddSingleton<ILoggerProvider>(logs));
        using var admin = fixture.CreateClient();
        using var organizer = fixture.CreateClient();
        using var loginAdmin = await LoginAsync(admin, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        using var loginOrganizer = await LoginAsync(organizer, AuthenticationHttpFixture.OrganizerEmail, fixture.OrganizerPassword);
        Assert.Equal(HttpStatusCode.Redirect, loginAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, loginOrganizer.StatusCode);

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var actor = (await users.FindByEmailAsync(AuthenticationHttpFixture.AdministratorEmail))!;
        var outsider = (await users.FindByEmailAsync(AuthenticationHttpFixture.OrganizerEmail))!;
        var contact = new ApplicationUser { DisplayName = "Private fictional roster display", Email = NewEmail() };
        contact.UserName = contact.Email;
        Assert.True((await users.CreateAsync(contact)).Succeeded);
        var foreign = await db.Events.SingleAsync(row => row.Id == fixture.PublicEventId);
        foreign.OrganizerId = actor.Id;
        db.Registrations.Add(new Registration { UserId = contact.Id, EventId = foreign.Id, CreatedAt = foreign.CreatedAt });
        await db.SaveChangesAsync();

        using var denied = await organizer.GetAsync($"/Events/Registrations/{foreign.Id}");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        Assert.DoesNotContain(contact.Email!, await denied.Content.ReadAsStringAsync());
        const string forgedActor = "untrusted-post-actor";
        var grantFields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(await admin.GetStringAsync("/AdminUsers")),
            ["ActorId"] = forgedActor
        };
        using var applied = await PostAsync(admin, $"/AdminUsers/GrantOrganizer/{contact.Id}", grantFields);
        using var duplicate = await PostAsync(admin, $"/AdminUsers/GrantOrganizer/{contact.Id}", grantFields);
        Assert.Equal(HttpStatusCode.Redirect, applied.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, duplicate.StatusCode);
        Assert.True(await users.IsInRoleAsync(contact, RoleNames.Organizer));
        Assert.Single(await db.Registrations.AsNoTracking().Where(row => row.EventId == foreign.Id).ToListAsync());

        var evidence = logs.Messages.Where(entry => entry.Message.StartsWith("Security action")).ToArray();
        Assert.Single(evidence, entry => entry.Message.Contains($"OrganizerGrant by {actor.Id} on User/{contact.Id}: Succeeded"));
        Assert.Single(evidence, entry => entry.Message.Contains($"OrganizerGrant by {actor.Id} on User/{contact.Id}: AlreadyAssigned"));
        Assert.Single(evidence, entry => entry.Message.Contains($"RosterRead by {outsider.Id} on Event/{foreign.Id}: NotFoundOrOutOfScope"));
        output.WriteLine("HTTP 404: " + evidence.Single(entry =>
            entry.Message.Contains("NotFoundOrOutOfScope")).Message);
        Assert.DoesNotContain(evidence, entry => new[] { contact.Email!, contact.DisplayName, forgedActor }
            .Any(entry.Message.Contains));
    }

    [Fact]
    public async Task IdentityLockoutRemainsGenericAndRefusesCorrectPasswordDuringLockout()
    {
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync(null, new Dictionary<string, string?> { ["AccountRateLimit:PermitLimit"] = "10" });
        using var client = fixture.CreateClient();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await LoginAsync(client, AuthenticationHttpFixture.OrganizerEmail, "InvalidFixturePassword");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Invalid login attempt", await response.Content.ReadAsStringAsync());
        }

        using var locked = await LoginAsync(client, AuthenticationHttpFixture.OrganizerEmail, fixture.OrganizerPassword);
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        Assert.Contains("Invalid login attempt", await locked.Content.ReadAsStringAsync());
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await users.IsLockedOutAsync((await users.FindByEmailAsync(AuthenticationHttpFixture.OrganizerEmail))!));
    }

    private sealed class PartitionFixture : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, following) =>
            {
                if (IPAddress.TryParse(context.Request.Headers["X-Test-IP"].ToString(), out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                }
                await following();
            });
            next(app);
        };
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, string Message)> Messages { get; } = new();
        public ILogger CreateLogger(string categoryName) => new Capture(categoryName, Messages);
        public void Dispose() { }

        private sealed class Capture(string category, ConcurrentQueue<(string, string)> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel level) => category.EndsWith("HttpLoggingMiddleware")
                || category.StartsWith("CampusEvents.Controllers");
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel))
                {
                    messages.Enqueue((category, formatter(state, exception)));
                }
            }
        }
    }
}

[Microsoft.AspNetCore.Mvc.Route("/__tests/lesson09/fault")]
public class Lesson09FaultController : Microsoft.AspNetCore.Mvc.Controller
{
    internal const string PrivateMarker = "simulated-private-fault-data";

    [Microsoft.AspNetCore.Mvc.HttpPost]
    public IActionResult Fault() => throw new InvalidOperationException(PrivateMarker);
}
