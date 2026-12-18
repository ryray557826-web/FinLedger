param(
    [string]$Server = ".\SQLEXPRESS",
    [switch]$AlsoCleanLogs,
    [switch]$Force
)

$ErrorActionPreference = "Stop"

if (-not $Force) {
    Write-Host ""
    Write-Host "WARNING: this permanently drops the FinLedgerDB database on '$Server'." -ForegroundColor Red
    Write-Host "All local accounting data will be destroyed. This cannot be undone." -ForegroundColor Red
    $answer = Read-Host "Type 'RESET' to continue (anything else aborts)"
    if ($answer -cne "RESET") {
        Write-Host "Reset aborted. No changes were made." -ForegroundColor Yellow
        exit 1
    }
}

Write-Host "Resetting FinLedgerDB on $Server ..." -ForegroundColor Yellow

sqlcmd -S $Server -E -b -Q @"
USE [master];
IF DB_ID(N'FinLedgerDB') IS NOT NULL
BEGIN
    ALTER DATABASE [FinLedgerDB] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [FinLedgerDB];
END
"@

sqlcmd -S $Server -E -b -i "$PSScriptRoot\01_init_finledgerdb.sql"

if ($AlsoCleanLogs) {
    Remove-Item "src\FinLedger.Desktop\bin\Debug\net10.0-windows\logs\*.log" -Force -ErrorAction SilentlyContinue
}

Write-Host "FinLedgerDB has been wiped and recreated cleanly. Launch FinLedger.Desktop (F5) to auto-seed fresh baseline data." -ForegroundColor Green
