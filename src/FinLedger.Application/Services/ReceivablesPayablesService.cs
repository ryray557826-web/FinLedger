using System.Text.Json;
using FinLedger.Application.DTOs;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class ReceivablesPayablesService
{
    private readonly IFinLedgerDbContext _db;
    private readonly PostingService _posting;
    private readonly SmartEngineService? _smart;

    public ReceivablesPayablesService(
        IFinLedgerDbContext db,
        PostingService posting,
        SmartEngineService? smart = null)
    {
        _db = db;
        _posting = posting;
        _smart = smart;
    }

    private async Task EvaluateAlertsAsync(DateOnly postingDate)
    {
        if (_smart is not null)
            await _smart.EvaluateForDateAsync(postingDate);
    }

    private async Task<int> ControlAccountAsync(string code) =>
        (await _db.ChartOfAccounts.FirstOrDefaultAsync(a => a.AccountCode == code && a.Status == RecordStatus.Active))?.AccountID
        ?? throw DomainException.RuleViolation($"Control account {code} missing.");

    public async Task<Invoice> CreateDraftInvoiceAsync(
        int customerId,
        DateOnly issueDate,
        DateOnly dueDate,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "INVOICES", "create a draft invoice", ActorGuard.AccountingWriteRoles);

        if (dueDate < issueDate)
            throw DomainException.RuleViolation("Due Date must be on or after Issue Date.");

        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.CustomerID == customerId && c.Status == RecordStatus.Active)
            ?? throw DomainException.NotFound("Active customer not found.");

        var invoiceNumber = await _posting.GenerateDocNumberAsync("INV", issueDate.Year);
        var inv = new Invoice
        {
            InvoiceNumber = invoiceNumber,
            CustomerID = customer.CustomerID,
            IssueDate = issueDate,
            DueDate = dueDate,
            Status = DocumentStatus.Draft
        };
        _db.Invoices.Add(inv);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "Invoice",
            EntityID = inv.InvoiceID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new
            {
                inv.InvoiceNumber,
                inv.CustomerID,
                inv.IssueDate,
                inv.DueDate,
                Status = inv.Status.ToString()
            })
        });
        await _db.SaveChangesAsync();
        return inv;
    }

    /// <summary>
    /// Creates a Draft sales invoice together with its lines in one atomic step.
    /// </summary>
    public async Task<Invoice> CreateDraftInvoiceAsync(
        int customerId,
        DateOnly issueDate,
        DateOnly dueDate,
        IReadOnlyList<InvoiceLineInput> lines,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "INVOICES", "create a draft invoice", ActorGuard.AccountingWriteRoles);

        if (dueDate < issueDate)
            throw DomainException.RuleViolation("Due Date must be on or after Issue Date.");
        if (lines.Count == 0)
            throw DomainException.RuleViolation("Invoice must have at least one line.");

        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.CustomerID == customerId && c.Status == RecordStatus.Active)
            ?? throw DomainException.NotFound("Active customer not found.");

        await ValidateInvoiceLinesAsync(lines);

        var invoiceNumber = await _posting.GenerateDocNumberAsync("INV", issueDate.Year);
        var inv = new Invoice
        {
            InvoiceNumber = invoiceNumber,
            CustomerID = customer.CustomerID,
            IssueDate = issueDate,
            DueDate = dueDate,
            Status = DocumentStatus.Draft,
            Lines = lines.Select(l => new InvoiceLine
            {
                AccountID = l.AccountID,
                TaxID = l.TaxID,
                Description = l.Description.Trim(),
                Quantity = l.Quantity,
                UnitPrice = l.UnitPrice
            }).ToList()
        };
        _db.Invoices.Add(inv);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "INVOICES",
            EntityID = inv.InvoiceID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new
            {
                inv.InvoiceNumber,
                inv.CustomerID,
                inv.IssueDate,
                inv.DueDate,
                Status = inv.Status.ToString(),
                LineCount = inv.Lines.Count,
                Total = inv.Lines.Sum(l =>
                    Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero))
            })
        });
        await _db.SaveChangesAsync();
        return inv;
    }

    public async Task<Bill> CreateDraftBillAsync(
        int vendorId,
        DateOnly billDate,
        DateOnly dueDate,
        int actorUserId)
    {        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "BILLS", "create a draft bill", ActorGuard.AccountingWriteRoles);

        if (dueDate < billDate)
            throw DomainException.RuleViolation("Due Date must be on or after Bill Date.");

        var vendor = await _db.Vendors
            .FirstOrDefaultAsync(v => v.VendorID == vendorId && v.Status == RecordStatus.Active)
            ?? throw DomainException.NotFound("Active vendor not found.");

        var billNumber = await _posting.GenerateDocNumberAsync("BILL", billDate.Year);
        var bill = new Bill
        {
            BillNumber = billNumber,
            VendorID = vendor.VendorID,
            BillDate = billDate,
            DueDate = dueDate,
            Status = DocumentStatus.Draft
        };
        _db.Bills.Add(bill);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "Bill",
            EntityID = bill.BillID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new
            {
                bill.BillNumber,
                bill.VendorID,
                bill.BillDate,
                bill.DueDate,
                Status = bill.Status.ToString()
            })
        });
        await _db.SaveChangesAsync();
        return bill;
    }

    /// <summary>
    /// Creates a Draft vendor bill together with its lines and optional withholding
    /// tax in one atomic step.
    /// </summary>
    public async Task<Bill> CreateDraftBillAsync(
        int vendorId,
        DateOnly billDate,
        DateOnly dueDate,
        int? withholdingTaxId,
        IReadOnlyList<BillLineInput> lines,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "BILLS", "create a draft bill", ActorGuard.AccountingWriteRoles);

        if (dueDate < billDate)
            throw DomainException.RuleViolation("Due Date must be on or after Bill Date.");
        if (lines.Count == 0)
            throw DomainException.RuleViolation("Bill must have at least one line.");

        var vendor = await _db.Vendors
            .FirstOrDefaultAsync(v => v.VendorID == vendorId && v.Status == RecordStatus.Active)
            ?? throw DomainException.NotFound("Active vendor not found.");

        if (withholdingTaxId is int wtId)
        {
            var withholding = await _db.TaxCodes.FirstOrDefaultAsync(t => t.TaxID == wtId)
                ?? throw DomainException.NotFound("Withholding tax code not found.");
            if (withholding.Status != RecordStatus.Active)
                throw DomainException.RuleViolation("Withholding tax code must be active.");
            if (withholding.TaxType is not (TaxType.EWT or TaxType.WithholdingVAT))
                throw DomainException.RuleViolation("Withholding tax must be EWT or Withholding VAT.");
        }

        await ValidateBillLinesAsync(lines);

        var billNumber = await _posting.GenerateDocNumberAsync("BILL", billDate.Year);
        var bill = new Bill
        {
            BillNumber = billNumber,
            VendorID = vendor.VendorID,
            BillDate = billDate,
            DueDate = dueDate,
            WithholdingTaxID = withholdingTaxId,
            Status = DocumentStatus.Draft,
            Lines = lines.Select(l => new BillLine
            {
                AccountID = l.AccountID,
                DepartmentID = l.DepartmentID,
                TaxID = l.TaxID,
                Description = l.Description.Trim(),
                Amount = l.Amount
            }).ToList()
        };
        _db.Bills.Add(bill);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "BILLS",
            EntityID = bill.BillID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new
            {
                bill.BillNumber,
                bill.VendorID,
                bill.BillDate,
                bill.DueDate,
                bill.WithholdingTaxID,
                Status = bill.Status.ToString(),
                LineCount = bill.Lines.Count,
                Total = bill.Lines.Sum(l => Math.Round(l.Amount, 2, MidpointRounding.AwayFromZero))
            })
        });
        await _db.SaveChangesAsync();
        return bill;
    }

    public async Task<Invoice> UpdateDraftInvoiceAsync(
        int invoiceId,
        int customerId,
        DateOnly issueDate,
        DateOnly dueDate,
        IReadOnlyList<InvoiceLineInput> lines,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "INVOICES", "update a draft invoice", ActorGuard.AccountingWriteRoles);

        if (dueDate < issueDate)
            throw DomainException.RuleViolation("Due Date must be on or after Issue Date.");
        if (lines.Count == 0)
            throw DomainException.RuleViolation("Invoice must have at least one line.");

        var invoice = await _db.Invoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.InvoiceID == invoiceId)
            ?? throw DomainException.NotFound("Invoice not found.");

        EnsureDraftForChange(invoice.Status, "invoice", "edited");

        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.CustomerID == customerId && c.Status == RecordStatus.Active)
            ?? throw DomainException.NotFound("Active customer not found.");

        await ValidateInvoiceLinesAsync(lines);

        var previous = new
        {
            invoice.CustomerID,
            invoice.IssueDate,
            invoice.DueDate,
            LineCount = invoice.Lines.Count,
            Total = invoice.Lines.Sum(l =>
                Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero))
        };

        invoice.CustomerID = customer.CustomerID;
        invoice.IssueDate = issueDate;
        invoice.DueDate = dueDate;

        _db.InvoiceLines.RemoveRange(invoice.Lines);
        invoice.Lines.Clear();
        foreach (var line in lines)
        {
            invoice.Lines.Add(new InvoiceLine
            {
                AccountID = line.AccountID,
                TaxID = line.TaxID,
                Description = line.Description.Trim(),
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice
            });
        }
        invoice.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "INVOICES",
            EntityID = invoice.InvoiceID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(previous),
            NewValues = JsonSerializer.Serialize(new
            {
                invoice.CustomerID,
                invoice.IssueDate,
                invoice.DueDate,
                LineCount = invoice.Lines.Count,
                Total = invoice.Lines.Sum(l =>
                    Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero))
            })
        });

        await _db.SaveChangesAsync();
        return invoice;
    }

    public async Task<Bill> UpdateDraftBillAsync(
        int billId,
        int vendorId,
        DateOnly billDate,
        DateOnly dueDate,
        int? withholdingTaxId,
        IReadOnlyList<BillLineInput> lines,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "BILLS", "update a draft vendor bill", ActorGuard.AccountingWriteRoles);

        if (dueDate < billDate)
            throw DomainException.RuleViolation("Due Date must be on or after Bill Date.");
        if (lines.Count == 0)
            throw DomainException.RuleViolation("Bill must have at least one line.");

        var bill = await _db.Bills
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.BillID == billId)
            ?? throw DomainException.NotFound("Vendor bill not found.");

        EnsureDraftForChange(bill.Status, "vendor bill", "edited");

        var vendor = await _db.Vendors
            .FirstOrDefaultAsync(v => v.VendorID == vendorId && v.Status == RecordStatus.Active)
            ?? throw DomainException.NotFound("Active vendor not found.");

        if (withholdingTaxId is int wtId)
        {
            var withholding = await _db.TaxCodes.FirstOrDefaultAsync(t => t.TaxID == wtId)
                ?? throw DomainException.NotFound("Withholding tax code not found.");
            if (withholding.Status != RecordStatus.Active)
                throw DomainException.RuleViolation("Withholding tax code must be active.");
            if (withholding.TaxType is not (TaxType.EWT or TaxType.WithholdingVAT))
                throw DomainException.RuleViolation("Withholding tax must be EWT or Withholding VAT.");
        }

        await ValidateBillLinesAsync(lines);

        var previous = new
        {
            bill.VendorID,
            bill.BillDate,
            bill.DueDate,
            bill.WithholdingTaxID,
            LineCount = bill.Lines.Count,
            Total = bill.Lines.Sum(l => Math.Round(l.Amount, 2, MidpointRounding.AwayFromZero))
        };

        bill.VendorID = vendor.VendorID;
        bill.BillDate = billDate;
        bill.DueDate = dueDate;
        bill.WithholdingTaxID = withholdingTaxId;

        _db.BillLines.RemoveRange(bill.Lines);
        bill.Lines.Clear();
        foreach (var line in lines)
        {
            bill.Lines.Add(new BillLine
            {
                AccountID = line.AccountID,
                DepartmentID = line.DepartmentID,
                TaxID = line.TaxID,
                Description = line.Description.Trim(),
                Amount = line.Amount
            });
        }
        bill.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "BILLS",
            EntityID = bill.BillID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(previous),
            NewValues = JsonSerializer.Serialize(new
            {
                bill.VendorID,
                bill.BillDate,
                bill.DueDate,
                bill.WithholdingTaxID,
                LineCount = bill.Lines.Count,
                Total = bill.Lines.Sum(l => Math.Round(l.Amount, 2, MidpointRounding.AwayFromZero))
            })
        });

        await _db.SaveChangesAsync();
        return bill;
    }

    public async Task<Invoice> VoidDraftInvoiceAsync(int invoiceId, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "INVOICES", "void a draft invoice", ActorGuard.AccountingWriteRoles);

        var invoice = await _db.Invoices.FirstOrDefaultAsync(i => i.InvoiceID == invoiceId)
            ?? throw DomainException.NotFound("Invoice not found.");

        EnsureDraftForChange(invoice.Status, "invoice", "voided");

        invoice.Status = DocumentStatus.Void;
        invoice.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "INVOICES",
            EntityID = invoice.InvoiceID.ToString(),
            ActionType = AuditActionType.Delete,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(new { Status = nameof(DocumentStatus.Draft) }),
            NewValues = JsonSerializer.Serialize(new { Status = invoice.Status.ToString() })
        });

        await _db.SaveChangesAsync();
        return invoice;
    }

    public async Task<Bill> VoidDraftBillAsync(int billId, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "BILLS", "void a draft vendor bill", ActorGuard.AccountingWriteRoles);

        var bill = await _db.Bills.FirstOrDefaultAsync(b => b.BillID == billId)
            ?? throw DomainException.NotFound("Vendor bill not found.");

        EnsureDraftForChange(bill.Status, "vendor bill", "voided");

        bill.Status = DocumentStatus.Void;
        bill.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "BILLS",
            EntityID = bill.BillID.ToString(),
            ActionType = AuditActionType.Delete,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(new { Status = nameof(DocumentStatus.Draft) }),
            NewValues = JsonSerializer.Serialize(new { Status = bill.Status.ToString() })
        });

        await _db.SaveChangesAsync();
        return bill;
    }

    /// <summary>
    /// BIR EOPT Act breakdown for a customer invoice (VATable / Exempt /
    /// Zero-rated / Output VAT / Gross total).
    /// </summary>
    public static BirInvoiceTaxBreakdown CalculateInvoiceTaxBreakdown(Invoice invoice) =>
        BirCompliance.CalculateInvoice(invoice);

    /// <summary>
    /// BIR purchase breakdown plus EWT/WVAT and the net payable to the vendor.
    /// </summary>
    public static BirBillTaxBreakdown CalculateBillTaxBreakdown(Bill bill) =>
        BirCompliance.CalculateBill(bill);

    private static void EnsureDraftForChange(DocumentStatus status, string documentLabel, string action)
    {
        if (status == DocumentStatus.Draft) return;
        if (status == DocumentStatus.Posted)
            throw DomainException.RuleViolation(BirCompliance.PostedDocumentImmutableMessage);
        throw DomainException.RuleViolation($"Only Draft {documentLabel}s can be {action}.");
    }

    private async Task ValidateInvoiceLinesAsync(IReadOnlyList<InvoiceLineInput> lines)
    {
        foreach (var line in lines)
        {
            if (line.Quantity <= 0)
                throw DomainException.RuleViolation("Invoice line quantity must be > 0.");
            if (line.UnitPrice < 0)
                throw DomainException.RuleViolation("Invoice line unit price cannot be negative.");
            if (string.IsNullOrWhiteSpace(line.Description))
                throw DomainException.RuleViolation("Invoice line description is required.");
        }

        var accountIds = lines.Select(l => l.AccountID).Distinct().ToList();
        var validAccounts = await _db.ChartOfAccounts
            .Where(a => accountIds.Contains(a.AccountID)
                && a.AccountType == AccountType.Revenue
                && a.Status == RecordStatus.Active)
            .CountAsync();
        if (validAccounts != accountIds.Count)
            throw DomainException.RuleViolation(
                "Every invoice line must use an active revenue account.");

        var taxIds = lines.Select(l => l.TaxID).Distinct().ToList();
        var validTaxes = await _db.TaxCodes
            .Where(t => taxIds.Contains(t.TaxID)
                && t.Status == RecordStatus.Active
                && (t.TaxType == TaxType.OutputVAT
                    || t.TaxType == TaxType.ZeroRated
                    || t.TaxType == TaxType.Exempt))
            .CountAsync();
        if (validTaxes != taxIds.Count)
            throw DomainException.RuleViolation(
                "Invoice lines must use an active output VAT, zero-rated, or exempt tax code.");
    }

    private async Task ValidateBillLinesAsync(IReadOnlyList<BillLineInput> lines)
    {
        foreach (var line in lines)
        {
            if (line.Amount <= 0)
                throw DomainException.RuleViolation("Bill line amount must be > 0.");
            if (string.IsNullOrWhiteSpace(line.Description))
                throw DomainException.RuleViolation("Bill line description is required.");
        }

        var accountIds = lines.Select(l => l.AccountID).Distinct().ToList();
        var validAccounts = await _db.ChartOfAccounts
            .Where(a => accountIds.Contains(a.AccountID)
                && a.AccountType == AccountType.Expense
                && a.Status == RecordStatus.Active)
            .CountAsync();
        if (validAccounts != accountIds.Count)
            throw DomainException.RuleViolation(
                "Every bill line must use an active expense account.");

        var departmentIds = lines
            .Where(l => l.DepartmentID.HasValue)
            .Select(l => l.DepartmentID!.Value)
            .Distinct()
            .ToList();
        if (departmentIds.Count > 0)
        {
            var validDepartments = await _db.Departments
                .Where(d => departmentIds.Contains(d.DepartmentID)
                    && d.Status == RecordStatus.Active)
                .CountAsync();
            if (validDepartments != departmentIds.Count)
                throw DomainException.RuleViolation(
                    "Bill lines must reference active departments when a department is set.");
        }

        var taxIds = lines.Select(l => l.TaxID).Distinct().ToList();
        var validTaxes = await _db.TaxCodes
            .Where(t => taxIds.Contains(t.TaxID)
                && t.Status == RecordStatus.Active
                && (t.TaxType == TaxType.InputVAT
                    || t.TaxType == TaxType.ZeroRated
                    || t.TaxType == TaxType.Exempt))
            .CountAsync();
        if (validTaxes != taxIds.Count)
            throw DomainException.RuleViolation(
                "Bill lines must use an active input VAT, zero-rated, or exempt tax code.");
    }

    public async Task<JournalEntry> PostInvoiceAsync(int invoiceId, int userId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "INVOICES", "post an invoice", ActorGuard.AccountingWriteRoles);

        await using var tx = await _db.Database.BeginTransactionAsync();

        var inv = await _db.Invoices
            .Include(i => i.Customer)
            .Include(i => i.Lines).ThenInclude(l => l.TaxCode)
            .FirstOrDefaultAsync(i => i.InvoiceID == invoiceId)
            ?? throw DomainException.NotFound("Invoice not found.");

        if (inv.Status != DocumentStatus.Draft)
            throw DomainException.RuleViolation("Only Draft invoices can be posted.");
        if (inv.Lines.Count == 0)
            throw DomainException.RuleViolation("Invoice must have at least one line.");
        if (BirCompliance.IsVatableInvoice(inv) && !BirCompliance.IsValidPhilippineTin(inv.Customer.TaxID))
            throw DomainException.RuleViolation(
                "A valid customer TIN is required before posting a VATable invoice under BIR EOPT rules.");

        var arId = await ControlAccountAsync("1120");
        var jLines = new List<JournalLineInput>();
        decimal totalAr = 0;

        foreach (var l in inv.Lines)
        {
            if (l.TaxCode.TaxType is not (TaxType.OutputVAT or TaxType.ZeroRated or TaxType.Exempt))
                throw DomainException.RuleViolation($"Tax code {l.TaxCode.Code} is invalid on invoice lines.");

            var net = Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero);
            var vat = Math.Round(net * (l.TaxCode.Rate / 100m), 2, MidpointRounding.AwayFromZero);
            totalAr += net + vat;

            if (net > 0) jLines.Add(new JournalLineInput(l.AccountID, null, 0, net));
            if (vat > 0)
            {
                var taxAcct = l.TaxCode.AccountID ?? throw DomainException.RuleViolation($"Tax {l.TaxCode.Code} missing account.");
                jLines.Add(new JournalLineInput(taxAcct, null, 0, vat));
            }
        }

        jLines.Insert(0, new JournalLineInput(arId, null, totalAr, 0));
        var (je, _) = await _posting.PostEntryAsync(inv.IssueDate, $"Sales Invoice {inv.InvoiceNumber}", userId, jLines);

        inv.Status = DocumentStatus.Posted;
        inv.JournalEntryID = je.JournalEntryID;
        inv.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "INVOICES",
            EntityID = inv.InvoiceID.ToString(),
            ActionType = AuditActionType.Post,
            UserID = userId,
            OldValues = "{\"Status\":\"Draft\"}",
            NewValues = JsonSerializer.Serialize(new { Status = "Posted", je.JournalEntryID })
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await EvaluateAlertsAsync(inv.IssueDate);
        return je;
    }

    public async Task<JournalEntry> PostBillAsync(int billId, int userId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "BILLS", "post a vendor bill", ActorGuard.AccountingWriteRoles);

        await using var tx = await _db.Database.BeginTransactionAsync();

        var bill = await _db.Bills
            .Include(b => b.Vendor)
            .Include(b => b.WithholdingTax)
            .Include(b => b.Lines).ThenInclude(l => l.TaxCode)
            .FirstOrDefaultAsync(b => b.BillID == billId)
            ?? throw DomainException.NotFound("Vendor bill not found.");

        if (bill.Status != DocumentStatus.Draft)
            throw DomainException.RuleViolation("Only Draft bills can be posted.");
        if (bill.Lines.Count == 0)
            throw DomainException.RuleViolation("Bill must have at least one line.");
        if (BirCompliance.IsVatableBill(bill) && !BirCompliance.IsValidPhilippineTin(bill.Vendor.TaxID))
            throw DomainException.RuleViolation(
                "A valid vendor TIN is required before posting a VATable bill under BIR EOPT rules.");

        if (bill.WithholdingTax is not null && bill.WithholdingTax.TaxType is not (TaxType.EWT or TaxType.WithholdingVAT))
            throw DomainException.RuleViolation($"Withholding tax {bill.WithholdingTax.Code} must be EWT or WithholdingVAT.");

        var apId = await ControlAccountAsync("2110");
        var jLines = new List<JournalLineInput>();
        decimal netSubtotal = 0, inputVat = 0;

        foreach (var l in bill.Lines)
        {
            if (l.TaxCode.TaxType is not (TaxType.InputVAT or TaxType.ZeroRated or TaxType.Exempt))
                throw DomainException.RuleViolation($"Tax code {l.TaxCode.Code} is invalid on bill lines.");

            var vat = Math.Round(l.Amount * (l.TaxCode.Rate / 100m), 2, MidpointRounding.AwayFromZero);
            netSubtotal += l.Amount;
            inputVat += vat;

            if (l.Amount > 0) jLines.Add(new JournalLineInput(l.AccountID, l.DepartmentID, l.Amount, 0));
            if (vat > 0)
            {
                var vatAcct = l.TaxCode.AccountID ?? throw DomainException.RuleViolation($"Tax {l.TaxCode.Code} missing Input VAT account.");
                jLines.Add(new JournalLineInput(vatAcct, l.DepartmentID, vat, 0));
            }
        }

        var gross = netSubtotal + inputVat;
        var withheld = bill.WithholdingTax is not null
            ? Math.Round(netSubtotal * (bill.WithholdingTax.Rate / 100m), 2, MidpointRounding.AwayFromZero)
            : 0m;
        var netPayable = gross - withheld;

        if (netPayable > 0) jLines.Add(new JournalLineInput(apId, null, 0, netPayable));
        if (withheld > 0)
        {
            var wtAcct = bill.WithholdingTax!.AccountID ?? throw DomainException.RuleViolation("Withholding tax missing payable account.");
            jLines.Add(new JournalLineInput(wtAcct, null, 0, withheld));
        }

        var (je, _) = await _posting.PostEntryAsync(bill.BillDate, $"Vendor Bill {bill.BillNumber}", userId, jLines);

        bill.Status = DocumentStatus.Posted;
        bill.JournalEntryID = je.JournalEntryID;
        bill.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "BILLS",
            EntityID = bill.BillID.ToString(),
            ActionType = AuditActionType.Post,
            UserID = userId,
            OldValues = "{\"Status\":\"Draft\"}",
            NewValues = JsonSerializer.Serialize(new { Status = "Posted", netPayable, withheld })
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await EvaluateAlertsAsync(bill.BillDate);
        return je;
    }

    public async Task<Payment> RecordPaymentAsync(
        DateOnly paymentDate, decimal amount, string paymentMethod, int cashAccountId,
        int userId, int? invoiceId = null, int? billId = null, string? referenceNo = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "PAYMENTS", "record a payment", ActorGuard.AccountingWriteRoles);

        if (amount <= 0) throw DomainException.RuleViolation("Payment amount must be > 0.");
        if (string.IsNullOrWhiteSpace(paymentMethod))
            throw DomainException.RuleViolation("Payment method is required.");
        if ((invoiceId.HasValue && billId.HasValue) || (!invoiceId.HasValue && !billId.HasValue))
            throw DomainException.BadRequest("Specify either InvoiceID or BillID, not both.");

        var cashAccount = await _db.ChartOfAccounts
            .FirstOrDefaultAsync(a => a.AccountID == cashAccountId && a.Status == RecordStatus.Active)
            ?? throw DomainException.RuleViolation("Cash account is missing or inactive.");
        if (cashAccount.AccountType != AccountType.Asset)
            throw DomainException.RuleViolation("Payment account must be an asset account.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var payNo = await _posting.GenerateDocNumberAsync("PAY", paymentDate.Year);
        var jLines = new List<JournalLineInput>();
        string desc;

        if (invoiceId.HasValue)
        {
            var inv = await _db.Invoices
                .Include(i => i.Lines).ThenInclude(l => l.TaxCode)
                .Include(i => i.Payments).ThenInclude(p => p.JournalEntry)
                .FirstOrDefaultAsync(i => i.InvoiceID == invoiceId.Value)
                ?? throw DomainException.NotFound("Invoice not found.");

            if (inv.Status != DocumentStatus.Posted)
                throw DomainException.RuleViolation("Cannot collect payment for a non-Posted invoice.");

            var totalDue = inv.Lines.Sum(l =>
            {
                var net = Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero);
                return net + Math.Round(net * (l.TaxCode.Rate / 100m), 2, MidpointRounding.AwayFromZero);
            });
            var paid = inv.Payments.Where(p => p.JournalEntry?.Status == EntryStatus.Posted).Sum(p => p.Amount);
            var remaining = totalDue - paid;

            if (amount > remaining)
                throw DomainException.RuleViolation($"Payment ({amount:N2}) exceeds remaining invoice balance ({remaining:N2}).");

            var arId = await ControlAccountAsync("1120");
            jLines.Add(new JournalLineInput(cashAccountId, null, amount, 0));
            jLines.Add(new JournalLineInput(arId, null, 0, amount));
            desc = $"Collection {payNo} for {inv.InvoiceNumber}";
        }
        else
        {
            var bill = await _db.Bills
                .Include(b => b.WithholdingTax)
                .Include(b => b.Lines).ThenInclude(l => l.TaxCode)
                .Include(b => b.Payments).ThenInclude(p => p.JournalEntry)
                .FirstOrDefaultAsync(b => b.BillID == billId!.Value)
                ?? throw DomainException.NotFound("Vendor bill not found.");

            if (bill.Status != DocumentStatus.Posted)
                throw DomainException.RuleViolation("Cannot pay a non-Posted vendor bill.");

            var netSub = bill.Lines.Sum(l => l.Amount);
            var vat = bill.Lines.Sum(l => Math.Round(l.Amount * (l.TaxCode.Rate / 100m), 2, MidpointRounding.AwayFromZero));
            var wt = bill.WithholdingTax is not null ? Math.Round(netSub * (bill.WithholdingTax.Rate / 100m), 2, MidpointRounding.AwayFromZero) : 0m;
            var netPayable = netSub + vat - wt;
            var paid = bill.Payments.Where(p => p.JournalEntry?.Status == EntryStatus.Posted).Sum(p => p.Amount);
            var remaining = netPayable - paid;

            if (amount > remaining)
                throw DomainException.RuleViolation($"Payment ({amount:N2}) exceeds remaining bill balance ({remaining:N2}).");

            var apId = await ControlAccountAsync("2110");
            jLines.Add(new JournalLineInput(apId, null, amount, 0));
            jLines.Add(new JournalLineInput(cashAccountId, null, 0, amount));
            desc = $"Disbursement {payNo} for {bill.BillNumber}";
        }

        var (je, _) = await _posting.PostEntryAsync(paymentDate, desc, userId, jLines);
        var pay = new Payment
        {
            PaymentNumber = payNo,
            PaymentDate = paymentDate,
            Amount = amount,
            PaymentMethod = paymentMethod,
            ReferenceNo = referenceNo,
            AccountID = cashAccountId,
            InvoiceID = invoiceId,
            BillID = billId,
            JournalEntryID = je.JournalEntryID
        };

        _db.Payments.Add(pay);

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "PAYMENTS",
            EntityID = pay.PaymentNumber,
            ActionType = AuditActionType.Insert,
            UserID = userId,
            NewValues = JsonSerializer.Serialize(new
            {
                pay.PaymentNumber,
                pay.PaymentDate,
                pay.Amount,
                pay.PaymentMethod,
                pay.ReferenceNo,
                pay.AccountID,
                pay.InvoiceID,
                pay.BillID,
                pay.JournalEntryID
            })
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await EvaluateAlertsAsync(paymentDate);
        return pay;
    }

    public async Task<JournalEntry> ReverseInvoiceAsync(
        int invoiceId, DateOnly postingDate, int userId, string? reason = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "INVOICES", "reverse an invoice", ActorGuard.AccountingWriteRoles);

        await using var tx = await _db.Database.BeginTransactionAsync();

        var invoice = await _db.Invoices
            .Include(i => i.Payments).ThenInclude(p => p.JournalEntry)
            .FirstOrDefaultAsync(i => i.InvoiceID == invoiceId)
            ?? throw DomainException.NotFound("Invoice not found.");

        if (invoice.Status != DocumentStatus.Posted)
            throw DomainException.RuleViolation("Only Posted invoices can be reversed.");
        if (invoice.JournalEntryID is null)
            throw DomainException.RuleViolation("Invoice has no posted journal entry to reverse.");
        if (invoice.Payments.Any(p => p.JournalEntry?.Status == EntryStatus.Posted))
            throw DomainException.RuleViolation("Cannot reverse an invoice that has posted payments. Reverse the payments first.");

        var description = string.IsNullOrWhiteSpace(reason)
            ? $"Invoice {invoice.InvoiceNumber}"
            : $"Invoice {invoice.InvoiceNumber}: {reason.Trim()}";

        var (reversal, _) = await _posting.ReverseEntryAsync(
            invoice.JournalEntryID.Value, postingDate, userId, description);

        invoice.Status = DocumentStatus.Reversed;
        invoice.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "INVOICES",
            EntityID = invoice.InvoiceID.ToString(),
            ActionType = AuditActionType.Reverse,
            UserID = userId,
            OldValues = JsonSerializer.Serialize(new { Status = nameof(DocumentStatus.Posted) }),
            NewValues = JsonSerializer.Serialize(new
            {
                Status = invoice.Status.ToString(),
                OriginalJournalEntryID = invoice.JournalEntryID,
                ReversalJournalEntryID = reversal.JournalEntryID,
                Reason = reason
            })
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await EvaluateAlertsAsync(postingDate);
        return reversal;
    }

    public async Task<JournalEntry> ReverseBillAsync(
        int billId, DateOnly postingDate, int userId, string? reason = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "BILLS", "reverse a vendor bill", ActorGuard.AccountingWriteRoles);

        await using var tx = await _db.Database.BeginTransactionAsync();

        var bill = await _db.Bills
            .Include(b => b.Payments).ThenInclude(p => p.JournalEntry)
            .FirstOrDefaultAsync(b => b.BillID == billId)
            ?? throw DomainException.NotFound("Vendor bill not found.");

        if (bill.Status != DocumentStatus.Posted)
            throw DomainException.RuleViolation("Only Posted vendor bills can be reversed.");
        if (bill.JournalEntryID is null)
            throw DomainException.RuleViolation("Vendor bill has no posted journal entry to reverse.");
        if (bill.Payments.Any(p => p.JournalEntry?.Status == EntryStatus.Posted))
            throw DomainException.RuleViolation("Cannot reverse a vendor bill that has posted payments. Reverse the payments first.");

        var description = string.IsNullOrWhiteSpace(reason)
            ? $"Vendor bill {bill.BillNumber}"
            : $"Vendor bill {bill.BillNumber}: {reason.Trim()}";

        var (reversal, _) = await _posting.ReverseEntryAsync(
            bill.JournalEntryID.Value, postingDate, userId, description);

        bill.Status = DocumentStatus.Reversed;
        bill.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "BILLS",
            EntityID = bill.BillID.ToString(),
            ActionType = AuditActionType.Reverse,
            UserID = userId,
            OldValues = JsonSerializer.Serialize(new { Status = nameof(DocumentStatus.Posted) }),
            NewValues = JsonSerializer.Serialize(new
            {
                Status = bill.Status.ToString(),
                OriginalJournalEntryID = bill.JournalEntryID,
                ReversalJournalEntryID = reversal.JournalEntryID,
                Reason = reason
            })
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await EvaluateAlertsAsync(postingDate);
        return reversal;
    }
}