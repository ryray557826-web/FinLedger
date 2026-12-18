using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewJournalEntryPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly PostingService _posting;
    private readonly List<JournalLineVm> _lines = new();
    private List<ChartOfAccount> _accounts = new();
    private int _editingLineIndex = -1;
    private bool _accountsLoaded;

    public NewJournalEntryPage(
        FinLedgerDbContext db,
        AppSession session,
        PostingService posting)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _posting = posting;
        PostingDatePicker.Date = DateTime.Today;
    }

    private sealed class JournalLineVm
    {
        public int AccountID { get; init; }
        public string AccountLabel { get; init; } = "";
        public decimal Debit { get; init; }
        public decimal Credit { get; init; }
        public string LineInfo =>
            Debit > 0 ? $"Debit: {Debit:N2}" : $"Credit: {Credit:N2}";
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_accountsLoaded)
            return;

        try
        {
            _accounts = await _db.ChartOfAccounts
                .Where(a => a.Status == RecordStatus.Active)
                .OrderBy(a => a.AccountCode)
                .ToListAsync();
            AccountPicker.ItemsSource = _accounts
                .Select(a => $"{a.AccountCode} - {a.AccountName}")
                .ToList();
            _accountsLoaded = true;
            RefreshTotals();
        }
        catch (Exception ex)
        {
            ShowError($"Failed to load accounts: {ex.Message}");
        }
    }

    private void OnAddLineClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (!MauiValidationHelper.ValidatePickerSelection(
                AccountPicker.SelectedIndex, "Account", out var accountError))
        {
            ShowError(accountError);
            return;
        }

        if (!MauiValidationHelper.ValidateNonNegativeDecimal(
                DebitEntry.Text?.Trim(), "Debit", out var debit, out var debitError))
        {
            ShowError(debitError);
            return;
        }

        if (!MauiValidationHelper.ValidateNonNegativeDecimal(
                CreditEntry.Text?.Trim(), "Credit", out var credit, out var creditError))
        {
            ShowError(creditError);
            return;
        }

        debit = Math.Round(debit, 2, MidpointRounding.AwayFromZero);
        credit = Math.Round(credit, 2, MidpointRounding.AwayFromZero);

        if ((debit <= 0 && credit <= 0) || (debit > 0 && credit > 0))
        {
            ShowError("Each line must have either a debit or a credit, not both.");
            return;
        }

        var account = _accounts[AccountPicker.SelectedIndex];
        var line = new JournalLineVm
        {
            AccountID = account.AccountID,
            AccountLabel = $"{account.AccountCode} - {account.AccountName}",
            Debit = debit,
            Credit = credit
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
        AccountPicker.SelectedIndex = _accounts.FindIndex(a => a.AccountID == line.AccountID);
        DebitEntry.Text = line.Debit.ToString("F2");
        CreditEntry.Text = line.Credit.ToString("F2");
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
        DebitEntry.Text = "0";
        CreditEntry.Text = "0";
    }

    private void RefreshLines()
    {
        LinesList.ItemsSource = null;
        LinesList.ItemsSource = _lines
            .Select((line, index) => new
            {
                Index = index,
                line.AccountLabel,
                line.LineInfo
            })
            .ToList();
        RefreshTotals();
    }

    private void RefreshTotals()
    {
        var debit = _lines.Sum(l => l.Debit);
        var credit = _lines.Sum(l => l.Credit);
        var difference = debit - credit;
        TotalsLabel.Text =
            $"Debit: {debit:N2} | Credit: {credit:N2} | Difference: {difference:N2}";
    }

    private async void OnPostClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        if (!MauiValidationHelper.ValidateRequired(
                DescriptionEntry.Text?.Trim(), "Description", out var descriptionError))
        {
            ShowError(descriptionError);
            return;
        }

        if (!MauiValidationHelper.ValidateDate(
                PostingDatePicker.Date, "Posting Date", out var dateError))
        {
            ShowError(dateError);
            return;
        }

        if (_lines.Count < 2)
        {
            ShowError("Journal entry must have at least two lines.");
            return;
        }

        var debit = _lines.Sum(l => l.Debit);
        var credit = _lines.Sum(l => l.Credit);
        if (debit != credit || debit <= 0)
        {
            ShowError($"Entry is out of balance. Debit {debit:N2} must equal credit {credit:N2}.");
            return;
        }

        var postingDate = DateOnly.FromDateTime(PostingDatePicker.Date ?? DateTime.Today);
        var confirmed = await DisplayAlert(
            "Confirm Posting",
            $"Post journal entry?\nDebit: {debit:N2}\nCredit: {credit:N2}",
            "Post",
            "Cancel");
        if (!confirmed)
            return;

        var inputs = _lines
            .Select(l => new JournalLineInput(l.AccountID, null, l.Debit, l.Credit))
            .ToList();

        try
        {
            var (entry, _) = await _posting.PostEntryAsync(
                postingDate,
                DescriptionEntry.Text!.Trim(),
                _session.CurrentUser.UserID,
                inputs);

            await DisplayAlert("Success", $"Journal entry {entry.EntryNumber} posted.", "OK");
            await Shell.Current.GoToAsync("//JournalEntriesPage");
        }
        catch (DomainException ex)
        {
            ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            ShowError($"Failed to post entry: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private async void OnCancelClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//JournalEntriesPage");
    }
}
