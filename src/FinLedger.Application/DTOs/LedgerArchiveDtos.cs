namespace FinLedger.Application.DTOs;

public sealed record LedgerArchive(
    string Application,
    string SchemaVersion,
    DateTime GeneratedAtUtc,
    string GeneratedBy,
    ArchiveCounts Counts,
    IReadOnlyList<DepartmentArchive> Departments,
    IReadOnlyList<UserArchive> Users,
    IReadOnlyList<FiscalPeriodArchive> FiscalPeriods,
    IReadOnlyList<ChartOfAccountArchive> ChartOfAccounts,
    IReadOnlyList<TaxCodeArchive> TaxCodes,
    IReadOnlyList<JournalEntryArchive> JournalEntries,
    IReadOnlyList<CustomerArchive> Customers,
    IReadOnlyList<InvoiceArchive> Invoices,
    IReadOnlyList<VendorArchive> Vendors,
    IReadOnlyList<BillArchive> Bills,
    IReadOnlyList<PaymentArchive> Payments,
    IReadOnlyList<ExpenseClaimArchive> ExpenseClaims,
    IReadOnlyList<BudgetArchive> Budgets,
    IReadOnlyList<AlertRuleArchive> AlertRules,
    IReadOnlyList<SystemAlertArchive> SystemAlerts,
    IReadOnlyList<AuditLogArchive> AuditLogs);

public sealed record ArchiveCounts(
    int Departments,
    int Users,
    int FiscalPeriods,
    int ChartOfAccounts,
    int TaxCodes,
    int JournalEntries,
    int JournalLines,
    int Customers,
    int Invoices,
    int Vendors,
    int Bills,
    int Payments,
    int ExpenseClaims,
    int Budgets,
    int AlertRules,
    int SystemAlerts,
    int AuditLogs);

public sealed record DepartmentArchive(int DepartmentID, string DepartmentCode, string DepartmentName, string Status);

public sealed record UserArchive(
    int UserID,
    string FullName,
    string UserName,
    string Email,
    string Role,
    int? DepartmentID,
    string Status,
    int FailedAttempts,
    DateTime? LockedUntil,
    DateTime? LastLoginAt,
    string ThemePreference);

public sealed record FiscalPeriodArchive(
    int PeriodID,
    string PeriodName,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status);

public sealed record ChartOfAccountArchive(
    int AccountID,
    string AccountCode,
    string AccountName,
    string AccountType,
    int? ParentAccountID,
    string Status);

public sealed record TaxCodeArchive(
    int TaxID,
    string Code,
    string TaxName,
    string TaxType,
    decimal Rate,
    int? AccountID,
    string Status);

public sealed record JournalLineArchive(
    int JournalLineID,
    int AccountID,
    int? DepartmentID,
    decimal Debit,
    decimal Credit);

public sealed record JournalEntryArchive(
    int JournalEntryID,
    string EntryNumber,
    DateOnly PostingDate,
    string Description,
    string Status,
    int? ReversesEntryID,
    int UserID,
    int Version,
    IReadOnlyList<JournalLineArchive> Lines);

public sealed record CustomerArchive(
    int CustomerID,
    string CustomerCode,
    string CustomerName,
    string? TaxID,
    string? Email,
    string? ContactNo,
    string? Address,
    int PaymentTerms,
    string Status);

public sealed record InvoiceLineArchive(
    int InvoiceLineID,
    int AccountID,
    int TaxID,
    string Description,
    decimal Quantity,
    decimal UnitPrice);

public sealed record InvoiceArchive(
    int InvoiceID,
    string InvoiceNumber,
    int CustomerID,
    DateOnly IssueDate,
    DateOnly DueDate,
    string Status,
    int? JournalEntryID,
    int Version,
    IReadOnlyList<InvoiceLineArchive> Lines,
    IReadOnlyList<int> PaymentIDs);

public sealed record VendorArchive(
    int VendorID,
    string VendorCode,
    string VendorName,
    string? TaxID,
    string? Email,
    string? ContactNo,
    string? Address,
    int PaymentTerms,
    string Status);

public sealed record BillLineArchive(
    int BillLineID,
    int AccountID,
    int? DepartmentID,
    int TaxID,
    string Description,
    decimal Amount);

public sealed record BillArchive(
    int BillID,
    string BillNumber,
    int VendorID,
    DateOnly BillDate,
    DateOnly DueDate,
    int? WithholdingTaxID,
    string Status,
    int? JournalEntryID,
    int Version,
    IReadOnlyList<BillLineArchive> Lines,
    IReadOnlyList<int> PaymentIDs);

public sealed record PaymentArchive(
    int PaymentID,
    string PaymentNumber,
    DateOnly PaymentDate,
    decimal Amount,
    string PaymentMethod,
    string? ReferenceNo,
    int AccountID,
    int? InvoiceID,
    int? BillID,
    int? JournalEntryID);

public sealed record ExpenseLineArchive(
    int ExpenseLineID,
    int AccountID,
    decimal Amount,
    string Description,
    string? ReceiptPath);

public sealed record ExpenseClaimArchive(
    int ClaimID,
    string ClaimNumber,
    int UserID,
    DateOnly SubmissionDate,
    string Status,
    int? ApproverID,
    string? ApprovalNotes,
    int? JournalEntryID,
    int Version,
    IReadOnlyList<ExpenseLineArchive> Lines);

public sealed record BudgetArchive(
    int BudgetID,
    int PeriodID,
    int AccountID,
    int DepartmentID,
    decimal BudgetAmount);

public sealed record AlertRuleArchive(
    int RuleID,
    string RuleCode,
    string RuleName,
    decimal ThresholdValue,
    string Severity,
    string TargetRole,
    string Status);

public sealed record SystemAlertArchive(
    int AlertID,
    int RuleID,
    int UserID,
    string Message,
    string DetailsAndSuggestions,
    string IsDismissed,
    DateTime DateCreated);

public sealed record AuditLogArchive(
    int LogID,
    string EntityName,
    string EntityID,
    string ActionType,
    int UserID,
    DateTime DateRecorded,
    string? OldValues,
    string? NewValues);
