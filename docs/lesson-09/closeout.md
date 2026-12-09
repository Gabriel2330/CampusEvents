# Lesson 09 local closeout verification

2026-12-09, branch `lesson-09`, uncommitted working tree over `a43aef2`. Windows, SDK 10.0.400, .NET 10, SQL Server Express. The SRS v1.4.0 behavior was exercised with CR-005. The document control for CR-005 still records pending approval.

## HTTP and database checks

| Requirement | Observed check |
| --- | --- |
| BR-AUT-002, FR-EVT-006/007/009/011 | A dual-role Organizer/Administrator could not GET Edit/Delete or POST Edit/Publish/Cancel/DeleteConfirmed through the Organizer routes for foreign events. Each POST returned 404. Fresh untracked SQL reads preserved both Events and all registrations after each request. |
| FR-ADM-003/004 and UC-008 | The same session cancelled the eligible foreign Published Event via the Administrator route, with a 302 preserving page 1 and size 25. SQL observed Cancelled with all other Event fields and registrations preserved. UC-006 roster reads retain the explicit dual-role allowance. |
| Register/Edit, lifecycle and capacity | Ten scheduled cross-workflow cases retain separate SQL scopes, the lock gate and lock wait observation. Each case now checks both response destinations and exact user feedback, as well as the committed Event and Registration state. See the outcome matrix below. |
| NFR-SEC-005 and OPS-HTTP-LOG | HTTP logging emits method, status, duration and an MVC action label from endpoint metadata. The unknown route was `unclassified`; the malformed Details identifier retained only `/Events/Details`. Both returned 404 and neither emitted the synthetic route marker. The tests retained the 200, 429 and 500 checks and negative disclosure assertions. |
| OPS-PRIV | One isolated SQL user without login authenticated a newly created participant, authenticated an Administrator with role claims, and performed Category create/edit/delete. SQL confirmed the writes. Registration then succeeded and CREATE TABLE returned SQL 262. The grants are scoped to the exercised objects and are a lab exercise. |
| BR-REG-004 and scheduling | Fixed instant 16:00Z, host-clock zone UTC, application zone UTC−04. For a noon application-local start, registration passed one second before. At exact equality and one second after it was refused. SQL observed counts 1, 0 and 0 in independent catalogs. The institution still owns the campus zone and DST decision. |
| AC-008 and NFR-REL-001 | The published binary accepted participant signup, login and an antiforgery-protected registration. A process restart and fresh authentication exposed the registration in Mine. The participant cancelled it via POST. After another process restart SQL observed one unrelated seeded row and zero rows for the cancelled ID, with matching Details count. Mutation stage used Testing over loopback; Production stage exercised restart, static assets and SQL outage handling. |

| Pair | First operation wins | Reversed order |
| --- | --- | --- |
| Edit / Publish | Edit updated; Publish refused because the new start was past | Publish succeeded; Edit updated the now-Published Event |
| Edit / Organizer Cancel | Edit updated; Cancel refused because the new start was past | Cancel succeeded; Edit refused the Cancelled Event |
| Edit / Administrator Cancel | Edit updated; Cancel refused and preserved page state | Administrator Cancel succeeded and preserved page state; Edit refused |
| Edit / participant cancellation | Edit updated; cancellation refused and SQL kept the row | Cancellation succeeded before the Edit and SQL removed the row |
| Organizer Cancel / Register | Cancel succeeded; Register redirected to catalog with unavailable feedback | Register confirmed in Details; subsequent cancellation retained the registration |

## Browser accessibility

Both Edge 158.0.4370.61 and Chrome 158.0.8127.108 completed each row at **320×780 and 1366×820**, for 16 combinations. Tab focused an action, Shift+Tab moved away, Tab returned with a visible outline, and Enter navigated to the role destination. Space opened the mobile menu and applied the catalog filters at desktop width. Each listed page was checked for a meaningful main heading and no horizontal document overflow. Earlier workflow checks in the same run covered labels, validation, pagination and confirmation keyboard behavior.

| Actor | Pages checked at both widths in both browsers | Representative capture |
| --- | --- | --- |
| Visitor | Login, Register, catalog | [Edge, mobile](evidence/Edg-visitor-320.png) |
| Participant | Mine, Participant Area, Details | [Chrome, desktop](evidence/Chrome-participant-1366.png) |
| Organizer | Manage, Create Event, owned roster | [Edge, desktop](evidence/Edg-organizer-1366.png) |
| Administrator | Dashboard, Event Oversight, Category Create, user administration | [Chrome, mobile](evidence/Chrome-administrator-320.png) |

The captures show synthetic fixture pages. The full 16-image set is under ignored `artifacts/lesson09-accessibility`, and both browser runs removed their own catalog. Reproduce with `CEMS_A11Y_EVIDENCE` set to that directory, `AccountRateLimit__PermitLimit=500` for the browser walkthrough, and the [isolated browser runner](../lesson-08/edge/run.ps1) for each installed browser. The dedicated HTTP tests exercised the rate-limiting policy with smaller test budgets.

## Assets and package

The [version probe](verify-asset-version.ps1) published a disposable source copy twice. A harmless CSS change moved the `site.css` version from `1Lj1XpUyUGjXgHMy4zLQgIGPxyNVmCMLqdQcdgnQt2M` to `ikC5m3XidVyeRSkiXHH56vj1Nj8onikMGjD_59XYoXA`. The `site.js` version remained `XIL_1pgAGAuld3z7CGi7sHiA5CBZ3a2rt4jemci-V0g`. The [Release probe](verify-release.ps1) additionally observed 200 with Brotli and 304 on conditional requests for both unmodified published assets.

Local Release ZIP `artifacts/cems-release.zip`. SHA-256 `14fac06ed22412919dd06daba8b1a21953ff955187b0479cc9d0fd36739cfd7e`. The package startup, writes, restart, isolated outage and recovery were observed. The later [remote CI verification](remote-ci.md) records the separate GitHub-built candidate and its digest.

The final Release build had zero warnings and errors. The cumulative TRX `artifacts/test-results/lesson09-closeout-verified.trx` records **207 passed, 0 failed, 0 skipped**. Comparing complete test case names against the previous 203-case TRX found **203 retained, 4 added, 0 missing**. The additions are the CR-005 HTTP matrix and three time-boundary cases. Recomputed SHA-256 matched the archive sidecar and the DLL inside the ZIP matched the tested Release DLL. A final read from SQL Server `master` found zero remaining browser, Release or xUnit catalogs from the audit naming families.

The same run recorded the classroom-scale HTTP check with 500 Events and 2,000 current Registrations. Browse elapsed 123, 288, 363, 98, 396 and 65 ms. Details elapsed 416, 26, 33, 22, 373 and 24 ms. The first request per series was warm-up; each request was sequential. This is local evidence against the approximately two-second criterion. Actual course environment approval remains separate.

## Open decisions

- **Institutional.** CR-005 approval, campus time zone and DST policy, account/session governance, logging sink and retention, key custody, backup/restore authority and RPO/RTO. The tabletop plan is ready, and institutional participants and approvals have not been recorded.
- **Lesson 09 CI.** Positive hosted CI, TRX-on-failure and Release publication gate, followed by a successful recovery run, are verified in [remote CI evidence](remote-ci.md). Branch protection remains to be configured or confirmed.
- **Final deployment and delivery.** Approved hosting, deployment principal and CD, URL, migration and smoke evidence, host TLS/proxy/cookie/key checks, live UC-001–008 and the two Capstone videos.
