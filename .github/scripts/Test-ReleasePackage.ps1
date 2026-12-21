<#
.SYNOPSIS
  Prüft die Velopack-Dateien eines Release (Entscheidung 146): Dateinamen, Release-Index und Inhalt des Vollpakets.

.DESCRIPTION
  Läuft im Workflow release.yml direkt nach Pack-Release.ps1 und lokal über samples/Test-Package.ps1. Erwartet:
  Setup, Vollpaket und Release-Index des Kanals "win", kein portables ZIP von Velopack. Das Vollpaket enthält genau die
  Dateien aus "dotnet publish" (ohne .pdb), darunter PdfViewer.exe, den Leseprozess PdfViewer.Worker.exe (er muss starten), pdfium.dll, Velopack.dll, LICENSE,
  THIRD-PARTY-LICENSES.md und den Ordner licenses mit denselben Dateien wie im Repository; keine PDFs, keine Beispiele,
  keine PDFium-Dateien für Linux oder macOS. Bricht beim ersten Fehler mit Meldung und Exit-Code 1 ab.

.PARAMETER ExpectDelta
  Es muss auch ein Delta-Paket dieser Version geben (es lag ein älteres Vollpaket im Ausgabeordner).
#>
param(
    [Parameter(Mandatory)] [string]$PublishDir,
    [Parameter(Mandatory)] [string]$OutputDir,
    [Parameter(Mandatory)] [string]$Version,
    [switch]$ExpectDelta
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).ProviderPath
$packId = 'PDF-Viewer'
$failures = New-Object System.Collections.Generic.List[string]

function Stop-Check([string]$message) {
    if ($env:GITHUB_ACTIONS -eq 'true') { Write-Output "::error title=Velopack::$message" }
    else { Write-Output "Fehler: $message" }
    exit 1
}

function Get-RelativeFiles([string]$folder) {
    $base = (Resolve-Path $folder).ProviderPath.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    Get-ChildItem $folder -Recurse -File | ForEach-Object { $_.FullName.Substring($base.Length).Replace('\', '/') }
}

$PublishDir = (Resolve-Path $PublishDir).ProviderPath
$OutputDir = (Resolve-Path $OutputDir).ProviderPath

# 1. File names in the output folder.
$setup = "$packId-win-Setup.exe"
$full = "$packId-$Version-full.nupkg"
$delta = "$packId-$Version-delta.nupkg"
foreach ($name in @($setup, $full, 'releases.win.json', 'assets.win.json')) {
    if (-not (Test-Path (Join-Path $OutputDir $name))) { $failures.Add("$name fehlt im Ausgabeordner.") }
}
if ($ExpectDelta -and -not (Test-Path (Join-Path $OutputDir $delta))) { $failures.Add("$delta fehlt, obwohl ein älteres Vollpaket vorlag.") }
if (Get-ChildItem $OutputDir -Filter '*Portable*' -File) { $failures.Add('Velopack hat ein portables ZIP erzeugt (--noPortable fehlt).') }
if ($failures.Count -gt 0) { Stop-Check ($failures -join ' ') }

# 2. Release index: names this version's full package (and the delta, if any).
$index = Get-Content -Raw -Encoding UTF8 (Join-Path $OutputDir 'releases.win.json') | ConvertFrom-Json
$entries = @($index.Assets | Where-Object { $_.Version -eq $Version })
if (-not ($entries | Where-Object { $_.Type -eq 'Full' -and $_.FileName -eq $full -and $_.PackageId -eq $packId })) {
    $failures.Add("releases.win.json nennt $full nicht als Vollpaket von $packId $Version.")
}
if ($ExpectDelta -and -not ($entries | Where-Object { $_.Type -eq 'Delta' -and $_.FileName -eq $delta })) {
    $failures.Add("releases.win.json nennt $delta nicht.")
}

# 3. Content of the full package against the publish folder.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $OutputDir $full))
try {
    $packaged = @($zip.Entries | Where-Object { $_.FullName -like 'lib/app/*' -and $_.Name } | ForEach-Object { $_.FullName.Substring(8) })
}
finally {
    $zip.Dispose()
}

$published = @(Get-RelativeFiles $PublishDir | Where-Object { $_ -notlike '*.pdb' })
$missing = @($published | Where-Object { $packaged -notcontains $_ })
if ($missing.Count -gt 0) { $failures.Add("Im Vollpaket fehlen Dateien aus dotnet publish: $($missing -join ', ')") }
# Files vpk adds itself: version manifest, Squirrel.exe (Update.exe for old installers) and the stub that starts the
# current version.
$vpkFiles = @('sq.version', 'Squirrel.exe', "$packId`_ExecutionStub.exe")
$added = @($packaged | Where-Object { $published -notcontains $_ -and $vpkFiles -notcontains $_ })
if ($added.Count -gt 0) { $failures.Add("Unerwartete Dateien im Vollpaket: $($added -join ', ')") }

# PdfViewer.Worker: without it the program opens no file at all (decision 169); the list is WorkerFiles.Names, compared by
# SandboxPackageTests.
$worker = @('PdfViewer.Worker.exe', 'PdfViewer.Worker.dll', 'PdfViewer.Worker.deps.json', 'PdfViewer.Worker.runtimeconfig.json', 'PdfViewer.Core.dll', 'PdfViewer.Pdfium.dll', 'PDFiumCore.dll')
foreach ($required in @('PdfViewer.exe', 'PdfViewer.dll', 'pdfium.dll', 'Velopack.dll', 'LICENSE', 'THIRD-PARTY-LICENSES.md', 'licenses/README.md', 'sq.version') + $worker) {
    if ($packaged -notcontains $required) { $failures.Add("$required fehlt im Vollpaket.") }
}

# The worker has the version of the program and starts: without its two pipes it ends at once with its own exit code 20.
$workerExe = Join-Path $PublishDir 'PdfViewer.Worker.exe'
if (Test-Path $workerExe) {
    $workerVersion = (Get-Item $workerExe).VersionInfo.ProductVersion
    if ($workerVersion -ne $Version) { $failures.Add("PdfViewer.Worker.exe hat Version $workerVersion statt $Version.") }
    $started = Start-Process $workerExe -PassThru -Wait
    if ($started.ExitCode -ne 20) { $failures.Add("PdfViewer.Worker.exe startet nicht (Exit-Code $($started.ExitCode) statt 20).") }
}

$licenses = @(Get-RelativeFiles (Join-Path $root 'licenses') | ForEach-Object { "licenses/$_" })
$packagedLicenses = @($packaged | Where-Object { $_ -like 'licenses/*' })
$diff = Compare-Object ($licenses | Sort-Object) ($packagedLicenses | Sort-Object)
if ($diff) { $failures.Add("Der Ordner licenses im Paket weicht vom Repository ab: $(($diff | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" }) -join ', ')") }

$forbidden = @($packaged | Where-Object {
        $_ -like '*.pdf' -or $_ -like 'samples/*' -or $_ -like 'runtimes/linux*' -or $_ -like 'runtimes/osx*' -or
        $_ -like '*.so' -or $_ -like '*.dylib' -or $_ -like '*.pdb'
    })
if ($forbidden.Count -gt 0) { $failures.Add("Diese Dateien gehören nicht ins Paket: $($forbidden -join ', ')") }

if ($failures.Count -gt 0) { Stop-Check ($failures -join ' ') }
Write-Output "Velopack-Paket $Version geprüft: $($packaged.Count) Dateien, Setup, Index$(if ($ExpectDelta) { ', Delta' }) in Ordnung."
exit 0
