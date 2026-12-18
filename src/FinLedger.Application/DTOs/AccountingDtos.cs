using FinLedger.Domain.Enums;

namespace FinLedger.Application.DTOs;

public record JournalLineInput(int AccountID, int? DepartmentID, decimal Debit, decimal Credit);

public record ExpenseLineInput(int AccountID, decimal Amount, string Description, string? ReceiptPath = null);

public record InvoiceLineInput(
    int AccountID,
    int TaxID,
    string Description,
    decimal Quantity,
    decimal UnitPrice);

public record BillLineInput(
    int AccountID,
    int? DepartmentID,
    int TaxID,
    string Description,
    decimal Amount);

public record TrialBalanceRow(
    int AccountID, string AccountCode, string AccountName, AccountType AccountType,
    decimal TotalDebit, decimal TotalCredit, decimal NormalBalance, bool IsAbnormal);

public record StatementLineRow(string AccountCode, string AccountName, AccountType AccountType, decimal Amount);

public record IncomeStatementReport(
    DateOnly StartDate, DateOnly EndDate,
    List<StatementLineRow> Revenues, List<StatementLineRow> Expenses,
    decimal TotalRevenue, decimal TotalExpense, decimal NetIncome);

public record BalanceSheetReport(
    DateOnly AsOfDate,
    List<StatementLineRow> Assets, List<StatementLineRow> Liabilities, List<StatementLineRow> Equity,
    decimal TotalAssets, decimal TotalLiabilities, decimal TotalEquityWithNetIncome)
{
    // PFRS / PAS 1 current vs non-current presentation. The lists are populated
    // by ReportingService and exposed in addition to the flat columns so
    // existing consumers stay source-compatible.
    public List<StatementLineRow> CurrentAssets { get; init; } = new();
    public List<StatementLineRow> NonCurrentAssets { get; init; } = new();
    public List<StatementLineRow> CurrentLiabilities { get; init; } = new();
    public List<StatementLineRow> NonCurrentLiabilities { get; init; } = new();

    public decimal TotalCurrentAssets => CurrentAssets.Sum(x => x.Amount);
    public decimal TotalNonCurrentAssets => NonCurrentAssets.Sum(x => x.Amount);
    public decimal TotalCurrentLiabilities => CurrentLiabilities.Sum(x => x.Amount);
    public decimal TotalNonCurrentLiabilities => NonCurrentLiabilities.Sum(x => x.Amount);
    public decimal NetWorkingCapital => TotalCurrentAssets - TotalCurrentLiabilities;
    public bool IsBalanced => TotalAssets == TotalLiabilities + TotalEquityWithNetIncome;
}

public record AgingRow(
    int DocumentID, string DocumentNumber, string CounterpartyName,
    DateOnly DocumentDate, DateOnly DueDate, decimal TotalDue, decimal AmountPaid,
    decimal RemainingBalance, string SettlementState, int DaysOverdue, string Bucket);

public record TaxSummaryReport(
    string PeriodName, decimal OutputVAT, decimal InputVAT, decimal NetVATPayable,
    Dictionary<string, decimal> WithholdingByCode);

/// <summary>BIR EOPT Act (RA 11976) mandatory sales tax-base buckets.</summary>
public record BirInvoiceTaxBreakdown(
    decimal VatableSales, decimal VatExemptSales, decimal ZeroRatedSales,
    decimal VatAmount, decimal GrossTotal)
{
    public decimal NetOfVat => VatableSales + VatExemptSales + ZeroRatedSales;
}

/// <summary>BIR purchase buckets, EWT/WVAT and the amount payable to a vendor.</summary>
public record BirBillTaxBreakdown(
    decimal VatablePurchases, decimal VatExemptPurchases, decimal ZeroRatedPurchases,
    decimal InputVatAmount, decimal WithholdingTaxAmount, decimal NetPayableToVendor,
    decimal GrossTotal);

/// <summary>One ATC-mapped withholding line on BIR Form 2307 / 1601-EQ.</summary>
public record Bir2307Line(
    string TaxCode, string ATC, decimal IncomePayment, decimal TaxRate, decimal TaxWithheld);

/// <summary>
/// Quarterly vendor remittance schedule for BIR Form 2307 (certificate of
/// creditable tax withheld) and Form 1601-EQ (remittance return).
/// </summary>
public record Bir2307Summary(
    string PayorTin, string PayorName, string PayorAddress,
    string PayeeTin, string PayeeName, string PayeeAddress,
    string PeriodName, decimal TotalIncomePayment, decimal TotalTaxWithheld,
    List<Bir2307Line> Lines);

public record RegressionResult(int N, double Slope, double Intercept, decimal Projection, double? RSquared, bool LowConfidence, bool InsufficientData = false);

public record SurgeDriverDto(
    int Rank, string Driver, decimal Prior, decimal Current, decimal Change,
    string ChangePctLabel, decimal SharePct, string Classification, List<string> Evidence);
