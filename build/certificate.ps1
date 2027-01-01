# Used by sign.ps1 and new-certificate.ps1. The name matters: the driver's install.ps1 looks for it.
function New-CertificateFile([string]$Password, [int]$Years) {
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=OpenX56 (self-signed)', $rsa,
        [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $codeSigning = [Security.Cryptography.OidCollection]::new()
    [void]$codeSigning.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.3'))
    $request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($codeSigning, $true))
    $request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509KeyUsageExtension]::new('DigitalSignature', $true))
    $request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($false, $false, 0, $true))
    $now = [DateTimeOffset]::UtcNow
    $made = $request.CreateSelfSigned($now.AddDays(-1), $now.AddYears($Years))
    try { return , $made.Export('Pfx', $Password) }
    finally { $made.Dispose(); $rsa.Dispose() }
}
