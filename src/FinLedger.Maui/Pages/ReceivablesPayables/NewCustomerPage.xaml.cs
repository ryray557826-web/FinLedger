using FinLedger.Application.Services;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewCustomerPage : ContentPage
{
    private readonly AppSession _session;
    private readonly CustomersService _customersService;

    public NewCustomerPage(AppSession session, CustomersService customersService)
    {
        InitializeComponent();
        _session = session;
        _customersService = customersService;
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to create a customer.";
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
            var c = await _customersService.CreateAsync(
                code, name, email, taxId, contact, address, terms, actor.UserID);

            await DisplayAlert("Success", $"Customer '{c.CustomerCode}' created.", "OK");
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
