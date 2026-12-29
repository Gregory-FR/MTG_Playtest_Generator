# Makes the zip that people download, in the folder "download". Needs the .NET SDK.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'download'
$folder = Join-Path $out 'MTG Playtest Generator'
$app = Join-Path $folder 'app'
if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }

dotnet publish (Join-Path $root 'tools/Playtest.Preview') -c Release -p:Packaged=true -p:RestoreLockedMode=true -o $app --nologo
if ($LASTEXITCODE -ne 0) { throw 'The app could not be built.' }
Get-ChildItem $app -Filter *.pdb | Remove-Item
Copy-Item (Join-Path $PSScriptRoot 'download/*') $folder

# What Microsoft's and Google's parts ask to be passed on with them.
$licences = New-Item (Join-Path $folder 'licences') -ItemType Directory
$packages = (dotnet nuget locals global-packages --list) -replace '^.*?global-packages:\s*', ''
foreach ($name in 'microsoft.netcore.app.runtime.win-x64', 'microsoft.aspnetcore.app.runtime.win-x64', 'skiasharp', 'skiasharp.nativeassets.win32') {
    $package = Get-ChildItem (Join-Path $packages $name) -Directory | Sort-Object { [version]$_.Name } | Select-Object -Last 1
    Get-ChildItem $package.FullName -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)' |
        ForEach-Object { Copy-Item $_.FullName (Join-Path $licences "$name $($_.Name)") }
}

$zip = Join-Path $out 'MTG-Playtest-Generator.zip'
Compress-Archive $folder $zip -Force
Write-Host "Made $zip ($([math]::Round((Get-Item $zip).Length / 1MB)) MB)"
