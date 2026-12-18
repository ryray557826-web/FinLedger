using FinLedger.Application.Services;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewVendorPage : ContentPage
{
    private readonly AppSession _session;
    private readonly VendorsService _vendorsService;

    public NewVendorPage(AppSession session, VendorsService vendorsService)
    {
        InitializeComponent();
        _session = session;
        _vendorsService = vendorsService;
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to create a vendor.";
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
            var v = await _vendorsService.CreateAsync(
                code, name, email, taxId, contact, address, terms, actor.UserID);

            await DisplayAlert("Success", $"Vendor '{v.VendorCode}' created.", "OK");
            await Shell.Current.GoToAsync("//VendorsPage");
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
        await Shell.Current.GoToAsync("//VendorsPage");
    }
}
