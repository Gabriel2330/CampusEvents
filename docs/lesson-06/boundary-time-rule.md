# Guided Exercise 2 — Boundary-time rule

The independent xUnit theory ran on December 8, 2026 against isolated SQL Server using the existing fixture's fixed `TimeProvider`. The observed local `now` was `2026-12-08 14:00:00`. Each case used an owned Draft for Publish and an owned Published event for Cancel. Both rows used an end time one hour after the start. The Organizer signed in through HTTP and supplied the form token.

```powershell
dotnet test --no-build --list-tests --filter 'FullyQualifiedName~LifecycleBoundary_RequiresStartStrictlyAfterNow'
dotnet test --no-build --filter 'FullyQualifiedName~LifecycleBoundary_RequiresStartStrictlyAfterNow' --logger 'console;verbosity=detailed'
```

Discovery listed exactly three cases. The filtered run passed all three. The test checked each POST's redirect, the following Manage response and feedback, and the full Event snapshot read from a fresh SQL context.

| Discovered case | Expected | Observed HTTP and feedback | Observed SQL |
| --- | --- | --- | --- |
| −1 second, 13:59:59 to 14:59:59 | Reject both actions. | Publish and Cancel each returned 302 to Manage, followed by 200 with a future-start alert. | Event 7 stayed Draft. Event 8 stayed Published. Both full snapshots matched. |
| Equal, 14:00:00 to 15:00:00 | Reject both actions because the start must be strictly later. | Both POSTs returned 302, followed by Manage 200 with a future-start alert. | Event 9 stayed Draft. Event 10 stayed Published. Both full snapshots matched. |
| +1 second, 14:00:01 to 15:00:01 | Publish the Draft and cancel the Published event. | Both POSTs returned 302, followed by Manage 200 with the respective success status. | Event 11 changed Draft → Published. Event 12 changed Published → Cancelled. Every other field matched its prior snapshot. |

The HTTP codes alone cannot distinguish a permitted transition from a business-rule rejection. The feedback and SQL assertions distinguish the outcomes. This deterministic test covers the application's local-time comparison. The Edge walkthrough used the live application clock. [HTTP and SQL test](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs) · [Edge walkthrough](manual-verification.md)
