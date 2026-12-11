# Lesson 10 exercises and Capstone delivery

## Deployment approaches

| Approach | Provision | Migrate | Deploy | Verify | Advantage | Limitation |
| --- | --- | --- | --- | --- | --- | --- |
| Manual | Operator in Azure Portal | Approved SQL operator | Operator uploads the tested ZIP | Operator checks the live app | Each operation is visible | Repeated releases require operator steps |
| Hybrid | Operator in Azure Portal | Approved SQL operator | GitHub Actions promotes the tested ZIP after CI | Pipeline smoke test and operator acceptance | The tested revision is tied to the release | Infrastructure and migrations still require operator coordination |
| Automated | Approved Bicep workflow | Separate approved migration job | GitHub Actions promotes after CI and schema verification | Pipeline checks and operator acceptance | Repeatable desired state and release gates | Requires provider validation, separate identities and recovery review |
| AI-assisted | Operator authorizes reviewed IaC written with agent assistance | Approved migration job | GitHub Actions runs reviewed changes | Operator verifies actual runs and live behavior | Agent can help diagnose failures and revise code | Generated changes require review and execution evidence |

Typing an Azure CLI command makes the operator responsible for executing that step. A pipeline executes declared steps and stops promotion when required dependencies fail. The [verified delivery path](live-release.md) is hybrid.

## Blocked release and infrastructure review

The [Lesson 09 failure and recovery runs](../lesson-09/remote-ci.md) show a failed test, retained TRX, skipped Release packaging and a passing recovery run. The current Azure deployment job depends on `ci`. In the advanced path, a separate approved migration job must also be a dependency of deployment. A deliberate migration failure belongs in an isolated catalog. That exercise has not been executed.

Three controls to review in the lesson's candidate Bicep and workflow are the Windows plan's `F1` SKU with `reserved: false`, the database's `useFreeLimit: true` and `freeLimitExhaustionBehavior: AutoPause`, and OIDC permission scoped to the job and its assigned resource. Review provider validation and `what-if` before apply. Stop on an omitted free-limit property, a paid SKU or an identity scoped beyond its job. This is a review of the reference design. There is no validated IaC deployment for CampusEvents.

## Recovery rehearsal checklist

1. Use the [live release inventory](live-release.md) to identify the preceding `ccb57ce` ZIP and inner SHA-256. Confirm it matches the recorded digest before reuse.
2. Check the deployed database and `__EFMigrationsHistory`. Have the migration owner verify that the previous binary is compatible with the current schema.
3. Confirm the approved backup or recovery point and the owner responsible for restoring it. Review the [Azure Basic restore limits and authorization](../Recovery-and-Incident-Response.md#azure-sql-basic-recovery-review) before creating a target.
4. Rehearse in an authorized isolated environment. Verify the catalog, authentication, a persisted registration and capacity. Record what ran and the result. Replacing the ZIP leaves the database schema unchanged.

Lesson 09 recorded local SQL outage and recovery. Cloud recovery remains unexecuted.

## Capstone recording and submission

- **Demo, 5–7 minutes.** Show clone, restore, build and test, a triggered successful CI run and a successful CD run. On the deployed HTTPS URL, demonstrate UC-001 through UC-008 using fictional accounts and events. Show search, categories and paging, authentication, registration and cancellation with capacity changes, Organizer ownership and roster, Administrator role and category management, and cross-owner oversight and cancellation.
- **Code walkthrough, 10–15 minutes.** Trace a successful registration through middleware, Identity, antiforgery, controller, transaction or Event lock and persistence. Trace duplicate rejection and show the count stays unchanged. Demonstrate an Organizer-only account requesting another Organizer's non-published Event, explain the owner predicate and HTTP 404, and show that no detail is disclosed. Use readable screen sharing and webcam picture-in-picture. Explain in your own words.
- Submit the public GitHub link and two public or unlisted YouTube links. Verify all links in a private browser window, clear audio and video, and a selectable corrected closed-caption track on each upload. Keep the deployed URL available throughout grading.
