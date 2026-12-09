using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Services;

internal static class EventWriteLock
{
    // Every Event writer acquires this lock before deciding from mutable state.
    public static Task<Event?> LoadAsync(ApplicationDbContext db, int eventId, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("An Event write lock requires an active transaction.");
        }

        return db.Events
            .FromSqlInterpolated($"SELECT * FROM [dbo].[Events] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {eventId}")
            .SingleOrDefaultAsync(cancellationToken);
    }
}
