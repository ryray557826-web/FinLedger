using System.Text;
using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public sealed record ModuleTableColumnDraft(
    string Name,
    ModuleColumnType DataType,
    int MaxLength,
    bool IsRequired);

public sealed record ModuleTableColumnInfo(
    int ColumnID,
    string Name,
    ModuleColumnType DataType,
    int MaxLength,
    bool IsRequired,
    int SortOrder,
    string? ReferenceTable,
    string? ReferenceColumn);

public sealed record ModuleTableInfo(
    int TableID,
    int ModuleID,
    string TableName,
    string DisplayName,
    string Description,
    bool IsEnabled,
    DateTime CreatedAt,
    string? CreatedBy,
    IReadOnlyList<ModuleTableColumnInfo> Columns)
{
    public string LinkedTo => string.Join(", ", Columns
        .Where(c => !string.IsNullOrWhiteSpace(c.ReferenceTable))
        .Select(c => c.ReferenceTable)
        .Distinct(StringComparer.OrdinalIgnoreCase));

    public int ColumnCount => Columns.Count;
}

public sealed record LinkableTableInfo(string TableName, string KeyColumn, string DisplayName)
{
    public override string ToString() => $"{DisplayName} ({TableName})";
}

/// <summary>
/// Creates additive, namespaced data tables for runtime modules and links them to
/// core accounting tables through foreign keys. Only new <c>MOD_</c> tables are
/// ever created; existing tables, rows and constraints are never altered or
/// dropped. The operation is audited and restricted to a SuperAdmin.
/// </summary>
public static class ModuleDataTableService
{
    private static readonly UserRole[] AdminRoles = { UserRole.SuperAdmin };

    /// <summary>Core tables that a custom module may safely reference.</summary>
    public static readonly IReadOnlyList<LinkableTableInfo> LinkableTables = new[]
    {
        new LinkableTableInfo("CUSTOMERS", "CustomerID", "Customer"),
        new LinkableTableInfo("VENDORS", "VendorID", "Vendor"),
        new LinkableTableInfo("USERS", "UserID", "User"),
        new LinkableTableInfo("DEPARTMENTS", "DepartmentID", "Department"),
        new LinkableTableInfo("CHART_OF_ACCOUNTS", "AccountID", "GL Account"),
        new LinkableTableInfo("TAX_CODES", "TaxID", "Tax Code"),
        new LinkableTableInfo("JOURNAL_ENTRIES", "JournalEntryID", "Journal Entry"),
        new LinkableTableInfo("INVOICES", "InvoiceID", "Invoice"),
        new LinkableTableInfo("BILLS", "BillID", "Vendor Bill"),
        new LinkableTableInfo("SALES_DEALS", "DealID", "Sales Deal"),
        new LinkableTableInfo("EXPENSE_CLAIMS", "ClaimID", "Expense Claim"),
        new LinkableTableInfo("PAYMENTS", "PaymentID", "Payment"),
        new LinkableTableInfo("FISCAL_PERIODS", "PeriodID", "Fiscal Period"),
        new LinkableTableInfo("BUDGETS", "BudgetID", "Budget")
    };

    public static async Task<List<ModuleTableInfo>> GetTablesAsync(
        IFinLedgerDbContext db,
        int moduleId,
        CancellationToken ct = default)
    {
        var rows = await db.ModuleTables
            .AsNoTracking()
            .Include(t => t.Columns)
            .Where(t => t.ModuleID == moduleId)
            .OrderBy(t => t.DisplayName)
            .ToListAsync(ct);

        return rows.Select(ToInfo).ToList();
    }

    public static async Task<List<ModuleTableInfo>> GetAllTablesAsync(
        IFinLedgerDbContext db,
        CancellationToken ct = default)
    {
        var rows = await db.ModuleTables
            .AsNoTracking()
            .Include(t => t.Columns)
            .OrderBy(t => t.TableName)
            .ToListAsync(ct);

        return rows.Select(ToInfo).ToList();
    }

    /// <summary>Preview of the physical table name before the record is saved.</summary>
    public static string PreviewPhysicalName(string moduleCode, string displayName)
    {
        var module = Slug(moduleCode.Replace("CUSTOM_", string.Empty, StringComparison.OrdinalIgnoreCase));
        var table = Slug(displayName);
        var name = $"MOD_{Trim(module, 18)}_{Trim(table, 36)}".TrimEnd('_');
        return name.Length > 60 ? name[..60].TrimEnd('_') : name;
    }

    public static async Task<ModuleTableInfo> CreateTableAsync(
        IFinLedgerDbContext db,
        int moduleId,
        int actorUserId,
        string displayName,
        string description,
        IReadOnlyList<ModuleTableColumnDraft> columns,
        LinkableTableInfo? link,
        CancellationToken ct = default)
    {
        var actor = await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "MODULE_TABLES", "create a module data table", AdminRoles);

        var module = await db.SystemModules.FirstOrDefaultAsync(m => m.ModuleID == moduleId, ct)
            ?? throw DomainException.NotFound("Module not found.");

        displayName = (displayName ?? string.Empty).Trim();
        description = (description ?? string.Empty).Trim();
        if (displayName.Length < 2 || displayName.Length > 120)
            throw DomainException.RuleViolation("Table name must be between 2 and 120 characters.");
        if (description.Length > 512)
            throw DomainException.RuleViolation("Description must be 512 characters or less.");

        var drafts = NormalizeColumns(columns, link);
        var physicalName = await NextAvailableNameAsync(db, module.ModuleCode, displayName, ct);

        var table = new ModuleTable
        {
            ModuleID = module.ModuleID,
            TableName = physicalName,
            DisplayName = displayName,
            Description = description,
            IsEnabled = true,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = actor.UserName
        };

        for (int i = 0; i < drafts.Count; i++)
        {
            var draft = drafts[i];
            table.Columns.Add(new ModuleTableColumn
            {
                ColumnName = draft.Name,
                DataType = draft.DataType,
                MaxLength = draft.MaxLength,
                IsRequired = draft.IsRequired,
                SortOrder = (i + 1) * 10,
                ReferenceTable = draft.ReferenceTable,
                ReferenceColumn = draft.ReferenceColumn
            });
        }

        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction ? await db.Database.BeginTransactionAsync(ct) : null;

        db.ModuleTables.Add(table);
        await db.SaveChangesAsync(ct);

        var sql = BuildCreateTableSql(db, table);
        await db.Database.ExecuteSqlRawAsync(sql, ct);

        db.AuditLogs.Add(new AuditLog
        {
            EntityName = "MODULE_TABLES",
            EntityID = table.ModuleTableID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new
            {
                table.TableName,
                table.DisplayName,
                ModuleCode = module.ModuleCode,
                Columns = table.Columns.Select(c => new
                {
                    c.ColumnName,
                    DataType = c.DataType.ToString(),
                    c.MaxLength,
                    c.IsRequired,
                    c.ReferenceTable,
                    c.ReferenceColumn
                }).ToArray()
            })
        });
        await db.SaveChangesAsync(ct);

        if (tx is not null)
            await tx.CommitAsync(ct);

        return ToInfo(table);
    }

    // ------------------------------------------------------------------
    // Validation and naming
    // ------------------------------------------------------------------

    private sealed record PlannedColumn(
        string Name,
        ModuleColumnType DataType,
        int MaxLength,
        bool IsRequired,
        string? ReferenceTable,
        string? ReferenceColumn);

    private static List<PlannedColumn> NormalizeColumns(
        IReadOnlyList<ModuleTableColumnDraft> columns,
        LinkableTableInfo? link)
    {
        var source = columns ?? Array.Empty<ModuleTableColumnDraft>();
        if (source.Count > 32)
            throw DomainException.RuleViolation("A module table can have at most 32 custom columns.");

        var result = new List<PlannedColumn>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Id", "CreatedUtc" };

        foreach (var draft in source)
        {
            var name = NormalizeIdentifier(draft.Name);
            if (!seen.Add(name))
                throw DomainException.RuleViolation($"Column '{name}' is duplicated or reserved.");

            var maxLength = draft.MaxLength;
            if (draft.DataType == ModuleColumnType.Text)
                maxLength = maxLength <= 0 ? 200 : Math.Min(maxLength, 4000);
            else if (draft.DataType == ModuleColumnType.LongText)
                maxLength = 0;

            result.Add(new PlannedColumn(
                name, draft.DataType, maxLength, draft.IsRequired, null, null));
        }

        if (link is not null)
        {
            var known = LinkableTables.FirstOrDefault(t =>
                string.Equals(t.TableName, link.TableName, StringComparison.OrdinalIgnoreCase));
            if (known is null)
                throw DomainException.RuleViolation("That core table cannot be linked from a custom module.");

            var linkName = NormalizeIdentifier(RelationColumnName(known));
            if (!seen.Add(linkName))
                throw DomainException.RuleViolation(
                    $"The relationship column '{linkName}' conflicts with an existing column. Rename it first.");

            result.Add(new PlannedColumn(
                linkName, ModuleColumnType.Integer, 0, false, known.TableName, known.KeyColumn));
        }

        if (result.Count == 0)
            throw DomainException.RuleViolation("Add at least one custom column to the new table.");

        return result;
    }

    private static string RelationColumnName(LinkableTableInfo link) => link.DisplayName switch
    {
        "Customer" => "CustomerId",
        "Vendor" => "VendorId",
        "User" => "UserId",
        "Department" => "DepartmentId",
        "GL Account" => "AccountId",
        "Tax Code" => "TaxId",
        "Journal Entry" => "JournalEntryId",
        "Invoice" => "InvoiceId",
        "Vendor Bill" => "BillId",
        "Sales Deal" => "DealId",
        "Expense Claim" => "ClaimId",
        "Payment" => "PaymentId",
        "Fiscal Period" => "PeriodId",
        "Budget" => "BudgetId",
        _ => link.KeyColumn
    };

    private static string NormalizeIdentifier(string? value)
    {
        var name = (value ?? string.Empty).Trim();
        if (name.Length == 0)
            throw DomainException.RuleViolation("Every column needs a name.");
        if (name.Length > 64)
            throw DomainException.RuleViolation("Column names must be 64 characters or less.");
        if (!name.All(c => char.IsLetterOrDigit(c) || c == '_') || !char.IsLetter(name[0]))
            throw DomainException.RuleViolation(
                $"Column '{name}' must start with a letter and contain only letters, digits or underscores.");
        return name;
    }

    private static async Task<string> NextAvailableNameAsync(
        IFinLedgerDbContext db,
        string moduleCode,
        string displayName,
        CancellationToken ct)
    {
        var baseName = PreviewPhysicalName(moduleCode, displayName);
        var candidate = baseName;
        var suffix = 1;

        while (await db.ModuleTables.AnyAsync(t => t.TableName == candidate, ct)
               || await PhysicalTableExistsAsync(db, candidate, ct))
        {
            suffix++;
            candidate = baseName.Length + 4 > 60
                ? $"{baseName[..56].TrimEnd('_')}_{suffix}"
                : $"{baseName}_{suffix}";
        }

        return candidate;
    }

    private static async Task<bool> PhysicalTableExistsAsync(
        IFinLedgerDbContext db,
        string tableName,
        CancellationToken ct)
    {
        var provider = db.Database.ProviderName ?? string.Empty;
        var connection = db.Database.GetDbConnection();
        var wasOpen = connection.State == System.Data.ConnectionState.Open;
        if (!wasOpen) await connection.OpenAsync(ct);

        try
        {
            await using var command = connection.CreateCommand();
            if (provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                command.CommandText =
                    "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "$name";
                parameter.Value = tableName;
                command.Parameters.Add(parameter);
            }
            else
            {
                command.CommandText =
                    "SELECT CASE WHEN OBJECT_ID(@name, N'U') IS NULL THEN 0 ELSE 1 END";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@name";
                parameter.Value = tableName;
                command.Parameters.Add(parameter);
            }

            var result = await command.ExecuteScalarAsync(ct);
            return Convert.ToInt32(result) > 0;
        }
        finally
        {
            if (!wasOpen) await connection.CloseAsync();
        }
    }

    private static string Slug(string value)
    {
        var chars = (value ?? string.Empty)
            .Trim()
            .ToUpperInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '_')
            .ToArray();
        var slug = new string(chars).Trim('_');
        while (slug.Contains("__", StringComparison.Ordinal))
            slug = slug.Replace("__", "_", StringComparison.Ordinal);
        return string.IsNullOrEmpty(slug) ? "TABLE" : slug;
    }

    private static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max].TrimEnd('_');

    // ------------------------------------------------------------------
    // Provider-aware additive DDL
    // ------------------------------------------------------------------

    private static string BuildCreateTableSql(IFinLedgerDbContext db, ModuleTable table)
    {
        var provider = db.Database.ProviderName ?? string.Empty;
        return provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase)
            ? BuildSqliteCreateTableSql(table)
            : BuildSqlServerCreateTableSql(table);
    }

    private static string BuildSqlServerCreateTableSql(ModuleTable table)
    {
        var name = QuoteSqlServer(table.TableName);
        var sb = new StringBuilder();
        sb.AppendLine($"IF OBJECT_ID(N'{name}', N'U') IS NULL");
        sb.AppendLine("BEGIN");
        sb.AppendLine($"    CREATE TABLE {name} (");
        sb.AppendLine($"        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT {QuoteSqlServer($"PK_{table.TableName}")} PRIMARY KEY,");
        sb.AppendLine($"        [CreatedUtc] datetime2 NOT NULL CONSTRAINT {QuoteSqlServer($"DF_{table.TableName}_CreatedUtc")} DEFAULT SYSUTCDATETIME()");

        foreach (var column in table.Columns.OrderBy(c => c.SortOrder))
        {
            sb.AppendLine($",        {QuoteSqlServer(column.ColumnName)} {SqlServerType(column)} {(column.IsRequired ? "NOT NULL" : "NULL")}");
        }

        foreach (var column in table.Columns.Where(c => !string.IsNullOrWhiteSpace(c.ReferenceTable)))
        {
            sb.AppendLine($",        CONSTRAINT {QuoteSqlServer($"FK_{table.TableName}_{column.ColumnName}")} " +
                          $"FOREIGN KEY ({QuoteSqlServer(column.ColumnName)}) REFERENCES {QuoteSqlServer(column.ReferenceTable!)} ({QuoteSqlServer(column.ReferenceColumn!)})");
        }

        sb.AppendLine("    );");
        sb.AppendLine("END;");
        return sb.ToString();
    }

    private static string BuildSqliteCreateTableSql(ModuleTable table)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"CREATE TABLE IF NOT EXISTS {QuoteSqlite(table.TableName)} (");
        sb.AppendLine("    \"Id\" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,");
        sb.AppendLine("    \"CreatedUtc\" TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP)");

        foreach (var column in table.Columns.OrderBy(c => c.SortOrder))
        {
            sb.AppendLine($",    {QuoteSqlite(column.ColumnName)} {SqliteType(column)} {(column.IsRequired ? "NOT NULL" : "NULL")}");
        }

        foreach (var column in table.Columns.Where(c => !string.IsNullOrWhiteSpace(c.ReferenceTable)))
        {
            sb.AppendLine($",    FOREIGN KEY ({QuoteSqlite(column.ColumnName)}) REFERENCES {QuoteSqlite(column.ReferenceTable!)} ({QuoteSqlite(column.ReferenceColumn!)})");
        }

        sb.AppendLine(");");
        return sb.ToString();
    }

    private static string SqlServerType(ModuleTableColumn column) => column.DataType switch
    {
        ModuleColumnType.LongText => "nvarchar(max)",
        ModuleColumnType.Integer => "int",
        ModuleColumnType.Decimal => "decimal(18,4)",
        ModuleColumnType.Currency => "decimal(18,2)",
        ModuleColumnType.Date => "datetime2",
        ModuleColumnType.Boolean => "bit",
        ModuleColumnType.Guid => "uniqueidentifier",
        _ => $"nvarchar({(column.MaxLength <= 0 ? 200 : column.MaxLength)})"
    };

    private static string SqliteType(ModuleTableColumn column) => column.DataType switch
    {
        ModuleColumnType.LongText => "TEXT",
        ModuleColumnType.Integer => "INTEGER",
        ModuleColumnType.Decimal or ModuleColumnType.Currency => "DECIMAL(18,4)",
        ModuleColumnType.Date => "TEXT",
        ModuleColumnType.Boolean => "INTEGER",
        ModuleColumnType.Guid => "TEXT",
        _ => "TEXT"
    };

    private static string QuoteSqlServer(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static string QuoteSqlite(string identifier) =>
        "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static ModuleTableInfo ToInfo(ModuleTable table) => new(
        table.ModuleTableID,
        table.ModuleID,
        table.TableName,
        table.DisplayName,
        table.Description,
        table.IsEnabled,
        table.CreatedAt,
        table.CreatedBy,
        table.Columns
            .OrderBy(c => c.SortOrder)
            .Select(c => new ModuleTableColumnInfo(
                c.ModuleTableColumnID,
                c.ColumnName,
                c.DataType,
                c.MaxLength,
                c.IsRequired,
                c.SortOrder,
                c.ReferenceTable,
                c.ReferenceColumn))
            .ToList());
}
