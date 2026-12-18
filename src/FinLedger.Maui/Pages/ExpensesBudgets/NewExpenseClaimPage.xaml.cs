using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewExpenseClaimPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ExpenseBudgetService _expenseBudget;
    private readonly List<ExpenseLineVm> _lines = new();
    private List<ChartOfAccount> _expenseAccounts = new();
    private int _editingLineIndex = -1;
    private bool _accountsLoaded;

    public NewExpenseClaimPage(
        FinLedgerDbContext db,
        AppSession session,
        ExpenseBudgetService expenseBudget)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _expenseBudget = expenseBudget;
        SubmissionDatePicker.Date = DateTime.Today;
    }

    private sealed class ExpenseLineVm
    {
        public int AccountID { get; init; }
        public string AccountLabel { get; init; } = "";
        public decimal Amount { get; init; }
        public string Description { get; init; } = "";
        public string? ReceiptPath { get; init; }
        public string LineInfo => $"{Amount:N2}";
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_accountsLoaded)
            return;

        try
        {
            _expenseAccounts = await _db.ChartOfAccounts
                .Where(a => a.AccountType == AccountType.Expense
                    && a.Status == RecordStatus.Active)
                .OrderBy(a => a.AccountCode)
                .ToListAsync();
            AccountPicker.ItemsSource = _expenseAccounts
                .Select(a => $"{a.AccountCode} - {a.AccountName}")
                .ToList();
            _accountsLoaded = true;
            RefreshTotals();
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load expense accounts: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private void OnAddLineClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (!MauiValidationHelper.ValidatePickerSelection(
                AccountPicker.SelectedIndex, "Expense Account", out var accountError))
        {
            ShowError(accountError);
            return;
        }

        if (!MauiValidationHelper.ValidatePositiveDecimal(
                AmountEntry.Text?.Trim(), "Amount", out var amount, out var amountError))
        {
            ShowError(amountError);
            return;
        }

        if (!MauiValidationHelper.ValidateRequired(
                DescriptionEntry.Text?.Trim(), "Description", out var descriptionError))
        {
            ShowError(descriptionError);
            return;
        }

        var account = _expenseAccounts[AccountPicker.SelectedIndex];
        var line = new ExpenseLineVm
        {
            AccountID = account.AccountID,
            AccountLabel = $"{account.AccountCode} - {account.AccountName}",
            Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero),
            Description = DescriptionEntry.Text!.Trim(),
            ReceiptPath = string.IsNullOrWhiteSpace(ReceiptEntry.Text)
                ? null
                : ReceiptEntry.Text.Trim()
        };

        if (_editingLineIndex >= 0 && _editingLineIndex < _lines.Count)
        {
            _lines[_editingLineIndex] = line;
            _editingLineIndex = -1;
            AddLineButton.Text = "Add Line";
            DeleteLineButton.IsVisible = false;
        }
        else
        {
            _lines.Add(line);
        }

        RefreshLines();
        ClearLineForm();
    }

    private void OnLineEditClicked(object sender, EventArgs e)
    {
        if (sender is not Button button
            || button.CommandParameter is not int index
            || index < 0
            || index >= _lines.Count)
            return;

        _editingLineIndex = index;
        var line = _lines[index];
        var accountIndex = _expenseAccounts.FindIndex(a => a.AccountID == line.AccountID);
        AccountPicker.SelectedIndex = accountIndex;
        AmountEntry.Text = line.Amount.ToString("F2");
        DescriptionEntry.Text = line.Description;
        ReceiptEntry.Text = line.ReceiptPath ?? "";
        AddLineButton.Text = "Update Line";
        DeleteLineButton.IsVisible = true;
    }

    private void OnDeleteLineClicked(object sender, EventArgs e)
    {
        if (_editingLineIndex < 0 || _editingLineIndex >= _lines.Count)
            return;

        _lines.RemoveAt(_editingLineIndex);
        _editingLineIndex = -1;
        AddLineButton.Text = "Add Line";
        DeleteLineButton.IsVisible = false;
        ClearLineForm();
        RefreshLines();
    }

    private void ClearLineForm()
    {
        AccountPicker.SelectedIndex = -1;
        AmountEntry.Text = "0";
        DescriptionEntry.Text = "";
        ReceiptEntry.Text = "";
    }

    private void RefreshLines()
    {
        LinesList.ItemsSource = null;
        LinesList.ItemsSource = _lines
            .Select((line, index) => new
            {
                Index = index,
                line.Description,
                line.AccountLabel,
                line.LineInfo
            })
            .ToList();
        RefreshTotals();
    }

    private void RefreshTotals()
    {
        TotalsLabel.Text =
            $"Lines: {_lines.Count} | Total: {_lines.Sum(l => l.Amount):N2}";
    }

    private async void OnSaveDraftClicked(object sender, EventArgs e)
    {
        await PersistAsync(false);
    }

    private async void OnSubmitClicked(object sender, EventArgs e)
    {
        await PersistAsync(true);
    }

    private async Task PersistAsync(bool submit)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        if (_lines.Count == 0)
        {
            ShowError("Add at least one expense line.");
            return;
        }

        if (!MauiValidationHelper.ValidateDate(
                SubmissionDatePicker.Date, "Submission Date", out var dateError))
        {
            ShowError(dateError);
            return;
        }

        if (submit)
        {
            var confirmed = await DisplayAlert(
                "Confirm Submission",
                $"Submit this claim for approval?\nTotal: {_lines.Sum(l => l.Amount):N2}",
                "Submit",
                "Cancel");
            if (!confirmed)
                return;
        }

        var submissionDate = DateOnly.FromDateTime(
            SubmissionDatePicker.Date ?? DateTime.Today);
        var inputs = _lines
            .Select(l => new ExpenseLineInput(
                l.AccountID, l.Amount, l.Description, l.ReceiptPath))
            .ToList();

        try
        {
            var claim = await _expenseBudget.CreateClaimAsync(
                _session.CurrentUser.UserID, submissionDate, inputs, submit);

            await DisplayAlert(
                "Success",
                submit
                    ? $"Expense claim {claim.ClaimNumber} submitted for approval."
                    : $"Expense claim {claim.ClaimNumber} saved as draft.",
                "OK");
            await Shell.Current.GoToAsync("//ExpenseClaimsPage");
        }
        catch (DomainException ex)
        {
            ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            ShowError($"Failed to save claim: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private async void OnCancelClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//ExpenseClaimsPage");
    }
}
