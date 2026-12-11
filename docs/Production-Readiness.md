# CEMS production readiness

## Configuration and custody

| Control | Local source or behavior | Production owner and outstanding decision |
| --- | --- | --- |
| SQL connection | `ConnectionStrings:DefaultConnection` from protected local configuration. Fixtures use `CEMS_TEST_SQLSERVER` and create disposable catalogs. | Hosting operator and DBA select encrypted connection, exact destination and runtime principal. |
| Seed accounts | `SeedAccounts:Organizer:*` and `SeedAccounts:Administrator:*` are Development-only user secrets. | Identity authority provisions approved accounts through the controlled production process. |
| Environment and schedule | `ASPNETCORE_ENVIRONMENT` selects middleware. `Scheduling:TimeZoneId` selects a validated zone, required in Production. | Course authority approves the zone and ambiguous/nonexistent local time policy. Existing `datetime2` values represent wall-clock time. Blocked by policy. |
| Session and proxy | Identity application cookie uses HttpOnly, SameSite=Lax and Secure in Production. Non-Development enables HSTS. | Host security owner approves expiry/renewal, trusted forwarding, public TLS and response headers, service identity, persistent encrypted Data Protection key ring, sharing, backup and rotation. |
| HTTP and account logs | Method, status, duration and the MVC controller/action derived from endpoint metadata. Unknown and non-MVC routes are unclassified. Raw paths and route parameter values are excluded. CEMS security events record UTC, trusted actor, action, target, result and trace. | Host operator and privacy owner approve sink, restricted access and retention, including any proxy or platform access logs. |

## Authorities

| Authority | CEMS rights and responsibilities |
| --- | --- |
| Runtime SQL principal | Scoped application table access for Identity, Event/Category reads and writes, and Registration workloads. Verify actual requests and denial of schema changes in an isolated catalog. |
| Migration principal | Applies reviewed schema and migration-history changes from the deployment path. |
| DBA | Provisions principals, administers the instance and owns backup and restore privileges. |
| Identity/security authority | Governs privileged assignments, session containment, credential rotation and approved provisioning. |
| Data/privacy owner | Governs participant-data access, retention, evidence disclosure and incident communication. |

CEMS Administrator and Organizer are application privileges. Approval for role governance, including independence from provisioning and credential reset, remains with the identity/security authority.

## Data inventory

| Data | Purpose and authorized audience | Exposure surfaces and custody |
| --- | --- | --- |
| Display names and email | Own account, authorized Organizer roster, Administrator user management | Identity tables, Razor responses, backups. Privacy owner approves retention and exports. |
| Password hashes, keys and session tickets | Identity verification and session integrity | SQL, protected key store and browser cookies. Restricted to designated custodians. |
| Organizer ID and role membership | Ownership and access decisions | SQL, authorization claims and scoped operational metadata. Identity authority governs grants. |
| Registration user/Event/time | Own list, capacity and authorized roster | SQL, private views and backups. Retention and disclosure require the privacy owner's decision. |
| Audit metadata and diagnostics | Correlation, privilege review and outage investigation | Restricted sink with access and retention set by operator and privacy owner. Keep shared evidence synthetic. |

## Operational status

| Control | Status and next action |
| --- | --- |
| OPS-ACCOUNT | Endpoint policy uses five requests per 60 seconds per action and remote IP with no queue. Identity uses five failed attempts and a five-minute lockout. Production threshold, NAT fairness and aggregate enforcement remain pending. |
| OPS-HTTP-LOG | Local evidence and redaction checks are tracked in [Project traceability](Project1-Traceability.md). Host sink and retention remain pending. |
| OPS-PRIV | Local database-user rehearsal verified Identity signup and sign-in, Category create/edit/delete and Registration. Schema creation returned SQL 262. Verify the complete runtime and migration grants under the approved host identities before promotion. |
| OPS-SECRETS | Host secret store, trusted proxies, key custody, restart continuity and zone/DST policy pending. |
| OPS-DATA | Exposure inventory recorded. Approve retention, evidence access and review of privileged grants. |
| OPS-SUPPLY | The dated restore, advisory review and SHA-256 candidate are recorded in [Project traceability](Project1-Traceability.md). Repeat the audit for the reviewed CI revision before promotion. |
| OPS-RECOVERY | Isolated SQL outage and recovery rehearsed against published Release. [Recovery procedure](Recovery-and-Incident-Response.md) available. DBA and institutional owners must confirm backup/restore access, RPO/RTO and privacy decisions. |

Production promotion awaits the host, operator approvals, deployment procedure and live evidence.

## Lesson 10 - Azure deployment status

- Azure CLI installed successfully.
- University account authenticated successfully.
- Azure CLI confirmed that Azure for Students is enabled.
- Azure deployment workflow merged into the main branch.
- The subscription's allowed deployment regions are Spain Central, Brazil South, North Central US, West US 2, and Canada Central. Spain Central has a Windows Free F1 plan and a .NET 10 Web App with HTTPS Only. The Web App has not received CampusEvents.
- Azure returned `ProvisioningDisabled` for the free SQL offer. The instructor approved using student credit for a single Azure SQL Basic database. In Spain Central the public rate was USD 0.161 per day (about USD 4.90 per average month). `cemsdb` is online on Basic with local backup redundancy. The subscription spending limit was confirmed `On`. Basic is billed provisioned capacity and has no free-quota auto-pause.
- All four EF Core 10.0.13 migrations are present, ending in `20261209162659_EnforceCategoryNameUniqueness`. The runtime account passed table-level DML grant and no-DDL permission probes. The temporary operator firewall rule was removed. The Web App has explicit outbound-address rules.
- The GitHub identity has Website Contributor on this Web App, with federation restricted to the immutable `main` subject. The Actions variables and identifiers are configured. Keep the deployment switch disabled until the production prerequisites are verified.
- Live deployment, smoke testing, and production verification remain pending.

Deployment status: PARTIAL. Production uses the proposed `America/Puerto_Rico` application zone. The SRS specifies one course-environment zone and does not name one. Institutional confirmation remains pending. The authorized Administrator bootstrap uses the operator-only Identity command documented in the [SOP](Operations-SOP.md). Live acceptance remains open. The unused Brazil South Linux F1 plan has no sites and is outside the active hosting path.
