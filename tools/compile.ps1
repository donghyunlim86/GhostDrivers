# Compiles the app without the administrator manifest, for tests and screen captures.
# Usage: powershell -File tools\compile.ps1 -Out <exe> [-Extra <csc arguments>]
param([string]$Out, [string[]]$Extra = @())
$root = Split-Path $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$resources = @("MainWindow.xaml", "Theme.Light.xaml", "Theme.Dark.xaml", "app.ico", "icon-512.png") + (Get-ChildItem "$root\src\Strings.*.xaml").Name |
    ForEach-Object { "/resource:$root\src\$_,$_" }
$references = "PresentationFramework", "PresentationCore", "WindowsBase" | ForEach-Object { "/reference:$fw\WPF\$_.dll" }
& "$fw\csc.exe" /nologo /nowarn:219 /codepage:65001 "/out:$Out" $references "/reference:$fw\System.Xaml.dll" /reference:System.Management.dll $resources $Extra "$root\src\*.cs"
exit $LASTEXITCODE
