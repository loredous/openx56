# Signs OpenX56's own programs. The certificate comes from the SIGNING_CERTIFICATE (a .pfx file as base64) and SIGNING_PASSWORD
# environment variables, which GitHub Actions fills in from its secrets. Without them, it makes one for this run and never saves its key.
# Windows doesn't trust either kind, so a signature only shows whether a file was changed, and whether two files came from the same key.
#   -Folder  signs the OpenX56 programs in these folders. Files from other projects are left alone.
#   -File    signs one program, whatever its name ends in. Inno Setup uses it for the installer.
#   -Inf2Cat the path of the driver kit's Inf2Cat.exe, for a driver's folder. It lists the signed files in a catalog, which is signed last.
param([string[]]$Folder, [string]$File, [string]$Inf2Cat)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\certificate.ps1"

$files = @(if ($File) { Get-Item -LiteralPath $File } else { Get-ChildItem $Folder -Include OpenX56*.exe, OpenX56*.dll -Recurse })
if ($files.Count -eq 0) { throw "There's nothing to sign in $Folder." }

if ($env:SIGNING_CERTIFICATE) { $bytes = [Convert]::FromBase64String($env:SIGNING_CERTIFICATE); $password = $env:SIGNING_PASSWORD }
else { $password = ''; $bytes = New-CertificateFile $password 5 }
# Windows can't sign with a key that's only in memory. This keeps it in a temporary key file, which Dispose deletes.
$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($bytes, $password)

function Add-Signature($file) {
    [void](Set-AuthenticodeSignature $file.FullName -Certificate $certificate -HashAlgorithm SHA256)
    $signature = Get-AuthenticodeSignature $file.FullName
    # UnknownError is how Windows reports an intact signature from a certificate it doesn't trust.
    if ($signature.SignerCertificate.Thumbprint -ne $certificate.Thumbprint -or $signature.Status -notin 'UnknownError', 'NotTrusted') {
        throw "$($file.Name) wasn't signed: $($signature.Status), $($signature.StatusMessage)"
    }
    Write-Host "Signed $($file.Name)"
}
try {
    if (-not $certificate.HasPrivateKey -or $certificate.NotAfter -lt (Get-Date)) { throw 'The signing certificate has no private key, or has expired.' }
    if ($File) {
        # Windows goes by the name's ending, and Inno Setup's unfinished files end in .tmp.
        $copy = Join-Path ([IO.Path]::GetTempPath()) "$([Guid]::NewGuid()).exe"
        try {
            Copy-Item -LiteralPath $files[0].FullName $copy
            Add-Signature (Get-Item $copy)
            Copy-Item $copy $files[0].FullName -Force
        }
        finally { Remove-Item $copy -ErrorAction SilentlyContinue }
    }
    else { foreach ($one in $files) { Add-Signature $one } }
    if ($Inf2Cat) {
        & $Inf2Cat /driver:"$((Resolve-Path $Folder).Path)" /os:10_CO_X64,10_NI_X64,10_GE_X64 /uselocaltime | Write-Host
        if ($LASTEXITCODE -ne 0) { throw "The driver's catalog couldn't be made." }
        Get-ChildItem $Folder -Filter *.cat | ForEach-Object { Add-Signature $_ }
    }
    $certificate.Thumbprint
}
finally { $certificate.Dispose() }
