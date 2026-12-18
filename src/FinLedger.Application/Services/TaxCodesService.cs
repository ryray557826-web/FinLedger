using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class TaxCodesService
{
    private readonly IFinLedgerDbContext _db;
    public TaxCodesService(IFinLedgerDbContext db) => _db = db;

    public async Task<TaxCode> CreateAsync(
        string code,
        string name,
        TaxType taxType,
        decimal rate,
        int? accountId,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "TAX_CODES", "create a tax code", ActorGuard.AccountingWriteRoles);

        code = NormalizeCode(code);
        name = (name ?? string.Empty).Trim();
        Validate(code, name, rate);

        if (await _db.TaxCodes.AnyAsync(t => t.Code == code))
            throw new InvalidOperationException("A tax code with this code already exists.");

        var tc = new TaxCode
        {
            Code = code,
            TaxName = name,
            TaxType = taxType,
            Rate = rate,
            AccountID = accountId,
            Status = RecordStatus.Active
        };
        _db.TaxCodes.Add(tc);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "TAX_CODES",
            EntityID = tc.TaxID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = Snapshot(tc)
        });
        await _db.SaveChangesAsync();
        return tc;
    }

    public async Task<TaxCode> UpdateAsync(
        int id,
        string code,
        string name,
        TaxType taxType,
        decimal rate,
        int? accountId,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "TAX_CODES", "update a tax code", ActorGuard.AccountingWriteRoles);

        code = NormalizeCode(code);
        name = (name ?? string.Empty).Trim();
        Validate(code, name, rate);

        var tc = await _db.TaxCodes.FirstOrDefaultAsync(t => t.TaxID == id)
            ?? throw new InvalidOperationException("Tax code not found.");

        if (await _db.TaxCodes.AnyAsync(t => t.Code == code && t.TaxID != id))
            throw new InvalidOperationException("A tax code with this code already exists.");

        var old = Snapshot(tc);
        tc.Code = code;
        tc.TaxName = name;
        tc.TaxType = taxType;
        tc.Rate = rate;
        tc.AccountID = accountId;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "TAX_CODES",
            EntityID = tc.TaxID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = Snapshot(tc)
        });
        await _db.SaveChangesAsync();
        return tc;
    }

    public async Task<TaxCode> ToggleStatusAsync(int id, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "TAX_CODES", "change a tax code status", ActorGuard.AccountingWriteRoles);

        var tc = await _db.TaxCodes.FirstOrDefaultAsync(t => t.TaxID == id)
            ?? throw new InvalidOperationException("Tax code not found.");

        var old = Snapshot(tc);
        tc.Status = tc.Status == RecordStatus.Active ? RecordStatus.Inactive : RecordStatus.Active;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "TAX_CODES",
            EntityID = tc.TaxID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = Snapshot(tc)
        });
        await _db.SaveChangesAsync();
        return tc;
    }

    private static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToUpperInvariant();

    private static void Validate(string code, string name, decimal rate)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Code and Name are required.");
        if (code.Length > 20)
            throw new InvalidOperationException("Tax Code must be 20 characters or less.");
        if (name.Length > 100)
            throw new InvalidOperationException("Tax Name must be 100 characters or less.");
        if (rate < 0 || rate > 100)
            throw new InvalidOperationException("Rate must be a number between 0 and 100.");
    }

    private static string Snapshot(TaxCode t) => JsonSerializer.Serialize(new
    {
        t.Code,
        t.TaxName,
        TaxType = t.TaxType.ToString(),
        t.Rate,
        t.AccountID,
        Status = t.Status.ToString()
    });
}
