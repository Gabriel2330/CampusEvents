# Lesson 04 — Identity seeding

## Development startup

In Development, `Program.cs` runs `DbInitializer` first and then resolves `UserManager<ApplicationUser>` and `RoleManager<IdentityRole>` from the same dependency-injection scope as `ApplicationDbContext`. The Identity seeder uses its own database transaction and the same transaction-owned SQL Server application lock as the catalog seeder. It checks configuration and account conflicts for both accounts before provisioning either account or assigning either elevated role.

| Role | Fixed user ID | Display name | Required email and username |
| --- | --- | --- | --- |
| `Administrator` | `seed-administrator-001` | CEMS Administrator | `admin@campus.local` |
| `Organizer` | `seed-organizer-001` | Campus Events Office | `organizer@campus.local` |

Participant is the base capability of an authenticated user. The seeder creates no Participant role. Each seed account receives its corresponding elevated role. If an existing seed account already belongs to the other elevated role, seeding stops before changing privileges.

The seeder reads `SeedAccounts:Administrator:Email`, `SeedAccounts:Administrator:Password`, `SeedAccounts:Organizer:Email`, and `SeedAccounts:Organizer:Password`. The configured emails must match the specified accounts. A password is required and validated when the account has no password hash. Existing hashes are preserved even if the password setting changes or is omitted. Set passwords through local secret configuration or environment variables. No password values are stored in the repository.

The seeder checks both raw and normalized email and username values, including legacy users with null normalized columns. It refuses to claim an identifier already held by another user or an existing fixed ID with a different email or username. Identity's account APIs normalize the fields, create or restore security stamps where needed, and check password policy. Every `IdentityResult` is checked. Failures leave the Identity transaction uncommitted, and error messages include operation names and Identity error codes without passwords.

## SQL Server verification

The seeding tests apply the migrations to disposable SQL Server Express databases. They use the real EF Core Identity stores and in-memory configuration with randomly generated test passwords. The catalog initializer uses a fixed `FakeTimeProvider` in the preservation case.

- The catalog organizer was upgraded in place. Both accounts had the required IDs, display names, emails, usernames, normalized identifiers, and working password hashes. Each account had only its expected role. Repeating the seeding preserved both hashes, repaired an intentionally cleared organizer security stamp, and left exactly two users, two elevated roles, and two role assignments. The event IDs and their `OrganizerId` values matched the original catalog rows.
- Separate cases rejected legacy email and username conflicts when normalized columns were null. Neither case created a role, membership, or additional account.
- Missing email, missing password, and a password rejected by the configured policy each stopped provisioning before any user or role was created.

On December 8, 2026, `dotnet build` completed with 0 warnings and 0 errors. `dotnet test` passed **43 tests**, including the six seeding cases, with 0 failures and 0 skips. A read-only SQL Server catalog query afterward found zero databases with the test fixture's `CemsL02Test_` prefix.
