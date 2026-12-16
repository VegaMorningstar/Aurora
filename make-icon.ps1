# Draws icon.ico: an aurora over a snowy peak.
Add-Type -AssemblyName System.Drawing

function New-Frame([int]$size) {
    $bitmap = New-Object Drawing.Bitmap $size, $size
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($size / 256, $size / 256)
    function P($x, $y) { New-Object Drawing.PointF $x, $y }
    function C($a, $r, $gr, $b) { [Drawing.Color]::FromArgb($a, $r, $gr, $b) }

    $tile = New-Object Drawing.Drawing2D.GraphicsPath
    $tile.AddArc(0, 0, 112, 112, 180, 90); $tile.AddArc(144, 0, 112, 112, 270, 90)
    $tile.AddArc(144, 144, 112, 112, 0, 90); $tile.AddArc(0, 144, 112, 112, 90, 90); $tile.CloseFigure()

    # sky: deep blue, through purple and pink, to an orange horizon
    $sky = New-Object Drawing.Drawing2D.LinearGradientBrush (P 0 0), (P 0 256), (C 255 36 48 140), (C 255 255 148 48)
    $blend = New-Object Drawing.Drawing2D.ColorBlend
    $blend.Colors = [Drawing.Color[]]@((C 255 34 44 128), (C 255 90 62 190), (C 255 190 90 190), (C 255 255 140 80), (C 255 255 160 50))
    $blend.Positions = [single[]]@(0, 0.34, 0.6, 0.8, 1)
    $sky.InterpolationColors = $blend
    $g.FillPath($sky, $tile)
    $g.SetClip($tile)

    # aurora: a blue and a violet ribbon, each with a soft halo
    foreach ($ribbon in @(@(58, 80, 200, 255), @(100, 190, 120, 255))) {
        $y, $r, $gr, $b = $ribbon
        foreach ($pass in @(@(46, 60), @(30, 110), @(14, 235))) {
            $pen = New-Object Drawing.Pen (C $pass[1] $r $gr $b), $pass[0]
            $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
            $g.DrawBezier($pen, (P -30 ($y + 34)), (P 60 ($y - 40)), (P 160 ($y + 40)), (P 286 ($y - 36)))
        }
    }

    # a four-pointed star, top right
    $white = New-Object Drawing.SolidBrush (C 255 255 255 255)
    $g.FillPolygon($white, [Drawing.PointF[]]@((P 208 18), (P 214 38), (P 234 44), (P 214 50), (P 208 70), (P 202 50), (P 182 44), (P 202 38)))

    # mountain: light periwinkle rock, sunlit face and bright snow
    $rock = New-Object Drawing.Drawing2D.LinearGradientBrush (P 0 90), (P 0 256), (C 255 150 140 225), (C 255 92 100 190)
    $g.FillPolygon($rock, [Drawing.PointF[]]@((P -4 236), (P 52 196), (P 80 202), (P 136 86), (P 158 96), (P 186 170), (P 260 222), (P 260 260), (P -4 260)))
    $lit = New-Object Drawing.SolidBrush (C 255 196 182 250)
    $g.FillPolygon($lit, [Drawing.PointF[]]@((P 136 86), (P 80 202), (P 116 192), (P 132 150), (P 144 120)))
    $snow = New-Object Drawing.SolidBrush (C 255 255 250 255)
    $g.FillPolygon($snow, [Drawing.PointF[]]@((P 136 86), (P 158 96), (P 174 140), (P 158 130), (P 148 156), (P 136 132), (P 122 150), (P 112 136)))
    $ground = New-Object Drawing.SolidBrush (C 255 226 222 255)
    $g.FillPolygon($ground, [Drawing.PointF[]]@((P -4 236), (P 70 214), (P 130 232), (P 196 216), (P 260 236), (P 260 260), (P -4 260)))
    $g.Dispose()
    $stream = New-Object IO.MemoryStream
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    , $stream.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$frames = foreach ($s in $sizes) { , (New-Frame $s) }
$out = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\icon.ico"))
$out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $side = [byte]($sizes[$i] % 256)
    $out.Write($side); $out.Write($side); $out.Write([byte]0); $out.Write([byte]0)
    $out.Write([uint16]1); $out.Write([uint16]32)
    $out.Write([uint32]$frames[$i].Length); $out.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($frame in $frames) { $out.Write([byte[]]$frame) }
$out.Close()
