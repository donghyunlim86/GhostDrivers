# Builds and runs the tests. Exit code 0 means everything passed. Nothing is removed from this PC.
$folder = Join-Path ([IO.Path]::GetTempPath()) "GhostDriversTest"
New-Item -ItemType Directory -Force $folder | Out-Null
Remove-Item "$folder\GhostDrivers.ini" -ErrorAction Ignore
& "$PSScriptRoot\compile.ps1" -Out "$folder\test.exe" -Extra "/target:exe", "/main:GhostDrivers.Test", "$PSScriptRoot\tests\Test.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }
# GitHub's computer has huge program folders, and searching them takes minutes
if ($env:CI) {
    $small = Join-Path ([IO.Path]::GetTempPath()) "GhostDriversPrograms"
    New-Item -ItemType Directory -Force "$small/Vendor/App" | Out-Null
    "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)", "ProgramData" | ForEach-Object { Set-Item "Env:$_" $small }
}

& "$folder\test.exe"
exit $LASTEXITCODE
