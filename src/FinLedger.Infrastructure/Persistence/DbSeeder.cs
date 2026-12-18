using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Infrastructure.Persistence;

/// <summary>
/// Controls which seeding profile is applied at startup. Reference data
/// (departments, users, periods, chart of accounts, tax codes and alert rules)
/// is always required. Demo postings are opt-in so a production deployment is
/// never polluted with sample financial transactions.
/// </summary>
public sealed class SeedDataOptions
{
    public bool IncludeDemoData { get; init; } = true;

    /// <summary>
    /// When false the five evaluation accounts (all sharing the well-known demo
    /// password) are not created. Production deployments must provision real
    /// accounts and set their own credentials.
    /// </summary>
    public bool IncludeDefaultCredentials { get; init; } = true;
}

public static class DbSeeder
{
    public const string DemoCustomerCode = "CUST-001";
    public const string DemoOpeningCapitalDescription = "Opening Capital";
    public const string DemoInvoiceNumber = "INV-2026-0001";
    public const string DemoClaimNumber = "CLM-0412";

    /// <summary>
    /// Backwards-compatible entry point: ensures the schema exists, then seeds
    /// reference data and demo data.
    /// </summary>
    public static async Task SeedAsync(FinLedgerDbContext db)
        => await SeedAsync(db, new SeedDataOptions { IncludeDemoData = true });

    public static async Task SeedAsync(FinLedgerDbContext db, SeedDataOptions options)
    {
        await db.Database.EnsureCreatedAsync();
        await SeedReferenceDataAsync(db, options.IncludeDefaultCredentials);
        if (options.IncludeDemoData)
            await SeedDemoDataAsync(db);
    }

    /// <summary>
    /// Seeds only the master/reference records a live system needs. Each record
    /// is matched on its natural key so the method is safe to run repeatedly and
    /// against a partially seeded database.
    /// </summary>
    public static Task SeedReferenceDataAsync(FinLedgerDbContext db)
        => SeedReferenceDataAsync(db, includeDefaultCredentials: true);

    public static async Task SeedReferenceDataAsync(FinLedgerDbContext db, bool includeDefaultCredentials)
    {
        var deptDefs = new[]
        {
            new Department { DepartmentCode = "DEPT-IT", DepartmentName = "IT & Cloud Infra" },
            new Department { DepartmentCode = "DEPT-UTIL", DepartmentName = "Utilities & Comm" },
            new Department { DepartmentCode = "DEPT-FIN", DepartmentName = "Finance & Accounts" },
            new Department { DepartmentCode = "DEPT-GA", DepartmentName = "General & Admin" },
            new Department { DepartmentCode = "DEPT-HR", DepartmentName = "Human Resources" }
        };

        var existingDeptCodes = await db.Departments
            .Select(d => d.DepartmentCode)
            .ToListAsync();
        foreach (var dept in deptDefs.Where(d => !existingDeptCodes.Contains(d.DepartmentCode)))
            db.Departments.Add(dept);
        await db.SaveChangesAsync();

        var departments = await db.Departments.ToDictionaryAsync(d => d.DepartmentCode);
        var itDept = departments["DEPT-IT"];
        var finDept = departments["DEPT-FIN"];

        var userDefs = new (string FullName, string UserName, UserRole Role, string Email, int? DepartmentID)[]
        {
            ("Engr. Rainier Luis L. Yray", "superadmin", UserRole.SuperAdmin, "rainier.yray@finledger.ph", null),
            ("Elena Cruz, CPA", "accountant", UserRole.Accountant, "elena.cruz@finledger.ph", finDept.DepartmentID),
            ("Marco Reyes, MBA", "finmanager", UserRole.FinanceManager, "marco.reyes@finledger.ph", finDept.DepartmentID),
            ("Liza Santos", "clerk", UserRole.OfficeClerk, "liza.santos@finledger.ph", itDept.DepartmentID),
            ("Carlo Mendoza, CIA", "auditor", UserRole.Auditor, "carlo.mendoza@finledger.ph", null)
        };

        var existingUserNames = await db.Users.Select(u => u.UserName).ToListAsync();
        var missingUsers = includeDefaultCredentials
            ? userDefs.Where(u => !existingUserNames.Contains(u.UserName)).ToList()
            : new List<(string FullName, string UserName, UserRole Role, string Email, int? DepartmentID)>();
        if (missingUsers.Count > 0)
        {
            var pwHash = BCrypt.Net.BCrypt.HashPassword("password");
            foreach (var def in missingUsers)
            {
                db.Users.Add(new User
                {
                    FullName = def.FullName,
                    UserName = def.UserName,
                    PasswordHash = pwHash,
                    Email = def.Email,
                    Role = def.Role,
                    DepartmentID = def.DepartmentID
                });
            }
        }

        if (includeDefaultCredentials)
        {
            // Bring databases created by earlier builds up to the canonical
            // demo identities. Only legacy "@finledger.local" accounts are
            // touched so real profile edits made in the app are preserved.
            var seeded = await db.Users
                .Where(u => existingUserNames.Contains(u.UserName))
                .ToListAsync();
            var defByName = userDefs.ToDictionary(d => d.UserName, StringComparer.OrdinalIgnoreCase);
            foreach (var existing in seeded)
            {
                if (!existing.Email.EndsWith("@finledger.local", StringComparison.OrdinalIgnoreCase)) continue;
                if (!defByName.TryGetValue(existing.UserName, out var def)) continue;

                existing.FullName = def.FullName;
                existing.Email = def.Email;
                existing.DepartmentID = def.DepartmentID;
            }
        }

        var periodDefs = new[]
        {
            new FiscalPeriod { PeriodName = "Q1 2026", StartDate = new(2026, 1, 1), EndDate = new(2026, 3, 31), Status = FiscalPeriodStatus.Open },
            new FiscalPeriod { PeriodName = "Q2 2026", StartDate = new(2026, 4, 1), EndDate = new(2026, 6, 30), Status = FiscalPeriodStatus.Open },
            new FiscalPeriod { PeriodName = "Q3 2026", StartDate = new(2026, 7, 1), EndDate = new(2026, 9, 30), Status = FiscalPeriodStatus.Open },
            new FiscalPeriod { PeriodName = "Q4 2026", StartDate = new(2026, 10, 1), EndDate = new(2026, 12, 31), Status = FiscalPeriodStatus.Open },
            new FiscalPeriod { PeriodName = "Q1 2027", StartDate = new(2027, 1, 1), EndDate = new(2027, 3, 31), Status = FiscalPeriodStatus.Open }
        };
        var existingPeriods = await db.FiscalPeriods.Select(p => p.PeriodName).ToListAsync();
        foreach (var period in periodDefs.Where(p => !existingPeriods.Contains(p.PeriodName)))
            db.FiscalPeriods.Add(period);

        var coaDefs = new[]
        {
            new ChartOfAccount { AccountCode = "1110", AccountName = "Cash and Cash Equivalents", AccountType = AccountType.Asset },
            new ChartOfAccount { AccountCode = "1120", AccountName = "Accounts Receivable", AccountType = AccountType.Asset },
            new ChartOfAccount { AccountCode = "1130", AccountName = "Input VAT", AccountType = AccountType.Asset },
            new ChartOfAccount { AccountCode = "2110", AccountName = "Accounts Payable", AccountType = AccountType.Liability },
            new ChartOfAccount { AccountCode = "2120", AccountName = "Output VAT Payable", AccountType = AccountType.Liability },
            new ChartOfAccount { AccountCode = "2130", AccountName = "EWT Payable", AccountType = AccountType.Liability },
            new ChartOfAccount { AccountCode = "2140", AccountName = "Withholding VAT Payable", AccountType = AccountType.Liability },
            new ChartOfAccount { AccountCode = "3100", AccountName = "Retained Earnings & Capital", AccountType = AccountType.Equity },
            new ChartOfAccount { AccountCode = "4100", AccountName = "Service Revenue", AccountType = AccountType.Revenue },
            new ChartOfAccount { AccountCode = "6120", AccountName = "Software Subscriptions", AccountType = AccountType.Expense },
            new ChartOfAccount { AccountCode = "6130", AccountName = "Cloud & Server Hosting", AccountType = AccountType.Expense },
            new ChartOfAccount { AccountCode = "6140", AccountName = "General Operating Expense", AccountType = AccountType.Expense }
        };
        var existingAccounts = await db.ChartOfAccounts.Select(a => a.AccountCode).ToListAsync();
        foreach (var account in coaDefs.Where(a => !existingAccounts.Contains(a.AccountCode)))
            db.ChartOfAccounts.Add(account);

        await db.SaveChangesAsync();

        var accounts = await db.ChartOfAccounts.ToDictionaryAsync(a => a.AccountCode);
        int Acct(string code) => accounts[code].AccountID;

        var taxDefs = new[]
        {
            new TaxCode { Code = "OVAT12", TaxName = "Output VAT 12%", TaxType = TaxType.OutputVAT, Rate = 12.00m, AccountID = Acct("2120") },
            new TaxCode { Code = "IVAT12", TaxName = "Input VAT 12%", TaxType = TaxType.InputVAT, Rate = 12.00m, AccountID = Acct("1130") },
            new TaxCode { Code = "EWT1", TaxName = "EWT 1% - Goods", TaxType = TaxType.EWT, Rate = 1.00m, AccountID = Acct("2130") },
            new TaxCode { Code = "EWT2", TaxName = "EWT 2% - Services", TaxType = TaxType.EWT, Rate = 2.00m, AccountID = Acct("2130") },
            new TaxCode { Code = "EWT5", TaxName = "EWT 5% - Rentals", TaxType = TaxType.EWT, Rate = 5.00m, AccountID = Acct("2130") },
            new TaxCode { Code = "EWT10", TaxName = "EWT 10% - Prof. Fees", TaxType = TaxType.EWT, Rate = 10.00m, AccountID = Acct("2130") },
            new TaxCode { Code = "WVAT5", TaxName = "Withholding VAT 5%", TaxType = TaxType.WithholdingVAT, Rate = 5.00m, AccountID = Acct("2140") },
            new TaxCode { Code = "ZERO", TaxName = "Zero-Rated 0%", TaxType = TaxType.ZeroRated, Rate = 0.00m },
            new TaxCode { Code = "EXEMPT", TaxName = "VAT Exempt 0%", TaxType = TaxType.Exempt, Rate = 0.00m }
        };
        var existingTaxCodes = await db.TaxCodes.Select(t => t.Code).ToListAsync();
        foreach (var tax in taxDefs.Where(t => !existingTaxCodes.Contains(t.Code)))
            db.TaxCodes.Add(tax);

        var ruleDefs = new[]
        {
            new AlertRule { RuleCode = "BUDGET_WARNING", RuleName = "Budget Warning", RuleKind = AlertRuleKind.BudgetWarning, ThresholdValue = 80m, Severity = AlertSeverity.Warning },
            new AlertRule { RuleCode = "BUDGET_EXCEEDED", RuleName = "Budget Exceeded", RuleKind = AlertRuleKind.BudgetExceeded, ThresholdValue = 100m, Severity = AlertSeverity.Critical },
            new AlertRule { RuleCode = "COST_SURGE_QOQ", RuleName = "QoQ Cost Surge", RuleKind = AlertRuleKind.CostSurgeQoQ, ThresholdValue = 15m, Severity = AlertSeverity.Warning },
            new AlertRule { RuleCode = "PREDICTED_OVERRUN", RuleName = "Predicted Overrun", RuleKind = AlertRuleKind.PredictedOverrun, ThresholdValue = 100m, Severity = AlertSeverity.Warning }
        };
        var existingRules = await db.AlertRules.Select(r => r.RuleCode).ToListAsync();
        foreach (var rule in ruleDefs.Where(r => !existingRules.Contains(r.RuleCode)))
            db.AlertRules.Add(rule);

        await db.SaveChangesAsync();

        // Synchronise the runtime module catalog with the compiled module
        // registry. Built-in rows are insert-only so operator changes survive.
        await ModuleCatalogService.SeedBuiltInModulesAsync(db);
    }

    /// <summary>
    /// Seeds the demonstration ledger (customers, vendors, bills, claims, budgets,
    /// an invoice with a partial payment, locked periods and smart alerts). It is
    /// idempotent and intended for development, QA and evaluation environments.
    /// </summary>
    public static async Task SeedDemoDataAsync(FinLedgerDbContext db)
    {
        var departments = await db.Departments.ToDictionaryAsync(d => d.DepartmentCode);
        var itDept = departments["DEPT-IT"];

        var users = await db.Users.ToDictionaryAsync(u => u.UserName);
        int accUser = users["accountant"].UserID;
        int fmUser = users["finmanager"].UserID;
        int clkUser = users["clerk"].UserID;
        int audUser = users["auditor"].UserID;

        var accounts = await db.ChartOfAccounts.ToDictionaryAsync(a => a.AccountCode);
        var taxes = await db.TaxCodes.ToDictionaryAsync(t => t.Code);
        var periods = await db.FiscalPeriods.OrderBy(p => p.StartDate).ToListAsync();
        int Acct(string code) => accounts[code].AccountID;

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.CustomerCode == DemoCustomerCode);
        if (customer is null)
        {
            customer = new Customer
            {
                CustomerCode = DemoCustomerCode,
                CustomerName = "Pacific Meridian Corp.",
                TaxID = "123-456-789-000",
                Email = "ap@pacificmeridian.com.ph",
                ContactNo = "+63 2 8841 2200",
                Address = "18F Meridian Tower, Bonifacio Global City, Taguig",
                PaymentTerms = 30
            };
            db.Customers.Add(customer);
        }
        else
        {
            customer.Email ??= "ap@pacificmeridian.com.ph";
            customer.ContactNo ??= "+63 2 8841 2200";
            customer.Address ??= "18F Meridian Tower, Bonifacio Global City, Taguig";
        }

        var extraCustomers = new[]
        {
            new Customer
            {
                CustomerCode = "CUST-002", CustomerName = "Metro Retail Group",
                TaxID = "234-567-890-000", Email = "finance@metroretail.ph",
                ContactNo = "+63 2 8555 0142", Address = "Metro Plaza, Ortigas Center, Pasig",
                PaymentTerms = 30
            },
            new Customer
            {
                CustomerCode = "CUST-003", CustomerName = "Summit Logistics Inc.",
                TaxID = "345-678-901-000", Email = "billing@summitlogistics.ph",
                ContactNo = "+63 32 233 7788", Address = "Cebu Business Park, Cebu City",
                PaymentTerms = 45
            },
            new Customer
            {
                CustomerCode = "CUST-004", CustomerName = "Barangay Fresh Foods",
                TaxID = "456-789-012-000", Email = "owner@brgyfresh.ph",
                ContactNo = "+63 917 555 8899", Address = "12 Mabini St., Davao City",
                PaymentTerms = 15
            }
        };
        var existingCustomerCodes = await db.Customers.Select(c => c.CustomerCode).ToListAsync();
        foreach (var c in extraCustomers.Where(c => !existingCustomerCodes.Contains(c.CustomerCode)))
            db.Customers.Add(c);

        var cloudHost = await db.Vendors.FirstOrDefaultAsync(v => v.VendorCode == "VEND-001");
        if (cloudHost is null)
        {
            cloudHost = new Vendor
            {
                VendorCode = "VEND-001", VendorName = "CloudHost Inc.",
                TaxID = "987-654-321-000", Email = "ar@cloudhost.com",
                ContactNo = "+63 2 8700 1200", Address = "Level 9, One Global Place, Taguig",
                PaymentTerms = 30
            };
            db.Vendors.Add(cloudHost);
        }
        else
        {
            cloudHost.Email ??= "ar@cloudhost.com";
            cloudHost.ContactNo ??= "+63 2 8700 1200";
            cloudHost.Address ??= "Level 9, One Global Place, Taguig";
        }

        var saasAsia = await db.Vendors.FirstOrDefaultAsync(v => v.VendorCode == "VEND-002");
        if (saasAsia is null)
        {
            saasAsia = new Vendor
            {
                VendorCode = "VEND-002", VendorName = "Enterprise SaaS Asia",
                TaxID = "555-444-333-000", Email = "billing@enterprisesaas.asia",
                ContactNo = "+65 6812 9900", Address = "1 Raffles Place, Singapore",
                PaymentTerms = 30
            };
            db.Vendors.Add(saasAsia);
        }
        else
        {
            saasAsia.Email ??= "billing@enterprisesaas.asia";
            saasAsia.ContactNo ??= "+65 6812 9900";
            saasAsia.Address ??= "1 Raffles Place, Singapore";
        }

        var extraVendors = new[]
        {
            new Vendor
            {
                VendorCode = "VEND-003", VendorName = "Prime Office Supplies",
                TaxID = "567-890-123-000", Email = "sales@primeoffice.ph",
                ContactNo = "+63 2 8123 4567", Address = "88 Quezon Ave., Quezon City",
                PaymentTerms = 30
            },
            new Vendor
            {
                VendorCode = "VEND-004", VendorName = "Manila Power Utilities",
                TaxID = "678-901-234-000", Email = "corporate@manilapower.ph",
                ContactNo = "+63 2 1627 8888", Address = "Meralco Ave., Pasig City",
                PaymentTerms = 20
            },
            new Vendor
            {
                VendorCode = "VEND-005", VendorName = "TalentBridge Consulting",
                TaxID = "789-012-345-000", Email = "invoices@talentbridge.ph",
                ContactNo = "+63 2 7900 4455", Address = "Ayala Triangle, Makati City",
                PaymentTerms = 30
            }
        };
        var existingVendorCodes = await db.Vendors.Select(v => v.VendorCode).ToListAsync();
        foreach (var v in extraVendors.Where(v => !existingVendorCodes.Contains(v.VendorCode)))
            db.Vendors.Add(v);

        await db.SaveChangesAsync();

        var allCustomers = await db.Customers.ToDictionaryAsync(c => c.CustomerCode);
        var allVendors = await db.Vendors.ToDictionaryAsync(v => v.VendorCode);

        var posting = new PostingService(db);
        var rp = new ReceivablesPayablesService(db, posting);
        var expSvc = new ExpenseBudgetService(db, posting);
        int zeroId = taxes["ZERO"].TaxID;

        if (!await db.JournalEntries.AnyAsync(j =>
                j.Description == DemoOpeningCapitalDescription))
        {
            await posting.PostEntryAsync(new(2026, 1, 2), DemoOpeningCapitalDescription, accUser, new[]
            {
                new JournalLineInput(Acct("1110"), null, 5000000m, 0m),
                new JournalLineInput(Acct("3100"), null, 0m, 5000000m)
            });
        }

        async Task PostSeedBillAsync(string no, Vendor vendor, DateOnly date, string accountCode, decimal amount)
        {
            if (await db.Bills.AnyAsync(b => b.BillNumber == no))
                return;

            var bill = new Bill
            {
                BillNumber = no,
                VendorID = vendor.VendorID,
                BillDate = date,
                DueDate = date.AddDays(30),
                Lines =
                {
                    new BillLine
                    {
                        AccountID = Acct(accountCode),
                        DepartmentID = itDept.DepartmentID,
                        TaxID = zeroId,
                        Description = no,
                        Amount = amount
                    }
                }
            };
            db.Bills.Add(bill);
            await db.SaveChangesAsync();
            await rp.PostBillAsync(bill.BillID, accUser);
        }

        // Worked Case A: Software Subscriptions (6120) Q3 400k -> Q4 520k
        await PostSeedBillAsync("BILL-2026-0001", cloudHost, new(2026, 7, 15), "6120", 150000m);
        await PostSeedBillAsync("BILL-2026-0002", saasAsia, new(2026, 8, 1), "6120", 250000m);
        await PostSeedBillAsync("BILL-2026-0003", cloudHost, new(2026, 10, 15), "6120", 240000m);
        await PostSeedBillAsync("BILL-2026-0004", saasAsia, new(2026, 10, 20), "6120", 250000m);

        if (!await db.ExpenseClaims.AnyAsync(c => c.ClaimNumber == DemoClaimNumber))
        {
            var claim = new ExpenseClaim
            {
                ClaimNumber = DemoClaimNumber,
                UserID = clkUser,
                SubmissionDate = new(2026, 11, 5),
                Status = ClaimStatus.Submitted,
                Lines = { new ExpenseLine { AccountID = Acct("6120"), Amount = 30000m, Description = "Cloud Conference" } }
            };
            db.ExpenseClaims.Add(claim);
            await db.SaveChangesAsync();
            await expSvc.ApproveClaimAsync(claim.ClaimID, fmUser, new(2026, 11, 6));
        }

        // Worked Case B: Cloud Hosting (6130) 380k / 400k / 430k / 460k against Q1 2027 budget 470k
        await PostSeedBillAsync("BILL-2026-0005", cloudHost, new(2026, 2, 10), "6130", 380000m);
        await PostSeedBillAsync("BILL-2026-0006", cloudHost, new(2026, 5, 10), "6130", 400000m);
        await PostSeedBillAsync("BILL-2026-0007", cloudHost, new(2026, 8, 10), "6130", 430000m);
        await PostSeedBillAsync("BILL-2026-0008", cloudHost, new(2026, 11, 10), "6130", 460000m);

        var q4 = periods.Single(p => p.PeriodName == "Q4 2026");
        var q1Next = periods.Single(p => p.PeriodName == "Q1 2027");
        var budgetSeeds = new[]
        {
            (PeriodID: q4.PeriodID, AccountID: Acct("6120"), DepartmentID: itDept.DepartmentID, Amount: 600000m),
            (PeriodID: q1Next.PeriodID, AccountID: Acct("6130"), DepartmentID: itDept.DepartmentID, Amount: 470000m),
            (PeriodID: q4.PeriodID, AccountID: Acct("6140"), DepartmentID: departments["DEPT-GA"].DepartmentID, Amount: 300000m),
            (PeriodID: q4.PeriodID, AccountID: Acct("6140"), DepartmentID: departments["DEPT-FIN"].DepartmentID, Amount: 150000m),
            (PeriodID: q1Next.PeriodID, AccountID: Acct("6140"), DepartmentID: departments["DEPT-GA"].DepartmentID, Amount: 320000m),
            (PeriodID: q1Next.PeriodID, AccountID: Acct("6140"), DepartmentID: departments["DEPT-FIN"].DepartmentID, Amount: 160000m)
        };
        foreach (var seed in budgetSeeds)
        {
            var exists = await db.Budgets.AnyAsync(b =>
                b.PeriodID == seed.PeriodID
                && b.AccountID == seed.AccountID
                && b.DepartmentID == seed.DepartmentID);
            if (!exists)
            {
                db.Budgets.Add(new Budget
                {
                    PeriodID = seed.PeriodID,
                    AccountID = seed.AccountID,
                    DepartmentID = seed.DepartmentID,
                    BudgetAmount = seed.Amount
                });
            }
        }
        await db.SaveChangesAsync();

        // Seed a posted invoice + partial payment for demo AR/VAT/aging
        var invoice = await db.Invoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.InvoiceNumber == DemoInvoiceNumber);

        if (invoice is null)
        {
            invoice = new Invoice
            {
                InvoiceNumber = DemoInvoiceNumber,
                CustomerID = customer.CustomerID,
                IssueDate = new DateOnly(2026, 11, 1),
                DueDate = new DateOnly(2026, 12, 1),
                Status = DocumentStatus.Draft,
                Lines =
                {
                    new InvoiceLine
                    {
                        AccountID = Acct("4100"),
                        TaxID = db.TaxCodes.First(t => t.Code == "OVAT12").TaxID,
                        Description = "Consulting & SaaS Platform Services",
                        Quantity = 1m,
                        UnitPrice = 50000m
                    }
                }
            };
            db.Invoices.Add(invoice);
            await db.SaveChangesAsync();
        }
        else if (invoice.Lines.Count == 0)
        {
            invoice.Lines.Add(new InvoiceLine
            {
                AccountID = Acct("4100"),
                TaxID = db.TaxCodes.First(t => t.Code == "OVAT12").TaxID,
                Description = "Consulting & SaaS Platform Services",
                Quantity = 1m,
                UnitPrice = 50000m
            });
            await db.SaveChangesAsync();
        }

        if (invoice.Status == DocumentStatus.Draft)
        {
            await rp.PostInvoiceAsync(invoice.InvoiceID, accUser);
            invoice = await db.Invoices.FirstAsync(i => i.InvoiceID == invoice.InvoiceID);
        }

        if (invoice.Status == DocumentStatus.Posted && !await db.Payments.AnyAsync(p => p.ReferenceNo == "SEED-PAY-1"))
        {
            await rp.RecordPaymentAsync(
                new DateOnly(2026, 11, 15),
                50000m,
                "Bank Transfer",
                Acct("1110"),
                accUser,
                invoiceId: invoice.InvoiceID,
                referenceNo: "SEED-PAY-1");
        }

        // ------------------------------------------------------------------
        // Extended demonstration dataset
        // ------------------------------------------------------------------
        // The core seeds above exercise the smart-budget worked cases. These
        // extra records make every screen meaningful for a live walkthrough: a
        // sales pipeline, draft/posted/part-paid/overdue invoices, VAT and EWT
        // vendor bills with a disbursement, expense claims in each workflow
        // state, extra budgets and a sample Auditor discrepancy. Numbers use a
        // DEMO- prefix so they can never collide with documents generated by
        // the running application.
        var gaDept = departments["DEPT-GA"];
        var finDept = departments["DEPT-FIN"];

        async Task<Invoice> EnsureDemoInvoiceAsync(
            string number, string customerCode, DateOnly issueDate, DateOnly dueDate,
            decimal unitPrice, string description, bool post)
        {
            var inv = await db.Invoices.Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.InvoiceNumber == number);
            if (inv is null)
            {
                inv = new Invoice
                {
                    InvoiceNumber = number,
                    CustomerID = allCustomers[customerCode].CustomerID,
                    IssueDate = issueDate,
                    DueDate = dueDate,
                    Status = DocumentStatus.Draft,
                    Lines =
                    {
                        new InvoiceLine
                        {
                            AccountID = Acct("4100"),
                            TaxID = taxes["OVAT12"].TaxID,
                            Description = description,
                            Quantity = 1m,
                            UnitPrice = unitPrice
                        }
                    }
                };
                db.Invoices.Add(inv);
                await db.SaveChangesAsync();
            }

            if (post && inv.Status == DocumentStatus.Draft)
            {
                await rp.PostInvoiceAsync(inv.InvoiceID, accUser);
                inv = await db.Invoices.FirstAsync(i => i.InvoiceID == inv.InvoiceID);
            }
            return inv;
        }

        async Task<Bill> EnsureDemoBillAsync(
            string number, string vendorCode, DateOnly billDate, string accountCode,
            decimal amount, string taxCode, int? departmentId, int? withholdingTaxId,
            bool post)
        {
            var bill = await db.Bills.Include(b => b.Lines)
                .FirstOrDefaultAsync(b => b.BillNumber == number);
            if (bill is null)
            {
                var vendor = allVendors[vendorCode];
                bill = new Bill
                {
                    BillNumber = number,
                    VendorID = vendor.VendorID,
                    BillDate = billDate,
                    DueDate = billDate.AddDays(Math.Max(0, vendor.PaymentTerms)),
                    WithholdingTaxID = withholdingTaxId,
                    Status = DocumentStatus.Draft,
                    Lines =
                    {
                        new BillLine
                        {
                            AccountID = Acct(accountCode),
                            DepartmentID = departmentId,
                            TaxID = taxes[taxCode].TaxID,
                            Description = number,
                            Amount = amount
                        }
                    }
                };
                db.Bills.Add(bill);
                await db.SaveChangesAsync();
            }

            if (post && bill.Status == DocumentStatus.Draft)
            {
                await rp.PostBillAsync(bill.BillID, accUser);
                bill = await db.Bills.FirstAsync(b => b.BillID == bill.BillID);
            }
            return bill;
        }

        async Task<ExpenseClaim> EnsureDemoClaimAsync(
            string number, int userId, DateOnly submissionDate, ClaimStatus status,
            params (string AccountCode, decimal Amount, string Description)[] lines)
        {
            var claim = await db.ExpenseClaims.Include(c => c.Lines)
                .FirstOrDefaultAsync(c => c.ClaimNumber == number);
            if (claim is not null) return claim;

            claim = new ExpenseClaim
            {
                ClaimNumber = number,
                UserID = userId,
                SubmissionDate = submissionDate,
                Status = status,
                Lines = lines.Select(l => new ExpenseLine
                {
                    AccountID = Acct(l.AccountCode),
                    Amount = l.Amount,
                    Description = l.Description
                }).ToList()
            };
            db.ExpenseClaims.Add(claim);
            await db.SaveChangesAsync();
            return claim;
        }

        var demoInv2 = await EnsureDemoInvoiceAsync("DEMO-INV-2026-0002", "CUST-002",
            new(2026, 10, 5), new(2026, 11, 4), 120000m,
            "Retail POS platform - implementation milestone", post: true);
        await EnsureDemoInvoiceAsync("DEMO-INV-2026-0003", "CUST-004",
            new(2026, 10, 16), new(2026, 11, 15), 40000m,
            "Cold-chain sensor subscription - Q4", post: true);
        await EnsureDemoInvoiceAsync("DEMO-INV-2026-0004", "CUST-003",
            new(2026, 11, 10), new(2026, 12, 25), 80000m,
            "Fleet telematics annual licence", post: true);
        await EnsureDemoInvoiceAsync("DEMO-INV-2026-0005", "CUST-001",
            new(2026, 12, 5), new(2027, 1, 4), 65000m,
            "Consulting retainer - January 2027", post: false);

        if (!await db.Payments.AnyAsync(p => p.ReferenceNo == "DEMO-PAY-2"))
        {
            await rp.RecordPaymentAsync(
                new DateOnly(2026, 10, 20), 50000m, "Bank Transfer",
                Acct("1110"), accUser, invoiceId: demoInv2.InvoiceID, referenceNo: "DEMO-PAY-2");
        }

        var demoBill9 = await EnsureDemoBillAsync("DEMO-BILL-2026-0009", "VEND-003",
            new(2026, 10, 22), "6140", 45000m, "IVAT12", gaDept.DepartmentID, null, post: true);
        await EnsureDemoBillAsync("DEMO-BILL-2026-0010", "VEND-004",
            new(2026, 11, 15), "6140", 30000m, "ZERO", gaDept.DepartmentID, null, post: true);
        await EnsureDemoBillAsync("DEMO-BILL-2026-0011", "VEND-005",
            new(2026, 12, 2), "6140", 120000m, "IVAT12", finDept.DepartmentID,
            taxes["EWT10"].TaxID, post: true);
        await EnsureDemoBillAsync("DEMO-BILL-2026-0012", "VEND-003",
            new(2026, 12, 8), "6140", 18000m, "ZERO", gaDept.DepartmentID, null, post: false);

        if (!await db.Payments.AnyAsync(p => p.ReferenceNo == "DEMO-DISB-1"))
        {
            await rp.RecordPaymentAsync(
                new DateOnly(2026, 11, 5), 50400m, "Bank Transfer",
                Acct("1110"), accUser, billId: demoBill9.BillID, referenceNo: "DEMO-DISB-1");
        }

        await EnsureDemoClaimAsync("DEMO-CLM-0413", clkUser, new(2026, 11, 20),
            ClaimStatus.Submitted,
            ("6140", 12500m, "Client site travel - Visayas audit"));
        await EnsureDemoClaimAsync("DEMO-CLM-0414", clkUser, new(2026, 12, 1),
            ClaimStatus.Draft,
            ("6140", 3200m, "Q4 planning team lunch"));
        var approvedDemoClaim = await EnsureDemoClaimAsync("DEMO-CLM-0415", clkUser, new(2026, 10, 28),
            ClaimStatus.Submitted,
            ("6140", 8000m, "Home-office ergonomic equipment"));
        if (approvedDemoClaim.Status == ClaimStatus.Submitted)
        {
            await expSvc.ApproveClaimAsync(approvedDemoClaim.ClaimID, fmUser,
                new DateOnly(2026, 10, 29), "Receipts verified (demo approval).");
        }

        var dealDefs = new (string Number, string CustomerCode, string Title, DealStage Stage,
            decimal Amount, int Probability, DateOnly Close, DateOnly Created, string Notes)[]
        {
            ("DEMO-DEAL-2026-0001", "CUST-002", "Retail POS modernization", DealStage.Proposal,
                350000m, 60, new(2026, 12, 20), new(2026, 10, 1),
                "Proposal sent to CFO; hardware bundling under review."),
            ("DEMO-DEAL-2026-0002", "CUST-003", "Fleet telematics rollout", DealStage.Qualified,
                220000m, 40, new(2027, 1, 15), new(2026, 10, 15),
                "Technical discovery completed."),
            ("DEMO-DEAL-2026-0003", "CUST-001", "Annual SaaS renewal", DealStage.Won,
                180000m, 100, new(2026, 11, 30), new(2026, 9, 1),
                "Renewal signed for 2027."),
            ("DEMO-DEAL-2026-0004", "CUST-004", "Cold-chain sensor pilot", DealStage.Lead,
                90000m, 20, new(2027, 2, 28), new(2026, 11, 1),
                "Initial interest from the operations head."),
            ("DEMO-DEAL-2026-0005", "CUST-002", "Loyalty analytics add-on", DealStage.Lost,
                60000m, 0, new(2026, 10, 31), new(2026, 9, 10),
                "Lost to the incumbent vendor on price.")
        };
        var existingDealNumbers = await db.SalesDeals.Select(d => d.DealNumber).ToListAsync();
        foreach (var d in dealDefs.Where(d => !existingDealNumbers.Contains(d.Number)))
        {
            db.SalesDeals.Add(new SalesDeal
            {
                DealNumber = d.Number,
                CustomerID = allCustomers[d.CustomerCode].CustomerID,
                Title = d.Title,
                Stage = d.Stage,
                ExpectedAmount = d.Amount,
                WinProbability = d.Probability,
                EstimatedCloseDate = d.Close,
                CreatedDate = d.Created,
                Notes = d.Notes
            });
        }
        await db.SaveChangesAsync();

        // A sample Auditor observation so Finance Managers can see the
        // compliance workflow out of the box. It uses its own rule code so it
        // never interferes with the live AUDITOR_DISCREPANCY rule raised from
        // the Auditor screens.
        var observationRule = await db.AlertRules
            .FirstOrDefaultAsync(r => r.RuleCode == "AUDITOR_OBSERVATION");
        if (observationRule is null)
        {
            observationRule = new AlertRule
            {
                RuleCode = "AUDITOR_OBSERVATION",
                RuleName = "Auditor Observation (Demo)",
                RuleKind = AlertRuleKind.Custom,
                ThresholdValue = 0m,
                Severity = AlertSeverity.Warning,
                TargetRole = nameof(UserRole.FinanceManager),
                Status = RecordStatus.Active
            };
            db.AlertRules.Add(observationRule);
            await db.SaveChangesAsync();
        }

        if (!await db.SystemAlerts.AnyAsync(a =>
                a.RuleID == observationRule.RuleID && a.UserID == fmUser))
        {
            db.SystemAlerts.Add(new SystemAlert
            {
                RuleID = observationRule.RuleID,
                UserID = fmUser,
                Message = "[Sample] Seed Demo: quarter-end review - software subscription costs rose sharply; verify BILL-2026-0003 and BILL-2026-0004.",
                DetailsAndSuggestions = "{\"Source\":\"Seed Demo\",\"Category\":\"Sample\",\"Details\":\"Quarter-end review: software subscription costs rose sharply.\"}",
                IsDismissed = "No"
            });
            db.AuditLogs.Add(new AuditLog
            {
                EntityName = "SYSTEM_ALERTS",
                EntityID = observationRule.RuleCode,
                ActionType = AuditActionType.Insert,
                UserID = audUser,
                NewValues = "{\"Message\":\"Sample auditor observation\"}"
            });
            await db.SaveChangesAsync();
        }

        // Lock Q1-Q3 2026
        var periodsToLock = periods.Where(p => p.PeriodName is "Q1 2026" or "Q2 2026" or "Q3 2026").ToList();
        var lockChanged = false;
        foreach (var period in periodsToLock.Where(p => p.Status != FiscalPeriodStatus.Locked))
        {
            period.Status = FiscalPeriodStatus.Locked;
            lockChanged = true;
        }
        if (lockChanged)
            await db.SaveChangesAsync();

        await new SmartEngineService(db).EvaluateAllAsync(q4.PeriodID, new(2026, 11, 16));
    }
}




