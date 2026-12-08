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

## Add an independent regression boundary

The review of the 36 existing cases found that `Index_PaginatesFilteredEventsInStartAndIdOrder` already asserts the total, current page, page size, and exact ordered IDs for omitted sizes and malformed pages. It checks those inputs within a single test that loops over several combinations. The existing page-2 case supplies `pageSize=10` explicitly. `Index_NormalizesMalformedPageToFirstPage` is independently discoverable and sends `/Events?page=abc` without a page size. It checks HTTP 200, the rendered page number and result range, and the presence of Workshop 01 and absence of Workshop 11. Its HTML assertions do not directly inspect the page-size property or verify the complete ordered payload.

The new standalone `[Fact]`, `Index_UsesDefaultPageSizeWhenPageTwoOmitsPageSize`, covers the omitted-size boundary on a valid second page. It seeds 12 future published events in reverse chronological insertion order in a disposable SQL Server database. The controller uses the existing `FakeTimeProvider` fixed at `2026-12-08T14:00:00Z` with a UTC−04:00 test time zone. The test calls `Index(page: "2")` and inspects the returned `EventSearchViewModel`. `TotalResults` is the property that represents the requested `TotalCount`.

| Assertion | Expected | Verified by the passing test |
| --- | --- | --- |
| Total count (`TotalResults`) | 12 matches before pagination | 12 |
| `CurrentPage` | 2 | 2 |
| `PageSize` | Default of 10 | 10 |
| Returned records | Exactly the IDs of Workshop 11 and Workshop 12, in that order | The complete ordered ID sequence matched |

The controller test calls the action directly and exercises SQL Server retrieval and pagination while inspecting the typed result. The HTTP test sends an actual GET through the MVC test host and verifies routing, query binding, status, and rendered Razor output.

### Discovery and execution

```powershell
$test = 'FullyQualifiedName~Index_UsesDefaultPageSizeWhenPageTwoOmitsPageSize'
dotnet test --no-build --list-tests --filter $test
dotnet test --no-build --filter $test --logger 'console;verbosity=normal'
dotnet test
```

The filtered test listing returned one test, `CampusEvents.Tests.EventsControllerTests.Index_UsesDefaultPageSizeWhenPageTwoOmitsPageSize`. The targeted run passed that test. The full run reported **37 passed, 0 failed, and 0 skipped**. `dotnet build` succeeded with 0 errors and one warning from VS Code C# Dev Kit attempting to write its project-data cache outside the workspace. A read-only SQL Server catalog query after the runs found zero databases with the `CemsL02Test_` prefix.
