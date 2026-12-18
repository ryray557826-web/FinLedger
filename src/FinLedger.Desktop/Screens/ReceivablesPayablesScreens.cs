using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;
using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Screens;

public class CustomersView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public CustomersView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        var btnNew = UiFactory.Button("+ New Customer", Theme.BrandNavy, Color.White, 145);
        var btnEdit = UiFactory.OutlineButton("Edit Selected", p, 130);
        btnNew.Visible = _actor.Role != UserRole.Auditor;
        btnEdit.Visible = _actor.Role != UserRole.Auditor;
        bar.Controls.AddRange(new Control[] { btnNew, btnEdit });
        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 50;
        _grid.Columns.Add("Code", "Code");
        _grid.Columns.Add("Name", "Customer Name");
        _grid.Columns.Add("TIN", "Tax ID (TIN)");
        _grid.Columns.Add("Email", "Email");
        _grid.Columns.Add("Terms", "Terms (Days)");
        _grid.Columns.Add("Status", "Status"); UiFactory.EnableStatusPills(_grid, _grid.Columns.Count - 1);
        btnNew.Click += async (_, _) => await OpenDialogAsync(null);
        btnEdit.Click += async (_, _) => { if (_grid.SelectedRows.Count > 0) await OpenDialogAsync(Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value)); };
        Controls.Add(UiFactory.WrapInTableCard(p, "Registry & Operations", VectorIconKind.Receipt, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        _grid.Rows.Clear();
        foreach (var c in await db.Customers.OrderBy(x => x.CustomerCode).ToListAsync())
            _grid.Rows.Add(c.CustomerID, c.CustomerCode, c.CustomerName, c.TaxID ?? "-", c.Email ?? "-", c.PaymentTerms, c.Status.ToString());
    }

    private async Task OpenDialogAsync(int? id)
    {
        await using var db = _dbFactory();
        Customer? ex = null;
        if (id.HasValue)
        {
            ex = await db.Customers.FirstOrDefaultAsync(x => x.CustomerID == id.Value);
            if (ex == null) { UiFactory.Error("Customer not found."); return; }
        }
        var (dlg, body) = UiFactory.CreateModal(ex is null ? "New Customer" : "Edit Customer", 400 + 40, 390 + 45, _p, VectorIconKind.Receipt);
        var tC = UiFactory.Input(_p, 330); tC.Location = new Point(24, 38); tC.Text = ex?.CustomerCode ?? "";
        var tN = UiFactory.Input(_p, 330); tN.Location = new Point(24, 96); tN.Text = ex?.CustomerName ?? "";
        var tTin = UiFactory.Input(_p, 330); tTin.Location = new Point(24, 154); tTin.Text = ex?.TaxID ?? "";
        var tEm = UiFactory.Input(_p, 330); tEm.Location = new Point(24, 212); tEm.Text = ex?.Email ?? "";
        var numT = UiFactory.NumberInput(_p, 140); numT.Location = new Point(24, 270); numT.DecimalPlaces = 0; numT.Maximum = 365; numT.Value = ex?.PaymentTerms ?? 30;;
        var btn = UiFactory.Button("Save", Theme.BrandNavy, Color.White, 110); btn.Location = new Point(244, 304);
        body.Controls.AddRange(new Control[] {
            Pos(UiFactory.Label("Code", _p), 24, 18), tC, Pos(UiFactory.Label("Name", _p), 24, 76), tN,
            Pos(UiFactory.Label("TIN", _p), 24, 134), tTin, Pos(UiFactory.Label("Email", _p), 24, 192), tEm,
            Pos(UiFactory.Label("Payment Terms (Days)", _p), 24, 250), numT, btn
        });
        btn.Click += async (_, _) =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(tC.Text) || string.IsNullOrWhiteSpace(tN.Text)) { UiFactory.Error("Code and Name required."); return; }
                var customers = new CustomersService(db);
                if (ex is null)
                {
                    await customers.CreateAsync(
                        tC.Text, tN.Text, tEm.Text, tTin.Text, null, null,
                        (int)numT.Value, _actor.UserID);
                }
                else
                {
                    await customers.UpdateAsync(
                        ex.CustomerID, tC.Text, tN.Text, tEm.Text, tTin.Text,
                        ex.ContactNo, ex.Address, (int)numT.Value, _actor.UserID);
                }
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (DomainException ex2) { UiFactory.Error(ex2.Message); }
            catch (InvalidOperationException ex2) { UiFactory.Error(ex2.Message); }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex2)
            {
                DbErrorTranslator.LogError(ex2);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex2));
            }
            catch (Exception ex2)
            {
                DbErrorTranslator.LogError(ex2);
                UiFactory.Error("An unexpected error occurred while saving the customer. Please try again.");
            }
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}

public class VendorsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public VendorsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        var btnNew = UiFactory.Button("+ New Vendor", Theme.BrandNavy, Color.White, 145);
        var btnEdit = UiFactory.OutlineButton("Edit Selected", p, 130);
        btnNew.Visible = _actor.Role != UserRole.Auditor;
        btnEdit.Visible = _actor.Role != UserRole.Auditor;
        bar.Controls.AddRange(new Control[] { btnNew, btnEdit });
        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 50;
        _grid.Columns.Add("Code", "Code");
        _grid.Columns.Add("Name", "Vendor Name");
        _grid.Columns.Add("TIN", "Tax ID (TIN)");
        _grid.Columns.Add("Email", "Email");
        _grid.Columns.Add("Terms", "Terms (Days)");
        _grid.Columns.Add("Status", "Status"); UiFactory.EnableStatusPills(_grid, _grid.Columns.Count - 1);
        btnNew.Click += async (_, _) => await OpenDialogAsync(null);
        btnEdit.Click += async (_, _) => { if (_grid.SelectedRows.Count > 0) await OpenDialogAsync(Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value)); };
        Controls.Add(UiFactory.WrapInTableCard(p, "Registry & Operations", VectorIconKind.Receipt, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        _grid.Rows.Clear();
        foreach (var v in await db.Vendors.OrderBy(x => x.VendorCode).ToListAsync())
            _grid.Rows.Add(v.VendorID, v.VendorCode, v.VendorName, v.TaxID ?? "-", v.Email ?? "-", v.PaymentTerms, v.Status.ToString());
    }

    private async Task OpenDialogAsync(int? id)
    {
        await using var db = _dbFactory();
        Vendor? ex = null;
        if (id.HasValue)
        {
            ex = await db.Vendors.FirstOrDefaultAsync(x => x.VendorID == id.Value);
            if (ex == null) { UiFactory.Error("Vendor not found."); return; }
        }
        var (dlg, body) = UiFactory.CreateModal(ex is null ? "New Vendor" : "Edit Vendor", 400 + 40, 390 + 45, _p, VectorIconKind.Receipt);
        var tC = UiFactory.Input(_p, 330); tC.Location = new Point(24, 38); tC.Text = ex?.VendorCode ?? "";
        var tN = UiFactory.Input(_p, 330); tN.Location = new Point(24, 96); tN.Text = ex?.VendorName ?? "";
        var tTin = UiFactory.Input(_p, 330); tTin.Location = new Point(24, 154); tTin.Text = ex?.TaxID ?? "";
        var tEm = UiFactory.Input(_p, 330); tEm.Location = new Point(24, 212); tEm.Text = ex?.Email ?? "";
        var numT = UiFactory.NumberInput(_p, 140); numT.Location = new Point(24, 270); numT.DecimalPlaces = 0; numT.Maximum = 365; numT.Value = ex?.PaymentTerms ?? 30;;
        var btn = UiFactory.Button("Save", Theme.BrandNavy, Color.White, 110); btn.Location = new Point(244, 304);
        body.Controls.AddRange(new Control[] {
            Pos(UiFactory.Label("Code", _p), 24, 18), tC, Pos(UiFactory.Label("Name", _p), 24, 76), tN,
            Pos(UiFactory.Label("TIN", _p), 24, 134), tTin, Pos(UiFactory.Label("Email", _p), 24, 192), tEm,
            Pos(UiFactory.Label("Payment Terms (Days)", _p), 24, 250), numT, btn
        });
        btn.Click += async (_, _) =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(tC.Text) || string.IsNullOrWhiteSpace(tN.Text)) { UiFactory.Error("Code and Name required."); return; }
                var vendors = new VendorsService(db);
                if (ex is null)
                {
                    await vendors.CreateAsync(
                        tC.Text, tN.Text, tEm.Text, tTin.Text, null, null,
                        (int)numT.Value, _actor.UserID);
                }
                else
                {
                    await vendors.UpdateAsync(
                        ex.VendorID, tC.Text, tN.Text, tEm.Text, tTin.Text,
                        ex.ContactNo, ex.Address, (int)numT.Value, _actor.UserID);
                }
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (DomainException ex2) { UiFactory.Error(ex2.Message); }
            catch (InvalidOperationException ex2) { UiFactory.Error(ex2.Message); }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex2)
            {
                DbErrorTranslator.LogError(ex2);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex2));
            }
            catch (Exception ex2)
            {
                DbErrorTranslator.LogError(ex2);
                UiFactory.Error("An unexpected error occurred while saving the vendor. Please try again.");
            }
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}

public class InvoicesView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public InvoicesView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        var btnNew = UiFactory.Button("+ New Invoice", Theme.BrandNavy, Color.White, 140);
        var btnPost = UiFactory.Button("Post Draft", Theme.StatusSuccess, Color.Black, 110);
        var btnVoid = UiFactory.OutlineButton("Void Draft", p, 110);
        var btnTax = UiFactory.OutlineButton("TAX INVOICE (PDF)", p, 150);
        var btnFlag = UiFactory.OutlineButton("Flag Discrepancy", p, 155);
        btnFlag.IconKind = VectorIconKind.Alert;
        btnFlag.Visible = _actor.Role == UserRole.Auditor;
        btnNew.Visible = _actor.Role != UserRole.Auditor;
        btnPost.Visible = _actor.Role != UserRole.Auditor;
        btnVoid.Visible = _actor.Role != UserRole.Auditor;
        bar.Controls.AddRange(new Control[] { btnNew, btnPost, btnVoid, btnTax, btnFlag });

        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 50;
        _grid.Columns.Add("No", "Invoice #");
        _grid.Columns.Add("Cust", "Customer");
        _grid.Columns.Add("Issue", "Issue Date");
        _grid.Columns.Add("Due", "Due Date");
        _grid.Columns.Add("Sub", "Subtotal"); _grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Tax", "Output VAT"); _grid.Columns[6].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Total", "Gross Total"); _grid.Columns[7].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Rem", "Remaining"); _grid.Columns[8].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("State", "Settlement"); UiFactory.EnableStatusPills(_grid, _grid.Columns.Count - 1);

        btnNew.Click += async (_, _) => await NewInvoiceDialogAsync();
        btnPost.Click += async (_, _) => await PostSelectedAsync();
        btnVoid.Click += async (_, _) => await VoidSelectedAsync();
        btnTax.Click += async (_, _) => await ExportTaxInvoiceAsync();
        btnFlag.Click += async (_, _) =>
        {
            var reference = _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Cells[1].Value?.ToString() : null;
            await DiscrepancyModal.ShowAsync(_p, _dbFactory, _actor, "Invoices (AR)", reference);
        };

        Controls.Add(UiFactory.WrapInTableCard(p, "Registry & Operations", VectorIconKind.Receipt, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.Invoices.Include(i => i.Customer).Include(i => i.Lines).ThenInclude(l => l.TaxCode)
            .Include(i => i.Payments).ThenInclude(p => p.JournalEntry).OrderByDescending(i => i.InvoiceID).ToListAsync();
        _grid.Rows.Clear();
        foreach (var i in list)
        {
            var sub = i.Lines.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 2));
            var vat = i.Lines.Sum(l => Math.Round(Math.Round(l.Quantity * l.UnitPrice, 2) * (l.TaxCode.Rate / 100m), 2));
            var tot = sub + vat;
            var paid = i.Payments.Where(p => p.JournalEntry?.Status == EntryStatus.Posted).Sum(p => p.Amount);
            var rem = tot - paid;
            var state = i.Status != DocumentStatus.Posted ? i.Status.ToString() : (paid == 0 ? "Unpaid" : rem > 0 ? "Partially Paid" : "Paid");
            _grid.Rows.Add(i.InvoiceID, i.InvoiceNumber, i.Customer.CustomerName, i.IssueDate.ToString("yyyy-MM-dd"), i.DueDate.ToString("yyyy-MM-dd"), sub.ToString("N2"), vat.ToString("N2"), tot.ToString("N2"), rem.ToString("N2"), state);
        }
    }

    private async Task NewInvoiceDialogAsync()
    {
        await using var db = _dbFactory();
        var custs = await db.Customers.Where(c => c.Status == RecordStatus.Active).OrderBy(c => c.CustomerName).ToListAsync();
        var revAccts = await db.ChartOfAccounts.Where(a => a.AccountType == AccountType.Revenue && a.Status == RecordStatus.Active).OrderBy(a => a.AccountCode).ToListAsync();
        var outTaxes = await db.TaxCodes.Where(t => t.Status == RecordStatus.Active && (t.TaxType == TaxType.OutputVAT || t.TaxType == TaxType.ZeroRated || t.TaxType == TaxType.Exempt)).ToListAsync();
        if (custs.Count == 0 || revAccts.Count == 0) { UiFactory.Error("Ensure active customers and revenue accounts exist."); return; }

        var (dlg, body) = UiFactory.CreateModal("Issue Customer Invoice", 800 + 40, 480 + 45, _p, VectorIconKind.Receipt);
        var cmbC = UiFactory.Combo(_p, 260); cmbC.Location = new Point(24, 34);
        foreach (var c in custs) cmbC.Items.Add($"{c.CustomerCode} - {c.CustomerName}");
        cmbC.SelectedIndex = 0;

        var dtIssue = UiFactory.DateInput(_p, 140); dtIssue.Location = new Point(304, 34);
        var dtDue = UiFactory.DateInput(_p, 140); dtDue.Location = new Point(464, 34);
        cmbC.SelectedIndexChanged += (_, _) => dtDue.Value = dtIssue.Value.AddDays(custs[cmbC.SelectedIndex].PaymentTerms);
        dtIssue.ValueChanged += (_, _) => dtDue.Value = dtIssue.Value.AddDays(custs[cmbC.SelectedIndex].PaymentTerms);

        var gridL = new DataGridView { Location = new Point(24, 82), Size = new Size(730, 270), AllowUserToAddRows = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None };
        var colA = new DataGridViewComboBoxColumn { HeaderText = "Revenue Account", Width = 210 }; foreach (var a in revAccts) colA.Items.Add($"{a.AccountCode} - {a.AccountName}");
        var colT = new DataGridViewComboBoxColumn { HeaderText = "Tax Code", Width = 130 }; foreach (var t in outTaxes) colT.Items.Add(t.Code);
        gridL.Columns.Add(colA); gridL.Columns.Add(colT); gridL.Columns.Add("Desc", "Description"); gridL.Columns.Add("Qty", "Qty"); gridL.Columns.Add("Price", "Unit Price");
        UiFactory.StyleModalGrid(_p, gridL);

        var btnDraft = UiFactory.OutlineButton("Save Draft", _p, 120); btnDraft.Location = new Point(494, 376);
        var btnPost = UiFactory.Button("Save & Post", Theme.BrandNavy, Color.White, 130); btnPost.Location = new Point(624, 376);
        var l1 = UiFactory.Label("Customer", _p); l1.Location = new Point(24, 14);
        var l2 = UiFactory.Label("Issue Date", _p); l2.Location = new Point(304, 14);
        var l3 = UiFactory.Label("Due Date", _p); l3.Location = new Point(464, 14);
        body.Controls.AddRange(new Control[] { l1, cmbC, l2, dtIssue, l3, dtDue, gridL, btnDraft, btnPost });

        async Task<Invoice?> CreateDraftAsync()
        {
            try
            {
                var lines = new List<InvoiceLineInput>();
                foreach (DataGridViewRow r in gridL.Rows)
                {
                    if (r.IsNewRow || r.Cells[0].Value is null || r.Cells[1].Value is null) continue;
                    var aCode = r.Cells[0].Value?.ToString()?.Split(" - ")[0];
                    var tCode = r.Cells[1].Value?.ToString();
                    if (aCode is null || tCode is null) continue;
                    decimal.TryParse(r.Cells[3].Value?.ToString(), out var qty);
                    decimal.TryParse(r.Cells[4].Value?.ToString(), out var price);
                    if (qty <= 0) qty = 1;
                    lines.Add(new InvoiceLineInput(
                        revAccts.First(a => a.AccountCode == aCode).AccountID,
                        outTaxes.First(t => t.Code == tCode).TaxID,
                        r.Cells[2].Value?.ToString() ?? "Service",
                        qty, price));
                }
                if (lines.Count == 0) { UiFactory.Error("Add at least one invoice line."); return null; }
                var issueDate = DateOnly.FromDateTime(dtIssue.Value);
                var rp = new ReceivablesPayablesService(db, new PostingService(db));
                return await rp.CreateDraftInvoiceAsync(
                    custs[cmbC.SelectedIndex].CustomerID,
                    issueDate,
                    DateOnly.FromDateTime(dtDue.Value),
                    lines,
                    _actor.UserID);
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); return null; }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
                return null;
            }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while saving the invoice draft. Please try again.");
                return null;
            }
        }

        btnDraft.Click += async (_, _) => { if (await CreateDraftAsync() is not null) { dlg.DialogResult = DialogResult.OK; dlg.Close(); } };
        btnPost.Click += async (_, _) =>
        {
            if (!UiFactory.Confirm("Post Invoice", "Post invoice to Accounts Receivable and Output VAT Payable?")) return;
            try
            {
                var inv = await CreateDraftAsync(); if (inv is null) return;
                var rp = new ReceivablesPayablesService(db, new PostingService(db));
                await rp.PostInvoiceAsync(inv.InvoiceID, _actor.UserID);
                dlg.DialogResult = DialogResult.OK; dlg.Close();
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
            }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while posting the invoice. Please try again.");
            }
        };

        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task ExportTaxInvoiceAsync()
    {
        if (_grid.SelectedRows.Count == 0)
        {
            UiFactory.Error("Select an invoice to export as a BIR Tax Invoice.");
            return;
        }

        var id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        await using var db = _dbFactory();
        var invoice = await db.Invoices
            .Include(i => i.Customer)
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.InvoiceID == id);
        if (invoice is null) { UiFactory.Error("Invoice not found."); return; }

        using var sfd = new SaveFileDialog
        {
            Filter = "PDF|*.pdf",
            FileName = $"TAX_INVOICE_{invoice.InvoiceNumber}.pdf"
        };
        if (sfd.ShowDialog() != DialogResult.OK) return;

        ExportService.ExportTaxInvoicePdf(sfd.FileName, invoice, _actor);
        UiFactory.Info($"BIR Tax Invoice {invoice.InvoiceNumber} exported successfully.");
    }

    private async Task PostSelectedAsync()
    {
        if (_grid.SelectedRows.Count == 0) return;
        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        if (!UiFactory.Confirm("Post Invoice", "Post selected Draft invoice to the General Ledger?")) return;
        try
        {
            await using var db = _dbFactory();
            await new ReceivablesPayablesService(db, new PostingService(db)).PostInvoiceAsync(id, _actor.UserID);
            await LoadAsync();
        }
        catch (DomainException ex) { UiFactory.Error(ex.Message); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
        }
        catch (Exception ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error("An unexpected error occurred while posting the invoice. Please try again.");
        }
    }

    private async Task VoidSelectedAsync()
    {
        if (_grid.SelectedRows.Count == 0) return;
        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        try
        {
            await using var db = _dbFactory();
            var inv = await db.Invoices.FirstOrDefaultAsync(x => x.InvoiceID == id);
            if (inv == null) { UiFactory.Error("Invoice not found."); return; }
            if (inv.Status != DocumentStatus.Draft) { UiFactory.Error("Only Draft invoices can be voided directly. Reverse the journal entry for Posted invoices."); return; }
            await new ReceivablesPayablesService(db, new PostingService(db))
                .VoidDraftInvoiceAsync(id, _actor.UserID);
            await LoadAsync();
        }
        catch (DomainException ex) { UiFactory.Error(ex.Message); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
        }
        catch (Exception ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error("An unexpected error occurred while voiding the invoice. Please try again.");
        }
    }
}

public class BillsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public BillsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        var btnNew = UiFactory.Button("+ New Vendor Bill", Theme.BrandNavy, Color.White, 160);
        var btnPost = UiFactory.Button("Post Draft", Theme.StatusSuccess, Color.Black, 110);
        var btnVoid = UiFactory.OutlineButton("Void Draft", p, 110);
        var btnFlag = UiFactory.OutlineButton("Flag Discrepancy", p, 155);
        btnFlag.IconKind = VectorIconKind.Alert;
        btnFlag.Visible = _actor.Role == UserRole.Auditor;
        btnNew.Visible = _actor.Role != UserRole.Auditor;
        btnPost.Visible = _actor.Role != UserRole.Auditor;
        btnVoid.Visible = _actor.Role != UserRole.Auditor;
        bar.Controls.AddRange(new Control[] { btnNew, btnPost, btnVoid, btnFlag });

        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 50;
        _grid.Columns.Add("No", "Bill #");
        _grid.Columns.Add("Vendor", "Vendor");
        _grid.Columns.Add("Date", "Bill Date");
        _grid.Columns.Add("Due", "Due Date");
        _grid.Columns.Add("Gross", "Gross Total"); _grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("WT", "Withheld"); _grid.Columns[6].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Net", "Net Payable"); _grid.Columns[7].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Rem", "Remaining"); _grid.Columns[8].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("State", "Settlement"); UiFactory.EnableStatusPills(_grid, _grid.Columns.Count - 1);

        btnNew.Click += async (_, _) => await NewBillDialogAsync();
        btnPost.Click += async (_, _) => await PostSelectedAsync();
        btnVoid.Click += async (_, _) => await VoidSelectedAsync();
        btnFlag.Click += async (_, _) =>
        {
            var reference = _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Cells[1].Value?.ToString() : null;
            await DiscrepancyModal.ShowAsync(_p, _dbFactory, _actor, "Vendor Bills (AP)", reference);
        };
        Controls.Add(UiFactory.WrapInTableCard(p, "Registry & Operations", VectorIconKind.Receipt, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.Bills.Include(b => b.Vendor).Include(b => b.WithholdingTax).Include(b => b.Lines).ThenInclude(l => l.TaxCode)
            .Include(b => b.Payments).ThenInclude(p => p.JournalEntry).OrderByDescending(b => b.BillID).ToListAsync();
        _grid.Rows.Clear();
        foreach (var b in list)
        {
            var sub = b.Lines.Sum(l => l.Amount);
            var vat = b.Lines.Sum(l => Math.Round(l.Amount * (l.TaxCode.Rate / 100m), 2));
            var wt = b.WithholdingTax is not null ? Math.Round(sub * (b.WithholdingTax.Rate / 100m), 2) : 0m;
            var netPay = sub + vat - wt;
            var paid = b.Payments.Where(p => p.JournalEntry?.Status == EntryStatus.Posted).Sum(p => p.Amount);
            var rem = netPay - paid;
            var state = b.Status != DocumentStatus.Posted ? b.Status.ToString() : (paid == 0 ? "Unpaid" : rem > 0 ? "Partially Paid" : "Paid");
            _grid.Rows.Add(b.BillID, b.BillNumber, b.Vendor.VendorName, b.BillDate.ToString("yyyy-MM-dd"), b.DueDate.ToString("yyyy-MM-dd"), (sub + vat).ToString("N2"), wt.ToString("N2"), netPay.ToString("N2"), rem.ToString("N2"), state);
        }
    }

    private async Task NewBillDialogAsync()
    {
        await using var db = _dbFactory();
        var vendors = await db.Vendors.Where(v => v.Status == RecordStatus.Active).OrderBy(v => v.VendorName).ToListAsync();
        var expAccts = await db.ChartOfAccounts.Where(a => a.AccountType == AccountType.Expense && a.Status == RecordStatus.Active).OrderBy(a => a.AccountCode).ToListAsync();
        var depts = await db.Departments.Where(d => d.Status == RecordStatus.Active).OrderBy(d => d.DepartmentName).ToListAsync();
        var inTaxes = await db.TaxCodes.Where(t => t.Status == RecordStatus.Active && (t.TaxType == TaxType.InputVAT || t.TaxType == TaxType.ZeroRated || t.TaxType == TaxType.Exempt)).ToListAsync();
        var wtTaxes = await db.TaxCodes.Where(t => t.Status == RecordStatus.Active && (t.TaxType == TaxType.EWT || t.TaxType == TaxType.WithholdingVAT)).ToListAsync();

        var (dlg, body) = UiFactory.CreateModal("Record Vendor Bill", 850 + 40, 500 + 45, _p, VectorIconKind.Receipt);
        var cmbV = UiFactory.Combo(_p, 220); cmbV.Location = new Point(24, 34); foreach (var v in vendors) cmbV.Items.Add(v.VendorName); cmbV.SelectedIndex = 0;
        var dtBill = UiFactory.DateInput(_p, 130); dtBill.Location = new Point(256, 34);
        var dtDue = UiFactory.DateInput(_p, 130); dtDue.Location = new Point(398, 34); dtDue.Value = DateTime.Today.AddDays(30);
        var cmbWT = UiFactory.Combo(_p, 220); cmbWT.Location = new Point(540, 34); cmbWT.Items.Add("(No Withholding)"); foreach (var w in wtTaxes) cmbWT.Items.Add($"{w.Code} ({w.Rate:0}%)"); cmbWT.SelectedIndex = 0;

        var gridL = new DataGridView { Location = new Point(24, 82), Size = new Size(780, 280), AllowUserToAddRows = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None };
        var colA = new DataGridViewComboBoxColumn { HeaderText = "Expense Account", Width = 200 }; foreach (var a in expAccts) colA.Items.Add($"{a.AccountCode} - {a.AccountName}");
        var colD = new DataGridViewComboBoxColumn { HeaderText = "Department", Width = 150 }; foreach (var d in depts) colD.Items.Add(d.DepartmentName);
        var colT = new DataGridViewComboBoxColumn { HeaderText = "Input Tax", Width = 110 }; foreach (var t in inTaxes) colT.Items.Add(t.Code);
        gridL.Columns.Add(colA); gridL.Columns.Add(colD); gridL.Columns.Add(colT); gridL.Columns.Add("Desc", "Description"); gridL.Columns.Add("Amt", "Net Amount");
        UiFactory.StyleModalGrid(_p, gridL);

        var btnDraft = UiFactory.OutlineButton("Save Draft", _p, 130, 36); btnDraft.Location = new Point(509, 392);
        var btnPost = UiFactory.Button("Save & Post Bill", Theme.BrandNavy, Color.White, 145); btnPost.Location = new Point(659, 392);
        body.Controls.AddRange(new Control[] {
            Pos(UiFactory.Label("Vendor", _p), 24, 14), cmbV, Pos(UiFactory.Label("Bill Date", _p), 256, 14), dtBill,
            Pos(UiFactory.Label("Due Date", _p), 398, 14), dtDue, Pos(UiFactory.Label("Withholding Tax (Opt)", _p), 540, 14), cmbWT,
            gridL, btnDraft, btnPost
        });

        List<BillLineInput> ReadBillLines()
        {
            var lines = new List<BillLineInput>();
            foreach (DataGridViewRow r in gridL.Rows)
            {
                if (r.IsNewRow || r.Cells[0].Value is null || r.Cells[2].Value is null) continue;
                var aCode = r.Cells[0].Value?.ToString()?.Split(" - ")[0];
                var tCode = r.Cells[2].Value?.ToString();
                if (aCode is null || tCode is null) continue;
                int? dId = r.Cells[1].Value is string dn ? depts.First(d => d.DepartmentName == dn).DepartmentID : null;
                decimal.TryParse(r.Cells[4].Value?.ToString(), out var amt);
                lines.Add(new BillLineInput(
                    expAccts.First(a => a.AccountCode == aCode).AccountID,
                    dId,
                    inTaxes.First(t => t.Code == tCode).TaxID,
                    r.Cells[3].Value?.ToString() ?? "Expense",
                    amt));
            }
            return lines;
        }

        async Task<Bill?> CreateDraftAsync()
        {
            var lines = ReadBillLines();
            if (lines.Count == 0) { UiFactory.Error("Add at least one bill line."); return null; }
            try
            {
                var bDate = DateOnly.FromDateTime(dtBill.Value);
                var rp = new ReceivablesPayablesService(db, new PostingService(db));
                return await rp.CreateDraftBillAsync(
                    vendors[cmbV.SelectedIndex].VendorID,
                    bDate,
                    DateOnly.FromDateTime(dtDue.Value),
                    cmbWT.SelectedIndex > 0 ? wtTaxes[cmbWT.SelectedIndex - 1].TaxID : null,
                    lines,
                    _actor.UserID);
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); return null; }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
                return null;
            }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while saving the bill draft. Please try again.");
                return null;
            }
        }

        btnDraft.Click += async (_, _) =>
        {
            if (await CreateDraftAsync() is not null) { dlg.DialogResult = DialogResult.OK; dlg.Close(); }
        };

        btnPost.Click += async (_, _) =>
        {
            if (!UiFactory.Confirm("Post Vendor Bill", "Post vendor bill and compute Input VAT / Withholding Tax?")) return;
            try
            {
                var bill = await CreateDraftAsync(); if (bill is null) return;
                var bDate = DateOnly.FromDateTime(dtBill.Value);
                var rp = new ReceivablesPayablesService(db, new PostingService(db));
                await rp.PostBillAsync(bill.BillID, _actor.UserID);
                var period = await db.FiscalPeriods.FirstOrDefaultAsync(p => bDate >= p.StartDate && bDate <= p.EndDate);
                if (period is not null) await new SmartEngineService(db).EvaluateAllAsync(period.PeriodID, bDate);
                dlg.DialogResult = DialogResult.OK; dlg.Close();
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
            }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while saving/posting the bill. Please try again.");
            }
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task VoidSelectedAsync()
    {
        if (_grid.SelectedRows.Count == 0) return;
        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        try
        {
            await using var db = _dbFactory();
            var bill = await db.Bills.FirstOrDefaultAsync(x => x.BillID == id);
            if (bill == null) { UiFactory.Error("Vendor bill not found."); return; }
            if (bill.Status != DocumentStatus.Draft) { UiFactory.Error("Only Draft bills can be voided directly. Reverse the journal entry for Posted bills."); return; }
            await new ReceivablesPayablesService(db, new PostingService(db))
                .VoidDraftBillAsync(id, _actor.UserID);
            await LoadAsync();
        }
        catch (DomainException ex) { UiFactory.Error(ex.Message); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
        }
        catch (Exception ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error("An unexpected error occurred while voiding the bill. Please try again.");
        }
    }

    private async Task PostSelectedAsync()
    {
        if (_grid.SelectedRows.Count == 0) return;
        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        if (!UiFactory.Confirm("Post Vendor Bill", "Post selected Draft bill?")) return;
        try
        {
            await using var db = _dbFactory();
            await new ReceivablesPayablesService(db, new PostingService(db)).PostBillAsync(id, _actor.UserID);
            await LoadAsync();
        }
        catch (DomainException ex) { UiFactory.Error(ex.Message); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
        }
        catch (Exception ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error("An unexpected error occurred while posting the bill. Please try again.");
        }
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}

public class DisbursementsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public DisbursementsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        var btnCollect = UiFactory.Button("+ Collect Invoice (AR)", Theme.BrandNavy, Color.White, 165);
        var btnPay = UiFactory.Button("+ Pay Vendor Bill (AP)", Theme.StatusSuccess, Color.Black, 165);
        bar.Controls.AddRange(new Control[] { btnCollect, btnPay });

        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("No", "Payment #");
        _grid.Columns.Add("Date", "Date");
        _grid.Columns.Add("Type", "Type");
        _grid.Columns.Add("Doc", "Applied To");
        _grid.Columns.Add("Method", "Method");
        _grid.Columns.Add("Ref", "Reference");
        _grid.Columns.Add("Amt", "Amount"); _grid.Columns[6].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

        btnCollect.Click += async (_, _) => await OpenPayDialogAsync(true);
        btnPay.Click += async (_, _) => await OpenPayDialogAsync(false);
        Controls.Add(UiFactory.WrapInTableCard(p, "Registry & Operations", VectorIconKind.Receipt, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.Payments.Include(p => p.Invoice).Include(p => p.Bill).OrderByDescending(p => p.PaymentID).ToListAsync();
        _grid.Rows.Clear();
        foreach (var pay in list)
            _grid.Rows.Add(pay.PaymentNumber, pay.PaymentDate.ToString("yyyy-MM-dd"), pay.InvoiceID.HasValue ? "Collection (AR)" : "Disbursement (AP)", pay.Invoice?.InvoiceNumber ?? pay.Bill?.BillNumber ?? "-", pay.PaymentMethod, pay.ReferenceNo ?? "-", pay.Amount.ToString("N2"));
    }

    private async Task OpenPayDialogAsync(bool isCollection)
    {
        await using var db = _dbFactory();
        var rpt = new ReportingService(db);
        var asOf = DateOnly.FromDateTime(DateTime.Today);
        var openDocs = isCollection ? await rpt.GetArAgingAsync(asOf) : await rpt.GetApAgingAsync(asOf);
        if (openDocs.Count == 0) { UiFactory.Info($"No open unpaid {(isCollection ? "invoices" : "vendor bills")} found."); return; }
        var cashAcct = await db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110");

        var (dlg, body) = UiFactory.CreateModal(isCollection ? "Record Customer Collection" : "Record Vendor Disbursement", 440 + 40, 340 + 45, _p, VectorIconKind.Receipt);
        var cmbDoc = UiFactory.Combo(_p, 370); cmbDoc.Location = new Point(24, 38);
        foreach (var d in openDocs) cmbDoc.Items.Add($"{d.DocumentNumber} — {d.CounterpartyName} (Bal: ₱{d.RemainingBalance:N2})");
        cmbDoc.SelectedIndex = 0;

        var dtPay = UiFactory.DateInput(_p, 170); dtPay.Location = new Point(24, 96);
        var cmbMethod = UiFactory.Combo(_p, 185); cmbMethod.Location = new Point(209, 96); cmbMethod.Items.AddRange(new[] { "Bank Transfer", "Cash", "Cheque" }); cmbMethod.SelectedIndex = 0;
        var numAmt = UiFactory.NumberInput(_p, 170); numAmt.Location = new Point(24, 154); numAmt.Value = openDocs[0].RemainingBalance;;
        cmbDoc.SelectedIndexChanged += (_, _) => numAmt.Value = openDocs[cmbDoc.SelectedIndex].RemainingBalance;
        var txtRef = UiFactory.Input(_p, 185); txtRef.Location = new Point(209, 154); txtRef.PlaceholderText = "Check / Ref #";
        var btn = UiFactory.Button("Post Payment", Theme.BrandNavy, Color.White, 140); btn.Location = new Point(254, 224);

        body.Controls.AddRange(new Control[] {
            Pos(UiFactory.Label(isCollection ? "Select Invoice" : "Select Vendor Bill", _p), 24, 18), cmbDoc,
            Pos(UiFactory.Label("Payment Date & Method", _p), 24, 76), dtPay, cmbMethod,
            Pos(UiFactory.Label("Amount & Reference", _p), 24, 134), numAmt, txtRef, btn
        });

        btn.Click += async (_, _) =>
        {
            if (!UiFactory.Confirm("Post Payment", $"Post payment of ₱{numAmt.Value:N2} to General Ledger?")) return;
            try
            {
                var doc = openDocs[cmbDoc.SelectedIndex];
                var rp = new ReceivablesPayablesService(db, new PostingService(db));
                await rp.RecordPaymentAsync(DateOnly.FromDateTime(dtPay.Value), numAmt.Value, cmbMethod.SelectedItem!.ToString()!, cashAcct.AccountID, _actor.UserID, isCollection ? doc.DocumentID : null, isCollection ? null : doc.DocumentID, txtRef.Text.Trim());
                dlg.DialogResult = DialogResult.OK; dlg.Close();
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}

public class AgingView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly DataGridView _grid;
    private readonly ModernSelect _cmbType;

    public AgingView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        _cmbType = UiFactory.Combo(p, 200); _cmbType.Items.AddRange(new[] { "Accounts Receivable (AR)", "Accounts Payable (AP)" }); _cmbType.SelectedIndex = 0;
        _cmbType.SelectedIndexChanged += async (_, _) => await LoadAsync();
        var btnPdf = UiFactory.OutlineButton("Export PDF", p, 110);
        var btnXls = UiFactory.OutlineButton("Export Excel", p, 110);
        bar.Controls.AddRange(new Control[] { _cmbType, btnPdf, btnXls });

        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("Doc", "Document #"); _grid.Columns.Add("Party", "Customer / Vendor");
        _grid.Columns.Add("Due", "Due Date"); _grid.Columns.Add("Total", "Total Due"); _grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Paid", "Paid"); _grid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Rem", "Remaining"); _grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("State", "Status"); _grid.Columns.Add("Days", "Days Overdue"); _grid.Columns.Add("Bucket", "Aging Bucket");

        btnPdf.Click += (_, _) => Export(true);
        btnXls.Click += (_, _) => Export(false);
        Controls.Add(UiFactory.WrapInTableCard(p, "Registry & Operations", VectorIconKind.Receipt, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var rpt = new ReportingService(db);
        var asOf = DateOnly.FromDateTime(DateTime.Today);
        var rows = _cmbType.SelectedIndex == 0 ? await rpt.GetArAgingAsync(asOf) : await rpt.GetApAgingAsync(asOf);
        _grid.Rows.Clear();
        foreach (var r in rows) _grid.Rows.Add(r.DocumentNumber, r.CounterpartyName, r.DueDate.ToString("yyyy-MM-dd"), r.TotalDue.ToString("N2"), r.AmountPaid.ToString("N2"), r.RemainingBalance.ToString("N2"), r.SettlementState, r.DaysOverdue, r.Bucket);
    }

    private void Export(bool pdf)
    {
        using var sfd = new SaveFileDialog { Filter = pdf ? "PDF|*.pdf" : "Excel|*.xlsx", FileName = $"Aging_Report.{(pdf ? "pdf" : "xlsx")}" };
        if (sfd.ShowDialog() != DialogResult.OK) return;
        var headers = _grid.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText).ToArray();
        var rows = _grid.Rows.Cast<DataGridViewRow>().Select(r => r.Cells.Cast<DataGridViewCell>().Select(c => c.Value?.ToString() ?? "").ToArray()).ToList();
        if (pdf) ExportService.ExportToPdf(sfd.FileName, _cmbType.SelectedItem!.ToString()!, _actor, headers, rows);
        else ExportService.ExportToExcel(sfd.FileName, _cmbType.SelectedItem!.ToString()!, _actor, headers, rows);
        UiFactory.Info("Export saved successfully.");
    }
}



