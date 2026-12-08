# Lesson 03 — Evaluate a pagination alternative

## Offset pagination in CampusEvents

`EventsController.Index` builds a SQL Server query for published events starting strictly after the current local time. It adds a title-or-location substring filter and a category equality filter when supplied. `CountAsync()` counts the full filtered set. The action calculates the number of pages, normalizes the requested page, and computes `offset = (currentPage - 1) * pageSize`. The data query orders by `StartDateTime` and then `Id`, applies `Skip(offset)` and `Take(pageSize)`, and materializes only that page. SQL Server uses `OFFSET … FETCH` for the slice. [Controller](../../src/CampusEvents/Controllers/EventsController.cs) · [Captured SQL](unstable-pagination.md)

The supported sizes are 10, 25, and 50. `EventSearchViewModel` carries the filtered total, page number, and range. The Razor view carries `search`, `categoryId`, and `pageSize` into its links and changes the `page` value. This gives users URLs for specific pages and a range such as “Showing 26–50 of 52 results.” [View model](../../src/CampusEvents/ViewModels/EventSearchViewModel.cs) · [Razor view](../../src/CampusEvents/Views/Events/Index.cshtml)

## Keyset pagination with the same ordering

A keyset cursor would carry the last row’s `(StartDateTime, Id)` values. For **Next**, the server would apply the same visibility and user filters, then add the following predicate before taking the first `pageSize` rows in ascending order.

```text
StartDateTime > cursor.StartDateTime
OR (StartDateTime = cursor.StartDateTime AND Id > cursor.Id)
```

For **Previous**, the cursor would come from the first row on the current page. The server would use the corresponding less-than comparisons, fetch in descending order, then reverse the returned rows for display. A cursor should only advance a traversal with the same filters and page size. Changing either starts a new traversal at **First**. [EF Core pagination guidance](https://learn.microsoft.com/en-us/ef/core/querying/pagination)

Both strategies need a unique sort order. Several events can have the same start time, and `Id` gives them a definite order. With offset, this defines which tied rows belong on either side of a page boundary for a fixed result set. With keyset, the ID in the cursor lets the next request resume within a group of tied starts. The earlier exercise observed the same page boundaries after removing the tie-breaker in one run, even though the resulting SQL left the relative order of ties unspecified. [Pagination defect report](unstable-pagination.md)

## Navigation, filters, and totals

| Operation | Current offset pagination | Keyset alternative |
| --- | --- | --- |
| **First** | Request `page=1`. | Clear the cursor and take the first page. |
| **Previous** | Request `page - 1`. | Seek backward from the first row and restore ascending display order. |
| **Next** | Request `page + 1`. | Seek forward from the last row. Fetching one extra row can determine whether another page exists. |
| **Last** | Request `TotalPages` and preserve the numbered-page boundary. | Read from the end in reverse order. To match the current final-page boundary, use the remainder of the total divided by the page size, or a full page for an exact multiple. With 52 matches and size 25, the current last page contains 2 rows. A reverse query taking 25 would show a different slice. |
| Direct page URL and range | The page number and size determine the offset and the displayed starting position. | A cursor marks a row boundary. Arbitrary page numbers and exact ranks need additional counting, stored boundaries, or an offset query. |

Both strategies can keep the current search and category filters in SQL Server. An exact `TotalResults` under keyset still requires counting all events that match those filters and the public visibility predicate, before applying the cursor boundary. Counting only after the cursor would report the remaining matches. Keyset can avoid the count for simple forward and backward navigation, but preserving the current exact total, numbered last page, and result range adds work. In either design, separate count and data queries may see different versions of the data if events change between them.

## Large result sets and changes between requests

Offset is straightforward for numbered navigation, but SQL Server must process the earlier qualifying rows before returning a deep page. A keyset predicate can let SQL Server seek near the cursor with a suitable index, so deep sequential navigation avoids the growing offset. Its actual cost still depends on the query plan, the number of qualifying rows, the category and visibility predicates, and the substring search. The migration model defines event indexes on `CategoryId` and `OrganizerId` but has no dedicated composite index on `(StartDateTime, Id)`. An efficient seek for this query would need verification against representative data and execution plans. No performance measurements were taken for this exercise. [Migration snapshot](../../src/CampusEvents/Migrations/ApplicationDbContextModelSnapshot.cs) · [EF Core pagination guidance](https://learn.microsoft.com/en-us/ef/core/querying/pagination)

With offset, inserting a matching event before the next page’s boundary can shift a previously seen event onto that page. Deleting a matching event before the boundary can shift an unseen event into the skipped rows. Keyset continues from the saved pair of values, so insertions and deletions on the already-traversed side do not shift that boundary. It still reads live data. A newly inserted row before the cursor will not appear on that forward traversal, a row inserted after it can appear, and an event whose start time changes can move across the cursor and be missed or revisited. Events can also age out of the upcoming set between requests in either strategy. [EF Core pagination guidance](https://learn.microsoft.com/en-us/ef/core/querying/pagination)

## Recommendation

Keep offset pagination for the current CampusEvents catalog. It directly supports the existing **First**, **Previous**, **Next**, and **Last** links, direct `page` URLs, and an exact filtered total with a numbered result range. It also keeps a single paging model across the controller and view. Keyset would be a better fit for a catalog focused on sequential browsing if deep-page cost became a measured problem and the interface could move to cursor-based navigation. The existing implementation remains in place.
