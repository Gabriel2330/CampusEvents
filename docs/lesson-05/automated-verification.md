# Lesson 05 — Cumulative automated verification

`dotnet build` completed with **0 warnings and 0 errors**. `dotnet test` reported **94 passed, 0 failed, and 0 skipped** against isolated SQL Server Express. The suite retains 68 cases from Lesson 04 and adds 5 Manage, 10 Create, and 11 Edit cases. No additional tests were needed for the requested coverage. The fixture applied migrations to disposable catalogs and a read-only catalog check afterward returned zero remaining suite databases.

| Required scenario | Assertions in the existing suite |
| --- | --- |
| Manage shows only the organizer's events | The test inserts a different owner's draft and checks that it is absent. The organizer sees all three states and only owned Draft rows have Edit links. |
| Valid Create assigns owner and Draft | A form POST supplies fabricated protected fields. The database row uses the authenticated organizer, Draft, the test clock's local time, and a database-generated ID. The edited fields are trimmed as applicable. The public catalog and Details do not expose the draft. |
| Invalid Create does not persist | Required fields, reversed or equal dates, zero or negative capacity, and invalid category IDs are rejected. Each test compares the event count before and after the POST and checks the rendered validation response. |
| Valid Edit changes only allowed fields | The GET renders the original editable fields. The POST updates the seven allowed fields while preserving ID, organizer, status, and creation time, even when the request supplies different protected values. |
| Edit rejects a foreign or unknown ID | The tests change the route ID and send a valid form token from the organizer's own edit page. GET and POST return 404, and the persisted rows remain unchanged. |
| Edit rejects Published and Cancelled | The suite checks both states on GET and POST. Additional cases move a Draft to each state after GET and confirm the stale POST returns 404 and leaves the row unchanged. |
| Invalid Edit does not partially persist | Bad chronology and a nonexistent category return the form with the attempted values and errors. A complete SQL-backed entity comparison confirms the original values are unchanged. |
| Antiforgery and role authorization | Missing form tokens return 400 for authenticated Create and Edit requests, without a write. Visitors are challenged for management and edit, and signed-in users without Organizer are denied. The tests distinguish the cookie redirect from the 403 AccessDenied response. |

These assertions use the real application endpoints through the checkout's MVC test host. The earlier Lesson 04 role probes remain test-only. The public catalog's HTTP and controller regression cases also ran in the same suite. [Organizer tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs) · [Authentication tests](../../tests/CampusEvents.Tests/AuthenticationHttpTests.cs) · [Catalog HTTP tests](../../tests/CampusEvents.Tests/EventsHttpTests.cs) · [Catalog controller tests](../../tests/CampusEvents.Tests/EventsControllerTests.cs)


## Corrective run from 76a0d7f

On December 8, 2026, `dotnet build` completed with zero warnings and errors. The full `dotnet test` run passed **97**, with **0 failed** and **0 skipped**. All 96 previous cases remain. The organizer HTTP cases and their assertions moved to `OrganizerEventHttpTests.cs`. The account and Participant HTTP cases remain in `AuthenticationHttpTests.cs`. Both classes reuse the isolated SQL Server fixture definition and each receives its own fixture instance.

The independent exact-equality case adds one discovered test. The existing two-Organizer case now includes Create with protected fields supplied in the body. xUnit discovered and passed both corrective cases in a separate filtered run. The suite catalog query found zero remaining test databases. [Organizer HTTP tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs) · [Chronology report](independent-invalid-input.md) · [Ownership report](ownership-field-tampering.md)
