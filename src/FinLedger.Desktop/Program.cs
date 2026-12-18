using System.Text.Json;
using FinLedger.Application.Services;
using FinLedger.Desktop.Forms;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        System.Windows.Forms.Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (_, e) => ReportUnhandled(e.Exception, "UI thread");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ReportUnhandled(e.ExceptionObject as Exception, "AppDomain");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ReportUnhandled(e.Exception, "Unobserved task");
            e.SetObserved();
        };

        var cfgPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(cfgPath))
        {
            UiFactory.Error(
                "Configuration file appsettings.json was not found beside the application.\n\n" +
                $"Expected: {cfgPath}",
                "Configuration Error");
            return;
        }

        string connStr;
        bool applyMigrations;
        bool includeDemoData;
        try
        {
            var json = JsonDocument.Parse(File.ReadAllText(cfgPath));

            var databaseSection = json.RootElement.TryGetProperty("Database", out var dbSection)
                ? dbSection
                : default;
            var activeProfile = databaseSection.ValueKind == JsonValueKind.Object
                && databaseSection.TryGetProperty("ActiveProfile", out var profileEl)
                && profileEl.ValueKind == JsonValueKind.String
                    ? profileEl.GetString() ?? "Local"
                    : "Local";

            applyMigrations = !databaseSection.ValueKind.Equals(JsonValueKind.Object)
                || !databaseSection.TryGetProperty("ApplyMigrations", out var migEl)
                || migEl.GetBoolean();
            includeDemoData = !databaseSection.ValueKind.Equals(JsonValueKind.Object)
                || !databaseSection.TryGetProperty("SeedDemoData", out var seedEl)
                || seedEl.GetBoolean();

            var environmentConnection = Environment.GetEnvironmentVariable("FINLEDGER_CONNECTION_STRING");
            if (!string.IsNullOrWhiteSpace(environmentConnection))
            {
                connStr = environmentConnection.Trim();
            }
            else if (string.Equals(activeProfile, "MonsterASP", StringComparison.OrdinalIgnoreCase))
            {
                connStr = CloudSecretStore.Read();
                if (string.IsNullOrWhiteSpace(connStr))
                    throw new InvalidOperationException(
                        "ActiveProfile is 'MonsterASP' but no cloud connection string is stored. " +
                        "Set FINLEDGER_CLOUD_CONN or save it from the Cloud Sync screen.");
            }
            else
            {
                var cs = json.RootElement.GetProperty("ConnectionStrings");
                connStr = (cs.TryGetProperty("Local", out var localEl) ? localEl.GetString() : null)
                    ?? cs.GetProperty("DefaultConnection").GetString()
                    ?? throw new InvalidOperationException("No Local or DefaultConnection string is configured.");
            }
        }
        catch (Exception ex)
        {
            var logPath = AppLogger.LogError(ex, "Startup.Configuration");
            UiFactory.Error(
                "FinLedger could not read appsettings.json.\n\n" +
                $"Fix the file and restart:\n{cfgPath}\n\n{ex.Message}" +
                (string.IsNullOrEmpty(logPath) ? "" : $"\n\nDetails: {logPath}"),
                "Configuration Error");
            return;
        }

        // A production deployment must never receive demo financial postings,
        // even if the checked-in appsettings.json still enables them.
        var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        if (string.Equals(environment, "Production", StringComparison.OrdinalIgnoreCase))
            includeDemoData = false;

        FinLedgerDbContext CreateDb()
        {
            var opts = new DbContextOptionsBuilder<FinLedgerDbContext>().UseSqlServer(connStr).Options;
            return new FinLedgerDbContext(opts);
        }

        try
        {
            using (var db = CreateDb())
            {
                DatabaseInitializer
                    .EnsureReadyAsync(db, new DatabaseInitializationOptions { ApplyMigrations = applyMigrations })
                    .GetAwaiter()
                    .GetResult();

                // Production must never receive the shared demo password or the
                // seeded sample transactions. Real accounts are provisioned by the
                // deployment operator instead.
                var seedEnvironment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
                var isProduction = string.Equals(seedEnvironment, "Production", StringComparison.OrdinalIgnoreCase);

                DbSeeder.SeedReferenceDataAsync(db, includeDefaultCredentials: !isProduction)
                    .GetAwaiter().GetResult();
                if (includeDemoData && !isProduction)
                    DbSeeder.SeedDemoDataAsync(db).GetAwaiter().GetResult();
                else if (isProduction)
                    AppLogger.LogWarning(
                        "Production mode: demo transactions and shared-password accounts were skipped. Provision real users before signing in.",
                        "Startup.Seeding");
            }
        }
        catch (Exception ex)
        {
            var logPath = AppLogger.LogError(ex, "Startup.Database");
            var hint = DescribeStartupFailure(ex, connStr);
            UiFactory.Error(
                "FinLedger could not prepare the database.\n\n" +
                hint +
                (string.IsNullOrEmpty(logPath)
                    ? "\n\nNo log file could be written."
                    : $"\n\nFull details were written to:\n{logPath}"),
                "Database Error");

            // The application cannot run without a database, so exit cleanly
            // instead of presenting a login screen that cannot authenticate.
            return;
        }

        var dashSvc = new DashboardDataService(CreateDb);
        using var smartScheduler = new SmartEngineBackgroundRunner(CreateDb);
        using var cloudSyncScheduler = new CloudSyncBackgroundRunner(CreateDb, connStr);

        while (true)
        {
            using var login = new LoginForm(CreateDb);
            if (login.ShowDialog() != DialogResult.OK || login.AuthenticatedUser is null)
                break;

            using var shell = new MainShellForm(login.AuthenticatedUser, CreateDb, dashSvc, includeDemoData);
            System.Windows.Forms.Application.Run(shell);
            if (!shell.SignedOut)
                break;
        }
    }

    private static void ReportUnhandled(Exception? ex, string source)
    {
        if (ex is null) return;

        string? logPath = null;
        try { logPath = AppLogger.LogError(ex, $"Unhandled.{source}"); }
        catch { /* never let the handler itself crash */ }

        try
        {
            UiFactory.Error(
                "FinLedger encountered an unexpected error.\n\n" +
                $"{ex.Message}\n\n" +
                (string.IsNullOrEmpty(logPath)
                    ? "No log file could be written."
                    : $"Full details were written to:\n{logPath}"),
                "Unexpected Error");
        }
        catch
        {
            // If the UI is unavailable, the log above is the only safe output.
        }
    }

    private static string DescribeStartupFailure(Exception ex, string connectionString)
    {
        var message = ex.GetBaseException().Message;

        if (message.Contains("Cannot open database", StringComparison.OrdinalIgnoreCase)
            || message.Contains("network-related", StringComparison.OrdinalIgnoreCase)
            || message.Contains("could not open a connection", StringComparison.OrdinalIgnoreCase))
        {
            return "The SQL Server instance could not be reached.\n\n" +
                   "1. Confirm SQL Server (SQLEXPRESS) is running.\n" +
                   "2. Confirm the connection string in appsettings.json is correct.\n" +
                   "3. Confirm your Windows account can create/open the FinLedgerDB database.\n\n" +
                   $"Connection: {RedactPassword(connectionString)}\n\n{message}";
        }

        if (message.Contains("permission", StringComparison.OrdinalIgnoreCase))
        {
            return "The database was reached but the current Windows account lacks permission.\n\n" +
                   $"Connection: {RedactPassword(connectionString)}\n\n{message}";
        }

        return "An unexpected database error occurred while preparing FinLedgerDB.\n\n" +
               $"Connection: {RedactPassword(connectionString)}\n\n{message}";
    }

    private static string RedactPassword(string connectionString)
    {
        try
        {
            var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
            if (!string.IsNullOrEmpty(builder.Password))
                builder.Password = "********";
            return builder.ConnectionString;
        }
        catch
        {
            return "(connection string could not be parsed)";
        }
    }
}



