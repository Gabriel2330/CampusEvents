using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;
using static CampusEvents.Tests.AuthenticationHttpTests;

namespace CampusEvents.Tests;

public class OrganizerEventHttpTests(AuthenticationHttpFixture fixture, ITestOutputHelper output)
    : IClassFixture<AuthenticationHttpFixture>
{
    [Fact]
    public async Task Manage_OrganizerSeesOwnEventsInAllStatesWithEditForDraftAndPublished()
    {
        int[] editableIds;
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
            editableIds = await db.Events
                .Where(campusEvent => campusEvent.OrganizerId == draft.OrganizerId &&
                    (campusEvent.Status == EventStatus.Draft || campusEvent.Status == EventStatus.Published))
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
        Assert.Equal(editableIds, Regex.Matches(html, "href=\"/Events/Edit/([0-9]+)\"")
            .Select(link => int.Parse(link.Groups[1].Value)));
    }

    [Theory]
    [InlineData(EventStatus.Draft, 1)]
    [InlineData(EventStatus.Draft, 0)]
    [InlineData(EventStatus.Draft, -1)]
    [InlineData(EventStatus.Published, 1)]
    [InlineData(EventStatus.Published, 0)]
    [InlineData(EventStatus.Published, -1)]
    [InlineData(EventStatus.Cancelled, 1)]
    public async Task Manage_ShowsExpectedActionsForStatusAndStartTime(EventStatus status, int startOffsetSeconds)
    {
        var clock = fixture.Services.GetRequiredService<TimeProvider>();
        var candidate = await SeedEventAsync(status, start: clock.GetLocalNow().DateTime.AddSeconds(startOffsetSeconds));
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var html = await organizer.GetStringAsync("/Events/Manage");
        var card = Regex.Match(html, $"<li class=\"event-management-item\">\\s*<h2>{Regex.Escape(candidate.Title)}</h2>.*?</li>",
            RegexOptions.Singleline);
        Assert.True(card.Success);
        Assert.Contains("<dt>Location</dt>", card.Value);
        Assert.Contains("<dd>Original location</dd>", card.Value);
        Assert.Equal(status is EventStatus.Published or EventStatus.Cancelled,
            card.Value.Contains($"href=\"/Events/Details/{candidate.Id}\""));
        Assert.Equal(status is EventStatus.Draft or EventStatus.Published,
            card.Value.Contains($"href=\"/Events/Edit/{candidate.Id}\""));
        Assert.Equal(status == EventStatus.Draft,
            card.Value.Contains($"href=\"/Events/Delete/{candidate.Id}\""));
        Assert.Equal(status == EventStatus.Draft && startOffsetSeconds > 0,
            card.Value.Contains($"action=\"/Events/Publish/{candidate.Id}\""));
        Assert.Equal(status == EventStatus.Published && startOffsetSeconds > 0,
            card.Value.Contains($"action=\"/Events/Cancel/{candidate.Id}\""));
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

    [Theory]
    [InlineData(EventStatus.Draft)]
    [InlineData(EventStatus.Published)]
    public async Task EditEvent_LoadsOwnEditableEventAndUpdatesOnlyAllowedFieldsFromRoute(EventStatus status)
    {
        var draft = await SeedEventAsync(status);
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var path = $"/Events/Edit/{draft.Id}";
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        Assert.Contains("<h1>Edit Event</h1>", html);
        Assert.Contains("Use this form to update an owned Draft or Published Event.", html);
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

        var title = $"Edited event {Guid.NewGuid():N}";
        var careerId = await CategoryIdAsync("Career");
        var values = EventFormValues($"  {title}  ", careerId, ReadToken(html));
        values["Description"] = "  New description  ";
        values["Location"] = "  New location  ";
        values["Id"] = int.MaxValue.ToString();
        values["OrganizerId"] = "seed-administrator-001";
        values["Status"] = status == EventStatus.Draft ? "Published" : "Cancelled";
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
        var manage = await client.GetStringAsync("/Events/Manage");
        Assert.Contains(title, manage);
        Assert.Contains("role=\"status\">Event updated successfully.</p>", manage);
        Assert.DoesNotContain("Event updated successfully.", await client.GetStringAsync("/Events/Manage"));

        using var visitor = fixture.CreateClient();
        var catalog = await visitor.GetStringAsync(QueryHelpers.AddQueryString("/Events", "search", title));
        var detailsPath = $"/Events/Details/{draft.Id}";
        using var details = await visitor.GetAsync(detailsPath);
        if (status == EventStatus.Published)
        {
            Assert.Contains($"href=\"{detailsPath}\"", catalog);
            Assert.Equal(HttpStatusCode.OK, details.StatusCode);
            Assert.Contains(title, await details.Content.ReadAsStringAsync());
        }
        else
        {
            Assert.Contains("No upcoming published events match your filters.", catalog);
            Assert.Equal(HttpStatusCode.NotFound, details.StatusCode);
        }
    }

    [Theory]
    [InlineData(EventStatus.Draft, true)]
    [InlineData(EventStatus.Published, true)]
    [InlineData(EventStatus.Cancelled, false)]
    [InlineData(EventStatus.Cancelled, true)]
    [InlineData(null, false)]
    public async Task EditEvent_RejectsIneligibleGetAndATamperedPostUrl(EventStatus? status, bool foreignOwner)
    {
        var draft = await SeedEventAsync(EventStatus.Draft);
        var target = status is { } targetStatus ? await SeedEventAsync(targetStatus, foreignOwner) : null;
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var form = await client.GetStringAsync($"/Events/Edit/{draft.Id}");
        var values = EventFormValues("Attempted overwrite", draft.CategoryId, ReadToken(form));
        // The model has no Id and a permitted form cannot authorize another route ID.
        values["Id"] = draft.Id.ToString();
        var attemptedPath = $"/Events/Edit/{target?.Id ?? int.MaxValue}";
        using var get = await client.GetAsync(attemptedPath);
        var ownedCancelled = status == EventStatus.Cancelled && !foreignOwner;
        if (ownedCancelled)
        {
            AssertRedirect(get, "/Events/Manage");
            Assert.Contains("role=\"alert\">Cancelled events cannot be edited.</p>",
                await client.GetStringAsync("/Events/Manage"));
        }
        else
        {
            Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        }

        using var post = await PostAsync(client, attemptedPath, values);
        if (ownedCancelled)
        {
            AssertRedirect(post, "/Events/Manage");
            Assert.Contains("role=\"alert\">Cancelled events cannot be edited.</p>",
                await client.GetStringAsync("/Events/Manage"));
            Assert.DoesNotContain("Cancelled events cannot be edited.", await client.GetStringAsync("/Events/Manage"));
        }
        else
        {
            Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        }
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
        if (target is not null)
        {
            Assert.Equivalent(target, await ReadEventAsync(target.Id), strict: true);
        }
    }

    [Theory]
    [InlineData(EventStatus.Draft, "EndDateTime", "2027-01-10T09:00", "End date and time must be after start date and time.")]
    [InlineData(EventStatus.Draft, "CategoryId", "2147483647", "Select an existing category.")]
    [InlineData(EventStatus.Published, "EndDateTime", "2027-01-10T09:00", "End date and time must be after start date and time.")]
    [InlineData(EventStatus.Published, "CategoryId", "2147483647", "Select an existing category.")]
    public async Task EditEvent_RetainsInvalidInputWithoutPartialChanges(EventStatus status, string field, string value, string error)
    {
        var draft = await SeedEventAsync(status);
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
    public async Task EditEvent_UsesCurrentStatusWhenItChangesBetweenGetAndPost(EventStatus newStatus)
    {
        var draft = await SeedEventAsync(EventStatus.Draft);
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
        AssertRedirect(response, "/Events/Manage");
        draft.Status = newStatus;
        var manage = await client.GetStringAsync("/Events/Manage");
        if (newStatus == EventStatus.Published)
        {
            Assert.Contains("role=\"status\">Event updated successfully.</p>", manage);
            draft.Title = values["Title"];
            draft.Description = values["Description"];
            draft.Location = values["Location"];
            draft.StartDateTime = new DateTime(2027, 1, 10, 10, 0, 0);
            draft.EndDateTime = new DateTime(2027, 1, 10, 11, 0, 0);
            draft.Capacity = 20;
        }
        else
        {
            Assert.Contains("role=\"alert\">Cancelled events cannot be edited.</p>", manage);
        }
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
    }

    [Fact]
    public async Task EditEvent_RejectsAnOrganizerPostWithoutAntiforgery()
    {
        var draft = await SeedEventAsync(EventStatus.Draft);
        using var client = fixture.CreateClient();
        await SignInOrganizerAsync(client);
        var path = $"/Events/Edit/{draft.Id}";
        var values = EventFormValues("Missing token edit", draft.CategoryId, ReadToken(await client.GetStringAsync(path)));
        values.Remove("__RequestVerificationToken");
        using var response = await PostAsync(client, path, values);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EditEvent_ChallengesVisitorsAndDeniesUsersWithoutOrganizerRole(bool administrator)
    {
        var draft = await SeedEventAsync(EventStatus.Draft);
        var path = $"/Events/Edit/{draft.Id}";
        using var visitor = fixture.CreateClient();
        using var challenge = await visitor.GetAsync(path);
        AssertLoginChallenge(challenge, path);
        using var postChallenge = await PostAsync(visitor, path, new());
        AssertLoginChallenge(postChallenge, path);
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
        var own = await SeedEventAsync(EventStatus.Draft);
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

    [Fact]
    public async Task Publish_PersistsOnlyStatusShowsInCatalogAndConsumesFeedback()
    {
        var draft = await SeedEventAsync(EventStatus.Draft);
        var other = await SeedEventAsync(EventStatus.Draft);
        var path = $"/Events/Publish/{draft.Id}";
        var catalog = QueryHelpers.AddQueryString("/Events", new Dictionary<string, string?>
        {
            ["search"] = draft.Title,
            ["categoryId"] = draft.CategoryId.ToString(),
            ["pageSize"] = "25"
        });
        using var organizer = fixture.CreateClient();
        using var visitor = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var detailsPath = $"/Events/Details/{draft.Id}";
        Assert.DoesNotContain($"href=\"{detailsPath}\"", await visitor.GetStringAsync(catalog));

        var manage = await organizer.GetStringAsync("/Events/Manage");
        var form = Regex.Match(manage, $"<form(?=[^>]*action=\"{path}\")(?=[^>]*method=\"post\")[^>]*>.*?</form>", RegexOptions.Singleline);
        Assert.True(form.Success, "Expected a Publish form for the future draft.");
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(form.Value),
            ["Id"] = other.Id.ToString(),
            ["Title"] = "Should not replace the title",
            ["OrganizerId"] = "seed-administrator-001",
            ["Status"] = "Cancelled",
            ["CreatedAt"] = "2001-01-01T01:00"
        };
        using var publish = await PostAsync(organizer, path, fields);
        AssertRedirect(publish, "/Events/Manage");
        draft.Status = EventStatus.Published;
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
        Assert.Equivalent(other, await ReadEventAsync(other.Id), strict: true);
        Assert.Contains($"href=\"{detailsPath}\"", await visitor.GetStringAsync(catalog));
        Assert.Contains(draft.Title, await visitor.GetStringAsync(detailsPath));

        var feedback = await organizer.GetStringAsync("/Events/Manage");
        Assert.Contains("role=\"status\">Event published successfully.</p>", feedback);
        Assert.DoesNotContain($"action=\"{path}\"", feedback);
        Assert.DoesNotContain("Event published successfully.", await organizer.GetStringAsync("/Events/Manage"));

        using var repeat = await PostAsync(organizer, path, fields);
        AssertRedirect(repeat, "/Events/Manage");
        Assert.Contains("role=\"alert\">Only draft events can be published.</p>",
            await organizer.GetStringAsync("/Events/Manage"));
        Assert.DoesNotContain("Only draft events can be published.", await organizer.GetStringAsync("/Events/Manage"));
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);

        using var cancel = await PostAsync(organizer, $"/Events/Cancel/{draft.Id}", fields);
        AssertRedirect(cancel, "/Events/Manage");
        draft.Status = EventStatus.Cancelled;
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
        Assert.DoesNotContain($"href=\"{detailsPath}\"", await visitor.GetStringAsync(catalog));
        Assert.Contains("This Event has been cancelled.", await visitor.GetStringAsync(detailsPath));
    }

    [Theory]
    [InlineData(EventStatus.Draft, -1, "The event must start in the future to be published.")]
    [InlineData(EventStatus.Draft, 0, "The event must start in the future to be published.")]
    [InlineData(EventStatus.Cancelled, 1, "Only draft events can be published.")]
    public async Task Publish_RejectsIneligibleEventAndKeepsSqlRow(
        EventStatus status, int startOffsetSeconds, string expectedError)
    {
        var clock = fixture.Services.GetRequiredService<TimeProvider>();
        var candidate = await SeedEventAsync(status, start: clock.GetLocalNow().DateTime.AddSeconds(startOffsetSeconds));
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var path = $"/Events/Publish/{candidate.Id}";
        var manage = await organizer.GetStringAsync("/Events/Manage");
        Assert.DoesNotContain($"action=\"{path}\"", manage);

        using var post = await PostAsync(organizer, path,
            new() { ["__RequestVerificationToken"] = ReadToken(manage) });
        AssertRedirect(post, "/Events/Manage");
        Assert.Contains($"role=\"alert\">{expectedError}</p>", await organizer.GetStringAsync("/Events/Manage"));
        Assert.Equivalent(candidate, await ReadEventAsync(candidate.Id), strict: true);
    }

    [Theory]
    [InlineData("Publish", EventStatus.Draft)]
    [InlineData("Cancel", EventStatus.Published)]
    public async Task LifecyclePost_ReturnsNotFoundForForeignAndMissingIds(string action, EventStatus status)
    {
        var foreign = await SeedEventAsync(status, foreignOwner: true);
        var before = await ReadEventsAsync();
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var token = ReadToken(await organizer.GetStringAsync("/Events/Manage"));

        foreach (var id in new[] { foreign.Id, int.MaxValue })
        {
            using var post = await PostAsync(organizer, $"/Events/{action}/{id}",
                new() { ["__RequestVerificationToken"] = token });
            Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        }
        Assert.Equivalent(before, await ReadEventsAsync(), strict: true);
    }

    [Theory]
    [InlineData("Publish", EventStatus.Draft, HttpStatusCode.NotFound, null)]
    [InlineData("Cancel", EventStatus.Published, HttpStatusCode.NotFound, null)]
    [InlineData("DeleteConfirmed", EventStatus.Draft, HttpStatusCode.MethodNotAllowed, "Delete")]
    [InlineData("Edit", EventStatus.Draft, HttpStatusCode.OK, null)]
    public async Task LifecyclePost_RejectsVisitorParticipantMissingTokenAndGet(
        string action, EventStatus status, HttpStatusCode expectedGetStatus, string? confirmationAction)
    {
        var candidate = await SeedEventAsync(status);
        var path = $"/Events/{action}/{candidate.Id}";
        using var visitor = fixture.CreateClient();
        using var challenge = await PostAsync(visitor, path, new());
        AssertLoginChallenge(challenge, path);

        using var participant = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var registration = await RegisterAsync(participant, email, password, password);
        AssertRedirect(registration, "/Events");
        using var login = await LoginAsync(participant, email, password);
        AssertRedirect(login, "/Events");
        var participantToken = ReadToken(await participant.GetStringAsync("/Participant"));
        using var denied = await PostAsync(participant, path, new() { ["__RequestVerificationToken"] = participantToken });
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        var deniedUrl = new Uri(participant.BaseAddress!, Assert.IsType<Uri>(denied.Headers.Location).OriginalString);
        Assert.Equal("/Account/AccessDenied", deniedUrl.AbsolutePath);
        using var forbidden = await participant.GetAsync(deniedUrl);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        if (confirmationAction is not null)
        {
            var confirmationPath = $"/Events/{confirmationAction}/{candidate.Id}";
            using var confirmationChallenge = await visitor.GetAsync(confirmationPath);
            AssertLoginChallenge(confirmationChallenge, confirmationPath);
            await AssertDeniedAsync(participant, confirmationPath);
        }

        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        using var noToken = await PostAsync(organizer, path, new());
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        using var get = await organizer.GetAsync(path);
        Assert.Equal(expectedGetStatus, get.StatusCode);
        Assert.Equivalent(candidate, await ReadEventAsync(candidate.Id), strict: true);
    }

    [Fact]
    public async Task Cancel_PreservesRowRemovesCatalogLinkAndKeepsPublicDetails()
    {
        var candidate = await SeedEventAsync(EventStatus.Published);
        var other = await SeedEventAsync(EventStatus.Published);
        var path = $"/Events/Cancel/{candidate.Id}";
        var detailsPath = $"/Events/Details/{candidate.Id}";
        var catalog = QueryHelpers.AddQueryString("/Events", "search", candidate.Title);
        using var organizer = fixture.CreateClient();
        using var visitor = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        Assert.Contains($"href=\"{detailsPath}\"", await visitor.GetStringAsync(catalog));

        var manage = await organizer.GetStringAsync("/Events/Manage");
        var form = Regex.Match(manage, $"<form(?=[^>]*action=\"{path}\")(?=[^>]*method=\"post\")[^>]*>.*?</form>", RegexOptions.Singleline);
        Assert.True(form.Success, "Expected a Cancel form for the future published event.");
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(form.Value),
            ["Id"] = other.Id.ToString(),
            ["Title"] = "Should not replace the title",
            ["OrganizerId"] = "seed-administrator-001",
            ["Status"] = "Draft",
            ["CreatedAt"] = "2001-01-01T01:00"
        };
        using var cancellation = await PostAsync(organizer, path, fields);
        AssertRedirect(cancellation, "/Events/Manage");
        candidate.Status = EventStatus.Cancelled;
        Assert.Equivalent(candidate, await ReadEventAsync(candidate.Id), strict: true);
        Assert.Equivalent(other, await ReadEventAsync(other.Id), strict: true);

        Assert.DoesNotContain($"href=\"{detailsPath}\"", await visitor.GetStringAsync(catalog));
        using var details = await visitor.GetAsync(detailsPath);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        var detailsHtml = await details.Content.ReadAsStringAsync();
        Assert.Contains(candidate.Title, detailsHtml);
        Assert.Contains("role=\"status\">This Event has been cancelled.</p>", detailsHtml);

        var feedback = await organizer.GetStringAsync("/Events/Manage");
        Assert.Contains("role=\"status\">Event cancelled successfully.</p>", feedback);
        Assert.DoesNotContain($"action=\"{path}\"", feedback);
        Assert.DoesNotContain($"action=\"/Events/Publish/{candidate.Id}\"", feedback);
        Assert.DoesNotContain("Event cancelled successfully.", await organizer.GetStringAsync("/Events/Manage"));

        using var repeat = await PostAsync(organizer, path, fields);
        AssertRedirect(repeat, "/Events/Manage");
        Assert.Contains("role=\"alert\">Only published events can be cancelled.</p>",
            await organizer.GetStringAsync("/Events/Manage"));
        Assert.DoesNotContain("Only published events can be cancelled.", await organizer.GetStringAsync("/Events/Manage"));
        Assert.Equivalent(candidate, await ReadEventAsync(candidate.Id), strict: true);

        using var republish = await PostAsync(organizer, $"/Events/Publish/{candidate.Id}", fields);
        AssertRedirect(republish, "/Events/Manage");
        Assert.Contains("role=\"alert\">Only draft events can be published.</p>",
            await organizer.GetStringAsync("/Events/Manage"));
        Assert.Equivalent(candidate, await ReadEventAsync(candidate.Id), strict: true);
    }

    [Theory]
    [InlineData(EventStatus.Draft, 1, "Only published events can be cancelled.")]
    [InlineData(EventStatus.Published, -1, "The event must start in the future to be cancelled.")]
    [InlineData(EventStatus.Published, 0, "The event must start in the future to be cancelled.")]
    public async Task Cancel_RejectsIneligibleEventAndKeepsSqlRow(
        EventStatus status, int startOffsetSeconds, string expectedError)
    {
        var clock = fixture.Services.GetRequiredService<TimeProvider>();
        var candidate = await SeedEventAsync(status, start: clock.GetLocalNow().DateTime.AddSeconds(startOffsetSeconds));
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var path = $"/Events/Cancel/{candidate.Id}";
        var manage = await organizer.GetStringAsync("/Events/Manage");
        Assert.DoesNotContain($"action=\"{path}\"", manage);

        using var post = await PostAsync(organizer, path,
            new() { ["__RequestVerificationToken"] = ReadToken(manage) });
        AssertRedirect(post, "/Events/Manage");
        Assert.Contains($"role=\"alert\">{expectedError}</p>", await organizer.GetStringAsync("/Events/Manage"));
        Assert.Equivalent(candidate, await ReadEventAsync(candidate.Id), strict: true);
    }

    [Fact]
    public async Task Delete_ConfirmationAndKeepAreReadOnly_ConfirmedPostDeletesOnlyRouteDraft()
    {
        var draft = await SeedEventAsync(EventStatus.Draft);
        var other = await SeedEventAsync(EventStatus.Draft);
        var before = await ReadEventsAsync();
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var confirmationPath = $"/Events/Delete/{draft.Id}";
        var postPath = $"/Events/DeleteConfirmed/{draft.Id}";
        Assert.Contains($"href=\"{confirmationPath}\"", await organizer.GetStringAsync("/Events/Manage"));

        var confirmation = await organizer.GetStringAsync(confirmationPath);
        Assert.Contains("Delete Draft Event</h1>", confirmation);
        Assert.Contains("This will permanently delete the draft event.", confirmation);
        Assert.Contains($"<dd>{draft.Title}</dd>", confirmation);
        Assert.Contains("<dd>Draft</dd>", confirmation);
        Assert.Contains("<dd>Academic</dd>", confirmation);
        Assert.Contains($"<time datetime=\"{draft.StartDateTime:s}\"", confirmation);
        var form = Regex.Match(confirmation,
            $"<form(?=[^>]*action=\"{postPath}\")(?=[^>]*method=\"post\")[^>]*>.*?</form>", RegexOptions.Singleline);
        Assert.True(form.Success);
        Assert.Contains("Permanently Delete Draft</button>", form.Value);
        Assert.Equivalent(before, await ReadEventsAsync(), strict: true);

        var keepLink = Regex.Match(confirmation, "<a[^>]*href=\"([^\"]+)\"[^>]*>Keep Event</a>");
        Assert.True(keepLink.Success);
        Assert.Equal("/Events/Manage", keepLink.Groups[1].Value);
        await organizer.GetStringAsync(keepLink.Groups[1].Value);
        Assert.Equivalent(before, await ReadEventsAsync(), strict: true);

        var values = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(form.Value),
            ["Id"] = other.Id.ToString()
        };
        using var deletion = await PostAsync(organizer, postPath, values);
        AssertRedirect(deletion, "/Events/Manage");
        var remaining = before.Where(row => row.Id != draft.Id).ToList();
        Assert.Equivalent(remaining, await ReadEventsAsync(), strict: true);

        var feedback = await organizer.GetStringAsync("/Events/Manage");
        Assert.Contains("role=\"status\">Draft event permanently deleted.</p>", feedback);
        Assert.DoesNotContain(draft.Title, feedback);
        Assert.DoesNotContain("Draft event permanently deleted.", await organizer.GetStringAsync("/Events/Manage"));
        using var repeat = await PostAsync(organizer, postPath, values);
        Assert.Equal(HttpStatusCode.NotFound, repeat.StatusCode);
        Assert.Equivalent(remaining, await ReadEventsAsync(), strict: true);
    }

    [Theory]
    [InlineData(EventStatus.Published)]
    [InlineData(EventStatus.Cancelled)]
    public async Task Delete_RejectsNonDraftAndKeepsSqlRow(EventStatus status)
    {
        var candidate = await SeedEventAsync(status);
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var manage = await organizer.GetStringAsync("/Events/Manage");
        Assert.DoesNotContain($"href=\"/Events/Delete/{candidate.Id}\"", manage);
        using var confirmation = await organizer.GetAsync($"/Events/Delete/{candidate.Id}");
        Assert.Equal(HttpStatusCode.NotFound, confirmation.StatusCode);
        using var post = await PostAsync(organizer, $"/Events/DeleteConfirmed/{candidate.Id}",
            new() { ["__RequestVerificationToken"] = ReadToken(manage) });
        AssertRedirect(post, "/Events/Manage");
        Assert.Contains("role=\"alert\">Only draft events can be deleted.</p>",
            await organizer.GetStringAsync("/Events/Manage"));
        Assert.DoesNotContain("Only draft events can be deleted.", await organizer.GetStringAsync("/Events/Manage"));
        Assert.Equivalent(candidate, await ReadEventAsync(candidate.Id), strict: true);
    }

    [Fact]
    public async Task Delete_RejectsForeignAndMissingIdsOnGetAndPost()
    {
        var foreign = await SeedEventAsync(EventStatus.Draft, foreignOwner: true);
        var before = await ReadEventsAsync();
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var token = ReadToken(await organizer.GetStringAsync("/Events/Manage"));

        foreach (var id in new[] { foreign.Id, int.MaxValue })
        {
            using var confirmation = await organizer.GetAsync($"/Events/Delete/{id}");
            Assert.Equal(HttpStatusCode.NotFound, confirmation.StatusCode);
            using var post = await PostAsync(organizer, $"/Events/DeleteConfirmed/{id}",
                new() { ["__RequestVerificationToken"] = token });
            Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        }
        Assert.Equivalent(before, await ReadEventsAsync(), strict: true);
    }

    [Fact]
    public async Task Delete_RejectsWhenDraftWasPublishedAfterConfirmation()
    {
        var draft = await SeedEventAsync(EventStatus.Draft);
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var confirmation = await organizer.GetStringAsync($"/Events/Delete/{draft.Id}");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = ReadToken(confirmation) };
        using var publish = await PostAsync(organizer, $"/Events/Publish/{draft.Id}", fields);
        AssertRedirect(publish, "/Events/Manage");
        draft.Status = EventStatus.Published;
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);

        using var post = await PostAsync(organizer, $"/Events/DeleteConfirmed/{draft.Id}", fields);
        AssertRedirect(post, "/Events/Manage");
        Assert.Contains("role=\"alert\">Only draft events can be deleted.</p>",
            await organizer.GetStringAsync("/Events/Manage"));
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task LifecycleBoundary_RequiresStartStrictlyAfterNow(int offsetSeconds, bool eligible)
    {
        var localNow = fixture.Services.GetRequiredService<TimeProvider>().GetLocalNow();
        Assert.Equal(new DateTimeOffset(2026, 4, 15, 12, 0, 0, TimeSpan.FromHours(-4)), localNow);
        Assert.Equal(TimeSpan.FromHours(-4), localNow.Offset);
        var now = localNow.DateTime;
        var start = now.AddSeconds(offsetSeconds);
        var draft = await SeedEventAsync(EventStatus.Draft, start: start);
        var published = await SeedEventAsync(EventStatus.Published, start: start);
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);

        foreach (var (candidate, action, newStatus, success, error) in new[]
        {
            (draft, "Publish", EventStatus.Published, "Event published successfully.",
                "The event must start in the future to be published."),
            (published, "Cancel", EventStatus.Cancelled, "Event cancelled successfully.",
                "The event must start in the future to be cancelled.")
        })
        {
            Assert.Equal(offsetSeconds, (candidate.StartDateTime - now).TotalSeconds);
            Assert.True(candidate.EndDateTime > candidate.StartDateTime);
            var beforeStatus = candidate.Status;
            var token = ReadToken(await organizer.GetStringAsync("/Events/Manage"));
            using var response = await PostAsync(organizer, $"/Events/{action}/{candidate.Id}",
                new() { ["__RequestVerificationToken"] = token });
            AssertRedirect(response, "/Events/Manage");
            using var manage = await organizer.GetAsync("/Events/Manage");
            Assert.Equal(HttpStatusCode.OK, manage.StatusCode);
            var html = await manage.Content.ReadAsStringAsync();
            if (eligible)
            {
                Assert.Contains($"role=\"status\">{success}</p>", html);
                candidate.Status = newStatus;
            }
            else
            {
                Assert.Contains($"role=\"alert\">{error}</p>", html);
            }

            Assert.Equivalent(candidate, await ReadEventAsync(candidate.Id), strict: true);
            output.WriteLine($"{action}, ID {candidate.Id}, now={now:s}, start={candidate.StartDateTime:s}, " +
                $"end={candidate.EndDateTime:s}, offset {offsetSeconds:+0;-0;0}s: HTTP 302 -> 200; SQL {beforeStatus} -> " +
                $"{candidate.Status}; all other fields unchanged.");
        }
    }

    [Fact]
    public async Task ForgedOwnership_SecondOrganizerTokenCannotModifyFirstOrganizersEvents()
    {
        var firstDraft = await SeedEventAsync(EventStatus.Draft);
        var firstPublished = await SeedEventAsync(EventStatus.Published);
        using var firstClient = fixture.CreateClient();
        await SignInOrganizerAsync(firstClient);
        var firstManage = await firstClient.GetStringAsync("/Events/Manage");
        Assert.Contains(firstDraft.Title, firstManage);
        Assert.Contains(firstPublished.Title, firstManage);

        using var secondClient = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var registration = await RegisterAsync(secondClient, email, password, password);
        AssertRedirect(registration, "/Events");
        string secondOrganizerId;
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var secondOrganizer = Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(email));
            secondOrganizerId = secondOrganizer.Id;
            Assert.True((await users.AddToRoleAsync(secondOrganizer, RoleNames.Organizer)).Succeeded);
        }

        using var login = await LoginAsync(secondClient, email, password);
        AssertRedirect(login, "/Events");
        var title = $"Second organizer ownership exercise {Guid.NewGuid():N}";
        var createValues = await CreateEventValuesAsync(secondClient, title);
        using var create = await PostAsync(secondClient, "/Events/Create", createValues);
        AssertRedirect(create, "/Events/Manage");
        var before = await ReadEventsAsync();
        var secondDraft = Assert.Single(before, row => row.Title == title);
        Assert.Equal(secondOrganizerId, secondDraft.OrganizerId);
        Assert.NotEqual(firstDraft.OrganizerId, secondDraft.OrganizerId);
        var secondForm = await secondClient.GetStringAsync($"/Events/Edit/{secondDraft.Id}");
        var token = ReadToken(secondForm);
        var editValues = EventFormValues("Forged title", firstDraft.CategoryId, token);
        editValues["Id"] = secondDraft.Id.ToString();
        editValues["OrganizerId"] = secondOrganizerId;
        editValues["Status"] = nameof(EventStatus.Cancelled);

        foreach (var (action, id) in new[]
        {
            ("Publish", firstDraft.Id),
            ("Cancel", firstPublished.Id),
            ("DeleteConfirmed", firstDraft.Id),
            ("Edit", firstDraft.Id)
        })
        {
            var values = action == "Edit" ? editValues : new() { ["__RequestVerificationToken"] = token };
            using var post = await PostAsync(secondClient, $"/Events/{action}/{id}", values);
            Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
            Assert.Equivalent(before, await ReadEventsAsync(), strict: true);
            output.WriteLine($"Organizer B POST /Events/{action}/{id}: HTTP 404; all {before.Count} SQL event snapshots unchanged.");
        }
    }

    [Fact]
    public async Task Mine_AnonymousGet_RedirectsToLogin()
    {
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync("/Registrations/Mine");
        AssertLoginChallenge(response, "/Registrations/Mine");
    }

    [Fact]
    public async Task Register_ValidPost_PersistsAndConfirms()
    {
        var item = await SeedEventAsync(EventStatus.Published, capacity: 2);
        using var client = fixture.CreateClient();
        var actor = await SignInParticipantAsync(client);
        var details = $"/Events/Details/{item.Id}";
        var token = ReadToken(await client.GetStringAsync(details));
        using var post = await PostAsync(client, $"/Registrations/Register/{item.Id}",
            new() { ["__RequestVerificationToken"] = token, ["UserId"] = "forged" });
        AssertRedirect(post, details);
        var page = await client.GetStringAsync(details);
        Assert.Contains("Registration confirmed.", page);
        Assert.Matches("Current registrations</dt>\\s*<dd>1</dd>", page);
        Assert.Matches("Remaining capacity</dt>\\s*<dd>1</dd>", page);
        Assert.Equal(actor, Assert.Single(await RegistrationRowsAsync(item.Id)).UserId);
    }

    [Theory]
    [InlineData(EventStatus.Draft, false)]
    [InlineData(EventStatus.Cancelled, false)]
    [InlineData(EventStatus.Published, true)]
    public async Task Register_UnavailableEvents_ReturnToCatalog(EventStatus status, bool atStart)
    {
        var now = fixture.Services.GetRequiredService<TimeProvider>().GetLocalNow().DateTime;
        var item = await SeedEventAsync(status, start: atStart ? now : null);
        using var client = fixture.CreateClient();
        await SignInParticipantAsync(client);
        using var response = await ParticipantPostAsync(client, $"Register/{item.Id}");
        AssertRedirect(response, "/Events");
        Assert.Contains("Registration is unavailable for this Event.", await client.GetStringAsync("/Events"));
        Assert.Empty(await RegistrationRowsAsync(item.Id));
        if (status == EventStatus.Draft)
        {
            using var details = await client.GetAsync($"/Events/Details/{item.Id}");
            Assert.Equal(HttpStatusCode.NotFound, details.StatusCode);
        }
    }

    [Theory]
    [InlineData("Register")]
    [InlineData("Cancel")]
    public async Task RegistrationPost_RequiresAuthenticationAndAntiforgery(string action)
    {
        var item = await SeedEventAsync(EventStatus.Published);
        using var participant = fixture.CreateClient();
        var user = await SignInParticipantAsync(participant);
        var id = action == "Cancel" ? await InsertRegistrationAsync(user, item.Id) : item.Id;
        var before = await RegistrationRowsAsync(item.Id);
        var path = $"/Registrations/{action}/{id}";
        using var visitor = fixture.CreateClient();
        using var challenge = await PostAsync(visitor, path, new());
        AssertLoginChallenge(challenge, path);
        using var tokenless = await PostAsync(participant, path, new());
        Assert.Equal(HttpStatusCode.BadRequest, tokenless.StatusCode);
        Assert.Equivalent(before, await RegistrationRowsAsync(item.Id), strict: true);
    }

    [Theory]
    [InlineData(EventStatus.Published, false)]
    [InlineData(EventStatus.Published, true)]
    [InlineData(EventStatus.Cancelled, false)]
    public async Task OwnCancellation_DoesNotDeleteAnotherUsersRegistration(EventStatus status, bool atStart)
    {
        var now = fixture.Services.GetRequiredService<TimeProvider>().GetLocalNow().DateTime;
        var item = await SeedEventAsync(status, start: atStart ? now : null);
        var secondEvent = await SeedEventAsync(EventStatus.Published);
        using var first = fixture.CreateClient();
        using var second = fixture.CreateClient();
        var ownId = await InsertRegistrationAsync(await SignInParticipantAsync(first), item.Id);
        var foreignId = await InsertRegistrationAsync(await SignInParticipantAsync(second), secondEvent.Id);
        var mine = await first.GetStringAsync("/Registrations/Mine");
        Assert.Contains(item.Title, mine);
        Assert.DoesNotContain(secondEvent.Title, mine);
        var before = await RegistrationRowsAsync(item.Id);
        var foreignBefore = await RegistrationRowsAsync(secondEvent.Id);
        using var forged = await ParticipantPostAsync(first, $"Cancel/{foreignId}");
        Assert.Equal(HttpStatusCode.NotFound, forged.StatusCode);
        using var own = await ParticipantPostAsync(first, $"Cancel/{ownId}");
        AssertRedirect(own, "/Registrations/Mine");
        mine = await first.GetStringAsync("/Registrations/Mine");
        if (atStart)
        {
            Assert.Contains("only before the Event begins", mine);
            Assert.Equivalent(before, await RegistrationRowsAsync(item.Id), strict: true);
        }
        else
        {
            Assert.Contains("Your Registration was cancelled", mine);
            Assert.Empty(await RegistrationRowsAsync(item.Id));
            Assert.Matches("Current registrations</dt>\\s*<dd>0</dd>", await first.GetStringAsync($"/Events/Details/{item.Id}"));
        }
        Assert.Equivalent(foreignBefore, await RegistrationRowsAsync(secondEvent.Id), strict: true);
    }

    [Fact]
    public async Task DraftDelete_WithRegistration_IsRefused()
    {
        var draft = await SeedEventAsync(EventStatus.Draft);
        await InsertRegistrationAsync(draft.OrganizerId, draft.Id);
        var before = await RegistrationRowsAsync(draft.Id);
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var token = ReadToken(await organizer.GetStringAsync($"/Events/Delete/{draft.Id}"));
        using var response = await PostAsync(organizer, $"/Events/DeleteConfirmed/{draft.Id}",
            new() { ["__RequestVerificationToken"] = token });
        AssertRedirect(response, "/Events/Manage");
        Assert.Contains("cannot be deleted while current Registrations exist", await organizer.GetStringAsync("/Events/Manage"));
        Assert.Equivalent(draft, await ReadEventAsync(draft.Id), strict: true);
        Assert.Equivalent(before, await RegistrationRowsAsync(draft.Id), strict: true);
    }

    [Theory]
    [InlineData("register-first")]
    [InlineData("edit-first")]
    [InlineData("competing")]
    public async Task RegisterAndCapacityEdit_PreserveInvariant(string order)
    {
        var item = await SeedEventAsync(EventStatus.Published, capacity: 2);
        await InsertRegistrationAsync(item.OrganizerId, item.Id);
        using var participant = fixture.CreateClient();
        await SignInParticipantAsync(participant);
        using var organizer = fixture.CreateClient();
        await SignInOrganizerAsync(organizer);
        var path = $"/Events/Edit/{item.Id}";
        var fields = EventFormValues(item.Title, item.CategoryId, ReadToken(await organizer.GetStringAsync(path)));
        fields["Capacity"] = "1";
        var registerFields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(await participant.GetStringAsync("/Participant"))
        };
        Task<HttpResponseMessage> Register() => PostAsync(participant, $"/Registrations/Register/{item.Id}", registerFields);
        Task<HttpResponseMessage> Edit() => PostAsync(organizer, path, fields);
        HttpResponseMessage edit;
        HttpResponseMessage register;
        if (order == "register-first")
        {
            register = await Register();
            edit = await Edit();
        }
        else if (order == "edit-first")
        {
            edit = await Edit();
            register = await Register();
        }
        else
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<HttpResponseMessage> Go(Func<Task<HttpResponseMessage>> send)
            {
                await start.Task;
                return await send();
            }
            var competitors = new[] { Go(Register), Go(Edit) };
            start.SetResult();
            var results = await Task.WhenAll(competitors);
            register = results[0];
            edit = results[1];
        }

        using (register)
        using (edit)
        {
            var saved = await ReadEventAsync(item.Id);
            var count = (await RegistrationRowsAsync(item.Id)).Count;
            Assert.Equal(saved.Capacity, count);
            Assert.InRange(count, 1, 2);
            if (order == "register-first") Assert.Equal(2, count);
            if (order == "edit-first") Assert.Equal(1, count);
            AssertRedirect(register, $"/Events/Details/{item.Id}");
            var feedback = await participant.GetStringAsync($"/Events/Details/{item.Id}");
            if (count == 2)
            {
                Assert.Contains("Registration confirmed.", feedback);
                Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
                var html = await edit.Content.ReadAsStringAsync();
                Assert.Contains("Capacity cannot be lower than the current registration count (2).", html);
                Assert.Contains(">Academic</option>", html);
                Assert.Equivalent(item, saved, strict: true);
            }
            else
            {
                Assert.Contains("No places are currently available.", feedback);
                AssertRedirect(edit, "/Events/Manage");
                Assert.Equal(item.OrganizerId, saved.OrganizerId);
                Assert.Equal(item.Status, saved.Status);
            }
            output.WriteLine($"{order}: capacity={saved.Capacity}, count={count}, Register={(int)register.StatusCode}, Edit={(int)edit.StatusCode}.");
        }
    }

    [Fact]
    public async Task Register_WaitsForSqlSessionHoldingEventLock()
    {
        var item = await SeedEventAsync(EventStatus.Published, capacity: 1);
        using var client = fixture.CreateClient();
        await SignInParticipantAsync(client);
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(await client.GetStringAsync("/Participant"))
        };
        await using var scope = fixture.Services.CreateAsyncScope();
        var connection = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.GetConnectionString();
        await using var blocker = new SqlConnection(connection);
        await blocker.OpenAsync();
        await using var transaction = (SqlTransaction)await blocker.BeginTransactionAsync();
        await using var hold = blocker.CreateCommand();
        hold.Transaction = transaction;
        hold.CommandText = "SELECT Id FROM dbo.Events WITH (UPDLOCK, HOLDLOCK) WHERE Id = @id";
        hold.Parameters.AddWithValue("@id", item.Id);
        Assert.Equal(item.Id, await hold.ExecuteScalarAsync());
        var request = PostAsync(client, $"/Registrations/Register/{item.Id}", fields);
        await using var observer = new SqlConnection(connection);
        await observer.OpenAsync();
        await using var query = observer.CreateCommand();
        query.CommandText = """
            SELECT TOP (1) CONCAT(session_id, ':', wait_type)
            FROM sys.dm_exec_requests
            WHERE blocking_session_id = @blocker AND database_id = DB_ID() AND wait_type LIKE 'LCK[_]%'
            """;
        query.Parameters.AddWithValue("@blocker", blocker.ServerProcessId);
        string? waiter = null;
        var deadline = DateTime.UtcNow.AddSeconds(15);
        try
        {
            while (DateTime.UtcNow < deadline && !request.IsCompleted)
            {
                waiter = (string?)await query.ExecuteScalarAsync();
                if (waiter is not null) break;
                await Task.Delay(50);
            }
        }
        finally
        {
            await transaction.CommitAsync();
        }
        using var response = await request;
        Assert.NotNull(waiter);
        AssertRedirect(response, $"/Events/Details/{item.Id}");
        Assert.Contains("Registration confirmed.", await client.GetStringAsync($"/Events/Details/{item.Id}"));
        var rows = await RegistrationRowsAsync(item.Id);
        Assert.Single(rows);
        output.WriteLine($"Event {item.Id}: blocker={blocker.ServerProcessId}; waiter={waiter}; COMMIT released HTTP {(int)response.StatusCode}; count={rows.Count}, capacity={item.Capacity}.");
    }

    private async Task<string> SignInParticipantAsync(HttpClient client)
    {
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var register = await RegisterAsync(client, email, password, password);
        AssertRedirect(register, "/Events");
        using var login = await LoginAsync(client, email, password);
        AssertRedirect(login, "/Events");
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(email)).Id;
    }

    private async Task<HttpResponseMessage> ParticipantPostAsync(HttpClient client, string command) =>
        await PostAsync(client, $"/Registrations/{command}",
            new() { ["__RequestVerificationToken"] = ReadToken(await client.GetStringAsync("/Participant")) });

    private async Task<int> InsertRegistrationAsync(string userId, int eventId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = new Registration { UserId = userId, EventId = eventId,
            CreatedAt = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetLocalNow().DateTime };
        db.Add(row);
        await db.SaveChangesAsync();
        return row.Id;
    }

    private async Task<List<Registration>> RegistrationRowsAsync(int eventId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Registrations.AsNoTracking().Where(row => row.EventId == eventId).OrderBy(row => row.Id).ToListAsync();
    }

    private async Task<Event> SeedEventAsync(EventStatus status, bool foreignOwner = false, DateTime? start = null, int capacity = 35)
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

        var startDateTime = start ?? new DateTime(2027, 2, 1, 10, 0, 0);
        var draft = new Event
        {
            Title = $"Edit fixture {Guid.NewGuid():N}",
            Description = "Original description",
            Location = "Original location",
            StartDateTime = startDateTime,
            EndDateTime = startDateTime.AddHours(1),
            CreatedAt = new DateTime(2026, 12, 8, 13, 0, 0),
            Capacity = capacity,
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
