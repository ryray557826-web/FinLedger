using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class BudgetVsActualPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly SmartEngineService _smart;
    private List<FiscalPeriod> _periods = new();
    private List<IReadOnlyList<object?>> _exportRows = new();
    private string _exportPeriodName = "";

    public BudgetVsActualPage(FinLedgerDbContext db, SmartEngineService smart)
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
            _periods = await _db.FiscalPeriods
                .OrderBy(p => p.StartDate)
                .ToListAsync();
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

        if (PeriodPicker.SelectedIndex < 0 || _periods.Count == 0)
        {
            ErrorLabel.Text = "Please select a fiscal period.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            var period = _periods[PeriodPicker.SelectedIndex];
            var budgets = await _db.Budgets
                .Include(b => b.Department)
                .Include(b => b.Account)
                .Where(b => b.PeriodID == period.PeriodID)
                .ToListAsync();

            var rows = new List<RowItem>();
            _exportRows = new List<IReadOnlyList<object?>>();
            _exportPeriodName = period.PeriodName;
            foreach (var budget in budgets)
            {
                var actual = await _smart.GetActualSpendAsync(
                    budget.AccountID,
                    budget.DepartmentID,
                    period.StartDate,
                    period.EndDate);

                var pct = budget.BudgetAmount > 0
                    ? Math.Round(actual / budget.BudgetAmount * 100m, 1)
                    : 0m;

                var status = pct >= 100m
                    ? "Critical (Exceeded)"
                    : pct >= 80m
                        ? "Warning (>=80%)"
                        : "On Track";

                rows.Add(new RowItem
                {
                    Title = $"{budget.Department.DepartmentName} - " +
                            $"{budget.Account.AccountCode} {budget.Account.AccountName}",
                    Details = $"Budget: {budget.BudgetAmount:N2} | " +
                              $"Actual: {actual:N2} | " +
                              $"Remaining: {(budget.BudgetAmount - actual):N2} | " +
                              $"Used: {pct}%",
                    Status = status
                });

                _exportRows.Add(new object?[]
                {
                    period.PeriodName,
                    budget.Department.DepartmentName,
                    budget.Account.AccountCode,
                    budget.Account.AccountName,
                    budget.BudgetAmount,
                    actual,
                    budget.BudgetAmount - actual,
                    pct,
                    status
                });
            }

            RowsList.ItemsSource = rows;
            StatusLabel.Text = $"{period.PeriodName}: {rows.Count} budget line(s)";

            if (rows.Count == 0)
            {
                ErrorLabel.Text = "No budgets found for this period.";
                ErrorLabel.IsVisible = true;
            }
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnExportClicked(object sender, EventArgs e)
    {
        if (_exportRows.Count == 0)
        {
            await DisplayAlert("Export", "Load the budget report before exporting.", "OK");
            return;
        }

        try
        {
            var headers = new[]
            {
                "Period", "Department", "AccountCode", "AccountName",
                "Budget", "Actual", "Remaining", "UsedPercent", "Status"
            };

            var safePeriod = string.Concat(_exportPeriodName.Select(c =>
                char.IsLetterOrDigit(c) ? c : '_'));
            await ReportExportHelper.ExportCsvAsync(
                $"Budget_vs_Actual_{safePeriod}",
                headers,
                _exportRows,
                $"Budget vs Actual {_exportPeriodName}");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export failed", ex.Message, "OK");
        }
    }

    private async void OnRunEvaluationClicked(object sender, EventArgs e)
    {        ErrorLabel.IsVisible = false;

        if (PeriodPicker.SelectedIndex < 0 || _periods.Count == 0)
        {
            ErrorLabel.Text = "Please select a fiscal period.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            var period = _periods[PeriodPicker.SelectedIndex];
            var today = DateOnly.FromDateTime(DateTime.Today);
            var evaluationDate = today < period.StartDate
                ? period.StartDate
                : today > period.EndDate
                    ? period.EndDate
                    : today;

            await _smart.EvaluateAllAsync(period.PeriodID, evaluationDate);
            StatusLabel.Text =
                $"Smart alerts evaluated for {period.PeriodName} as of {evaluationDate:yyyy-MM-dd}.";
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to evaluate smart alerts: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }
}
