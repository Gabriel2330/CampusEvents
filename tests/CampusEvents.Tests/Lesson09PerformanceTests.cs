using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Net;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace CampusEvents.Tests;

public class Lesson09PerformanceTests(ITestOutputHelper output)
{
    [Fact]
    public async Task CatalogAndDetailsAtClassroomScale_RecordsTimingsAndBoundedSql()
    {
        var queries = new QueryRecorder();
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(queries)));
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetLocalNow().DateTime;
        var category = await db.Categories.OrderBy(row => row.Id).FirstAsync();
        var organizerId = await db.Events.Select(row => row.OrganizerId).FirstAsync();
        var baseCount = await db.Events.CountAsync();
        var participants = Enumerable.Range(1, 40)
            .Select(number => new ApplicationUser { DisplayName = $"Synthetic participant {number}" }).ToArray();
        var events = Enumerable.Range(1, 500 - baseCount).Select(number => new Event
        {
            Title = $"Classroom scale Event {number}", Location = "Test Campus", Description = "Fictional dataset",
            CreatedAt = now, StartDateTime = now.AddDays(1).AddMinutes(number),
            EndDateTime = now.AddDays(1).AddMinutes(number + 60), Status = EventStatus.Published,
            OrganizerId = organizerId, CategoryId = category.Id, Capacity = 50
        }).ToArray();
        db.AddRange(events);
        db.AddRange(events.Take(50).SelectMany(item => participants.Select(user =>
            new Registration { Event = item, User = user, CreatedAt = now })));
        await db.SaveChangesAsync();
        Assert.Equal(500, await db.Events.CountAsync());
        Assert.Equal(2000, await db.Registrations.CountAsync());
        output.WriteLine($"Catalog {db.Database.GetDbConnection().Database}; 500 Events; 2,000 current Registrations; fixed UTC-04; single sequential HTTP client.");

        using var client = fixture.CreateClient();
        queries.Enabled = true;
        var browse = $"/Events?search=Classroom&categoryId={category.Id}&page=2&pageSize=25";
        var details = $"/Events/Details/{events[0].Id}";
        foreach (var path in new[] { browse, details })
        {
            var durations = new List<long>();
            for (var request = 0; request < 6; request++)
            {
                var start = Stopwatch.GetTimestamp();
                using var response = await client.GetAsync(path);
                var html = await response.Content.ReadAsStringAsync();
                durations.Add((long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Contains("Classroom scale Event", html);
            }
            output.WriteLine($"{path} elapsed ms (warm-up first): {string.Join(", ", durations)}.");
        }

        Assert.Contains(queries.Commands, sql => sql.Contains("COUNT(*)") && sql.Contains("WHERE"));
        Assert.Contains(queries.Commands, sql => sql.Contains("OFFSET") && sql.Contains("FETCH NEXT")
            && sql.Contains("ORDER BY") && sql.Contains("WHERE"));
    }

    private sealed class QueryRecorder : DbCommandInterceptor
    {
        public bool Enabled { get; set; }
        public ConcurrentQueue<string> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Enabled)
            {
                Commands.Enqueue(command.CommandText);
            }
            return ValueTask.FromResult(result);
        }
    }
}
