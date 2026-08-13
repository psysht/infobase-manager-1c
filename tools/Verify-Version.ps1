[CmdletBinding()]
param(
    [string]$ExpectedTag = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $root 'src\InfobaseManager1C.Wpf\InfobaseManager1C.Wpf.csproj'
$readmePath = Join-Path $root 'README.md'
$guidePath = Join-Path $root 'docs\USER_GUIDE.md'
$changelogPath = Join-Path $root 'CHANGELOG.md'

[xml]$project = Get-Content -LiteralPath $projectPath -Raw
$version = [string]$project.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$') {
    throw "Project version is missing or is not a supported semantic version: '$version'."
}

$checks = @(
    @($readmePath, "Текущая версия: **$version**."),
    @($guidePath, "Менеджер списков баз 1С, версия $version."),
    @($changelogPath, "## [$version]")
)

foreach ($check in $checks) {
    $path = [string]$check[0]
    $expectedText = [string]$check[1]
    $content = Get-Content -LiteralPath $path -Raw
    if ($content.IndexOf($expectedText, [StringComparison]::Ordinal) -lt 0) {
        throw "Version $version is not synchronized in $path. Expected text: $expectedText"
    }
}

if (-not [string]::IsNullOrWhiteSpace($ExpectedTag)) {
    if ($ExpectedTag -notmatch '^v(?<version>\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)$') {
        throw "Release tag must have the form v1.2.3: '$ExpectedTag'."
    }

    if (-not [string]::Equals($Matches.version, $version, [StringComparison]::Ordinal)) {
        throw "Release tag $ExpectedTag does not match application version $version."
    }
}

Write-Host "Version verification passed: $version"
if (-not [string]::IsNullOrWhiteSpace($ExpectedTag)) {
    Write-Host "Release tag verification passed: $ExpectedTag"
}
