# Tags the current commit as the next preview of a version and pushes the tag, which the release workflow publishes as
# a pre-release: 0.6.0-preview.1 first, then one above the highest 0.6.0-preview.N on origin.
param([Parameter(Mandatory)][string]$Version)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

if ($Version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$') {
    throw "$Version is not MAJOR.MINOR.PATCH."
}
$refs = @(git ls-remote --tags --refs origin $Version "$Version-preview.*")
if ($refs -match "refs/tags/$([regex]::Escape($Version))$") {
    throw "$Version is already released, so it takes no more previews."
}
$highest = 0
foreach ($ref in $refs) {
    if ($ref -match "refs/tags/$([regex]::Escape($Version))-preview\.([0-9]+)$") {
        $highest = [Math]::Max($highest, [int]$Matches[1])
    }
}
$tag = "$Version-preview.$($highest + 1)"
git tag $tag
git push origin $tag
Write-Host "Pushed $tag"
