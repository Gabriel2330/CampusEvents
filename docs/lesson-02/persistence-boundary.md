# Diagram the persistence boundary

## Event relationships

The diagram uses the C# entity names. EF Core maps `Event` to `Events`, `Category` to `Categories`, and `ApplicationUser` to `AspNetUsers`.

```mermaid
erDiagram
    Category ||..o{ Event : categorizes
    ApplicationUser ||..o{ Event : organizes

    Event {
        int Id PK
        int CategoryId FK
        string OrganizerId FK
    }
    Category {
        int Id PK
    }
    ApplicationUser {
        string Id PK
    }
```

Each event has exactly one category and one organizer. A category or organizer can be associated with zero or more events. Both relationships are non-identifying because `Events.Id` is the event's primary key and neither foreign key is part of it.

| Primary key | Referencing foreign key | SQL Server type |
| --- | --- | --- |
| `Events.Id` | | `int` |
| `Categories.Id` | `Events.CategoryId` | `int` |
| `AspNetUsers.Id` | `Events.OrganizerId` | `nvarchar(450)` |

## How Details crosses the persistence boundary

1. The conventional route maps `GET /Events/Details/{id}` to `EventsController.Details` and binds the route value to the action's integer `id`.
2. `UpcomingPublishedEvents()` reads the current local time from `TimeProvider` and composes an `IQueryable<Event>` from `db.Events`. It applies `AsNoTracking()`, eagerly includes `Category`, and filters for `Status == EventStatus.Published` and `StartDateTime > now`. `Details` adds the `Organizer` include. These operations build the query without executing it.
3. `SingleOrDefaultAsync(event => event.Id == id, cancellationToken)` adds the ID predicate and triggers execution. EF Core's SQL Server provider translates the ID, status, and start-time predicates into SQL and joins the related tables through the two foreign keys. SQL Server applies those predicates before EF Core materializes the result. This is a description of the query derived from the source code.
4. EF Core materializes a matching row as an `Event` with its `Category` and `Organizer` populated. `AsNoTracking()` keeps those entities out of the context's change tracker. If the query returns zero rows, `SingleOrDefaultAsync` returns `null`.

| Requested event | Query result | HTTP response |
| --- | --- | --- |
| Existing `Published` event starting strictly after the current local time | The ID, status, and start-time predicates all match. | `View(campusEvent)` renders the Details page with the category name and organizer display name, yielding HTTP 200 on successful rendering. |
| Existing `Draft` event starting strictly after the current local time | The status predicate excludes the row. EF Core returns `null` without materializing the draft. | `NotFound()` yields HTTP 404. |

A missing ID or a published event that starts at or before the current local time also produces HTTP 404.

## Cross-check against the repository

- The [initial migration](../../src/CampusEvents/Migrations/20261208031615_InitialCreate.cs) declares all three primary keys. It defines both event foreign keys as non-nullable, indexes each one, and restricts deletion of a referenced category or organizer. The constraint names are `FK_Events_Categories_CategoryId` and `FK_Events_AspNetUsers_OrganizerId`. The [EF Core model configuration](../../src/CampusEvents/Data/ApplicationDbContext.cs) declares the same one-to-many relationships and maps `ApplicationUser` to `AspNetUsers`.
- The migration enforces which category and organizer an event can reference. The [controller](../../src/CampusEvents/Controllers/EventsController.cs) determines which events the catalog exposes and uses both relationships to load the data consumed by the [Details view](../../src/CampusEvents/Views/Events/Details.cshtml). The migration stores `Status` as an `int` and `StartDateTime` as `datetime2`. The visibility predicates come from the controller.
- [Application startup](../../src/CampusEvents/Program.cs) configures the SQL Server provider and conventional routing. The existing [controller tests](../../tests/CampusEvents.Tests/EventsControllerTests.cs) cover an upcoming published event and an upcoming draft with a fixed clock. They assert the returned view model and both loaded navigations for the published event, a 404 result for the draft, and an empty change tracker in both cases. These assertions exercise the action directly. The HTTP 200 behavior follows from MVC rendering its view result.
