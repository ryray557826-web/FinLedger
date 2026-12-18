using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(TaxId), "taxId")]
public partial class EditTaxCodePage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly TaxCodesService _taxCodesService;
    private TaxCode? _taxCode;
    private List<ChartOfAccount> _accounts = new();
    private string _taxId = "";
    private bool _loadingTaxCode;

    public string TaxId
    {
        get => _taxId;
        set
        {
            _taxId = value ?? "";
            if (int.TryParse(_taxId, out var id))
                _ = LoadAsync(id);
        }
    }

    public EditTaxCodePage(
        FinLedgerDbContext db,
        AppSession session,
        TaxCodesService taxCodesService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _taxCodesService = taxCodesService;
    }

    private async Task LoadAsync(int id)
    {
        if (_loadingTaxCode)
            return;

        _loadingTaxCode = true;
        try
        {
            TypePicker.ItemsSource = Enum.GetNames<TaxType>();
            _accounts = await _db.ChartOfAccounts
                .Where(a => a.Status == RecordStatus.Active)
                .OrderBy(a => a.AccountCode)
                .ToListAsync();
            var accountNames = new List<string> { "(None)" };
            accountNames.AddRange(_accounts.Select(a => $"{a.AccountCode} - {a.AccountName}"));
            AccountPicker.ItemsSource = accountNames;

            _taxCode = await _db.TaxCodes.FirstOrDefaultAsync(t => t.TaxID == id);
            if (_taxCode == null)
            {
                ErrorLabel.Text = "Tax code not found.";
                ErrorLabel.IsVisible = true;
                return;
            }

            CodeEntry.Text = _taxCode.Code;
            NameEntry.Text = _taxCode.TaxName;
            RateEntry.Text = _taxCode.Rate.ToString("0.##");
            TypePicker.SelectedItem = _taxCode.TaxType.ToString();
            StatusInfoLabel.Text = $"Status: {_taxCode.Status}";

            if (_taxCode.AccountID.HasValue)
            {
                var idx = _accounts.FindIndex(a => a.AccountID == _taxCode.AccountID.Value);
                AccountPicker.SelectedIndex = idx >= 0 ? idx + 1 : 0;
            }
            else
            {
                AccountPicker.SelectedIndex = 0;
            }

            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load tax code: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            _loadingTaxCode = false;
        }
    }

    private int? SelectedAccountId() =>
        AccountPicker.SelectedIndex > 0 && _accounts.Count >= AccountPicker.SelectedIndex
            ? _accounts[AccountPicker.SelectedIndex - 1].AccountID
            : null;

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to update a tax code.";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (_taxCode == null)
        {
            ErrorLabel.Text = "No tax code loaded.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var code = (CodeEntry.Text ?? "").Trim().ToUpperInvariant();
        var name = (NameEntry.Text ?? "").Trim();
        var rateText = (RateEntry.Text ?? "").Trim();

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            ErrorLabel.Text = "Code and Name are required.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (TypePicker.SelectedItem == null)
        {
            ErrorLabel.Text = "Please select a Tax Type.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (!decimal.TryParse(rateText, out var rate) || rate < 0 || rate > 100)
        {
            ErrorLabel.Text = "Rate must be a number between 0 and 100.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            var taxType = Enum.Parse<TaxType>(TypePicker.SelectedItem.ToString()!);
            await _taxCodesService.UpdateAsync(
                _taxCode.TaxID,
                code,
                name,
                taxType,
                rate,
                SelectedAccountId(),
                actor.UserID);

            await DisplayAlert("Success", "Tax code updated.", "OK");
            await Shell.Current.GoToAsync("//TaxCodesPage");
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
        await Shell.Current.GoToAsync("//TaxCodesPage");
    }
}
