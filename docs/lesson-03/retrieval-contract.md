# Lesson 03 — Diagram the retrieval contract

```mermaid
flowchart TD
    Request["GET /Events<br/>Untrusted: search, categoryId, page, pageSize"]
    Bind["MVC query binding<br/>Nullable strings: search, page, pageSize<br/>Nullable integer: categoryId"]
    Size{"Validate pageSize<br/>Absent: use 10<br/>Present: one integer from 10, 25, 50"}
    Bad["HTTP 400: BadRequest Razor view"]
    Normalize["Trim search<br/>Blank text or null category: omit that filter"]
    Public["Build EF Core query<br/>Published AND StartDateTime > local now"]
    Filter["Apply supplied filters<br/>Title OR Location contains search<br/>AND CategoryId equals selected category"]
    Count["CountAsync in SQL Server<br/>TotalResults across all filtered matches"]
    Page["Calculate total pages and normalize requested page<br/>Parse failure: 1; clamp to 1 through max of 1 and total pages"]
    Slice["OrderBy StartDateTime, ThenBy Id<br/>Skip offset, Take pageSize<br/>ToListAsync fetches the page from SQL Server"]
    Categories["Load categories separately, ordered by name"]
    Model["EventSearchViewModel<br/>Page rows, categories, filter state, totals and result range"]
    View["Razor Index view<br/>Filter form, cards, result range or empty state<br/>Pagination links preserve search, categoryId and pageSize"]

    Request --> Bind --> Size
    Size -->|Invalid| Bad
    Size -->|Accepted| Normalize --> Public --> Filter --> Count --> Page --> Slice --> Categories --> Model --> View
    View -->|Follow a pagination link| Request
```

## Query inputs

All four query parameters are untrusted. A caller can edit the URL directly, including values normally supplied by the form or generated links.

| Parameter | Server behavior |
| --- | --- |
| `search` | Binds as nullable text and is trimmed. Blank text adds no filter. Nonblank text is used as a substring match against title or location through EF Core. |
| `categoryId` | Binds as a nullable integer. An absent or unbindable value leaves the argument null and the action applies no category filter. A bound integer is compared with `Event.CategoryId`. The action does not perform a separate category existence check. |
| `page` | Binds as nullable text. An absent or unparseable value resolves to page 1. Zero and negative values clamp to 1. Values above the available range clamp to the final page when matches exist. |
| `pageSize` | Binds as nullable text. An absent key defaults to 10. The action checks the raw query for an explicit key and duplicate values. An explicit empty, malformed, unsupported, or repeated value returns HTTP 400. |

## Total matches and page rows

`CountAsync()` counts the full SQL Server result set after the public visibility and optional filters have been applied. The count determines `TotalPages` and the upper bound for page normalization. The second SQL query orders the same filtered query by start time and ID, skips `(CurrentPage - 1) * PageSize` rows, and takes up to `PageSize` rows. The unique ID resolves equal start times for a fixed set of matches.

The model carries the full count and only the rows fetched for the current page. For a nonempty page, the displayed range starts at `offset + 1` and ends at `offset + Events.Count`. With no matches, the model uses current page 1, zero total pages, and zero range endpoints. Razor shows the empty state without a range or pager.

Filtering just the rows already loaded in the browser would miss matches on other pages and could give the wrong total, range, and page count. Downloading the whole catalog for local filtering would bypass the requirement to retrieve only a filtered, ordered slice from SQL Server. Public visibility also belongs on the server so draft, cancelled, and past events are excluded before data is sent to the browser.

## Verification

The flow was checked against [EventsController.Index and UpcomingPublishedEvents](../../src/CampusEvents/Controllers/EventsController.cs), [EventSearchViewModel](../../src/CampusEvents/ViewModels/EventSearchViewModel.cs), and the [Razor Index view](../../src/CampusEvents/Views/Events/Index.cshtml).

Headless Microsoft Edge 158.0.4370.61 captured the following document requests through its DevTools network events. The freshly published local app used a disposable SQL Server Express database. The harness verified `SELECT DB_NAME()` before launching the app and seeded 55 events.

| Browser action | Captured request | Observed response |
| --- | --- | --- |
| Apply the Campus Library search, Academic category, and page size 25 | `GET http://127.0.0.1:50843/Events?search=Campus+Library&categoryId=1&pageSize=25` | HTTP 200, `Showing 1–25 of 52 results`, 25 cards |
| Follow **Next** | `GET http://127.0.0.1:50843/Events?search=Campus%20Library&categoryId=1&page=2&pageSize=25` | HTTP 200, `Showing 26–50 of 52 results`, `Page 2 of 3`, 25 cards |

The second request carried all four inputs. Both URL encodings decoded to `Campus Library`. The range advanced while the total stayed at 52. The rendered **Last** link retained the same filters and size and set `page=3`. After the run, a read-only SQL Server catalog query found zero databases with the fixture's `CemsL02Test_` prefix.
