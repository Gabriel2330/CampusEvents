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

public class AuthenticationHttpTests(AuthenticationHttpFixture fixture)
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

    internal static async Task AssertDeniedAsync(HttpClient client, string path)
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

    internal static void AssertLoginChallenge(HttpResponseMessage response, string expectedReturnUrl)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), Assert.IsType<Uri>(response.Headers.Location).OriginalString);
        Assert.Equal("/Account/Login", location.AbsolutePath);
        Assert.Equal(expectedReturnUrl, QueryHelpers.ParseQuery(location.Query)["ReturnUrl"].ToString());
    }

    internal static void AssertAnonymousNavigation(string html)
    {
        Assert.Contains("href=\"/Account/Register\"", html);
        Assert.Contains("href=\"/Account/Login\"", html);
        Assert.DoesNotContain("action=\"/Account/Logout\"", html);
        Assert.DoesNotContain("Signed in as ", html);
    }

    internal static void AssertRedirect(HttpResponseMessage response, string location)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(location, response.Headers.Location?.OriginalString);
    }

    internal static async Task<HttpResponseMessage> RegisterAsync(
        HttpClient client, string email, string password, string confirmation) =>
        await PostAsync(client, "/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "Test Participant",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = confirmation,
            ["__RequestVerificationToken"] = ReadToken(await client.GetStringAsync("/Account/Register"))
        });

    internal static async Task<HttpResponseMessage> LoginAsync(
        HttpClient client, string email, string password, string returnUrl = "") =>
        await PostAsync(client, "/Account/Login", new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["ReturnUrl"] = returnUrl,
            ["__RequestVerificationToken"] = ReadToken(await client.GetStringAsync("/Account/Login"))
        });

    internal static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string path, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(path, content);
    }

    internal static string ReadToken(string html) => ReadInputValue(html, "__RequestVerificationToken");

    internal static string ReadInputValue(string html, string name)
    {
        var input = Regex.Match(html, $"<input[^>]*name=\"{Regex.Escape(name)}\"[^>]*>");
        var value = Regex.Match(input.Value, "value=\"([^\"]+)\"");
        Assert.True(value.Success, $"Expected a value for {name} in the rendered form.");
        return WebUtility.HtmlDecode(value.Groups[1].Value);
    }

    internal static string NewEmail() => $"participant-{Guid.NewGuid():N}@example.test";
}

public class AuthenticationHttpFixture : IAsyncLifetime, IAsyncDisposable
{
    public const string AdministratorEmail = "admin@campus.local";
    public const string OrganizerEmail = "organizer@campus.local";
    private IsolatedSqlServerDatabase? database;
    private WebApplicationFactory<AccountController>? factory;

    public string AdministratorPassword { get; } = NewPassword();
    public string OrganizerPassword { get; } = NewPassword();
    public int PublicEventId { get; private set; }
    public IServiceProvider Services => factory!.Services;

    public Task InitializeAsync() => InitializeAsync(null);

    internal async Task InitializeAsync(Action<IServiceCollection>? configureTestServices,
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        database = await IsolatedSqlServerDatabase.CreateAsync();
        var connectionString = database.Context.Database.GetConnectionString();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("CEMS UTC-04", TimeSpan.FromHours(-4), "UTC-04", "UTC-04"));
        var values = new Dictionary<string, string?>
        {
            // Other fixtures deliberately reuse a host across unrelated authorization scenarios.
            ["AccountRateLimit:PermitLimit"] = "500",
            ["ConnectionStrings:DefaultConnection"] = connectionString,
            ["SeedAccounts:Administrator:Email"] = AdministratorEmail,
            ["SeedAccounts:Administrator:Password"] = AdministratorPassword,
            ["SeedAccounts:Organizer:Email"] = OrganizerEmail,
            ["SeedAccounts:Organizer:Password"] = OrganizerPassword
        };
        if (settings is not null)
        {
            foreach (var (key, value) in settings)
            {
                values[key] = value;
            }
        }
        factory = new WebApplicationFactory<AccountController>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(values));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.AddControllersWithViews().AddApplicationPart(typeof(AuthorizationProbeController).Assembly);
                configureTestServices?.Invoke(services);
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

    ValueTask IAsyncDisposable.DisposeAsync() => new(DisposeAsync());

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
