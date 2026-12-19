param([string]$Out)
Add-Type -AssemblyName System.Drawing
function C($h){ [System.Drawing.ColorTranslator]::FromHtml($h) }
function Face($g,$s,$pts,$a,$b,$p1,$p2){
  $path = New-Object System.Drawing.Drawing2D.GraphicsPath
  $path.AddPolygon([System.Drawing.PointF[]]$pts)
  $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush($p1,$p2,(C $a),(C $b))
  $g.FillPath($br,$path)
}
$sizes = 16,20,24,32,40,48,64,128,256
$pngs = @()
foreach($n in $sizes){
  $bmp = New-Object System.Drawing.Bitmap($n,$n)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
  $k = $n/256.0; $m = 8*$k; $c = 128*$k; $e = 248*$k
  $hole = if($n -le 24){ 40*$k } else { 30*$k }
  $clip = New-Object System.Drawing.Drawing2D.GraphicsPath
  $clip.AddEllipse($c-$hole,$c-$hole,2*$hole,2*$hole)
  $rg = New-Object System.Drawing.Region(New-Object System.Drawing.RectangleF(0,0,$n,$n))
  $rg.Exclude($clip); $g.Clip = $rg
  $P = { param($x,$y) New-Object System.Drawing.PointF($x,$y) }
  $T=& $P $c $m; $L=& $P $m $c; $R=& $P $e $c; $B=& $P $c $e; $O=& $P $c $c
  $tl=& $P $m $m; $tr=& $P $e $m; $bl=& $P $m $e; $brr=& $P $e $e
  Face $g $n @($T,$O,$L) '#A9D8FF' '#5FAEF0' $tl $O
  Face $g $n @($T,$R,$O) '#5FAEF0' '#1F7BCB' $tr $O
  Face $g $n @($L,$O,$B) '#2C86D3' '#0B66B8' $bl $O
  Face $g $n @($R,$B,$O) '#0A4F8F' '#0B66B8' $brr $O
  $g.Dispose()
  $ms = New-Object System.IO.MemoryStream; $bmp.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Save((Join-Path (Split-Path $Out) "mark-$n.png"),[System.Drawing.Imaging.ImageFormat]::Png)
  $pngs += ,@($n,$ms.ToArray()); $bmp.Dispose()
}
$fs = [System.IO.File]::Create($Out); $w = New-Object System.IO.BinaryWriter($fs)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
$off = 6 + 16*$pngs.Count
foreach($p in $pngs){ $n=$p[0]; $d=$p[1]; $b=[byte]($(if($n -ge 256){0}else{$n}))
  $w.Write($b); $w.Write($b); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
  $w.Write([uint32]$d.Length); $w.Write([uint32]$off); $off += $d.Length }
foreach($p in $pngs){ $w.Write($p[1]) }
$w.Close()
