$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$pngPath = Join-Path $PSScriptRoot "..\src\Unbinder.App\Unbinder-Icon.png"
$icoPath = Join-Path $PSScriptRoot "..\src\Unbinder.App\Unbinder-Icon.ico"

$image = [System.Drawing.Image]::FromFile([System.IO.Path]::GetFullPath($pngPath))
try {
    $bitmap = New-Object System.Drawing.Bitmap(256, 256)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear([System.Drawing.Color]::Transparent)
            $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $graphics.DrawImage($image, 0, 0, 256, 256)
        }
        finally { $graphics.Dispose() }

        $stream = New-Object System.IO.MemoryStream
        try {
            $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
            $pngBytes = $stream.ToArray()
        }
        finally { $stream.Dispose() }

        $ico = New-Object System.IO.MemoryStream
        try {
            $writer = New-Object System.IO.BinaryWriter($ico)
            $writer.Write([UInt16]0)
            $writer.Write([UInt16]1)
            $writer.Write([UInt16]1)
            $writer.Write([Byte]0)
            $writer.Write([Byte]0)
            $writer.Write([Byte]0)
            $writer.Write([Byte]0)
            $writer.Write([UInt16]1)
            $writer.Write([UInt16]32)
            $writer.Write([UInt32]$pngBytes.Length)
            $writer.Write([UInt32]22)
            $writer.Write($pngBytes)
            $writer.Flush()
            [System.IO.File]::WriteAllBytes([System.IO.Path]::GetFullPath($icoPath), $ico.ToArray())
        }
        finally { $ico.Dispose() }
    }
    finally { $bitmap.Dispose() }
}
finally { $image.Dispose() }

Write-Host "Generated $icoPath"
