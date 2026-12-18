using System.Drawing;
using System.Windows.Forms;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;

namespace FinLedger.Desktop.UI;

/// <summary>
/// Shared "Flag Discrepancy" composer used by the auditor-facing journal,
/// invoice and bill screens. It raises a Warning SystemAlert to the Finance
/// Manager without giving the read-only Auditor any write authority.
/// </summary>
public static class DiscrepancyModal
{
    private static readonly string[] Categories =
    {
        "Unreconciled Bank Difference",
        "Vendor Price Discrepancy",
        "Unusual Account Balance"
    };

    public static async Task ShowAsync(
        Palette p,
        Func<FinLedgerDbContext> dbFactory,
        User actor,
        string source,
        string? reference = null)
    {
        var (dlg, body) = UiFactory.CreateModal("Flag Discrepancy for Finance Manager", 540, 430, p, VectorIconKind.Alert);
        var cmb = UiFactory.Combo(p, 480); cmb.Location = new Point(2, 38);
        cmb.Items.AddRange(Categories);
        cmb.SelectedIndex = 0;

        var host = new RoundedPanel
        {
            Location = new Point(2, 118),
            Size = new Size(480, 156),
            BackColor = p.Input,
            BorderColor = p.Border,
            Radius = 9,
            Padding = new Padding(10, 9, 10, 9)
        };
        var details = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = p.Input,
            ForeColor = p.TextPrimary,
            Font = Theme.UiFont(9.5f),
            Text = reference is null ? string.Empty : $"Reference: {reference}\r\n"
        };
        host.Controls.Add(details);

        var lblCategory = UiFactory.Label("Discrepancy Category", p, 8.5f, false, p.TextSecondary); lblCategory.Location = new Point(2, 18);
        var lblDetails = UiFactory.Label("Structured Details & Evidence", p, 8.5f, false, p.TextSecondary); lblDetails.Location = new Point(2, 98);

        var btnCancel = UiFactory.OutlineButton("Cancel", p, 100, 36); btnCancel.Location = new Point(172, 290); btnCancel.Click += (_, _) => dlg.Close();
        var btnFlag = UiFactory.Button("Send to Finance Manager", Theme.StatusWarning, Color.Black, 214, 36); btnFlag.Location = new Point(282, 290); btnFlag.IconKind = VectorIconKind.Alert;

        body.Controls.AddRange(new Control[] { lblCategory, cmb, lblDetails, host, btnCancel, btnFlag });

        btnFlag.Click += async (_, _) =>
        {
            var category = cmb.SelectedItem?.ToString() ?? Categories[0];
            var text = details.Text.Trim();
            if (string.IsNullOrWhiteSpace(text)) { UiFactory.Error("Enter the discrepancy details before sending."); return; }

            try
            {
                await using var db = dbFactory();
                var recipients = await new DiscrepancyService(db).FlagAsync(actor.UserID, source, category, text);
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
                UiFactory.Info($"Discrepancy flag sent to {recipients} Finance Manager(s) for review.");
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while sending the discrepancy flag. Please try again.");
            }
        };

        dlg.ShowDialog();
    }
}
