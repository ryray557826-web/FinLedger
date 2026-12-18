using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Windows.Forms;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Forms;

public static class ProfileModal
{
    public static void Show(User user, Func<FinLedgerDbContext> dbFactory, Palette p, Action? onUpdated = null)
    {
        var (dlg, body) = UiFactory.CreateModal("My Profile & Display Settings", 510, 660, p, VectorIconKind.Users);
        body.AutoScroll = true;

        List<Department> depts;
        User dbUserSnap;
        using (var db = dbFactory())
        {
            depts = db.Departments.Where(d => d.Status == RecordStatus.Active).OrderBy(d => d.DepartmentName).ToList();
            dbUserSnap = db.Users.Include(u => u.Department).First(u => u.UserID == user.UserID);
        }

        var infoCard = UiFactory.Card(p);
        infoCard.Location = new Point(0, 4); infoCard.Size = new Size(456, 96); infoCard.CornerGlowColor = Theme.GetRoleAccent(user.Role);
        var av = new Panel { Size = new Size(48, 48), Location = new Point(16, 22), BackColor = Color.Transparent };
        av.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var br = new LinearGradientBrush(new Rectangle(0, 0, 48, 48), Theme.GetRoleAccent(user.Role), Theme.ElectricBlue, 45f);
            e.Graphics.FillEllipse(br, 0, 0, 47, 47);
            var ini = string.Concat(dbUserSnap.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(x => x[0])).ToUpper();
            using var f = Theme.UiFont(12.5f, true);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            e.Graphics.DrawString(ini, f, Brushes.White, new RectangleF(0, 0, 48, 48), sf);
        };
        var employeeId = Theme.FormatEmployeeId(dbUserSnap.UserID);
        var lName = UiFactory.Label(dbUserSnap.FullName, p, 12f, true); lName.Location = new Point(78, 14);
        var lRole = UiFactory.Label($"{Theme.GetRoleDisplayName(dbUserSnap.Role)}  •  @{dbUserSnap.UserName}", p, 8.8f, true, Theme.GetRoleAccent(user.Role)); lRole.Location = new Point(78, 38);
        var lLogin = UiFactory.Label($"{employeeId}  •  Last login: {(dbUserSnap.LastLoginAt?.ToLocalTime().ToString("MMM dd, yyyy HH:mm") ?? "Active session")}", p, 8f, false, p.TextMuted); lLogin.Location = new Point(78, 62);
        infoCard.Controls.AddRange(new Control[] { av, lName, lRole, lLogin });

        var txtFull = UiFactory.Input(p, 454); txtFull.Location = new Point(2, 134); txtFull.Text = dbUserSnap.FullName;
        var txtEmail = UiFactory.Input(p, 454); txtEmail.Location = new Point(2, 196); txtEmail.Text = dbUserSnap.Email;

        var cmbDept = UiFactory.Combo(p, 220); cmbDept.Location = new Point(2, 258);
        cmbDept.Items.Add("(Unassigned)"); foreach (var d in depts) cmbDept.Items.Add(d.DepartmentName);
        cmbDept.SelectedIndex = dbUserSnap.DepartmentID is int did ? Math.Max(0, depts.FindIndex(d => d.DepartmentID == did) + 1) : 0;

        var cmbTheme = UiFactory.Combo(p, 110); cmbTheme.Location = new Point(230, 258);
        cmbTheme.Items.AddRange(new[] { "Dark", "Light" });
        cmbTheme.SelectedItem = dbUserSnap.ThemePreference == "light" ? "Light" : "Dark";

        var cmbFont = UiFactory.Combo(p, 108); cmbFont.Location = new Point(348, 258);
        cmbFont.Items.AddRange(new[] { "Standard (100%)", "Comfortable (115%)", "Large (125%)", "Extra Large (138%)", "Presentation (150%)" });
        cmbFont.SelectedIndex = Theme.FontScale >= 1.44f ? 4 : Theme.FontScale >= 1.31f ? 3 : Theme.FontScale >= 1.20f ? 2 : Theme.FontScale >= 1.10f ? 1 : 0;

        var txtCur = UiFactory.Input(p, 454); txtCur.Location = new Point(2, 336); txtCur.UseSystemPasswordChar = true; txtCur.PlaceholderText = "Required only if changing password";
        var txtNew = UiFactory.Input(p, 222); txtNew.Location = new Point(2, 398); txtNew.UseSystemPasswordChar = true; txtNew.PlaceholderText = "New password (min 6)";
        var txtConf = UiFactory.Input(p, 222); txtConf.Location = new Point(234, 398); txtConf.UseSystemPasswordChar = true; txtConf.PlaceholderText = "Confirm new password";

        var btnClose = UiFactory.OutlineButton("Cancel", p, 100, 38); btnClose.Location = new Point(214, 468); btnClose.Click += (_, _) => dlg.Close();
        var btnSave = UiFactory.Button("Save Settings", Theme.ElectricBlue, Color.White, 134, 38); btnSave.Location = new Point(322, 468);

        if (user.Role == UserRole.Auditor)
        {
            txtFull.ReadOnly = true; txtEmail.ReadOnly = true;
            var ro = UiFactory.Label("Auditor account fields are read-only (Theme/Font still adjustable).", p, 8f, true, Theme.StatusWarning); ro.Location = new Point(2, 442);
            body.Controls.Add(ro);
        }

        btnSave.Click += async (_, _) =>
        {
            var previousScale = Theme.FontScale;
            var newScale = cmbFont.SelectedIndex switch
            {
                1 => 1.15f,
                2 => 1.25f,
                3 => 1.38f,
                4 => 1.50f,
                _ => 1.0f
            };
            Theme.FontScale = newScale;
            Theme.ApplyFontScale(previousScale, newScale);

            if (user.Role == UserRole.Auditor)
            {
                user.ThemePreference = (cmbTheme.SelectedItem?.ToString() ?? "Dark").ToLowerInvariant();
                onUpdated?.Invoke(); dlg.Close(); return;
            }

            if (string.IsNullOrWhiteSpace(txtFull.Text) || string.IsNullOrWhiteSpace(txtEmail.Text))
            { UiFactory.Error("Full Name and Email are required."); return; }

            bool changingPw = !string.IsNullOrWhiteSpace(txtNew.Text) || !string.IsNullOrWhiteSpace(txtConf.Text);
            if (changingPw && (txtNew.Text.Length < 6 || txtNew.Text != txtConf.Text))
            { UiFactory.Error("New passwords must match and be at least 6 characters."); return; }

            await using var db = dbFactory();
            var dbUser = await db.Users.FirstAsync(u => u.UserID == user.UserID);
            if (changingPw && !BCrypt.Net.BCrypt.Verify(txtCur.Text, dbUser.PasswordHash))
            { UiFactory.Error("Current password is incorrect."); return; }

            var oldSnap = JsonSerializer.Serialize(new { dbUser.FullName, dbUser.Email, dbUser.DepartmentID, dbUser.ThemePreference });
            dbUser.FullName = txtFull.Text.Trim(); dbUser.Email = txtEmail.Text.Trim();
            dbUser.DepartmentID = cmbDept.SelectedIndex > 0 ? depts[cmbDept.SelectedIndex - 1].DepartmentID : null;
            dbUser.ThemePreference = (cmbTheme.SelectedItem?.ToString() ?? "Dark").ToLowerInvariant();
            if (changingPw) dbUser.PasswordHash = BCrypt.Net.BCrypt.HashPassword(txtNew.Text);

            db.AuditLogs.Add(new AuditLog
            {
                EntityName = "USERS", EntityID = user.UserID.ToString(), ActionType = AuditActionType.Update, UserID = user.UserID,
                OldValues = oldSnap, NewValues = JsonSerializer.Serialize(new { dbUser.FullName, dbUser.Email, dbUser.DepartmentID, dbUser.ThemePreference, PasswordChanged = changingPw })
            });
            await db.SaveChangesAsync();

            user.FullName = dbUser.FullName; user.Email = dbUser.Email;
            user.DepartmentID = dbUser.DepartmentID; user.ThemePreference = dbUser.ThemePreference;

            UiFactory.Info("Profile and display settings saved.");
            onUpdated?.Invoke();
            dlg.Close();
        };

        body.Controls.AddRange(new Control[] {
            infoCard,
            Pos(UiFactory.Label("Full Name", p, 8.5f, false, p.TextSecondary), 2, 114), txtFull,
            Pos(UiFactory.Label("Email Address", p, 8.5f, false, p.TextSecondary), 2, 176), txtEmail,
            Pos(UiFactory.Label("Department", p, 8.5f, false, p.TextSecondary), 2, 238), cmbDept,
            Pos(UiFactory.Label("Theme", p, 8.5f, false, p.TextSecondary), 230, 238), cmbTheme,
            Pos(UiFactory.Label("Text Size", p, 8.5f, false, p.TextSecondary), 348, 238), cmbFont,
            Pos(UiFactory.Label("Current Password (optional)", p, 8.5f, false, p.TextSecondary), 2, 316), txtCur,
            Pos(UiFactory.Label("New Password", p, 8.5f, false, p.TextSecondary), 2, 378), txtNew,
            Pos(UiFactory.Label("Confirm Password", p, 8.5f, false, p.TextSecondary), 234, 378), txtConf,
            btnClose, btnSave
        });
        dlg.ShowDialog();
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}

