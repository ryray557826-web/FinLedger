using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class CustomersService
{
    private readonly IFinLedgerDbContext _db;
    public CustomersService(IFinLedgerDbContext db) => _db = db;

    public async Task<Customer> CreateAsync(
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
            _db, actorUserId, "CUSTOMERS", "create a customer", ActorGuard.AccountingWriteRoles);

        code = (code ?? string.Empty).Trim();
        name = (name ?? string.Empty).Trim();
        Validate(code, name, paymentTerms);
        ValidateTin(taxId, "Customer");

        if (await _db.Customers.AnyAsync(c => c.CustomerCode == code))
            throw new InvalidOperationException("A customer with this code already exists.");

        var c = new Customer
        {
            CustomerCode = code,
            CustomerName = name,
            Email = Clean(email),
            TaxID = Clean(taxId),
            ContactNo = Clean(contactNo),
            Address = Clean(address),
            PaymentTerms = paymentTerms,
            Status = RecordStatus.Active
        };
        _db.Customers.Add(c);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "CUSTOMERS",
            EntityID = c.CustomerID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = Snapshot(c)
        });
        await _db.SaveChangesAsync();
        return c;
    }

    public async Task<Customer> UpdateAsync(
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
            _db, actorUserId, "CUSTOMERS", "update a customer", ActorGuard.AccountingWriteRoles);

        code = (code ?? string.Empty).Trim();
        name = (name ?? string.Empty).Trim();
        Validate(code, name, paymentTerms);
        ValidateTin(taxId, "Customer");

        var c = await _db.Customers.FirstOrDefaultAsync(x => x.CustomerID == id)
            ?? throw new InvalidOperationException("Customer not found.");

        if (await _db.Customers.AnyAsync(x => x.CustomerCode == code && x.CustomerID != id))
            throw new InvalidOperationException("A customer with this code already exists.");

        var old = Snapshot(c);
        c.CustomerCode = code;
        c.CustomerName = name;
        c.Email = Clean(email);
        c.TaxID = Clean(taxId);
        c.ContactNo = Clean(contactNo);
        c.Address = Clean(address);
        c.PaymentTerms = paymentTerms;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "CUSTOMERS",
            EntityID = c.CustomerID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = Snapshot(c)
        });
        await _db.SaveChangesAsync();
        return c;
    }

    public async Task<Customer> ToggleStatusAsync(int id, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "CUSTOMERS", "change a customer status", ActorGuard.AccountingWriteRoles);

        var c = await _db.Customers.FirstOrDefaultAsync(x => x.CustomerID == id)
            ?? throw new InvalidOperationException("Customer not found.");

        var old = Snapshot(c);
        c.Status = c.Status == RecordStatus.Active ? RecordStatus.Inactive : RecordStatus.Active;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "CUSTOMERS",
            EntityID = c.CustomerID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = Snapshot(c)
        });
        await _db.SaveChangesAsync();
        return c;
    }

    private static void Validate(string code, string name, int paymentTerms)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Code and Name are required.");
        if (code.Length > 50)
            throw new InvalidOperationException("Customer Code must be 50 characters or less.");
        if (name.Length > 100)
            throw new InvalidOperationException("Customer Name must be 100 characters or less.");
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

    private static string Snapshot(Customer c) => JsonSerializer.Serialize(new
    {
        c.CustomerCode,
        c.CustomerName,
        c.Email,
        TaxID = BirCompliance.MaskTin(c.TaxID),
        c.ContactNo,
        c.Address,
        c.PaymentTerms,
        Status = c.Status.ToString()
    });
}
