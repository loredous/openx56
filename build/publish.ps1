# Builds what goes into a release, into artifacts\OpenX56. It publishes nothing online.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts\OpenX56'
if (Test-Path $out) { Remove-Item $out -Recurse }

foreach ($project in 'OpenX56.App', 'OpenX56.Cli') {
    dotnet publish (Join-Path $root "src\$project") --configuration Release --runtime win-x64 --no-self-contained --output $out
    if ($LASTEXITCODE -ne 0) { throw "$project couldn't be built." }
}
Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'README.md'), (Join-Path $root 'CODE_SIGNING.md') $out

# Signed files must all carry the same product name and version.
$version = dotnet msbuild (Join-Path $root 'src\OpenX56.App') -getProperty:Version
foreach ($file in Get-ChildItem $out -Include *.exe, *.dll -Recurse) {
    $info = $file.VersionInfo
    if ($info.ProductName -ne 'OpenX56' -or $info.ProductVersion -ne $version) {
        throw "$($file.Name) says $($info.ProductName) $($info.ProductVersion) instead of OpenX56 $version."
    }
}
Get-ChildItem $out | Select-Object Name, Length
