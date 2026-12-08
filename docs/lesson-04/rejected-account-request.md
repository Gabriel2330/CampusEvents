# Lesson 04 — Diagnose a rejected account request

## Setup

A published copy of `lesson-04` ran in Development against an isolated SQL Server Express database. Before starting the application, `SELECT DB_NAME()` confirmed the exact selected catalog, `CemsL04Rejected_17102edf3d19490ca404e85b4f286b85`. Both migrations were applied to that catalog. The copy added diagnostic output to the Register action for the initial `ModelState`, any `IdentityResult`, and the error keys immediately before rendering. The repository's functional code stayed unchanged. The output recorded no password or token values.

The verification sent four real HTTP POSTs to Register using tokens obtained from the rendered form. Sending HTTP requests directly allowed the empty display-name case to reach server validation despite the form's browser-side `required` attribute. A prior successful registration created the account used for the duplicate case and increased the user count from 2 seeded users to 3. Each prediction was recorded before sending its request. User counts were queried directly from `AspNetUsers` before and after each POST.

| Scenario | Predicted validation layer | Actual response | Persistence result |
| --- | --- | --- | --- |
| Empty display name | MVC DataAnnotations, `[Required]`, before Identity | HTTP 200 re-rendered Register. `ModelState.IsValid` was false with a `DisplayName` error. Identity was never called. The field displayed “The Display name field is required.” | 3 → 3 users. |
| Different password confirmation | MVC DataAnnotations, `[Compare]`, before Identity | HTTP 200 re-rendered Register. `ModelState.IsValid` was false with a `ConfirmPassword` error. Identity was never called. The field displayed “'Confirm password' and 'Password' do not match.” | 3 → 3 users. |
| Weak password | Identity password policy after valid MVC input | HTTP 200 re-rendered Register. MVC initially reported valid `ModelState`. Identity returned `Succeeded=false` with `PasswordTooShort`. The controller added the model-level error “Passwords must be at least 8 characters.” | 3 → 3 users. |
| Previously registered email | Identity duplicate account validation after valid MVC input | HTTP 200 re-rendered Register. MVC initially reported valid `ModelState`. Identity returned `Succeeded=false` with `DuplicateUserName` and `DuplicateEmail` because registration uses the email as the username. The summary showed both “Username '[test email]' is already taken.” and “Email '[test email]' is already taken.” The disposable email is redacted here. | 3 → 3 users. The original email still matched exactly one account. |

The first two errors were available to the field-level Razor validation helpers before Identity could run. The other two failures were added to `ModelState` with an empty key, so the view displayed them in its validation summary. HTTP 200 in these four cases delivered the form and its errors. The baseline registration redirected to Events and increased the count.

## Requirement references

The exercise supplied the four IDs below. The original wording is unavailable in the repository, so these are proposed evidence links for review against the handout.

- `FR-ACC-001` — The successful registration used as the baseline and the required display-name check on the real Register action.
- `FR-ACC-002` — The rejected duplicate, weak password, and mismatched confirmation requests, with the relevant MVC keys or Identity error codes.
- `NFR-USA-002` — The observed field-level messages and model-level validation summary explain what prevented registration.
- `NFR-SEC-002` — The server enforced validation on direct HTTP POSTs. The database counts and duplicate-email query confirmed that rejected requests created no account.

The application process was stopped before its exact disposable database was dropped. The catalog query found zero databases by that name. `CampusEventsDb` was untouched.

`git diff --check` passed. `dotnet build` completed with 0 warnings and 0 errors. All 67 existing tests passed, with 0 failures and 0 skips. The SQL Server catalog showed zero remaining suite databases.
