# Campus Events Management System

CampusEvents is the Campus Events Management System (CEMS) project for COMP2052. Lesson 02 uses ASP.NET Core MVC, Razor views, and Entity Framework Core with SQL Server to display a public event catalog and individual event details. Lesson 03 adds search, category filtering, and pagination to the catalog. Lesson 04 adds ASP.NET Core Identity, account registration and sign-in, and authenticated account actions.

## Project structure

| Path | Contents |
| --- | --- |
| `CampusEvents.slnx` | Web app, test project and operator-only Identity bootstrap tool |
| `dotnet-tools.json` | Local manifest for `dotnet-ef` |
| `src/CampusEvents/` | ASP.NET Core MVC web app, startup configuration, and launch profiles |
| `src/CampusEvents/Controllers/` | Catalog, account, participant, Organizer and Administrator workflows |
| `src/CampusEvents/Data/` | EF Core Identity context and Development seeders |
| `src/CampusEvents/Migrations/` | Event, Identity, Registration and Category migrations and the EF Core model snapshot |
| `src/CampusEvents/Models/` | Event, category, application user, role names, event status, and error view model |
| `src/CampusEvents/ViewModels/` | Catalog search, pagination, request errors, registration, login, and organizer event input |
| `src/CampusEvents/Views/` | Razor views for Home, Events, Account, Participant, and shared pages |
| `src/CampusEvents/wwwroot/` | Static CSS, JavaScript, and favicon |
| `tests/CampusEvents.Tests/` | xUnit controller, HTTP integration, and persistence tests against SQL Server |
| `docs/lesson-02/` | Exercise write-ups and verification evidence |
| `docs/lesson-03/` | Catalog retrieval, pagination, and regression exercises |
| `docs/lesson-04/` | Identity migration, seeding, account tests, Edge verification, and User Secrets |
| `docs/lesson-05/` | Organizer management, event forms, regression checks, and guided exercises |
| `docs/lesson-06/` | Event lifecycle, manual verification, and guided exercises |
| `docs/lesson-07/` | Participant registration, SQL Server concurrency, and verification |
| `docs/lesson-08/` | Organizer oversight, Administrator workflows and isolated browser runner |
| `docs/lesson-09/` | Published-app loopback checkpoint, restart and SQL outage rehearsal |
| `RTM.MD` | Historical evidence and links to the current SRS acceptance record |
| `.github/workflows/cems-ci.yml` | Reusable Release build, real SQL Server tests, TRX and ZIP with SHA-256 |

## Requirements

- Git. The public repository defaults to `main` and retains the academic branches.
- .NET SDK 10.0.400 matches the CI baseline. The solution targets `net10.0`. Run `dotnet --version` to check the active SDK.
- EF Core SQL Server and Design and `dotnet-ef` use `10.0.13`. ASP.NET Core Identity EF Core uses `10.0.16`.
- A running SQL Server Express instance and a Windows account with access to create the local development database and its schema. Lesson 02 was verified against SQL Server 2025 Express at `localhost\SQLEXPRESS`.

## Run locally

Clone the public repository and run the following commands in PowerShell.

```powershell
git clone https://github.com/Gabriel2330/CampusEvents.git
Set-Location CampusEvents
dotnet restore CampusEvents.slnx
dotnet build CampusEvents.slnx -c Release --no-restore
dotnet test CampusEvents.slnx -c Release --no-build --no-restore
dotnet tool restore
```

Select a dedicated development catalog and store `ConnectionStrings:DefaultConnection` in User Secrets. The example uses a local SQL Server Express instance and Windows integrated authentication. Update the server and catalog for your environment. The setting is stored in your user profile outside the repository.

```powershell
$connection = 'Server=localhost\SQLEXPRESS;Database=CampusEventsLesson09Dev;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' $connection --project src/CampusEvents/CampusEvents.csproj
```

Confirm the selected catalog and review its migration history if it already exists. Apply the four migrations through `EnforceCategoryNameUniqueness` to the dedicated catalog before starting in Development. Review the Lesson 08 Category preflight below when upgrading existing data. Use the [User Secrets procedure](docs/lesson-04/user-secrets.md) to configure both seed accounts before the first Development startup.

```powershell
$previousConnection = $env:ConnectionStrings__DefaultConnection
$env:ConnectionStrings__DefaultConnection = $connection
try {
    dotnet ef database update --project src/CampusEvents/CampusEvents.csproj --context ApplicationDbContext --connection $connection -- --environment Testing
    if ($LASTEXITCODE -ne 0) { throw 'Database migration failed.' }
} finally {
    $env:ConnectionStrings__DefaultConnection = $previousConnection
}
dotnet build CampusEvents.slnx
dotnet run --project src/CampusEvents/CampusEvents.csproj --launch-profile http
```

Open [http://localhost:5026/Events](http://localhost:5026/Events) using the `http` launch profile. Press `Ctrl+C` to stop the app.

To exercise the organizer lifecycle, sign in as the configured Organizer and select **Organizer Events**. Create and publish a draft with a future start, verify it in the public catalog, edit it, then cancel it while it is still upcoming. Check its direct Details URL for the cancellation notice. Create a separate draft to exercise **Keep Event** and confirmed deletion.

## Automated tests

Run `dotnet test` from the repository root. With `CEMS_TEST_SQLSERVER` unset, the fixture uses `localhost\SQLEXPRESS` and Windows integrated authentication. To use an authorized SQL Server instance, set `CEMS_TEST_SQLSERVER` to a SQL Server connection string that explicitly selects `master`. The account must be allowed to create and drop disposable catalogs.

```powershell
$env:CEMS_TEST_SQLSERVER = 'Server=.\SQLEXPRESS;Database=master;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet test
Remove-Item Env:CEMS_TEST_SQLSERVER
```

The fixture rejects connection strings that select an application database or attach a file. It creates and migrates a separate GUID-named catalog for the tests and removes that catalog afterward. The full 157-test suite passed both with the default Express endpoint and with the example override. [Configuration verification](docs/lesson-07/verification.md#test-server-configuration-follow-up)

The test suite uses `IsolatedSqlServerDatabase` to create temporary `CemsL02Test_<GUID>` databases, apply the application's migrations with `MigrateAsync()`, and drop the databases it creates. Controller and persistence tests create databases per case. The Lesson 03 HTTP integration fixture shares a seeded database across its cases. `FakeTimeProvider` fixes the local time for visibility checks, including events starting exactly at that time.

The final Lesson 02 build completed with 0 warnings and 0 errors. On SQL Server Express, `dotnet test` reported 9 passed, 0 failed, and 0 skipped. Two catalog tests cover filtering, chronological order, the ID tie-breaker, and an empty result. Six details cases cover a visible event and 404 results for draft events, cancelled events, past events, events starting at the current time, and unknown IDs. The persistence test verifies that SQL Server rejects capacity 0 under `CK_Events_CapacityPositive` and accepts capacity 1. A server query after the run found zero `CemsL02Test_` databases.

## Public event pages

The catalog at `/Events` lists events that are published and start after the current local time. It sorts by start time and then by event ID. In Lesson 02, an empty catalog displayed “There are no upcoming published events to display.” Lesson 03 displays “No upcoming published events match your filters.”

Each event title links to `/Events/Details/{id}`. Published and Cancelled events have public Details, including events whose start time has passed. Cancelled events display a cancellation notice. Drafts and unknown IDs return HTTP 404. The details page shows the title, description, category, organizer, location, start, end, and capacity.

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

## Lesson 04 — Identity and protected access

- `ApplicationUser` inherits from `IdentityUser` and retains its event relationships. `ApplicationDbContext` uses the EF Core Identity store. Cookie authentication runs after routing and before authorization.
- In Development, the catalog initializer runs before the Identity seeder. The seeder provisions `Administrator` and `Organizer` using the required User Secrets keys, preserves existing passwords, and retains `seed-organizer-001` and its event relationships. Participant is the base capability of an authenticated user.
- Register and Login are public. Registration creates an account without an elevated role or automatic sign-in and displays a one-time confirmation after redirecting to Events. Logout requires an authenticated POST. Account POSTs use antiforgery, and successful login honors a local return URL or falls back to Events.
- Events and published Details remain public. The real application requires authentication for `GET /Participant`, `POST /Account/Logout`, and `GET /Account/AccessDenied`. Participant Area displays the current identity. AccessDenied renders HTTP 403. Administrator and Organizer policy checks use `/__tests/authorization/administrator` and `/__tests/authorization/organizer`, registered only in the test host. The published Edge run received 404 for the administrator probe.

### Lesson 04 evidence

1. [Identity migration and SQL script investigation](docs/lesson-04/identity-migration.md) records an upgrade with preserved users, events, categories, and relationships, plus a fresh migration run. It also explains the generated SQL batch error and the verified batch separation.
2. [Identity seeding](docs/lesson-04/identity-seeding.md) records account provisioning, repeat runs, legacy conflicts, and preservation of the organizer and existing password hashes.
3. [Authentication and authorization tests](docs/lesson-04/authentication-tests.md) documents the MVC account flows, test-only role probes, and the return URL regression found and fixed during testing.
4. [Microsoft Edge verification](docs/lesson-04/browser-verification.md) records the published app's account flows, navigation by identity, responsive checks at 1366 px and 320 px, visible keyboard focus, and Enter submission.
5. [User Secrets configuration](docs/lesson-04/user-secrets.md) gives the exact keys and records startup with missing, complete, and previously provisioned credentials.
6. [Trace the trust boundary](docs/lesson-04/trust-boundary.md) diagrams the challenge, login, cookie validation, and server-side authorization. The HTTP tests verify that a forged `X-User-Id` does not authenticate the request.
7. [Diagnose a rejected account request](docs/lesson-04/rejected-account-request.md) distinguishes MVC field validation from Identity failures. All four rejected requests left the user count unchanged.
8. [Evaluate session and redirect defenses](docs/lesson-04/session-redirect-defenses.md) records the immediate responses and follow-up checks. An external return URL fell back to Events, and Logout without a token returned 400 while preserving the session.
9. [Independently test a role transition](docs/lesson-04/role-transition.md) verifies that the existing session remained denied after membership changed. Signing in again granted access to the test-only Organizer probe.
10. [Review the migration and repository boundary](docs/lesson-04/migration-repository-boundary.md) records an empty-catalog migration and the review of Git, SQL Server, and User Secrets. Ignore rules cover local copies of `secrets.json` and backup files matching `*.bak`.
11. [Lesson 03 catalog regression on Lesson 04](docs/lesson-04/catalog-regression.md) records an anonymous Edge run against implementation commit `42ad0e4`. The published app returned the expected results for title and location searches, category and combined filters, all four pagination links, and page sizes 10, 25, and 50.

The final `dotnet build` completed with 0 warnings and 0 errors. `dotnet test` reported **68 passed, 0 failed, and 0 skipped** on isolated SQL Server, with 37 tests inherited from Lesson 03 and 31 cases added in Lesson 04. The final SQL Server catalog query found zero remaining suite databases.

The verified migration path is `dotnet ef database update`. The unmodified non-idempotent SQL script can fail with SQL Server error 207 in `sqlcmd` because it adds `NormalizedUserName` and creates its filtered index in the same batch. A separate batch before `UserNameIndex`, with the required filtered-index session options, succeeded in the isolated verification. [SQL batch investigation](docs/lesson-04/identity-migration.md#generated-sql-batch-and-session-settings)

The full Lesson 04 v4.1.17 handout and original SRS wording were unavailable. The FR, BR, and NFR references in the exercise reports are provisional links to observed evidence. The handout is needed to confirm those mappings, any additional exercises, and any named application actions restricted by role.

## Lesson 05 — Organizer event forms, validation, and ownership

- **Manage** lists the signed-in Organizer's events in every status, ordered by start time and ID. Each item shows the title, status, category, location, start time, and capacity. Only drafts offer **Edit**.
- **Create** validates the submitted fields and category, then assigns the current Organizer, Draft status, and the local creation time on the server. **Edit** uses the route ID and checks ownership and Draft status again when saving. It updates only the seven editable fields.
- Both forms share labeled native controls, field errors, and a validation summary. Invalid submissions retain entered values and reload the category options. Both POST actions require an Organizer session and antiforgery validation. Successful saves redirect to **Manage**. **Cancel** returns to **Manage**.
- The public catalog and published event details remain available anonymously. Participant and Administrator accounts without the Organizer role are denied access to organizer management.

### Lesson 05 evidence

On December 8, 2026, the corrective audit from `76a0d7f` built with **0 warnings and 0 errors** and ran **97 passed, 0 failed, and 0 skipped** on isolated SQL Server. It retains all 96 baseline tests and adds one independent test for an end time exactly equal to the start. The Organizer HTTP cases are in `OrganizerEventHttpTests.cs`. The two-Organizer case also verifies that tampered Create ownership and status are replaced with the signed-in Organizer and Draft. The post-run catalog check found zero remaining suite databases.

The corrective Edge run exercised Manage, Create, and Edit at 1366 px and 320 px. It checked Tab and Shift+Tab, visible labels and validation, retained values, rebuilt category options, and stylesheet HTTP 200. Refreshing Manage after Create left the SQL row count unchanged. The full Lesson 05 v3.2.0 handout and complete SRS were unavailable. The matrix distinguishes verified task evidence from provisional SRS references. [Lesson 05 traceability](RTM.MD#lesson-05-evidence)

1. [Automated verification](docs/lesson-05/automated-verification.md)
2. [Manual verification and SQL persistence](docs/lesson-05/manual-verification.md)
3. [Catalog and authentication regression](docs/lesson-05/catalog-authentication-regression.md)
4. [Management list location](docs/lesson-05/management-location.md)
5. [Independent invalid-input regression](docs/lesson-05/independent-invalid-input.md)
6. [Ownership and protected-field tampering](docs/lesson-05/ownership-field-tampering.md)
7. [Form validation design](docs/lesson-05/form-validation-design.md)

## Lesson 06 — Organizer event lifecycle

| State | Organizer actions and public visibility |
| --- | --- |
| Draft | Edit and confirmed permanent deletion. Publish is available only before the event starts. Drafts are excluded from public Events and Details. |
| Published | Edit and View Details. Cancel is available only before the event starts. The public catalog lists upcoming Published events. |
| Cancelled | View Details with a cancellation notice. Cancelled events are excluded from the catalog and closed to Organizer mutations. |

Lifecycle writes require the Organizer role, the authenticated user's ownership, and an antiforgery-protected POST. The server uses the route ID and checks the current stored state. Publish and Cancel require a start strictly later than the server-local clock. Edit preserves ID, owner, status, and creation time. The Delete confirmation is read-only. Valid writes redirect to Manage, and success or business-rule rejection messages display once.

The December 8, 2026 audit against the original Lesson 06 v2.4.0 handout, revision 2026.11.09.1, compiled with **0 errors and 0 warnings** and ran **133 tests with 133 passed, 0 failed, and 0 skipped** on isolated SQL Server. The 131 prior cases were preserved. The audit added an Edit authorization/antiforgery case and a Details method case. The Edge checklist includes the newly published event in a 26-result size-25 Next/Previous round trip.

The registration-count conditions for Draft deletion and Published capacity changes remain pending. Their conceptual design introduces no Registration feature or migration. Sequential transitions are verified. The guide reserves serialized competing lifecycle writes for a later lesson. Accessibility evidence covers Edge viewports, keyboard interactions, and sampled contrasts. Screen-reader announcements and broader conformance remain unverified. The matrix uses the official handout's requirement groups and records the boundaries of the lesson slice. [Lesson 06 traceability](RTM.MD#lesson-06-evidence)

### Lesson 06 reports

1. [Manual verification and closing regression](docs/lesson-06/manual-verification.md)
2. [Transition matrix](docs/lesson-06/transition-matrix.md)
3. [Boundary-time rule](docs/lesson-06/boundary-time-rule.md)
4. [Forged ownership](docs/lesson-06/forged-ownership.md)
5. [Feedback and accessibility](docs/lesson-06/feedback-accessibility.md)
6. [Registration invariants](docs/lesson-06/registration-invariants.md)

## Lesson 07 — Participant Registration, Capacity, and Reliability

Authenticated users can register for a future Published Event, see their current Registrations, and cancel their own Registration before start. Event Details derives current and remaining places from SQL data, keeps direct access to Cancelled Events, and provides Login to Register to eligible visitors. Register and Cancel use antiforgery-protected POST with server-derived identity.

The registration schema enforces restricted foreign keys and one current row per User/Event pair. Register, Published Edit and Draft deletion use transactions and compatible Event-row locks. A full Event refuses more registrations. Published Edit refuses capacity below the current count, and Draft deletion refuses an Event with any current Registration. The principal database migration awaits authorization. Publish/Cancel lifecycle coordination and the Registration cancellation versus start-time Edit race remain reserved for Lesson 09.

SQL Server and browser evidence includes one successful last-seat attempt, both ordered outcomes for Register versus capacity reduction, and a direct observation of a blocked SQL session resuming after COMMIT. [Manual checklist, automated evidence, and five guided exercises](docs/lesson-07/verification.md) · [Traceability](RTM.MD#lesson-07-evidence)

The December 9, 2026 build completed with zero errors and warnings. The isolated SQL Server suite passed **157 tests**, with zero failures and skips. It retains all 156 previous cases and adds an anonymous Mine request that redirects to Login with the original return URL.

The Edge audit follow-up captured the two owner-scoped My Registrations lists, checked the seven retained Edit fields and category options after a refused capacity reduction, and compared SQL before and after a valid Published edit. At 1366 and 320 px, keyboard-only navigation opened Mine and activated Cancel with visible focus and one persisted row removed per action. Spoken screen-reader feedback remains unverified. [Audit follow-up and captures](docs/lesson-07/verification.md#audit-follow-up)

## Lesson 08 — Organizer Oversight and Administrator Workflows

- **Organizer Events** links to the read-only registration list for every owned Event status. The list shows current names, contact emails, registration times, and capacity. An account with both Organizer and Administrator access may also read a foreign Event's list.
- **Administration** gives Administrators a paged all-Event list, cancellation of future Published Events, Organizer access management for existing accounts, and Category management. The Event list displays current registration totals. After an Organizer membership change, sign out and back in to verify the new permissions.
- Category names are required, trimmed on save, and limited to 100 characters. SQL Server enforces case-insensitive uniqueness and rejects deletion while an Event references the Category.

For an isolated setup, configure the existing connection and seed keys for a disposable catalog. Before applying `EnforceCategoryNameUniqueness` to a catalog with data, check for names that collide after trimming under `SQL_Latin1_General_CP1_CI_AS` and for names with `DATALENGTH(Name) / 2 > 100`. Review Category IDs and Event references before resolving conflicts. The migration aborts on either condition. It then trims historical surrounding SQL spaces while preserving IDs and references. The schema downgrade retains those canonical names. Run the existing EF database update command only after verifying the target catalog.

The cumulative isolated SQL Server suite passed **187 cases**, including all 179 cases from the first Lesson 08 implementation. To reproduce the Edge walkthrough on Windows, install Microsoft Edge, Node.js with built-in WebSocket support, the .NET SDK, the EF tool, and `sqlcmd`. Run the script from the repository root with an Integrated Security login allowed to create and drop disposable catalogs:

```powershell
& .\docs\lesson-08\edge\run.ps1 -SqlServer 'localhost\SQLEXPRESS'
```

The runner publishes into a temporary directory, starts a loopback host with disposable accounts, and drops the GUID-named catalog it created. Supply `-EdgePath` if Edge is installed elsewhere.

[Lesson 08 verification and guided exercises](docs/lesson-08/verification.md) · [Traceability](RTM.MD#lesson-08-evidence)

## Lesson 09 — Hardening and Release

Run tests from the solution root with SQL Server Express, or set `CEMS_TEST_SQLSERVER` to the authorized LocalDB or other SQL Server connection to `master`. The fixture creates, migrates, verifies and removes independent catalogs. The inherited competing last-seat test and the controlled SQL lock-gate test have different schedules. New Lesson 09 tests observe waits before releasing the first writer and verify the persisted result.

The two account-form POST endpoints share a five-per-minute default policy with independent budgets by action and remote address. `AccountRateLimit:PermitLimit` and `AccountRateLimit:WindowSeconds` override the local defaults. Identity lockout retains generic invalid-login feedback. The shared error page returns 500 with a request reference. The middleware's Information category emits method, final status, duration and an application-defined route label. Unknown paths and request-supplied route segments are excluded.

Follow the [Release procedure](docs/Operations-SOP.md) to build, test, publish and hash a candidate. The CI workflow repeats these gates using LocalDB, uploads TRX and packages the tested Release ZIP. Review the [production configuration and custody record](docs/Production-Readiness.md) and [recovery and incident procedures](docs/Recovery-and-Incident-Response.md). Production requires an approved `Scheduling:TimeZoneId`, protected SQL configuration and an approved host. The [traceability record](docs/Project1-Traceability.md) provides local observations and outstanding acceptance checks. A working deployment URL and live evidence are pending the final delivery.

[GitHub Actions run 48398039283](https://github.com/Gabriel2330/CampusEvents/actions/runs/48398039283) passed all 207 tests on isolated LocalDB. The failure-gate experiment then confirmed that a failed assertion preserves the TRX and skips Release publication in [run 48401390430](https://github.com/Gabriel2330/CampusEvents/actions/runs/48401390430); after removing the temporary test, [run 48402485430](https://github.com/Gabriel2330/CampusEvents/actions/runs/48402485430) passed the same 207 cases and published both artifacts with verified SHA-256 values. See the [remote CI record](docs/lesson-09/remote-ci.md). The draft PR was closed without merge and its temporary branch deleted.

## Lesson 10 — Azure delivery

Open the [deployed CampusEvents catalog](https://campusevents-g2330.azurewebsites.net/Events). See the [verified release and use cases](docs/lesson-10/live-release.md), [deployment SOP](docs/Operations-SOP.md), and [Capstone delivery checklist](docs/lesson-10/exercises-and-delivery.md).

Submit changes through a PR to protected `main`. After the required CI passes, merge the reviewed change. `CEMS Azure Deploy` invokes the same CI, verifies the ZIP checksum, signs in through OIDC and checks the HTTPS catalog after promotion. Operators preparing a new host or schema must complete the [SOP release gate](docs/Operations-SOP.md#azure-free-tier-release-gate) first. The [rubric closeout](docs/lesson-10/capstone-closeout.md) records delivery status and remaining approvals.
