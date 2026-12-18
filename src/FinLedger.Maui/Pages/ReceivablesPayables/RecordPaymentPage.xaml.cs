using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(Mode), "mode")]
[QueryProperty(nameof(DocumentId), "documentId")]
public partial class RecordPaymentPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private readonly ReportingService _reporting;
    private string _mode = "collection";
    private string _documentId = "";
    private bool _isCollection = true;
    private List<OpenDocumentOption> _documents = new();
    private List<ChartOfAccount> _cashAccounts = new();

    public string Mode
    {
        get => _mode;
        set => _mode = string.IsNullOrWhiteSpace(value) ? "collection" : value;
    }

    public string DocumentId
    {
        get => _documentId;
        set => _documentId = value ?? "";
    }

    public RecordPaymentPage(
        FinLedgerDbContext db,
        AppSession session,
        ReceivablesPayablesService receivablesPayables,
        ReportingService reporting)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _receivablesPayables = receivablesPayables;
        _reporting = reporting;
        PaymentDatePicker.Date = DateTime.Today;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private sealed class OpenDocumentOption
    {
        public int DocumentID { get; init; }
        public string DocumentNumber { get; init; } = "";
        public string CounterpartyName { get; init; } = "";
        public DateOnly DueDate { get; init; }
        public decimal RemainingBalance { get; init; }

        public string Display =>
            $"{DocumentNumber} - {CounterpartyName} - Remaining {RemainingBalance:N2}";
    }

    private async Task LoadAsync()
    {
        try
        {
            ErrorLabel.IsVisible = false;
            _isCollection = !string.Equals(Mode, "disbursement", StringComparison.OrdinalIgnoreCase);

            Title = _isCollection ? "Record Collection" : "Record Disbursement";
            HeaderLabel.Text = _isCollection ? "Record Customer Collection" : "Record Vendor Disbursement";
            SubtitleLabel.Text = _isCollection
                ? "Apply a collection to an open posted invoice."
                : "Apply a disbursement to an open posted vendor bill.";
            DocumentPicker.Title = _isCollection ? "Open invoice" : "Open vendor bill";
            SaveButton.Text = _isCollection ? "Record Collection" : "Record Disbursement";

            var asOf = DateOnly.FromDateTime(DateTime.Today);
            var aging = _isCollection
                ? await _reporting.GetArAgingAsync(asOf)
                : await _reporting.GetApAgingAsync(asOf);

            _documents = aging
                .OrderBy(r => r.DueDate)
                .ThenBy(r => r.DocumentNumber)
                .Select(r => new OpenDocumentOption
                {
                    DocumentID = r.DocumentID,
                    DocumentNumber = r.DocumentNumber,
                    CounterpartyName = r.CounterpartyName,
                    DueDate = r.DueDate,
                    RemainingBalance = r.RemainingBalance
                })
                .ToList();

            DocumentPicker.ItemsSource = _documents;
            if (_documents.Count == 0)
            {
                DocumentPicker.SelectedIndex = -1;
                DocumentInfoLabel.Text = "No open documents are available for payment.";
                SaveButton.IsEnabled = false;
                AmountEntry.Text = "0";
            }
            else
            {
                SaveButton.IsEnabled = true;
                var requestedId = int.TryParse(DocumentId, out var id) ? id : 0;
                var selectedIndex = requestedId > 0
                    ? _documents.FindIndex(d => d.DocumentID == requestedId)
                    : 0;
                DocumentPicker.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
                UpdateSelectedDocument();
            }

            var paymentMethods = new List<string>
            {
                "Bank Transfer",
                "Check",
                "Cash",
                "Online Transfer",
                "Credit Card"
            };
            PaymentMethodPicker.ItemsSource = paymentMethods;
            PaymentMethodPicker.SelectedIndex = 0;

            _cashAccounts = await _db.ChartOfAccounts
                .Where(a => a.Status == RecordStatus.Active
                    && a.AccountType == AccountType.Asset
                    && (a.AccountCode == "1110"
                        || a.AccountName.Contains("Cash")
                        || a.AccountName.Contains("Bank")))
                .OrderBy(a => a.AccountCode)
                .ToListAsync();
            CashAccountPicker.ItemsSource = _cashAccounts
                .Select(a => $"{a.AccountCode} - {a.AccountName}")
                .ToList();
            CashAccountPicker.SelectedIndex = _cashAccounts.Count > 0 ? 0 : -1;

            if (_cashAccounts.Count == 0)
            {
                ErrorLabel.Text = "No active cash or bank account is configured.";
                ErrorLabel.IsVisible = true;
                SaveButton.IsEnabled = false;
            }
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load payment form: {ex.Message}";
            ErrorLabel.IsVisible = true;
            SaveButton.IsEnabled = false;
        }
    }

    private void OnDocumentChanged(object sender, EventArgs e)
    {
        UpdateSelectedDocument();
    }

    private void UpdateSelectedDocument()
    {
        if (DocumentPicker.SelectedIndex < 0 || DocumentPicker.SelectedIndex >= _documents.Count)
        {
            DocumentInfoLabel.Text = "";
            return;
        }

        var document = _documents[DocumentPicker.SelectedIndex];
        DocumentInfoLabel.Text =
            $"Due: {document.DueDate:yyyy-MM-dd} | " +
            $"Remaining: {document.RemainingBalance:N2}";

        if (AmountEntry.IsFocused == false)
            AmountEntry.Text = document.RemainingBalance.ToString("F2");
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        if (DocumentPicker.SelectedIndex < 0 || DocumentPicker.SelectedIndex >= _documents.Count)
        {
            ErrorLabel.Text = "Select an open document.";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (!MauiValidationHelper.ValidateDate(
                PaymentDatePicker.Date, "Payment Date", out var dateError))
        {
            ErrorLabel.Text = dateError;
            ErrorLabel.IsVisible = true;
            return;
        }

        if (!MauiValidationHelper.ValidatePositiveDecimal(
                AmountEntry.Text?.Trim(), "Amount", out var amount, out var amountError))
        {
            ErrorLabel.Text = amountError;
            ErrorLabel.IsVisible = true;
            return;
        }

        var document = _documents[DocumentPicker.SelectedIndex];
        if (amount > document.RemainingBalance)
        {
            ErrorLabel.Text =
                $"Amount ({amount:N2}) exceeds the remaining balance ({document.RemainingBalance:N2}).";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (!MauiValidationHelper.ValidatePickerSelection(
                PaymentMethodPicker.SelectedIndex, "Payment Method", out var methodError))
        {
            ErrorLabel.Text = methodError;
            ErrorLabel.IsVisible = true;
            return;
        }

        if (!MauiValidationHelper.ValidatePickerSelection(
                CashAccountPicker.SelectedIndex, "Cash/Bank Account", out var accountError))
        {
            ErrorLabel.Text = accountError;
            ErrorLabel.IsVisible = true;
            return;
        }

        var cashAccount = _cashAccounts[CashAccountPicker.SelectedIndex];
        var paymentMethod = (string)PaymentMethodPicker.SelectedItem;
        var paymentDate = DateOnly.FromDateTime(PaymentDatePicker.Date ?? DateTime.Today);
        var reference = string.IsNullOrWhiteSpace(ReferenceEntry.Text)
            ? null
            : ReferenceEntry.Text.Trim();

        var confirmed = await DisplayAlert(
            "Confirm Payment",
            $"Record {amount:N2} on {paymentDate:yyyy-MM-dd} for {document.DocumentNumber}?",
            "Record",
            "Cancel");
        if (!confirmed)
            return;

        if (sender is Button button) button.IsEnabled = false;
        try
        {
            await _receivablesPayables.RecordPaymentAsync(
                paymentDate,
                amount,
                paymentMethod,
                cashAccount.AccountID,
                _session.CurrentUser.UserID,
                invoiceId: _isCollection ? document.DocumentID : null,
                billId: _isCollection ? null : document.DocumentID,
                referenceNo: reference);

            await DisplayAlert(
                "Success",
                _isCollection ? "Collection recorded." : "Disbursement recorded.",
                "OK");
            await Shell.Current.GoToAsync("//PaymentsPage");
        }
        catch (DomainException ex)
        {
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = true;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to record payment: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            if (sender is Button btn) btn.IsEnabled = true;
        }
    }

    private async void OnCancelClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//PaymentsPage");
    }
}
