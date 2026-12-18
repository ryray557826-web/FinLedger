using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class TaxSummaryPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly ReportingService _reporting;
    private List<FiscalPeriod> _periods = new();
    private TaxSummaryReport? _summary;

    public TaxSummaryPage(FinLedgerDbContext db, ReportingService reporting)
    {
        InitializeComponent();
        _db = db;
        _reporting = reporting;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            _periods = await _db.FiscalPeriods.OrderBy(p => p.StartDate).ToListAsync();
            PeriodPicker.ItemsSource = _periods.Select(p => p.PeriodName).ToList();
            var idx = FiscalPeriodSelection.CurrentIndex(_periods);
            PeriodPicker.SelectedIndex = idx >= 0 ? idx : (_periods.Count > 0 ? _periods.Count - 1 : -1);
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load periods: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnLoadClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        if (PeriodPicker.SelectedIndex < 0 || _periods.Count == 0)
        {
            ErrorLabel.Text = "Please select a fiscal period.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            _summary = await _reporting.GetTaxSummaryAsync(
                _periods[PeriodPicker.SelectedIndex].PeriodID);

            OutputVatLabel.Text = $"Output VAT (Sales): {_summary.OutputVAT:N2}";
            InputVatLabel.Text = $"Input VAT (Purchases): {_summary.InputVAT:N2}";
            NetVatLabel.Text = _summary.NetVATPayable >= 0
                ? $"Net VAT Payable: {_summary.NetVATPayable:N2}"
                : $"Excess Input VAT Credit: {_summary.NetVATPayable:N2}";

            var lines = _summary.WithholdingByCode
                .Select(kv => $"{kv.Key}: {kv.Value:N2}")
                .ToList();
            WithholdingList.ItemsSource = lines.Count > 0
                ? lines
                : new List<string> { "(none)" };
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load tax summary: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnExportClicked(object sender, EventArgs e)
    {
        if (_summary is null)
        {
            await DisplayAlert("Export", "Load the tax summary before exporting.", "OK");
            return;
        }

        try
        {
            var headers = new[]
            {
                "Period", "OutputVAT", "InputVAT", "NetVATPayable",
                "WithholdingCode", "WithholdingAmount"
            };

            var rows = new List<IReadOnlyList<object?>>();
            if (_summary.WithholdingByCode.Count == 0)
            {
                rows.Add(new object?[]
                {
                    _summary.PeriodName, _summary.OutputVAT, _summary.InputVAT,
                    _summary.NetVATPayable, "", 0m
                });
            }
            else
            {
                foreach (var kv in _summary.WithholdingByCode)
                {
                    rows.Add(new object?[]
                    {
                        _summary.PeriodName, _summary.OutputVAT, _summary.InputVAT,
                        _summary.NetVATPayable, kv.Key, kv.Value
                    });
                }
            }

            var safePeriod = string.Concat(_summary.PeriodName.Select(c =>
                char.IsLetterOrDigit(c) ? c : '_'));
            await ReportExportHelper.ExportCsvAsync(
                $"Tax_Summary_{safePeriod}",
                headers,
                rows,
                $"Tax Summary {_summary.PeriodName}");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export failed", ex.Message, "OK");
        }
    }
}
