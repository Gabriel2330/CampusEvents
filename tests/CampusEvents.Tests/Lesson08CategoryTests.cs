using System.Net;
using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using static CampusEvents.Tests.AuthenticationHttpTests;

namespace CampusEvents.Tests;

public class Lesson08CategoryTests(AuthenticationHttpFixture fixture) : IClassFixture<AuthenticationHttpFixture>
{
    [Fact]
    public async Task CategoryFormsRejectCaseVariantsAndPreserveReferenceOnRename()
    {
        using var admin = await SignInAsync();
        var category = await CreateAsync(admin, "Technology");
        var other = await CreateAsync(admin, "Arts");
        var token = ReadToken(await admin.GetStringAsync("/AdminCategories/Create"));
        using var duplicate = await PostAsync(admin, "/AdminCategories/Create", Form(token, "technology"));
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        var feedback = await duplicate.Content.ReadAsStringAsync();
        Assert.Contains("already exists", feedback);
        Assert.Contains("value=\"technology\"", feedback);
        using var conflict = await PostAsync(admin, $"/AdminCategories/Edit/{category.Id}", Form(token, "ARTS"));
        Assert.Equal(HttpStatusCode.OK, conflict.StatusCode);
        Assert.Contains("already exists", await conflict.Content.ReadAsStringAsync());
        Assert.Equal("Technology", (await CategoryAsync(category.Id))!.Name);
        Assert.Equal("Arts", (await CategoryAsync(other.Id))!.Name);

        Event reference;
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            reference = await db.Events.FirstAsync();
            reference.CategoryId = category.Id;
            await db.SaveChangesAsync();
        }
        using var same = await PostAsync(admin, $"/AdminCategories/Edit/{category.Id}", Form(token, "Technology"));
        AssertRedirect(same, "/AdminCategories");
        using var rename = await PostAsync(admin, $"/AdminCategories/Edit/{category.Id}", Form(token, "  Science  "));
        AssertRedirect(rename, "/AdminCategories");
        Assert.Equal("Science", (await CategoryAsync(category.Id))!.Name);
        await using var verification = fixture.Services.CreateAsyncScope();
        Assert.Equal(category.Id, await verification.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Events.Where(item => item.Id == reference.Id).Select(item => item.CategoryId).SingleAsync());
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(null)]
    public async Task InvalidNamesRedisplayFieldErrorsWithoutCreatingRows(string? input)
    {
        var name = input ?? new string('a', 101);
        using var admin = await SignInAsync();
        var token = ReadToken(await admin.GetStringAsync("/AdminCategories/Create"));
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var before = await db.Categories.CountAsync();
        using var refused = await PostAsync(admin, "/AdminCategories/Create", Form(token, name));
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        var html = await refused.Content.ReadAsStringAsync();
        Assert.Contains("data-valmsg-for=\"Name\"", html);
        Assert.Contains(input is null ? "maximum length of 100" : "field is required", html);
        Assert.Equal(before, await db.Categories.CountAsync());
    }

    [Fact]
    public async Task ConfirmationAndForgedDeletePreserveReferencedCategoryAndEvent()
    {
        using var admin = await SignInAsync();
        var unused = await CreateAsync(admin, "  Spare Category  ");
        Assert.Equal("Spare Category", unused.Name);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.Events.AsNoTracking().FirstAsync();
        var referenced = item.CategoryId;
        var token = ReadToken(await admin.GetStringAsync("/AdminCategories/Create"));
        using var missing = await admin.GetAsync("/AdminCategories/Delete/2147483647");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        await AssertEventUnchangedAsync(item);
        using var missingEdit = await PostAsync(admin, "/AdminCategories/Edit/2147483647", Form(token, "Missing"));
        Assert.Equal(HttpStatusCode.NotFound, missingEdit.StatusCode);
        await AssertEventUnchangedAsync(item);
        var confirmation = await admin.GetStringAsync($"/AdminCategories/Delete/{referenced}");
        Assert.Contains("currently used", confirmation);
        Assert.DoesNotContain("Permanently Delete Category", confirmation);
        Assert.NotNull(await CategoryAsync(referenced));
        await AssertEventUnchangedAsync(item);
        using var refused = await PostAsync(admin, $"/AdminCategories/DeleteConfirmed/{referenced}", Form(token));
        AssertRedirect(refused, "/AdminCategories");
        Assert.Contains("in use and cannot be deleted", await admin.GetStringAsync("/AdminCategories"));
        Assert.NotNull(await CategoryAsync(referenced));
        await AssertEventUnchangedAsync(item);
        var unusedConfirmation = await admin.GetStringAsync($"/AdminCategories/Delete/{unused.Id}");
        Assert.Contains("Permanently Delete Category", unusedConfirmation);
        Assert.NotNull(await CategoryAsync(unused.Id));
        await AssertEventUnchangedAsync(item);
        using var noToken = await PostAsync(admin, $"/AdminCategories/DeleteConfirmed/{unused.Id}", new());
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.NotNull(await CategoryAsync(unused.Id));
        await AssertEventUnchangedAsync(item);
        using var deleted = await PostAsync(admin, $"/AdminCategories/DeleteConfirmed/{unused.Id}", Form(ReadToken(unusedConfirmation)));
        AssertRedirect(deleted, "/AdminCategories");
        Assert.Null(await CategoryAsync(unused.Id));
        await AssertEventUnchangedAsync(item);
    }

    [Fact]
    public async Task CategoryCommandsRejectMissingTokensAndUnknownIds()
    {
        using var admin = await SignInAsync();
        var category = await CreateAsync(admin, "Antiforgery Target");
        var token = ReadToken(await admin.GetStringAsync("/AdminCategories/Create"));
        var values = new Dictionary<string, string> { ["Name"] = "Rejected Mutation" };
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var before = await db.Categories.CountAsync();
        using var create = await PostAsync(admin, "/AdminCategories/Create", values);
        using var edit = await PostAsync(admin, $"/AdminCategories/Edit/{category.Id}", values);
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);
        using var missingEdit = await admin.GetAsync("/AdminCategories/Edit/2147483647");
        using var missingDelete = await PostAsync(admin, "/AdminCategories/DeleteConfirmed/2147483647", Form(token));
        Assert.Equal(HttpStatusCode.NotFound, missingEdit.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingDelete.StatusCode);
        Assert.Equal(before, await db.Categories.CountAsync());
        Assert.Equivalent(category, await CategoryAsync(category.Id), strict: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateUniqueNameConflictReturnsFieldErrorAndPreservesRows(bool edit)
    {
        var interceptor = new LateCategoryWrite();
        await using var isolated = new AuthenticationHttpFixture();
        await isolated.InitializeAsync(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(interceptor)));
        var suite = new Lesson08CategoryTests(isolated);
        using var admin = await suite.SignInAsync();
        var original = await suite.CreateAsync(admin, "Original Late Conflict");
        var path = edit ? $"/AdminCategories/Edit/{original.Id}" : "/AdminCategories/Create";
        var token = ReadToken(await admin.GetStringAsync(path));
        interceptor.BeforeSave = async () =>
        {
            await using var scope = isolated.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Categories.Add(new Category { Name = "Competing Name" });
            await db.SaveChangesAsync();
        };

        using var response = await PostAsync(admin, path, Form(token, "competing name"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("A Category with this name already exists.", html);
        Assert.Contains("value=\"competing name\"", html);
        Assert.Contains("aria-describedby=\"category-name-error\"", html);
        var error = Assert.IsType<SqlException>(interceptor.Error);
        Assert.Contains(error.Number, new[] { 2601, 2627 });
        Assert.Contains("IX_Categories_Name", error.Message);
        Assert.Equivalent(original, await suite.CategoryAsync(original.Id), strict: true);
        await using var verification = isolated.Services.CreateAsyncScope();
        var saved = await verification.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Categories.AsNoTracking().SingleAsync(row => row.Name == "Competing Name");
        Assert.Equal("Competing Name", saved.Name);
    }

    [Fact]
    public async Task LateEventReferenceReturnsControlledRefusalAndPreservesBothRows()
    {
        var interceptor = new LateCategoryWrite();
        await using var isolated = new AuthenticationHttpFixture();
        await isolated.InitializeAsync(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(interceptor)));
        var suite = new Lesson08CategoryTests(isolated);
        using var admin = await suite.SignInAsync();
        var category = await suite.CreateAsync(admin, "Initially Unused");
        var confirmation = await admin.GetStringAsync($"/AdminCategories/Delete/{category.Id}");
        Assert.Contains("Permanently Delete Category", confirmation);
        var token = ReadToken(confirmation);
        Event? committedEvent = null;
        interceptor.BeforeSave = async () =>
        {
            await using var scope = isolated.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            committedEvent = await db.Events.SingleAsync(row => row.Id == isolated.PublicEventId);
            committedEvent.CategoryId = category.Id;
            await db.SaveChangesAsync();
        };

        using var response = await PostAsync(admin, $"/AdminCategories/DeleteConfirmed/{category.Id}", Form(token));
        AssertRedirect(response, "/AdminCategories");
        Assert.Contains("This Category is in use and cannot be deleted.", await admin.GetStringAsync("/AdminCategories"));
        var error = Assert.IsType<SqlException>(interceptor.Error);
        Assert.Equal(547, error.Number);
        Assert.Contains("FK_Events_Categories_CategoryId", error.Message);
        Assert.Equivalent(category, await suite.CategoryAsync(category.Id), strict: true);
        await suite.AssertEventUnchangedAsync(Assert.IsType<Event>(committedEvent));
    }

    private sealed class LateCategoryWrite : SaveChangesInterceptor
    {
        public Func<Task>? BeforeSave { get; set; }
        public SqlException? Error { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var write = BeforeSave;
            BeforeSave = null;
            if (write is not null)
            {
                await write();
            }
            return result;
        }

        public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            Error = eventData.Exception.InnerException as SqlException;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task MigratedDatabaseEnforcesNamedCaseInsensitiveIndexAndRestrictiveForeignKey()
    {
        using var admin = await SignInAsync();
        var category = await CreateAsync(admin, "Design");
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var duplicate = new Category { Name = "design" };
        db.Categories.Add(duplicate);
        var violation = Assert.IsType<SqlException>((await Assert.ThrowsAsync<DbUpdateException>(
            () => db.SaveChangesAsync())).InnerException);
        Assert.Contains(violation.Number, new[] { 2601, 2627 });
        Assert.Contains("IX_Categories_Name", violation.Message);
        db.Entry(duplicate).State = EntityState.Detached;
        Assert.Equal("Design", (await CategoryAsync(category.Id))!.Name);

        var item = await db.Events.AsNoTracking().FirstAsync();
        var fk = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.Categories WHERE Id = {item.CategoryId}"));
        Assert.Equal(547, fk.Number);
        Assert.Contains("FK_Events_Categories_CategoryId", fk.Message);
        Assert.NotNull(await CategoryAsync(item.CategoryId));
        Assert.Equivalent(item, await db.Events.AsNoTracking().SingleAsync(row => row.Id == item.Id), strict: true);
    }

    [Fact]
    public async Task CategoryMigrationPreflightRefusesConflictsAndPreservesIdsThroughUpAndDown()
    {
        const string lesson07 = "20261209041848_AddParticipantRegistrations";
        await using var database = await IsolatedSqlServerDatabase.CreateAsync(lesson07);
        var db = database.Context;
        var migrator = db.GetService<IMigrator>();
        await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.Categories (Name) VALUES (N' Design'), (N'design');");
        var duplicate = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync());
        Assert.Equal(51000, duplicate.Number);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.Categories WHERE Name = N' Design';");
        await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.Categories (Name) VALUES (REPLICATE(N'x', 101));");
        var tooLong = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync());
        Assert.Equal(51001, tooLong.Number);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.Categories WHERE DATALENGTH(Name) > 200;");
        var before = await db.Categories.AsNoTracking().SingleAsync();
        var owner = new ApplicationUser { DisplayName = "Migration Owner" };
        var item = new Event
        {
            Organizer = owner, CategoryId = before.Id, Title = "Migration Reference",
            Description = "Category migration fixture", Location = "Campus", Capacity = 4,
            StartDateTime = new DateTime(2027, 1, 1), EndDateTime = new DateTime(2027, 1, 2)
        };
        db.Events.Add(item);
        await db.SaveChangesAsync();
        await migrator.MigrateAsync();
        Assert.Equivalent(before, await db.Categories.AsNoTracking().SingleAsync(), strict: true);
        Assert.Equal(before.Id, await db.Events.AsNoTracking().Select(row => row.CategoryId).SingleAsync());
        await migrator.MigrateAsync(lesson07);
        Assert.Equivalent(before, await db.Categories.AsNoTracking().SingleAsync(), strict: true);
        await migrator.MigrateAsync();
        Assert.Equivalent(before, await db.Categories.AsNoTracking().SingleAsync(), strict: true);
        Assert.Equal(before.Id, await db.Events.AsNoTracking().Select(row => row.CategoryId).SingleAsync());
    }

    private async Task<HttpClient> SignInAsync()
    {
        var client = fixture.CreateClient();
        using var response = await LoginAsync(client, AuthenticationHttpFixture.AdministratorEmail, fixture.AdministratorPassword);
        AssertRedirect(response, "/Events");
        return client;
    }

    [Fact]
    public async Task CategoryMigrationCanonicalizesHistoricalLeadingSpacesAndPreservesEventReference()
    {
        const string lesson07 = "20261209041848_AddParticipantRegistrations";
        await using var database = await IsolatedSqlServerDatabase.CreateAsync(lesson07);
        var db = database.Context;
        await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.Categories (Name) VALUES (N'  Legacy Music  ');");
        var legacy = await db.Categories.AsNoTracking().SingleAsync();
        var item = new Event
        {
            Organizer = new ApplicationUser { DisplayName = "Legacy Organizer" },
            CategoryId = legacy.Id,
            Title = "Legacy Event",
            Description = "Migration fixture",
            Location = "Campus",
            Capacity = 4,
            StartDateTime = new DateTime(2027, 1, 1),
            EndDateTime = new DateTime(2027, 1, 2)
        };
        db.Events.Add(item);
        await db.SaveChangesAsync();
        await db.GetService<IMigrator>().MigrateAsync();

        var duplicate = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.Categories (Name) VALUES (N'legacy music');"));
        Assert.Contains(duplicate.Number, new[] { 2601, 2627 });
        Assert.Contains("IX_Categories_Name", duplicate.Message);
        var saved = await db.Categories.AsNoTracking().SingleAsync();
        Assert.Equal(legacy.Id, saved.Id);
        Assert.Equal("Legacy Music", saved.Name);
        Assert.Equal(legacy.Id, await db.Events.Where(row => row.Id == item.Id).Select(row => row.CategoryId).SingleAsync());
    }

    private async Task<Category> CreateAsync(HttpClient admin, string name)
    {
        var token = ReadToken(await admin.GetStringAsync("/AdminCategories/Create"));
        using var response = await PostAsync(admin, "/AdminCategories/Create", Form(token, name));
        AssertRedirect(response, "/AdminCategories");
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Categories.AsNoTracking()
            .SingleAsync(category => category.Name == name.Trim());
    }

    private async Task<Category?> CategoryAsync(int id)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Categories.AsNoTracking()
            .SingleOrDefaultAsync(category => category.Id == id);
    }

    private async Task AssertEventUnchangedAsync(Event expected)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equivalent(expected, await db.Events.AsNoTracking().SingleAsync(row => row.Id == expected.Id), strict: true);
    }

    private static Dictionary<string, string> Form(string token, string? name = null)
    {
        var values = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        if (name is not null)
        {
            values["Name"] = name;
        }
        return values;
    }
}
