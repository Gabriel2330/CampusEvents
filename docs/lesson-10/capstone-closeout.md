# Capstone technical closeout

Reviewed against Lesson 10 v2.0.0, SRS v1.4.0 and the Capstone rubric v1.2.0. The delivered route is hybrid. Azure resources and SQL schema were prepared by an authorized operator, and GitHub Actions promotes the tested ZIP using OIDC. The other deployment approaches are compared in the [Lesson 10 exercises](exercises-and-delivery.md). Full automated provisioning and Codex Web execution were advanced paths, with no separate assignment recorded for this delivery.

## Technical checks

| Check | Status and evidence |
| --- | --- |
| Anonymous clone, restore, build and test | **Verified.** Cloned the public default branch without a credential helper. On `e729a247670f6daebc66abd8aa48f196f0023849`, restore and Release build succeeded with zero build warnings or errors, and 207 SQL Server and HTTP tests passed. |
| GitHub and repository hygiene | **Verified.** Repository public, `main` the default, strict `build-test-publish` required, force pushes and branch deletion disabled on `main`. Academic branches retained. Gitleaks found no matches across the Git refs scanned. Generated build output, database files, archives and test results are outside tracked files. |
| CI/CD, app settings and schema | **Verified.** CI runs relational tests and packages the tested commit. A failed assertion blocked publication, as recorded in [Lesson 09](../lesson-09/remote-ci.md). The [live release](live-release.md) links OIDC deployment, matching ZIP digests and TRX. Windows F1 hosts the app and SQL Basic is the only paid resource authorized by the instructor. Spending protection was `On`. The four migration IDs were rechecked, along with zero elevated memberships on synthetic dual-role accounts and removal of their temporary firewall access. |
| UC-001 to UC-008 and AC-012 | **Verified on Azure.** The first run exercised all eight cases, and the automatic redeploy retained identical app, test, tooling and workflow source. Rechecked the public catalog, migration history and the UC-006 split between foreign roster reads and mutations on the deployed URL. A restart preserved events and the Administrator session. [Hosted observations](live-release.md) |
| Hosted quality checks for AC-011 | **Verified within the sampled scope.** Edge 158 and Chrome 158 passed keyboard focus, input labels and no horizontal overflow on catalog, login and register at 320 and 1366 pixels. Five warmed requests per route took 150–159 ms for catalog and 143–154 ms for Details on the closeout connection and fixture data. HTTPS redirect returned 301, catalog returned 200 with HSTS, POST with no antiforgery token returned 400, and the error view exposed no stack or SQL details. OneDeploy completed successfully. The latest five startup log entries inspected were informational IIS entries. No production failure was induced. [Broader isolated quality evidence](../lesson-09/closeout.md) |
| Backup and recovery | **Procedure verified.** Azure reported local redundancy, seven-day PITR and no LTR. Restore rehearsal awaits authorization for an isolated Azure target. The active database remained untouched. [Recovery review](../Recovery-and-Incident-Response.md#azure-sql-basic-recovery-review) |
| Institutional controls | **Awaiting confirmation.** `America/Puerto_Rico` is the proposed course zone. Formal CR-005 document approval, recovery objectives, and institutional log and key custody decisions remain external. |

## Rubric checklist

| Rubric item | Points | Status |
| --- | ---: | --- |
| Solution, `.gitignore`, web source and migrations | 5 | Technical material complete in the public repository. |
| Tests and SRS traceability | 5 | Technical material complete. Test results, live observations and applicable institutional exceptions are linked from `RTM.MD`. |
| GitHub Actions CI | 5 | Verified with actual tests, a failure gate and passing recovery. |
| GitHub Actions CD | 5 | Verified with OIDC, checksum validation and live HTTPS smoke checks. |
| Incremental history, repository hygiene and README with setup, deployment and live URL | 5 | Technical material complete. |
| Demo shows clone, restore, build and test | 4 | Technical check passed. Record in the 5–7 minute demo. |
| Demo shows triggered CI and passing build and tests | 15 | Successful runs available. Record trigger and result. |
| Demo shows successful remote CD | 15 | Successful deployment available. Record the job and public app. |
| Demo shows UC-001 through UC-008 on deployed HTTPS URL | 16 | All eight have live evidence. Record each workflow using synthetic data. |
| Walkthrough of successful Registration | 9 | Record the browser POST through Identity, antiforgery, eligibility and capacity checks, Event lock, committed row and confirmation. |
| Walkthrough of rejected duplicate Registration | 8 | Record the refusal, database uniqueness defense and unchanged count. |
| Walkthrough of foreign Organizer requesting non-published Event Details | 8 | Record the 404 and explain why no details are returned. `Details` filters event status for the public route, and separate Organizer management actions enforce ownership. Show the actual code paths in the walkthrough. |
| Closed captions, audio, video, links and privacy | Required | Record the 10–15 minute walkthrough with visible webcam and personal explanation. Upload both videos as Public or Unlisted, correct and verify selectable closed captions, and test all links privately. Keep the Azure URL available for grading. |
| Concurrent last seat and safe unexpected-error bonus | +10 | Optional recording. Use isolated evidence for deliberate faults and concurrency. |
