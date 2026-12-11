# 生成 Cursor Studio 应用图标（矢量绘制 -> 多尺寸 PNG -> app.ico）
# 用法: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1 [-PreviewDir 目录]
# 设计: 深色圆角底 + 三个风格不同的指针，表示"多套指针方案快速切换"
#       左上 纸飞机（天蓝）  中间 Mac 箭头（黑底白边）  右下 经典箭头（白）
#       三者共用同一外形框架：左边竖直、右上边 45°，尖端等距落在同一条直线上，所以对应边线互相平行
param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..\Assets'),
    [string]$PreviewDir
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
Add-Type -TypeDefinition @'
using System.Windows;
using System.Windows.Media;
public static class IconGeo
{
    // 所有形状都在 11 x 18 网格单位内：尖端 (0,0)，左边竖直，右上边沿 45° 到 (11,11)
    public static readonly double[] Classic = { 0,0, 0,16, 4,12, 7,18, 9,17, 6,11, 11,11 };
    // Mac 箭头：尾巴更斜更细、缺口更深
    public static readonly double[] Mac     = { 0,0, 0,15.6, 3.6,12.2, 6.2,17.8, 8.4,16.9, 5.9,11.3, 11,11 };
    // 纸飞机：右翼尖 (11,11)、机尾凹口 (5.2,10.4)、左翼尾 (0,16)；龙骨从折线向左下伸出
    public static readonly double[] PlaneRight = { 0,0, 11,11, 5.2,10.4 };
    public static readonly double[] PlaneLeft  = { 0,0, 5.2,10.4, 0,16 };
    public static readonly double[] PlaneKeel  = { 0.9,1.8, 5.2,10.4, 3.4,13.6, 2.2,11.6 };

    public static PathGeometry Poly(double[] p, double s, double ox, double oy)
    {
        var f = new PathFigure { StartPoint = new Point(ox + p[0] * s, oy + p[1] * s), IsClosed = true };
        for (int i = 2; i < p.Length; i += 2)
            f.Segments.Add(new LineSegment(new Point(ox + p[i] * s, oy + p[i + 1] * s), true));
        var g = new PathGeometry();
        g.Figures.Add(f);
        return g;
    }
}
'@ -ReferencedAssemblies PresentationCore, WindowsBase, System.Xaml

function New-Brush([string]$hex) {
    $b = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString($hex))
    $b.Freeze(); $b
}
function New-Pen($brush, [double]$w, [string]$join = 'Round') {
    $p = New-Object System.Windows.Media.Pen $brush, $w
    $p.LineJoin = $join; $p.StartLineCap = 'Round'; $p.EndLineCap = 'Round'; $p
}

$Bg     = New-Brush '#1F2937'
$White  = New-Brush '#FFFFFF'
$Black  = New-Brush '#0B0B0F'
$SkyHi  = New-Brush '#BAE6FD'   # 纸飞机右翼（亮面）
$SkyMid = New-Brush '#38BDF8'   # 纸飞机左翼
$SkyLo  = New-Brush '#0369A1'   # 纸飞机龙骨（暗面）

function Draw-Plane($dc, [double]$s, [double]$x, [double]$y) {
    $dc.DrawGeometry($SkyMid, $null, [IconGeo]::Poly([IconGeo]::PlaneLeft,  $s, $x, $y))
    $dc.DrawGeometry($SkyLo,  $null, [IconGeo]::Poly([IconGeo]::PlaneKeel,  $s, $x, $y))
    $dc.DrawGeometry($SkyHi,  $null, [IconGeo]::Poly([IconGeo]::PlaneRight, $s, $x, $y))
}
function Draw-Mac($dc, [double]$s, [double]$x, [double]$y) {
    # 黑色箭头 + 白色描边（描边宽度随尺寸缩放）
    $dc.DrawGeometry($Black, (New-Pen $White ($s * 1.1) 'Round'), [IconGeo]::Poly([IconGeo]::Mac, $s, $x, $y))
}
function Draw-Classic($dc, [double]$s, [double]$x, [double]$y, [double]$thicken = 0) {
    $pen = if ($thicken -gt 0) { New-Pen $White $thicken 'Miter' } else { $null }
    $dc.DrawGeometry($White, $pen, [IconGeo]::Poly([IconGeo]::Classic, $s, $x, $y))
}

function Render-Icon([int]$size) {
    $dv = New-Object System.Windows.Media.DrawingVisual
    $dc = $dv.RenderOpen()
    $k = $size / 256.0
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform $k, $k))
    $dc.DrawRoundedRectangle($Bg, $null, (New-Object System.Windows.Rect 8, 8, 240, 240), 56, 56)

    if ($size -le 28) {
        # 小尺寸：只保留纸飞机 + 经典箭头并放大，保证 16px 下仍能看清
        $s = 7.6
        Draw-Plane   $dc $s 36 40
        Draw-Classic $dc $s 130 86 4
    } else {
        # 三个指针同一大小、同一朝向；尖端等距落在一条直线上 → 对应边线全部平行
        $s = 5.4; $x0 = 30; $y0 = 44; $dx = 68; $dy = 36
        Draw-Plane   $dc $s $x0               $y0                 # 左上：纸飞机
        Draw-Mac     $dc $s ($x0 + $dx)       ($y0 + $dy)         # 中间：Mac 箭头
        Draw-Classic $dc $s ($x0 + 2 * $dx)   ($y0 + 2 * $dy)     # 右下：经典箭头
    }

    $dc.Pop(); $dc.Close()
    $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv); $rtb.Freeze()
    $rtb
}

function Get-PngBytes($bmp) {
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object System.IO.MemoryStream
    $enc.Save($ms)
    , $ms.ToArray()   # 逗号防止 PowerShell 把字节数组展开成逐个字节
}

$OutDir = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

# 覆盖 Windows 常见缩放比例下的各处图标尺寸:
#   小图标(标题栏/资源管理器列表) 16 x 100%,125%,150%,175%,200%,225%,250%,300%,350% = 16,20,24,28,32,36,40,48,56
#   任务栏/开始菜单/中图标        32 x 同上                                         = 32,40,48,56,64,72,80,96,112
#   大图标/超大图标                128, 256
$sizes = 16, 20, 24, 28, 32, 36, 40, 48, 56, 64, 72, 80, 96, 112, 128, 256
$images = @{}
foreach ($s in $sizes) { $images[$s] = Render-Icon $s }

# ---- 写 ICO（PNG 压缩条目，Windows Vista 起支持）
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $ms
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$data = New-Object 'System.Collections.Generic.List[byte[]]'
foreach ($s in $sizes) { $data.Add([byte[]](Get-PngBytes $images[$s])) }
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$data[$i].Length); $bw.Write([uint32]$offset)
    $offset += $data[$i].Length
}
foreach ($d in $data) { $bw.Write($d) }
$bw.Flush()
[IO.File]::WriteAllBytes((Join-Path $OutDir 'app.ico'), $ms.ToArray())
[IO.File]::WriteAllBytes((Join-Path $OutDir 'icon-256.png'), (Get-PngBytes (Render-Icon 256)))
[IO.File]::WriteAllBytes((Join-Path $OutDir 'icon-1024.png'), (Get-PngBytes (Render-Icon 1024)))
Write-Host "已生成: $OutDir\app.ico（$($sizes -join '/') px）"

# ---- 可选：生成对比预览图（各尺寸放大到 128px，便于检查小尺寸效果）
if ($PreviewDir) {
    New-Item -ItemType Directory -Force -Path $PreviewDir | Out-Null
    $show = 16, 20, 24, 28, 32, 40, 48, 64, 256
    $dv = New-Object System.Windows.Media.DrawingVisual
    [System.Windows.Media.RenderOptions]::SetBitmapScalingMode($dv, 'NearestNeighbor')
    $dc = $dv.RenderOpen()
    $dc.DrawRectangle((New-Brush '#E5E7EB'), $null, (New-Object System.Windows.Rect 0, 0, (148 * $show.Count + 20), 168))
    for ($i = 0; $i -lt $show.Count; $i++) {
        $dc.DrawImage($images[$show[$i]], (New-Object System.Windows.Rect (20 + 148 * $i), 20, 128, 128))
    }
    $dc.Close()
    $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap (148 * $show.Count + 20), 168, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv)
    [IO.File]::WriteAllBytes((Join-Path $PreviewDir 'icon-preview.png'), (Get-PngBytes $rtb))
}
