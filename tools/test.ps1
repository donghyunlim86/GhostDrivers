# Builds and runs the tests. Exit code 0 means everything passed. Nothing is removed from this PC.
$folder = Join-Path ([IO.Path]::GetTempPath()) "GhostDriversTest"
New-Item -ItemType Directory -Force $folder | Out-Null
Remove-Item "$folder\GhostDrivers.ini" -ErrorAction Ignore
& "$PSScriptRoot\compile.ps1" -Out "$folder\test.exe" -Extra "/target:exe", "/main:GhostDrivers.Test", "$PSScriptRoot\tests\Test.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }
& "$folder\test.exe"
exit $LASTEXITCODE
