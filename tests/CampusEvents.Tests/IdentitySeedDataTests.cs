using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace CampusEvents.Tests;

public class IdentitySeedDataTests
{
    private const string AdministratorId = "seed-administrator-001";
    private const string OrganizerId = "seed-organizer-001";
    private const string AdministratorEmail = "admin@campus.local";
    private const string OrganizerEmail = "organizer@campus.local";

    [Fact]
    public async Task Seed_UpgradesOrganizerAndPreservesCredentialsAndRelationshipsOnRepeat()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var provider = CreateServices(database);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 14, 0, 0, TimeSpan.Zero));
        await DbInitializer.SeedAsync(db, clock);
        var originalEventIds = await db.Events.OrderBy(campusEvent => campusEvent.Id)
            .Select(campusEvent => campusEvent.Id).ToArrayAsync();
        Assert.NotEmpty(originalEventIds);

        var organizerPassword = NewPassword();
        var administratorPassword = NewPassword();
        var configuration = CreateConfiguration(administratorPassword, organizerPassword);
        await SeedAsync(scope, configuration);

        var organizer = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(OrganizerId));
        var administrator = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(AdministratorId));
        Assert.Equal("Campus Events Office", organizer.DisplayName);
        Assert.Equal("CEMS Administrator", administrator.DisplayName);
        Assert.Equal(OrganizerEmail, organizer.Email);
        Assert.Equal(OrganizerEmail, organizer.UserName);
        Assert.Equal(users.NormalizeEmail(OrganizerEmail), organizer.NormalizedEmail);
        Assert.Equal(users.NormalizeName(OrganizerEmail), organizer.NormalizedUserName);
        Assert.Equal(AdministratorEmail, administrator.Email);
        Assert.Equal(AdministratorEmail, administrator.UserName);
        Assert.Equal(users.NormalizeEmail(AdministratorEmail), administrator.NormalizedEmail);
        Assert.Equal(users.NormalizeName(AdministratorEmail), administrator.NormalizedUserName);
        Assert.False(string.IsNullOrWhiteSpace(organizer.SecurityStamp));
        Assert.False(string.IsNullOrWhiteSpace(administrator.SecurityStamp));
        Assert.True(await users.CheckPasswordAsync(organizer, organizerPassword));
        Assert.True(await users.CheckPasswordAsync(administrator, administratorPassword));
        var organizerHash = organizer.PasswordHash;
        var administratorHash = administrator.PasswordHash;
        organizer.SecurityStamp = null;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        configuration["SeedAccounts:Organizer:Password"] = NewPassword();
        configuration["SeedAccounts:Administrator:Password"] = null;
        await DbInitializer.SeedAsync(db, clock);
        await SeedAsync(scope, configuration);

        organizer = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(OrganizerId));
        administrator = Assert.IsType<ApplicationUser>(await users.FindByIdAsync(AdministratorId));
        Assert.Equal(organizerHash, organizer.PasswordHash);
        Assert.Equal(administratorHash, administrator.PasswordHash);
        Assert.False(string.IsNullOrWhiteSpace(organizer.SecurityStamp));
        Assert.Equal(new[] { RoleNames.Organizer }, await users.GetRolesAsync(organizer));
        Assert.Equal(new[] { RoleNames.Administrator }, await users.GetRolesAsync(administrator));
        Assert.Equal(new[] { RoleNames.Administrator, RoleNames.Organizer },
            await db.Roles.OrderBy(role => role.Name).Select(role => role.Name).ToArrayAsync());
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Equal(2, await db.UserRoles.CountAsync());
        Assert.Equal(originalEventIds, await db.Events.OrderBy(campusEvent => campusEvent.Id)
            .Select(campusEvent => campusEvent.Id).ToArrayAsync());
        Assert.All(await db.Events.AsNoTracking().ToListAsync(), campusEvent => Assert.Equal(OrganizerId, campusEvent.OrganizerId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Seed_RejectsLegacyEmailOrUserNameConflictWithoutGrantingRoles(bool emailConflict)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var provider = CreateServices(database);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Users.Add(new ApplicationUser
        {
            Id = "legacy-user",
            DisplayName = "Legacy user",
            Email = emailConflict ? "ORGANIZER@CAMPUS.LOCAL" : null,
            UserName = emailConflict ? null : "ORGANIZER@CAMPUS.LOCAL"
        });
        await db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SeedAsync(scope, CreateConfiguration(NewPassword(), NewPassword())));

        Assert.Contains("already used by another account", error.Message);
        Assert.Empty(await db.Roles.ToListAsync());
        Assert.Empty(await db.UserRoles.ToListAsync());
        Assert.Equal("legacy-user", await db.Users.Select(user => user.Id).SingleAsync());
    }

    [Theory]
    [InlineData("SeedAccounts:Organizer:Email", null)]
    [InlineData("SeedAccounts:Organizer:Password", null)]
    [InlineData("SeedAccounts:Organizer:Password", "invalid")]
    public async Task Seed_RejectsInvalidConfigurationBeforeProvisioning(string key, string? value)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var provider = CreateServices(database);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var configuration = CreateConfiguration(NewPassword(), NewPassword());
        configuration[key] = value;

        await Assert.ThrowsAsync<InvalidOperationException>(() => SeedAsync(scope, configuration));

        Assert.Empty(await db.Users.ToListAsync());
        Assert.Empty(await db.Roles.ToListAsync());
        Assert.Empty(await db.UserRoles.ToListAsync());
    }

    private static Task SeedAsync(AsyncServiceScope scope, IConfiguration configuration) =>
        IdentitySeedData.SeedAsync(
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(),
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>(),
            configuration);

    private static ServiceProvider CreateServices(IsolatedSqlServerDatabase database)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(database.Context.Database.GetConnectionString()));
        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = false;
        }).AddRoles<IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
        return services.BuildServiceProvider();
    }

    private static IConfigurationRoot CreateConfiguration(string administratorPassword, string organizerPassword) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SeedAccounts:Administrator:Email"] = AdministratorEmail,
            ["SeedAccounts:Administrator:Password"] = administratorPassword,
            ["SeedAccounts:Organizer:Email"] = OrganizerEmail,
            ["SeedAccounts:Organizer:Password"] = organizerPassword
        }).Build();

    private static string NewPassword() => $"Aa1{Guid.NewGuid():N}";
}
