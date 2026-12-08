# Lesson 04 — Trace the trust boundary

```mermaid
sequenceDiagram
    participant B as Browser (client)
    box CampusEvents server
        participant P as Routing and authorization
        participant C as Identity application cookie handler
        participant A as AccountController
        participant I as ASP.NET Core Identity and SQL Server store
        participant V as ParticipantController and Razor
    end

    B->>P: GET /Participant without an authentication cookie
    P->>C: Authenticate the request
    C-->>P: No authenticated principal
    P->>C: Challenge because the endpoint requires authentication
    C-->>B: 302 to /Account/Login?ReturnUrl=%2FParticipant

    B->>P: GET /Account/Login with ReturnUrl
    P->>A: AllowAnonymous permits the Login action
    A->>A: Keep ReturnUrl only if it is local
    A-->>B: 200 Login form with antiforgery token and hidden ReturnUrl

    B->>P: POST /Account/Login with email, password, token, and ReturnUrl
    P->>A: MVC verifies antiforgery and binds the login model
    A->>A: Check ModelState and normalize ReturnUrl
    A->>I: FindByEmailAsync and PasswordSignInAsync
    alt Identity rejects the credentials
        I-->>A: Sign-in did not succeed
        A-->>B: 200 Login form with Invalid login attempt
    else Identity accepts the credentials
        I->>C: Sign in the server-created principal
        C->>C: Protect the authentication ticket
        C-->>A: Add the application Set-Cookie header to the response
        A-->>B: 302 to the validated local /Participant with Set-Cookie
        B->>P: GET /Participant with the application cookie
        P->>C: Authenticate before evaluating authorization
        C->>C: Unprotect the ticket and validate the session
        C-->>P: Accepted authenticated principal
        P->>V: Authorize the request using that principal
        V-->>B: 200 Participant Area showing the current identity
    end
```

The POST in the diagram has a valid antiforgery token and a validly bound form. Missing antiforgery data can stop the request with HTTP 400 before the action runs. If successful login has no local return URL, the action redirects to Events. [AccountController](../../src/CampusEvents/Controllers/AccountController.cs) · [Login view](../../src/CampusEvents/Views/Account/Login.cshtml)

## Client input and server decisions

| Client-controlled input | Trusted server decision |
| --- | --- |
| HTTP method, requested path, and query string, including a directly entered `/Participant` URL | Routing selects the action. Authorization enforces its `[Authorize]` metadata before running it. |
| `ReturnUrl` in the query string or hidden form field | The server calls `Url.IsLocalUrl` and uses only an accepted local destination after sign-in. The destination still enforces its own authorization policy. |
| Submitted email and password | Identity finds the user in its store, checks the password against the stored hash, and decides whether sign-in succeeds. The submitted email is a lookup value until authentication succeeds. |
| Form antiforgery token and request cookies, including any claimed authentication cookie | The server validates antiforgery for the POST and checks the protected authentication ticket on subsequent requests. The accepted ticket establishes the principal used by authorization. |
| An arbitrary header such as `X-User-Id` | CampusEvents uses the Identity application cookie scheme. The caller's asserted user ID contributes no trusted principal. |

## What the request proves

- **Redirect versus authentication.** The first HTTP 302 sends the browser to the login form. The successful login response also redirects, but it carries the server-issued authentication cookie because Identity accepted the credentials. Navigation and sign-in are separate operations. [AccountController](../../src/CampusEvents/Controllers/AccountController.cs)
- **Cookie presence versus a validated ticket.** The browser can send a cookie with any value. The trusted input to authorization is the principal produced when the cookie handler can unprotect and accept the ticket. An invalid or expired ticket cannot satisfy the authenticated-user policy. Cookie protection is provided by ASP.NET Core Data Protection. [ASP.NET Core cookie authentication](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/cookie?view=aspnetcore-10.0)
- **Direct URL versus a menu link.** Both produce an HTTP request that must pass the same server policy. A hidden menu item changes the visible navigation. The access decision comes from `[Authorize]` on the controller. [ParticipantController](../../src/CampusEvents/Controllers/ParticipantController.cs) · [Shared layout](../../src/CampusEvents/Views/Shared/_Layout.cshtml)
- **Forged `X-User-Id`.** Sending the seeded administrator ID in this header still receives the anonymous challenge. Participant Area renders the identity from the authenticated principal, which comes from the accepted ticket. [Participant view](../../src/CampusEvents/Views/Participant/Index.cshtml) · [HTTP tests](../../tests/CampusEvents.Tests/AuthenticationHttpTests.cs)

## Requirement references

The exercise supplies the four IDs below. Their normative wording is unavailable in the repository and was not included with the exercise. This cross-reference suggests evidence to review with each ID. Individual mappings and compliance remain subject to checking the original Lesson 04 requirements.

| Reference | Evidence to compare with the original requirement |
| --- | --- |
| `FR-ACC-003` | Login GET and POST, Identity credential validation, the generic invalid-login message, and authentication established by successful sign-in. |
| `FR-ACC-006` | Participant Area's authenticated-user policy and the anonymous challenge on the real `/Participant` URL. |
| `FR-ACC-007` | Local return to the requested page after login and restoration of the challenge after POST Logout. |
| `BR-AUT-004` | Authorization based on the server-authenticated principal, including rejection of a client-asserted `X-User-Id`. |

## Verification against CampusEvents

- [Program.cs](../../src/CampusEvents/Program.cs) registers Identity with EF Core, identifies the Login and AccessDenied cookie paths, and runs routing, authentication, and authorization in that order. [ParticipantController](../../src/CampusEvents/Controllers/ParticipantController.cs) applies `[Authorize]` without requiring an elevated role.
- `Participant_RegisteredUserReturnsAfterLoginAndIsChallengedAfterLogout` follows the challenge, reads the hidden return URL and antiforgery token, signs in, checks the identity in the protected view, then verifies a fresh challenge after logout. `Participant_AnonymousRequestIsChallengedEvenWithForgedUserId` checks direct anonymous access both with and without the header. `Participant_SeededIdentityCanOpenAreaAndSeeOwnName` checks the Organizer and Administrator paths. [HTTP tests](../../tests/CampusEvents.Tests/AuthenticationHttpTests.cs)
- The existing HTTP cases also cover incorrect credentials, missing antiforgery, and local and external return URLs. The successful authenticated GET and renewed challenge after logout verify cookie behavior end to end. Ticket integrity and expiration are framework behavior described in the diagram. The current tests do not submit a tampered or expired ticket. [HTTP test report](authentication-tests.md) · [Edge verification](browser-verification.md#participant-area-follow-up)

The filtered `dotnet test --filter FullyQualifiedName~AuthenticationHttpTests` run reported **24 passed, 0 failed, and 0 skipped** against isolated SQL Server. The catalog check found zero remaining test databases with the suite's `CemsL02Test_` prefix.
