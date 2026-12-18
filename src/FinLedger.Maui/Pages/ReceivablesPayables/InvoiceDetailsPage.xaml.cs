using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(InvoiceId), "invoiceId")]
public partial class InvoiceDetailsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private string _invoiceId = "";
    private Invoice? _invoice;

    public string InvoiceId
    {
        get => _invoiceId;
        set
        {
            _invoiceId = value ?? "";
            if (int.TryParse(_invoiceId, out var id))
                _ = LoadAsync(id);
        }
    }

    public InvoiceDetailsPage(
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
            _invoice = await _db.Invoices
                .Include(i => i.Customer)
                .Include(i => i.Lines)
                .ThenInclude(l => l.TaxCode)
                .Include(i => i.Payments)
                .ThenInclude(p => p.JournalEntry)
                .FirstOrDefaultAsync(i => i.InvoiceID == id);
            if (_invoice == null)
            {
                ErrorLabel.Text = "Invoice not found.";
                ErrorLabel.IsVisible = true;
                return;
            }

            var subtotal = _invoice.Lines.Sum(l => Math.Round(
                l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero));
            var totalTax = _invoice.Lines.Sum(l => Math.Round(
                Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero)
                    * ((l.TaxCode?.Rate ?? 0m) / 100m),
                2,
                MidpointRounding.AwayFromZero));
            var total = subtotal + totalTax;

            var totalPaid = _invoice.Payments
                .Where(p => p.JournalEntry?.Status == EntryStatus.Posted)
                .Sum(p => p.Amount);
            var remaining = total - totalPaid;

            var paymentState = _invoice.Status switch
            {
                DocumentStatus.Draft => "Not posted",
                DocumentStatus.Void => "Void",
                DocumentStatus.Reversed => "Reversed",
                _ when totalPaid <= 0 => "Unpaid",
                _ when remaining <= 0.005m => "Paid",
                _ => "Partially Paid"
            };

            HeaderLabel.Text =
                $"Invoice: {_invoice.InvoiceNumber}\n" +
                $"Customer: {_invoice.Customer?.CustomerName ?? "-"}\n" +
                $"Issue: {_invoice.IssueDate:yyyy-MM-dd}\n" +
                $"Due: {_invoice.DueDate:yyyy-MM-dd}\n" +
                $"Status: {_invoice.Status}\n" +
                $"Payment: {paymentState}\n" +
                $"Subtotal: {subtotal:N2} | Tax: {totalTax:N2} | Total: {total:N2}\n" +
                $"Paid: {totalPaid:N2} | Remaining: {remaining:N2}\n" +
                $"Lines: {_invoice.Lines.Count}";
            LinesList.ItemsSource = _invoice.Lines;

            PaymentPanel.IsVisible = _invoice.Status == DocumentStatus.Posted
                && remaining > 0.005m;

            var canReverse = _invoice.Status == DocumentStatus.Posted
                && _invoice.JournalEntryID.HasValue;
            ReversalPanel.IsVisible = canReverse;
            if (canReverse)
                ReversalDatePicker.Date = DateTime.Today;

            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load invoice: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnReverseClicked(object sender, EventArgs e)
    {
        if (_invoice == null || _invoice.Status != DocumentStatus.Posted || _invoice.JournalEntryID == null)
        {
            await DisplayAlert("Error", "Invoice must be posted to reverse.", "OK");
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
            $"Reverse invoice {_invoice.InvoiceNumber} on {reversalDate:yyyy-MM-dd}?\n" +
            "This will create offsetting journal entries and mark the invoice as Reversed.",
            "Yes",
            "No");

        if (!confirm)
            return;

        try
        {
            if (sender is Button btn) btn.IsEnabled = false;

            await _receivablesPayables.ReverseInvoiceAsync(
                _invoice.InvoiceID,
                reversalDate,
                _session.CurrentUser.UserID,
                "Reversed from MAUI invoice details");

            await DisplayAlert("Success", "Invoice reversal posted.", "OK");
            await LoadAsync(_invoice.InvoiceID);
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
        if (_invoice == null)
            return;

        await Shell.Current.GoToAsync(
            $"//RecordPaymentPage?mode=collection&documentId={_invoice.InvoiceID}");
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//InvoicesPage");
    }
}
