using FinLedger.Application.Services;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewAccountPage : ContentPage
{
    private readonly AppSession _session;
    private readonly ChartOfAccountsService _accountsService;

    public NewAccountPage(AppSession session, ChartOfAccountsService accountsService)
    {
        InitializeComponent();
        _session = session;
        _accountsService = accountsService;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        TypePicker.ItemsSource = Enum.GetNames<AccountType>();
        if (TypePicker.SelectedIndex < 0 && TypePicker.ItemsSource is IList<string> items && items.Count > 0)
            TypePicker.SelectedIndex = 0;
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to create an account.";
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
            var a = await _accountsService.CreateAsync(code, name, accountType, actor.UserID);

            await DisplayAlert("Success", $"Account '{a.AccountCode}' created.", "OK");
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
