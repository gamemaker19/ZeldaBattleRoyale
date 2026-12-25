# Creates the game's exe icons from its window icon (assets/images/icon.png): icon.ico for Windows and icon.icns for Mac.
# The window icon is padded to a 24x24 square, so it should keep its art centered on the sword rather than its shadow. 24 and 48 (Windows' taskbar sizes) scale by a whole number,
# keeping the pixel art sharp; other sizes use nearest neighbor too, whose uneven pixels are only noticeable at 32
$sourcePath = "$PSScriptRoot\..\..\assets\images\icon.png"
$canvasSize = 24
$basePath = Join-Path ([System.IO.Path]::GetTempPath()) "zbr_icon_base.png"

magick $sourcePath -background none -gravity center -extent "$($canvasSize)x$($canvasSize)" $basePath

magick $basePath `
    '(' -clone 0 -filter point -resize 256x256 ')' `
    '(' -clone 0 -filter point -resize 48x48 ')' `
    '(' -clone 0 -filter point -resize 32x32 ')' `
    '(' -clone 0 ')' `
    '(' -clone 0 -filter box -resize 16x16 ')' `
    -delete 0 -type TrueColorAlpha "$PSScriptRoot\icon.ico"

# ImageMagick can't write .icns, so the PNGs are packed by hand.
# An .icns file is a big-endian 'icns' header followed by chunks of type + length + PNG data
Add-Type -AssemblyName System.Drawing

$source = [System.Drawing.Image]::FromFile($basePath)
$chunkTypes = [ordered]@{ 'ic07' = 128; 'ic08' = 256; 'ic09' = 512; 'ic10' = 1024 }

function Get-BigEndianBytes([int]$value) {
    $bytes = [BitConverter]::GetBytes($value)
    [Array]::Reverse($bytes)
    return $bytes
}

$chunks = New-Object System.IO.MemoryStream
foreach ($chunkType in $chunkTypes.Keys) {
    $size = $chunkTypes[$chunkType]
    $bitmap = New-Object System.Drawing.Bitmap $size, $size
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    # Nearest neighbor keeps the pixel art sharp, and the half pixel offset stops it shifting the image by half a source pixel
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $graphics.DrawImage($source, 0, 0, $size, $size)
    $graphics.Dispose()

    $png = New-Object System.IO.MemoryStream
    $bitmap.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()

    $chunks.Write([Text.Encoding]::ASCII.GetBytes($chunkType), 0, 4)
    $chunks.Write((Get-BigEndianBytes ($png.Length + 8)), 0, 4)
    $png.WriteTo($chunks)
}
$source.Dispose()
Remove-Item $basePath

$icns = New-Object System.IO.MemoryStream
$icns.Write([Text.Encoding]::ASCII.GetBytes('icns'), 0, 4)
$icns.Write((Get-BigEndianBytes ($chunks.Length + 8)), 0, 4)
$chunks.WriteTo($icns)
[System.IO.File]::WriteAllBytes("$PSScriptRoot\icon.icns", $icns.ToArray())
