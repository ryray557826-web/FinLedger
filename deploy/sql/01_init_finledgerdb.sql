/*
================================================================================
 FinLedgerDB - idempotent SQL Server initialisation
================================================================================
 Creates (when missing):
   * the FinLedgerDB database
   * every application table, primary/foreign key constraint and index used by
     FinLedger.Infrastructure.Persistence.FinLedgerDbContext
   * reporting views (trial balance, invoice/bill balances, budget vs actual)
   * the EF Core migration history row for the initial migration

 Safe to run repeatedly: existing objects are left untouched and no data is
 deleted. Run with SQLCMD mode enabled, or from the command line:

   sqlcmd -S .\SQLEXPRESS -E -b -i deploy\sql\01_init_finledgerdb.sql
================================================================================
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF DB_ID(N'FinLedgerDB') IS NULL
BEGIN
    PRINT N'Creating database FinLedgerDB...';
    CREATE DATABASE [FinLedgerDB];
END
GO

USE [FinLedgerDB];
GO

/* ---------------------------------------------------------------------------
   Core reference tables
--------------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.DEPARTMENTS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DEPARTMENTS
    (
        DepartmentID   int            IDENTITY(1,1) NOT NULL,
        DepartmentCode nvarchar(450)  NOT NULL,
        DepartmentName nvarchar(max)  NOT NULL,
        Status         nvarchar(max)  NOT NULL,
        CONSTRAINT PK_DEPARTMENTS PRIMARY KEY (DepartmentID)
    );
END
GO

IF OBJECT_ID(N'dbo.USERS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.USERS
    (
        UserID           int           IDENTITY(1,1) NOT NULL,
        FullName         nvarchar(max) NOT NULL,
        UserName         nvarchar(450) NOT NULL,
        PasswordHash     nvarchar(max) NOT NULL,
        Email            nvarchar(max) NOT NULL,
        Role             nvarchar(max) NOT NULL,
        DepartmentID     int           NULL,
        Status           nvarchar(max) NOT NULL,
        FailedAttempts   int           NOT NULL,
        LockedUntil      datetime2     NULL,
        LastLoginAt      datetime2     NULL,
        ThemePreference  nvarchar(max) NOT NULL,
        CONSTRAINT PK_USERS PRIMARY KEY (UserID),
        CONSTRAINT FK_USERS_DEPARTMENTS_DepartmentID
            FOREIGN KEY (DepartmentID) REFERENCES dbo.DEPARTMENTS (DepartmentID)
    );
END
GO

IF OBJECT_ID(N'dbo.FISCAL_PERIODS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FISCAL_PERIODS
    (
        PeriodID   int           IDENTITY(1,1) NOT NULL,
        PeriodName nvarchar(450) NOT NULL,
        StartDate  date          NOT NULL,
        EndDate    date          NOT NULL,
        Status     nvarchar(max) NOT NULL,
        CONSTRAINT PK_FISCAL_PERIODS PRIMARY KEY (PeriodID)
    );
END
GO

IF OBJECT_ID(N'dbo.CHART_OF_ACCOUNTS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CHART_OF_ACCOUNTS
    (
        AccountID       int           IDENTITY(1,1) NOT NULL,
        AccountCode     nvarchar(450) NOT NULL,
        AccountName     nvarchar(max) NOT NULL,
        AccountType     nvarchar(max) NOT NULL,
        ParentAccountID int           NULL,
        Status          nvarchar(max) NOT NULL,
        CONSTRAINT PK_CHART_OF_ACCOUNTS PRIMARY KEY (AccountID),
        CONSTRAINT FK_CHART_OF_ACCOUNTS_CHART_OF_ACCOUNTS_ParentAccountID
            FOREIGN KEY (ParentAccountID) REFERENCES dbo.CHART_OF_ACCOUNTS (AccountID)
    );
END
GO

IF OBJECT_ID(N'dbo.TAX_CODES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TAX_CODES
    (
        TaxID     int           IDENTITY(1,1) NOT NULL,
        TaxCode   nvarchar(450) NOT NULL,
        TaxName   nvarchar(max) NOT NULL,
        TaxType   nvarchar(max) NOT NULL,
        Rate      decimal(5,2)  NOT NULL,
        AccountID int           NULL,
        Status    nvarchar(max) NOT NULL,
        CONSTRAINT PK_TAX_CODES PRIMARY KEY (TaxID),
        CONSTRAINT FK_TAX_CODES_CHART_OF_ACCOUNTS_AccountID
            FOREIGN KEY (AccountID) REFERENCES dbo.CHART_OF_ACCOUNTS (AccountID)
    );
END
GO

IF OBJECT_ID(N'dbo.CUSTOMERS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CUSTOMERS
    (
        CustomerID   int           IDENTITY(1,1) NOT NULL,
        CustomerCode nvarchar(450) NOT NULL,
        CustomerName nvarchar(max) NOT NULL,
        TaxID        nvarchar(max) NULL,
        Email        nvarchar(max) NULL,
        ContactNo    nvarchar(max) NULL,
        Address      nvarchar(max) NULL,
        PaymentTerms int           NOT NULL,
        Status       nvarchar(max) NOT NULL,
        CONSTRAINT PK_CUSTOMERS PRIMARY KEY (CustomerID)
    );
END
GO

IF OBJECT_ID(N'dbo.VENDORS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.VENDORS
    (
        VendorID     int           IDENTITY(1,1) NOT NULL,
        VendorCode   nvarchar(450) NOT NULL,
        VendorName   nvarchar(max) NOT NULL,
        TaxID        nvarchar(max) NULL,
        Email        nvarchar(max) NULL,
        ContactNo    nvarchar(max) NULL,
        Address      nvarchar(max) NULL,
        PaymentTerms int           NOT NULL,
        Status       nvarchar(max) NOT NULL,
        CONSTRAINT PK_VENDORS PRIMARY KEY (VendorID)
    );
END
GO

IF OBJECT_ID(N'dbo.ALERT_RULES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ALERT_RULES
    (
        RuleID         int            IDENTITY(1,1) NOT NULL,
        RuleCode       nvarchar(450)  NOT NULL,
        RuleName       nvarchar(max)  NOT NULL,
        ThresholdValue decimal(18,2)  NOT NULL,
        Severity       nvarchar(max)  NOT NULL,
        TargetRole     nvarchar(max)  NOT NULL,
        Status         nvarchar(max)  NOT NULL,
        CONSTRAINT PK_ALERT_RULES PRIMARY KEY (RuleID)
    );
END
GO

/* ---------------------------------------------------------------------------
   General ledger
--------------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.JOURNAL_ENTRIES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.JOURNAL_ENTRIES
    (
        JournalEntryID  int           IDENTITY(1,1) NOT NULL,
        EntryNumber     nvarchar(450) NOT NULL,
        PostingDate     date          NOT NULL,
        Description     nvarchar(max) NOT NULL,
        Status          nvarchar(max) NOT NULL,
        ReversesEntryID int           NULL,
        UserID          int           NOT NULL,
        Version         int           NOT NULL,
        CONSTRAINT PK_JOURNAL_ENTRIES PRIMARY KEY (JournalEntryID),
        CONSTRAINT FK_JOURNAL_ENTRIES_JOURNAL_ENTRIES_ReversesEntryID
            FOREIGN KEY (ReversesEntryID) REFERENCES dbo.JOURNAL_ENTRIES (JournalEntryID),
        CONSTRAINT FK_JOURNAL_ENTRIES_USERS_UserID
            FOREIGN KEY (UserID) REFERENCES dbo.USERS (UserID)
    );
END
GO

IF OBJECT_ID(N'dbo.JOURNAL_LINES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.JOURNAL_LINES
    (
        JournalLineID  int           IDENTITY(1,1) NOT NULL,
        JournalEntryID int           NOT NULL,
        AccountID      int           NOT NULL,
        DepartmentID   int           NULL,
        Debit          decimal(18,2) NOT NULL,
        Credit         decimal(18,2) NOT NULL,
        CONSTRAINT PK_JOURNAL_LINES PRIMARY KEY (JournalLineID),
        CONSTRAINT FK_JOURNAL_LINES_JOURNAL_ENTRIES_JournalEntryID
            FOREIGN KEY (JournalEntryID) REFERENCES dbo.JOURNAL_ENTRIES (JournalEntryID) ON DELETE CASCADE,
        CONSTRAINT FK_JOURNAL_LINES_CHART_OF_ACCOUNTS_AccountID
            FOREIGN KEY (AccountID) REFERENCES dbo.CHART_OF_ACCOUNTS (AccountID),
        CONSTRAINT FK_JOURNAL_LINES_DEPARTMENTS_DepartmentID
            FOREIGN KEY (DepartmentID) REFERENCES dbo.DEPARTMENTS (DepartmentID)
    );
END
GO

/* ---------------------------------------------------------------------------
   Subledgers
--------------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.INVOICES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.INVOICES
    (
        InvoiceID      int           IDENTITY(1,1) NOT NULL,
        InvoiceNumber  nvarchar(450) NOT NULL,
        CustomerID     int           NOT NULL,
        IssueDate      date          NOT NULL,
        DueDate        date          NOT NULL,
        Status         nvarchar(max) NOT NULL,
        JournalEntryID int           NULL,
        Version        int           NOT NULL,
        CONSTRAINT PK_INVOICES PRIMARY KEY (InvoiceID),
        CONSTRAINT FK_INVOICES_CUSTOMERS_CustomerID
            FOREIGN KEY (CustomerID) REFERENCES dbo.CUSTOMERS (CustomerID),
        CONSTRAINT FK_INVOICES_JOURNAL_ENTRIES_JournalEntryID
            FOREIGN KEY (JournalEntryID) REFERENCES dbo.JOURNAL_ENTRIES (JournalEntryID)
    );
END
GO

IF OBJECT_ID(N'dbo.INVOICE_LINES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.INVOICE_LINES
    (
        InvoiceLineID int           IDENTITY(1,1) NOT NULL,
        InvoiceID     int           NOT NULL,
        AccountID     int           NOT NULL,
        TaxID         int           NOT NULL,
        Description   nvarchar(max) NOT NULL,
        Quantity      decimal(10,2) NOT NULL,
        UnitPrice     decimal(18,2) NOT NULL,
        CONSTRAINT PK_INVOICE_LINES PRIMARY KEY (InvoiceLineID),
        CONSTRAINT FK_INVOICE_LINES_INVOICES_InvoiceID
            FOREIGN KEY (InvoiceID) REFERENCES dbo.INVOICES (InvoiceID) ON DELETE CASCADE,
        CONSTRAINT FK_INVOICE_LINES_CHART_OF_ACCOUNTS_AccountID
            FOREIGN KEY (AccountID) REFERENCES dbo.CHART_OF_ACCOUNTS (AccountID),
        CONSTRAINT FK_INVOICE_LINES_TAX_CODES_TaxID
            FOREIGN KEY (TaxID) REFERENCES dbo.TAX_CODES (TaxID)
    );
END
GO

IF OBJECT_ID(N'dbo.BILLS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BILLS
    (
        BillID            int           IDENTITY(1,1) NOT NULL,
        BillNumber        nvarchar(450) NOT NULL,
        VendorID          int           NOT NULL,
        BillDate          date          NOT NULL,
        DueDate           date          NOT NULL,
        WithholdingTaxID  int           NULL,
        Status            nvarchar(max) NOT NULL,
        JournalEntryID    int           NULL,
        Version           int           NOT NULL,
        CONSTRAINT PK_BILLS PRIMARY KEY (BillID),
        CONSTRAINT FK_BILLS_VENDORS_VendorID
            FOREIGN KEY (VendorID) REFERENCES dbo.VENDORS (VendorID),
        CONSTRAINT FK_BILLS_TAX_CODES_WithholdingTaxID
            FOREIGN KEY (WithholdingTaxID) REFERENCES dbo.TAX_CODES (TaxID),
        CONSTRAINT FK_BILLS_JOURNAL_ENTRIES_JournalEntryID
            FOREIGN KEY (JournalEntryID) REFERENCES dbo.JOURNAL_ENTRIES (JournalEntryID)
    );
END
GO

IF OBJECT_ID(N'dbo.BILL_LINES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BILL_LINES
    (
        BillLineID   int           IDENTITY(1,1) NOT NULL,
        BillID       int           NOT NULL,
        AccountID    int           NOT NULL,
        DepartmentID int           NULL,
        TaxID        int           NOT NULL,
        Description  nvarchar(max) NOT NULL,
        Amount       decimal(18,2) NOT NULL,
        CONSTRAINT PK_BILL_LINES PRIMARY KEY (BillLineID),
        CONSTRAINT FK_BILL_LINES_BILLS_BillID
            FOREIGN KEY (BillID) REFERENCES dbo.BILLS (BillID) ON DELETE CASCADE,
        CONSTRAINT FK_BILL_LINES_CHART_OF_ACCOUNTS_AccountID
            FOREIGN KEY (AccountID) REFERENCES dbo.CHART_OF_ACCOUNTS (AccountID),
        CONSTRAINT FK_BILL_LINES_DEPARTMENTS_DepartmentID
            FOREIGN KEY (DepartmentID) REFERENCES dbo.DEPARTMENTS (DepartmentID),
        CONSTRAINT FK_BILL_LINES_TAX_CODES_TaxID
            FOREIGN KEY (TaxID) REFERENCES dbo.TAX_CODES (TaxID)
    );
END
GO

IF OBJECT_ID(N'dbo.PAYMENTS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PAYMENTS
    (
        PaymentID      int           IDENTITY(1,1) NOT NULL,
        PaymentNumber  nvarchar(450) NOT NULL,
        PaymentDate    date          NOT NULL,
        Amount         decimal(18,2) NOT NULL,
        PaymentMethod  nvarchar(max) NOT NULL,
        ReferenceNo    nvarchar(max) NULL,
        AccountID      int           NOT NULL,
        InvoiceID      int           NULL,
        BillID         int           NULL,
        JournalEntryID int           NULL,
        CONSTRAINT PK_PAYMENTS PRIMARY KEY (PaymentID),
        CONSTRAINT FK_PAYMENTS_CHART_OF_ACCOUNTS_AccountID
            FOREIGN KEY (AccountID) REFERENCES dbo.CHART_OF_ACCOUNTS (AccountID),
        CONSTRAINT FK_PAYMENTS_INVOICES_InvoiceID
            FOREIGN KEY (InvoiceID) REFERENCES dbo.INVOICES (InvoiceID),
        CONSTRAINT FK_PAYMENTS_BILLS_BillID
            FOREIGN KEY (BillID) REFERENCES dbo.BILLS (BillID),
        CONSTRAINT FK_PAYMENTS_JOURNAL_ENTRIES_JournalEntryID
            FOREIGN KEY (JournalEntryID) REFERENCES dbo.JOURNAL_ENTRIES (JournalEntryID)
    );
END
GO

/* ---------------------------------------------------------------------------
   Expenses, budgets, alerts and audit
--------------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.EXPENSE_CLAIMS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EXPENSE_CLAIMS
    (
        ClaimID        int           IDENTITY(1,1) NOT NULL,
        ClaimNumber    nvarchar(450) NOT NULL,
        UserID         int           NOT NULL,
        SubmissionDate date          NOT NULL,
        Status         nvarchar(max) NOT NULL,
        ApproverID     int           NULL,
        ApprovalNotes  nvarchar(max) NULL,
        JournalEntryID int           NULL,
        Version        int           NOT NULL,
        CONSTRAINT PK_EXPENSE_CLAIMS PRIMARY KEY (ClaimID),
        CONSTRAINT FK_EXPENSE_CLAIMS_USERS_UserID
            FOREIGN KEY (UserID) REFERENCES dbo.USERS (UserID),
        CONSTRAINT FK_EXPENSE_CLAIMS_USERS_ApproverID
            FOREIGN KEY (ApproverID) REFERENCES dbo.USERS (UserID),
        CONSTRAINT FK_EXPENSE_CLAIMS_JOURNAL_ENTRIES_JournalEntryID
            FOREIGN KEY (JournalEntryID) REFERENCES dbo.JOURNAL_ENTRIES (JournalEntryID)
    );
END
GO

IF OBJECT_ID(N'dbo.EXPENSE_LINES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EXPENSE_LINES
    (
        ExpenseLineID int           IDENTITY(1,1) NOT NULL,
        ClaimID       int           NOT NULL,
        AccountID     int           NOT NULL,
        Amount        decimal(18,2) NOT NULL,
        Description   nvarchar(max) NOT NULL,
        ReceiptPath   nvarchar(max) NULL,
        CONSTRAINT PK_EXPENSE_LINES PRIMARY KEY (ExpenseLineID),
        CONSTRAINT FK_EXPENSE_LINES_EXPENSE_CLAIMS_ClaimID
            FOREIGN KEY (ClaimID) REFERENCES dbo.EXPENSE_CLAIMS (ClaimID) ON DELETE CASCADE,
        CONSTRAINT FK_EXPENSE_LINES_CHART_OF_ACCOUNTS_AccountID
            FOREIGN KEY (AccountID) REFERENCES dbo.CHART_OF_ACCOUNTS (AccountID)
    );
END
GO

IF OBJECT_ID(N'dbo.BUDGETS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BUDGETS
    (
        BudgetID     int           IDENTITY(1,1) NOT NULL,
        PeriodID     int           NOT NULL,
        AccountID    int           NOT NULL,
        DepartmentID int           NOT NULL,
        BudgetAmount decimal(18,2) NOT NULL,
        CONSTRAINT PK_BUDGETS PRIMARY KEY (BudgetID),
        CONSTRAINT FK_BUDGETS_FISCAL_PERIODS_PeriodID
            FOREIGN KEY (PeriodID) REFERENCES dbo.FISCAL_PERIODS (PeriodID),
        CONSTRAINT FK_BUDGETS_CHART_OF_ACCOUNTS_AccountID
            FOREIGN KEY (AccountID) REFERENCES dbo.CHART_OF_ACCOUNTS (AccountID),
        CONSTRAINT FK_BUDGETS_DEPARTMENTS_DepartmentID
            FOREIGN KEY (DepartmentID) REFERENCES dbo.DEPARTMENTS (DepartmentID)
    );
END
GO

IF OBJECT_ID(N'dbo.SYSTEM_ALERTS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SYSTEM_ALERTS
    (
        AlertID                int           IDENTITY(1,1) NOT NULL,
        RuleID                 int           NOT NULL,
        UserID                 int           NOT NULL,
        Message                nvarchar(max) NOT NULL,
        DetailsAndSuggestions  nvarchar(max) NOT NULL,
        IsDismissed            nvarchar(max) NOT NULL,
        DateCreated            datetime2     NOT NULL,
        CONSTRAINT PK_SYSTEM_ALERTS PRIMARY KEY (AlertID),
        CONSTRAINT FK_SYSTEM_ALERTS_ALERT_RULES_RuleID
            FOREIGN KEY (RuleID) REFERENCES dbo.ALERT_RULES (RuleID),
        CONSTRAINT FK_SYSTEM_ALERTS_USERS_UserID
            FOREIGN KEY (UserID) REFERENCES dbo.USERS (UserID)
    );
END
GO

IF OBJECT_ID(N'dbo.AUDIT_LOGS', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AUDIT_LOGS
    (
        LogID        int           IDENTITY(1,1) NOT NULL,
        EntityName   nvarchar(max) NOT NULL,
        EntityID     nvarchar(max) NOT NULL,
        ActionType   nvarchar(max) NOT NULL,
        UserID       int           NOT NULL,
        DateRecorded datetime2     NOT NULL,
        OldValues    nvarchar(max) NULL,
        NewValues    nvarchar(max) NULL,
        CONSTRAINT PK_AUDIT_LOGS PRIMARY KEY (LogID),
        CONSTRAINT FK_AUDIT_LOGS_USERS_UserID
            FOREIGN KEY (UserID) REFERENCES dbo.USERS (UserID)
    );
END
GO

/* ---------------------------------------------------------------------------
   Indexes (names match the EF Core migration metadata)
--------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DEPARTMENTS_DepartmentCode' AND object_id = OBJECT_ID(N'dbo.DEPARTMENTS'))
    CREATE UNIQUE INDEX IX_DEPARTMENTS_DepartmentCode ON dbo.DEPARTMENTS (DepartmentCode);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_USERS_UserName' AND object_id = OBJECT_ID(N'dbo.USERS'))
    CREATE UNIQUE INDEX IX_USERS_UserName ON dbo.USERS (UserName);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_USERS_DepartmentID' AND object_id = OBJECT_ID(N'dbo.USERS'))
    CREATE INDEX IX_USERS_DepartmentID ON dbo.USERS (DepartmentID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FISCAL_PERIODS_PeriodName' AND object_id = OBJECT_ID(N'dbo.FISCAL_PERIODS'))
    CREATE UNIQUE INDEX IX_FISCAL_PERIODS_PeriodName ON dbo.FISCAL_PERIODS (PeriodName);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CHART_OF_ACCOUNTS_AccountCode' AND object_id = OBJECT_ID(N'dbo.CHART_OF_ACCOUNTS'))
    CREATE UNIQUE INDEX IX_CHART_OF_ACCOUNTS_AccountCode ON dbo.CHART_OF_ACCOUNTS (AccountCode);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CHART_OF_ACCOUNTS_ParentAccountID' AND object_id = OBJECT_ID(N'dbo.CHART_OF_ACCOUNTS'))
    CREATE INDEX IX_CHART_OF_ACCOUNTS_ParentAccountID ON dbo.CHART_OF_ACCOUNTS (ParentAccountID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TAX_CODES_TaxCode' AND object_id = OBJECT_ID(N'dbo.TAX_CODES'))
    CREATE UNIQUE INDEX IX_TAX_CODES_TaxCode ON dbo.TAX_CODES (TaxCode);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TAX_CODES_AccountID' AND object_id = OBJECT_ID(N'dbo.TAX_CODES'))
    CREATE INDEX IX_TAX_CODES_AccountID ON dbo.TAX_CODES (AccountID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CUSTOMERS_CustomerCode' AND object_id = OBJECT_ID(N'dbo.CUSTOMERS'))
    CREATE UNIQUE INDEX IX_CUSTOMERS_CustomerCode ON dbo.CUSTOMERS (CustomerCode);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VENDORS_VendorCode' AND object_id = OBJECT_ID(N'dbo.VENDORS'))
    CREATE UNIQUE INDEX IX_VENDORS_VendorCode ON dbo.VENDORS (VendorCode);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ALERT_RULES_RuleCode' AND object_id = OBJECT_ID(N'dbo.ALERT_RULES'))
    CREATE UNIQUE INDEX IX_ALERT_RULES_RuleCode ON dbo.ALERT_RULES (RuleCode);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JOURNAL_ENTRIES_EntryNumber' AND object_id = OBJECT_ID(N'dbo.JOURNAL_ENTRIES'))
    CREATE UNIQUE INDEX IX_JOURNAL_ENTRIES_EntryNumber ON dbo.JOURNAL_ENTRIES (EntryNumber);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JOURNAL_ENTRIES_ReversesEntryID' AND object_id = OBJECT_ID(N'dbo.JOURNAL_ENTRIES'))
    CREATE INDEX IX_JOURNAL_ENTRIES_ReversesEntryID ON dbo.JOURNAL_ENTRIES (ReversesEntryID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JOURNAL_ENTRIES_UserID' AND object_id = OBJECT_ID(N'dbo.JOURNAL_ENTRIES'))
    CREATE INDEX IX_JOURNAL_ENTRIES_UserID ON dbo.JOURNAL_ENTRIES (UserID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JOURNAL_LINES_JournalEntryID' AND object_id = OBJECT_ID(N'dbo.JOURNAL_LINES'))
    CREATE INDEX IX_JOURNAL_LINES_JournalEntryID ON dbo.JOURNAL_LINES (JournalEntryID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JOURNAL_LINES_AccountID' AND object_id = OBJECT_ID(N'dbo.JOURNAL_LINES'))
    CREATE INDEX IX_JOURNAL_LINES_AccountID ON dbo.JOURNAL_LINES (AccountID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JOURNAL_LINES_DepartmentID' AND object_id = OBJECT_ID(N'dbo.JOURNAL_LINES'))
    CREATE INDEX IX_JOURNAL_LINES_DepartmentID ON dbo.JOURNAL_LINES (DepartmentID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_INVOICES_InvoiceNumber' AND object_id = OBJECT_ID(N'dbo.INVOICES'))
    CREATE UNIQUE INDEX IX_INVOICES_InvoiceNumber ON dbo.INVOICES (InvoiceNumber);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_INVOICES_CustomerID' AND object_id = OBJECT_ID(N'dbo.INVOICES'))
    CREATE INDEX IX_INVOICES_CustomerID ON dbo.INVOICES (CustomerID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_INVOICES_JournalEntryID' AND object_id = OBJECT_ID(N'dbo.INVOICES'))
    CREATE INDEX IX_INVOICES_JournalEntryID ON dbo.INVOICES (JournalEntryID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_INVOICE_LINES_InvoiceID' AND object_id = OBJECT_ID(N'dbo.INVOICE_LINES'))
    CREATE INDEX IX_INVOICE_LINES_InvoiceID ON dbo.INVOICE_LINES (InvoiceID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_INVOICE_LINES_AccountID' AND object_id = OBJECT_ID(N'dbo.INVOICE_LINES'))
    CREATE INDEX IX_INVOICE_LINES_AccountID ON dbo.INVOICE_LINES (AccountID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_INVOICE_LINES_TaxID' AND object_id = OBJECT_ID(N'dbo.INVOICE_LINES'))
    CREATE INDEX IX_INVOICE_LINES_TaxID ON dbo.INVOICE_LINES (TaxID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BILLS_VendorID_BillNumber' AND object_id = OBJECT_ID(N'dbo.BILLS'))
    CREATE UNIQUE INDEX IX_BILLS_VendorID_BillNumber ON dbo.BILLS (VendorID, BillNumber);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BILLS_WithholdingTaxID' AND object_id = OBJECT_ID(N'dbo.BILLS'))
    CREATE INDEX IX_BILLS_WithholdingTaxID ON dbo.BILLS (WithholdingTaxID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BILLS_JournalEntryID' AND object_id = OBJECT_ID(N'dbo.BILLS'))
    CREATE INDEX IX_BILLS_JournalEntryID ON dbo.BILLS (JournalEntryID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BILL_LINES_BillID' AND object_id = OBJECT_ID(N'dbo.BILL_LINES'))
    CREATE INDEX IX_BILL_LINES_BillID ON dbo.BILL_LINES (BillID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BILL_LINES_AccountID' AND object_id = OBJECT_ID(N'dbo.BILL_LINES'))
    CREATE INDEX IX_BILL_LINES_AccountID ON dbo.BILL_LINES (AccountID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BILL_LINES_DepartmentID' AND object_id = OBJECT_ID(N'dbo.BILL_LINES'))
    CREATE INDEX IX_BILL_LINES_DepartmentID ON dbo.BILL_LINES (DepartmentID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BILL_LINES_TaxID' AND object_id = OBJECT_ID(N'dbo.BILL_LINES'))
    CREATE INDEX IX_BILL_LINES_TaxID ON dbo.BILL_LINES (TaxID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PAYMENTS_PaymentNumber' AND object_id = OBJECT_ID(N'dbo.PAYMENTS'))
    CREATE UNIQUE INDEX IX_PAYMENTS_PaymentNumber ON dbo.PAYMENTS (PaymentNumber);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PAYMENTS_AccountID' AND object_id = OBJECT_ID(N'dbo.PAYMENTS'))
    CREATE INDEX IX_PAYMENTS_AccountID ON dbo.PAYMENTS (AccountID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PAYMENTS_InvoiceID' AND object_id = OBJECT_ID(N'dbo.PAYMENTS'))
    CREATE INDEX IX_PAYMENTS_InvoiceID ON dbo.PAYMENTS (InvoiceID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PAYMENTS_BillID' AND object_id = OBJECT_ID(N'dbo.PAYMENTS'))
    CREATE INDEX IX_PAYMENTS_BillID ON dbo.PAYMENTS (BillID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PAYMENTS_JournalEntryID' AND object_id = OBJECT_ID(N'dbo.PAYMENTS'))
    CREATE INDEX IX_PAYMENTS_JournalEntryID ON dbo.PAYMENTS (JournalEntryID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EXPENSE_CLAIMS_ClaimNumber' AND object_id = OBJECT_ID(N'dbo.EXPENSE_CLAIMS'))
    CREATE UNIQUE INDEX IX_EXPENSE_CLAIMS_ClaimNumber ON dbo.EXPENSE_CLAIMS (ClaimNumber);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EXPENSE_CLAIMS_UserID' AND object_id = OBJECT_ID(N'dbo.EXPENSE_CLAIMS'))
    CREATE INDEX IX_EXPENSE_CLAIMS_UserID ON dbo.EXPENSE_CLAIMS (UserID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EXPENSE_CLAIMS_ApproverID' AND object_id = OBJECT_ID(N'dbo.EXPENSE_CLAIMS'))
    CREATE INDEX IX_EXPENSE_CLAIMS_ApproverID ON dbo.EXPENSE_CLAIMS (ApproverID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EXPENSE_CLAIMS_JournalEntryID' AND object_id = OBJECT_ID(N'dbo.EXPENSE_CLAIMS'))
    CREATE INDEX IX_EXPENSE_CLAIMS_JournalEntryID ON dbo.EXPENSE_CLAIMS (JournalEntryID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EXPENSE_LINES_ClaimID' AND object_id = OBJECT_ID(N'dbo.EXPENSE_LINES'))
    CREATE INDEX IX_EXPENSE_LINES_ClaimID ON dbo.EXPENSE_LINES (ClaimID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EXPENSE_LINES_AccountID' AND object_id = OBJECT_ID(N'dbo.EXPENSE_LINES'))
    CREATE INDEX IX_EXPENSE_LINES_AccountID ON dbo.EXPENSE_LINES (AccountID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BUDGETS_PeriodID_AccountID_DepartmentID' AND object_id = OBJECT_ID(N'dbo.BUDGETS'))
    CREATE UNIQUE INDEX IX_BUDGETS_PeriodID_AccountID_DepartmentID ON dbo.BUDGETS (PeriodID, AccountID, DepartmentID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BUDGETS_AccountID' AND object_id = OBJECT_ID(N'dbo.BUDGETS'))
    CREATE INDEX IX_BUDGETS_AccountID ON dbo.BUDGETS (AccountID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BUDGETS_DepartmentID' AND object_id = OBJECT_ID(N'dbo.BUDGETS'))
    CREATE INDEX IX_BUDGETS_DepartmentID ON dbo.BUDGETS (DepartmentID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SYSTEM_ALERTS_RuleID' AND object_id = OBJECT_ID(N'dbo.SYSTEM_ALERTS'))
    CREATE INDEX IX_SYSTEM_ALERTS_RuleID ON dbo.SYSTEM_ALERTS (RuleID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SYSTEM_ALERTS_UserID' AND object_id = OBJECT_ID(N'dbo.SYSTEM_ALERTS'))
    CREATE INDEX IX_SYSTEM_ALERTS_UserID ON dbo.SYSTEM_ALERTS (UserID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AUDIT_LOGS_UserID' AND object_id = OBJECT_ID(N'dbo.AUDIT_LOGS'))
    CREATE INDEX IX_AUDIT_LOGS_UserID ON dbo.AUDIT_LOGS (UserID);
GO

/* ---------------------------------------------------------------------------
   Reporting views
--------------------------------------------------------------------------- */
CREATE OR ALTER VIEW dbo.vw_TrialBalance
AS
SELECT
    a.AccountID,
    a.AccountCode,
    a.AccountName,
    a.AccountType,
    TotalDebit  = ISNULL(SUM(CASE WHEN je.Status = N'Posted' THEN l.Debit  ELSE 0 END), 0),
    TotalCredit = ISNULL(SUM(CASE WHEN je.Status = N'Posted' THEN l.Credit ELSE 0 END), 0),
    NetBalance  = ISNULL(SUM(CASE WHEN je.Status = N'Posted' THEN l.Debit - l.Credit ELSE 0 END), 0)
FROM dbo.CHART_OF_ACCOUNTS a
LEFT JOIN dbo.JOURNAL_LINES l ON l.AccountID = a.AccountID
LEFT JOIN dbo.JOURNAL_ENTRIES je ON je.JournalEntryID = l.JournalEntryID
GROUP BY a.AccountID, a.AccountCode, a.AccountName, a.AccountType;
GO

CREATE OR ALTER VIEW dbo.vw_InvoiceBalances
AS
WITH InvoiceTotals AS
(
    SELECT
        il.InvoiceID,
        NetAmount = SUM(il.Quantity * il.UnitPrice),
        VatAmount = SUM(CASE WHEN t.TaxType = N'OutputVAT'
                             THEN il.Quantity * il.UnitPrice * t.Rate / 100.0
                             ELSE 0 END)
    FROM dbo.INVOICE_LINES il
    INNER JOIN dbo.TAX_CODES t ON t.TaxID = il.TaxID
    GROUP BY il.InvoiceID
),
PaymentTotals AS
(
    SELECT InvoiceID, PaidAmount = SUM(Amount)
    FROM dbo.PAYMENTS
    WHERE InvoiceID IS NOT NULL
    GROUP BY InvoiceID
)
SELECT
    i.InvoiceID,
    i.InvoiceNumber,
    i.CustomerID,
    c.CustomerName,
    i.IssueDate,
    i.DueDate,
    i.Status,
    NetAmount    = ISNULL(it.NetAmount, 0),
    VatAmount    = ISNULL(it.VatAmount, 0),
    InvoiceTotal = ISNULL(it.NetAmount, 0) + ISNULL(it.VatAmount, 0),
    PaidAmount   = ISNULL(pt.PaidAmount, 0),
    BalanceDue   = ISNULL(it.NetAmount, 0) + ISNULL(it.VatAmount, 0) - ISNULL(pt.PaidAmount, 0)
FROM dbo.INVOICES i
INNER JOIN dbo.CUSTOMERS c ON c.CustomerID = i.CustomerID
LEFT JOIN InvoiceTotals it ON it.InvoiceID = i.InvoiceID
LEFT JOIN PaymentTotals pt ON pt.InvoiceID = i.InvoiceID;
GO

CREATE OR ALTER VIEW dbo.vw_BillBalances
AS
WITH BillTotals AS
(
    SELECT
        bl.BillID,
        NetAmount = SUM(bl.Amount),
        InputVat  = SUM(CASE WHEN t.TaxType = N'InputVAT' THEN bl.Amount * t.Rate / 100.0 ELSE 0 END)
    FROM dbo.BILL_LINES bl
    INNER JOIN dbo.TAX_CODES t ON t.TaxID = bl.TaxID
    GROUP BY bl.BillID
),
PaymentTotals AS
(
    SELECT BillID, PaidAmount = SUM(Amount)
    FROM dbo.PAYMENTS
    WHERE BillID IS NOT NULL
    GROUP BY BillID
)
SELECT
    b.BillID,
    b.BillNumber,
    b.VendorID,
    v.VendorName,
    b.BillDate,
    b.DueDate,
    b.Status,
    NetAmount     = ISNULL(bt.NetAmount, 0),
    InputVat      = ISNULL(bt.InputVat, 0),
    EwtAmount     = CASE WHEN wt.TaxType = N'EWT'
                         THEN ISNULL(bt.NetAmount, 0) * wt.Rate / 100.0
                         ELSE 0 END,
    PayableTotal  = ISNULL(bt.NetAmount, 0) + ISNULL(bt.InputVat, 0)
                    - CASE WHEN wt.TaxType = N'EWT' THEN ISNULL(bt.NetAmount, 0) * wt.Rate / 100.0 ELSE 0 END,
    PaidAmount    = ISNULL(pt.PaidAmount, 0),
    BalanceDue    = ISNULL(bt.NetAmount, 0) + ISNULL(bt.InputVat, 0)
                    - CASE WHEN wt.TaxType = N'EWT' THEN ISNULL(bt.NetAmount, 0) * wt.Rate / 100.0 ELSE 0 END
                    - ISNULL(pt.PaidAmount, 0)
FROM dbo.BILLS b
INNER JOIN dbo.VENDORS v ON v.VendorID = b.VendorID
LEFT JOIN dbo.TAX_CODES wt ON wt.TaxID = b.WithholdingTaxID
LEFT JOIN BillTotals bt ON bt.BillID = b.BillID
LEFT JOIN PaymentTotals pt ON pt.BillID = b.BillID;
GO

CREATE OR ALTER VIEW dbo.vw_BudgetVsActual
AS
SELECT
    b.BudgetID,
    b.PeriodID,
    p.PeriodName,
    b.DepartmentID,
    d.DepartmentName,
    b.AccountID,
    a.AccountCode,
    a.AccountName,
    b.BudgetAmount,
    ActualAmount = ISNULL(SUM(CASE WHEN je.Status = N'Posted' THEN l.Debit - l.Credit ELSE 0 END), 0),
    UtilizationPct = CASE
        WHEN b.BudgetAmount = 0 THEN 0
        ELSE ISNULL(SUM(CASE WHEN je.Status = N'Posted' THEN l.Debit - l.Credit ELSE 0 END), 0)
             / b.BudgetAmount * 100.0
    END
FROM dbo.BUDGETS b
INNER JOIN dbo.FISCAL_PERIODS p ON p.PeriodID = b.PeriodID
INNER JOIN dbo.DEPARTMENTS d ON d.DepartmentID = b.DepartmentID
INNER JOIN dbo.CHART_OF_ACCOUNTS a ON a.AccountID = b.AccountID
LEFT JOIN dbo.JOURNAL_LINES l ON l.AccountID = b.AccountID
    AND l.DepartmentID = b.DepartmentID
LEFT JOIN dbo.JOURNAL_ENTRIES je ON je.JournalEntryID = l.JournalEntryID
    AND je.PostingDate >= p.StartDate
    AND je.PostingDate <= p.EndDate
GROUP BY
    b.BudgetID, b.PeriodID, p.PeriodName, b.DepartmentID, d.DepartmentName,
    b.AccountID, a.AccountCode, a.AccountName, b.BudgetAmount;
GO

/* ---------------------------------------------------------------------------
   EF Core migration baseline
   The initial migration is recorded so a database created by this script can
   be upgraded by the application without attempting to re-create tables.
--------------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.__EFMigrationsHistory
    (
        MigrationId    nvarchar(150) NOT NULL,
        ProductVersion nvarchar(32)  NOT NULL,
        CONSTRAINT PK___EFMigrationsHistory PRIMARY KEY (MigrationId)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261206050709_InitialCreate')
BEGIN
    INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion)
    VALUES (N'20261206050709_InitialCreate', N'10.0.0');
END
GO

PRINT N'FinLedgerDB initialisation complete.';
GO
