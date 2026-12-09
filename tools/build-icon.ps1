# 크기별로 다른 그림을 섞어 .ico 만들기
#   큰 크기  : 글래스(Liquid Glass) SVG  → Edge 로 렌더
#   중간 크기: 플랫(단색) SVG
#   작은 크기: 픽셀아트 텍스트 (한 글자 = 1픽셀)
# 실행: powershell -ExecutionPolicy Bypass -File tools\build-icon.ps1                 (→ src\app.ico)
#       powershell -ExecutionPolicy Bypass -File tools\build-icon.ps1 -PngDir 폴더    (크기별 PNG 만, 미리보기용)
param(
  [string]$Ico = (Join-Path (Split-Path $PSScriptRoot -Parent) "src\app.ico"),
  [string]$PngDir = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent

# ── 단계 설정: 어떤 크기에 어떤 그림을 쓸지 (여기만 고치면 됨) ──
$tiers = @(
  @{ Kind = "svg";   File = "assets\icon-glass.svg"; Edge = $true;  Sizes = 256, 64, 48 }
  @{ Kind = "svg";   File = "assets\icon-flat.svg";  Edge = $false; Sizes = 40, 32, 24, 20 }
  @{ Kind = "pixel"; File = "assets\icon-16.txt";                    Sizes = 16 }
)

Add-Type -AssemblyName System.Drawing
$out = if ($PngDir -ne "") { $PngDir } else { Join-Path ([IO.Path]::GetTempPath()) ("build-icon-" + [guid]::NewGuid().ToString("N")) }
New-Item -ItemType Directory -Force $out | Out-Null
$make = Join-Path $PSScriptRoot "make-icon.ps1"

foreach ($t in $tiers) {
  $src = Join-Path $root $t.File
  if ($t.Kind -eq "svg") {
    $tmp = Join-Path $out ("_" + [IO.Path]::GetFileNameWithoutExtension($src))
    $a = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $make, "-Svg", $src, "-PngDir", $tmp)
    if ($t.Edge) { $a += "-Edge" }
    & powershell @a | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "$($t.File) 렌더 실패" }
    foreach ($s in $t.Sizes) { Copy-Item (Join-Path $tmp "icon-$s.png") (Join-Path $out "icon-$s.png") -Force }
    Remove-Item $tmp -Recurse -Force
  } else {
    # 픽셀아트: "글자=#색" 팔레트 → "---" → 그림 줄들
    $lines = Get-Content $src -Encoding UTF8 | ? { $_ -notmatch "^\s*#" -and $_.Trim() -ne "" }
    $pal = @{}; $rows = @(); $inGrid = $false
    foreach ($l in $lines) {
      if ($l.Trim() -eq "---") { $inGrid = $true; continue }
      if ($inGrid) { $rows += $l.TrimEnd() } elseif ($l -match "^(.)=(#[0-9A-Fa-f]{6})") { $pal[[string]$Matches[1]] = [Drawing.ColorTranslator]::FromHtml($Matches[2]) }
    }
    $n = $rows.Count
    foreach ($r in $rows) { if ($r.Length -ne $n) { throw "$($t.File): 줄 길이가 $n 이 아님 → '$r'" } }
    foreach ($s in $t.Sizes) {
      if ($s % $n -ne 0) { throw "$($t.File) 는 ${n}px 그림이라 ${s}px 로 정확히 키울 수 없음" }
      $k = $s / $n
      $bmp = New-Object Drawing.Bitmap $s, $s, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
      for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) {
        $ch = [string]$rows[$y][$x]
        if ($ch -eq ".") { continue }
        if (-not $pal.ContainsKey($ch)) { throw "$($t.File): 팔레트에 없는 글자 '$ch'" }
        for ($dy = 0; $dy -lt $k; $dy++) { for ($dx = 0; $dx -lt $k; $dx++) { $bmp.SetPixel($x * $k + $dx, $y * $k + $dy, $pal[$ch]) } }
      } }
      $bmp.Save((Join-Path $out "icon-$s.png"), [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    }
  }
}

if ($PngDir -ne "") { "PNG 출력: $PngDir"; return }
& powershell -NoProfile -ExecutionPolicy Bypass -File $make -PackDir $out -Ico $Ico
Remove-Item $out -Recurse -Force