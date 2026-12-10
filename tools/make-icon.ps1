# SVG 아이콘 → .ico (16~256px) 만들기
# 크기마다 다른 그림을 섞는 '단계 아이콘'은 tools\build-icon.ps1 이 이 스크립트를 불러서 만듭니다.
#
# 실행:
#   powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
#       → assets\icon-flat.svg 한 장으로 src\app.ico 생성
#   powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1 -Svg 시안.svg -PngDir 폴더
#       → .ico 대신 크기별 PNG 만 출력
#   -Edge 를 붙이면 Edge 로 렌더 → 그라데이션·투명도·필터(블러) 등 SVG 전체 기능 사용 가능
#
# Edge 없이 직접 그릴 때 지원하는 SVG 범위 (아이콘 그리기에 충분한 정도):
#   · path / circle / ellipse, <g> 의 fill·stroke·stroke-width 상속
#   · <g transform="translate(x,y) scale(s)"> : 이동·확대
#   · mask="url(#이름)" : <mask> 안의 검은(fill/stroke="black") 도형 부분을 비움 (구멍·여백)
param(
  [string]$Svg = (Join-Path (Split-Path $PSScriptRoot -Parent) "assets\icon-flat.svg"),
  [string]$Ico = (Join-Path (Split-Path $PSScriptRoot -Parent) "src\app.ico"),
  [string]$PngDir = "",

  # 그라데이션·투명도·블러 등 전체 SVG 기능이 필요할 때: Microsoft Edge 로 1024px 렌더 후 크기별 축소
  [switch]$Edge,

  # 이 크기 하나만 만들기 (시작 화면용 512px 처럼 .ico 에 없는 크기)
  [int]$Only = 0,

  # 이미 만든 icon-{크기}.png 들을 그대로 .ico 로 묶기 (크기별로 다른 그림을 쓸 때, tools\build-icon.ps1 이 사용)
  [string]$PackDir = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName PresentationCore, WindowsBase

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
if ($Only -gt 0) { $sizes = @($Only) }
$invariant = [Globalization.CultureInfo]::InvariantCulture   # 소수점은 항상 "." 으로 읽기

# PowerShell 은 함수를 쓰기 전에 정의해야 하므로 도우미가 먼저 오고, 실제 실행 순서는 맨 아래 '실행' 부분에 있습니다.

# ── SVG 읽기 (Edge 없이 직접 그릴 때) ──────────────────────────────

function Get-Number($element, $name) {
  [double]::Parse($element.GetAttribute($name), $invariant)
}

# SVG 도형 하나 → WPF 도형. 지원하지 않는 요소는 $null
function Get-Geometry($element) {
  switch ($element.LocalName) {
    "path" {
      return [Windows.Media.Geometry]::Parse($element.GetAttribute("d"))
    }
    "circle" {
      $center = New-Object Windows.Point (Get-Number $element "cx"), (Get-Number $element "cy")
      $radius = Get-Number $element "r"
      return New-Object Windows.Media.EllipseGeometry $center, $radius, $radius
    }
    "ellipse" {
      $center = New-Object Windows.Point (Get-Number $element "cx"), (Get-Number $element "cy")
      return New-Object Windows.Media.EllipseGeometry $center, (Get-Number $element "rx"), (Get-Number $element "ry")
    }
  }
  return $null
}

# 요소에 속성이 있으면 그 값, 없으면 부모에게서 물려받은 값
function Get-OwnOrInherited($element, $name, $inherited) {
  $value = $element.GetAttribute($name)
  if ($value -ne "") { return $value } else { return $inherited }
}

# 요소 자신부터 위로 올라가며 처음 만나는 속성 값 (없으면 "")
function Find-InheritedAttribute($element, $name) {
  while ($element -ne $null -and $element.NodeType -eq "Element") {
    $value = $element.GetAttribute($name)
    if ($value -ne "") { return $value }
    $element = $element.ParentNode
  }
  return ""
}

function New-Brush($color) {
  if ($color -eq $null -or $color -eq "none") { return $null }
  New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($color))
}

function New-RoundPen($color, $width) {
  $brush = New-Brush $color
  if ($brush -eq $null) { return $null }

  $pen = New-Object Windows.Media.Pen $brush, ([double]::Parse($width, $invariant))
  $pen.StartLineCap = "Round"
  $pen.EndLineCap = "Round"
  $pen.LineJoin = "Round"
  return $pen
}

# <mask> 안의 검은 도형 = 비울 부분. 선(stroke)으로 된 도형은 선 두께만큼 비움
function Get-MaskClip($maskId) {
  $mask = $svgDoc.SelectSingleNode("//*[local-name()='mask' and @id='$maskId']")
  $holes = New-Object Windows.Media.GeometryGroup
  $holes.FillRule = "Nonzero"

  foreach ($shape in $mask.SelectNodes(".//*")) {
    $geometry = Get-Geometry $shape
    if ($geometry -eq $null) { continue }

    if ((Find-InheritedAttribute $shape "fill") -eq "black") {
      $holes.Children.Add($geometry)
    }
    if ((Find-InheritedAttribute $shape "stroke") -eq "black") {
      $strokePen = New-RoundPen "#000" (Find-InheritedAttribute $shape "stroke-width")
      $holes.Children.Add($geometry.GetWidenedPathGeometry($strokePen))
    }
  }

  # 256×256 캔버스 전체에서 구멍만 빼낸 영역
  $canvas = New-Object Windows.Media.RectangleGeometry (New-Object Windows.Rect 0, 0, 256, 256)
  New-Object Windows.Media.CombinedGeometry "Exclude", $canvas, $holes
}

# transform="translate(x,y) scale(s) ..." → WPF TransformGroup
function Get-Transform($transformText) {
  $group = New-Object Windows.Media.TransformGroup

  # SVG 는 오른쪽 것부터 적용 → 뒤집어서 쌓음
  $ops = @([regex]::Matches($transformText, "(translate|scale)\(([^)]*)\)"))
  [array]::Reverse($ops)

  foreach ($op in $ops) {
    $kind = $op.Groups[1].Value
    $numbers = @($op.Groups[2].Value -split "[ ,]+" |
                 Where-Object { $_ -ne "" } |
                 ForEach-Object { [double]::Parse($_, $invariant) })

    # 값이 하나뿐이면: scale(s) = scale(s,s), translate(x) = translate(x,0)
    if ($numbers.Count -eq 1) {
      $numbers += $(if ($kind -eq "scale") { $numbers[0] } else { 0 })
    }

    if ($kind -eq "translate") {
      $group.Children.Add((New-Object Windows.Media.TranslateTransform $numbers[0], $numbers[1]))
    } else {
      $group.Children.Add((New-Object Windows.Media.ScaleTransform $numbers[0], $numbers[1]))
    }
  }
  return $group
}

# SVG 요소 트리 → WPF DrawingGroup. fill / stroke / stroke-width 는 부모 <g> 에서 물려받음
function Build-Drawing($node, $fill, $stroke, $strokeWidth) {
  $group = New-Object Windows.Media.DrawingGroup

  foreach ($child in $node.ChildNodes) {
    if ($child.NodeType -ne "Element" -or $child.LocalName -eq "defs") { continue }

    $childFill = Get-OwnOrInherited $child "fill" $fill
    $childStroke = Get-OwnOrInherited $child "stroke" $stroke
    $childStrokeWidth = Get-OwnOrInherited $child "stroke-width" $strokeWidth

    if ($child.LocalName -eq "g") {
      $subGroup = Build-Drawing $child $childFill $childStroke $childStrokeWidth

      $transformText = $child.GetAttribute("transform")
      if ($transformText -ne "") {
        $subGroup.Transform = Get-Transform $transformText
      }

      $maskRef = $child.GetAttribute("mask")
      if ($maskRef -match "url\(#(.+)\)") {
        $subGroup.ClipGeometry = Get-MaskClip $Matches[1]
      }

      $group.Children.Add($subGroup)
      continue
    }

    $geometry = Get-Geometry $child
    if ($geometry -eq $null) { continue }

    $brush = New-Brush $childFill
    $pen = New-RoundPen $childStroke $childStrokeWidth
    $drawing = New-Object Windows.Media.GeometryDrawing $brush, $pen, $geometry
    $group.Children.Add($drawing)
  }
  return $group
}

# ── Edge 로 렌더 ─────────────────────────────────────────────

# SVG 를 headless Edge 로 1024×1024 투명 배경 스크린샷 → System.Drawing.Bitmap
function Get-EdgeSnapshot($svgPath) {
  $edgeCandidates = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
  )
  $msedge = $edgeCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
  if (-not $msedge) { throw "Microsoft Edge 를 찾을 수 없음" }

  $workDir = Join-Path ([IO.Path]::GetTempPath()) ("make-icon-" + [guid]::NewGuid().ToString("N"))
  New-Item -ItemType Directory $workDir | Out-Null
  Copy-Item $svgPath (Join-Path $workDir "icon.svg")

  $pageHtml = '<html><body style="margin:0;background:transparent">' +
              '<img src="icon.svg" width="1024" height="1024" style="display:block"></body></html>'
  [IO.File]::WriteAllText((Join-Path $workDir "page.html"), $pageHtml)

  $shot = Join-Path $workDir "shot.png"
  $pageUrl = "file:///" + ($workDir -replace "\\", "/") + "/page.html"
  $edgeArgs = @(
    "--headless=new",
    "--disable-gpu",
    "--hide-scrollbars",
    "--force-device-scale-factor=1",
    "--default-background-color=00000000",
    "--user-data-dir=$workDir\profile",
    "--window-size=1024,1024",
    "--screenshot=$shot",
    $pageUrl
  )

  # Edge 는 정상 동작 중에도 stderr 로 로그를 쏟아내므로 잠시 오류로 취급하지 않음
  $ErrorActionPreference = "Continue"
  & $msedge @edgeArgs 2>&1 | Out-Null
  $ErrorActionPreference = "Stop"
  if (-not (Test-Path $shot)) { throw "Edge 렌더 실패" }

  # 파일을 잡고 있지 않도록 메모리로 읽은 뒤 임시 폴더 삭제
  Add-Type -AssemblyName System.Drawing
  $snapshot = New-Object Drawing.Bitmap (New-Object IO.MemoryStream (,[IO.File]::ReadAllBytes($shot)))
  Remove-Item $workDir -Recurse -Force -ErrorAction SilentlyContinue
  return $snapshot
}

function Resize-Bitmap($source, $size) {
  $resized = New-Object Drawing.Bitmap $size, $size, ([Drawing.Imaging.PixelFormat]::Format32bppPArgb)
  $graphics = [Drawing.Graphics]::FromImage($resized)
  $graphics.InterpolationMode = "HighQualityBicubic"
  $graphics.PixelOffsetMode = "HighQuality"
  $graphics.CompositingMode = "SourceCopy"
  $graphics.DrawImage($source, 0, 0, $size, $size)
  $graphics.Dispose()
  return $resized
}

# ── 크기별 그림 만들기 ────────────────────────────────────────────

function Render-Icon($size) {
  if ($PackDir -ne "") {
    $stream = [IO.File]::OpenRead((Join-Path $PackDir "icon-$size.png"))
    try {
      return [Windows.Media.Imaging.BitmapFrame]::Create($stream, "None", "OnLoad")
    } finally {
      $stream.Dispose()
    }
  }

  if ($Edge) {
    # 고품질 축소: 절반씩 줄여 가다가 마지막에 목표 크기로 (계단 현상 방지)
    $current = $edgeSnapshot
    $width = 1024
    while ($width / 2 -ge $size) {
      $width = [int]($width / 2)
      $current = Resize-Bitmap $current $width
    }
    if ($width -ne $size) {
      $current = Resize-Bitmap $current $size
    }

    $stream = New-Object IO.MemoryStream
    $current.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $stream.Position = 0
    return [Windows.Media.Imaging.BitmapFrame]::Create($stream, "None", "OnLoad")
  }

  # SVG 좌표는 256×256 기준 → 목표 크기로 축소해서 그림
  $visual = New-Object Windows.Media.DrawingVisual
  $context = $visual.RenderOpen()
  $context.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 256.0), ($size / 256.0)))
  $context.DrawDrawing($svgDrawing)
  $context.Close()

  $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
  $bitmap.Render($visual)
  return $bitmap
}

function ConvertTo-PngBytes($bitmap) {
  $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
  $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
  $stream = New-Object IO.MemoryStream
  $encoder.Save($stream)
  return ,$stream.ToArray()   # 앞의 쉼표: 배열이 낱개로 풀려 나오지 않게
}

# ── .ico 파일 쓰기 ────────────────────────────────────────────

# 작은 크기는 32비트 BMP(DIB) → 모든 Windows 구성 요소가 읽을 수 있음
function ConvertTo-DibBytes($bitmap, $size) {
  $converted = New-Object Windows.Media.Imaging.FormatConvertedBitmap $bitmap, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
  $rowBytes = $size * 4
  $pixels = New-Object byte[] ($size * $rowBytes)
  $converted.CopyPixels($pixels, $rowBytes, 0)

  $stream = New-Object IO.MemoryStream
  $writer = New-Object IO.BinaryWriter $stream

  # BITMAPINFOHEADER (40바이트). 높이는 그림 + AND 마스크라서 2배
  $writer.Write([uint32]40)               # 헤더 크기
  $writer.Write([int32]$size)             # 너비
  $writer.Write([int32]($size * 2))       # 높이
  $writer.Write([uint16]1)                # 평면 수
  $writer.Write([uint16]32)               # 픽셀당 비트
  $writer.Write([uint32]0)                # 압축 없음
  $writer.Write([uint32]($size * $rowBytes))
  $writer.Write([int32]0)
  $writer.Write([int32]0)
  $writer.Write([uint32]0)
  $writer.Write([uint32]0)

  # BMP 는 아래 줄부터 위로 저장
  for ($y = $size - 1; $y -ge 0; $y--) {
    $writer.Write($pixels, $y * $rowBytes, $rowBytes)
  }

  # AND 마스크: 알파를 쓰므로 전부 0. 한 줄은 4바이트 단위로 맞춤
  $maskRowBytes = [int]([Math]::Ceiling($size / 32.0) * 4)
  $writer.Write((New-Object byte[] ($maskRowBytes * $size)))

  return ,$stream.ToArray()
}

# $frames: @(크기, 이미지 바이트) 목록
function Write-IcoFile($path, $frames) {
  $stream = New-Object IO.MemoryStream
  $writer = New-Object IO.BinaryWriter $stream

  # ICONDIR: 예약(0), 종류(1 = 아이콘), 이미지 개수
  $writer.Write([uint16]0)
  $writer.Write([uint16]1)
  $writer.Write([uint16]$frames.Count)

  # ICONDIRENTRY (16바이트씩). 이미지 데이터는 이 목록 뒤에 차례로 붙음
  $offset = 6 + 16 * $frames.Count
  foreach ($frame in $frames) {
    $size = $frame[0]
    $data = $frame[1]
    $writer.Write([byte]($size % 256))   # 너비 (256 은 0 으로 적는 규칙)
    $writer.Write([byte]($size % 256))   # 높이
    $writer.Write([byte]0)               # 팔레트 색 수
    $writer.Write([byte]0)               # 예약
    $writer.Write([uint16]1)             # 평면 수
    $writer.Write([uint16]32)            # 픽셀당 비트
    $writer.Write([uint32]$data.Length)
    $writer.Write([uint32]$offset)
    $offset += $data.Length
  }

  foreach ($frame in $frames) {
    $writer.Write([byte[]]$frame[1])
  }
  [IO.File]::WriteAllBytes($path, $stream.ToArray())
}

# ── 실행 ────────────────────────────────────────────────────

# 1) 원본 준비: 이미 만든 PNG 묶음 / Edge 스크린샷 / SVG 직접 해석 중 하나
if ($PackDir -ne "") {
  $sizes = @($sizes | Where-Object { Test-Path (Join-Path $PackDir "icon-$_.png") })
} else {
  [xml]$svgDoc = Get-Content $Svg -Raw -Encoding UTF8   # Edge 를 써도 먼저 읽어서 SVG 문법 오류를 바로 알림
  if ($Edge) {
    $edgeSnapshot = Get-EdgeSnapshot $Svg
  } else {
    $svgDrawing = Build-Drawing $svgDoc.svg "black" "none" "1"
  }
}

# 2-a) PNG 만 출력
if ($PngDir -ne "") {
  New-Item -ItemType Directory -Force $PngDir | Out-Null
  foreach ($size in $sizes) {
    [IO.File]::WriteAllBytes((Join-Path $PngDir "icon-$size.png"), (ConvertTo-PngBytes (Render-Icon $size)))
  }
  "PNG 출력: $PngDir"
  return
}

# 2-b) .ico 로 묶기 — 256 은 PNG (용량 작음), 나머지는 BMP
$frames = @()
foreach ($size in $sizes) {
  $bitmap = Render-Icon $size
  if ($size -eq 256) {
    $data = ConvertTo-PngBytes $bitmap
  } else {
    $data = ConvertTo-DibBytes $bitmap $size
  }
  $frames += ,@($size, $data)
}

Write-IcoFile $Ico $frames
"$Ico 생성 완료 ($($frames.Count)개 크기)"
