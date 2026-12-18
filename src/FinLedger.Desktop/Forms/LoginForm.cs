using System.Drawing;
using System.Windows.Forms;
using FinLedger.Application.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;

namespace FinLedger.Desktop.Forms;

public class LoginForm : Form
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly ModernTextBox _txtUser;
    private readonly ModernTextBox _txtPass;
    private readonly ModernButton _btnShow;
    private readonly ModernButton _btnSignIn;
    private readonly Label _lblError = new() { UseMnemonic = false };
    private bool _showPw;

    public User? AuthenticatedUser { get; private set; }

    public LoginForm(Func<FinLedgerDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
        var pal = Theme.GetPalette(true);
        _txtUser = UiFactory.Input(pal, 356);
        _txtPass = UiFactory.Input(pal, 290);
        _btnSignIn = UiFactory.Button("Sign In", Theme.BrandNavy, Color.White, 356, 44);
        _btnShow = UiFactory.OutlineButton("Show", pal, 58, 36);

        Text = "FinLedger — System Access";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(960, 620);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = pal.Canvas;
        Font = Theme.UiFont(10f);

        BuildUi(pal);
        AcceptButton = _btnSignIn;
    }

    private void BuildUi(Palette pal)
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));

        var left = new RoundedPanel
        {
            Dock = DockStyle.Fill, Radius = 0, GradientStart = Theme.BrandNavy, GradientEnd = Theme.BrandNavyDeep,
            ShowDiagonalDecor = true, Padding = new Padding(48, 36, 48, 28)
        };
        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));

        var lblBadge = new Label { Text = "ENTERPRISE RESOURCE PLANNING", UseMnemonic = false, ForeColor = Theme.BrandLightBlue, BackColor = Color.Transparent, Font = Theme.UiFont(8.5f, true), AutoSize = true, Anchor = AnchorStyles.Left };

        var centerWrap = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        var logo = new LogoControl { Location = new Point(0, 48), Size = new Size(280, 176) };
        var lblTag = new Label
        {
            Text = "Double-entry general ledger, automated VAT & EWT compliance, and predictive cost intelligence in one corporate desktop workspace.",
            UseMnemonic = false, ForeColor = Color.FromArgb(228, 238, 250), BackColor = Color.Transparent,
            Font = Theme.UiFont(11f), Size = new Size(420, 74), Location = new Point(0, 246)
        };
        var lblPillars = new Label
        {
            Text = "• Atomic auto-posting & fiscal period lock controls\n• Output/Input VAT & EWT withholding automation\n• Quarter-over-quarter cost drivers & regression alerts",
            UseMnemonic = false, ForeColor = Color.FromArgb(185, 210, 235), BackColor = Color.Transparent,
            Font = Theme.UiFont(9.5f), Size = new Size(420, 82), Location = new Point(0, 330)
        };
        centerWrap.Controls.AddRange(new Control[] { logo, lblTag, lblPillars });

        var footerWrap = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        footerWrap.Paint += (_, e) => { using var pen = new Pen(Color.FromArgb(50, 157, 195, 230)); e.Graphics.DrawLine(pen, 0, 0, footerWrap.Width, 0); };
        var lblFooter = new Label
        {
            Text = "FinLedger ERP  •  Enterprise Accounting & Financial Management",
            UseMnemonic = false, ForeColor = Color.FromArgb(185, 205, 230), BackColor = Color.Transparent,
            Font = Theme.UiFont(8.5f), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft
        };
        footerWrap.Controls.Add(lblFooter);

        leftLayout.Controls.Add(lblBadge, 0, 0);
        leftLayout.Controls.Add(centerWrap, 0, 1);
        leftLayout.Controls.Add(footerWrap, 0, 2);
        left.Controls.Add(leftLayout);

        var rightHost = new Panel { Dock = DockStyle.Fill, BackColor = pal.Canvas };
        var card = UiFactory.Card(pal); card.Size = new Size(430, 410); card.CornerGlowColor = Theme.ElectricBlue;
        rightHost.Resize += (_, _) => card.Location = new Point((rightHost.Width - card.Width) / 2, (rightHost.Height - card.Height) / 2);

        var lblTitle = UiFactory.Label("System Access", pal, 20f, true); lblTitle.Location = new Point(36, 32);
        var lblSub = UiFactory.Label("Sign in with your authorized corporate account", pal, 9.5f, false, pal.TextSecondary); lblSub.Location = new Point(36, 72);

        _lblError.ForeColor = Color.FromArgb(252, 165, 165);
        _lblError.BackColor = Color.FromArgb(65, 24, 30);
        _lblError.Font = Theme.UiFont(9f);
        _lblError.Location = new Point(36, 106); _lblError.Size = new Size(356, 38);
        _lblError.TextAlign = ContentAlignment.MiddleLeft; _lblError.Padding = new Padding(10, 0, 10, 0); _lblError.Visible = false;

        _txtUser.Location = new Point(36, 174); _txtUser.PlaceholderText = "Enter username";
        _txtPass.Location = new Point(36, 246); _txtPass.UseSystemPasswordChar = true; _txtPass.PlaceholderText = "Enter password";
        _btnShow.Location = new Point(334, 246);
        _btnShow.Click += (_, _) => { _showPw = !_showPw; _txtPass.UseSystemPasswordChar = !_showPw; _btnShow.Text = _showPw ? "Hide" : "Show"; };

        _btnSignIn.Location = new Point(36, 314);
        _btnSignIn.Click += async (_, _) => await HandleSignInAsync();

        var lU = UiFactory.Label("USERNAME", pal, 8f, true, pal.TextSecondary); lU.Location = new Point(36, 152);
        var lP = UiFactory.Label("PASSWORD", pal, 8f, true, pal.TextSecondary); lP.Location = new Point(36, 224);
        card.Controls.AddRange(new Control[] { lblTitle, lblSub, _lblError, lU, _txtUser, lP, _txtPass, _btnShow, _btnSignIn });
        rightHost.Controls.Add(card);
        root.Controls.Add(left, 0, 0); root.Controls.Add(rightHost, 1, 0);
        Controls.Add(root);
    }

    private async Task HandleSignInAsync()
    {
        _lblError.Visible = false;
        if (string.IsNullOrWhiteSpace(_txtUser.Text) || string.IsNullOrWhiteSpace(_txtPass.Text))
        { _lblError.Text = "Please enter both username and password."; _lblError.Visible = true; return; }

        _btnSignIn.Enabled = false; _btnSignIn.Text = "Signing in...";
        try
        {
            await using var db = _dbFactory();
            AuthenticatedUser = await new AuthService(db).LoginAsync(_txtUser.Text, _txtPass.Text);
            DialogResult = DialogResult.OK; Close();
        }
        catch (DomainException ex) { _lblError.Text = ex.Message; _lblError.Visible = true; }
        catch (Exception ex) { _lblError.Text = "Database connection error: " + ex.Message; _lblError.Visible = true; }
        finally { _btnSignIn.Enabled = true; _btnSignIn.Text = "Sign In"; }
    }
}
