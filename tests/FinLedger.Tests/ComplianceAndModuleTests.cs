using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Tests;

/// <summary>
/// Statutory compliance and modular-architecture regression tests: module
/// registry navigation, CRM quote-to-invoice conversion, BIR EOPT tax buckets,
/// ATC mapping, TIN validation/masking, posted-document immutability and the
/// PFRS/PAS 1 balance-sheet equation.
/// </summary>
public class ComplianceAndModuleTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly FinLedgerDbContext _db;

    public ComplianceAndModuleTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var opts = new DbContextOptionsBuilder<FinLedgerDbContext>().UseSqlite(_conn).Options;
        _db = new FinLedgerDbContext(opts);
        DbSeeder.SeedAsync(_db).GetAwaiter().GetResult();
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    [Fact]
    public void Module_Registry_Registers_All_Built_In_Modules_And_The_Crm_Addon()
    {
        var registry = ModuleRegistry.Default;
        var ids = registry.Modules.Select(m => m.ModuleId).ToList();

        Assert.Contains("MOD_SECURITY", ids);
        Assert.Contains("MOD_GL", ids);
        Assert.Contains("MOD_AR_AP", ids);
        Assert.Contains("MOD_EXPENSES", ids);
        Assert.Contains("MOD_INSIGHTS", ids);
        Assert.Contains("MOD_CLOUD", ids);
        Assert.Contains("MOD_CRM", ids);
        Assert.True(registry.IsModuleEnabled("MOD_CRM"));

        var crm = registry.Find("MOD_CRM");
        Assert.NotNull(crm);
        Assert.Equal("Sales & CRM", crm!.DisplayName);
        var item = Assert.Single(crm.MenuItems);
        Assert.Equal("Sales & CRM", item.Title);
        Assert.Equal(VectorIconKind.Users, item.Icon);
    }

    [Fact]
    public async Task Module_Catalog_Seeds_Built_In_Modules_And_SuperAdmin_Manager()
    {
        var modules = await ModuleCatalogService.GetModulesAsync(_db);

        Assert.Equal(ModuleRegistry.Default.Modules.Count, modules.Count);
        Assert.All(modules, m => Assert.True(m.IsBuiltIn));

        var security = modules.Single(m => m.ModuleCode == "MOD_SECURITY");
        Assert.Contains(security.Features, f => f.Route == "Module Manager");

        var nav = ModuleCatalogService.GetNavigation(_db, UserRole.SuperAdmin);
        Assert.Contains(nav, n => n.Route == "Module Manager" && !n.IsCustom);
        Assert.DoesNotContain(nav, n => n.Route == "Sales & CRM");
    }

    [Fact]
    public async Task SuperAdmin_Can_Assemble_A_Custom_Module_With_Features_And_Role_Access()
    {
        var admin = await _db.Users.FirstAsync(u => u.UserName == "superadmin");

        var moduleId = await ModuleCatalogService.CreateCustomModuleAsync(
            _db, admin.UserID,
            "Inventory & Warehouse", "Stock control and physical counts",
            nameof(VectorIconKind.Building), "1.0.0",
            new[] { UserRole.SuperAdmin, UserRole.OfficeClerk },
            isLicensed: true, isEnabled: true, sortOrder: 900);

        await ModuleCatalogService.AddFeatureAsync(
            _db, moduleId, admin.UserID,
            "Stock Count Sheet", "Count physical stock",
            route: null, externalUrl: "https://example.com/stock",
            owner: "Warehouse", sortOrder: 10, isEnabled: true);

        var clerkNav = ModuleCatalogService.GetNavigation(_db, UserRole.OfficeClerk);
        Assert.Contains(clerkNav, n => n.IsCustom && n.Title == "Inventory & Warehouse");
        Assert.True(ModuleCatalogService.CanAccess(_db, UserRole.OfficeClerk, "Inventory & Warehouse"));
        Assert.False(ModuleCatalogService.CanAccess(_db, UserRole.Accountant, "Inventory & Warehouse"));

        var stored = await ModuleCatalogService.GetModuleAsync(_db, moduleId);
        Assert.NotNull(stored);
        Assert.Equal("CUSTOM_INVENTORY_WAREHOUSE", stored!.ModuleCode);
        var feature = Assert.Single(stored.Features);
        Assert.Equal("https://example.com/stock", feature.ExternalUrl);

        await ModuleCatalogService.SetModuleEnabledAsync(_db, moduleId, false, admin.UserID);
        Assert.DoesNotContain(
            ModuleCatalogService.GetNavigation(_db, UserRole.OfficeClerk),
            n => n.IsCustom);

        await ModuleCatalogService.DeleteCustomModuleAsync(_db, moduleId, admin.UserID);
        Assert.False(await _db.SystemModules.AnyAsync(m => m.ModuleID == moduleId));
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.EntityName == "SYSTEM_MODULES"));
    }

    [Fact]
    public async Task Custom_Module_Tables_Are_Namespaced_Additive_And_Linked_To_Core_Tables()
    {
        var admin = await _db.Users.FirstAsync(u => u.UserName == "superadmin");
        var moduleId = await ModuleCatalogService.CreateCustomModuleAsync(
            _db, admin.UserID,
            "Warranty Desk", "After-sales warranty tracking",
            nameof(VectorIconKind.Shield), "1.0.0",
            new[] { UserRole.SuperAdmin }, isLicensed: true, isEnabled: true, sortOrder: 910);

        var created = await ModuleDataTableService.CreateTableAsync(
            _db, moduleId, admin.UserID,
            "Warranty Claims", "Customer warranty claims",
            new[]
            {
                new ModuleTableColumnDraft("ClaimNote", ModuleColumnType.Text, 200, true),
                new ModuleTableColumnDraft("RepairCost", ModuleColumnType.Currency, 0, false),
                new ModuleTableColumnDraft("ReceivedOn", ModuleColumnType.Date, 0, false)
            },
            ModuleDataTableService.LinkableTables.First(t => t.TableName == "CUSTOMERS"));

        Assert.StartsWith("MOD_", created.TableName);
        Assert.Contains("CUSTOMERS", created.LinkedTo);
        Assert.Equal(4, created.ColumnCount);
        Assert.Contains(created.Columns, c =>
            c.Name == "CustomerId" && c.ReferenceTable == "CUSTOMERS" && c.ReferenceColumn == "CustomerID");

        using (var cmd = _conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
            cmd.Parameters.AddWithValue("$name", created.TableName);
            Assert.Equal(1, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
        }

        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "MODULE_TABLES"
            && a.ActionType == AuditActionType.Insert
            && a.NewValues!.Contains(created.TableName)));

        // A module that owns physical data tables cannot be deleted, because
        // that would orphan the table and its records.
        var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ModuleCatalogService.DeleteCustomModuleAsync(_db, moduleId, admin.UserID));
        Assert.Contains("data tables", blocked.Message, StringComparison.OrdinalIgnoreCase);

        var reloaded = await ModuleDataTableService.GetTablesAsync(_db, moduleId);
        var stored = Assert.Single(reloaded);
        Assert.Equal(created.TableName, stored.TableName);
    }

    [Fact]
    public void Navigation_Is_Role_Filtered_For_The_Crm_Module()
    {
        var accountant = ModuleRegistry.Default.GetNavigationForRole(UserRole.Accountant).Select(i => i.Title).ToList();
        Assert.Contains("Sales & CRM", accountant);
        Assert.Contains("Invoices (AR)", accountant);

        var manager = ModuleRegistry.Default.GetNavigationForRole(UserRole.FinanceManager).Select(i => i.Title).ToList();
        Assert.Contains("Sales & CRM", manager);

        var admin = ModuleRegistry.Default.GetNavigationForRole(UserRole.SuperAdmin).Select(i => i.Title).ToList();
        Assert.DoesNotContain("Sales & CRM", admin);
        Assert.Contains("Users & Roles", admin);

        var clerk = ModuleRegistry.Default.GetNavigationForRole(UserRole.OfficeClerk).Select(i => i.Title).ToList();
        Assert.DoesNotContain("Sales & CRM", clerk);
        Assert.Contains("New Expense Claim", clerk);

        var auditor = ModuleRegistry.Default.GetNavigationForRole(UserRole.Auditor).Select(i => i.Title).ToList();
        Assert.DoesNotContain("Sales & CRM", auditor);
        Assert.Contains("Audit Trail", auditor);
        Assert.Contains("Journal Entries", auditor);
        Assert.Contains("Invoices (AR)", auditor);
        Assert.Contains("Vendor Bills (AP)", auditor);
    }

    [Fact]
    public async Task Auditor_Discrepancy_Flag_Routes_Warning_To_Finance_Manager()
    {
        var auditor = await _db.Users.FirstAsync(u => u.Role == UserRole.Auditor);
        var manager = await _db.Users.FirstAsync(u => u.Role == UserRole.FinanceManager);

        var recipients = await new DiscrepancyService(_db).FlagAsync(
            auditor.UserID, "Journal Entries", "Unreconciled Bank Difference",
            "Bank statement differs from the GL by ₱1,250.00 on 2026-12-13.");

        Assert.Equal(1, recipients);
        var alert = await _db.SystemAlerts
            .Include(a => a.Rule)
            .FirstAsync(a => a.UserID == manager.UserID && a.Rule.RuleCode == DiscrepancyService.RuleCode);
        Assert.Equal(AlertSeverity.Warning, alert.Rule.Severity);
        Assert.Contains("Unreconciled Bank Difference", alert.Message);

        var accountant = await _db.Users.FirstAsync(u => u.Role == UserRole.Accountant);
        await Assert.ThrowsAsync<DomainException>(() => new DiscrepancyService(_db).FlagAsync(
            accountant.UserID, "Journal Entries", "Unusual Account Balance", "Not allowed."));

        var clerk = await _db.Users.FirstAsync(u => u.Role == UserRole.OfficeClerk);
        await Assert.ThrowsAsync<DomainException>(() => new DiscrepancyService(_db).FlagAsync(
            clerk.UserID, "Journal Entries", "Unusual Account Balance", "Not allowed."));
    }

    [Fact]
    public async Task Won_Deal_Converts_To_Draft_Invoice_Only_Once()
    {
        var customer = await _db.Customers.FirstAsync(c => c.CustomerCode == DbSeeder.DemoCustomerCode);
        var svc = new SalesCrmService(_db, new ReceivablesPayablesService(_db, new PostingService(_db)));

        var deal = await svc.CreateDealAsync(
            customer.CustomerID, "Modernisation retainer", 125000m, 90,
            new DateOnly(2026, 12, 31), DealStage.Won, actorUserId: 2, notes: "SIGNED");

        var invoice = await svc.ConvertDealToInvoiceAsync(deal.DealID, 2);

        Assert.StartsWith("INV-", invoice.InvoiceNumber);
        Assert.Equal(DocumentStatus.Draft, invoice.Status);
        Assert.Equal(deal.DealID, (await _db.SalesDeals.FirstAsync(d => d.DealID == deal.DealID)).DealID);
        Assert.Equal(invoice.InvoiceID, (await _db.SalesDeals.FirstAsync(d => d.DealID == deal.DealID)).ConvertedInvoiceID);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "SALES_DEALS" && a.EntityID == deal.DealID.ToString()));

        var again = await Assert.ThrowsAsync<DomainException>(
            () => svc.ConvertDealToInvoiceAsync(deal.DealID, 2));
        Assert.Contains("already been converted", again.Message);
    }

    [Fact]
    public async Task Eopt_Vat_Buckets_Equal_Gross_Total_For_Seeded_Invoice()
    {
        var invoice = await _db.Invoices
            .Include(i => i.Lines).ThenInclude(l => l.TaxCode)
            .FirstAsync(i => i.InvoiceNumber == DbSeeder.DemoInvoiceNumber);

        var tax = BirCompliance.CalculateInvoice(invoice);

        Assert.True(tax.VatableSales > 0);
        Assert.Equal(tax.VatableSales + tax.VatExemptSales + tax.ZeroRatedSales + tax.VatAmount, tax.GrossTotal);
        Assert.Equal(Math.Round(tax.VatableSales * 0.12m, 2, MidpointRounding.AwayFromZero), tax.VatAmount);
        Assert.Equal(tax.VatableSales + tax.VatExemptSales + tax.ZeroRatedSales, tax.NetOfVat);
    }

    [Fact]
    public void Bir_Atc_Mapping_Matches_Official_Alphanumeric_Tax_Codes()
    {
        Assert.Equal("WI158", BirCompliance.AtcFor("EWT1"));
        Assert.Equal("WC157", BirCompliance.AtcFor("EWT2"));
        Assert.Equal("WC100", BirCompliance.AtcFor("EWT5"));
        Assert.Equal("WI011", BirCompliance.AtcFor("EWT10"));
        Assert.Equal("WB080", BirCompliance.AtcFor("WVAT5"));
        Assert.Null(BirCompliance.AtcFor("NOT-A-CODE"));
    }

    [Fact]
    public void Philippine_Tin_Validation_And_Masking_Follow_Bir_Rules()
    {
        Assert.True(BirCompliance.IsValidPhilippineTin("123-456-789"));
        Assert.True(BirCompliance.IsValidPhilippineTin("123456789000"));
        Assert.False(BirCompliance.IsValidPhilippineTin(null));
        Assert.False(BirCompliance.IsValidPhilippineTin("12345"));
        Assert.False(BirCompliance.IsValidPhilippineTin("000-000-000"));

        Assert.Equal("123-***-***-000", BirCompliance.MaskTin("123-456-789-000"));
        Assert.Equal("123-***-***", BirCompliance.MaskTin("123456789"));
        Assert.DoesNotContain("456", BirCompliance.MaskTin("123-456-789-000"));
    }

    [Fact]
    public async Task Customer_Creation_Rejects_Missing_Or_Invalid_Tin()
    {
        var customers = new CustomersService(_db);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            customers.CreateAsync("CUST-NO-TIN", "No TIN Corp", null, null, null, null, 30, 2));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            customers.CreateAsync("CUST-BAD-TIN", "Bad TIN Corp", null, "12-34", null, null, 30, 2));

        var created = await customers.CreateAsync(
            "CUST-GOOD-TIN", "Good TIN Corp", null, "111-222-333-000", null, null, 30, 2);
        Assert.Equal("111-222-333-000", created.TaxID);

        var log = await _db.AuditLogs
            .Where(a => a.EntityName == "CUSTOMERS" && a.EntityID == created.CustomerID.ToString())
            .OrderByDescending(a => a.LogID)
            .FirstAsync();
        Assert.NotNull(log.NewValues);
        Assert.Contains("111-***-***-000", log.NewValues);
        Assert.DoesNotContain("222", log.NewValues);
    }

    [Fact]
    public async Task Posted_Documents_Are_Immutable_And_Audit_Logs_Are_Append_Only()
    {
        var posted = await _db.Invoices.FirstAsync(i => i.Status == DocumentStatus.Posted);

        posted.DueDate = posted.DueDate.AddDays(5);
        var immutable = await Assert.ThrowsAsync<DomainException>(() => _db.SaveChangesAsync());
        Assert.Equal(BirCompliance.PostedDocumentImmutableMessage, immutable.Message);
        _db.Entry(posted).State = EntityState.Unchanged;

        var log = await _db.AuditLogs.FirstAsync();
        log.EntityName = "TAMPERED";
        var appendOnly = await Assert.ThrowsAsync<DomainException>(() => _db.SaveChangesAsync());
        Assert.Contains("AUDIT_LOGS", appendOnly.Message);
        _db.Entry(log).State = EntityState.Unchanged;
    }

    [Fact]
    public async Task Balance_Sheet_Is_Grouped_And_Balanced_Under_Pfrs()
    {
        var bs = await new ReportingService(_db).GetBalanceSheetAsync(new DateOnly(2026, 12, 31));

        Assert.Equal(bs.Assets.Count, bs.CurrentAssets.Count + bs.NonCurrentAssets.Count);
        Assert.Equal(bs.Liabilities.Count, bs.CurrentLiabilities.Count + bs.NonCurrentLiabilities.Count);
        Assert.Equal(bs.TotalCurrentAssets, bs.CurrentAssets.Sum(a => a.Amount));
        Assert.Equal(bs.TotalCurrentLiabilities, bs.CurrentLiabilities.Sum(l => l.Amount));
        Assert.Equal(bs.TotalCurrentAssets - bs.TotalCurrentLiabilities, bs.NetWorkingCapital);
        Assert.Equal(bs.TotalAssets, bs.TotalLiabilities + bs.TotalEquityWithNetIncome);
        Assert.True(bs.IsBalanced);
    }

    [Fact]
    public async Task Bir_2307_Summary_Maps_Withholding_Bills_To_Atc_And_Totals()
    {
        var rp = new ReceivablesPayablesService(_db, new PostingService(_db));
        var expAcct = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6140");
        var ivat = await _db.TaxCodes.FirstAsync(t => t.Code == "IVAT12");
        var ewt2 = await _db.TaxCodes.FirstAsync(t => t.Code == "EWT2");
        var vendor = await _db.Vendors.FirstAsync(v => v.VendorCode == "VEND-001");
        var period = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");

        var bill = new Bill
        {
            BillNumber = "BILL-2307-TEST",
            VendorID = vendor.VendorID,
            BillDate = new DateOnly(2026, 11, 10),
            DueDate = new DateOnly(2026, 12, 10),
            WithholdingTaxID = ewt2.TaxID,
            Lines =
            {
                new BillLine
                {
                    AccountID = expAcct.AccountID, DepartmentID = 1, TaxID = ivat.TaxID,
                    Description = "Professional services", Amount = 100000m
                }
            }
        };
        _db.Bills.Add(bill);
        await _db.SaveChangesAsync();
        await rp.PostBillAsync(bill.BillID, 2);

        var summary = await new ReportingService(_db).GetBir2307SummaryAsync(vendor.VendorID, period.PeriodID);

        Assert.Equal(BirCompliance.CompanyTin, summary.PayorTin);
        Assert.Equal(vendor.TaxID, summary.PayeeTin);
        var line = Assert.Single(summary.Lines);
        Assert.Equal("EWT2", line.TaxCode);
        Assert.Equal("WC157", line.ATC);
        Assert.Equal(100000m, line.IncomePayment);
        Assert.Equal(2000m, line.TaxWithheld);
        Assert.Equal(2000m, summary.TotalTaxWithheld);
    }
}
