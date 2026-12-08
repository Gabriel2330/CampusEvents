# Lesson 04 — Review the migration and repository boundary

## Migration review

`20261208161444_AddIdentityAuthentication` extends the `AspNetUsers` table created by Lesson 03. It keeps the original `Id` primary key and `DisplayName`. `Up` adds fourteen columns for usernames and emails, normalized lookup values, password hashes, security and concurrency stamps, phone metadata, lockout, two-factor settings, and failed-attempt counts. The new optional columns are nullable, and the required integers and flags added by this migration use zero or false defaults. `Down` removes the added columns, indexes, and tables. Downgrading therefore removes data stored only in the new Identity schema. [Migration](../../src/CampusEvents/Migrations/20261208161444_AddIdentityAuthentication.cs)

| Identity tables | Keys, indexes, and relationships |
| --- | --- |
| `AspNetUsers` and `AspNetRoles` | Users retain their original primary key. `EmailIndex` on normalized email is nonunique. `UserNameIndex` and `RoleNameIndex` are unique on their respective normalized name columns and filter out null values. |
| `AspNetUserRoles` | Composite key `(UserId, RoleId)` links users and roles. An additional index supports lookups by role. |
| `AspNetUserClaims`, `AspNetRoleClaims` | Claims reference their user or role, with indexes on the respective foreign-key columns. |
| `AspNetUserLogins`, `AspNetUserTokens` | Logins use `(LoginProvider, ProviderKey)` and have a user index. Tokens use `(UserId, LoginProvider, Name)`. Both reference the user. |

The new Identity foreign keys use cascade deletes. The event foreign keys retain `NO_ACTION`, and the capacity and date checks and event indexes remain. The prior SQL Server upgrade compared the complete captured legacy row values, keys, and relationships before and after the migration. It preserved **2 users, 4 events, and 3 categories**, and all four events still joined to both their organizer and category. This included the original `seed-organizer-001` ID and its event relationships. Legacy organizer rows had no password hash after the schema upgrade. [Upgrade and schema evidence](identity-migration.md)

## Storage boundaries

| Location | Contents and ownership |
| --- | --- |
| SQL Server | Persistent user, event, category, role, membership, and migration history rows. Identity persists password hashes for provisioned accounts. Database files remain with SQL Server. |
| Git working tree and history | Source, migration instructions and model snapshot, tests, and documentation. The migration describes how to construct the schema from source. Seed account identifiers and configuration key names are part of the code. Tests generate disposable passwords at runtime. |
| .NET User Secrets | Local development configuration values belong to the user-profile store selected by `UserSecretsId`. The project ID and key names may be committed. Actual passwords belong outside the repository. [Configuration and runtime verification](user-secrets.md) |

The artifact-name review covered indexed and nonignored worktree paths as well as paths from reachable local Git refs. It found no secret-store files, database files or backups, certificate keys, or temporary logs among the reviewed paths. Pattern checks in the worktree and changes to configuration and source in reachable history found no credential signatures in the inspected scope. The checked-in appsettings files contained no seed credentials. The configured SQL connection uses Windows integrated authentication. These checks were limited to repository files and reachable history. No user-profile secret values were read or printed.

`git check-ignore` confirmed the effective rules for `.env`, `*.mdf`, `*.ldf`, `*.ndf`, `*.tmp`, `*.log`, `*.pfx`, and the `bin/` and `obj/` directories. The ignored files visible to Git were under the four build-output directories. The initial review found no ignore rules for `secrets.json` and generic `*.bak` files. The final audit added both rules and verified that they match at the root and in nested directories. No corresponding files were found in the reviewed paths. Keep any manually exported secret or backup files outside the working tree. [Repository ignore rules](../../.gitignore)

## Reproduce from an empty SQL Server catalog

The latest check created `CemsL04Boundary_ad41516bc8404471a9d9d69a737f35f1` and confirmed its name with `DB_NAME()` and zero user tables. EF Core CLI **10.0.13** ran `dotnet ef database update` with an explicit connection to that catalog in the `Testing` environment. Both migrations applied in order, and the resulting catalog contained ten user tables, including `__EFMigrationsHistory`, seven Identity tables, `Categories`, and `Events`. Both migration history rows recorded 10.0.13. Users, events, categories, and roles each had zero rows because the Development seeders did not run. The disposable catalog was dropped by exact name, and the catalog query confirmed its absence.

Use `dotnet ef database update` for the verified reproducible path. The earlier non-idempotent SQL script needed a batch separator before the filtered username index when run through `sqlcmd`. The original generated batch still has that limitation. [Generated SQL investigation](identity-migration.md#generated-sql-batch-and-session-settings)

## Final verification and scope

`git diff --check` passed. `dotnet build` completed with 0 warnings and 0 errors. `dotnet test` reported **68 passed, 0 failed, and 0 skipped**. A read-only catalog check found zero remaining suite databases. `git status` confirmed the work remained local in `lesson-04`. No functional code or `CampusEventsDb` was modified.

The supplied exercise checks are complete. The full original Lesson 04 handout remains unavailable, so requirements beyond the supplied exercise cannot be verified.
