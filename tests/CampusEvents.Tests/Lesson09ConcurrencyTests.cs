using System.Net;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;
using static CampusEvents.Tests.AuthenticationHttpTests;

namespace CampusEvents.Tests;

public class Lesson09ConcurrencyTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("Publish", true)]
    [InlineData("Publish", false)]
    [InlineData("Cancel", true)]
    [InlineData("Cancel", false)]
    [InlineData("AdminCancel", true)]
    [InlineData("AdminCancel", false)]
    [InlineData("RegistrationCancel", true)]
    [InlineData("RegistrationCancel", false)]
    [InlineData("Register", true)]
    [InlineData("Register", false)]
    public async Task EventWritersObserveCommittedStateInBothOrders(string operation, bool primaryFirst)
    {
        var gate = new EventLockGate();
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(gate)));

        using var primary = fixture.CreateClient();
        using var secondary = fixture.CreateClient();
        using var organizerLogin = await LoginAsync(primary, AuthenticationHttpFixture.OrganizerEmail, fixture.OrganizerPassword);
        Assert.Equal(HttpStatusCode.Redirect, organizerLogin.StatusCode);
        var secondaryEmail = operation == "AdminCancel" ? AuthenticationHttpFixture.AdministratorEmail :
            operation is "RegistrationCancel" or "Register" ? NewEmail() : AuthenticationHttpFixture.OrganizerEmail;
        var secondaryPassword = operation == "AdminCancel" ? fixture.AdministratorPassword :
            operation is "RegistrationCancel" or "Register" ? AuthenticationHttpFixture.NewPassword() : fixture.OrganizerPassword;
        if (operation is "RegistrationCancel" or "Register")
        {
            using var created = await RegisterAsync(secondary, secondaryEmail, secondaryPassword, secondaryPassword);
            Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        }
        using var secondaryLogin = await LoginAsync(secondary, secondaryEmail, secondaryPassword);
        Assert.Equal(HttpStatusCode.Redirect, secondaryLogin.StatusCode);

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var organizer = (await users.FindByEmailAsync(AuthenticationHttpFixture.OrganizerEmail))!;
        var actor = (await users.FindByEmailAsync(secondaryEmail))!;
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetLocalNow().DateTime;
        var start = now.AddDays(1);
        var item = new Event
        {
            OrganizerId = organizer.Id, Title = "Concurrent test Event", Description = "Fictional fixture",
            Location = "Classroom", CreatedAt = now, StartDateTime = start, EndDateTime = start.AddHours(1),
            Capacity = 1, CategoryId = await db.Categories.Select(category => category.Id).FirstAsync(),
            Status = operation == "Publish" ? EventStatus.Draft : EventStatus.Published
        };
        db.Add(item);
        await db.SaveChangesAsync();
        var registration = new Registration { EventId = item.Id, UserId = actor.Id, CreatedAt = now };
        if (operation == "RegistrationCancel")
        {
            db.Add(registration);
            await db.SaveChangesAsync();
        }

        var edit = $"/Events/Edit/{item.Id}";
        var editFields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(await primary.GetStringAsync(edit)),
            ["Title"] = item.Title, ["Description"] = item.Description, ["Location"] = item.Location,
            ["CategoryId"] = item.CategoryId.ToString(), ["Capacity"] = "1",
            ["StartDateTime"] = now.AddHours(-2).ToString("yyyy-MM-ddTHH:mm"),
            ["EndDateTime"] = now.AddHours(-1).ToString("yyyy-MM-ddTHH:mm")
        };
        var primaryPath = operation == "Register" ? $"/Events/Cancel/{item.Id}" : edit;
        var secondaryPath = operation switch
        {
            "AdminCancel" => $"/Admin/CancelEvent/{item.Id}?page=2&pageSize=25",
            "RegistrationCancel" => $"/Registrations/Cancel/{registration.Id}",
            "Register" => $"/Registrations/Register/{item.Id}",
            _ => $"/Events/{operation}/{item.Id}"
        };
        var secondaryTokenPath = operation switch
        {
            "AdminCancel" => "/Admin/Events",
            "RegistrationCancel" or "Register" => "/Participant",
            _ => "/Events/Manage"
        };
        var secondaryFields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ReadToken(await secondary.GetStringAsync(secondaryTokenPath))
        };

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Task<HttpResponseMessage> Primary() => SendAsync(primary, primaryPath, editFields, timeout.Token);
        Task<HttpResponseMessage> Secondary() => SendAsync(secondary, secondaryPath, secondaryFields, timeout.Token);
        gate.Armed = true;
        var firstTask = primaryFirst ? Primary() : Secondary();
        Task<HttpResponseMessage>? secondTask = null;
        string? wait = null;
        try
        {
            var holder = await gate.Holder.Task.WaitAsync(timeout.Token);
            secondTask = primaryFirst ? Secondary() : Primary();
            await using var observer = new SqlConnection(db.Database.GetConnectionString());
            await observer.OpenAsync(timeout.Token);
            await using var command = observer.CreateCommand();
            command.CommandText = """
                SELECT TOP (1) CONCAT(session_id, ':', wait_type)
                FROM sys.dm_exec_requests
                WHERE blocking_session_id = @holder AND database_id = DB_ID() AND wait_type LIKE 'LCK[_]%'
                """;
            command.Parameters.AddWithValue("@holder", holder);
            while (wait is null && !secondTask.IsCompleted)
            {
                wait = (string?)await command.ExecuteScalarAsync(timeout.Token);
                if (wait is null) await Task.Delay(25, timeout.Token);
            }
            Assert.NotNull(wait);
            output.WriteLine($"Catalog {observer.Database}, Event {item.Id}, clock {now:O} UTC-04, holder {holder}, waiter {wait}.");
        }
        finally
        {
            gate.Release.TrySetResult();
            if (secondTask is null) timeout.Cancel();
        }

        using var first = await firstTask;
        using var second = await secondTask!;
        var primaryResult = primaryFirst ? first : second;
        var secondaryResult = primaryFirst ? second : first;
        var editSucceeded = operation != "Register" && (primaryFirst || operation is "Publish" or "RegistrationCancel");
        await AssertFeedbackAsync(primary, primaryResult, "/Events/Manage", operation == "Register"
            ? "Event cancelled successfully."
            : editSucceeded ? "Event updated successfully." : "Cancelled events cannot be edited.");
        var (destination, feedback) = operation switch
        {
            "Publish" => ("/Events/Manage", primaryFirst
                ? "The event must start in the future to be published." : "Event published successfully."),
            "Cancel" => ("/Events/Manage", primaryFirst
                ? "The event must start in the future to be cancelled." : "Event cancelled successfully."),
            "AdminCancel" => ("/Admin/Events?page=2&pageSize=25", primaryFirst
                ? "A Published Event can be cancelled only before it starts." : $"{item.Title} was cancelled by an Administrator."),
            "RegistrationCancel" => ("/Registrations/Mine", primaryFirst
                ? "A Registration can be cancelled only before the Event begins."
                : "Your Registration was cancelled and the place is available again."),
            _ => primaryFirst ? ("/Events", "Registration is unavailable for this Event.")
                : ($"/Events/Details/{item.Id}", "Registration confirmed.")
        };
        await AssertFeedbackAsync(secondary, secondaryResult, destination, feedback);

        await using var verify = fixture.Services.CreateAsyncScope();
        var committed = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await committed.Events.AsNoTracking().SingleAsync(row => row.Id == item.Id);
        var current = await committed.Registrations.Where(row => row.EventId == item.Id).Select(row => row.UserId).ToListAsync();
        var expectedStatus = operation switch
        {
            "Publish" => primaryFirst ? EventStatus.Draft : EventStatus.Published,
            "Cancel" or "AdminCancel" => primaryFirst ? EventStatus.Published : EventStatus.Cancelled,
            "Register" => EventStatus.Cancelled,
            _ => EventStatus.Published
        };
        Assert.Equal(expectedStatus, saved.Status);
        Assert.Equal(organizer.Id, saved.OrganizerId);
        Assert.Equal(1, saved.Capacity);
        Assert.Equal(editSucceeded ? now.AddHours(-2) : start, saved.StartDateTime);
        var shouldHaveRegistration = operation switch
        {
            "RegistrationCancel" => primaryFirst,
            "Register" => !primaryFirst,
            _ => false
        };
        Assert.Equal(shouldHaveRegistration ? new[] { actor.Id } : Array.Empty<string>(), current);
        output.WriteLine($"{operation}; primary first: {primaryFirst}; HTTP {(int)primaryResult.StatusCode}/{(int)secondaryResult.StatusCode}; status {saved.Status}; count {current.Count}.");
        output.WriteLine($"Verified secondary destination {destination} and feedback: {feedback}");
    }

    private static async Task AssertFeedbackAsync(HttpClient client, HttpResponseMessage response,
        string destination, string message)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(destination, response.Headers.Location?.OriginalString);
        Assert.Contains(message, await client.GetStringAsync(destination));
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path,
        Dictionary<string, string> fields, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(path, content, cancellationToken);
    }

    private sealed class EventLockGate : SaveChangesInterceptor
    {
        public bool Armed { get; set; }
        public TaskCompletionSource<int> Holder { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Armed && eventData.Context!.Database.CurrentTransaction is not null
                && eventData.Context.Database.GetDbConnection() is SqlConnection connection
                && Holder.TrySetResult(connection.ServerProcessId))
            {
                await Release.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }
}
