# Lesson 04 — Lesson 03 catalog regression in Microsoft Edge

## Test setup

On December 8, 2026, Microsoft Edge **158.0.4370.61** ran headless against a freshly published copy of `lesson-04` implementation commit `42ad0e4` at `http://127.0.0.1:50848`. The browser used a clean profile at 1366 × 900. The verification submitted the real catalog form and followed the rendered pagination links through Edge DevTools automation. The returned pages and screenshots were inspected. These are browser observations separate from the xUnit results.

Both migrations were applied to a disposable SQL Server Express database. Before startup, `SELECT DB_NAME()` confirmed `CemsL04Catalog_36016c4f66524ae9a88d12a8c1535d27`. The isolated fixture contained 55 future published events, including 52 Academic events at Campus Library. The app ran in the `Testing` environment to leave the fixture data in place. No sign-in or account credentials were needed for the catalog checks.

## Search, category filters, and public access

| Browser action | Observed result |
| --- | --- |
| Open `/Events` as a visitor | HTTP 200. Default size 10 showed 10 cards and the range 1–10 of 55. The menu offered Register and Login. The browser had no Identity application cookie. |
| Open the first public detail link | `/Events/Details/53` returned HTTP 200 and displayed Career Skills Clinic in the same anonymous session. |
| Search by partial title `Research Methods` | HTTP 200. The only card was Research Methods Seminar. |
| Search by location `Student Center` | HTTP 200. The only card was Career Networking Lunch. |
| Select Career with an empty search | HTTP 200. Both returned cards were in Career. |
| Search `Campus Library` and select Academic | HTTP 200. The range was 1–10 of 52 with size 10, and the displayed form retained both filters. |

## Pagination

All requests below returned HTTP 200. The search and category remained `Campus Library` and Academic. Edge confirmed the size-10 links included `search=Campus%20Library`, `categoryId=1`, the target page number, and `pageSize=10`.

| Browser action | Observed range | Cards |
| --- | --- | --- |
| Size 10, **Next** to page 2 | 11–20 of 52 | 10 |
| Size 10, **Last** to page 6 | 51–52 of 52 | 2 |
| Size 10, **Previous** to page 5 | 41–50 of 52 | 10 |
| Size 10, **First** to page 1 | 1–10 of 52 | 10 |
| From page 2, apply size 25 | 1–25 of 52 | 25 |
| Size 25, **Next** to page 2 | 26–50 of 52 | 25 |
| From page 2, apply size 50 | 1–50 of 52 | 50 |
| Size 50, **Next** to page 2 | 51–52 of 52 | 2 |

**Clear** removed search and category, retained `pageSize=50`, and returned 50 cards with the range 1–50 of 55. The final navigation remained anonymous. Screenshots captured the combined filters at size 10 and the last page at size 50. The latter showed Workshop 51 and Workshop 52, with **Next** and **Last** disabled.

## Isolation and verification

A preliminary database was dropped after `sqlcmd` rejected the fixture insert because `QUOTED_IDENTIFIER` was off for a table with a filtered Identity index. The successful run set the required filtered-index session options before inserting the fixture. Both disposable catalogs were dropped by exact name and checked for absence. `CampusEventsDb` was untouched.

`git diff --check` passed. `dotnet build` completed with 0 warnings and 0 errors. All 68 existing tests passed, with 0 failures and 0 skips. The SQL Server catalog query found zero remaining suite databases.
