# Rasterize the same native two-arrow geometry the WPF title uses.
$ErrorActionPreference="Stop"
Add-Type -AssemblyName System.Drawing
$frames=@()
foreach($n in @(16,24,32,48,64,128,256)) {
    $b=[Drawing.Bitmap]::new($n,$n)
    $g=[Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform(($n/64.0),($n/64.0))
    $path=[Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(2,2,31,31,180,90)
    $path.AddArc(31,2,31,31,270,90)
    $path.AddArc(31,31,31,31,0,90)
    $path.AddArc(2,31,31,31,90,90)
    $path.CloseFigure()
    $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(8,2),[Drawing.Point]::new(52,62),[Drawing.Color]::FromArgb(45,155,255),[Drawing.Color]::FromArgb(0,96,209))
    $g.FillPath($brush,$path)
    $rim=[Drawing.Pen]::new([Drawing.Color]::FromArgb(72,255,255,255),1.2)
    $g.DrawPath($rim,$path)
    $rim.Dispose()
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,4.8)
    $pen.StartCap='Round';$pen.EndCap='Round';$pen.LineJoin='Round'
    $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(15,24),[Drawing.Point]::new(48,24),[Drawing.Point]::new(38,14)))
    $pen.Color=[Drawing.Color]::FromArgb(204,232,255)
    $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(49,40),[Drawing.Point]::new(16,40),[Drawing.Point]::new(26,50)))
    $mem=[IO.MemoryStream]::new()
    $b.Save($mem,[Drawing.Imaging.ImageFormat]::Png)
    $frames+=@{Size=$n;Bytes=$mem.ToArray()}
    foreach($o in @($g,$b,$mem,$pen,$path,$brush)){$o.Dispose()}
}
$f=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\switch.ico"))
try {
    $f.Write([int16]0);$f.Write([int16]1);$f.Write([int16]$frames.Count)
    $pos=6+16*$frames.Count
    foreach($entry in $frames) {
        $f.Write([byte]($entry.Size%256));$f.Write([byte]($entry.Size%256));$f.Write([int16]0)
        $f.Write([int16]1);$f.Write([int16]32);$f.Write([int32]$entry.Bytes.Length);$f.Write([int32]$pos)
        $pos+=$entry.Bytes.Length
    }
    foreach($entry in $frames){$f.Write([byte[]]$entry.Bytes)}
} finally {$f.Dispose()}
