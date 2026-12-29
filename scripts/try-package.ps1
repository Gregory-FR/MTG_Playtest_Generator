# Extracts the zip somewhere new and uses it like a person would: starts it, opens the page in Edge
# and waits for the card back, which takes the internet, the image worker and the disk to arrive.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$place = Join-Path ([IO.Path]::GetTempPath()) "playtest try $([guid]::NewGuid().ToString('N'))"
$data = Join-Path $place 'data'
$address = 'http://localhost:5299'
Expand-Archive (Join-Path $root 'download/MTG-Playtest-Generator.zip') $place

$start = Join-Path $place 'MTG Playtest Generator/Start MTG Playtest Generator.cmd'
$log = Join-Path $place 'log.txt'
$app = Start-Process $env:ComSpec "/d /c `"`"$start`" --port 5299 --data `"$data`"`"" -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err"
$edge = $null
try {
    $until = (Get-Date).AddSeconds(60)
    while ($true) {
        try { $page = Invoke-WebRequest $address -UseBasicParsing -TimeoutSec 5; break }
        catch { if ((Get-Date) -gt $until) { throw "The app didn't start. $(Get-Content $log, "$log.err")" }; Start-Sleep 1 }
    }
    if ($page.Content -notmatch 'MTG Playtest Generator') { throw 'The page is not the app.' }
    $files = @([regex]::Matches($page.Content, '(?:href|src)="([^"]+\.(?:css|js))"') | ForEach-Object { $_.Groups[1].Value })
    if (-not $files) { throw 'The page names no styles or scripts.' }
    for ($i = 0; $i -lt $files.Count; $i++) {
        $file = $files[$i]
        try { $answer = Invoke-WebRequest "$address/$file" -UseBasicParsing -TimeoutSec 10 } catch { throw "The page needs $file, which can't be fetched: $($_.Exception.Message)" }
        # The components' own styles are in a stylesheet that another one imports.
        if ($file -like '*.css') { $files += @([regex]::Matches([string]$answer.Content, "@import '([^']+)'") | ForEach-Object { $_.Groups[1].Value }) }
    }
    if (-not ($files -like '*.bundle.scp.css')) { throw "The components' own styles are missing." }
    Write-Host "The app started, with its $($files.Count) styles and scripts."

    $browser = @("${env:ProgramFiles(x86)}", $env:ProgramFiles) | ForEach-Object { Join-Path $_ 'Microsoft/Edge/Application/msedge.exe' } | Where-Object { Test-Path $_ } | Select-Object -First 1
    $edge = Start-Process $browser "--headless --no-first-run --remote-debugging-port=0 --user-data-dir=`"$place/edge`" $address" -PassThru
    $until = (Get-Date).AddSeconds(90)
    while (-not (Get-ChildItem "$data/Library/*.png" -ErrorAction SilentlyContinue)) {
        if ((Get-Date) -gt $until) { throw "No picture arrived. $(Get-Content $log, "$log.err")" }
        Start-Sleep 1
    }
    Write-Host 'A picture was downloaded, checked and saved.'
}
finally {
    if ($edge) { taskkill /T /F /PID $edge.Id | Out-Null }
    taskkill /T /F /PID $app.Id | Out-Null
}
exit 0
