using System.Text.Json;
using FinLedger.Application.DTOs;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class PostingService
{
    private readonly IFinLedgerDbContext _db;
    private readonly SmartEngineService? _smart;

    public PostingService(IFinLedgerDbContext db, SmartEngineService? smart = null)
    {
        _db = db;
        _smart = smart;
    }

    public async Task<FiscalPeriod> AssertPeriodOpenAsync(DateOnly postingDate)
    {
        var period = await _db.FiscalPeriods
            .FirstOrDefaultAsync(p => postingDate >= p.StartDate && postingDate <= p.EndDate)
            ?? throw DomainException.RuleViolation($"No fiscal period covers posting date {postingDate}.");

        if (period.Status != FiscalPeriodStatus.Open)
            throw DomainException.RuleViolation($"Fiscal period {period.PeriodName} is Locked. Posting rejected.");

        return period;
    }

    public static void ValidateLines(IReadOnlyList<JournalLineInput> lines)
    {
        ValidateLineStructure(lines);

        decimal dr = 0, cr = 0;
        foreach (var l in lines)
        {
            dr += l.Debit;
            cr += l.Credit;
        }

        if (dr != cr || dr <= 0)
            throw DomainException.RuleViolation($"Out of balance: Debit ({dr:N2}) must equal Credit ({cr:N2}).");
    }

    /// <summary>
    /// Structural validation for a draft: at least two lines, one side per line,
    /// and non-negative amounts. A draft may stay temporarily unbalanced while
    /// the preparer gathers supporting documents; posting always enforces balance.
    /// </summary>
    public static void ValidateLineStructure(IReadOnlyList<JournalLineInput> lines)
    {
        if (lines.Count < 2)
            throw DomainException.RuleViolation("Journal entry must have at least 2 lines.");

        foreach (var l in lines)
        {
            if (l.Debit < 0 || l.Credit < 0)
                throw DomainException.RuleViolation("Debit and Credit must be >= 0.");
            if (l.Debit > 0 && l.Credit > 0)
                throw DomainException.RuleViolation("A line cannot have both Debit and Credit > 0.");
            if (l.Debit == 0 && l.Credit == 0)
                throw DomainException.RuleViolation("A line must have Debit > 0 or Credit > 0.");
        }
    }

    public async Task<string> GenerateDocNumberAsync(string prefix, int year)
    {
        var pat = $"{prefix}-{year}-";
        string? last = prefix switch
        {
            "JV" => await _db.JournalEntries.Where(x => x.EntryNumber.StartsWith(pat)).OrderByDescending(x => x.EntryNumber).Select(x => x.EntryNumber).FirstOrDefaultAsync(),
            "INV" => await _db.Invoices.Where(x => x.InvoiceNumber.StartsWith(pat)).OrderByDescending(x => x.InvoiceNumber).Select(x => x.InvoiceNumber).FirstOrDefaultAsync(),
            "BILL" => await _db.Bills.Where(x => x.BillNumber.StartsWith(pat)).OrderByDescending(x => x.BillNumber).Select(x => x.BillNumber).FirstOrDefaultAsync(),
            "PAY" => await _db.Payments.Where(x => x.PaymentNumber.StartsWith(pat)).OrderByDescending(x => x.PaymentNumber).Select(x => x.PaymentNumber).FirstOrDefaultAsync(),
            "CLM" => await _db.ExpenseClaims.Where(x => x.ClaimNumber.StartsWith(pat)).OrderByDescending(x => x.ClaimNumber).Select(x => x.ClaimNumber).FirstOrDefaultAsync(),
            _ => throw new ArgumentException($"Unknown prefix {prefix}")
        };

        int next = 1;
        if (!string.IsNullOrEmpty(last) && int.TryParse(last.Split('-').Last(), out var seq))
            next = seq + 1;

        return $"{prefix}-{year}-{next:D4}";
    }

    public async Task<(JournalEntry Entry, int PeriodID)> PostEntryAsync(
        DateOnly postingDate, string description, int userId,
        IReadOnlyList<JournalLineInput> lines, int? reversesEntryId = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "JOURNAL_ENTRIES", "post a journal entry", ActorGuard.AccountingWriteRoles);

        var ownTx = _db.Database.CurrentTransaction is null;
        await using var tx = ownTx ? await _db.Database.BeginTransactionAsync() : null;

        var period = await AssertPeriodOpenAsync(postingDate);
        ValidateLines(lines);

        var entryNo = await GenerateDocNumberAsync("JV", postingDate.Year);
        var je = new JournalEntry
        {
            EntryNumber = entryNo,
            PostingDate = postingDate,
            Description = description,
            Status = EntryStatus.Posted,
            ReversesEntryID = reversesEntryId,
            UserID = userId,
            Lines = lines.Select(l => new JournalLine
            {
                AccountID = l.AccountID,
                DepartmentID = l.DepartmentID,
                Debit = l.Debit,
                Credit = l.Credit
            }).ToList()
        };

        _db.JournalEntries.Add(je);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "JOURNAL_ENTRIES",
            EntityID = je.JournalEntryID.ToString(),
            ActionType = reversesEntryId.HasValue ? AuditActionType.Reverse : AuditActionType.Post,
            UserID = userId,
            NewValues = JsonSerializer.Serialize(new { je.EntryNumber, je.PostingDate, je.ReversesEntryID })
        });
        await _db.SaveChangesAsync();

        if (tx is not null)
        {
            await tx.CommitAsync();

            // Only the transaction owner evaluates budgets so nested postings
            // do not raise alerts before the outer transaction commits.
            if (_smart is not null)
                await _smart.EvaluateForDateAsync(postingDate);
        }

        return (je, period.PeriodID);
    }

    public async Task<JournalEntry> CreateDraftEntryAsync(
        DateOnly postingDate, string description, int userId,
        IReadOnlyList<JournalLineInput> lines)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "JOURNAL_ENTRIES", "create a draft journal entry", ActorGuard.AccountingWriteRoles);

        if (string.IsNullOrWhiteSpace(description))
            throw DomainException.RuleViolation("Journal entry description is required.");
        ValidateLineStructure(lines);

        var entryNo = await GenerateDocNumberAsync("JV", postingDate.Year);
        var je = new JournalEntry
        {
            EntryNumber = entryNo,
            PostingDate = postingDate,
            Description = description.Trim(),
            Status = EntryStatus.Draft,
            UserID = userId,
            Lines = lines.Select(l => new JournalLine
            {
                AccountID = l.AccountID,
                DepartmentID = l.DepartmentID,
                Debit = l.Debit,
                Credit = l.Credit
            }).ToList()
        };

        _db.JournalEntries.Add(je);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "JOURNAL_ENTRIES",
            EntityID = je.JournalEntryID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = userId,
            NewValues = JsonSerializer.Serialize(new
            {
                je.EntryNumber,
                je.PostingDate,
                je.Description,
                Status = je.Status.ToString(),
                LineCount = je.Lines.Count
            })
        });
        await _db.SaveChangesAsync();
        return je;
    }

    /// <summary>
    /// Saves changes to an unposted draft. Posted entries remain immutable; the
    /// caller must reverse them instead.
    /// </summary>
    public async Task<JournalEntry> UpdateDraftEntryAsync(
        int entryId, DateOnly postingDate, string description, int userId,
        IReadOnlyList<JournalLineInput> lines)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "JOURNAL_ENTRIES", "update a draft journal entry", ActorGuard.AccountingWriteRoles);

        if (string.IsNullOrWhiteSpace(description))
            throw DomainException.RuleViolation("Journal entry description is required.");
        ValidateLineStructure(lines);

        var je = await _db.JournalEntries
            .Include(j => j.Lines)
            .FirstOrDefaultAsync(j => j.JournalEntryID == entryId)
            ?? throw DomainException.NotFound("Journal entry not found.");

        if (je.Status != EntryStatus.Draft)
            throw DomainException.RuleViolation("Only a Draft journal entry can be edited. Posted entries must be reversed.");

        var before = JsonSerializer.Serialize(new
        {
            je.PostingDate,
            je.Description,
            Lines = je.Lines.Select(l => new { l.AccountID, l.DepartmentID, l.Debit, l.Credit }).ToArray()
        });

        _db.JournalLines.RemoveRange(je.Lines);
        je.Lines.Clear();
        je.PostingDate = postingDate;
        je.Description = description.Trim();
        je.Version++;
        foreach (var l in lines)
        {
            je.Lines.Add(new JournalLine
            {
                AccountID = l.AccountID,
                DepartmentID = l.DepartmentID,
                Debit = l.Debit,
                Credit = l.Credit
            });
        }

        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "JOURNAL_ENTRIES",
            EntityID = je.JournalEntryID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = userId,
            OldValues = before,
            NewValues = JsonSerializer.Serialize(new
            {
                je.PostingDate,
                je.Description,
                Lines = je.Lines.Select(l => new { l.AccountID, l.DepartmentID, l.Debit, l.Credit }).ToArray()
            })
        });
        await _db.SaveChangesAsync();
        return je;
    }

    /// <summary>Posts a previously saved balanced draft in place.</summary>
    public async Task<(JournalEntry Entry, int PeriodID)> PostDraftEntryAsync(
        int entryId, int userId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "JOURNAL_ENTRIES", "post a draft journal entry", ActorGuard.AccountingWriteRoles);

        var je = await _db.JournalEntries
            .Include(j => j.Lines)
            .FirstOrDefaultAsync(j => j.JournalEntryID == entryId)
            ?? throw DomainException.NotFound("Journal entry not found.");

        if (je.Status != EntryStatus.Draft)
            throw DomainException.RuleViolation("Only a Draft journal entry can be posted.");

        var period = await AssertPeriodOpenAsync(je.PostingDate);
        ValidateLines(je.Lines.Select(l => new JournalLineInput(l.AccountID, l.DepartmentID, l.Debit, l.Credit)).ToList());

        je.Status = EntryStatus.Posted;
        je.Version++;
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "JOURNAL_ENTRIES",
            EntityID = je.JournalEntryID.ToString(),
            ActionType = AuditActionType.Post,
            UserID = userId,
            NewValues = JsonSerializer.Serialize(new
            {
                je.EntryNumber,
                je.PostingDate,
                je.Description,
                Status = je.Status.ToString()
            })
        });
        await _db.SaveChangesAsync();

        if (_smart is not null)
            await _smart.EvaluateForDateAsync(je.PostingDate);

        return (je, period.PeriodID);
    }

    public async Task<(JournalEntry Reversal, int PeriodID)> ReverseEntryAsync(
        int originalEntryId, DateOnly postingDate, int userId, string? reason = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "JOURNAL_ENTRIES", "reverse a journal entry", ActorGuard.AccountingWriteRoles);

        var orig = await _db.JournalEntries.Include(j => j.Lines)
            .FirstOrDefaultAsync(j => j.JournalEntryID == originalEntryId)
            ?? throw DomainException.NotFound("Original journal entry not found.");

        if (orig.Status != EntryStatus.Posted)
            throw DomainException.RuleViolation("Only Posted journal entries can be reversed.");

        if (await _db.JournalEntries.AnyAsync(j => j.ReversesEntryID == originalEntryId && j.Status == EntryStatus.Posted))
            throw DomainException.RuleViolation($"Entry {orig.EntryNumber} is already reversed.");

        var revLines = orig.Lines
            .Select(l => new JournalLineInput(l.AccountID, l.DepartmentID, l.Credit, l.Debit))
            .ToList();

        var desc = string.IsNullOrWhiteSpace(reason)
            ? $"Reversal of {orig.EntryNumber}"
            : $"Reversal of {orig.EntryNumber}: {reason}";

        return await PostEntryAsync(postingDate, desc, userId, revLines, originalEntryId);
    }
}