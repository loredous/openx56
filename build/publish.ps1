# Builds the app and the command-line tool twice. It publishes nothing online.
#   artifacts\OpenX56      for the zip file. It needs Microsoft's .NET Desktop Runtime.
#   artifacts\setup-files  for the installer. It has its own copy of the runtime, so that nothing else has to be installed.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = dotnet msbuild (Join-Path $root 'src\OpenX56.App') -getProperty:Version
$notes = 'LICENSE', 'README.md', 'CODE_SIGNING.md' | ForEach-Object { Join-Path $root $_ }

foreach ($build in @{ Name = 'OpenX56'; Runtime = '--no-self-contained' }, @{ Name = 'setup-files'; Runtime = '--self-contained' }) {
    $out = Join-Path $root "artifacts\$($build.Name)"
    if (Test-Path $out) { Remove-Item $out -Recurse }
    # The app goes last: both bring a WindowsBase.dll, and the app needs its own fuller one.
    foreach ($project in 'OpenX56.Cli', 'OpenX56.App') {
        dotnet publish (Join-Path $root "src\$project") --configuration Release --runtime win-x64 $build.Runtime --output $out
        if ($LASTEXITCODE -ne 0) { throw "$project couldn't be built." }
    }
    Copy-Item $notes $out

    # Signed files must all carry the same product name and version.
    foreach ($file in Get-ChildItem $out -Include OpenX56*.exe, OpenX56*.dll -Recurse) {
        $info = $file.VersionInfo
        if ($info.ProductName -ne 'OpenX56' -or $info.ProductVersion -ne $version) {
            throw "$($file.Name) says $($info.ProductName) $($info.ProductVersion) instead of OpenX56 $version."
        }
    }
}

# The runtime's own license terms go with it.
$packages = (dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
$included = (Get-Content "$out\OpenX56.App.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks
foreach ($framework in $included) {
    $folder = Join-Path $packages "$($framework.name.ToLowerInvariant()).runtime.win-x64\$($framework.version)"
    foreach ($file in Get-ChildItem $folder -File | Where-Object Name -match '^(LICENSE|THIRD-PARTY-NOTICES)') {
        Copy-Item $file.FullName "$out\$($framework.name) $($file.Name)"
    }
}
if (-not (Get-ChildItem $out -Filter '*LICENSE.TXT')) { throw "The runtime's license wasn't found." }
Get-ChildItem "$root\artifacts\OpenX56" | Select-Object Name, Length
