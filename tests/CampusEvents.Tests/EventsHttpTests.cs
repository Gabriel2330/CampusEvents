using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Controllers;
using CampusEvents.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace CampusEvents.Tests;

public class EventsHttpTests(EventsHttpFixture fixture) : IClassFixture<EventsHttpFixture>
{
    [Fact]
    public async Task Index_NormalizesMalformedPageToFirstPage()
    {
        using var response = await fixture.Client.GetAsync("/Events?page=abc");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Page 1 of 6", html);
        Assert.Contains("Showing 1–10 of 53 results", html);
        Assert.Contains("Study Skills Workshop 01", html);
        Assert.DoesNotContain("Study Skills Workshop 11", html);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1")]
    [InlineData("")]
    public async Task Index_ReturnsExplanatoryHtmlForInvalidPageSize(string pageSize)
    {
        using var response = await fixture.Client.GetAsync($"/Events?pageSize={pageSize}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<h1 class=\"error-heading\">Invalid page size</h1>", html);
        Assert.Contains("Choose a page size of 10, 25, 50.", html);
        Assert.Equal("/Events", FindLink(html, "Return to Events"));
    }

    [Fact]
    public async Task Index_FiltersAndPreservesSelectionsInPaginationLinks()
    {
        using var response = await fixture.Client.GetAsync(
            $"/Events?search=Study%20Skills&categoryId={fixture.AcademicId}&pageSize=25&page=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Showing 26–50 of 52 results", html);
        Assert.Contains("Page 2 of 3", html);
        Assert.Contains("Study Skills Workshop 26", html);
        Assert.Contains("Study Skills Workshop 50", html);
        Assert.DoesNotContain("Study Skills Workshop 25", html);
        Assert.DoesNotContain("Study Skills Workshop 51", html);
        Assert.DoesNotContain("Career Study Skills", html);
        Assert.Matches("<input[^>]*name=\"search\"[^>]*value=\"Study Skills\"", html);
        Assert.Matches($"<option value=\"{fixture.AcademicId}\" selected(?:=\"selected\")?>Academic</option>", html);
        Assert.Matches("<option value=\"25\" selected(?:=\"selected\")?>25</option>", html);
        Assert.DoesNotMatch("<input[^>]*name=\"page\"", html);

        (string Label, string Page)[] links = [("First", "1"), ("Previous", "1"), ("Next", "3"), ("Last", "3")];
        foreach (var (label, page) in links)
        {
            var url = new Uri(fixture.Client.BaseAddress!, FindLink(html, label));
            var query = QueryHelpers.ParseQuery(url.Query);
            Assert.Equal("/Events", url.AbsolutePath);
            Assert.Equal("Study Skills", query["search"].ToString());
            Assert.Equal(fixture.AcademicId.ToString(), query["categoryId"].ToString());
            Assert.Equal("25", query["pageSize"].ToString());
            Assert.Equal(page, query["page"].ToString());
        }

        Assert.Equal("/Events?pageSize=25", FindLink(html, "Clear"));
        using var last = await fixture.Client.GetAsync(FindLink(html, "Next"));
        Assert.Equal(HttpStatusCode.OK, last.StatusCode);
        Assert.Contains("Showing 51–52 of 52 results", await last.Content.ReadAsStringAsync());
        using var previous = await fixture.Client.GetAsync(FindLink(html, "Previous"));
        Assert.Equal(HttpStatusCode.OK, previous.StatusCode);
        Assert.Contains("Showing 1–25 of 52 results", await previous.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Index_NextPreservesAmpersandInLocationSearch()
    {
        const string search = "Library & Learning";
        using var first = await fixture.Client.GetAsync(
            $"/Events?search={Uri.EscapeDataString(search)}&categoryId={fixture.AcademicId}&pageSize=25");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstHtml = await first.Content.ReadAsStringAsync();
        Assert.Contains("Showing 1–25 of 26 results", firstHtml);

        var next = FindLink(firstHtml, "Next");
        using var second = await fixture.Client.GetAsync(next);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondHtml = await second.Content.ReadAsStringAsync();
        var summary = Regex.Match(secondHtml, "<p class=\"event-result-summary\">([^<]+)</p>").Groups[1].Value;
        Assert.Equal("Showing 26–26 of 26 results", summary);
        Assert.Contains("Study Skills Workshop 26", secondHtml);
        Assert.DoesNotContain("Study Skills Workshop 27", secondHtml);
        var nextUrl = new Uri(fixture.Client.BaseAddress!, next);
        Assert.Equal(search, QueryHelpers.ParseQuery(nextUrl.Query)["search"].ToString());
    }

    [Fact]
    public async Task Index_WithNoMatchesReturnsOkWithoutRangeOrPagination()
    {
        using var response = await fixture.Client.GetAsync("/Events?search=NoMatch&page=99&pageSize=50");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("No upcoming published events match your filters.", html);
        Assert.DoesNotContain("Showing ", html);
        Assert.DoesNotContain("event-pagination", html);
    }

    [Theory]
    [InlineData("published", HttpStatusCode.OK, "Study Skills Workshop 01")]
    [InlineData("draft", HttpStatusCode.NotFound, null)]
    [InlineData("cancelled", HttpStatusCode.OK, "Cancelled Study Skills")]
    [InlineData("past", HttpStatusCode.OK, "Past Study Skills")]
    [InlineData("starts now", HttpStatusCode.OK, "Study Skills Starts Now")]
    [InlineData("missing", HttpStatusCode.NotFound, null)]
    public async Task Details_DisplaysPublicEventsAndReportsCancellation(
        string example, HttpStatusCode expected, string? title)
    {
        using var response = await fixture.Client.GetAsync($"/Events/Details/{fixture.DetailIds[example]}");

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains($"<h1>{title}</h1>", html);
            Assert.Contains("Academic", html);
            Assert.Contains("Campus Events Office", html);
            const string cancellationNotice = "role=\"status\">This Event has been cancelled.</p>";
            if (example == "cancelled")
            {
                Assert.Contains(cancellationNotice, html);
            }
            else
            {
                Assert.DoesNotContain(cancellationNotice, html);
            }
        }
    }

    [Fact]
    public async Task Details_DoesNotAcceptPost()
    {
        using var response = await fixture.Client.PostAsync($"/Events/Details/{fixture.DetailIds["published"]}", null);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    private static string FindLink(string html, string label)
    {
        var link = Regex.Match(html, $"<a[^>]*href=\"([^\"]+)\"[^>]*>{Regex.Escape(label)}</a>");
        Assert.True(link.Success, $"Expected a link labeled {label}.");
        return WebUtility.HtmlDecode(link.Groups[1].Value);
    }
}

public class EventsHttpFixture : IAsyncLifetime
{
    private IsolatedSqlServerDatabase? database;
    private WebApplicationFactory<EventsController>? factory;

    public HttpClient Client { get; private set; } = null!;
    public int AcademicId { get; private set; }
    public IReadOnlyDictionary<string, int> DetailIds { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        var connectionString = db.Database.GetConnectionString();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 14, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        var now = clock.GetLocalNow().DateTime;
        var academic = new Category { Name = "Academic" };
        var career = new Category { Name = "Career" };
        var organizer = new ApplicationUser { Id = "http-test-organizer", DisplayName = "Campus Events Office" };
        var workshops = Enumerable.Range(1, 52)
            .Select(number => CreateEvent($"Study Skills Workshop {number:D2}", academic, now.AddDays(number)))
            .ToArray();
        foreach (var workshop in workshops.Take(26))
        {
            workshop.Location = "Library & Learning";
        }
        var draft = CreateEvent("Draft Study Skills", academic, now.AddDays(1), EventStatus.Draft);
        var cancelled = CreateEvent("Cancelled Study Skills", academic, now.AddDays(1), EventStatus.Cancelled);
        var past = CreateEvent("Past Study Skills", academic, now.AddDays(-1));
        var startsNow = CreateEvent("Study Skills Starts Now", academic, now);
        db.Events.AddRange(workshops);
        db.Events.AddRange(CreateEvent("Career Study Skills", career, now.AddHours(2)), draft, cancelled, past, startsNow);
        await db.SaveChangesAsync();
        AcademicId = academic.Id;
        DetailIds = new Dictionary<string, int>
        {
            ["published"] = workshops[0].Id,
            ["draft"] = draft.Id,
            ["cancelled"] = cancelled.Id,
            ["past"] = past.Id,
            ["starts now"] = startsNow.Id,
            ["missing"] = int.MaxValue
        };

        factory = new WebApplicationFactory<EventsController>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = connectionString }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });
        });
        Client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        Event CreateEvent(string title, Category category, DateTime start, EventStatus status = EventStatus.Published)
            => new()
            {
                Title = title,
                Description = "HTTP integration test event.",
                Location = "Campus Library",
                StartDateTime = start,
                EndDateTime = start.AddHours(1),
                Capacity = 40,
                Status = status,
                CreatedAt = now.AddDays(-2),
                Category = category,
                Organizer = organizer
            };
    }

    public async Task DisposeAsync()
    {
        Client?.Dispose();
        if (factory is not null)
        {
            await factory.DisposeAsync();
        }
        if (database is not null)
        {
            await database.DisposeAsync();
        }
    }
}
