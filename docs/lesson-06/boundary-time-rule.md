# Guided Exercise 2 — Boundary-time rule

The official-guide audit reran the independent xUnit theory on December 8, 2026 against isolated SQL Server. The fixture fixes the instant at `2026-04-15T16:00:00Z` in a fixed UTC−04 zone, giving application-local `now = 2026-04-15T12:00:00−04:00`. The theory checks the instant and zone offset. Each case used an owned Draft for Publish and an owned Published event for Cancel, with end times one hour after their starts. The Organizer signed in through HTTP and supplied the form token.

```powershell
dotnet test --no-build --list-tests --filter 'FullyQualifiedName~LifecycleBoundary_RequiresStartStrictlyAfterNow'
dotnet test --no-build --filter 'FullyQualifiedName~LifecycleBoundary_RequiresStartStrictlyAfterNow' --logger 'console;verbosity=detailed'
```

Discovery listed exactly three cases. The filtered run passed all three. The test checked each POST's redirect, the following Manage response and feedback, and the full Event snapshot read from a fresh SQL context.

| Discovered case | Expected | Observed HTTP and feedback | Observed SQL |
| --- | --- | --- | --- |
| −1 second, 11:59:59 to 12:59:59 | Reject both actions. | Publish and Cancel each returned 302 to Manage, followed by 200 with a future-start alert. | Event 7 stayed Draft. Event 8 stayed Published. Both full snapshots matched. |
| Equal, 12:00:00 to 13:00:00 | Reject both actions because the start must be strictly later. | Both POSTs returned 302, followed by Manage 200 with a future-start alert. | Event 9 stayed Draft. Event 10 stayed Published. Both full snapshots matched. |
| +1 second, 12:00:01 to 13:00:01 | Publish the Draft and cancel the Published event. | Both POSTs returned 302, followed by Manage 200 with the respective success status. | Event 11 changed Draft → Published. Event 12 changed Published → Cancelled. Every other field matched its prior snapshot. |

The HTTP codes alone cannot distinguish a permitted transition from a business-rule rejection. The feedback and SQL assertions distinguish the outcomes. This deterministic test covers the application's local-time comparison. The Edge walkthrough used the live application clock. [HTTP and SQL test](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs) · [Edge walkthrough](manual-verification.md)
