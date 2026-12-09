# Guided Exercise 1 — Transition table from evidence

On December 8, 2026, the branch was reviewed against the controller and Manage actions. The outcomes below concern a signed-in Organizer acting on an existing Event they own. All writes use POST and require a valid antiforgery token.

| Current state | Publish | Cancel | Delete | Edit |
| --- | --- | --- | --- | --- |
| Draft | If `StartDateTime > now`, persist Published and preserve the other fields. Otherwise reject and keep Draft. | Reject and keep Draft. | GET displays a read-only confirmation. A valid confirmed POST removes the row at any event time. The future zero-current-registrations condition is pending. | A valid form saves the seven editable fields and keeps Draft. The event's current start time does not gate access to Edit. |
| Published | Reject and keep Published. | If `StartDateTime > now`, persist Cancelled and preserve the row and other fields. Otherwise reject and keep Published. | Confirmation GET returns 404. A direct confirmed POST rejects and keeps Published. | A valid form saves the seven editable fields and keeps Published. The event's current start time does not gate access to Edit. The future registration-based capacity floor is pending. |
| Cancelled | Reject and keep Cancelled. | Reject and keep Cancelled. | Confirmation GET returns 404. A direct confirmed POST rejects and keeps Cancelled. | GET and POST reject and keep Cancelled. Public Details remains available with the cancellation notice. |

`now` comes from server-local `TimeProvider` time. Equality with `now` fails both future-start gates. Edit continues to validate the posted start/end order, capacity, and category. Public catalog inclusion requires Published and a future start. Publish and Cancel have no registration-count dependency in this lesson. The prospective Delete and Published Edit count rules are described separately. [Controller](../../src/CampusEvents/Controllers/EventsController.cs) · [Conceptual registration invariants](registration-invariants.md)

## Rejection categories

| Category | HTTP or UI outcome | Persistence |
| --- | --- | --- |
| Missing session or missing Organizer role | Cookie challenge to Login, or redirect to AccessDenied, which returns 403. | No Event write. |
| Missing or invalid antiforgery token | HTTP 400 for an authorized mutation request. | No Event write. |
| Missing target or different owner | HTTP 404 for a request that passed authentication and antiforgery. | No Event write. |
| Ineligible state or start time | Mutation POST redirects to Manage with a one-time error. Owned Cancelled Edit GET also redirects with an error. Ineligible Delete confirmation GET returns 404. | The row and its fields are preserved. |
| Invalid edit form | HTTP 200 with field errors, entered values, and rebuilt category options. | No partial update. |
| GET sent to a mutation-only URL | Publish and Cancel returned 404 in HTTP tests. DeleteConfirmed returned 405. | No Event write. |

The official v2.4.0 handout's deletion checkpoint specifies 405 for GET DeleteConfirmed, while its sample test expects 404. This application explicitly returns 405 with `Allow: POST` for a numeric ID, and its HTTP test asserts 405 and an unchanged row. This agrees with the checkpoint and the handout's troubleshooting guidance to assert the observed host result. [Controller](../../src/CampusEvents/Controllers/EventsController.cs) · [HTTP test](../../tests/CampusEvents.Tests/OrganizerEventHttpTests.cs)

## Observed contrast

During the isolated Edge run, event 7 went from Draft (`0`) to Published (`1`) after a valid Publish POST. The response redirected to Manage with HTTP 302, and the SQL snapshot matched the original record in every field except Status. In the same browser run, an owned past Draft also received a 302 to Manage when submitted to Publish. Manage displayed the rejection alert, and the full before/after SQL snapshot matched. The redirected GET disambiguates the shared HTTP status. The independent boundary theory repeats this comparison for both Publish and Cancel using a fixed clock. [Browser requests and SQL snapshots](manual-verification.md) · [Independent boundary evidence](boundary-time-rule.md)

The table records behavior covered by the current application and its tests. It leaves registration-dependent outcomes pending.
