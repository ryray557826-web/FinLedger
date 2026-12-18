using System.Text.Json;
using FinLedger.Application.DTOs;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

/// <summary>
/// Sales pipeline and quotation workflow for the licensed CRM module. Deals
/// live in the same database as the ledger, and a Won deal can be converted to
/// a Draft Accounts Receivable invoice in a single audited operation.
/// </summary>
public class SalesCrmService
{
    private readonly IFinLedgerDbContext _db;
    private readonly ReceivablesPayablesService _receivables;

    public SalesCrmService(IFinLedgerDbContext db, ReceivablesPayablesService receivables)
    {
        _db = db;
        _receivables = receivables;
    }

    public static readonly UserRole[] WriteRoles =
    {
        UserRole.SuperAdmin, UserRole.Accountant, UserRole.FinanceManager
    };

    public async Task<List<SalesDeal>> GetDealsAsync()
    {
        return await _db.SalesDeals
            .Include(d => d.Customer)
            .Include(d => d.ConvertedInvoice)
            .OrderByDescending(d => d.DealID)
            .ToListAsync();
    }

    public async Task<SalesDeal> CreateDealAsync(
        int customerId,
        string title,
        decimal expectedAmount,
        int winProbability,
        DateOnly estimatedCloseDate,
        DealStage stage,
        int actorUserId,
        string? notes = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "SALES_DEALS", "create a sales deal", WriteRoles);

        title = (title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
            throw DomainException.RuleViolation("Deal title is required.");
        if (expectedAmount <= 0)
            throw DomainException.RuleViolation("Expected amount must be greater than zero.");
        if (winProbability is < 0 or > 100)
            throw DomainException.RuleViolation("Win probability must be between 0 and 100 percent.");
        if (!Enum.IsDefined(stage))
            throw DomainException.RuleViolation("Invalid sales pipeline stage.");

        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.CustomerID == customerId && c.Status == RecordStatus.Active)
            ?? throw DomainException.NotFound("Active customer not found.");

        var dealNumber = await NextDealNumberAsync(estimatedCloseDate.Year);
        var deal = new SalesDeal
        {
            DealNumber = dealNumber,
            CustomerID = customer.CustomerID,
            Title = title,
            Stage = stage,
            ExpectedAmount = Math.Round(expectedAmount, 2, MidpointRounding.AwayFromZero),
            WinProbability = winProbability,
            EstimatedCloseDate = estimatedCloseDate,
            CreatedDate = DateOnly.FromDateTime(DateTime.Today),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        };

        _db.SalesDeals.Add(deal);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "SALES_DEALS",
            EntityID = deal.DealID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new
            {
                deal.DealNumber,
                deal.CustomerID,
                deal.Title,
                deal.Stage,
                deal.ExpectedAmount,
                deal.WinProbability
            })
        });
        await _db.SaveChangesAsync();
        return deal;
    }

    /// <summary>
    /// Moves a deal or quotation through the pipeline. A deal that has already
    /// been converted to an invoice may not be moved backwards, because the
    /// resulting AR document is the system of record from that point onward.
    /// </summary>
    public async Task<SalesDeal> UpdateDealStageAsync(
        int dealId,
        DealStage stage,
        int winProbability,
        string? notes,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "SALES_DEALS", "change a sales deal stage", WriteRoles);

        if (!Enum.IsDefined(stage))
            throw DomainException.RuleViolation("Invalid sales pipeline stage.");
        if (winProbability is < 0 or > 100)
            throw DomainException.RuleViolation("Win probability must be between 0 and 100 percent.");

        var deal = await _db.SalesDeals.FirstOrDefaultAsync(d => d.DealID == dealId)
            ?? throw DomainException.NotFound("Sales deal not found.");

        if (deal.ConvertedInvoiceID is not null && stage != DealStage.Won)
            throw DomainException.RuleViolation(
                "This deal has already been converted to an invoice and must stay Won.");

        var before = JsonSerializer.Serialize(new
        {
            Stage = deal.Stage.ToString(),
            deal.WinProbability,
            deal.Notes
        });

        deal.Stage = stage;
        deal.WinProbability = winProbability;
        deal.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "SALES_DEALS",
            EntityID = deal.DealID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = before,
            NewValues = JsonSerializer.Serialize(new
            {
                Stage = deal.Stage.ToString(),
                deal.WinProbability,
                deal.Notes
            })
        });
        await _db.SaveChangesAsync();
        return deal;
    }

    /// <summary>
    /// Converts a Won deal or quotation into a Draft AR invoice. The invoice is
    /// created with 12% output VAT and can then follow the normal review and
    /// posting workflow; nothing is posted automatically.
    /// </summary>
    public async Task<Invoice> ConvertDealToInvoiceAsync(int dealId, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "SALES_DEALS", "convert a deal to an invoice", WriteRoles);

        var deal = await _db.SalesDeals
            .Include(d => d.Customer)
            .FirstOrDefaultAsync(d => d.DealID == dealId)
            ?? throw DomainException.NotFound("Sales deal not found.");

        if (deal.ConvertedInvoiceID is not null)
            throw DomainException.RuleViolation($"Deal {deal.DealNumber} has already been converted to an invoice.");
        if (deal.Stage != DealStage.Won)
            throw DomainException.RuleViolation("Only Won deals or quotations can be converted to an invoice.");

        var revenue = await _db.ChartOfAccounts
            .FirstOrDefaultAsync(a => a.AccountCode == "4100" && a.Status == RecordStatus.Active)
            ?? throw DomainException.RuleViolation("Revenue account 4100 is not available.");
        var outputVat = await _db.TaxCodes
            .FirstOrDefaultAsync(t => t.Code == "OVAT12" && t.Status == RecordStatus.Active)
            ?? throw DomainException.RuleViolation("Output VAT tax code OVAT12 is not available.");

        var issueDate = DateOnly.FromDateTime(DateTime.Today);
        var terms = Math.Max(0, deal.Customer.PaymentTerms);
        var lines = new List<InvoiceLineInput>
        {
            new(revenue.AccountID, outputVat.TaxID,
                $"Sales quotation {deal.DealNumber} - {deal.Title}",
                1m, deal.ExpectedAmount)
        };

        var invoice = await _receivables.CreateDraftInvoiceAsync(
            deal.CustomerID, issueDate, issueDate.AddDays(terms), lines, actorUserId);

        deal.ConvertedInvoiceID = invoice.InvoiceID;
        deal.Stage = DealStage.Won;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "SALES_DEALS",
            EntityID = deal.DealID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(new { ConvertedInvoiceID = (int?)null }),
            NewValues = JsonSerializer.Serialize(new
            {
                ConvertedInvoiceID = invoice.InvoiceID,
                invoice.InvoiceNumber,
                Status = invoice.Status.ToString()
            })
        });

        await _db.SaveChangesAsync();
        return invoice;
    }

    private async Task<string> NextDealNumberAsync(int year)
    {
        var prefix = $"DEAL-{year}-";
        var last = await _db.SalesDeals
            .Where(d => d.DealNumber.StartsWith(prefix))
            .OrderByDescending(d => d.DealNumber)
            .Select(d => d.DealNumber)
            .FirstOrDefaultAsync();

        var next = 1;
        if (!string.IsNullOrWhiteSpace(last) && int.TryParse(last.Split('-').Last(), out var seq))
            next = seq + 1;
        return $"{prefix}{next:D4}";
    }
}
