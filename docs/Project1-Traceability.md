# CEMS Project 1 traceability and acceptance evidence

Lesson 09 v4.0.0, revision 2026.11.29.4. Baseline `a43aef21d063e198d5b4a5fdfd031e1af631ac41`. The handout treats SRS v1.4.0 as the course reference. The SRS document control identifies v1.3.3 as approved and CR-005 as pending approval. Technical checks include CR-005. Prior dated evidence remains in [RTM.MD](../RTM.MD).

## Acceptance criteria

| Requirement | Implementation and evidence | Status |
| --- | --- | --- |
| AC-001, UC-001, FR-SRH-001–009, BR-EVT-005, NFR-PER-002 | `EventsController.Index/Details` and Razor. Inherited catalog test cases and browser walkthrough cover 10/25/50, filtering, stable order, empty and invalid boundaries, and direct Cancelled Details. SQL scale procedure records count and bounded page commands. | Local slice |
| AC-002, UC-002, FR-ACC-001–007, BR-AUT-001 | Identity and `AccountController`. Inherited HTTP covers validation, duplicate account, generic login failure, local return, protected challenge and logout. Lesson 09 adds endpoint throttling and lockout evidence. | Local slice |
| AC-003, UC-005, FR-EVT-001–011, BR-EVT-001–010 | Organizer route role, post-lock owner predicate, actual state transitions and controlled feedback. Inherited HTTP and browser walkthrough. CR-005 owner scope applies even to dual role. | Local slice |
| AC-004, UC-003–004, FR-REG-001–008, BR-REG-001–006 | RegistrationService and RegistrationsController. SQL/HTTP and browser cover create, duplicate, absent/ineligible Event, full Event, own list and eligible cancellation. | Local slice |
| AC-005, NFR-REL-002–003, BR-CAT-001–002 | SQL check constraints, Registration and Category uniqueness, restrictive FK and common Event lock. See [Lesson 07 SQL and lock-gate evidence](lesson-07/verification.md) and [Lesson 08 migration and SQL evidence](lesson-08/verification.md). | Local slice |
| AC-006, UC-006, FR-REG-009–010 | Organizer-owned projection and dual-role read exception retain missing/foreign equivalence. Organizer-only, Administrator-only and dual-role tested under HTTP and browser. | Local slice |
| AC-007, UC-007–008, FR-ADM-001–007 | Identity role membership, Category boundaries, all-owner/all-status SQL query, bounded 10/25/50 list, stable order, refusal and retained page after cancellation. Historical and current browser evidence. | Local slice |
| AC-008, NFR-REL-001 | SQL persistence and fresh context reads, browser refresh and fresh sign-in. Local Release restart preserved the seeded Event. Hosted restart, redeployment and session continuity await the approved host. | Local slice |
| AC-009, SRS §11, NFR-SEC-005 | Inherited validation and business/authorization refusal coverage. `Home/Error` returns 500 directly or on exception re-execution. Test-only POST fault exercises the actual handler. | Local slice |
| AC-010 | xUnit SQL Server and authenticated HTTP suites exercise capacity, authorization and Lesson 09 additions. Runs 48398039283 and 48402485430 passed all 207 original cases; failure run 48401390430 recorded the single intentional failure in TRX. | Verified locally and in CI |
| AC-011, NFR-SEC-001–004, NFR-USA-001–004, NFR-ACC-001–003, NFR-COM-001–002 | Identity, protected forms, direct route tests, labels, headings, native keyboard controls and narrow layout. Deployment configuration and full acceptance remain open. | Partial |
| NFR-PER-001 | Local SQL Server HTTP measurements at 500 Events and 2,000 current registrations. Course-approved environment confirmation remains pending. | Partial |
| AC-012 | Remote CI verified the failed-test publication gate and the successful recovery Release package and SHA-256. Approved host, database migration, URL and live smoke evidence remain outstanding. | Partial |
| AC-013 | [README](../README.MD), [Release SOP](Operations-SOP.md), [production readiness](Production-Readiness.md), [recovery procedure](Recovery-and-Incident-Response.md). | Documented |

## Verification and exercises

- Authorization regression exercise. In a disposable source copy, changing the roster query from Event ID plus its owner/dual-role predicate to Event ID alone caused the focused test to fail (expected HTTP 404, actual HTTP 200). Restoring the predicate made the same test pass (1/1). The project test also checks successful and repeated role grants, trusted actor identifiers and unchanged registration state.
- Account budget. A per-IP action budget applies before expensive Identity work and separates Login from account creation. A shared campus NAT can exhaust a legitimate user's quota. An account key distributes users behind NAT but can target victims and needs generic responses. An authenticated principal helps after sign-in and is generally absent at these public forms. The test budgets are fixture settings. Host operator approves traffic limits and trusted-proxy assumptions.
- SQL privileges. The isolated exercise uses a database user without login, a test-only connection interceptor and object grants. The real participant POST persisted one registration under that identity and the attempted table creation returned SQL error 262. The full approved hosting permission matrix is still pending.
- Safe evidence. Record UTC, actor role or trusted actor ID, Event ID, trace, status and expected state. Reproduce 403/404/500 with synthetic identities and a test-only fault. The data/privacy owner controls original evidence access and retention.
- Administrator compromise. The [tabletop timeline](Recovery-and-Incident-Response.md) identifies detection, containment, evidence, privacy and restoration. The isolated exercise models the application decisions. Institutional attendance, access policy and escalation contacts remain open.
- Controlled concurrency. Each new pair runs in both orders with separate request scopes, SaveChanges pause after the Event lock, DMV wait observation and fresh database state. The scenario coverage is bounded to the tested schedules.

## Execution record

Windows, SDK 10.0.400, `net10.0`, SQL Server Express, GUID catalogs and fictional fixtures. 2026-12-09. Baseline Debug and Release each passed 187. An early hardening run found existing fixture hosts sharing one quota. Moving configuration through resolved options and setting a separate inherited test budget restored those paths. A subsequent Release run passed 198 of 199 and revealed that the existing seeded Organizer did not have lockout enabled. The Development seeder now enables it while preserving the account and membership, and the focused regression asserts the controlled outcome.

The advisory endpoint returned HTTP 200 outside the restricted environment. `dotnet restore CampusEvents.slnx --force-evaluate` succeeded without NU1900. `dotnet package list --project CampusEvents.slnx --no-restore --include-transitive --vulnerable --format json` listed both projects without affected packages. Audit remained enabled. The scope is the restored graphs and advisories available on the execution date.

Edge 158.0.4370.61 ran the inherited walkthrough on loopback against an isolated migrated catalog at 320 CSS pixels, including focus, labels, validation, pagination, role changes, Organizer lifecycle, Participant registration/cancellation, Category and admin oversight. The old Lesson 07 lock-gate record remains dated at its actual origin. Final Release and additional browser evidence are recorded below as observed.

Chrome 158.0.8127.108 independently completed the same walkthrough. The script exercises 320×780 and 1366×820 and checks keyboard activation, associated validation feedback, 57 admin Event links under the dual role, page state, eligible and refused mutations, and direct SQL state. Both runs removed their own catalog. Browser walkthroughs used a deliberately enlarged account budget to exercise authorized flows; the focused HTTP test exercised throttling with the real middleware and a smaller fixture budget.

Ten scheduled concurrency cases observed `LCK_M_U` from the second session. With the early start-time Edit first, Publish remained Draft, both Event cancellation commands left the Event Published, and participant cancellation retained its row. With the paired commands first, Publish became Published and accepted a subsequent permitted Edit, Event cancellations became Cancelled and rejected Edit, and participant cancellation removed the row. Cancel first blocked new registration; Register first preserved its single row when cancellation committed. The fixture used Event 7 in each distinct catalog, a 15 s timeout and fixed local clock 2026-04-15 12:00:00 UTC−04. The local TRX retains per-case session IDs, catalog and actual outcomes.

The 202-case Release run recorded 500 Events and 2,000 current Registrations with a single sequential HTTP test client. Browse at page size 25 recorded 300, 92, 88, 202, 69 and 185 ms, and Details recorded 70, 242, 23, 52, 219 and 45 ms. The first request in each series was warm-up. The SQL interceptor observed the filtered count and ordered OFFSET/FETCH. This local execution is below the approximate two-second target. Host and classroom-environment approval remain pending.

The [local Release probe](lesson-09/verify-release.ps1) migrated a disposable SQL Express catalog. CSS and JS used content-version query values, returned HTTP 200 with Brotli, ETag and `Cache-Control: no-cache`, and both returned 304 on matching conditional requests. It observed the same Event and its Registration count across process restart, a generic HTTP 500 on SQL outage and a recovered catalog after SQL returned online. Both the initial setup attempt, which required QUOTED_IDENTIFIER, and the corrected runs cleaned their own catalogs. Hosted cache behavior and the separate cache-busting experiment remain pending.

Local Release candidate `artifacts/cems-release.zip`, SHA-256 `1fa27bc11036c985c824f43f71b88403137efed916625a40dfed4c2ea393103a`. This is the uncommitted Lesson 09 working-tree application on base `a43aef2`. SDK 10.0.400, migration head `20261209162659_EnforceCategoryNameUniqueness`. GitHub run URL and CI-produced package remain pending. Dependency inventory and advisory reports are in the ignored `artifacts` directory.

Final Release discovery found 203 cases. The cumulative suite passed **203/203**, with 0 failures and 0 skips, including all 187 inherited cases. Local evidence is in `artifacts/test-results/lesson09-verified.trx`. The additional self-grant exercise initially exposed a test assumption about the relative form of the Access Denied redirect. The assertion now checks the resolved path for the expected redirect. The verified run observed the self-grant, cross-owner roster read after fresh sign-in, removal, and denial on a fresh session, with bounded structured events. A final read in SQL Server 17.0.1000.7 Express found zero remaining audit catalogs after the suite and browser/release probes had finished. The published application assembly matched the tested Release assembly by SHA-256.

## Lesson 09 closeout audit

The [final local closeout record](lesson-09/closeout.md) updates the earlier statuses for explicit CR-005 mutation tests, concurrency feedback, browser accessibility, Release write/restart persistence, route-label redaction, SQL privileges and schedule boundaries. The [guided exercise record](lesson-09/exercises.md) contains the minimal authorization diff, redacted ticket and tabletop preparation.

| Handout checkpoint | Decision |
| --- | --- |
| Inherited architecture, regression, SRS mapping and query contracts | Local coverage retained. Public and Administrator paging remain separate. The provider and role scope have direct HTTP and SQL evidence. |
| Fault boundary, endpoint quotas and safe diagnostics | Local HTTP tests cover direct and re-executed error action, request metadata for 200/429/500, redaction, quota isolation/replenishment and Identity lockout. The real loopback SQL outage independently exercised the error path. |
| Coordinated Event mutations | Both orders of all five pairs observed in disposable SQL Server. Registration and Category constraints retain cumulative regression coverage. |
| Schedule time | Explicit Production zone required. Isolated handlers use fixed UTC−04; published loopback rehearsal used UTC. Formal campus zone, DST treatment and host confirmation are pending. |
| Browser, accessibility and performance | Two browsers and laptop/mobile widths exercised. Local classroom-scale measurement recorded. Course environment approval and host-dependent behavior remain pending. |
| Configuration, privilege, data and recovery | Procedures, five authorities and data inventory documented. Runtime permission and outage exercises executed locally. Production configuration, custody, retention, backups and RPO/RTO require institutional decisions. |
| README, RTM, operational handoff and Release | Local package, smoke and restart evidence recorded. Remote runs 48398039283 and 48402485430 passed and published checked artifacts; run 48401390430 verified TRX retention and skipped Release publication on failure. Branch protection remains unconfirmed. |
| Capstone delivery | Approved host, CD workflow with protected deployment identity, live URL and UC-001–008, deployment evidence and video deliverables are reserved for final delivery. |

## Remote CI evidence

[Run 48398039283, attempt 1](https://github.com/Gabriel2330/CampusEvents/actions/runs/48398039283) succeeded. Its downloaded TRX contained 207 passed, zero failed, zero omitted, and its Release SHA-256 matched CI. Failure run [48401390430](https://github.com/Gabriel2330/CampusEvents/actions/runs/48401390430) retained the TRX after the intentional assertion failed and skipped all Release steps. Recovery run [48402485430](https://github.com/Gabriel2330/CampusEvents/actions/runs/48402485430) passed the same 207 named cases and published a Release ZIP whose internal SHA-256 matched the workflow checksum. The draft PR closed without merge. See [granular artifact and step evidence](lesson-09/remote-ci.md).
## Lesson 10 hosted acceptance

The [Azure release and acceptance record](lesson-10/live-release.md) contains the deployed commit, ZIP digest, TRX and HTTPS observations for UC-001–UC-008, including persistence across an App Service restart and the live UC-006 dual-role exception. Use the dated Lesson 09 records for isolated concurrency and SQL outage recovery. The [closeout checklist](lesson-10/capstone-closeout.md) records hosted quality checks and outstanding institutional items.
