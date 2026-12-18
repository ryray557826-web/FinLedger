using ClosedXML.Excel;
using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FinLedger.Desktop.Services;

public static class ExportService
{
    static ExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        // QuestPDF 2026.9+ no longer probes installed fonts by default; the desktop
        // app renders with Segoe UI, which ships with Windows and is not copied
        // beside the executable. Opt back into system fonts for PDF generation.
        QuestPDF.Settings.UseSystemFonts = true;
    }

    public static void ExportToPdf(string filePath, string reportTitle, User user, string[] headers, List<string[]> rows, string? footerNote = null)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Segoe UI"));

                page.Header().BorderBottom(1.5f).BorderColor("#1F3864").PaddingBottom(10).Row(row =>
                {
                    row.RelativeItem().Column(col =>
                    {
                        col.Item().Text("FINLEDGER").FontSize(16).Bold().FontColor("#1F3864");
                        col.Item().Text("Accounting & Financial Management").FontSize(8.5f).FontColor("#475569");
                    });
                    row.RelativeItem().AlignRight().Column(col =>
                    {
                        col.Item().Text(reportTitle).FontSize(13).Bold().FontColor("#1F3864");
                        col.Item().Text($"Generated: {DateTime.Now:MMM dd, yyyy HH:mm}  |  {user.FullName} ({Theme.GetRoleDisplayName(user.Role)})").FontSize(8).FontColor("#64748B");
                    });
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols => { foreach (var _ in headers) cols.RelativeColumn(); });
                        table.Header(header =>
                        {
                            foreach (var h in headers)
                                header.Cell().Background("#1F3864").Padding(6).Text(h).Bold().FontColor("#FFFFFF").FontSize(8.5f);
                        });
                        for (int r = 0; r < rows.Count; r++)
                        {
                            var bg = r % 2 == 0 ? "#FFFFFF" : "#F8FAFC";
                            foreach (var cell in rows[r])
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text(cell);
                        }
                    });
                    if (!string.IsNullOrWhiteSpace(footerNote))
                        col.Item().PaddingTop(10).Text(footerNote).Bold().FontColor("#1F3864");
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("FinLedger ERP  •  Confidential Financial Report  •  Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages();
                });
            });
        }).GeneratePdf(filePath);
    }

    public static void ExportToExcel(string filePath, string reportTitle, User user, string[] headers, List<string[]> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Report");
        ws.Cell(1, 1).Value = "FinLedger — Accounting & Financial Management";
        ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#1F3864");
        ws.Cell(2, 1).Value = $"{reportTitle}  |  Generated: {DateTime.Now:MMM dd, yyyy HH:mm}  |  {user.FullName} ({Theme.GetRoleDisplayName(user.Role)})";

        int startRow = 4;
        for (int c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(startRow, c + 1);
            cell.Value = headers[c]; cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F3864");
        }
        for (int r = 0; r < rows.Count; r++)
        {
            for (int c = 0; c < headers.Length; c++)
            {
                var val = rows[r][c];
                var cell = ws.Cell(startRow + 1 + r, c + 1);
                if (decimal.TryParse(val.Replace("₱", "").Replace(",", "").Trim(), out var num))
                { cell.Value = num; cell.Style.NumberFormat.Format = "#,##0.00"; }
                else cell.Value = val;
            }
        }
        ws.Columns().AdjustToContents();
        wb.SaveAs(filePath);
    }

    /// <summary>
    /// BIR-compliant Tax Invoice PDF. Prints the registered seller block and
    /// the buyer TIN (middle digits masked), the invoice lines and the EOPT
    /// sales-tax summary box in <c>₱#,##0.00</c> format.
    /// </summary>
    public static void ExportTaxInvoicePdf(string filePath, Invoice invoice, User user)
    {
        var tax = BirCompliance.CalculateInvoice(invoice);
        var invoiceTotal = tax.GrossTotal;

        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Segoe UI"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(seller =>
                        {
                            seller.Item().Text(BirCompliance.CompanyRegisteredName).FontSize(13).Bold().FontColor("#1F3864");
                            seller.Item().Text(BirCompliance.CompanyAddress).FontSize(8).FontColor("#475569");
                            seller.Item().Text($"TIN: {BirCompliance.CompanyTin}   •   VAT Registered").FontSize(8).FontColor("#475569");
                        });
                        row.ConstantItem(190).AlignRight().Column(meta =>
                        {
                            meta.Item().Text("TAX INVOICE").FontSize(20).Bold().FontColor("#1F3864");
                            meta.Item().Text($"No. {invoice.InvoiceNumber}").FontSize(10).Bold();
                            meta.Item().Text($"Date: {invoice.IssueDate:MMM dd, yyyy}").FontSize(8).FontColor("#475569");
                            meta.Item().Text($"Due: {invoice.DueDate:MMM dd, yyyy}").FontSize(8).FontColor("#475569");
                            meta.Item().Text($"Status: {invoice.Status}").FontSize(8).FontColor("#475569");
                        });
                    });
                    col.Item().PaddingTop(10).LineHorizontal(1).LineColor("#1F3864");
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(buyer =>
                        {
                            buyer.Item().Text("SOLD TO / BUYER").FontSize(8).Bold().FontColor("#64748B");
                            buyer.Item().Text(invoice.Customer.CustomerName).FontSize(11).Bold();
                            buyer.Item().Text(invoice.Customer.Address ?? "Address on file").FontSize(8).FontColor("#475569");
                            buyer.Item().Text($"TIN: {BirCompliance.MaskTin(invoice.Customer.TaxID)}").FontSize(8).FontColor("#475569");
                        });
                        row.RelativeItem().AlignRight().Column(note =>
                        {
                            note.Item().Text("BIR EOPT ACT (RA 11976)").FontSize(8).Bold().FontColor("#2563EB");
                            note.Item().Text("This document is a registered Tax Invoice.").FontSize(8).FontColor("#475569");
                            note.Item().Text($"Prepared by: {user.FullName}").FontSize(8).FontColor("#475569");
                        });
                    });

                    col.Item().PaddingTop(14).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(4);
                            c.RelativeColumn(1);
                            c.RelativeColumn(2);
                            c.RelativeColumn(2);
                        });
                        table.Header(header =>
                        {
                            header.Cell().Background("#1F3864").Padding(5).Text("Description").Bold().FontColor("#FFFFFF").FontSize(8);
                            header.Cell().Background("#1F3864").Padding(5).Text("Qty").Bold().FontColor("#FFFFFF").FontSize(8);
                            header.Cell().Background("#1F3864").Padding(5).Text("Unit Price").Bold().FontColor("#FFFFFF").FontSize(8);
                            header.Cell().Background("#1F3864").Padding(5).Text("Amount").Bold().FontColor("#FFFFFF").FontSize(8);
                        });

                        foreach (var line in invoice.Lines)
                        {
                            var amount = Math.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero);
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text(line.Description);
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text($"{line.Quantity:N2}");
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text(Peso(line.UnitPrice));
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text(Peso(amount));
                        }
                    });

                    col.Item().PaddingTop(12).AlignRight().Width(280).Border(0.8f).BorderColor("#1F3864").Padding(10).Column(summary =>
                    {
                        summary.Item().Text("BIR EOPT TAX SUMMARY").FontSize(8).Bold().FontColor("#1F3864");
                        SummaryLine(summary, "VATable Sales", tax.VatableSales);
                        SummaryLine(summary, "VAT Exempt Sales", tax.VatExemptSales);
                        SummaryLine(summary, "Zero-Rated Sales", tax.ZeroRatedSales);
                        SummaryLine(summary, "VAT Amount (12%)", tax.VatAmount);
                        summary.Item().PaddingTop(4).LineHorizontal(0.8f).LineColor("#94A3B8");
                        summary.Item().PaddingTop(2).Row(r =>
                        {
                            r.RelativeItem().Text("Gross Total").Bold().FontSize(10);
                            r.ConstantItem(120).AlignRight().Text(Peso(invoiceTotal)).Bold().FontSize(10);
                        });
                    });

                    col.Item().PaddingTop(16).Text("This Tax Invoice is generated from the FinLedger BIR Computerized Accounting System and is immutable once posted. Corrections require an approved reversing entry.")
                        .FontSize(7.5f).FontColor("#64748B");
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("FinLedger ERP  •  TAX INVOICE  •  Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages();
                });
            });
        }).GeneratePdf(filePath);
    }

    /// <summary>
    /// BIR Form 2307 (Certificate of Creditable Tax Withheld) / 1601-EQ
    /// quarterly remittance schedule for one vendor and fiscal period.
    /// </summary>
    public static void ExportBir2307Pdf(string filePath, Bir2307Summary s, User user)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Segoe UI"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(payor =>
                        {
                            payor.Item().Text("BIR FORM 2307  /  1601-EQ").FontSize(8).Bold().FontColor("#2563EB");
                            payor.Item().Text("Certificate of Creditable Tax Withheld at Source").FontSize(14).Bold().FontColor("#1F3864");
                            payor.Item().Text(s.PeriodName).FontSize(9).FontColor("#475569");
                        });
                        row.ConstantItem(180).AlignRight().Column(meta =>
                        {
                            meta.Item().Text($"TIN: {BirCompliance.MaskTin(s.PayorTin)}").FontSize(8);
                            meta.Item().Text($"Generated: {DateTime.Now:MMM dd, yyyy}").FontSize(8).FontColor("#64748B");
                        });
                    });
                    col.Item().PaddingTop(10).LineHorizontal(1).LineColor("#1F3864");
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(payor =>
                        {
                            payor.Item().Text("PAYOR").FontSize(8).Bold().FontColor("#64748B");
                            payor.Item().Text(s.PayorName).FontSize(10).Bold();
                            payor.Item().Text(s.PayorAddress).FontSize(8).FontColor("#475569");
                        });
                        row.RelativeItem().Column(payee =>
                        {
                            payee.Item().Text("PAYEE").FontSize(8).Bold().FontColor("#64748B");
                            payee.Item().Text(s.PayeeName).FontSize(10).Bold();
                            payee.Item().Text(s.PayeeAddress).FontSize(8).FontColor("#475569");
                            payee.Item().Text($"TIN: {BirCompliance.MaskTin(s.PayeeTin)}").FontSize(8).FontColor("#475569");
                        });
                    });

                    col.Item().PaddingTop(14).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(2.4f);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1.6f);
                        });
                        table.Header(header =>
                        {
                            foreach (var h in new[] { "ATC", "Tax Code", "Income Payment", "Rate", "Tax Withheld" })
                                header.Cell().Background("#1F3864").Padding(6).Text(h).Bold().FontColor("#FFFFFF").FontSize(8.5f);
                        });
                        foreach (var line in s.Lines)
                        {
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text(line.ATC).Bold();
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text(line.TaxCode);
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text(Peso(line.IncomePayment));
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text($"{line.TaxRate:0.##}%");
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(5).Text(Peso(line.TaxWithheld));
                        }
                    });

                    col.Item().PaddingTop(12).AlignRight().Width(300).Border(0.8f).BorderColor("#1F3864").Padding(10).Column(totals =>
                    {
                        SummaryLine(totals, "Total Income Payment", s.TotalIncomePayment);
                        SummaryLine(totals, "Total Tax Withheld", s.TotalTaxWithheld);
                    });

                    col.Item().PaddingTop(16).Text("This certificate is issued under RR 2-98 as amended and reflects taxes actually withheld and remitted for the period.")
                        .FontSize(7.5f).FontColor("#64748B");
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("FinLedger ERP  •  BIR 2307 / 1601-EQ  •  Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages();
                });
            });
        }).GeneratePdf(filePath);
    }

    private static string Peso(decimal amount) => $"₱{amount:#,##0.00}";

    private static void SummaryLine(ColumnDescriptor column, string label, decimal amount)
    {
        column.Item().Row(r =>
        {
            r.RelativeItem().Text(label).FontSize(8.5f).FontColor("#334155");
            r.ConstantItem(120).AlignRight().Text(Peso(amount)).FontSize(8.5f);
        });
    }

    /// <summary>
    /// Role-appropriate summary name used by the header button, export dialog,
    /// file names and the generated PDF/Excel title. SuperAdmins see
    /// "Admin Summary", Accountants "Accountant Summary", and so on, so the
    /// action always matches the signed-in profile instead of a generic
    /// "Owner Summary".
    /// </summary>
    public static string SummaryTitleFor(UserRole role) => role switch
    {
        UserRole.SuperAdmin => "Admin Summary",
        UserRole.Accountant => "Accountant Summary",
        UserRole.FinanceManager => "Finance Summary",
        UserRole.Auditor => "Auditor Summary",
        UserRole.OfficeClerk => "Team Summary",
        _ => "Executive Summary"
    };

    /// <summary>Filesystem-safe stem for the role summary export.</summary>
    public static string SummaryFileStemFor(UserRole role) =>
        SummaryTitleFor(role).Replace(' ', '_');

    public static void ExportOwnerSummaryPdf(string filePath, User user, DashboardSnapshot s)
    {
        var headers = new[] { "Business Area", "Metric / Question", "Current Figure", "Plain-English Meaning & Action" };
        var rows = BuildOwnerSummaryRows(s);
        ExportToPdf(filePath, $"{SummaryTitleFor(user.Role)} — {s.CurrentPeriodName}", user, headers, rows,
            $"Bottom Line: Cash on hand is ₱{s.CashBalance:N2}, Next-Quarter Projected Spend is ₱{s.ProjectedNextQuarterSpend:N2} (vs ₱{s.NextQuarterBudgetCap:N2} cap), and Potential Cost Savings identified = ₱{s.TopSurgeSaving:N2}.");
    }

    public static void ExportOwnerSummaryExcel(string filePath, User user, DashboardSnapshot s)
    {
        var headers = new[] { "Business Area", "Metric / Question", "Current Figure", "Plain-English Meaning & Action" };
        ExportToExcel(filePath, $"{SummaryTitleFor(user.Role)} — {s.CurrentPeriodName}", user, headers, BuildOwnerSummaryRows(s));
    }

    private static List<string[]> BuildOwnerSummaryRows(DashboardSnapshot s) => new()
    {
        new[] { "1. Cash & Liquidity", "Cash & Bank Equivalents", $"₱{s.CashBalance:N2}", $"Available cash to cover obligations. Current Ratio = {s.CurrentRatio:N2}." },
        new[] { "2. Money Owed to Us", "Accounts Receivable (AR)", $"₱{s.ReceivablesBalance:N2}", "Total unpaid customer invoices expected to be collected." },
        new[] { "3. Money We Owe", "Accounts Payable (AP)", $"₱{s.PayablesBalance:N2}", "Total unpaid vendor bills (net of withholding taxes)." },
        new[] { "4. Budget Health", $"{s.CurrentPeriodName} Spend vs Budget", $"₱{s.QuarterActualSpend:N2} / ₱{s.QuarterBudget:N2}", $"{s.BudgetUtilizationPct:N1}% of quarterly budget used. Review departments above 80%." },
        new[] { "5. Cost Surge Alert", "Potential Cost Savings", $"₱{s.TopSurgeSaving:N2}", s.TopSurgeDrivers.Count > 0 ? $"Top driver: {s.TopSurgeDrivers[0].Driver} ({s.TopSurgeDrivers[0].Classification}). Renegotiate or defer." : "No active cost surge detected." },
        new[] { "6. Next-Quarter Outlook", "Projected Spend vs Budget Cap", $"₱{s.ProjectedNextQuarterSpend:N2} vs ₱{s.NextQuarterBudgetCap:N2}", $"Model reliability R² = {s.ProjectionRSquared?.ToString("F2") ?? "N/A"}. Adjust next-quarter cap or trim recurring costs." },
        new[] { "7. Tax Compliance", s.NetVatPosition >= 0 ? "Net VAT Payable" : "Excess Input VAT Credit", $"₱{Math.Abs(s.NetVatPosition):N2}", $"Output VAT ₱{s.OutputVat:N2} minus Input VAT ₱{s.InputVat:N2}. EWT/WVAT to remit: ₱{s.WithholdingTotal:N2}." },
        new[] { "8. Accounting Integrity", "General Ledger Status", s.TrialBalanceBalanced ? "Balanced" : "Needs Review", $"{s.DraftDocs} draft documents awaiting posting; {s.PendingApprovalClaims} expense claims waiting approval." }
    };
}
