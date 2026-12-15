# Signs a new version, so that the app accepts it as an update. Attach both files to the release.
# Usage: powershell -File tools\sign.ps1 <GhostDrivers.exe> <key.pfx>     (makes GhostDrivers.exe.sig)
param([Parameter(Mandatory = $true)][string]$Exe, [Parameter(Mandatory = $true)][string]$Key)
$ErrorActionPreference = "Stop"
$exePath = (Resolve-Path -LiteralPath $Exe).ProviderPath
$keyPath = (Resolve-Path -LiteralPath $Key).ProviderPath
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "..\src\UpdateKey.cs"))
$public = [regex]::Match($source, 'PublicKey = "([^"]+)"').Groups[1].Value
if (-not $public) { throw "Run tools\make-key.ps1 first." }

# In GitHub Actions the password comes from the SIGN_KEY_PASSWORD secret; on a PC you type it
if ($env:GD_KEY_PASSWORD) { $password = ConvertTo-SecureString $env:GD_KEY_PASSWORD -AsPlainText -Force }
else { $password = Read-Host "Key password" -AsSecureString }
$ephemeral = [Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet   # keeps the key out of Windows
$certificate = New-Object Security.Cryptography.X509Certificates.X509Certificate2 $keyPath, $password, $ephemeral
$rsa = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($certificate)
$sha = [Security.Cryptography.HashAlgorithmName]::SHA256
$padding = [Security.Cryptography.RSASignaturePadding]::Pkcs1
$bytes = [IO.File]::ReadAllBytes($exePath)
$signature = $rsa.SignData($bytes, $sha, $padding)

# The app must accept what was just signed
$check = New-Object Security.Cryptography.RSACryptoServiceProvider
$check.PersistKeyInCsp = $false
$check.FromXmlString($public)
if (-not $check.VerifyData($bytes, "SHA256", $signature)) { throw "This is not the key the app knows." }
[IO.File]::WriteAllBytes("$exePath.sig", $signature)
Write-Host "Signed version $((Get-Item -LiteralPath $exePath).VersionInfo.FileVersion): $exePath.sig"
