# FinLedger SQL Server deployment

These scripts create and protect the SQL Server database used by the desktop
application (`Server=.\SQLEXPRESS;Database=FinLedgerDB`).

## First-time database creation (DBA path)

```powershell
sqlcmd -S .\SQLEXPRESS -E -b -i deploy\sql\01_init_finledgerdb.sql
```

`01_init_finledgerdb.sql` is idempotent:

- creates `FinLedgerDB` when missing;
- creates every table, primary/foreign key constraint and index used by
  `FinLedgerDbContext`;
- adds reporting views `vw_TrialBalance`, `vw_InvoiceBalances`,
  `vw_BillBalances` and `vw_BudgetVsActual`;
- records the initial EF Core migration so the application can apply future
  migrations without re-creating tables.

The application also supports a purely application-driven deployment: start the
desktop client and `DatabaseInitializer` applies the checked-in EF Core
migrations, then `DbSeeder.SeedReferenceDataAsync` loads departments, users,
fiscal periods, chart of accounts, tax codes and alert rules.

## Seeding profiles

`appsettings.json`:

```json
"Database": {
  "ApplyMigrations": true,
  "SeedDemoData": true
}
```

- `SeedDemoData: false` seeds reference data only. Use this for production.
- `SeedDemoData: true` additionally loads the demonstration ledger (customers,
  vendors, bills, claims, budgets, a posted invoice and a partial payment).
- Setting `DOTNET_ENVIRONMENT=Production` or
  `ASPNETCORE_ENVIRONMENT=Production` forces demo data off regardless of the
  JSON value.

## Backup

```powershell
sqlcmd -S .\SQLEXPRESS -E -b `
  -v BackupDirectory="C:\FinLedger\Backups" BackupFileName="FinLedgerDB_manual.bak" `
  -i deploy\sql\02_backup_finledgerdb.sql
```

The script performs a compressed, checksummed backup and then runs
`RESTORE VERIFYONLY`.

The desktop SuperAdmin screen **Database Backup & Restore** performs the same
backup, plus JSON/Excel full-ledger archives, and writes an audit entry for each
operation.

## Restore

```powershell
sqlcmd -S .\SQLEXPRESS -E -b -v BackupFile="C:\FinLedger\Backups\FinLedgerDB_manual.bak" `
  -i deploy\sql\03_restore_finledgerdb.sql
```

Close all FinLedger clients before restoring. Restart the application after a
restore completes.

## Notes

- SQL Server must be able to read the backup folder and write to it under its
  own service account. `C:\FinLedger\Backups` should grant `MSSQL$SQLEXPRESS`
  modify rights.
- The desktop error log defaults to `logs\` beside the executable and falls back
  to `%LOCALAPPDATA%\FinLedger\logs` when that location is read-only.
