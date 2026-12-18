using FinLedger.Domain.Enums;

namespace FinLedger.Domain.Entities;

/// <summary>
/// Catalog entry for a table that a SuperAdmin created at runtime for a module.
/// The physical table is additive and namespaced (<c>MOD_...</c>); this row keeps
/// the friendly definition, the columns and the optional link to a core table so
/// the table can be inspected from the Module Manager without reverse
/// engineering the database.
/// </summary>
public class ModuleTable
{
    public int ModuleTableID { get; set; }

    public int ModuleID { get; set; }

    public SystemModule Module { get; set; } = null!;

    /// <summary>Physical SQL table name. Always starts with <c>MOD_</c>.</summary>
    public string TableName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public bool IsEnabled { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string? CreatedBy { get; set; }

    public ICollection<ModuleTableColumn> Columns { get; set; } = new List<ModuleTableColumn>();
}

/// <summary>
/// One physical column on a runtime-created module table. A column may carry a
/// foreign key to a core table (for example <c>CUSTOMERS.CustomerID</c>) so the
/// custom module can be related to the accounting ledger without changing the
/// existing schema.
/// </summary>
public class ModuleTableColumn
{
    public int ModuleTableColumnID { get; set; }

    public int ModuleTableID { get; set; }

    public ModuleTable Table { get; set; } = null!;

    public string ColumnName { get; set; } = string.Empty;

    public ModuleColumnType DataType { get; set; } = ModuleColumnType.Text;

    public int MaxLength { get; set; } = 200;

    public bool IsRequired { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Optional core table name, e.g. <c>CUSTOMERS</c>.</summary>
    public string? ReferenceTable { get; set; }

    /// <summary>Primary-key column of <see cref="ReferenceTable"/>, e.g. <c>CustomerID</c>.</summary>
    public string? ReferenceColumn { get; set; }
}
