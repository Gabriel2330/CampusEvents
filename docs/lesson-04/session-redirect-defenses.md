# Lesson 04 — Evaluate session and redirect defenses

## Setup

A one-off capture test in a temporary copy of `lesson-04` reused the existing [authentication HTTP fixture](../../tests/CampusEvents.Tests/AuthenticationHttpTests.cs). The fixture applied the migrations to a disposable SQL Server Express database and seeded the Organizer account with a randomly generated password. The MVC test host used the real Identity stores, account actions, cookies, and antiforgery middleware.

Each scenario used a fresh client with `AllowAutoRedirect = false` and its own cookie container. Both login requests supplied valid credentials and a form antiforgery token. For each logout scenario, a separate login first established an authenticated session and a GET to the real `/Participant` rendered the Logout form. The valid logout included the form token. The missing-token request kept the client's cookies and omitted the form token. The protected GET after each POST used the same client, without following the POST redirect. A 200 response with the expected identity established that the session could access the page.

## Request and response matrix

| Request | Immediate HTTP response | POST response `Location` | Authentication after POST | Subsequent `GET /Participant` |
| --- | --- | --- | --- | --- |
| `POST /Account/Login` with `ReturnUrl=/Participant` | 302 Found | `/Participant` | Authenticated | 200 OK, rendered the organizer's identity. |
| `POST /Account/Login` with `ReturnUrl=https://example.test/away` | 302 Found | `/Events` | Authenticated | 200 OK, rendered the organizer's identity. |
| `POST /Account/Logout` with a valid antiforgery token | 302 Found | `/Events` | Anonymous | 302 Found, `Location: https://localhost/Account/Login?ReturnUrl=%2FParticipant`. |
| `POST /Account/Logout` without the form antiforgery token | 400 Bad Request | Absent | Still authenticated | 200 OK, rendered the same organizer identity. |

The external destination was rejected while the valid credentials still established a session. The server issued only a local redirect. The missing token caused MVC to reject the logout request before the action could call `SignOutAsync`. The protected follow-up confirmed that the existing session remained active. [AccountController](../../src/CampusEvents/Controllers/AccountController.cs) · [ParticipantController](../../src/CampusEvents/Controllers/ParticipantController.cs)

## Requirement references

The exercise supplied the IDs below. The original wording is unavailable in the repository, so the proposed links identify evidence to compare against the handout.

- `FR-ACC-005` — Token-protected POST Logout ended the session and restored the Login challenge on Participant Area.
- `FR-ACC-007` — A local return URL was honored after sign-in, and an external return URL fell back to Events.
- `NFR-SEC-003` — A client-controlled external URL produced no external redirect, and an unverified Logout POST could not end the session.

## Verification and cleanup

The capture test passed all four checks. `git diff --check` passed. `dotnet build` completed with 0 warnings and 0 errors, and `dotnet test` reported all 67 existing tests passed with 0 failures and 0 skips. The fixtures removed only the databases they created. A read-only catalog query found zero remaining databases with the suite's `CemsL02Test_` prefix. `CampusEventsDb` was untouched.
