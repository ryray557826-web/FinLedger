using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Infrastructure.Persistence;

public record TableSyncStat(string TableName, int Inserted, int Updated);
public record CloudSyncSummary(int TotalInserted, int TotalUpdated, List<TableSyncStat> Tables, DateTime SyncedAtUtc);

/// <summary>
/// One-way comparison row. <see cref="PendingNewCount"/> counts local primary
/// keys missing from the cloud; <see cref="ModifiedCount"/> counts shared keys
/// whose column values differ.
/// </summary>
public record TableComparisonRow(
    string TableName, int LocalCount, int CloudCount, int PendingNewCount, string Status,
    int ModifiedCount = 0);

public record CloudComparisonResult(
    bool CloudReachable, string CloudMessage,
    int TotalLocalRows, int TotalCloudRows, int TotalPendingNew,
    DateTime? LastSyncedUtc, List<TableComparisonRow> Tables, int TotalModified = 0);

public static class CloudSyncService
{
    private static readonly string[] SyncOrder =
    {
        "DEPARTMENTS", "USERS", "FISCAL_PERIODS", "CHART_OF_ACCOUNTS", "TAX_CODES",
        "CUSTOMERS", "VENDORS", "ALERT_RULES",
        "JOURNAL_ENTRIES", "JOURNAL_LINES",
        "INVOICES", "INVOICE_LINES",
        "BILLS", "BILL_LINES",
        "PAYMENTS",
        "EXPENSE_CLAIMS", "EXPENSE_LINES",
        "BUDGETS", "SYSTEM_ALERTS", "AUDIT_LOGS"
    };

    private static readonly HashSet<string> AllowedTables =
        new(SyncOrder, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Physical table names reserved for module data - excluded from auto-scope sync.
    /// Operators must explicitly request these via UI checkboxes in CloudSyncComparisonView.
    /// </summary>
    private static readonly HashSet<string> ModuleDataTables = new(StringComparer.OrdinalIgnoreCase)
    {
        "MOD_CUSTOM_TABLES", "MOD_DATA_COLUMNS"
    };

    private static readonly Regex SafeIdentifier = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    /// <summary>
    /// Check if a table name is reserved for module data and should require explicit sync.
    /// </summary>
    private static bool IsModuleDataTable(string tableName)
    {
        return ModuleDataTables.Contains(tableName, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// SQL Server only accepts identifiers from the metadata allowlist. Table names
    /// come from <see cref="SyncOrder"/> and column names come from sys.columns, but
    /// every identifier is still validated and bracket-quoted before interpolation.
    /// </summary>
    private static string QuoteIdentifier(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier) || !SafeIdentifier.IsMatch(identifier))
            throw new InvalidOperationException($"Unsafe SQL identifier: '{identifier}'.");
        return "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    private static string QuoteTable(string table)
    {
        if (!AllowedTables.Contains(table))
            throw new InvalidOperationException($"Table '{table}' is not part of the cloud sync allowlist.");
        return QuoteIdentifier(table);
    }

    private static bool IsAppendOnly(string table) =>
        string.Equals(table, "AUDIT_LOGS", StringComparison.OrdinalIgnoreCase);

    private static SqlCommand NewCmd(SqlConnection conn, SqlTransaction? tx = null, string? sql = null)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 120;
        if (tx is not null) cmd.Transaction = tx;
        if (sql is not null) cmd.CommandText = sql;
        return cmd;
    }

    public static async Task<(bool Ok, string Message, int LocalRows, int CloudRows)> TestCloudAsync(
        string localConnStr, string cloudConnStr)
    {
        try
        {
            await using var lConn = new SqlConnection(localConnStr);
            await lConn.OpenAsync();
            int localRows = await CountCoreRowsAsync(lConn);

            await using var cConn = new SqlConnection(cloudConnStr);
            await cConn.OpenAsync();
            int cloudRows = await CountCoreRowsAsync(cConn);

            return (true, "Connected to both Local and Cloud SQL Server.", localRows, cloudRows);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, 0, 0);
        }
    }

    private static async Task<int> CountCoreRowsAsync(SqlConnection conn)
    {
        await using var cmd = NewCmd(conn, sql: @"
            IF OBJECT_ID(N'dbo.JOURNAL_ENTRIES', N'U') IS NULL SELECT 0;
            ELSE SELECT
                (SELECT COUNT(*) FROM dbo.USERS) +
                (SELECT COUNT(*) FROM dbo.JOURNAL_ENTRIES) +
                (SELECT COUNT(*) FROM dbo.INVOICES) +
                (SELECT COUNT(*) FROM dbo.BILLS) +
                (SELECT COUNT(*) FROM dbo.PAYMENTS) +
                (SELECT COUNT(*) FROM dbo.EXPENSE_CLAIMS);");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    public static async Task<CloudSyncSummary> SyncLocalToCloudAsync(
        FinLedgerDbContext localDb, string localConnStr, string cloudConnStr, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(localDb, actorUserId, "CLOUD_SYNC", "SyncLocalToCloud", ActorGuard.AccountingWriteRoles);

        await using var lConn = new SqlConnection(localConnStr);
        await lConn.OpenAsync();

        await using var cConn = new SqlConnection(cloudConnStr);
        await cConn.OpenAsync();

        // Ensure cloud schema is created/migrated (safe, additive; no data wipe).
        // Previously this only ran for fresh cloud DBs, which left existing cloud DBs
        // behind when local schema gained new columns (e.g. ALERT_RULES.RuleKind).
        await cConn.CloseAsync();
        var cloudOpts = new DbContextOptionsBuilder<FinLedgerDbContext>()
            .UseSqlServer(cloudConnStr, o => o.CommandTimeout(120)).Options;
        await using (var cloudCtx = new FinLedgerDbContext(cloudOpts))
        {
            await DatabaseInitializer.EnsureReadyAsync(cloudCtx);
        }
        await cConn.OpenAsync();

        var stats = new List<TableSyncStat>();
        int totalIns = 0, totalUpd = 0;

        await using var tx = (SqlTransaction)await cConn.BeginTransactionAsync();
        try
        {
            var deferredCoaParents = new List<(object Id, object ParentId)>();
            var deferredJeReversals = new List<(object Id, object RevId)>();

            foreach (var table in SyncOrder)
            {
                var (localCols, pkCol, identityCol) = await GetTableMetaAsync(lConn, table);
                if (localCols.Count == 0 || pkCol is null) continue;

                // Use only columns that exist in BOTH databases so additive schema drift
                // (e.g. local has a new column not yet on cloud) does not break sync.
                var (cloudCols, cloudPk, cloudIdentity) = await GetTableMetaAsync(cConn, table);
                var cols = localCols
                    .Where(c => cloudCols.Contains(c, StringComparer.OrdinalIgnoreCase))
                    .ToList();
                if (cols.Count == 0 || !cols.Contains(pkCol, StringComparer.OrdinalIgnoreCase))
                    continue;
                if (cloudPk is not null && !string.Equals(cloudPk, pkCol, StringComparison.OrdinalIgnoreCase))
                    continue;

                var localRows = await ReadRowsAsync(lConn, table, cols);
                if (localRows.Count == 0) { stats.Add(new TableSyncStat(table, 0, 0)); continue; }

                var cloudIds = await ReadExistingKeysAsync(cConn, tx, table, pkCol);
                int insCount = 0, updCount = 0;
                bool hasIdentity = identityCol is not null && cloudIdentity is not null
                    && string.Equals(identityCol, cloudIdentity, StringComparison.OrdinalIgnoreCase)
                    && cols.Contains(identityCol, StringComparer.OrdinalIgnoreCase);

                var toInsert = new List<Dictionary<string, object?>>();
                var toUpdate = new List<Dictionary<string, object?>>();

                foreach (var row in localRows)
                {
                    if (cloudIds.Contains(row[pkCol]!)) toUpdate.Add(row);
                    else toInsert.Add(row);
                }

                // Batched multi-row inserts (25 rows per round-trip for fast remote sync!)
                if (toInsert.Count > 0)
                {
                    if (hasIdentity)
                        await using (var onCmd = NewCmd(cConn, tx, $"SET IDENTITY_INSERT dbo.{QuoteTable(table)} ON;"))
                            await onCmd.ExecuteNonQueryAsync();

                    var colList = string.Join(", ", cols.Select(QuoteIdentifier));
                    const int batchSize = 25;
                    for (int offset = 0; offset < toInsert.Count; offset += batchSize)
                    {
                        var batch = toInsert.Skip(offset).Take(batchSize).ToList();
                        await using var icmd = NewCmd(cConn, tx);
                        var valueTuples = new List<string>();
                        for (int r = 0; r < batch.Count; r++)
                        {
                            var row = new Dictionary<string, object?>(batch[r]);
                            if (table == "CHART_OF_ACCOUNTS" && row.TryGetValue("ParentAccountID", out var pid) && pid is not null)
                            {
                                deferredCoaParents.Add((row[pkCol]!, pid));
                                row["ParentAccountID"] = null;
                            }
                            if (table == "JOURNAL_ENTRIES" && row.TryGetValue("ReversesEntryID", out var rid) && rid is not null)
                            {
                                deferredJeReversals.Add((row[pkCol]!, rid));
                                row["ReversesEntryID"] = null;
                            }

                            var pNames = new List<string>();
                            for (int c = 0; c < cols.Count; c++)
                            {
                                string pn = $"@p{r}_{c}";
                                pNames.Add(pn);
                                icmd.Parameters.AddWithValue(pn, row[cols[c]] ?? DBNull.Value);
                            }
                            valueTuples.Add("(" + string.Join(", ", pNames) + ")");
                        }
                        icmd.CommandText = $"INSERT INTO dbo.{QuoteTable(table)} ({colList}) VALUES {string.Join(", ", valueTuples)};";
                        await icmd.ExecuteNonQueryAsync();
                        insCount += batch.Count;
                    }

                    if (hasIdentity)
                        await using (var offCmd = NewCmd(cConn, tx, $"SET IDENTITY_INSERT dbo.{QuoteTable(table)} OFF;"))
                            await offCmd.ExecuteNonQueryAsync();
                }

                // Push updates for every mutable table. AUDIT_LOGS stays append-only so
                // the cloud trail cannot be rewritten by a later local edit.
                if (toUpdate.Count > 0 && !IsAppendOnly(table))
                {
                    var updateCols = cols.Where(c => c != pkCol).ToList();
                    if (updateCols.Count > 0)
                    {
                        var setClause = string.Join(", ", updateCols.Select((c, idx) => $"{QuoteIdentifier(c)} = @p{idx}"));
                        var sql = $"UPDATE dbo.{QuoteTable(table)} SET {setClause} WHERE {QuoteIdentifier(pkCol)} = @pk;";
                        foreach (var row in toUpdate)
                        {
                            await using var ucmd = NewCmd(cConn, tx, sql);
                            for (int idx = 0; idx < updateCols.Count; idx++)
                                ucmd.Parameters.AddWithValue($"@p{idx}", row[updateCols[idx]] ?? DBNull.Value);
                            ucmd.Parameters.AddWithValue("@pk", row[pkCol]!);
                            await ucmd.ExecuteNonQueryAsync();
                            updCount++;
                        }
                    }
                }

                totalIns += insCount;
                totalUpd += updCount;
                stats.Add(new TableSyncStat(table, insCount, updCount));
            }

            foreach (var (id, pid) in deferredCoaParents)
            {
                await using var cmd = NewCmd(cConn, tx, $"UPDATE dbo.{QuoteTable("CHART_OF_ACCOUNTS")} SET {QuoteIdentifier("ParentAccountID")} = @p WHERE {QuoteIdentifier("AccountID")} = @id;");
                cmd.Parameters.AddWithValue("@p", pid); cmd.Parameters.AddWithValue("@id", id);
                await cmd.ExecuteNonQueryAsync();
            }

            foreach (var (id, rid) in deferredJeReversals)
            {
                await using var cmd = NewCmd(cConn, tx, $"UPDATE dbo.{QuoteTable("JOURNAL_ENTRIES")} SET {QuoteIdentifier("ReversesEntryID")} = @r WHERE {QuoteIdentifier("JournalEntryID")} = @id;");
                cmd.Parameters.AddWithValue("@r", rid); cmd.Parameters.AddWithValue("@id", id);
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        localDb.AuditLogs.Add(new AuditLog
        {
            EntityName = "CLOUD_SYNC",
            EntityID = "MonsterASP",
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new { totalIns, totalUpd, syncedAt = DateTime.UtcNow })
        });
        await localDb.SaveChangesAsync();

        return new CloudSyncSummary(totalIns, totalUpd, stats, DateTime.UtcNow);
    }

    public static async Task<CloudComparisonResult> CompareLocalAndCloudAsync(
        FinLedgerDbContext localDb, string localConnStr, string cloudConnStr)
    {
        var lastSync = await localDb.AuditLogs
            .Where(a => a.EntityName == "CLOUD_SYNC")
            .OrderByDescending(a => a.LogID)
            .Select(a => (DateTime?)a.DateRecorded)
            .FirstOrDefaultAsync();

        var rows = new List<TableComparisonRow>();
        int totLocal = 0, totCloud = 0, totPending = 0, totModified = 0;

        await using var lConn = new SqlConnection(localConnStr);
        await lConn.OpenAsync();

        SqlConnection? cConn = null;
        bool cloudOk = false;
        string cloudMsg = "Cloud connection string is not configured.";

        if (!string.IsNullOrWhiteSpace(cloudConnStr) && !cloudConnStr.Contains("YOUR_DB_HOST"))
        {
            try
            {
                cConn = new SqlConnection(cloudConnStr);
                await cConn.OpenAsync();
                cloudOk = true;
                cloudMsg = "Connected to MonsterASP Cloud SQL Server.";
            }
            catch (Exception ex)
            {
                cloudMsg = ex.Message;
                cConn?.Dispose();
                cConn = null;
            }
        }

        try
        {
            foreach (var table in SyncOrder)
            {
                try
                {
                    var (localCols, localPk, _) = await GetTableMetaAsync(lConn, table);
                    if (localPk is null || localCols.Count == 0) continue;

                    var localRows = await ReadRowsAsync(lConn, table, localCols);
                    int lCnt = localRows.Count;
                    int cCnt = 0, pending = lCnt, modified = 0;
                    string status;

                    if (!cloudOk || cConn is null)
                    {
                        status = "Cloud Offline";
                    }
                    else if (!await TableExistsAsync(cConn, table))
                    {
                        status = lCnt == 0 ? "Empty" : $"Local Ahead (+{lCnt})";
                    }
                    else
                    {
                        var (cloudCols, cloudPk, _) = await GetTableMetaAsync(cConn, table);
                        var commonCols = localCols
                            .Where(c => cloudCols.Contains(c, StringComparer.OrdinalIgnoreCase))
                            .ToList();
                        var pkCol = localPk;

                        bool schemaMismatch =
                            localCols.Count != cloudCols.Count
                            || localCols.Any(c => !cloudCols.Contains(c, StringComparer.OrdinalIgnoreCase))
                            || cloudCols.Any(c => !localCols.Contains(c, StringComparer.OrdinalIgnoreCase));

                        if (cloudPk is null || !commonCols.Contains(pkCol, StringComparer.OrdinalIgnoreCase))
                        {
                            cCnt = await CountRowsAsync(cConn, table);
                            status = "Schema Mismatch";
                        }
                        else
                        {
                            var cloudRows = await ReadRowsAsync(cConn, table, commonCols);
                            cCnt = cloudRows.Count;

                            // Compare using common columns to tolerate additive schema drift.
                            var localByKey = localRows
                                .GroupBy(r => r[pkCol]!)
                                .ToDictionary(g => g.Key, g => g.First());
                            var cloudByKey = cloudRows
                                .GroupBy(r => r[pkCol]!)
                                .ToDictionary(g => g.Key, g => g.First());

                            pending = localByKey.Keys.Count(k => !cloudByKey.ContainsKey(k));
                            modified = localByKey.Count(pair =>
                                cloudByKey.TryGetValue(pair.Key, out var cloudRow)
                                && !RowsEqual(pair.Value, cloudRow, commonCols));

                            status = schemaMismatch
                                ? $"Schema Drift (+{pending}/{modified})"
                                : (lCnt == 0 && cCnt == 0) ? "Empty"
                                : (pending == 0 && modified == 0 && lCnt == cCnt) ? "Synced"
                                : pending > 0 ? $"Local Ahead (+{pending})"
                                : modified > 0 ? $"Modified ({modified})"
                                : "Cloud Diff";
                        }
                    }

                    totLocal += lCnt;
                    totCloud += cCnt;
                    totPending += cloudOk ? pending : lCnt;
                    totModified += cloudOk ? modified : 0;
                    rows.Add(new TableComparisonRow(
                        table, lCnt, cCnt, cloudOk ? pending : lCnt, status, cloudOk ? modified : 0));
                }
                catch (Exception ex) when (ex is SqlException || ex is InvalidOperationException || ex is ApplicationException)
                {
                    // Keep comparison usable when one table is unavailable or has schema drift.
                    int lCnt = 0;
                    try { lCnt = await CountRowsAsync(lConn, table); } catch { /* best effort */ }
                    int cCnt = 0;
                    if (cloudOk && cConn is not null)
                    {
                        try { if (await TableExistsAsync(cConn, table)) cCnt = await CountRowsAsync(cConn, table); } catch { /* best effort */ }
                    }
                    totLocal += lCnt;
                    totCloud += cCnt;
                    var status = ex.Message.Contains("Invalid column name", StringComparison.OrdinalIgnoreCase)
                        || ex.Message.Contains("Schema", StringComparison.OrdinalIgnoreCase)
                            ? "Schema Mismatch"
                            : "Compare Error";
                    rows.Add(new TableComparisonRow(table, lCnt, cCnt, cloudOk ? lCnt : lCnt, status, 0));
                    totPending += cloudOk ? lCnt : lCnt;
                }
            }
        }
        finally
        {
            if (cConn is not null) await cConn.DisposeAsync();
        }

        return new CloudComparisonResult(
            cloudOk, cloudMsg, totLocal, totCloud, totPending, lastSync, rows, totModified);
    }

    private static bool RowsEqual(
        Dictionary<string, object?> local, Dictionary<string, object?> cloud, List<string> cols)
    {
        foreach (var col in cols)
        {
            if (!ValuesEqual(local.TryGetValue(col, out var lv) ? lv : null,
                             cloud.TryGetValue(col, out var cv) ? cv : null))
                return false;
        }
        return true;
    }

    private static bool ValuesEqual(object? a, object? b)
    {
        if (a is null || a is DBNull) return b is null || b is DBNull;
        if (b is null || b is DBNull) return false;
        if (a is byte[] ab && b is byte[] bb) return ab.SequenceEqual(bb);
        if (a.GetType() == b.GetType()) return a.Equals(b);
        return string.Equals(
            Convert.ToString(a, CultureInfo.InvariantCulture),
            Convert.ToString(b, CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    private static async Task<bool> TableExistsAsync(SqlConnection conn, string table)
    {
        await using var cmd = NewCmd(conn, sql: "SELECT CASE WHEN OBJECT_ID(@obj, N'U') IS NOT NULL THEN 1 ELSE 0 END;");
        cmd.Parameters.AddWithValue("@obj", $"dbo.{table}");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
    }

    private static async Task<int> CountRowsAsync(SqlConnection conn, string table)
    {
        if (!await TableExistsAsync(conn, table)) return 0;
        await using var cmd = NewCmd(conn, sql: $"SELECT COUNT(*) FROM dbo.{QuoteTable(table)};");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task<(List<string> Cols, string? PkCol, string? IdentityCol)> GetTableMetaAsync(SqlConnection conn, string table)
    {
        var cols = new List<string>();
        string? idCol = null;
        await using (var cmd = NewCmd(conn, sql: @"
            SELECT c.name, c.is_identity
            FROM sys.columns c
            JOIN sys.types t ON c.user_type_id = t.user_type_id
            WHERE c.object_id = OBJECT_ID(@obj) AND c.is_computed = 0 AND t.name <> 'timestamp'
            ORDER BY c.column_id;"))
        {
            cmd.Parameters.AddWithValue("@obj", $"dbo.{table}");
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var name = r.GetString(0);
                cols.Add(name);
                if (r.GetBoolean(1)) idCol = name;
            }
        }

        string? pkCol = null;
        await using (var pkCmd = NewCmd(conn, sql: @"
            SELECT TOP 1 col.name
            FROM sys.indexes ix
            JOIN sys.index_columns ic ON ix.object_id = ic.object_id AND ix.index_id = ic.index_id
            JOIN sys.columns col ON ic.object_id = col.object_id AND ic.column_id = col.column_id
            WHERE ix.object_id = OBJECT_ID(@obj) AND ix.is_primary_key = 1
            ORDER BY ic.key_ordinal;"))
        {
            pkCmd.Parameters.AddWithValue("@obj", $"dbo.{table}");
            pkCol = await pkCmd.ExecuteScalarAsync() as string;
        }
        return (cols, pkCol ?? idCol, idCol);
    }

    private static async Task<List<Dictionary<string, object?>>> ReadRowsAsync(SqlConnection conn, string table, List<string> cols)
    {
        var list = new List<Dictionary<string, object?>>();
        var colSql = string.Join(", ", cols.Select(QuoteIdentifier));
        await using var cmd = NewCmd(conn, sql: $"SELECT {colSql} FROM dbo.{QuoteTable(table)};");
        try
        {
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var dict = new Dictionary<string, object?>();
                for (int i = 0; i < cols.Count; i++)
                    dict[cols[i]] = r.IsDBNull(i) ? null : r.GetValue(i);
                list.Add(dict);
            }
        }
        catch (SqlException ex)
        {
            // Module data tables require explicit sync - wrap and re-throw as ApplicationException
            var tableName = string.IsNullOrWhiteSpace(table) ? "UNKNOWN" : table;
            throw new ApplicationException($"Database access error when reading {tableName}: {ex.Message}", ex);
        }
        return list;
    }

    private static async Task<HashSet<object>> ReadExistingKeysAsync(SqlConnection conn, SqlTransaction tx, string table, string pkCol)
    {
        var set = new HashSet<object>();
        await using var cmd = NewCmd(conn, tx, $"SELECT {QuoteIdentifier(pkCol)} FROM dbo.{QuoteTable(table)};");
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) set.Add(r.GetValue(0));
        return set;
    }
}
