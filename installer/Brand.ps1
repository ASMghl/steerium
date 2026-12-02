<#
.SYNOPSIS
    The Steerium brand, defined once: colours and the wheel mark's geometry.

.DESCRIPTION
    Dot-sourced by Generate-Brand.ps1. Every logo-shaped file in the repository
    (the .ico, the SVGs, the README banner, the installer bitmaps and the Android
    launcher/vector drawables) is produced from the numbers in this file, so
    changing the mark means editing it here and re-running one script - not
    redrawing it in five places and hoping they still agree.

    The mark, on a 108-unit design grid centred on (54,54) - the same grid as an
    Android adaptive icon, whose safe zone is a circle of radius 33:

      * RIM      a ring of radius 27, 7 thick, with a 40 degree gap at 12 o'clock
      * MARKER   a short "volt" bar sitting in that gap - the centre marker real
                 racing wheels carry, and the one splash of energy in the mark
      * SPOKES   three, at 170, 10 and 90 degrees (a slight sporty droop)
      * HUB      a filled disc of radius 8.5

    Nothing reaches past radius 32.5, so no launcher mask can clip it.
#>

Add-Type -AssemblyName System.Drawing

# ------------------------------------------------------------------- colour ----
$script:Brand = @{
    Seagreen = '#2ECC8F'   # the accent used across both apps
    Mint     = '#5BF0B4'   # highlight end of the gradient
    Deep     = '#087A57'   # shadow end of the gradient
    Volt     = '#D9FF3F'   # the marker; hot accent used sparingly in the apps too
    Violet   = '#7C6BFF'   # gear/shift controls - unchanged
    Ink      = '#07090C'   # darkest surface
    Panel    = '#0D1117'
    White    = '#FFFFFF'
}

function Get-BrandColor {
    param([string]$Name, [int]$Alpha = 255)
    $c = [System.Drawing.ColorTranslator]::FromHtml($script:Brand[$Name])
    [System.Drawing.Color]::FromArgb($Alpha, $c.R, $c.G, $c.B)
}

# ----------------------------------------------------------------- geometry ----
# All in design-grid units (see the header).
$script:Mark = @{
    Cx = 54.0; Cy = 54.0
    RimRadius    = 27.0
    RimWidth     = 7.0
    GapHalfAngle = 20.0          # degrees either side of 12 o'clock
    SpokeWidth   = 6.0
    SpokeInner   = 8.5
    SpokeOuter   = 24.0
    SpokeAngles  = @(170.0, 10.0, 90.0)
    HubRadius    = 8.5
    MarkerWidth  = 6.0
    MarkerFrom   = 29.5          # radial distance of the bar's two ends, from centre
    MarkerTo     = 24.5
}

function Get-MarkPoint {
    # A point at radius $R (grid units) and $Deg degrees (clockwise from +x, y down),
    # scaled by $S pixels per unit around ($Cx,$Cy).
    param([double]$Cx, [double]$Cy, [double]$S, [double]$R, [double]$Deg)
    $rad = $Deg * [Math]::PI / 180.0
    [pscustomobject]@{ X = $Cx + $S * $R * [Math]::Cos($rad); Y = $Cy + $S * $R * [Math]::Sin($rad) }
}

function Format-Num { param([double]$V) $V.ToString('0.###', [System.Globalization.CultureInfo]::InvariantCulture) }

# --------------------------------------------------------------- GDI+ drawing ----
function Draw-WheelMark {
    <#
      Draws the mark. $S is pixels per grid unit; ($Cx,$Cy) is where grid point
      (54,54) lands. $MinStroke keeps the thin parts from vanishing at 16px.
    #>
    param(
        [System.Drawing.Graphics]$G,
        [double]$Cx, [double]$Cy, [double]$S,
        [System.Drawing.Color]$Rim, [System.Drawing.Color]$Marker,
        [double]$MinStroke = 1.0
    )
    $m = $script:Mark
    $G.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $G.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

    $rimR = $m.RimRadius * $S
    $rimPen = New-Object System.Drawing.Pen($Rim, [float][Math]::Max($MinStroke, $m.RimWidth * $S))
    $rimPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $rimPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $start = -90.0 + $m.GapHalfAngle
    $sweep = 360.0 - 2.0 * $m.GapHalfAngle
    $G.DrawArc($rimPen, [float]($Cx - $rimR), [float]($Cy - $rimR), [float](2 * $rimR), [float](2 * $rimR),
               [float]$start, [float]$sweep)

    $spokePen = New-Object System.Drawing.Pen($Rim, [float][Math]::Max($MinStroke, $m.SpokeWidth * $S))
    $spokePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $spokePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    foreach ($a in $m.SpokeAngles) {
        $p0 = Get-MarkPoint $Cx $Cy $S $m.SpokeInner $a
        $p1 = Get-MarkPoint $Cx $Cy $S $m.SpokeOuter $a
        $G.DrawLine($spokePen, [float]$p0.X, [float]$p0.Y, [float]$p1.X, [float]$p1.Y)
    }

    $hubR = $m.HubRadius * $S
    $hubBrush = New-Object System.Drawing.SolidBrush($Rim)
    $G.FillEllipse($hubBrush, [float]($Cx - $hubR), [float]($Cy - $hubR), [float](2 * $hubR), [float](2 * $hubR))

    $markPen = New-Object System.Drawing.Pen($Marker, [float][Math]::Max($MinStroke, $m.MarkerWidth * $S))
    $markPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $markPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $G.DrawLine($markPen, [float]$Cx, [float]($Cy - $m.MarkerFrom * $S), [float]$Cx, [float]($Cy - $m.MarkerTo * $S))

    $rimPen.Dispose(); $spokePen.Dispose(); $markPen.Dispose(); $hubBrush.Dispose()
}

function New-RoundedRectPath {
    param([double]$X, [double]$Y, [double]$W, [double]$H, [double]$R)
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [float](2 * $R)
    $p.AddArc([float]$X, [float]$Y, $d, $d, 180, 90)
    $p.AddArc([float]($X + $W - $d), [float]$Y, $d, $d, 270, 90)
    $p.AddArc([float]($X + $W - $d), [float]($Y + $H - $d), $d, $d, 0, 90)
    $p.AddArc([float]$X, [float]($Y + $H - $d), $d, $d, 90, 90)
    $p.CloseFigure()
    $p
}

function Draw-IconTile {
    <#
      The app-icon tile: a rounded square on the brand gradient with a soft
      highlight, the mark centred on it. $Fill is how far the mark's grid is
      enlarged relative to the tile (1.0 = launcher safe zone; ~1.3 fills a tile).
    #>
    param([System.Drawing.Graphics]$G, [double]$Size, [double]$Fill = 1.28, [double]$MinStroke = 1.0, [double]$Radius = 0.225)
    $G.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $rect = New-Object System.Drawing.RectangleF(0, 0, [float]$Size, [float]$Size)
    $path = New-RoundedRectPath 0 0 $Size $Size ($Size * $Radius)

    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.PointF([float]$Size, [float]$Size)),
        (Get-BrandColor Mint), (Get-BrandColor Deep))
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = @((Get-BrandColor Mint), (Get-BrandColor Seagreen), (Get-BrandColor Deep))
    $blend.Positions = [float[]]@(0.0, 0.45, 1.0)
    $grad.InterpolationColors = $blend
    $G.FillPath($grad, $path)

    # soft sheen across the upper-left, clipped to the tile so it never leaks
    $G.SetClip($path)
    $sheen = New-Object System.Drawing.Drawing2D.GraphicsPath
    $sheen.AddEllipse([float](-0.25 * $Size), [float](-0.55 * $Size), [float](1.2 * $Size), [float](1.0 * $Size))
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($sheen)
    $pgb.CenterColor = [System.Drawing.Color]::FromArgb(70, 255, 255, 255)
    $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 255, 255, 255))
    $G.FillPath($pgb, $sheen)
    $G.ResetClip()

    $s = ($Size / 108.0) * $Fill
    Draw-WheelMark $G ($Size / 2) ($Size / 2) $s (Get-BrandColor White) (Get-BrandColor Volt) $MinStroke
    $grad.Dispose(); $pgb.Dispose(); $path.Dispose(); $sheen.Dispose()
}

# ------------------------------------------------------------ vector output ----
function Get-MarkPathData {
    <# SVG / Android path data for each part of the mark, in grid units * $Scale,
       offset so grid (54,54) lands at ($Cx,$Cy). #>
    param([double]$Cx = 54, [double]$Cy = 54, [double]$Scale = 1.0, [double]$StrokeBoost = 1.0)
    $m = $script:Mark
    $r = $m.RimRadius * $Scale
    $a0 = -90.0 + $m.GapHalfAngle
    $a1 = -90.0 - $m.GapHalfAngle
    $p0 = Get-MarkPoint $Cx $Cy $Scale $m.RimRadius $a0
    $p1 = Get-MarkPoint $Cx $Cy $Scale $m.RimRadius $a1
    $rim = "M{0},{1} A{2},{2} 0 1,1 {3},{4}" -f (Format-Num $p0.X), (Format-Num $p0.Y), (Format-Num $r), (Format-Num $p1.X), (Format-Num $p1.Y)

    $spokes = @()
    foreach ($a in $m.SpokeAngles) {
        $s0 = Get-MarkPoint $Cx $Cy $Scale $m.SpokeInner $a
        $s1 = Get-MarkPoint $Cx $Cy $Scale $m.SpokeOuter $a
        $spokes += ("M{0},{1} L{2},{3}" -f (Format-Num $s0.X), (Format-Num $s0.Y), (Format-Num $s1.X), (Format-Num $s1.Y))
    }

    $hr = $m.HubRadius * $Scale
    $hub = "M{0},{1} a{2},{2} 0 1,0 {3},0 a{2},{2} 0 1,0 {4},0 z" -f (Format-Num ($Cx - $hr)), (Format-Num $Cy), (Format-Num $hr), (Format-Num (2 * $hr)), (Format-Num (-2 * $hr))

    $mk = "M{0},{1} L{0},{2}" -f (Format-Num $Cx), (Format-Num ($Cy - $m.MarkerFrom * $Scale)), (Format-Num ($Cy - $m.MarkerTo * $Scale))

    [pscustomobject]@{
        Rim = $rim; Spokes = ($spokes -join ' '); Hub = $hub; Marker = $mk
        RimWidth    = (Format-Num ($m.RimWidth * $Scale * $StrokeBoost))
        SpokeWidth  = (Format-Num ($m.SpokeWidth * $Scale * $StrokeBoost))
        MarkerWidth = (Format-Num ($m.MarkerWidth * $Scale * $StrokeBoost))
    }
}

