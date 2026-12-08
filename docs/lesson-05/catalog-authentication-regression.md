# Lesson 05 — Catalog and authentication regression

This evidence comes from the same [Edge and isolated SQL Server run](manual-verification.md), using the real published application. The browser signed out of the Organizer session before checking the public catalog. The fixture had 58 visible events at that point, including 52 Academic events at Regression Library.

## Public catalog

| Browser action | Observed response |
| --- | --- |
| Open Events anonymously | HTTP 200, 10 cards, range 1–10 of 58. |
| Search by partial title `Regression Research Methods` | HTTP 200, one result. Opening Details for the matching seminar also returned 200. |
| Search by location `Regression Student Center` | HTTP 200, one result, Regression Networking Lunch. |
| Select Career with an empty search | HTTP 200, three results. |
| Search `Regression Library` and select Academic | HTTP 200, range 1–10 of 52 with size 10. |
| Follow **Next**, **Last**, **Previous**, and **First** at size 10 | All returned HTTP 200. The ranges were 11–20, 51–52, 41–50, and 1–10 of 52, respectively. Each rendered link preserved the search, category and page size. |
| Switch to size 25, then follow **Next** | HTTP 200 on both requests. The ranges were 1–25 and 26–50 of 52, with 25 cards on each page. |
| Switch to size 50, then follow **Next** | HTTP 200 on both requests. The ranges were 1–50 and 51–52 of 52, with 50 and 2 cards respectively. |
| Search the edited draft by title while anonymous | The catalog returned the empty-state message and zero cards. SQL Server had already confirmed that the edited row still had Draft status. |

## Authentication and authorization

| Browser action | Observed response |
| --- | --- |
| Open Create anonymously | The application challenged with HTTP 302 to Login. The rendered `ReturnUrl` was `/Events/Create`. Organizer login returned to Create and showed the Organizer identity. |
| Register a fresh participant | The POST redirected to Events and displayed “Account created. Sign in to continue.” The navigation remained anonymous. |
| Request Participant Area, then sign in | An anonymous request redirected to Login with `ReturnUrl=/Participant`. Login returned to Participant Area, displayed the registered identity, and showed no elevated-role indicator. |
| Request Manage as a participant | The real route redirected to AccessDenied, whose response was HTTP 403. |
| Sign in as Administrator | The local return to Participant Area succeeded. The Administrator identity appeared, and Manage redirected to AccessDenied with final HTTP 403 because the account lacked Organizer. |
| Log out | The request trace recorded a POST followed by a 302 to Events for Organizer, Participant, and Administrator. Anonymous Register and Login links were restored. A new request to Participant Area after participant logout prompted Login again. |

No test-only authorization probes were used in this browser run. The 94 automated cases and coverage audit are recorded in the [automated verification report](automated-verification.md).
