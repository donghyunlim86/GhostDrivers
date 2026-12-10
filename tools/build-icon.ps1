# 크기별로 다른 그림을 섞어 .ico 만들기
#   큰 크기  : 글래스(Liquid Glass) SVG  → Edge 로 렌더
#   중간 크기: 플랫(단색) SVG
#   작은 크기: 픽셀아트 텍스트 (한 글자 = 1픽셀)
#
# 실행:
#   powershell -ExecutionPolicy Bypass -File tools\build-icon.ps1                 (→ src\app.ico)
#   powershell -ExecutionPolicy Bypass -File tools\build-icon.ps1 -PngDir 폴더    (크기별 PNG 만, 미리보기용)
param(
  [string]$Ico = (Join-Path (Split-Path $PSScriptRoot -Parent) "src\app.ico"),
  [string]$PngDir = ""
)

$ErrorActionPreference = "Stop"

# ── 단계 설정: 어떤 크기에 어떤 그림을 쓸지 (여기만 고치면 됨) ───────────────────
$tiers = @(
  @{ Kind = "svg";   File = "assets\icon-glass.svg"; Edge = $true;  Sizes = 256, 64, 48 }
  @{ Kind = "svg";   File = "assets\icon-flat.svg";  Edge = $false; Sizes = 40, 32, 24, 20 }
  @{ Kind = "pixel"; File = "assets\icon-16.txt";                    Sizes = 16 }
)

$projectRoot = Split-Path $PSScriptRoot -Parent
$makeIcon = Join-Path $PSScriptRoot "make-icon.ps1"
Add-Type -AssemblyName System.Drawing

# PowerShell 은 함수를 쓰기 전에 정의해야 하므로 도우미가 먼저 오고, 실제 실행 순서는 맨 아래 '실행' 부분에 있습니다.

# ── SVG 단계: make-icon.ps1 로 렌더해서 필요한 크기만 가져옴 ──────────────

function Render-SvgTier($tier, $svgPath, $outDir) {
  $workDir = Join-Path $outDir ("_" + [IO.Path]::GetFileNameWithoutExtension($svgPath))

  $makeArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $makeIcon, "-Svg", $svgPath, "-PngDir", $workDir)
  if ($tier.Edge) { $makeArgs += "-Edge" }
  & powershell @makeArgs | Out-Null
  if ($LASTEXITCODE -ne 0) { throw "$($tier.File) 렌더 실패" }

  foreach ($size in $tier.Sizes) {
    Copy-Item (Join-Path $workDir "icon-$size.png") (Join-Path $outDir "icon-$size.png") -Force
  }
  Remove-Item $workDir -Recurse -Force
}

# ── 픽셀아트 단계: 텍스트 그림을 정수 배로 키워 PNG 로 ───────────────────────
# 파일 형식: "글자=#색" 팔레트 줄들 → "---" → 그림 줄들 ("." 은 투명, "#" 으로 시작하는 줄은 주석)

function Render-PixelTier($tier, $textPath, $outDir) {
  $lines = Get-Content $textPath -Encoding UTF8 | Where-Object { $_ -notmatch "^\s*#" -and $_.Trim() -ne "" }

  # 팔레트 글자는 대소문자를 구분함 ("W"=흰색, "w"=연분홍). @{} 는 구분하지 않으므로 Ordinal 비교 테이블을 씀
  $palette = New-Object Collections.Hashtable ([StringComparer]::Ordinal)
  $rows = @()
  $inGrid = $false
  foreach ($line in $lines) {
    if ($line.Trim() -eq "---") {
      $inGrid = $true
      continue
    }
    if ($inGrid) {
      $rows += $line.TrimEnd()
    } elseif ($line -match "^(.)=(#[0-9A-Fa-f]{6})") {
      $palette[[string]$Matches[1]] = [Drawing.ColorTranslator]::FromHtml($Matches[2])
    }
  }

  # 그림은 정사각형이어야 함
  $gridSize = $rows.Count
  foreach ($row in $rows) {
    if ($row.Length -ne $gridSize) { throw "$($tier.File): 줄 길이가 $gridSize 이 아님 → '$row'" }
  }

  foreach ($size in $tier.Sizes) {
    if ($size % $gridSize -ne 0) { throw "$($tier.File) 는 ${gridSize}px 그림이라 ${size}px 로 정확히 키울 수 없음" }
    $scale = $size / $gridSize   # 그림 1칸 = scale × scale 픽셀

    $bitmap = New-Object Drawing.Bitmap $size, $size, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    for ($y = 0; $y -lt $gridSize; $y++) {
      for ($x = 0; $x -lt $gridSize; $x++) {
        $char = [string]$rows[$y][$x]
        if ($char -eq ".") { continue }
        if (-not $palette.ContainsKey($char)) { throw "$($tier.File): 팔레트에 없는 글자 '$char'" }

        for ($dy = 0; $dy -lt $scale; $dy++) {
          for ($dx = 0; $dx -lt $scale; $dx++) {
            $bitmap.SetPixel($x * $scale + $dx, $y * $scale + $dy, $palette[$char])
          }
        }
      }
    }
    $bitmap.Save((Join-Path $outDir "icon-$size.png"), [Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
  }
}

# ── 실행 ────────────────────────────────────────────────────

# 1) 단계별로 크기별 PNG 만들기 (-PngDir 이 없으면 임시 폴더에)
if ($PngDir -ne "") {
  $pngOut = $PngDir
} else {
  $pngOut = Join-Path ([IO.Path]::GetTempPath()) ("build-icon-" + [guid]::NewGuid().ToString("N"))
}
New-Item -ItemType Directory -Force $pngOut | Out-Null

foreach ($tier in $tiers) {
  $source = Join-Path $projectRoot $tier.File
  if ($tier.Kind -eq "svg") {
    Render-SvgTier $tier $source $pngOut
  } else {
    Render-PixelTier $tier $source $pngOut
  }
}

if ($PngDir -ne "") {
  "PNG 출력: $PngDir"
  return
}

# 2) PNG 들을 그대로 .ico 하나로 묶기
& powershell -NoProfile -ExecutionPolicy Bypass -File $makeIcon -PackDir $pngOut -Ico $Ico
Remove-Item $pngOut -Recurse -Force

# 3) 앱 시작 화면용 큰 그림 (화면 배율이 높아도 선명하게)
& powershell -NoProfile -ExecutionPolicy Bypass -File $makeIcon -Svg (Join-Path $projectRoot "assets\icon-glass.svg") -Edge -Only 512 -PngDir (Split-Path $Ico -Parent)
