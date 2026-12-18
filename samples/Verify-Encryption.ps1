<#
.SYNOPSIS
  Prüft die eigene AES-256-Verschlüsselung (Entscheidung 132) mit einem fremden Werkzeug: erzeugt mit der Logik der App
  verschlüsselte Test-PDFs (selbst erzeugt, reiner ASCII-Text) und prüft sie mit qpdf, falls vorhanden.

.DESCRIPTION
  1. Der Integrationstest EncryptionSampleTests schreibt die Beispiele mit DocumentSaver.Protect (PdfEncryptor,
     Aes256Encryption) nach -OutDir, dazu samples.txt (Datei und Test-Passwort je Zeile).
  2. qpdf (optional, nicht mitgeliefert, keine Abhängigkeit der App) prüft jede Datei:
     --check mit Passwort ohne Fehler und ohne Warnung, --show-encryption nennt R = 6 und AESv3, ein falsches Passwort
     wird abgelehnt, --decrypt entschlüsselt.
  3. Der Integrationstest liest die von qpdf entschlüsselten Dateien ohne Passwort mit PDFium und vergleicht den Text.
  Ohne qpdf endet das Skript nach Schritt 1 mit einem Hinweis und Exit-Code 0.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/Verify-Encryption.ps1

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/Verify-Encryption.ps1 -Qpdf "C:\Tools\qpdf\bin\qpdf.exe"
#>
param(
    [string]$OutDir = (Join-Path ([IO.Path]::GetTempPath()) 'PdfViewer-encryption'),
    # Pfad zu qpdf.exe; ohne Angabe: qpdf im PATH oder unter "C:\Program Files\qpdf*".
    [string]$Qpdf,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    # Vorhandenen Build der Integrationstests nehmen, nicht neu bauen.
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$tests = Join-Path $root 'tests\PdfViewer.IntegrationTests\PdfViewer.IntegrationTests.csproj'

function Invoke-Tests([string]$filter, [bool]$build) {
    $arguments = @('test', $tests, '-c', $Configuration, '--nologo', '-v', 'quiet', '--filter', $filter)
    if (-not $build) { $arguments += '--no-build' }
    & dotnet @arguments | Out-Host
    return $LASTEXITCODE
}

function Quote([string]$argument) { '"' + $argument.Replace('"', '\"') + '"' }

# Runs qpdf without a shell (passwords and paths with spaces or umlauts stay intact); stdout and stderr together.
function Invoke-Qpdf([string[]]$arguments) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $script:qpdfPath
    $info.Arguments = ($arguments | ForEach-Object { Quote $_ }) -join ' '
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.CreateNoWindow = $true
    $process = [System.Diagnostics.Process]::Start($info)
    $errors = $process.StandardError.ReadToEndAsync()
    $output = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    [pscustomobject]@{ ExitCode = $process.ExitCode; Text = ($output + $errors.Result).Trim() }
}

# 1. Samples written with the app's own encryption.
if (Test-Path $OutDir) {
    Get-ChildItem $OutDir -Filter *.pdf | Remove-Item -Force
    Remove-Item -Recurse -Force (Join-Path $OutDir 'decrypted') -ErrorAction SilentlyContinue
    Remove-Item -Force (Join-Path $OutDir 'samples.txt') -ErrorAction SilentlyContinue
}
New-Item -ItemType Directory -Force $OutDir | Out-Null
$env:PDFVIEWER_ENCRYPTION_SAMPLES = $OutDir
try {
    Write-Host "Verschlüsselte Beispiele schreiben nach $OutDir ..."
    if ((Invoke-Tests 'FullyQualifiedName~EncryptionSampleTests.Samples_are_written_and_open_only_with_their_password' (-not $NoBuild)) -ne 0) {
        throw 'Die Beispiele konnten nicht geschrieben werden (Integrationstest fehlgeschlagen).'
    }

    $manifest = Join-Path $OutDir 'samples.txt'
    $samples = @(Get-Content -Encoding UTF8 $manifest | Where-Object { $_ } | ForEach-Object {
            $parts = $_.Split("`t")
            [pscustomobject]@{ File = Join-Path $OutDir $parts[0]; Name = $parts[0]; Password = $parts[1] }
        })
    Write-Host "$($samples.Count) Beispiele geschrieben."

    # 2. qpdf, if there is one.
    $script:qpdfPath = $Qpdf
    if (-not $script:qpdfPath) {
        $command = Get-Command qpdf -ErrorAction SilentlyContinue
        if ($command) { $script:qpdfPath = $command.Source }
    }
    if (-not $script:qpdfPath) {
        $installed = Get-ChildItem 'C:\Program Files\qpdf*\bin\qpdf.exe', 'C:\Program Files (x86)\qpdf*\bin\qpdf.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($installed) { $script:qpdfPath = $installed.FullName }
    }
    if (-not $script:qpdfPath -or -not (Test-Path $script:qpdfPath)) {
        Write-Host ''
        Write-Host 'Hinweis: qpdf nicht gefunden - die Prüfung mit dem Fremdwerkzeug wird übersprungen.'
        Write-Host '  qpdf ist ein optionales Testwerkzeug (Apache-2.0, https://github.com/qpdf/qpdf/releases), wird nicht'
        Write-Host '  mitgeliefert und ist keine Abhängigkeit der App. Nach der Installation erneut starten oder -Qpdf <Pfad> angeben.'
        Write-Host "  Die Beispiele liegen in $OutDir (Passwörter in samples.txt) für eine Prüfung von Hand."
        exit 0
    }

    $version = (Invoke-Qpdf @('--version')).Text.Split("`n")[0]
    Write-Host "qpdf: $($script:qpdfPath) ($version)"
    $decrypted = New-Item -ItemType Directory -Force (Join-Path $OutDir 'decrypted')
    $failures = 0
    foreach ($sample in $samples) {
        $problems = @()
        $check = Invoke-Qpdf @('--check', "--password=$($sample.Password)", $sample.File)
        if ($check.ExitCode -ne 0) { $problems += "--check Exit-Code $($check.ExitCode): $($check.Text)" }

        $show = Invoke-Qpdf @('--show-encryption', "--password=$($sample.Password)", $sample.File)
        if ($show.ExitCode -ne 0 -or $show.Text -notmatch '(?m)^R = 6\b' -or $show.Text -notmatch 'AESv3') {
            $problems += "--show-encryption ohne R = 6/AESv3 (Exit-Code $($show.ExitCode)): $($show.Text)"
        }

        $wrong = Invoke-Qpdf @('--check', "--password=falsch-$($sample.Password)", $sample.File)
        if ($wrong.ExitCode -eq 0) { $problems += 'ein falsches Passwort wurde angenommen' }

        $target = Join-Path $decrypted.FullName $sample.Name
        $plain = Invoke-Qpdf @("--password=$($sample.Password)", '--decrypt', $sample.File, $target)
        if ($plain.ExitCode -ne 0 -or -not (Test-Path $target)) { $problems += "--decrypt Exit-Code $($plain.ExitCode): $($plain.Text)" }

        if ($problems.Count -eq 0) {
            Write-Host "  ok      $($sample.Name)"
        }
        else {
            $failures++
            Write-Host "  FEHLER  $($sample.Name)"
            $problems | ForEach-Object { Write-Host "          $_" }
        }
    }

    # 3. What qpdf decrypted reads like the original in PDFium.
    Write-Host 'Von qpdf entschlüsselte Dateien mit PDFium lesen ...'
    if ((Invoke-Tests 'FullyQualifiedName~EncryptionSampleTests.Files_decrypted_by_an_external_tool_keep_their_text' $false) -ne 0) {
        $failures++
        Write-Host '  FEHLER  Text der entschlüsselten Dateien weicht ab (Integrationstest)'
    }

    Write-Host ''
    if ($failures -gt 0) {
        Write-Host "Ergebnis: $failures Prüfung(en) fehlgeschlagen."
        exit 1
    }
    Write-Host "Ergebnis: alle $($samples.Count) Beispiele von qpdf geprüft und entschlüsselt, ohne Fehler."
    exit 0
}
finally {
    Remove-Item Env:PDFVIEWER_ENCRYPTION_SAMPLES -ErrorAction SilentlyContinue
}
