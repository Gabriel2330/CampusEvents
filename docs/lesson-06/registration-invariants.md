# Guided Exercise 5 — Data-dependent invariants

Design review on December 8, 2026. The current application maps Events, their Categories and Organizers, and the Identity schema. Its model and migrations contain no Registration entity or table. The two rules below are proposed contracts for a later lesson. No registration rows were inserted and no SQL result about registrations is claimed. [EF Core model](../../src/CampusEvents/Data/ApplicationDbContext.cs) · [Traceability matrix](../../RTM.MD)

## Relationship and counting contract

The future relationship is one Event to many Registrations, with a required `Registration.EventId` foreign key to `Event.Id`. Define the count for a target event at the time of the write as `N(eventId) = COUNT(Registration WHERE EventId = eventId AND IsCurrent)`. Here `IsCurrent` is a conceptual predicate for a registration that currently occupies a place. If withdrawn or historical records are retained, those records are excluded from this count. If the future schema stores only current registrations, the foreign-key match alone is sufficient. The Registration specification must define the lifecycle values that implement this predicate and the retention policy for historical rows.

| Proposed action | Allowed example | Rejected example |
| --- | --- | --- |
| Permanently delete an owned Draft | Draft with `N = 0`. Any retained history also needs an explicit foreign-key and retention policy. | Draft with `N = 1`. Keep the Event and its current registration. |
| Set an owned Published event's capacity | With `N = 12`, capacity 12 or 13 meets `Capacity >= N`. Existing positive-capacity validation also applies. | With `N = 12`, capacity 11 is rejected. Keep the previous capacity and registrations. |

## Transactional coordination

The Event row is the proposed serialization point. In one transaction, a mutation locks the target Event, rechecks ownership and applicable state, counts current registrations, checks the proposed invariant, then writes and commits. Every operation that creates a current Registration, moves it to another Event, or changes whether it counts must take the same Event lock before updating the relevant registration rows. A transfer should lock both Events in a consistent ID order. Registration capacity checks also occur while the lock is held. Indexing the registration lookup by Event ID supports the count. A foreign key prevents orphan rows. The retention decision must precede enabling any cascade or other treatment of historical rows.

Without coordination, a registration could commit after a count of zero or after a capacity check but before the Event write. A failed condition should roll back the transaction and return feedback before the application reports success. An eventual implementation should verify both transaction orderings in SQL Server, including a registration arriving during a delete or capacity reduction.

**Observed scope.** Lesson 06 implements ownership, current Event status, and existing form validation. The handout maps the zero-count deletion invariant to FR-EVT-011 and BR-EVT-008, and the Published capacity floor to the BR-EVT-009–010 edit group. These registration-dependent requirements stay **PARTIAL**. This exercise has conceptual examples and source inspection as evidence. The schema and invariant concurrency tests belong to the later implementation.
