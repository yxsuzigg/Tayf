# Tayf ikonu: gövdesi üç renge ayrılan "T". tayf.ico üretir.
param([string]$Out = (Join-Path $PSScriptRoot 'tayf.ico'))
Add-Type -AssemblyName System.Drawing
$pngs = foreach ($s in 16, 20, 24, 32, 48, 64, 128, 256) {
  $b = New-Object Drawing.Bitmap $s, $s
  $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
  $k = $s / 32.0
  function Fill($hex, [double[]]$p) {
    $pts = for ($i = 0; $i -lt $p.Length; $i += 2) { New-Object Drawing.PointF ([float]($p[$i] * $k)), ([float]($p[$i + 1] * $k)) }
    $br = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($hex)); $g.FillPolygon($br, [Drawing.PointF[]]$pts); $br.Dispose()
  }
  Fill '#191A1C' @(0,0, 32,0, 32,32, 0,32)
  Fill '#ECEAE4' @(5,6, 27,6, 27,11, 5,11)
  Fill '#F0643C' @(12,11, 14.7,11, 11,27, 5,27)
  Fill '#E9C46A' @(14.7,11, 17.3,11, 19,27, 13,27)
  Fill '#4FA3A5' @(17.3,11, 20,11, 27,27, 21,27)
  $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
  [pscustomobject]@{ S = $s; D = $ms.ToArray() }
}
$fs = [IO.File]::Create($Out); $w = New-Object IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $at = 6 + 16 * $pngs.Count
foreach ($p in $pngs) { $d = [byte]($p.S % 256); $w.Write($d); $w.Write($d); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$p.D.Length); $w.Write([uint32]$at); $at += $p.D.Length }
foreach ($p in $pngs) { $w.Write([byte[]]$p.D) }
$w.Dispose()
