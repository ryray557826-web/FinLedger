using FinLedger.Domain.Enums;

namespace FinLedger.Domain.Entities;

public class ChartOfAccount
{
    public int AccountID { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public AccountType AccountType { get; set; }
    public int? ParentAccountID { get; set; }
    public ChartOfAccount? ParentAccount { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Active;
}

public class TaxCode
{
    public int TaxID { get; set; }
    public string Code { get; set; } = string.Empty; // maps to column TaxCode
    public string TaxName { get; set; } = string.Empty;
    public TaxType TaxType { get; set; }
    public decimal Rate { get; set; } // DECIMAL(5,2), e.g., 12.00
    public int? AccountID { get; set; }
    public ChartOfAccount? Account { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Active;
}

public class JournalEntry
{
    public int JournalEntryID { get; set; }
    public string EntryNumber { get; set; } = string.Empty;
    public DateOnly PostingDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public EntryStatus Status { get; set; } = EntryStatus.Draft;
    public int? ReversesEntryID { get; set; }
    public JournalEntry? ReversesEntry { get; set; }
    public int UserID { get; set; }
    public User User { get; set; } = null!;
    public int Version { get; set; } = 1;
    public List<JournalLine> Lines { get; set; } = new();
}

public class JournalLine
{
    public int JournalLineID { get; set; }
    public int JournalEntryID { get; set; }
    public JournalEntry JournalEntry { get; set; } = null!;
    public int AccountID { get; set; }
    public ChartOfAccount Account { get; set; } = null!;
    public int? DepartmentID { get; set; }
    public Department? Department { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}