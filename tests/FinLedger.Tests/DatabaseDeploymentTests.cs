using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Tests;

/// <summary>
/// Deployment-focused smoke tests: migration discovery, reference-only seeding,
/// idempotent demo seeding, provider-aware backup/restore and the archive DTO.
/// </summary>
public class DatabaseDeploymentTests
{
    [Fact]
    public void Initial_Migration_Is_Discovered_By_The_Design_Time_Factory()
    {
        var factory = new FinLedgerDbContextFactory();
        using var db = factory.CreateDbContext(Array.Empty<string>());

        var migrations = db.Database.GetMigrations().ToList();

        Assert.Contains(migrations, m => m.EndsWith("_InitialCreate", StringComparison.Ordinal));
        Assert.Contains("SQLEXPRESS", factory.CreateDbContext(Array.Empty<string>())
            .Database.GetConnectionString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reference_Seeding_Is_Idempotent_And_Skips_Demo_Financials()
    {
        await using var ctx = await SqliteTestDatabase.CreateAsync();
        var db = ctx.Db;

        await DatabaseInitializer.EnsureReadyAsync(db);
        await DbSeeder.SeedReferenceDataAsync(db);

        Assert.Equal(5, await db.Users.CountAsync());
        Assert.Equal(5, await db.FiscalPeriods.CountAsync());
        Assert.Equal(12, await db.ChartOfAccounts.CountAsync());
        Assert.Equal(9, await db.TaxCodes.CountAsync());
        Assert.Equal(4, await db.AlertRules.CountAsync());

        // Reference profile must not create demonstration money movements.
        Assert.Equal(0, await db.JournalEntries.CountAsync());
        Assert.Equal(0, await db.Bills.CountAsync());
        Assert.Equal(0, await db.Invoices.CountAsync());
        Assert.Equal(0, await db.Payments.CountAsync());
        Assert.Equal(0, await db.ExpenseClaims.CountAsync());
        Assert.Equal(0, await db.Budgets.CountAsync());
        Assert.Equal(0, await db.Customers.CountAsync());
        Assert.Equal(0, await db.Vendors.CountAsync());

        await DbSeeder.SeedReferenceDataAsync(db);

        Assert.Equal(5, await db.Users.CountAsync());
        Assert.Equal(5, await db.FiscalPeriods.CountAsync());
        Assert.Equal(12, await db.ChartOfAccounts.CountAsync());
        Assert.Equal(9, await db.TaxCodes.CountAsync());
        Assert.Equal(4, await db.AlertRules.CountAsync());
    }

    [Fact]
    public async Task Reference_Seeding_Assigns_The_Canonical_Demo_Identities()
    {
        await using var ctx = await SqliteTestDatabase.CreateAsync();
        var db = ctx.Db;

        await DatabaseInitializer.EnsureReadyAsync(db);
        await DbSeeder.SeedReferenceDataAsync(db);

        var users = await db.Users.Include(u => u.Department).ToListAsync();

        var admin = users.Single(u => u.UserName == "superadmin");
        Assert.Equal("Engr. Rainier Luis L. Yray", admin.FullName);
        Assert.Equal("rainier.yray@finledger.ph", admin.Email);
        Assert.Null(admin.Department);

        var accountant = users.Single(u => u.UserName == "accountant");
        Assert.Equal("Elena Cruz, CPA", accountant.FullName);
        Assert.Equal("elena.cruz@finledger.ph", accountant.Email);
        Assert.Equal("Finance & Accounts", accountant.Department?.DepartmentName);

        var manager = users.Single(u => u.UserName == "finmanager");
        Assert.Equal("Marco Reyes, MBA", manager.FullName);
        Assert.Equal("marco.reyes@finledger.ph", manager.Email);
        Assert.Equal("Finance & Accounts", manager.Department?.DepartmentName);

        var clerk = users.Single(u => u.UserName == "clerk");
        Assert.Equal("Liza Santos", clerk.FullName);
        Assert.Equal("liza.santos@finledger.ph", clerk.Email);
        Assert.Equal("IT & Cloud Infra", clerk.Department?.DepartmentName);

        var auditor = users.Single(u => u.UserName == "auditor");
        Assert.Equal("Carlo Mendoza, CIA", auditor.FullName);
        Assert.Equal("carlo.mendoza@finledger.ph", auditor.Email);
        Assert.Null(auditor.Department);

        Assert.Equal("EMP-0001", FinLedger.Desktop.UI.Theme.FormatEmployeeId(admin.UserID));
    }

    [Fact]
    public async Task Demo_Seeding_Runs_Repeatedly_Without_Duplicating_Records()
    {
        await using var ctx = await SqliteTestDatabase.CreateAsync();
        var db = ctx.Db;

        await DatabaseInitializer.EnsureReadyAsync(db);
        await DbSeeder.SeedReferenceDataAsync(db);
        await DbSeeder.SeedDemoDataAsync(db);

        var first = await SnapshotAsync(db);
        Assert.True(first.JournalEntries > 0);
        Assert.True(first.Bills > 0);
        Assert.True(first.Invoices > 0);
        Assert.True(first.Payments > 0);
        Assert.True(first.ExpenseClaims > 0);
        Assert.True(first.Budgets > 0);

        await DbSeeder.SeedDemoDataAsync(db);

        Assert.Equal(first, await SnapshotAsync(db));
    }

    [Fact]
    public async Task Sqlite_Backup_And_Restore_Round_Trips_Data()
    {
        var root = Path.Combine(Path.GetTempPath(), "finledger-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var livePath = Path.Combine(root, "live.db");
        var backupPath = Path.Combine(root, "snapshot.db");

        try
        {
            await using (var live = SqliteTestDatabase.Create(livePath))
            {
                await DatabaseInitializer.EnsureReadyAsync(live.Db);
                await DbSeeder.SeedReferenceDataAsync(live.Db);

                var info = DatabaseBackupService.GetInfo(live.Db);
                Assert.Equal("SQLite", info.Engine);

                await DatabaseBackupService.BackupAsync(live.Db, backupPath);
                Assert.True(File.Exists(backupPath));

                live.Db.Departments.Add(new Department
                {
                    DepartmentCode = "DEPT-TMP",
                    DepartmentName = "Temporary Test Department"
                });
                await live.Db.SaveChangesAsync();
                Assert.Equal(6, await live.Db.Departments.CountAsync());
            }

            await using (var restored = SqliteTestDatabase.Create(livePath))
            {
                await DatabaseBackupService.RestoreAsync(restored.Db, backupPath);
                Assert.Equal(5, await restored.Db.Departments.CountAsync());
                Assert.False(await restored.Db.Departments.AnyAsync(d => d.DepartmentCode == "DEPT-TMP"));
                Assert.Equal(5, await restored.Db.Users.CountAsync());
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Ledger_Archive_Contains_Counts_Without_Credentials()
    {
        await using var ctx = await SqliteTestDatabase.CreateAsync();
        var db = ctx.Db;

        await DatabaseInitializer.EnsureReadyAsync(db);
        await DbSeeder.SeedReferenceDataAsync(db);
        await DbSeeder.SeedDemoDataAsync(db);

        var archive = await new LedgerArchiveService(db).BuildAsync("Test Runner");

        Assert.Equal("FinLedger", archive.Application);
        Assert.Equal("Test Runner", archive.GeneratedBy);
        Assert.Equal(5, archive.Counts.Users);
        Assert.True(archive.Counts.JournalEntries > 0);
        Assert.True(archive.Counts.JournalLines >= archive.Counts.JournalEntries * 2);
        Assert.NotNull(archive.SchemaVersion);

        var serialized = System.Text.Json.JsonSerializer.Serialize(archive);
        Assert.DoesNotContain("PasswordHash", serialized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Database_Maintenance_Requires_SuperAdmin_And_Audits_Success()
    {
        await using var ctx = await SqliteTestDatabase.CreateAsync();
        var db = ctx.Db;

        await DatabaseInitializer.EnsureReadyAsync(db);
        await DbSeeder.SeedReferenceDataAsync(db);

        var superAdmin = await db.Users.SingleAsync(u => u.UserName == "superadmin");
        var auditor = await db.Users.SingleAsync(u => u.UserName == "auditor");
        var service = new DatabaseMaintenanceService(db);

        var root = Path.Combine(Path.GetTempPath(), "finledger-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var backupPath = Path.Combine(root, "maint.db");

        try
        {
            // Auditor is read-only: the write must be rejected and audited.
            var denied = await Assert.ThrowsAsync<DomainException>(
                () => service.BackupAsync(auditor.UserID, backupPath));
            Assert.Equal("FORBIDDEN", denied.Code);
            Assert.False(File.Exists(backupPath));
            Assert.True(await db.AuditLogs.AnyAsync(a =>
                a.ActionType == AuditActionType.UnauthorizedWrite
                && a.UserID == auditor.UserID
                && a.EntityName == "DATABASE"));

            // SuperAdmin may back up, and the success is audited.
            await service.BackupAsync(superAdmin.UserID, backupPath);
            Assert.True(File.Exists(backupPath));
            Assert.True(await db.AuditLogs.AnyAsync(a =>
                a.ActionType == AuditActionType.Update
                && a.UserID == superAdmin.UserID
                && a.EntityName == "DATABASE"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static async Task<(int JournalEntries, int Bills, int Invoices, int Payments, int ExpenseClaims, int Budgets, int Customers, int Vendors)> SnapshotAsync(FinLedgerDbContext db)
        => (
            await db.JournalEntries.CountAsync(),
            await db.Bills.CountAsync(),
            await db.Invoices.CountAsync(),
            await db.Payments.CountAsync(),
            await db.ExpenseClaims.CountAsync(),
            await db.Budgets.CountAsync(),
            await db.Customers.CountAsync(),
            await db.Vendors.CountAsync());

    private sealed class SqliteTestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private SqliteTestDatabase(SqliteConnection connection, FinLedgerDbContext db)
        {
            _connection = connection;
            Db = db;
        }

        public FinLedgerDbContext Db { get; }

        public static Task<SqliteTestDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();
            return Task.FromResult(Create(connection));
        }

        public static SqliteTestDatabase Create(string path)
        {
            var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            return Create(connection);
        }

        private static SqliteTestDatabase Create(SqliteConnection connection)
        {
            var options = new DbContextOptionsBuilder<FinLedgerDbContext>()
                .UseSqlite(connection)
                .Options;
            return new SqliteTestDatabase(connection, new FinLedgerDbContext(options));
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
