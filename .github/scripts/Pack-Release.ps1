<#
.SYNOPSIS
  Packt den Ordner aus "dotnet publish" mit Velopack zu Setup und Update-Paketen (Entscheidungen 143, 146).

.DESCRIPTION
  Einzige Stelle mit den Argumenten von "vpk pack": der Workflow release.yml und samples/Test-Package.ps1 rufen dieses
  Skript auf. vpk kommt als lokales dotnet-Tool in der Version aus .config/dotnet-tools.json (gleich der Version des
  NuGet-Pakets Velopack). Liegt im Ausgabeordner schon das Vollpaket einer älteren Version (vpk download github), entsteht
  zusätzlich ein Delta-Paket.

  Ergebnis im Ausgabeordner: PDF-Viewer-win-Setup.exe, PDF-Viewer-X.Y.Z-full.nupkg, gegebenenfalls
  PDF-Viewer-X.Y.Z-delta.nupkg, releases.win.json und assets.win.json (Kanal "win").

.PARAMETER PublishDir
  Ausgabe von "dotnet publish src/PdfViewer.App -c Release -r win-x64 --self-contained false".

.PARAMETER OutputDir
  Ordner für die Velopack-Dateien (wird angelegt).

.PARAMETER Version
  Version X.Y.Z; muss die Produktversion von PdfViewer.exe sein.

.PARAMETER NotesFile
  Markdown mit dem Text des Release (aus dem Changelog); Velopack zeigt ihn später beim Update an.
#>
param(
    [Parameter(Mandatory)] [string]$PublishDir,
    [Parameter(Mandatory)] [string]$OutputDir,
    [Parameter(Mandatory)] [string]$Version,
    [string]$NotesFile = ''
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).ProviderPath

function Stop-Pack([string]$message) {
    if ($env:GITHUB_ACTIONS -eq 'true') { Write-Output "::error title=Velopack::$message" }
    else { Write-Output "Fehler: $message" }
    exit 1
}

# Package id (decision 145): InstallLayout.PackageId in Core; VelopackVersionTests compares both. Never change it.
$packId = 'PDF-Viewer'

if ($Version -notmatch '^\d+\.\d+\.\d+$') { Stop-Pack "Version '$Version' hat nicht die Form X.Y.Z." }
$PublishDir = (Resolve-Path $PublishDir).ProviderPath
$exe = Join-Path $PublishDir 'PdfViewer.exe'
if (-not (Test-Path $exe)) { Stop-Pack "PdfViewer.exe fehlt in $PublishDir." }
$built = (Get-Item $exe).VersionInfo.ProductVersion
if ($built -ne $Version) { Stop-Pack "PdfViewer.exe hat Version $built statt $Version." }
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$OutputDir = (Resolve-Path $OutputDir).ProviderPath

$arguments = @(
    'vpk', '--skip-updates', 'pack',
    '--packId', $packId,
    '--packVersion', $Version,
    '--packDir', $PublishDir,
    '--mainExe', 'PdfViewer.exe',
    '--packTitle', 'PDF-Viewer',
    '--packAuthors', 'mori9ge',
    '--icon', (Join-Path $root 'src/PdfViewer.App/Assets/AppIcon.ico'),
    '--runtime', 'win-x64',
    '--channel', 'win',
    # framework-dependent like the ZIP; setup installs a missing .NET 10 desktop runtime (decision 143)
    '--framework', 'net10.0-x64-desktop',
    # start menu only, no desktop shortcut (decision 145)
    '--shortcuts', 'StartMenuRoot',
    # the ZIP is the program without installation; no second portable variant (decision 143)
    '--noPortable',
    '--outputDir', $OutputDir
)
if ($NotesFile) { $arguments += @('--releaseNotes', (Resolve-Path $NotesFile).ProviderPath) }

Push-Location $root
try {
    & dotnet tool restore
    if ($LASTEXITCODE -ne 0) { Stop-Pack 'dotnet tool restore ist gescheitert (vpk aus .config/dotnet-tools.json).' }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { Stop-Pack "vpk pack ist gescheitert (Exit-Code $LASTEXITCODE)." }
}
finally {
    Pop-Location
}

Write-Output "Velopack-Dateien in ${OutputDir}:"
Get-ChildItem $OutputDir -File | Sort-Object Name | ForEach-Object { Write-Output ("  {0} ({1:N0} KB)" -f $_.Name, ($_.Length / 1KB)) }
exit 0
