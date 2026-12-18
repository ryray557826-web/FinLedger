using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(BillId), "billId")]
public partial class BillDetailsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private string _billId = "";
    private Bill? _bill;

    public string BillId
    {
        get => _billId;
        set
        {
            _billId = value ?? "";
            if (int.TryParse(_billId, out var id))
                _ = LoadAsync(id);
        }
    }

    public BillDetailsPage(
        FinLedgerDbContext db,
        AppSession session,
        ReceivablesPayablesService receivablesPayables)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _receivablesPayables = receivablesPayables;
        ReversalDatePicker.Date = DateTime.Today;
    }

    private async Task LoadAsync(int id)
    {
        try
        {
            _bill = await _db.Bills
                .Include(b => b.Vendor)
                .Include(b => b.WithholdingTax)
                .Include(b => b.Lines)
                .ThenInclude(l => l.TaxCode)
                .Include(b => b.Payments)
                .ThenInclude(p => p.JournalEntry)
                .FirstOrDefaultAsync(b => b.BillID == id);
            if (_bill == null)
            {
                ErrorLabel.Text = "Bill not found.";
                ErrorLabel.IsVisible = true;
                return;
            }

            var subtotal = _bill.Lines.Sum(l => Math.Round(
                l.Amount, 2, MidpointRounding.AwayFromZero));
            var inputVat = _bill.Lines.Sum(l => Math.Round(
                Math.Round(l.Amount, 2, MidpointRounding.AwayFromZero)
                    * ((l.TaxCode?.Rate ?? 0m) / 100m),
                2,
                MidpointRounding.AwayFromZero));
            var gross = subtotal + inputVat;
            var withheld = _bill.WithholdingTax is null
                ? 0m
                : Math.Round(
                    subtotal * (_bill.WithholdingTax.Rate / 100m),
                    2,
                    MidpointRounding.AwayFromZero);
            var netPayable = gross - withheld;

            var totalPaid = _bill.Payments
                .Where(p => p.JournalEntry?.Status == EntryStatus.Posted)
                .Sum(p => p.Amount);
            var remaining = netPayable - totalPaid;

            var paymentState = _bill.Status switch
            {
                DocumentStatus.Draft => "Not posted",
                DocumentStatus.Void => "Void",
                DocumentStatus.Reversed => "Reversed",
                _ when totalPaid <= 0 => "Unpaid",
                _ when remaining <= 0.005m => "Paid",
                _ => "Partially Paid"
            };

            var withholdingLabel = _bill.WithholdingTax is null
                ? "None"
                : $"{_bill.WithholdingTax.Code} ({_bill.WithholdingTax.Rate:N2}%)";

            HeaderLabel.Text =
                $"Bill: {_bill.BillNumber}\n" +
                $"Vendor: {_bill.Vendor?.VendorName ?? "-"}\n" +
                $"Bill Date: {_bill.BillDate:yyyy-MM-dd}\n" +
                $"Due: {_bill.DueDate:yyyy-MM-dd}\n" +
                $"Status: {_bill.Status}\n" +
                $"Payment: {paymentState}\n" +
                $"Subtotal: {subtotal:N2} | Input VAT: {inputVat:N2} | Gross: {gross:N2}\n" +
                $"Withholding: {withholdingLabel} | Withheld: {withheld:N2} | Net Payable: {netPayable:N2}\n" +
                $"Paid: {totalPaid:N2} | Remaining: {remaining:N2}\n" +
                $"Lines: {_bill.Lines.Count}";
            LinesList.ItemsSource = _bill.Lines;

            PaymentPanel.IsVisible = _bill.Status == DocumentStatus.Posted
                && remaining > 0.005m;

            var canReverse = _bill.Status == DocumentStatus.Posted
                && _bill.JournalEntryID.HasValue;
            ReversalPanel.IsVisible = canReverse;
            if (canReverse)
                ReversalDatePicker.Date = DateTime.Today;

            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load bill: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnReverseClicked(object sender, EventArgs e)
    {
        if (_bill == null || _bill.Status != DocumentStatus.Posted || _bill.JournalEntryID == null)
        {
            await DisplayAlert("Error", "Bill must be posted to reverse.", "OK");
            return;
        }
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        var reversalDate = DateOnly.FromDateTime(ReversalDatePicker.Date ?? DateTime.Today);
        var confirm = await DisplayAlert(
            "Confirm Reversal",
            $"Reverse bill {_bill.BillNumber} on {reversalDate:yyyy-MM-dd}?\n" +
            "This will create offsetting journal entries and mark the bill as Reversed.",
            "Yes",
            "No");

        if (!confirm)
            return;

        try
        {
            if (sender is Button btn) btn.IsEnabled = false;

            await _receivablesPayables.ReverseBillAsync(
                _bill.BillID,
                reversalDate,
                _session.CurrentUser.UserID,
                "Reversed from MAUI bill details");

            await DisplayAlert("Success", "Bill reversal posted.", "OK");
            await LoadAsync(_bill.BillID);
        }
        catch (DomainException ex)
        {
            await DisplayAlert("Error", ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed to reverse: {ex.InnerException?.Message ?? ex.Message}", "OK");
        }
        finally
        {
            if (sender is Button btn2) btn2.IsEnabled = true;
        }
    }

    private async void OnRecordPaymentClicked(object sender, EventArgs e)
    {
        if (_bill == null)
            return;

        await Shell.Current.GoToAsync(
            $"//RecordPaymentPage?mode=disbursement&documentId={_bill.BillID}");
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//BillsPage");
    }
}
