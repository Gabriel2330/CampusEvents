using CampusEvents.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Tests;

internal sealed class IsolatedSqlServerDatabase : IAsyncDisposable
{
    private IsolatedSqlServerDatabase(ApplicationDbContext context) => Context = context;

    public ApplicationDbContext Context { get; }

    public static async Task<IsolatedSqlServerDatabase> CreateAsync()
    {
        var databaseName = $"CemsL02Test_{Guid.NewGuid():N}";
        var connectionString = new SqlConnectionStringBuilder
        {
            DataSource = @"localhost\SQLEXPRESS",
            InitialCatalog = "master",
            IntegratedSecurity = true,
            Encrypt = true,
            TrustServerCertificate = true,
            Pooling = false
        };

        await using var connection = new SqlConnection(connectionString.ConnectionString);
        await using var createDatabase = connection.CreateCommand();
        createDatabase.CommandText = $"CREATE DATABASE [{databaseName}]";

        connectionString.InitialCatalog = databaseName;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString.ConnectionString)
            .Options;
        var database = new IsolatedSqlServerDatabase(new ApplicationDbContext(options));

        var created = false;
        try
        {
            await connection.OpenAsync();
            await createDatabase.ExecuteNonQueryAsync();
            created = true;
            await database.Context.Database.MigrateAsync();
            return database;
        }
        catch
        {
            // A failed CREATE may indicate a name collision. Only delete after our CREATE succeeds.
            if (created)
            {
                await database.DisposeAsync();
            }
            else
            {
                await database.Context.DisposeAsync();
            }

            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await using var context = Context;
        await context.Database.EnsureDeletedAsync();
    }
}
