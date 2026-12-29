<#
    Generates the dev-channel tile assets, window icon, About logo and tray icons by
    stamping a DEV badge on the release artwork. Run it after the release logos change,
    then commit Images/Dev, Logo.Dev.ico and Assets/Logos/Logo*.Dev.*.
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

$badgeFill = [System.Drawing.Color]::FromArgb(245, 28, 28, 28)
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

function Get-ArtworkBounds([System.Drawing.Bitmap]$bitmap) {
    $step = if ($bitmap.Width -le 64) { 1 } else { 4 }
    $bounds = Get-OrangeBounds $bitmap $step
    if ($null -eq $bounds) { $bounds = Get-OpaqueBounds $bitmap $step }
    if ($null -eq $bounds) { $bounds = New-Object System.Drawing.Rectangle 0, 0, $bitmap.Width, $bitmap.Height }
    return $bounds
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

# Draws the same badge at every size so the tray, Start menu and About page marks match:
# a dark pill with an amber outline, with the DEV label added whenever it can be read.
function Add-DevBadge([System.Drawing.Graphics]$graphics, [System.Drawing.Rectangle]$bounds) {
    $width = $bounds.Width
    $height = $bounds.Height
    $minDimension = [Math]::Min($width, $height)

    $badgeHeight = [Math]::Max(5, [int][Math]::Round($minDimension * 0.28))
    $badgeWidth = [int][Math]::Round($badgeHeight * 2.4)
    $inset = [Math]::Max(1, [int][Math]::Round($minDimension * 0.02))
    $radius = $badgeHeight / 2

    $rect = New-Object System.Drawing.RectangleF (
        ($bounds.Right - $inset - $badgeWidth),
        ($bounds.Bottom - $inset - $badgeHeight),
        $badgeWidth,
        $badgeHeight
    )

    $path = New-RoundedPath $rect $radius
    $graphics.FillPath((New-Object System.Drawing.SolidBrush $badgeFill), $path)
    $borderWidth = [Math]::Max(1, [int][Math]::Round($badgeHeight * 0.09))
    $graphics.DrawPath((New-Object System.Drawing.Pen $badgeBorder, $borderWidth), $path)

    if ($badgeHeight -ge 10) {
        $fontSize = $badgeHeight * 0.64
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
    }

    $path.Dispose()
}

function Add-DevBadgeToBitmap([System.Drawing.Bitmap]$bitmap) {
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

    Add-DevBadge $graphics (Get-ArtworkBounds $bitmap)

    $graphics.Dispose()
}

function New-ScaledBitmap([System.Drawing.Bitmap]$source, [int]$width, [int]$height) {
    $canvas = New-Object System.Drawing.Bitmap $width, $height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($canvas)
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.DrawImage($source, 0, 0, $width, $height)
    $graphics.Dispose()
    return $canvas
}

function Write-IcoFile([array]$frames, [string]$path) {
    $output = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter $output
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)

    $offset = 6 + (16 * $frames.Count)
    foreach ($frame in $frames) {
        $size = [int]$frame[0]
        $data = [byte[]]$frame[1]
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

    foreach ($frame in $frames) {
        $writer.Write([byte[]]$frame[1])
    }

    $writer.Flush()
    [System.IO.File]::WriteAllBytes($path, $output.ToArray())
    $writer.Dispose()
    $output.Dispose()
}

# Frames are badged at their own size so the small sizes stay crisp.
function New-DevIco([string]$sourcePath, [string]$destinationPath) {
    $source = [System.Drawing.Bitmap]::FromFile($sourcePath)
    try {
        $frames = @()
        foreach ($size in @(16, 24, 32, 48, 64, 128, 256)) {
            $frame = New-ScaledBitmap $source $size $size
            Add-DevBadgeToBitmap $frame

            $stream = New-Object System.IO.MemoryStream
            $frame.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
            $frames += ,@($size, $stream.ToArray())

            $stream.Dispose()
            $frame.Dispose()
        }

        Write-IcoFile $frames $destinationPath
    }
    finally {
        $source.Dispose()
    }
}

function New-DevAboutImage([string]$sourcePath, [string]$destinationPath, [int]$size = 512) {
    $source = [System.Drawing.Bitmap]::FromFile($sourcePath)
    try {
        $canvas = New-ScaledBitmap $source $size $size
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
        $canvas = New-ScaledBitmap $source $source.Width $source.Height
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

# Window/taskbar/EXE icon.
New-DevIco $IconSource $IconOutput

# About page logo.
$assetsDir = Join-Path $appDir 'Assets/Logos'
New-DevAboutImage (Join-Path $assetsDir 'Logo.png') (Join-Path $assetsDir 'Logo.Dev.png')

# System tray: same badge, monochrome variants included.
New-DevIco (Join-Path $assetsDir 'Logo.ico') (Join-Path $assetsDir 'Logo.Dev.ico')
New-DevIco (Join-Path $assetsDir 'LogoWhite.ico') (Join-Path $assetsDir 'LogoWhite.Dev.ico')
New-DevIco (Join-Path $assetsDir 'LogoBlack.ico') (Join-Path $assetsDir 'LogoBlack.Dev.ico')

Write-Host "Generated dev tile assets in $DestinationDir"
Write-Host "Generated dev icon at $IconOutput"
Write-Host "Generated About logo at $assetsDir\Logo.Dev.png"
Write-Host "Generated tray icons at $assetsDir\Logo*.Dev.ico"
