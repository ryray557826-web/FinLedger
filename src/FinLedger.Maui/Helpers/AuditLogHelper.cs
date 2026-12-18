using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using System.Text.Json;

namespace FinLedger.Maui;

/// <summary>
/// Helper for creating audit log entries in MAUI when business actions occur.
/// Provides consistent logging across create/update/delete/post/void/approve/reject operations.
/// </summary>
public static class AuditLogHelper
{
    /// <summary>
    /// Creates and saves an audit log entry for a business action.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="userId">The ID of the user performing the action.</param>
    /// <param name="actionType">The audit action type.</param>
    /// <param name="entityName">The type of entity being acted upon (e.g., "Invoice", "Bill").</param>
    /// <param name="entityId">The ID or identifier of the entity.</param>
    /// <param name="oldValues">Optional dictionary of old values for the entity (for updates).</param>
    /// <param name="newValues">Optional dictionary of new values for the entity.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LogActionAsync(
        FinLedgerDbContext db,
        int userId,
        AuditActionType actionType,
        string entityName,
        string entityId,
        Dictionary<string, object?>? oldValues = null,
        Dictionary<string, object?>? newValues = null)
    {
        try
        {
            var auditLog = new AuditLog
            {
                UserID = userId,
                DateRecorded = DateTime.UtcNow,
                ActionType = actionType,
                EntityName = entityName,
                EntityID = entityId,
                OldValues = oldValues != null ? JsonSerializer.Serialize(oldValues) : null,
                NewValues = newValues != null ? JsonSerializer.Serialize(newValues) : null
            };

            db.AuditLogs.Add(auditLog);
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Log to console but don't throw; audit logging failure shouldn't break the main operation
            System.Diagnostics.Debug.WriteLine($"Audit logging failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Creates and saves an audit log entry for a document creation action.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="userId">The ID of the user creating the document.</param>
    /// <param name="entityName">The type of document (e.g., "Invoice", "Bill").</param>
    /// <param name="entityId">The ID/number of the document.</param>
    /// <param name="documentNumber">The human-readable document number (e.g., "INV-2026-0001").</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LogCreateAsync(
        FinLedgerDbContext db,
        int userId,
        string entityName,
        string entityId,
        string documentNumber)
    {
        var newValues = new Dictionary<string, object?>
        {
            { "DocumentNumber", documentNumber },
            { "Status", "Draft" },
            { "CreatedAt", DateTime.UtcNow }
        };

        await LogActionAsync(db, userId, AuditActionType.Insert, entityName, entityId, null, newValues);
    }

    /// <summary>
    /// Creates and saves an audit log entry for a document update action.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="userId">The ID of the user updating the document.</param>
    /// <param name="entityName">The type of document (e.g., "Invoice", "Bill").</param>
    /// <param name="entityId">The ID/number of the document.</param>
    /// <param name="changes">Dictionary describing what was changed.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LogUpdateAsync(
        FinLedgerDbContext db,
        int userId,
        string entityName,
        string entityId,
        Dictionary<string, object?> changes)
    {
        await LogActionAsync(db, userId, AuditActionType.Update, entityName, entityId, null, changes);
    }

    /// <summary>
    /// Creates and saves an audit log entry for a document post action.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="userId">The ID of the user posting the document.</param>
    /// <param name="entityName">The type of document (e.g., "Invoice", "Bill").</param>
    /// <param name="entityId">The ID/number of the document.</param>
    /// <param name="documentNumber">The document number.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LogPostAsync(
        FinLedgerDbContext db,
        int userId,
        string entityName,
        string entityId,
        string documentNumber)
    {
        var newValues = new Dictionary<string, object?>
        {
            { "DocumentNumber", documentNumber },
            { "Status", "Posted" },
            { "PostedAt", DateTime.UtcNow }
        };

        await LogActionAsync(db, userId, AuditActionType.Post, entityName, entityId, null, newValues);
    }

    /// <summary>
    /// Creates and saves an audit log entry for a document void action.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="userId">The ID of the user voiding the document.</param>
    /// <param name="entityName">The type of document (e.g., "Invoice", "Bill").</param>
    /// <param name="entityId">The ID/number of the document.</param>
    /// <param name="reason">Optional reason for voiding.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LogVoidAsync(
        FinLedgerDbContext db,
        int userId,
        string entityName,
        string entityId,
        string? reason = null)
    {
        var newValues = new Dictionary<string, object?>
        {
            { "Status", "Void" },
            { "VoidedAt", DateTime.UtcNow }
        };

        if (!string.IsNullOrWhiteSpace(reason))
            newValues["Reason"] = reason;

        await LogActionAsync(db, userId, AuditActionType.Delete, entityName, entityId, null, newValues);
    }

    /// <summary>
    /// Creates and saves an audit log entry for an approval action.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="userId">The ID of the user approving.</param>
    /// <param name="entityName">The type of object (e.g., "ExpenseClaim").</param>
    /// <param name="entityId">The ID of the object.</param>
    /// <param name="approvalNotes">Optional approval notes.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LogApproveAsync(
        FinLedgerDbContext db,
        int userId,
        string entityName,
        string entityId,
        string? approvalNotes = null)
    {
        var newValues = new Dictionary<string, object?>
        {
            { "Status", "Approved" },
            { "ApprovedAt", DateTime.UtcNow },
            { "ApprovedBy", userId }
        };

        if (!string.IsNullOrWhiteSpace(approvalNotes))
            newValues["ApprovalNotes"] = approvalNotes;

        await LogActionAsync(db, userId, AuditActionType.Post, entityName, entityId, null, newValues);
    }

    /// <summary>
    /// Creates and saves an audit log entry for a rejection action.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="userId">The ID of the user rejecting.</param>
    /// <param name="entityName">The type of object (e.g., "ExpenseClaim").</param>
    /// <param name="entityId">The ID of the object.</param>
    /// <param name="rejectionReason">Optional reason for rejection.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LogRejectAsync(
        FinLedgerDbContext db,
        int userId,
        string entityName,
        string entityId,
        string? rejectionReason = null)
    {
        var newValues = new Dictionary<string, object?>
        {
            { "Status", "Rejected" },
            { "RejectedAt", DateTime.UtcNow },
            { "RejectedBy", userId }
        };

        if (!string.IsNullOrWhiteSpace(rejectionReason))
            newValues["RejectionReason"] = rejectionReason;

        await LogActionAsync(db, userId, AuditActionType.Delete, entityName, entityId, null, newValues);
    }

    /// <summary>
    /// Creates and saves an audit log entry for a payment action.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="userId">The ID of the user recording the payment.</param>
    /// <param name="entityId">The ID of the document being paid (Invoice/Bill).</param>
    /// <param name="amount">The payment amount.</param>
    /// <param name="method">The payment method.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LogPaymentAsync(
        FinLedgerDbContext db,
        int userId,
        string entityId,
        decimal amount,
        string method)
    {
        var newValues = new Dictionary<string, object?>
        {
            { "DocumentID", entityId },
            { "Amount", amount },
            { "Method", method },
            { "PaymentDate", DateTime.UtcNow }
        };

        await LogActionAsync(db, userId, AuditActionType.Post, "DocumentPayment", entityId, null, newValues);
    }
}
