using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Controllers;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace CampusEvents.Tests;

public class AuthenticationHttpTests(AuthenticationHttpFixture fixture, Xunit.Abstractions.ITestOutputHelper output)
    : IClassFixture<AuthenticationHttpFixture>
{
    [Fact]
    public async Task Register_CreatesParticipantWithoutSigningInAndShowsOneTimeMessage()
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var response = await RegisterAsync(client, email, password, password);

        AssertRedirect(response, "/Events");
        Assert.DoesNotContain(response.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
        var catalog = await client.GetStringAsync("/Events");
        AssertAnonymousNavigation(catalog);
        Assert.Contains("Account created. Sign in to continue.", catalog);
        Assert.DoesNotContain("Account created. Sign in to continue.", await client.GetStringAsync("/Events"));

        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(email));
        Assert.Equal("Test Participant", user.DisplayName);
        Assert.True(await users.CheckPasswordAsync(user, password));
        Assert.Empty(await users.GetRolesAsync(user));
    }

    [Fact]
    public async Task Register_RejectsDuplicateEmail()
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var first = await RegisterAsync(client, email, password, password);
        AssertRedirect(first, "/Events");

        using var duplicate = await RegisterAsync(client, email.ToUpperInvariant(), password, password);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains("is already taken", WebUtility.HtmlDecode(await duplicate.Content.ReadAsStringAsync()));
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var normalizedEmail = users.NormalizeEmail(email);
        Assert.Equal(1, await db.Users.CountAsync(user => user.NormalizedEmail == normalizedEmail));
    }

    [Theory]
    [InlineData("Aa1tiny", "Passwords must be at least 8 characters.")]
    [InlineData("lowercase1", "Passwords must have at least one uppercase")]
    [InlineData("UPPERCASE1", "Passwords must have at least one lowercase")]
    [InlineData("MissingDigit", "Passwords must have at least one digit")]
    public async Task Register_RendersPasswordPolicyErrors(string password, string expectedError)
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        using var response = await RegisterAsync(client, email, password, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(expectedError, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        await AssertAccountAbsentAsync(email);
    }

    [Fact]
    public async Task Register_RejectsMismatchedConfirmation()
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        using var response = await RegisterAsync(client, email,
            AuthenticationHttpFixture.NewPassword(), AuthenticationHttpFixture.NewPassword());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("do not match", await response.Content.ReadAsStringAsync());
        await AssertAccountAbsentAsync(email);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_RejectsWrongPasswordAndUnknownEmailWithSameMessage(bool accountExists)
    {
        using var client = fixture.CreateClient();
        using var response = await LoginAsync(client,
            accountExists ? AuthenticationHttpFixture.OrganizerEmail : NewEmail(), "incorrect");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Invalid login attempt.", html);
        AssertAnonymousNavigation(html);
        AssertAnonymousNavigation(await client.GetStringAsync("/Events"));
    }

    [Theory]
    [InlineData("/Events?page=2", "/Events?page=2")]
    [InlineData("https://example.test/away", "/Events")]
    [InlineData("//example.test/away", "/Events")]
    public async Task Login_SignsInAndOnlyRedirectsToLocalReturnUrls(string returnUrl, string expectedLocation)
    {
        using var client = fixture.CreateClient();
        var loginPage = await client.GetStringAsync(QueryHelpers.AddQueryString("/Account/Login", "returnUrl", returnUrl));
        var hidden = Regex.Match(loginPage, "<input[^>]*name=\"ReturnUrl\"[^>]*>");
        Assert.True(hidden.Success);
        var hiddenValue = Regex.Match(hidden.Value, "value=\"([^\"]*)\"").Groups[1].Value;
        Assert.Equal(expectedLocation == returnUrl ? returnUrl : string.Empty, WebUtility.HtmlDecode(hiddenValue));
        using var response = await LoginAsync(client, AuthenticationHttpFixture.OrganizerEmail,
            fixture.OrganizerPassword, returnUrl);

        AssertRedirect(response, expectedLocation);
        Assert.Contains("Signed in as " + AuthenticationHttpFixture.OrganizerEmail,
            await client.GetStringAsync("/Events"));
    }

    [Fact]
    public async Task Logout_RequiresPostWithTokenAndClearsSession()
    {
        using var client = fixture.CreateClient();
        using var login = await LoginAsync(client, AuthenticationHttpFixture.OrganizerEmail, fixture.OrganizerPassword);
        AssertRedirect(login, "/Events");
        var html = await client.GetStringAsync("/Events");
        Assert.Contains("action=\"/Account/Logout\"", html);

        using var get = await client.GetAsync("/Account/Logout");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        using var noToken = await PostAsync(client, "/Account/Logout", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.Contains("Signed in as ", await client.GetStringAsync("/Events"));

        using var logout = await PostAsync(client, "/Account/Logout", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(html)
        });
        AssertRedirect(logout, "/Events");
        AssertAnonymousNavigation(await client.GetStringAsync("/Events"));
        using var denied = await client.GetAsync("/Account/AccessDenied");
        AssertLoginChallenge(denied, "/Account/AccessDenied");
    }

    [Theory]
    [InlineData("/Account/Register")]
    [InlineData("/Account/Login")]
    public async Task AnonymousAccountPosts_RejectMissingAntiforgeryToken(string path)
    {
        using var client = fixture.CreateClient();
        using var response = await PostAsync(client, path, new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousUser_CanReadPublicEventsAndIsChallengedForProtectedAccess()
    {
        using var client = fixture.CreateClient();
        AssertAnonymousNavigation(await client.GetStringAsync("/Events"));
        Assert.Contains("Library Research Night", await client.GetStringAsync($"/Events/Details/{fixture.PublicEventId}"));
        using var protectedResponse = await client.GetAsync("/Account/AccessDenied");
        AssertLoginChallenge(protectedResponse, "/Account/AccessDenied");
        using var roleResponse = await client.GetAsync("/__tests/authorization/administrator");
        AssertLoginChallenge(roleResponse, "/__tests/authorization/administrator");
    }

    [Theory]
    [InlineData(RoleNames.Administrator, "administrator", "organizer")]
    [InlineData(RoleNames.Organizer, "organizer", "administrator")]
    public async Task SeededUser_SeesOwnRoleAndCanAccessOnlyMatchingRoleEndpoint(
        string role, string allowed, string forbidden)
    {
        using var client = fixture.CreateClient();
        var administrator = role == RoleNames.Administrator;
        var email = administrator ? AuthenticationHttpFixture.AdministratorEmail : AuthenticationHttpFixture.OrganizerEmail;
        var password = administrator ? fixture.AdministratorPassword : fixture.OrganizerPassword;
        using var login = await LoginAsync(client, email, password);
        AssertRedirect(login, "/Events");
        var html = await client.GetStringAsync("/Events");
        Assert.Contains("Signed in as " + email, html);
        Assert.Contains("(" + role + ")", html);
        Assert.DoesNotContain(administrator ? "(Organizer)" : "(Administrator)", html);
        Assert.Contains("action=\"/Account/Logout\"", html);
        Assert.DoesNotContain("href=\"/Account/Login\"", html);
        Assert.DoesNotContain("href=\"/Account/Register\"", html);
        Assert.DoesNotContain("/__tests/authorization", html);

        using var allowedResponse = await client.GetAsync("/__tests/authorization/" + allowed);
        Assert.Equal(HttpStatusCode.OK, allowedResponse.StatusCode);
        await AssertDeniedAsync(client, "/__tests/authorization/" + forbidden);
    }

    [Fact]
    public async Task Participant_IsDeniedBothElevatedRolesAndSeesStandardNavigation()
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var registration = await RegisterAsync(client, email, password, password);
        AssertRedirect(registration, "/Events");
        using var login = await LoginAsync(client, email, password);
        AssertRedirect(login, "/Events");
        var html = await client.GetStringAsync("/Events");
        Assert.Contains("Signed in as " + email, html);
        Assert.Contains("action=\"/Account/Logout\"", html);
        Assert.DoesNotContain("(Administrator)", html);
        Assert.DoesNotContain("(Organizer)", html);
        await AssertDeniedAsync(client, "/__tests/authorization/administrator");
        await AssertDeniedAsync(client, "/__tests/authorization/organizer");
    }

    [Fact]
    public async Task OrganizerRoleTransition_TakesEffectAfterSigningInAgain()
    {
        const string organizerPath = "/__tests/authorization/organizer";
        using var client = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var registration = await RegisterAsync(client, email, password, password);
        AssertRedirect(registration, "/Events");

        using var firstLogin = await LoginAsync(client, email, password, "/Participant");
        AssertRedirect(firstLogin, "/Participant");
        await AssertParticipantPageAsync(client, email);
        await AssertDeniedAsync(client, organizerPath);

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var user = Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(email));
            Assert.Empty(await users.GetRolesAsync(user));
            var organizer = Assert.IsType<IdentityRole>(await roles.FindByNameAsync(RoleNames.Organizer));
            Assert.Equal(RoleNames.Organizer, organizer.Name);
            var assignment = await users.AddToRoleAsync(user, RoleNames.Organizer);
            Assert.True(assignment.Succeeded, string.Join(", ", assignment.Errors.Select(error => error.Code)));
            Assert.Equal(new[] { RoleNames.Organizer }, await users.GetRolesAsync(user));
        }

        await AssertDeniedAsync(client, organizerPath);
        var participantPage = await AssertParticipantPageAsync(client, email);
        Assert.DoesNotContain("(Organizer)", participantPage);
        using var logout = await PostAsync(client, "/Account/Logout", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(participantPage)
        });
        AssertRedirect(logout, "/Events");
        using var afterLogout = await client.GetAsync("/Participant");
        AssertLoginChallenge(afterLogout, "/Participant");

        using var secondLogin = await LoginAsync(client, email, password, "/Participant");
        AssertRedirect(secondLogin, "/Participant");
        Assert.Contains("(Organizer)", await AssertParticipantPageAsync(client, email));
        using var permitted = await client.GetAsync(organizerPath);
        Assert.Equal(HttpStatusCode.OK, permitted.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("seed-administrator-001")]
    public async Task Participant_AnonymousRequestIsChallengedEvenWithForgedUserId(string? assertedUserId)
    {
        using var client = fixture.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Participant");
        if (assertedUserId is not null)
        {
            request.Headers.Add("X-User-Id", assertedUserId);
        }

        using var response = await client.SendAsync(request);
        AssertLoginChallenge(response, "/Participant");
        Assert.DoesNotContain("href=\"/Participant\"", await client.GetStringAsync("/Events"));
    }

    [Fact]
    public async Task Participant_RegisteredUserReturnsAfterLoginAndIsChallengedAfterLogout()
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        using var registration = await RegisterAsync(client, email, password, password);
        AssertRedirect(registration, "/Events");

        using var challenge = await client.GetAsync("/Participant");
        AssertLoginChallenge(challenge, "/Participant");
        var loginPage = await client.GetStringAsync(challenge.Headers.Location);
        var returnUrl = ReadInputValue(loginPage, "ReturnUrl");
        Assert.Equal("/Participant", returnUrl);
        using var login = await PostAsync(client, "/Account/Login", new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["ReturnUrl"] = returnUrl,
            ["__RequestVerificationToken"] = ReadToken(loginPage)
        });
        AssertRedirect(login, "/Participant");
        var participantPage = await AssertParticipantPageAsync(client, email);

        using var logout = await PostAsync(client, "/Account/Logout", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(participantPage)
        });
        AssertRedirect(logout, "/Events");
        using var afterLogout = await client.GetAsync("/Participant");
        AssertLoginChallenge(afterLogout, "/Participant");
        Assert.DoesNotContain("href=\"/Participant\"", await client.GetStringAsync("/Events"));
    }

    [Theory]
    [InlineData(RoleNames.Organizer)]
    [InlineData(RoleNames.Administrator)]
    public async Task Participant_SeededIdentityCanOpenAreaAndSeeOwnName(string role)
    {
        using var client = fixture.CreateClient();
        var administrator = role == RoleNames.Administrator;
        var email = administrator ? AuthenticationHttpFixture.AdministratorEmail : AuthenticationHttpFixture.OrganizerEmail;
        var password = administrator ? fixture.AdministratorPassword : fixture.OrganizerPassword;
        using var login = await LoginAsync(client, email, password, "/Participant");
        AssertRedirect(login, "/Participant");
        await AssertParticipantPageAsync(client, email);
    }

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
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var secondUser = Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(secondEmail));
            Assert.True((await users.AddToRoleAsync(secondUser, RoleNames.Organizer)).Succeeded);
        }

        using var login = await LoginAsync(secondClient, secondEmail, secondPassword);
        AssertRedirect(login, "/Events");
        var secondTitle = $"Second organizer draft {Guid.NewGuid():N}";
        var secondValues = await CreateEventValuesAsync(secondClient, secondTitle);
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
        Assert.NotEqual(own.OrganizerId, foreign.OrganizerId);
        Assert.Equal(EventStatus.Draft, foreign.Status);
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

    private static async Task<string> AssertParticipantPageAsync(HttpClient client, string email)
    {
        using var response = await client.GetAsync("/Participant");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<title>Participant Area - CampusEvents</title>", html);
        Assert.Contains("<h1>Participant Area</h1>", html);
        Assert.Contains($"Signed in as <strong>{WebUtility.HtmlEncode(email)}</strong>", html);
        Assert.Contains("You are authenticated and can access this protected page.", html);
        Assert.Contains("href=\"/Participant\">Participant Area</a>", html);
        return html;
    }

    private async Task AssertAccountAbsentAsync(string email)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(email));
    }

    private static async Task AssertDeniedAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(client.BaseAddress!, Assert.IsType<Uri>(response.Headers.Location).OriginalString);
        Assert.Equal("/Account/AccessDenied", location.AbsolutePath);
        Assert.Equal(path, QueryHelpers.ParseQuery(location.Query)["ReturnUrl"].ToString());
        using var denied = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Contains("Access denied</h1>", await denied.Content.ReadAsStringAsync());
    }

    private static void AssertLoginChallenge(HttpResponseMessage response, string expectedReturnUrl)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), Assert.IsType<Uri>(response.Headers.Location).OriginalString);
        Assert.Equal("/Account/Login", location.AbsolutePath);
        Assert.Equal(expectedReturnUrl, QueryHelpers.ParseQuery(location.Query)["ReturnUrl"].ToString());
    }

    private static void AssertAnonymousNavigation(string html)
    {
        Assert.Contains("href=\"/Account/Register\"", html);
        Assert.Contains("href=\"/Account/Login\"", html);
        Assert.DoesNotContain("action=\"/Account/Logout\"", html);
        Assert.DoesNotContain("Signed in as ", html);
    }

    private static void AssertRedirect(HttpResponseMessage response, string location)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(location, response.Headers.Location?.OriginalString);
    }

    private static async Task<HttpResponseMessage> RegisterAsync(
        HttpClient client, string email, string password, string confirmation) =>
        await PostAsync(client, "/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "Test Participant",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = confirmation,
            ["__RequestVerificationToken"] = ReadToken(await client.GetStringAsync("/Account/Register"))
        });

    private static async Task<HttpResponseMessage> LoginAsync(
        HttpClient client, string email, string password, string returnUrl = "") =>
        await PostAsync(client, "/Account/Login", new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["ReturnUrl"] = returnUrl,
            ["__RequestVerificationToken"] = ReadToken(await client.GetStringAsync("/Account/Login"))
        });

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string path, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(path, content);
    }

    private static string ReadToken(string html) => ReadInputValue(html, "__RequestVerificationToken");

    private static string ReadInputValue(string html, string name)
    {
        var input = Regex.Match(html, $"<input[^>]*name=\"{Regex.Escape(name)}\"[^>]*>");
        var value = Regex.Match(input.Value, "value=\"([^\"]+)\"");
        Assert.True(value.Success, $"Expected a value for {name} in the rendered form.");
        return WebUtility.HtmlDecode(value.Groups[1].Value);
    }

    private static string NewEmail() => $"participant-{Guid.NewGuid():N}@example.test";
}

public class AuthenticationHttpFixture : IAsyncLifetime
{
    public const string AdministratorEmail = "admin@campus.local";
    public const string OrganizerEmail = "organizer@campus.local";
    private IsolatedSqlServerDatabase? database;
    private WebApplicationFactory<AccountController>? factory;

    public string AdministratorPassword { get; } = NewPassword();
    public string OrganizerPassword { get; } = NewPassword();
    public int PublicEventId { get; private set; }
    public IServiceProvider Services => factory!.Services;

    public async Task InitializeAsync()
    {
        database = await IsolatedSqlServerDatabase.CreateAsync();
        var connectionString = database.Context.Database.GetConnectionString();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 14, 0, 0, TimeSpan.Zero));
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connectionString,
            ["SeedAccounts:Administrator:Email"] = AdministratorEmail,
            ["SeedAccounts:Administrator:Password"] = AdministratorPassword,
            ["SeedAccounts:Organizer:Email"] = OrganizerEmail,
            ["SeedAccounts:Organizer:Password"] = OrganizerPassword
        };
        factory = new WebApplicationFactory<AccountController>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(values));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.AddControllersWithViews().AddApplicationPart(typeof(AuthorizationProbeController).Assembly);
            });
        });

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await DbInitializer.SeedAsync(db, clock);
        await IdentitySeedData.SeedAsync(db,
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>(),
            scope.ServiceProvider.GetRequiredService<IConfiguration>());
        PublicEventId = await db.Events.Where(campusEvent => campusEvent.Title == "Library Research Night")
            .Select(campusEvent => campusEvent.Id).SingleAsync();
    }

    public HttpClient CreateClient() => factory!.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    public async Task DisposeAsync()
    {
        if (factory is not null)
        {
            await factory.DisposeAsync();
        }
        if (database is not null)
        {
            await database.DisposeAsync();
        }
    }

    public static string NewPassword() => $"Aa1{Guid.NewGuid():N}";
}

// Registered as an MVC application part only by the integration fixture.
[Route("/__tests/authorization")]
public class AuthorizationProbeController : Controller
{
    [HttpGet("administrator")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult Administrator() => Ok();

    [HttpGet("organizer")]
    [Authorize(Roles = RoleNames.Organizer)]
    public IActionResult Organizer() => Ok();
}
