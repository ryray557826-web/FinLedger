param(
    [string]$Server = ".\SQLEXPRESS",
    [string]$BackupDirectory = "",
    [string]$BackupFileName = "FinLedgerDB_$(Get-Date -Format 'yyyyMMdd_HHmmss').bak"
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($BackupDirectory)) {
    $defaultDir = sqlcmd -S $Server -E -h -1 -W -Q "SET NOCOUNT ON; SELECT COALESCE(CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000)), N'C:\FinLedger\Backups');" | Select-Object -First 1
    $BackupDirectory = ($defaultDir ?? "C:\FinLedger\Backups").Trim()
}
New-Item -ItemType Directory -Path $BackupDirectory -Force | Out-Null

Write-Host "Backing up FinLedgerDB on $Server -> $BackupDirectory\$BackupFileName ..." -ForegroundColor Cyan
sqlcmd -S $Server -E -b -v BackupDirectory="$BackupDirectory" BackupFileName="$BackupFileName" -i "$PSScriptRoot\02_backup_finledgerdb.sql"
