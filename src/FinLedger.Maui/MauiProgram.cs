using FinLedger.Application.Interfaces;
using FinLedger.Application.Services;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinLedger.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        var dbPath = Path.Combine(FileSystem.AppDataDirectory, "finledger.db");
        var connStr = $"Data Source={dbPath}";
        builder.Services.AddDbContext<FinLedgerDbContext>(options =>
            options.UseSqlite(connStr));

        builder.Services.AddScoped<IFinLedgerDbContext>(sp => sp.GetRequiredService<FinLedgerDbContext>());
        builder.Services.AddSingleton<AppSession>();
        builder.Services.AddTransient<AppShell>();
        builder.Services.AddScoped<AuthService>();
        builder.Services.AddScoped<SmartEngineService>();
        builder.Services.AddScoped<PostingService>();
        builder.Services.AddScoped<ReceivablesPayablesService>();
        builder.Services.AddScoped<ExpenseBudgetService>();
        builder.Services.AddScoped<BudgetService>();
        builder.Services.AddScoped<ReportingService>();
        builder.Services.AddScoped<UsersAdminService>();
        builder.Services.AddScoped<FiscalPeriodService>();
        builder.Services.AddScoped<DepartmentsService>();
        builder.Services.AddScoped<CustomersService>();
        builder.Services.AddScoped<VendorsService>();
        builder.Services.AddScoped<ChartOfAccountsService>();
        builder.Services.AddScoped<TaxCodesService>();
        builder.Services.AddSingleton<FinLedger.Maui.Services.DashboardDataService>(sp =>
        {
            return new FinLedger.Maui.Services.DashboardDataService(() => sp.GetRequiredService<FinLedgerDbContext>());
        });
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<ChartOfAccountsPage>();
        builder.Services.AddTransient<EditAccountPage>();
        builder.Services.AddTransient<NewAccountPage>();
        builder.Services.AddTransient<CustomersPage>();
        builder.Services.AddTransient<VendorsPage>();
        builder.Services.AddTransient<InvoicesPage>();
        builder.Services.AddTransient<InvoiceDetailsPage>();
        builder.Services.AddTransient<NewInvoicePage>();
        builder.Services.AddTransient<EditDraftInvoicePage>();
        builder.Services.AddTransient<BillsPage>();
        builder.Services.AddTransient<BillDetailsPage>();
        builder.Services.AddTransient<NewBillPage>();
        builder.Services.AddTransient<EditDraftBillPage>();
        builder.Services.AddTransient<JournalEntriesPage>();
        builder.Services.AddTransient<NewJournalEntryPage>();
        builder.Services.AddTransient<JournalEntryDetailsPage>();
        builder.Services.AddTransient<ExpenseClaimsPage>();
        builder.Services.AddTransient<NewExpenseClaimPage>();
        builder.Services.AddTransient<ExpenseClaimDetailsPage>();
        builder.Services.AddTransient<BudgetsPage>();
        builder.Services.AddTransient<NewBudgetPage>();
        builder.Services.AddTransient<BudgetVsActualPage>();
        builder.Services.AddTransient<QoQComparisonPage>();
        builder.Services.AddTransient<ProjectionsPage>();
        builder.Services.AddTransient<AlertRulesPage>();
        builder.Services.AddTransient<PaymentsPage>();
        builder.Services.AddTransient<RecordPaymentPage>();
        builder.Services.AddTransient<SystemAlertsPage>();
        builder.Services.AddTransient<AgingPage>();
        builder.Services.AddTransient<FinancialStatementsPage>();
        builder.Services.AddTransient<TaxSummaryPage>();
        builder.Services.AddTransient<NewCustomerPage>();
        builder.Services.AddTransient<EditCustomerPage>();
        builder.Services.AddTransient<NewVendorPage>();
        builder.Services.AddTransient<EditVendorPage>();
        builder.Services.AddTransient<DepartmentsPage>();
        builder.Services.AddTransient<NewDepartmentPage>();
        builder.Services.AddTransient<EditDepartmentPage>();
        builder.Services.AddTransient<TaxCodesPage>();
        builder.Services.AddTransient<NewTaxCodePage>();
        builder.Services.AddTransient<EditTaxCodePage>();
        builder.Services.AddTransient<FiscalPeriodsPage>();
        builder.Services.AddTransient<NewFiscalPeriodPage>();
        builder.Services.AddTransient<EditFiscalPeriodPage>();
        builder.Services.AddTransient<UsersPage>();
        builder.Services.AddTransient<NewUserPage>();
        builder.Services.AddTransient<EditUserPage>();
        builder.Services.AddTransient<AuditTrailPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        var app = builder.Build();

        // Ensure DB created, then seed reference data. Demo financials are only
        // loaded in Debug builds so a release client never fabricates postings.
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FinLedgerDbContext>();
            DatabaseInitializer.EnsureReadyAsync(db).GetAwaiter().GetResult();
            DbSeeder.SeedReferenceDataAsync(db).GetAwaiter().GetResult();
#if DEBUG
            DbSeeder.SeedDemoDataAsync(db).GetAwaiter().GetResult();
#endif
        }

        return app;
    }
}
