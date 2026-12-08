# Lesson 05 — Browser and SQL Server verification

On December 8, 2026, Microsoft Edge **158.0.4370.61** ran headless against a freshly published copy of the `lesson-05` working tree at `http://127.0.0.1:50852`. The launch used disposable credentials. Before starting the application, `SELECT DB_NAME()` confirmed the exact disposable SQL Server Express catalog, `CemsL05Cumulative_8d181cb3961649ce9183bcc846aa4d01`. The Development seeders and added fixtures left 62 event rows before the form checks.

The browser interactions were driven through Edge DevTools, with the rendered pages and screenshots inspected. For deliberately invalid Create submissions, browser constraint validation was bypassed so the server could receive the request. The missing category was injected into the select before submitting. The real form supplied the antiforgery token.

| Create case | Browser result | Direct SQL Server result |
| --- | --- | --- |
| All seven required fields empty | HTTP 200 re-rendered Create with a required-field message for each of Title, Description, Category, Location, Start date and time, End date and time, and Capacity. | 62 → 62 rows |
| End time equal to start time | HTTP 200 with “End date and time must be after start date and time.” | 62 → 62 rows |
| End time before start time | HTTP 200 with the same chronology message. | 62 → 62 rows |
| Capacity zero or negative | Each POST returned HTTP 200 with the Capacity range error. | 62 → 62 rows for each request |
| Nonexistent category ID `2147483647` | HTTP 200 with “Select an existing category.” Real categories were rebuilt and the other values remained in the form. | 62 → 62 rows |
| Valid input | The POST redirected to Manage, which displayed the draft. | 62 → 63 rows. The new event ID was `63`, owner `seed-organizer-001`, and stored status `0` (Draft). |

The accepted row's `CreatedAt` was `2026-12-08T16:38:29.6936554`. Direct `SYSDATETIME()` readings immediately around the Create POST were `2026-12-08T16:38:29.4442590` and `2026-12-08T16:38:30.0861398`. The live SQL observation places the stored value inside the request window. The controller assigns it with `TimeProvider.GetLocalNow().DateTime`, and the automated test separately asserts exact equality using the fixture's clock. [EventsController.cs](../../src/CampusEvents/Controllers/EventsController.cs) · [Automated verification](automated-verification.md)

| Edit case | Browser result | Direct SQL Server result |
| --- | --- | --- |
| Invalid edit of owned draft `63` | HTTP 200 with the chronology error. The title, changed location, dates, category, description, and capacity remained visible after the POST. | The full scalar row snapshot matched before and after the rejected POST. |
| Change the form URL to foreign draft `62` while sending own ID `63` in the form body | A same-origin browser POST with a valid antiforgery token returned HTTP 404. | Snapshots for both event IDs were unchanged. |
| Valid edit of owned draft `63` | The POST redirected to Manage. The new title was displayed there. | Title changed to `Cumulative browser draft edited` and capacity to 28. ID, owner, Draft status, and creation time were preserved. |

At **1366 px**, the Create form fit the available width and its validation summary and category error were visible. At **320 px**, the Edit form fit without horizontal overflow. Tab reached all seven fields in order, and the **Save Changes** button had a visible focus outline. Enter submitted the invalid edit and returned the populated form with its error. The versioned `/css/site.css` URL returned **HTTP 200** with content type `text/css`.

The application was stopped and the exact disposable catalog was dropped. The catalog query confirmed its absence. `CampusEventsDb` was untouched. The [catalog and authentication regression](catalog-authentication-regression.md) used the same published application and fixture.


## Corrective Edge verification

On December 8, 2026, headless Microsoft Edge **158.0.4370.61** exercised the three application pages through DevTools. `SELECT DB_NAME()` confirmed the disposable SQL Server catalog before the Development app started. The session used a disposable Organizer account.

| Procedure | Observed result |
| --- | --- |
| Submit valid Create, follow the redirect, and reload Manage | Create returned 302 and Manage reload returned 200. SQL Events counts were 6 before Create, 7 after Create, and 7 after refresh. Manage displayed exactly one matching draft. |
| Open Manage, Create, and Edit at 1366 px and 320 px | All three pages returned 200 at each width. Each page fit without horizontal overflow, including both forms after validation errors. |
| Inspect Create and Edit labels and use Tab and Shift+Tab at both widths | All seven inputs had visible associated labels. Focus traversed the fields forward and backward in order. Native date controls could consume multiple keystrokes within a single field. |
| Submit equal start and end times to Create and Edit at both widths | Both forms returned 200 with the chronology error visible in the summary and beside End date and time. All seven values, including the selected category, were retained. The ordered category option values and labels matched the initial form on each page. SQL remained at 7 rows. |
| Request the rendered versioned stylesheet URL | `site.css` returned HTTP 200 and `text/css`. |

The exact disposable catalog was dropped and the follow-up query found zero matching catalogs. [Independent chronology regression](independent-invalid-input.md)
