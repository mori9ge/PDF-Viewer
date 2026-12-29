<#
.SYNOPSIS
  Baut die App in Debug, startet den skriptgesteuerten UI-Test (Fenster außerhalb des Bildschirms) und gibt den
  Bericht aus. Der UI-Test ist nur im Debug-Build enthalten (Entscheidung 122).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/Run-UiTest.ps1
#>
param(
    [string]$Pdf = (Join-Path $PSScriptRoot 'sample-500.pdf'),
    [string]$SecondPdf = (Join-Path $PSScriptRoot 'rotated.pdf'),
    [string]$OutDir = (Join-Path ([IO.Path]::GetTempPath()) 'PdfViewer-uitest'),
    [int]$TimeoutSeconds = 300,
    # Vorhandenen Debug-Build nehmen, nicht neu bauen.
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

# Der UI-Test steckt nur im Debug-Build (Entscheidung 122): Release kennt --uitest nicht und startet normal.
# Deshalb immer die Debug-Konfiguration bauen und genau deren EXE starten, nie die zuletzt geschriebene.
if (-not $NoBuild) {
    & dotnet build (Join-Path $root 'src\PdfViewer.App\PdfViewer.App.csproj') -c Debug --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "dotnet build -c Debug fehlgeschlagen (Exit-Code $LASTEXITCODE)." }
}
$exe = Get-ChildItem -Recurse (Join-Path $root 'src\PdfViewer.App\bin\Debug') -Filter PdfViewer.exe -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $exe) { throw 'Debug-Build von PdfViewer.exe nicht gefunden - ohne -NoBuild starten oder "dotnet build -c Debug" ausführen.' }

# The samples are not checked in (decision 126): write the missing ones first, e.g. on a fresh clone.
$samples = @('sample-500.pdf', 'rotated.pdf', 'watermark.pdf', 'notext.pdf', 'search-large-synthetic.pdf', 'broken.pdf',
    'form.pdf', 'form-two-pages.pdf', 'links.pdf', 'toc.pdf', 'pdfa.pdf', 'pdfa-blocked.pdf', 'columns.pdf', 'comments.pdf', 'form-registration.pdf', 'watermark-scan.pdf', 'section-scan.pdf')
$missing = @($samples | Where-Object { -not (Test-Path (Join-Path $PSScriptRoot $_)) })
if ($missing.Count -gt 0) {
    Write-Host "Beispiel-PDFs fehlen, werden erzeugt: $($missing -join ', ')"
    & (Join-Path $PSScriptRoot 'New-SamplePdfs.ps1') -Only ($missing -join ',')
}

Remove-Item -Recurse -Force $OutDir -ErrorAction SilentlyContinue
$p = Start-Process $exe.FullName -ArgumentList @('--uitest', $Pdf, $OutDir, $SecondPdf) -PassThru
if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
    $p.Kill()
    Write-Warning "Zeitüberschreitung nach $TimeoutSeconds s"
}
Get-Content (Join-Path $OutDir 'uitest.txt') -ErrorAction SilentlyContinue
"exit code: $($p.ExitCode)"
