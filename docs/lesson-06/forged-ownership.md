# Guided Exercise 3 — Forged ownership

On December 8, 2026, the focused HTTP regression used two authenticated, SQL-backed Organizers in separate cookie sessions. Organizer A owned an eligible future Draft and a future Published event and saw both on Manage. Organizer B registered through HTTP, received the Organizer role through Identity, signed in, created an independent Draft, and obtained a genuine antiforgery token from the Edit form for that Draft. SQL confirmed that B's Draft had B's ID and that it differed from A's owner ID.

```powershell
dotnet test --no-build --filter 'FullyQualifiedName~ForgedOwnership_SecondOrganizerTokenCannotModifyFirstOrganizersEvents' --logger 'console;verbosity=detailed'
```

The expected outcome was HTTP 404 for each attempt. The test took an ordered snapshot of all Events before the first request. After each request it compared the complete Event rows from a fresh SQL context, including IDs, owners, statuses, creation times, and editable values.

| B's request using B's token | Target under Organizer A | Observed HTTP | Observed SQL |
| --- | --- | --- | --- |
| POST `/Events/Publish/7` | Future Draft | 404 | All 9 Event snapshots matched. |
| POST `/Events/Cancel/8` | Future Published | 404 | All 9 Event snapshots matched. |
| POST `/Events/DeleteConfirmed/7` | Draft | 404 | All 9 Event snapshots matched. |
| POST `/Events/Edit/7` with B's draft ID and owner ID in the body, `Status=Cancelled`, and a changed title | Draft | 404 | All 9 Event snapshots matched. |

xUnit discovered and passed one focused regression with the four requests. The token proved that the POST came from B's legitimate session. Ownership authorization still used the authenticated identity and target from the route. The request body supplied no ownership or state authority. IDs 7 and 8 are local to this disposable run. The evidence concerns the application endpoints in the HTTP test host, with real Identity and SQL Server. [Focused HTTP and SQL test](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)
