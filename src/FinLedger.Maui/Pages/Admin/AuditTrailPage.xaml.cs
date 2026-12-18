using System.Text.Json;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class AuditTrailPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private AuditActionType?[] _actions = Array.Empty<AuditActionType?>();
    private AuditLog? _selected;
    private List<AuditLog> _currentLogs = new();

    public AuditTrailPage(FinLedgerDbContext db, AppSession session)
    {
        InitializeComponent();
        _db = db;
        _session = session;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        EnsureActionPicker();
        await LoadAsync();
    }

    private bool CanView =>
        _session.CurrentUser is { Status: RecordStatus.Active } user
        && (user.Role == UserRole.SuperAdmin || user.Role == UserRole.Auditor);

    private void EnsureActionPicker()
    {
        if (ActionPicker.ItemsSource is not null)
            return;

        var actions = new List<AuditActionType?> { null };
        actions.AddRange(Enum.GetValues<AuditActionType>().Select(a => (AuditActionType?)a));
        _actions = actions.ToArray();

        var names = new List<string> { "All Actions" };
        names.AddRange(Enum.GetNames<AuditActionType>());
        ActionPicker.ItemsSource = names;
        ActionPicker.SelectedIndex = 0;
    }

    private async Task LoadAsync()
    {
        if (!CanView)
        {
            AuditList.ItemsSource = null;
            _currentLogs = new List<AuditLog>();
            StatusLabel.Text = "Access denied. Only an active SuperAdmin or Auditor can view the audit trail.";
            OldValuesLabel.Text = "(None)";
            NewValuesLabel.Text = "(None)";
            return;
        }

        try
        {
            var search = (SearchEntry.Text ?? string.Empty).Trim().ToLowerInvariant();
            var actionIndex = ActionPicker.SelectedIndex;
            AuditActionType? action = actionIndex > 0 && actionIndex < _actions.Length
                ? _actions[actionIndex]
                : null;

            var query = _db.AuditLogs
                .Include(a => a.User)
                .AsQueryable();

            if (action.HasValue)
                query = query.Where(a => a.ActionType == action.Value);

            if (search.Length > 0)
            {
                query = query.Where(a =>
                    a.EntityName.ToLower().Contains(search)
                    || a.EntityID.ToLower().Contains(search)
                    || a.User.UserName.ToLower().Contains(search)
                    || a.User.FullName.ToLower().Contains(search));
            }

            var logs = await query
                .OrderByDescending(a => a.LogID)
                .Take(500)
                .ToListAsync();

            _currentLogs = logs;
            AuditList.ItemsSource = logs
                .Select(l => new AuditListItem(l))
                .ToList();

            _selected = null;
            OldValuesLabel.Text = "(Select an entry)";
            NewValuesLabel.Text = "(Select an entry)";
            StatusLabel.Text = $"{logs.Count} entr{(logs.Count == 1 ? "y" : "ies")} shown (most recent first)";
        }
        catch (Exception ex)
        {
            AuditList.ItemsSource = null;
            StatusLabel.Text = string.Empty;
            await DisplayAlert("Error", $"Failed to load audit trail: {ex.Message}", "OK");
        }
    }

    private async void OnFilterClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnExportClicked(object sender, EventArgs e)
    {
        if (!CanView)
        {
            await DisplayAlert(
                "Access denied",
                "Only an active SuperAdmin or Auditor can export the audit trail.",
                "OK");
            return;
        }

        if (_currentLogs.Count == 0)
        {
            await DisplayAlert("Export", "There are no audit entries to export.", "OK");
            return;
        }

        try
        {
            var headers = new[]
            {
                "LogID", "DateRecordedUtc", "UserName", "EntityName",
                "EntityID", "ActionType", "OldValues", "NewValues"
            };
            var rows = _currentLogs.Select(l => (IReadOnlyList<object?>)new object?[]
            {
                l.LogID,
                l.DateRecorded.ToString("yyyy-MM-dd HH:mm:ss"),
                l.User?.UserName ?? "",
                l.EntityName,
                l.EntityID,
                l.ActionType.ToString(),
                l.OldValues ?? "",
                l.NewValues ?? ""
            });

            await ReportExportHelper.ExportCsvAsync(
                $"Audit_Trail_{DateTime.UtcNow:yyyyMMdd_HHmmss}",
                headers,
                rows,
                "FinLedger Audit Trail");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export failed", ex.Message, "OK");
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = (e.CurrentSelection.FirstOrDefault() as AuditListItem)?.Log;
        OldValuesLabel.Text = PrettyJson(_selected?.OldValues);
        NewValuesLabel.Text = PrettyJson(_selected?.NewValues);
    }

    private static string PrettyJson(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "(None)";

        try
        {
            using var doc = JsonDocument.Parse(raw);
            return JsonSerializer.Serialize(
                doc.RootElement,
                new JsonSerializerOptions { WriteIndented = true });
        }
        catch
        {
            return raw;
        }
    }
}

public sealed class AuditListItem
{
    public AuditListItem(AuditLog log) => Log = log;

    public AuditLog Log { get; }
    public string Summary =>
        $"{Log.DateRecorded:yyyy-MM-dd HH:mm:ss} UTC \u2022 {Log.ActionType} \u2022 {Log.User?.UserName ?? "?"}";
    public string EntityName => Log.EntityName;
    public string EntityID => $"Record: {Log.EntityID}";
}
