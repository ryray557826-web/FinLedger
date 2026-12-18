using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(VendorId), "vendorId")]
public partial class EditVendorPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly VendorsService _vendorsService;
    private Vendor? _vendor;
    private string _vendorId = "";
    private bool _loadingVendor;

    public string VendorId
    {
        get => _vendorId;
        set
        {
            _vendorId = value ?? "";
            if (int.TryParse(_vendorId, out var id))
                _ = LoadAsync(id);
        }
    }

    public EditVendorPage(
        FinLedgerDbContext db,
        AppSession session,
        VendorsService vendorsService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _vendorsService = vendorsService;
    }

    private async Task LoadAsync(int id)
    {
        if (_loadingVendor)
            return;

        _loadingVendor = true;
        try
        {
            _vendor = await _db.Vendors.FirstOrDefaultAsync(v => v.VendorID == id);
            if (_vendor == null)
            {
                ErrorLabel.Text = "Vendor not found.";
                ErrorLabel.IsVisible = true;
                return;
            }
            CodeEntry.Text = _vendor.VendorCode;
            NameEntry.Text = _vendor.VendorName;
            EmailEntry.Text = _vendor.Email ?? "";
            TaxIdEntry.Text = _vendor.TaxID ?? "";
            ContactEntry.Text = _vendor.ContactNo ?? "";
            AddressEntry.Text = _vendor.Address ?? "";
            TermsEntry.Text = _vendor.PaymentTerms.ToString();
            StatusInfoLabel.Text = $"Status: {_vendor.Status}";
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load vendor: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            _loadingVendor = false;
        }
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to update a vendor.";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (_vendor == null)
        {
            ErrorLabel.Text = "No vendor loaded.";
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
            await _vendorsService.UpdateAsync(
                _vendor.VendorID,
                code, name, email, taxId, contact, address, terms,
                actor.UserID);

            await DisplayAlert("Success", "Vendor updated.", "OK");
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
