# Diagnose an unstable page boundary

## Reproduction setup

The exercise ran on December 8, 2026, against a temporary copy of `lesson-03` at `fe0010d`. A diagnostic xUnit test extended the existing HTTP fixture and sent GET requests through MVC. Each run created its own SQL Server Express `CemsL02Test_<GUID>` database, applied the application migrations, and verified the database name with `SELECT DB_NAME()`. The HTTP host used the fixture connection in the `Testing` environment. `CampusEventsDb` was untouched.

The fixture fixed the clock at `2026-12-08T14:00:00Z`. All 52 matching Academic events were published with the same start time of `2026-12-09 14:00:00` in the fixture's UTC time zone. A published Career event also matched the search text and start time. The request used `search=Study%20Skills`, `categoryId=1` (Academic), and `pageSize=25`.

## Defect 1 — Missing ID tie-breaker

Temporarily removing `.ThenBy(campusEvent => campusEvent.Id)` from the copied controller changed the SQL Server command before `OFFSET … FETCH` from `ORDER BY [e].[StartDateTime], [e].[Id]` to `ORDER BY [e].[StartDateTime]`. To isolate the ordering change, each request explicitly supplied the same search, category, and page size.

| Requested page | Baseline IDs | IDs without `ThenBy(Id)` | Restored IDs |
| --- | --- | --- | --- |
| 1 | 1–25 | 1–25 | 1–25 |
| 2 | 26–50 | 26–50 | 26–50 |
| 3 | 51–52 | 51–52 | 51–52 |

Every request returned HTTP 200. In each run, pages 1 and 2 shared zero IDs and the three pages covered 52 distinct IDs. No ordering-related duplicate or omission was observed.

With the timestamp alone, SQL Server can return tied rows in any relative order. If separate page requests order the ties differently, a row near the boundary can appear on both pages and another row can be skipped, even with unchanged data. An execution-plan or index change can affect that order. Restoring the unique ID as the second sort key gives the query a deterministic order for a fixed result set. Inserts or deletes between requests can still shift offset-based pages.

## Defect 2 — Next omits the selected page size

The copied Razor view temporarily omitted `pageSize` only for **Next**. The diagnostic extracted the rendered `href` from page 1 and followed it through MVC. Search and category stayed the same, so the total remained 52.

| Rendered Next request | Response | Observed event IDs |
| --- | --- | --- |
| `/Events?search=Study%20Skills&categoryId=1&page=2` | HTTP 200, showing 11–20 of 52, page 2 of 6 | 11–20 |
| `/Events?search=Study%20Skills&categoryId=1&page=2&pageSize=25` | HTTP 200, showing 26–50 of 52, page 2 of 3 | 26–50 |

Omitting `pageSize` made the controller use its default of 10, so page 2 skipped 10 rows instead of 25. All 10 returned events had already appeared on page 1. Restoring `pageSize=25` in the link preserved the selected size and returned the expected next slice.

## Restoration and verification

Both source files in the copy were restored, and the diagnostic was rerun. SQL again ordered tied starts by ID before pagination. The generated **Next** link retained `search`, `categoryId`, and `pageSize`, and following it returned exactly the same IDs as requesting page 2 with those parameters explicitly. The temporary diagnostic passed in the baseline, defect, and restored runs. The defect run asserted the observed fallback behavior. The branch's application and test sources were left unchanged.

- `dotnet build` on `lesson-03` succeeded with 0 warnings and 0 errors.
- `dotnet test` on `lesson-03` passed 35 tests with 0 failures and 0 skips.
- A read-only `sys.databases` query after all runs found zero databases with the `CemsL02Test_` prefix.
