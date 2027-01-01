# Downloads the parts of Microsoft's Windows driver kit that driver.ps1 needs, about 330 MB from nuget.org, and unpacks them into -Kit.
# It installs nothing. Microsoft's license terms for the kit apply: https://www.nuget.org/packages/Microsoft.Windows.WDK.x64
param([Parameter(Mandatory)][string]$Kit)
$ErrorActionPreference = 'Stop'
$version = '10.0.28000.3231'
# Checked, so that nothing else can get into a build.
$packages = [ordered]@{
    'microsoft.windows.wdk.x64'     = '47bba11323e1b3a5e2d3b2f1b055fd3baffb6d9a8f1055c325b714fb0a744666'
    'microsoft.windows.sdk.cpp'     = 'bd4d044d4ebde9841fcb89572f803ecf617f13740c433a87a5c1bab6e275fece'
    'microsoft.windows.sdk.cpp.x64' = '283f33573d4a2208247400dec0a62b287d7f35777b4cd039ac09500ffc12b020'
}
New-Item -ItemType Directory -Force $Kit | Out-Null
foreach ($name in $packages.Keys) {
    $file = Join-Path $Kit "$name.zip"
    if (-not (Test-Path $file)) {
        curl.exe --fail --silent --show-error --location --retry 3 --output $file "https://api.nuget.org/v3-flatcontainer/$name/$version/$name.$version.nupkg"
        if ($LASTEXITCODE -ne 0) { throw "$name couldn't be downloaded." }
    }
    if ((Get-FileHash $file).Hash -ne $packages[$name]) { throw "$file isn't the expected file." }
    $folder = Join-Path $Kit $name
    if (-not (Test-Path $folder)) {
        New-Item -ItemType Directory $folder | Out-Null
        tar.exe -xf $file -C $folder
        if ($LASTEXITCODE -ne 0) { throw "$name couldn't be unpacked." }
    }
}
