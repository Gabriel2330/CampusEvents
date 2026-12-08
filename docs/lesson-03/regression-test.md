# Independent regression test — Preserve an ampersand in Next

## Selected defect

The original 35 cases covered controller filters, paging order and bounds, invalid page sizes, catalog and details HTTP responses, and SQL Server capacity validation. The existing HTTP pagination case followed a link with the search term `Study Skills`. The new case covers a reserved query-string character inside a location search and verifies that navigation preserves the filtered result set.

The defect is appending the search text directly to a pagination URL. An unescaped `&` in `Library & Learning` acts as a query parameter separator. MVC receives `Library ` as the search value, and the controller trims it to `Library`. The request succeeds but includes more events than the user selected.

## Arrange, Act, and Assert

- **Arrange.** `Index_NextPreservesAmpersandInLocationSearch` reuses `EventsHttpFixture`, which applies the application migrations to a disposable SQL Server Express database and runs MVC with the fixture connection and a `FakeTimeProvider` fixed at `2026-12-08T14:00:00Z`. Of the 52 upcoming published Academic workshops, 26 have the location `Library & Learning` and 26 have `Campus Library`.
- **Act.** Request `/Events` with an encoded `Library & Learning` search, the Academic category, and `pageSize=25`. Extract the rendered **Next** link from the first response and follow it through MVC.
- **Assert.** Both requests return HTTP 200. Page 1 shows `Showing 1–25 of 26 results`. Page 2 shows `Showing 26–26 of 26 results`, includes Workshop 26, and excludes Workshop 27. Parsing the **Next** URL returns the complete search value `Library & Learning`.

## Observed results

| Run | Outcome | Evidence |
| --- | --- | --- |
| Temporary copy with the defect | 1 failed, 0 passed, 0 skipped | The copied Razor view appended `&search=` and the raw value after generating the other query parameters. The page 2 assertion expected `Showing 26–26 of 26 results` and received `Showing 26–50 of 52 results`. |
| Same copy with the original view restored | 1 passed, 0 failed, 0 skipped | `QueryHelpers.AddQueryString` encoded the search value as part of the URL. The **Next** response matched the expected range, event membership, and decoded query value. |

This regression matters because the page can return HTTP 200 and look valid while quietly broadening the search. Following the actual link and checking the result range catches the user-visible error across URL generation, MVC model binding, and the database query.

## Branch verification

`git diff --check` passed. `dotnet build` completed with 0 warnings and 0 errors. `dotnet test` passed all 36 tests with 0 failures and 0 skips. A read-only SQL Server catalog query after the runs found zero databases with the test fixture's `CemsL02Test_` prefix.
