using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FinLedger.Infrastructure.Persistence;

/// <summary>
/// Design-time factory used by <c>dotnet ef</c>. The runtime application builds
/// its own context from appsettings.json; this factory only needs a valid SQL
/// Server connection string to generate or script migrations.
/// </summary>
public sealed class FinLedgerDbContextFactory : IDesignTimeDbContextFactory<FinLedgerDbContext>
{
    public const string DefaultConnectionString =
        "Server=.\\SQLEXPRESS;Database=FinLedgerDB;Trusted_Connection=True;TrustServerCertificate=True;";

    public FinLedgerDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("FINLEDGER_MIGRATION_CONNECTION")
            ?? Environment.GetEnvironmentVariable("FINLEDGER_CONNECTION")
            ?? DefaultConnectionString;

        var options = new DbContextOptionsBuilder<FinLedgerDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new FinLedgerDbContext(options);
    }
}
