# Lesson 09 guided exercises

## Authorization regression

The disposable source-copy exercise removed the ownership condition from the Organizer roster query. That change reproduced an unexpected HTTP 200 for an authenticated Organizer requesting a foreign Event. The focused test failed with expected 404 and actual 200. Restoring the predicate made the same test pass. The original exercise TRX is under the ignored `artifacts/auth-regression-*/results` directory.

Minimal correction relative to the intentionally defective copy:

```diff
-    .Where(campusEvent => campusEvent.Id == id)
+    .Where(campusEvent => campusEvent.Id == id &&
+        (campusEvent.OrganizerId == organizer.Id || isAdministrator))
```

The Organizer role gate precedes the owner-or-Administrator check. The projection reads roster data only after that resource filter. The dual-role technical rehearsal demonstrates the allowed read and the focused denial check verifies the registration row remains. The separate CR-005 matrix verifies that Organizer write routes reject a dual-role actor targeting another owner. The verified Administrator cancellation preserves the owner, other Event fields and participant rows.

## Redacted support ticket

**Subject:** Organizer roster request refused for a foreign Event. **Environment:** isolated SQL/HTTP fixture with synthetic users. **Expected:** 404 at the resource boundary with unchanged registrations. **Observed:** HTTP 404, Event 1, Organizer-only, trace `0HNQM62THU4I6`, fixed fixture time `2026-04-15T16:00:00Z`. A persisted synthetic row was preserved. Personal identifiers and contact information are omitted from this shared ticket.

1. Seed two different owners and one fictional registration in the target Event. Sign in as Organizer-only and attempt `GET /Events/Registrations/{eventId}` using the other owner's fixture Event ID.
2. Compare the returned status with a missing Event. Confirm an authorized owner or dual-role read works. Check the target registration with a fresh SQL read.
3. For the 403 comparison, sign in as Administrator-only and follow the Access Denied redirect. For the 500 comparison, use the test-only fault action and check the shared error response and reference.
4. Copy only the UTC timestamp, trace reference, Event ID, actor role and status into the ticket. The data/privacy owner approves access and retention for original incident material. The application operator maintains the restricted trace index.

The three classifications answer different questions. A 403 indicates route-role denial, a 404 protects foreign resource scope, and a 500 indicates a fault. Passwords, cookies, tokens, raw paths, server details and roster contents are excluded.

The final TRX records the Administrator-only 302 → 403 and the test-only 500 with reference `00-68253c0a26348abd8022c3045635a9e5-605204bdb94425ea-00`. The 404 timestamp comes from the test clock on the security event. The test reports the 403 as a comparison outcome without claiming an independently captured trace or timestamp for that response.

## SQL authorities and recovery

The isolated exercise creates a database user without login and impersonates it only on fixture connections. The first extended run exposed a missing role-claims read permission at Administrator login. After granting that object-scoped read, signup, participant/Administrator login, Category create/edit/delete and Registration succeeded. SQL asserted one created Identity user, the Category name change and removal, and the Registration row. Attempted schema creation returned SQL 262. See the [privilege test](../../tests/CampusEvents.Tests/Lesson09PrivilegeTests.cs) and the [deployment authority matrix](../Production-Readiness.md#authorities).

For a failed migration with a compatible schema, the prior binary can restore service. A destructive migration or lost registrations requires restored data. Point-in-time restore can reduce loss where the recovery model and valid log chain permit it. A replica can address instance failure and may replicate an accidental deletion. Confirm recovery point and expected downtime against institutional RPO/RTO before selecting a method.

## Tabletop preparation

Use the [incident timeline](../Recovery-and-Incident-Response.md#compromised-administrator-exercise). Assign the application operator, identity/security decision maker, DBA, data/privacy decision maker and recorder before starting. Ask each role to decide who may suspend access, revoke sessions, preserve evidence, authorize disclosure and validate recovery. Compare a prohibition on self-grant with an independent provisioning and approval authority. The application sequence has local test evidence. Institutional attendance, decisions and approvals are pending.
