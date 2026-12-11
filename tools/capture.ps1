# Saves a picture of every screen, in Korean and English, light and dark.
# Usage: powershell -File tools\capture.ps1 <folder>
param([string]$Out = "screens")
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$folder = Join-Path ([IO.Path]::GetTempPath()) "GhostDriversCapture"
New-Item -ItemType Directory -Force $folder | Out-Null
& "$PSScriptRoot\compile.ps1" -Out "$folder\preview.exe" -Extra "/target:winexe", "/define:PREVIEW"
if ($LASTEXITCODE -ne 0) { exit 1 }

# GitHub's computer has huge program folders, and searching them takes minutes
if ($env:CI) {
    $small = Join-Path ([IO.Path]::GetTempPath()) "GhostDriversPrograms"
    New-Item -ItemType Directory -Force "$small/Vendor/App" | Out-Null
    "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)", "ProgramData" | ForEach-Object { Set-Item "Env:$_" $small }
}

$modes = "start", "scanning", "home", "devices", "rescanned", "apps", "drivers", "renumber", "traces", "settings", "about", "result", "result-failed", "thanks", "update-ready", "update-downloading", "update-done", "update-failed", "excludes", "confirm", "confirm-traces"
$failed = 0
function Capture([string]$language, [string]$mode, [string]$theme) {
    $png = "$Out\$language-$mode$(if ($theme) { "-$theme" }).png"
    $arguments = @("--preview", "`"$png`"", $mode) + @($theme | Where-Object { $_ })
    Start-Process "$folder\preview.exe" $arguments -Wait
    if (-not (Test-Path $png)) { Write-Host "no picture: $png"; $script:failed++ }
}
foreach ($language in "ko", "en") {
    "Language=$language" | Out-File "$folder\GhostDrivers.ini" -Encoding utf8
    foreach ($mode in $modes) { Capture $language $mode "" }
    foreach ($mode in "home", "devices", "settings", "about", "update-ready", "update-failed") { Capture $language $mode "dark" }
}
exit $failed
