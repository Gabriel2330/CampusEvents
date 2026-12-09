using CampusEvents.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

public static class IdentitySeedData
{
    public static async Task SeedAsync(
        ApplicationDbContext db,
        UserManager<ApplicationUser> users,
        RoleManager<IdentityRole> roles,
        IConfiguration configuration)
    {
        var accounts = new[]
        {
            new SeedAccount(RoleNames.Administrator, "seed-administrator-001", "CEMS Administrator", "admin@campus.local"),
            new SeedAccount(RoleNames.Organizer, DbInitializer.OrganizerId, DbInitializer.OrganizerDisplayName, "organizer@campus.local")
        };

        foreach (var account in accounts)
        {
            var key = $"SeedAccounts:{account.Role}:Email";
            if (!Matches(configuration[key]?.Trim(), account.Email))
            {
                throw new InvalidOperationException($"Configure the required {key} before seeding Identity.");
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        await DbInitializer.AcquireSeedLockAsync(db);

        var existingUsers = await db.Users.AsNoTracking()
            .Select(user => new { user.Id, user.Email, user.NormalizedEmail, user.UserName, user.NormalizedUserName })
            .ToListAsync();
        var candidates = new List<(SeedAccount Account, ApplicationUser User, bool IsNew, string? NewPassword)>();

        foreach (var account in accounts)
        {
            var normalizedEmail = users.NormalizeEmail(account.Email);
            var normalizedUserName = users.NormalizeName(account.Email);
            if (existingUsers.Any(user => user.Id != account.Id &&
                    (Matches(user.NormalizedEmail, normalizedEmail) ||
                     Matches(users.NormalizeEmail(user.Email?.Trim()), normalizedEmail) ||
                     Matches(user.NormalizedUserName, normalizedUserName) ||
                     Matches(users.NormalizeName(user.UserName?.Trim()), normalizedUserName))))
            {
                throw new InvalidOperationException($"The {account.Role} seed email or username is already used by another account.");
            }

            var existing = await users.FindByIdAsync(account.Id);
            var user = existing ?? new ApplicationUser { Id = account.Id };
            if (Conflicts(user.Email, account.Email) || Conflicts(user.UserName, account.Email))
            {
                throw new InvalidOperationException($"The existing {account.Role} seed ID has a different email or username.");
            }

            var otherRole = account.Role == RoleNames.Administrator ? RoleNames.Organizer : RoleNames.Administrator;
            if (existing is not null && await users.IsInRoleAsync(user, otherRole))
            {
                throw new InvalidOperationException($"The existing {account.Role} seed account belongs to the other elevated role.");
            }

            string? newPassword = null;
            if (existing is null || !await users.HasPasswordAsync(user))
            {
                var key = $"SeedAccounts:{account.Role}:Password";
                newPassword = configuration[key];
                if (string.IsNullOrWhiteSpace(newPassword))
                {
                    throw new InvalidOperationException($"Configure {key} before provisioning the account password.");
                }

                foreach (var validator in users.PasswordValidators)
                {
                    EnsureSucceeded(await validator.ValidateAsync(users, user, newPassword), account.Role, "validate password");
                }
            }

            candidates.Add((account, user, existing is null, newPassword));
        }

        foreach (var (account, user, isNew, newPassword) in candidates)
        {
            var needsUpdate = user.DisplayName != account.DisplayName || user.Email != account.Email ||
                user.UserName != account.Email || user.NormalizedEmail != users.NormalizeEmail(account.Email) ||
                user.NormalizedUserName != users.NormalizeName(account.Email);
            user.DisplayName = account.DisplayName;
            user.Email = account.Email;
            user.UserName = account.Email;

            if (isNew)
            {
                EnsureSucceeded(await users.CreateAsync(user, newPassword!), account.Role, "create account");
            }
            else if (newPassword is not null)
            {
                EnsureSucceeded(await users.AddPasswordAsync(user, newPassword), account.Role, "add password");
            }
            else if (string.IsNullOrWhiteSpace(user.SecurityStamp))
            {
                EnsureSucceeded(await users.UpdateSecurityStampAsync(user), account.Role, "initialize security stamp");
            }
            else if (needsUpdate)
            {
                EnsureSucceeded(await users.UpdateAsync(user), account.Role, "update account");
            }
        }

        foreach (var (account, user, _, _) in candidates)
        {
            if (users.Options.Lockout.AllowedForNewUsers && !await users.GetLockoutEnabledAsync(user))
            {
                EnsureSucceeded(await users.SetLockoutEnabledAsync(user, true), account.Role, "enable lockout");
            }

            if (!await roles.RoleExistsAsync(account.Role))
            {
                EnsureSucceeded(await roles.CreateAsync(new IdentityRole(account.Role)), account.Role, "create role");
            }

            if (!await users.IsInRoleAsync(user, account.Role))
            {
                EnsureSucceeded(await users.AddToRoleAsync(user, account.Role), account.Role, "assign role");
            }
        }

        await transaction.CommitAsync();
    }

    private static bool Matches(string? value, string? expected) =>
        string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);

    private static bool Conflicts(string? value, string expected) =>
        !string.IsNullOrWhiteSpace(value) && !Matches(value.Trim(), expected);

    private static void EnsureSucceeded(IdentityResult result, string role, string operation)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Could not {operation} for {role}: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }

    private sealed record SeedAccount(string Role, string Id, string DisplayName, string Email);
}
