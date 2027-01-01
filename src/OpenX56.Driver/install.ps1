# Installs the OpenX56 driver, and checks that Windows is really using it. Plug in both halves of the X56, then run it in Terminal (Admin):
#   powershell -ExecutionPolicy Bypass -File .\install.ps1
# The driver is signed with OpenX56's own certificate, which Windows doesn't know. This trusts it only while installing. If anything goes
# wrong, it removes the driver again. It exits with 3010 if Windows has to restart to finish. -Package is only for testing.
param([string]$Package = "$PSScriptRoot\package")
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or -not [Environment]::Is64BitProcess) { throw 'Run this in Terminal (Admin).' }
if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'The driver needs Windows 11.' }

function Get-Devices($id) { Get-PnpDevice -PresentOnly | Where-Object { $id -in $_.HardwareID } }
function Get-Property($device, $key) { (Get-PnpDeviceProperty -InstanceId $device.InstanceId -KeyName "DEVPKEY_Device_$key").Data }

$inf = Get-Item "$Package\*.inf"
$name = $inf.BaseName
$ids = @(Select-String '=\s*Install,(\S+)' $inf.FullName | ForEach-Object { $_.Matches[0].Groups[1].Value })
foreach ($id in $ids) { if (-not (Get-Devices $id)) { throw "Plug in both halves of the X56 first. Windows can't find $id." } }

$signature = Get-AuthenticodeSignature "$Package\$name.cat"
$certificate = $signature.SignerCertificate
$isOwn = $certificate.Subject -eq 'CN=OpenX56 (self-signed)' -and $signature.Status -in 'Valid', 'UnknownError', 'NotTrusted'
# Without this check, Windows would offer to install a damaged driver anyway.
$dll = Get-AuthenticodeSignature "$Package\$name.dll"
$isWhole = $dll.Status -in 'Valid', 'UnknownError', 'NotTrusted' -and $dll.SignerCertificate.Thumbprint -eq $certificate.Thumbprint
if (-not $isWhole -or (-not $isOwn -and $signature.Status -ne 'Valid')) { throw "The driver's signature is damaged or isn't from OpenX56. Download it again." }

# Windows would keep an older copy that has the same version.
& "$PSScriptRoot\uninstall.ps1" -Name $name 6> $null
if ($LASTEXITCODE -eq 3010) {
    # As an error, because the one-file installer shows only those.
    [Console]::Error.WriteLine('Restart Windows to finish removing the old driver, then install the driver again.')
    exit 3010
}

function Set-Trust([bool]$trust) {
    foreach ($storeName in 'Root', 'TrustedPublisher') {
        $store = [Security.Cryptography.X509Certificates.X509Store]::new($storeName, 'LocalMachine')
        $store.Open('ReadWrite')
        if ($trust) { $store.Add($certificate) } else { $store.Remove($certificate) }
        $store.Close()
    }
}
# Says what's wrong with a device, or nothing.
function Get-Problem($device) {
    $used = Get-Property $device DriverInfPath
    if (-not $used -or -not (Select-String "^CatalogFile\s*=\s*$name\.cat\s*$" "$env:windir\INF\$used" -Quiet)) {
        return "Windows chose the driver from $(Get-Property $device DriverProvider) instead"
    }
    $code = Get-Property $device ProblemCode
    if ($code -ne 0) { return "Windows reports problem code $code" }
    if (@(Get-Property $device Stack) -match '\\Driver\\Sai') { return "part of Logitech's driver is still loaded" }
}

try {
    if ($isOwn) {
        Write-Host "Trusting OpenX56's certificate while installing: $($certificate.Thumbprint)"
        Set-Trust $true
    }
    $output = pnputil /add-driver $inf.FullName /install
    $code = $LASTEXITCODE
    # 259 means that Windows kept the driver it had. The check below says which.
    if ($code -notin 0, 259, 3010) { throw "Windows couldn't install the driver ($code):`n$($output -join "`n")" }
    if ($code -ne 3010) {
        $deadline = (Get-Date).AddSeconds(20)
        do {
            Start-Sleep 1
            $problems = @(foreach ($id in $ids) {
                $devices = @(Get-Devices $id)
                if (-not $devices) { "${id}: it's missing" }
                foreach ($device in $devices) { if ($problem = Get-Problem $device) { "$($device.InstanceId): $problem" } }
            })
        } while ($problems.Count -and (Get-Date) -lt $deadline)
        if ($problems.Count) { throw "The driver didn't start:`n$($problems -join "`n")" }
    }
}
catch {
    Write-Host "Installing failed, so this is undoing it."
    $failure = $_
    try { & "$PSScriptRoot\uninstall.ps1" -Name $name }
    catch { Write-Warning "Undoing it failed too: $_" }
    throw $failure
}
finally {
    if ($isOwn) { Set-Trust $false }
}
if ($code -eq 3010) { Write-Host 'Restart Windows to finish installing the OpenX56 driver.'; exit 3010 }
Write-Host 'The OpenX56 driver is installed, and both halves of the X56 are using it.'
exit 0
