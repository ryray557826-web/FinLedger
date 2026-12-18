using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class BudgetsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly BudgetService _budgetService;
    private List<FiscalPeriod> _periods = new();
    private Budget? _selected;

    public BudgetsPage(
        FinLedgerDbContext db,
        AppSession session,
        BudgetService budgetService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _budgetService = budgetService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadPeriodsAsync();
    }

    private async Task LoadPeriodsAsync()
    {
        try
        {
            ErrorLabel.IsVisible = false;
            _periods = await _db.FiscalPeriods
                .OrderBy(p => p.StartDate)
                .ToListAsync();

            PeriodPicker.ItemsSource = _periods.Select(p => p.PeriodName).ToList();

            if (_periods.Count == 0)
            {
                PeriodPicker.SelectedIndex = -1;
                BudgetsList.ItemsSource = null;
                StatusLabel.Text = "";
                ErrorLabel.Text = "No fiscal periods are configured.";
                ErrorLabel.IsVisible = true;
                UpdateActionState();
                return;
            }

            var currentIndex = FiscalPeriodSelection.CurrentIndex(_periods);
            PeriodPicker.SelectedIndex = currentIndex >= 0 ? currentIndex : _periods.Count - 1;
            await LoadBudgetsAsync();
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load fiscal periods: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async Task LoadBudgetsAsync()
    {
        try
        {
            ErrorLabel.IsVisible = false;
            if (PeriodPicker.SelectedIndex < 0 || PeriodPicker.SelectedIndex >= _periods.Count)
                return;

            var period = _periods[PeriodPicker.SelectedIndex];
            var list = await _db.Budgets
                .Include(b => b.Account)
                .Include(b => b.Department)
                .Include(b => b.Period)
                .Where(b => b.PeriodID == period.PeriodID)
                .OrderBy(b => b.Department.DepartmentName)
                .ThenBy(b => b.Account.AccountCode)
                .ToListAsync();

            BudgetsList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"{period.PeriodName}: {list.Count} budget(s)";
            UpdateActionState();
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load budgets: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnPeriodChanged(object sender, EventArgs e)
    {
        await LoadBudgetsAsync();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as Budget;
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        EditButton.IsEnabled = _selected is not null;
        DeleteButton.IsEnabled = _selected is not null;
        CopyButton.IsEnabled = PeriodPicker.SelectedIndex > 0;
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadPeriodsAsync();
    }

    private async void OnSetBudgetClicked(object sender, EventArgs e)
    {
        if (PeriodPicker.SelectedIndex < 0 || PeriodPicker.SelectedIndex >= _periods.Count)
        {
            ErrorLabel.Text = "Select a fiscal period first.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var period = _periods[PeriodPicker.SelectedIndex];
        await Shell.Current.GoToAsync($"//NewBudgetPage?periodId={period.PeriodID}");
    }

    private async void OnEditClicked(object sender, EventArgs e)
    {
        if (_selected is null)
        {
            ErrorLabel.Text = "Select a budget to edit.";
            ErrorLabel.IsVisible = true;
            return;
        }

        await Shell.Current.GoToAsync($"//NewBudgetPage?budgetId={_selected.BudgetID}");
    }

    private async void OnDeleteClicked(object sender, EventArgs e)
    {
        if (_selected is null)
            return;

        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        var confirmed = await DisplayAlert(
            "Delete Budget",
            $"Delete the budget for {_selected.Account.AccountName} in {_selected.Department.DepartmentName}?",
            "Delete",
            "Cancel");
        if (!confirmed)
            return;

        try
        {
            await _budgetService.DeleteBudgetAsync(
                _selected.BudgetID, _session.CurrentUser.UserID);
            await LoadBudgetsAsync();
        }
        catch (DomainException ex)
        {
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = true;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to delete budget: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnCopyPreviousClicked(object sender, EventArgs e)
    {
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        if (PeriodPicker.SelectedIndex <= 0 || PeriodPicker.SelectedIndex >= _periods.Count)
        {
            ErrorLabel.Text = "Select a period that has a previous period.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var period = _periods[PeriodPicker.SelectedIndex];
        var confirmed = await DisplayAlert(
            "Copy Previous Budgets",
            $"Copy every budget from the previous period into {period.PeriodName}? Existing budgets are kept.",
            "Copy",
            "Cancel");
        if (!confirmed)
            return;

        try
        {
            var copied = await _budgetService.CopyFromPreviousPeriodAsync(
                period.PeriodID, _session.CurrentUser.UserID);

            await LoadBudgetsAsync();
            await DisplayAlert(
                "Success",
                copied == 0
                    ? "No budgets were copied. The target period already has every account and department."
                    : $"{copied} budget(s) copied into {period.PeriodName}.",
                "OK");
        }
        catch (DomainException ex)
        {
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = true;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to copy budgets: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }
}
