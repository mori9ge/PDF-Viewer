<#
.SYNOPSIS
  Macht aus "Unreleased" in CHANGELOG.md die nächste Version (Entscheidungen 142 und 155, Workflow release.yml).

.DESCRIPTION
  Letzte veröffentlichte Version: <Version> in Directory.Build.props. Neue Version: die letzte, um die gewählte Stufe erhöht.
  Text des Release: alle Einträge unter "## [Unreleased]". Bricht mit einer Meldung ab, wenn dort nichts steht oder der
  Changelog nicht passt; geändert wird dann nichts.

.PARAMETER Bump
  patch (1.2.3 -> 1.2.4, Fehlerbehebung), minor (1.2.3 -> 1.3.0, neue Funktion) oder major (1.2.3 -> 2.0.0, unverträgliche
  Änderung).

.PARAMETER NotesFile
  Schreibt den Text des Release (Markdown, UTF-8) in diese Datei.

.PARAMETER Apply
  Schreibt die neue Version in den Changelog (Überschrift mit Datum unter dem leeren "Unreleased", Links am Dateiende) und
  in Directory.Build.props. Das macht nur der Release-Workflow.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .github/scripts/Prepare-Release.ps1 -Bump minor
  Zeigt Version und Text, ohne etwas zu ändern.
#>
param(
    [Parameter(Mandatory)][ValidateSet('patch', 'minor', 'major')][string]$Bump,
    [string]$NotesFile = '',
    [switch]$Apply
)

$ErrorActionPreference = 'Stop'

function Stop-Release([string]$message) {
    if ($env:GITHUB_ACTIONS -eq 'true') { Write-Output "::error title=Release::$message" }
    else { Write-Output "Fehler: $message" }
    exit 1
}

# Decoding the bytes keeps a BOM as a character, so writing the text back changes nothing else.
$changelog = (Resolve-Path (Join-Path $PSScriptRoot '../../CHANGELOG.md')).ProviderPath
$props = (Resolve-Path (Join-Path $PSScriptRoot '../../Directory.Build.props')).ProviderPath
$changelogText = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($changelog))
$propsText = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($props))

$match = [regex]::Matches($propsText, '<Version>(\d+)\.(\d+)\.(\d+)</Version>')
if ($match.Count -ne 1) { Stop-Release 'Directory.Build.props enthält nicht genau eine <Version> der Form X.Y.Z.' }
$major, $minor, $patch = 1..3 | ForEach-Object { [int]$match[0].Groups[$_].Value }
$previous = "$major.$minor.$patch"
$version = switch ($Bump) {
    'major' { "$($major + 1).0.0" }
    'minor' { "$major.$($minor + 1).0" }
    'patch' { "$major.$minor.$($patch + 1)" }
}

# The first two level 2 headings have to be "Unreleased" and the last released version.
$newLine = if ($changelogText.Contains("`r`n")) { "`r`n" } else { "`n" }
$lines = $changelogText -split "`r?`n"
$headings = @(0..($lines.Count - 1) | Where-Object { $lines[$_] -match '^##(?!#)' } | Select-Object -First 2)
if ($headings.Count -eq 0 -or $lines[$headings[0]] -notmatch '^## \[Unreleased\]\s*$') {
    Stop-Release "CHANGELOG.md: Die erste Überschrift muss '## [Unreleased]' lauten."
}
$start = $headings[0]
if ($headings.Count -lt 2) { Stop-Release "CHANGELOG.md hat keinen Abschnitt für die zuletzt veröffentlichte Version $previous." }
$end = $headings[1]
if ($lines[$end] -notmatch "^## \[$([regex]::Escape($previous))\] - \d{4}-\d{2}-\d{2}\s*$") {
    Stop-Release "CHANGELOG.md, Zeile $($end + 1): Unter 'Unreleased' muss '## [$previous] - JJJJ-MM-TT' folgen, die zuletzt veröffentlichte Version. Neue Versionen legt nur der Workflow an; hier steht: $($lines[$end])"
}

$body = @($lines[$start..($end - 1)] | Select-Object -Skip 1)
if (@($body | Where-Object { $_.Trim() -and $_ -notmatch '^#' }).Count -eq 0) {
    Stop-Release "Nichts zu veröffentlichen: Unter 'Unreleased' in CHANGELOG.md stehen keine Einträge."
}
$text = ($body -join "`n").Trim()

$links = @(0..($lines.Count - 1) | Where-Object { $lines[$_] -match '^\[Unreleased\]: \S+/compare/v\d+\.\d+\.\d+\.\.\.HEAD\s*$' })
if ($links.Count -ne 1 -or $links[0] -lt $end) { Stop-Release "Am Ende von CHANGELOG.md fehlt der Link '[Unreleased]: .../compare/v$previous...HEAD'." }
$repository = $lines[$links[0]] -replace '^\[Unreleased\]: (\S+)/compare/.*$', '$1'

Write-Output "Letzte Version: $previous"
Write-Output "Neue Version: $version (Tag v$version)"
Write-Output ''
Write-Output $text

$utf8 = New-Object Text.UTF8Encoding($false)
if ($NotesFile) { [IO.File]::WriteAllText($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($NotesFile), "$text`n", $utf8) }
if ($Apply) {
    # The runner's clock is UTC; a release shortly after midnight gets the German date.
    $date = [TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTime]::UtcNow, 'W. Europe Standard Time').ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
    $updated = @($lines[0..$start]) + @('', "## [$version] - $date", '') + @($text -split "`n") + @('') +
        @($lines[$end..($links[0] - 1)]) +
        @("[Unreleased]: $repository/compare/v$version...HEAD", "[$version]: $repository/releases/tag/v$version") +
        @($lines | Select-Object -Skip ($links[0] + 1))
    [IO.File]::WriteAllBytes($changelog, $utf8.GetBytes($updated -join $newLine))
    [IO.File]::WriteAllBytes($props, $utf8.GetBytes($propsText.Replace("<Version>$previous</Version>", "<Version>$version</Version>")))
}
if ($env:GITHUB_OUTPUT) { [IO.File]::AppendAllText($env:GITHUB_OUTPUT, "version=$version`ntag=v$version`nprevious=$previous`n", $utf8) }
exit 0
