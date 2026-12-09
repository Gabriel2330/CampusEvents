using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Services;

public enum RegistrationAttemptStatus
{
    Success,
    EventNotFound,
    Unavailable,
    Duplicate,
    Full
}

public class RegistrationService(ApplicationDbContext db, TimeProvider clock)
{
    public async Task<RegistrationAttemptStatus> TryRegisterAsync(
        string userId, int eventId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var item = await db.Events
            .FromSqlInterpolated($"SELECT * FROM [dbo].[Events] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {eventId}")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return RegistrationAttemptStatus.EventNotFound;

        var now = clock.GetLocalNow().DateTime;
        if (item.Status != EventStatus.Published || item.StartDateTime <= now)
            return RegistrationAttemptStatus.Unavailable;

        var current = db.Registrations.Where(row => row.EventId == eventId);
        if (await current.AnyAsync(row => row.UserId == userId, cancellationToken))
            return RegistrationAttemptStatus.Duplicate;

        if (await current.CountAsync(cancellationToken) >= item.Capacity)
            return RegistrationAttemptStatus.Full;

        var registration = new Registration { EventId = eventId, UserId = userId, CreatedAt = now };
        db.Registrations.Add(registration);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return RegistrationAttemptStatus.Success;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await transaction.RollbackAsync(cancellationToken);
            db.Entry(registration).State = EntityState.Detached;
            return RegistrationAttemptStatus.Duplicate;
        }
    }
}
