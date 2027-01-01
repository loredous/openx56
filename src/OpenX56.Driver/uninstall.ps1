# Removes the OpenX56 driver, so that Windows goes back to the driver the X56 used before. Run it in Terminal (Admin):
#   powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
# It exits with 3010 if Windows has to restart to finish. -Name is only for testing.
param([string]$Name = 'OpenX56')
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or -not [Environment]::Is64BitProcess) { throw 'Run this in Terminal (Admin).' }

function Get-Devices($ids) { Get-PnpDevice -PresentOnly | Where-Object { @($_.HardwareID | Where-Object { $_ -in $ids }).Count } }
function Get-Property($device, $key) { (Get-PnpDeviceProperty -InstanceId $device.InstanceId -KeyName "DEVPKEY_Device_$key").Data }

# Windows renames setup files to oem1.inf and so on, but the catalog's name inside stays the same.
$packages = @(Get-ChildItem "$env:windir\INF\oem*.inf" | Where-Object { Select-String "^CatalogFile\s*=\s*$Name\.cat\s*$" $_.FullName -Quiet })
$ids = @($packages | Select-String '=\s*Install,(\S+)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Unique)

# Stops the devices first. If a program doesn't let go of one, nothing is changed: removing the driver anyway would need a restart, and
# Windows was seen to hang during that restart.
$native = Add-Type -PassThru -Namespace OpenX56 -Name Devices -MemberDefinition @'
[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] public static extern int CM_Locate_DevNodeW(out uint node, string id, int flags);
[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] public static extern int CM_Query_And_Remove_SubTreeW(uint node, out int type, System.Text.StringBuilder name, int length, int flags);
[DllImport("cfgmgr32.dll")] public static extern int CM_Setup_DevNode(uint node, int flags);
'@
$Vetoed = 0x17; $NoPromptOrRestart = 3; $EvenIfStopped = 1
function Start-Devices($instances) {
    foreach ($instance in $instances) {
        $node = 0
        if ($native::CM_Locate_DevNodeW([ref]$node, $instance, $EvenIfStopped) -eq 0) { [void]$native::CM_Setup_DevNode($node, 0) }
    }
}
$instances = @((Get-Devices $ids).InstanceId | Where-Object { $_ })
$started = Get-Date
foreach ($instance in $instances) {
    $node = 0; $type = 0
    if ($native::CM_Locate_DevNodeW([ref]$node, $instance, 0) -ne 0) { continue }
    if ($native::CM_Query_And_Remove_SubTreeW($node, [ref]$type, [Text.StringBuilder]::new(260), 260, $NoPromptOrRestart) -ne $Vetoed) { continue }
    Start-Devices $instances
    # Windows logs which programs didn't let go.
    Start-Sleep 1
    $events = Get-WinEvent @{ LogName = 'System'; ProviderName = 'Microsoft-Windows-Kernel-PnP'; Id = 225; StartTime = $started } -ErrorAction SilentlyContinue
    $programs = @($events | ForEach-Object {
        $data = @{}
        ([xml]$_.ToXml()).Event.EventData.Data | ForEach-Object { $data[$_.Name] = $_.'#text' }
        if ($data.DeviceInstance -in $instances) { [IO.Path]::GetFileNameWithoutExtension($data.ProcessName) }
    } | Sort-Object -Unique)
    $who = if ($programs) { "These programs are using the X56: $($programs -join ', '). Close them" } else { 'A program is using the X56. Close it' }
    throw "$who, then try again. The driver wasn't changed."
}
$restart = $false
foreach ($package in $packages) {
    $output = pnputil /delete-driver $package.Name /uninstall
    if ($LASTEXITCODE -eq 3010) { $restart = $true }
    elseif ($LASTEXITCODE -ne 0) {
        $code = $LASTEXITCODE
        Start-Devices $instances
        throw "Windows couldn't remove the driver ($code):`n$($output -join "`n")"
    }
}

# The installer removes its certificate itself, unless it was cut short.
foreach ($storeName in 'Root', 'TrustedPublisher') {
    $store = [Security.Cryptography.X509Certificates.X509Store]::new($storeName, 'LocalMachine')
    $store.Open('ReadWrite')
    $store.Certificates | Where-Object Subject -eq 'CN=OpenX56 (self-signed)' | ForEach-Object { $store.Remove($_) }
    $store.Close()
}

if ($packages.Count -eq 0) { Write-Host "The OpenX56 driver isn't installed."; exit 0 }
if ($restart) { Write-Host 'Restart Windows to finish removing the OpenX56 driver.'; exit 3010 }
Write-Host 'The OpenX56 driver is removed.'
Start-Devices $instances
[void](pnputil /scan-devices)
$deadline = (Get-Date).AddSeconds(20)
do {
    Start-Sleep 1
    $devices = @(Get-Devices $ids)
    $waiting = @($devices | Where-Object { (Get-Property $_ ProblemCode) -ne 0 -or -not (Get-Property $_ DriverInfPath) })
} while ($waiting.Count -and (Get-Date) -lt $deadline)
foreach ($device in $devices) {
    if ($device.InstanceId -in $waiting.InstanceId) { Write-Warning "$($device.InstanceId) has no working driver. Unplug the X56 and plug it back in." }
    else { Write-Host "  $(Get-Property $device DeviceDesc) now uses the driver from $(Get-Property $device DriverProvider)." }
}
exit 0
