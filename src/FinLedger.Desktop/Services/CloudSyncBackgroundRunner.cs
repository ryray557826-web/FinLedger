using System.Text.Json;
using FinLedger.Application.Services;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Services;

public sealed class CloudSyncBackgroundRunner : IDisposable
{
    private static readonly object AutoSyncGate = new();
    private static bool _autoSyncEnabled = SyncSettingsStore.LoadAutoSyncEnabled();

    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly string _localConnStr;
    private readonly System.Threading.Timer _timer;
    private int _running;

    public CloudSyncBackgroundRunner(Func<FinLedgerDbContext> dbFactory, string localConnStr, TimeSpan? interval = null)
    {
        _dbFactory = dbFactory;
        _localConnStr = localConnStr;
        var period = interval ?? TimeSpan.FromMinutes(2);
        _timer = new System.Threading.Timer(_ => _ = RunCycleAsync(), null, TimeSpan.FromSeconds(10), period);
    }

    /// <summary>
    /// User-controlled switch for the 2-minute automatic push. Manual sync from
    /// the Cloud Sync screen is unaffected. The value is persisted beside the
    /// DPAPI cloud secret so the preference survives restarts.
    /// </summary>
    public static bool IsAutoSyncEnabled
    {
        get
        {
            lock (AutoSyncGate) return _autoSyncEnabled;
        }
        set
        {
            lock (AutoSyncGate)
            {
                if (_autoSyncEnabled == value) return;
                _autoSyncEnabled = value;
                SyncSettingsStore.SaveAutoSyncEnabled(value);
            }
        }
    }

    public static string SettingsPath => SyncSettingsStore.SettingsPath;

    private async Task RunCycleAsync()
    {
        // A paused toggle skips the cycle cleanly; manual sync remains available.
        if (!IsAutoSyncEnabled) return;
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            var cloudConn = CloudSecretStore.Read();
            if (string.IsNullOrWhiteSpace(cloudConn) ||
                string.Equals(cloudConn.Trim(), _localConnStr.Trim(), StringComparison.OrdinalIgnoreCase))
                return;

            await using var db = _dbFactory();
            var cmp = await CloudSyncService.CompareLocalAndCloudAsync(db, _localConnStr, cloudConn);
            if (!cmp.CloudReachable) return;

            bool dataPending = cmp.Tables.Any(t => t.TableName != "AUDIT_LOGS" && (t.PendingNewCount > 0 || t.ModifiedCount > 0));
            if (!dataPending)
            {
                var auditPending = cmp.Tables.FirstOrDefault(t => t.TableName == "AUDIT_LOGS")?.PendingNewCount ?? 0;
                if (auditPending <= 0) return;

                // Avoid re-syncing if the only pending audit row is the previous CLOUD_SYNC log itself
                var latestIsSelfSync = await db.AuditLogs
                    .OrderByDescending(a => a.LogID)
                    .Select(a => a.EntityName == "CLOUD_SYNC")
                    .FirstOrDefaultAsync();
                if (latestIsSelfSync) return;
            }

            var adminId = await db.Users
                .Where(u => u.Role == UserRole.SuperAdmin && u.Status == RecordStatus.Active)
                .Select(u => u.UserID)
                .FirstOrDefaultAsync();
            if (adminId <= 0) return;

            var summary = await CloudSyncService.SyncLocalToCloudAsync(db, _localConnStr, cloudConn, adminId);
            AppLogger.LogInfo($"Auto Cloud Sync: +{summary.TotalInserted} inserted, {summary.TotalUpdated} updated.", "CloudSync.Background");
        }
        catch (Exception ex)
        {
            AppLogger.LogError(ex, "CloudSync.Background");
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    public void Dispose() => _timer.Dispose();
}

/// <summary>
/// Tiny JSON settings file (%LocalAppData%\FinLedger\sync-settings.json) for
/// desktop sync preferences. Kept alongside cloud.dpapi but contains no secret.
/// </summary>
internal static class SyncSettingsStore
{
    public static string SettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FinLedger",
            "sync-settings.json");

    public static bool LoadAutoSyncEnabled()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return true;
            using var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath));
            if (doc.RootElement.TryGetProperty("autoSyncEnabled", out var el) &&
                (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False))
                return el.GetBoolean();
        }
        catch (IOException) { /* fall back to enabled */ }
        catch (JsonException) { /* corrupted preferences -> enabled */ }
        catch (UnauthorizedAccessException) { /* read-only profile -> enabled */ }
        return true;
    }

    public static void SaveAutoSyncEnabled(bool enabled)
    {
        try
        {
            var directory = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(directory);
            File.WriteAllText(
                SettingsPath,
                JsonSerializer.Serialize(new { autoSyncEnabled = enabled }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (IOException) { /* best-effort preference write */ }
        catch (UnauthorizedAccessException) { /* best-effort preference write */ }
    }
}
