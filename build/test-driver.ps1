# Builds and runs the tests of the driver's mapping core. It needs Visual Studio's C++ tools, but no driver kit and no X56.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts\driver-tests'
New-Item -ItemType Directory -Force $out | Out-Null
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw "Visual Studio's C++ tools aren't installed." }
$sources = "`"$root\tests\OpenX56.Driver.Tests\MapperTests.cpp`" `"$root\src\OpenX56.Driver\Mapper.cpp`" `"$root\src\OpenX56.Driver\Reports.cpp`" `"$root\src\OpenX56.Driver\ThrottleRepair.cpp`""
# The address sanitizer stops the test if anything reads or writes outside its memory.
$script = Join-Path $out 'build.cmd'
@"
@call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
@cl /nologo /std:c++17 /W4 /WX /EHsc /Zi /fsanitize=address /Fo"$out\\" /Fd"$out\\" /Fe"$out\MapperTests.exe" $sources || exit /b 1
@"$out\MapperTests.exe"
"@ | Set-Content $script -Encoding Default
& $script
if ($LASTEXITCODE -ne 0) { throw "The driver's tests failed." }
