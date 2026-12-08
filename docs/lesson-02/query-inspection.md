# Inspect the Index and Details queries

## Capture method

On December 8, 2026, a temporary console harness called the existing [controller actions](../../src/CampusEvents/Controllers/EventsController.cs) directly with the application's SQL Server provider (EF Core 10.0.13) and the existing database. It held the local clock at `2026-12-08T00:08:33.6584126` for the capture. The harness bypassed application startup and seeding and issued only reads. EF Core command logging ran with sensitive data logging disabled. The results below are MVC action results from direct calls.

## Index

The controller's debug logger captured this `ToQueryString()` output before `ToListAsync()` executed the query.

```sql
DECLARE @now datetime2 = '2026-12-08T00:08:33.6584126';

SELECT [e].[Id], [e].[Capacity], [e].[CategoryId], [e].[CreatedAt], [e].[Description], [e].[EndDateTime], [e].[Location], [e].[OrganizerId], [e].[StartDateTime], [e].[Status], [e].[Title], [c].[Id], [c].[Name]
FROM [Events] AS [e]
INNER JOIN [Categories] AS [c] ON [e].[CategoryId] = [c].[Id]
WHERE [e].[Status] = 1 AND [e].[StartDateTime] > @now
ORDER BY [e].[StartDateTime], [e].[Id]
```

The command log contained the same `SELECT` with `@now` supplied as a parameter. `Include(Category)` produces the inner join on the required category foreign key. Results are ordered by ascending start time, then ascending ID for events with the same start time.

## Details

For the preview, the harness reused the controller's shared query, included the organizer, and added the requested ID as a `Where` predicate before calling `ToQueryString()`. This captured the following SQL for ID 1.

```sql
DECLARE @now datetime2 = '2026-12-08T00:08:33.6584126';
DECLARE @requestedId int = 1;

SELECT [e].[Id], [e].[Capacity], [e].[CategoryId], [e].[CreatedAt], [e].[Description], [e].[EndDateTime], [e].[Location], [e].[OrganizerId], [e].[StartDateTime], [e].[Status], [e].[Title], [c].[Id], [c].[Name], [a].[Id], [a].[DisplayName]
FROM [Events] AS [e]
INNER JOIN [Categories] AS [c] ON [e].[CategoryId] = [c].[Id]
INNER JOIN [AspNetUsers] AS [a] ON [e].[OrganizerId] = [a].[Id]
WHERE [e].[Status] = 1 AND [e].[StartDateTime] > @now AND [e].[Id] = @requestedId
```

Both calls to the actual `Details` action logged this command when `SingleOrDefaultAsync()` executed.

```sql
SELECT TOP(2) [e].[Id], [e].[Capacity], [e].[CategoryId], [e].[CreatedAt], [e].[Description], [e].[EndDateTime], [e].[Location], [e].[OrganizerId], [e].[StartDateTime], [e].[Status], [e].[Title], [c].[Id], [c].[Name], [a].[Id], [a].[DisplayName]
FROM [Events] AS [e]
INNER JOIN [Categories] AS [c] ON [e].[CategoryId] = [c].[Id]
INNER JOIN [AspNetUsers] AS [a] ON [e].[OrganizerId] = [a].[Id]
WHERE [e].[Status] = 1 AND [e].[StartDateTime] > @now AND [e].[Id] = @id
```

The organizer include adds the inner join on the required `OrganizerId` foreign key and selects the organizer's display name. The ID predicate targets a single event and the query has no `ORDER BY`. EF Core adds `TOP(2)` at execution so `SingleOrDefaultAsync()` can detect a second match. The preview's `@requestedId` comes from the harness variable, while the executed command's `@id` comes from the controller argument.

## Shared filters and tracking

Both actions use `UpcomingPublishedEvents()`. SQL Server evaluates `[e].[Status] = 1`, which matches `Published` in [EventStatus](../../src/CampusEvents/Models/EventStatus.cs), and `[e].[StartDateTime] > @now`, which requires the start time to be strictly in the future. Both actions inherit `AsNoTracking()`. It controls EF Core's handling of materialized entities and adds no SQL clause. The harness observed zero tracked entries after each action.

## Execution evidence

The following excerpts came from `Microsoft.EntityFrameworkCore.Database.Command` with `RelationalEventId.CommandExecuted[20101]`. The parameter values appear as `?` in the command log.

| Action | Local log time | EF Core log excerpt | Observed action result |
| --- | --- | --- | --- |
| `Index` | `00:08:34.963` | `Executed DbCommand (49ms) [Parameters=[@now='?' (DbType = DateTime2)]` | `ViewResult` with two events and zero tracked entries. |
| `Details(1)` | `00:08:35.053` | `Executed DbCommand (13ms) [Parameters=[@now='?' (DbType = DateTime2), @id='?' (DbType = Int32)]` | `ViewResult` for the first event from `Index` and zero tracked entries. |
| `Details(3)` | `00:08:35.059` | `Executed DbCommand (1ms) [Parameters=[@now='?' (DbType = DateTime2), @id='?' (DbType = Int32)]` | `NotFoundResult` with status 404 and zero tracked entries. |

A separate read-only lookup with `[e].[Status] = 0` confirmed that draft ID 3 existed and started at `2027-02-15T15:00:00`, after the captured cutoff. The status predicate excluded it from `Details`.

## Temporary comparison without the Published predicate

In a later run on December 8, 2026, the harness compared the original controller with a temporary copy that omitted `Status == EventStatus.Published` from `UpcomingPublishedEvents()`. Both used the same local cutoff, `2026-12-08T00:30:00`, and queried `CampusEventsDb` directly. The harness bypassed application startup and intercepted commands to allow only `SELECT` statements on this path. It called the original controller again immediately after the comparison and restored the predicate in the temporary source when the run ended.

The previews from `ToQueryString()` and the executed SQL both lost the status comparison. The following `WHERE` clauses are from the EF Core `CommandExecuted[20101]` logs. The `Details(3)` preview showed the same change and represented the requested ID as the literal `3`.

| Action | Original SQL excerpt | Temporary SQL excerpt |
| --- | --- | --- |
| `Index` | `WHERE [e].[Status] = 1 AND [e].[StartDateTime] > @now` | `WHERE [e].[StartDateTime] > @now` |
| `Details(3)` | `WHERE [e].[Status] = 1 AND [e].[StartDateTime] > @now AND [e].[Id] = @id` | `WHERE [e].[StartDateTime] > @now AND [e].[Id] = @id` |

The `Index` commands at `00:34:10.118` and `00:34:10.302` both joined `Categories` and ordered by start time, then ID. The `Details` commands at `00:34:10.195` and `00:34:10.344` both used `TOP(2)` and joined `Categories` and `AspNetUsers`.

| Run | `Index` results in returned order | `Details(3)` action result |
| --- | --- | --- |
| Original | 1 Published, 2 Published, 6 Published | `NotFoundResult` with status 404 |
| Without the Published predicate | 1 Published, 2 Published, 6 Published, 3 Draft, 4 Cancelled | `ViewResult` for Welcome Mixer Planning Draft (ID 3) |
| Original recheck | 1 Published, 2 Published, 6 Published | `NotFoundResult` with status 404 |

The future-date predicate continued to exclude the past event (ID 5). Removing the status predicate alone exposed the future draft and cancelled event in the catalog and made the draft available to the details action. All three runs reported zero tracked entries.

After the comparison, `dotnet build` succeeded with zero warnings and zero errors, and `dotnet test --no-build` passed all nine tests.
