using FinLedger.Application.DTOs;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;

namespace FinLedger.Application.Services;

/// <summary>
/// Philippine statutory constants and calculation helpers shared by the
/// reporting, exporting and compliance surfaces.
/// </summary>
public static class BirCompliance
{
    /// <summary>Registered seller details printed on BIR documents.</summary>
    public const string CompanyRegisteredName = "FinLedger Enterprise Solutions, Inc.";
    public const string CompanyAddress = "Unit 1208, One Corporate Centre, Ortigas Center, Pasig City, Metro Manila";
    public const string CompanyTin = "123-456-789-000";

    /// <summary>Standard rejection message for BIR CAS / PFRS immutability.</summary>
    public const string PostedDocumentImmutableMessage =
        "Under BIR and PFRS rules, posted transactions are immutable and can only be corrected through an approved reversing entry.";

    /// <summary>
    /// Official BIR alphanumeric tax codes (ATC) for the withholding tax codes
    /// seeded by FinLedger. RR 2-98 as amended by RR 16-2023 / RR 11-2018.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> AtcByTaxCode =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["EWT1"] = "WI158",   // 1% on goods / merchandise
            ["EWT2"] = "WC157",   // 2% on services
            ["EWT5"] = "WC100",   // 5% on rentals
            ["EWT10"] = "WI011",  // 10% on professional fees
            ["WVAT5"] = "WB080"   // 5% withholding VAT
        };

    public static string? AtcFor(string taxCode) =>
        AtcByTaxCode.TryGetValue(taxCode, out var atc) ? atc : null;

    /// <summary>
    /// Validates a Philippine Taxpayer Identification Number. Accepts the
    /// 9-digit base TIN and the 12-digit branch-qualified TIN, with or without
    /// separators (for example <c>123-456-789-000</c> or <c>123456789000</c>).
    /// </summary>
    public static bool IsValidPhilippineTin(string? tin)
    {
        if (string.IsNullOrWhiteSpace(tin)) return false;
        var digits = new string(tin.Where(char.IsDigit).ToArray());
        if (digits.Length is not (9 or 12)) return false;

        // Reject placeholder / obviously invalid all-zero or repeated digits.
        if (digits.All(c => c == digits[0])) return false;
        return true;
    }

    /// <summary>Masks the middle TIN groups for privacy-safe public exports.</summary>
    public static string MaskTin(string? tin)
    {
        if (string.IsNullOrWhiteSpace(tin)) return string.Empty;
        var digits = new string(tin.Where(char.IsDigit).ToArray());
        if (digits.Length == 12)
            return $"{digits[..3]}-***-***-{digits[9..]}";
        if (digits.Length == 9)
            return $"{digits[..3]}-***-***";
        return "***";
    }

    /// <summary>
    /// BIR EOPT Act (RA 11976 / RR 7-2024) tax-base buckets for a customer
    /// invoice. The equation Vatable + Exempt + ZeroRated + VAT = Gross always
    /// holds because every bucket is rounded at line level.
    /// </summary>
    public static BirInvoiceTaxBreakdown CalculateInvoice(Invoice invoice)
    {
        decimal vatable = 0, exempt = 0, zeroRated = 0, vat = 0;
        foreach (var line in invoice.Lines)
        {
            var net = Math.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero);
            switch (line.TaxCode.TaxType)
            {
                case TaxType.OutputVAT:
                    vatable += net;
                    vat += Math.Round(net * (line.TaxCode.Rate / 100m), 2, MidpointRounding.AwayFromZero);
                    break;
                case TaxType.Exempt:
                    exempt += net;
                    break;
                case TaxType.ZeroRated:
                    zeroRated += net;
                    break;
            }
        }

        return new BirInvoiceTaxBreakdown(vatable, exempt, zeroRated, vat,
            vatable + exempt + zeroRated + vat);
    }

    /// <summary>
    /// BIR purchase buckets plus EWT/WVAT withholding and the net amount payable
    /// to the vendor (Gross − Withholding).
    /// </summary>
    public static BirBillTaxBreakdown CalculateBill(Bill bill)
    {
        decimal vatable = 0, exempt = 0, zeroRated = 0, inputVat = 0, netSubtotal = 0;
        foreach (var line in bill.Lines)
        {
            var net = Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero);
            netSubtotal += net;
            switch (line.TaxCode.TaxType)
            {
                case TaxType.InputVAT:
                    vatable += net;
                    inputVat += Math.Round(net * (line.TaxCode.Rate / 100m), 2, MidpointRounding.AwayFromZero);
                    break;
                case TaxType.Exempt:
                    exempt += net;
                    break;
                case TaxType.ZeroRated:
                    zeroRated += net;
                    break;
            }
        }

        var gross = vatable + exempt + zeroRated + inputVat;
        var withholding = bill.WithholdingTax is not null
            ? Math.Round(netSubtotal * (bill.WithholdingTax.Rate / 100m), 2, MidpointRounding.AwayFromZero)
            : 0m;

        return new BirBillTaxBreakdown(vatable, exempt, zeroRated, inputVat,
            withholding, gross - withholding, gross);
    }

    /// <summary>True when any invoice line carries 12% output VAT.</summary>
    public static bool IsVatableInvoice(Invoice invoice) =>
        invoice.Lines.Any(l => l.TaxCode.TaxType == TaxType.OutputVAT);

    /// <summary>True when any bill line carries input VAT.</summary>
    public static bool IsVatableBill(Bill bill) =>
        bill.Lines.Any(l => l.TaxCode.TaxType == TaxType.InputVAT);
}
