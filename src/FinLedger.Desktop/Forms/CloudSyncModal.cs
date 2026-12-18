using System.Drawing;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Infrastructure.Persistence;

namespace FinLedger.Desktop.Forms;

public static class CloudSyncModal
{
    public static void Show(User actor, Func<FinLedgerDbContext> dbFactory, Palette p)
    {
        var (dlg, body) = UiFactory.CreateModal("One-Way Cloud Push (Local -> MonsterASP)", 620, 540, p, VectorIconKind.Refresh);

        var cfgPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        var rootCfg = JsonNode.Parse(File.ReadAllText(cfgPath))!.AsObject();
        var cs = rootCfg["ConnectionStrings"]!.AsObject();
        string localConn = cs["Local"]?.GetValue<string>() ?? cs["DefaultConnection"]!.GetValue<string>()!;
        string cloudConn = CloudSecretStore.Read();

        var lblDesc = UiFactory.Label(
            "Local SQL Server (FinLedgerDB) is always the source of truth. This is a one-way push: new and changed local rows are copied to MonsterASP. Deletions and cloud-side edits are NOT pulled back. The connection string is stored encrypted with Windows DPAPI, not in appsettings.json.",
            p, 9f, false, p.TextSecondary);
        lblDesc.MaximumSize = new Size(566, 0); lblDesc.Location = new Point(2, 6);

        var lblConn = UiFactory.Label("MONSTERASP REMOTE ACCESS CONNECTION STRING (DPAPI-PROTECTED)", p, 8f, true, p.TextSecondary); lblConn.Location = new Point(2, 82);
        var txtCloud = UiFactory.Input(p, 566); txtCloud.Location = new Point(2, 102); txtCloud.Text = cloudConn;

        var lblStatus = UiFactory.Label("Status: Ready to test or push.", p, 9f, true, Theme.BrandLightBlue); lblStatus.Location = new Point(2, 152); lblStatus.MaximumSize = new Size(566, 0);

        var grid = UiFactory.Grid(p);
        grid.Location = new Point(2, 190); grid.Size = new Size(566, 210);
        grid.Columns.Add("Tbl", "Table");
        grid.Columns.Add("Ins", "Inserted (New)"); grid.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Upd", "Updated"); grid.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

        var btnSaveCfg = UiFactory.OutlineButton("Save Securely", p, 130, 36); btnSaveCfg.Location = new Point(2, 420);
        var btnTest = UiFactory.OutlineButton("Test Cloud", p, 120, 36); btnTest.Location = new Point(140, 420);
        var btnSync = UiFactory.Button("Push Local -> Cloud", Theme.ElectricBlue, Color.White, 190, 36); btnSync.Location = new Point(268, 420);
        var btnClose = UiFactory.OutlineButton("Close", p, 90, 36); btnClose.Location = new Point(466, 420);

        btnSaveCfg.Click += (_, _) =>
        {
            CloudSecretStore.Save(txtCloud.Text);
            lblStatus.Text = CloudSecretStore.HasStoredSecret
                ? $"Saved to encrypted store: {CloudSecretStore.StorePath}"
                : "Saved. Set FINLEDGER_CLOUD_CONN or paste a connection string.";
            lblStatus.ForeColor = Theme.StatusSuccess;
        };
        btnClose.Click += (_, _) => dlg.Close();

        btnTest.Click += async (_, _) =>
        {
            CloudSecretStore.Save(txtCloud.Text);
            btnTest.Enabled = false; lblStatus.Text = "Testing Local and MonsterASP connection..."; lblStatus.ForeColor = Theme.BrandLightBlue;
            var (ok, msg, lRows, cRows) = await CloudSyncService.TestCloudAsync(localConn, txtCloud.Text.Trim());
            lblStatus.Text = ok ? $"Connected | Local core rows: {lRows} | Cloud core rows: {cRows}" : $"Connection failed: {msg}";
            lblStatus.ForeColor = ok ? Theme.StatusSuccess : Theme.StatusDanger;
            btnTest.Enabled = true;
        };

        btnSync.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtCloud.Text)) { UiFactory.Error("Paste your actual MonsterASP Remote Access connection string first."); return; }
            CloudSecretStore.Save(txtCloud.Text);
            btnSync.Enabled = false; btnSync.Text = "Pushing...";
            lblStatus.Text = "Initializing Cloud schema and pushing records..."; lblStatus.ForeColor = Theme.BrandLightBlue;
            try
            {
                await using var db = dbFactory();
                var summary = await CloudSyncService.SyncLocalToCloudAsync(db, localConn, txtCloud.Text.Trim(), actor.UserID);
                grid.Rows.Clear();
                foreach (var t in summary.Tables.Where(x => x.Inserted > 0 || x.Updated > 0))
                    grid.Rows.Add(t.TableName, t.Inserted, t.Updated);
                lblStatus.Text = $"Push Complete | Inserted: {summary.TotalInserted} | Updated: {summary.TotalUpdated} ({summary.SyncedAtUtc.ToLocalTime():HH:mm:ss})";
                lblStatus.ForeColor = Theme.StatusSuccess;
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Sync error: " + ex.Message;
                lblStatus.ForeColor = Theme.StatusDanger;
            }
            finally { btnSync.Enabled = true; btnSync.Text = "Push Local -> Cloud"; }
        };

        body.Controls.AddRange(new Control[] { lblDesc, lblConn, txtCloud, lblStatus, grid, btnSaveCfg, btnTest, btnSync, btnClose });
        dlg.ShowDialog();
    }
}
