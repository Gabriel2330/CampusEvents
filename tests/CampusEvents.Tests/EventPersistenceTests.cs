using CampusEvents.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace CampusEvents.Tests;

public class EventPersistenceTests(ITestOutputHelper output)
{
    [Fact]
    public async Task SaveChanges_RejectsEventWithZeroCapacity()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var db = database.Context;
        await db.Database.OpenConnectionAsync();
        try
        {
            await database.VerifyDatabaseAsync();
            output.WriteLine($"Verified database: {database.DatabaseName}");
            var start = new DateTime(2027, 2, 6, 16, 0, 0);
            var campusEvent = new Event
            {
                Title = "Capacity constraint test",
                Description = "Tests the minimum event capacity.",
                Location = "Campus Library",
                StartDateTime = start,
                EndDateTime = start.AddHours(1),
                Capacity = 0,
                Status = EventStatus.Published,
                CreatedAt = start.AddDays(-1),
                Category = new Category { Name = "Academic" },
                Organizer = new ApplicationUser { Id = "capacity-test", DisplayName = "Events Office" }
            };
            db.Events.Add(campusEvent);

            var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            var sqlFailure = Assert.IsType<SqlException>(failure.InnerException);
            Assert.Contains(sqlFailure.Errors.Cast<SqlError>(), error =>
                error.Number == 547 &&
                error.Message.Contains("CK_Events_CapacityPositive", StringComparison.Ordinal));
            Assert.False(await db.Events.AnyAsync());
            output.WriteLine("SQL Server rejected Capacity = 0 with error 547 (CK_Events_CapacityPositive).");

            campusEvent.Capacity = 1;
            await db.SaveChangesAsync();
            Assert.Equal(1, await db.Events.Select(item => item.Capacity).SingleAsync());
            output.WriteLine("SQL Server accepted Capacity = 1.");
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
