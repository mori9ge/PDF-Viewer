<#
.SYNOPSIS
  Bestimmt Version und Text des nächsten Release aus CHANGELOG.md (Entscheidung 142, Workflow release.yml).

.DESCRIPTION
  Neue Version: die oberste Versionsüberschrift "## [X.Y.Z] - JJJJ-MM-TT" im Changelog. Letzte veröffentlichte Version:
  <Version> in Directory.Build.props. Text: alles zwischen den beiden Überschriften, auch über mehrere Versionen.
  Bricht mit einer Meldung ab, wenn nichts Neues da ist oder der Changelog nicht passt; geändert wird dann nichts.

.PARAMETER NotesFile
  Schreibt den Text des Release (Markdown, UTF-8) in diese Datei.

.PARAMETER Apply
  Trägt die neue Version in Directory.Build.props ein. Das macht nur der Release-Workflow.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .github/scripts/Prepare-Release.ps1
  Zeigt Version und Text, ohne etwas zu ändern.
#>
param(
    [string]$Changelog = (Join-Path $PSScriptRoot '../../CHANGELOG.md'),
    [string]$Props = (Join-Path $PSScriptRoot '../../Directory.Build.props'),
    [string]$NotesFile = '',
    [switch]$Apply
)

$ErrorActionPreference = 'Stop'

function Stop-Release([string]$message) {
    if ($env:GITHUB_ACTIONS -eq 'true') { Write-Output "::error title=Release::$message" }
    else { Write-Output "Fehler: $message" }
    exit 1
}

$Changelog = (Resolve-Path $Changelog).ProviderPath
$Props = (Resolve-Path $Props).ProviderPath
$propsBytes = [IO.File]::ReadAllBytes($Props)
$propsText = [Text.Encoding]::UTF8.GetString($propsBytes) # keeps a BOM as a character, so writing it back changes nothing else
$match = [regex]::Matches($propsText, '<Version>(\d+\.\d+\.\d+)</Version>')
if ($match.Count -ne 1) { Stop-Release 'Directory.Build.props enthält nicht genau eine <Version> der Form X.Y.Z.' }
$previous = $match[0].Groups[1].Value

# All level 2 headings down to the last released version; every one has to be well-formed.
$lines = [IO.File]::ReadAllText($Changelog, [Text.Encoding]::UTF8) -split "`r?`n"
$sections = @()
$unreleased = -1
$end = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -notmatch '^##(?!#)') { continue }
    if ($lines[$i] -match '^## \[Unreleased\]\s*$') { $unreleased = $i; continue }
    if ($lines[$i] -notmatch '^## \[(\d+\.\d+\.\d+)\] - (\d{4}-\d{2}-\d{2})\s*$') {
        Stop-Release "CHANGELOG.md, Zeile $($i + 1): Überschrift muss '## [X.Y.Z] - JJJJ-MM-TT' lauten: $($lines[$i])"
    }
    if ($Matches[1] -eq $previous) { $end = $i; break }
    $sections += [pscustomobject]@{ Line = $i; Version = $Matches[1]; Date = $Matches[2] }
}

if ($end -lt 0) { Stop-Release "CHANGELOG.md hat keinen Abschnitt für die zuletzt veröffentlichte Version $previous." }
if ($sections.Count -eq 0) {
    Stop-Release "Nichts zu veröffentlichen: $previous ist die neueste Version im Changelog. Erst den Abschnitt 'Unreleased' zu einer neuen Version machen."
}
$above = [version]$previous
for ($i = $sections.Count - 1; $i -ge 0; $i--) {
    if ([version]$sections[$i].Version -le $above) { Stop-Release "CHANGELOG.md: Version $($sections[$i].Version) steht über $above, ist aber nicht neuer." }
    $above = [version]$sections[$i].Version
}

$version = $sections[0].Version
$start = $sections[0].Line
if ($unreleased -ge 0) {
    if ($unreleased -gt $start) { Stop-Release "CHANGELOG.md: 'Unreleased' muss über der neuesten Version stehen." }
    # The release contains these changes too, its text would not name them.
    if (@($lines[($unreleased + 1)..($start - 1)] | Where-Object { $_.Trim() -and $_ -notmatch '^#' }).Count -gt 0 -and $start -gt $unreleased + 1) {
        Stop-Release "Unter 'Unreleased' stehen noch Einträge. Sie wären in $version enthalten, aber nicht im Text: in den Abschnitt $version verschieben."
    }
}
if (@($lines | Where-Object { $_.StartsWith("[$version]: ") }).Count -eq 0) { Stop-Release "Am Ende von CHANGELOG.md fehlt der Link '[$version]: ...'." }

$body = @($lines[($start + 1)..($end - 1)])
if (@($body | Where-Object { $_.Trim() -and $_ -notmatch '^#' }).Count -eq 0) { Stop-Release "Der Abschnitt $version im Changelog ist leer." }
# Several versions since the last release: their headings stay, without the brackets of a link that has no target here.
$notes = (($body | ForEach-Object { $_ -replace '^## \[([^\]]+)\] - (.+)$', '## $1 ($2)' }) -join "`n").Trim() + "`n"

Write-Output "Letzte Version: $previous"
Write-Output "Neue Version: $version (Tag v$version)"
Write-Output ''
Write-Output $notes

$utf8 = New-Object Text.UTF8Encoding($false)
if ($NotesFile) { [IO.File]::WriteAllText($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($NotesFile), $notes, $utf8) }
if ($Apply) { [IO.File]::WriteAllBytes($Props, $utf8.GetBytes($propsText.Replace("<Version>$previous</Version>", "<Version>$version</Version>"))) }
if ($env:GITHUB_OUTPUT) { [IO.File]::AppendAllText($env:GITHUB_OUTPUT, "version=$version`ntag=v$version`nprevious=$previous`n", $utf8) }
exit 0
