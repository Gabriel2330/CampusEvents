using System.Data.Common;
using System.Net;
using CampusEvents.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static CampusEvents.Tests.AuthenticationHttpTests;

namespace CampusEvents.Tests;

public class Lesson09PrivilegeTests
{
    [Fact]
    public async Task ScopedRuntimeUserCanRegisterButCannotChangeSchema()
    {
        var principal = new RuntimePrincipal();
        await using var fixture = new AuthenticationHttpFixture();
        await fixture.InitializeAsync(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(principal)));
        using var participant = fixture.CreateClient();
        var email = NewEmail();
        var password = AuthenticationHttpFixture.NewPassword();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE USER [CemsRuntimeExercise] WITHOUT LOGIN;
            GRANT SELECT, INSERT, UPDATE ON dbo.AspNetUsers TO [CemsRuntimeExercise];
            GRANT SELECT ON dbo.AspNetRoles TO [CemsRuntimeExercise];
            GRANT SELECT ON dbo.AspNetUserRoles TO [CemsRuntimeExercise];
            GRANT SELECT ON dbo.AspNetUserClaims TO [CemsRuntimeExercise];
            GRANT SELECT ON dbo.AspNetRoleClaims TO [CemsRuntimeExercise];
            GRANT SELECT ON dbo.Events TO [CemsRuntimeExercise];
            GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Categories TO [CemsRuntimeExercise];
            GRANT SELECT, INSERT ON dbo.Registrations TO [CemsRuntimeExercise];
            """);
        principal.Enabled = true;
        using var signup = await RegisterAsync(participant, email, password, password);
        using var login = await LoginAsync(participant, email, password);
        Assert.Equal(HttpStatusCode.Redirect, signup.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Single(await db.Users.AsNoTracking().Where(row => row.Email == email).ToListAsync());

        using var administrator = fixture.CreateClient();
        using var elevated = await LoginAsync(administrator, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        Assert.Equal(HttpStatusCode.Redirect, elevated.StatusCode);
        const string categoryName = "Scoped runtime category";
        using var createCategory = await PostAsync(administrator, "/AdminCategories/Create", new()
        {
            ["__RequestVerificationToken"] = ReadToken(await administrator.GetStringAsync("/AdminCategories/Create")),
            ["Name"] = categoryName
        });
        Assert.Equal(HttpStatusCode.Redirect, createCategory.StatusCode);
        var category = await db.Categories.AsNoTracking().SingleAsync(row => row.Name == categoryName);
        using var editCategory = await PostAsync(administrator, $"/AdminCategories/Edit/{category.Id}", new()
        {
            ["__RequestVerificationToken"] = ReadToken(await administrator.GetStringAsync($"/AdminCategories/Edit/{category.Id}")),
            ["Name"] = categoryName + " edited"
        });
        Assert.Equal(HttpStatusCode.Redirect, editCategory.StatusCode);
        Assert.Equal(categoryName + " edited", await db.Categories.Where(row => row.Id == category.Id).Select(row => row.Name).SingleAsync());
        using var deleteCategory = await PostAsync(administrator, $"/AdminCategories/DeleteConfirmed/{category.Id}", new()
        {
            ["__RequestVerificationToken"] = ReadToken(await administrator.GetStringAsync($"/AdminCategories/Delete/{category.Id}"))
        });
        Assert.Equal(HttpStatusCode.Redirect, deleteCategory.StatusCode);
        Assert.False(await db.Categories.AnyAsync(row => row.Id == category.Id));
        using var registered = await PostAsync(participant, $"/Registrations/Register/{fixture.PublicEventId}",
            new() { ["__RequestVerificationToken"] = ReadToken(await participant.GetStringAsync("/Participant")) });
        Assert.Equal(HttpStatusCode.Redirect, registered.StatusCode);
        Assert.Contains("Registration confirmed.", await participant.GetStringAsync($"/Events/Details/{fixture.PublicEventId}"));
        Assert.Equal(1, await db.Registrations.CountAsync(row => row.EventId == fixture.PublicEventId));

        var denied = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlRawAsync("CREATE TABLE dbo.RuntimePrivilegeProbe (Id int NOT NULL);"));
        Assert.Equal(262, denied.Number);
    }

    private sealed class RuntimePrincipal : DbConnectionInterceptor
    {
        public bool Enabled { get; set; }

        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (Enabled)
            {
                // The isolated fixture disables pooling, so the impersonation ends with this physical connection.
                await using var command = connection.CreateCommand();
                command.CommandText = "EXECUTE AS USER = 'CemsRuntimeExercise';";
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }
    }
}
