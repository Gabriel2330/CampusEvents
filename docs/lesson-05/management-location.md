# Lesson 05 — Extend the management list with location

Manage My Events renders each event's `Location` as a term and description in its existing metadata definition list. The list and event heading structure stay intact. The existing responsive grid and inherited `overflow-wrap: anywhere` allow a long, unbroken value to fit its column. [Manage view](../../src/CampusEvents/Views/Events/Manage.cshtml) · [Site styles](../../src/CampusEvents/wwwroot/css/site.css)

Microsoft Edge **158.0.4370.61** opened the real Organizer management view in a published copy backed by an isolated SQL Server Express database. `SELECT DB_NAME()` confirmed `CemsL05Location_6e4ae211956748c99b676587015610dd` before startup. The fixture kept **Campus Library** as the location for Library Research Night and assigned a **155-character string without spaces** to the organizer's draft. A separate owner's draft remained absent.

| Viewport | Observed result |
| --- | --- |
| 1366 px | Library Research Night displayed Campus Library. The draft displayed the complete test location in a 96 px block with 24 px line height, with no horizontal overflow. |
| 320 px | Campus Library remained under the correct event. The same 155-character value wrapped in a 216 px block with 24 px line height. The metadata and the page had no horizontal overflow. |

Inspected screenshots showed the Location label next to the corresponding value at both widths. The mobile keyboard check retained visible focus on the Draft's Edit link. The existing management test now also checks that the Welcome Mixer Planning Draft renders its original Student Center location in the standard SQL fixture.

`dotnet build` completed with 0 warnings and 0 errors. `dotnet test` passed all **96** tests, including the 94 previous cases. `git diff --check` passed. The browser catalog was dropped by exact name, and SQL Server reported zero remaining suite databases.
