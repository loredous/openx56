# Signs OpenX56's programs with a certificate made for this one run. Windows doesn't trust it, so this only shows whether a file
# was changed after the build. The private key is never saved outside this run, so nobody can sign anything else with it.
param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference = 'Stop'

# .cat is for the planned driver. Its catalog must be made after its other files are signed.
$files = @(Get-ChildItem $Folder -Include *.exe, *.dll, *.cat -Recurse | Sort-Object { $_.Extension -eq '.cat' })
if ($files.Count -eq 0) { throw "There's nothing to sign in $Folder." }

$rsa = [Security.Cryptography.RSA]::Create(3072)
$request = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=OpenX56 (self-signed)', $rsa,
    [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
$codeSigning = [Security.Cryptography.OidCollection]::new()
[void]$codeSigning.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.3'))
$request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($codeSigning, $true))
$request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509KeyUsageExtension]::new('DigitalSignature', $true))
$request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($false, $false, 0, $true))
$now = [DateTimeOffset]::UtcNow
$made = $request.CreateSelfSigned($now.AddDays(-1), $now.AddYears(5))
# Windows can't sign with a key that's only in memory. This keeps it in a temporary key file, which Dispose deletes.
$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($made.Export('Pfx', ''), '')
try {
    foreach ($file in $files) {
        [void](Set-AuthenticodeSignature $file.FullName -Certificate $certificate -HashAlgorithm SHA256)
        $signature = Get-AuthenticodeSignature $file.FullName
        # UnknownError is how Windows reports an intact signature from a certificate it doesn't trust.
        if ($signature.SignerCertificate.Thumbprint -ne $certificate.Thumbprint -or $signature.Status -notin 'UnknownError', 'NotTrusted') {
            throw "$($file.Name) wasn't signed: $($signature.Status), $($signature.StatusMessage)"
        }
        Write-Host "Signed $($file.Name)"
    }
    $certificate.Thumbprint
}
finally {
    $certificate.Dispose(); $made.Dispose(); $rsa.Dispose()
}
