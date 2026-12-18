# FinLedger: Accounting and Financial Management System

Enterprise accounting, financial reporting, role-based controls, and secure cloud synchronisation for finance teams.

## Verified state

| Check | Result |
|---|---|
| Solution build | **0 errors** (`dotnet build FinLedger.slnx --nologo`) |
| xUnit suite | **80 / 80 passed**, 0 failed, 0 skipped (`dotnet test FinLedger.slnx --nologo --no-build`) |
| Vulnerable packages | **0** across all six projects (`dotnet list FinLedger.slnx package --vulnerable --include-transitive`) |
| System check | `.\check-system.ps1` reports Structure / Config / Build / Tests all OK |

Non-fatal build warnings include legacy MAUI API deprecations (for example `DisplayAlert` and `Frame`) and a NuGet pruning hint; they do not affect the desktop client or the test result.

## Documentation map

| File | Use |
|---|---|
| `README.md` | Architecture, configuration, operations and verified metrics. |
| `docs/DEFENSE_RUNBOOK.md` | Live pre-flight checklist, five-role golden path, backup/sync verification and fallbacks. |
| `docs/MAUI_PARITY.md` | Desktop (primary SQL Server) vs MAUI (offline SQLite) scope and parity boundaries. |
| `deploy/sql/README.md` | Database creation, backup/restore scripts and seeding profiles. |

## Solution architecture (6 projects)

`FinLedger.slnx` contains exactly five application projects plus one test project:

| Project | Target | Responsibility |
|---|---|---|
| `src/FinLedger.Domain` | `net10.0` | Entities, enums, domain exceptions, `decimal(18,2)` accounting precision. |
| `src/FinLedger.Application` | `net10.0` | Posting engine, AR/AP, Philippine VAT/EWT rules, Smart Engine, reporting, `ActorGuard`, `ScreenAccessPolicy`. |
| `src/FinLedger.Infrastructure` | `net10.0` | EF Core `FinLedgerDbContext`, migrations, `DatabaseInitializer`, `DatabaseBackupService`, `CloudSyncService`, `DbSeeder`. |
| `src/FinLedger.Desktop` | `net10.0-windows` | Primary WinForms SQL Server client: 5 role dashboards, QuestPDF/ClosedXML exports, background Smart Engine, one-way cloud push. |
| `src/FinLedger.Maui` | `net10.0-android`, `net10.0-ios`, `net10.0-maccatalyst`, `net10.0-windows10.0.19041.0` | Offline SQLite companion client. See `docs/MAUI_PARITY.md`. |
| `tests/FinLedger.Tests` | `net10.0-windows` | xUnit tests: core accounting, Smart Engine, deployment/seeding, reporting/security, exports, role matrix. |

### Modular extension model (Module Manager)

The compiled `ModuleRegistry` remains the source of truth for built-in screens, while a database-backed catalog (`SYSTEM_MODULES` / `MODULE_FEATURES`) lets a **SuperAdmin** extend the product at runtime without a rebuild or schema change.

- **Built-in modules** are synchronised from `ModuleRegistry` on startup. Their code, icon, version and role matrix stay owned by the build; a SuperAdmin can still tune the description, sort order, licence flag and enabled flag.
- **Custom modules** are created from **Security & Administration â†’ Module Manager**. Each one gets a generated `CUSTOM_*` code, a display name that becomes its sidebar route, a role audience and an ordered set of feature cards.
- **Features** can point at an existing internal screen (for example `Financial Statements`), an external `http(s)` documentation/tool link, or stand alone as a reference card. Custom modules open a generated workspace that renders those cards.
- **Disabling vs deleting:** built-in modules and menu items can only be disabled; custom modules and custom features can be deleted. Every change is written to `AUDIT_LOGS` under `SYSTEM_MODULES` / `MODULE_FEATURES`.
- **Custom data tables:** from Module Manager â†’ **Data Tables**, a SuperAdmin can add an additive `MOD_*` table with typed columns. A table can also be linked to an existing core table (customers, vendors, users, departments, accounts, invoices, bills, journal entries, deals, claims, payments, periods or budgets), which adds a validated foreign-key column. Existing tables and rows are never changed; delete the module only after taking a backup, because a module that owns tables can be disabled but not deleted.
- **Navigation refresh:** the sidebar is rebuilt from the catalog after each catalog change. SuperAdmin/desktop only; the MAUI companion keeps its fixed flyout.

### Operational workflows added in this release

- **Alert rules:** SuperAdmin/FinanceManager can add a new smart-engine threshold (budget warning/exceeded, cost-surge or predicted overrun), edit severity, target role, status and threshold, or enable/disable a rule. Multiple rules may share a metric so an early-warning band (for example 70%) can sit next to the standard band (80%). All changes are audited under `ALERT_RULES`.
- **Tax codes:** edit an existing tax code (name, type, rate and posting account) or enable/disable it. Rate changes apply to new documents; posted invoices and bills keep the amounts captured when they were posted.
- **Journal drafts:** **Save Draft** accepts a temporarily unbalanced entry while supporting documents are gathered. Select a Draft row and choose **Edit Draft** to change the date, description or lines, then **Save Draft Changes** or **Save & Post**. Posted entries remain immutable and must be reversed.
- **Sales & CRM:** **Change Stage** moves a deal across Lead â†’ Qualified â†’ Proposal â†’ Won/Lost, updates win probability and notes, and audits the change. A deal that has already been converted to an invoice stays Won.
- **Account unlock:** the Users & Roles grid shows the lock-out time and failed-attempt count. **Unlock Account** explains when there is nothing to unlock and confirms when the lock has been cleared.
- **Cloud Sync:** the comparison screen is now a true scroll host, so every table card and KPI remains reachable on short displays.

Every role also gets **Ctrl+K** (command palette) and **F5** (refresh) in the desktop shell.

## Database configuration and profiles

`src/FinLedger.Desktop/appsettings.json` is read at startup from beside the executable:

```json
{
  "Database": {
    "ActiveProfile": "Local",
    "ApplyMigrations": true,
    "SeedDemoData": true
  },
  "ConnectionStrings": {
    "DefaultConnection": "Server=.\\SQLEXPRESS;Database=FinLedgerDB;Trusted_Connection=True;TrustServerCertificate=True;",
    "Local": "Server=.\\SQLEXPRESS;Database=FinLedgerDB;Trusted_Connection=True;TrustServerCertificate=True;",
    "MonsterASP": ""
  }
}
```

The connection string is resolved in this order:

1. **`FINLEDGER_CONNECTION_STRING`** â€” if set and non-empty, it wins and both profiles are bypassed.
2. **`Database:ActiveProfile = "MonsterASP"`** â€” uses `CloudSecretStore.Read()` (see below). If no cloud secret is configured, startup stops with an instruction to set `FINLEDGER_CLOUD_CONN` or save the string from the Cloud Sync screen.
3. **`Database:ActiveProfile = "Local"`** (the default) â€” uses `ConnectionStrings:Local`, falling back to `ConnectionStrings:DefaultConnection`.

`ConnectionStrings:MonsterASP` is intentionally empty and is **not** used for profile selection. Cloud credentials are never checked into `appsettings.json`.

`Database:ApplyMigrations` controls whether `DatabaseInitializer` applies checked-in EF Core migrations on startup. The checked-in schema can also be created once with `deploy/sql/01_init_finledgerdb.sql`.

### Seeding and Production safety

`Database:SeedDemoData` is the opt-in switch for the demonstration ledger (customers, vendors, bills, claims, budgets, posted invoice and partial payment).

- **Demo / Development:** reference data **and** demo transactions are seeded, and the five evaluation accounts are created with the shared demo password.
- **`SeedDemoData: false`:** reference data only (departments, users, fiscal periods, chart of accounts, tax codes, alert rules).
- **`DOTNET_ENVIRONMENT=Production`**: demo transactions are forced off **and** the five shared-password evaluation accounts are not created; a warning is written to the log instead, and real users must be provisioned by the deployment operator.
- **`ASPNETCORE_ENVIRONMENT=Production`**: only forces demo transactions off. The shared-password guard keys on `DOTNET_ENVIRONMENT`, so set that variable for a real production deployment.

Demo seeding is active when `SeedDemoData: true` and the effective environment â€” `DOTNET_ENVIRONMENT`, falling back to `ASPNETCORE_ENVIRONMENT` â€” is not `Production`. The desktop header no longer shows a badge; seeding is controlled entirely by configuration.

## Default user accounts (Development / evaluation only)

| Employee ID | Full name | Username | Email | Department | Role | Landing workspace |
|---|---|---|---|---|---|---|
| `EMP-0001` | Engr. Rainier Luis L. Yray | `superadmin` | rainier.yray@finledger.ph | Unassigned | System Administrator | Administration console |
| `EMP-0002` | Elena Cruz, CPA | `accountant` | elena.cruz@finledger.ph | Finance & Accounts | Accountant / Bookkeeper | Accountant workbench |
| `EMP-0003` | Marco Reyes, MBA | `finmanager` | marco.reyes@finledger.ph | Finance & Accounts | Finance Manager / Approver | Executive cockpit |
| `EMP-0004` | Liza Santos | `clerk` | liza.santos@finledger.ph | IT & Cloud Infra | Office Clerk | My workspace |
| `EMP-0005` | Carlo Mendoza, CIA | `auditor` | carlo.mendoza@finledger.ph | Unassigned | Auditor (read-only) | Audit & compliance view |

**Password for all five accounts: `password`** â€” available only when default-credential seeding is enabled (the default in Demo/Development; `DOTNET_ENVIRONMENT=Production` skips these accounts).

Workspace access is centralized in `ScreenAccessPolicy` and enforced by both the sidebar and the `RenderScreen` guard, so an unowned screen cannot be opened even through a dashboard shortcut.

## DPAPI cloud credentials

The MonsterASP connection string is stored outside source control:

- **Store:** `%LocalAppData%\FinLedger\cloud.dpapi`
- **Protection:** Windows DPAPI, `DataProtectionScope.CurrentUser` (the file is only decryptable by the same Windows user on the same machine).
- **Environment override:** `FINLEDGER_CLOUD_CONN` always takes precedence over the stored file.
- **Save path:** open **Cloud Sync** in the desktop header, paste the MonsterASP *Remote access* connection string, and click **Save Securely**. Saving an empty string deletes the stored file.
- `appsettings.json` remains free of cloud credentials; `.\check-system.ps1` fails if plaintext cloud credentials are found.

## One-Way Cloud Push (Local â†’ MonsterASP)

The local SQL Server `FinLedgerDB` is always the source of truth. The Cloud Sync screen performs a **one-way push**, not bidirectional replication.

Comparison:

- `CompareLocalAndCloudAsync` reads both databases and compares rows by primary key.
- Rows whose key is missing from the cloud count as **new**.
- Shared keys are compared **column by column** against the local values. Any content difference is reported as **`Modified (N)`**; a key-only comparison would miss in-place edits.

Push scope:

- All mutable tables in the sync allowlist: `DEPARTMENTS`, `USERS`, `FISCAL_PERIODS`, `CHART_OF_ACCOUNTS`, `TAX_CODES`, `CUSTOMERS`, `VENDORS`, `ALERT_RULES`, `JOURNAL_ENTRIES`, `JOURNAL_LINES`, `INVOICES`, `INVOICE_LINES`, `BILLS`, `BILL_LINES`, `PAYMENTS`, `EXPENSE_CLAIMS`, `EXPENSE_LINES`, `BUDGETS`, `SYSTEM_ALERTS`, `AUDIT_LOGS`.
- New rows are inserted (identity insert is enabled for identity tables).
- Shared rows are updated to the local values for every mutable table.
- **`AUDIT_LOGS` is append-only on the cloud:** local audit rows are inserted, never updated or deleted.
- Table/column identifiers are validated against the allowlist and bracket-quoted, so no unchecked identifier is interpolated into SQL.
- If the cloud schema is empty, `DatabaseInitializer` applies the migrations before the first push.
- Each push writes a local `CLOUD_SYNC` audit entry with inserted/updated totals.

Explicit limitations (by design):

- **Deletes are not propagated.** A row deleted locally remains in the cloud.
- **Cloud-side edits are not pulled back.** The local database never imports cloud changes; the next push overwrites shared rows with local values.
- The comparison is a point-in-time snapshot; very large datasets are held in memory for row comparison.

## Backup, restore and reset

All scripts accept `-Server` (default `.\SQLEXPRESS`).

### Backup (with verification)

Preferred wrapper â€” requires PowerShell 7, because `backup.ps1` uses the `??` operator:

```powershell
.\deploy\sql\backup.ps1
```

Optional parameters:

```powershell
.\deploy\sql\backup.ps1 -Server ".\SQLEXPRESS" `
  -BackupDirectory "C:\FinLedger\Backups" `
  -BackupFileName "FinLedgerDB_manual.bak"
```

The wrapper calls `deploy/sql/02_backup_finledgerdb.sql`, which:

- refuses to run if `FinLedgerDB` does not exist;
- writes a `CHECKSUM` backup (adds `COMPRESSION` only when the engine is not Express);
- immediately runs **`RESTORE VERIFYONLY`** and prints `Backup verified successfully`.

On Windows PowerShell 5.1, run the same SQL script from `cmd.exe`. The SQL Server service account can already write to the instance's default backup folder, so no extra permissions are needed:

```bat
cmd /c "sqlcmd -S .\SQLEXPRESS -E -b -v BackupDirectory=""C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup"" BackupFileName=""FinLedgerDB_manual.bak"" -i deploy\sql\02_backup_finledgerdb.sql"
```

Replace `MSSQL16.SQLEXPRESS` with the folder returned by `SELECT SERVERPROPERTY('InstanceDefaultBackupPath')` on your machine. The SQL Server service account must be able to write to and read from whichever backup folder you use.

The SuperAdmin **Database Backup & Restore** screen is an audited convenience UI, not the verification path: it runs `BACKUP ... WITH INIT, CHECKSUM, COMPRESSION` and a single-user restore without `RESTORE VERIFYONLY`. SQL Server Express rejects `COMPRESSION`, so use the script above on `.\SQLEXPRESS`; the screen can still restore an already-verified `.bak`. The screen also exports full-ledger JSON and Excel archives.

### Restore (verified, destructive)

PowerShell 7:

```powershell
.\deploy\sql\restore.ps1 -BackupPath "C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup\FinLedgerDB_manual.bak"
```

Windows PowerShell 5.1 with a path containing spaces â€” run from `cmd.exe`:

```bat
cmd /c "sqlcmd -S .\SQLEXPRESS -E -b -v BackupPath=""C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup\FinLedgerDB_manual.bak"" -i deploy\sql\03_restore_finledgerdb.sql"
```

`deploy/sql/03_restore_finledgerdb.sql` runs `RESTORE VERIFYONLY` first, forces single-user mode, restores with `REPLACE, RECOVERY`, then returns the database to multi-user mode. Adjust the `MSSQL16.SQLEXPRESS` folder name if your instance differs, and close all FinLedger clients before restoring.

### Reset (confirmation required)

```powershell
.\deploy\sql\reset-db.ps1
```

The script prints a red warning and requires typing **`RESET`** before dropping and recreating `FinLedgerDB`; anything else aborts with no changes. Unattended use must opt in explicitly:

```powershell
.\deploy\sql\reset-db.ps1 -Force
```

`-AlsoCleanLogs` additionally removes desktop log files. This permanently destroys all local accounting data.

## Getting started (local dev)

### Prerequisites

- **Windows** (Desktop app is WinForms; tests also target `net10.0-windows`).
- **.NET SDK 10.0** (matching the solution target). Verify with `dotnet --version`.
- **SQL Server Express/Local SQL Server** (default expects `.\SQLEXPRESS`).
- Optional: **PowerShell 7+** for `deploy/sql/*.ps1` convenience wrappers (the SQL scripts work in any shell via `sqlcmd`).

### Clone and run

```powershell
git clone <your-repo-url>
cd FinLedger
dotnet restore FinLedger.slnx
dotnet build FinLedger.slnx -c Debug
dotnet run --project src/FinLedger.Desktop/FinLedger.Desktop.csproj
```

On first startup (default config) the app will connect to `.\SQLEXPRESS`, apply EF Core migrations (if enabled), seed reference data, and (in demo mode) seed demo data + evaluation users.

### Default demo login (Dev/Demo only)

- Username: `superadmin` / `accountant` / `finmanager` / `clerk` / `auditor`
- Password: `password`

These are created only when default-credential/demo seeding is enabled (default). In production (`DOTNET_ENVIRONMENT=Production`) shared-password demo accounts are not created.

## Build, test and system check

```powershell
# restore packages
dotnet restore FinLedger.slnx

# build (full solution; note Maui may fail to restore if offline)
dotnet build FinLedger.slnx --nologo

# build desktop only (recommended for Windows desktop work)
dotnet build src/FinLedger.Desktop/FinLedger.Desktop.csproj -c Release --nologo

# run tests (xUnit)
dotnet test FinLedger.slnx --nologo
```

One-command verification:

```powershell
.\check-system.ps1
```

`check-system.ps1` verifies the six-project structure, required assets/scripts, the DPAPI secret store, the central screen policy, the publish profile, and configuration safety (valid `ActiveProfile`, empty `ConnectionStrings:MonsterASP`, no plaintext credentials, `reset-db.ps1` confirmation guard). It then runs the build and the test suite and exits non-zero if any check fails.

> **Note:** If you do not have the MAUI workloads / mobile SDKs or you are offline, `FinLedger.slnx` may fail restoring/building `FinLedger.Maui`. Use the desktop-only build command above; the core app and tests do not depend on MAUI runtime.

### Test coverage

The xUnit tests are spread across:

| File | Focus |
|---|---|
| `CoreAndSmartEngineTests.cs` | Ledger posting, VAT/EWT, reversals, claims, budgets, audit, RBAC, regression/projection edge cases, alert dismissal persistence, as-of budget cap, brand-new spend. |
| `DatabaseDeploymentTests.cs` | Migration discovery, reference-only seeding, idempotent demo seeding, provider-aware backup/restore, archive DTO. |
| `ReportingAndSecurityTests.cs` | Login lockout, auditor write denial, aging/tax reporting. |
| `ExportAndAccessTests.cs` | QuestPDF `%PDF-` output, ClosedXML workbook/sheet values, role summary PDF/Excel, full `ScreenAccessPolicy` role matrix. |
| `ComplianceAndModuleTests.cs` | Module registry/catalog seeding, custom-module role access, CRM quote-to-invoice, BIR EOPT/ATC/TIN rules, posted-document immutability, PFRS balance sheet. |

## Publishing a self-contained Windows build

```powershell
dotnet publish src\FinLedger.Desktop\FinLedger.Desktop.csproj `
  -p:PublishProfile=Win64SelfContained
```

Profile: `src/FinLedger.Desktop/Properties/PublishProfiles/Win64SelfContained.pubxml`.

- `win-x64`, `SelfContained=true` â€” the target machine does not need a .NET runtime.
- Not single-file, not trimmed, not ReadyToRun; output keeps native QuestPDF/Skia assets intact.
- Output folder: `src/FinLedger.Desktop/bin/Release/net10.0-windows/publish/win-x64/`.
- `appsettings.json` is copied beside the executable with `ConnectionStrings:MonsterASP` empty. Configure cloud access with `FINLEDGER_CLOUD_CONN` or by saving the secret from the Cloud Sync screen.

## Repository layout

```
FinLedger.slnx                  # solution (5 app projects + 1 test project)
README.md                       # main documentation
.gitignore / .gitattributes     # git hygiene (no bin/obj/logs/secrets)
check-system.ps1                # local verification script
opencode.json                   # local tool config (safe to keep; no secrets)
Modelfile-qwen35                # local model config (optional)
assets/
  brand/                        # logo/icon assets used by the app
deploy/
  sql/                         # DB init/backup/restore/reset scripts + SQL README
docs/
  DEFENSE_RUNBOOK.md           # demo/defense checklist
  MAUI_PARITY.md               # desktop vs MAUI scope
src/
  FinLedger.Domain/            # entities/enums/domain rules
  FinLedger.Application/       # services/use-cases/policies
  FinLedger.Infrastructure/    # EF Core DbContext, migrations, persistence services
  FinLedger.Desktop/           # WinForms desktop app (primary)
  FinLedger.Maui/              # MAUI companion app (offline SQLite)
tests/
  FinLedger.Tests/             # xUnit tests
```

## GitHub / source-control checklist (important files)

This repo is ready to push to GitHub with the important source files included:

- **Keep/commit:** `src/`, `tests/`, `docs/`, `deploy/`, `assets/`, `FinLedger.slnx`, `README.md`, `check-system.ps1`, `.gitignore`, `.gitattributes`, `appsettings.json` (template only).
- **Do NOT commit:** `bin/`, `obj/`, `.vs/`, `logs/`, `TestResults/`, `*.user`, `*.bak`, local DB files, and DPAPI secrets (`%LocalAppData%\FinLedger\cloud.dpapi`).
- **Secrets/config:** `appsettings.json` must not contain real cloud credentials (`ConnectionStrings:MonsterASP` should remain empty). Use `FINLEDGER_CLOUD_CONN` or the in-app Cloud Sync "Save Securely" (DPAPI) for the MonsterASP string.
- **Migrations:** EF Core migrations under `src/FinLedger.Infrastructure/Persistence/Migrations/` are source-of-truth and must be committed.
- **Brand/assets:** files under `assets/brand/` are required by desktop publish/UI and are included.

### Quick pre-push sanity check

```powershell
.\check-system.ps1
dotnet build src/FinLedger.Desktop/FinLedger.Desktop.csproj -c Release --nologo
dotnet test tests/FinLedger.Tests/FinLedger.Tests.csproj -c Release --nologo
```

## Troubleshooting

- **`Database cannot be opened / server not found`**: make sure SQL Server (`.\SQLEXPRESS` by default) is running and `ConnectionStrings:Local` in `src/FinLedger.Desktop/appsettings.json` is correct.
- **Migrations/schema errors after pulling changes**: keep `Database:ApplyMigrations=true` for local dev, or run the SQL init/migration flow in `deploy/sql/`. Do not delete `FinLedgerDB` unless you intentionally want a reset.
- **Cloud Sync compare/sync schema mismatch (e.g. missing column like `RuleKind`)**: run **Cloud Sync -> Sync Local ? Cloud Now** once to apply additive migrations to the cloud DB, then refresh compare. (The compare/sync now tolerates some drift, but the cloud should still be migrated.)
- **Cloud sync says no cloud connection configured**: set `FINLEDGER_CLOUD_CONN` or save the MonsterASP connection string via the in-app Cloud Sync screen (stored encrypted with Windows DPAPI per-user).
- **Full solution build fails with `NU1301` / NuGet DNS errors**: this is usually `FinLedger.Maui` restore/network related. Build the desktop project directly (`dotnet build src/FinLedger.Desktop/FinLedger.Desktop.csproj`).
- **Tests fail to run on non-Windows**: the desktop/tests target `net10.0-windows`.

## Operational notes

- Branding assets are `assets/brand/finledger-logo.png` and `assets/brand/finledger.ico`; Dark/Light themes and font scaling are preserved.
- Logs default to `logs\\` beside the executable and fall back to `%LocalAppData%\\FinLedger\\logs`.
- Global unhandled exceptions (UI thread, `AppDomain`, unobserved tasks) are logged through `AppLogger` and surfaced with `UiFactory.Error`.
- The background Smart Engine evaluates every 15 minutes. Dismissed alerts are deduplicated on rule + user + headline regardless of dismissal state, so a dismissed alert is not recreated by the next cycle.
- Budget evaluation only counts postings up to the as-of date; regression alerts require at least two historical points; brand-new spend is labelled `(New)` with a null QoQ percentage and no claimed potential saving.

