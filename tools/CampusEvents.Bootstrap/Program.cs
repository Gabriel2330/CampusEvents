using System.Data;
using System.Net.Mail;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

try
{
    var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CEMS_BOOTSTRAP_CONNECTION"));
    var password = Environment.GetEnvironmentVariable("CEMS_BOOTSTRAP_PASSWORD");
    if (args is not [var server, var email] ||
        !server.EndsWith(".database.windows.net", StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(connection.DataSource, $"tcp:{server},1433", StringComparison.OrdinalIgnoreCase) ||
        connection.InitialCatalog != "cemsdb" || connection.TrustServerCertificate ||
        connection.Encrypt != SqlConnectionEncryptOption.Mandatory && connection.Encrypt != SqlConnectionEncryptOption.Strict ||
        !MailAddress.TryCreate(email, out var address) || address.Address != email || password is null)
    {
        throw new InvalidOperationException("Provide the expected Azure SQL host, an email, and protected operator inputs.");
    }

    var services = new ServiceCollection();
    services.AddLogging();
    services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connection.ConnectionString));
    services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 16;
    }).AddRoles<IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();

    await using var provider = services.BuildServiceProvider();
    await using var scope = provider.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
    var applied = await db.Database.GetAppliedMigrationsAsync();
    if (!db.Database.GetMigrations().SequenceEqual(applied))
        throw new InvalidOperationException("Apply and verify the migrations before bootstrapping Identity.");

    foreach (var role in new[] { RoleNames.Administrator, RoleNames.Organizer })
    {
        if (!await roles.RoleExistsAsync(role))
            RequireSuccess(await roles.CreateAsync(new IdentityRole(role)));
    }

    if ((await users.GetUsersInRoleAsync(RoleNames.Administrator)).Count != 0 ||
        await users.FindByEmailAsync(email) is not null || await users.FindByNameAsync(email) is not null)
    {
        throw new InvalidOperationException("An Administrator or account with that identity already exists.");
    }

    var administrator = new ApplicationUser { UserName = email, Email = email, DisplayName = "CEMS Administrator" };
    RequireSuccess(await users.CreateAsync(administrator, password));
    RequireSuccess(await users.AddToRoleAsync(administrator, RoleNames.Administrator));
    await transaction.CommitAsync();
    Console.WriteLine("First Administrator created through ASP.NET Core Identity.");
    return 0;
}
catch (Exception exception) when (exception is InvalidOperationException or SqlException or ArgumentException)
{
    Console.Error.WriteLine("Administrator bootstrap did not complete. Check the target, migration history, account uniqueness and password policy.");
    return 1;
}

static void RequireSuccess(IdentityResult result)
{
    if (!result.Succeeded)
        throw new InvalidOperationException("Identity rejected the bootstrap operation.");
}
