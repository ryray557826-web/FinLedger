using FinLedger.Maui.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;

namespace FinLedger.Maui;

public partial class MainPage : ContentPage
{
    private readonly AppSession _session;
    private readonly DashboardDataService _dashboard;
    private readonly IServiceProvider _services;

    public MainPage(AppSession session, DashboardDataService dashboard, IServiceProvider services)
    {
        InitializeComponent();
        _session = session;
        _dashboard = dashboard;
        _services = services;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadDashboardAsync();
    }

    private async Task LoadDashboardAsync()
    {
        if (_session.CurrentUser is null)
        {
            WelcomeLabel.Text = "Not signed in.";
            return;
        }
        try
        {
            var snap = await _dashboard.LoadAsync(_session.CurrentUser.UserID);
            WelcomeLabel.Text = $"Welcome, {_session.CurrentUser.FullName} ({_session.CurrentUser.Role})";
            PeriodLabel.Text = $"Period: {snap.CurrentPeriodName} ({snap.CurrentPeriodStatus})";
            CashLabel.Text = $"Cash: {snap.CashBalance:N2}";
            ArLabel.Text = $"Accounts Receivable: {snap.ReceivablesBalance:N2}";
            ApLabel.Text = $"Accounts Payable: {snap.PayablesBalance:N2}";
            TrialBalanceLabel.Text = $"Trial Balance Balanced: {(snap.TrialBalanceBalanced ? "Yes" : "No")}";
        }
        catch (Exception ex)
        {
            WelcomeLabel.Text = "Error loading dashboard.";
            await DisplayAlert("Error", ex.Message, "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadDashboardAsync();
    }

    private void OnLogoutClicked(object sender, EventArgs e)
    {
        _session.CurrentUser = null;
        Microsoft.Maui.Controls.Application.Current!.MainPage =
            _services.GetRequiredService<LoginPage>();
    }
}
