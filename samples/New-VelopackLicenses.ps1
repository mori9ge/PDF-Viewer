<#
.SYNOPSIS
  Erzeugt licenses/velopack/rust-libraries.txt: die Lizenztexte der Rust-Bibliotheken in Velopacks Update.exe, Setup und
  Stub (Entscheidung 154).

.DESCRIPTION
  Velopack liefert keine Sammlung dieser Texte mit. Das Skript stellt sie aus den offiziellen Quellen zusammen:
  1. Commit aus der .nuspec des vpk-Pakets im NuGet-Cache (Version aus .config/dotnet-tools.json), dazu Cargo.lock und die
     Cargo.toml-Dateien von Velopack zu diesem Commit.
  2. Abhängigkeiten von velopack_bins für x86_64-win7-windows-msvc, mit Features aus dem Index von crates.io aufgelöst
     (Bau wie in Velopacks build-rust.yml; ohne Test- und Build-Abhängigkeiten). Makro-Bibliotheken bleiben in der Liste:
     lieber ein Text zu viel als einer zu wenig.
  3. Gegenprobe: Jede Bibliothek, deren Name und Version in den ausgelieferten Programmen steht, muss in der Liste sein.
  4. Lizenzdateien aus den Paketen von crates.io (SHA-256 aus Cargo.lock geprüft), unverändert, gleiche Texte nur einmal.
     Bei einer Wahl mit MIT gilt MIT. Fehlt eine Lizenzdatei im Paket, kommt sie aus der Tabelle $extraTexts.
  Bricht ab, wenn eine Bibliothek ohne Text bleibt. Danach die SHA-256 in licenses/README.md eintragen (wird ausgegeben).

  Braucht Netz und "dotnet tool restore"; ändert nur die Ausgabedatei.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/New-VelopackLicenses.ps1
#>
param(
    [string]$OutFile = (Join-Path (Split-Path $PSScriptRoot -Parent) 'licenses/velopack/rust-libraries.txt'),
    [string]$WorkDir = (Join-Path $env:TEMP 'PdfViewer-velopack-licenses')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($PSVersionTable.PSVersion.Major -lt 6) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
}

$root = Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Force $WorkDir | Out-Null
$utf8 = New-Object Text.UTF8Encoding($false)

# Downloads once into the work folder; returns the local path.
function Get-Remote([string]$url, [string]$name) {
    $path = Join-Path $WorkDir $name
    if (-not (Test-Path $path)) {
        New-Item -ItemType Directory -Force (Split-Path $path -Parent) | Out-Null
        Invoke-WebRequest -Uri $url -OutFile "$path.part" -UseBasicParsing -TimeoutSec 60
        Move-Item "$path.part" $path
    }
    $path
}

# License files are UTF-8, a few old ones Latin-1 (same rule as ThirdPartyLicenses.Decode). Line ends become LF.
function Read-Text([string]$path) {
    $bytes = [IO.File]::ReadAllBytes($path)
    try { $text = (New-Object Text.UTF8Encoding($false, $true)).GetString($bytes) }
    catch { $text = [Text.Encoding]::GetEncoding(28591).GetString($bytes) }
    $text.TrimStart([char]0xFEFF).Replace("`r`n", "`n").Replace("`r", "`n").Trim("`n", ' ')
}

# --- 1. Velopack version, commit, manifests -------------------------------------------------------------------------

$version = ([IO.File]::ReadAllText((Join-Path $root '.config/dotnet-tools.json')) | ConvertFrom-Json).tools.vpk.version
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget/packages' }
$vpk = Join-Path $packages "vpk/$version"
if (-not (Test-Path "$vpk/vpk.nuspec")) { throw "vpk $version liegt nicht im NuGet-Cache: zuerst `"dotnet tool restore`"." }
$commit = ([xml][IO.File]::ReadAllText("$vpk/vpk.nuspec")).package.metadata.repository.commit
$source = "https://raw.githubusercontent.com/velopack/velopack/$commit"
Write-Output "Velopack $version, Commit $commit"

# Cargo.lock: name, version, checksum and dependency names ("name" or "name version").
$lock = @{}
foreach ($block in ([IO.File]::ReadAllText((Get-Remote "$source/Cargo.lock" "$commit/Cargo.lock")) -split '\[\[package\]\]' | Select-Object -Skip 1)) {
    $name = [regex]::Match($block, '(?m)^name = "(.+?)"').Groups[1].Value
    $package = [pscustomobject]@{
        Name = $name
        Version = [regex]::Match($block, '(?m)^version = "(.+?)"').Groups[1].Value
        Checksum = [regex]::Match($block, '(?m)^checksum = "(.+?)"').Groups[1].Value
        Depends = @([regex]::Matches([regex]::Match($block, '(?s)dependencies = \[(.*?)\]').Groups[1].Value, '"(.+?)"') | ForEach-Object { $_.Groups[1].Value })
    }
    if (-not $lock.ContainsKey($name)) { $lock[$name] = @() }
    $lock[$name] += $package
}

# The few TOML forms Velopack's manifests use: sections, key = "value", key = { … }, key.workspace = true, lists.
function Read-Manifest([string]$path) {
    $sections = @{}
    $section = ''
    $text = [regex]::Replace([IO.File]::ReadAllText($path), '(?m)^\s*#.*$', '')
    $text = [regex]::Replace($text, '\[(?=[^\]\r\n]*\r?\n)[^\]]*\]', { param($m) $m.Value -replace '\s+', ' ' })
    foreach ($line in $text -split '\r?\n') {
        if ($line -match '^\s*\[+(.+?)\]+\s*$') { $section = $Matches[1]; $sections[$section] = [ordered]@{}; continue }
        if ($line -match '^\s*([\w\-]+)(\.workspace)?\s*=\s*(.+?)\s*$') {
            $value = $Matches[3]
            $sections[$section][$Matches[1]] = if ($Matches[2]) { '{ workspace = true }' } else { $value }
        }
    }
    $sections
}

function Read-List([string]$text) { @([regex]::Matches($text, '"([^"]+)"') | ForEach-Object { $_.Groups[1].Value }) }

function ConvertTo-Dependency([string]$name, [string]$value, [string]$target, $workspace) {
    $base = if ($value -match 'workspace = true') { [string]$workspace[$name] } else { $value }
    $features = @()
    foreach ($text in @($base, $value)) {
        $match = [regex]::Match($text, 'features = \[(.*?)\]', 'Singleline')
        if ($match.Success) { $features += Read-List $match.Groups[1].Value }
    }
    $req = if ($base -match '^"(.+)"$') { $Matches[1] } else { [regex]::Match($base, 'version = "(.+?)"').Groups[1].Value }
    [pscustomobject]@{
        name = $name; package = $null; req = $req; features = $features; kind = 'normal'; target = $target
        optional = ($value -match 'optional = true'); default_features = ($base -notmatch 'default-features = false')
    }
}

$workspace = (Read-Manifest (Get-Remote "$source/Cargo.toml" "$commit/Cargo.toml"))['workspace.dependencies']

# Workspace members built together on Windows (their features are unified); only velopack_bins ships here.
$members = @{ velopack_bins = 'bins'; velopack_l18n = 'l18n'; velopack = 'lib-rust'; velopack_libc = 'lib-cpp'; velopack_nodeffi = 'lib-nodejs/velopack_nodeffi'; velopack_wix = 'wix-dll' }
$metadata = @{}
foreach ($member in $members.Keys) {
    $manifest = Read-Manifest (Get-Remote "$source/src/$($members[$member])/Cargo.toml" "$commit/$member.toml")
    $deps = foreach ($section in $manifest.Keys) {
        if ($section -ne 'dependencies' -and $section -notmatch "^target\.'(.+)'\.dependencies$") { continue }
        $target = if ($section -eq 'dependencies') { $null } else { $Matches[1] }
        foreach ($name in $manifest[$section].Keys) { ConvertTo-Dependency $name $manifest[$section][$name] $target $workspace }
    }
    $features = @{}
    if ($manifest.ContainsKey('features')) { foreach ($name in $manifest['features'].Keys) { $features[$name] = Read-List $manifest['features'][$name] } }
    $metadata["$member $($lock[$member][0].Version)"] = [pscustomobject]@{ Deps = @($deps); Features = $features }
}

# --- 2. Dependencies for the shipped target -------------------------------------------------------------------------

$triple = 'x86_64-win7-windows-msvc'
$cfg = @{
    target_os = 'windows'; target_family = 'windows'; target_arch = 'x86_64'; target_env = 'msvc'; target_vendor = 'win7'
    target_pointer_width = '64'; target_endian = 'little'; panic = 'unwind'; target_feature = @('crt-static', 'sse', 'sse2', 'fxsr')
    target_has_atomic = @('8', '16', '32', '64', 'ptr')
}

# Evaluates cfg(...) with all, any, not, names and name = "value".
function Test-Cfg([string]$text) {
    $text = $text.Trim()
    if ($text -match '^(all|any|not)\s*\((.*)\)$') {
        $kind = $Matches[1]; $inner = $Matches[2]; $parts = @(); $depth = 0; $start = 0
        for ($i = 0; $i -lt $inner.Length; $i++) {
            if ($inner[$i] -eq '(') { $depth++ } elseif ($inner[$i] -eq ')') { $depth-- }
            elseif ($inner[$i] -eq ',' -and $depth -eq 0) { $parts += $inner.Substring($start, $i - $start); $start = $i + 1 }
        }
        $parts += $inner.Substring($start)
        $results = @($parts | Where-Object { $_.Trim() } | ForEach-Object { Test-Cfg $_ })
        if ($kind -eq 'all') { return $results -notcontains $false }
        if ($kind -eq 'any') { return $results -contains $true }
        return -not $results[0]
    }
    if ($text -match '^(\w+)\s*=\s*"(.*)"$') { return @($cfg[$Matches[1]]) -contains $Matches[2] }
    return $text -eq 'windows'
}

function Test-Target($target) {
    if (-not $target) { return $true }
    if ($target -match '^cfg\((.*)\)$') { return Test-Cfg $Matches[1] }
    return $target -eq $triple
}

function Get-Metadata($package) {
    $key = "$($package.Name) $($package.Version)"
    if (-not $metadata.ContainsKey($key)) {
        $n = $package.Name.ToLowerInvariant()
        $folder = switch ($n.Length) { 1 { '1' } 2 { '2' } 3 { "3/$($n[0])" } default { "$($n.Substring(0, 2))/$($n.Substring(2, 2))" } }
        $entry = $null
        foreach ($line in [IO.File]::ReadAllLines((Get-Remote "https://index.crates.io/$folder/$n" "index/$n"))) {
            if ($line.Contains("`"vers`":`"$($package.Version)`"")) { $entry = $line | ConvertFrom-Json; break }
        }
        if (-not $entry) { throw "$key fehlt im Index von crates.io." }
        $features = @{}
        foreach ($set in @($entry.features, $entry.features2)) {
            if ($set) { foreach ($p in $set.PSObject.Properties) { $features[$p.Name] = @($p.Value) } }
        }
        $metadata[$key] = [pscustomobject]@{ Deps = @($entry.deps | Where-Object { $_.kind -ne 'dev' -and $_.kind -ne 'build' }); Features = $features }
    }
    $metadata[$key]
}

# The locked package a dependency refers to; with several versions the one its requirement matches (same major, 0.x minor).
function Find-Package($parent, $dependency) {
    $name = if ($dependency.package) { $dependency.package } else { $dependency.name }
    $locked = @($parent.Depends | Where-Object { ($_ -split ' ')[0] -eq $name })
    if ($locked.Count -eq 0) { return $null }
    $candidates = @($locked | ForEach-Object { $p = $_ -split ' '; if ($p.Count -gt 1) { $lock[$name] | Where-Object { $_.Version -eq $p[1] } } else { $lock[$name][0] } })
    if ($candidates.Count -eq 1) { return $candidates[0] }
    $wanted = [regex]::Match($dependency.req, '\d+(\.\d+)?').Value
    $prefix = if ($wanted -match '^0\.') { "$wanted." } else { "$(($wanted -split '\.')[0])." }
    $match = @($candidates | Where-Object { $_.Version.StartsWith($prefix) })
    if ($match.Count -ne 1) { throw "$($parent.Name): $name $($dependency.req) ist nicht eindeutig ($($locked -join ', '))." }
    $match[0]
}

$active = @{}   # "name version" -> set of active features, "dep:x" for enabled optional dependencies
$queue = New-Object Collections.Generic.Queue[object]
function Enable-Feature($package, [string]$feature) {
    $key = "$($package.Name) $($package.Version)"
    if (-not $active.ContainsKey($key)) { $active[$key] = New-Object Collections.Generic.HashSet[string]; $queue.Enqueue($package) }
    if ($feature -and $active[$key].Add($feature)) { $queue.Enqueue($package) }
}

foreach ($member in $members.Keys) { Enable-Feature $lock[$member][0] 'default' }
Enable-Feature $lock['velopack_bins'][0] 'windows'
$edges = @{}
while ($queue.Count -gt 0) {
    $package = $queue.Dequeue()
    $key = "$($package.Name) $($package.Version)"
    $info = Get-Metadata $package
    $set = $active[$key]
    $forward = @{}   # dependency name -> features requested through "x/feature"
    $weak = @()
    foreach ($feature in @($set)) {
        if ($feature.StartsWith('dep:')) { continue }
        $items = if ($info.Features.ContainsKey($feature)) { $info.Features[$feature] }
                 elseif ($info.Deps | Where-Object { $_.name -eq $feature -and $_.optional }) { @("dep:$feature") } else { @() }
        foreach ($item in $items) {
            if ($item -match '^([^/?]+)(\?)?/(.+)$') {
                if ($Matches[2]) { $weak += , @($Matches[1], $Matches[3]); continue }
                if (-not $forward.ContainsKey($Matches[1])) { $forward[$Matches[1]] = @() }
                $forward[$Matches[1]] += $Matches[3]
                Enable-Feature $package "dep:$($Matches[1])"
            }
            else { Enable-Feature $package $item }
        }
    }
    $edges[$key] = @{}
    foreach ($dependency in $info.Deps) {
        if (-not (Test-Target $dependency.target)) { continue }
        if ($dependency.optional -and -not $set.Contains("dep:$($dependency.name)")) { continue }
        $child = Find-Package $package $dependency
        if (-not $child) { throw "${key}: $($dependency.name) fehlt in Cargo.lock." }
        $edges[$key]["$($child.Name) $($child.Version)"] = $child
        Enable-Feature $child ''
        if ($dependency.default_features) { Enable-Feature $child 'default' }
        foreach ($feature in @($dependency.features) + @($forward[$dependency.name])) { if ($feature) { Enable-Feature $child $feature } }
        foreach ($pair in $weak) { if ($pair[0] -eq $dependency.name) { Enable-Feature $child $pair[1] } }
    }
}

$used = @{}
$pending = New-Object Collections.Generic.Queue[string]
$pending.Enqueue("velopack_bins $($lock['velopack_bins'][0].Version)")
$seen = New-Object Collections.Generic.HashSet[string]
while ($pending.Count -gt 0) {
    $key = $pending.Dequeue()
    if (-not $seen.Add($key)) { continue }
    foreach ($child in $edges[$key].GetEnumerator()) {
        if ($child.Value.Checksum) { $used[$child.Key] = $child.Value }
        $pending.Enqueue($child.Key)
    }
}

# Velopack builds the standard library itself (-Z build-std); the crates it brings in addition to rust-lang/rust. They are not
# in Velopack's Cargo.lock, so the checksum comes from the index.
foreach ($std in @('rustc-demangle')) {
    $entry = [IO.File]::ReadAllLines((Get-Remote "https://index.crates.io/$($std.Substring(0,2))/$($std.Substring(2,2))/$std" "index/$std"))
    $found = [regex]::Match([Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes("$vpk/vendor/update_x64.exe")), "index\.crates\.io-[0-9a-f]+[\\/]$std-([0-9][0-9A-Za-z.+]*)")
    if (-not $found.Success) { continue }
    $line = $entry | Where-Object { $_.Contains("`"vers`":`"$($found.Groups[1].Value)`"") } | ConvertFrom-Json
    $used["$std $($line.vers)"] = [pscustomobject]@{ Name = $std; Version = $line.vers; Checksum = $line.cksum; Depends = @() }
}
Write-Output "$($used.Count) Rust-Bibliotheken"

# --- 3. Cross-check with the shipped programs -----------------------------------------------------------------------

$missing = New-Object Collections.Generic.SortedSet[string]
foreach ($exe in 'update_x64.exe', 'setup_x64.exe', 'stub_x64.exe') {
    $content = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes("$vpk/vendor/$exe"))
    $names = @([regex]::Matches($content, 'index\.crates\.io-[0-9a-f]+[\\/]([A-Za-z0-9_\-]+?)-(\d+\.\d+\.\d+[A-Za-z0-9.+\-]*)[\\/]') |
            ForEach-Object { "$($_.Groups[1].Value) $($_.Groups[2].Value)" } | Sort-Object -Unique)
    if ($names.Count -eq 0) { throw "In $exe stehen keine Namen von Bibliotheken mehr: Gegenprobe nicht möglich." }
    foreach ($name in $names) { if (-not $used.ContainsKey($name)) { [void]$missing.Add("$name ($exe)") } }
}
if ($missing.Count -gt 0) { throw "In den Programmen, aber nicht in der Liste: $($missing -join ', ')" }

# --- 4. License texts -----------------------------------------------------------------------------------------------

# Texts that are not in the crate itself: original file of the project the crate comes from.
$extraTexts = @{
    'fluent-langneg' = 'https://raw.githubusercontent.com/projectfluent/fluent-langneg-rs/a161fed4c028436d5584ccadf77c799a65c16232/LICENSE-MIT'
    'webview2-com-sys' = 'https://raw.githubusercontent.com/wravery/webview2-rs/edc2caf886175ccaebe86078c9cfe1ae2a187328/LICENSE'
    # No license file in the repositories either: the text of the license Cargo.toml names (Apache-2.0).
    'fs_at' = 'https://www.apache.org/licenses/LICENSE-2.0.txt'
    'intl_pluralrules' = 'https://www.apache.org/licenses/LICENSE-2.0.txt'
}
# Code inside the programs that is no crate: the standard library and passages Velopack's sources name as borrowed.
$rust = 'https://raw.githubusercontent.com/rust-lang/rust/5d8937173e7c40406c167f4e94737da8925333ad'
$parts = @(
    [pscustomobject]@{ Name = 'Rust-Standardbibliothek'; License = 'MIT oder Apache-2.0 (hier: MIT), Teile Unicode-3.0'; Source = 'https://github.com/rust-lang/rust'
        Texts = @("$rust/COPYRIGHT", "$rust/LICENSE-MIT", "$rust/LICENSES/Unicode-3.0.txt", "$rust/library/compiler-builtins/LICENSE.txt") }
    [pscustomobject]@{ Name = 'ripunzip (Teile, in Velopack src/bins/src/shared/fastzip)'; License = 'MIT oder Apache-2.0'; Source = 'https://github.com/google/ripunzip'
        Texts = @('https://raw.githubusercontent.com/google/ripunzip/db7f34255dff9fc4d1a0756ab844587834b09800/LICENSE') }
    [pscustomobject]@{ Name = 'Nushell (eine Funktion, in Velopack src/bins/src/shared/util_windows.rs)'; License = 'MIT'; Source = 'https://github.com/nushell/nushell'
        Texts = @('https://raw.githubusercontent.com/nushell/nushell/4458aae3d41517d74ce1507ad3e8cd94021feb16/LICENSE') }
    [pscustomobject]@{ Name = 'serde-aux (ein Makro, in Velopack src/lib-rust/src/macros.rs)'; License = 'MIT'; Source = 'https://github.com/iddm/serde-aux'
        Texts = @('https://raw.githubusercontent.com/iddm/serde-aux/46fe524e8c5c154843e03a140de151ba307f7fd7/LICENSE') }
)

$sha = [Security.Cryptography.SHA256]::Create()
$texts = [ordered]@{}   # text -> list of "component (file)"
$rows = @()
$without = @()
function Add-Text([string]$component, [string]$file, [string]$text) {
    if (-not $texts.Contains($text)) { $texts[$text] = New-Object Collections.Generic.List[string] }
    $texts[$text].Add("$component ($file)")
}

foreach ($key in ($used.Keys | Sort-Object)) {
    $package = $used[$key]
    $id = "$($package.Name)-$($package.Version)"
    $crate = Get-Remote "https://static.crates.io/crates/$($package.Name)/$([uri]::EscapeDataString($id)).crate" "crates/$id.crate"
    $hash = -join ($sha.ComputeHash([IO.File]::ReadAllBytes($crate)) | ForEach-Object { $_.ToString('x2') })
    if ($hash -ne $package.Checksum) { throw "${id}: SHA-256 stimmt nicht mit Cargo.lock überein." }
    $folder = Join-Path $WorkDir "src/$id"
    if (-not (Test-Path $folder)) {
        New-Item -ItemType Directory -Force (Join-Path $WorkDir 'src') | Out-Null
        & "$env:SystemRoot\System32\tar.exe" -xf $crate -C (Join-Path $WorkDir 'src')
        if ($LASTEXITCODE -ne 0) { throw "${id}: Archiv nicht lesbar." }
    }
    $manifest = [IO.File]::ReadAllText((Join-Path $folder 'Cargo.toml'))
    $license = [regex]::Match($manifest, '(?m)^license = "(.+?)"').Groups[1].Value
    $repository = [regex]::Match($manifest, '(?m)^repository = "(.+?)"').Groups[1].Value
    $base = (Get-Item $folder).FullName
    $files = @(Get-ChildItem $folder -Recurse -File | Where-Object { $_.Name -match '(?i)^(un)?licen[cs]e|^copying|^copyright|^notice|[-_.]licen[cs]e(\.(txt|md))?$' -and $_.Extension -notmatch '(?i)^\.(rs|toml|py|c|h|json|yml)$' } | Sort-Object FullName)
    $choice = $license -match '(?i)\bMIT\b' -and $license -match '(?i)\bOR\b|/' -and $license -notmatch '(?i)\bAND\b'
    if ($choice -and @($files | Where-Object { $_.Name -match '(?i)MIT' }).Count -gt 0) {
        $files = @($files | Where-Object { $_.Name -notmatch '(?i)apache|unlicense|zlib|boost|bsl|0bsd' })
        $license = "$license (hier: MIT)"
    }
    $authors = (Read-List ([regex]::Match($manifest, '(?ms)^authors = \[(.*?)\]').Groups[1].Value) | ForEach-Object { ($_ -replace '\s*<.*?>', '').Trim() } | Where-Object { $_ }) -join ', '
    $rows += [pscustomobject]@{ Key = $key; License = $license; Repository = $repository; Authors = $authors }
    $added = 0
    foreach ($file in $files) {
        $text = Read-Text $file.FullName
        if ($text.Length -lt 100) { continue }
        # zstd and self_cell offer the GPL only as an alternative; used under BSD-3-Clause and Apache-2.0.
        if ($text -match '^\s*GNU GENERAL PUBLIC LICENSE') { continue }
        Add-Text $key $file.FullName.Substring($base.Length + 1).Replace('\', '/') $text
        $added++
    }
    foreach ($extra in @($extraTexts[$package.Name])) {
        if (-not $extra) { continue }
        Add-Text $key $extra (Read-Text (Get-Remote $extra ('extra/' + ($extra -replace '[^A-Za-z0-9.]+', '_'))))
        $added++
    }
    if ($added -eq 0) { $without += "$key [$license] $repository" }
}
if ($without.Count -gt 0) { throw "Ohne Lizenztext (in `$extraTexts ergänzen):`n  $($without -join "`n  ")" }
foreach ($part in $parts) {
    foreach ($url in $part.Texts) { Add-Text $part.Name $url (Read-Text (Get-Remote $url ('extra/' + ($url -replace '[^A-Za-z0-9.]+', '_')))) }
}

# --- 5. Output ------------------------------------------------------------------------------------------------------

$bad = @($rows | Where-Object { $_.License -match '(?i)GPL|MPL|EPL|CDDL' -and $_.License -notmatch '(?i)\bOR\b|/' })
if ($bad.Count -gt 0) { throw "Copyleft-Lizenz, vor der Weitergabe prüfen: $(($bad | ForEach-Object { "$($_.Key) [$($_.License)]" }) -join ', ')" }

$out = New-Object Text.StringBuilder
function Add-Line([string]$line = '') { [void]$out.Append($line).Append("`n") }
Add-Line 'Rust-Bibliotheken in Velopacks Update.exe (Squirrel.exe), Setup und Stub (PDF-Viewer_ExecutionStub.exe)'
Add-Line "Velopack $version, Quelltext: https://github.com/velopack/velopack/tree/$commit"
Add-Line
Add-Line 'Erzeugt mit samples/New-VelopackLicenses.ps1. Die Lizenztexte sind bis auf die Zeilenenden unverändert; Texte,'
Add-Line 'die mehrere Bibliotheken wortgleich verwenden, stehen nur einmal. Quelle: Pakete von https://crates.io, soweit hinter dem Namen keine andere Adresse steht.'
Add-Line "Die Liste ist eher zu lang als zu kurz: Sie enthält auch Bibliotheken, die nur beim Übersetzen des Programms mitwirken."
Add-Line
Add-Line ('=' * 100)
Add-Line 'ÜBERSICHT'
Add-Line ('=' * 100)
Add-Line
foreach ($part in $parts) { Add-Line "$($part.Name)"; Add-Line "    $($part.License) | $($part.Source)" }
foreach ($row in $rows) {
    Add-Line $row.Key
    Add-Line "    $($row.License) | $($row.Repository)$(if ($row.Authors) { " | $($row.Authors)" })"
}
foreach ($entry in $texts.GetEnumerator()) {
    Add-Line
    Add-Line ('=' * 100)
    foreach ($name in $entry.Value) { Add-Line $name }
    Add-Line ('=' * 100)
    Add-Line
    Add-Line $entry.Key
}
[IO.File]::WriteAllText($OutFile, $out.ToString(), $utf8)

$rows | Group-Object License | Sort-Object Count -Descending | ForEach-Object { Write-Output ("  {0,3}  {1}" -f $_.Count, $_.Name) }
$hash = -join ($sha.ComputeHash([IO.File]::ReadAllBytes($OutFile)) | ForEach-Object { $_.ToString('x2') })
Write-Output "$($texts.Count) verschiedene Texte, $([int]((Get-Item $OutFile).Length / 1KB)) KB: $OutFile"
Write-Output "SHA-256 für licenses/README.md: $hash"
