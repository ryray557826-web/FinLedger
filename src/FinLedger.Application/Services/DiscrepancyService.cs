using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

/// <summary>
/// Allows the read-only Auditor to raise a structured discrepancy flag without
/// granting any write, posting or budget-approval authority. The flag is
/// delivered as a Warning SystemAlert to every active Finance Manager for
/// review and remediation.
/// </summary>
public class DiscrepancyService
{
    public const string RuleCode = "AUDITOR_DISCREPANCY";
    public const string RuleName = "Auditor Discrepancy Flag";

    private readonly IFinLedgerDbContext _db;

    public DiscrepancyService(IFinLedgerDbContext db) => _db = db;

    public async Task<int> FlagAsync(
        int actorUserId,
        string source,
        string category,
        string details)
    {
        var actor = await _db.Users.FirstOrDefaultAsync(u => u.UserID == actorUserId)
            ?? throw DomainException.NotFound("Actor not found.");

        if (actor.Role is not (UserRole.Auditor or UserRole.FinanceManager))
            throw DomainException.RuleViolation("Only an Auditor or Finance Manager may raise a discrepancy flag.");

        if (string.IsNullOrWhiteSpace(category))
            throw DomainException.RuleViolation("A discrepancy category is required.");

        var managers = await _db.Users
            .Where(u => u.Role == UserRole.FinanceManager && u.Status == RecordStatus.Active)
            .Select(u => u.UserID)
            .ToListAsync();
        if (managers.Count == 0)
            throw DomainException.RuleViolation("No active Finance Manager is available to receive the discrepancy flag.");

        var rule = await _db.AlertRules.FirstOrDefaultAsync(r => r.RuleCode == RuleCode);
        if (rule is null)
        {
            rule = new AlertRule
            {
                RuleCode = RuleCode,
                RuleName = RuleName,
                ThresholdValue = 0m,
                Severity = AlertSeverity.Warning,
                TargetRole = nameof(UserRole.FinanceManager),
                Status = RecordStatus.Active
            };
            _db.AlertRules.Add(rule);
            await _db.SaveChangesAsync();
        }

        var message = $"[{category.Trim()}] {source.Trim()}: {details.Trim()}";
        var payload = JsonSerializer.Serialize(new
        {
            Source = source.Trim(),
            Category = category.Trim(),
            Details = details.Trim(),
            RaisedBy = actor.FullName,
            RaisedByUserId = actor.UserID,
            RaisedAtUtc = DateTime.UtcNow
        });

        foreach (var managerId in managers)
        {
            _db.SystemAlerts.Add(new SystemAlert
            {
                RuleID = rule.RuleID,
                UserID = managerId,
                Message = message,
                DetailsAndSuggestions = payload,
                IsDismissed = "No"
            });
        }

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "SYSTEM_ALERTS",
            EntityID = RuleCode,
            ActionType = AuditActionType.Insert,
            UserID = actor.UserID,
            NewValues = payload
        });

        await _db.SaveChangesAsync();
        return managers.Count;
    }
}
