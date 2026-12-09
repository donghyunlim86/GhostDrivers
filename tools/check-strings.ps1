# Checks every src/Strings.<lang>.xaml against Strings.en.xaml:
#  - same keys (nothing missing, nothing extra)
#  - same {0} {1} placeholders in every plural form
#  - plural forms: 1 or 2 (one|many), or 3 for ru (one|few|many)
#  - no empty values, xml:space="preserve" on every entry
# Usage: powershell -File tools\check-strings.ps1     (exit code 1 if anything is wrong)
$ErrorActionPreference = "Stop"
$src = Join-Path $PSScriptRoot "..\src"

function Read-Strings([string]$path) {
    [xml]$xml = [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
    $map = [ordered]@{}
    foreach ($node in $xml.ResourceDictionary.ChildNodes) {
        if ($node.NodeType -ne "Element") { continue }
        $key = $node.GetAttribute("Key", "http://schemas.microsoft.com/winfx/2006/xaml")
        $preserve = $node.GetAttribute("space", "http://www.w3.org/XML/1998/namespace") -eq "preserve"
        $map[$key] = @{ Text = $node.InnerText; Preserve = $preserve }
    }
    return $map
}

function Placeholders([string]$text) {
    return ([regex]::Matches($text, "\{\d+\}") | ForEach-Object { $_.Value } | Sort-Object -Unique) -join ","
}

$english = Read-Strings (Join-Path $src "Strings.en.xaml")
$problems = 0
foreach ($file in Get-ChildItem $src -Filter "Strings.*.xaml") {
    $lang = $file.BaseName.Substring("Strings.".Length)
    $strings = Read-Strings $file.FullName
    $issues = @()

    foreach ($key in $english.Keys) {
        if (-not $strings.Contains($key)) { $issues += "missing: $key"; continue }
        $text = $strings[$key].Text
        if (-not $strings[$key].Preserve) { $issues += "no xml:space=preserve: $key" }
        if ($text.Trim().Length -eq 0 -and $english[$key].Text.Trim().Length -gt 0) { $issues += "empty: $key" }

        $want = Placeholders $english[$key].Text
        $forms = $text.Split("|")
        foreach ($form in $forms) {
            if ((Placeholders $form) -ne $want) { $issues += "placeholders differ in '$key': [$form] needs $want" }
        }
        $maxForms = if ($lang -eq "ru") { 3 } else { 2 }
        if ($forms.Count -gt $maxForms) { $issues += "too many plural forms in '$key' ($($forms.Count))" }
        if ($english[$key].Text.Contains("|") -eq $false -and $forms.Count -gt 1) { $issues += "plural forms where English has none: $key" }
    }
    foreach ($key in $strings.Keys) {
        if (-not $english.Contains($key)) { $issues += "extra key: $key" }
    }

    if ($issues.Count -eq 0) { "{0,-8} OK ({1} strings)" -f $lang, $strings.Count }
    else { "{0,-8} {1} problem(s)" -f $lang, $issues.Count; $issues | ForEach-Object { "         $_" } }
    $problems += $issues.Count
}
if ($problems -gt 0) { exit 1 }
