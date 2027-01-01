# Builds the one-file installer into artifacts\release, from what publish.ps1 and driver.ps1 made. It installs nothing.
# It needs Inno Setup 6.4 or later: https://jrsoftware.org/isinfo.php
param([string]$InnoSetup = (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'))
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $InnoSetup)) { throw "Inno Setup wasn't found at $InnoSetup." }
$root = Split-Path $PSScriptRoot
foreach ($file in 'setup-files\OpenX56.App.exe', 'driver\package\OpenX56.cat') {
    if (-not (Test-Path "$root\artifacts\$file")) { throw "artifacts\$file is missing. Run publish.ps1 and driver.ps1 first." }
}
$version = dotnet msbuild (Join-Path $root 'src\OpenX56.App') -getProperty:Version
# Inno Setup signs the installer and the uninstaller inside it with this. It fills in $q as a quotation mark and $f as the file.
$sign = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File $q' + $PSScriptRoot + '\sign.ps1$q -File $f'
& $InnoSetup /Qp "/DVersion=$version" "/Sopenx56=$sign" "$PSScriptRoot\installer.iss"
if ($LASTEXITCODE -ne 0) { throw "The installer couldn't be built." }
Get-Item "$root\artifacts\release\OpenX56-Setup-$version.exe" | Select-Object Name, Length
