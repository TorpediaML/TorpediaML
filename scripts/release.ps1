# Builds dist/TorpediaML-<version>.zip, and on Linux also dist/TorpediaML-<version>-linux.tar.gz. Each holds one
# top-level TorpediaML folder, which unzips into the folder that holds the Torpedia game folder.
# The version defaults to the one in Directory.Build.props.
param([string]$Version)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
Set-Location $root

if (-not $Version) {
    $Version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
}
$stage = Join-Path $root 'dist/package'
$zip = Join-Path $root "dist/TorpediaML-$Version.zip"
$install = Join-Path $stage 'TorpediaML'
Remove-Item $stage, $zip -Recurse -Force -ErrorAction Ignore

dotnet publish src/TorpediaML.Launcher -c Release -o $install "-p:Version=$Version"
dotnet publish src/TorpediaML.Loader -c Release -o "$install/TorpediaML" "-p:Version=$Version"
# The in-game tests' stand-ins are compiled into Debug builds only, and must never be released.
if ([IO.File]::ReadAllText("$install/TorpediaML/TorpediaML.Loader.dll", [Text.Encoding]::Latin1).Contains('TestHooks')) {
    throw 'The published loader holds the in-game test hooks. It must be a Release build.'
}
Copy-Item LICENSE, THIRD-PARTY-NOTICES.txt "$install/TorpediaML"

$expected = 'TorpediaML/TorpediaML.exe', 'TorpediaML/TorpediaML/0Harmony.dll', 'TorpediaML/TorpediaML/LICENSE',
    'TorpediaML/TorpediaML/THIRD-PARTY-NOTICES.txt', 'TorpediaML/TorpediaML/TorpediaML.Loader.dll'
$actual = Get-ChildItem $stage -Recurse -File |
    ForEach-Object { [IO.Path]::GetRelativePath($stage, $_.FullName).Replace('\', '/') }
if (Compare-Object $expected $actual) {
    throw "Unexpected release layout: $($actual -join ', ')"
}

Compress-Archive "$stage/*" $zip
Write-Host "Wrote $zip"

# Linux: TorpediaML.sh replaces the launcher, and the stand-in libclrjit.so needs a C compiler. tar keeps the script
# executable.
if ($IsLinux) {
    $linux = Join-Path $root 'dist/linux'
    $tar = Join-Path $root "dist/TorpediaML-$Version-linux.tar.gz"
    Remove-Item $linux, $tar -Recurse -Force -ErrorAction Ignore
    $linuxInstall = Join-Path $linux 'TorpediaML'
    New-Item -ItemType Directory $linuxInstall | Out-Null
    Copy-Item "$install/TorpediaML" $linuxInstall -Recurse
    Copy-Item src/linux/TorpediaML.sh $linuxInstall
    cc -shared -fPIC -O2 -o "$linuxInstall/TorpediaML/libclrjit.so" src/linux/clrjit_shim.c
    tar -czf $tar -C $linux .
    Write-Host "Wrote $tar"
}
