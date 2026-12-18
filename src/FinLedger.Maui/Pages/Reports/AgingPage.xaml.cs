using FinLedger.Application.DTOs;
using FinLedger.Application.Services;

namespace FinLedger.Maui;

public partial class AgingPage : ContentPage
{
    private readonly ReportingService _reporting;
    private List<AgingRow> _rows = new();

    public AgingPage(ReportingService reporting)
    {
        InitializeComponent();
        _reporting = reporting;
        TypePicker.ItemsSource = new List<string> { "Accounts Receivable (AR)", "Accounts Payable (AP)" };
        TypePicker.SelectedIndex = 0;
        AsOfPicker.Date = DateTime.Today;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var asOf = DateOnly.FromDateTime(AsOfPicker.Date ?? DateTime.Today);
            _rows = TypePicker.SelectedIndex == 1
                ? await _reporting.GetApAgingAsync(asOf)
                : await _reporting.GetArAgingAsync(asOf);

            AgingList.ItemsSource = _rows;
            var label = TypePicker.SelectedIndex == 1 ? "AP" : "AR";
            StatusLabel.Text = $"{label} aging as of {asOf:yyyy-MM-dd}: {_rows.Count} open document(s)";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load aging: {ex.Message}", "OK");
        }
    }

    private async void OnTypeChanged(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnExportClicked(object sender, EventArgs e)
    {
        if (_rows.Count == 0)
        {
            await DisplayAlert("Export", "There is nothing to export. Load the report first.", "OK");
            return;
        }

        try
        {
            var type = TypePicker.SelectedIndex == 1 ? "AP" : "AR";
            var asOf = DateOnly.FromDateTime(AsOfPicker.Date ?? DateTime.Today);
            var headers = new[]
            {
                "DocumentNumber", "Counterparty", "DocumentDate", "DueDate",
                "TotalDue", "AmountPaid", "RemainingBalance", "State",
                "DaysOverdue", "Bucket"
            };
            var rows = _rows.Select(r => (IReadOnlyList<object?>)new object?[]
            {
                r.DocumentNumber, r.CounterpartyName, r.DocumentDate, r.DueDate,
                r.TotalDue, r.AmountPaid, r.RemainingBalance, r.SettlementState,
                r.DaysOverdue, r.Bucket
            });

            await ReportExportHelper.ExportCsvAsync(
                $"{type}_Aging_{asOf:yyyyMMdd}",
                headers,
                rows,
                $"{type} Aging {asOf:yyyy-MM-dd}");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export failed", ex.Message, "OK");
        }
    }
}
