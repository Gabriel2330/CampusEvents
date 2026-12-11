# Azure release and acceptance

On December 11, 2026, [CEMS Azure Deploy](https://github.com/Gabriel2330/CampusEvents/actions/runs/48712373203) built, tested and deployed commit `ccb57ce44b713e0559697821529efc187d9d5f86` to the [public HTTPS catalog](https://campusevents-g2330.azurewebsites.net/Events). OIDC authenticated the scoped managed identity, and the workflow verified the ZIP before promotion. The downloaded inner ZIP matched SHA-256 `29655359e926d20f9605f242c520e2d8d55a9b52fca81d87e0df86f39549d941`. The corresponding TRX records 207 passed and zero failed.

The hosted release uses Windows Free F1 and one instructor-approved Azure SQL Basic database in Spain Central. The database history ends at `20261209162659_EnforceCategoryNameUniqueness`. The application runs in Production with `America/Puerto_Rico` as the proposed course zone, pending institutional confirmation. The Administrator was created through the operator-only ASP.NET Core Identity command. The temporary bootstrap firewall rule was removed.

| Use case | Observed result on Azure |
| --- | --- |
| UC-001 | Visitor browsed the public catalog, searched and filtered by Category, navigated both pages at size 10, and saw all 11 matching results at sizes 25 and 50. Event Details showed the expected location and initial availability. |
| UC-002 | Synthetic Participant registration, sign-in, protected page access, sign-out and an anonymous redirect to login passed. |
| UC-003 | Registration reduced remaining capacity from 3 to 2. Resubmitting returned the duplicate message and kept the count at 1. |
| UC-004 | My Registrations showed the Event, cancellation restored capacity to 3, and a fresh roster read reported zero current registrations. |
| UC-005 | Organizer created and edited a draft, published an Event, cancelled an eligible Published Event and deleted a disposable draft. Another Organizer received HTTP 404 for the edit route. |
| UC-006 | The owner saw the synthetic participant and counts. A foreign Organizer received HTTP 404. An Administrator-only session was denied on the Organizer route. During closeout the same synthetic Organizer received 404 alone and 200 for the foreign roster with both roles. The dual-role actor still received 404 for Organizer edit and cancellation. Both temporary roles were removed, and a fresh login was denied. |
| UC-007 | Administrator granted and removed Organizer access and created, renamed and deleted a disposable Category. |
| UC-008 | Organizer access to oversight was denied. Administrator saw the cross-owner list and cancelled an eligible Event with page size retained. The original Organizer still saw the Cancelled Event in management. |

The acceptance run used synthetic marker `250913bd` and normal application forms with antiforgery. After an App Service restart, the same Administrator session could still view the persisted Event, and the public catalog returned the fixture Events. The [automatic redeploy](https://github.com/Gabriel2330/CampusEvents/actions/runs/48714023184) on documentation commit `e729a247670f6daebc66abd8aa48f196f0023849` preserved the app and workflow source and served the persisted catalog. Its downloaded ZIP matched SHA-256 `a4e370b7ead26474ad749822a6d4148b8b156699d82674c1409dfe2db5f832fa` and its TRX recorded 207 passing tests. The [closeout checklist](capstone-closeout.md) records the additional hosted checks and remaining approvals.

[Public catalog screenshot with synthetic data](evidence/public-catalog.png)
