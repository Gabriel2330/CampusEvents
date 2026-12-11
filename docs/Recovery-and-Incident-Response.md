# CEMS recovery and incident response

## SQL outage or migration mismatch

The application operator records the UTC time, request reference, artifact digest and affected workflow. Check process health, public catalog response, expected SQL destination and access-controlled diagnostics. The DBA checks connection availability and `__EFMigrationsHistory` using a scoped identity. Limit diagnostic queries to the expected destination and retain references rather than exception contents in shared evidence.

If recovery requires a restore, the DBA identifies the last usable backup and log chain, validates the media and key access, and restores to a separately named authorized catalog. Verify the restore point, Event records, current registrations and counts, Identity users and role memberships, Category references and migration history. Compare samples against the agreed recovery point. Obtain the operator's recovery decision before redirecting traffic. RPO and RTO require institutional approval. An earlier binary can address a compatible application regression. A restore or point-in-time recovery is needed when data must be recovered.

### Azure SQL Basic recovery review

On December 11, 2026, Azure reported `cemsdb` online in Spain Central with local backup redundancy, seven days of point-in-time retention, earliest available restore point `2026-12-11T04:36:54Z`, and no configured long-term retention. The earliest point advances with the retention window.

For an incident, pause application promotion, identify the last clean UTC point within the actual retention window, and review the cost and target with the DBA. After separate authorization, use Azure SQL Point-in-time restore on the same logical server with a new isolated database name. Keep `cemsdb` and its connection settings intact while validating the restored schema, Identity roles, Event and Registration data and counts. Authorize a cutover separately. For a binary regression, verify the previous ZIP's SHA-256 and schema compatibility before deploying it. Replacing a ZIP leaves the SQL schema and data in place.

The backup policy and available window were verified. An Azure restore was not executed because it creates a separate potentially billable database. The isolated SQL outage/recovery rehearsal remains in [Lesson 09](lesson-09/closeout.md). Formal recovery objectives need institutional approval. [Microsoft restore procedure](https://learn.microsoft.com/en-us/azure/azure-sql/database/recovery-using-backups?view=azuresql) · [Backup limitations](https://learn.microsoft.com/en-us/azure/azure-sql/database/automated-backups-overview?view=azuresql)

## Compromised Administrator exercise

This timeline is a tabletop script with proposed responsibilities. Institutional named contacts, approvals and retention decisions are pending.

| Relative time | Responsible role | Decision and evidence |
| --- | --- | --- |
| T+0 | Application operator | Link the self-grant and foreign roster access by UTC time, actor, target, outcome and trace ID. Restrict the evidence location. |
| T+5 | Identity/security authority | Confirm the acting account and disable or restrict it. Remove suspect memberships and invalidate sessions as approved. Check fresh and previously issued sessions to establish containment. |
| T+10 | DBA and host operator | Preserve the relevant restricted metadata and review other grants while verifying whether the SQL or key perimeter was reached. Rotate credentials or keys according to the confirmed exposure and authorized incident decision. |
| T+15 | Data/privacy owner | Assess who could have accessed which data and decide authorized disclosure, notification and retention. Use fictional records for reproduction. |
| Recovery | Security authority and operator | Provision independently approved access, confirm that an ordinary Organizer receives a safe denial on a foreign roster and that permitted reads still work. Review grants, sessions, logs and escalation decisions. |

The existing role composition permits a fresh cookie with both roles to read a foreign roster. A self-grant guard would cover the acting account, while an external approval authority can govern alternate accounts and reset/provisioning powers. Independence requires restricting who controls approvers, role storage, deployment and emergency recovery. Additional privilege workflows require authorization and requirements of their own.

Local technical rehearsal on 2026-12-09. In an isolated catalog, the Administrator-only request redirected to Access Denied, self-grant succeeded, a fresh dual-role session read the foreign roster, and a fresh session after removal was denied again. The structured evidence recorded the trusted actor, target, action and result. This exercise confirms the application portion of the timeline. Institutional attendees, existing-session containment decisions and notification approvals remain pending.
