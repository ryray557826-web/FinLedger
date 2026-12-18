namespace FinLedger.Domain.Enums;

public enum UserRole { SuperAdmin, Accountant, FinanceManager, OfficeClerk, Auditor }
public enum RecordStatus { Active, Inactive }
public enum FiscalPeriodStatus { Open, Locked }
public enum AccountType { Asset, Liability, Equity, Revenue, Expense }
public enum TaxType { OutputVAT, InputVAT, EWT, WithholdingVAT, ZeroRated, Exempt }
public enum EntryStatus { Draft, Posted }
public enum DocumentStatus { Draft, Posted, Void, Reversed }
public enum ClaimStatus { Draft, Submitted, Approved, Rejected }
public enum AlertSeverity { Info, Warning, Critical }

/// <summary>
/// Metric evaluated by the smart-engine for an alert rule. Multiple active
/// rules may share a kind, which lets a SuperAdmin add extra thresholds (for
/// example a 70% early warning next to the standard 80% warning).
/// </summary>
public enum AlertRuleKind { BudgetWarning, BudgetExceeded, CostSurgeQoQ, PredictedOverrun, Custom }

/// <summary>Physical column type used by runtime-created module tables.</summary>
public enum ModuleColumnType { Text, LongText, Integer, Decimal, Currency, Date, Boolean, Guid }

public enum AuditActionType { Insert, Update, Delete, Post, Reverse, Login, UnauthorizedWrite }

/// <summary>Sales pipeline stages used by the Sales &amp; CRM add-on module.</summary>
public enum DealStage { Lead, Qualified, Proposal, Won, Lost }