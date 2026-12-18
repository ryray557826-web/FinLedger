using System.Collections;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using ClosedXML.Excel;
using FinLedger.Application.DTOs;

namespace FinLedger.Desktop.Services;

/// <summary>
/// Exports the full-ledger archive snapshot as either a human-readable JSON
/// document or a multi-sheet Excel workbook.
/// </summary>
public static class ArchiveExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static void ExportJson(string filePath, LedgerArchive archive)
        => File.WriteAllText(filePath, JsonSerializer.Serialize(archive, JsonOptions));

    public static void ExportExcel(string filePath, LedgerArchive archive)
    {
        using var workbook = new XLWorkbook();

        AddSheet(workbook, "Summary", new[] { archive.Counts });
        AddSheet(workbook, "Departments", archive.Departments);
        AddSheet(workbook, "Users", archive.Users);
        AddSheet(workbook, "Fiscal Periods", archive.FiscalPeriods);
        AddSheet(workbook, "Chart of Accounts", archive.ChartOfAccounts);
        AddSheet(workbook, "Tax Codes", archive.TaxCodes);
        AddSheet(workbook, "Journal Entries", archive.JournalEntries);
        AddSheet(workbook, "Journal Lines", FlattenJournalLines(archive.JournalEntries));
        AddSheet(workbook, "Customers", archive.Customers);
        AddSheet(workbook, "Invoices", archive.Invoices);
        AddSheet(workbook, "Invoice Lines", FlattenInvoiceLines(archive.Invoices));
        AddSheet(workbook, "Vendors", archive.Vendors);
        AddSheet(workbook, "Bills", archive.Bills);
        AddSheet(workbook, "Bill Lines", FlattenBillLines(archive.Bills));
        AddSheet(workbook, "Payments", archive.Payments);
        AddSheet(workbook, "Expense Claims", archive.ExpenseClaims);
        AddSheet(workbook, "Expense Lines", FlattenExpenseLines(archive.ExpenseClaims));
        AddSheet(workbook, "Budgets", archive.Budgets);
        AddSheet(workbook, "Alert Rules", archive.AlertRules);
        AddSheet(workbook, "System Alerts", archive.SystemAlerts);
        AddSheet(workbook, "Audit Logs", archive.AuditLogs);

        workbook.SaveAs(filePath);
    }

    private static IEnumerable<JournalLineExport> FlattenJournalLines(IEnumerable<JournalEntryArchive> entries)
        => entries.SelectMany(e => e.Lines.Select(l => new JournalLineExport(
            e.EntryNumber,
            e.PostingDate,
            l.JournalLineID,
            l.AccountID,
            l.DepartmentID,
            l.Debit,
            l.Credit)));

    private static IEnumerable<InvoiceLineExport> FlattenInvoiceLines(IEnumerable<InvoiceArchive> invoices)
        => invoices.SelectMany(i => i.Lines.Select(l => new InvoiceLineExport(
            i.InvoiceNumber,
            i.IssueDate,
            l.InvoiceLineID,
            l.AccountID,
            l.TaxID,
            l.Description,
            l.Quantity,
            l.UnitPrice)));

    private static IEnumerable<BillLineExport> FlattenBillLines(IEnumerable<BillArchive> bills)
        => bills.SelectMany(b => b.Lines.Select(l => new BillLineExport(
            b.BillNumber,
            b.BillDate,
            l.BillLineID,
            l.AccountID,
            l.DepartmentID,
            l.TaxID,
            l.Description,
            l.Amount)));

    private static IEnumerable<ExpenseLineExport> FlattenExpenseLines(IEnumerable<ExpenseClaimArchive> claims)
        => claims.SelectMany(c => c.Lines.Select(l => new ExpenseLineExport(
            c.ClaimNumber,
            c.SubmissionDate,
            l.ExpenseLineID,
            l.AccountID,
            l.Amount,
            l.Description,
            l.ReceiptPath)));

    private static void AddSheet<T>(XLWorkbook workbook, string name, IEnumerable<T> items)
    {
        var rows = items.ToList();
        var worksheet = workbook.Worksheets.Add(name);

        var properties = typeof(T)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(string)
                || !typeof(IEnumerable).IsAssignableFrom(p.PropertyType))
            .ToArray();

        for (var column = 0; column < properties.Length; column++)
        {
            var cell = worksheet.Cell(1, column + 1);
            cell.Value = SplitPascalCase(properties[column].Name);
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F3864");
        }

        for (var row = 0; row < rows.Count; row++)
        {
            for (var column = 0; column < properties.Length; column++)
            {
                var value = properties[column].GetValue(rows[row]);
                var cell = worksheet.Cell(row + 2, column + 1);

                switch (value)
                {
                    case null:
                        cell.Value = string.Empty;
                        break;
                    case DateTime dateTime:
                        cell.Value = dateTime;
                        cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
                        break;
                    case DateOnly dateOnly:
                        cell.Value = dateOnly.ToDateTime(TimeOnly.MinValue);
                        cell.Style.DateFormat.Format = "yyyy-mm-dd";
                        break;
                    case decimal decimalValue:
                        cell.Value = decimalValue;
                        cell.Style.NumberFormat.Format = "#,##0.00";
                        break;
                    case int or long or short or byte:
                        cell.Value = Convert.ToInt64(value);
                        break;
                    case bool boolValue:
                        cell.Value = boolValue;
                        break;
                    default:
                        cell.Value = value.ToString();
                        break;
                }
            }
        }

        worksheet.SheetView.FreezeRows(1);
        worksheet.Columns().AdjustToContents();
    }

    private static string SplitPascalCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        var chars = new List<char> { value[0] };
        for (var i = 1; i < value.Length; i++)
        {
            if (char.IsUpper(value[i]) && !char.IsUpper(value[i - 1]))
                chars.Add(' ');
            chars.Add(value[i]);
        }
        return new string(chars.ToArray());
    }

    private sealed record JournalLineExport(
        string EntryNumber,
        DateOnly PostingDate,
        int JournalLineID,
        int AccountID,
        int? DepartmentID,
        decimal Debit,
        decimal Credit);

    private sealed record InvoiceLineExport(
        string InvoiceNumber,
        DateOnly IssueDate,
        int InvoiceLineID,
        int AccountID,
        int TaxID,
        string Description,
        decimal Quantity,
        decimal UnitPrice);

    private sealed record BillLineExport(
        string BillNumber,
        DateOnly BillDate,
        int BillLineID,
        int AccountID,
        int? DepartmentID,
        int TaxID,
        string Description,
        decimal Amount);

    private sealed record ExpenseLineExport(
        string ClaimNumber,
        DateOnly SubmissionDate,
        int ExpenseLineID,
        int AccountID,
        decimal Amount,
        string Description,
        string? ReceiptPath);
}
