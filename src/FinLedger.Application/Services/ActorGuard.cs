using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

/// <summary>
/// Re-validates the acting user at the service boundary so financial writes
/// cannot be performed by a stale, deactivated, unknown, or read-only session
/// even when the UI guard is bypassed. Denied attempts are always audited.
/// </summary>
public static class ActorGuard
{
    /// <summary>Roles allowed to create or change accounting master data.</summary>
    public static readonly UserRole[] AccountingWriteRoles =
    {
        UserRole.SuperAdmin,
        UserRole.Accountant,
        UserRole.FinanceManager
    };

    /// <summary>Roles allowed to perform day-to-day operational writes such as expenses.</summary>
    public static readonly UserRole[] OperationalWriteRoles =
    {
        UserRole.SuperAdmin,
        UserRole.Accountant,
        UserRole.FinanceManager,
        UserRole.OfficeClerk
    };

    /// <summary>Roles allowed to change alert policy thresholds.</summary>
    public static readonly UserRole[] AlertAdminRoles =
    {
        UserRole.SuperAdmin,
        UserRole.FinanceManager
    };

    public static async Task<User> EnsureActiveAsync(
        IFinLedgerDbContext db,
        int userId,
        string entityName,
        string action)
        => await EnsureAuthorizedAsync(db, userId, entityName, action, null);

    /// <summary>
    /// Ensures the actor exists, is active, and (when <paramref name="allowedRoles"/>
    /// is supplied) belongs to an allowed role. Auditor writes are always rejected.
    /// </summary>
    public static async Task<User> EnsureAuthorizedAsync(
        IFinLedgerDbContext db,
        int userId,
        string entityName,
        string action,
        IReadOnlyCollection<UserRole>? allowedRoles)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.UserID == userId)
            ?? throw DomainException.NotFound("Acting user not found.");

        if (actor.Status != RecordStatus.Active)
        {
            await RecordDeniedWriteAsync(
                db, actor, entityName, action, allowedRoles,
                $"Inactive user attempted to {action}.");

            throw DomainException.Forbidden(
                "An active user session is required to perform this action.");
        }

        if (allowedRoles is not null && !allowedRoles.Contains(actor.Role))
        {
            var reason = actor.Role == UserRole.Auditor
                ? "Auditor role is strictly read-only."
                : $"Role {actor.Role} is not permitted to {action}.";

            await RecordDeniedWriteAsync(db, actor, entityName, action, allowedRoles, reason);

            throw DomainException.Forbidden(
                actor.Role == UserRole.Auditor
                    ? "Auditor role is strictly read-only."
                    : "You do not have permission for this action.");
        }

        return actor;
    }

    private static async Task RecordDeniedWriteAsync(
        IFinLedgerDbContext db,
        User actor,
        string entityName,
        string action,
        IReadOnlyCollection<UserRole>? allowedRoles,
        string reason)
    {
        db.AuditLogs.Add(new AuditLog
        {
            EntityName = entityName,
            EntityID = actor.UserID.ToString(),
            ActionType = AuditActionType.UnauthorizedWrite,
            UserID = actor.UserID,
            NewValues = JsonSerializer.Serialize(new
            {
                reason,
                action,
                status = actor.Status.ToString(),
                role = actor.Role.ToString(),
                allowedRoles = allowedRoles?.Select(r => r.ToString()).ToArray()
            })
        });

        await db.SaveChangesAsync();
    }
}
