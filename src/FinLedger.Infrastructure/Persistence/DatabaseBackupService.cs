using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Infrastructure.Persistence;

public sealed record DatabaseInfo(
    string Engine,
    string DatabaseName,
    string ServerOrFile,
    string Provider);

/// <summary>
/// Provider-aware database backup and restore. SQL Server uses native
/// BACKUP/RESTORE DATABASE commands; SQLite uses its online backup API so the
/// operations also work in tests and on the MAUI client.
/// </summary>
public static class DatabaseBackupService
{
    public static DatabaseInfo GetInfo(FinLedgerDbContext db)
    {
        var provider = db.Database.ProviderName ?? string.Empty;
        var connection = db.Database.GetDbConnection();

        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            var builder = new SqlConnectionStringBuilder(connection.ConnectionString);
            return new DatabaseInfo("SQL Server", builder.InitialCatalog, builder.DataSource, provider);
        }

        if (provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            var builder = new SqliteConnectionStringBuilder(connection.ConnectionString);
            return new DatabaseInfo("SQLite", Path.GetFileNameWithoutExtension(builder.DataSource), builder.DataSource, provider);
        }

        return new DatabaseInfo("Unknown", connection.Database, connection.DataSource, provider);
    }

    public static string GetDefaultFileName(FinLedgerDbContext db)
    {
        var info = GetInfo(db);
        var extension = info.Engine == "SQLite" ? "db" : "bak";
        var safeName = string.Concat(info.DatabaseName.Select(c =>
            Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return $"{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.{extension}";
    }

    public static async Task BackupAsync(
        FinLedgerDbContext db,
        string destinationPath,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ArgumentException("A backup destination path is required.", nameof(destinationPath));

        var fullPath = Path.GetFullPath(destinationPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        var provider = db.Database.ProviderName ?? string.Empty;
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
            await BackupSqlServerAsync(db, fullPath, ct);
        else if (provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
            await BackupSqliteAsync(db, fullPath, ct);
        else
            throw new NotSupportedException($"Backup is not supported for provider '{provider}'.");
    }

    public static async Task RestoreAsync(
        FinLedgerDbContext db,
        string sourcePath,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            throw new ArgumentException("A backup source path is required.", nameof(sourcePath));

        var fullPath = Path.GetFullPath(sourcePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("The selected backup file does not exist.", fullPath);

        var provider = db.Database.ProviderName ?? string.Empty;
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
            await RestoreSqlServerAsync(db, fullPath, ct);
        else if (provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
            await RestoreSqliteAsync(db, fullPath, ct);
        else
            throw new NotSupportedException($"Restore is not supported for provider '{provider}'.");
    }

    private static async Task BackupSqlServerAsync(
        FinLedgerDbContext db,
        string fullPath,
        CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        var wasOpen = connection.State == ConnectionState.Open;
        if (!wasOpen)
            await connection.OpenAsync(ct);

        try
        {
            var builder = new SqlConnectionStringBuilder(connection.ConnectionString);
            var databaseName = QuoteIdentifier(builder.InitialCatalog);
            var diskPath = QuoteLiteral(fullPath);

            await using var command = connection.CreateCommand();
            command.CommandTimeout = 600;
            command.CommandText =
                $"BACKUP DATABASE {databaseName} TO DISK = N'{diskPath}' " +
                "WITH INIT, CHECKSUM, COMPRESSION, STATS = 10";
            await command.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            if (!wasOpen)
                await connection.CloseAsync();
        }
    }

    private static async Task RestoreSqlServerAsync(
        FinLedgerDbContext db,
        string fullPath,
        CancellationToken ct)
    {
        var liveConnection = db.Database.GetDbConnection();
        if (liveConnection.State == ConnectionState.Open)
            await liveConnection.CloseAsync();

        var builder = new SqlConnectionStringBuilder(liveConnection.ConnectionString);
        var databaseName = QuoteIdentifier(builder.InitialCatalog);
        var diskPath = QuoteLiteral(fullPath);

        var masterBuilder = new SqlConnectionStringBuilder(builder.ConnectionString)
        {
            InitialCatalog = "master"
        };

        await using var connection = new SqlConnection(masterBuilder.ConnectionString);
        await connection.OpenAsync(ct);

        await using var command = connection.CreateCommand();
        command.CommandTimeout = 900;
        command.CommandText =
            $"""
            IF DB_ID(N'{QuoteLiteral(builder.InitialCatalog)}') IS NOT NULL
                ALTER DATABASE {databaseName} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
            RESTORE DATABASE {databaseName} FROM DISK = N'{diskPath}' WITH REPLACE, RECOVERY;
            ALTER DATABASE {databaseName} SET MULTI_USER;
            """;
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task BackupSqliteAsync(
        FinLedgerDbContext db,
        string fullPath,
        CancellationToken ct)
    {
        if (File.Exists(fullPath))
            File.Delete(fullPath);

        var connection = db.Database.GetDbConnection();
        var wasOpen = connection.State == ConnectionState.Open;
        if (!wasOpen)
            await connection.OpenAsync(ct);

        try
        {
            var destinationBuilder = new SqliteConnectionStringBuilder
            {
                DataSource = fullPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Private,
                Pooling = false
            };

            await using var destination = new SqliteConnection(destinationBuilder.ToString());
            await destination.OpenAsync(ct);
            if (connection is not SqliteConnection source)
                throw new InvalidOperationException("The active SQLite connection could not be used for backup.");
            source.BackupDatabase(destination);
        }
        finally
        {
            if (!wasOpen)
                await connection.CloseAsync();
        }
    }

    private static async Task RestoreSqliteAsync(
        FinLedgerDbContext db,
        string fullPath,
        CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State == ConnectionState.Open)
            await connection.CloseAsync();

        var targetConnectionString = connection.ConnectionString;
        var targetBuilder = new SqliteConnectionStringBuilder(targetConnectionString);
        targetBuilder.Pooling = false;

        var sourceBuilder = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        };

        await using var source = new SqliteConnection(sourceBuilder.ToString());
        await source.OpenAsync(ct);
        await using var target = new SqliteConnection(targetBuilder.ToString());
        await target.OpenAsync(ct);
        source.BackupDatabase(target);
    }

    private static string QuoteIdentifier(string identifier)
        => $"[{identifier.Replace("]", "]]")}]";

    private static string QuoteLiteral(string value)
        => value.Replace("'", "''");
}
