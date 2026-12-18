using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FinLedger.Infrastructure.Persistence;

public sealed class DatabaseInitializationOptions
{
    /// <summary>
    /// When true (the default) SQL Server databases are upgraded with EF Core
    /// migrations. SQLite databases always use EnsureCreated because the MAUI
    /// client and the test suite are schema-on-demand environments.
    /// </summary>
    public bool ApplyMigrations { get; init; } = true;
}

/// <summary>
/// Prepares the database before the seeder runs. New SQL Server databases are
/// created from the generated migrations; databases originally created with
/// <c>EnsureCreated</c> are baselined into the migration history so future
/// migrations can be applied without data loss.
/// </summary>
public static class DatabaseInitializer
{
    public static async Task EnsureReadyAsync(
        FinLedgerDbContext db,
        DatabaseInitializationOptions? options = null,
        CancellationToken ct = default)
    {
        options ??= new DatabaseInitializationOptions();
        var provider = db.Database.ProviderName ?? string.Empty;

        if (provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            await db.Database.EnsureCreatedAsync(ct);
            return;
        }

        if (!options.ApplyMigrations)
        {
            await db.Database.EnsureCreatedAsync(ct);
            return;
        }

        await BaselineLegacySqlServerDatabaseAsync(db, ct);
        await db.Database.MigrateAsync(ct);
    }

    private static async Task BaselineLegacySqlServerDatabaseAsync(
        FinLedgerDbContext db,
        CancellationToken ct)
    {
        var provider = db.Database.ProviderName ?? string.Empty;
        if (!provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
            return;

        if (!await db.Database.CanConnectAsync(ct))
            return;

        if (await TableExistsAsync(db, "__EFMigrationsHistory", ct))
            return;

        // A database created by the old EnsureCreated bootstrap has application
        // tables but no migration history. Record the baseline migration instead
        // of re-creating the schema.
        if (!await TableExistsAsync(db, "DEPARTMENTS", ct))
            return;

        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
            BEGIN
                CREATE TABLE [__EFMigrationsHistory] (
                    [MigrationId] nvarchar(150) NOT NULL,
                    [ProductVersion] nvarchar(32) NOT NULL,
                    CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
                );
            END;
            """,
            ct);

        var migrations = db.Database.GetMigrations().ToList();
        if (migrations.Count == 0)
            return;

        var baseline = migrations[0];
        if (await MigrationHistoryContainsAsync(db, baseline, ct))
            return;

        var productVersion = ProductInfo.GetVersion();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES ({baseline}, {productVersion})",
            ct);
    }

    private static async Task<bool> TableExistsAsync(
        FinLedgerDbContext db,
        string tableName,
        CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        var wasOpen = connection.State == ConnectionState.Open;
        if (!wasOpen)
            await connection.OpenAsync(ct);

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT CASE WHEN OBJECT_ID(@qualifiedName, N'U') IS NULL THEN 0 ELSE 1 END";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@qualifiedName";
            parameter.Value = $"[dbo].[{tableName}]";
            command.Parameters.Add(parameter);
            var result = await command.ExecuteScalarAsync(ct);
            return Convert.ToInt32(result) == 1;
        }
        finally
        {
            if (!wasOpen)
                await connection.CloseAsync();
        }
    }

    private static async Task<bool> MigrationHistoryContainsAsync(
        FinLedgerDbContext db,
        string migrationId,
        CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        var wasOpen = connection.State == ConnectionState.Open;
        if (!wasOpen)
            await connection.OpenAsync(ct);

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT COUNT(*) FROM [__EFMigrationsHistory] WHERE [MigrationId] = @migrationId";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@migrationId";
            parameter.Value = migrationId;
            command.Parameters.Add(parameter);
            var result = await command.ExecuteScalarAsync(ct);
            return Convert.ToInt32(result) > 0;
        }
        finally
        {
            if (!wasOpen)
                await connection.CloseAsync();
        }
    }
}
