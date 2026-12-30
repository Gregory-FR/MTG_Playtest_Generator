# Run by Start.cmd. Windows' own PowerShell reads this, so keep it to plain ASCII.
param([switch]$Updated)

$address = 'http://localhost:5199'
Set-Location (Split-Path $PSScriptRoot -Parent)

function Test-App { try { Invoke-WebRequest $address -UseBasicParsing -TimeoutSec 5 | Out-Null; $true } catch { $false } }

# An older copy that is still running would be shown instead of the new one. Unsaved work comes back by itself.
if (Test-App) {
    Write-Host 'Closing the copy that is already running...'
    Get-Process -Name 'Playtest.Web', 'Playtest.Preview' -ErrorAction SilentlyContinue | Stop-Process -Force
    for ($i = 0; $i -lt 10 -and (Test-App); $i++) { Start-Sleep 1 }
    if (Test-App) {
        Write-Host 'The old copy is still running. Close its window, then start this again.' -ForegroundColor Red
        Read-Host 'Press Enter to close this window'
        exit
    }
}

if (-not $Updated) {
    Write-Host 'Getting the latest version...'
    $before = git rev-parse HEAD
    # Older copies follow a branch that is no longer used.
    if ((git branch --show-current) -eq 'features') {
        git fetch origin '+refs/heads/main:refs/remotes/origin/main'
        git switch main
    }
    git pull --ff-only
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'Could not get the latest version, so this starts the one you already have.' -ForegroundColor Yellow
    }
    elseif ((git rev-parse HEAD) -ne $before) {
        # This script may have changed too.
        & (Join-Path (Get-Location) 'Start.cmd') -Updated
        exit
    }
}
Write-Host "Version: $(git log -1 --abbrev=7 --format='%h, %cd, %s' --date=short)"

$opener = Start-Job -ArgumentList $address {
    param($address)
    for ($i = 0; $i -lt 300; $i++) {
        try { Invoke-WebRequest $address -UseBasicParsing -TimeoutSec 5 | Out-Null; Start-Process $address; return } catch { Start-Sleep 1 }
    }
}

Write-Host 'Starting the app. Keep this window open while you use it, and close it to stop the app.'
dotnet run --project src/Playtest.Web
Stop-Job $opener
Read-Host 'The app has stopped. If there is an error above, take a screenshot of it. Press Enter to close'
