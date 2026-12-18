using System.Text.Json;
using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Infrastructure.Persistence;

/// <summary>
/// Coordinates privileged database maintenance. The desktop screen only chooses
/// a file; authorization, the provider-specific operation and the audit record
/// are all owned here so maintenance cannot bypass the service layer.
/// </summary>
public sealed class DatabaseMaintenanceService
{
    private readonly FinLedgerDbContext _db;

    public DatabaseMaintenanceService(FinLedgerDbContext db) => _db = db;

    public DatabaseInfo GetInfo() => DatabaseBackupService.GetInfo(_db);

    public string GetDefaultBackupFileName() => DatabaseBackupService.GetDefaultFileName(_db);

    public async Task BackupAsync(
        int actorUserId,
        string destinationPath,
        CancellationToken ct = default)
    {
        await EnsureSuperAdminAsync(actorUserId, "back up the database", ct);

        var info = GetInfo();
        await DatabaseBackupService.BackupAsync(_db, destinationPath, ct);
        await WriteAuditAsync(
            actorUserId,
            "back up the database",
            new { info.Engine, info.DatabaseName, Path = destinationPath },
            ct);
    }

    public async Task RestoreAsync(
        int actorUserId,
        string sourcePath,
        CancellationToken ct = default)
    {
        await EnsureSuperAdminAsync(actorUserId, "restore the database", ct);

        var info = GetInfo();
        await DatabaseBackupService.RestoreAsync(_db, sourcePath, ct);

        // The audit row is written after the restore so it lives in the restored
        // database rather than being replaced by it.
        await WriteAuditAsync(
            actorUserId,
            "restore the database",
            new { info.Engine, info.DatabaseName, Source = sourcePath },
            ct);
    }

    /// <summary>
    /// Builds the full-ledger snapshot, writes it through <paramref name="writer"/>
    /// and only then records the audit row, so a failed export is not logged as
    /// a successful one.
    /// </summary>
    public async Task ExportArchiveAsync(
        int actorUserId,
        string generatedBy,
        string format,
        string destinationPath,
        Action<string, LedgerArchive> writer,
        CancellationToken ct = default)
    {
        await EnsureSuperAdminAsync(actorUserId, "export the full ledger archive", ct);

        var archive = await new LedgerArchiveService(_db).BuildAsync(generatedBy);
        writer(destinationPath, archive);

        await WriteAuditAsync(
            actorUserId,
            "export the full ledger archive",
            new { Format = format, Path = destinationPath, archive.Counts },
            ct);
    }

    private async Task EnsureSuperAdminAsync(int actorUserId, string action, CancellationToken ct)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db,
            actorUserId,
            "DATABASE",
            action,
            new[] { UserRole.SuperAdmin });
    }

    private async Task WriteAuditAsync(
        int actorUserId,
        string action,
        object details,
        CancellationToken ct)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "DATABASE",
            EntityID = GetInfo().DatabaseName,
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            DateRecorded = DateTime.UtcNow,
            NewValues = JsonSerializer.Serialize(new { action, details })
        });

        await _db.SaveChangesAsync(ct);
    }
}
