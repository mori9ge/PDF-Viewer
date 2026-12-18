<#
.SYNOPSIS
  Erzeugt AppIcon.ico (Programmsymbol) aus AppIcon.png.

.DESCRIPTION
  Die Vorlage ist ein quadratisches PNG mit Transparenz (mindestens 256 × 256). Das Skript skaliert es mit
  GDI+ (System.Drawing, Teil von Windows) auf die Größen, die Windows für Titelleiste, Taskleiste, Alt+Tab,
  Task-Manager und Explorer verwendet, und schreibt alle als PNG-Einträge in eine ICO-Datei (ab Windows Vista
  unterstützt). Danach neu bauen: Die EXE bettet AppIcon.ico über <ApplicationIcon> ein.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File src/PdfViewer.App/Assets/New-AppIcon.ps1
#>
param(
    [string]$Source = (Join-Path $PSScriptRoot 'AppIcon.png'),
    [string]$Target = (Join-Path $PSScriptRoot 'AppIcon.ico')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
$master = [System.Drawing.Bitmap]::FromFile((Resolve-Path $Source))
try {
    if ($master.Width -ne $master.Height -or $master.Width -lt 256) {
        throw "Die Vorlage muss quadratisch und mindestens 256 × 256 groß sein ($($master.Width) × $($master.Height))."
    }

    $frames = foreach ($size in $sizes) {
        $bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear([System.Drawing.Color]::Transparent)
            $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
            $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $graphics.DrawImage($master, (New-Object System.Drawing.Rectangle 0, 0, $size, $size))
        }
        finally {
            $graphics.Dispose()
        }

        $stream = New-Object System.IO.MemoryStream
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $bitmap.Dispose()
        [pscustomobject]@{ Size = $size; Bytes = $stream.ToArray() }
    }
}
finally {
    $master.Dispose()
}

# ICONDIR (6 bytes), one ICONDIRENTRY (16 bytes) per frame, then the PNG data.
$file = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter $file
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($frame in $frames) {
    $dimension = if ($frame.Size -ge 256) { 0 } else { $frame.Size }
    $writer.Write([byte]$dimension)
    $writer.Write([byte]$dimension)
    $writer.Write([byte]0)      # no palette
    $writer.Write([byte]0)      # reserved
    $writer.Write([uint16]1)    # color planes
    $writer.Write([uint16]32)   # bits per pixel
    $writer.Write([uint32]$frame.Bytes.Length)
    $writer.Write([uint32]$offset)
    $offset += $frame.Bytes.Length
}
foreach ($frame in $frames) {
    $writer.Write($frame.Bytes)
}
$writer.Flush()
[System.IO.File]::WriteAllBytes($Target, $file.ToArray())
$writer.Dispose()

Write-Host ("{0} geschrieben: {1} Größen ({2}), {3:N0} Bytes" -f $Target, $frames.Count, ($sizes -join ', '), (Get-Item $Target).Length)
