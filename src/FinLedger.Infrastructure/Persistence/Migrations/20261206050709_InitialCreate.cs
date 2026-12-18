using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinLedger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ALERT_RULES",
                columns: table => new
                {
                    RuleID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RuleCode = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    RuleName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ThresholdValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Severity = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TargetRole = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ALERT_RULES", x => x.RuleID);
                });

            migrationBuilder.CreateTable(
                name: "CHART_OF_ACCOUNTS",
                columns: table => new
                {
                    AccountID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AccountCode = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    AccountName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AccountType = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ParentAccountID = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CHART_OF_ACCOUNTS", x => x.AccountID);
                    table.ForeignKey(
                        name: "FK_CHART_OF_ACCOUNTS_CHART_OF_ACCOUNTS_ParentAccountID",
                        column: x => x.ParentAccountID,
                        principalTable: "CHART_OF_ACCOUNTS",
                        principalColumn: "AccountID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CUSTOMERS",
                columns: table => new
                {
                    CustomerID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerCode = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    CustomerName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TaxID = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Email = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ContactNo = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Address = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PaymentTerms = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CUSTOMERS", x => x.CustomerID);
                });

            migrationBuilder.CreateTable(
                name: "DEPARTMENTS",
                columns: table => new
                {
                    DepartmentID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DepartmentCode = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    DepartmentName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DEPARTMENTS", x => x.DepartmentID);
                });

            migrationBuilder.CreateTable(
                name: "FISCAL_PERIODS",
                columns: table => new
                {
                    PeriodID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PeriodName = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FISCAL_PERIODS", x => x.PeriodID);
                });

            migrationBuilder.CreateTable(
                name: "VENDORS",
                columns: table => new
                {
                    VendorID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VendorCode = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    VendorName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TaxID = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Email = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ContactNo = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Address = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PaymentTerms = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VENDORS", x => x.VendorID);
                });

            migrationBuilder.CreateTable(
                name: "TAX_CODES",
                columns: table => new
                {
                    TaxID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TaxCode = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    TaxName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TaxType = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    AccountID = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TAX_CODES", x => x.TaxID);
                    table.ForeignKey(
                        name: "FK_TAX_CODES_CHART_OF_ACCOUNTS_AccountID",
                        column: x => x.AccountID,
                        principalTable: "CHART_OF_ACCOUNTS",
                        principalColumn: "AccountID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "USERS",
                columns: table => new
                {
                    UserID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FullName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DepartmentID = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    FailedAttempts = table.Column<int>(type: "int", nullable: false),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastLoginAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ThemePreference = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_USERS", x => x.UserID);
                    table.ForeignKey(
                        name: "FK_USERS_DEPARTMENTS_DepartmentID",
                        column: x => x.DepartmentID,
                        principalTable: "DEPARTMENTS",
                        principalColumn: "DepartmentID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BUDGETS",
                columns: table => new
                {
                    BudgetID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PeriodID = table.Column<int>(type: "int", nullable: false),
                    AccountID = table.Column<int>(type: "int", nullable: false),
                    DepartmentID = table.Column<int>(type: "int", nullable: false),
                    BudgetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BUDGETS", x => x.BudgetID);
                    table.ForeignKey(
                        name: "FK_BUDGETS_CHART_OF_ACCOUNTS_AccountID",
                        column: x => x.AccountID,
                        principalTable: "CHART_OF_ACCOUNTS",
                        principalColumn: "AccountID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BUDGETS_DEPARTMENTS_DepartmentID",
                        column: x => x.DepartmentID,
                        principalTable: "DEPARTMENTS",
                        principalColumn: "DepartmentID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BUDGETS_FISCAL_PERIODS_PeriodID",
                        column: x => x.PeriodID,
                        principalTable: "FISCAL_PERIODS",
                        principalColumn: "PeriodID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AUDIT_LOGS",
                columns: table => new
                {
                    LogID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EntityName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EntityID = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ActionType = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    UserID = table.Column<int>(type: "int", nullable: false),
                    DateRecorded = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OldValues = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NewValues = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AUDIT_LOGS", x => x.LogID);
                    table.ForeignKey(
                        name: "FK_AUDIT_LOGS_USERS_UserID",
                        column: x => x.UserID,
                        principalTable: "USERS",
                        principalColumn: "UserID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JOURNAL_ENTRIES",
                columns: table => new
                {
                    JournalEntryID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EntryNumber = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    PostingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReversesEntryID = table.Column<int>(type: "int", nullable: true),
                    UserID = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JOURNAL_ENTRIES", x => x.JournalEntryID);
                    table.ForeignKey(
                        name: "FK_JOURNAL_ENTRIES_JOURNAL_ENTRIES_ReversesEntryID",
                        column: x => x.ReversesEntryID,
                        principalTable: "JOURNAL_ENTRIES",
                        principalColumn: "JournalEntryID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JOURNAL_ENTRIES_USERS_UserID",
                        column: x => x.UserID,
                        principalTable: "USERS",
                        principalColumn: "UserID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SYSTEM_ALERTS",
                columns: table => new
                {
                    AlertID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RuleID = table.Column<int>(type: "int", nullable: false),
                    UserID = table.Column<int>(type: "int", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DetailsAndSuggestions = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsDismissed = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DateCreated = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SYSTEM_ALERTS", x => x.AlertID);
                    table.ForeignKey(
                        name: "FK_SYSTEM_ALERTS_ALERT_RULES_RuleID",
                        column: x => x.RuleID,
                        principalTable: "ALERT_RULES",
                        principalColumn: "RuleID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SYSTEM_ALERTS_USERS_UserID",
                        column: x => x.UserID,
                        principalTable: "USERS",
                        principalColumn: "UserID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BILLS",
                columns: table => new
                {
                    BillID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BillNumber = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    VendorID = table.Column<int>(type: "int", nullable: false),
                    BillDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    WithholdingTaxID = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    JournalEntryID = table.Column<int>(type: "int", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BILLS", x => x.BillID);
                    table.ForeignKey(
                        name: "FK_BILLS_JOURNAL_ENTRIES_JournalEntryID",
                        column: x => x.JournalEntryID,
                        principalTable: "JOURNAL_ENTRIES",
                        principalColumn: "JournalEntryID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BILLS_TAX_CODES_WithholdingTaxID",
                        column: x => x.WithholdingTaxID,
                        principalTable: "TAX_CODES",
                        principalColumn: "TaxID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BILLS_VENDORS_VendorID",
                        column: x => x.VendorID,
                        principalTable: "VENDORS",
                        principalColumn: "VendorID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EXPENSE_CLAIMS",
                columns: table => new
                {
                    ClaimID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClaimNumber = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    UserID = table.Column<int>(type: "int", nullable: false),
                    SubmissionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ApproverID = table.Column<int>(type: "int", nullable: true),
                    ApprovalNotes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    JournalEntryID = table.Column<int>(type: "int", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EXPENSE_CLAIMS", x => x.ClaimID);
                    table.ForeignKey(
                        name: "FK_EXPENSE_CLAIMS_JOURNAL_ENTRIES_JournalEntryID",
                        column: x => x.JournalEntryID,
                        principalTable: "JOURNAL_ENTRIES",
                        principalColumn: "JournalEntryID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EXPENSE_CLAIMS_USERS_ApproverID",
                        column: x => x.ApproverID,
                        principalTable: "USERS",
                        principalColumn: "UserID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EXPENSE_CLAIMS_USERS_UserID",
                        column: x => x.UserID,
                        principalTable: "USERS",
                        principalColumn: "UserID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "INVOICES",
                columns: table => new
                {
                    InvoiceID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    CustomerID = table.Column<int>(type: "int", nullable: false),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    JournalEntryID = table.Column<int>(type: "int", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_INVOICES", x => x.InvoiceID);
                    table.ForeignKey(
                        name: "FK_INVOICES_CUSTOMERS_CustomerID",
                        column: x => x.CustomerID,
                        principalTable: "CUSTOMERS",
                        principalColumn: "CustomerID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_INVOICES_JOURNAL_ENTRIES_JournalEntryID",
                        column: x => x.JournalEntryID,
                        principalTable: "JOURNAL_ENTRIES",
                        principalColumn: "JournalEntryID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JOURNAL_LINES",
                columns: table => new
                {
                    JournalLineID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    JournalEntryID = table.Column<int>(type: "int", nullable: false),
                    AccountID = table.Column<int>(type: "int", nullable: false),
                    DepartmentID = table.Column<int>(type: "int", nullable: true),
                    Debit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Credit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JOURNAL_LINES", x => x.JournalLineID);
                    table.ForeignKey(
                        name: "FK_JOURNAL_LINES_CHART_OF_ACCOUNTS_AccountID",
                        column: x => x.AccountID,
                        principalTable: "CHART_OF_ACCOUNTS",
                        principalColumn: "AccountID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JOURNAL_LINES_DEPARTMENTS_DepartmentID",
                        column: x => x.DepartmentID,
                        principalTable: "DEPARTMENTS",
                        principalColumn: "DepartmentID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JOURNAL_LINES_JOURNAL_ENTRIES_JournalEntryID",
                        column: x => x.JournalEntryID,
                        principalTable: "JOURNAL_ENTRIES",
                        principalColumn: "JournalEntryID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BILL_LINES",
                columns: table => new
                {
                    BillLineID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BillID = table.Column<int>(type: "int", nullable: false),
                    AccountID = table.Column<int>(type: "int", nullable: false),
                    DepartmentID = table.Column<int>(type: "int", nullable: true),
                    TaxID = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BILL_LINES", x => x.BillLineID);
                    table.ForeignKey(
                        name: "FK_BILL_LINES_BILLS_BillID",
                        column: x => x.BillID,
                        principalTable: "BILLS",
                        principalColumn: "BillID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BILL_LINES_CHART_OF_ACCOUNTS_AccountID",
                        column: x => x.AccountID,
                        principalTable: "CHART_OF_ACCOUNTS",
                        principalColumn: "AccountID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BILL_LINES_DEPARTMENTS_DepartmentID",
                        column: x => x.DepartmentID,
                        principalTable: "DEPARTMENTS",
                        principalColumn: "DepartmentID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BILL_LINES_TAX_CODES_TaxID",
                        column: x => x.TaxID,
                        principalTable: "TAX_CODES",
                        principalColumn: "TaxID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EXPENSE_LINES",
                columns: table => new
                {
                    ExpenseLineID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClaimID = table.Column<int>(type: "int", nullable: false),
                    AccountID = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReceiptPath = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EXPENSE_LINES", x => x.ExpenseLineID);
                    table.ForeignKey(
                        name: "FK_EXPENSE_LINES_CHART_OF_ACCOUNTS_AccountID",
                        column: x => x.AccountID,
                        principalTable: "CHART_OF_ACCOUNTS",
                        principalColumn: "AccountID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EXPENSE_LINES_EXPENSE_CLAIMS_ClaimID",
                        column: x => x.ClaimID,
                        principalTable: "EXPENSE_CLAIMS",
                        principalColumn: "ClaimID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "INVOICE_LINES",
                columns: table => new
                {
                    InvoiceLineID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InvoiceID = table.Column<int>(type: "int", nullable: false),
                    AccountID = table.Column<int>(type: "int", nullable: false),
                    TaxID = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_INVOICE_LINES", x => x.InvoiceLineID);
                    table.ForeignKey(
                        name: "FK_INVOICE_LINES_CHART_OF_ACCOUNTS_AccountID",
                        column: x => x.AccountID,
                        principalTable: "CHART_OF_ACCOUNTS",
                        principalColumn: "AccountID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_INVOICE_LINES_INVOICES_InvoiceID",
                        column: x => x.InvoiceID,
                        principalTable: "INVOICES",
                        principalColumn: "InvoiceID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_INVOICE_LINES_TAX_CODES_TaxID",
                        column: x => x.TaxID,
                        principalTable: "TAX_CODES",
                        principalColumn: "TaxID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PAYMENTS",
                columns: table => new
                {
                    PaymentID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentNumber = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaymentMethod = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReferenceNo = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AccountID = table.Column<int>(type: "int", nullable: false),
                    InvoiceID = table.Column<int>(type: "int", nullable: true),
                    BillID = table.Column<int>(type: "int", nullable: true),
                    JournalEntryID = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PAYMENTS", x => x.PaymentID);
                    table.ForeignKey(
                        name: "FK_PAYMENTS_BILLS_BillID",
                        column: x => x.BillID,
                        principalTable: "BILLS",
                        principalColumn: "BillID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PAYMENTS_CHART_OF_ACCOUNTS_AccountID",
                        column: x => x.AccountID,
                        principalTable: "CHART_OF_ACCOUNTS",
                        principalColumn: "AccountID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PAYMENTS_INVOICES_InvoiceID",
                        column: x => x.InvoiceID,
                        principalTable: "INVOICES",
                        principalColumn: "InvoiceID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PAYMENTS_JOURNAL_ENTRIES_JournalEntryID",
                        column: x => x.JournalEntryID,
                        principalTable: "JOURNAL_ENTRIES",
                        principalColumn: "JournalEntryID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ALERT_RULES_RuleCode",
                table: "ALERT_RULES",
                column: "RuleCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AUDIT_LOGS_UserID",
                table: "AUDIT_LOGS",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_BILL_LINES_AccountID",
                table: "BILL_LINES",
                column: "AccountID");

            migrationBuilder.CreateIndex(
                name: "IX_BILL_LINES_BillID",
                table: "BILL_LINES",
                column: "BillID");

            migrationBuilder.CreateIndex(
                name: "IX_BILL_LINES_DepartmentID",
                table: "BILL_LINES",
                column: "DepartmentID");

            migrationBuilder.CreateIndex(
                name: "IX_BILL_LINES_TaxID",
                table: "BILL_LINES",
                column: "TaxID");

            migrationBuilder.CreateIndex(
                name: "IX_BILLS_JournalEntryID",
                table: "BILLS",
                column: "JournalEntryID");

            migrationBuilder.CreateIndex(
                name: "IX_BILLS_VendorID_BillNumber",
                table: "BILLS",
                columns: new[] { "VendorID", "BillNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BILLS_WithholdingTaxID",
                table: "BILLS",
                column: "WithholdingTaxID");

            migrationBuilder.CreateIndex(
                name: "IX_BUDGETS_AccountID",
                table: "BUDGETS",
                column: "AccountID");

            migrationBuilder.CreateIndex(
                name: "IX_BUDGETS_DepartmentID",
                table: "BUDGETS",
                column: "DepartmentID");

            migrationBuilder.CreateIndex(
                name: "IX_BUDGETS_PeriodID_AccountID_DepartmentID",
                table: "BUDGETS",
                columns: new[] { "PeriodID", "AccountID", "DepartmentID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CHART_OF_ACCOUNTS_AccountCode",
                table: "CHART_OF_ACCOUNTS",
                column: "AccountCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CHART_OF_ACCOUNTS_ParentAccountID",
                table: "CHART_OF_ACCOUNTS",
                column: "ParentAccountID");

            migrationBuilder.CreateIndex(
                name: "IX_CUSTOMERS_CustomerCode",
                table: "CUSTOMERS",
                column: "CustomerCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DEPARTMENTS_DepartmentCode",
                table: "DEPARTMENTS",
                column: "DepartmentCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EXPENSE_CLAIMS_ApproverID",
                table: "EXPENSE_CLAIMS",
                column: "ApproverID");

            migrationBuilder.CreateIndex(
                name: "IX_EXPENSE_CLAIMS_ClaimNumber",
                table: "EXPENSE_CLAIMS",
                column: "ClaimNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EXPENSE_CLAIMS_JournalEntryID",
                table: "EXPENSE_CLAIMS",
                column: "JournalEntryID");

            migrationBuilder.CreateIndex(
                name: "IX_EXPENSE_CLAIMS_UserID",
                table: "EXPENSE_CLAIMS",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_EXPENSE_LINES_AccountID",
                table: "EXPENSE_LINES",
                column: "AccountID");

            migrationBuilder.CreateIndex(
                name: "IX_EXPENSE_LINES_ClaimID",
                table: "EXPENSE_LINES",
                column: "ClaimID");

            migrationBuilder.CreateIndex(
                name: "IX_FISCAL_PERIODS_PeriodName",
                table: "FISCAL_PERIODS",
                column: "PeriodName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_INVOICE_LINES_AccountID",
                table: "INVOICE_LINES",
                column: "AccountID");

            migrationBuilder.CreateIndex(
                name: "IX_INVOICE_LINES_InvoiceID",
                table: "INVOICE_LINES",
                column: "InvoiceID");

            migrationBuilder.CreateIndex(
                name: "IX_INVOICE_LINES_TaxID",
                table: "INVOICE_LINES",
                column: "TaxID");

            migrationBuilder.CreateIndex(
                name: "IX_INVOICES_CustomerID",
                table: "INVOICES",
                column: "CustomerID");

            migrationBuilder.CreateIndex(
                name: "IX_INVOICES_InvoiceNumber",
                table: "INVOICES",
                column: "InvoiceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_INVOICES_JournalEntryID",
                table: "INVOICES",
                column: "JournalEntryID");

            migrationBuilder.CreateIndex(
                name: "IX_JOURNAL_ENTRIES_EntryNumber",
                table: "JOURNAL_ENTRIES",
                column: "EntryNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JOURNAL_ENTRIES_ReversesEntryID",
                table: "JOURNAL_ENTRIES",
                column: "ReversesEntryID");

            migrationBuilder.CreateIndex(
                name: "IX_JOURNAL_ENTRIES_UserID",
                table: "JOURNAL_ENTRIES",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_JOURNAL_LINES_AccountID",
                table: "JOURNAL_LINES",
                column: "AccountID");

            migrationBuilder.CreateIndex(
                name: "IX_JOURNAL_LINES_DepartmentID",
                table: "JOURNAL_LINES",
                column: "DepartmentID");

            migrationBuilder.CreateIndex(
                name: "IX_JOURNAL_LINES_JournalEntryID",
                table: "JOURNAL_LINES",
                column: "JournalEntryID");

            migrationBuilder.CreateIndex(
                name: "IX_PAYMENTS_AccountID",
                table: "PAYMENTS",
                column: "AccountID");

            migrationBuilder.CreateIndex(
                name: "IX_PAYMENTS_BillID",
                table: "PAYMENTS",
                column: "BillID");

            migrationBuilder.CreateIndex(
                name: "IX_PAYMENTS_InvoiceID",
                table: "PAYMENTS",
                column: "InvoiceID");

            migrationBuilder.CreateIndex(
                name: "IX_PAYMENTS_JournalEntryID",
                table: "PAYMENTS",
                column: "JournalEntryID");

            migrationBuilder.CreateIndex(
                name: "IX_PAYMENTS_PaymentNumber",
                table: "PAYMENTS",
                column: "PaymentNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SYSTEM_ALERTS_RuleID",
                table: "SYSTEM_ALERTS",
                column: "RuleID");

            migrationBuilder.CreateIndex(
                name: "IX_SYSTEM_ALERTS_UserID",
                table: "SYSTEM_ALERTS",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_TAX_CODES_AccountID",
                table: "TAX_CODES",
                column: "AccountID");

            migrationBuilder.CreateIndex(
                name: "IX_TAX_CODES_TaxCode",
                table: "TAX_CODES",
                column: "TaxCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_USERS_DepartmentID",
                table: "USERS",
                column: "DepartmentID");

            migrationBuilder.CreateIndex(
                name: "IX_USERS_UserName",
                table: "USERS",
                column: "UserName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VENDORS_VendorCode",
                table: "VENDORS",
                column: "VendorCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AUDIT_LOGS");

            migrationBuilder.DropTable(
                name: "BILL_LINES");

            migrationBuilder.DropTable(
                name: "BUDGETS");

            migrationBuilder.DropTable(
                name: "EXPENSE_LINES");

            migrationBuilder.DropTable(
                name: "INVOICE_LINES");

            migrationBuilder.DropTable(
                name: "JOURNAL_LINES");

            migrationBuilder.DropTable(
                name: "PAYMENTS");

            migrationBuilder.DropTable(
                name: "SYSTEM_ALERTS");

            migrationBuilder.DropTable(
                name: "FISCAL_PERIODS");

            migrationBuilder.DropTable(
                name: "EXPENSE_CLAIMS");

            migrationBuilder.DropTable(
                name: "BILLS");

            migrationBuilder.DropTable(
                name: "INVOICES");

            migrationBuilder.DropTable(
                name: "ALERT_RULES");

            migrationBuilder.DropTable(
                name: "TAX_CODES");

            migrationBuilder.DropTable(
                name: "VENDORS");

            migrationBuilder.DropTable(
                name: "CUSTOMERS");

            migrationBuilder.DropTable(
                name: "JOURNAL_ENTRIES");

            migrationBuilder.DropTable(
                name: "CHART_OF_ACCOUNTS");

            migrationBuilder.DropTable(
                name: "USERS");

            migrationBuilder.DropTable(
                name: "DEPARTMENTS");
        }
    }
}
