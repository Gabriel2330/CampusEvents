# Lesson 05 — Evaluate the form-validation design

## Where validation happens

| Layer | What it checks | What it contributes |
| --- | --- | --- |
| Native HTML | The shared form uses required controls, a category select, date-time inputs, and a number input with a minimum of one for capacity. | Gives quick feedback during ordinary form use. A scripted HTTP client can bypass those controls, so the server independently validates every POST. |
| MVC binding and Data Annotations | Model binding converts values to the types in `EventInputModel` and records conversion errors. Required and range annotations enforce presence and positive category and capacity values. | A decimal capacity can fail integer binding before the range check. Nullable input values let the server distinguish missing input from an explicit zero. |
| `IValidatableObject` | The input model compares valid start and end values and associates a chronology error with `EndDateTime` when the end is equal to or earlier than the start. | Checks the relationship between two fields and puts the error next to the field the organizer can correct. |
| Category look-up | The controller asks SQL Server whether a positive category ID identifies an existing row. | The browser's category list can become stale or be altered. A positive ID alone cannot establish that the category exists. |
| SQL Server constraints | Required columns, the category and organizer foreign keys, `CK_Events_StartBeforeEnd`, and `CK_Events_CapacityPositive` enforce data integrity at write time. | These rules also cover writes outside MVC and changes between a controller check and the SQL write. The form handles validation early enough to return usable field messages. |

Sources for the controls and storage rules are [the shared Razor fields](../../src/CampusEvents/Views/Events/_EventFields.cshtml), [EventInputModel](../../src/CampusEvents/ViewModels/EventInputModel.cs), [EventsController](../../src/CampusEvents/Controllers/EventsController.cs), and [ApplicationDbContext](../../src/CampusEvents/Data/ApplicationDbContext.cs).

## Input boundary and retaining values

`EventInputModel` exposes only title, description, category, location, start, end, and capacity as writable event inputs. The category choices are populated by the server and excluded from model binding with `BindNever`. Create assigns the organizer ID, Draft status, and creation time on the server. Edit takes its ID from the route, checks ownership, and explicitly updates just the seven editable properties. Extra submitted fields therefore cannot change `Id`, `OrganizerId`, `Status`, or `CreatedAt`.

On a rejected POST, MVC keeps attempted values and errors in `ModelState`. The controller rebuilds the category options and returns the same input model. The Razor helpers render attempted values where the controls can represent them, plus an error summary and field messages. A fabricated category value is excluded from the rebuilt select, while the other values stay in the form. [Cumulative browser verification](manual-verification.md) · [Independent invalid-input test](independent-invalid-input.md)

## Access and write boundaries

Cookie authentication supplies the current principal. Role authorization requires Organizer before entering management actions. The role permits access to the feature. For Edit, the application also resolves the user through Identity and requires the route ID, the current organizer ID, and Draft status to match the same row. A missing, foreign, or ineligible event gives the same 404. The SQL update repeats that predicate, so a row that becomes ineligible before the write cannot be edited. The ownership check never uses a posted organizer ID. [Ownership and protected-field experiment](ownership-field-tampering.md)

Antiforgery protects Create and Edit POSTs by validating the request token with its corresponding cookie. It supplements the role and ownership checks. A token from a valid session cannot authorize a request to a different organizer's event. After a successful write, POST/Redirect/GET takes the user to Manage, so refreshing Manage reloads the list. A rejected form is rendered directly so `ModelState` remains available.

The actions validate before saving. Create inserts once after the checks, and Edit applies one conditional SQL update after the checks. This prevents partial changes when one field fails validation or when the target is ineligible. The cumulative verification compared database counts before and after invalid Creates and full row snapshots before and after invalid Edits. The exercise's separate two-account test checks that a valid edit still cannot overwrite protected fields. [Automated verification](automated-verification.md)
