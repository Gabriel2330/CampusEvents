# Lesson 04 — Configure development seed accounts with User Secrets

## Project configuration

The CampusEvents web project already has a `UserSecretsId` in [CampusEvents.csproj](../../src/CampusEvents/CampusEvents.csproj). That identifier selects a local secret store. `WebApplication.CreateBuilder(args)` adds the User Secrets configuration provider in Development. [Program.cs](../../src/CampusEvents/Program.cs) passes `app.Configuration` to [IdentitySeedData](../../src/CampusEvents/Data/IdentitySeedData.cs) as `IConfiguration`. The existing project configuration supports User Secrets without additional packages or initialization commands. [Microsoft Learn — ASP.NET Core User Secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0)

| Exact key | Required value |
| --- | --- |
| `SeedAccounts:Administrator:Email` | `admin@campus.local` |
| `SeedAccounts:Administrator:Password` | Local password when the administrator has no password hash |
| `SeedAccounts:Organizer:Email` | `organizer@campus.local` |
| `SeedAccounts:Organizer:Password` | Local password when the organizer has no password hash |

The seeder validates both emails before assigning privileges. An initial password needs at least eight characters, including a digit, an uppercase letter, and a lowercase letter. Subsequent seeding preserves existing password hashes. The project's `appsettings.json` and `appsettings.Development.json` contain no seed passwords.

## Configure the local store when credentials are ready

From the repository root, run the following in PowerShell. The prompts hide input, and the JSON is sent to the CLI over standard input so password values stay out of command arguments and shell history. User Secrets stores values in the local user profile outside the project tree and is intended for development. Its file is unencrypted. [Microsoft Learn — ASP.NET Core User Secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0)

```powershell
$project = 'src/CampusEvents/CampusEvents.csproj'
$adminPassword = Read-Host 'Administrator development password' -AsSecureString
$organizerPassword = Read-Host 'Organizer development password' -AsSecureString
try {
    @{
        'SeedAccounts:Administrator:Email' = 'admin@campus.local'
        'SeedAccounts:Administrator:Password' = [System.Net.NetworkCredential]::new('', $adminPassword).Password
        'SeedAccounts:Organizer:Email' = 'organizer@campus.local'
        'SeedAccounts:Organizer:Password' = [System.Net.NetworkCredential]::new('', $organizerPassword).Password
    } | ConvertTo-Json -Compress | dotnet user-secrets set --project $project
    if ($LASTEXITCODE -ne 0) { throw 'Unable to save the development seed configuration.' }
}
finally {
    $adminPassword.Dispose()
    $organizerPassword.Dispose()
}
```

Before starting the application in Development, point `ConnectionStrings:DefaultConnection` to the intended development database and verify `SELECT DB_NAME()`. The target must already have the Lesson 04 Identity migration. Development runs the catalog initializer before the Identity seeder. Avoid printing the stored values with `dotnet user-secrets list` in shared logs.

## Observed verification

A published copy used a unique temporary `UserSecretsId` and a migrated SQL Server Express catalog verified with `SELECT DB_NAME()` before startup. The seed values came from that copy's User Secrets store. Seed environment variables were removed from the verification process. Passwords were generated for this run and passed to the Secret Manager CLI through standard input.

| Store contents | Observed Development startup |
| --- | --- |
| Empty store | Startup stopped on missing `SeedAccounts:Administrator:Email`. SQL Server showed zero roles and memberships, no administrator account, and the catalog organizer created by the earlier initializer. |
| Both emails, no passwords, accounts not yet provisioned | Startup stopped on missing `SeedAccounts:Administrator:Password`. The same database counts confirmed that no elevated privileges had been assigned. |
| Both emails and both temporary passwords | Events returned HTTP 200. SQL Server showed `seed-administrator-001` in `Administrator` and `seed-organizer-001` in `Organizer`, with one membership each. Both rows had a password hash and security stamp. |
| Both emails, passwords removed after provisioning | Events returned HTTP 200 on restart. Both accounts still had password hashes and security stamps, with the same two memberships. |

The temporary secret store was cleared and the exact disposable database was dropped. The repository project's own secret store and `CampusEventsDb` were untouched.

`git diff --check` passed. `dotnet build` completed with 0 warnings and 0 errors. `dotnet test` reported 62 passed, 0 failed, and 0 skipped.
