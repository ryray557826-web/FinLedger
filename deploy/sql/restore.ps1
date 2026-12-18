param(
    [Parameter(Mandatory = $true)]
    [string]$BackupPath,
    [string]$Server = ".\SQLEXPRESS"
)

$ErrorActionPreference = "Stop"
Write-Host "Restoring FinLedgerDB on $Server from $BackupPath ..." -ForegroundColor Yellow
sqlcmd -S $Server -E -b -v BackupPath="$BackupPath" -i "$PSScriptRoot\03_restore_finledgerdb.sql"
