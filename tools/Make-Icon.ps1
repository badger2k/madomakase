# Make-Icon.ps1 - draws madomakase's icon: its short name at the top, tiled windows below, the one with the focus in colour.
# The result is in git (madomakase.ico, for the programs, the setup and the list of installed apps), so this runs only when the icon
# itself is to change. Small sizes get a plain bar in place of the name, which nobody could read there.
#   Make-Icon.ps1 [-Out <file.ico>] [-Png <file.png>] [-PngSize 256]
param([string]$Out = "$PSScriptRoot\madomakase.ico", [string]$Png, [int]$PngSize = 256)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-Round([single]$X, [single]$Y, [single]$W, [single]$H, [single]$R) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Max(0.01, 2 * $R)
    $p.AddArc($X, $Y, $d, $d, 180, 90); $p.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $p.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90); $p.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    , $p
}

function New-Picture([int]$Size) {
    $b = New-Object Drawing.Bitmap $Size, $Size, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $ground = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#1a1b26'))
    $quiet = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#565f89'))
    $accent = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#7aa2f7'))
    $light = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#c0caf5'))
    $u = $Size / 64.0
    # on whole pixels, or the edges of the tiles are blurred where it is small
    $px = { param($v) [single][Math]::Round($v * $u) }
    $g.FillPath($ground, (New-Round 0 0 $Size $Size ([single](11 * $u))))
    $named = $Size -ge 32
    $left = [Math]::Max(2, (& $px 8)); $right = $Size - $left; $gap = [Math]::Max(1, (& $px 4)); $bottom = $Size - $left
    if ($named) {
        # the name as wide as the tiles
        $path = New-Object Drawing.Drawing2D.GraphicsPath
        $family = New-Object Drawing.FontFamily 'JetBrainsMono NF'
        $path.AddString('mado', $family, [int][Drawing.FontStyle]::Bold, 100, (New-Object Drawing.PointF 0, 0), [Drawing.StringFormat]::GenericTypographic)
        $r = $path.GetBounds()
        $scale = ($right - $left) / $r.Width
        $high = $r.Height * $scale
        $top = & $px 9
        $m = New-Object Drawing.Drawing2D.Matrix
        $m.Translate($left, $top); $m.Scale($scale, $scale); $m.Translate(-$r.X, -$r.Y)
        $path.Transform($m)
        $g.FillPath($light, $path)
        $from = [Math]::Round($top + $high) + (& $px 5)
    } else {
        $bar = [Math]::Max(2, (& $px 7))
        $g.FillRectangle($light, $left, $left, $right - $left, $bar)
        $from = $left + $bar + $gap
    }
    $wide = [Math]::Round(($right - $left - $gap) * 0.56); $half = [Math]::Floor(($bottom - $from - $gap) / 2)
    $round = if ($Size -ge 48) { [single](2 * $u) } else { [single]0 }
    $tiles = @(@($accent, $left, $from, $wide, ($bottom - $from)), @($quiet, ($left + $wide + $gap), $from, ($right - $left - $wide - $gap), $half),
               @($quiet, ($left + $wide + $gap), ($from + $half + $gap), ($right - $left - $wide - $gap), ($bottom - $from - $half - $gap)))
    foreach ($t in $tiles) { if ($round) { $g.FillPath($t[0], (New-Round $t[1] $t[2] $t[3] $t[4] $round)) } else { $g.SmoothingMode = 'None'; $g.PixelOffsetMode = 'Default'; $g.FillRectangle($t[0], [int]$t[1], [int]$t[2], [int]$t[3], [int]$t[4]) } }
    $g.Dispose()
    , $b
}

function Get-Png([Drawing.Bitmap]$B) { $m = New-Object IO.MemoryStream; $B.Save($m, [Drawing.Imaging.ImageFormat]::Png); , $m.ToArray() }

# an entry as Windows has always known it: header, pixels from the bottom up, and a mask that is empty
function Get-Dib([Drawing.Bitmap]$B) {
    $n = $B.Width; $m = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $m
    $w.Write([int]40); $w.Write([int]$n); $w.Write([int](2 * $n)); $w.Write([int16]1); $w.Write([int16]32); foreach ($i in 1..6) { $w.Write([int]0) }
    for ($y = $n - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $n; $x++) { $w.Write([int]$B.GetPixel($x, $y).ToArgb()) } }
    $w.Write((New-Object byte[] ([int]([Math]::Ceiling($n / 32.0) * 4 * $n))))
    , $m.ToArray()
}

if ($Png) { [IO.File]::WriteAllBytes($Png, (Get-Png (New-Picture $PngSize))); if (-not $PSBoundParameters.ContainsKey('Out')) { return } }
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$parts = foreach ($s in $sizes) { $p = New-Picture $s; , $(if ($s -ge 128) { Get-Png $p } else { Get-Dib $p }) }
$m = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $m
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $n = [byte]($sizes[$i] % 256)
    $w.Write($n); $w.Write($n); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$parts[$i].Length); $w.Write([int]$at)
    $at += $parts[$i].Length
}
foreach ($p in $parts) { $w.Write([byte[]]$p) }
[IO.File]::WriteAllBytes($Out, $m.ToArray())
