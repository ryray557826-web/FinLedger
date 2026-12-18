using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewInvoicePage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private List<Customer> _customers = new();

    public NewInvoicePage(
        FinLedgerDbContext db,
        AppSession session,
        ReceivablesPayablesService receivablesPayables)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _receivablesPayables = receivablesPayables;
        IssueDatePicker.Date = DateTime.Today;
        DueDatePicker.Date = DateTime.Today.AddDays(30);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            _customers = await _db.Customers.Where(c => c.Status == RecordStatus.Active).OrderBy(c => c.CustomerCode).ToListAsync();
            CustomerPicker.ItemsSource = _customers.Select(c => $"{c.CustomerCode} - {c.CustomerName}").ToList();
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load customers: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to create an invoice.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (sender is Button btn) btn.IsEnabled = false;
        try
        {
            if (CustomerPicker.SelectedIndex < 0 || _customers.Count == 0)
            {
                ErrorLabel.Text = "Please select a customer.";
                ErrorLabel.IsVisible = true;
                return;
            }
            var issueDt = IssueDatePicker.Date ?? DateTime.Today;
            var dueDt = DueDatePicker.Date ?? DateTime.Today;
            var issue = DateOnly.FromDateTime(issueDt);
            var due = DateOnly.FromDateTime(dueDt);
            if (due < issue)
            {
                ErrorLabel.Text = "Due Date must be on or after Issue Date.";
                ErrorLabel.IsVisible = true;
                return;
            }
            var customer = _customers[CustomerPicker.SelectedIndex];
            var inv = await _receivablesPayables.CreateDraftInvoiceAsync(
                customer.CustomerID, issue, due, actor.UserID);

            await DisplayAlert("Success", $"Draft invoice {inv.InvoiceNumber} created.", "OK");
            await Shell.Current.GoToAsync("//InvoicesPage");
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to create invoice: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            if (sender is Button btn2) btn2.IsEnabled = true;
        }
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//InvoicesPage");
    }
}
