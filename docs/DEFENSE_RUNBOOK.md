# FinLedger Live Defense Runbook

One-page operating script for a live demo: **15 min pre-flight → 25 min five-role golden path → backup/cloud verification → fallbacks**.

Everything below reflects the verified repository state: **6 projects, 0 build errors, 60/60 tests, 0 vulnerable packages**.

---

## 0. Pre-flight (do this 15 minutes before)

Run from the repository root in Windows PowerShell.

| # | Check | Command / expected result |
|---|---|---|
| 1 | Full system gate | `.\check-system.ps1` → ends with `=== ALL CHECKS PASSED: SYSTEM READY ===` (build 0 errors, 60/60 tests) |
| 2 | SQL service | `Get-Service 'MSSQL$SQLEXPRESS'` → `Running` (if not: `Start-Service 'MSSQL$SQLEXPRESS'`, may need an elevated shell) |
| 3 | Database exists | `sqlcmd -S .\SQLEXPRESS -E -Q "SELECT DB_ID('FinLedgerDB') AS DbId"` → `DbId` not NULL |
| 4 | Demo configuration | `src\FinLedger.Desktop\appsettings.json` has `"ActiveProfile": "Local"`, `"SeedDemoData": true`, `"MonsterASP": ""` |
| 5 | Production mode **off** | `$env:DOTNET_ENVIRONMENT` must not be `Production` (unset is safest). If it is `Production`, the five demo accounts are never created and demo data is skipped. |
| 6 | Smoke login | Launch the desktop app, sign in as `accountant` / `password`; header shows the **DEMO MODE** pill and `Q4 2026 Open` |
| 7 | Backup artifact | Run the verified backup in §4 before the demo starts |
| 8 | MonsterASP fallback (optional) | If local SQL cannot run, set `$env:FINLEDGER_CONNECTION_STRING` to the MonsterASP string (or `ActiveProfile=MonsterASP` plus `$env:FINLEDGER_CLOUD_CONN`); see §7. Unset before returning to Local. |

> Local database safety: do **not** run `reset-db.ps1` or restore during the defense unless you intend to destroy the current local ledger.

---

## 1. Golden path at a glance

| Role | Login | Demonstrate | Proof point |
|---|---|---|---|
| Accountant | `accountant` / `password` | Post a journal entry → post an invoice → collect a payment → export statements | Double-entry posting, VAT, AR aging, QuestPDF/ClosedXML exports |
| Office Clerk | `clerk` / `password` | Submit an expense claim | Claim moves to `Submitted` and appears in the Finance Manager approval queue; the decision notification arrives after approval |
| Finance Manager | `finmanager` / `password` | Approve the claim → Smart Alerts → Budget vs Actual → QoQ → Projections → Finance Summary | Auto-post on approval, 80% budget warning, 15% QoQ surge, dismissal persistence |
| System Administrator | `superadmin` / `password` | Users, fiscal periods, alert thresholds, Module Manager, audit trail, backup console | RBAC, period lock, runtime modules, audited operations |
| Auditor | `auditor` / `password` | Read-only audit, aging, statements, tax summary | Read-only banner; no create/edit actions |

The header also toggles **Dark/Light** and persists the choice. **Profile → Text Size** offers 100 / 112 / 125 / 138 / 150 %.

---

## 2. Accountant — books and exports

1. **Journal Entries → + New Journal Entry.** Date `2026-12-11`, description `Defense demo accrual`, two lines: debit `6140 General Operating Expense` `2,500.00`, credit `1110 Cash and Cash Equivalents` `2,500.00`. Select `IT` in the optional **Department** column for the debit line so the charge participates in department analysis. Click **Post Entry**. Note the entry number; it must appear in the journal list.
   - **Draft workflow:** click **Save Draft** with only one line to show that drafts tolerate an incomplete entry. Select the Draft row → **Edit Draft**, add the balancing line, then **Save Draft Changes** (audited `Version` bump) or **Save & Post** (enforces balance and the open period). Posted rows offer **Reverse Posted Entry**, never edit.
   - **Sales & CRM:** open **Sales & CRM**, select a deal → **Change Stage**, move it to `Proposal` with a new win probability/notes, and show the audited update. Convert a `Won` deal to an invoice; further stage changes on that deal are blocked because the invoice now owns it.
2. **Invoices (AR) → + New Invoice.** Customer `Pacific Meridian Corp.`, issue date today, due date +30 days, one line: account `4100 Service Revenue`, tax `OVAT12`, qty `1`, unit price `10,000.00`; **Save & Post**. The invoice total is `11,200.00` (12 % output VAT).
3. **Disbursements → + Collect Invoice (AR).** Pick the new invoice, amount `5,000.00`, method `Bank Transfer`, reference `DEF-PAY-1`; **Post Payment**. Open **AR/AP Aging** and show the remaining balance.
4. Optional context: seeded `INV-2026-0001` is `50,000.00 + 12 % VAT = 56,000.00`, with `50,000.00` already collected (`SEED-PAY-1`), so `6,000.00` VAT is still open.
5. **Financial Statements → Export PDF**, then **Export Excel**. Open both files. **Tax Summary → Export PDF**.
6. Header **Accountant Summary → Export PDF / Export Excel**.

## 3. Office Clerk → Finance Manager — claim and Smart Engine

1. Sign in as `clerk`. **New Expense Claim**: account `6120 Software Subscriptions`, amount `1,500.00`, description `Defense demo claim`, attach a receipt if available, **Submit for Approval**. The claim number appears under **My Claims** with status `Submitted`.
2. Sign out; sign in as `finmanager`. **Approval Queue** shows the clerk's claim. Select it → **Approve & Auto-Post** → confirm. The success dialog reports the posted journal entry number; the claim leaves the pending queue.
3. Sign back in as `clerk` → **My Notifications** shows the approval decision; **Mark as Read** persists the dismissal.
4. Sign back in as `finmanager` and open **Smart Alerts → Run Smart Engine Now**. Seeded baseline (as of 2026-11-16):
   - **QoQ Cost Surge**: Software Subscriptions `6120` moved from `400,000.00` (Q3: 150k + 250k) to `520,000.00` (Q4: 240k + 250k + the already-approved `CLM-0412` 30k) = **+30.0 %**, above the 15 % rule.
   - **Budget Approaching Limit**: Q4 2026 budget `600,000.00` vs `520,000.00` actual = **86.7 %**, above the 80 % warning and below the 100 % exceeded threshold.
   - **Predicted Overrun**: Cloud & Server Hosting `6130` history `380k / 400k / 430k / 460k`, Q1 2027 budget `470,000.00`; regression projects ≈ `485,000.00` = ≈ `103 %`.
   - After the demo entries, the live figures shift slightly: `6120` becomes `521,500.00` → ≈ `86.9 %` of budget and ≈ `+30.4 %` QoQ. The accountant's `2,500.00` charge to `6140` (zero prior-quarter spend) correctly appears as a **`(New)`** cost-surge alert.
5. Select one alert → **Dismiss Alert**. Reopen **Smart Alerts** or re-run the engine **without adding new transactions**; the **Dismissed** column stays `Yes` because deduplication uses rule + user + headline regardless of dismissal state.
6. **Budget vs Actual** (Q4 2026, `6120`) shows ≈ `86.9 %` after the claim. **QoQ Comparison** shows the `6120` surge at ≈ `+30.4 %`. **Projections** shows the regression line and the Q1 2027 overrun.
7. Header **Finance Summary → Export PDF** and **Export Excel**.

## 4. System Administrator — controls, backup, audit

1. **Users & Roles**: show `superadmin`, `accountant`, `finmanager`, `clerk`, `auditor`, all active. **Departments** and **Fiscal Periods**: Q1–Q3 2026 are seeded `Locked`; Q4 2026 is `Open`.
2. **Alert Rules & Thresholds**: change `BUDGET_WARNING` from 80 to 85, save, then restore 80. Then click **+ New Rule** to add a second budget-warning band (for example `BUDGET_WARNING_EARLY` at 65%, target `FinanceManager`) and show the engine raising both bands independently. Use **Enable / Disable** to park a rule. Every change is audited under `ALERT_RULES`.
   - **Unlock Account:** with a user selected, point at the lock column (lock-out time and failed attempts). **Unlock Account** confirms when it has cleared a lock, and explains when there is nothing to unlock instead of doing nothing silently.
   - **Tax Codes:** select a tax code and use **Edit / New Version** to change rate, type or posting account, or **Enable / Disable** it. Rate changes apply to new documents; already-posted invoices and bills keep their captured amounts.
   - **Module data tables:** in Module Manager select a module → **Data Tables** → **New Table**. Name the table, pick typed columns, and optionally relate it to an existing core table (customers, vendors, invoices, bills, journal entries, deals, claims, payments, accounts, departments, users, periods or budgets). The dialog previews the physical `MOD_*` name; creation is additive and audited under `MODULE_TABLES`.
3. **Audit Trail**: filter by user or entity; the journal, invoice, payment, claim approval and threshold change are all recorded.
4. **Module Manager**: show the seeded built-in catalog. Create a custom module (for example `Inventory & Warehouse`, roles `SuperAdmin` + `Office Clerk`), add a feature card with an owner and an optional `https://` link, then show it appearing in the Office Clerk sidebar. Disable it to hide it, re-enable, then delete the custom module. Point out that built-in modules can only be disabled. The sidebar now groups screens by module and **Ctrl+K** jumps to any screen.
5. **Database Backup & Restore**: show the console (Backup, Restore, Export Ledger JSON, Export Ledger Excel, logs).

   > **Express limitation (verified):** the in-app **Backup Database** executes `BACKUP ... WITH COMPRESSION`, which SQL Server Express rejects (`BACKUP DATABASE WITH COMPRESSION is not supported on Express Edition`). The in-app Restore also does not run `RESTORE VERIFYONLY`.

   For the defense, run the repository's verified backup instead and show the printed verification:

   ```powershell
   # PowerShell 7 (backup.ps1 uses the ?? operator):
   .\deploy\sql\backup.ps1

   # Windows PowerShell 5.1 fallback (this machine): run from cmd.exe.
   # Writes to the instance default folder, which MSSQL$SQLEXPRESS can already access.
   cmd /c "sqlcmd -S .\SQLEXPRESS -E -b -v BackupDirectory=""C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup"" BackupFileName=""FinLedgerDB_manual.bak"" -i deploy\sql\02_backup_finledgerdb.sql"
   ```

   Replace `MSSQL16.SQLEXPRESS` if your instance folder differs (`SELECT SERVERPROPERTY('InstanceDefaultBackupPath')`). Expected tail: `The backup set on file 1 is valid.` and `Backup verified successfully: ...`.
6. If asked to restore (only with permission): close the app, then run one of the following (replace the path with the actual `.bak`):
   ```powershell
   # PowerShell 7
   .\deploy\sql\restore.ps1 -BackupPath "C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup\FinLedgerDB_manual.bak"
   ```
   ```bat
   :: Windows PowerShell 5.1 host, path contains spaces: run from cmd.exe
   cmd /c "sqlcmd -S .\SQLEXPRESS -E -b -v BackupPath=""C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup\FinLedgerDB_manual.bak"" -i deploy\sql\03_restore_finledgerdb.sql"
   ```
   The script runs `RESTORE VERIFYONLY`, forces single-user, restores with `REPLACE, RECOVERY`, then multi-user. Restart the app.
7. **Cloud Sync & Comparison**: see §5.

## 5. One-way cloud verification (Local → MonsterASP)

If a MonsterASP connection string is available:

1. Header **Cloud Sync** (or the SuperAdmin/Accountant/Finance Manager sidebar screen **Cloud Sync & Comparison**), paste the MonsterASP *Remote access* connection string, **Save Securely**. It is DPAPI-encrypted at `%LocalAppData%\FinLedger\cloud.dpapi`; `FINLEDGER_CLOUD_CONN` overrides it.
2. On **Cloud Sync & Comparison**, click **Refresh Compare** → status `Connected to MonsterASP | N new and M modified local row(s) pending a one-way push.`
3. **Push Local -> Cloud** → report shows per-table `Inserted (New)` / `Updated`, then `Push Complete | Inserted: X | Updated: Y`.
4. **Refresh Compare** again → the business tables show `Synced`. `AUDIT_LOGS` will still show one pending new row: the local `CLOUD_SYNC` audit entry is written *after* the copy, and the audit ledger is intentionally insert-only. That single row is expected, not a failure.
5. Explain the scope: local is authoritative; all sync-allowlist tables are inserted/updated; `AUDIT_LOGS` is insert-only in the cloud; local deletes are not propagated; cloud-side edits are never pulled back.

If there is no cloud credential or no network: open the screen, show the saved-secret status and the one-way warning text, and state that the local golden path is unaffected.

## 6. Auditor — read-only compliance

1. Sign in as `auditor`. The header shows the read-only banner; the sidebar contains only **Dashboard, Audit Trail, AR/AP Aging, Financial Statements, Tax Summary**.
2. **Audit Trail**: verify all actions from the previous roles, including the claim approval and alert dismissal.
3. **AR/AP Aging**, **Financial Statements**, **Tax Summary**: show figures; **Export PDF** still works.
4. If a write screen is forced programmatically, `ScreenAccessPolicy` redirects to Dashboard; service-level `ActorGuard` also rejects auditor writes.

---

## 7. Fallbacks

| Symptom | Recovery |
|---|---|
| SQL service stopped | `Start-Service 'MSSQL$SQLEXPRESS'` (elevated) or `net start MSSQL$SQLEXPRESS`, then retry |
| `FinLedgerDB` missing or empty | Launch the desktop app; startup applies migrations and seeds reference + demo data. Or run `sqlcmd -S .\SQLEXPRESS -E -b -i deploy\sql\01_init_finledgerdb.sql` |
| Demo accounts missing | Confirm `DOTNET_ENVIRONMENT` is not `Production`, then restart the app. The demo ledger additionally requires `SeedDemoData: true` |
| Demo ledger missing | Confirm `SeedDemoData: true` and `DOTNET_ENVIRONMENT` is not `Production`; restart. Only if a clean slate is explicitly approved: `.\deploy\sql\reset-db.ps1` and type `RESET` |
| Cloud/network down | Continue the local golden path; cloud sync is optional |
| MonsterASP-only fallback | Set `$env:FINLEDGER_CONNECTION_STRING` to the MonsterASP string (overrides both profiles), or set `ActiveProfile` to `MonsterASP` and `$env:FINLEDGER_CLOUD_CONN`. This makes the cloud DB the primary database, so a one-way push demo is no longer meaningful; unset afterwards |
| Need the instance backup folder | `sqlcmd -S .\SQLEXPRESS -E -h -1 -W -Q "SET NOCOUNT ON; SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000));"` |

## 8. Closing statement (30 seconds)

> FinLedger is a six-project .NET 10 solution: Domain, Application, Infrastructure, Desktop, MAUI, and Tests. The build has zero errors, all 60 automated tests pass, and no package is vulnerable. The Windows desktop client is the primary SQL Server system with five role dashboards; MAUI is the offline SQLite companion. Cloud sync is a deliberate one-way push to MonsterASP with DPAPI-protected credentials, insert-only audit logs, and no delete propagation. Backups are checksummed and verified with `RESTORE VERIFYONLY`.

## 9. Do not do during the defense

- Do not set `DOTNET_ENVIRONMENT=Production` (it removes the five demo accounts and demo data).
- Do not run `reset-db.ps1`, `restore.ps1`, or `-Force` variants without explicit approval.
- Do not put cloud credentials in `appsettings.json` or any tracked file.
- Do not edit C#, SQL, or test files in the middle of the demo.
