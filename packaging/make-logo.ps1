<#
  Draws the PulseCheck logo (score ring with a pulse line) and writes every icon the project needs:
  the app icon (.ico), the Microsoft Store package images and the website icon.

    ./packaging/make-logo.ps1
#>
Add-Type -AssemblyName System.Drawing
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$navy = [Drawing.Color]::FromArgb(11, 27, 58); $track = [Drawing.Color]::FromArgb(27, 58, 107); $green = [Drawing.Color]::FromArgb(46, 229, 157)

# The mark: track ring, 95 % green arc with round caps, white pulse in the middle. 'cx,cy' centre, 'r' ring radius.
function Draw-Mark([Drawing.Graphics]$g, [float]$cx, [float]$cy, [float]$r, [bool]$small, [bool]$tiny = $false) {
  $sw = if ($small) { $r * 0.46 } else { $r * 0.34 }
  $rect = New-Object Drawing.RectangleF(($cx - $r), ($cy - $r), (2 * $r), (2 * $r))
  $p = New-Object Drawing.Pen($track, $sw); $g.DrawEllipse($p, $rect); $p.Dispose()
  $p = New-Object Drawing.Pen($green, $sw); $p.StartCap = 'Round'; $p.EndCap = 'Round'; $g.DrawArc($p, $rect, -90, 342); $p.Dispose()
  if ($tiny) {   # 16 and 24 px: a pulse line cannot be read, so the mark is the ring with a centre dot
    $d = $r * 0.42; $g.FillEllipse([Drawing.Brushes]::White, ($cx - $d), ($cy - $d), (2 * $d), (2 * $d)); return
  }
  $pw = if ($small) { $r * 0.34 } else { $r * 0.20 }
  $p = New-Object Drawing.Pen([Drawing.Color]::White, $pw); $p.StartCap = 'Round'; $p.EndCap = 'Round'; $p.LineJoin = 'Round'
  $k = $r / 34.0   # the design is drawn for r = 34
  $pts = if ($small) { @(@(-17, 2), @(-7, 2), @(-2, -11), @(3, 13), @(8, 2), @(17, 2)) } else { @(@(-20, 2), @(-8, 2), @(-2, -10), @(4, 12), @(10, 2), @(20, 2)) }
  $pts = $pts | ForEach-Object { New-Object Drawing.PointF(($cx + $_[0] * $k), ($cy + $_[1] * $k)) }
  $g.DrawLines($p, [Drawing.PointF[]]$pts); $p.Dispose()
}

function New-Canvas([int]$w, [int]$h) {
  $bmp = New-Object Drawing.Bitmap($w, $h, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([Drawing.Color]::Transparent)
  return $bmp, $g
}

function Icon-Square([int]$size) {            # rounded navy square with the mark, drawn at 4x then reduced for crisp edges
  $big = $size * 4
  $bmp, $g = New-Canvas $big $big
  $rad = $big * 0.22; $path = New-Object Drawing.Drawing2D.GraphicsPath
  $path.AddArc(0, 0, 2 * $rad, 2 * $rad, 180, 90); $path.AddArc($big - 2 * $rad, 0, 2 * $rad, 2 * $rad, 270, 90)
  $path.AddArc($big - 2 * $rad, $big - 2 * $rad, 2 * $rad, 2 * $rad, 0, 90); $path.AddArc(0, $big - 2 * $rad, 2 * $rad, 2 * $rad, 90, 90); $path.CloseFigure()
  $g.FillPath((New-Object Drawing.SolidBrush($navy)), $path)
  Draw-Mark $g ($big / 2) ($big / 2) ($big * 0.325) ($size -le 32) ($size -le 32)
  $g.Dispose()
  $out = New-Object Drawing.Bitmap($size, $size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $og = [Drawing.Graphics]::FromImage($out); $og.InterpolationMode = 'HighQualityBicubic'; $og.PixelOffsetMode = 'HighQuality'; $og.DrawImage($bmp, 0, 0, $size, $size); $og.Dispose(); $bmp.Dispose()
  return $out
}

function Icon-Banner([int]$w, [int]$h) {      # full navy background with the mark in the middle (wide tile, splash screen)
  $bmp, $g = New-Canvas $w $h
  $g.Clear($navy)
  Draw-Mark $g ($w / 2) ($h / 2) ($h * 0.27) $false
  $g.Dispose(); return $bmp
}

function Save-Png($bmp, [string]$path) { New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null; $bmp.Save($path, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose() }

# --- Store package images. Every base name in the manifest gets its high-DPI variants (scale-100/125/150/200/400),
#     and the app-list / taskbar sizes also get "unplated" copies so Windows does not paint a coloured plate behind the corners.
$a = Join-Path $root 'packaging\msix\Assets'
Get-ChildItem $a -Filter *.png -ErrorAction SilentlyContinue | Remove-Item -Force
foreach ($sc in 100, 125, 150, 200, 400) {
  $k = $sc / 100.0
  Save-Png (Icon-Square ([int](150 * $k))) "$a\Square150x150Logo.scale-$sc.png"
  Save-Png (Icon-Square ([int](44 * $k))) "$a\Square44x44Logo.scale-$sc.png"
  Save-Png (Icon-Square ([int](50 * $k))) "$a\StoreLogo.scale-$sc.png"
  Save-Png (Icon-Banner ([int](310 * $k)) ([int](150 * $k))) "$a\Wide310x150Logo.scale-$sc.png"
  Save-Png (Icon-Banner ([int](620 * $k)) ([int](300 * $k))) "$a\SplashScreen.scale-$sc.png"
}
# the manifest names the plain files; Windows picks the best scale-/targetsize- variant next to them
Save-Png (Icon-Square 150) "$a\Square150x150Logo.png"; Save-Png (Icon-Square 44) "$a\Square44x44Logo.png"; Save-Png (Icon-Square 50) "$a\StoreLogo.png"
Save-Png (Icon-Banner 310 150) "$a\Wide310x150Logo.png"; Save-Png (Icon-Banner 620 300) "$a\SplashScreen.png"
foreach ($s in 16, 24, 32, 48, 256) {
  Save-Png (Icon-Square $s) "$a\Square44x44Logo.targetsize-$s.png"
  Save-Png (Icon-Square $s) "$a\Square44x44Logo.targetsize-${s}_altform-unplated.png"
  Save-Png (Icon-Square $s) "$a\Square44x44Logo.targetsize-${s}_altform-lightunplated.png"
}
# --- big image for the app header (the .ico would be stretched from a small size)
Save-Png (Icon-Square 256) (Join-Path $root "src\Assets\logo.png")

# --- website icon
Save-Png (Icon-Square 256) (Join-Path $root 'docs\icon.png')

# --- app icon: PNG-compressed entries
$sizes = 16, 24, 32, 48, 64, 128, 256
$png = foreach ($s in $sizes) { $b = Icon-Square $s; $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray() }
$ms = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter($ms)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $s = $sizes[$i]; $dim = if ($s -ge 256) { 0 } else { $s }
  $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
  $w.Write([uint32]$png[$i].Length); $w.Write([uint32]$offset); $offset += $png[$i].Length
}
foreach ($d in $png) { $w.Write($d) }
$w.Flush(); [IO.File]::WriteAllBytes((Join-Path $root 'src\Assets\pulsecheck.ico'), $ms.ToArray())
Write-Host 'Logo written: app icon, Store images, website icon.'
