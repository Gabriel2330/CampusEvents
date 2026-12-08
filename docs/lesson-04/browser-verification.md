# Lesson 04 — Microsoft Edge verification

## Environment and database isolation

On December 8, 2026, Microsoft Edge **158.0.4370.61** ran headless against a freshly published copy of CampusEvents at `http://127.0.0.1:50844`. The browser used a disposable profile. EF Core applied `InitialCreate` and `AddIdentityAuthentication` to an empty SQL Server Express database. Before the application process started, `SELECT DB_NAME()` returned the exact configured catalog, `CemsL04Edge_45514b3aa50046038528980f7be5b736`. The published application ran in Development and performed its normal catalog and Identity seeding. Random passwords were supplied only through the verification process environment.

## Observed flows on the published application

| Scenario | Observed result |
| --- | --- |
| Anonymous browsing | Events and the linked public Details page for Library Research Night both returned HTTP 200. The navigation showed Register and Login. |
| New account and confirmation | Register sent a POST and returned to Events via HTTP 302. Events displayed “Account created. Sign in to continue.” once. The navigation remained anonymous until login. |
| Duplicate email | Repeating registration with the same email rendered the registration page with Identity's “is already taken” error. |
| Password validation | A seven-character password, a password without uppercase letters, and a mismatched confirmation showed their respective validation errors on Register. The password inputs rendered with `type=password`. |
| Invalid login | A wrong password returned the Login view with “Invalid login attempt.” The navigation remained anonymous. |
| Registered user and local return URL | Login preserved `/Events?page=2` in the hidden field and navigated to that URL after the POST. The authenticated navigation showed the participant identity and Logout, with neither elevated role label. |
| Organizer and external return URL | Login cleared an absolute external URL from the hidden field. Submitting that external URL explicitly still returned to `/Events`. The navigation showed the Organizer identity and its role label. |
| Administrator | Submitting the Login form with Enter signed in the seeded administrator. The mobile menu displayed the Administrator identity, its role label, and Logout. |
| Logout | The network trace recorded `POST /Account/Logout` and HTTP 302 to Events for each of the three signed-in identities. The resulting navigation again showed Register and Login. |
| AccessDenied | An authenticated GET to the real `/Account/AccessDenied` returned **HTTP 403** and displayed the Access denied heading and Return to Events link. |

## Responsive layout and keyboard

Screenshots and document-width checks covered 1366 px and 320 px. At 1366 px, the register form was readable and the horizontal navigation displayed its links. At 320 px, the registration and login fields stacked, the password guidance wrapped, and the desktop links collapsed behind Menu. The expanded authenticated menu fit the identity, role label, and Logout without horizontal overflow.

On the 320 px Login view, Tab reached Menu and Enter opened it. Tab then reached Home. Escape closed the menu and restored focus to Menu. Subsequent Tab presses moved through Email, Password, and Sign in. The Email input showed a visible focus outline in the capture. Enter submitted Login successfully. Screenshots were inspected outside the repository.

## Published routes and test-only routes

The browser exercised the published application and rendered its real Views and navigation. The authenticated 403 was a direct request to AccessDenied. The published application has no actions restricted to Administrator or Organizer. The role-policy probes used by the [automated HTTP tests](authentication-tests.md) are registered only in the test host. A browser fetch to `/__tests/authorization/administrator` on the published application returned HTTP 404, confirming that the probe was absent.

The first run completed the application flows but the final probe check used a top-level navigation. Edge reported a network navigation error for the empty 404 response. The rerun used a browser fetch for that final check and verified the status directly. Each application process was stopped before dropping its verification database by exact name. The SQL Server catalog confirmed that neither database remained. `CampusEventsDb` was untouched.

## Participant Area follow-up

Microsoft Edge **158.0.4370.61** ran headless against a fresh publish of `lesson-04` at `http://127.0.0.1:50846`. Before startup, `SELECT DB_NAME()` confirmed the configured disposable database, `CemsL04Participant_2ffb4879b7e9475b9e3e825116808b9e`. The published app ran in Development with temporary passwords supplied to the verification processes.

| Check | Observed result |
| --- | --- |
| Anonymous access | `GET /Participant` returned 302 to Login with `ReturnUrl=/Participant`. Login rendered the same value in its hidden field. The anonymous navigation did not show Participant Area. |
| Login and return | The newly registered participant, seeded Organizer, and seeded Administrator each signed in from the challenge and returned to `/Participant` with HTTP 200. The page showed the Participant Area title and heading, the current account in bold after “Signed in as,” and the protected-page message. The authenticated menu included the Participant Area link. |
| Logout | Each identity logged out via POST and received a 302 to Events. Subsequent requests to `/Participant` redirected to Login again. |
| Public catalog | The anonymous Events route and linked Library Research Night details returned 200 before and after the account flows. The ordered catalog links matched across the two checks. |

Inspected screenshots showed a horizontal authenticated menu at 1366 px and a wrapped, expandable menu at 320 px without horizontal overflow. On mobile, keyboard navigation reached Menu and opened it with Enter. Tab moved through Home, Events, and Privacy to Participant Area. The link had a visible focus outline. Enter opened the protected page with HTTP 200 and the Administrator identity still displayed.

These checks exercised the real Participant route. The role-only Organizer and Administrator probes remain exclusive to automated tests. The application process was stopped and the exact disposable database was dropped. A catalog query found zero databases with that exact name. `CampusEventsDb` was untouched.
