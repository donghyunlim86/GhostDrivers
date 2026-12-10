# Really removes things! Only runs on a GitHub-hosted computer (the test checks this again by itself).
if ($env:GITHUB_ACTIONS -ne "true" -or $env:RUNNER_ENVIRONMENT -ne "github-hosted") {
    Write-Host "STOPPED: this test only runs on GitHub. Nothing was changed."
    exit 99
}
$folder = Join-Path ([IO.Path]::GetTempPath()) "GhostDriversRemoval"
New-Item -ItemType Directory -Force $folder | Out-Null
& "$PSScriptRoot\compile.ps1" -Out "$folder\removal.exe" -Extra "/target:exe", "/main:GhostDrivers.RemovalTest", "$PSScriptRoot\tests\RemovalTest.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }

$small = "$folder\programs"
New-Item -ItemType Directory -Force "$small\Vendor\App" | Out-Null
"ProgramW6432", "ProgramFiles", "ProgramFiles(x86)", "ProgramData" | ForEach-Object { Set-Item "Env:$_" $small }
& "$folder\removal.exe"
$result = $LASTEXITCODE

# The finished app, from the command line
Write-Host "== Command line"
& "$PSScriptRoot\..\build.cmd" "$folder\GhostDrivers.exe" | Out-Null
$app = Start-Process "$folder\GhostDrivers.exe" "/remove", "all", "/backup", "/report", "`"$folder\report.txt`"" -Wait -PassThru
Write-Host "exit code $($app.ExitCode)"
Get-Content "$folder\report.txt" -Encoding utf8 | Select-Object -First 60
Get-ChildItem "$folder\log\*.log" | ForEach-Object { Write-Host "-- $($_.Name)"; Get-Content $_ -Encoding utf8 }
if ($app.ExitCode -ne 0) { $result++ }
exit $result
