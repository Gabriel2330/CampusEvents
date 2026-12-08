using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;
using static CampusEvents.Tests.AuthenticationHttpTests;

namespace CampusEvents.Tests;

public class OrganizerEventHttpTests(AuthenticationHttpFixture fixture, ITestOutputHelper output)
    : IClassFixture<AuthenticationHttpFixture>
{
    [Fact]
    public async Task Manage_OrganizerSeesOwnEventsInAllStatesWithDraftOnlyEdit()
    {
        int[] ownDraftIds;
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var draft = await db.Events.SingleAsync(campusEvent => campusEvent.Title == "Welcome Mixer Planning Draft");
            db.Events.Add(new Event
            {
                Title = "Another organizer's draft",
                Description = draft.Description,
                Location = draft.Location,
                StartDateTime = draft.StartDateTime,
                EndDateTime = draft.EndDateTime,
                CreatedAt = draft.CreatedAt,
                Capacity = draft.Capacity,
                Status = EventStatus.Draft,
                CategoryId = draft.CategoryId,
                Organizer = new ApplicationUser { DisplayName = "Other Organizer" }
            });
            await db.SaveChangesAsync();
            ownDraftIds = await db.Events
                .Where(campusEvent => campusEvent.OrganizerId == draft.OrganizerId && campusEvent.Status == EventStatus.Draft)
                .OrderBy(campusEvent => campusEvent.StartDateTime)
                .ThenBy(campusEvent => campusEvent.Id)
                .Select(campusEvent => campusEvent.Id).ToArrayAsync();
        }

        using var client = fixture.CreateClient();
        using var login = await LoginAsync(client, AuthenticationHttpFixture.OrganizerEmail,
            fixture.OrganizerPassword, "/Events/Manage");
        AssertRedirect(login, "/Events/Manage");
        var html = await client.GetStringAsync("/Events/Manage");
        Assert.Contains("<h1>Manage My Events</h1>", html);
        Assert.Contains("href=\"/Events/Create\">Create Event</a>", html);
        Assert.Contains("href=\"/Events/Manage\">Organizer Events</a>", html);
        Assert.Contains("Alumni Panel Archive", html);
        Assert.Contains("Welcome Mixer Planning Draft", html);
        Assert.Contains("Outdoor Movie Night", html);
        Assert.DoesNotContain("Another organizer", html);
        Assert.Contains("<dd>Published</dd>", html);
        Assert.Contains("<dd>Draft</dd>", html);
        Assert.Contains("<dd>Cancelled</dd>", html);
        Assert.Matches("Welcome Mixer Planning Draft</h2>\\s*<dl class=\"event-meta\">(?:(?!</dl>).)*" +
            "<dt>Location</dt>\\s*<dd>Student Center</dd>", html.ReplaceLineEndings(" "));
        Assert.Equal(ownDraftIds, Regex.Matches(html, "href=\"/Events/Edit/([0-9]+)\"")
            .Select(link => int.Parse(link.Groups[1].Value)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Manage_DeniesAnAuthenticatedUserWithoutOrganizerRole(bool administrator)
    {
        using var client = fixture.CreateClient();
        var email = administrator ? AuthenticationHttpFixture.AdministratorEmail : NewEmail();
        var password = administrator ? fixture.AdministratorPassword : AuthenticationHttpFixture.NewPassword();
        if (!administrator)
        {
            using var registration = await RegisterAsync(client, email, password, password);
            AssertRedirect(registration, "/Events");
        }

        using var login = await LoginAsync(client, email, password);
        AssertRedirect(login, "/Events");
        await AssertDeniedAsync(client, "/Events/Manage");
        Assert.DoesNotContain("Organizer Events", await client.GetStringAsync("/Events"));
    }

    [Fact]
    public async Task Manage_ChallengesAnonymousUserAndLeavesCatalogPublic()
    {
        using var client = fixture.CreateClient();
        using var challenge = await client.GetAsync("/Events/Manage");
        AssertLoginChallenge(challenge, "/Events/Manage");
        Assert.DoesNotContain("Organizer Events", await client.GetStringAsync("/Events"));
        Assert.Contains("Library Research Night", await client.GetStringAsync($"/Events/Details/{fixture.PublicEventId}"));
    }

    [Fact]
    public async Task Manage_ShowsEmptyStateForAnOrganizerWithoutEvents()
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var registration = await RegisterAsync(client, email, password, password);
        AssertRedirect(registration, "/Events");
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(email));
            Assert.True((await users.AddToRoleAsync(user, RoleNames.Organizer)).Succeeded);
        }

        using var login = await LoginAsync(client, email, password);
        AssertRedirect(login, "/Events");
        var html = await client.GetStringAsync("/Events/Manage");
        Assert.Contains("You have no events to manage.", html);
        Assert.DoesNotContain("Welcome Mixer Planning Draft", html);
    }

    [Fact]
    public async Task CreateEvent_RequiresAllInputsAndReloadsSortedCategories()
    {
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var form = await client.GetStringAsync("/Events/Create");
        var categoryPositions = new[] { "Academic", "Career", "Social" }
            .Select(name => form.IndexOf($">{name}</option>", StringComparison.Ordinal)).ToArray();
        Assert.All(categoryPositions, position => Assert.True(position >= 0));
        Assert.Equal(categoryPositions.Order(), categoryPositions);
        Assert.Contains("href=\"/Events/Manage\">Cancel</a>", form);

        var count = await CountEventsAsync();
        using var response = await PostAsync(client, "/Events/Create", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(form)
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        foreach (var label in new[] { "Title", "Description", "Category", "Location", "Start date and time", "End date and time", "Capacity" })
        {
            Assert.Contains($"The {label} field is required.", html);
        }
        Assert.Contains(">Academic</option>", html);
        Assert.Equal(count, await CountEventsAsync());
    }

    [Theory]
    [InlineData("EndDateTime", "2027-01-10T10:00", "End date and time must be after start date and time.")]
    [InlineData("EndDateTime", "2027-01-10T09:00", "End date and time must be after start date and time.")]
    [InlineData("Capacity", "0", "The field Capacity must be between")]
    [InlineData("Capacity", "-2", "The field Capacity must be between")]
    [InlineData("CategoryId", "0", "The field Category must be between")]
    [InlineData("CategoryId", "2147483647", "Select an existing category.")]
    public async Task CreateEvent_RejectsInvalidInputWithoutPersisting(string field, string value, string message)
    {
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var values = await CreateEventValuesAsync(client, "Invalid event");
        values[field] = value;
        var count = await CountEventsAsync();

        using var response = await PostAsync(client, "/Events/Create", values);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains(message, html);
        Assert.Contains("value=\"Invalid event\"", html);
        Assert.Contains("value=\"Campus Library\"", html);
        Assert.Contains(">Academic</option>", html);
        if (field != "CategoryId")
        {
            Assert.Matches($"<option(?=[^>]*value=\"{values["CategoryId"]}\")(?=[^>]*selected=\"selected\")[^>]*>Academic</option>", html);
        }
        Assert.Equal(count, await CountEventsAsync());
    }

    [Fact]
    public async Task CreateEvent_PersistsOnlyAllowedFieldsAndKeepsDraftOutOfPublicCatalog()
    {
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var title = $"Draft workshop {Guid.NewGuid():N}";
        var values = await CreateEventValuesAsync(client, $"  {title}  ");
        values["Description"] = "  Draft description  ";
        values["Location"] = "  Campus Library  ";
        values["Id"] = "2147483647";
        values["OrganizerId"] = "seed-administrator-001";
        values["Status"] = "Published";
        values["CreatedAt"] = "2001-01-01T01:00";
        var count = await CountEventsAsync();

        using var response = await PostAsync(client, "/Events/Create", values);
        AssertRedirect(response, "/Events/Manage");
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var saved = await db.Events.SingleAsync(campusEvent => campusEvent.Title == title);
        Assert.Equal(count + 1, await db.Events.CountAsync());
        Assert.NotEqual(int.MaxValue, saved.Id);
        Assert.Equal("seed-organizer-001", saved.OrganizerId);
        Assert.Equal(EventStatus.Draft, saved.Status);
        Assert.Equal(clock.GetLocalNow().DateTime, saved.CreatedAt);
        Assert.Equal("Draft description", saved.Description);
        Assert.Equal("Campus Library", saved.Location);
        Assert.Equal(int.Parse(values["CategoryId"]), saved.CategoryId);
        Assert.Equal(new DateTime(2027, 1, 10, 10, 0, 0), saved.StartDateTime);
        Assert.Equal(new DateTime(2027, 1, 10, 11, 0, 0), saved.EndDateTime);
        Assert.Equal(20, saved.Capacity);

        Assert.Contains(title, await client.GetStringAsync("/Events/Manage"));
        using var visitor = fixture.CreateClient();
        var catalog = await visitor.GetStringAsync(QueryHelpers.AddQueryString("/Events", "search", title));
        Assert.DoesNotContain(title + "</a>", catalog);
        Assert.Contains("No upcoming published events match your filters.", catalog);
        using var details = await visitor.GetAsync($"/Events/Details/{saved.Id}");
        Assert.Equal(HttpStatusCode.NotFound, details.StatusCode);
    }

    [Fact]
    public async Task CreateEvent_RejectsAnOrganizerPostWithoutAntiforgery()
    {
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var values = await CreateEventValuesAsync(client, "Missing antiforgery token");
        values.Remove("__RequestVerificationToken");
        var count = await CountEventsAsync();

        using var response = await PostAsync(client, "/Events/Create", values);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(count, await CountEventsAsync());
    }

    [Fact]
    public async Task CreateEvent_DeniesAdministratorAccessAndDoesNotPersist()
    {
        using var client = fixture.CreateClient();
        using var login = await LoginAsync(client, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        AssertRedirect(login, "/Events");
        var count = await CountEventsAsync();
        await AssertDeniedAsync(client, "/Events/Create");
        using var post = await PostAsync(client, "/Events/Create", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.StartsWith("https://localhost/Account/AccessDenied", post.Headers.Location?.OriginalString);
        Assert.Equal(count, await CountEventsAsync());
    }

    [Fact]
    public async Task EditEvent_LoadsOwnDraftAndUpdatesOnlyAllowedFieldsFromRoute()
    {
        var draft = await SeedEventForEditAsync(EventStatus.Draft);
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var path = $"/Events/Edit/{draft.Id}";
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        Assert.Contains("<h1>Edit Draft Event</h1>", html);
        Assert.Contains($"action=\"{path}\"", html);
        Assert.Contains($"value=\"{draft.Title}\"", html);
        Assert.Contains($"value=\"{draft.Location}\"", html);
        Assert.Contains(draft.Description, html);
        Assert.Contains("2027-02-01T10:00", html);
        Assert.Contains("2027-02-01T11:00", html);
        Assert.Contains($"value=\"{draft.Capacity}\"", html);
        Assert.Matches($"<option(?=[^>]*value=\"{draft.CategoryId}\")(?=[^>]*selected=\"selected\")[^>]*>Academic</option>", html);
        Assert.DoesNotContain("name=\"OrganizerId\"", html);
        Assert.DoesNotContain("name=\"Status\"", html);
        Assert.DoesNotContain("name=\"CreatedAt\"", html);

        var title = $"Edited draft {Guid.NewGuid():N}";
        var careerId = await CategoryIdAsync("Career");
        var values = EventFormValues($"  {title}  ", careerId, ReadToken(html));
        values["Description"] = "  New description  ";
        values["Location"] = "  New location  ";
        values["Id"] = int.MaxValue.ToString();
        values["OrganizerId"] = "seed-administrator-001";
        values["Status"] = "Published";
        values["CreatedAt"] = "2001-01-01T01:00";
        var count = await CountEventsAsync();
        using var save = await PostAsync(client, path, values);
        AssertRedirect(save, "/Events/Manage");
        Assert.Equal(count, await CountEventsAsync());

        var saved = await ReadEventAsync(draft.Id);
        Assert.Equal(draft.Id, saved.Id);
        Assert.Equal(draft.OrganizerId, saved.OrganizerId);
        Assert.Equal(draft.Status, saved.Status);
        Assert.Equal(draft.CreatedAt, saved.CreatedAt);
        Assert.Equal(title, saved.Title);
        Assert.Equal("New description", saved.Description);
        Assert.Equal("New location", saved.Location);
        Assert.Equal(careerId, saved.CategoryId);
        Assert.Equal(new DateTime(2027, 1, 10, 10, 0, 0), saved.StartDateTime);
        Assert.Equal(new DateTime(2027, 1, 10, 11, 0, 0), saved.EndDateTime);
        Assert.Equal(20, saved.Capacity);
        Assert.Contains(title, await client.GetStringAsync("/Events/Manage"));

        using var visitor = fixture.CreateClient();
        Assert.Contains("No upcoming published events match your filters.",
            await visitor.GetStringAsync(QueryHelpers.AddQueryString("/Events", "search", title)));
        using var details = await visitor.GetAsync($"/Events/Details/{draft.Id}");
        Assert.Equal(HttpStatusCode.NotFound, details.StatusCode);
    }

    [Theory]
    [InlineData(EventStatus.Draft, true)]
    [InlineData(EventStatus.Published, false)]
    [InlineData(EventStatus.Cancelled, false)]
    [InlineData(null, false)]
    public async Task EditEvent_RejectsIneligibleGetAndATamperedPostUrl(EventStatus? status, bool foreignOwner)
    {
        var draft = await SeedEventForEditAsync(EventStatus.Draft);
        var target = status is { } targetStatus ? await SeedEventForEditAsync(targetStatus, foreignOwner) : null;
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var form = await client.GetStringAsync($"/Events/Edit/{draft.Id}");
        var values = EventFormValues("Attempted overwrite", draft.CategoryId, ReadToken(form));
        // The model has no Id and a permitted form cannot authorize another route ID.
        values["Id"] = draft.Id.ToString();
        var attemptedPath = $"/Events/Edit/{target?.Id ?? int.MaxValue}";
        using var get = await client.GetAsync(attemptedPath);
        using var post = await PostAsync(client, attemptedPath, values);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
        if (target is not null)
        {
            Assert.Equivalent(target, await ReadEventAsync(target.Id), strict: true);
        }
    }

    [Theory]
    [InlineData("EndDateTime", "2027-01-10T09:00", "End date and time must be after start date and time.")]
    [InlineData("CategoryId", "2147483647", "Select an existing category.")]
    public async Task EditEvent_RetainsInvalidInputWithoutPartialChanges(string field, string value, string error)
    {
        var draft = await SeedEventForEditAsync(EventStatus.Draft);
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var path = $"/Events/Edit/{draft.Id}";
        var values = EventFormValues("Attempted edit", draft.CategoryId, ReadToken(await client.GetStringAsync(path)));
        values[field] = value;
        using var response = await PostAsync(client, path, values);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(error, html);
        Assert.Contains("value=\"Attempted edit\"", html);
        Assert.Contains(">Academic</option>", html);
        Assert.Contains($"action=\"{path}\"", html);
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
    }

    [Theory]
    [InlineData(EventStatus.Published)]
    [InlineData(EventStatus.Cancelled)]
    public async Task EditEvent_RejectsAStatusChangeBetweenGetAndPost(EventStatus newStatus)
    {
        var draft = await SeedEventForEditAsync(EventStatus.Draft);
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var path = $"/Events/Edit/{draft.Id}";
        var values = EventFormValues("Stale update", draft.CategoryId, ReadToken(await client.GetStringAsync(path)));
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Simulate an external state change without introducing a status-changing endpoint.
            var count = await db.Events.Where(campusEvent => campusEvent.Id == draft.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(campusEvent => campusEvent.Status, newStatus));
            Assert.Equal(1, count);
        }

        using var response = await PostAsync(client, path, values);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        draft.Status = newStatus;
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
    }

    [Fact]
    public async Task EditEvent_RejectsAnOrganizerPostWithoutAntiforgery()
    {
        var draft = await SeedEventForEditAsync(EventStatus.Draft);
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var path = $"/Events/Edit/{draft.Id}";
        var values = EventFormValues("Missing token edit", draft.CategoryId, ReadToken(await client.GetStringAsync(path)));
        values.Remove("__RequestVerificationToken");
        using var response = await PostAsync(client, path, values);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
    }

    [Fact]
    public async Task EditEvent_ChallengesVisitorsAndDeniesAdministratorsWithoutOrganizerRole()
    {
        var draft = await SeedEventForEditAsync(EventStatus.Draft);
        var path = $"/Events/Edit/{draft.Id}";
        using var visitor = fixture.CreateClient();
        using var challenge = await visitor.GetAsync(path);
        AssertLoginChallenge(challenge, path);
        using var client = fixture.CreateClient();
        using var login = await LoginAsync(client, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        AssertRedirect(login, "/Events");
        await AssertDeniedAsync(client, path);
        using var post = await PostAsync(client, path, new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.StartsWith("https://localhost/Account/AccessDenied", post.Headers.Location?.OriginalString);
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
    }

    [Fact]
    public async Task CreateEvent_RejectsEqualTimesAndPreservesFormAndEntireDataset()
    {
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var form = await client.GetStringAsync("/Events/Create");
        var values = EventFormValues("Chronology boundary", await CategoryIdAsync("Academic"), ReadToken(form));
        var before = await ReadEventsAsync();
        var options = ReadCategoryOptions(form);
        Assert.NotEmpty(options);

        foreach (var end in new[] { values["StartDateTime"], "2027-01-10T09:00" })
        {
            values["EndDateTime"] = end;
            using var response = await PostAsync(client, "/Events/Create", values);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Matches("data-valmsg-for=\"EndDateTime\"[^>]*>End date and time must be after start date and time.", html);
            foreach (var field in new[] { "Title", "Location", "Capacity" })
            {
                Assert.Equal(values[field], ReadInputValue(html, field));
            }
            foreach (var field in new[] { "StartDateTime", "EndDateTime" })
            {
                Assert.Equal(DateTime.Parse(values[field]), DateTime.Parse(ReadInputValue(html, field)));
            }
            var description = Regex.Match(html, "<textarea[^>]*name=\"Description\"[^>]*>(.*?)</textarea>", RegexOptions.Singleline);
            Assert.Equal(values["Description"], WebUtility.HtmlDecode(description.Groups[1].Value.Trim()));
            Assert.Equal(options, ReadCategoryOptions(html));
            Assert.Matches($"<option(?=[^>]*value=\"{values["CategoryId"]}\")(?=[^>]*selected=\"selected\")[^>]*>Academic</option>", html);
            Assert.Equivalent(before, await ReadEventsAsync(), strict: true);
            output.WriteLine($"Start={values["StartDateTime"]}, End={end}: HTTP 200; chronology error, all input and category options retained, {before.Count} SQL rows unchanged.");
        }
    }

    private static string[] ReadCategoryOptions(string html)
    {
        var select = Regex.Match(html, "<select[^>]*name=\"CategoryId\"[^>]*>(.*?)</select>", RegexOptions.Singleline);
        return Regex.Matches(select.Groups[1].Value, "<option[^>]*value=\"([^\"]*)\"[^>]*>([^<]*)</option>")
            .Select(option => $"{option.Groups[1].Value}:{option.Groups[2].Value}").ToArray();
    }

    private async Task<List<Event>> ReadEventsAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Events.AsNoTracking().OrderBy(campusEvent => campusEvent.Id).ToListAsync();
    }

    [Fact]
    public async Task CreateEvent_RejectsFractionalCapacityWithoutPersisting()
    {
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var values = await CreateEventValuesAsync(client, "Fractional capacity audit");
        values["Capacity"] = "1.5";
        var count = await CountEventsAsync();

        using var response = await PostAsync(client, "/Events/Create", values);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("data-valmsg-for=\"Capacity\"", html);
        Assert.Contains("The value '1.5' is not valid for Capacity.", WebUtility.HtmlDecode(html));
        Assert.Equal(count, await CountEventsAsync());
    }

    [Fact]
    public async Task EditEvent_TwoOrganizersCannotRetargetDraftsOrOverwriteProtectedFields()
    {
        using var firstClient = fixture.CreateClient();
        await SignInOrganizerAsync(firstClient);
        var own = await SeedEventForEditAsync(EventStatus.Draft);
        using var secondClient = fixture.CreateClient();
        var secondEmail = NewEmail();
        var secondPassword = AuthenticationHttpFixture.NewPassword();
        using var register = await RegisterAsync(secondClient, secondEmail, secondPassword, secondPassword);
        AssertRedirect(register, "/Events");
        string secondOrganizerId;
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var secondUser = Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(secondEmail));
            secondOrganizerId = secondUser.Id;
            Assert.True((await users.AddToRoleAsync(secondUser, RoleNames.Organizer)).Succeeded);
        }

        using var login = await LoginAsync(secondClient, secondEmail, secondPassword);
        AssertRedirect(login, "/Events");
        var secondTitle = $"Second organizer draft {Guid.NewGuid():N}";
        var secondValues = await CreateEventValuesAsync(secondClient, secondTitle);
        secondValues["OrganizerId"] = own.OrganizerId;
        secondValues["Status"] = nameof(EventStatus.Published);
        var beforeCreate = await ReadEventsAsync();
        using var create = await PostAsync(secondClient, "/Events/Create", secondValues);
        AssertRedirect(create, "/Events/Manage");
        int foreignId;
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            foreignId = await db.Events.Where(campusEvent => campusEvent.Title == secondTitle)
                .Select(campusEvent => campusEvent.Id).SingleAsync();
        }

        var foreign = await ReadEventAsync(foreignId);
        Assert.Equal(secondOrganizerId, foreign.OrganizerId);
        Assert.NotEqual(own.OrganizerId, foreign.OrganizerId);
        Assert.Equal(EventStatus.Draft, foreign.Status);
        var afterCreate = await ReadEventsAsync();
        Assert.Equal(beforeCreate.Count + 1, afterCreate.Count);
        Assert.Equivalent(beforeCreate, afterCreate.Where(row => row.Id != foreignId).ToList(), strict: true);
        output.WriteLine($"POST /Events/Create with owner={own.OrganizerId} and status=Published: HTTP 302 to Manage; SQL {beforeCreate.Count} -> {afterCreate.Count}; new ID={foreign.Id}, owner matches signed-in second Organizer, status={foreign.Status}; prior rows unchanged.");
        var foreignPath = $"/Events/Edit/{foreign.Id}";
        Assert.Contains(secondTitle, await secondClient.GetStringAsync(foreignPath));
        var ownPath = $"/Events/Edit/{own.Id}";
        var values = EventFormValues("Accepted title update", own.CategoryId,
            ReadToken(await firstClient.GetStringAsync(ownPath)));

        // A valid token and an owned form ID do not authorize the foreign route.
        values["Id"] = own.Id.ToString();
        using var rejected = await PostAsync(firstClient, foreignPath, values);
        Assert.Equal(HttpStatusCode.NotFound, rejected.StatusCode);
        Assert.Equivalent(own, await ReadEventAsync(own.Id), strict: true);
        Assert.Equivalent(foreign, await ReadEventAsync(foreign.Id), strict: true);
        output.WriteLine($"POST {foreignPath} with own ID {own.Id} in body: HTTP 404; both SQL rows unchanged.");

        values["Id"] = foreign.Id.ToString();
        values["OrganizerId"] = foreign.OrganizerId;
        values["Status"] = "Published";
        values["CreatedAt"] = "2001-01-01T01:00";
        using var accepted = await PostAsync(firstClient, ownPath, values);
        AssertRedirect(accepted, "/Events/Manage");
        var saved = await ReadEventAsync(own.Id);
        Assert.Equal("Accepted title update", saved.Title);
        Assert.Equal(own.Id, saved.Id);
        Assert.Equal(own.OrganizerId, saved.OrganizerId);
        Assert.Equal(own.Status, saved.Status);
        Assert.Equal(own.CreatedAt, saved.CreatedAt);
        Assert.Equivalent(foreign, await ReadEventAsync(foreign.Id), strict: true);
        output.WriteLine($"POST {ownPath} with foreign body ID {foreign.Id} and protected values: HTTP 302 to Manage; " +
            $"stored ID={saved.Id}, owner={saved.OrganizerId}, status={saved.Status}, CreatedAt={saved.CreatedAt:s}. " +
            "Editable title updated; foreign row unchanged.");
    }

    private async Task<Event> SeedEventForEditAsync(EventStatus status, bool foreignOwner = false)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var organizerId = "seed-organizer-001";
        if (foreignOwner)
        {
            var email = NewEmail();
            var other = new ApplicationUser { DisplayName = "Other Organizer", Email = email, UserName = email };
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(other)).Succeeded);
            Assert.True((await users.AddToRoleAsync(other, RoleNames.Organizer)).Succeeded);
            organizerId = other.Id;
        }

        var draft = new Event
        {
            Title = $"Edit fixture {Guid.NewGuid():N}",
            Description = "Original description",
            Location = "Original location",
            StartDateTime = new DateTime(2027, 2, 1, 10, 0, 0),
            EndDateTime = new DateTime(2027, 2, 1, 11, 0, 0),
            CreatedAt = new DateTime(2026, 12, 8, 13, 0, 0),
            Capacity = 35,
            CategoryId = await db.Categories.Where(category => category.Name == "Academic").Select(category => category.Id).SingleAsync(),
            OrganizerId = organizerId,
            Status = status
        };
        db.Events.Add(draft);
        await db.SaveChangesAsync();
        return await ReadEventAsync(draft.Id);
    }

    private async Task<Event> ReadEventAsync(int id)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Events.AsNoTracking().SingleAsync(campusEvent => campusEvent.Id == id);
    }

    private async Task SignInOrganizerAsync(HttpClient client)
    {
        using var login = await LoginAsync(client, AuthenticationHttpFixture.OrganizerEmail, fixture.OrganizerPassword);
        AssertRedirect(login, "/Events");
    }

    private async Task<int> CountEventsAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Events.CountAsync();
    }

    private async Task<Dictionary<string, string>> CreateEventValuesAsync(HttpClient client, string title)
        => EventFormValues(title, await CategoryIdAsync("Academic"), ReadToken(await client.GetStringAsync("/Events/Create")));

    private async Task<int> CategoryIdAsync(string name)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Categories.Where(category => category.Name == name).Select(category => category.Id).SingleAsync();
    }

    private static Dictionary<string, string> EventFormValues(string title, int categoryId, string token)
        => new()
        {
            ["Title"] = title,
            ["Description"] = "Draft description",
            ["CategoryId"] = categoryId.ToString(),
            ["Location"] = "Campus Library",
            ["StartDateTime"] = "2027-01-10T10:00",
            ["EndDateTime"] = "2027-01-10T11:00",
            ["Capacity"] = "20",
            ["__RequestVerificationToken"] = token
        };
}
