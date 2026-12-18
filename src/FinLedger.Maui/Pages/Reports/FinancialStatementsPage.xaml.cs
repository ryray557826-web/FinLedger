using FinLedger.Application.Services;

namespace FinLedger.Maui;

public partial class FinancialStatementsPage : ContentPage
{
    private readonly ReportingService _reporting;
    private IReadOnlyList<string> _exportHeaders = Array.Empty<string>();
    private List<IReadOnlyList<object?>> _exportRows = new();
    private string _exportName = "Financial_Statement";

    public FinancialStatementsPage(ReportingService reporting)
    {
        InitializeComponent();
        _reporting = reporting;
        ReportPicker.ItemsSource = new List<string>
        {
            "Trial Balance",
            "Income Statement",
            "Balance Sheet"
        };
        ReportPicker.SelectedIndex = 0;
        StartDatePicker.Date = new DateTime(DateTime.Today.Year, 1, 1);
        AsOfPicker.Date = DateTime.Today;
    }

    private sealed class RowItem
    {
        public string Line1 { get; init; } = "";
        public string Line2 { get; init; } = "";
        public string Line3 { get; init; } = "";
    }

    private async void OnLoadClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (ReportPicker.SelectedIndex < 0)
        {
            ErrorLabel.Text = "Please select a report.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var asOf = DateOnly.FromDateTime(AsOfPicker.Date ?? DateTime.Today);
        var start = DateOnly.FromDateTime(StartDatePicker.Date ?? DateTime.Today);

        if (ReportPicker.SelectedIndex == 1 && start > asOf)
        {
            ErrorLabel.Text = "Start date must be on or before the end date.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            var rows = new List<RowItem>();
            _exportRows = new List<IReadOnlyList<object?>>();

            if (ReportPicker.SelectedIndex == 0)
            {
                var tb = await _reporting.GetTrialBalanceAsync(asOf);
                foreach (var r in tb)
                {
                    rows.Add(new RowItem
                    {
                        Line1 = $"{r.AccountCode} {r.AccountName}",
                        Line2 = $"{r.AccountType} | Dr {r.TotalDebit:N2} Cr {r.TotalCredit:N2}",
                        Line3 = $"Balance: {r.NormalBalance:N2}{(r.IsAbnormal ? " (Abnormal)" : "")}"
                    });
                    _exportRows.Add(new object?[]
                    {
                        r.AccountCode, r.AccountName, r.AccountType.ToString(),
                        r.TotalDebit, r.TotalCredit, r.NormalBalance,
                        r.IsAbnormal ? "Yes" : "No"
                    });
                }
                var totalDebit = tb.Sum(x => x.TotalDebit);
                var totalCredit = tb.Sum(x => x.TotalCredit);
                SummaryLabel.Text =
                    $"As of {asOf:yyyy-MM-dd} | Total Debit: {totalDebit:N2} | " +
                    $"Total Credit: {totalCredit:N2} | " +
                    $"{(totalDebit == totalCredit ? "BALANCED" : "OUT OF BALANCE")}";
                _exportHeaders = new[]
                {
                    "AccountCode", "AccountName", "AccountType", "TotalDebit",
                    "TotalCredit", "NormalBalance", "Abnormal"
                };
                _exportName = $"Trial_Balance_{asOf:yyyyMMdd}";
            }
            else if (ReportPicker.SelectedIndex == 1)
            {
                var inc = await _reporting.GetIncomeStatementAsync(start, asOf);
                foreach (var r in inc.Revenues)
                {
                    rows.Add(new RowItem
                    {
                        Line1 = $"Revenue: {r.AccountCode} {r.AccountName}",
                        Line2 = r.Amount.ToString("N2"),
                        Line3 = ""
                    });
                    _exportRows.Add(new object?[] { "Revenue", r.AccountCode, r.AccountName, r.Amount });
                }
                foreach (var exp in inc.Expenses)
                {
                    rows.Add(new RowItem
                    {
                        Line1 = $"Expense: {exp.AccountCode} {exp.AccountName}",
                        Line2 = exp.Amount.ToString("N2"),
                        Line3 = ""
                    });
                    _exportRows.Add(new object?[] { "Expense", exp.AccountCode, exp.AccountName, exp.Amount });
                }
                _exportRows.Add(new object?[] { "Total", "", "Total Revenue", inc.TotalRevenue });
                _exportRows.Add(new object?[] { "Total", "", "Total Expense", inc.TotalExpense });
                _exportRows.Add(new object?[] { "Total", "", "Net Income", inc.NetIncome });

                SummaryLabel.Text =
                    $"{start:yyyy-MM-dd} to {asOf:yyyy-MM-dd} | " +
                    $"Revenue: {inc.TotalRevenue:N2} | Expense: {inc.TotalExpense:N2} | " +
                    $"Net Income: {inc.NetIncome:N2}";
                _exportHeaders = new[] { "Section", "AccountCode", "AccountName", "Amount" };
                _exportName = $"Income_Statement_{start:yyyyMMdd}_{asOf:yyyyMMdd}";
            }
            else
            {
                var bs = await _reporting.GetBalanceSheetAsync(asOf);
                foreach (var a in bs.Assets)
                {
                    rows.Add(new RowItem { Line1 = $"Asset: {a.AccountCode} {a.AccountName}", Line2 = a.Amount.ToString("N2") });
                    _exportRows.Add(new object?[] { "Asset", a.AccountCode, a.AccountName, a.Amount });
                }
                foreach (var l in bs.Liabilities)
                {
                    rows.Add(new RowItem { Line1 = $"Liability: {l.AccountCode} {l.AccountName}", Line2 = l.Amount.ToString("N2") });
                    _exportRows.Add(new object?[] { "Liability", l.AccountCode, l.AccountName, l.Amount });
                }
                foreach (var eq in bs.Equity)
                {
                    rows.Add(new RowItem { Line1 = $"Equity: {eq.AccountCode} {eq.AccountName}", Line2 = eq.Amount.ToString("N2") });
                    _exportRows.Add(new object?[] { "Equity", eq.AccountCode, eq.AccountName, eq.Amount });
                }
                _exportRows.Add(new object?[] { "Total", "", "Total Assets", bs.TotalAssets });
                _exportRows.Add(new object?[] { "Total", "", "Total Liabilities", bs.TotalLiabilities });
                _exportRows.Add(new object?[] { "Total", "", "Total Equity + Net Income", bs.TotalEquityWithNetIncome });

                SummaryLabel.Text =
                    $"As of {asOf:yyyy-MM-dd} | Assets: {bs.TotalAssets:N2} | " +
                    $"Liabilities: {bs.TotalLiabilities:N2} | " +
                    $"Equity + Net Income: {bs.TotalEquityWithNetIncome:N2}";
                _exportHeaders = new[] { "Section", "AccountCode", "AccountName", "Amount" };
                _exportName = $"Balance_Sheet_{asOf:yyyyMMdd}";
            }

            RowsList.ItemsSource = rows;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load report: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnExportClicked(object sender, EventArgs e)
    {
        if (_exportRows.Count == 0)
        {
            await DisplayAlert("Export", "Load a report before exporting.", "OK");
            return;
        }

        try
        {
            await ReportExportHelper.ExportCsvAsync(
                _exportName,
                _exportHeaders,
                _exportRows,
                _exportName.Replace('_', ' '));
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export failed", ex.Message, "OK");
        }
    }
}
