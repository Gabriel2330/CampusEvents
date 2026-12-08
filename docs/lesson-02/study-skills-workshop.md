# Study Skills Workshop

[DbInitializer](../../src/CampusEvents/Data/DbInitializer.cs) seeds Study Skills Workshop as a published Academic event organized by Campus Events Office. It starts at 16:00 local time on the date 60 days after insertion and ends at 17:00. The workshop has a capacity of 40, takes place at Campus Library, and covers time management, active recall, and planning a study schedule.

## Development database verification

On December 8, 2026, both disposable SQL Server databases were migrated. The existing-data scenario was primed with the original initializer from Git to create its five events. The fresh scenario started with an empty Events table. Each database then received two separate Development application starts, each of which ran the updated initializer.

| Scenario | Before first start | After first start | After restart | Workshop ID |
| --- | --- | --- | --- | --- |
| Five original events | 5 events, 0 workshops | 6 events, 1 workshop | 6 events, 1 workshop | 6 |
| Fresh migration | 0 events, 0 workshops | 6 events, 1 workshop | 6 events, 1 workshop | 3 |

The workshop started on February 6, 2027 at 16:00 and ended at 17:00 in both databases. The verification checked the published status, Academic category, seed organizer ID, capacity, and dates directly in SQL Server. In the existing-data scenario, the five original rows matched their baseline snapshots after both starts. In both scenarios, the first-start and restart snapshots matched for all six rows, including IDs, start and end times, and creation timestamps.

## Browser verification

After each start, HTTP requests returned 200 for the catalog and workshop details. After each restart, headless Microsoft Edge rendered the catalog links in the same order in both databases.

1. Library Research Night, January 7, 2027 at 18:00
2. Career Networking Lunch, January 27, 2027 at 12:00
3. Study Skills Workshop, February 6, 2027 at 16:00

The workshop details rendered at `/Events/Details/6` in the existing-data scenario and `/Events/Details/3` in the fresh scenario. The browser DOM showed the title, description, Academic category, Campus Events Office organizer, Campus Library location, capacity of 40, and both scheduled times.

## Why editing the seed preserves existing rows

The initializer checks for each event by seed organizer ID and title. When a match exists, it skips that seed entry before calculating dates or creating an entity. Editing the description, capacity, or relative dates for a matching event therefore affects future insertions only. A transaction-scoped lock serializes the existence checks and inserts across Development startups.

## Build, tests, and connection

- `dotnet build` succeeded with zero warnings and zero errors.
- `dotnet test` passed all 8 tests, with zero failures and zero skipped.
- Both disposable databases were dropped after verification. The successful run used validated, process-local connection overrides. The original Development secrets file had the same hash before and after verification and is still the default configuration.

## Incident and read-only follow-up

An earlier verification attempt passed the original connection to the app because the PowerShell connection override failed. Development startup ran the initializer against `CampusEventsDb` and inserted workshop ID 6 at local time `2026-12-08 00:15:48.113012`.

A follow-up audit queried the original database directly without starting the app or running the initializer. The six rows returned by the read-only query were:

| ID | Event | Status | Local start | Local end |
| --- | --- | --- | --- | --- |
| 1 | Library Research Night | Published | 2027-01-06 18:00 | 2027-01-06 20:00 |
| 2 | Career Networking Lunch | Published | 2027-01-26 12:00 | 2027-01-26 14:00 |
| 3 | Welcome Mixer Planning Draft | Draft | 2027-02-15 15:00 | 2027-02-15 17:00 |
| 4 | Outdoor Movie Night | Cancelled | 2027-03-07 20:00 | 2027-03-07 23:00 |
| 5 | Alumni Panel Archive | Published | 2026-11-27 13:00 | 2026-11-27 15:00 |
| 6 | Study Skills Workshop | Published | 2027-02-06 16:00 | 2027-02-06 17:00 |

The five original events were present, and all five had the same creation timestamp of `2026-12-07 23:23:26.2829891`. Exactly one row had the workshop title. SQL grouping found zero duplicate title groups and zero duplicate organizer-and-title groups. The audit left all six rows in place.

The stored Development connection still targets `CampusEventsDb`. The user-secrets file hash matched before and after the audit, the audit process had no default-connection environment override, and the tracked app settings and launch profiles had no working-tree changes.
