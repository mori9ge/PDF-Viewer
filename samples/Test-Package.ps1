<#
.SYNOPSIS
  Packt PDF-Viewer lokal wie der Release-Workflow mit Velopack und prüft das Ergebnis (Entscheidung 146).

.DESCRIPTION
  1. dotnet publish (Release, win-x64, framework-abhängig) wie im Workflow.
  2. .github/scripts/Pack-Release.ps1 mit der Version aus Directory.Build.props.
  3. .github/scripts/Test-ReleasePackage.ps1: Dateinamen, Release-Index, Paketinhalt.
  4. Ohne -NoDelta: dasselbe mit der nächsten Patch-Version in einen Ordner, in dem das erste Vollpaket schon liegt
     (wie nach "vpk download github"); dann muss ein Delta-Paket entstehen.

  Installiert nichts und ändert weder Repository noch Einstellungen. Netz braucht nur das erste "dotnet tool restore"
  (vpk aus NuGet), danach läuft alles offline. Ausgabe: %TEMP%\PdfViewer-package (Setup zum Ausprobieren:
  releases\PDF-Viewer-win-Setup.exe).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/Test-Package.ps1
#>
param(
    [string]$OutDir = (Join-Path $env:TEMP 'PdfViewer-package'),
    [switch]$NoDelta
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).ProviderPath
$scripts = Join-Path $root '.github/scripts'

$props = [IO.File]::ReadAllText((Join-Path $root 'Directory.Build.props'))
if ($props -notmatch '<Version>(\d+)\.(\d+)\.(\d+)</Version>') { throw 'Directory.Build.props: <Version> X.Y.Z nicht gefunden.' }
$version = "$($Matches[1]).$($Matches[2]).$($Matches[3])"
$next = "$($Matches[1]).$($Matches[2]).$([int]$Matches[3] + 1)"

function Invoke-Step([string]$title, [scriptblock]$step) {
    Write-Output ''
    Write-Output "== $title"
    & $step
    if ($LASTEXITCODE -ne 0) { Write-Output "Abgebrochen: $title (Exit-Code $LASTEXITCODE)"; exit 1 }
}

function Publish([string]$folder, [string]$publishVersion) {
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    & dotnet publish (Join-Path $root 'src/PdfViewer.App') -c Release -r win-x64 --self-contained false -o $folder "-p:Version=$publishVersion" -nologo -v:q
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
$publish = Join-Path $OutDir 'publish'
$releases = Join-Path $OutDir 'releases'
if (Test-Path $releases) { Remove-Item $releases -Recurse -Force }

Invoke-Step "dotnet publish $version" { Publish $publish $version }
Invoke-Step "vpk pack $version" { & (Join-Path $scripts 'Pack-Release.ps1') -PublishDir $publish -OutputDir $releases -Version $version }
Invoke-Step "Paket $version prüfen" { & (Join-Path $scripts 'Test-ReleasePackage.ps1') -PublishDir $publish -OutputDir $releases -Version $version }

if (-not $NoDelta) {
    $publishNext = Join-Path $OutDir 'publish-next'
    $releasesNext = Join-Path $OutDir 'releases-next'
    if (Test-Path $releasesNext) { Remove-Item $releasesNext -Recurse -Force }
    New-Item -ItemType Directory -Force $releasesNext | Out-Null
    Copy-Item (Join-Path $releases '*') $releasesNext # the previous release, as vpk download github leaves it
    Invoke-Step "dotnet publish $next" { Publish $publishNext $next }
    Invoke-Step "vpk pack $next (mit Delta)" { & (Join-Path $scripts 'Pack-Release.ps1') -PublishDir $publishNext -OutputDir $releasesNext -Version $next }
    Invoke-Step "Paket $next prüfen" { & (Join-Path $scripts 'Test-ReleasePackage.ps1') -PublishDir $publishNext -OutputDir $releasesNext -Version $next -ExpectDelta }
}

Write-Output ''
Write-Output "Fertig. Setup zum Ausprobieren: $(Join-Path $releases 'PDF-Viewer-win-Setup.exe')"
