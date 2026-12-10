<#
    Generates the dev-channel tile assets and window icon by stamping a small badge
    on the release artwork. Run it after the release logos change, then commit
    Images/Dev and Logo.Dev.ico.
#>
[CmdletBinding()]
param(
    [string]$SourceDir,
    [string]$DestinationDir,
    [string]$IconSource,
    [string]$IconOutput
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$packageDir = Join-Path $root 'src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3 (Package)'
$appDir = Join-Path $root 'src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3'

if (-not $SourceDir) { $SourceDir = Join-Path $packageDir 'Images' }
if (-not $DestinationDir) { $DestinationDir = Join-Path $SourceDir 'Dev' }
if (-not $IconSource) { $IconSource = Join-Path $appDir 'Logo.ico' }
if (-not $IconOutput) { $IconOutput = Join-Path $appDir 'Logo.Dev.ico' }

New-Item -ItemType Directory -Force -Path $DestinationDir | Out-Null

$badgeFill = [System.Drawing.Color]::FromArgb(235, 26, 26, 26)
$badgeBorder = [System.Drawing.Color]::FromArgb(255, 255, 185, 0)
$badgeText = [System.Drawing.Color]::White

function Get-OpaqueBounds([System.Drawing.Bitmap]$bitmap, [int]$step) {
    $minX = $bitmap.Width
    $minY = $bitmap.Height
    $maxX = -1
    $maxY = -1

    for ($y = 0; $y -lt $bitmap.Height; $y += $step) {
        for ($x = 0; $x -lt $bitmap.Width; $x += $step) {
            if ($bitmap.GetPixel($x, $y).A -gt 8) {
                if ($x -lt $minX) { $minX = $x }
                if ($y -lt $minY) { $minY = $y }
                if ($x -gt $maxX) { $maxX = $x }
                if ($y -gt $maxY) { $maxY = $y }
            }
        }
    }

    if ($maxX -lt 0) { return $null }

    $maxX = [Math]::Min($bitmap.Width - 1, $maxX + $step - 1)
    $maxY = [Math]::Min($bitmap.Height - 1, $maxY + $step - 1)
    return [System.Drawing.Rectangle]::FromLTRB($minX, $minY, $maxX, $maxY)
}

function New-RoundedPath([System.Drawing.RectangleF]$rect, [float]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $diameter, $diameter, 180, 90)
    $path.AddArc($rect.Right - $diameter, $rect.Y, $diameter, $diameter, 270, 90)
    $path.AddArc($rect.Right - $diameter, $rect.Bottom - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function Add-DevDot([System.Drawing.Graphics]$graphics, [System.Drawing.Rectangle]$bounds) {
    $diameter = [Math]::Max(4, [int]([Math]::Min($bounds.Width, $bounds.Height) * 0.22))
    $inset = [Math]::Max(1, [int]($diameter * 0.15))
    $x = $bounds.Right - $inset - $diameter
    $y = $bounds.Top + $inset

    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 122, 0))
    $graphics.FillEllipse($brush, $x, $y, $diameter, $diameter)
    $brush.Dispose()
}

function Add-DevBadge([System.Drawing.Graphics]$graphics, [System.Drawing.Rectangle]$bounds,
    [bool]$compact) {
    $width = $bounds.Width
    $height = $bounds.Height

    if ($compact) {
        $size = [Math]::Max(6, [int]([Math]::Min($width, $height) * 0.42))
        $points = @(
            (New-Object System.Drawing.PointF (($bounds.Right - $size), $bounds.Bottom)),
            (New-Object System.Drawing.PointF ($bounds.Right, ($bounds.Bottom - $size))),
            (New-Object System.Drawing.PointF ($bounds.Right, $bounds.Bottom))
        )
        $graphics.FillPolygon((New-Object System.Drawing.SolidBrush $badgeFill), $points)
        return
    }

    $badgeHeight = [Math]::Max(8, [int]($height * 0.17))
    $badgeWidth = [int]($badgeHeight * 2.2)
    $inset = [Math]::Max(1, [int]([Math]::Min($width, $height) * 0.015))
    $radius = $badgeHeight / 2

    $rect = New-Object System.Drawing.RectangleF (
        ($bounds.Right - $inset - $badgeWidth),
        ($bounds.Bottom - $inset - $badgeHeight),
        $badgeWidth,
        $badgeHeight
    )

    $path = New-RoundedPath $rect $radius
    $graphics.FillPath((New-Object System.Drawing.SolidBrush $badgeFill), $path)
    $borderWidth = [Math]::Max(1, [int]($badgeHeight * 0.06))
    $graphics.DrawPath((New-Object System.Drawing.Pen $badgeBorder, $borderWidth), $path)

    $fontSize = [Math]::Max(5, $badgeHeight * 0.62)
    $font = New-Object System.Drawing.Font 'Segoe UI', $fontSize, ([System.Drawing.FontStyle]::Bold),
        ([System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = [System.Drawing.StringAlignment]::Center
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center

    $textRect = New-Object System.Drawing.RectangleF ($rect.X), ($rect.Y - ($badgeHeight * 0.04)),
        $rect.Width, $rect.Height
    $graphics.DrawString('DEV', $font, (New-Object System.Drawing.SolidBrush $badgeText), $textRect, $format)

    $font.Dispose()
    $format.Dispose()
    $path.Dispose()
}

function Get-OrangeBounds([System.Drawing.Bitmap]$bitmap, [int]$step) {
    $minX = $bitmap.Width
    $minY = $bitmap.Height
    $maxX = -1
    $maxY = -1

    for ($y = 0; $y -lt $bitmap.Height; $y += $step) {
        for ($x = 0; $x -lt $bitmap.Width; $x += $step) {
            $color = $bitmap.GetPixel($x, $y)
            if ($color.A -gt 128 -and $color.R -gt 180 -and $color.G -gt 90 -and
                $color.G -lt 230 -and $color.B -lt 140) {
                if ($x -lt $minX) { $minX = $x }
                if ($y -lt $minY) { $minY = $y }
                if ($x -gt $maxX) { $maxX = $x }
                if ($y -gt $maxY) { $maxY = $y }
            }
        }
    }

    if ($maxX -lt 0) { return $null }

    $maxX = [Math]::Min($bitmap.Width - 1, $maxX + $step - 1)
    $maxY = [Math]::Min($bitmap.Height - 1, $maxY + $step - 1)
    return [System.Drawing.Rectangle]::FromLTRB($minX, $minY, $maxX, $maxY)
}

function Add-DevBadgeToBitmap([System.Drawing.Bitmap]$bitmap) {
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

    $step = if ($bitmap.Width -le 64) { 1 } else { 4 }
    $bounds = Get-OrangeBounds $bitmap $step
    if ($null -eq $bounds) { $bounds = Get-OpaqueBounds $bitmap $step }
    if ($null -eq $bounds) { $bounds = New-Object System.Drawing.Rectangle 0, 0, $bitmap.Width, $bitmap.Height }

    $compact = [Math]::Min($bounds.Width, $bounds.Height) -lt 48
    Add-DevBadge $graphics $bounds $compact

    $graphics.Dispose()
}

function Add-DevDotToBitmap([System.Drawing.Bitmap]$bitmap) {
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

    $step = if ($bitmap.Width -le 64) { 1 } else { 4 }
    $bounds = Get-OrangeBounds $bitmap $step
    if ($null -eq $bounds) { $bounds = Get-OpaqueBounds $bitmap $step }
    if ($null -eq $bounds) { $bounds = New-Object System.Drawing.Rectangle 0, 0, $bitmap.Width, $bitmap.Height }

    Add-DevDot $graphics $bounds
    $graphics.Dispose()
}

function Write-IcoFile([System.Drawing.Bitmap]$base, [string]$path) {
    $sizes = @(16, 24, 32, 48, 64, 128, 256)
    $images = @()
    foreach ($size in $sizes) {
        $resized = New-Object System.Drawing.Bitmap $size, $size,
            ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($resized)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.DrawImage($base, 0, 0, $size, $size)
        $g.Dispose()

        $stream = New-Object System.IO.MemoryStream
        $resized.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $images += ,@($size, $stream.ToArray())
        $stream.Dispose()
        $resized.Dispose()
    }

    $output = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter $output
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$images.Count)

    $offset = 6 + (16 * $images.Count)
    foreach ($image in $images) {
        $size = [int]$image[0]
        $data = [byte[]]$image[1]
        $dimension = if ($size -ge 256) { 0 } else { $size }
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$data.Length)
        $writer.Write([uint32]$offset)
        $offset += $data.Length
    }

    foreach ($image in $images) {
        $writer.Write([byte[]]$image[1])
    }

    $writer.Flush()
    [System.IO.File]::WriteAllBytes($path, $output.ToArray())
    $writer.Dispose()
    $output.Dispose()
}

function New-DevIco([string]$sourcePath, [string]$destinationPath, [switch]$Dot) {
    $source = [System.Drawing.Bitmap]::FromFile($sourcePath)
    try {
        $base = New-Object System.Drawing.Bitmap 256, 256, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [System.Drawing.Graphics]::FromImage($base)
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.DrawImage($source, 0, 0, 256, 256)
        $graphics.Dispose()

        if ($Dot) {
            Add-DevDotToBitmap $base
        }
        else {
            Add-DevBadgeToBitmap $base
        }

        Write-IcoFile $base $destinationPath
        $base.Dispose()
    }
    finally {
        $source.Dispose()
    }
}

function New-DevAboutImage([string]$sourcePath, [string]$destinationPath, [int]$size = 512) {
    $source = [System.Drawing.Bitmap]::FromFile($sourcePath)
    try {
        $canvas = New-Object System.Drawing.Bitmap $size, $size,
            ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [System.Drawing.Graphics]::FromImage($canvas)
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.DrawImage($source, 0, 0, $size, $size)
        $graphics.Dispose()

        Add-DevBadgeToBitmap $canvas
        $canvas.Save($destinationPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $canvas.Dispose()
    }
    finally {
        $source.Dispose()
    }
}

function New-DevPng([string]$sourcePath, [string]$destinationPath) {
    $source = [System.Drawing.Bitmap]::FromFile($sourcePath)
    try {
        $canvas = New-Object System.Drawing.Bitmap $source.Width, $source.Height,
            ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [System.Drawing.Graphics]::FromImage($canvas)
        $graphics.DrawImage($source, 0, 0, $source.Width, $source.Height)
        $graphics.Dispose()

        Add-DevBadgeToBitmap $canvas
        $canvas.Save($destinationPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $canvas.Dispose()
    }
    finally {
        $source.Dispose()
    }
}

Get-ChildItem -LiteralPath $SourceDir -Filter '*.png' |
    Where-Object { $_.Name -ne 'StoreLogo.backup.png' -and $_.Name -ne 'LargeTile.scale-400.png' } |
    ForEach-Object {
        $destination = Join-Path $DestinationDir $_.Name
        New-DevPng $_.FullName $destination
        Write-Host "Created $($_.Name)"
    }

# Window/taskbar/EXE icon: full DEV badge.
New-DevIco $IconSource $IconOutput

# About page logo: DEV badge, sized for the About header.
$assetsDir = Join-Path $appDir 'Assets'
New-DevAboutImage (Join-Path $assetsDir 'Logo.png') (Join-Path $assetsDir 'Logo.Dev.png')

# System tray: a small orange dot, readable at 16 px.
New-DevIco (Join-Path $assetsDir 'Logo.ico') (Join-Path $assetsDir 'Logo.Dev.ico') -Dot
New-DevIco (Join-Path $assetsDir 'LogoWhite.ico') (Join-Path $assetsDir 'LogoWhite.Dev.ico') -Dot
New-DevIco (Join-Path $assetsDir 'LogoBlack.ico') (Join-Path $assetsDir 'LogoBlack.Dev.ico') -Dot

Write-Host "Generated dev tile assets in $DestinationDir"
Write-Host "Generated dev icon at $IconOutput"
Write-Host "Generated About logo at $assetsDir\Logo.Dev.png"
Write-Host "Generated tray icons at $assetsDir\Logo*.Dev.ico"
