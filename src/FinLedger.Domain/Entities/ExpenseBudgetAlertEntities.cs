using FinLedger.Domain.Enums;

namespace FinLedger.Domain.Entities;

public class ExpenseClaim
{
    public int ClaimID { get; set; }
    public string ClaimNumber { get; set; } = string.Empty;
    public int UserID { get; set; }
    public User User { get; set; } = null!;
    public DateOnly SubmissionDate { get; set; }
    public ClaimStatus Status { get; set; } = ClaimStatus.Draft;
    public int? ApproverID { get; set; }
    public User? Approver { get; set; }
    public string? ApprovalNotes { get; set; }
    public int? JournalEntryID { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public int Version { get; set; } = 1;
    public List<ExpenseLine> Lines { get; set; } = new();
}

public class ExpenseLine
{
    public int ExpenseLineID { get; set; }
    public int ClaimID { get; set; }
    public ExpenseClaim Claim { get; set; } = null!;
    public int AccountID { get; set; }
    public ChartOfAccount Account { get; set; } = null!;
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? ReceiptPath { get; set; }
}

public class Budget
{
    public int BudgetID { get; set; }
    public int PeriodID { get; set; }
    public FiscalPeriod Period { get; set; } = null!;
    public int AccountID { get; set; }
    public ChartOfAccount Account { get; set; } = null!;
    public int DepartmentID { get; set; }
    public Department Department { get; set; } = null!;
    public decimal BudgetAmount { get; set; }
}

public class AlertRule
{
    public int RuleID { get; set; }
    public string RuleCode { get; set; } = string.Empty;
    public string RuleName { get; set; } = string.Empty;
    public AlertRuleKind RuleKind { get; set; } = AlertRuleKind.BudgetWarning;
    public decimal ThresholdValue { get; set; }
    public AlertSeverity Severity { get; set; }
    public string TargetRole { get; set; } = "FinanceManager";
    public RecordStatus Status { get; set; } = RecordStatus.Active;
}

public class SystemAlert
{
    public int AlertID { get; set; }
    public int RuleID { get; set; }
    public AlertRule Rule { get; set; } = null!;
    public int UserID { get; set; }
    public User User { get; set; } = null!;
    public string Message { get; set; } = string.Empty;
    public string DetailsAndSuggestions { get; set; } = "{}";
    public string IsDismissed { get; set; } = "No";
    public DateTime DateCreated { get; set; } = DateTime.UtcNow;
}