using FinLedger.Application.Services;
using FinLedger.Domain.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;

namespace FinLedger.Maui;

public partial class LoginPage : ContentPage
{
    private readonly AuthService _authService;
    private readonly AppSession _session;
    private readonly IServiceProvider _services;

    public LoginPage(AuthService authService, AppSession session, IServiceProvider services)
    {
        InitializeComponent();
        _authService = authService;
        _session = session;
        _services = services;
    }

    private async void OnLoginClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        try
        {
            var user = await _authService.LoginAsync(UserNameEntry.Text ?? "", PasswordEntry.Text ?? "");
            _session.CurrentUser = user;
            Microsoft.Maui.Controls.Application.Current!.MainPage =
                _services.GetRequiredService<AppShell>();
        }
        catch (DomainException ex)
        {
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = true;
        }
        catch (Exception)
        {
            ErrorLabel.Text = "Login failed. Please try again.";
            ErrorLabel.IsVisible = true;
        }
    }
}
