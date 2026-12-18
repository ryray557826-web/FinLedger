using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(InvoiceId), "invoiceId")]
public partial class EditDraftInvoicePage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private string _invoiceId = "";
    private Invoice? _invoice;
    private List<Customer> _customers = new();
    private List<ChartOfAccount> _revAccounts = new();
    private List<TaxCode> _taxCodes = new();
    private List<LineVm> _lines = new();
    private int _editingLineIndex = -1;

    public string InvoiceId
    {
        get => _invoiceId;
        set
        {
            _invoiceId = value ?? "";
            if (int.TryParse(_invoiceId, out var id))
                _ = LoadAsync(id);
        }
    }

    public EditDraftInvoicePage(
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
        public int TaxID { get; set; }
        public string TaxCode { get; set; } = "";
        public string Description { get; set; } = "";
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal TaxRate { get; set; }

        public decimal LineAmount => Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
        public decimal LineTax => Math.Round(LineAmount * (TaxRate / 100m), 2, MidpointRounding.AwayFromZero);
        public decimal LineTotal => LineAmount + LineTax;
        public string LineInfo => $"{Description} | Qty {Quantity} @ {UnitPrice:N2} = {LineTotal:N2}";
    }

    private async Task LoadAsync(int id)
    {
        try
        {
            _invoice = await _db.Invoices
                .Include(i => i.Customer)
                .Include(i => i.Lines)
                .ThenInclude(l => l.TaxCode)
                .FirstOrDefaultAsync(i => i.InvoiceID == id);

            if (_invoice == null) 
            { 
                ErrorLabel.Text = "Invoice not found."; 
                ErrorLabel.IsVisible = true; 
                return; 
            }

            if (_invoice.Status != DocumentStatus.Draft) 
            { 
                ErrorLabel.Text = "Only Draft invoices can be edited here."; 
                ErrorLabel.IsVisible = true; 
                return; 
            }

            _customers = await _db.Customers.Where(c => c.Status == RecordStatus.Active).OrderBy(c => c.CustomerName).ToListAsync();
            _revAccounts = await _db.ChartOfAccounts
                .Where(a => a.AccountType == AccountType.Revenue && a.Status == RecordStatus.Active)
                .OrderBy(a => a.AccountCode)
                .ToListAsync();
            _taxCodes = await _db.TaxCodes
                .Where(t => t.Status == RecordStatus.Active && (t.TaxType == TaxType.OutputVAT || t.TaxType == TaxType.ZeroRated || t.TaxType == TaxType.Exempt))
                .OrderBy(t => t.Code)
                .ToListAsync();

            // Set up pickers
            CustomerPicker.ItemsSource = _customers.Select(c => c.CustomerName).ToList();
            if (_invoice.CustomerID > 0)
            {
                var custIndex = _customers.FindIndex(c => c.CustomerID == _invoice.CustomerID);
                if (custIndex >= 0) CustomerPicker.SelectedIndex = custIndex;
            }

            AccountPicker.ItemsSource = _revAccounts.Select(a => $"{a.AccountCode} - {a.AccountName}").ToList();
            TaxPicker.ItemsSource = _taxCodes.Select(t => t.Code).ToList();

            // Load dates
            InvoiceDatePicker.Date = _invoice.IssueDate.ToDateTime(TimeOnly.MinValue);
            DueDatePicker.Date = _invoice.DueDate.ToDateTime(TimeOnly.MinValue);

            // Load lines with tax rates
            _lines = _invoice.Lines.Select(l => new LineVm 
            { 
                AccountID = l.AccountID, 
                AccountCode = _revAccounts.FirstOrDefault(a => a.AccountID == l.AccountID)?.AccountCode ?? "",
                TaxID = l.TaxID, 
                TaxCode = l.TaxCode?.Code ?? "",
                TaxRate = l.TaxCode?.Rate ?? 0,
                Description = l.Description, 
                Quantity = l.Quantity, 
                UnitPrice = l.UnitPrice 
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
        if (_invoice == null) return;
        var custName = _invoice.CustomerID > 0 
            ? _customers.FirstOrDefault(c => c.CustomerID == _invoice.CustomerID)?.CustomerName ?? "-" 
            : "-";
        HeaderLabel.Text = $"Invoice: {_invoice.InvoiceNumber}\nCustomer: {custName}\nStatus: {_invoice.Status}";
    }

    private void RefreshTotals()
    {
        decimal subtotal = _lines.Sum(l => l.LineAmount);
        decimal totalTax = _lines.Sum(l => l.LineTax);
        decimal netTotal = subtotal + totalTax;

        TotalsLabel.Text = $"Subtotal: {subtotal:N2}\nVAT/Tax: {totalTax:N2}\nNet Total: {netTotal:N2}";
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

        var accIdx = _revAccounts.FindIndex(a => a.AccountID == line.AccountID);
        if (accIdx >= 0) AccountPicker.SelectedIndex = accIdx;

        var taxIdx = _taxCodes.FindIndex(t => t.TaxID == line.TaxID);
        if (taxIdx >= 0) TaxPicker.SelectedIndex = taxIdx;

        DescEntry.Text = line.Description;
        QtyEntry.Text = line.Quantity.ToString("F2");
        PriceEntry.Text = line.UnitPrice.ToString("F2");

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
        TaxPicker.SelectedIndex = -1;
        DescEntry.Text = "";
        QtyEntry.Text = "1";
        PriceEntry.Text = "0";
    }

    private void OnAddLineClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (!MauiValidationHelper.ValidatePickerSelection(AccountPicker.SelectedIndex, "Revenue Account", out var accError))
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

        if (!MauiValidationHelper.ValidatePositiveDecimal(QtyEntry.Text?.Trim(), "Quantity", out var qty, out var qtyError))
        {
            ErrorLabel.Text = qtyError;
            ErrorLabel.IsVisible = true;
            return;
        }

        if (!MauiValidationHelper.ValidateNonNegativeDecimal(PriceEntry.Text?.Trim(), "Unit Price", out var price, out var priceError))
        {
            ErrorLabel.Text = priceError;
            ErrorLabel.IsVisible = true;
            return;
        }

        var account = _revAccounts[AccountPicker.SelectedIndex];
        var taxCode = _taxCodes[TaxPicker.SelectedIndex];
        var desc = string.IsNullOrWhiteSpace(DescEntry.Text) ? "Line" : DescEntry.Text.Trim();

        var newLine = new LineVm
        {
            AccountID = account.AccountID,
            AccountCode = account.AccountCode,
            TaxID = taxCode.TaxID,
            TaxCode = taxCode.Code,
            TaxRate = taxCode.Rate,
            Description = desc,
            Quantity = qty,
            UnitPrice = price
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
        if (_invoice == null || _invoice.Status != DocumentStatus.Draft) return;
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

        if (!TryReadHeader(out var customerId, out var issueDate, out var dueDate, out var validationError))
        {
            ErrorLabel.Text = validationError;
            ErrorLabel.IsVisible = true;
            return;
        }

        if (sender is Button btn) btn.IsEnabled = false;
        try
        {
            _invoice = await _receivablesPayables.UpdateDraftInvoiceAsync(
                _invoice.InvoiceID,
                customerId,
                issueDate,
                dueDate,
                ToLineInputs(),
                _session.CurrentUser.UserID);

            await DisplayAlert("Success", "Draft invoice saved.", "OK");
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
        if (_invoice == null || _invoice.Status != DocumentStatus.Draft) return;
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

        if (!TryReadHeader(out var customerId, out var issueDate, out var dueDate, out var validationError))
        {
            ErrorLabel.Text = validationError;
            ErrorLabel.IsVisible = true;
            return;
        }

        var confirmed = await DisplayAlert(
            "Confirm",
            $"Post invoice {_invoice.InvoiceNumber}?\n" +
            $"Subtotal: {_lines.Sum(l => l.LineAmount):N2}\n" +
            $"VAT: {_lines.Sum(l => l.LineTax):N2}\n" +
            $"Total: {_lines.Sum(l => l.LineTotal):N2}",
            "Post",
            "Cancel");
        if (!confirmed) return;

        if (sender is Button btn) btn.IsEnabled = false;
        try
        {
            _invoice = await _receivablesPayables.UpdateDraftInvoiceAsync(
                _invoice.InvoiceID,
                customerId,
                issueDate,
                dueDate,
                ToLineInputs(),
                _session.CurrentUser.UserID);
            await _receivablesPayables.PostInvoiceAsync(
                _invoice.InvoiceID, _session.CurrentUser.UserID);

            await DisplayAlert("Success", "Invoice posted.", "OK");
            await Shell.Current.GoToAsync("//InvoicesPage");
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
        out int customerId,
        out DateOnly issueDate,
        out DateOnly dueDate,
        out string errorMessage)
    {
        customerId = 0;
        issueDate = default;
        dueDate = default;

        if (!MauiValidationHelper.ValidatePickerSelection(
                CustomerPicker.SelectedIndex, "Customer", out errorMessage))
            return false;

        var issueDateTime = InvoiceDatePicker.Date ?? DateTime.MinValue;
        var dueDateTime = DueDatePicker.Date ?? DateTime.MinValue;

        if (!MauiValidationHelper.ValidateDate(issueDateTime, "Issue Date", out errorMessage))
            return false;
        if (!MauiValidationHelper.ValidateDate(dueDateTime, "Due Date", out errorMessage))
            return false;
        if (!MauiValidationHelper.ValidateDateOrdering(issueDateTime, dueDateTime, out errorMessage))
            return false;

        customerId = _customers[CustomerPicker.SelectedIndex].CustomerID;
        issueDate = DateOnly.FromDateTime(issueDateTime);
        dueDate = DateOnly.FromDateTime(dueDateTime);
        return true;
    }

    private List<InvoiceLineInput> ToLineInputs() => _lines
        .Select(l => new InvoiceLineInput(
            l.AccountID, l.TaxID, l.Description, l.Quantity, l.UnitPrice))
        .ToList();

    private async void OnVoidClicked(object sender, EventArgs e)
    {
        if (_invoice == null || _invoice.Status != DocumentStatus.Draft) return;

        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        // Show confirmation
        var confirmed = await DisplayAlert("Confirm", $"Void invoice {_invoice.InvoiceNumber}? This cannot be undone.", "Void", "Cancel");
        if (!confirmed) return;

        try
        {
            _invoice = await _receivablesPayables.VoidDraftInvoiceAsync(
                _invoice.InvoiceID, _session.CurrentUser.UserID);

            await DisplayAlert("Success", "Invoice voided.", "OK");
            await Shell.Current.GoToAsync("//InvoicesPage");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed: {ex.InnerException?.Message ?? ex.Message}", "OK");
        }
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//InvoicesPage");
    }
}
