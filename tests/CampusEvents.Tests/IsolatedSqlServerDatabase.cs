using CampusEvents.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;

namespace CampusEvents.Tests;

internal sealed class IsolatedSqlServerDatabase : IAsyncDisposable
{
    private readonly string databaseName;

    private IsolatedSqlServerDatabase(ApplicationDbContext context, string databaseName)
    {
        Context = context;
        this.databaseName = databaseName;
    }

    public ApplicationDbContext Context { get; }
    public string DatabaseName => databaseName;

    public static async Task<IsolatedSqlServerDatabase> CreateAsync()
    {
        const string prefix = "CemsL02Test_";
        var databaseId = Guid.NewGuid();
        var databaseName = $"{prefix}{databaseId:N}";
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
        if (!Guid.TryParseExact(databaseName[prefix.Length..], "N", out var parsedId) || parsedId != databaseId)
        {
            throw new InvalidOperationException("The temporary database name does not match the generated ID.");
        }

        createDatabase.CommandText = $"CREATE DATABASE {new SqlCommandBuilder().QuoteIdentifier(databaseName)}";

        connectionString.InitialCatalog = databaseName;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString.ConnectionString)
            .Options;
        var database = new IsolatedSqlServerDatabase(new ApplicationDbContext(options), databaseName);

        var created = false;
        try
        {
            await connection.OpenAsync();
            await createDatabase.ExecuteNonQueryAsync();
            created = true;
            await database.Context.Database.OpenConnectionAsync();
            try
            {
                await database.VerifyDatabaseAsync();
                await database.Context.Database.MigrateAsync();
            }
            finally
            {
                await database.Context.Database.CloseConnectionAsync();
            }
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
        VerifyName(context.Database.GetDbConnection().Database);
        await context.Database.EnsureDeletedAsync();
    }

    public async Task VerifyDatabaseAsync()
    {
        DbConnection connection = Context.Database.GetDbConnection();
        VerifyName(connection.Database);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT DB_NAME()";
        VerifyName(await command.ExecuteScalarAsync() as string);
    }

    private void VerifyName(string? actualName)
    {
        if (!string.Equals(actualName, databaseName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected the isolated database '{databaseName}'.");
        }
    }
}
