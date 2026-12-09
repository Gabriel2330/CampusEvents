using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CampusEvents.Tests.AuthenticationHttpTests;

namespace CampusEvents.Tests;

public class Lesson08HttpTests(AuthenticationHttpFixture fixture) : IClassFixture<AuthenticationHttpFixture>
{
    [Fact]
    public async Task RegistrationScopesAndLinksReflectOwnershipAndIndependentRoles()
    {
        var secondOrganizer = await CreateAccountAsync("Second Organizer", RoleNames.Organizer);
        var dualAccount = await CreateAccountAsync("Dual Role", RoleNames.Organizer, RoleNames.Administrator);
        var owned = await AddEventsAsync(3, "Owned");
        var foreign = (await AddEventsAsync(1, "Foreign", secondOrganizer.Id))[0];
        var first = await CreateAccountAsync("First Registration");
        var tied = await CreateAccountAsync("Second Registration");
        var earlier = await CreateAccountAsync("Earlier Registration");
        var date = Now.AddDays(-1);
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            foreach (var participant in new[] { first, tied, earlier })
            {
                db.Registrations.Add(new Registration
                {
                    EventId = foreign.Id,
                    UserId = participant.Id,
                    CreatedAt = participant == earlier ? date.AddDays(-1) : date
                });
                await db.SaveChangesAsync();
            }
        }

        var path = $"/Events/Registrations/{foreign.Id}";
        using var visitor = fixture.CreateClient();
        using var challenge = await visitor.GetAsync(path);
        AssertLoginChallenge(challenge, path);
        using var organizer = await SignedInAsync(AuthenticationHttpFixture.OrganizerEmail, fixture.OrganizerPassword);
        var manage = await organizer.GetStringAsync("/Events/Manage");
        foreach (var item in owned)
        {
            Assert.Contains($"href=\"/Events/Registrations/{item.Id}\"", manage);
            var ownPage = await organizer.GetStringAsync($"/Events/Registrations/{item.Id}");
            Assert.Contains(item.Title, ownPage);
            Assert.Contains("No participants are currently registered", ownPage);
            Assert.Contains("<dd>4</dd>", ownPage);
            Assert.Contains("<dd>0</dd>", ownPage);
        }
        Assert.DoesNotContain($"href=\"{path}\"", manage);
        using var refused = await organizer.GetAsync(path);
        using var missing = await organizer.GetAsync("/Events/Registrations/2147483647");
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Equal(missing.StatusCode, refused.StatusCode);
        var refusal = await refused.Content.ReadAsStringAsync();
        Assert.Equal(await missing.Content.ReadAsStringAsync(), refusal);
        Assert.DoesNotContain(foreign.Title, refusal);
        Assert.DoesNotContain(first.Email!, refusal);
        Assert.DoesNotContain(first.DisplayName, refusal);
        using var participantClient = await SignedInAsync(first.Email!, first.Password);
        await AssertDeniedAsync(participantClient, path);
        using var admin = await SignedInAsync(AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        await AssertDeniedAsync(admin, path);
        Assert.DoesNotContain("View Registrations", await admin.GetStringAsync("/Admin/Events?pageSize=50"));

        using var dual = await SignedInAsync(dualAccount.Email!, dualAccount.Password);
        var adminEvents = await dual.GetStringAsync("/Admin/Events?pageSize=50");
        Assert.Contains($"href=\"{path}\"", adminEvents);
        Assert.Matches(@"Current registrations</dt>\s*<dd>3</dd>", adminEvents);
        var allowed = await dual.GetStringAsync(path);
        Assert.Contains("Back to Administrator Event Oversight", allowed);
        Assert.Matches(@"Capacity</dt>\s*<dd>4</dd>", allowed);
        Assert.Matches(@"Current registrations</dt>\s*<dd>3</dd>", allowed);
        Assert.Matches(@"Remaining capacity</dt>\s*<dd>1</dd>", allowed);
        Assert.Contains($"datetime=\"{date:s}\"", allowed);
        var positions = new[] { earlier, first, tied }.Select(account =>
        {
            Assert.Contains(account.DisplayName, allowed);
            var index = allowed.IndexOf(account.Email!, StringComparison.Ordinal);
            Assert.True(index >= 0);
            return index;
        }).ToArray();
        Assert.Equal(positions.Order(), positions);
        Assert.DoesNotContain("method=\"post\"", allowed[allowed.IndexOf("<main", StringComparison.Ordinal)..]);
        await using var verify = fixture.Services.CreateAsyncScope();
        Assert.Equal(3, await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Registrations.CountAsync(row => row.EventId == foreign.Id));
    }

    [Theory]
    [InlineData("/Admin")]
    [InlineData("/Admin/Events")]
    [InlineData("/AdminUsers")]
    [InlineData("/AdminCategories")]
    public async Task AdministrativeGetRequiresAdministrator(string path)
    {
        using var visitor = fixture.CreateClient();
        using var challenge = await visitor.GetAsync(path);
        AssertLoginChallenge(challenge, path);
        using var organizer = await SignedInAsync(AuthenticationHttpFixture.OrganizerEmail, fixture.OrganizerPassword);
        await AssertDeniedAsync(organizer, path);
        var account = await CreateAccountAsync("Participant");
        using var participant = await SignedInAsync(account.Email!, account.Password);
        await AssertDeniedAsync(participant, path);
    }

    [Fact]
    public async Task AdministrativeWritesRequireAdministratorAndPost()
    {
        var item = (await AddEventsAsync(1, "Unauthorized Command", status: EventStatus.Published))[0];
        var account = await CreateAccountAsync("Command Target");
        var existingOrganizer = await CreateAccountAsync("Removal Target", RoleNames.Organizer);
        int unusedCategoryId;
        await using (var setup = fixture.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unused = new Category { Name = "Wrong Method Target" };
            db.Add(unused);
            await db.SaveChangesAsync();
            unusedCategoryId = unused.Id;
        }
        using var organizer = await SignedInAsync(AuthenticationHttpFixture.OrganizerEmail, fixture.OrganizerPassword);
        using var admin = await SignedInAsync(AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        var token = Token(await organizer.GetStringAsync("/Events/Manage"));
        var commands = new[]
        {
            $"/Admin/CancelEvent/{item.Id}",
            $"/AdminUsers/GrantOrganizer/{account.Id}",
            $"/AdminUsers/RemoveOrganizer/{existingOrganizer.Id}",
            $"/AdminCategories/DeleteConfirmed/{unusedCategoryId}"
        };
        foreach (var path in commands)
        {
            using var wrongMethod = await admin.GetAsync(path);
            Assert.Contains(wrongMethod.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
            await AssertUnchangedAsync();
        }
        foreach (var path in commands.Concat(new[] { "/AdminCategories/Create", $"/AdminCategories/Edit/{item.CategoryId}" }))
        {
            using var denied = await PostAsync(organizer, path, token);
            Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
            Assert.StartsWith("/Account/AccessDenied", new Uri(organizer.BaseAddress!, denied.Headers.Location!).PathAndQuery);
        }
        await AssertUnchangedAsync();

        async Task AssertUnchangedAsync()
        {
            await using var scope = fixture.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.Equivalent(item, await db.Events.AsNoTracking().SingleAsync(row => row.Id == item.Id), strict: true);
            Assert.Equal("Wrong Method Target", await db.Categories.AsNoTracking().Where(row => row.Id == unusedCategoryId)
                .Select(row => row.Name).SingleAsync());
            var target = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(account.Id));
            Assert.Empty(await users.GetRolesAsync(target));
            var removalTarget = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(existingOrganizer.Id));
            Assert.Equal(new[] { RoleNames.Organizer }, await users.GetRolesAsync(removalTarget));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(11)]
    public async Task AdminEventsPageBoundaries(int count)
    {
        // Use a separate host because this case intentionally replaces the entire event dataset.
        await using var isolated = new AuthenticationHttpFixture();
        await isolated.InitializeAsync();
        var suite = new Lesson08HttpTests(isolated);
        await using (var scope = isolated.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Registrations.ExecuteDeleteAsync();
            await db.Events.ExecuteDeleteAsync();
        }
        await suite.AddEventsAsync(count, "Boundary");
        using var admin = await suite.SignedInAsync(AuthenticationHttpFixture.AdministratorEmail, isolated.AdministratorPassword);
        var html = await admin.GetStringAsync("/Admin/Events");
        Assert.Equal(Math.Min(10, count), Regex.Matches(html, "<article class=\"management-card\">").Count);
        Assert.Equal(count > 10, html.Contains("rel=\"next\""));
        Assert.DoesNotContain("rel=\"prev\"", html);
        Assert.Equal(count == 0, html.Contains("No Events have been created."));
    }

    [Fact]
    public async Task AdminEventsPageStateAndCancellationPreserveOwnerAndRegistrations()
    {
        await using var isolated = new AuthenticationHttpFixture();
        await isolated.InitializeAsync();
        var suite = new Lesson08HttpTests(isolated);
        await using (var scope = isolated.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Registrations.ExecuteDeleteAsync();
            await db.Events.ExecuteDeleteAsync();
        }
        var second = await suite.CreateAccountAsync("Paging Second Organizer", RoleNames.Organizer);
        var events = (await suite.AddEventsAsync(29, "Paging A"))
            .Concat(await suite.AddEventsAsync(28, "Paging B", second.Id)).ToArray();
        var candidate = events.Skip(29).First(item => item.Status == EventStatus.Published);
        await using (var scope = isolated.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Registrations.Add(new Registration { EventId = candidate.Id, UserId = second.Id, CreatedAt = suite.Now });
            await db.SaveChangesAsync();
        }
        using var admin = await suite.SignedInAsync(AuthenticationHttpFixture.AdministratorEmail, isolated.AdministratorPassword);
        foreach (var size in new[] { 10, 25, 50 })
        {
            var first = await admin.GetStringAsync($"/Admin/Events?page=bad&pageSize={size}");
            Assert.Contains($"Showing 1–{size} of 57 Events.", first);
            Assert.Equal(events.Take(size).Select(item => item.Title), CardTitles(first));
            var last = await admin.GetStringAsync($"/Admin/Events?page=999&pageSize={size}");
            var offset = (56 / size) * size;
            Assert.Contains($"Showing {offset + 1}–57 of 57 Events.", last);
            Assert.Equal(events.Skip(offset).Select(item => item.Title), CardTitles(last));
            Assert.DoesNotContain("rel=\"next\"", last);
        }
        foreach (var invalid in new[] { "", "15", "bad", "10&pageSize=25" })
        {
            using var refused = await admin.GetAsync($"/Admin/Events?pageSize={invalid}");
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("Return to Administrator Event Oversight", await refused.Content.ReadAsStringAsync());
        }
        const string page = "/Admin/Events?page=2&pageSize=25";
        var html = await admin.GetStringAsync(page);
        Assert.Contains("Paging Second Organizer", html);
        Assert.Contains("<dd>Draft</dd>", html);
        Assert.Contains("<dd>Cancelled</dd>", html);
        Assert.Contains("<dd>Published</dd>", html);
        var path = $"/Admin/CancelEvent/{candidate.Id}?page=2&pageSize=25";
        using var invalidToken = await PostAsync(admin, path, new());
        Assert.Equal(HttpStatusCode.BadRequest, invalidToken.StatusCode);
        Assert.Equal(EventStatus.Published, (await suite.ReadEventAsync(candidate.Id)).Status);
        using var missing = await PostAsync(admin, "/Admin/CancelEvent/2147483647", Token(html));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var cancelled = await PostAsync(admin, path, Token(html));
        AssertRedirect(cancelled, page);
        Assert.Contains("was cancelled by an Administrator", await admin.GetStringAsync(page));
        var saved = await suite.ReadEventAsync(candidate.Id);
        Assert.Equal(EventStatus.Cancelled, saved.Status);
        Assert.Equal(second.Id, saved.OrganizerId);
        await using var verification = isolated.Services.CreateAsyncScope();
        Assert.Equal(1, await verification.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Registrations.CountAsync(row => row.EventId == candidate.Id));
    }

    [Theory]
    [InlineData(EventStatus.Draft, 1)]
    [InlineData(EventStatus.Cancelled, 1)]
    [InlineData(EventStatus.Published, 0)]
    [InlineData(EventStatus.Published, -1)]
    public async Task AdminCancellationRefusesIneligibleRows(EventStatus status, int seconds)
    {
        var item = (await AddEventsAsync(1, "Ineligible", status: status, start: Now.AddSeconds(seconds)))[0];
        using var admin = await SignedInAsync(AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        var token = Token(await admin.GetStringAsync("/Admin/Events"));
        using var refused = await PostAsync(admin, $"/Admin/CancelEvent/{item.Id}?page=-3&pageSize=13", token);
        AssertRedirect(refused, "/Admin/Events?page=1&pageSize=10");
        var html = await admin.GetStringAsync("/Admin/Events");
        Assert.Contains(status == EventStatus.Published ? "only before it starts" : "Only a Published Event", html);
        Assert.Equivalent(item, await ReadEventAsync(item.Id), strict: true);
    }

    [Fact]
    public async Task OrganizerRoleCommandsChangeOnlyOrganizerMembership()
    {
        var target = await CreateAccountAsync("Role Target", RoleNames.Administrator);
        var owned = (await AddEventsAsync(1, "Stable Owner", target.Id))[0];
        using var admin = await SignedInAsync(AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        var token = Token(await admin.GetStringAsync("/AdminUsers"));
        var grant = $"/AdminUsers/GrantOrganizer/{target.Id}";
        var remove = $"/AdminUsers/RemoveOrganizer/{target.Id}";
        using var noToken = await PostAsync(admin, grant, new());
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        using var missing = await PostAsync(admin, "/AdminUsers/GrantOrganizer/missing", token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var added = await PostAsync(admin, grant, token);
        AssertRedirect(added, "/AdminUsers");
        using var promoted = await SignedInAsync(target.Email!, target.Password);
        Assert.Contains(owned.Title, await promoted.GetStringAsync("/Events/Manage"));
        using var repeatGrant = await PostAsync(admin, grant, token);
        AssertRedirect(repeatGrant, "/AdminUsers");
        Assert.Contains("already has Organizer", await admin.GetStringAsync("/AdminUsers"));
        using var removed = await PostAsync(admin, remove, token);
        AssertRedirect(removed, "/AdminUsers");
        using var demoted = await SignedInAsync(target.Email!, target.Password);
        await AssertDeniedAsync(demoted, "/Events/Manage");
        Assert.Contains("Administration", await demoted.GetStringAsync("/Admin"));
        using var repeatRemove = await PostAsync(admin, remove, token);
        AssertRedirect(repeatRemove, "/AdminUsers");
        Assert.Contains("does not currently have Organizer", await admin.GetStringAsync("/AdminUsers"));
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(target.Id));
        Assert.Equal(target.DisplayName, user.DisplayName);
        Assert.Equal(target.Email, user.Email);
        Assert.Equal(new[] { RoleNames.Administrator }, await users.GetRolesAsync(user));
        Assert.Equal(target.Id, (await ReadEventAsync(owned.Id)).OrganizerId);
    }

    [Fact]
    public async Task RemoveOrganizerRejectsMissingTokenAndUnknownUser()
    {
        var target = await CreateAccountAsync("Protected Organizer", RoleNames.Organizer);
        using var admin = await SignedInAsync(AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        var token = Token(await admin.GetStringAsync("/AdminUsers"));
        using var noToken = await PostAsync(admin, $"/AdminUsers/RemoveOrganizer/{target.Id}", new());
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        using var missing = await PostAsync(admin, "/AdminUsers/RemoveOrganizer/missing", token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var saved = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(target.Id));
        Assert.Equal(new[] { RoleNames.Organizer }, await users.GetRolesAsync(saved));
    }

    [Theory]
    [InlineData("GrantOrganizer", "granted")]
    [InlineData("RemoveOrganizer", "removed")]
    public async Task IdentityFailureReturnsControlledFeedbackAndKeepsMembership(string action, string verb)
    {
        var validator = new ControlledUserValidator();
        await using var isolated = new AuthenticationHttpFixture();
        await isolated.InitializeAsync(services => services.AddSingleton<IUserValidator<ApplicationUser>>(validator));
        var suite = new Lesson08HttpTests(isolated);
        var existingRoles = action == "RemoveOrganizer"
            ? new[] { RoleNames.Administrator, RoleNames.Organizer }
            : new[] { RoleNames.Administrator };
        var target = await suite.CreateAccountAsync("Identity Failure Target", existingRoles);
        validator.RejectedUserId = target.Id;

        using var admin = await suite.SignedInAsync(AuthenticationHttpFixture.AdministratorEmail, isolated.AdministratorPassword);
        var token = Token(await admin.GetStringAsync("/AdminUsers"));
        using var failed = await PostAsync(admin, $"/AdminUsers/{action}/{target.Id}", token);
        AssertRedirect(failed, "/AdminUsers");
        var html = await admin.GetStringAsync("/AdminUsers");
        Assert.Contains($"Organizer access could not be {verb}.", html);
        Assert.DoesNotContain("Injected validator detail", html);
        Assert.Equal(1, validator.Rejections);
        await using var scope = isolated.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var saved = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(target.Id));
        Assert.Equal(existingRoles.Order(), (await users.GetRolesAsync(saved)).Order());
    }

    private sealed class ControlledUserValidator : IUserValidator<ApplicationUser>
    {
        public string? RejectedUserId { get; set; }
        public int Rejections { get; private set; }

        public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
        {
            if (user.Id != RejectedUserId)
            {
                return Task.FromResult(IdentityResult.Success);
            }

            Rejections++;
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Description = "Injected validator detail" }));
        }
    }

    private DateTime Now => fixture.Services.GetRequiredService<TimeProvider>().GetLocalNow().DateTime;

    private async Task<HttpClient> SignedInAsync(string email, string password)
    {
        var client = fixture.CreateClient();
        using var login = await LoginAsync(client, email, password);
        AssertRedirect(login, "/Events");
        return client;
    }

    private async Task<TestAccount> CreateAccountAsync(string displayName, params string[] roles)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        var user = new ApplicationUser { Email = email, UserName = email, DisplayName = displayName };
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        Assert.True((await users.AddToRolesAsync(user, roles)).Succeeded);
        return new TestAccount(user.Id, email, displayName, password);
    }

    private async Task<Event[]> AddEventsAsync(int count, string title, string organizerId = "seed-organizer-001",
        EventStatus? status = null, DateTime? start = null)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var categoryId = await db.Categories.Where(category => category.Name == "Academic").Select(category => category.Id).SingleAsync();
        var when = start ?? Now.AddDays(30);
        var events = Enumerable.Range(1, count).Select(index => new Event
        {
            Title = $"{title} {index:D2}", Description = "Lesson 08 fixture", Location = "Campus",
            Capacity = 4, StartDateTime = when, EndDateTime = when.AddHours(1), CreatedAt = Now,
            OrganizerId = organizerId, CategoryId = categoryId, Status = status ?? (EventStatus)((index - 1) % 3)
        }).ToArray();
        db.Events.AddRange(events);
        await db.SaveChangesAsync();
        return events;
    }

    private async Task<Event> ReadEventAsync(int id)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Events.AsNoTracking()
            .SingleAsync(item => item.Id == id);
    }

    private static IEnumerable<string> CardTitles(string html) =>
        Regex.Matches(html, "<article class=\"management-card\">\\s*<h2>(.*?)</h2>")
            .Select(match => match.Groups[1].Value);

    private static Dictionary<string, string> Token(string html) => new() { ["__RequestVerificationToken"] = ReadToken(html) };

    private sealed record TestAccount(string Id, string Email, string DisplayName, string Password);
}
