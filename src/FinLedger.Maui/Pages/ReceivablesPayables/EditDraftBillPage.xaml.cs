using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(BillId), "billId")]
public partial class EditDraftBillPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private string _billId = "";
    private Bill? _bill;
    private List<Vendor> _vendors = new();
    private List<ChartOfAccount> _expAccounts = new();
    private List<Department> _depts = new();
    private List<TaxCode> _taxCodes = new();
    private List<TaxCode> _withholdingTaxCodes = new();
    private List<LineVm> _lines = new();
    private int _editingLineIndex = -1;

    public string BillId
    {
        get => _billId;
        set
        {
            _billId = value ?? "";
            if (int.TryParse(_billId, out var id))
                _ = LoadAsync(id);
        }
    }

    public EditDraftBillPage(
        FinLedgerDbContext db,
        AppSession session,
        ReceivablesPayablesService receivablesPayables)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _receivablesPayables = receivablesPayables;
    }

    private class LineVm
    {
        public int AccountID { get; set; }
        public string AccountCode { get; set; } = "";
        public int? DepartmentID { get; set; }
        public string DepartmentName { get; set; } = "";
        public int TaxID { get; set; }
        public string TaxCode { get; set; } = "";
        public string Description { get; set; } = "";
        public decimal Amount { get; set; }
        public decimal TaxRate { get; set; }

        public decimal LineAmount => Math.Round(Amount, 2, MidpointRounding.AwayFromZero);
        public decimal LineTax => Math.Round(LineAmount * (TaxRate / 100m), 2, MidpointRounding.AwayFromZero);
        public decimal LineTotal => LineAmount + LineTax;
        public string LineInfo => $"{Description} | Amt {Amount:N2} = {LineTotal:N2}";
    }

    private async Task LoadAsync(int id)
    {
        try
        {
            _bill = await _db.Bills
                .Include(b => b.Vendor)
                .Include(b => b.WithholdingTax)
                .Include(b => b.Lines)
                .ThenInclude(l => l.TaxCode)
                .FirstOrDefaultAsync(b => b.BillID == id);

            if (_bill == null)
            {
                ErrorLabel.Text = "Bill not found.";
                ErrorLabel.IsVisible = true;
                return;
            }

            if (_bill.Status != DocumentStatus.Draft)
            {
                ErrorLabel.Text = "Only Draft bills can be edited here.";
                ErrorLabel.IsVisible = true;
                return;
            }

            _vendors = await _db.Vendors.Where(v => v.Status == RecordStatus.Active).OrderBy(v => v.VendorName).ToListAsync();
            _expAccounts = await _db.ChartOfAccounts
                .Where(a => a.AccountType == AccountType.Expense && a.Status == RecordStatus.Active)
                .OrderBy(a => a.AccountCode)
                .ToListAsync();
            _depts = await _db.Departments
                .Where(d => d.Status == RecordStatus.Active)
                .OrderBy(d => d.DepartmentName)
                .ToListAsync();
            _taxCodes = await _db.TaxCodes
                .Where(t => t.Status == RecordStatus.Active && (t.TaxType == TaxType.InputVAT || t.TaxType == TaxType.ZeroRated || t.TaxType == TaxType.Exempt))
                .OrderBy(t => t.Code)
                .ToListAsync();

            var currentWithholdingTaxId = _bill.WithholdingTaxID;
            _withholdingTaxCodes = await _db.TaxCodes
                .Where(t => (t.Status == RecordStatus.Active || t.TaxID == currentWithholdingTaxId)
                    && (t.TaxType == TaxType.EWT || t.TaxType == TaxType.WithholdingVAT))
                .OrderBy(t => t.Code)
                .ToListAsync();

            // Set up pickers
            VendorPicker.ItemsSource = _vendors.Select(v => v.VendorName).ToList();
            if (_bill.VendorID > 0)
            {
                var vendIdx = _vendors.FindIndex(v => v.VendorID == _bill.VendorID);
                if (vendIdx >= 0) VendorPicker.SelectedIndex = vendIdx;
            }

            AccountPicker.ItemsSource = _expAccounts.Select(a => $"{a.AccountCode} - {a.AccountName}").ToList();
            DeptPicker.ItemsSource = new List<string> { "(none)" }.Concat(_depts.Select(d => d.DepartmentName)).ToList();
            TaxPicker.ItemsSource = _taxCodes.Select(t => t.Code).ToList();
            WithholdingTaxPicker.ItemsSource = new List<string> { "(none)" }
                .Concat(_withholdingTaxCodes.Select(t => $"{t.Code} - {t.TaxName}"))
                .ToList();
            WithholdingTaxPicker.SelectedIndex = 0;
            if (_bill.WithholdingTaxID is int withholdingTaxId)
            {
                var withholdingIndex = _withholdingTaxCodes.FindIndex(t => t.TaxID == withholdingTaxId);
                if (withholdingIndex >= 0)
                    WithholdingTaxPicker.SelectedIndex = withholdingIndex + 1;
            }

            // Load dates
            BillDatePicker.Date = _bill.BillDate.ToDateTime(TimeOnly.MinValue);
            DueDatePicker.Date = _bill.DueDate.ToDateTime(TimeOnly.MinValue);

            // Load lines with tax rates
            _lines = _bill.Lines.Select(l => new LineVm
            {
                AccountID = l.AccountID,
                AccountCode = _expAccounts.FirstOrDefault(a => a.AccountID == l.AccountID)?.AccountCode ?? "",
                DepartmentID = l.DepartmentID,
                DepartmentName = _depts.FirstOrDefault(d => d.DepartmentID == l.DepartmentID)?.DepartmentName ?? "",
                TaxID = l.TaxID,
                TaxCode = l.TaxCode?.Code ?? "",
                TaxRate = l.TaxCode?.Rate ?? 0,
                Description = l.Description,
                Amount = l.Amount
            }).ToList();

            RefreshLinesList();
            RefreshTotals();
            UpdateHeaderLabel();
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private void UpdateHeaderLabel()
    {
        if (_bill == null) return;
        var vendName = _bill.VendorID > 0
            ? _vendors.FirstOrDefault(v => v.VendorID == _bill.VendorID)?.VendorName ?? "-"
            : "-";
        HeaderLabel.Text = $"Bill: {_bill.BillNumber}\nVendor: {vendName}\nStatus: {_bill.Status}";
    }

    private TaxCode? GetSelectedWithholdingTax()
    {
        var index = WithholdingTaxPicker.SelectedIndex - 1;
        return index >= 0 && index < _withholdingTaxCodes.Count
            ? _withholdingTaxCodes[index]
            : null;
    }

    private void RefreshTotals()
    {
        decimal subtotal = _lines.Sum(l => l.LineAmount);
        decimal totalTax = _lines.Sum(l => l.LineTax);
        decimal gross = subtotal + totalTax;

        var withholdingTax = GetSelectedWithholdingTax();
        decimal withheld = withholdingTax is null
            ? 0m
            : Math.Round(subtotal * (withholdingTax.Rate / 100m), 2, MidpointRounding.AwayFromZero);
        decimal netPayable = gross - withheld;

        TotalsLabel.Text =
            $"Subtotal: {subtotal:N2}\n" +
            $"Input VAT/Tax: {totalTax:N2}\n" +
            $"Gross: {gross:N2}\n" +
            $"Withholding: {withheld:N2}\n" +
            $"Net Payable: {netPayable:N2}";
    }

    private void RefreshLinesList()
    {
        LinesList.ItemsSource = null;
        LinesList.ItemsSource = _lines.Select((line, idx) => new { Index = idx, Line = line }).ToList();
    }

    private void OnLineEditClicked(object sender, EventArgs e)
    {
        if (sender is not Button btn) return;
        if (btn.CommandParameter is not int index || index < 0 || index >= _lines.Count) return;

        _editingLineIndex = index;
        var line = _lines[index];

        var accIdx = _expAccounts.FindIndex(a => a.AccountID == line.AccountID);
        if (accIdx >= 0) AccountPicker.SelectedIndex = accIdx;

        var deptIdx = -1;
        if (line.DepartmentID.HasValue && line.DepartmentID > 0)
        {
            deptIdx = _depts.FindIndex(d => d.DepartmentID == line.DepartmentID);
            if (deptIdx >= 0) DeptPicker.SelectedIndex = deptIdx + 1; // +1 for "(none)"
        }
        else
            DeptPicker.SelectedIndex = 0; // "(none)"

        var taxIdx = _taxCodes.FindIndex(t => t.TaxID == line.TaxID);
        if (taxIdx >= 0) TaxPicker.SelectedIndex = taxIdx;

        DescEntry.Text = line.Description;
        AmountEntry.Text = line.Amount.ToString("F2");

        AddLineButton.Text = "Update Line";
        DeleteLineButton.IsVisible = true;
    }

    private void OnDeleteLineClicked(object sender, EventArgs e)
    {
        if (_editingLineIndex >= 0 && _editingLineIndex < _lines.Count)
        {
            _lines.RemoveAt(_editingLineIndex);
            _editingLineIndex = -1;
            RefreshLinesList();
            RefreshTotals();
            ClearLineForm();
            AddLineButton.Text = "Add Line";
            DeleteLineButton.IsVisible = false;
        }
    }

    private void ClearLineForm()
    {
        AccountPicker.SelectedIndex = -1;
        DeptPicker.SelectedIndex = 0;
        TaxPicker.SelectedIndex = -1;
        DescEntry.Text = "";
        AmountEntry.Text = "0";
    }

    private void OnAddLineClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (!MauiValidationHelper.ValidatePickerSelection(AccountPicker.SelectedIndex, "Expense Account", out var accError))
        {
            ErrorLabel.Text = accError;
            ErrorLabel.IsVisible = true;
            return;
        }

        if (!MauiValidationHelper.ValidatePickerSelection(TaxPicker.SelectedIndex, "Tax Code", out var taxError))
        {
            ErrorLabel.Text = taxError;
            ErrorLabel.IsVisible = true;
            return;
        }

        if (!MauiValidationHelper.ValidateNonNegativeDecimal(AmountEntry.Text?.Trim(), "Amount", out var amount, out var amountError))
        {
            ErrorLabel.Text = amountError;
            ErrorLabel.IsVisible = true;
            return;
        }

        var account = _expAccounts[AccountPicker.SelectedIndex];
        var taxCode = _taxCodes[TaxPicker.SelectedIndex];
        var desc = string.IsNullOrWhiteSpace(DescEntry.Text) ? "Line" : DescEntry.Text.Trim();

        // Get department if selected
        int? deptId = null;
        if (DeptPicker.SelectedIndex > 0 && DeptPicker.SelectedIndex <= _depts.Count)
        {
            deptId = _depts[DeptPicker.SelectedIndex - 1].DepartmentID; // -1 for "(none)"
        }

        var newLine = new LineVm
        {
            AccountID = account.AccountID,
            AccountCode = account.AccountCode,
            DepartmentID = deptId,
            DepartmentName = deptId.HasValue ? _depts.FirstOrDefault(d => d.DepartmentID == deptId)?.DepartmentName ?? "" : "",
            TaxID = taxCode.TaxID,
            TaxCode = taxCode.Code,
            TaxRate = taxCode.Rate,
            Description = desc,
            Amount = amount
        };

        if (_editingLineIndex >= 0 && _editingLineIndex < _lines.Count)
        {
            _lines[_editingLineIndex] = newLine;
            _editingLineIndex = -1;
            ((Button)sender).Text = "Add Line";
            DeleteLineButton.IsVisible = false;
        }
        else
        {
            _lines.Add(newLine);
        }

        RefreshLinesList();
        RefreshTotals();
        ClearLineForm();
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        if (_bill == null || _bill.Status != DocumentStatus.Draft) return;
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            ErrorLabel.Text = "An active user session is required.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (_lines.Count == 0)
        {
            ErrorLabel.Text = "Add at least one line.";
            ErrorLabel.IsVisible = true;
            return;
        }

        ErrorLabel.IsVisible = false;

        if (!TryReadHeader(out var vendorId, out var billDate, out var dueDate, out var validationError))
        {
            ErrorLabel.Text = validationError;
            ErrorLabel.IsVisible = true;
            return;
        }

        if (sender is Button btn) btn.IsEnabled = false;
        try
        {
            _bill = await _receivablesPayables.UpdateDraftBillAsync(
                _bill.BillID,
                vendorId,
                billDate,
                dueDate,
                GetSelectedWithholdingTax()?.TaxID,
                ToLineInputs(),
                _session.CurrentUser.UserID);

            await DisplayAlert("Success", "Draft bill saved.", "OK");
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to save: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            if (sender is Button btn2) btn2.IsEnabled = true;
        }
    }

    private async void OnPostClicked(object sender, EventArgs e)
    {
        if (_bill == null || _bill.Status != DocumentStatus.Draft) return;
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }
        if (_lines.Count == 0)
        {
            ErrorLabel.Text = "Add at least one line.";
            ErrorLabel.IsVisible = true;
            return;
        }

        ErrorLabel.IsVisible = false;

        if (!TryReadHeader(out var vendorId, out var billDate, out var dueDate, out var validationError))
        {
            ErrorLabel.Text = validationError;
            ErrorLabel.IsVisible = true;
            return;
        }

        var subtotal = _lines.Sum(l => l.LineAmount);
        var vat = _lines.Sum(l => l.LineTax);
        var withholdingTax = GetSelectedWithholdingTax();
        var withheld = withholdingTax is null
            ? 0m
            : Math.Round(subtotal * (withholdingTax.Rate / 100m), 2, MidpointRounding.AwayFromZero);
        var netPayable = subtotal + vat - withheld;

        var confirmed = await DisplayAlert(
            "Confirm",
            $"Post bill {_bill.BillNumber}?\n" +
            $"Subtotal: {subtotal:N2}\n" +
            $"Input VAT: {vat:N2}\n" +
            $"Withholding: {withheld:N2}\n" +
            $"Net Payable: {netPayable:N2}",
            "Post",
            "Cancel");
        if (!confirmed) return;

        if (sender is Button btn) btn.IsEnabled = false;
        try
        {
            _bill = await _receivablesPayables.UpdateDraftBillAsync(
                _bill.BillID,
                vendorId,
                billDate,
                dueDate,
                GetSelectedWithholdingTax()?.TaxID,
                ToLineInputs(),
                _session.CurrentUser.UserID);
            await _receivablesPayables.PostBillAsync(
                _bill.BillID, _session.CurrentUser.UserID);

            await DisplayAlert("Success", "Bill posted.", "OK");
            await Shell.Current.GoToAsync("//BillsPage");
        }
        catch (DomainException ex)
        {
            await DisplayAlert("Error", ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed: {ex.InnerException?.Message ?? ex.Message}", "OK");
        }
        finally
        {
            if (sender is Button btn2) btn2.IsEnabled = true;
        }
    }

    private bool TryReadHeader(
        out int vendorId,
        out DateOnly billDate,
        out DateOnly dueDate,
        out string errorMessage)
    {
        vendorId = 0;
        billDate = default;
        dueDate = default;

        if (!MauiValidationHelper.ValidatePickerSelection(
                VendorPicker.SelectedIndex, "Vendor", out errorMessage))
            return false;

        var billDateTime = BillDatePicker.Date ?? DateTime.MinValue;
        var dueDateTime = DueDatePicker.Date ?? DateTime.MinValue;

        if (!MauiValidationHelper.ValidateDate(billDateTime, "Bill Date", out errorMessage))
            return false;
        if (!MauiValidationHelper.ValidateDate(dueDateTime, "Due Date", out errorMessage))
            return false;
        if (!MauiValidationHelper.ValidateDateOrdering(billDateTime, dueDateTime, out errorMessage))
            return false;

        vendorId = _vendors[VendorPicker.SelectedIndex].VendorID;
        billDate = DateOnly.FromDateTime(billDateTime);
        dueDate = DateOnly.FromDateTime(dueDateTime);
        return true;
    }

    private List<BillLineInput> ToLineInputs() => _lines
        .Select(l => new BillLineInput(
            l.AccountID,
            l.DepartmentID,
            l.TaxID,
            l.Description,
            l.Amount))
        .ToList();

    private async void OnVoidClicked(object sender, EventArgs e)
    {
        if (_bill == null || _bill.Status != DocumentStatus.Draft) return;

        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        // Show confirmation
        var confirmed = await DisplayAlert("Confirm", $"Void bill {_bill.BillNumber}? This cannot be undone.", "Void", "Cancel");
        if (!confirmed) return;

        try
        {
            _bill = await _receivablesPayables.VoidDraftBillAsync(
                _bill.BillID, _session.CurrentUser.UserID);

            await DisplayAlert("Success", "Bill voided.", "OK");
            await Shell.Current.GoToAsync("//BillsPage");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed: {ex.InnerException?.Message ?? ex.Message}", "OK");
        }
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//BillsPage");
    }

    private void OnWithholdingTaxChanged(object sender, EventArgs e)
    {
        RefreshTotals();
    }
}
