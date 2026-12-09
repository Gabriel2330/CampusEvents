# Lesson 07 v2.6.0 verification

## Baseline and schema

On December 9, 2026, local and remote `lesson-06` matched `4dc51804bf23f618e892039196e2c73e09c8d382`. Before branching, `dotnet build` reported zero errors and warnings and `dotnet test` passed all 133 inherited cases. Lesson 07 was created from that commit. The source was the original handout, revision 2026.11.09.1.

`AddParticipantRegistrations` creates `Id`, `UserId`, `EventId`, and `CreatedAt`, with a primary key, an EventId count index, and unique `(UserId, EventId)`. SQL Server reported both foreign keys as `NO_ACTION`, the database representation of the configured restricted deletes, and zero initial Registrations. Its Down operation drops only the new table. The application still uses the inherited Identity, catalog query and ownership rules. The migration was applied to disposable catalogs only. [Migration](../../src/CampusEvents/Migrations/20261209041848_AddParticipantRegistrations.cs) · [Model](../../src/CampusEvents/Data/ApplicationDbContext.cs)

## Automated execution

`dotnet build` reported zero errors and warnings. The initial suite passed 156 cases, including all 133 inherited cases. The focused SQL Server run discovered and passed 18 cases for the migration upgrade, eligibility, unique and foreign-key failures, deadline equality, both Register/Edit orderings, and the two-session wait. The audit follow-up added `Mine_AnonymousGet_RedirectsToLogin`. The focused case passed and the final suite reported **157 passed, 0 failed, 0 skipped**. The new case asserts HTTP 302 to `/Account/Login` with `ReturnUrl=/Registrations/Mine`. [HTTP tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)

### Test-server configuration follow-up

On December 9, 2026, the full suite passed **157 tests, 0 failed, 0 skipped** with `CEMS_TEST_SQLSERVER` unset and again with it set to a Windows-authenticated connection string targeting `.\SQLEXPRESS` and the `master` catalog. The override used a different endpoint spelling for the same local SQL Server Express instance. A focused negative probe with a non-master catalog was deliberately rejected during fixture configuration, before the fixture opened a connection. A final read-only catalog query found zero remaining disposable databases and no probe catalog. The fixture keeps its GUID-based catalog validation and cleanup. [SQL Server fixture](../../tests/CampusEvents.Tests/IsolatedSqlServerDatabase.cs)

## Manual checklist

Headless Microsoft Edge 158.0.4370.61 drove the published app on December 9, 2026. The final browser sequence began at 00:25:02 UTC−04:00, after confirming SQL catalog `CemsL07Edge_0ba326f5c6954f008b9a054dfc9c9bda`. A separate SQL connection read committed rows. In that run IDs 7–9 and 11–13 had local start `2026-12-29 00:25:05`; event 10 started at `2026-12-08 22:25:05`. All started with zero registrations before scenario setup. Registration rows introduced directly for the anomalous or already-started cases were disposable fixtures.

| Guide scenario | Procedure and observed result |
| --- | --- |
| Enrollment and availability | Future Published event 7 started at capacity 2 with SQL count 0. From Details, a Participant clicked Register. POST 302 returned to Details 200 with confirmation, count 1 and remaining 1. |
| Duplicate | Reposted with the same account's valid token. Details rendered the duplicate alert and the original row remained the only row. SQL confirmed the unique pair index. |
| Full | A second account registered for event 7, then a third posted with a valid token. Details showed the full alert and remaining 0; count stayed 2. |
| Ineligible registration | Draft 8, Cancelled 9 and past Published 10 redirected to Events with an alert and zero new rows. A missing ID returned 404. Draft Details eligibility remains covered by the retained HTTP assertions. Exact equality used the fixed-clock host. |
| Anonymous and tokenless | Anonymous Register redirected to Login. Authenticated Register without an antiforgery token returned 400. SQL count stayed zero. |
| My Registrations ownership | The original run showed different lists. The follow-up confirmed each account's SQL ownership and captured both lists without their identity headers. [Scenario 6 follow-up](#audit-follow-up) |
| Owned cancellation | POST Cancel from My Registrations redirected to Mine with success. Event 7's count fell from 2 to 1 and its subsequent Details showed remaining 1. The same participant could enroll again. |
| Foreign cancellation | A valid-token POST with the other account's registration ID returned 404. SQL count and the foreign row were preserved. |
| Started-event cancellation | A current association for event 10 received the start-time alert and remained in SQL. The exact-equality case ran in the fixed-clock host. |
| Cancelled-event cancellation | A Registration for future Cancelled event 9 was cancelled through Mine. The row was removed. |
| Draft deletion | A Draft with a directly seeded current Registration refused the valid DeleteConfirmed POST. The Event and Registration both survived. |
| Capacity floor | With 2 current rows, a capacity of 1 redisplayed Edit with HTTP 200 and the capacity error. The follow-up confirmed that all seven submitted values and the category options were retained. SQL preserved the full row. [Scenario 12 follow-up](#audit-follow-up) |
| Valid capacity change | Capacity 3 redirected to Manage and persisted. The follow-up SQL snapshots confirmed that ownership and Published status stayed fixed. [Scenario 13 follow-up](#audit-follow-up) |
| Competing final seat | Two independently authenticated Edge contexts submitted concurrently against event 11 at capacity 1. Exactly one success and one Full message were rendered; SQL count was 1. |
| Register versus Edit | Edge released two separate authenticated contexts together on event 12 with capacity 2 and count 1. Edit to 1 won in the final browser run. Both POSTs redirected and Register displayed Full. Capacity and count both ended at 1. The earlier authenticated HTTP probe observed the alternative ordering, count and capacity 2, Register 302 and Edit 200. |
| Public and lifecycle regression | Edge verified anonymous search with Academic, retained sizes 10/25/50, and Cancelled Details. An Organizer created a separate Draft, published it, then cancelled it. SQL observed statuses 1 and 2 after the respective POSTs. POST Logout restored anonymous navigation. The cumulative suite preserves the multi-page paging and protected lifecycle assertions. |
| Keyboard and responsive UI | The original run checked Login to Register and Register. The follow-up used only the keyboard to open Mine and activate Cancel at both 1366 and 320 px, confirming visible focus, success feedback and persistence. [Scenario 17 follow-up](#audit-follow-up) |

Browser catalogs were removed by their generated names. The cleanup queries returned zero matches.

## Audit follow-up

On December 9, 2026 at 00:51:28 UTC−04:00, Edge 158.0.4370.61 ran against the published application and a new isolated SQL Server catalog. The catalog was checked by name before startup and dropped afterward. The cleanup query returned zero matches.

| Check | Observed result |
| --- | --- |
| 6 — My Registrations scoping | The first disposable account saw **Ownership Fixture A** (Event 7) plus the shared capacity fixture. The second saw **Ownership Fixture B** (Event 8) plus the shared fixture. Each excluded the other's exclusive event. A SQL join from Registrations to Users confirmed both ownership scopes. The screenshots contain the main content and fixture data only. [First account](evidence/mine-participant-a.png) · [Second account](evidence/mine-participant-b.png) |
| 12 — Rejected capacity reduction | Event 9 had two current registrations. Posting Capacity 1 returned HTTP 200 and displayed the error beside Capacity and in the summary. The rendered Title, Description, Location, Category, StartDateTime, EndDateTime, and Capacity matched all seven submitted values. The dropdown rebuilt the prompt and Academic, Career, and Social options in their original order, with the attempted Social option still selected. The complete SQL Event row and the count of two were unchanged. |
| 13 — Valid Published Edit | Capacity 3 returned HTTP 302, then Manage GET 200. SQL showed Event ID 9, OrganizerId `seed-organizer-001`, and Status 1 (Published) both before and after. Capacity changed 2 → 3, CreatedAt stayed fixed, and the Registration count stayed two. |
| 17 — Keyboard-only Mine and Cancel | After sign-in, Tab reached My Registrations and Enter opened it with GET 200 at both widths. At 320 px, Tab and Enter first opened the collapsed menu. Tab then reached the correct Cancel button and Enter submitted POST 302 → Mine GET 200. The activated link and button had a solid 2 px visible outline at both widths. Mine exposed its success message as `role="status"`. SQL confirmed each selected Registration was removed (1 → 0), the shared fixture remained at two rows, and Details showed two remaining places for each freed Event. |

Windows Narrator was installed, but no active reader or spoken-output capture was available in the headless Edge session. The keyboard and status markup were verified. Spoken announcements remain unverified.

## SQL Server lock evidence

The focused HTTP integration method `Register_WaitsForSqlSessionHoldingEventLock` is the controlled two-session demonstration. Open session A and begin a transaction. Select the verified Event ID with `UPDLOCK, HOLDLOCK`, and keep the connection open. In session B, submit the authenticated antiforgery-protected Register POST. Poll `sys.dm_exec_requests` from an observer while A still holds the lock. Commit in A, then follow B's redirect and inspect a fresh SQL context. In an observed run, event 7 was blocked by SQL session **79**, waiter **87** reported **LCK_M_U**, and COMMIT released the request. The POST returned 302 with subsequent confirmation and SQL count 1 at capacity 1. Session IDs are specific to that execution. [HTTP tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)

Both ordered Register/Edit integration cases exercised the real routes. Register first yielded count 2, capacity 2, Register 302 with confirmation and Edit 200 with a capacity field error. Edit first yielded count 1, capacity 1, Edit 302 and Register 302 with Full. The final simultaneous-start test ended at count and capacity 2. The final focused lock demonstration used event 16, blocker 79 and waiter 89, with `LCK_M_U`, followed by HTTP 302 and one committed registration. The two-session wait evidence distinguishes an actually blocked request from merely launching two tasks together.

## Guided exercises

### 1. Independent eligibility regression

`dotnet test --filter FullyQualifiedName~RegistrationServiceTests` discovers `CancelledEvent_IsUnavailable` separately from the Draft case. The future Cancelled fixture returned `Unavailable` and a fresh context found zero Registration rows. [Relational tests](../../tests/CampusEvents.Tests/RegistrationServiceTests.cs)

### 2. Exact-start boundary

The HTTP fixture uses fixed `2026-04-15T12:00:00−04:00` (`16:00:00Z`). Predict no write for either action at exact equality. The independently discovered Register case used a Published Event starting exactly then, redirected with the unavailable alert, and persisted count 0 → 0. The Cancel case began with its own row and received the deadline alert, preserving the full snapshot and count 1 → 1. The single strict boundary keeps eligibility at `start > now`. [HTTP tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)

### 3. Shared capacity invariant

Persisted invariant for coordinated writers: current Registration count is at most Event capacity.

```text
Register first: lock Event (20 capacity, 19 rows) -> insert #20 -> commit
Edit waits    : acquire same lock -> recount 20 -> refuse proposed 19 -> final 20/20

Edit first    : lock Event (20 capacity, 19 rows) -> save capacity 19 -> commit
Register waits: acquire same lock -> recount 19 of 19 -> Full -> final 19/19

Without coordination: both read 19 of 20 -> one inserts while the other lowers
capacity -> both commit -> 20 registrations at capacity 19.
```

The observed ordered cases used the equivalent smaller fixture (2/1), with both valid outcomes recorded above. The diagram's 20/19 case is explanatory. Publish, Organizer Cancel, and the interaction between cancellation and a concurrent change to the Event start time remain outside the Lesson 07 concurrency guarantee. The guide reserves the broader protocol for Lesson 09.

### 4. Relational constraint responsibilities

| Invariant | Enforcing layer | Deliberate probe and observed evidence |
| --- | --- | --- |
| One current User/Event pair | Unique SQL index with friendly service refusal | Insert a duplicate directly. SQL rejected it with error 2601 and one row remained. |
| Registration references an existing Event | Event foreign key | Directly insert with missing Event ID. SQL rejected it with 547 and the valid row remained. |
| Current occupancy stays within capacity | Event lock, authoritative SQL count, then insert | Compete for capacity 1. One Success and one Full with one committed row. |
| Referenced Event survives deletion | Application guard and restricted foreign key | HTTP Draft DeleteConfirmed showed a controlled refusal. Direct parent delete failed with SQL error 547 and preserved both rows. |

The independently authored direct missing-Event assertion verifies the actual foreign key, separately from the application's expected refusal paths.

### 5. Migration and repository boundary

Reviewed on `lesson-07` against `4dc51804bf23f618e892039196e2c73e09c8d382`. The staged inventory contained 26 files covering the Registration model, migration and snapshot, scoped service, protected registration routes and views, Event Details/Edit/Delete, tests, documentation and two cropped captures. The staged review verified the inherited Index query, Identity setup and Organizer ownership checks. Migration Up and Down touch only the new Registration schema. Both captures were inspected for personal or sensitive information. `git diff --cached --check` passed.

The closeout commit is **Lesson 07: Implemented and Verified**. Its exact ID is recorded in Git and can be resolved from this commit subject on `lesson-07`:

```text
git log -1 --format=%H --fixed-strings --grep="Lesson 07: Implemented and Verified" lesson-07
```

Apply the migration to the principal database only after explicit approval. [Migration](../../src/CampusEvents/Migrations/20261209041848_AddParticipantRegistrations.cs)

## Checkpoint audit

| Guide checkpoint | Audit disposition |
| --- | --- |
| Participant/Event model and migration | Implemented and exercised on clean and inherited disposable schemas. Principal database application awaits approval. |
| Details availability and direct access | Verified with direct-controller, HTTP and Edge evidence. Public catalog contracts remain covered. |
| Atomic Registration service | Verified with duplicates, final-seat competition, eligibility, foreign keys and two-session SQL wait evidence. |
| Protected Register, Mine and Cancel | Verified with real Identity sessions, ownership, antiforgery, current SQL rows and the fixed-clock deadline. |
| Published Edit and Draft Delete safeguards | Verified with owned Event requests, field errors, row snapshots, both serialized outcomes and simultaneous requests. |
| Cumulative verification and guided exercises | The 157 passing cases and 17 manual scenarios are recorded above. The fifth exercise records the staged review and the closeout commit reference. |
| Scope limits | Screen-reader announcements are unverified. Administrator expansion and coordination of the other lifecycle writers remain reserved for later lessons. |
