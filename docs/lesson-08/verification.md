# Lesson 08 v2.4.0 verification

Source baseline `7e79d9d` on `lesson-08`. The original handout identifies revision `2026.11.09.1`. The prior run passed 157 cases before implementation. The first Lesson 08 implementation passed 179 cases. The audit follow-up passed **187/187**, with zero failures or skips, retaining all 179 cases and adding eight. The fixture created GUID-named catalogs on SQL Server Express and used a fixed UTC−04 clock for authenticated HTTP checks.

## Automated contracts

| Request or invariant | Observed result |
| --- | --- |
| `GET /Events/Registrations/{id}` | Owner requests across Draft, Published and Cancelled rendered successfully. Missing and foreign Events returned equivalent 404 responses, with no foreign participant data. Anonymous requests challenged to Login. Participant and Administrator-only accounts reached Access Denied. Dual-role requests showed the foreign Event, three participants ordered by timestamp and insertion ID, capacity 4, count 3, and remainder 1. The read preserved all three rows. |
| `GET /Admin`, `/Admin/Events`, `/AdminUsers`, `/AdminCategories` | Anonymous requests redirected to Login. Organizer and Participant requests redirected to Access Denied, which returned 403. |
| Administrative writes | Organizer-only POSTs reached Access Denied for all six write actions. GET requests to the four POST-only command URLs were rejected with 404 or 405. Each GET was followed by fresh SQL/Identity reads of the eligible Event, unused Category, account eligible for grant and account eligible for removal. All remained unchanged. The handout prescribes POST and read-only GET, and leaves the wrong-method response code unspecified. |
| `GET /Admin/Events` | Dataset sizes 0, 1, 10, 11 and 57 verified list boundaries. The 57-row dataset covered all states, multiple owners, tied start times, sizes 10/25/50, malformed page normalization, last-page clamping and bounded rendered rows. Invalid, empty, malformed and repeated sizes returned 400. |
| `POST /Admin/CancelEvent/{id}` | Missing token returned 400 and a missing Event returned 404. Future Published cancellation from page 2 at size 25 retained the owner, registration and page state. Draft, Cancelled, exact-start Published and past Published produced controlled refusals with unchanged Event rows. |
| Organizer access POSTs | Grant and remove took effect in fresh sessions, preserving identity, owner and Administrator membership. Each command returned 404 for a missing user and 400 for a missing token. Repeated commands showed controlled feedback. A controlled Identity validator returned a failed `IdentityResult` for each command. MVC showed the matching grant/remove error without exposing the internal validator message, and fresh SQL reads showed the original roles. |
| Category Create and Edit | Whitespace-only and 101-character inputs rendered field errors and preserved the row count. Both POSTs returned 400 without a token. Edit GET and POST returned 404 for an unknown ID. Trimmed values were stored. Case collisions showed feedback, unchanged-name Edit succeeded, and a rename preserved the Category ID and Event references. |
| Category Delete GET and POST | GET preserved Category and Event, a direct POST with a valid token refused an in-use Category, and an unused one was removed after confirmation. Missing token returned 400 and an unknown Category ID returned 404 on both confirmation GET and DeleteConfirmed POST. |
| Late SQL conflicts through MVC | An EF test interceptor committed a competing write from another context immediately before the request saved, after the controller's pre-check. Both Create and Edit captured a real SQL uniqueness error for `IX_Categories_Name`, returned 200 with the attempted name and associated field error, and preserved the original and winning rows. Delete captured real SQL 547 for `FK_Events_Categories_CategoryId`, redirected with in-use feedback and preserved both rows. |
| Migration and SQL constraints | The migration rejects trimmed, case-insensitive duplicates with SQL 51000 and overlong data with 51001. After corrections, Up/Down/Up preserved the Category row and ID. An older Category with surrounding spaces now migrates to the trimmed name with the original ID and Event reference, and SQL rejects a canonical case-variant insert. Direct SQL also verified error 547 and unchanged rows for a referenced Category. |

[HTTP tests](../../tests/CampusEvents.Tests/Lesson08HttpTests.cs) · [Category and migration tests](../../tests/CampusEvents.Tests/Lesson08CategoryTests.cs)

## Guided exercises

1. **Administrative counts.** The paged row model includes the count from a SQL query projection over `Registrations.Count`. A count belongs in the read model because current Registration rows remain authoritative. A fixture with three rows rendered three on the Event card, and a fresh database query counted the same three. Organizer and Participant requests to the administrative list were denied.
2. **Dual role and ordinary ownership.** `RegistrationScopesAndLinksReflectOwnershipAndIndependentRoles` passed. Matching foreign and missing 404s and absence of private content establish denial and disclosure boundaries. The dual-role response displayed all three names and emails, count 3, and one remaining place from capacity 4. The test verifies both the role link and direct destination.
3. **Category input boundaries.**

   | Input | Expected | Observed |
   | --- | --- | --- |
   | Spaces only | Required field error, no new row | HTTP 200 form with required field feedback, row count unchanged |
   | 101 characters | Length error, no new row | HTTP 200 form with maximum length feedback, row count unchanged |
   | Valid name padded with spaces | Redirect and canonical stored text | Redirect to Categories, fresh context read the trimmed name |

4. **Protect referenced Events.** The test captured the Event before the requests and compared it from a fresh context after each request, including each confirmation GET, the direct refused POST, the tokenless POST and the valid unused-category POST. The referenced Category and Event stayed intact. The unused Category was removed by its authorized confirmation POST. Direct SQL and a competing-write HTTP test separately demonstrated the FK backstop and its controlled response.
5. **Evidence boundaries.** The diagram uses administrative cancellation. Direct controller invocation can exercise the action's rules with a configured principal and clock. The relational test boundary shows what was read and committed. Authenticated HTTP covers the configured pipeline and rendered response. Edge covers visible controls, navigation and keyboard behavior.

   ```mermaid
   flowchart LR
       Browser["Edge: button, focus, feedback"] --> Auth["HTTP: authenticate and require Administrator"]
       Auth --> Token["HTTP: validate request token"]
       Token --> Action["Action: reload Event and compare status/start with clock"]
       Action --> SQL["SQL: update status and retain owner and registrations"]
       SQL --> View["HTTP: redirect to prior page and render feedback"]
       View --> Browser
   ```

## Edge walkthrough and SQL observations

The audit follow-up ran on December 9, 2026 using Microsoft Edge 158.0.4370.61 through DevTools against a published app served by Kestrel on `http://127.0.0.1:55598`. Separate sign-ins, real Razor forms, keyboard events and browser HTTP requests exercised the handout. Independent SQL queries used `CemsL08Edge_90476b19a700487e92e9a72fc29376a3`. The test clock was `2026-12-09T12:57:01-04:00`. SQL confirmed the creation timestamp of Event 58 against that clock. The runner dropped its catalog and found zero matching catalogs afterward.

[PowerShell runner](edge/run.ps1) · [Edge walkthrough](edge/verify.mjs) · [Isolated fixed clock](edge/StartupHook.cs)

| Manual scenario | Observed outcome |
| --- | --- |
| Owned and foreign Registration reads | Organizer A followed Manage to `/Events/Registrations/7`. Names and contacts for two participants appeared, capacity was 4, and remaining capacity was 2. SQL count stayed at 2. Draft 9 and Cancelled 10 also offered the link. Foreign Event 8 and unknown ID returned equal 404 bodies, without the title, participant names or email addresses. Administrator-only received 403 without those details and saw no Registration links in Event Oversight. Independent SQL hashes of Event 8 and its Registration rows matched before and after both denials. |
| Dual-role links | The dual-role session opened Event 8 and saw two participants and remaining capacity 2. Both administrative pages at size 50 contained exactly one distinct Registration destination per Event. Edge requested all **57** destinations and checked HTTP 200 and the corresponding Event heading. The Event 8 card count matched SQL. Tab and Enter opened the foreign Event and the return link at 320 px. |
| Protected routes | Anonymous requests to `/Admin`, `/Admin/Events`, `/AdminUsers` and `/AdminCategories` resolved to Login. Participant and Organizer sessions reached Access Denied with HTTP 403. The Administrator dashboard rendered links to all three workflows. |
| Page size and cancellation | The 57-Event dataset rendered bounded sizes 10/25/50 and the correct last-page ranges. An explicit size of 3 returned 400. A valid POST cancelled Event 33 and retained `?page=2&pageSize=25`. SQL showed the status change with owner and category intact. Submitting without a token returned 400 with unchanged SQL data. Valid-token requests for Draft 9, Cancelled 10, past-start 11, and exact-start 12 showed controlled refusal with unchanged status and owner. |
| Grant and removal | A fresh browser sign-in after grant opened Manage for the promoted account. After removal and another sign-in, Manage was denied. SQL retained the ownership of Event 9 assigned to that account during scenario setup. |
| Category input, uniqueness and deletion | Whitespace and 101-character submissions returned forms and preserved the SQL count. Padded Technology was stored trimmed as ID 4. Lowercase duplicate Create and Edit to `ARTS` were refused. Edit retaining Technology redirected successfully. Confirmation for referenced Academic (ID 1) exposed no destructive control. A direct POST showed refusal, and confirmation for unused Technology enabled the authorized delete. SQL hashes of Event 7 and its registrations matched after each GET and POST; only the unused Technology row was removed. |
| Regression | Edge exercised search and Category filters at sizes 10/25/50, public Cancelled Details, Participant Register/Mine/Cancel, and Organizer Create/Edit/Publish/Cancel/Delete. SQL observed Event 58 become Published and then Cancelled. The confirmation GET preserved Draft 59, and the subsequent POST removed it. |
| Accessibility and Privacy | At 320 CSS pixels, Event Oversight, Event Registrations, Create, Edit and confirmation fit the viewport. Tab reached list links, the page-size selector, the Name inputs and form buttons with visible focus. Enter submitted duplicate `Academic` in Create and Edit, and both rendered the attempted value and visible error. Edge resolved each input's `aria-describedby` to the displayed error, and SQL confirmed no change. Enter on Keep Category preserved the row. Privacy described the Administrator-only denial. |

SQL metadata reported `max_length=200` bytes for the Unicode Category name, `SQL_Latin1_General_CP1_CI_AS`, a unique `IX_Categories_Name`, and `NO_ACTION` for the Event-to-Category foreign key. Migration tests also covered an upgrade with an existing Event reference.

## Failed attempts and scope limits

- Before the migration correction, the focused suite passed 29 of 30. SQL Server accepted `legacy music` beside a historical `  Legacy Music  `, so the expected uniqueness exception was absent. The handout checks duplicates on trimmed historical names and saves canonical form values. The migration now applies its own SQL-space normalization rule after preflight and before index creation. It does not merge Categories or change their IDs. Downgrading restores the previous schema while retaining trimmed values.
- During the first Lesson 08 implementation, the GET assertion expecting only 405 failed because the conventional route returned 404. The corrected test checks rejection, preservation of the targeted SQL and Identity state, and independent POST routing. The handout does not give a specific wrong-method status.
- Initial Edge development runs stopped on a SQL metadata collation mismatch, seed email configuration, the startup probe, a duplicate JavaScript declaration, an unawaited DevTools promise, Chromium's document handling of HTTP 404, and a fixture variable used for an owner ID. The final version uses a consistent collation in the metadata query, expected seed emails, a loopback readiness probe, awaited browser requests and a corrected fixture ID. The first version of the repository runner also failed because Windows PowerShell interpreted the connection builder's property names as connection keywords. Using the canonical keyword indexer fixed that run. The failed runner cleaned up its catalog. The final repository-script run passed and cleaned up its catalog.
- Spoken screen-reader output was **Not executed**. The accessibility evidence covers native keyboard interaction, visible feedback and the DOM association to the field error. The migration and data checks against `CampusEventsDb` were **Not executed**. Staging, commit and push were outside the requested closeout. Historical Lesson 01–07 exercises were not repeated individually; the 157 inherited cases and the walkthrough's cumulative regression were rerun.

## Checkpoint

- Organizer Registration model, read-only view, owned links in all statuses, and the dual-role exception verified by rendered HTTP and Edge.
- Dashboard, paged Event Oversight, continued owner identity, and guarded cancellation verified by authenticated HTTP, Edge and fresh SQL reads.
- Existing-user Organizer management verified with independent authentication sessions and persisted owner checks.
- Category forms, migration, uniqueness and restricted deletion verified by Edge and isolated SQL.
- Role-specific navigation, Privacy copy, keyboard focus and narrow layout checked in Edge. The established catalog, Identity, Event lifecycle and Registration suite remains green.
- `dotnet build` completed with zero warnings and errors. `dotnet test` passed 187 cases. `git diff --check` passed. The published application started and completed the Edge walkthrough. The [RTM](../../RTM.MD#lesson-08-evidence) links requirement groups to evidence.
