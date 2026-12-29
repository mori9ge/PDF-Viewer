<#
.SYNOPSIS
  Prüft die PDF/A-Ausgabe der App (Entscheidungen 189-192) mit einem fremden Werkzeug: wandelt die Beispiele mit dem echten
  Worker um und lässt veraPDF jede Datei gegen PDF/A-2b prüfen, falls vorhanden.

.DESCRIPTION
  1. Der Integrationstest ArchiveSaveTests schreibt die umgewandelten Beispiele nach -OutDir.
  2. veraPDF (optional, nicht mitgeliefert, keine Abhängigkeit der App) prüft jede Datei mit dem Profil 2b.
  Ohne veraPDF endet das Skript nach Schritt 1 mit einem Hinweis und Exit-Code 0.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/Verify-PdfA.ps1 -VeraPdf "C:\Tools\verapdf\verapdf.bat"

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/Verify-PdfA.ps1 -Files "C:\temp\archiv.pdf" -VeraPdf "C:\Tools\verapdf\verapdf.bat"
#>
param(
    [string]$OutDir = (Join-Path ([IO.Path]::GetTempPath()) 'PdfViewer-pdfa'),
    # Pfad zu verapdf.bat; ohne Angabe: verapdf im PATH oder in %USERPROFILE%\verapdf.
    [string]$VeraPdf,
    # Statt der Beispiele diese Dateien prüfen (z. B. von Hand gespeicherte).
    [string[]]$Files,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    # Vorhandenen Build der Integrationstests nehmen, nicht neu bauen.
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

# 1. The samples, converted by the app.
if (-not $Files) {
    if (Test-Path $OutDir) { Get-ChildItem $OutDir -Filter *.pdf | Remove-Item -Force }
    New-Item -ItemType Directory -Force $OutDir | Out-Null
    $env:PDFVIEWER_PDFA_SAMPLES = $OutDir
    try {
        Write-Host "PDF/A-Beispiele schreiben nach $OutDir ..."
        $arguments = @('test', (Join-Path $root 'tests\PdfViewer.IntegrationTests\PdfViewer.IntegrationTests.csproj'), '-c', $Configuration, '--nologo', '-v', 'quiet',
            '--filter', 'FullyQualifiedName~ArchiveSaveTests.Samples_are_converted_and_pass_the_check')
        if ($NoBuild) { $arguments += '--no-build' }
        & dotnet @arguments | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'Die Beispiele konnten nicht umgewandelt werden (Integrationstest fehlgeschlagen).' }
    }
    finally {
        Remove-Item Env:PDFVIEWER_PDFA_SAMPLES -ErrorAction SilentlyContinue
    }

    $Files = @(Get-ChildItem $OutDir -Filter *.pdf | ForEach-Object { $_.FullName })
    if ($Files.Count -eq 0) { throw 'Es wurden keine Beispiele geschrieben (PDF-Worker auf diesem Rechner nicht startbar?).' }
    Write-Host "$($Files.Count) Beispiele geschrieben."
}

# 2. veraPDF, if there is one.
if (-not $VeraPdf) {
    $command = Get-Command verapdf -ErrorAction SilentlyContinue
    $VeraPdf = if ($command) { $command.Source } else { Join-Path $env:USERPROFILE 'verapdf\verapdf.bat' }
}
if (-not (Test-Path $VeraPdf)) {
    Write-Host ''
    Write-Host 'Hinweis: veraPDF nicht gefunden - die Prüfung mit dem Fremdwerkzeug wird übersprungen.'
    Write-Host '  veraPDF ist ein optionales Testwerkzeug (GPL/MPL, braucht Java, https://verapdf.org), wird nicht mitgeliefert und'
    Write-Host '  ist keine Abhängigkeit der App. Nach der Installation erneut starten oder -VeraPdf <Pfad> angeben.'
    exit 0
}

# Text format: "PASS <file> 2b" or "FAIL <file> 2b", with -v one line for each broken rule. One call for all files: Java starts slowly.
$output = @(& $VeraPdf --flavour 2b --format text -v $Files)
$failures = 0
foreach ($file in $Files) {
    $passed = @($output | Where-Object { $_ -like "PASS *$(Split-Path $file -Leaf)*" }).Count -eq 1
    if (-not $passed) { $failures++ }
    Write-Host "  $(if ($passed) { 'gültig  ' } else { 'UNGÜLTIG' })  $(Split-Path $file -Leaf)"
}

if ($failures -gt 0) { $output | Where-Object { $_ -notlike 'PASS *' } | ForEach-Object { Write-Host "  $_" } }
Write-Host ''
if ($failures -gt 0) {
    Write-Host "$failures von $($Files.Count) Dateien sind kein gültiges PDF/A-2b."
    exit 1
}
Write-Host "veraPDF: alle $($Files.Count) Dateien sind gültiges PDF/A-2b."
exit 0
