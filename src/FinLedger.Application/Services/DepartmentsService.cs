using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class DepartmentsService
{
    private readonly IFinLedgerDbContext _db;
    public DepartmentsService(IFinLedgerDbContext db) => _db = db;

    public async Task<Department> CreateAsync(string code, string name, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "DEPARTMENTS", "create a department", ActorGuard.AccountingWriteRoles);

        code = (code ?? string.Empty).Trim();
        name = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Code and Name are required.");
        if (await _db.Departments.AnyAsync(d => d.DepartmentCode == code))
            throw new InvalidOperationException("A department with this code already exists.");

        var d = new Department { DepartmentCode = code, DepartmentName = name, Status = RecordStatus.Active };
        _db.Departments.Add(d);
        await _db.SaveChangesAsync();
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "DEPARTMENTS",
            EntityID = d.DepartmentID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new { d.DepartmentCode, d.DepartmentName, Status = d.Status.ToString() })
        });
        await _db.SaveChangesAsync();
        return d;
    }

    public async Task<Department> UpdateAsync(int id, string code, string name, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "DEPARTMENTS", "update a department", ActorGuard.AccountingWriteRoles);

        code = (code ?? string.Empty).Trim();
        name = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Code and Name are required.");
        var d = await _db.Departments.FirstOrDefaultAsync(x => x.DepartmentID == id)
            ?? throw new InvalidOperationException("Department not found.");
        if (await _db.Departments.AnyAsync(x => x.DepartmentCode == code && x.DepartmentID != id))
            throw new InvalidOperationException("A department with this code already exists.");

        var old = JsonSerializer.Serialize(new { d.DepartmentCode, d.DepartmentName, Status = d.Status.ToString() });
        d.DepartmentCode = code;
        d.DepartmentName = name;
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "DEPARTMENTS",
            EntityID = d.DepartmentID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = old,
            NewValues = JsonSerializer.Serialize(new { d.DepartmentCode, d.DepartmentName, Status = d.Status.ToString() })
        });
        await _db.SaveChangesAsync();
        return d;
    }

    public async Task<Department> ToggleStatusAsync(int id, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "DEPARTMENTS", "change a department status", ActorGuard.AccountingWriteRoles);

        var d = await _db.Departments.FirstOrDefaultAsync(x => x.DepartmentID == id)
            ?? throw new InvalidOperationException("Department not found.");
        var oldStatus = d.Status;
        d.Status = d.Status == RecordStatus.Active ? RecordStatus.Inactive : RecordStatus.Active;
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "DEPARTMENTS",
            EntityID = d.DepartmentID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = $"{{\"Status\":\"{oldStatus}\"}}",
            NewValues = $"{{\"Status\":\"{d.Status}\"}}"
        });
        await _db.SaveChangesAsync();
        return d;
    }
}
