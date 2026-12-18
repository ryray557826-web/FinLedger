using System.Drawing;
using System.Windows.Forms;
using FinLedger.Application.Services;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Screens;

/// <summary>
/// Sales &amp; CRM pipeline for the licensed commercial module. Every deal or
/// quotation is a persisted <see cref="SalesDeal"/>; a Won deal converts to a
/// Draft Accounts Receivable invoice (INV-YYYY-NNNN) in one click and then
/// follows the normal review/post workflow.
/// </summary>
public class CrmPipelineView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;
    private readonly ModernTextBox _txtSearch;
    private readonly ModernSelect _cmbStage;
    private readonly Label _lblPipelineValue = new() { UseMnemonic = false };
    private readonly Label _lblWeightedValue = new() { UseMnemonic = false };
    private readonly Label _lblOpenDeals = new() { UseMnemonic = false };
    private readonly Label _lblWonDeals = new() { UseMnemonic = false };
    private List<SalesDeal> _deals = new();

    private static readonly string[] StageNames =
        { "All Stages", "Lead", "Qualified", "Proposal", "Won", "Lost" };

    public CrmPipelineView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill;
        BackColor = p.Canvas;
        AutoScroll = true;
        Padding = new Padding(0, 0, 0, 0);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 128f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, Spacing.ActionBar));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // KPI header -------------------------------------------------------
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        kpiRow.Controls.Add(KpiCard(VectorIconKind.Target, "PIPELINE VALUE", _lblPipelineValue, "Open opportunities", Theme.ElectricBlue), 0, 0);
        kpiRow.Controls.Add(KpiCard(VectorIconKind.TrendUp, "WEIGHTED PIPELINE", _lblWeightedValue, "Probability adjusted", Theme.ElectricViolet), 1, 0);
        kpiRow.Controls.Add(KpiCard(VectorIconKind.Receipt, "OPEN DEALS / QUOTES", _lblOpenDeals, "Lead → Proposal", Theme.StatusWarning), 2, 0);
        kpiRow.Controls.Add(KpiCard(VectorIconKind.Check, "WON / CONVERTED", _lblWonDeals, "Ready to invoice", Theme.StatusSuccess), 3, 0);
        root.Controls.Add(kpiRow, 0, 0);

        // Filter + action bar ---------------------------------------------
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 8),
            Margin = new Padding(0, 0, 0, Spacing.Gap)
        };

        _txtSearch = UiFactory.Input(p, 280);
        _txtSearch.PlaceholderText = "Search deal, customer or invoice...";
        _txtSearch.Margin = new Padding(0, 0, Spacing.Gap, 0);
        _txtSearch.TextChanged += (_, _) => ApplyFilter();

        _cmbStage = UiFactory.Combo(p, 170);
        foreach (var s in StageNames) _cmbStage.Items.Add(s);
        _cmbStage.SelectedIndex = 0;
        _cmbStage.Margin = new Padding(0, 0, Spacing.Gap, 0);
        _cmbStage.SelectedIndexChanged += (_, _) => ApplyFilter();

        var btnNew = UiFactory.Button("+ New Deal / Quote", Theme.BrandNavy, Color.White, 176, 36);
        btnNew.Margin = new Padding(0, 0, Spacing.ButtonGap, 0);
        var btnStage = UiFactory.OutlineButton("Change Stage", p, 142, 36);
        btnStage.IconKind = VectorIconKind.Edit;
        btnStage.Margin = new Padding(0, 0, Spacing.ButtonGap, 0);
        var btnConvert = UiFactory.Button("Convert to Invoice", Theme.StatusSuccess, Color.Black, 170, 36);
        btnConvert.Margin = Padding.Empty;

        btnNew.Click += async (_, _) => await NewDealDialogAsync();
        btnStage.Click += async (_, _) => await ChangeStageAsync();
        btnConvert.Click += async (_, _) => await ConvertSelectedAsync();

        bar.Controls.AddRange(new Control[] { _txtSearch, _cmbStage, btnNew, btnStage, btnConvert });
        root.Controls.Add(bar, 0, 1);

        // Deals grid ------------------------------------------------------
        _grid = UiFactory.Grid(p);
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 48;
        _grid.Columns.Add("No", "Deal #");
        _grid.Columns.Add("Cust", "Customer");
        _grid.Columns.Add("Title", "Opportunity / Quotation");
        _grid.Columns.Add("Stage", "Stage");
        _grid.Columns.Add("Amt", "Expected Amount"); _grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Prob", "Win %"); _grid.Columns[6].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Close", "Est. Close");
        _grid.Columns.Add("Inv", "Invoice #");
        UiFactory.EnableStatusPills(_grid, _grid.Columns.Count - 5);
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await ChangeStageAsync(); };

        var card = UiFactory.WrapInTableCard(p, "Pipeline & Quotations", VectorIconKind.Users, null, _grid);
        card.Margin = Padding.Empty;
        root.Controls.Add(card, 0, 2);

        Controls.Add(root);
        Load += async (_, _) => await LoadAsync();
    }

    private RoundedPanel KpiCard(VectorIconKind icon, string caption, Label valueLabel, string note, Color tint)
    {
        var card = UiFactory.Card(_p);
        card.Dock = DockStyle.Fill;
        card.CornerGlowColor = tint;
        card.Margin = new Padding(0, 0, Spacing.Gap, Spacing.Gap);
        card.Controls.Add(new IconBadgeControl
        {
            Location = new Point(Spacing.Gap, 14),
            IconKind = icon,
            BadgeBg = Color.FromArgb(30, tint),
            SymbolColor = tint
        });

        var lblCaption = UiFactory.Label(caption, _p, 8f, true, _p.TextSecondary);
        lblCaption.Location = new Point(58, 18);
        valueLabel.Text = "—";
        valueLabel.AutoSize = true;
        valueLabel.ForeColor = _p.TextPrimary;
        valueLabel.BackColor = Color.Transparent;
        valueLabel.Font = Theme.UiFont(15f, true);
        valueLabel.Location = new Point(58, 40);
        var lblNote = UiFactory.Label(note, _p, 8.2f, false, _p.TextMuted);
        lblNote.Location = new Point(58, 78);

        card.Controls.AddRange(new Control[] { lblCaption, valueLabel, lblNote });
        return card;
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var svc = new SalesCrmService(db, new ReceivablesPayablesService(db, new PostingService(db)));
        _deals = await svc.GetDealsAsync();

        var open = _deals.Where(d => d.Stage is DealStage.Lead or DealStage.Qualified or DealStage.Proposal).ToList();
        _lblPipelineValue.Text = $"₱{open.Sum(d => d.ExpectedAmount):N0}";
        _lblWeightedValue.Text = $"₱{open.Sum(d => d.ExpectedAmount * d.WinProbability / 100m):N0}";
        _lblOpenDeals.Text = open.Count.ToString();
        _lblWonDeals.Text = _deals.Count(d => d.Stage == DealStage.Won || d.ConvertedInvoiceID is not null).ToString();

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_grid is null || _grid.IsDisposed) return;
        var query = _deals.AsEnumerable();
        var stage = _cmbStage.SelectedItem?.ToString();
        if (!string.IsNullOrWhiteSpace(stage) && stage != "All Stages" && Enum.TryParse<DealStage>(stage, out var parsed))
            query = query.Where(d => d.Stage == parsed);

        var term = _txtSearch.Text.Trim();
        if (term.Length > 0)
            query = query.Where(d =>
                d.DealNumber.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || d.Customer.CustomerName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (d.ConvertedInvoice?.InvoiceNumber.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));

        _grid.Rows.Clear();
        foreach (var d in query)
        {
            _grid.Rows.Add(
                d.DealID, d.DealNumber, d.Customer.CustomerName, d.Title, d.Stage.ToString(),
                d.ExpectedAmount.ToString("N2"), $"{d.WinProbability}%",
                d.EstimatedCloseDate.ToString("yyyy-MM-dd"),
                d.ConvertedInvoice?.InvoiceNumber ?? "—");
        }
    }

    private async Task NewDealDialogAsync()
    {
        await using var db = _dbFactory();
        var custs = await db.Customers
            .Where(c => c.Status == RecordStatus.Active)
            .OrderBy(c => c.CustomerName)
            .ToListAsync();
        if (custs.Count == 0)
        {
            UiFactory.Error("Create at least one active customer before adding a deal.");
            return;
        }

        var mp = Theme.GetPalette(true);
        var (dlg, body) = UiFactory.CreateModal(
            "New Deal / Quotation", 692, 440, mp, VectorIconKind.Target, Spacing.ModalMargin);

        const int leftX = 0, rightX = 316, fieldW = 308;
        int y1 = 0, y2 = 70, y3 = 140, yNotes = 210;

        var lblCustomer = UiFactory.Label("Customer", mp, 9f, false, mp.TextSecondary);
        lblCustomer.Location = new Point(leftX, y1);
        var cmbCustomer = UiFactory.Combo(mp, fieldW);
        foreach (var c in custs) cmbCustomer.Items.Add($"{c.CustomerCode} - {c.CustomerName}");
        cmbCustomer.SelectedIndex = 0;
        cmbCustomer.Location = new Point(leftX, y1 + 22);

        var lblTitle = UiFactory.Label("Deal / Quote Title", mp, 9f, false, mp.TextSecondary);
        lblTitle.Location = new Point(leftX, y2);
        var txtTitle = UiFactory.Input(mp, fieldW);
        txtTitle.PlaceholderText = "e.g. Q3 ERP implementation quote";
        txtTitle.Location = new Point(leftX, y2 + 22);

        var lblStage = UiFactory.Label("Pipeline Stage", mp, 9f, false, mp.TextSecondary);
        lblStage.Location = new Point(leftX, y3);
        var cmbStage = UiFactory.Combo(mp, fieldW);
        foreach (var s in new[] { DealStage.Lead, DealStage.Qualified, DealStage.Proposal, DealStage.Won })
            cmbStage.Items.Add(s.ToString());
        cmbStage.SelectedIndex = 1;
        cmbStage.Location = new Point(leftX, y3 + 22);

        var lblAmount = UiFactory.Label("Expected Amount (₱)", mp, 9f, false, mp.TextSecondary);
        lblAmount.Location = new Point(rightX, y1);
        var numAmount = UiFactory.NumberInput(mp, fieldW);
        numAmount.Location = new Point(rightX, y1 + 22);

        var lblProb = UiFactory.Label("Win Probability (%)", mp, 9f, false, mp.TextSecondary);
        lblProb.Location = new Point(rightX, y2);
        var numProb = UiFactory.NumberInput(mp, fieldW);
        numProb.Maximum = 100m;
        numProb.DecimalPlaces = 0;
        numProb.Value = 50m;
        numProb.Location = new Point(rightX, y2 + 22);

        var lblClose = UiFactory.Label("Estimated Close Date", mp, 9f, false, mp.TextSecondary);
        lblClose.Location = new Point(rightX, y3);
        var dtClose = UiFactory.DateInput(mp, fieldW);
        dtClose.Value = DateTime.Today.AddDays(30);
        dtClose.Location = new Point(rightX, y3 + 22);

        var lblNotes = UiFactory.Label("Notes", mp, 9f, false, mp.TextSecondary);
        lblNotes.Location = new Point(leftX, yNotes);
        var txtNotes = UiFactory.Input(mp, 624);
        txtNotes.PlaceholderText = "Optional scope, references or quotation terms";
        txtNotes.Location = new Point(leftX, yNotes + 22);

        var btnCancel = UiFactory.OutlineButton("Cancel", mp, 108, 36);
        btnCancel.Location = new Point(388, 302);
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        var btnSave = UiFactory.Button("Save Deal", Theme.BrandNavy, Color.White, 130, 36);
        btnSave.Location = new Point(506, 302);

        btnSave.Click += async (_, _) =>
        {
            try
            {
                var idx = Math.Max(0, cmbCustomer.SelectedIndex);
                var stage = Enum.TryParse<DealStage>(cmbStage.SelectedItem?.ToString(), out var st)
                    ? st : DealStage.Lead;
                var svc = new SalesCrmService(db, new ReceivablesPayablesService(db, new PostingService(db)));
                await svc.CreateDealAsync(
                    custs[idx].CustomerID, txtTitle.Text, numAmount.Value,
                    (int)numProb.Value, DateOnly.FromDateTime(dtClose.Value), stage,
                    _actor.UserID, txtNotes.Text);
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (DbUpdateException ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
            }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while saving the deal. Please try again.");
            }
        };

        body.Controls.AddRange(new Control[]
        {
            lblCustomer, cmbCustomer, lblTitle, txtTitle, lblStage, cmbStage,
            lblAmount, numAmount, lblProb, numProb, lblClose, dtClose,
            lblNotes, txtNotes, btnCancel, btnSave
        });

        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task ChangeStageAsync()
    {
        if (_grid.SelectedRows.Count == 0)
        {
            UiFactory.Error("Select a deal or quotation to move through the pipeline.");
            return;
        }

        var dealId = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        var deal = _deals.FirstOrDefault(d => d.DealID == dealId);
        if (deal is null) { await LoadAsync(); return; }

        if (deal.ConvertedInvoiceID is not null)
        {
            UiFactory.Info(
                $"Deal {deal.DealNumber} has already been converted to invoice " +
                $"{deal.ConvertedInvoice?.InvoiceNumber}.\n\n" +
                "It now belongs to Accounts Receivable and must stay Won. " +
                "Correct or reverse the invoice from Invoices (AR) instead.");
            return;
        }

        var mp = Theme.GetPalette(true);
        var (dlg, body) = UiFactory.CreateModal(
            $"Change Stage: {deal.DealNumber}", 452, 404, mp, VectorIconKind.Target, Spacing.ModalMargin);

        var lblDeal = UiFactory.Label(
            $"{deal.Customer.CustomerName}  •  {deal.Title}", mp, 9f, true, mp.TextSecondary);
        lblDeal.AutoSize = false; lblDeal.AutoEllipsis = true;
        lblDeal.Size = new Size(404, 22); lblDeal.Location = new Point(0, 0);

        var lblStage = UiFactory.Label("Pipeline Stage", mp, 9f, false, mp.TextSecondary);
        lblStage.Location = new Point(0, 32);
        var cmbStage = UiFactory.Combo(mp, 404);
        foreach (var s in new[] { DealStage.Lead, DealStage.Qualified, DealStage.Proposal, DealStage.Won, DealStage.Lost })
            cmbStage.Items.Add(s.ToString());
        cmbStage.SelectedItem = deal.Stage.ToString();
        cmbStage.Location = new Point(0, 54);

        var lblProb = UiFactory.Label("Win Probability (%)", mp, 9f, false, mp.TextSecondary);
        lblProb.Location = new Point(0, 104);
        var numProb = UiFactory.NumberInput(mp, 404);
        numProb.Maximum = 100m;
        numProb.DecimalPlaces = 0;
        numProb.Value = deal.WinProbability;
        numProb.Location = new Point(0, 126);

        var lblNotes = UiFactory.Label("Stage Notes (optional)", mp, 9f, false, mp.TextSecondary);
        lblNotes.Location = new Point(0, 176);
        var txtNotes = UiFactory.Input(mp, 404);
        txtNotes.Text = deal.Notes ?? "";
        txtNotes.PlaceholderText = "e.g. Proposal sent, awaiting procurement sign-off";
        txtNotes.Location = new Point(0, 198);

        var btnCancel = UiFactory.OutlineButton("Cancel", mp, 108, 36);
        btnCancel.Location = new Point(172, 254);
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        var btnSave = UiFactory.Button("Save Stage", Theme.ElectricBlue, Color.White, 130, 36);
        btnSave.Location = new Point(288, 254);

        btnSave.Click += async (_, _) =>
        {
            try
            {
                var stage = Enum.Parse<DealStage>(cmbStage.SelectedItem!.ToString()!);
                var target = stage;
                var prob = (int)numProb.Value;
                var notes = txtNotes.Text;

                await using var db = _dbFactory();
                var realSvc = new SalesCrmService(db, new ReceivablesPayablesService(db, new PostingService(db)));
                await realSvc.UpdateDealStageAsync(dealId, target, prob, notes, _actor.UserID);

                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error($"Could not change the deal stage.\n\n{ex.Message}", "Stage Change Failed");
            }
        };

        body.Controls.AddRange(new Control[] { lblDeal, lblStage, cmbStage, lblProb, numProb, lblNotes, txtNotes, btnCancel, btnSave });

        if (dlg.ShowDialog() == DialogResult.OK)
        {
            await LoadAsync();
            UiFactory.Info($"{deal.DealNumber} moved to {cmbStage.SelectedItem}.");
        }
    }

    private async Task ConvertSelectedAsync()
    {
        if (_grid.SelectedRows.Count == 0)
        {
            UiFactory.Error("Select a Won deal or quotation to convert.");
            return;
        }

        var dealId = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        var deal = _deals.FirstOrDefault(d => d.DealID == dealId);
        if (deal is null) return;
        if (deal.ConvertedInvoiceID is not null)
        {
            UiFactory.Error($"Deal {deal.DealNumber} has already been converted to an invoice.");
            return;
        }
        if (deal.Stage != DealStage.Won)
        {
            UiFactory.Error("Only Won deals or quotations can be converted to an invoice.");
            return;
        }
        if (!UiFactory.Confirm("Convert to Invoice",
            $"Create a Draft AR invoice for {deal.Customer.CustomerName} worth ₱{deal.ExpectedAmount:N2}?"))
            return;

        try
        {
            await using var db = _dbFactory();
            var svc = new SalesCrmService(db, new ReceivablesPayablesService(db, new PostingService(db)));
            var invoice = await svc.ConvertDealToInvoiceAsync(dealId, _actor.UserID);
            UiFactory.Info($"Invoice {invoice.InvoiceNumber} created as a Draft. Review and post it from Invoices (AR).");
            await LoadAsync();
        }
        catch (DomainException ex) { UiFactory.Error(ex.Message); }
        catch (DbUpdateException ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
        }
        catch (Exception ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error("An unexpected error occurred while converting the deal. Please try again.");
        }
    }
}
