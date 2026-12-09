# Guided Exercise 4 — Expected failures and feedback

On December 8, 2026, headless Microsoft Edge 158.0.4370.61 exercised the same keyboard sequence before and after a Razor change. The before run began at 18:30:35 UTC−04:00 and the after run at 18:31:17 UTC−04:00. Each run used a published application copy and its own confirmed disposable SQL Server catalog.

## Procedure and observations

Each run displayed Manage with a Published event and a separate Draft. After Manage rendered, fixture setup changed the Published event to Cancelled in SQL Server to retain a stale Cancel button in the already loaded page. The browser used Tab to reach Cancel Event and Enter to submit it. It then used Tab and Enter to open the Draft's confirmation, Tab and Shift+Tab to inspect both controls, and Enter on Keep Event. No destructive confirmation button was activated.

| Check | Expected | Before | After |
| --- | --- | --- | --- |
| Keyboard activation of a stale Cancel button | Business rule rejects the POST; Manage renders an alert. | POST returned 302, followed by Manage GET 200. “Only published events can be cancelled.” appeared with `role="alert"`. | Same response and alert. |
| Tab order in the Delete confirmation | The safe choice is the first action reached by Tab. The destructive action stays explicitly labeled. | Confirmation returned 200. First **Permanently Delete Draft**, then **Keep Event**. | Confirmation returned 200. First **Keep Event**, then **Permanently Delete Draft**. Shift+Tab returned to Keep Event. |
| Activate Keep Event with Enter | Manage loads and both stored rows remain intact. | GET returned 200, the earlier alert was absent, and both full SQL snapshots matched the pre-rejection snapshots. | Same GET and SQL result. |

The change places the Keep Event link before the POST form in source order. The destructive button keeps its warning association through `aria-describedby`. The change affects the focus sequence and visual order without altering the token, route, authorization, or business rules. [Delete confirmation view](../../src/CampusEvents/Views/Events/Delete.cshtml)

## Focus, contrast, and limitations

Edge reported a visible, solid 2 px blue focus outline on Keep Event in both runs. Contrast ratios calculated from browser-computed colors were the same in both runs.

| Sample | Observed contrast |
| --- | ---: |
| Rejection alert text against its background | 8.27:1 |
| Confirmation warning text against the panel | 13.64:1 |
| Keep Event text against the panel | 6.80:1 |
| Delete button text against its background | 9.03:1 |
| Keep Event focus outline against the panel | 6.80:1 |

The review verified Tab order, Enter activation, visible focus, and semantic markup. A screen reader was unavailable in the headless browser run. Spoken announcements and full accessibility conformance remain unverified. The two disposable browser catalogs were removed and their cleanup queries each found zero matching catalogs.
