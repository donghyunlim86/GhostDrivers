# SVG 아이콘 → .ico (16~256px)
# 실행: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1            (assets\icon-flat.svg → src\app.ico, 단색 한 장만 쓸 때. 크기별 단계 아이콘은 build-icon.ps1)
#       powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1 -Svg 시안.svg -PngDir 폴더   (크기별 PNG 만 출력)
#       -Edge 를 붙이면 Edge 로 렌더 → 그라데이션·투명도·필터(블러) 등 SVG 전체 기능 사용 가능
#
# 지원하는 SVG 범위 (아이콘 그리기에 충분한 정도):
#   · path / circle / ellipse, <g> 의 fill·stroke·stroke-width 상속
#   · <g transform="translate(x,y) scale(s)"> : 이동·확대
#   · mask="url(#이름)" : <mask> 안의 검은(fill/stroke="black") 도형 부분을 비움 (구멍·여백)
param(
  [string]$Svg = (Join-Path (Split-Path $PSScriptRoot -Parent) "assets\icon-flat.svg"),
  [string]$Ico = (Join-Path (Split-Path $PSScriptRoot -Parent) "src\app.ico"),
  [string]$PngDir = "",
  [switch]$Edge,     # 그라데이션·투명도·블러 등 전체 SVG 기능이 필요할 때: Microsoft Edge 로 1024px 렌더 후 크기별 축소
  [string]$PackDir = ""   # 이미 만든 icon-{크기}.png 들을 그대로 .ico 로 묶기 (크기별로 다른 그림을 쓸 때, tools\build-icon.ps1 이 사용)
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName PresentationCore, WindowsBase
if ($PackDir -eq "") { [xml]$doc = Get-Content $Svg -Raw -Encoding UTF8 }
$inv = [Globalization.CultureInfo]::InvariantCulture
function Num($e, $a) { [double]::Parse($e.GetAttribute($a), $inv) }

function Geo($e) {
  switch ($e.LocalName) {
    "path"    { return [Windows.Media.Geometry]::Parse($e.GetAttribute("d")) }
    "circle"  { $r = Num $e "r"; return New-Object Windows.Media.EllipseGeometry (New-Object Windows.Point (Num $e "cx"), (Num $e "cy")), $r, $r }
    "ellipse" { return New-Object Windows.Media.EllipseGeometry (New-Object Windows.Point (Num $e "cx"), (Num $e "cy")), (Num $e "rx"), (Num $e "ry") }
  }
  return $null
}

function Attr($e, $name, $inherited) { $v = $e.GetAttribute($name); if ($v -ne "") { return $v } else { return $inherited } }
function BrushOf($v) { if ($v -eq $null -or $v -eq "none") { return $null }; New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($v)) }
function PenOf($color, $width) {
  $b = BrushOf $color; if ($b -eq $null) { return $null }
  $p = New-Object Windows.Media.Pen $b, ([double]::Parse($width, $inv))
  $p.StartLineCap = "Round"; $p.EndLineCap = "Round"; $p.LineJoin = "Round"; return $p
}

function Inherit($e, $name) { while ($e -ne $null -and $e.NodeType -eq "Element") { $v = $e.GetAttribute($name); if ($v -ne "") { return $v }; $e = $e.ParentNode }; return "" }
# <mask> 안의 검은 도형 = 비울 부분. 선(stroke)으로 된 도형은 선 두께만큼 비움
function MaskClip($maskId) {
  $m = $doc.SelectSingleNode("//*[local-name()='mask' and @id='$maskId']")
  $holes = New-Object Windows.Media.GeometryGroup; $holes.FillRule = "Nonzero"
  foreach ($c in $m.SelectNodes(".//*")) {
    $g = Geo $c; if ($g -eq $null) { continue }
    if ((Inherit $c "fill") -eq "black") { $holes.Children.Add($g) }
    if ((Inherit $c "stroke") -eq "black") { $holes.Children.Add($g.GetWidenedPathGeometry((PenOf "#000" (Inherit $c "stroke-width")))) }
  }
  New-Object Windows.Media.CombinedGeometry "Exclude", (New-Object Windows.Media.RectangleGeometry (New-Object Windows.Rect 0,0,256,256)), $holes
}

# fill / stroke / stroke-width 는 부모 <g> 에서 물려받음
function Build($node, $fill, $stroke, $sw) {
  $grp = New-Object Windows.Media.DrawingGroup
  foreach ($c in $node.ChildNodes) {
    if ($c.NodeType -ne "Element" -or $c.LocalName -eq "defs") { continue }
    $f = Attr $c "fill" $fill; $s = Attr $c "stroke" $stroke; $w = Attr $c "stroke-width" $sw
    if ($c.LocalName -eq "g") {
      $sub = Build $c $f $s $w
      $tf = $c.GetAttribute("transform")
      if ($tf -ne "") {
        # translate(x,y) / scale(s) 목록. SVG 는 오른쪽 것부터 적용 → 뒤집어서 쌓음
        $tg = New-Object Windows.Media.TransformGroup
        $ops = @([regex]::Matches($tf, "(translate|scale)\(([^)]*)\)")); [array]::Reverse($ops)
        foreach ($op in $ops) {
          $n = @($op.Groups[2].Value -split "[ ,]+" | ? { $_ -ne "" } | % { [double]::Parse($_, $inv) })
          if ($n.Count -eq 1) { $n += $(if ($op.Groups[1].Value -eq "scale") { $n[0] } else { 0 }) }
          if ($op.Groups[1].Value -eq "translate") { $tg.Children.Add((New-Object Windows.Media.TranslateTransform $n[0], $n[1])) }
          else { $tg.Children.Add((New-Object Windows.Media.ScaleTransform $n[0], $n[1])) }
        }
        $sub.Transform = $tg
      }
      $mask = $c.GetAttribute("mask")
      if ($mask -match "url\(#(.+)\)") { $sub.ClipGeometry = MaskClip $Matches[1] }
      $grp.Children.Add($sub); continue
    }
    $g = Geo $c
    if ($g -eq $null) { continue }
    $grp.Children.Add((New-Object Windows.Media.GeometryDrawing (BrushOf $f), (PenOf $s $w), $g))
  }
  return $grp
}
if ($PackDir -ne "") { }
elseif (-not $Edge) { $all = Build $doc.svg "black" "none" "1" }
else {
  $msedge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | ? { Test-Path $_ } | select -First 1
  if (-not $msedge) { throw "Microsoft Edge 를 찾을 수 없음" }
  $tmp = Join-Path ([IO.Path]::GetTempPath()) ("make-icon-" + [guid]::NewGuid().ToString("N")); New-Item -ItemType Directory $tmp | Out-Null
  Copy-Item $Svg (Join-Path $tmp "icon.svg")
  [IO.File]::WriteAllText((Join-Path $tmp "page.html"), '<html><body style="margin:0;background:transparent"><img src="icon.svg" width="1024" height="1024" style="display:block"></body></html>')
  $shot = Join-Path $tmp "shot.png"
  $edgeArgs = @("--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1", "--default-background-color=00000000",
            "--user-data-dir=$tmp\profile", "--window-size=1024,1024", "--screenshot=$shot", ("file:///" + ($tmp -replace "\\", "/") + "/page.html"))
  $ErrorActionPreference = "Continue"; & $msedge @edgeArgs 2>&1 | Out-Null; $ErrorActionPreference = "Stop"
  if (-not (Test-Path $shot)) { throw "Edge 렌더 실패" }
  Add-Type -AssemblyName System.Drawing
  $big = New-Object Drawing.Bitmap (New-Object IO.MemoryStream (,[IO.File]::ReadAllBytes($shot)))
  Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

function Render($s) {
  if ($PackDir -ne "") {
    $fs = [IO.File]::OpenRead((Join-Path $PackDir "icon-$s.png"))
    try { return [Windows.Media.Imaging.BitmapFrame]::Create($fs, "None", "OnLoad") } finally { $fs.Dispose() }
  }
  if ($Edge) {
    # 고품질 축소: 절반씩 줄여 가다가 마지막에 목표 크기로 (계단 현상 방지)
    $cur = $big; $w = 1024
    while ($w / 2 -ge $s) {
      $w = [int]($w / 2); $nb = New-Object Drawing.Bitmap $w, $w, ([Drawing.Imaging.PixelFormat]::Format32bppPArgb)
      $gr = [Drawing.Graphics]::FromImage($nb); $gr.InterpolationMode = "HighQualityBicubic"; $gr.PixelOffsetMode = "HighQuality"; $gr.CompositingMode = "SourceCopy"
      $gr.DrawImage($cur, 0, 0, $w, $w); $gr.Dispose(); $cur = $nb
    }
    if ($w -ne $s) {
      $nb = New-Object Drawing.Bitmap $s, $s, ([Drawing.Imaging.PixelFormat]::Format32bppPArgb)
      $gr = [Drawing.Graphics]::FromImage($nb); $gr.InterpolationMode = "HighQualityBicubic"; $gr.PixelOffsetMode = "HighQuality"; $gr.CompositingMode = "SourceCopy"
      $gr.DrawImage($cur, 0, 0, $s, $s); $gr.Dispose(); $cur = $nb
    }
    $ms = New-Object IO.MemoryStream; $cur.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $ms.Position = 0
    return [Windows.Media.Imaging.BitmapFrame]::Create($ms, "None", "OnLoad")
  }
  $dv = New-Object Windows.Media.DrawingVisual
  $dc = $dv.RenderOpen()
  $dc.PushTransform((New-Object Windows.Media.ScaleTransform ($s / 256.0), ($s / 256.0)))
  $dc.DrawDrawing($all); $dc.Close()
  $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap $s, $s, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
  $bmp.Render($dv); return $bmp
}
function Png($bmp) {
  $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
  $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
  $ms = New-Object IO.MemoryStream; $enc.Save($ms); return ,$ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
if ($PackDir -ne "") { $sizes = @($sizes | ? { Test-Path (Join-Path $PackDir "icon-$_.png") }) }

if ($PngDir -ne "") {
  New-Item -ItemType Directory -Force $PngDir | Out-Null
  foreach ($s in $sizes) { [IO.File]::WriteAllBytes((Join-Path $PngDir "icon-$s.png"), (Png (Render $s))) }
  "PNG 출력: $PngDir"
  return
}

$frames = @()
foreach ($s in $sizes) {
  $bmp = Render $s
  if ($s -eq 256) {
    $data = Png $bmp     # 256 은 PNG (용량 작음)
  } else {
    # 작은 크기는 32비트 BMP(DIB) → 모든 Windows 구성 요소가 읽을 수 있음
    $conv = New-Object Windows.Media.Imaging.FormatConvertedBitmap $bmp, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
    $px = New-Object byte[] ($s * $s * 4); $conv.CopyPixels($px, $s * 4, 0)
    $ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $ms
    $bw.Write([uint32]40); $bw.Write([int32]$s); $bw.Write([int32]($s * 2)); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]0); $bw.Write([uint32]($s * $s * 4)); $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([uint32]0); $bw.Write([uint32]0)
    for ($y = $s - 1; $y -ge 0; $y--) { $bw.Write($px, $y * $s * 4, $s * 4) }      # 아래→위 순서
    $bw.Write((New-Object byte[] ([int]([Math]::Ceiling($s / 32.0) * 4) * $s)))     # AND 마스크 (알파 사용하므로 0)
    $data = $ms.ToArray()
  }
  $frames += ,@($s, $data)
}

$out = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
  $s = $f[0]; $d = $f[1]
  $w.Write([byte]($s % 256)); $w.Write([byte]($s % 256)); $w.Write([byte]0); $w.Write([byte]0)
  $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$d.Length); $w.Write([uint32]$offset)
  $offset += $d.Length
}
foreach ($f in $frames) { $w.Write([byte[]]$f[1]) }
[IO.File]::WriteAllBytes($Ico, $out.ToArray())
"$Ico 생성 완료 ($($frames.Count)개 크기)"
