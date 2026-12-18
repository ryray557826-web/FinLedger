using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class QoQComparisonPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly SmartEngineService _smart;
    private List<FiscalPeriod> _periods = new();
    private List<IReadOnlyList<object?>> _exportRows = new();
    private string _exportPeriodName = "";

    public QoQComparisonPage(FinLedgerDbContext db, SmartEngineService smart)
    {
        InitializeComponent();
        _db = db;
        _smart = smart;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            _periods = await _db.FiscalPeriods.OrderBy(p => p.StartDate).ToListAsync();
            PeriodPicker.ItemsSource = _periods.Select(p => p.PeriodName).ToList();
            var idx = FiscalPeriodSelection.CurrentIndex(_periods);
            PeriodPicker.SelectedIndex = idx >= 0
                ? idx
                : (_periods.Count > 0 ? _periods.Count - 1 : -1);
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load periods: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private sealed class RowItem
    {
        public string Title { get; init; } = "";
        public string Details { get; init; } = "";
        public string Status { get; init; } = "";
    }

    private async void OnLoadClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        StatusLabel.Text = "";
        RowsList.ItemsSource = null;
        _exportRows = new List<IReadOnlyList<object?>>();

        if (PeriodPicker.SelectedIndex < 0 || _periods.Count == 0)
        {
            ErrorLabel.Text = "Please select a fiscal period.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            var curr = _periods[PeriodPicker.SelectedIndex];
            var prev = await _db.FiscalPeriods
                .FirstOrDefaultAsync(p => p.EndDate == curr.StartDate.AddDays(-1));

            if (prev is null)
            {
                ErrorLabel.Text =
                    $"No prior fiscal period ends immediately before {curr.PeriodName}.";
                ErrorLabel.IsVisible = true;
                return;
            }

            var currentPairs = await _db.JournalLines
                .Where(l => l.JournalEntry.Status == EntryStatus.Posted
                    && l.DepartmentID != null
                    && l.Account.AccountType == AccountType.Expense
                    && l.JournalEntry.PostingDate >= curr.StartDate
                    && l.JournalEntry.PostingDate <= curr.EndDate)
                .Select(l => new
                {
                    l.AccountID,
                    l.Account.AccountCode,
                    l.Account.AccountName,
                    DeptID = l.DepartmentID!.Value,
                    l.Department!.DepartmentName
                })
                .Distinct()
                .ToListAsync();

            var priorPairs = await _db.JournalLines
                .Where(l => l.JournalEntry.Status == EntryStatus.Posted
                    && l.DepartmentID != null
                    && l.Account.AccountType == AccountType.Expense
                    && l.JournalEntry.PostingDate >= prev.StartDate
                    && l.JournalEntry.PostingDate <= prev.EndDate)
                .Select(l => new
                {
                    l.AccountID,
                    l.Account.AccountCode,
                    l.Account.AccountName,
                    DeptID = l.DepartmentID!.Value,
                    l.Department!.DepartmentName
                })
                .Distinct()
                .ToListAsync();

            var pairs = currentPairs
                .Concat(priorPairs)
                .Distinct()
                .OrderBy(p => p.DepartmentName)
                .ThenBy(p => p.AccountCode)
                .ToList();

            var rows = new List<RowItem>();
            int surges = 0, increases = 0, decreases = 0, newSpend = 0;

            foreach (var pair in pairs)
            {
                var priorSpend = await _smart.GetActualSpendAsync(
                    pair.AccountID, pair.DeptID, prev.StartDate, prev.EndDate);
                var currentSpend = await _smart.GetActualSpendAsync(
                    pair.AccountID, pair.DeptID, curr.StartDate, curr.EndDate);

                if (priorSpend == 0 && currentSpend == 0)
                    continue;

                var change = currentSpend - priorSpend;
                var pct = priorSpend == 0
                    ? (currentSpend > 0 ? 100m : 0m)
                    : Math.Round(change / priorSpend * 100m, 1);

                var classification = priorSpend == 0 && currentSpend > 0
                    ? "New"
                    : pct > 15m
                        ? "Surge (>15%)"
                        : pct > 0m
                            ? "Increase"
                            : pct < 0m
                                ? "Decrease"
                                : "Flat";

                if (classification == "New") newSpend++;
                else if (classification.StartsWith("Surge", StringComparison.Ordinal)) surges++;
                else if (classification == "Increase") increases++;
                else if (classification == "Decrease") decreases++;

                rows.Add(new RowItem
                {
                    Title = $"{pair.DepartmentName} - {pair.AccountCode} {pair.AccountName}",
                    Details = $"Prior: {priorSpend:N2} | Current: {currentSpend:N2} | " +
                              $"Change: {change:N2} ({(priorSpend == 0 ? "New" : $"{pct:F1}%")})",
                    Status = classification
                });

                _exportRows.Add(new object?[]
                {
                    curr.PeriodName,
                    pair.DepartmentName,
                    pair.AccountCode,
                    pair.AccountName,
                    priorSpend,
                    currentSpend,
                    change,
                    priorSpend == 0 ? (object?)"New" : pct,
                    classification
                });
            }

            RowsList.ItemsSource = rows;
            _exportPeriodName = curr.PeriodName;
            StatusLabel.Text =
                $"{curr.PeriodName} vs {prev.PeriodName}: {rows.Count} expense line(s) | " +
                $"Surges: {surges} | Increases: {increases} | Decreases: {decreases} | New: {newSpend}";

            if (rows.Count == 0)
            {
                ErrorLabel.Text = "No posted expense activity was found in either period.";
                ErrorLabel.IsVisible = true;
            }
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to build QoQ comparison: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnExportClicked(object sender, EventArgs e)
    {
        if (_exportRows.Count == 0)
        {
            await DisplayAlert("Export", "Load the comparison before exporting.", "OK");
            return;
        }

        try
        {
            var headers = new[]
            {
                "Period", "Department", "AccountCode", "AccountName",
                "PriorSpend", "CurrentSpend", "Change", "ChangePercent", "Classification"
            };

            var safePeriod = string.Concat(_exportPeriodName.Select(c =>
                char.IsLetterOrDigit(c) ? c : '_'));
            await ReportExportHelper.ExportCsvAsync(
                $"QoQ_Comparison_{safePeriod}",
                headers,
                _exportRows,
                $"QoQ Comparison {_exportPeriodName}");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export failed", ex.Message, "OK");
        }
    }
}
