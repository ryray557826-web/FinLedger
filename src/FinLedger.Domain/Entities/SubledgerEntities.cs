using FinLedger.Domain.Enums;

namespace FinLedger.Domain.Entities;

public class Customer
{
    public int CustomerID { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? TaxID { get; set; }
    public string? Email { get; set; }
    public string? ContactNo { get; set; }
    public string? Address { get; set; }
    public int PaymentTerms { get; set; } = 30;
    public RecordStatus Status { get; set; } = RecordStatus.Active;
}

/// <summary>
/// Sales pipeline opportunity or quotation. Winning a deal can be converted to
/// a Draft Accounts Receivable invoice in one click.
/// </summary>
public class SalesDeal
{
    public int DealID { get; set; }
    public string DealNumber { get; set; } = string.Empty;
    public int CustomerID { get; set; }
    public Customer Customer { get; set; } = null!;
    public string Title { get; set; } = string.Empty;
    public DealStage Stage { get; set; } = DealStage.Lead;
    public decimal ExpectedAmount { get; set; }
    public int WinProbability { get; set; }
    public DateOnly EstimatedCloseDate { get; set; }
    public DateOnly CreatedDate { get; set; }
    public string? Notes { get; set; }
    public int? ConvertedInvoiceID { get; set; }
    public Invoice? ConvertedInvoice { get; set; }
}

public class Invoice
{
    public int InvoiceID { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public int CustomerID { get; set; }
    public Customer Customer { get; set; } = null!;
    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;
    public int? JournalEntryID { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public int Version { get; set; } = 1;
    public List<InvoiceLine> Lines { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();
}

public class InvoiceLine
{
    public int InvoiceLineID { get; set; }
    public int InvoiceID { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public int AccountID { get; set; }
    public ChartOfAccount Account { get; set; } = null!;
    public int TaxID { get; set; }
    public TaxCode TaxCode { get; set; } = null!;
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public class Vendor
{
    public int VendorID { get; set; }
    public string VendorCode { get; set; } = string.Empty;
    public string VendorName { get; set; } = string.Empty;
    public string? TaxID { get; set; }
    public string? Email { get; set; }
    public string? ContactNo { get; set; }
    public string? Address { get; set; }
    public int PaymentTerms { get; set; } = 30;
    public RecordStatus Status { get; set; } = RecordStatus.Active;
}

public class Bill
{
    public int BillID { get; set; }
    public string BillNumber { get; set; } = string.Empty;
    public int VendorID { get; set; }
    public Vendor Vendor { get; set; } = null!;
    public DateOnly BillDate { get; set; }
    public DateOnly DueDate { get; set; }
    public int? WithholdingTaxID { get; set; }
    public TaxCode? WithholdingTax { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;
    public int? JournalEntryID { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public int Version { get; set; } = 1;
    public List<BillLine> Lines { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();
}

public class BillLine
{
    public int BillLineID { get; set; }
    public int BillID { get; set; }
    public Bill Bill { get; set; } = null!;
    public int AccountID { get; set; }
    public ChartOfAccount Account { get; set; } = null!;
    public int? DepartmentID { get; set; }
    public Department? Department { get; set; }
    public int TaxID { get; set; }
    public TaxCode TaxCode { get; set; } = null!;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

public class Payment
{
    public int PaymentID { get; set; }
    public string PaymentNumber { get; set; } = string.Empty;
    public DateOnly PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = "Bank Transfer";
    public string? ReferenceNo { get; set; }
    public int AccountID { get; set; }
    public ChartOfAccount Account { get; set; } = null!;
    public int? InvoiceID { get; set; }
    public Invoice? Invoice { get; set; }
    public int? BillID { get; set; }
    public Bill? Bill { get; set; }
    public int? JournalEntryID { get; set; }
    public JournalEntry? JournalEntry { get; set; }
}