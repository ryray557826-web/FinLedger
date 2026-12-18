# Desktop vs MAUI: Role and Parity

FinLedger ships two clients over one shared accounting core. They are intentionally **not** equal: the Windows desktop client is the primary, examinable system; the MAUI client is an offline companion that proves the domain and application layers are portable.

## Authority and data ownership

| | `FinLedger.Desktop` (primary) | `FinLedger.Maui` (companion) |
|---|---|---|
| Platform | Windows WinForms (`net10.0-windows`) | Android / iOS / Mac Catalyst / Windows (`net10.0-android`, `net10.0-ios`, `net10.0-maccatalyst`, `net10.0-windows10.0.19041.0`) |
| Database | SQL Server `.\SQLEXPRESS` → `FinLedgerDB` | Local SQLite file `finledger.db` under `FileSystem.AppDataDirectory` |
| Schema creation | EF Core migrations (`DatabaseInitializer`), or `deploy/sql/01_init_finledgerdb.sql` | `EnsureCreatedAsync` on first launch |
| Source of truth | **Yes** | No: each device has its own local ledger |
| Cloud sync | One-way push Local → MonsterASP | None |
| Backup / restore | SQL Server backup/restore console + `deploy/sql` scripts | None in the UI |
| Reporting exports | QuestPDF **PDF** + ClosedXML **Excel** (+ role summary) | **CSV** through the platform share sheet |
| Tests | The 60-test suite targets this client via `FinLedger.Tests` | Not directly covered by the desktop test project |

## Shared code and invariants

Both clients reference the same three libraries:

- `FinLedger.Domain` — entities, enums, precision rules.
- `FinLedger.Application` — `PostingService`, `ReceivablesPayablesService`, `ExpenseBudgetService`, `BudgetService`, `ReportingService`, `SmartEngineService`, `ActorGuard`, `ScreenAccessPolicy`.
- `FinLedger.Infrastructure` — `FinLedgerDbContext`, `DatabaseInitializer`, `DbSeeder`.

Therefore these behave identically on both clients:

- double-entry posting and reversal rules;
- Philippine VAT (`OVAT12`, `IVAT12`), EWT and withholding-VAT computation;
- AR/AP posting, payments and aging;
- expense-claim approval with auto-posting;
- budget-vs-actual, QoQ cost-surge, regression projection and Smart Engine thresholds;
- audit logging and period-lock enforcement;
- login lockout and password hashing (BCrypt).

## Feature map

| Desktop screen | MAUI page | Notes |
|---|---|---|
| Dashboard (five role-specific dashboards) | `MainPage` | MAUI has **one** summary dashboard that greets the signed-in role; it does not reproduce the five desktop dashboards. |
| Chart of Accounts / Tax Codes | `ChartOfAccountsPage`, `TaxCodesPage` | Full create/edit on both. |
| Journal Entries | `JournalEntriesPage` | Posting rules are shared. Saving/editing a Draft and **Save & Post** are desktop-only. |
| Customers / Vendors | `CustomersPage`, `VendorsPage` | |
| Sales & CRM pipeline | — | Desktop only (`SalesDeals` data is shared, but stage changes and invoice conversion are exposed only on desktop). |
| Invoices (AR) / Vendor Bills (AP) | `InvoicesPage`, `BillsPage` | Draft → post, with line-level tax codes. |
| Disbursements | `PaymentsPage`, `RecordPaymentPage` | Same payment service. |
| AR/AP Aging | `AgingPage` | CSV export on MAUI. |
| Approval Queue | `ExpenseClaimDetailsPage` review panel | Approve/reject a submitted claim; approval auto-posts. |
| New Expense Claim / My Claims | `NewExpenseClaimPage`, `ExpenseClaimsPage`, `ExpenseClaimDetailsPage` | |
| Budgets & Limits | `BudgetsPage`, `NewBudgetPage` | |
| Budget vs Actual / QoQ / Projections | `BudgetVsActualPage`, `QoQComparisonPage`, `ProjectionsPage` | Shared reporting services; CSV export. |
| Smart Alerts / My Notifications | `SystemAlertsPage` | Shows only the signed-in user's alerts; run engine and dismiss. Dismissal persistence is shared. |
| Financial Statements / Tax Summary | `FinancialStatementsPage`, `TaxSummaryPage` | CSV export. |
| Users & Roles / Departments / Fiscal Periods | `UsersPage`, `DepartmentsPage`, `FiscalPeriodsPage` (+ New/Edit pages) | |
| Alert Rules & Thresholds | `AlertRulesPage` | MAUI lists rules and their status; create/edit/enable is desktop-only. |
| Audit Trail | `AuditTrailPage` | CSV export. |
| **Database Backup & Restore** | — | Desktop only. |
| **Cloud Sync & Comparison** | — | Desktop only. |
| **Owner / Executive Summary** | — | Desktop only (PDF/Excel). |

## Seeding and demo accounts

| | Desktop Demo/Development | Desktop `DOTNET_ENVIRONMENT=Production` | MAUI |
|---|---|---|---|
| Reference data (departments, fiscal periods, chart of accounts, tax codes, alert rules) | Seeded | Seeded | Always seeded on first launch |
| Five evaluation accounts (`superadmin`, `accountant`, `finmanager`, `clerk`, `auditor`, password `password`) | Seeded | **Not created** | Seeded by the one-argument `SeedReferenceDataAsync` call, including Release builds |
| Demo ledger (customers, vendors, bills, `INV-2026-0001`, `CLM-0412`, budgets) | Seeded when `SeedDemoData: true` | **Never** | Only in `#if DEBUG` builds |
| Header demo indicator | `DEMO MODE` pill | Absent | No demo pill |

Practical consequence: a Release MAUI build has the five login accounts but an empty ledger until the user creates records. A Production desktop deployment must have real users provisioned by the operator.

## Security and role behaviour

- **Desktop** is the authoritative RBAC surface. `ScreenAccessPolicy` is the single matrix for sidebar construction and the `RenderScreen` guard, and `ActorGuard` re-checks every write at the service layer. The complete role/screen matrix is covered by `ExportAndAccessTests`.
- **MAUI** performs lighter UI filtering in `AppShell`:
  - `Users & Roles` and `Fiscal Periods` are hidden unless the signed-in user is an active SuperAdmin;
  - `Audit Trail` is hidden unless the user is an active SuperAdmin or Auditor;
  - an Auditor gets a red **read-only compliance mode** flyout header and `New*` / `Edit*` / `RecordPaymentPage` navigation is cancelled with an alert.
- MAUI does not replicate the full desktop `ScreenAccessPolicy` matrix, so some operational modules remain reachable from its flyout. Domain/service guards (`ActorGuard`, period lock, document status) still reject unauthorized writes, but **do not present MAUI as the RBAC demonstration**; use the desktop client for that.
- The desktop **Module Manager** catalog (`SYSTEM_MODULES` / `MODULE_FEATURES`) and the generated custom-module workspaces are desktop-only, as is creating additive `MOD_*` module data tables and their foreign-key links. The MAUI flyout stays fixed and does not render custom modules; built-in service behaviour is unchanged if a database already contains catalog rows.
- Both clients use the same BCrypt password hashes, lockout rules and audit trail.

## Why the split is intentional

- The graded system needs a real relational database, server-side backup/restore, multi-user role control and cloud replication — the desktop client provides those.
- The MAUI client demonstrates that the accounting engine is UI-agnostic and can run fully offline on SQLite, without duplicating business rules.
- The two stores are independent by design. There is **no automatic merge** of MAUI SQLite records into the SQL Server ledger, and the desktop one-way cloud push does not include MAUI devices. Moving data between them would require an explicit export/import feature, which is out of scope.

## Running and verifying

```powershell
# Primary client + release gate
dotnet build FinLedger.slnx --nologo
dotnet test FinLedger.slnx --nologo --no-build

# MAUI Windows head (from Windows)
dotnet build src\FinLedger.Maui\FinLedger.Maui.csproj -f net10.0-windows10.0.19041.0
```

MAUI Android/iOS builds require the corresponding workloads and SDKs. The desktop `.\check-system.ps1` gate validates the shared structure and the desktop/test path; it does not launch a mobile emulator.
