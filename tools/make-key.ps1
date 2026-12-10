# Makes the key that signs updates. Run it once, and keep the key file and its password to yourself.
# The key goes to a place you choose (a USB stick, say). Only the public half goes into src\UpdateKey.cs.
# Usage: powershell -File tools\make-key.ps1 <folder>
param([Parameter(Mandatory = $true)][string]$Folder)
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Split-Path $PSScriptRoot)).Path
$folderPath = (Resolve-Path -LiteralPath $Folder).ProviderPath
if ($folderPath.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw "Choose a folder outside the project, so the key never ends up on GitHub." }
$file = Join-Path $folderPath "GhostDrivers-update-key.pfx"
if (Test-Path -LiteralPath $file) { throw "There is already a key: $file" }
$source = "$root\src\UpdateKey.cs"
if ([IO.File]::ReadAllText($source) -notmatch 'PublicKey = "";') { throw "The app already has a key. A new one would cut off everyone who has the app." }

$password = Read-Host "New password" -AsSecureString
$again = Read-Host "Same password again" -AsSecureString
$one = (New-Object Net.NetworkCredential "", $password).Password
if ($one -cne (New-Object Net.NetworkCredential "", $again).Password) { throw "The passwords are not the same." }
if ($one.Length -lt 8) { throw "Use at least 8 characters." }

$rsa = New-Object Security.Cryptography.RSACng 3072
$request = New-Object Security.Cryptography.X509Certificates.CertificateRequest "CN=Ghost Drivers updates", $rsa, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
$now = [DateTimeOffset]::UtcNow
$certificate = $request.CreateSelfSigned($now.AddDays(-1), $now.AddYears(50))
[IO.File]::WriteAllBytes($file, $certificate.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $password))

$public = $rsa.ToXmlString($false)
$text = [IO.File]::ReadAllText($source).Replace('PublicKey = "";', "PublicKey = `"$public`";")
[IO.File]::WriteAllText($source, $text, (New-Object Text.UTF8Encoding $true))
Write-Host "Done. Key: $file"
Write-Host "Keep a second copy somewhere safe. Without the key and its password, the app can't be updated."
