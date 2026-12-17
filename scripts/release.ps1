# Builds dist/TorpediaML-<version>.zip, which unzips into the Torpedia game folder, and on Linux also
# dist/TorpediaML-<version>-linux.tar.gz.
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
Remove-Item $stage, $zip -Recurse -Force -ErrorAction Ignore

dotnet publish src/TorpediaML.Launcher -c Release -o $stage "-p:Version=$Version"
dotnet publish src/TorpediaML.Loader -c Release -o "$stage/TorpediaML" "-p:Version=$Version"
Copy-Item LICENSE, THIRD-PARTY-NOTICES.txt "$stage/TorpediaML"

$expected = 'TorpediaML.exe', 'TorpediaML/0Harmony.dll', 'TorpediaML/LICENSE',
    'TorpediaML/THIRD-PARTY-NOTICES.txt', 'TorpediaML/TorpediaML.Loader.dll'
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
    New-Item -ItemType Directory $linux | Out-Null
    Copy-Item "$stage/TorpediaML" $linux -Recurse
    Copy-Item src/TorpediaML.Linux/TorpediaML.sh $linux
    cc -shared -fPIC -O2 -o "$linux/TorpediaML/libclrjit.so" src/TorpediaML.Linux/clrjit_shim.c
    tar -czf $tar -C $linux .
    Write-Host "Wrote $tar"
}
