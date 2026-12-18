using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(AccountId), "accountId")]
public partial class EditAccountPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ChartOfAccountsService _accountsService;
    private ChartOfAccount? _account;
    private string _accountId = "";
    private bool _loadingAccount;

    public string AccountId
    {
        get => _accountId;
        set
        {
            _accountId = value ?? "";
            if (int.TryParse(_accountId, out var id))
                _ = LoadAsync(id);
        }
    }

    public EditAccountPage(
        FinLedgerDbContext db,
        AppSession session,
        ChartOfAccountsService accountsService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _accountsService = accountsService;
    }

    private async Task LoadAsync(int id)
    {
        if (_loadingAccount)
            return;

        _loadingAccount = true;
        try
        {
            TypePicker.ItemsSource = Enum.GetNames<AccountType>();
            _account = await _db.ChartOfAccounts.FirstOrDefaultAsync(a => a.AccountID == id);
            if (_account == null)
            {
                ErrorLabel.Text = "Account not found.";
                ErrorLabel.IsVisible = true;
                return;
            }
            CodeEntry.Text = _account.AccountCode;
            NameEntry.Text = _account.AccountName;
            TypePicker.SelectedItem = _account.AccountType.ToString();
            StatusInfoLabel.Text = $"Status: {_account.Status}";
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load account: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            _loadingAccount = false;
        }
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to update an account.";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (_account == null)
        {
            ErrorLabel.Text = "No account loaded.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var code = (CodeEntry.Text ?? "").Trim();
        var name = (NameEntry.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            ErrorLabel.Text = "Code and Name are required.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (TypePicker.SelectedItem == null)
        {
            ErrorLabel.Text = "Please select an Account Type.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            var accountType = Enum.Parse<AccountType>(TypePicker.SelectedItem.ToString()!);
            await _accountsService.UpdateAsync(
                _account.AccountID,
                code,
                name,
                accountType,
                actor.UserID);

            await DisplayAlert("Success", "Account updated.", "OK");
            await Shell.Current.GoToAsync("//ChartOfAccountsPage");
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
        await Shell.Current.GoToAsync("//ChartOfAccountsPage");
    }
}
