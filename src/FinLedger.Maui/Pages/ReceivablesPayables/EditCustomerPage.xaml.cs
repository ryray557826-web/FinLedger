using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(CustomerId), "customerId")]
public partial class EditCustomerPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly CustomersService _customersService;
    private Customer? _customer;
    private string _customerId = "";
    private bool _loadingCustomer;

    public string CustomerId
    {
        get => _customerId;
        set
        {
            _customerId = value ?? "";
            if (int.TryParse(_customerId, out var id))
                _ = LoadAsync(id);
        }
    }

    public EditCustomerPage(
        FinLedgerDbContext db,
        AppSession session,
        CustomersService customersService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _customersService = customersService;
    }

    private async Task LoadAsync(int id)
    {
        if (_loadingCustomer)
            return;

        _loadingCustomer = true;
        try
        {
            _customer = await _db.Customers.FirstOrDefaultAsync(c => c.CustomerID == id);
            if (_customer == null)
            {
                ErrorLabel.Text = "Customer not found.";
                ErrorLabel.IsVisible = true;
                return;
            }
            CodeEntry.Text = _customer.CustomerCode;
            NameEntry.Text = _customer.CustomerName;
            EmailEntry.Text = _customer.Email ?? "";
            TaxIdEntry.Text = _customer.TaxID ?? "";
            ContactEntry.Text = _customer.ContactNo ?? "";
            AddressEntry.Text = _customer.Address ?? "";
            TermsEntry.Text = _customer.PaymentTerms.ToString();
            StatusInfoLabel.Text = $"Status: {_customer.Status}";
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load customer: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            _loadingCustomer = false;
        }
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to update a customer.";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (_customer == null)
        {
            ErrorLabel.Text = "No customer loaded.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var code = (CodeEntry.Text ?? "").Trim();
        var name = (NameEntry.Text ?? "").Trim();
        var email = (EmailEntry.Text ?? "").Trim();
        var taxId = (TaxIdEntry.Text ?? "").Trim();
        var contact = (ContactEntry.Text ?? "").Trim();
        var address = (AddressEntry.Text ?? "").Trim();
        var termsText = (TermsEntry.Text ?? "").Trim();

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            ErrorLabel.Text = "Code and Name are required.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (!int.TryParse(termsText, out var terms) || terms < 0)
        {
            ErrorLabel.Text = "Payment Terms must be a non-negative number.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            await _customersService.UpdateAsync(
                _customer.CustomerID,
                code, name, email, taxId, contact, address, terms,
                actor.UserID);

            await DisplayAlert("Success", "Customer updated.", "OK");
            await Shell.Current.GoToAsync("//CustomersPage");
        }
        catch (InvalidOperationException ex)
        {
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = true;
        }
        catch (DbUpdateException ex)
        {
            ErrorLabel.Text = $"Database error: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Unexpected error: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//CustomersPage");
    }
}
