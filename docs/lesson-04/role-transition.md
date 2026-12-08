# Lesson 04 — Independently test a role transition

`OrganizerRoleTransition_TakesEffectAfterSigningInAgain` is a standalone xUnit `[Fact]` in [AuthenticationHttpTests.cs](../../tests/CampusEvents.Tests/AuthenticationHttpTests.cs). It registers a new user through the real account action with a disposable password. The MVC fixture uses a migrated, disposable SQL Server Express database and disables automatic redirects. The Organizer probe at `/__tests/authorization/organizer` is registered only by the test host. Role membership is changed through scoped Identity managers inside the test.

## Expected and observed results

| Step | Expected | Observed |
| --- | --- | --- |
| Register and sign in | A new account with no roles can open the real `/Participant`. | The first login redirected to `/Participant`. A GET returned **200** and displayed the new user's identity. Identity returned an empty role list before assignment. |
| Request the Organizer probe before assignment | The authenticated participant is denied the Organizer policy. | The probe returned **302** to AccessDenied. Following the redirect explicitly returned **403**. |
| Assign Organizer | `RoleManager` resolves the existing Organizer role, and `UserManager` persists that membership. | The lookup found Organizer, `AddToRoleAsync` succeeded, and the user's role list contained only Organizer. |
| Request the probe with the original session | The existing principal still lacks the Organizer claim. | The probe returned **302**, followed by **403** at AccessDenied. `/Participant` still returned **200** without the Organizer indicator. |
| Close the session | A token-protected Logout ends the session and the protected page challenges again. | Logout returned **302** to Events. `GET /Participant` returned **302** to Login with `ReturnUrl=/Participant`. |
| Sign in again | The refreshed principal permits both the authenticated page and the Organizer probe. | Login redirected to `/Participant`. The page returned **200**, displayed the same identity and the Organizer indicator, and the probe returned **200**. |

## Why the session is renewed

The database membership and the role claims carried by the current cookie can differ. The first login issues a principal before the Organizer role is assigned. Saving the new membership does not immediately replace the ticket held by that client. In the test, the old session remained authenticated and continued to fail the Organizer policy. Logout followed by Login creates a fresh principal using the current role memberships, so the new role is available immediately. Identity can also regenerate the principal through periodic security-stamp validation. The test verifies immediate renewal by signing in again and does not depend on a timed refresh. [ASP.NET Core Identity configuration](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0#isecuritystampvalidator-and-signout-everywhere)

## Requirement references

The exercise supplied the identifiers below. The original wording is unavailable in the repository, so these evidence links are provisional.

- `BR-AUT-003` — The test separates access for an authenticated participant from access that requires the Organizer role.
- `BR-AUT-004` — The server used the authenticated principal's role claims. The old principal was denied, and the refreshed principal succeeded after a server-side assignment.
- `NFR-SEC-001` — A request without the required role was denied. The account acquired access only after the role entered the server-issued principal.

## Discovery and execution

`dotnet test --no-build --list-tests --filter FullyQualifiedName~OrganizerRoleTransition_TakesEffectAfterSigningInAgain` listed the standalone test by name. The filtered execution passed that one test. `git diff --check` passed, and `dotnet build` completed with 0 warnings and 0 errors. The full `dotnet test` run reported **68 passed, 0 failed, and 0 skipped**, including all 67 previous tests. SQL Server reported zero remaining suite databases.
