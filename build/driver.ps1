# Builds the driver and the test driver, which acts as a pretend X56, into artifacts\driver. Nothing is installed.
# -Kit is a folder with these NuGet packages unpacked in it, each in a folder of its own name:
#   microsoft.windows.wdk.x64, microsoft.windows.sdk.cpp and microsoft.windows.sdk.cpp.x64
# get-driver-kit.ps1 makes that folder.
param([Parameter(Mandatory)][string]$Kit)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts\driver'
if (Test-Path $out) { Remove-Item $out -Recurse }
$real = New-Item -ItemType Directory "$out\package"
$test = New-Item -ItemType Directory "$out\test-package"
$version = '10.0.28000.0'
$wdk = Join-Path $Kit 'microsoft.windows.wdk.x64\c'
$sdk = Join-Path $Kit 'microsoft.windows.sdk.cpp\c'
$libs = Join-Path $Kit 'microsoft.windows.sdk.cpp.x64\c'
$source = Join-Path $root 'src\OpenX56.Driver'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw "Visual Studio's C++ tools aren't installed." }

$include = "$sdk\Include\$version"
@"
@call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul || exit /b 1
@rem This is an ordinary program, so it uses the Windows SDK that comes with Visual Studio.
@cl /nologo /std:c++17 /W4 /WX /O2 /EHsc /MT /DUNICODE /D_UNICODE /Fo"$out\\" "$root\tests\OpenX56.Driver.Tests\PretendX56.cpp" "$root\src\OpenX56.Driver\Reports.cpp" /link /OUT:"$out\PretendX56.exe" hid.lib setupapi.lib user32.lib cfgmgr32.lib dinput8.lib dxguid.lib || exit /b 1
@set INCLUDE=%VCToolsInstallDir%include;$include\ucrt;$include\shared;$include\um;$wdk\Include\wdf\umdf\2.33;$wdk\Include\$version\um;$wdk\Include\$version\shared;$wdk\Include\$version\km
@set LIB=%VCToolsInstallDir%lib\x64;$libs\ucrt\x64;$libs\um\x64
@cd /d "$out"
@set DRIVER=/nologo /std:c++17 /W4 /WX /wd4324 /O2 /GS /guard:cf /EHs-c- /MT /Zi /LD /DUNICODE /D_UNICODE /D_WIN32_WINNT=0x0A00 /DNTDDI_VERSION=0x0A000010 /DUMDF_VERSION_MAJOR=2 /DUMDF_VERSION_MINOR=33 /DUMDF_USING_NTSTATUS "$source\Driver.cpp" "$source\Mapper.cpp" "$source\Reports.cpp" "$source\ThrottleRepair.cpp"
@set LINKER=/INCREMENTAL:NO /PDBALTPATH:%%_PDB%% /OPT:REF /OPT:ICF /guard:cf /DYNAMICBASE /NXCOMPAT "$wdk\Lib\wdf\umdf\x64\2.33\WdfDriverStubUm.lib" ntdll.lib
@cl %DRIVER% "$source\UsbSource.cpp" /link %LINKER% /OUT:"$real\OpenX56.dll" /PDB:"$out\OpenX56.pdb" || exit /b 1
@cl %DRIVER% /DOPENX56_PRETEND "$source\PretendSource.cpp" /link %LINKER% /OUT:"$test\OpenX56Test.dll" /PDB:"$out\OpenX56Test.pdb" || exit /b 1
@del /q *.obj *.lib *.exp 2>nul
"@ | Set-Content "$out\build.cmd" -Encoding Default
& "$out\build.cmd"
if ($LASTEXITCODE -ne 0) { throw "The driver couldn't be built." }

$release = dotnet msbuild (Join-Path $root 'src\OpenX56.App') -getProperty:Version
# Windows doesn't accept 0.0.0.0, which an ordinary build would have.
$driverVersion = 'DriverVer   = {0},{1}' -f (Get-Date).ToString('MM/dd/yyyy', [Globalization.CultureInfo]::InvariantCulture), $(if ($release -eq '0.0.0') { '0.0.0.1' } else { "$release.0" })
foreach ($package in $real, $test) {
    $inf = if ($package -eq $real) { 'OpenX56.inf' } else { 'OpenX56Test.inf' }
    (Get-Content "$source\$inf") -replace '^DriverVer\s*=.*', $driverVersion | Set-Content "$package\$inf" -Encoding Ascii
    & "$wdk\tools\$version\x64\infverif.exe" /v /w "$package\$inf"
    if ($LASTEXITCODE -ne 0) { throw "$inf has a problem." }
    & (Join-Path $PSScriptRoot 'sign.ps1') -Folder $package -Inf2Cat "$wdk\bin\$version\x86\Inf2Cat.exe"
}
Copy-Item "$source\install.ps1", "$source\uninstall.ps1" $out
Get-ChildItem $out -Recurse -File | Select-Object Name, Length
