<#
.SYNOPSIS
  Erzeugt Test-PDFs ohne externe Werkzeuge (reines PDF 1.4, Standardschrift Helvetica). Alle Beispiele unter samples/
  entstehen hier; eingecheckt wird keine PDF-Datei (Entscheidung 126).

.DESCRIPTION
  sample-500.pdf  500 Seiten, gemischte Formate (A4, A4 quer, Letter), Text und Grafik, zweispaltige Seiten
  rotated.pdf     Seiten mit /Rotate 0/90/180/270 und eine Seite mit verschobener CropBox
  notext.pdf      Nur Vektorgrafik, keine Textebene (wie ein Scan ohne OCR)
  broken.pdf      Beschaedigte Datei
  form.pdf        AcroForm mit allen Feldtypen (Text, mehrzeilig, Kamm, MaxLen, Passwort, nur lesen, Checkbox,
                  Optionsfelder, Combobox, editierbare Combobox, Listbox, Signatur, Knopf) und gedrehter Seite
  form-two-pages.pdf  Je zwei Textfelder auf zwei Seiten (Tab-Reihenfolge)
  search-large-synthetic.pdf  450 Seiten wie ein Lehrbuch (Zeitmessung der Suche, Entscheidung 68): zwei Spalten im
                  Blocksatz, Absaetze, Kapitel- und Abschnittsueberschriften (fett), Fussnoten in kleiner Schrift mit
                  hochgestellten Verweisen, Silbentrennung am Zeilenende, Woerter mit Umlauten und sz (WinAnsi, im
                  Inhaltsstrom als Oktal-Escapes; die Datei bleibt reines ASCII), etwa 3000-4000 Zeichen pro Seite
  watermark.pdf   Fliesstext mit grossem, grauem, diagonalem Wasserzeichen (im Inhaltsstrom zwischen den Zeilen),
                  um 90 Grad gedrehtem Randtext und Pseudo-Fettdruck (doppelt gezeichnete Zeichen)
  links.pdf       Link-Annotationen auf http, https (Schema in Grossbuchstaben), javascript:, file:, einen internen
                  Link, einen Programmstart, zwei nur im Text stehende URLs (https://... und www....), eine Ruecksprung-
                  Seite und eine um 90 Grad gedrehte Seite mit CropBox (reines ASCII, wie LinkPdf der Integrationstests)
  comments.pdf    Kommentare aus einem fremden Programm (Entscheidung 182): Markierung mit Autor, Datum, formatiertem Text,
                  Popup und Antwort, Notiz, unterstrichener Text, Rechteck um eine Abbildung, gesperrte und versteckte
                  Markierung, Zeichnung mit Kommentar, Link und Stempel; Seite 2 um 90 Grad gedreht mit CropBox
  columns.pdf     Tabelle wie in einem Lehrbuch: Ueberschrift und Einleitung ueber die ganze Breite, fuenf schmale
                  Textspalten mit Linien dazwischen, Fusszeile (Spaltenerkennung, Entscheidung 102)
  toc.pdf         Sechs Seiten mit Inhaltsverzeichnis (Lesezeichen) in drei Ebenen: Ziele mit und ohne Position, ein
                  Eintrag mit GoTo-Aktion statt /Dest, einer mit ungueltigem Ziel, einer ohne Ziel, Titel als UTF-16 und
                  in PDFDocEncoding (reines ASCII, wie TocPdf der Integrationstests)
  pdfa.pdf        Zwei Seiten mit allem, was die Umwandlung in PDF/A behandelt (Entscheidungen 189-192): nicht eingebettete
                  Schriften (auch mit eigener Kodierung), Transparenz, CMYK mit Ueberdrucken, Formularfeld, Notiz, Linie ohne
                  Aussehen, Links, Programmstart, JavaScript, angehaengte Datei, Lesezeichen
  pdfa-blocked.pdf  Nicht eingebettete Schrift, die es nirgends gibt: laesst sich nur als Bild in PDF/A speichern
  watermark-scan.pdf  Gescannte Seite mit unsichtbarer OCR-Textebene wie aus einer Scannersoftware: Bild (JPEG, mit
                  System.Drawing gezeichnet) mit diagonalem, halbtransparentem Wasserzeichen ueber dem Fliesstext,
                  /Rotate 270, gedrehter Randvermerk, Beschriftungen in Kaesten; die Textebene hat eine Schriftgroesse
                  pro Wort, Luecken unter dem Wasserzeichen, Lesefehler und Randrauschen (Entscheidung 126)
  section-scan.pdf  Gescannte Seite mit Paragrafenzeichen in Arial und Times New Roman und fehlerhafter Textebene ("SS"
                  statt des Zeichens oder gar nichts); "SS 2026" und "S. 12" duerfen nicht veraendert werden
                  (Entscheidungen 158, 159)
  form-registration.pdf  Anmeldeformular wie aus einem Office-Programm: 16 Felder mit 18 Widgets (Pflichtfelder,
                  Combobox, Optionsgruppe, Checkboxen, mehrzeilig, Signatur; Entscheidung 126)

  Alle Texte sind ausgedacht; das Skript und die PDFs bleiben reines ASCII (Umlaute nur als Oktal-Escapes, das
  Paragrafenzeichen nur im Bild des Scans).

  -Oversized      Statt der Beispiele oben nur die uebergrossen Dateien fuer die manuelle Pruefung der Grenzwerte
                  (Entscheidungen 107-110) in den Unterordner oversized (nicht im Repository, alles selbst erzeugt):
                  huge-pixels.png (30000 x 30000 Pixel, 1 Bit, abgelehnt), many-pages.tif (501 Seiten, abgelehnt),
                  scans.tif (30 Seiten mit 3000 x 3000 Pixeln, Rueckfrage), huge-mediabox.pdf (10^9 pt, abgelehnt),
                  large-mediabox.pdf (20000 x 30000 pt, Rueckfrage), many-pages.pdf (100001 Seiten, Rueckfrage),
                  large-file.pdf (600 MB, Rueckfrage).
  -Hostile        Statt der Beispiele oben nur beschaedigte und praeparierte Dateien in den Unterordner hostile (Entscheidung
                  171; nicht im Repository): truncated.pdf (mitten im Inhalt abgeschnitten), cyclic-pages.pdf (Seitenbaum
                  verweist auf sich selbst), cyclic-form.pdf (Formular-XObject zeichnet sich selbst), false-count.pdf (gibt
                  zwei Milliarden Seiten an, hat eine), huge-size.pdf (Seite mit 10^9 pt), bad-streams.pdf (falsche Laengen,
                  kaputte Flate-Daten), bad-references.pdf (Verweise auf fehlende und falsche Objekte), deep-nesting.pdf
                  (100000 verschachtelte Arrays).
  -ClipboardImage Legt huge-pixels.png (mit -Oversized erzeugt) im Format "PNG" in die Zwischenablage (Strg+V-Pruefung).

.PARAMETER OutDir
  Zielordner (Standard: der Ordner des Skripts, also samples/).

.PARAMETER Only
  Nur diese Dateien erzeugen, mit Komma getrennt (z. B. "watermark-scan.pdf,form-registration.pdf"); leer = alle.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/New-SamplePdfs.ps1

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/New-SamplePdfs.ps1 -OutDir C:\temp\pdfs -Only watermark-scan.pdf

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File samples/New-SamplePdfs.ps1 -Oversized -ClipboardImage
#>
param([string]$OutDir = $PSScriptRoot, [string]$Only = '', [switch]$Oversized, [switch]$Hostile, [switch]$ClipboardImage)

$ErrorActionPreference = 'Stop'
$inv = [Globalization.CultureInfo]::InvariantCulture

# Which files to write (-Only); every generator call below asks first.
$onlyFiles = @($Only.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
function Test-Wanted([string]$name) { $onlyFiles.Count -eq 0 -or $onlyFiles -contains $name }

$words = ('lorem ipsum dolor sit amet consectetur adipiscing elit sed do eiusmod tempor incididunt ut labore et dolore ' +
          'magna aliqua enim ad minim veniam quis nostrud exercitation ullamco laboris nisi aliquip ex ea commodo ' +
          'consequat duis aute irure in reprehenderit voluptate velit esse cillum fugiat nulla pariatur').Split(' ')

function Get-Line([int]$seed, [int]$maxChars) {
    $rnd = [Random]::new($seed)
    $sb = [Text.StringBuilder]::new()
    while ($true) {
        $w = $words[$rnd.Next($words.Length)]
        if ($sb.Length + $w.Length + 1 -gt $maxChars) { break }
        if ($sb.Length -gt 0) { [void]$sb.Append(' ') }
        [void]$sb.Append($w)
    }
    $s = $sb.ToString()
    return $s.Substring(0, 1).ToUpperInvariant() + $s.Substring(1)
}

function Escape([string]$s) { $s.Replace('\', '\\').Replace('(', '\(').Replace(')', '\)') }

function F([double]$v) { $v.ToString('0.##', $inv) }

# ---------------------------------------------------------------- oversized files (decisions 107-110)

function Get-BigEndian([long]$v) {
    [byte[]]@((($v -shr 24) -band 255), (($v -shr 16) -band 255), (($v -shr 8) -band 255), ($v -band 255))
}

$crcTable = [long[]]::new(256)
for ($n = 0; $n -lt 256; $n++) {
    [long]$c = $n
    for ($k = 0; $k -lt 8; $k++) { if ($c -band 1) { $c = 3988292384 -bxor ($c -shr 1) } else { $c = $c -shr 1 } }
    $crcTable[$n] = $c
}

function Get-Crc32([byte[]]$bytes) {
    [long]$crc = 4294967295
    foreach ($b in $bytes) { $crc = $crcTable[($crc -bxor $b) -band 255] -bxor ($crc -shr 8) }
    return $crc -bxor 4294967295
}

function Write-PngChunk([IO.Stream]$s, [string]$type, [byte[]]$data) {
    $typeBytes = [Text.Encoding]::ASCII.GetBytes($type)
    $s.Write((Get-BigEndian $data.Length), 0, 4)
    $s.Write($typeBytes, 0, 4)
    $s.Write($data, 0, $data.Length)
    $s.Write((Get-BigEndian (Get-Crc32 ([byte[]]($typeBytes + $data)))), 0, 4)
}

# A black 1-bit grayscale PNG: every row is zeros, so the file stays small however many pixels it has.
function Write-HugePng([string]$path, [int]$width, [int]$height) {
    $rowBytes = 1 + [int][Math]::Ceiling($width / 8)
    $deflated = [IO.MemoryStream]::new()
    $deflate = [IO.Compression.DeflateStream]::new($deflated, [IO.Compression.CompressionMode]::Compress, $true)
    $row = [byte[]]::new($rowBytes)
    for ($y = 0; $y -lt $height; $y++) { $deflate.Write($row, 0, $rowBytes) }
    $deflate.Dispose()
    # zlib: header 78 9C, raw deflate, Adler-32 of the (all zero) data = (length mod 65521) * 65536 + 1
    $zlib = [IO.MemoryStream]::new()
    $zlib.WriteByte(0x78); $zlib.WriteByte(0x9C)
    $deflated.WriteTo($zlib)
    $adler = (([long]$rowBytes * $height) % 65521) * 65536 + 1
    $zlib.Write((Get-BigEndian $adler), 0, 4)
    $png = [IO.File]::Create($path)
    try {
        $png.Write([byte[]](0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A), 0, 8)
        Write-PngChunk $png 'IHDR' ([byte[]]((Get-BigEndian $width) + (Get-BigEndian $height) + [byte[]](1, 0, 0, 0, 0)))
        Write-PngChunk $png 'IDAT' $zlib.ToArray()
        Write-PngChunk $png 'IEND' ([byte[]]@())
    } finally { $png.Dispose() }
    Write-Host "$path ($width x $height Pixel)"
}

# A multi-page TIFF of black 1-bit pages (CCITT G4) through WPF (part of Windows).
function Write-BlackTiff([string]$path, [int]$frames, [int]$width, [int]$height) {
    Add-Type -AssemblyName PresentationCore, WindowsBase
    $stride = [int][Math]::Ceiling($width / 8)
    $page = [Windows.Media.Imaging.BitmapSource]::Create($width, $height, 300, 300, [Windows.Media.PixelFormats]::BlackWhite, $null, [byte[]]::new($stride * $height), $stride)
    $page.Freeze()
    $frame = [Windows.Media.Imaging.BitmapFrame]::Create($page)
    $encoder = [Windows.Media.Imaging.TiffBitmapEncoder]::new()
    $encoder.Compression = [Windows.Media.Imaging.TiffCompressOption]::Ccitt4
    for ($i = 0; $i -lt $frames; $i++) { $encoder.Frames.Add($frame) }
    $file = [IO.File]::Create($path)
    try { $encoder.Save($file) } finally { $file.Dispose() }
    Write-Host "$path ($frames Seiten, $width x $height Pixel)"
}

# One page plus an unused stream of zeros: large on disk, cheap to parse.
function Write-LargePdf([string]$path, [long]$padding) {
    $gross = 'BT /F1 24 Tf 72 720 Td (Gross) Tj ET'
    $head = [Text.StringBuilder]::new("%PDF-1.4`n")
    $objects = @('<< /Type /Catalog /Pages 2 0 R >>', '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
        '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
        '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>', "<< /Length $($gross.Length) >>`nstream`n$gross`nendstream")
    $offsets = [Collections.Generic.List[long]]::new()
    for ($i = 0; $i -lt $objects.Count; $i++) {
        $offsets.Add($head.Length)
        [void]$head.Append("$($i + 1) 0 obj`n$($objects[$i])`nendobj`n")
    }
    $offsets.Add($head.Length)
    [void]$head.Append("6 0 obj`n<< /Length $padding >>`nstream`n")
    $file = [IO.File]::Create($path)
    try {
        $bytes = [Text.Encoding]::ASCII.GetBytes($head.ToString())
        $file.Write($bytes, 0, $bytes.Length)
        $zeros = [byte[]]::new(1MB)
        for ($left = $padding; $left -gt 0; $left -= $zeros.Length) { $file.Write($zeros, 0, [int][Math]::Min($zeros.Length, $left)) }
        $tail = [Text.StringBuilder]::new("`nendstream`nendobj`n")
        $xref = $file.Position + $tail.Length
        [void]$tail.Append("xref`n0 7`n0000000000 65535 f `n")
        foreach ($o in $offsets) { [void]$tail.Append(('{0:D10} 00000 n ' -f $o) + "`n") }
        [void]$tail.Append("trailer`n<< /Size 7 /Root 1 0 R >>`nstartxref`n$xref`n%%EOF`n")
        $bytes = [Text.Encoding]::ASCII.GetBytes($tail.ToString())
        $file.Write($bytes, 0, $bytes.Length)
    } finally { $file.Dispose() }
    Write-Host "$path ($([Math]::Round((Get-Item $path).Length / 1MB)) MB)"
}

function New-TextPage([int]$n, [double]$w, [double]$h, [int]$columns = 1) {
    $c = [Text.StringBuilder]::new()
    # Header bar and frame
    [void]$c.AppendLine('0.20 0.35 0.65 rg')
    [void]$c.AppendLine("36 $(F ($h - 70)) $(F ($w - 72)) 34 re f")
    [void]$c.AppendLine('0.85 0.88 0.95 rg')
    [void]$c.AppendLine("36 36 $(F ($w - 72)) 20 re f")
    [void]$c.AppendLine('BT /F1 18 Tf 1 1 1 rg')
    [void]$c.AppendLine("48 $(F ($h - 60)) Td ($(Escape "Seite $n - Testdokument")) Tj ET")
    [void]$c.AppendLine('0 0 0 rg')
    $colWidth = ($w - 72 - (($columns - 1) * 24)) / $columns
    $maxChars = [int]($colWidth / 5.6)
    $lineCount = [int](($h - 150) / 14)
    for ($col = 0; $col -lt $columns; $col++) {
        $x = 36 + ($col * ($colWidth + 24))
        [void]$c.AppendLine("BT /F1 10 Tf 14 TL $(F $x) $(F ($h - 100)) Td")
        for ($i = 0; $i -lt $lineCount; $i++) {
            $line = Get-Line ($n * 1000 + $col * 100 + $i) $maxChars
            if ($i % 9 -eq 8) { $line = $line.Substring(0, [Math]::Min($line.Length, 20)) + ' Silben-' }
            [void]$c.AppendLine("($(Escape $line)) '")
        }
        [void]$c.AppendLine('ET')
    }
    [void]$c.AppendLine("BT /F1 8 Tf 0.3 0.3 0.3 rg 44 42 Td ($(Escape "Fusszeile Seite $n")) Tj ET")
    return $c.ToString()
}

function New-GraphicsPage([int]$n, [double]$w, [double]$h) {
    $c = [Text.StringBuilder]::new()
    $rnd = [Random]::new($n)
    for ($i = 0; $i -lt 40; $i++) {
        [void]$c.AppendLine("$(F ($rnd.NextDouble())) $(F ($rnd.NextDouble())) $(F ($rnd.NextDouble())) rg")
        [void]$c.AppendLine("$(F ($rnd.Next(20, [int]$w - 120))) $(F ($rnd.Next(20, [int]$h - 120))) $(F ($rnd.Next(20, 100))) $(F ($rnd.Next(20, 100))) re f")
    }
    return $c.ToString()
}

function Write-Pdf([string]$path, $pages) {
    # $pages: array of @{ W; H; Rotate; Content; CropBox }
    $objects = [Collections.Generic.List[string]]::new()
    $objects.Add('<< /Type /Catalog /Pages 2 0 R >>')
    $objects.Add('PAGES')
    $objects.Add('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>')
    $objects.Add('<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>')
    $objects.Add('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>')
    $kids = [Collections.Generic.List[string]]::new()
    foreach ($p in $pages) {
        $pageObj = $objects.Count + 1
        $contentObj = $pageObj + 1
        $kids.Add("$pageObj 0 R")
        $extra = ''
        if ($p.Rotate) { $extra += " /Rotate $($p.Rotate)" }
        if ($p.CropBox) { $extra += " /CropBox [$($p.CropBox)]" }
        $objects.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 $(F $p.W) $(F $p.H)]$extra /Resources << /Font << /F1 3 0 R /F2 4 0 R /F3 5 0 R >> >> /Contents $contentObj 0 R >>")
        $len = [Text.Encoding]::ASCII.GetByteCount($p.Content)
        $objects.Add("<< /Length $len >>`nstream`n$($p.Content)`nendstream")
    }
    $objects[1] = "<< /Type /Pages /Kids [$($kids -join ' ')] /Count $($kids.Count) >>"
    Write-Objects $path $objects
    Write-Host "$path ($($pages.Count) Seiten)"
}

# The objects 1, 2, ... with a classic cross-reference table; object 1 is the catalog unless the trailer says otherwise.
function Write-Objects([string]$path, $objects, [string]$trailer = "/Root 1 0 R") {
    $sb = [Text.StringBuilder]::new()
    [void]$sb.Append("%PDF-1.4`n")
    $offsets = [Collections.Generic.List[int]]::new()
    for ($i = 0; $i -lt $objects.Count; $i++) {
        $offsets.Add($sb.Length) # content is pure ASCII: characters == bytes
        [void]$sb.Append("$($i + 1) 0 obj`n$($objects[$i])`nendobj`n")
    }
    $xref = $sb.Length
    [void]$sb.Append("xref`n0 $($objects.Count + 1)`n0000000000 65535 f `n")
    foreach ($o in $offsets) { [void]$sb.Append(('{0:D10} 00000 n ' -f $o) + "`n") }
    [void]$sb.Append("trailer`n<< /Size $($objects.Count + 1) $trailer >>`nstartxref`n$xref`n%%EOF`n")
    [IO.File]::WriteAllBytes($path, [Text.Encoding]::ASCII.GetBytes($sb.ToString()))
}

if ($Hostile) {
    $dir = Join-Path $OutDir 'hostile'
    New-Item -ItemType Directory -Force $dir | Out-Null
    $text = "BT /F1 24 Tf 72 700 Td (Hostile page) Tj ET"
    $catalog = '<< /Type /Catalog /Pages 2 0 R >>'
    $font = '/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>'
    function Get-Stream([string]$data, [string]$extra = '') { "<< /Length $($data.Length) $extra >>`nstream`n$data`nendstream" }
    function Get-Page([string]$contents, [string]$box = '0 0 595 842', [string]$resources = $font) { "<< /Type /Page /Parent 2 0 R /MediaBox [$box] /Resources << $resources >> /Contents $contents >>" }

    Write-Pdf (Join-Path $dir 'truncated.pdf') @(1..20 | ForEach-Object { @{ W = 595; H = 842; Content = $text } })
    $bytes = [IO.File]::ReadAllBytes((Join-Path $dir 'truncated.pdf'))
    [IO.File]::WriteAllBytes((Join-Path $dir 'truncated.pdf'), $bytes[0..([int]($bytes.Length * 0.6))])

    Write-Objects (Join-Path $dir 'cyclic-pages.pdf') @($catalog, '<< /Type /Pages /Kids [3 0 R 2 0 R 5 0 R] /Count 3 /Parent 5 0 R >>', (Get-Page '4 0 R'), (Get-Stream $text), '<< /Type /Pages /Kids [2 0 R 3 0 R] /Count 2 /Parent 2 0 R >>')
    Write-Objects (Join-Path $dir 'cyclic-form.pdf') @($catalog, '<< /Type /Pages /Kids [3 0 R] /Count 1 >>', (Get-Page '4 0 R' '0 0 595 842' '/XObject << /X 5 0 R >>'), (Get-Stream '/X Do'),
        (Get-Stream '/X Do /X Do' '/Type /XObject /Subtype /Form /BBox [0 0 595 842] /Resources << /XObject << /X 5 0 R >> >>'))
    Write-Objects (Join-Path $dir 'false-count.pdf') @($catalog, '<< /Type /Pages /Kids [3 0 R] /Count 2000000000 >>', (Get-Page '4 0 R'), (Get-Stream $text))
    Write-Pdf (Join-Path $dir 'huge-size.pdf') @(@{ W = 1000000000; H = 1000000000; Content = $text })
    Write-Objects (Join-Path $dir 'bad-streams.pdf') @($catalog, '<< /Type /Pages /Kids [3 0 R 5 0 R 7 0 R] /Count 3 >>',
        (Get-Page '4 0 R'), "<< /Length 999999999 >>`nstream`n$text`nendstream",
        (Get-Page '6 0 R'), (Get-Stream 'this is no deflate data at all' '/Filter /FlateDecode'),
        (Get-Page '8 0 R'), "<< /Length -5 /Filter [/ASCIIHexDecode /LZWDecode /DCTDecode] >>`nstream`n00FFzz>`nendstream")
    Write-Objects (Join-Path $dir 'bad-references.pdf') @($catalog, '<< /Type /Pages /Kids [3 0 R 99 0 R 1 0 R] /Count 3 >>',
        '<< /Type /Page /Parent 77 0 R /MediaBox 1 0 R /Resources 3 0 R /Contents [4 0 R 2 0 R 88 0 R] /Annots [1 0 R 3 0 R 99 0 R] >>', (Get-Stream $text))
    Write-Objects (Join-Path $dir 'deep-nesting.pdf') @($catalog, '<< /Type /Pages /Kids [3 0 R] /Count 1 >>', (Get-Page '4 0 R'), (Get-Stream (('[' * 100000) + $text)), (('[' * 100000) + (']' * 100000)))
    Write-Host "$dir (8 Dateien)"
}

if ($Oversized) {
    $dir = Join-Path $OutDir 'oversized'
    New-Item -ItemType Directory -Force $dir | Out-Null
    Write-HugePng (Join-Path $dir 'huge-pixels.png') 30000 30000
    Write-BlackTiff (Join-Path $dir 'many-pages.tif') 501 16 16
    Write-BlackTiff (Join-Path $dir 'scans.tif') 30 3000 3000
    $text = 'BT /F1 24 Tf 72 72 Td (Oversized page) Tj ET'
    Write-Pdf (Join-Path $dir 'huge-mediabox.pdf') @(@{ W = 1000000000; H = 1000000000; Content = $text })
    Write-Pdf (Join-Path $dir 'large-mediabox.pdf') @(@{ W = 20000; H = 30000; Content = $text })
    Write-Pdf (Join-Path $dir 'many-pages.pdf') @(1..100001 | ForEach-Object { @{ W = 595; H = 842; Content = $text } })
    Write-LargePdf (Join-Path $dir 'large-file.pdf') (600MB)
}

if ($ClipboardImage) {
    $png = Join-Path (Join-Path $OutDir 'oversized') 'huge-pixels.png'
    if (-not (Test-Path $png)) { throw "$png fehlt: zuerst mit -Oversized erzeugen." }
    Add-Type -AssemblyName System.Windows.Forms
    $data = [Windows.Forms.DataObject]::new()
    $data.SetData('PNG', [IO.MemoryStream]::new([IO.File]::ReadAllBytes($png)))
    [Windows.Forms.Clipboard]::SetDataObject($data, $true)
    Write-Host "Zwischenablage: $png im Format PNG"
}

if ($Oversized -or $Hostile -or $ClipboardImage) { return }

$a4 = @(595, 842); $letter = @(612, 792)

if (Test-Wanted 'sample-500.pdf') {
    $big = for ($n = 1; $n -le 500; $n++) {
        if ($n % 7 -eq 0) { $w = $a4[1]; $h = $a4[0] }
        elseif ($n % 11 -eq 0) { $w = $letter[0]; $h = $letter[1] }
        else { $w = $a4[0]; $h = $a4[1] }
        $columns = if ($n % 5 -eq 0) { 2 } else { 1 }
        $content = if ($n % 50 -eq 25) { New-GraphicsPage $n $w $h } else { New-TextPage $n $w $h $columns }
        @{ W = $w; H = $h; Content = $content }
    }
    Write-Pdf (Join-Path $OutDir 'sample-500.pdf') $big
}

if (Test-Wanted 'rotated.pdf') {
    $rot = @(
        @{ W = 595; H = 842; Rotate = 0; Content = (New-TextPage 1 595 842) },
        @{ W = 595; H = 842; Rotate = 90; Content = (New-TextPage 2 595 842) },
        @{ W = 595; H = 842; Rotate = 180; Content = (New-TextPage 3 595 842) },
        @{ W = 595; H = 842; Rotate = 270; Content = (New-TextPage 4 595 842) },
        @{ W = 595; H = 842; CropBox = '100 200 495 742'; Content = (New-TextPage 5 595 842) },
        @{ W = 595; H = 842; Rotate = 90; CropBox = '100 200 495 742'; Content = (New-TextPage 6 595 842) }
    )
    Write-Pdf (Join-Path $OutDir 'rotated.pdf') $rot
}

function New-WatermarkPage([int]$n, [double]$w, [double]$h) {
    $c = [Text.StringBuilder]::new()
    $lineCount = [int](($h - 150) / 14)
    for ($i = 0; $i -lt $lineCount; $i++) {
        $y = $h - 90 - ($i * 14)
        $line = Get-Line ($n * 1000 + $i) 95
        # Line 21 uses Courier (F2, monospaced: 6 pt per character at 10 pt), see the pseudo-bold copy below.
        $font = if ($i -eq 20) { 'F2' } else { 'F1' }
        if ($i -eq 20) { $line = $line.Substring(0, [Math]::Min($line.Length, 80)) }
        [void]$c.AppendLine("BT /$font 10 Tf 0 g 1 0 0 1 56 $(F $y) Tm ($(Escape $line)) Tj ET")
        if ($i -eq 12) {
            # Watermark in the middle of the content stream: large, light gray, rotated by 45 degrees.
            [void]$c.AppendLine("BT /F1 110 Tf 0.78 g 0.7071 0.7071 -0.7071 0.7071 110 170 Tm (VERTRAULICH) Tj ET")
        }
        if ($i -eq 22) {
            # Pseudo-bold: line 21 drawn a second time, character by character with a 0.35 pt offset, two lines later.
            # (PDFium itself drops a repetition only when it is the same text object at nearly the same position.)
            $boldY = $h - 90 - (20 * 14)
            $bold = Get-Line ($n * 1000 + 20) 95
            $bold = $bold.Substring(0, [Math]::Min($bold.Length, 80))
            for ($k = 0; $k -lt $bold.Length; $k++) {
                [void]$c.AppendLine("BT /F2 10 Tf 0 g 1 0 0 1 $(F (56.35 + 6 * $k)) $(F $boldY) Tm ($(Escape $bold.Substring($k, 1))) Tj ET")
            }
        }
    }
    # Margin text along the right edge, reading bottom to top (rotated by 90 degrees).
    [void]$c.AppendLine("BT /F1 8 Tf 0.45 g 0 1 -1 0 $(F ($w - 18)) 120 Tm ($(Escape "Kopie fuer Max Mustermann - Seite $n - nur zur internen Verwendung")) Tj ET")
    return $c.ToString()
}

if (Test-Wanted 'watermark.pdf') {
    $wm = for ($n = 1; $n -le 3; $n++) { @{ W = 595; H = 842; Content = (New-WatermarkPage $n 595 842) } }
    Write-Pdf (Join-Path $OutDir 'watermark.pdf') $wm
}

if (Test-Wanted 'notext.pdf') {
    $scan = for ($n = 1; $n -le 3; $n++) { @{ W = 595; H = 842; Content = (New-GraphicsPage $n 595 842) } }
    Write-Pdf (Join-Path $OutDir 'notext.pdf') $scan
}

# ---------------------------------------------------------------- textbook-like file for search timing (decision 68)
# Non-ASCII letters are built from code points and written as octal escapes (WinAnsi = Latin-1 for these letters), so
# this script and the PDF stay ASCII.

# PowerShell variable names ignore case: small letters are $lae/$loe/$lue, capitals $cae/$coe/$cue.
$lae = [char]0xE4; $loe = [char]0xF6; $lue = [char]0xFC; $cae = [char]0xC4; $coe = [char]0xD6; $cue = [char]0xDC; $sz = [char]0xDF

# Helvetica advance widths (AFM, 1/1000 em) for ASCII 32..126; Latin-1 letters below.
$helvWidths = @(278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556,
    556, 556, 556, 556, 278, 278, 584, 584, 584, 556, 1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722,
    778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, 333, 556, 556, 500, 556, 556, 278, 556,
    556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584)

function Get-HelvWidth([string]$s, [double]$size) {
    $sum = 0
    foreach ($ch in $s.ToCharArray()) {
        $code = [int]$ch
        if ($code -ge 32 -and $code -le 126) { $sum += $helvWidths[$code - 32] }
        elseif ($ch -eq $sz) { $sum += 611 }
        elseif ($ch -eq $coe) { $sum += 778 }
        elseif ($ch -eq $cue) { $sum += 722 }
        elseif ($ch -eq $cae) { $sum += 667 }
        else { $sum += 556 }
    }
    return $sum * $size / 1000
}

# PDF string literal: escapes, and every non-ASCII character as an octal escape (WinAnsi).
function EscapePdf([string]$s) {
    $sb = [Text.StringBuilder]::new()
    foreach ($ch in $s.ToCharArray()) {
        $code = [int]$ch
        if ($ch -eq '\' -or $ch -eq '(' -or $ch -eq ')') { [void]$sb.Append('\').Append($ch) }
        elseif ($code -gt 126) { [void]$sb.Append('\' + [Convert]::ToString($code, 8)) }
        else { [void]$sb.Append($ch) }
    }
    return $sb.ToString()
}

$bookWords = @(
    'die', 'der', 'das', 'und', 'oder', 'mit', 'auf', 'nach', 'von', 'zur', 'bei', 'ist', 'wird', 'werden', 'kann', 'nicht',
    'eine', 'einer', 'dem', 'den', 'sich', 'auch', 'als', 'wenn', 'dass', 'sind', 'durch', 'zwischen', 'innerhalb',
    "Gr${loe}${sz}e", "Ma${sz}stab", "Stra${sz}e", "${cue}bung", "Pr${lue}fung", "L${loe}sung", "Fu${sz}note", "gem${lae}${sz}",
    "${cae}quivalenz", "${coe}lf${loe}rderung", "Schl${lue}ssel", "Bed${lue}rfnis", "Grunds${lae}tze", "Verh${lae}ltnis",
    "Gesch${lae}ftsf${lue}hrung", "Bev${loe}lkerung", "M${loe}glichkeit", "Begr${lue}ndung", "Ausf${lue}hrungen", "gro${sz}en",
    "w${lae}hrend", "f${lue}r", "${lue}ber", "m${lue}ssen", "k${loe}nnen", "h${lae}ufig", "Zust${lae}ndigkeit", "Gew${lae}hrleistung",
    "Anspr${lue}che", "Erkl${lae}rung", "Ma${sz}nahme", "absch${lae}tzen", "Au${sz}enwirkung", "Schlie${sz}lich",
    'Verwaltungsrecht', 'Rechtsprechung', 'Voraussetzungen', 'Wirtschaftlichkeit', 'Entscheidung', 'Verfahren',
    'Abgrenzung', 'Tatbestand', 'Rechtsfolge', 'Auslegung', 'Systematik', 'Grundlagen', 'Beispiel', 'Ergebnis',
    'Vertragsfreiheit', 'Schadensersatz', 'Verbraucherschutz', 'Unternehmen', 'Gesellschaft', 'Haftung', 'Anwendung',
    'Kapitalmarkt', 'Bilanzierung', 'Untersuchung', 'Darstellung', 'Zusammenhang', 'Wahrscheinlichkeit', 'Vorschrift',
    'Literatur', 'Methode', 'Theorie', 'Praxis', 'Modell', 'Kosten', 'Nutzen', 'Markt', 'Preis', 'Wert', 'Zeit', 'Recht')

$bookTitles = @("Grundlagen der Pr${lue}fung", 'Verwaltungsrecht im Wandel', "Ma${sz}nahmen und Rechtsfolgen",
    "Wirtschaftlichkeit und Gr${loe}${sz}e", "Haftung f${lue}r Sch${lae}den", 'Methoden der Auslegung',
    "${cue}bungsf${lae}lle mit L${loe}sungen", "Kapitalmarkt und Bilanzierung", "Verbraucherschutz in der Praxis")

function Get-BookSentence($rnd) {
    $count = $rnd.Next(7, 19)
    $sb = [Text.StringBuilder]::new()
    for ($i = 0; $i -lt $count; $i++) {
        $w = $bookWords[$rnd.Next($bookWords.Length)]
        if ($i -eq 0) { $w = $w.Substring(0, 1).ToUpperInvariant() + $w.Substring(1) }
        if ($sb.Length -gt 0) { [void]$sb.Append(' ') }
        [void]$sb.Append($w)
        if ($i -lt $count - 1 -and $rnd.Next(9) -eq 0) { [void]$sb.Append(',') }
    }
    [void]$sb.Append('.')
    return $sb.ToString()
}

# Breaks words into lines of at most $width points; long words that do not fit are hyphenated (prefix + '-').
# Returns lines as @{ Words; Last } where Words are the words of the line (a footnote marker is a word '^n').
function Split-BookLines([string[]]$tokens, [double]$width, [double]$size) {
    $lines = [Collections.Generic.List[object]]::new()
    $current = [Collections.Generic.List[string]]::new()
    $space = Get-HelvWidth ' ' $size
    $used = 0.0
    $queue = [Collections.Generic.Queue[string]]::new([string[]]$tokens)
    while ($queue.Count -gt 0) {
        $w = $queue.Dequeue()
        $ww = Get-BookTokenWidth $w $size
        $need = if ($current.Count -gt 0 -and -not $w.StartsWith('^')) { $space + $ww } else { $ww }
        if ($used + $need -le $width -or $current.Count -eq 0) {
            $current.Add($w); $used += $need
            continue
        }
        # Hyphenate: the longest prefix (at least 3 letters, rest at least 3) that fits with its hyphen, cut where a
        # syllable may end (Test-BookCut).
        $hyphenated = $false
        if (-not $w.StartsWith('^') -and $w.Length -ge 7) {
            for ($cut = $w.Length - 3; $cut -ge 3; $cut--) {
                if (-not (Test-BookCut $w $cut)) { continue }
                $prefix = $w.Substring(0, $cut) + '-'
                if ($used + $space + (Get-HelvWidth $prefix $size) -le $width) {
                    $current.Add($prefix)
                    $rest = [Collections.Generic.List[string]]::new()
                    $rest.Add($w.Substring($cut)); $rest.AddRange($queue)
                    $queue = [Collections.Generic.Queue[string]]::new($rest)
                    $hyphenated = $true
                    break
                }
            }
        }
        if (-not $hyphenated) { $queue = [Collections.Generic.Queue[string]]::new([string[]](@($w) + $queue.ToArray())) }
        $lines.Add(@{ Words = $current.ToArray(); Last = $false })
        $current = [Collections.Generic.List[string]]::new(); $used = 0.0
    }
    if ($current.Count -gt 0) { $lines.Add(@{ Words = $current.ToArray(); Last = $true }) }
    return , $lines
}

# A rough syllable rule: vowel | consonant + vowel ("Ma-schi-ne"), or between two consonants ("Wahr-schein"), never
# before c or h ("sch", "ch" stay together) and never at punctuation.
function Test-BookCut([string]$w, [int]$cut) {
    $vowels = "aeiouy$lae$loe$lue"
    $prev = [char]::ToLowerInvariant($w[$cut - 1]); $next = [char]::ToLowerInvariant($w[$cut]); $after = [char]::ToLowerInvariant($w[$cut + 1])
    if (-not [char]::IsLetter($prev) -or -not [char]::IsLetter($next) -or -not [char]::IsLetter($after)) { return $false }
    if ($next -eq 'c' -or $next -eq 'h') { return $false }
    $prevVowel = $vowels.Contains($prev); $nextVowel = $vowels.Contains($next)
    if ($prevVowel -and -not $nextVowel -and $vowels.Contains($after)) { return $true }
    return -not $prevVowel -and -not $nextVowel
}

function Get-BookTokenWidth([string]$w, [double]$size) {
    if ($w.StartsWith('^')) { return Get-HelvWidth $w.Substring(1) ($size * 0.6) }
    return Get-HelvWidth $w $size
}

# One justified line (Tw stretches the spaces), footnote markers raised in a smaller size.
function Write-BookLine($c, $line, [double]$x, [double]$y, [double]$width, [double]$size) {
    $natural = 0.0; $spaces = 0
    for ($i = 0; $i -lt $line.Words.Length; $i++) {
        $w = $line.Words[$i]
        $natural += Get-BookTokenWidth $w $size
        if ($i -gt 0 -and -not $w.StartsWith('^')) { $natural += Get-HelvWidth ' ' $size; $spaces++ }
    }
    $tw = if (-not $line.Last -and $spaces -gt 0) { [Math]::Min(4, ($width - $natural) / $spaces) } else { 0 }
    [void]$c.Append("BT /F1 $(F $size) Tf $(F $tw) Tw 1 0 0 1 $(F $x) $(F $y) Tm (")
    for ($i = 0; $i -lt $line.Words.Length; $i++) {
        $w = $line.Words[$i]
        if ($w.StartsWith('^')) {
            [void]$c.Append(") Tj /F1 $(F ($size * 0.6)) Tf $(F ($size * 0.35)) Ts ($(EscapePdf $w.Substring(1))) Tj /F1 $(F $size) Tf 0 Ts (")
            continue
        }
        if ($i -gt 0) { [void]$c.Append(' ') }
        [void]$c.Append((EscapePdf $w))
    }
    [void]$c.AppendLine(') Tj ET')
}

function New-TextbookPage([int]$n) {
    $w = 595; $h = 842; $margin = 62; $gap = 20; $size = 10; $leading = 15
    $colWidth = ($w - 2 * $margin - $gap) / 2
    $rnd = [Random]::new(4711 + $n)
    $chapter = [int][Math]::Floor(($n - 1) / 25) + 1
    $title = $bookTitles[($chapter - 1) % $bookTitles.Length]
    $c = [Text.StringBuilder]::new()

    # Running head with page number and a rule.
    [void]$c.AppendLine("BT /F1 8 Tf 0.35 g 1 0 0 1 $margin 806 Tm ($(EscapePdf "Kapitel $chapter - $title")) Tj ET")
    [void]$c.AppendLine("BT /F1 8 Tf 0.35 g 1 0 0 1 $(F ($w - $margin - (Get-HelvWidth "$n" 8))) 806 Tm ($n) Tj ET")
    [void]$c.AppendLine("0.5 w 0.6 G $margin 800 m $(F ($w - $margin)) 800 l S 0 g")

    $top = 780
    if (($n - 1) % 25 -eq 0) {
        [void]$c.AppendLine("BT /F3 20 Tf 1 0 0 1 $margin 752 Tm (Kapitel $chapter) Tj ET")
        [void]$c.AppendLine("BT /F3 16 Tf 1 0 0 1 $margin 728 Tm ($(EscapePdf $title)) Tj ET")
        $top = 700
    }

    # Footnotes (full width, small type) and their markers in the text.
    $notes = [Collections.Generic.List[string]]::new()
    $noteCount = $rnd.Next(1, 4)
    for ($i = 1; $i -le $noteCount; $i++) {
        $notes.Add("Vgl. M${lue}ller, $(Get-BookSentence $rnd) S. $($rnd.Next(10, 900)) f.")
    }
    $noteSize = 7.5; $noteLeading = 9
    $noteLines = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt $notes.Count; $i++) {
        $parts = Split-BookLines (@("$($n * 10 + $i + 1)") + $notes[$i].Split(' ')) ($w - 2 * $margin) $noteSize
        foreach ($l in $parts) { $noteLines.Add($l) }
    }
    $bottom = 60 + $noteLines.Count * $noteLeading + 10
    $ny = 60 + ($noteLines.Count - 1) * $noteLeading
    [void]$c.AppendLine("0.5 w 0 G $margin $(F ($bottom - 4)) m $(F ($margin + 120)) $(F ($bottom - 4)) l S")
    foreach ($l in $noteLines) { Write-BookLine $c $l $margin $ny ($w - 2 * $margin) $noteSize; $ny -= $noteLeading }

    # Body: paragraphs and section headings flowing through both columns.
    $marker = 0
    $section = 0
    for ($col = 0; $col -lt 2; $col++) {
        $x = $margin + $col * ($colWidth + $gap)
        $y = $top
        while ($y - $leading -ge $bottom) {
            if ($rnd.Next(6) -eq 0 -and $y - 3 * $leading -ge $bottom) {
                $section++
                $y -= 4
                [void]$c.AppendLine("BT /F3 10.5 Tf 1 0 0 1 $(F $x) $(F $y) Tm ($(EscapePdf "$chapter.$($n % 25).$section $($bookWords[$rnd.Next(29, $bookWords.Length)])")) Tj ET")
                $y -= $leading + 3
            }
            $tokens = [Collections.Generic.List[string]]::new()
            $sentences = $rnd.Next(2, 6)
            for ($s = 0; $s -lt $sentences; $s++) {
                $tokens.AddRange([string[]](Get-BookSentence $rnd).Split(' '))
                if ($marker -lt $noteCount -and $rnd.Next(3) -eq 0) { $marker++; $tokens.Add("^$($n * 10 + $marker)") }
            }
            $lines = Split-BookLines $tokens.ToArray() ($colWidth - 10) $size
            $first = $true
            foreach ($l in $lines) {
                if ($y - $leading -lt $bottom) { break }
                $indent = if ($first) { 10 } else { 0 }
                Write-BookLine $c $l ($x + $indent) $y ($colWidth - $indent) $size
                $y -= $leading; $first = $false
            }
        }
    }
    return $c.ToString()
}

if (Test-Wanted 'search-large-synthetic.pdf') {
    $book = for ($n = 1; $n -le 450; $n++) { @{ W = 595; H = 842; Content = (New-TextbookPage $n) } }
    Write-Pdf (Join-Path $OutDir 'search-large-synthetic.pdf') $book
}

if (Test-Wanted 'broken.pdf') {
    [IO.File]::WriteAllBytes((Join-Path $OutDir 'broken.pdf'), [Text.Encoding]::ASCII.GetBytes("%PDF-1.4`n1 0 obj << /Type /Catalog garbage"))
    Write-Host (Join-Path $OutDir 'broken.pdf')
}


# ---------------------------------------------------------------- forms (AcroForm with appearance streams)
# Same forms as tests/PdfViewer.IntegrationTests/FormPdf.cs. Non-ASCII labels use octal escapes (PDFDocEncoding,
# WinAnsi in content streams), so the files stay ASCII.

class PdfObjects {
    [Collections.Generic.List[string]]$Items = [Collections.Generic.List[string]]::new()
    [int] Reserve() { $this.Items.Add('null'); return $this.Items.Count }
    [int] Add([string]$dict) { $this.Items.Add($dict); return $this.Items.Count }
    [void] Set([int]$id, [string]$dict) { $this.Items[$id - 1] = $dict }
    [int] AddStream([string]$content, [string]$dict) {
        return $this.Add("<< $dict /Length $($content.Length) >>`nstream`n$content`nendstream")
    }
    [void] Write([string]$path, [int]$catalog) {
        $sb = [Text.StringBuilder]::new()
        [void]$sb.Append("%PDF-1.7`n")
        $offsets = [Collections.Generic.List[int]]::new()
        for ($i = 0; $i -lt $this.Items.Count; $i++) {
            $offsets.Add($sb.Length)
            [void]$sb.Append("$($i + 1) 0 obj`n$($this.Items[$i])`nendobj`n")
        }
        $xref = $sb.Length
        [void]$sb.Append("xref`n0 $($this.Items.Count + 1)`n0000000000 65535 f `n")
        foreach ($o in $offsets) { [void]$sb.Append(('{0:D10} 00000 n ' -f $o) + "`n") }
        [void]$sb.Append("trailer`n<< /Size $($this.Items.Count + 1) /Root $catalog 0 R >>`nstartxref`n$xref`n%%EOF`n")
        [IO.File]::WriteAllBytes($path, [Text.Encoding]::ASCII.GetBytes($sb.ToString()))
        Write-Host $path
    }
}

function Rect([double[]]$r) { "[$(F $r[0]) $(F $r[1]) $(F $r[2]) $(F $r[3])]" }
function Box-Ap([double]$w, [double]$h) { "1 g 0 0 $(F $w) $(F $h) re f 0.5 G 1 w 0.5 0.5 $(F ($w - 1)) $(F ($h - 1)) re S" }
function Field-Ap([double]$w, [double]$h, [string]$value) {
    $text = if ($value) { "BT /Helv 10 Tf 0 g 2 $(F (($h - 7) / 2)) Td ($value) Tj ET " } else { '' }
    "$(Box-Ap $w $h) /Tx BMC q $($text)Q EMC"
}
function Refs($ids) { ($ids | ForEach-Object { "$_ 0 R" }) -join ' ' }

function Write-FormPdf([string]$path) {
    $b = [PdfObjects]::new()
    $helv = $b.Add('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>')
    $zadb = $b.Add('<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>')
    $dr = "<< /Font << /Helv $helv 0 R /ZaDb $zadb 0 R >> >>"
    $page1 = $b.Reserve(); $page2 = $b.Reserve(); $pages = $b.Reserve()
    $fields = [Collections.Generic.List[int]]::new()
    $annots1 = [Collections.Generic.List[int]]::new()
    $annots2 = [Collections.Generic.List[int]]::new()

    $addText = {
        param([string]$name, [double[]]$r, [int]$flags, [string]$extra = '', [string]$value = '', [int]$page = 1)
        $p = if ($page -eq 1) { $page1 } else { $page2 }
        $w = $r[2] - $r[0]; $h = $r[3] - $r[1]
        $ap = $b.AddStream((Field-Ap $w $h $value), "/Type /XObject /Subtype /Form /BBox [0 0 $(F $w) $(F $h)] /Resources $dr")
        $mk = if ($extra -like '*/MK*') { '' } else { '/MK << /BC [0.5 0.5 0.5] /BG [1 1 1] >>' }
        $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Tx /T ($name) /Ff $flags /Rect $(Rect $r) /P $p 0 R /F 4 /DA (/Helv 0 Tf 0 g) /V ($value) /DV ($value) $mk /AP << /N $ap 0 R >> $extra >>")
        $fields.Add($id)
        if ($page -eq 1) { $annots1.Add($id) } else { $annots2.Add($id) }
    }

    & $addText 'name' @(160, 760, 420, 780) 0
    & $addText 'notes' @(160, 680, 420, 750) 4096
    & $addText 'zip' @(160, 650, 260, 670) (1 -shl 24) '/MaxLen 5'
    & $addText 'code' @(160, 620, 260, 640) 0 '/MaxLen 4'
    & $addText 'secret' @(160, 590, 420, 610) (1 -shl 13)
    & $addText 'fixed' @(160, 560, 420, 580) 1 '' 'fest'

    # Checkbox (export value "Ja")
    $on = $b.AddStream("$(Box-Ap 14 14) q BT 0 g /ZaDb 10 Tf 2.5 3 Td (4) Tj ET Q", "/Type /XObject /Subtype /Form /BBox [0 0 14 14] /Resources $dr")
    $off = $b.AddStream((Box-Ap 14 14), '/Type /XObject /Subtype /Form /BBox [0 0 14 14]')
    $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Btn /T (agree) /Ff 0 /Rect [160 530 174 544] /P $page1 0 R /F 4 /DA (/ZaDb 0 Tf 0 g) /V /Off /DV /Off /AS /Off /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] /CA (4) >> /AP << /N << /Ja $on 0 R /Off $off 0 R >> >> >>")
    $fields.Add($id); $annots1.Add($id)

    $addRadio = {
        param([string]$name, [int]$flags, [double]$y, [string[]]$states)
        $parent = $b.Reserve()
        $kids = @()
        for ($i = 0; $i -lt $states.Count; $i++) {
            $x = 160 + $i * 60
            $on = $b.AddStream("$(Box-Ap 14 14) q BT 0 g /ZaDb 10 Tf 2.5 3 Td (l) Tj ET Q", "/Type /XObject /Subtype /Form /BBox [0 0 14 14] /Resources $dr")
            $off = $b.AddStream((Box-Ap 14 14), '/Type /XObject /Subtype /Form /BBox [0 0 14 14]')
            $kid = $b.Add("<< /Type /Annot /Subtype /Widget /Parent $parent 0 R /Rect $(Rect @($x, $y, ($x + 14), ($y + 14))) /P $page1 0 R /F 4 /AS /Off /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] /CA (l) >> /AP << /N << /$($states[$i]) $on 0 R /Off $off 0 R >> >> >>")
            $kids += $kid
            $annots1.Add($kid)
        }
        $b.Set($parent, "<< /FT /Btn /T ($name) /Ff $flags /V /Off /DV /Off /DA (/ZaDb 0 Tf 0 g) /Kids [$(Refs $kids)] >>")
        $fields.Add($parent)
    }

    & $addRadio 'color' ((1 -shl 15) -bor (1 -shl 14)) 500 @('rot', 'gruen', 'blau')
    & $addRadio 'size' (1 -shl 15) 470 @('S', 'M', 'L')

    $addChoice = {
        param([string]$name, [double[]]$r, [int]$flags, [string]$options, [string]$value)
        $w = $r[2] - $r[0]; $h = $r[3] - $r[1]
        $ap = $b.AddStream((Field-Ap $w $h $value), "/Type /XObject /Subtype /Form /BBox [0 0 $(F $w) $(F $h)] /Resources $dr")
        $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Ch /T ($name) /Ff $flags /Opt [$options] /Rect $(Rect $r) /P $page1 0 R /F 4 /DA (/Helv 0 Tf 0 g) /V ($value) /DV ($value) /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] >> /AP << /N $ap 0 R >> >>")
        $fields.Add($id); $annots1.Add($id)
    }

    & $addChoice 'country' @(160, 440, 420, 460) (1 -shl 17) '(Deutschland) (\326sterreich) (Schweiz)' 'Deutschland'
    & $addChoice 'city' @(160, 410, 420, 430) ((1 -shl 17) -bor (1 -shl 18)) '(Berlin) (Hamburg) (M\374nchen)' ''
    & $addChoice 'langs' @(160, 330, 420, 400) (1 -shl 21) '(Deutsch) (Englisch) (Franz\366sisch) (Spanisch) (Italienisch)' ''

    $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Sig /T (signature) /Rect [160 280 420 320] /P $page1 0 R /F 4 /MK << /BC [0.5 0.5 0.5] >> >>")
    $fields.Add($id); $annots1.Add($id)
    $ap = $b.AddStream('0.85 g 0 0 80 20 re f 0.3 G 0.5 0.5 79 19 re S BT 0 g /Helv 10 Tf 32 6 Td (OK) Tj ET', "/Type /XObject /Subtype /Form /BBox [0 0 80 20] /Resources $dr")
    $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Btn /T (ok) /Ff $(1 -shl 16) /Rect [160 250 240 270] /P $page1 0 R /F 4 /DA (/Helv 0 Tf 0 g) /MK << /BC [0.3 0.3 0.3] /BG [0.85 0.85 0.85] /CA (OK) >> /AP << /N $ap 0 R >> >>")
    $fields.Add($id); $annots1.Add($id)

    # Page 2 is displayed rotated by 90 degrees; the field is upright on screen (/MK /R 90).
    & $addText 'rotated' @(100, 300, 130, 600) 0 '/MK << /BC [0.5 0.5 0.5] /BG [1 1 1] /R 90 >>' '' 2

    $labels = [Text.StringBuilder]::new("BT /F1 16 Tf 72 800 Td (Formular) Tj ET`n")
    foreach ($l in @(@(766, 'Name'), @(736, 'Bemerkungen'), @(656, 'PLZ (Kamm)'), @(626, 'Code (max. 4)'), @(596, 'Passwort'),
                     @(566, 'Nur lesen'), @(534, 'Einverstanden'), @(504, 'Farbe'), @(474, 'Gr\366\337e'), @(446, 'Land'),
                     @(416, 'Stadt'), @(386, 'Sprachen'), @(300, 'Unterschrift'), @(256, 'Knopf'))) {
        [void]$labels.Append("BT /F1 10 Tf 72 $($l[0]) Td ($($l[1])) Tj ET`n")
    }
    $content1 = $b.AddStream($labels.ToString(), '')
    $content2 = $b.AddStream('BT /F1 14 Tf 0 1 -1 0 80 300 Tm (Gedrehte Seite) Tj ET', '')
    $res = "<< /Font << /F1 $helv 0 R >> >>"
    $b.Set($page1, "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources $res /Contents $content1 0 R /Annots [$(Refs $annots1)] >>")
    $b.Set($page2, "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Rotate 90 /Resources $res /Contents $content2 0 R /Annots [$(Refs $annots2)] >>")
    $b.Set($pages, "<< /Type /Pages /Kids [$page1 0 R $page2 0 R] /Count 2 >>")
    $acro = $b.Add("<< /Fields [$(Refs $fields)] /DR $dr /DA (/Helv 0 Tf 0 g) >>")
    $b.Write($path, $b.Add("<< /Type /Catalog /Pages $pages 0 R /AcroForm $acro 0 R >>"))
}

function Write-TwoPageFormPdf([string]$path) {
    $b = [PdfObjects]::new()
    $helv = $b.Add('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>')
    $dr = "<< /Font << /Helv $helv 0 R >> >>"
    $pages = $b.Reserve()
    $pageIds = @(); $fields = @()
    $names = @(@('p1a', 'p1b'), @('p2a', 'p2b'))
    for ($p = 0; $p -lt $names.Count; $p++) {
        $page = $b.Reserve()
        $pageIds += $page
        $annots = @()
        $text = [Text.StringBuilder]::new("BT /F1 14 Tf 72 800 Td (Seite $($p + 1)) Tj ET`n")
        for ($i = 0; $i -lt $names[$p].Count; $i++) {
            $y = 740 - $i * 40
            $ap = $b.AddStream((Field-Ap 260 20 ''), "/Type /XObject /Subtype /Form /BBox [0 0 260 20] /Resources $dr")
            $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Tx /T ($($names[$p][$i])) /Rect [160 $y 420 $($y + 20)] /P $page 0 R /F 4 /DA (/Helv 12 Tf 0 g) /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] >> /AP << /N $ap 0 R >> >>")
            $annots += $id; $fields += $id
            [void]$text.Append("BT /F1 10 Tf 72 $($y + 6) Td ($($names[$p][$i])) Tj ET`n")
        }
        $content = $b.AddStream($text.ToString(), '')
        $b.Set($page, "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 $helv 0 R >> >> /Contents $content 0 R /Annots [$(Refs $annots)] >>")
    }
    $b.Set($pages, "<< /Type /Pages /Kids [$(Refs $pageIds)] /Count $($pageIds.Count) >>")
    $acro = $b.Add("<< /Fields [$(Refs $fields)] /DR $dr /DA (/Helv 0 Tf 0 g) >>")
    $b.Write($path, $b.Add("<< /Type /Catalog /Pages $pages 0 R /AcroForm $acro 0 R >>"))
}

if (Test-Wanted 'form.pdf') { Write-FormPdf (Join-Path $OutDir 'form.pdf') }
if (Test-Wanted 'form-two-pages.pdf') { Write-TwoPageFormPdf (Join-Path $OutDir 'form-two-pages.pdf') }

# ---------------------------------------------------------------- links (J4.8)
# Byte for byte the file of tests/PdfViewer.IntegrationTests/LinkPdf.cs (the integration test compares them when the
# file exists). Pure ASCII, classic cross-reference table.

function Write-LinksPdf([string]$path) {
    $objects = [Collections.Generic.List[string]]::new()
    $add = { param([string]$dict) $objects.Add($dict); return $objects.Count }
    $stream = { param([string]$content) return (& $add "<< /Length $($content.Length) >>`nstream`n$content`nendstream") }

    $helv = & $add '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>'
    $pages = & $add 'PAGES'
    $page1 = & $add 'PAGE1'
    $page2 = & $add 'PAGE2'
    $page3 = & $add 'PAGE3'
    $res = "<< /Font << /F1 $helv 0 R >> >>"
    $link = { param([double[]]$r, [string]$target) "<< /Type /Annot /Subtype /Link /Rect [$(F $r[0]) $(F $r[1]) $(F $r[2]) $(F $r[3])] /Border [0 0 0] $target >>" }

    $annots1 = @(
        (& $add (& $link @(72, 735, 300, 752) '/A << /S /URI /URI (http://example.com/http-link) >>')),
        (& $add (& $link @(72, 705, 300, 722) '/A << /S /URI /URI (HTTPS://Example.com/Secure?x=1&y=2) >>')),
        (& $add (& $link @(72, 675, 300, 692) '/A << /S /URI /URI (javascript:alert\(1\)) >>')),
        (& $add (& $link @(72, 645, 300, 662) '/A << /S /URI /URI (file:///C:/Windows/System32/calc.exe) >>')),
        (& $add (& $link @(72, 555, 300, 572) "/Dest [$page2 0 R /XYZ 72 600 0]")),
        (& $add (& $link @(72, 525, 300, 542) '/A << /S /Launch /F (calc.exe) >>'))
    )
    $annots2 = @(& $add (& $link @(72, 555, 300, 572) "/A << /S /GoTo /D [$page1 0 R /XYZ 0 800 0] >>"))
    $annots3 = @(& $add (& $link @(72, 700, 300, 720) '/A << /S /URI /URI (https://example.com/rotated) >>'))

    $text1 = [Text.StringBuilder]::new("BT /F1 16 Tf 72 790 Td (Links \(Testdatei\)) Tj ET`n")
    foreach ($l in @(@(740, '1. HTTP-Link'), @(710, '2. HTTPS-Link'), @(680, '3. Skript-Link (wird nie geoeffnet)'),
                     @(650, '4. Datei-Link (wird nie geoeffnet)'), @(620, '5. Text: https://example.org/text-link'),
                     @(590, '6. Text ohne Schema: www.example.net/start'), @(560, '7. Interner Link zu Seite 2'),
                     @(530, '8. Programmstart (wird nie geoeffnet)'))) {
        [void]$text1.Append("BT /F1 12 Tf 72 $($l[0]) Td ($($l[1])) Tj ET`n")
    }
    $content1 = & $stream $text1.ToString().TrimEnd("`n")
    $content2 = & $stream "BT /F1 16 Tf 72 600 Td (Seite 2: Sprungziel) Tj ET`nBT /F1 12 Tf 72 560 Td (Zurueck zu Seite 1) Tj ET"
    $content3 = & $stream "BT /F1 16 Tf 72 760 Td (Gedrehte Seite mit CropBox) Tj ET`nBT /F1 12 Tf 72 705 Td (Link auf der gedrehten Seite) Tj ET"

    $refs = { param($ids) ($ids | ForEach-Object { "$_ 0 R" }) -join ' ' }
    $objects[$pages - 1] = "<< /Type /Pages /Kids [$page1 0 R $page2 0 R $page3 0 R] /Count 3 >>"
    $objects[$page1 - 1] = "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources $res /Contents $content1 0 R /Annots [$(& $refs $annots1)] >>"
    $objects[$page2 - 1] = "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources $res /Contents $content2 0 R /Annots [$(& $refs $annots2)] >>"
    $objects[$page3 - 1] = "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /CropBox [20 20 575 822] /Rotate 90 /Resources $res /Contents $content3 0 R /Annots [$(& $refs $annots3)] >>"
    $catalog = & $add "<< /Type /Catalog /Pages $pages 0 R >>"

    $sb = [Text.StringBuilder]::new("%PDF-1.7`n")
    $offsets = [Collections.Generic.List[int]]::new()
    for ($i = 0; $i -lt $objects.Count; $i++) {
        $offsets.Add($sb.Length) # ASCII only: characters == bytes
        [void]$sb.Append("$($i + 1) 0 obj`n$($objects[$i])`nendobj`n")
    }
    $xref = $sb.Length
    [void]$sb.Append("xref`n0 $($objects.Count + 1)`n0000000000 65535 f `n")
    foreach ($o in $offsets) { [void]$sb.Append(('{0:D10} 00000 n ' -f $o) + "`n") }
    [void]$sb.Append("trailer`n<< /Size $($objects.Count + 1) /Root $catalog 0 R >>`nstartxref`n$xref`n%%EOF`n")
    [IO.File]::WriteAllBytes($path, [Text.Encoding]::ASCII.GetBytes($sb.ToString()))
    Write-Host $path
}

if (Test-Wanted 'links.pdf') { Write-LinksPdf (Join-Path $OutDir 'links.pdf') }

# ---------------------------------------------------------------- comments of other programs (decision 182)
# Page 1: a highlight with everything a comment of another program has (author, date, formatted text, half transparent, pop-up window,
# a reply), a sticky note, underlined text over two lines, a rectangle around a figure, a locked highlight, a drawing with a comment, a
# hidden highlight, a link, a stamp without a comment, a link inside the rectangle. Page 2: /Rotate 90 with a CropBox that does not start at 0,0.
# Pure ASCII: texts with umlauts and the section sign are UTF-16 in hex.
function Write-CommentsPdf([string]$path) {
    $objects = [Collections.Generic.List[string]]::new()
    $add = { param([string]$dict) $objects.Add($dict); return $objects.Count }
    $stream = { param([string]$content) return (& $add "<< /Length $($content.Length) >>`nstream`n$content`nendstream") }
    $hex = { param([string]$text) '<FEFF' + (($text.ToCharArray() | ForEach-Object { '{0:X4}' -f [int]$_ }) -join '') + '>' }
    $quad = { param([double[]]$r) "$(F $r[0]) $(F $r[3]) $(F $r[2]) $(F $r[3]) $(F $r[0]) $(F $r[1]) $(F $r[2]) $(F $r[1])" }

    $helv = & $add '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>'
    $pages = & $add 'PAGES'
    $page1 = & $add 'PAGE1'
    $page2 = & $add 'PAGE2'
    $res = "<< /Font << /F1 $helv 0 R >> >>"

    # The highlight and its companions refer to each other: numbers first.
    $highlight = & $add 'HIGHLIGHT'
    $popup = & $add 'POPUP'
    $reply = & $add 'REPLY'
    $text = "Pr$([char]0xFC)fen: $([char]0xA7) 5 Absatz 2`rZweite Zeile mit $([char]0xC4)$([char]0xD6)$([char]0xDC)"
    $lines = [double[]]@(72, 736, 300, 750)
    $objects[$highlight - 1] = "<< /Type /Annot /Subtype /Highlight /Rect $(Rect $lines) /QuadPoints [$(& $quad $lines)] /C [0.6 0.9 0.6] /CA 0.5 /F 4 /P $page1 0 R" +
        " /T (Erika Beispiel) /Subj (Hervorheben) /NM (fremd-1) /M (D:20260102030405Z) /CreationDate (D:20260102030405Z) /Popup $popup 0 R" +
        " /Contents $(& $hex $text) /RC (<?xml version=`"1.0`"?><body xmlns=`"http://www.w3.org/1999/xhtml`"><p>Formatierter Text</p></body>) >>"
    $objects[$popup - 1] = "<< /Type /Annot /Subtype /Popup /Rect [400 650 580 750] /Parent $highlight 0 R /Open false /F 28 >>"
    $objects[$reply - 1] = "<< /Type /Annot /Subtype /Text /Rect [300 736 318 754] /IRT $highlight 0 R /RT /R /T (Max Beispiel) /Contents (Antwort auf den ersten Kommentar) /F 28 >>"

    $note = & $add "<< /Type /Annot /Subtype /Text /Name /Note /Rect [500 780 520 800] /C [1 0.9 0.2] /F 28 /T (Erika Beispiel) /Contents $(& $hex "Notiz mit $([char]0xDF)") >>"
    $u1 = [double[]]@(72, 676, 300, 690)
    $u2 = [double[]]@(72, 656, 200, 670)
    $underline = & $add "<< /Type /Annot /Subtype /Underline /Rect [72 656 300 690] /QuadPoints [$(& $quad $u1) $(& $quad $u2)] /C [1 0 0] /F 4 /T (Erika Beispiel) /Contents (Unterstrichen: bitte belegen) >>"
    $square = & $add '<< /Type /Annot /Subtype /Square /Rect [72 480 272 600] /C [0 0 1] /BS << /W 2 >> /F 4 /T (Erika Beispiel) /Contents (Rechteck um die Abbildung) >>'
    $l1 = [double[]]@(72, 436, 300, 450)
    $locked = & $add "<< /Type /Annot /Subtype /Highlight /Rect $(Rect $l1) /QuadPoints [$(& $quad $l1)] /C [1 0.8 0.4] /F 132 /T (Erika Beispiel) /Contents (Gesperrter Kommentar) >>"
    $ink = & $add '<< /Type /Annot /Subtype /Ink /Rect [340 480 460 600] /InkList [[350 490 400 590 450 490]] /C [0.8 0 0] /BS << /W 3 >> /F 4 /T (Erika Beispiel) /Contents (Zeichnung mit Kommentar) >>'
    $h1 = [double[]]@(72, 396, 300, 410)
    $hidden = & $add "<< /Type /Annot /Subtype /Highlight /Rect $(Rect $h1) /QuadPoints [$(& $quad $h1)] /C [0 1 1] /F 2 /Contents (Versteckt) >>"
    $link = & $add '<< /Type /Annot /Subtype /Link /Rect [72 355 300 372] /Border [0 0 0] /A << /S /URI /URI (https://example.com/kommentare) >> >>'
    $stamp = & $add '<< /Type /Annot /Subtype /Stamp /Name /Draft /Rect [400 380 520 420] /F 4 >>'
    $covered = & $add '<< /Type /Annot /Subtype /Link /Rect [172 500 252 550] /Border [0 0 0] /A << /S /URI /URI (https://example.com/im-rechteck) >> >>'
    $r1 = [double[]]@(72, 700, 300, 714)
    $rotated = & $add "<< /Type /Annot /Subtype /Highlight /Rect $(Rect $r1) /QuadPoints [$(& $quad $r1)] /C [1 0.94 0.4] /F 4 /T (Erika Beispiel) /Contents (Kommentar auf der gedrehten Seite) >>"

    $text1 = [Text.StringBuilder]::new("BT /F1 16 Tf 72 790 Td (Fremde Kommentare \(Testdatei\)) Tj ET`n")
    foreach ($l in @(@(740, '1. Markierung mit Kommentar und Antwort'), @(680, '2. Unterstrichener Text, der ueber zwei'), @(660, 'Zeilen geht'),
                     @(440, '4. Gesperrte Markierung'), @(400, '5. Versteckte Markierung'), @(360, '6. Link'))) {
        [void]$text1.Append("BT /F1 12 Tf 72 $($l[0]) Td ($($l[1])) Tj ET`n")
    }
    [void]$text1.Append('0.8 g 92 500 60 80 re f 0.5 g 172 500 80 50 re f')
    $content1 = & $stream $text1.ToString()
    $content2 = & $stream "BT /F1 12 Tf 72 704 Td (Markierung auf der gedrehten Seite) Tj ET"

    $refs = { param($ids) ($ids | ForEach-Object { "$_ 0 R" }) -join ' ' }
    $annots1 = @($highlight, $popup, $reply, $note, $underline, $square, $locked, $ink, $hidden, $link, $stamp, $covered)
    $objects[$pages - 1] = "<< /Type /Pages /Kids [$page1 0 R $page2 0 R] /Count 2 >>"
    $objects[$page1 - 1] = "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources $res /Contents $content1 0 R /Annots [$(& $refs $annots1)] >>"
    $objects[$page2 - 1] = "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /CropBox [20 20 575 822] /Rotate 90 /Resources $res /Contents $content2 0 R /Annots [$rotated 0 R] >>"
    $catalog = & $add "<< /Type /Catalog /Pages $pages 0 R >>"

    $sb = [Text.StringBuilder]::new("%PDF-1.7`n")
    $offsets = [Collections.Generic.List[int]]::new()
    for ($i = 0; $i -lt $objects.Count; $i++) {
        $offsets.Add($sb.Length) # ASCII only: characters == bytes
        [void]$sb.Append("$($i + 1) 0 obj`n$($objects[$i])`nendobj`n")
    }
    $xref = $sb.Length
    [void]$sb.Append("xref`n0 $($objects.Count + 1)`n0000000000 65535 f `n")
    foreach ($o in $offsets) { [void]$sb.Append(('{0:D10} 00000 n ' -f $o) + "`n") }
    [void]$sb.Append("trailer`n<< /Size $($objects.Count + 1) /Root $catalog 0 R >>`nstartxref`n$xref`n%%EOF`n")
    [IO.File]::WriteAllBytes($path, [Text.Encoding]::ASCII.GetBytes($sb.ToString()))
    Write-Host $path
}

if (Test-Wanted 'comments.pdf') { Write-CommentsPdf (Join-Path $OutDir 'comments.pdf') }

function Write-TocPdf([string]$path) {
    # Same objects, order and bytes as TocPdf in the integration tests.
    $objects = [Collections.Generic.List[string]]::new()
    $add = { param([string]$dict) $objects.Add($dict); return $objects.Count }
    $stream = { param([string]$content) return (& $add "<< /Length $($content.Length) >>`nstream`n$content`nendstream") }

    $helv = & $add '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>'
    $pages = & $add 'PAGES'
    $page = @(0) * 6
    for ($i = 0; $i -lt 6; $i++) { $page[$i] = & $add 'PAGE' }
    $contents = @(0) * 6
    for ($i = 0; $i -lt 6; $i++) {
        $text = "BT /F1 20 Tf 72 780 Td (Seite $($i + 1)) Tj ET`nBT /F1 12 Tf 72 750 Td (Inhaltsverzeichnis-Test, Seite $($i + 1) von 6) Tj ET"
        if ($i -eq 1) { $text += "`nBT /F1 12 Tf 72 300 Td (Details unten auf Seite 2) Tj ET" }
        if ($i -eq 3) { $text += "`nBT /F1 12 Tf 72 500 Td (Ziel der GoTo-Aktion) Tj ET" }
        $contents[$i] = & $stream $text
    }
    for ($i = 0; $i -lt 6; $i++) {
        $objects[$page[$i] - 1] = "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 $helv 0 R >> >> /Contents $($contents[$i]) 0 R >>"
    }
    $objects[$pages - 1] = "<< /Type /Pages /Kids [$(($page | ForEach-Object { "$_ 0 R" }) -join ' ')] /Count 6 >>"

    $root = $objects.Count + 1
    $I = { param([int]$n) $root + $n }
    [void](& $add "<< /Type /Outlines /First $(& $I 1) 0 R /Last $(& $I 8) 0 R /Count 8 >>")
    [void](& $add "<< /Title (Kapitel 1: Einleitung) /Parent $root 0 R /Next $(& $I 5) 0 R /First $(& $I 2) 0 R /Last $(& $I 4) 0 R /Count 3 /Dest [$($page[0]) 0 R /XYZ 0 842 0] >>")
    [void](& $add "<< /Title (1.1 Grundlagen) /Parent $(& $I 1) 0 R /Next $(& $I 4) 0 R /First $(& $I 3) 0 R /Last $(& $I 3) 0 R /Count 1 /Dest [$($page[1]) 0 R /XYZ 0 842 0] >>")
    [void](& $add "<< /Title (1.1.1 Details unten auf Seite 2) /Parent $(& $I 2) 0 R /Dest [$($page[1]) 0 R /XYZ 72 300 0] >>")
    [void](& $add "<< /Title <FEFF0031002E0032002000DC00620065007200730069006300680074> /Parent $(& $I 1) 0 R /Prev $(& $I 2) 0 R /Dest [$($page[2]) 0 R /Fit] >>")
    [void](& $add "<< /Title (Kapitel 2: GoTo-Aktion) /Parent $root 0 R /Prev $(& $I 1) 0 R /Next $(& $I 8) 0 R /First $(& $I 6) 0 R /Last $(& $I 7) 0 R /Count 2 /A << /S /GoTo /D [$($page[3]) 0 R /XYZ 72 500 0] >> >>")
    [void](& $add "<< /Title (2.1 Ung\374ltiges Ziel) /Parent $(& $I 5) 0 R /Next $(& $I 7) 0 R /Dest [$helv 0 R /Fit] >>")
    [void](& $add "<< /Title (2.2 Ohne Ziel) /Parent $(& $I 5) 0 R /Prev $(& $I 6) 0 R >>")
    [void](& $add "<< /Title (Kapitel 3: \334bersicht in PDFDocEncoding) /Parent $root 0 R /Prev $(& $I 5) 0 R /Dest [$($page[5]) 0 R /XYZ null null null] >>")
    $catalog = & $add "<< /Type /Catalog /Pages $pages 0 R /Outlines $root 0 R /PageMode /UseOutlines >>"

    $sb = [Text.StringBuilder]::new("%PDF-1.7`n")
    $offsets = [Collections.Generic.List[int]]::new()
    for ($i = 0; $i -lt $objects.Count; $i++) {
        $offsets.Add($sb.Length) # ASCII only: characters == bytes
        [void]$sb.Append("$($i + 1) 0 obj`n$($objects[$i])`nendobj`n")
    }
    $xref = $sb.Length
    [void]$sb.Append("xref`n0 $($objects.Count + 1)`n0000000000 65535 f `n")
    foreach ($o in $offsets) { [void]$sb.Append(('{0:D10} 00000 n ' -f $o) + "`n") }
    [void]$sb.Append("trailer`n<< /Size $($objects.Count + 1) /Root $catalog 0 R >>`nstartxref`n$xref`n%%EOF`n")
    [IO.File]::WriteAllBytes($path, [Text.Encoding]::ASCII.GetBytes($sb.ToString()))
    Write-Host $path
}

if (Test-Wanted 'toc.pdf') { Write-TocPdf (Join-Path $OutDir 'toc.pdf') }

# ---------------------------------------------------------------- PDF/A (decisions 189-192)

# Everything the conversion to PDF/A has to deal with, on two pages. Offsets are counted in characters: ASCII only.
function Write-ArchivePdf([string]$path) {
    $objects = [Collections.Generic.List[string]]::new()
    $add = { param([string]$dict) $objects.Add($dict); return $objects.Count }
    $stream = { param([string]$content, [string]$extra = '') return (& $add "<< /Length $($content.Length) $extra>>`nstream`n$content`nendstream") }

    $helv = & $add '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>'
    $times = & $add '<< /Type /Font /Subtype /Type1 /BaseFont /Times-Italic /Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [ 1 /Euro /section ] >> >>'
    $symbol = & $add '<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>'
    $glass = & $add '<< /Type /ExtGState /ca 0.4 /BM /Multiply >>'
    $print = & $add '<< /Type /ExtGState /OP true /op true /OPM 1 /TR /Identity >>'
    $pages = & $add 'PAGES'
    $first = & $add 'PAGE'
    $second = & $add 'PAGE'
    $text1 = "BT /F1 20 Tf 72 780 Td (PDF/A-Test: nicht eingebettete Schriften) Tj ET`n" +
        "BT /F1 12 Tf 72 750 Td (Umlaute: \344\366\374 \337 und Zeichen: \200 \247) Tj ET`n" +
        "BT /F2 14 Tf 72 720 Td (Kursiv mit eigener Kodierung: \001 \002) Tj ET`n" +
        "BT /F3 14 Tf 72 690 Td (abc) Tj ET`n" +
        "1 0 0 rg 72 500 150 100 re f`nq /Glas gs 0 0 1 rg 150 450 150 100 re f Q`n" +
        "q /Druck gs 0.8 0.1 0 0.2 k 350 500 100 60 re f 0 0.5 1 0 K 4 w 350 440 100 40 re S Q"
    $text2 = "BT /F1 12 Tf 72 780 Td (Seite 2 mit Formularfeld, Notiz und Links) Tj ET"
    $c1 = & $stream $text1
    $c2 = & $stream $text2
    $fieldAp = & $stream "1 1 0.9 rg 0 0 200 20 re f 0 G 0.5 0.5 199 19 re S BT /Helv 12 Tf 0 g 4 6 Td (Ausgefuellt) Tj ET" "/Type /XObject /Subtype /Form /BBox [0 0 200 20] /Resources << /Font << /Helv $helv 0 R >> >> "
    $field = & $add "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /V (Ausgefuellt) /DA (/Helv 12 Tf 0 g) /Rect [72 700 272 720] /F 4 /P $second 0 R /AP << /N $fieldAp 0 R >> >>"
    $note = & $add "<< /Type /Annot /Subtype /Text /Rect [400 700 420 720] /Contents (Nur am Bildschirm) /T (Beispiel) >>"
    $line = & $add "<< /Type /Annot /Subtype /Line /L [300 600 400 650] /Rect [295 595 405 655] /Contents (Linie ohne Aussehen) /F 4 >>"
    $web = & $add "<< /Type /Annot /Subtype /Link /Rect [72 600 200 620] /Border [0 0 0] /A << /S /URI /URI (https://example.com/) >> >>"
    $start = & $add "<< /Type /Annot /Subtype /Link /Rect [72 560 200 580] /Border [0 0 0] /A << /S /Launch /F (beispiel.exe) >> >>"
    $back = & $add "<< /Type /Annot /Subtype /Link /Rect [72 520 200 540] /Border [0 0 0] /F 4 /Dest [$first 0 R /XYZ 72 600 0] >>"
    $fonts = "/Font << /F1 $helv 0 R /F2 $times 0 R /F3 $symbol 0 R >>"
    $objects[$first - 1] = "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources << $fonts /ExtGState << /Glas $glass 0 R /Druck $print 0 R >> >> /Contents $c1 0 R >>"
    $objects[$second - 1] = "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources << $fonts >> /Contents $c2 0 R /Annots [$(Refs @($field, $note, $line, $web, $start, $back))] >>"
    $objects[$pages - 1] = "<< /Type /Pages /Kids [$first 0 R $second 0 R] /Count 2 >>"
    $file = & $stream 'Beilage' '/Type /EmbeddedFile '
    $spec = & $add "<< /Type /Filespec /F (beilage.txt) /UF (beilage.txt) /EF << /F $file 0 R >> >>"
    $outline = & $add 'OUTLINE'
    $entry = & $add "<< /Title (Seite 2) /Parent $outline 0 R /Dest [$second 0 R /Fit] >>"
    $objects[$outline - 1] = "<< /Type /Outlines /First $entry 0 R /Last $entry 0 R /Count 1 >>"
    $catalog = & $add ("<< /Type /Catalog /Pages $pages 0 R /Outlines $outline 0 R /OpenAction << /S /JavaScript /JS (app.alert\(1\)) >> " +
        "/Names << /EmbeddedFiles << /Names [(beilage.txt) $spec 0 R] >> >> /AcroForm << /Fields [$field 0 R] /DR << /Font << /Helv $helv 0 R >> >> /DA (/Helv 12 Tf 0 g) >> >>")
    $info = & $add '<< /Title (PDF/A-Beispiel) /Author (Beispiel) /CreationDate (D:20260102030405Z) >>'
    Write-Objects $path $objects "/Root $catalog 0 R /Info $info 0 R"
    Write-Host $path
}

# A font no computer has, with widths no other font has: cannot be converted faithfully.
function Write-ArchiveBlockedPdf([string]$path) {
    $objects = [Collections.Generic.List[string]]::new()
    $text = 'BT /F1 24 Tf 72 780 Td (Unbekannte Schrift) Tj ET 0 0.4 0.2 rg 72 600 200 100 re f'
    $objects.Add('<< /Type /Font /Subtype /TrueType /BaseFont /Beispielschrift-Regular /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 126 /Widths [' + ((32..126 | ForEach-Object { 300 + (($_ * 37) % 500) }) -join ' ') + '] /FontDescriptor 2 0 R >>')
    $objects.Add('<< /Type /FontDescriptor /FontName /Beispielschrift-Regular /Flags 32 /FontBBox [0 -200 1000 900] /ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 >>')
    $objects.Add('<< /Type /Pages /Kids [4 0 R] /Count 1 >>')
    $objects.Add('<< /Type /Page /Parent 3 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 1 0 R >> >> /Contents 5 0 R >>')
    $objects.Add("<< /Length $($text.Length) >>`nstream`n$text`nendstream")
    $objects.Add('<< /Type /Catalog /Pages 3 0 R >>')
    $objects.Add('<< /Title (Nicht umwandelbar) >>')
    Write-Objects $path $objects "/Root 6 0 R /Info 7 0 R"
    Write-Host $path
}

if (Test-Wanted 'pdfa.pdf') { Write-ArchivePdf (Join-Path $OutDir 'pdfa.pdf') }
if (Test-Wanted 'pdfa-blocked.pdf') { Write-ArchiveBlockedPdf (Join-Path $OutDir 'pdfa-blocked.pdf') }

# ---------------------------------------------------------------- text columns (decision 102)
# A table like in a textbook: heading and intro over the whole width, five narrow columns of running text (Courier 8 pt,
# 18 characters per line, so every wrapped line is full), vertical rules in the gutters, a footer. Same page as
# tests/PdfViewer.IntegrationTests/ColumnPdf.cs.

$columnParagraphs = @(
    @('A hat den Tatbestand selbst verwirklicht und ist deshalb unmittelbarer Taeter.', 'Haeufig wird hierfuer auch der Begriff des Alleintaeters verwendet.'),
    @('Die Schwester verabreicht dem Patienten die Spritze, die ihn wie geplant toetet.', 'A hat die Spritze nicht selbst gesetzt und ist mittelbarer Taeter.'),
    @('T und U planen gemeinsam, O festzuhalten und ihm die Tasche wegzunehmen.', 'Gemeinschaftlich haben sie den Raub begangen und sind Mittaeter.'),
    @('M beauftragt den K gegen Geld, die Ehefrau des M zu toeten. K fuehrt die Tat aus.', 'M hat die Tat nicht selbst begangen und ist Anstifter.'),
    @('D will einen Diebstahl begehen, findet aber seinen Dietrich nicht. F leiht ihm seinen.', 'F hat die Tat nur gefoerdert und ist deshalb Gehilfe.')
)
$columnHeads = @('Alleintaeter', 'Mittelbarer Taeter', 'Mittaeter', 'Anstifter', 'Gehilfe')

function Split-Wrap([string]$paragraph, [int]$width) {
    $lines = [Collections.Generic.List[string]]::new()
    $current = ''
    foreach ($word in $paragraph.Split(' ')) {
        if ($current.Length -gt 0 -and $current.Length + 1 + $word.Length -gt $width) { $lines.Add($current); $current = $word }
        elseif ($current.Length -eq 0) { $current = $word }
        else { $current = "$current $word" }
    }
    $lines.Add($current)
    return ,$lines
}

function New-ColumnsPage {
    $c = [Text.StringBuilder]::new()
    [void]$c.AppendLine('BT /F3 12 Tf 40 800 Td (Formen der Beteiligung an einer Straftat) Tj ET')
    [void]$c.AppendLine('BT /F1 10 Tf 14 TL 40 778 Td (Die Tabelle stellt die Formen der Beteiligung nebeneinander. Jede Spalte enthaelt) Tj T*')
    [void]$c.AppendLine('(ein Beispiel und seine Loesung; gelesen wird Spalte fuer Spalte von oben nach unten.) Tj ET')
    $colWidth = 18 * 4.8
    $step = $colWidth + (515 - (5 * $colWidth)) / 4
    # Table frame, rule under the heads, rules in the gutters.
    [void]$c.AppendLine('0.5 w 0 G 34 742 527 -152 re S 34 722 m 561 722 l S')
    for ($col = 1; $col -lt 5; $col++) {
        $x = 40 + ($col * $step) - (($step - $colWidth) / 2)
        [void]$c.AppendLine("$(F $x) 742 m $(F $x) 590 l S")
    }
    for ($col = 0; $col -lt 5; $col++) {
        $x = 40 + ($col * $step)
        [void]$c.AppendLine("BT /F2 8 Tf 10 TL $(F $x) 729 Td ($(Escape $columnHeads[$col])) Tj ET")
        [void]$c.AppendLine("BT /F2 8 Tf 10 TL $(F $x) 708 Td")
        foreach ($paragraph in $columnParagraphs[$col]) {
            foreach ($line in (Split-Wrap $paragraph 18)) { [void]$c.AppendLine("($(Escape $line)) Tj T*") }
            [void]$c.AppendLine('T*')
        }
        [void]$c.AppendLine('ET')
    }
    [void]$c.AppendLine('BT /F1 9 Tf 40 572 Td (Hinweis: Alle Beispiele in dieser Tabelle sind frei erfunden und dienen nur dem Test.) Tj ET')
    return $c.ToString()
}

if (Test-Wanted 'columns.pdf') { Write-Pdf (Join-Path $OutDir 'columns.pdf') @(@{ W = 595; H = 842; Content = (New-ColumnsPage) }) }

# ---------------------------------------------------------------- registration form (decision 126)
# A one-page registration form with the field structure of a form from an office program: 16 fields with 18 widgets,
# required fields, a combo box (1-5), an option group with three choices, three check boxes, a multi-line field, a
# required consent check box, a signature field. Replaces a file of unclear origin; all labels are made up and ASCII.
# Rectangles are given from the top left (x, top, width, height) and converted to PDF space here.

function Write-RegistrationFormPdf([string]$path) {
    $b = [PdfObjects]::new()
    $helv = $b.Add('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>')
    $helvBold = $b.Add('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>')
    $zadb = $b.Add('<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>')
    $dr = "<< /Font << /Helv $helv 0 R /ZaDb $zadb 0 R >> >>"
    $page = $b.Reserve(); $pages = $b.Reserve()
    $fields = [Collections.Generic.List[int]]::new()
    $annots = [Collections.Generic.List[int]]::new()
    $mk = '/MK << /BC [0.6 0.65 0.72] /BG [0.96 0.97 0.99] >>'
    function Top-Rect([double]$x, [double]$top, [double]$w, [double]$h) { Rect @($x, (842 - $top - $h), ($x + $w), (842 - $top)) }

    $addText = {
        param([string]$name, [double[]]$r, [int]$flags)
        $ap = $b.AddStream((Field-Ap $r[2] $r[3] ''), "/Type /XObject /Subtype /Form /BBox [0 0 $(F $r[2]) $(F $r[3])] /Resources $dr")
        $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Tx /T ($name) /Ff $flags /Rect $(Top-Rect $r[0] $r[1] $r[2] $r[3]) /P $page 0 R /F 4 /DA (/Helv 10 Tf 0.11 0.15 0.2 rg) $mk /AP << /N $ap 0 R >> >>")
        $fields.Add($id); $annots.Add($id)
    }
    $checkAp = {
        param([string]$glyph)
        $on = $b.AddStream("$(Box-Ap 12 12) q BT 0 g /ZaDb 9 Tf 2 2.5 Td ($glyph) Tj ET Q", "/Type /XObject /Subtype /Form /BBox [0 0 12 12] /Resources $dr")
        $off = $b.AddStream((Box-Ap 12 12), '/Type /XObject /Subtype /Form /BBox [0 0 12 12]')
        return @($on, $off)
    }
    $addCheck = {
        param([string]$name, [double]$x, [double]$top, [string]$export, [int]$flags)
        $ap = & $checkAp '4'
        $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Btn /T ($name) /Ff $flags /Rect $(Top-Rect $x $top 12 12) /P $page 0 R /F 4 /DA (/ZaDb 0 Tf 0 g) /V /Off /AS /Off /MK << /BC [0.6 0.65 0.72] /BG [1 1 1] /CA (4) >> /AP << /N << /$export $($ap[0]) 0 R /Off $($ap[1]) 0 R >> >> >>")
        $fields.Add($id); $annots.Add($id)
    }

    $required = 2
    & $addText 'Vorname' @(57, 133, 236, 19.5) $required
    & $addText 'Nachname' @(303, 133, 236, 19.5) $required
    & $addText 'E-Mail' @(57, 175, 236, 20) $required
    & $addText 'Telefon' @(303, 175, 236, 20) 0
    & $addText 'Geburtsdatum' @(57, 217.5, 236, 19.5) 0

    $ap = $b.AddStream((Field-Ap 236 19.5 ''), "/Type /XObject /Subtype /Form /BBox [0 0 236 19.5] /Resources $dr")
    $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Ch /T (Anzahl Personen) /Ff $(1 -shl 17) /Opt [(1) (2) (3) (4) (5)] /Rect $(Top-Rect 303 217.5 236 19.5) /P $page 0 R /F 4 /DA (/Helv 10 Tf 0 g) $mk /AP << /N $ap 0 R >> >>")
    $fields.Add($id); $annots.Add($id)

    $parent = $b.Reserve()
    $kids = @()
    foreach ($choice in @(@('Fleisch', 57), @('Vegetarisch', 124), @('Vegan', 212))) {
        $ap = & $checkAp 'l'
        $kid = $b.Add("<< /Type /Annot /Subtype /Widget /Parent $parent 0 R /Rect $(Top-Rect $choice[1] 260 12 12) /P $page 0 R /F 4 /AS /Off /MK << /BC [0.6 0.65 0.72] /BG [1 1 1] /CA (l) >> /AP << /N << /$($choice[0]) $($ap[0]) 0 R /Off $($ap[1]) 0 R >> >> >>")
        $kids += $kid; $annots.Add($kid)
    }
    $b.Set($parent, "<< /FT /Btn /T (Essen) /Ff $(1 -shl 15) /V /Off /DA (/ZaDb 0 Tf 0 g) /Kids [$(Refs $kids)] >>")
    $fields.Add($parent)

    & $addCheck 'Ich bringe mit Salat' 57 296 'Salat' 0
    & $addCheck 'Ich bringe mit Kuchen' 115 296 'Kuchen' 0
    & $addCheck 'Ich bringe mit Getraenke' 184 296 'Getraenke' 0
    & $addText 'Anmerkungen' @(57, 331.5, 482, 49.5) 4096
    & $addCheck 'Einverstaendnis' 57 418.5 'Yes' $required
    & $addText 'Ort' @(57, 460.5, 128, 20) 0
    & $addText 'Datum' @(196, 460.5, 128, 20) 0
    $id = $b.Add("<< /Type /Annot /Subtype /Widget /FT /Sig /T (Unterschrift) /Rect $(Top-Rect 334 460.5 205 42) /P $page 0 R /F 4 >>")
    $fields.Add($id); $annots.Add($id)
    & $addText 'Anzahl' @(57, 546, 482, 20) 0

    # Labels: title, intro, a label above each field, option labels, consent text, signature line, footer.
    $c = [Text.StringBuilder]::new()
    [void]$c.AppendLine('BT /F2 22 Tf 0.05 0.35 0.75 rg 57 760 Td (Anmeldung) Tj ET')
    [void]$c.AppendLine('BT /F1 10 Tf 0.11 0.15 0.2 rg 57 735 Td (Bitte das Formular ausfuellen und an das Orga-Team zurueckschicken. Felder mit * sind Pflicht.) Tj ET')
    $labels = @(@(57, 127, 'Vorname *'), @(303, 127, 'Nachname *'), @(57, 169, 'E-Mail *'), @(303, 169, 'Telefon'),
                @(57, 211.5, 'Geburtsdatum'), @(303, 211.5, 'Anzahl Personen'), @(57, 254, 'Essen'), @(57, 290, 'Ich bringe mit'),
                @(57, 325.5, 'Anmerkungen'), @(57, 454.5, 'Ort'), @(196, 454.5, 'Datum'), @(334, 454.5, 'Unterschrift'),
                @(57, 540, 'Anzahl'))
    foreach ($l in $labels) { [void]$c.AppendLine("BT /F1 8 Tf 0.3 0.4 0.6 rg $(F $l[0]) $(F (842 - $l[1])) Td ($($l[2])) Tj ET") }
    foreach ($l in @(@(73, 270.5, 'Fleisch'), @(140, 270.5, 'Vegetarisch'), @(228, 270.5, 'Vegan'), @(73, 306.5, 'Salat'),
                     @(131, 306.5, 'Kuchen'), @(200, 306.5, 'Getraenke'))) {
        [void]$c.AppendLine("BT /F1 10 Tf 0.11 0.15 0.2 rg $(F $l[0]) $(F (842 - $l[1])) Td ($($l[2])) Tj ET")
    }
    [void]$c.AppendLine('BT /F1 10 Tf 0.11 0.15 0.2 rg 14 TL 73 416 Td (Ich bin einverstanden, dass meine Angaben nur fuer die Organisation des Treffens) Tj T* (verwendet werden. *) Tj ET')
    [void]$c.AppendLine('0.5 w 0.3 0.4 0.6 RG 334 337 m 539 337 l S')
    [void]$c.AppendLine('BT /F1 8 Tf 0.3 0.4 0.6 rg 57 40 Td (Anmeldung) Tj ET')
    [void]$c.AppendLine('BT /F1 8 Tf 0.3 0.4 0.6 rg 497 40 Td (Seite 1 von 1) Tj ET')
    $content = $b.AddStream($c.ToString(), '')
    $b.Set($page, "<< /Type /Page /Parent $pages 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 $helv 0 R /F2 $helvBold 0 R >> >> /Contents $content 0 R /Annots [$(Refs $annots)] >>")
    $b.Set($pages, "<< /Type /Pages /Kids [$page 0 R] /Count 1 >>")
    $acro = $b.Add("<< /Fields [$(Refs $fields)] /DR $dr /DA (/Helv 0 Tf 0 g) >>")
    $b.Write($path, $b.Add("<< /Type /Catalog /Pages $pages 0 R /AcroForm $acro 0 R >>"))
}
if (Test-Wanted 'form-registration.pdf') { Write-RegistrationFormPdf (Join-Path $OutDir 'form-registration.pdf') }

# ---------------------------------------------------------------- scanned page with OCR text layer (decision 126)
# Made up for the tests instead of a real scan, which may not be shipped (third-party material). One A4 page like a scanned course handout: the page is a JPEG image
# (rendered here with System.Drawing at 300 dpi) and carries an invisible text layer (render mode 3) like the one
# scanner software writes, with the defects of real scans:
#   - stored landscape with /Rotate 270 (MediaBox 842 x 595), the image and text drawn through a rotation matrix;
#   - a large diagonal, semi-transparent watermark over the running text (part of the image, not text);
#   - every layer word has its own font size (8..11 pt, horizontally scaled to the word in the image);
#   - words under the watermark are missing in the layer (marked ~ below), others are misread (image^layer);
#   - a rotated margin note in the image that the layer turns into stray characters at x < 20 pt;
#   - labels in boxes left of the running text, a section sign the layer reads as "$" (%S^$).
# All text is made up for this file. Markers in the text: ~ word missing in the layer, * bold, a^b image a / layer b,
# | line break after the word, %S section sign (image only).

$scanBlocks = @(
    @{ X = 63; Y = 70; Bold = $true; Size = 11; Text = 'Kurs:' },
    @{ X = 160; Y = 70; Bold = $true; Size = 11; Text = 'Fahrradtechnik / Teil 2 / Bremsen' },
    @{ X = 63; Y = 82; Bold = $true; Size = 11; Text = 'Schwerpunkte: Arbeitsblatt' },
    @{ X = 163; Y = 104; Bold = $true; Text = '2. Felgenbremsen und Scheibenbremsen' },
    @{ X = 163; Y = 116; Text = 'Vor der Arbeit pruefen:' },
    @{ X = 163; Y = 136; Justify = $true; Text = 'Eine Felgenbremse arbeitet nur dann sicher, wenn die Bremsbelaege sauber an der Flanke der Felge anliegen und nicht am Reifen schleifen (Merkblatt 5, Nr. 593/18, Ausgabe 2019, 269 = Handbuch 2019, 723 [Belaege]; Merkblatt 3, Nr. 373/14 Rn 4, Ausgabe 2014, 661). Wer die Belaege tauscht, reinigt vorher die Felge mit einem trockenen Tuch und stellt den Abstand auf beiden Seiten gleich ein. Ein Rest von altem Fett auf der Flanke verlaengert den Bremsweg deutlich, besonders bei Regen und auf langen Abfahrten im Gebirge.' },
    @{ X = 163; Y = 222; Justify = $true; Text = 'Bevor neue Belaege montiert werden, kommt das Rad in den Montagestaender und beide Laufraeder werden ausgebaut, damit kein Schmutz von der Kette auf die Bremse faellt (Werkstattbuch, Kapitel 2, Abschnitt 59/18). Auch das Spannen des Bremszugs gelingt leichter, wenn der Hebel am Lenker vorher ganz geloest wurde und die Schraube am Bremsarm frei laeuft.' },
    @{ X = 163; Y = 296; Justify = $true; Text = 'Liegt ~dagegen ~das ~Werkzeug ~nur ~im ~Transportwagen, verrutscht,^verrutschK es bei jeder Fahrt, und die Schrauben verteilen sich am Boden, ~bis ~der ~Wagen ausgeraeumt^ausgeraeurnt ist oder die Kiste neu sortiert wurde (Handbuch 1993, 286). Hier hilft dann eine einfache Einteilung nach %S^$ 12.' },
    @{ X = 163; Y = 344; Bold = $true; Text = '3. Schwere Teile und Werkzeuge' },
    @{ X = 163; Y = 356; Justify = $true; Text = 'Ein schwerer Montagestaender^Montagesfaender bleibt am besten an seinem festen Platz und wird nur mit Hilfe bewegt (Merkblatt 2, Nr. 191/14 [Aufbau an der Wand]; Handbuch 1, Nr. 25/14, Ausgabe 2014, 433).' },
    @{ X = 163; Y = 390; Justify = $true; Text = 'Nach allgemeiner Erfahrung gilt das auch fuer ~Kompressoren und nicht nur bei PKW-| Anhaengern (Merkblatt 3, Nr. 373/14 Rn 4, Ausgabe 2014, 661; Handbuch 2, Rn 47).' },
    @{ X = 163; Y = 424; Text = '*~Verstauen in der Ecke hinter der Tuer ist dagegen keine gute Wahl.' },
    @{ X = 163; Y = 466; Bold = $true; Size = 12.5; Text = 'Einstellen einer Scheibenbremse am Vorderrad' },
    @{ X = 163; Y = 512; Justify = $true; Text = 'Ein Kunde bringt ein Rad mit schleifender Scheibe in die Werkstatt. Er wird durch den Meister beraten und noch vor der Probefahrt um etwas Geduld gebeten.' },
    @{ X = 163; Y = 566; Justify = $true; Text = 'Zuerst wird der Sattel der Bremse mit zwei Schrauben locker gehalten, dann zieht man den Hebel kraeftig und haelt ihn fest. In dieser Stellung richtet sich der Sattel von selbst mittig zur Scheibe aus. Danach werden die Schrauben abwechselnd und in kleinen Schritten angezogen, bis beide fest sitzen. Ein leises Schleifen in den ersten Minuten ist normal und verschwindet meist nach einigen kurzen Bremsungen auf ebener Strecke (Werkstattbuch, Kapitel 4, Abschnitt 182/08).' },
    @{ X = 163; Y = 650; Justify = $true; Text = '=> Offen ist nur noch, ob die Scheibe selbst verbogen ist. Wichtig sind hier vor allem die Faelle, in denen das Schleifen auch nach dem Einstellen bleibt. Dazu die Uebersicht auf der naechsten Seite.' },
    @{ X = 63; Y = 776; Size = 8; Text = 'Testdatei (Beispiel_Scan_01) Seite 9 von 18' },
    @{ X = 500; Y = 796; Size = 9; Text = '12' }
)
# Labels in boxes left of the running text (x, top, width, height, label, baseline).
$scanLabels = @(
    @(53, 450, 82, 30, 'Aufgabe 3:', 469),
    @(53, 500, 82, 30, 'Beispiel:', 519),
    @(53, 554, 82, 30, 'Ergebnis:', 573)
)
# Stray characters the scanner's OCR makes of the rotated margin note: (text, x, baseline).
$scanNoise = @(@('E', 9, 520), @('{}', 8, 556), @('C', 9.5, 598))

# Writes a scan: one page with a JPEG of the bitmap and the content stream (image and invisible text layer).
function Write-ScanDocument([string]$path, $bmp, [string]$pageBox, [string]$content, [string]$title) {
    $jpeg = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
    $params = New-Object Drawing.Imaging.EncoderParameters 1
    $params.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), ([long]85)
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, $jpeg, $params)
    $image = $ms.ToArray()
    $imgW = $bmp.Width; $imgH = $bmp.Height
    $bmp.Dispose()

    $objects = @(
        '<< /Type /Catalog /Pages 2 0 R >>',
        '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
        "<< /Type /Page /Parent 2 0 R $pageBox /Resources << /Font << /F1 4 0 R >> /XObject << /Im0 5 0 R >> >> /Contents 6 0 R >>",
        '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>',
        "<< /Type /XObject /Subtype /Image /Width $imgW /Height $imgH /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length $($image.Length) >>",
        "<< /Length $($content.Length) >>",
        "<< /Title ($title) /Producer (samples/New-SamplePdfs.ps1) >>"
    )
    $out = New-Object IO.MemoryStream
    $ascii = [Text.Encoding]::ASCII
    function Put([string]$s) { $bytes = $ascii.GetBytes($s); $out.Write($bytes, 0, $bytes.Length) }
    Put "%PDF-1.4`n"
    $offsets = @()
    for ($i = 0; $i -lt $objects.Count; $i++) {
        $offsets += $out.Position
        Put "$($i + 1) 0 obj`n$($objects[$i])`n"
        if ($i -eq 4) { Put "stream`n"; $out.Write($image, 0, $image.Length); Put "`nendstream`n" }
        if ($i -eq 5) { Put "stream`n$content`nendstream`n" }
        Put "endobj`n"
    }
    $xref = $out.Position
    Put "xref`n0 $($objects.Count + 1)`n0000000000 65535 f `n"
    foreach ($o in $offsets) { Put (('{0:D10} 00000 n ' -f $o) + "`n") }
    Put "trailer`n<< /Size $($objects.Count + 1) /Root 1 0 R /Info 7 0 R >>`nstartxref`n$xref`n%%EOF`n"
    [IO.File]::WriteAllBytes($path, $out.ToArray())
    Write-Host "$path (1 Seite, $([int]($out.Length / 1024)) KB)"
}

function Write-WatermarkScanPdf([string]$path) {
    Add-Type -AssemblyName System.Drawing
    $dpi = 300; $k = $dpi / 72
    $bmp = New-Object Drawing.Bitmap ([int][Math]::Round(595 * $k)), ([int][Math]::Round(842 * $k)), ([Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $bmp.SetResolution($dpi, $dpi)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.Clear([Drawing.Color]::White)
    $g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAlias
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($k, $k) # world units are points, y down
    $fmt = [Drawing.StringFormat]::GenericTypographic
    $black = [Drawing.Brushes]::Black
    $fonts = @{}
    function Get-ScanFont([bool]$bold, [double]$size) {
        $key = "$bold/$size"
        if (-not $fonts.ContainsKey($key)) {
            $style = if ($bold) { [Drawing.FontStyle]::Bold } else { [Drawing.FontStyle]::Regular }
            $fonts[$key] = New-Object Drawing.Font('Times New Roman', [single]$size, $style, [Drawing.GraphicsUnit]::Pixel)
        }
        return $fonts[$key]
    }

    # Lay out the words: Image text, layer text (or $null), bold, position (x, baseline), width, size.
    $placed = [Collections.Generic.List[object]]::new()
    foreach ($b in $scanBlocks) {
        $size = if ($b.Size) { [double]$b.Size } else { 10.5 }
        $lead = 1.12 * $size
        $right = 527
        $tokens = foreach ($t in $b.Text.Split(' ')) {
            $missing = $t.StartsWith('~'); if ($missing) { $t = $t.Substring(1) }
            $bold = [bool]$b.Bold -or $t.StartsWith('*'); if ($t.StartsWith('*')) { $t = $t.Substring(1) }
            $missing = $missing -or $t.StartsWith('~'); if ($t.StartsWith('~')) { $t = $t.Substring(1) }
            $break = $t.EndsWith('|'); if ($break) { $t = $t.Substring(0, $t.Length - 1) }
            $image = $t; $layer = $t
            if ($t.Contains('^')) { $image = $t.Split('^')[0]; $layer = $t.Split('^')[1] }
            $image = $image.Replace('%S', [string][char]0xA7)
            if ($missing) { $layer = $null }
            $font = Get-ScanFont $bold $size
            @{ Image = $image; Layer = $layer; Bold = $bold; Break = $break; Size = $size; Font = $font
               W = $g.MeasureString($image, $font, [Drawing.PointF]::Empty, $fmt).Width }
        }
        $space = 0.25 * $size
        $lines = [Collections.Generic.List[object]]::new()
        $line = [Collections.Generic.List[object]]::new(); $width = 0
        foreach ($t in $tokens) {
            if ($line.Count -gt 0 -and $b.Justify -and $width + $space + $t.W -gt $right - $b.X) { $lines.Add($line); $line = [Collections.Generic.List[object]]::new(); $width = 0 }
            if ($line.Count -gt 0) { $width += $space }
            $line.Add($t); $width += $t.W
            if ($t.Break) { $lines.Add($line); $line = [Collections.Generic.List[object]]::new(); $width = 0 }
        }
        if ($line.Count -gt 0) { $lines.Add($line) }
        for ($i = 0; $i -lt $lines.Count; $i++) {
            $l = $lines[$i]
            $natural = 0; foreach ($t in $l) { $natural += $t.W }
            $gap = $space
            if ($b.Justify -and $i -lt $lines.Count - 1 -and $l.Count -gt 1) { $gap = ($right - $b.X - $natural) / ($l.Count - 1) }
            $x = $b.X
            foreach ($t in $l) {
                $placed.Add(@{ Image = $t.Image; Layer = $t.Layer; Font = $t.Font; X = $x; Base = $b.Y + ($i * $lead); W = $t.W; Size = $t.Size })
                $x += $t.W + $gap
            }
        }
    }

    foreach ($p in $placed) {
        $f = $p.Font
        $ascent = $p.Size * $f.FontFamily.GetCellAscent($f.Style) / $f.FontFamily.GetEmHeight($f.Style)
        $g.DrawString($p.Image, $f, $black, [single]$p.X, [single]($p.Base - $ascent), $fmt)
    }

    # Rule under the header, label boxes.
    $pen = New-Object Drawing.Pen ([Drawing.Color]::Black), 0.8
    $g.DrawLine($pen, 63, 87, 527, 87)
    $labelFont = Get-ScanFont $true 11
    foreach ($l in $scanLabels) {
        $g.DrawRectangle($pen, [single]$l[0], [single]$l[1], [single]$l[2], [single]$l[3])
        $w = $g.MeasureString($l[4], $labelFont, [Drawing.PointF]::Empty, $fmt).Width
        $ascent = 11 * $labelFont.FontFamily.GetCellAscent($labelFont.Style) / $labelFont.FontFamily.GetEmHeight($labelFont.Style)
        $x = $l[0] + ($l[2] - $w) / 2
        $g.DrawString($l[4], $labelFont, $black, [single]$x, [single]($l[5] - $ascent), $fmt)
        $placed.Add(@{ Image = $l[4]; Layer = $l[4]; Font = $labelFont; X = $x; Base = $l[5]; W = $w; Size = 11 })
    }

    # Rotated margin note (reads bottom to top), small and gray.
    $state = $g.Save()
    $g.TranslateTransform(16, 640); $g.RotateTransform(-90)
    $g.DrawString('Testdatei - frei erfunden, kein Original', (Get-ScanFont $false 7.5), (New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(110, 110, 110))), 0, 0, $fmt)
    $g.Restore($state)

    # Diagonal, semi-transparent watermark over the running text.
    $state = $g.Save()
    $wmFont = New-Object Drawing.Font('Arial', [single]90, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
    $wmSize = $g.MeasureString('MUSTER', $wmFont, [Drawing.PointF]::Empty, $fmt)
    $g.TranslateTransform(345, 390); $g.RotateTransform(-40)
    $g.DrawString('MUSTER', $wmFont, (New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(95, 90, 90, 90))), [single](-$wmSize.Width / 2), [single](-$wmSize.Height / 2), $fmt)
    $g.Restore($state)
    $g.Dispose()

    # Invisible text layer: one text object per word, own size, horizontally scaled to the word in the image.
    $rnd = [Random]::new(108)
    $c = [Text.StringBuilder]::new()
    [void]$c.AppendLine('q 0 -1 1 0 0 595 cm') # portrait page (595 x 842, y up) onto the landscape MediaBox
    [void]$c.AppendLine('q 595 0 0 842 0 0 cm /Im0 Do Q')
    [void]$c.AppendLine('BT 3 Tr')
    $words = @($placed | Where-Object { $null -ne $_.Layer } | ForEach-Object { , @($_.Layer, $_.X, $_.Base, $_.W) }) + @($scanNoise | ForEach-Object { , @($_[0], $_[1], $_[2], 0) })
    foreach ($wd in $words) {
        $size = 8 + ($rnd.Next(0, 13) * 0.25)
        $natural = Get-HelvWidth $wd[0] $size
        $scale = if ($wd[3] -gt 0) { 100 * $wd[3] / $natural } else { 100 }
        [void]$c.AppendLine("/F1 $(F $size) Tf $(F $scale) Tz 1 0 0 1 $(F $wd[1]) $(F (842 - $wd[2])) Tm ($(EscapePdf $wd[0])) Tj")
    }
    [void]$c.AppendLine('ET Q')
    $content = $c.ToString()

    Write-ScanDocument $path $bmp '/MediaBox [0 0 842 595] /Rotate 270' $content 'Scan mit Wasserzeichen, Testdatei'
}

if (Test-Wanted 'watermark-scan.pdf') { Write-WatermarkScanPdf (Join-Path $OutDir 'watermark-scan.pdf') }

# ---------------------------------------------------------------- scan with section signs (decisions 158, 159)
# A scanned page of a made-up legal handout. Windows OCR has no section sign: in Arial it reads "S", in Times New Roman it
# leaves the sign out. The invisible layer has the defects of scanner software, too. Markers as above: %S section sign,
# a^b image a / layer b, ~ word missing in the layer. "SS 2026" and "S. 12" must stay what they are.
$sectionBlocks = @(
    @{ Font = 'Arial'; Lines = @(
        'Allgemeines Schuldrecht, Arbeitsblatt zur Vorlesung im SS 2026',
        'Nach %S^S 1 Satz 2 gilt diese Regel nicht mehr.',
        'Die %S%S^SS 3 ff. sind hier ebenfalls anzuwenden.',
        'Der Anspruch aus %S^S 433 Abs. 1 BGB besteht weiterhin.',
        'Weitere Hinweise dazu stehen auf S. 12 im Skript.') },
    @{ Font = 'Times New Roman'; Lines = @(
        'Vergleiche dazu auch ~%S%S 280, 281 BGB und ~%S 8 StVO.',
        'Der Anspruch aus ~%S 985 BGB richtet sich gegen den Besitzer.',
        'Die Regeln der ~%S%S 929 ff. BGB gelten auch in diesem Fall.',
        'Einzelheiten folgen im SS 2026 und auf S. 14 im Skript.') }
)

function Write-SectionScanPdf([string]$path) {
    Add-Type -AssemblyName System.Drawing
    $dpi = 300; $k = $dpi / 72
    $bmp = New-Object Drawing.Bitmap ([int][Math]::Round(595 * $k)), ([int][Math]::Round(842 * $k)), ([Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $bmp.SetResolution($dpi, $dpi)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.Clear([Drawing.Color]::White)
    $g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAlias
    $g.ScaleTransform($k, $k) # world units are points, y down
    $fmt = [Drawing.StringFormat]::GenericTypographic
    $c = [Text.StringBuilder]::new()
    [void]$c.AppendLine('q 595 0 0 842 0 0 cm /Im0 Do Q')
    [void]$c.AppendLine('BT 3 Tr')
    $size = 11
    $base = 90
    foreach ($b in $sectionBlocks) {
        $font = New-Object Drawing.Font($b.Font, [single]$size, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
        $ascent = $size * $font.FontFamily.GetCellAscent($font.Style) / $font.FontFamily.GetEmHeight($font.Style)
        foreach ($line in $b.Lines) {
            $x = 70
            foreach ($t in $line.Split(' ')) {
                $missing = $t.StartsWith('~'); if ($missing) { $t = $t.Substring(1) }
                $image = $t; $layer = $t
                if ($t.Contains('^')) { $image = $t.Split('^')[0]; $layer = $t.Split('^')[1] }
                $image = $image.Replace('%S', [string][char]0xA7)
                $w = $g.MeasureString($image, $font, [Drawing.PointF]::Empty, $fmt).Width
                $g.DrawString($image, $font, [Drawing.Brushes]::Black, [single]$x, [single]($base - $ascent), $fmt)
                if (-not $missing) {
                    $scale = 100 * $w / (Get-HelvWidth $layer $size)
                    [void]$c.AppendLine("/F1 $(F $size) Tf $(F $scale) Tz 1 0 0 1 $(F $x) $(F (842 - $base)) Tm ($(EscapePdf $layer)) Tj")
                }
                $x += $w + (0.28 * $size)
            }
            $base += 18
        }
        $base += 18
    }
    $g.Dispose()
    [void]$c.AppendLine('ET')
    Write-ScanDocument $path $bmp '/MediaBox [0 0 595 842]' $c.ToString() 'Scan mit Paragrafenzeichen, Testdatei'
}

if (Test-Wanted 'section-scan.pdf') { Write-SectionScanPdf (Join-Path $OutDir 'section-scan.pdf') }
