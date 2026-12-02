<#
.SYNOPSIS
    Regenerates every logo-derived file from the single definition in Brand.ps1.

.DESCRIPTION
    Outputs (all relative to the repository root):

      assets\Steerium.ico                          7-size Windows icon (16..256)
      assets\brand\steerium-icon.svg               tile + mark, scalable
      assets\brand\steerium-mark.svg               the mark alone, seagreen, transparent
      assets\brand\steerium-icon-512.png           store / social avatar
      assets\brand\steerium-banner.png             README hero (1600x480)
      assets\brand\steerium-social-preview.png     GitHub social preview (1280x640)
      installer\wizard-images\*.bmp                Inno Setup wizard art at 100/150/200 %
      android\app\src\main\res\drawable\ic_launcher_foreground.xml
      android\app\src\main\res\drawable\ic_launcher_background.xml
      android\app\src\main\res\drawable\ic_wordmark.xml

    Written in GDI+ rather than shipped as binary blobs so the mark can be tuned
    in Brand.ps1 and everything follows. Needs only Windows PowerShell 5.1.

.PARAMETER Only
    Limit the run to one group: icon, svg, banner, wizard or android. Default: all.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File installer\Generate-Brand.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('all', 'icon', 'svg', 'banner', 'wizard', 'android')]
    [string]$Only = 'all',
    [string]$WizardOutputDir
)

$ErrorActionPreference = 'Stop'
$scriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$repo = (Resolve-Path (Join-Path $scriptDir '..')).Path
. (Join-Path $scriptDir 'Brand.ps1')

function Want($group) { $Only -eq 'all' -or $Only -eq $group }
function Ensure-Dir($p) { if (-not (Test-Path $p)) { New-Item -ItemType Directory -Path $p -Force | Out-Null } }
function Write-Utf8 {
    param([string]$Path, [string]$Text)
    Ensure-Dir (Split-Path $Path -Parent)
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}
function Save-Png { param($Bmp, [string]$Path) Ensure-Dir (Split-Path $Path -Parent); $Bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png) }
function New-Canvas {
    param([int]$W, [int]$H)
    $bmp = New-Object System.Drawing.Bitmap($W, $H, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    [pscustomobject]@{ Bmp = $bmp; G = $g }
}

# ------------------------------------------------------------------- shared ----
function Get-Font {
    param([string[]]$Families, [double]$Px, [System.Drawing.FontStyle]$Style = [System.Drawing.FontStyle]::Regular)
    $installed = [System.Drawing.FontFamily]::Families | ForEach-Object { $_.Name }
    foreach ($f in $Families) {
        if ($installed -contains $f) {
            return New-Object System.Drawing.Font($f, [float]$Px, $Style, [System.Drawing.GraphicsUnit]::Pixel)
        }
    }
    New-Object System.Drawing.Font('Arial', [float]$Px, $Style, [System.Drawing.GraphicsUnit]::Pixel)
}
$DisplayFonts = @('Bahnschrift SemiBold Condensed', 'Bahnschrift SemiBold', 'Segoe UI Black', 'Segoe UI Semibold')
$BodyFonts = @('Segoe UI Variable Text', 'Segoe UI', 'Arial')
$MonoFonts = @('Cascadia Mono', 'Consolas', 'Courier New')

function Get-FittedFont {
    # Largest font (stepping down from $Px) whose rendering of $Text fits $MaxWidth.
    param($G, [string[]]$Families, [string]$Text, [double]$Px, [double]$MaxWidth, [System.Drawing.FontStyle]$Style = [System.Drawing.FontStyle]::Regular)
    $f = Get-Font $Families $Px $Style
    while ($G.MeasureString($Text, $f).Width -gt $MaxWidth -and $f.Size -gt 8) {
        $px2 = $f.Size * 0.95
        $f.Dispose()
        $f = Get-Font $Families $px2 $Style
    }
    $f
}

function Fill-Glow {
    # A soft radial glow - GDI+ has no blur, so a path gradient stands in for one.
    param($G, [double]$Cx, [double]$Cy, [double]$Radius, [System.Drawing.Color]$Color, [int]$Alpha)
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddEllipse([float]($Cx - $Radius), [float]($Cy - $Radius), [float](2 * $Radius), [float](2 * $Radius))
    $b = New-Object System.Drawing.Drawing2D.PathGradientBrush($p)
    $b.CenterColor = [System.Drawing.Color]::FromArgb($Alpha, $Color.R, $Color.G, $Color.B)
    $b.SurroundColors = @([System.Drawing.Color]::FromArgb(0, $Color.R, $Color.G, $Color.B))
    $G.FillPath($b, $p)
    $b.Dispose(); $p.Dispose()
}

function Draw-SpeedStreaks {
    # Diagonal streaks that give the banners their sense of motion. Deterministic
    # (fixed seed) so regenerating produces the same picture, not a new one.
    param($G, [double]$W, [double]$H, [double]$FromX)
    $rnd = New-Object System.Random(2026)
    $shear = [Math]::Tan(20 * [Math]::PI / 180)
    for ($i = 0; $i -lt 26; $i++) {
        $y = $rnd.NextDouble() * $H
        $len = ($W - $FromX) * (0.18 + 0.5 * $rnd.NextDouble())
        $x0 = $FromX + ($W - $FromX - $len) * $rnd.NextDouble()
        $thick = 1.2 + 3.2 * $rnd.NextDouble()
        $col = if ($rnd.NextDouble() -lt 0.18) { Get-BrandColor Volt } else { Get-BrandColor Seagreen }
        $alpha = [int](26 + 70 * $rnd.NextDouble())
        $p0 = New-Object System.Drawing.PointF([float]$x0, [float]$y)
        $p1 = New-Object System.Drawing.PointF([float]($x0 + $len), [float]($y - $len * $shear))
        $lg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($p0, $p1,
            [System.Drawing.Color]::FromArgb(0, $col.R, $col.G, $col.B),
            [System.Drawing.Color]::FromArgb($alpha, $col.R, $col.G, $col.B))
        $pen = New-Object System.Drawing.Pen($lg, [float]$thick)
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $G.DrawLine($pen, $p0, $p1)
        $pen.Dispose(); $lg.Dispose()
    }
}

function Render-Hero {
    <# The banner / social-preview composition. $Tagline and $Lines are text. #>
    param([int]$W, [int]$H, [string]$Tagline, [string[]]$Lines)
    $c = New-Canvas $W $H
    $g = $c.G
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.PointF([float]$W, [float]$H)),
        (Get-BrandColor Ink), (Get-BrandColor Panel))
    $g.FillRectangle($bg, 0, 0, $W, $H)

    $tile = $H * 0.56
    $tx = $H * 0.20
    $ty = ($H - $tile) / 2
    Fill-Glow $g ($tx + $tile / 2) ($ty + $tile / 2) ($H * 0.95) (Get-BrandColor Seagreen) 70
    Fill-Glow $g ($W * 0.92) ($H * 1.05) ($H * 0.9) (Get-BrandColor Violet) 38
    Draw-SpeedStreaks $g $W $H ($tx + $tile * 1.4)

    # tile with a glow halo (stacked translucent rounded rects stand in for a blur)
    for ($i = 7; $i -ge 1; $i--) {
        $grow = $i * ($H * 0.012)
        $halo = New-RoundedRectPath ($tx - $grow) ($ty - $grow) ($tile + 2 * $grow) ($tile + 2 * $grow) (($tile + 2 * $grow) * 0.225)
        $hb = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(9, 46, 204, 143))
        $g.FillPath($hb, $halo); $hb.Dispose(); $halo.Dispose()
    }
    $state = $g.Save()
    $g.TranslateTransform([float]$tx, [float]$ty)
    Draw-IconTile $g $tile 1.26 1.0
    $g.Restore($state)

    $textX = $tx + $tile + $H * 0.11
    $avail = $W - $textX - $H * 0.07
    $titleFont = Get-FittedFont $g $DisplayFonts 'STEERIUM' ($H * 0.30) $avail
    $white = New-Object System.Drawing.SolidBrush((Get-BrandColor White))
    $g.DrawString('STEERIUM', $titleFont, $white, [float]$textX, [float]($H * 0.17))

    $tagFont = Get-FittedFont $g $BodyFonts $Tagline ($H * 0.082) $avail
    $dim = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(205, 226, 236, 244))
    $g.DrawString($Tagline, $tagFont, $dim, [float]($textX + $H * 0.01), [float]($H * 0.52))

    $longest = ($Lines | Sort-Object Length -Descending | Select-Object -First 1)
    $monoFont = Get-FittedFont $g $MonoFonts $longest ($H * 0.044) $avail
    $sea = New-Object System.Drawing.SolidBrush((Get-BrandColor Seagreen))
    $yy = $H * 0.675
    foreach ($line in $Lines) {
        $g.DrawString($line, $monoFont, $sea, [float]($textX + $H * 0.012), [float]$yy)
        $yy += $H * 0.075
    }

    $bar = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.PointF([float]$W, 0)),
        (Get-BrandColor Seagreen), (Get-BrandColor Volt))
    $g.FillRectangle($bar, 0, $H - [Math]::Max(4, $H * 0.012), $W, [Math]::Max(4, $H * 0.012))
    $g.Dispose()
    $c.Bmp
}

# --------------------------------------------------------------------- ICO ----
if (Want 'icon') {
    $sizes = 16, 24, 32, 48, 64, 128, 256
    $frames = @()
    foreach ($size in $sizes) {
        $c = New-Canvas $size $size
        $min = if ($size -le 24) { 1.6 } elseif ($size -le 32) { 1.3 } else { 1.0 }
        $fill = if ($size -le 24) { 1.36 } else { 1.28 }
        Draw-IconTile $c.G $size $fill $min
        if ($size -ge 256) {
            # 256 is stored as PNG, as Windows expects for the large frame.
            $ms = New-Object System.IO.MemoryStream
            $c.Bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
            $data = $ms.ToArray()
        }
        else {
            # Smaller frames as classic 32-bit DIBs: every Windows API and tool reads
            # these, whereas PNG-compressed small frames trip up GDI+'s Icon class.
            $rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
            $bits = $c.Bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $stride = $bits.Stride
            $raw = New-Object byte[] ($stride * $size)
            [System.Runtime.InteropServices.Marshal]::Copy($bits.Scan0, $raw, 0, $raw.Length)
            $c.Bmp.UnlockBits($bits)
            $dib = New-Object System.IO.MemoryStream
            $w2 = New-Object System.IO.BinaryWriter($dib)
            $w2.Write([UInt32]40); $w2.Write([Int32]$size); $w2.Write([Int32]($size * 2))
            $w2.Write([UInt16]1); $w2.Write([UInt16]32); $w2.Write([UInt32]0)
            $w2.Write([UInt32]($size * $size * 4)); $w2.Write([Int32]0); $w2.Write([Int32]0)
            $w2.Write([UInt32]0); $w2.Write([UInt32]0)
            for ($row = $size - 1; $row -ge 0; $row--) { $dib.Write($raw, $row * $stride, $size * 4) }
            $maskRow = [int]([Math]::Ceiling($size / 32.0) * 4)
            $dib.Write((New-Object byte[] ($maskRow * $size)), 0, $maskRow * $size)
            $w2.Flush()
            $data = $dib.ToArray()
        }
        $frames += [pscustomobject]@{ Size = $size; Png = $data }
        $c.G.Dispose(); $c.Bmp.Dispose()
    }
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($f in $frames) {
        $edge = if ($f.Size -ge 256) { 0 } else { $f.Size }
        $bw.Write([Byte]$edge); $bw.Write([Byte]$edge); $bw.Write([Byte]0); $bw.Write([Byte]0)
        $bw.Write([UInt16]1); $bw.Write([UInt16]32)
        $bw.Write([UInt32]$f.Png.Length); $bw.Write([UInt32]$offset)
        $offset += $f.Png.Length
    }
    # BinaryWriter.Write(byte[]) can bind to the scalar overload under PowerShell,
    # so the PNG blobs go straight to the stream instead.
    foreach ($f in $frames) { $ms.Write([byte[]]$f.Png, 0, $f.Png.Length) }
    $bw.Flush()
    $icoPath = Join-Path $repo 'assets\Steerium.ico'
    Ensure-Dir (Split-Path $icoPath -Parent)
    [System.IO.File]::WriteAllBytes($icoPath, $ms.ToArray())
    Write-Host "wrote assets\Steerium.ico ($($frames.Count) sizes, $([math]::Round((Get-Item $icoPath).Length / 1KB, 1)) KB)"

    $c = New-Canvas 512 512
    Draw-IconTile $c.G 512 1.28 1.0
    Save-Png $c.Bmp (Join-Path $repo 'assets\brand\steerium-icon-512.png')
    $c.G.Dispose(); $c.Bmp.Dispose()
    Write-Host 'wrote assets\brand\steerium-icon-512.png'
}

# --------------------------------------------------------------------- SVG ----
if (Want 'svg') {
    $fillK = 1.28
    $d = Get-MarkPathData 256 256 (2.0 * $fillK * (256 / 512) * 1.0)
    # tile 512x512, mark scaled so grid 108 -> 108*s px where s = (512/108)*fill
    $s = (512.0 / 108.0) * $fillK
    $d = Get-MarkPathData 256 256 $s
    $svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512" role="img" aria-label="Steerium">
  <defs>
    <linearGradient id="tile" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="$($script:Brand.Mint)"/>
      <stop offset="0.45" stop-color="$($script:Brand.Seagreen)"/>
      <stop offset="1" stop-color="$($script:Brand.Deep)"/>
    </linearGradient>
    <radialGradient id="sheen" cx="0.3" cy="0.05" r="0.7">
      <stop offset="0" stop-color="#fff" stop-opacity="0.28"/>
      <stop offset="1" stop-color="#fff" stop-opacity="0"/>
    </radialGradient>
  </defs>
  <rect width="512" height="512" rx="115" fill="url(#tile)"/>
  <rect width="512" height="512" rx="115" fill="url(#sheen)"/>
  <g fill="none" stroke="#fff" stroke-linecap="round">
    <path d="$($d.Rim)" stroke-width="$($d.RimWidth)"/>
    <path d="$($d.Spokes)" stroke-width="$($d.SpokeWidth)"/>
  </g>
  <path d="$($d.Hub)" fill="#fff"/>
  <path d="$($d.Marker)" fill="none" stroke="$($script:Brand.Volt)" stroke-linecap="round" stroke-width="$($d.MarkerWidth)"/>
</svg>
"@
    Write-Utf8 (Join-Path $repo 'assets\brand\steerium-icon.svg') $svg

    $s2 = (256.0 / 108.0) * 1.0
    $d2 = Get-MarkPathData 128 128 $s2
    $markSvg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256" role="img" aria-label="Steerium">
  <g fill="none" stroke="$($script:Brand.Seagreen)" stroke-linecap="round">
    <path d="$($d2.Rim)" stroke-width="$($d2.RimWidth)"/>
    <path d="$($d2.Spokes)" stroke-width="$($d2.SpokeWidth)"/>
  </g>
  <path d="$($d2.Hub)" fill="$($script:Brand.Seagreen)"/>
  <path d="$($d2.Marker)" fill="none" stroke="$($script:Brand.Volt)" stroke-linecap="round" stroke-width="$($d2.MarkerWidth)"/>
</svg>
"@
    Write-Utf8 (Join-Path $repo 'assets\brand\steerium-mark.svg') $markSvg
    Write-Host 'wrote assets\brand\steerium-icon.svg, steerium-mark.svg'
}

# ------------------------------------------------------------------ banners ----
if (Want 'banner') {
    $b = Render-Hero 1600 480 'Turn your phone into a racing wheel.' @(
        "USB-tunnelled  $([char]0xB7)  virtual Xbox 360 pad  $([char]0xB7)  240 Hz",
        'built for Forza, ETS2, Assetto Corsa, GTA V')
    Save-Png $b (Join-Path $repo 'assets\brand\steerium-banner.png'); $b.Dispose()
    $b = Render-Hero 1280 640 'Turn your phone into a racing wheel.' @(
        "USB-tunnelled  $([char]0xB7)  virtual Xbox 360 pad",
        "240 Hz sensor stream  $([char]0xB7)  force feedback back to the phone")
    Save-Png $b (Join-Path $repo 'assets\brand\steerium-social-preview.png'); $b.Dispose()
    Write-Host 'wrote assets\brand\steerium-banner.png, steerium-social-preview.png'
}

# ------------------------------------------------------------ Inno wizard art ----
if (Want 'wizard') {
    $out = if ($WizardOutputDir) { $WizardOutputDir } else { Join-Path $scriptDir 'wizard-images' }
    Ensure-Dir $out

    function Save-Bmp24 {
        param($Bmp, [string]$Path)
        # Inno wants a plain 24-bit BMP; flatten any alpha onto white first.
        $flat = New-Object System.Drawing.Bitmap($Bmp.Width, $Bmp.Height, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        $fg = [System.Drawing.Graphics]::FromImage($flat)
        $fg.Clear([System.Drawing.Color]::White)
        $fg.DrawImage($Bmp, 0, 0, $Bmp.Width, $Bmp.Height)
        $fg.Dispose()
        $flat.Save($Path, [System.Drawing.Imaging.ImageFormat]::Bmp)
        $flat.Dispose()
    }

    # Small: the header icon on every page. Sizes are Inno's 100/150/200 % set.
    $smallNames = @{ 55 = 'WizardSmallImage.bmp'; 83 = 'WizardSmallImage-150.bmp'; 110 = 'WizardSmallImage-200.bmp' }
    foreach ($px in $smallNames.Keys) {
        $c = New-Canvas $px $px
        $c.G.Clear([System.Drawing.Color]::White)
        $pad = [Math]::Round($px * 0.06)
        $state = $c.G.Save()
        $c.G.TranslateTransform([float]$pad, [float]$pad)
        Draw-IconTile $c.G ($px - 2 * $pad) 1.28 1.2
        $c.G.Restore($state)
        Save-Bmp24 $c.Bmp (Join-Path $out $smallNames[$px])
        $c.G.Dispose(); $c.Bmp.Dispose()
    }

    # Tall: the Welcome / Finished banner.
    $tall = @{ 164 = @(314, 'WizardImage.bmp'); 246 = @(459, 'WizardImage-150.bmp'); 328 = @(604, 'WizardImage-200.bmp') }
    foreach ($w in $tall.Keys) {
        $h = $tall[$w][0]
        $c = New-Canvas $w $h
        $g = $c.G
        $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.PointF(0, [float]$h)),
            (Get-BrandColor Ink), (Get-BrandColor Panel))
        $g.FillRectangle($bg, 0, 0, $w, $h)
        Fill-Glow $g ($w / 2) ($h * 0.33) ($w * 1.05) (Get-BrandColor Seagreen) 80
        Fill-Glow $g ($w * 0.9) ($h * 0.98) ($w * 0.9) (Get-BrandColor Violet) 40

        $tile = $w * 0.62
        $tx = ($w - $tile) / 2
        $ty = $h * 0.20
        $state = $g.Save()
        $g.TranslateTransform([float]$tx, [float]$ty)
        Draw-IconTile $g $tile 1.26 1.2
        $g.Restore($state)

        $titleFont = Get-Font $DisplayFonts ($w * 0.205) ([System.Drawing.FontStyle]::Regular)
        $sf = New-Object System.Drawing.StringFormat
        $sf.Alignment = [System.Drawing.StringAlignment]::Center
        $white = New-Object System.Drawing.SolidBrush((Get-BrandColor White))
        $g.DrawString('STEERIUM', $titleFont, $white, (New-Object System.Drawing.RectangleF(0, [float]($ty + $tile + $h * 0.045), [float]$w, [float]($h * 0.12))), $sf)
        $tagFont = Get-Font $BodyFonts ($w * 0.075) ([System.Drawing.FontStyle]::Regular)
        $dim = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(190, 226, 236, 244))
        $g.DrawString('Your phone. Your wheel.', $tagFont, $dim, (New-Object System.Drawing.RectangleF(0, [float]($ty + $tile + $h * 0.135), [float]$w, [float]($h * 0.08))), $sf)

        $bar = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.PointF([float]$w, 0)),
            (Get-BrandColor Seagreen), (Get-BrandColor Volt))
        $g.FillRectangle($bar, 0, $h - [Math]::Max(3, $h * 0.01), $w, [Math]::Max(3, $h * 0.01))
        $g.Dispose()
        Save-Bmp24 $c.Bmp (Join-Path $out $tall[$w][1])
        $c.Bmp.Dispose()
    }
    Write-Host "wrote Inno wizard images to $out"
}

# ------------------------------------------------------------------ Android ----
if (Want 'android') {
    $res = Join-Path $repo 'android\app\src\main\res\drawable'

    $d = Get-MarkPathData 54 54 1.0
    $fg = @"
<?xml version="1.0" encoding="utf-8"?>
<!--
    GENERATED by installer/Generate-Brand.ps1 from installer/Brand.ps1 - edit those,
    not this file. The Steerium mark: a wheel rim with a gap at 12 o'clock, three
    spokes, a hub, and the volt centre marker. Everything sits inside the 66dp
    adaptive-icon safe zone (radius 33 from 54,54), so no launcher mask clips it.
    The themed (monochrome) icon reuses this layer, so the marker flattens to the
    same tint as the rest.
-->
<vector xmlns:android="http://schemas.android.com/apk/res/android"
    android:width="108dp"
    android:height="108dp"
    android:viewportWidth="108"
    android:viewportHeight="108">

    <path
        android:strokeColor="#FFFFFFFF"
        android:strokeWidth="$($d.RimWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($d.Rim)" />

    <path
        android:strokeColor="#FFFFFFFF"
        android:strokeWidth="$($d.SpokeWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($d.Spokes)" />

    <path
        android:fillColor="#FFFFFFFF"
        android:pathData="$($d.Hub)" />

    <path
        android:strokeColor="#FF$($script:Brand.Volt.TrimStart('#'))"
        android:strokeWidth="$($d.MarkerWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($d.Marker)" />
</vector>
"@
    Write-Utf8 (Join-Path $res 'ic_launcher_foreground.xml') $fg

    $bgx = @"
<?xml version="1.0" encoding="utf-8"?>
<!-- GENERATED by installer/Generate-Brand.ps1 - see Brand.ps1. -->
<vector xmlns:android="http://schemas.android.com/apk/res/android"
    xmlns:aapt="http://schemas.android.com/aapt"
    android:width="108dp"
    android:height="108dp"
    android:viewportWidth="108"
    android:viewportHeight="108">

    <!-- Brand gradient: mint into seagreen into deep green, on the diagonal. -->
    <path android:pathData="M0,0 L108,0 L108,108 L0,108 Z">
        <aapt:attr name="android:fillColor">
            <gradient
                android:type="linear"
                android:startX="0" android:startY="0"
                android:endX="108" android:endY="108">
                <item android:offset="0.0" android:color="#FF$($script:Brand.Mint.TrimStart('#'))" />
                <item android:offset="0.45" android:color="#FF$($script:Brand.Seagreen.TrimStart('#'))" />
                <item android:offset="1.0" android:color="#FF$($script:Brand.Deep.TrimStart('#'))" />
            </gradient>
        </aapt:attr>
    </path>

    <!-- Soft highlight so the tile is not a flat wash. -->
    <path android:pathData="M0,0 L108,0 L108,54 L0,90 Z">
        <aapt:attr name="android:fillColor">
            <gradient
                android:type="linear"
                android:startX="54" android:startY="0"
                android:endX="54" android:endY="90">
                <item android:offset="0.0" android:color="#33FFFFFF" />
                <item android:offset="1.0" android:color="#00FFFFFF" />
            </gradient>
        </aapt:attr>
    </path>
</vector>
"@
    Write-Utf8 (Join-Path $res 'ic_launcher_background.xml') $bgx

    # In-app 24dp mark: bigger relative to its box than the launcher's, and a touch bolder.
    $ui = Get-MarkPathData 12 12 (24.0 / 108.0 * 1.55) 1.12
    $wm = @"
<?xml version="1.0" encoding="utf-8"?>
<!-- GENERATED by installer/Generate-Brand.ps1 - see Brand.ps1. The mark at UI scale. -->
<vector xmlns:android="http://schemas.android.com/apk/res/android"
    android:width="24dp"
    android:height="24dp"
    android:viewportWidth="24"
    android:viewportHeight="24">

    <path
        android:strokeColor="#FF$($script:Brand.Seagreen.TrimStart('#'))"
        android:strokeWidth="$($ui.RimWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($ui.Rim)" />

    <path
        android:strokeColor="#FF$($script:Brand.Seagreen.TrimStart('#'))"
        android:strokeWidth="$($ui.SpokeWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($ui.Spokes)" />

    <path
        android:fillColor="#FF$($script:Brand.Seagreen.TrimStart('#'))"
        android:pathData="$($ui.Hub)" />

    <path
        android:strokeColor="#FF$($script:Brand.Volt.TrimStart('#'))"
        android:strokeWidth="$($ui.MarkerWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($ui.Marker)" />
</vector>
"@
    Write-Utf8 (Join-Path $res 'ic_wordmark.xml') $wm
    # Status-bar / notification glyph: Android masks small icons to their alpha, so
    # this is one flat white silhouette, drawn bold enough to survive 24 px.
    $nt = Get-MarkPathData 12 12 (24.0 / 108.0 * 1.62) 1.2
    $notif = @"
<?xml version="1.0" encoding="utf-8"?>
<!-- GENERATED by installer/Generate-Brand.ps1 - see Brand.ps1. Flat silhouette for the notification bar. -->
<vector xmlns:android="http://schemas.android.com/apk/res/android"
    android:width="24dp"
    android:height="24dp"
    android:viewportWidth="24"
    android:viewportHeight="24">

    <path
        android:strokeColor="#FFFFFFFF"
        android:strokeWidth="$($nt.RimWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($nt.Rim)" />

    <path
        android:strokeColor="#FFFFFFFF"
        android:strokeWidth="$($nt.SpokeWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($nt.Spokes)" />

    <path
        android:fillColor="#FFFFFFFF"
        android:pathData="$($nt.Hub)" />

    <path
        android:strokeColor="#FFFFFFFF"
        android:strokeWidth="$($nt.MarkerWidth)"
        android:strokeLineCap="round"
        android:fillColor="#00000000"
        android:pathData="$($nt.Marker)" />
</vector>
"@
    Write-Utf8 (Join-Path $res 'ic_notification.xml') $notif
    Write-Host 'wrote Android launcher foreground/background and ic_wordmark'
}

