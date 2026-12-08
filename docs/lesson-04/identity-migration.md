# Lesson 04 — Identity schema checkpoint

## Verification setup

On December 8, 2026, EF Core 10.0.13 applied migrations to two newly created SQL Server Express databases on `localhost\SQLEXPRESS`. The upgrade database was `CemsL04Identity_5154591da5fb4033be371291f25acb03`. The empty database was `CemsL04Identity_69d0a49c5f4b422f94ab6b1dcdaa31e7`. Each `dotnet ef database update` invocation used an explicit connection to one of those catalogs after a `DB_NAME()` check. The application environment was `Testing`, so the Development initializer did not run. `CampusEventsDb` was untouched.

## Upgrade from Lesson 03

The first migration history contained only `20261208031615_InitialCreate`. The verification inserted representative rows directly into the Lesson 03 schema, then captured ordered row values and SQL Server catalog metadata before applying `20261208161444_AddIdentityAuthentication`. The before and after snapshots were identical for all legacy fields and the constraints and indexes listed below.

| Check | Before | After |
| --- | --- | --- |
| Users | 2 | 2 |
| Events | 4 | 4 |
| Categories | 3 | 3 |
| Events joining to both their organizer and category | 4 | 4 |

The user IDs and display names were `seed-organizer-001` (Campus Events Office) and `lesson03-extra-organizer` (Career Services). The category IDs were `1` (Academic), `2` (Social), and `3` (Career). The event snapshot included title, description, location, start and end times, capacity, status, creation time, and the following keys. All were preserved.

| Event ID | Title | OrganizerId | CategoryId |
| --- | --- | --- | --- |
| 1 | Library Research Night | `seed-organizer-001` | 1 |
| 2 | Welcome Mixer Planning Draft | `seed-organizer-001` | 2 |
| 3 | Career Networking Lunch | `lesson03-extra-organizer` | 3 |
| 4 | Outdoor Movie Night | `seed-organizer-001` | 2 |

The SQL Server catalog reported the same legacy metadata before and after the migration:

- Primary keys `PK_AspNetUsers`, `PK_Categories`, and `PK_Events`. `PK_Events` was a unique clustered index.
- Foreign keys `FK_Events_AspNetUsers_OrganizerId` and `FK_Events_Categories_CategoryId`, both enabled and trusted, with `NO_ACTION` on delete.
- Checks `CK_Events_CapacityPositive` (`Capacity > 0`) and `CK_Events_StartBeforeEnd` (`StartDateTime < EndDateTime`), both enabled and trusted.
- Nonunique, nonclustered event indexes `IX_Events_CategoryId` and `IX_Events_OrganizerId`.
- Required columns `AspNetUsers.Id` and `Events.OrganizerId` remained `nvarchar(450)`. `Events.CategoryId` remained a required `int`.

## Identity schema observed in SQL Server

`AspNetUsers` retained `Id` and `DisplayName`. The catalog showed nullable `nvarchar(256)` columns `UserName`, `NormalizedUserName`, `Email`, and `NormalizedEmail`. `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, and `PhoneNumber` were nullable `nvarchar(max)`. `LockoutEnd` was nullable `datetimeoffset`. `AccessFailedCount` was a required `int`, and `EmailConfirmed`, `PhoneNumberConfirmed`, `LockoutEnabled`, and `TwoFactorEnabled` were required `bit` columns.

Both pre-existing organizer rows had `NULL` in `UserName`, `Email`, and `PasswordHash`, `0` in `AccessFailedCount`, and `0` in `EmailConfirmed` after the upgrade. The migration preserved their organizer records without provisioning sign-in credentials.

| Table | Observed Identity columns |
| --- | --- |
| `AspNetRoles` | `Id`, `Name`, `NormalizedName`, `ConcurrencyStamp` |
| `AspNetRoleClaims` | `Id`, `RoleId`, `ClaimType`, `ClaimValue` |
| `AspNetUserClaims` | `Id`, `UserId`, `ClaimType`, `ClaimValue` |
| `AspNetUserLogins` | `LoginProvider`, `ProviderKey`, `ProviderDisplayName`, `UserId` |
| `AspNetUserRoles` | `UserId`, `RoleId` |
| `AspNetUserTokens` | `UserId`, `LoginProvider`, `Name`, `Value` |

The catalog showed `EmailIndex` on `NormalizedEmail` as nonunique. `UserNameIndex` on `NormalizedUserName` and `RoleNameIndex` on `NormalizedName` were unique and filtered to non-null values. It also showed `IX_AspNetRoleClaims_RoleId`, `IX_AspNetUserClaims_UserId`, `IX_AspNetUserLogins_UserId`, and `IX_AspNetUserRoles_RoleId`. The login, user-role, and token tables had composite primary keys. All six foreign keys originating in the new Identity tables used cascade deletion. The existing event foreign keys kept their `NO_ACTION` behavior.

## Fresh installation and cleanup

The second database started empty. EF Core applied `20261208031615_InitialCreate` and `20261208161444_AddIdentityAuthentication` in order. Both history rows reported EF Core 10.0.13. The catalog comparison matched the upgraded database's Identity tables, columns, indexes, foreign keys, and migration history, as well as the captured legacy constraints and indexes. The fresh database had zero users, events, and categories.

`dotnet build` completed with 0 warnings and 0 errors. `dotnet test` reported **37 passed, 0 failed, and 0 skipped**. Cleanup dropped only the exact database names created by the verification and checked that each name was absent afterward, including those from preliminary attempts. A separate catalog query found zero remaining `CemsL02Test_` databases from the test suite.

## Generated SQL batch and session settings

The follow-up regenerated the non-idempotent upgrade script with EF Core 10.0.13 and reproduced the failure in `CemsL04Batch_fee07be9a1324ba8aeddf79a39b55bde`. The database had only `InitialCreate` and one `seed-organizer-001` row. Each `sqlcmd` invocation verified its target with `DB_NAME()`. The generated script and the edited copy stayed outside the repository.

| SQL execution | Observed result |
| --- | --- |
| Generated script with the default `sqlcmd` session | Error 207 at line 84, `Invalid column name 'NormalizedUserName'`. `SESSIONPROPERTY` showed `ARITHABORT=0` and `QUOTED_IDENTIFIER=0`. |
| Generated script with all seven filtered-index options set explicitly | The same error 207 at line 84. The organizer was still present, the new column was absent, and the Identity migration had no history entry after either failed attempt. |
| Same script with a `GO` immediately before `CREATE UNIQUE INDEX [UserNameIndex]`, using the same explicit options | SQL execution succeeded. The catalog showed the new column, one migration history entry, one preserved organizer row, and a unique `UserNameIndex` filtered by `[NormalizedUserName] IS NOT NULL`. |
| Separate filtered index on the now-existing column with `ANSI_WARNINGS OFF` | Error 1934 explicitly identified `ANSI_WARNINGS` as incorrect. |

The generated script adds `NormalizedUserName` and creates its filtered index in one batch. SQL Server binds the filtered-index predicate before the preceding `ALTER TABLE` has created the column for that batch. The batch separator makes the column visible to the next compilation. The comparison with identical explicit settings isolates the cause of error 207. Session settings can independently prevent filtered-index creation, as the error 1934 control showed.

The successful session used `ANSI_NULLS`, `ANSI_PADDING`, `ANSI_WARNINGS`, `ARITHABORT`, `CONCAT_NULL_YIELDS_NULL`, and `QUOTED_IDENTIFIER` set to `ON`, and `NUMERIC_ROUNDABORT` set to `OFF`. SQL Server also warned that the declared maximum key sizes of `PK_AspNetUserLogins`, `PK_AspNetUserRoles`, and `PK_AspNetUserTokens` exceed 900 bytes for a clustered index. The indexes were created. The original migration source was left unchanged. The exact disposable database name was absent from the catalog after cleanup.

## Plan for seeding roles and accounts

The current Development startup creates an async DI scope and invokes `DbInitializer` with `ApplicationDbContext` and `TimeProvider`. The initializer starts a transaction, takes a transaction-owned SQL Server application lock, and seeds missing catalog rows. `AddIdentity<ApplicationUser, IdentityRole>()` and `AddEntityFrameworkStores<ApplicationDbContext>()` already register the managers and their EF stores.

1. Obtain the original Lesson 04 role names, the required accounts and their identifiers, the account-to-role assignments, and the expected environments and source for initial passwords. Keep passwords in local secret configuration or environment variables. Commit no password values.
2. Resolve `UserManager<ApplicationUser>` and `RoleManager<IdentityRole>` from the existing scope and pass them to the initializer. Verify use of the same scoped EF context and retain the existing transaction and application lock for serialized initialization. Run after the Identity schema is available.
3. Look up each required role by name and call `RoleManager.CreateAsync` only when it is missing. Look up each required account by its specified identifier. Check that an existing account matches the expected identity before assigning privileges. Create missing accounts through `UserManager.CreateAsync` with the configured password so Identity handles validation, normalization, and hashing.
4. Check membership with `UserManager.IsInRoleAsync` and add only the required missing assignments through `AddToRoleAsync`. Check every `IdentityResult` and leave the transaction uncommitted if an operation fails. Avoid logging secrets. Repeated startup should preserve existing credentials and avoid duplicate users, roles, and memberships.
5. Keep `seed-organizer-001` on the existing catalog seed path. Preserve its primary key and event relationships. Add sign-in credentials or role membership to that organizer only if the original requirements explicitly specify it. On isolated SQL Server, verify initial and repeated startup and compare organizer IDs and event relationships.

At the time of the investigation, the role and account requirements had yet to be supplied. The subsequent [Identity seeding report](identity-seeding.md) records their implementation and verification.
