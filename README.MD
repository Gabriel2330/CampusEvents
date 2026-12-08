# Campus Events Management System

CampusEvents is the Campus Events Management System (CEMS) project for COMP2052. Lesson 02 uses ASP.NET Core MVC, Razor views, and Entity Framework Core with SQL Server to display a public event catalog and individual event details. Lesson 03 adds search, category filtering, and pagination to the catalog.

## Project structure

| Path | Contents |
| --- | --- |
| `CampusEvents.slnx` | Solution containing the web app and test project |
| `dotnet-tools.json` | Local manifest for `dotnet-ef` |
| `src/CampusEvents/` | ASP.NET Core MVC web app, startup configuration, and launch profiles |
| `src/CampusEvents/Controllers/` | Home and Events controllers |
| `src/CampusEvents/Data/` | EF Core context and Development data initializer |
| `src/CampusEvents/Migrations/` | `InitialCreate` migration and EF Core model snapshot |
| `src/CampusEvents/Models/` | Event, category, organizer, event status, and error view model |
| `src/CampusEvents/ViewModels/` | Catalog search and pagination data and the invalid page size message |
| `src/CampusEvents/Views/` | Razor views for Home, the event catalog and details, and shared pages |
| `src/CampusEvents/wwwroot/` | Static CSS, JavaScript, and favicon |
| `tests/CampusEvents.Tests/` | xUnit controller, HTTP integration, and persistence tests against SQL Server |
| `docs/lesson-02/` | Exercise write-ups and verification evidence |
| `RTM.MD` | Lesson 01, 02, and 03 verification evidence |

## Requirements

- Git to work with the `lesson-03` branch.
- The .NET 10 SDK to restore, build, test, and run the solution. Both projects target `net10.0`. Run `dotnet --version` to check the active SDK.
- The EF Core SQL Server and Design packages and the local `dotnet-ef` tool use version `10.0.13`. The test project uses `Microsoft.Extensions.TimeProvider.Testing` version `10.0.0`.
- A running SQL Server Express instance and a Windows account with access to create the local development database and its schema. Lesson 02 was verified against SQL Server 2025 Express at `localhost\SQLEXPRESS`.

## Run locally

Run the following commands from the root of the local repository in PowerShell.

```powershell
git switch lesson-03
dotnet restore CampusEvents.slnx
dotnet tool restore
```

Store `ConnectionStrings:DefaultConnection` in User Secrets for the web project. The example uses a local SQL Server Express instance and Windows integrated authentication. Update the server name if your local instance differs. The command stores the connection string in your user profile outside the repository.

```powershell
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' 'Server=localhost\SQLEXPRESS;Database=CampusEventsDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True' --project src/CampusEvents/CampusEvents.csproj
```

Use a database dedicated to this project. Before applying the migration to an existing database, confirm that it belongs to CampusEvents and review its migration history. The `InitialCreate` migration prepares the schema. Apply it before starting the app in Development, where the initializer expects the tables to exist.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project src/CampusEvents/CampusEvents.csproj --context ApplicationDbContext
dotnet build CampusEvents.slnx
dotnet run --project src/CampusEvents/CampusEvents.csproj --launch-profile http
```

Open [http://localhost:5026/Events](http://localhost:5026/Events) using the `http` launch profile. Press `Ctrl+C` to stop the app.

## Automated tests

Run `dotnet test` from the repository root with SQL Server Express running at `localhost\SQLEXPRESS` and a Windows account authorized to create and drop the test databases.

The test suite uses `IsolatedSqlServerDatabase` to create temporary `CemsL02Test_<GUID>` databases, apply the application's migrations with `MigrateAsync()`, and drop the databases it creates. Controller and persistence tests create databases per case. The Lesson 03 HTTP integration fixture shares a seeded database across its cases. `FakeTimeProvider` fixes the local time for visibility checks, including events starting exactly at that time.

The final Lesson 02 build completed with 0 warnings and 0 errors. On SQL Server Express, `dotnet test` reported 9 passed, 0 failed, and 0 skipped. Two catalog tests cover filtering, chronological order, the ID tie-breaker, and an empty result. Six details cases cover a visible event and 404 results for draft events, cancelled events, past events, events starting at the current time, and unknown IDs. The persistence test verifies that SQL Server rejects capacity 0 under `CK_Events_CapacityPositive` and accepts capacity 1. A server query after the run found zero `CemsL02Test_` databases.

## Public event pages

The catalog at `/Events` lists events that are published and start after the current local time. It sorts by start time and then by event ID. In Lesson 02, an empty catalog displayed “There are no upcoming published events to display.” Lesson 03 displays “No upcoming published events match your filters.”

Each event title links to `/Events/Details/{id}`. The details page shows the title, description, category, organizer, location, start, end, and capacity. An unknown ID or an event outside the public catalog returns HTTP 404.

## Development data

On Development startup, the initializer adds the Campus Events Office organizer, the Academic, Social, and Career categories, and six sample events when the corresponding records are missing. Study Skills Workshop is a published Academic event with capacity 40. On insertion it starts at 16:00 local time, 60 days from the insertion date, and ends an hour later. The initializer checks event titles within the seed organizer's records and preserves existing rows and dates. The public sample events age out of the catalog as their scheduled dates pass. SQL command logging is enabled in Development.

## Lesson 02 exercises

1. [Persistence boundary](docs/lesson-02/persistence-boundary.md) diagrams the category and organizer relationships and traces published and draft requests through SQL and MVC.
2. [Query inspection](docs/lesson-02/query-inspection.md) records `ToQueryString()` output and executed commands. Temporarily omitting the published-status filter in a copy added a draft and a cancelled event to the catalog. The original query was verified again immediately afterward.
3. [Study Skills Workshop](docs/lesson-02/study-skills-workshop.md) records two startups in each disposable database, the browser verification, and the incident follow-up. The read-only follow-up found the five original events and one workshop in `CampusEventsDb`.
4. [Automated result](docs/lesson-02/automated-result.md) records SQL Server's capacity check, the test fixture's database-name verification and cleanup, and the complementary migration scenario.

## Lesson 03 catalog

- **Checkpoint A.** The GET form on `/Events` trims `search` and uses `Contains` to match part of a title or location. An optional `categoryId` narrows those results. The query stays asynchronous and uses `AsNoTracking()`. Categories are loaded separately in name order. The form retains selections, and each card links to the existing details page.
- **Checkpoint B.** `CountAsync()` counts filtered results. SQL Server applies `OrderBy`, `ThenBy`, `Skip`, and `Take` before results are materialized. An absent, malformed, zero, or negative `page` resolves to page 1. A page above the available range resolves to the last page. The catalog displays the total and current range, with **First**, **Previous**, **Next**, and **Last** when several pages are available.
- **Independent Challenge.** The page size selector offers 10, 25, and 50 events, with 10 as the default. An explicit empty, unsupported, or malformed `pageSize` returns HTTP 400 with an explanation and a server-generated **Return to Events** link. Pagination links retain `search`, `categoryId`, and `pageSize`. Applying filters or submitting a new size starts at page 1. **Clear** removes search and category while retaining the size. With zero matches, the request returns HTTP 200 with current page 1 and zero total pages. The view shows the empty state without a range or pagination.

### Lesson 03 verification

- On December 8, 2026, the final `dotnet build` completed with 0 warnings and 0 errors. `dotnet test` reported **37 passed, 0 failed, and 0 skipped** using Windows authentication for SQL Server. The suite includes 13 HTTP integration cases through MVC and a standalone controller test for page 2 with `pageSize` omitted. Both use isolated SQL Server databases and `FakeTimeProvider`. The final SQL Server catalog check found zero databases with the test fixture's `CemsL02Test_` prefix.
- Microsoft Edge 158.0.4370.61 passed the headless checks against a freshly published local copy. Before starting the app, the verification checked `SELECT DB_NAME()` against a disposable SQL Server database seeded with 55 events. The browser verified title and location searches, category and combined filters, all four pagination links, sizes 10, 25, and 50, **Clear**, the empty state, HTTP 400 for `pageSize=abc` and `pageSize=1`, and navigation to and from **Details**.
- The browser run captured screenshots at 1366 px and 320 px. At 320 px the filters stacked, cards used one column, and the page had no horizontal scrolling. The keyboard check verified visible focus, Tab order through the form, and form submission with Enter. A read-only query of `sys.databases` after both runs returned zero databases with the `CemsL02Test_` prefix.

### Lesson 03 exercises

1. [Diagram the retrieval contract](docs/lesson-03/retrieval-contract.md) traces the GET inputs through model binding, validation, SQL filtering and pagination, and Razor. An Edge capture shows **Next** retaining the filters and returning 25 cards for results 26–50 of 52.
2. [Diagnose an unstable page boundary](docs/lesson-03/unstable-pagination.md) compares three pages of events with tied start times. The observed page boundaries matched after removing the ID tie-breaker in a temporary copy. The report explains why the order of ties remains unspecified without the ID. Omitting `pageSize` from **Next** caused the request to use the default of 10 and repeat IDs 11–20 from page 1. Restoring the link returned IDs 26–50.
3. [Add an independent regression boundary](docs/lesson-03/regression-test.md) documents a standalone controller test that asserts 12 total matches, page 2, a default page size of 10, and the exact two returned events. It also records how an unescaped ampersand in **Next** widened the HTTP search from 26 to 52 results, and how restoring URL encoding made the regression test pass.
4. [Evaluate a pagination alternative](docs/lesson-03/pagination-alternative.md) compares offset and keyset pagination and explains why offset fits the catalog's numbered pages, result ranges, and navigation links. The comparison uses the actual EF Core query and the captured SQL. No performance measurements were taken.
