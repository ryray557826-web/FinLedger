using System.Drawing;
using System.Windows.Forms;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Screens;

/// <summary>
/// Read-only alert centre used by SuperAdmin, Accountant and Auditor from the
/// header bell. FinanceManager and OfficeClerk keep their dedicated queues.
/// </summary>
public class NotificationsOverviewView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly DataGridView _grid;
    private readonly RoundedPanel _emptyState;

    public NotificationsOverviewView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory;
        _actor = actor;
        Dock = DockStyle.Fill;
        BackColor = p.Canvas;

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 52;
        _grid.Columns.Add("Date", "Date");
        _grid.Columns.Add("Rule", "Rule");
        _grid.Columns.Add("Severity", "Severity");
        _grid.Columns.Add("Message", "Alert Message");
        _grid.Columns.Add("Status", "Status");
        UiFactory.EnableStatusPills(_grid, 3, 5);

        _emptyState = UiFactory.EmptyStateCard(
            p,
            VectorIconKind.Check,
            $"There are zero active alerts for {Theme.GetRoleDisplayName(actor.Role)}.",
            "Smart Engine alerts are routed to the Finance Manager (budget, cost-surge and overrun alerts) " +
            "and the Office Clerk (expense-claim notifications).",
            Theme.StatusSuccess);

        Controls.Add(UiFactory.WrapInTableCard(
            p,
            "Notifications & Alerts Overview",
            VectorIconKind.Bell,
            null,
            _grid,
            _emptyState));

        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.SystemAlerts
            .Include(a => a.Rule)
            .Where(a => a.UserID == _actor.UserID)
            .OrderByDescending(a => a.AlertID)
            .ToListAsync();

        _grid.Rows.Clear();
        foreach (var a in list)
        {
            _grid.Rows.Add(
                a.AlertID,
                a.DateCreated.ToString("yyyy-MM-dd HH:mm"),
                a.Rule?.RuleCode ?? "-",
                a.Rule?.Severity.ToString() ?? "-",
                a.Message,
                string.Equals(a.IsDismissed, "Yes", StringComparison.OrdinalIgnoreCase) ? "Read" : "Unread");
        }

        bool hasAlerts = list.Count > 0;
        _grid.Visible = hasAlerts;
        _emptyState.Visible = !hasAlerts;
    }
}
