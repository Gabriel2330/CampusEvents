# CEMS Release procedure

## Local build and package

Use .NET SDK 10.0.400 and a SQL Server instance authorized for disposable test catalogs. From the repository root in PowerShell:

```powershell
dotnet restore CampusEvents.slnx
dotnet build CampusEvents.slnx -c Release --no-restore
dotnet test CampusEvents.slnx -c Release --no-build --no-restore
dotnet publish src/CampusEvents/CampusEvents.csproj -c Release --no-build --no-restore -o artifacts/publish
Compress-Archive -Path artifacts/publish/* -DestinationPath artifacts/cems-release.zip -Force
Get-FileHash artifacts/cems-release.zip -Algorithm SHA256
```

Check each command's exit code before proceeding. Record the full source SHA and whether the working tree had changes, SDK, target framework, migration head, test counts, archive digest and reviewer. Local working-tree builds are candidates. The reusable CI workflow publishes the ZIP and sidecar only after the relational suite passes and retains TRX on failure.

## Controlled promotion

| Stage | Operator action | Evidence required |
| --- | --- | --- |
| Approve | Release owner confirms reviewed commit, package digest, approved host, reviewer and maintenance window. | Workflow URL, SHA, SHA-256, approval and target. |
| Preflight | DBA confirms database identity and migration history, previews migration SQL, checks Category canonicalization constraints and verifies recovery point. Hosting operator validates runtime identity, protected settings, key ring, time policy, TLS and trusted proxy. | Target identity, reviewed migration, scoped permissions, backup point and recovery owner. |
| Change | Deployment operator applies the reviewed migration with the deployment principal, verifies migration history and promotes the exact hashed artifact. | Before/after migration head, operator and artifact digest. |
| Verify | Operator checks startup and TLS, exercises UC-001–008 using approved test identities, checks state via a fresh session and observes the expected behavior across restart. | URL, actor/results, reference IDs, schema and persistence checks. |
| Respond | Stop on migration failure, incompatible schema, failed startup, authorization regression or unexpected data change. Confirm compatibility before restoring the prior binary. Escalate schema/data damage to the DBA using the recovery procedure. | Failure trigger, decision, operator, retained evidence and post-recovery checks. |

Approval, host, deployment workflow and live acceptance are pending. See [Production readiness](Production-Readiness.md) and [Recovery and incident response](Recovery-and-Incident-Response.md).

The current local candidate is recorded in the [final closeout evidence](lesson-09/closeout.md#assets-and-package). Local migration head `20261209162659_EnforceCategoryNameUniqueness`. The published binary passed loopback signup, sign-in, registration, cancellation, separate process restarts, static asset revalidation and an isolated SQL outage and recovery. The earlier package digest in the execution history refers to the prior candidate.
## Azure free-tier release gate

Verify the actual Windows F1 plan and HTTPS Only. The instructor approved one exception for this subscription after Azure rejected the free offer. Use one SQL Basic database in Spain Central with local backup redundancy and the Azure for Students spending limit enabled. Do not enable paid monitoring, extra backup retention or redundancy add-ons. The earlier free-offer `AutoPause` settings do not apply to Basic.

For the hybrid path, review an idempotent script for the tested commit. Confirm the target and recovery point, allow only the verified migration operator's IP temporarily, apply with the migration identity, and record the migration history. Remove the temporary firewall rule even after failure. Allow the Web App's current outbound addresses and verify its contained runtime user can do required DML and cannot alter schema. Store the runtime connection in App Service. Enable promotion only after the schema, permissions, host controls and approved bootstrap procedure are verified. Record the deployed commit, ZIP digest and live results.

With Windows `sqlcmd`, use encryption with certificate validation and `-I` to enable `QUOTED_IDENTIFIER` for the filtered Identity indexes. Supply credentials outside command arguments. A failed session may leave earlier migration transactions committed. Verify the history and target before rerunning the reviewed idempotent script. Use the manual identity-only workflow option to verify federation while the deployment switch is disabled.

### First production Administrator

After reviewing the target and migration history, an authorized operator on a temporarily allowlisted workstation runs `dotnet run --project tools/CampusEvents.Bootstrap -c Release -- <sql-host> <administrator-email>`. Supply `CEMS_BOOTSTRAP_CONNECTION` and `CEMS_BOOTSTRAP_PASSWORD` only to that operator process using private credentials. The tool requires TLS with certificate validation, the `cemsdb` catalog and the expected Azure SQL host. It uses Identity to create the roles and a new Administrator in a transaction, and refuses to promote an existing account or create another Administrator. The tool is outside the deployed web project. Clear the temporary inputs and firewall rule after execution. Keep the Administrator credential in operator custody.

The [Azure release record](lesson-10/live-release.md) shows the first accepted release, run, artifact digest and restart verification.
