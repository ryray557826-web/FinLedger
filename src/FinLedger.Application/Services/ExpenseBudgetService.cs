using System.Text.Json;
using FinLedger.Application.DTOs;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class ExpenseBudgetService
{
    private readonly IFinLedgerDbContext _db;
    private readonly PostingService _posting;
    private readonly SmartEngineService? _smart;

    public ExpenseBudgetService(
        IFinLedgerDbContext db,
        PostingService posting,
        SmartEngineService? smart = null)
    {
        _db = db;
        _posting = posting;
        _smart = smart;
    }

    public async Task<ExpenseClaim> CreateClaimAsync(
        int userId,
        DateOnly submissionDate,
        IReadOnlyList<ExpenseLineInput> lines,
        bool submit)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "EXPENSE_CLAIMS", "create an expense claim", ActorGuard.OperationalWriteRoles);

        if (lines.Count == 0)
            throw DomainException.RuleViolation("Expense claim must have at least one line.");

        foreach (var line in lines)
        {
            if (line.Amount <= 0)
                throw DomainException.RuleViolation("Expense line amount must be > 0.");
            if (string.IsNullOrWhiteSpace(line.Description))
                throw DomainException.RuleViolation("Expense line description is required.");
        }

        var accountIds = lines.Select(l => l.AccountID).Distinct().ToList();
        var validAccounts = await _db.ChartOfAccounts
            .Where(a => accountIds.Contains(a.AccountID)
                && a.AccountType == AccountType.Expense
                && a.Status == RecordStatus.Active)
            .CountAsync();
        if (validAccounts != accountIds.Count)
            throw DomainException.RuleViolation("Every expense line must use an active expense account.");

        await using var tx = await _db.Database.BeginTransactionAsync();

        var claimNo = await _posting.GenerateDocNumberAsync("CLM", submissionDate.Year);
        var claim = new ExpenseClaim
        {
            ClaimNumber = claimNo,
            UserID = userId,
            SubmissionDate = submissionDate,
            Status = submit ? ClaimStatus.Submitted : ClaimStatus.Draft,
            Lines = lines.Select(l => new ExpenseLine
            {
                AccountID = l.AccountID,
                Amount = l.Amount,
                Description = l.Description.Trim(),
                ReceiptPath = string.IsNullOrWhiteSpace(l.ReceiptPath)
                    ? null
                    : l.ReceiptPath.Trim()
            }).ToList()
        };

        _db.ExpenseClaims.Add(claim);

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "EXPENSE_CLAIMS",
            EntityID = claimNo,
            ActionType = AuditActionType.Insert,
            UserID = userId,
            NewValues = JsonSerializer.Serialize(new
            {
                claim.ClaimNumber,
                claim.SubmissionDate,
                Status = claim.Status.ToString(),
                Total = claim.Lines.Sum(l => l.Amount),
                LineCount = claim.Lines.Count
            })
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return claim;
    }

    public async Task SubmitClaimAsync(int claimId, int userId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "EXPENSE_CLAIMS", "submit an expense claim", ActorGuard.OperationalWriteRoles);

        var claim = await _db.ExpenseClaims
            .Include(c => c.Lines)
            .FirstOrDefaultAsync(c => c.ClaimID == claimId)
            ?? throw DomainException.NotFound("Expense claim not found.");

        if (claim.Status != ClaimStatus.Draft)
            throw DomainException.RuleViolation("Only Draft expense claims can be submitted.");
        if (claim.Lines.Count == 0)
            throw DomainException.RuleViolation("Expense claim has no lines.");

        claim.Status = ClaimStatus.Submitted;
        claim.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "EXPENSE_CLAIMS",
            EntityID = claim.ClaimID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = userId,
            OldValues = "{\"Status\":\"Draft\"}",
            NewValues = JsonSerializer.Serialize(new
            {
                Status = claim.Status.ToString(),
                Total = claim.Lines.Sum(l => l.Amount)
            })
        });

        await _db.SaveChangesAsync();
    }

    public async Task<JournalEntry> ApproveClaimAsync(
        int claimId, int approverId, DateOnly? postingDate = null, string? notes = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, approverId, "EXPENSE_CLAIMS", "approve an expense claim", ActorGuard.AccountingWriteRoles);

        var ownTx = _db.Database.CurrentTransaction is null;
        await using var tx = ownTx ? await _db.Database.BeginTransactionAsync() : null;

        var claim = await _db.ExpenseClaims
            .Include(c => c.User)
            .Include(c => c.Lines)
            .FirstOrDefaultAsync(c => c.ClaimID == claimId)
            ?? throw DomainException.NotFound("Expense claim not found.");

        if (claim.Status != ClaimStatus.Submitted)
            throw DomainException.RuleViolation("Only Submitted expense claims can be approved.");
        if (claim.Lines.Count == 0)
            throw DomainException.RuleViolation("Expense claim has no lines.");

        var cashId = (await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110")).AccountID;
        var deptId = claim.User.DepartmentID;

        var jLines = claim.Lines
            .Select(l => new JournalLineInput(l.AccountID, deptId, l.Amount, 0))
            .ToList();
        jLines.Add(new JournalLineInput(cashId, null, 0, claim.Lines.Sum(l => l.Amount)));

        var (je, _) = await _posting.PostEntryAsync(
            postingDate ?? claim.SubmissionDate,
            $"Approved Claim {claim.ClaimNumber}",
            approverId,
            jLines);

        claim.Status = ClaimStatus.Approved;
        claim.ApproverID = approverId;
        claim.ApprovalNotes = notes;
        claim.JournalEntryID = je.JournalEntryID;
        claim.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "EXPENSE_CLAIMS",
            EntityID = claim.ClaimID.ToString(),
            ActionType = AuditActionType.Post,
            UserID = approverId,
            OldValues = "{\"Status\":\"Submitted\"}",
            NewValues = JsonSerializer.Serialize(new { Status = "Approved", je.JournalEntryID })
        });

        await AddClaimDecisionNotificationAsync(
            claim,
            $"Expense Claim {claim.ClaimNumber} Approved & Posted ({je.EntryNumber}).");

        await _db.SaveChangesAsync();
        if (tx is not null)
        {
            await tx.CommitAsync();
            if (_smart is not null)
                await _smart.EvaluateForDateAsync(je.PostingDate);
        }

        return je;
    }

    public async Task RejectClaimAsync(int claimId, int approverId, string notes)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, approverId, "EXPENSE_CLAIMS", "reject an expense claim", ActorGuard.AccountingWriteRoles);

        if (string.IsNullOrWhiteSpace(notes))
            throw DomainException.BadRequest("Rejection remarks are required.");

        var claim = await _db.ExpenseClaims.FirstOrDefaultAsync(c => c.ClaimID == claimId)
            ?? throw DomainException.NotFound("Expense claim not found.");
        if (claim.Status != ClaimStatus.Submitted)
            throw DomainException.RuleViolation("Only Submitted claims can be rejected.");

        claim.Status = ClaimStatus.Rejected;
        claim.ApproverID = approverId;
        claim.ApprovalNotes = notes.Trim();
        claim.Version++;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "EXPENSE_CLAIMS",
            EntityID = claim.ClaimID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = approverId,
            OldValues = "{\"Status\":\"Submitted\"}",
            NewValues = JsonSerializer.Serialize(new { Status = "Rejected", claim.ApprovalNotes })
        });

        await AddClaimDecisionNotificationAsync(
            claim,
            $"Expense Claim {claim.ClaimNumber} Rejected: {claim.ApprovalNotes}");

        await _db.SaveChangesAsync();
    }

    private async Task AddClaimDecisionNotificationAsync(ExpenseClaim claim, string message)
    {
        var ruleId = await _db.AlertRules
            .OrderBy(r => r.RuleID)
            .Select(r => (int?)r.RuleID)
            .FirstOrDefaultAsync();
        if (ruleId is null)
            return;

        _db.SystemAlerts.Add(new SystemAlert
        {
            RuleID = ruleId.Value,
            UserID = claim.UserID,
            Message = message,
            DetailsAndSuggestions = "{\"whereToGo\":\"My Claims\"}"
        });
    }
}
