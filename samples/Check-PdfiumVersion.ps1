<#
.SYNOPSIS
  Vergleicht die mitgelieferte PDFium-Version mit dem neuesten Build von bblanchon/pdfium-binaries (Entscheidung 139).

.DESCRIPTION
  Liest den PDFium-Build aus der Referenz auf bblanchon.PDFium.Win32 in src/PdfViewer.Pdfium (162.0.8244 = Build 8244,
  Release chromium/8244, Entscheidung 193) und fragt die öffentliche GitHub-API nach den Releases. Ausgabe: "aktuell", "veraltet um
  n Builds" oder "nicht ermittelbar" mit Grund, dazu die neueste Version des Pakets auf NuGet (von dort kommt das Update).
  Der Exit-Code ist immer 0: Alter und Netzfehler sind Hinweise, keine Fehler. In GitHub Actions steht das Ergebnis
  auch in der Job-Zusammenfassung. Läuft mit Windows PowerShell 5.1 und PowerShell 7.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/Check-PdfiumVersion.ps1
#>
param(
    [string]$Project = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src/PdfViewer.Pdfium/PdfViewer.Pdfium.csproj'),
    # Adressen nur für Tests änderbar.
    [string]$ReleasesUrl = 'https://api.github.com/repos/bblanchon/pdfium-binaries/releases?per_page=100',
    [string]$NuGetUrl = 'https://api.nuget.org/v3/registration5-semver1/bblanchon.pdfium.win32/index.json',
    # Builds statt der Abfrage bei GitHub (Tests ohne Netz), mit Komma getrennt.
    [string]$KnownBuilds = ''
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# Windows PowerShell on older systems starts without TLS 1.2, which both services require.
if ($PSVersionTable.PSVersion.Major -lt 6) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
}

function Get-ReferencedVersion {
    $match = [regex]::Match([IO.File]::ReadAllText($Project), '<PackageReference\s+Include="bblanchon\.PDFium\.Win32"\s+Version="\[?(\d+\.\d+\.(\d+))')
    if (-not $match.Success) { throw "keine Referenz auf bblanchon.PDFium.Win32 mit Version in $Project" }
    [pscustomobject]@{ Version = $match.Groups[1].Value; Build = [int]$match.Groups[2].Value }
}

# Build numbers of all published releases (tags chromium/<build>).
function Get-ReleasedBuilds {
    if ($KnownBuilds) { return @($KnownBuilds.Split(',') | ForEach-Object { [int]$_ }) }
    $headers = @{ Accept = 'application/vnd.github+json' }
    if ($env:GITHUB_TOKEN) { $headers.Authorization = "Bearer $env:GITHUB_TOKEN" }
    $releases = Invoke-RestMethod -Uri $ReleasesUrl -Headers $headers -TimeoutSec 30
    $builds = @($releases | Where-Object { -not $_.draft -and -not $_.prerelease -and $_.tag_name -match '^chromium/\d+$' } |
            ForEach-Object { [int]$_.tag_name.Substring(9) })
    if ($builds.Count -eq 0) { throw 'die Antwort von GitHub enthält keine Releases chromium/<Build>' }
    $builds
}

# Newest listed package with pdfium.dll on NuGet (on the last page of the index); null if it cannot be read (only an addition to the result).
function Get-NewestPackage {
    try {
        $index = Invoke-RestMethod -Uri $NuGetUrl -TimeoutSec 30
        $versions = foreach ($page in @($index.items)[-1]) {
            $entries = if ($page.items) { $page.items } else { (Invoke-RestMethod -Uri $page.'@id' -TimeoutSec 30).items }
            foreach ($entry in $entries) { if ($entry.catalogEntry.listed -ne $false) { [version]$entry.catalogEntry.version } }
        }
        $versions | Sort-Object | Select-Object -Last 1
    }
    catch { $null }
}

$lines = @()
$outdated = $false
try {
    $current = Get-ReferencedVersion
    $lines += "Mitgeliefert: PDFium $($current.Version) (Build $($current.Build))"
    $builds = Get-ReleasedBuilds
    $latest = ($builds | Measure-Object -Maximum).Maximum
    $lines += "Neuester Build von pdfium-binaries: $latest (https://github.com/bblanchon/pdfium-binaries/releases/tag/chromium/$latest)"
    if ($latest -le $current.Build) {
        $result = 'aktuell'
    }
    else {
        $outdated = $true
        $newer = @($builds | Where-Object { $_ -gt $current.Build }).Count
        $result = "veraltet um $($latest - $current.Build) Builds ($newer neuere Veröffentlichungen)"
        $package = if ($KnownBuilds) { $null } else { Get-NewestPackage }
        if ($package) {
            $lines += if ($package.Build -gt $current.Build) { "Auf NuGet verfügbar: bblanchon.PDFium.Win32 $package" }
            else { "Auf NuGet gibt es noch kein neueres bblanchon.PDFium.Win32 als $package, ein Update ist erst mit dem Paket möglich." }
        }
    }
}
catch {
    $result = "nicht ermittelbar ($($_.Exception.Message))"
}

$lines | ForEach-Object { Write-Output $_ }
Write-Output "Ergebnis: $result"

if ($env:GITHUB_STEP_SUMMARY) {
    $summary = @('## PDFium-Version', '', "**$result**", '') + ($lines | ForEach-Object { "- $_" })
    [IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, ($summary -join "`n") + "`n")
    if ($outdated) { Write-Output "::warning title=PDFium::$result" }
}
exit 0
