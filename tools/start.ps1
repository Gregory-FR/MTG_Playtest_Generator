# Gets the latest version, starts the app and opens it in the browser. Run it by double-clicking Start.cmd.
# Windows' own PowerShell reads this, so keep it to plain ASCII.

$address = 'http://localhost:5199'
Set-Location (Split-Path $PSScriptRoot -Parent)

function Test-App { try { Invoke-WebRequest $address -UseBasicParsing -TimeoutSec 5 | Out-Null; $true } catch { $false } }

if (Test-App) {
    Write-Host 'The app is already running, so it was not updated.' -ForegroundColor Yellow
    Write-Host 'To update it, close its other window and then start it again.'
    Start-Process $address
    Read-Host 'Press Enter to close this window'
    exit
}

Write-Host 'Getting the latest version...'
git pull --ff-only
if ($LASTEXITCODE -ne 0) {
    Write-Host 'Could not get the latest version, so this starts the one you already have.' -ForegroundColor Yellow
}
Write-Host "Version: $(git log -1 --format='%h, %cd, %s' --date=short)"

# Opens the browser once the app answers.
$opener = Start-Job -ArgumentList $address {
    param($address)
    for ($i = 0; $i -lt 300; $i++) {
        try { Invoke-WebRequest $address -UseBasicParsing -TimeoutSec 5 | Out-Null; Start-Process $address; return } catch { Start-Sleep 1 }
    }
}

Write-Host 'Starting the app. Keep this window open while you use it, and close it to stop the app.'
dotnet run --project tools/Playtest.Preview
Stop-Job $opener
Read-Host 'The app has stopped. If there is an error above, take a screenshot of it. Press Enter to close'
