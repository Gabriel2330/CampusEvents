# Lesson 05 — Attempt ownership and protected-field tampering

The standalone `EditEvent_TwoOrganizersCannotRetargetDraftsOrOverwriteProtectedFields` test uses two independent HTTP clients with redirects disabled and separate cookie containers. Organizer A is the seeded Organizer. Organizer B registers through the real account form, receives the Organizer role through Identity in the test fixture, signs in through the real Login action, and creates a draft through the application. B then opens their own Edit page successfully. The test reads both events from the isolated SQL Server database.

The targeted run assigned draft **7** to A and draft **8** to B. A obtained an antiforgery token by opening the legitimate Edit form for event 7. The test then sent these controlled requests without changing the application or adding test-only organizer actions.

| Request as Organizer A | Observed response | Persisted SQL Server state |
| --- | --- | --- |
| Token-bearing POST to `/Events/Edit/8` with A's own `Id=7` in the body and an attempted title change | HTTP **404** | Events 7 and 8 exactly matched their original scalar snapshots. Neither row was edited. |
| Token-bearing POST to `/Events/Edit/7` with body `Id=8`, B's `OrganizerId`, `Status=Published`, and `CreatedAt=2001-01-01T01:00`, alongside permitted inputs | HTTP **302**, `Location: /Events/Manage` | Event 7's title became `Accepted title update`. It retained ID `7`, organizer `seed-organizer-001`, status `Draft`, and `CreatedAt=2026-12-08T13:00:00`. Event 8 still matched its original snapshot. |

The first response verifies that the form token and a permitted ID in the body cannot override the route's ownership check. The second verifies that saving allowed fields through the legitimate route does not write protected values from the same request. xUnit discovered and passed the regression independently. The full suite passed all 96 cases. The fixture removed its disposable SQL Server database. [HTTP test source](../../tests/CampusEvents.Tests/AuthenticationHttpTests.cs)
