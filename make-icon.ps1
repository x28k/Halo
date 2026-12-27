# Draws src\halo.ico (only needed when the icon changes).
Add-Type -AssemblyName System.Drawing
$frames = foreach ($s in 256,64,48,32,24,16) {
  $b = New-Object Drawing.Bitmap $s,$s
  $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
  $w = [single]($s*0.17); $m = [single]($s*0.13); $d = [single]($s*0.74)
  $dark = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(166,30,77)),$w
  $lite = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(247,131,172)),$w
  $g.DrawArc($dark,$m,$m,$d,$d,[single]0,[single]360)
  $g.DrawArc($lite,$m,$m,$d,$d,[single]-90,[single]120)
  $ms = New-Object IO.MemoryStream; $b.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
  [pscustomobject]@{ S=$s; D=$ms.ToArray() }
}
$o = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\src\halo.ico"))
$o.Write([int16]0); $o.Write([int16]1); $o.Write([int16]$frames.Count); $at = 6+16*$frames.Count
foreach ($f in $frames) { $o.Write([byte]($f.S -band 255)); $o.Write([byte]($f.S -band 255)); $o.Write([int16]0); $o.Write([int16]1); $o.Write([int16]32); $o.Write([int]$f.D.Length); $o.Write([int]$at); $at += $f.D.Length }
foreach ($f in $frames) { $o.Write([byte[]]$f.D) }
$o.Close()
