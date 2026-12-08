# Lesson 05 — Attempt ownership and protected-field tampering

The standalone `EditEvent_TwoOrganizersCannotRetargetDraftsOrOverwriteProtectedFields` test uses two independent HTTP clients with redirects disabled and separate cookie containers. Organizer A is the seeded Organizer. Organizer B registers through the real account form, receives the Organizer role through Identity in the test fixture, signs in through the real Login action, and creates a draft through the application. B then opens their own Edit page successfully. The test reads both events from the isolated SQL Server database.

The targeted run assigned draft **7** to A and draft **8** to B. A obtained an antiforgery token by opening the legitimate Edit form for event 7. The test then sent these controlled requests without changing the application or adding test-only organizer actions.

| Request as Organizer A | Observed response | Persisted SQL Server state |
| --- | --- | --- |
| Token-bearing POST to `/Events/Edit/8` with A's own `Id=7` in the body and an attempted title change | HTTP **404** | Events 7 and 8 exactly matched their original scalar snapshots. Neither row was edited. |
| Token-bearing POST to `/Events/Edit/7` with body `Id=8`, B's `OrganizerId`, `Status=Published`, and `CreatedAt=2001-01-01T01:00`, alongside permitted inputs | HTTP **302**, `Location: /Events/Manage` | Event 7's title became `Accepted title update`. It retained ID `7`, organizer `seed-organizer-001`, status `Draft`, and `CreatedAt=2026-12-08T13:00:00`. Event 8 still matched its original snapshot. |

The first response verifies that the form token and a permitted ID in the body cannot override the route's ownership check. The second verifies that saving allowed fields through the legitimate route does not write protected values from the same request. xUnit discovered and passed the regression independently. The full suite passed all 96 cases. The fixture removed its disposable SQL Server database. [HTTP test source](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)


## Corrective Create and Edit evidence

xUnit discovered and passed the extended two-Organizer case in the isolated SQL Server run. Organizer A had a seeded Draft. Organizer B registered through HTTP, received the Organizer role through Identity, signed in with a separate cookie, and submitted a Create form with A's ID and `Status=Published`. The test reads SQL through a new EF Core scope for each snapshot.

| Request with valid antiforgery | Observed HTTP result | Observed SQL before and after |
| --- | --- | --- |
| B posts Create with A's owner ID and Published status | 302 to `/Events/Manage` | Exactly one row added. It has B's authenticated owner ID and Draft status. Every preexisting row matched its previous snapshot, including A's Draft. |
| A posts to B's Edit route with A's ID in the body | 404 | Both Draft rows matched their prior snapshots in every property. |
| A posts to A's Edit route with B's ID and owner, Published status, and a forged creation date in the body | 302 to `/Events/Manage` | The editable title changed. A's ID, owner, Draft status, and creation time matched their original values. B's row remained unchanged. |

```mermaid
flowchart LR
    subgraph Client["Untrusted browser request"]
        A["Cookie, form token, route ID and body values"]
    end
    subgraph Server["Trusted server decisions"]
        B["Validate cookie, Organizer role and antiforgery"]
        C["Bind seven editable fields and validate input"]
        D["Create derives owner and Draft from server state"]
        E["Edit uses route ID and checks owner plus Draft"]
        F["Foreign or ineligible Draft returns 404"]
    end
    subgraph Storage["SQL Server"]
        G["Insert trusted owner and Draft"]
        H["Update only permitted columns under the eligibility predicate"]
    end
    A --> B --> C
    C --> D --> G
    C --> E
    E --> F
    E --> H
```

For Edit, the controller evaluates resource eligibility before its category and ModelState decision. The SQL update repeats the ID, owner, and Draft predicate. [Decision diagrams](form-validation-design.md) · [Corrective HTTP test](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)
