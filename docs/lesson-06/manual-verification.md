# Lesson 06 v2.4.0 manual verification

## Environment and procedure

On December 8, 2026 at 18:26:01 UTC−04:00, Microsoft Edge 158.0.4370.61 began the completed run against a freshly published local copy of the `lesson-06` working tree at `http://127.0.0.1:50861`. Edge ran headless. The app used the Development environment and disposable identities. Before startup, `SELECT DB_NAME()` confirmed the isolated SQL Server Express catalog `CemsL06Edge_97843dabbfa745198266169fed9711f3`. The catalog was created using existing migrations. Edge DevTools drove rendered form submissions, navigation, viewport changes, keyboard input, and browser-origin requests for negative cases. SQL snapshots came from separate `sqlcmd` queries. HTTP status and redirect observations came from browser network responses.

## Lifecycle and deletion

| Procedure | Expected | Observed in Edge and SQL Server |
| --- | --- | --- |
| Create a Draft, follow the redirect, and refresh Manage | One inserted row. A refresh only reloads the GET page. | Create POST returned 302 to Manage. SQL went from 6 to 7 rows. Event 7 had the signed-in Organizer as owner and status Draft (`0`). Refresh returned 200 and kept the same row and count. |
| Publish the Draft and search for it in the public catalog | The write changes status, and the catalog links to the event. | Publish POST returned 302. Manage displayed the success status once. SQL matched the prior snapshot except status Published (`1`). The catalog GET returned 200 and linked to Details. Refresh left the SQL snapshot unchanged. |
| Edit the Published event | The editable values change while ownership and status are preserved. | Edit POST returned 302. The title and location changed, and capacity changed from 20 to 28. The full SQL snapshot comparison preserved ID, owner, status, and creation time. Manage showed its success message once. Refresh left the row unchanged. |
| Cancel, sign out, search again, and open the original Details URL | The event disappears from the catalog. Direct Details remains public and explains the cancellation. | Cancel POST returned 302. SQL changed only status to Cancelled (`2`). Manage displayed success once. After refresh and sign-out, the catalog returned 200 with no result for the edited title. Direct Details returned 200 and showed “This Event has been cancelled.” in an element with `role="status"`. |
| Open Delete Draft and choose Keep Event | The confirmation warns about permanent deletion. Both GET requests leave the row intact. | Confirmation and Manage returned 200. The warning and “Permanently Delete Draft” button were visible. Event 8 matched its SQL snapshot after both GETs. |
| Open the confirmation again, submit Delete Draft, then refresh Manage | Only the selected draft is removed. Refresh does not replay the POST. | Delete POST returned 302. Manage showed the success status and omitted the draft. SQL went from 8 to 7 rows and returned no row for ID 8. Refresh sent a GET, consumed the message, and kept the count at 7. |

## Layout and accessibility

| Procedure | Expected | Observed in Edge |
| --- | --- | --- |
| Open Manage, Edit, Delete, and cancelled Details at 1366 px and 320 px | All four pages fit at both widths and expose clearly labeled controls. | Every page returned 200 at each width. The document width matched its client width, with no horizontal overflow. Manage displayed distinct action labels, Edit showed seven visible associated field labels, Delete showed distinct confirmation and Keep Event controls, and Details displayed the cancellation status. |
| Use Tab and Shift+Tab at each width | Focus moves in both directions and remains visibly indicated. | Both directions were observed for selected controls on every page. Manage, Edit, and Delete reported a solid 2 px outline on the forward target. The Details back link showed the same visible focus after Shift+Tab and Tab. |
| Request the versioned stylesheet from Edge | Stylesheet returns successfully. | `site.css` returned HTTP 200 with `text/css`. |

## Security and transition boundaries

| Procedure | Expected | Observed in Edge and SQL Server |
| --- | --- | --- |
| Sign in separately as two Organizers, create a Draft under each identity, and use the second session against the first owner's ID | The owner is distinct for each row. The foreign draft is absent from Manage, and direct requests cannot modify it. | SQL returned different owner IDs. Organizer Two saw its own Draft and did not see Organizer One's Draft in Manage. Foreign Edit and Delete confirmation GETs and foreign Edit, Publish, Cancel, and DeleteConfirmed POSTs returned 404. Both Draft snapshots matched afterward. |
| Submit Publish as a Participant and DeleteConfirmed as a visitor | The Participant receives AccessDenied. The visitor is challenged to log in. | Participant Publish POST returned 302 to AccessDenied, whose GET returned 403. Anonymous DeleteConfirmed POST returned 302 to Login, whose GET returned 200 and retained the requested path in `ReturnUrl`. The target row was unchanged. |
| Submit the four mutation actions as an Organizer without the form token | Antiforgery rejects the requests before a write. | Publish, Cancel, Edit and DeleteConfirmed each returned HTTP 400. The target SQL snapshot was unchanged. |
| Submit Publish for an owned past Draft and Cancel for an owned past Published event | Both fail the strict future-start requirement. | Both POSTs returned 302 to Manage, whose GET returned 200 with the future-start error in `role="alert"`. Both rows matched their pre-request SQL snapshots. |
| Try to publish, cancel again, edit, or delete the Cancelled event. Request Edit directly as well. | Each request is rejected, leaving the cancelled row unchanged. | All four POSTs and the Edit GET returned 302 to Manage, whose GET returned 200 with the relevant alert. Refresh removed the POST alerts and left the Cancelled row unchanged. |

The browser checked past timestamps using the live app clock. Exact equality with the application clock used the automated HTTP fixture with a fixed `TimeProvider`.

## Lesson 03 catalog regression

These checks used an anonymous Edge session. SQL fixtures added 59 published future events with distinct start dates, while the earlier Draft and Cancelled rows remained present in the same database.

| Procedure | Expected | Observed in Edge |
| --- | --- | --- |
| Search `Edge Catalog 04` by title, then `Unique Lakeside Wing` by location | Each term finds its intended event. | Both GETs returned 200 and one result. The location search returned “Edge Location Target.” |
| Filter to Career, then combine `Edge Catalog` with Academic | Category-only results belong to Career. Combined results meet both constraints. | Career returned 7 results, matching SQL and the rendered categories. The combined query returned 52 matches with an initial range of 1–10. |
| Follow Next, Last, Previous, then First with the combined filters | Links preserve the search, category and size, and update the ranges. | All links retained those query values. The ranges were 11–20, 51–52, 41–50, and 1–10 of 52, respectively. |
| Request page sizes 10, 25 and 50 | The first page shows the selected number of results. | The controls retained the selected sizes. The ranges were 1–10, 1–25 and 1–50 of 52, with corresponding card counts. |
| Request page values `abc`, `0`, `-3`, empty, and `999` | Invalid or nonpositive values use the first page. An oversized page clamps to the last page. | All returned 200. The first four showed 1–10 and `999` showed 51–52 of 52. |
| Request page sizes `abc`, `1`, and an explicit empty value | Each returns 400 with a size-selection message. | Each returned HTTP 400 and displayed the allowed sizes. |
| Search for a nonexistent term, the stored Draft, and the Cancelled event | The empty result has no pager, and neither lifecycle state appears publicly in the catalog. | The unmatched term produced the empty-state message and no pagination navigation. Both stored event searches returned zero cards. |

## Edge pagination round trip at page size 25

On December 8, 2026 at 21:29:57 UTC−04:00, Microsoft Edge 158.0.4370.61 ran headless against a freshly published copy of commit `43e7621`. Before application startup, `SELECT DB_NAME()` confirmed the disposable SQL Server catalog `CemsL06Paging_1731f2804eeb41169df7a2a81a2b0ea2`. The fixture inserted 29 events with titles containing `Boundary Paging Evidence`. SQL confirmed 26 upcoming Published matches in Academic. The other three rows were a future Published event in Career, a Draft in Academic, and a Cancelled event in Academic.

In an anonymous browser session, enter `Boundary Paging Evidence`, select **Academic** and **25**, and click **Apply filters**. Click the rendered **Next** link, then click **Previous** on the resulting page. Expect the result total and filter selections to remain fixed. Page 2 should contain one card and returning to page 1 should restore the original 25 cards in the same order.

| Browser action | Observed request | HTTP | Observed range | Cards |
| --- | --- | ---: | --- | ---: |
| Apply filters | `/Events?search=Boundary+Paging+Evidence&categoryId=1&pageSize=25` | 200 | 1–25 of 26 | 25 |
| Click **Next** | `/Events?search=Boundary%20Paging%20Evidence&categoryId=1&page=2&pageSize=25` | 200 | 26–26 of 26 | 1 |
| Click **Previous** | `/Events?search=Boundary%20Paging%20Evidence&categoryId=1&page=1&pageSize=25` | 200 | 1–25 of 26 | 25 |

On all three pages, the decoded query and rendered form retained the same search, Academic category ID `1`, and page size `25`. Page 2 showed only `Boundary Paging Evidence 26`. Previous restored the original 25 cards in the same order. The disposable catalog was dropped by exact name, and the follow-up query returned zero matches.

## Closing account and form regression

On December 8, 2026 at 18:35:31 UTC−04:00, a newly published copy ran in headless Edge 158.0.4370.61 with a fresh SQL Server catalog confirmed before startup. The browser submitted the actual account forms. For invalid event forms, it used the form's own antiforgery token and bypassed native constraints where needed to reach server validation. SQL compared row counts and a SHA-256 digest of the ordered full Events dataset before and after each rejection.

| Procedure | Expected | Observed |
| --- | --- | --- |
| Register through the public form | Create one account without an elevated role or automatic sign-in. Show confirmation once. | POST 302 → Events GET 200. SQL confirmed one new account and zero role memberships for it. “Account created. Sign in to continue.” appeared once, and Login remained available. |
| Submit an incorrect password, then the valid password with local ReturnUrl | The invalid login returns the generic error and keeps the browser anonymous. The valid login opens Participant. | Invalid POST returned 200 with “Invalid login attempt.” and anonymous navigation. The user count stayed fixed. Valid POST returned 302 → Participant GET 200 and displayed the signed-in identity. |
| Sign out and revisit Participant | Logout ends the session and restores the Login challenge. | Logout POST returned 302 → Events GET 200. Subsequent Participant GET returned 302 → Login GET 200, preserving `ReturnUrl=/Participant`. |
| Submit Create with a missing title, equal start and end, capacity zero, and a forged category ID | Each invalid form redisplays with a field message and summary, and no event is written. | Four POSTs returned 200 with the expected errors, retained valid values, and rebuilt category options. SQL remained at six rows with the same dataset digest after each request. |
| Create and publish an event, then submit Published Edit with equal start and end, and with a forged category ID | Both invalid edits preserve the Published event and redisplay the form with validation. | Both POSTs returned 200 with visible field and summary errors, retained entered values, and rebuilt category options. SQL remained at seven rows with the same dataset digest. The event remained Published and kept its owner. |

This complementary run closed the account and invalid-form gaps in the earlier walkthrough. Its disposable catalog was removed and the follow-up query returned zero matches.

## Official 18-scenario checklist

The audit used the original Lesson 06 v2.4.0 handout, revision 2026.11.09.1. The supplemental headless Edge 158.0.4370.61 run began on December 8, 2026 at 21:38:27 UTC−04:00. It used a published application and the confirmed disposable SQL Server catalog `CemsL06Official_c68c2bb9b0b74978aa450ff9ccce1cb3`. IDs in this checklist refer to that run unless the earlier evidence is named. Browser captures were taken during the run for the Publish and Cancel feedback and the Delete confirmation. Event comparisons used separate SQL queries. The application was stopped and the catalog cleanup query returned zero matches.

| # | Scenario | Observed evidence |
| --- | --- | --- |
| 1 | Publish a future Draft | Edge submitted Publish for event 7. HTTP 302 led to Manage GET 200 with success feedback. SQL changed Draft to Published and all other fields matched. |
| 2 | Discover the newly Published event through pagination | The anonymous search `Lifecycle Edge Hall` in Academic included event 7 plus 25 other upcoming Published events confirmed in SQL. Apply filters, Next, and Previous all returned 200 at size 25. Ranges and card counts were 1–25 of 26 (25), 26–26 of 26 (1), and 1–25 of 26 (25). The URLs and form retained search, category ID 1 and size 25. Event 7 appeared first and the original order returned with Previous. |
| 3 | Refuse nonfuture publication | Edge's past Draft POST redirected with the future-start alert and a matching SQL snapshot. The fixed-clock HTTP test separately refused exact equality. [Boundary results](boundary-time-rule.md) |
| 4 | Refuse repeated Publish | The second valid Publish POST for event 7 returned 302 to Manage GET 200 with the Draft-only alert. The complete Published row matched. |
| 5 | Cancel a future Published event | Cancel POST for event 7 returned 302 with success feedback. SQL changed only Status to Cancelled. |
| 6 | Check Cancelled direct Details | The known URL for event 7 returned 200 with the cancellation notice. The public search after sign-out returned 200 with no matching card. |
| 7 | Refuse invalid cancellation | Edge submitted Cancel on Draft 34, the Cancelled event, and an owned past Published event. The POSTs redirected to Manage 200 with the applicable alerts and SQL snapshots matched. The automated case separately checked equality. [Boundary results](boundary-time-rule.md) |
| 8 | Open confirmation and keep the Draft | Delete confirmation for event 33 returned 200 with the event metadata and permanent warning. Keep Event returned to Manage 200 and SQL snapshots matched after both GETs. |
| 9 | Confirm Draft deletion | The confirmed POST returned 302 with success feedback. SQL went from 33 rows to 32, specifically removing event 33. Refresh left the count at 32. The HTTP regression also compares every unrelated row. [Organizer HTTP tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs) |
| 10 | Refuse wrong-state deletion | Delete GET returned 404 for event 7 while Published and again while Cancelled. A token-bearing DeleteConfirmed POST in each state returned 302 with an alert and preserved the corresponding complete row. |
| 11 | Edit a Published event and forge protected inputs | Edit for event 7 updated title, location and capacity (20 to 28), then redirected with success. A second POST with forged owner, status and creation time also returned 302. SQL preserved the protected fields and matched the preceding saved snapshot. |
| 12 | Reject invalid Published Edit | The closing browser run sent an invalid Category and equal dates. Both returned 200 with field and summary errors, input and category options preserved, and identical dataset digests. [Closing form regression](#closing-account-and-form-regression) |
| 13 | Refuse Cancelled Edit and republish | Edit GET/POST and Publish POST for event 7 redirected to Manage 200 with refusal feedback. The row remained unchanged. |
| 14 | Enforce ownership against suitable foreign targets | Organizer B targeted A's Draft 34 for Publish, DeleteConfirmed and Edit, and A's future Published event 1 for Cancel. All four POSTs returned 404 with complete rows unchanged. The separate regression covers forged body fields with a genuine token. [Ownership exercise](forged-ownership.md) |
| 15 | Enforce authentication and antiforgery | Edge captured a Participant denial (302 → 403), an anonymous Login challenge (302 → 200), and 400 responses for all four tokenless Organizer writes. HTTP integration also sends all four requests from anonymous and valid-token Participant sessions. [Organizer HTTP tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs) |
| 16 | Retain accounts and Create | Edge verified Register, generic invalid Login, valid Login and POST Logout. Valid Create assigned the owner and Draft status. Four invalid Create submissions preserved the SQL dataset. [Closing account and form regression](#closing-account-and-form-regression) |
| 17 | Retain catalog and Details boundaries | Edge verified 10/25/50, ranges, ordered results, filter retention, invalid-size 400s, and empty results. Direct Draft and missing Details returned 404. Index and Details have separate eligibility rules. [Catalog regression](#lesson-03-catalog-regression) |
| 18 | Keyboard and responsive interaction | Manage and Delete were checked at 1366 px and 320 px, with labeled controls, Tab and Shift+Tab, and visible focus. The keyboard exercise checked the warning, alert and contrast. No screen reader was available for the headless run. [Keyboard exercise](feedback-accessibility.md) |

## Automated verification and cleanup

The initial lifecycle and guided exercise runs executed 127 and 131 cases, respectively. The official-guide closeout on December 8, 2026 compiled with 0 errors and 0 warnings and passed **133 cases**, with 0 failed and 0 skipped, on isolated SQL Server. The two additional cases cover the Edit mutation's authorization and antiforgery boundary and rejection of POST on Details. The separate boundary-theory filter passed all three cases in the guide's UTC−04 zone. The browser observations above came from Edge against the published application. [Organizer HTTP tests](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs) · [Catalog HTTP tests](../../tests/CampusEvents.Tests/EventsHttpTests.cs)

The application was stopped and each catalog created for the browser attempts was dropped by exact name. The completed run's follow-up query found zero matching browser catalogs. The test run also found zero remaining suite catalogs. `CampusEventsDb` was outside the verification scope. Layout and accessibility evidence covers the two tested Edge viewports and sampled keyboard transitions.
