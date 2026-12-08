# Campus Events Management System

CampusEvents is the Campus Events Management System (CEMS) project for COMP2052. Lesson 02 uses ASP.NET Core MVC, Razor views, and Entity Framework Core with SQL Server to display a public event catalog and individual event details.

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
| `src/CampusEvents/Views/` | Razor views for Home, the event catalog and details, and shared pages |
| `src/CampusEvents/wwwroot/` | Static CSS, JavaScript, and favicon |
| `tests/CampusEvents.Tests/` | xUnit controller and persistence tests against SQL Server |
| `docs/lesson-02/` | Exercise write-ups and verification evidence |
| `RTM.MD` | Historical Lesson 01 evidence and Lesson 02 verification |

## Requirements

- Git to work with the `lesson-02` branch.
- The .NET 10 SDK to restore, build, test, and run the solution. Both projects target `net10.0`. Run `dotnet --version` to check the active SDK.
- The EF Core SQL Server and Design packages and the local `dotnet-ef` tool use version `10.0.13`. The test project uses `Microsoft.Extensions.TimeProvider.Testing` version `10.0.0`.
- A running SQL Server Express instance and a Windows account with access to create the local development database and its schema. Lesson 02 was verified against SQL Server 2025 Express at `localhost\SQLEXPRESS`.

## Run locally

Run the following commands from the root of the local repository in PowerShell.

```powershell
git switch lesson-02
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

Each test case uses `IsolatedSqlServerDatabase` to create a separate `CemsL02Test_<GUID>` database, apply the application's migrations with `MigrateAsync()`, and drop the database it created. `FakeTimeProvider` fixes the local time for the visibility checks, including events starting exactly at that time.

The final Lesson 02 build completed with 0 warnings and 0 errors. On SQL Server Express, `dotnet test` reported 9 passed, 0 failed, and 0 skipped. Two catalog tests cover filtering, chronological order, the ID tie-breaker, and an empty result. Six details cases cover a visible event and 404 results for draft events, cancelled events, past events, events starting at the current time, and unknown IDs. The persistence test verifies that SQL Server rejects capacity 0 under `CK_Events_CapacityPositive` and accepts capacity 1. A server query after the run found zero `CemsL02Test_` databases.

## Public event pages

The catalog at `/Events` lists events that are published and start after the current local time. It sorts by start time and then by event ID. An empty catalog displays “There are no upcoming published events to display.”

Each event title links to `/Events/Details/{id}`. The details page shows the title, description, category, organizer, location, start, end, and capacity. An unknown ID or an event outside the public catalog returns HTTP 404.

## Development data

On Development startup, the initializer adds the Campus Events Office organizer, the Academic, Social, and Career categories, and six sample events when the corresponding records are missing. Study Skills Workshop is a published Academic event with capacity 40. On insertion it starts at 16:00 local time, 60 days from the insertion date, and ends an hour later. The initializer checks event titles within the seed organizer's records and preserves existing rows and dates. The public sample events age out of the catalog as their scheduled dates pass. SQL command logging is enabled in Development.

## Lesson 02 exercises

1. [Persistence boundary](docs/lesson-02/persistence-boundary.md) diagrams the category and organizer relationships and traces published and draft requests through SQL and MVC.
2. [Query inspection](docs/lesson-02/query-inspection.md) records `ToQueryString()` output and executed commands. Temporarily omitting the published-status filter in a copy added a draft and a cancelled event to the catalog. The original query was verified again immediately afterward.
3. [Study Skills Workshop](docs/lesson-02/study-skills-workshop.md) records two startups in each disposable database, the browser verification, and the incident follow-up. The read-only follow-up found the five original events and one workshop in `CampusEventsDb`.
4. [Automated result](docs/lesson-02/automated-result.md) records SQL Server's capacity check, the test fixture's database-name verification and cleanup, and the complementary migration scenario.
