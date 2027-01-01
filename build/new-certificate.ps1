# Makes the certificate that signs OpenX56's releases. Only a maintainer needs this, once every ten years:
#   powershell -ExecutionPolicy Bypass -File build\new-certificate.ps1 -Path <a new file outside this folder, ending in .pfx>
# It asks for a password, saves the certificate with its private key, and copies the text for the GitHub secret. It doesn't add the
# certificate to Windows. Anyone who has the file and its password can sign as OpenX56, so keep both private.
param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\certificate.ps1"
$Path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
if ([IO.Path]::GetExtension($Path) -ne '.pfx') { throw 'The file name has to end in .pfx.' }
if (Test-Path $Path) { throw "$Path already exists. Choose another name, because replacing a certificate can't be undone." }
$root = (Split-Path $PSScriptRoot) + '\'
if ($Path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw "Save it outside $root so that it can't be published by accident." }

function Read-Password($prompt) { [Net.NetworkCredential]::new('', (Read-Host $prompt -AsSecureString)).Password }
$password = Read-Password 'Choose a password, at least 12 characters'
if ($password.Length -lt 12) { throw 'The password is too short.' }
if ((Read-Password 'Type it again') -cne $password) { throw "The passwords don't match." }

$bytes = New-CertificateFile $password 10
[IO.File]::WriteAllBytes($Path, $bytes)
$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($bytes, $password)
Set-Clipboard ([Convert]::ToBase64String($bytes))
Write-Host "`nSaved $Path"
Write-Host "Thumbprint: $($certificate.Thumbprint), valid until $($certificate.NotAfter.ToString('yyyy-MM-dd'))"
Write-Host "`nOn GitHub, open the repository's Settings > Secrets and variables > Actions, and add two repository secrets:"
Write-Host '  SIGNING_CERTIFICATE  paste it; the text is on your clipboard now'
Write-Host '  SIGNING_PASSWORD     the password you just chose'
Write-Host "`nKeep a private backup of the file and the password. GitHub won't show either of them again."
$certificate.Dispose()
