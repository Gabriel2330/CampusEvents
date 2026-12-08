# Lesson 04 — Authentication and authorization tests

## Endpoint review and test setup

`EventsController.Index` and `Details` are public. `AccountController` requires authentication for Logout and AccessDenied. Register and Login allow anonymous access. The application currently has no actions restricted to `Administrator` or `Organizer`. Two probe actions in the test assembly apply the respective role requirements. The fixture adds that assembly only to its own MVC host. The probes have no production routes or navigation links.

[AuthenticationHttpTests](../../tests/CampusEvents.Tests/AuthenticationHttpTests.cs) uses the real MVC pipeline, Razor views, Identity stores, cookie authentication, and antiforgery middleware. The fixture starts in `Testing` with a migrated, disposable SQL Server Express database and a fixed clock for the event catalog. It explicitly runs the catalog and Identity seeders with in-memory configuration and randomly generated passwords. Each client has an independent cookie container and automatic redirects disabled so tests can inspect the response that initiated a redirect.

## Coverage

| Area | Checks |
| --- | --- |
| Registration | A valid request creates one account with a working password and no role memberships. It redirects to Events without signing in. The success message appears once. A case-insensitive duplicate email renders Identity's validation error and leaves one matching account. |
| Password validation | The form reports violations of minimum length, uppercase, lowercase, and digit requirements. Mismatched confirmation renders a validation error. None of these requests creates an account. |
| Login | An existing account with a wrong password and an unknown account display the same error. Valid credentials yield a session. A local URL survives form rendering and is used after sign-in. Absolute and protocol-relative external URLs are removed from the form and crafted POST values fall back to Events. |
| Logout and antiforgery | GET does not execute Logout. Register and Login return 400 without a token. An authenticated POST to Logout without a token returns 400 and preserves the session. A valid POST ends the session and access to a protected page challenges again. |
| Anonymous access | Events and a published Details page return 200. AccessDenied and the administrator probe redirect anonymous requests to Login and preserve the challenged path in `ReturnUrl`. |
| Role enforcement | The administrator and organizer can each reach their own probe and are denied access to the other. A registered participant is denied access to both. The cookie handler redirects to AccessDenied, and that page renders with HTTP 403. |
| Navigation | Anonymous users see Register and Login. Authenticated users see their identity and a POST Logout form. The role indicator reflects the current elevated role, and the participant has neither elevated indicator. |

## Regression found during verification

The initial run reported 60 passed and 2 failed. The two errors were in the GET rendering checks for external return URLs. Although the controller cleared the model property, Razor's input Tag Helper used the attempted value in `ModelState`, so the hidden input still contained the external URL. Login now clears the invalid attempted value as well as the model property. The POST path applies the same local-URL check before any successful login redirect.

## Final verification

`git diff --check` passed. `dotnet build` completed with 0 warnings and 0 errors. `dotnet test` reported **62 passed, 0 failed, and 0 skipped**, including all 43 existing tests and 19 new HTTP cases. A read-only SQL Server catalog query found zero remaining databases with the suite's `CemsL02Test_` prefix. `CampusEventsDb` was untouched.

## Participant Area

Five additional cases exercise the application's real `/Participant` route. Anonymous requests receive a redirect to Login with `ReturnUrl=/Participant`, including a request that sends the seeded administrator ID in a forged `X-User-Id` header. The registered-user test follows the challenge, reads the hidden return URL and antiforgery token from the Login form, signs in, and returns to Participant Area. It verifies the identity displayed in the page and posts Logout with a token. The next request is challenged again. The organizer and administrator tests verify that each can open the same page and see its own identity. The navigation link is present for authenticated users and absent for anonymous visitors. The Organizer role probe remains exclusive to the test host.

The full run after adding Participant Area reported **67 passed, 0 failed, and 0 skipped**. The build completed with 0 warnings and 0 errors. SQL Server reported zero remaining suite databases.

A separate [Microsoft Edge verification](browser-verification.md#participant-area-follow-up) repeated the real Participant route's anonymous challenge, return after login, identity display, and POST logout for all three account types. It also checked the public catalog and added visual and keyboard evidence at 1366 px and 320 px. The forged-header case remains covered by the permanent HTTP suite.
