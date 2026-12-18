using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class ChartOfAccountsService
{
    private readonly IFinLedgerDbContext _db;
    public ChartOfAccountsService(IFinLedgerDbContext db) => _db = db;

    public async Task<ChartOfAccount> CreateAsync(
        string code,
        string name,
        AccountType accountType,
        int actorUserId,
        int? parentAccountId = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "CHART_OF_ACCOUNTS", "create an account", ActorGuard.AccountingWriteRoles);

        code = (code ?? string.Empty).Trim();
        name = (name ?? string.Empty).Trim();
        Validate(code, name);
        await ValidateParentAsync(parentAccountId, accountType);

        if (await _db.ChartOfAccounts.AnyAsync(a => a.AccountCode == code))
            throw new InvalidOperationException("An account with this code already exists.");

        var a = new ChartOfAccount
        {
            AccountCode = code,
            AccountName = name,
            AccountType = accountType,
            ParentAccountID = parentAccountId,
            Status = RecordStatus.Active
        };
        _db.ChartOfAccounts.Add(a);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "CHART_OF_ACCOUNTS",
            EntityID = a.AccountID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = Snapshot(a)
        });
        await _db.SaveChangesAsync();
        return a;
    }

    public async Task<ChartOfAccount> UpdateAsync(
        int id,
        string code,
        string name,
        AccountType accountType,
        int actorUserId,
        int? parentAccountId = null)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "CHART_OF_ACCOUNTS", "update an account", ActorGuard.AccountingWriteRoles);

        code = (code ?? string.Empty).Trim();
        name = (name ?? string.Empty).Trim();
        Validate(code, name);
        if (parentAccountId == id)
            throw new InvalidOperationException("An account cannot be its own parent.");
        await ValidateParentAsync(parentAccountId, accountType);

        var a = await _db.ChartOfAccounts.FirstOrDefaultAsync(x => x.AccountID == id)
            ?? throw new InvalidOperationException("Account not found.");

        if (await _db.ChartOfAccounts.AnyAsync(x => x.AccountCode == code && x.AccountID != id))
            throw new InvalidOperationException("An account with this code already exists.");

        var old = Snapshot(a);
        a.AccountCode = code;
        a.AccountName = name;
        a.AccountType = accountType;
        a.ParentAccountID = parentAccountId;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "CHART_OF_ACCOUNTS",
            EntityID = a.AccountID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = Snapshot(a)
        });
        await _db.SaveChangesAsync();
        return a;
    }

    public async Task<ChartOfAccount> ToggleStatusAsync(int id, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "CHART_OF_ACCOUNTS", "change an account status", ActorGuard.AccountingWriteRoles);

        var a = await _db.ChartOfAccounts.FirstOrDefaultAsync(x => x.AccountID == id)
            ?? throw new InvalidOperationException("Account not found.");

        var old = Snapshot(a);
        a.Status = a.Status == RecordStatus.Active ? RecordStatus.Inactive : RecordStatus.Active;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "CHART_OF_ACCOUNTS",
            EntityID = a.AccountID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = Snapshot(a)
        });
        await _db.SaveChangesAsync();
        return a;
    }

    private static void Validate(string code, string name)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Code and Name are required.");
        if (code.Length > 50)
            throw new InvalidOperationException("Account Code must be 50 characters or less.");
        if (name.Length > 100)
            throw new InvalidOperationException("Account Name must be 100 characters or less.");
    }

    private async Task ValidateParentAsync(int? parentAccountId, AccountType accountType)
    {
        if (!parentAccountId.HasValue) return;
        var parent = await _db.ChartOfAccounts.FirstOrDefaultAsync(x => x.AccountID == parentAccountId.Value)
            ?? throw new InvalidOperationException("Parent account not found.");
        if (parent.AccountType != accountType)
            throw new InvalidOperationException("Parent account must have the same account type.");
    }

    private static string Snapshot(ChartOfAccount a) => JsonSerializer.Serialize(new
    {
        a.AccountCode,
        a.AccountName,
        AccountType = a.AccountType.ToString(),
        ParentAccountID = a.ParentAccountID,
        Status = a.Status.ToString()
    });
}
