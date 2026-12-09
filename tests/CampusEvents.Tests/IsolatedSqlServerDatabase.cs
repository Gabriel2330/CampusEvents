using CampusEvents.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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

    public static async Task<IsolatedSqlServerDatabase> CreateAsync(string? targetMigration = null)
    {
        const string prefix = "CemsL02Test_";
        var databaseId = Guid.NewGuid();
        var databaseName = $"{prefix}{databaseId:N}";
        var connectionString = GetMasterConnectionString();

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
                await database.Context.GetService<IMigrator>().MigrateAsync(targetMigration);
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

    private static SqlConnectionStringBuilder GetMasterConnectionString()
    {
        var configured = Environment.GetEnvironmentVariable("CEMS_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(configured))
        {
            return new SqlConnectionStringBuilder
            {
                DataSource = @"localhost\SQLEXPRESS",
                InitialCatalog = "master",
                IntegratedSecurity = true,
                Encrypt = true,
                TrustServerCertificate = true,
                Pooling = false
            };
        }

        SqlConnectionStringBuilder connectionString;
        try
        {
            connectionString = new SqlConnectionStringBuilder(configured);
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("CEMS_TEST_SQLSERVER must be a valid SQL Server connection string.");
        }

        if (string.IsNullOrWhiteSpace(connectionString.DataSource) ||
            !connectionString.InitialCatalog.Equals("master", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrWhiteSpace(connectionString.AttachDBFilename))
        {
            throw new InvalidOperationException(
                "CEMS_TEST_SQLSERVER must specify an authorized SQL Server and the master database without attaching a file.");
        }

        connectionString.Pooling = false;
        return connectionString;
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
