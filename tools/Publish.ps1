[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$OutputPath = ""
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $projectRoot "src\InfobaseManager1C.Wpf\InfobaseManager1C.Wpf.csproj"
$stagingPath = Join-Path $projectRoot "artifacts\publish\$Runtime"
$destinationPath = if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    Join-Path $projectRoot "publish\$Runtime"
} elseif ([IO.Path]::IsPathRooted($OutputPath)) {
    [IO.Path]::GetFullPath($OutputPath)
} else {
    [IO.Path]::GetFullPath((Join-Path $projectRoot $OutputPath))
}
$protectedFiles = @("ibases.v8i", "appsettings.json", "crash.log")

if (Test-Path -LiteralPath $stagingPath) {
    $resolvedStaging = Resolve-Path -LiteralPath $stagingPath
    $artifactsRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot "artifacts")).TrimEnd([IO.Path]::DirectorySeparatorChar)
    if (-not $resolvedStaging.Path.StartsWith($artifactsRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean staging path outside artifacts: $($resolvedStaging.Path)"
    }

    Remove-Item -LiteralPath $resolvedStaging.Path -Recurse -Force
}

dotnet publish $projectPath `
    -c $Configuration `
    -r $Runtime `
    --self-contained false `
    -o $stagingPath

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

New-Item -ItemType Directory -Path $destinationPath -Force | Out-Null

Get-ChildItem -LiteralPath $stagingPath -File | ForEach-Object {
    if ($protectedFiles -notcontains $_.Name -and $_.Extension -ne ".bak") {
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $destinationPath $_.Name) -Force
    }
}

$ibasesPath = Join-Path $destinationPath "ibases.v8i"
if (-not (Test-Path -LiteralPath $ibasesPath)) {
    Copy-Item -LiteralPath (Join-Path $projectRoot "runtime\ibases.example.v8i") -Destination $ibasesPath
}

$settingsPath = Join-Path $destinationPath "appsettings.json"
if (-not (Test-Path -LiteralPath $settingsPath)) {
    Copy-Item -LiteralPath (Join-Path $projectRoot "runtime\appsettings.json") -Destination $settingsPath
}

Remove-Item -LiteralPath $stagingPath -Recurse -Force

Write-Host "Published to: $destinationPath"
Write-Host "User data and backup files were preserved."
