$ErrorActionPreference = "Continue"
Write-Host "`n=== FINLEDGER SYSTEM COMPLETION CHECK ===" -ForegroundColor Cyan

$checks = @(
    @{ Name = "Domain Project"; Path = "src\FinLedger.Domain\FinLedger.Domain.csproj" },
    @{ Name = "Application Project"; Path = "src\FinLedger.Application\FinLedger.Application.csproj" },
    @{ Name = "Infrastructure Project"; Path = "src\FinLedger.Infrastructure\FinLedger.Infrastructure.csproj" },
    @{ Name = "Desktop Project"; Path = "src\FinLedger.Desktop\FinLedger.Desktop.csproj" },
    @{ Name = "MAUI Project"; Path = "src\FinLedger.Maui\FinLedger.Maui.csproj" },
    @{ Name = "xUnit Tests Project"; Path = "tests\FinLedger.Tests\FinLedger.Tests.csproj" },
    @{ Name = "EF Core Migrations"; Path = "src\FinLedger.Infrastructure\Persistence\Migrations" },
    @{ Name = "SQL Server Init Script"; Path = "deploy\sql\01_init_finledgerdb.sql" },
    @{ Name = "MonsterASP SQL Init Script"; Path = "deploy\sql\01_init_monsterasp.sql" },
    @{ Name = "SQL Backup & Restore Scripts"; Path = "deploy\sql\02_backup_finledgerdb.sql" },
    @{ Name = "Local -> Cloud Sync Service"; Path = "src\FinLedger.Infrastructure\Persistence\CloudSyncService.cs" },
    @{ Name = "Desktop Cloud Sync Modal"; Path = "src\FinLedger.Desktop\Forms\CloudSyncModal.cs" },
    @{ Name = "DPAPI Cloud Secret Store"; Path = "src\FinLedger.Desktop\Services\CloudSecretStore.cs" },
    @{ Name = "Central Screen Access Policy"; Path = "src\FinLedger.Application\Services\ScreenAccessPolicy.cs" },
    @{ Name = "Win64 Self-Contained Publish Profile"; Path = "src\FinLedger.Desktop\Properties\PublishProfiles\Win64SelfContained.pubxml" },
    @{ Name = "FinLedger Logo PNG"; Path = "assets\brand\finledger-logo.png" },
    @{ Name = "FinLedger App Icon (.ico)"; Path = "assets\brand\finledger.ico" },
    @{ Name = "README Documentation"; Path = "README.md" },
    @{ Name = "Git Ignore"; Path = ".gitignore" },
    @{ Name = "Git Attributes"; Path = ".gitattributes" },
    @{ Name = "Defense Runbook"; Path = "docs\DEFENSE_RUNBOOK.md" },
    @{ Name = "MAUI Parity Doc"; Path = "docs\MAUI_PARITY.md" },
    @{ Name = "SQL README"; Path = "deploy\sql\README.md" }
)

$missing = 0
foreach ($c in $checks) {
    if (Test-Path $c.Path) { Write-Host "[OK]   $($c.Name)" -ForegroundColor Green }
    else { Write-Host "[MISS] $($c.Name) -> $($c.Path)" -ForegroundColor Red; $missing++ }
}

$scratch = Get-ChildItem "src\FinLedger.Desktop\Screens\*.txt" -ErrorAction SilentlyContinue
if ($scratch.Count -eq 0) { Write-Host "[OK]   No scratch .txt files in Screens" -ForegroundColor Green }
else { Write-Host "[WARN] Scratch .txt files found: $($scratch.Name -join ', ')" -ForegroundColor Yellow }

$hardcoded = Select-String -Path "src\FinLedger.Desktop\Forms\MainShellForm.cs" -Pattern '380000f|"75\.0%"' -Quiet
if (-not $hardcoded) { Write-Host "[OK]   No hard-coded chart values in MainShellForm.cs" -ForegroundColor Green }
else { Write-Host "[WARN] Hard-coded dashboard chart values still detected" -ForegroundColor Yellow }

# ---- Configuration safety -------------------------------------------------
Write-Host "`n--- Configuration Safety ---" -ForegroundColor Cyan
$configOk = $true
$configPath = "src\FinLedger.Desktop\appsettings.json"
if (-not (Test-Path $configPath)) {
    Write-Host "[FAIL] appsettings.json is missing" -ForegroundColor Red
    $configOk = $false
}
else {
    try {
        $cfg = Get-Content -Raw $configPath | ConvertFrom-Json
    }
    catch {
        Write-Host "[FAIL] appsettings.json is not valid JSON: $($_.Exception.Message)" -ForegroundColor Red
        $configOk = $false
        $cfg = $null
    }

    if ($null -ne $cfg) {
        $profile = $cfg.Database.ActiveProfile
        if ($profile -in @("Local", "MonsterASP")) {
            Write-Host "[OK]   ActiveProfile = '$profile'" -ForegroundColor Green
        }
        else {
            Write-Host "[FAIL] ActiveProfile must be 'Local' or 'MonsterASP' (found '$profile')" -ForegroundColor Red
            $configOk = $false
        }

        $cloud = $cfg.ConnectionStrings.MonsterASP
        if ([string]::IsNullOrWhiteSpace($cloud)) {
            Write-Host "[OK]   ConnectionStrings.MonsterASP is empty (use DPAPI / FINLEDGER_CLOUD_CONN)" -ForegroundColor Green
        }
        else {
            Write-Host "[FAIL] ConnectionStrings.MonsterASP must not contain a checked-in connection string" -ForegroundColor Red
            $configOk = $false
        }

        $monster = Select-String -Path $configPath -Pattern 'Password\s*=|User Id\s*=|Uid\s*=' -Quiet
        if (-not $monster) {
            Write-Host "[OK]   No plaintext SQL credentials in appsettings.json" -ForegroundColor Green
        }
        else {
            Write-Host "[FAIL] appsettings.json appears to contain a plaintext user id/password" -ForegroundColor Red
            $configOk = $false
        }
    }
}

# Source-level secret scan: cloud credentials must live only in DPAPI / env vars.
$leakedSecrets = Get-ChildItem -Recurse -Include *.cs, *.json, *.config, *.ps1 -Path src, deploy -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -notmatch '\\bin\\|\\obj\\' } |
    Select-String -Pattern 'Password=[^"\s;]{6,}' -ErrorAction SilentlyContinue
if (-not $leakedSecrets) {
    Write-Host "[OK]   No hard-coded password= connection strings in source" -ForegroundColor Green
}
else {
    foreach ($hit in $leakedSecrets) {
        Write-Host "[FAIL] Possible secret in $($hit.Path):$($hit.LineNumber)" -ForegroundColor Red
    }
    $configOk = $false
}

$resetScript = Get-Content -Raw "deploy\sql\reset-db.ps1" -ErrorAction SilentlyContinue
if ($resetScript -match '\[switch\]\$Force' -and $resetScript -match 'Read-Host') {
    Write-Host "[OK]   reset-db.ps1 requires confirmation or -Force" -ForegroundColor Green
}
else {
    Write-Host "[FAIL] reset-db.ps1 does not require confirmation/-Force before dropping the database" -ForegroundColor Red
    $configOk = $false
}

# ---- Build & tests --------------------------------------------------------
Write-Host "`n--- Running Build ---" -ForegroundColor Cyan
dotnet build FinLedger.slnx --nologo -clp:ErrorsOnly
$buildOk = $LASTEXITCODE -eq 0

Write-Host "`n--- Running Desktop-only Build ---" -ForegroundColor Cyan
dotnet build src\FinLedger.Desktop\FinLedger.Desktop.csproj --nologo -clp:ErrorsOnly
$desktopBuildOk = $LASTEXITCODE -eq 0

Write-Host "`n--- Running Tests ---" -ForegroundColor Cyan
dotnet test FinLedger.slnx --nologo --no-build
$testOk = $LASTEXITCODE -eq 0

Write-Host "`n=== SUMMARY ===" -ForegroundColor Cyan
Write-Host ("Structure     : {0}" -f ($(if ($missing -eq 0) { "OK" } else { "$missing missing" })))
Write-Host ("Config        : {0}" -f ($(if ($configOk) { "OK" } else { "FAILED" })))
Write-Host ("Build (sln)   : {0}" -f ($(if ($buildOk) { "OK" } else { "FAILED" })))
Write-Host ("Build (desk)  : {0}" -f ($(if ($desktopBuildOk) { "OK" } else { "FAILED" })))
Write-Host ("Tests         : {0}" -f ($(if ($testOk) { "OK" } else { "FAILED" })))

if ($missing -eq 0 -and $configOk -and $desktopBuildOk -and $testOk) { exit 0 } else { exit 1 }
