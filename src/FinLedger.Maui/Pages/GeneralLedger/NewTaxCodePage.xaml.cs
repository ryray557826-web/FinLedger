using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewTaxCodePage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly TaxCodesService _taxCodesService;
    private List<ChartOfAccount> _accounts = new();

    public NewTaxCodePage(
        FinLedgerDbContext db,
        AppSession session,
        TaxCodesService taxCodesService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _taxCodesService = taxCodesService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        TypePicker.ItemsSource = Enum.GetNames<TaxType>();
        if (TypePicker.SelectedIndex < 0 && TypePicker.ItemsSource is IList<string> items && items.Count > 0)
            TypePicker.SelectedIndex = 0;

        try
        {
            _accounts = await _db.ChartOfAccounts
                .Where(a => a.Status == RecordStatus.Active)
                .OrderBy(a => a.AccountCode)
                .ToListAsync();
            var accountNames = new List<string> { "(None)" };
            accountNames.AddRange(_accounts.Select(a => $"{a.AccountCode} - {a.AccountName}"));
            AccountPicker.ItemsSource = accountNames;
            AccountPicker.SelectedIndex = 0;
        }
        catch
        {
            AccountPicker.ItemsSource = new List<string> { "(None)" };
            AccountPicker.SelectedIndex = 0;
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
            ErrorLabel.Text = "An active user session is required to create a tax code.";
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
        if (TypePicker.SelectedIndex < 0 || TypePicker.SelectedItem == null)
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
            var tc = await _taxCodesService.CreateAsync(
                code, name, taxType, rate, SelectedAccountId(), actor.UserID);

            await DisplayAlert("Success", $"Tax code '{tc.Code}' created.", "OK");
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
