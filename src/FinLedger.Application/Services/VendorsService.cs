using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class VendorsService
{
    private readonly IFinLedgerDbContext _db;
    public VendorsService(IFinLedgerDbContext db) => _db = db;

    public async Task<Vendor> CreateAsync(
        string code,
        string name,
        string? email,
        string? taxId,
        string? contactNo,
        string? address,
        int paymentTerms,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "VENDORS", "create a vendor", ActorGuard.AccountingWriteRoles);

        code = (code ?? string.Empty).Trim();
        name = (name ?? string.Empty).Trim();
        Validate(code, name, paymentTerms);
        ValidateTin(taxId, "Vendor");

        if (await _db.Vendors.AnyAsync(v => v.VendorCode == code))
            throw new InvalidOperationException("A vendor with this code already exists.");

        var v = new Vendor
        {
            VendorCode = code,
            VendorName = name,
            Email = Clean(email),
            TaxID = Clean(taxId),
            ContactNo = Clean(contactNo),
            Address = Clean(address),
            PaymentTerms = paymentTerms,
            Status = RecordStatus.Active
        };
        _db.Vendors.Add(v);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "VENDORS",
            EntityID = v.VendorID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = Snapshot(v)
        });
        await _db.SaveChangesAsync();
        return v;
    }

    public async Task<Vendor> UpdateAsync(
        int id,
        string code,
        string name,
        string? email,
        string? taxId,
        string? contactNo,
        string? address,
        int paymentTerms,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "VENDORS", "update a vendor", ActorGuard.AccountingWriteRoles);

        code = (code ?? string.Empty).Trim();
        name = (name ?? string.Empty).Trim();
        Validate(code, name, paymentTerms);
        ValidateTin(taxId, "Vendor");

        var v = await _db.Vendors.FirstOrDefaultAsync(x => x.VendorID == id)
            ?? throw new InvalidOperationException("Vendor not found.");

        if (await _db.Vendors.AnyAsync(x => x.VendorCode == code && x.VendorID != id))
            throw new InvalidOperationException("A vendor with this code already exists.");

        var old = Snapshot(v);
        v.VendorCode = code;
        v.VendorName = name;
        v.Email = Clean(email);
        v.TaxID = Clean(taxId);
        v.ContactNo = Clean(contactNo);
        v.Address = Clean(address);
        v.PaymentTerms = paymentTerms;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "VENDORS",
            EntityID = v.VendorID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = Snapshot(v)
        });
        await _db.SaveChangesAsync();
        return v;
    }

    public async Task<Vendor> ToggleStatusAsync(int id, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "VENDORS", "change a vendor status", ActorGuard.AccountingWriteRoles);

        var v = await _db.Vendors.FirstOrDefaultAsync(x => x.VendorID == id)
            ?? throw new InvalidOperationException("Vendor not found.");

        var old = Snapshot(v);
        v.Status = v.Status == RecordStatus.Active ? RecordStatus.Inactive : RecordStatus.Active;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "VENDORS",
            EntityID = v.VendorID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = Snapshot(v)
        });
        await _db.SaveChangesAsync();
        return v;
    }

    private static void Validate(string code, string name, int paymentTerms)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Code and Name are required.");
        if (code.Length > 50)
            throw new InvalidOperationException("Vendor Code must be 50 characters or less.");
        if (name.Length > 100)
            throw new InvalidOperationException("Vendor Name must be 100 characters or less.");
        if (paymentTerms < 0)
            throw new InvalidOperationException("Payment Terms must be a non-negative number.");
    }

    private static void ValidateTin(string? taxId, string entityLabel)
    {
        if (!BirCompliance.IsValidPhilippineTin(taxId))
            throw new InvalidOperationException(
                $"{entityLabel} TIN is required and must be a valid 9-digit or 12-digit Philippine TIN.");
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Snapshot(Vendor v) => JsonSerializer.Serialize(new
    {
        v.VendorCode,
        v.VendorName,
        v.Email,
        TaxID = BirCompliance.MaskTin(v.TaxID),
        v.ContactNo,
        v.Address,
        v.PaymentTerms,
        Status = v.Status.ToString()
    });
}
