[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Path
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$distribution = [IO.Path]::GetFullPath($Path)
if (-not (Test-Path -LiteralPath $distribution -PathType Container)) {
    throw "Distribution directory was not found: $distribution"
}

$forbiddenFiles = Get-ChildItem -LiteralPath $distribution -File -Recurse | Where-Object {
    $_.Name -like '*.bak' -or
    $_.Name -like 'crash*.log' -or
    $_.Name -like 'operations*.log' -or
    $_.Name -like 'wpf_*_log_*.txt' -or
    $_.Name -eq 'appsettings.local.json'
}
if ($forbiddenFiles) {
    throw "Distribution contains runtime data: $($forbiddenFiles.FullName -join ', ')"
}

$expectedIbases = Join-Path $root 'runtime\ibases.example.v8i'
$actualIbases = Join-Path $distribution 'ibases.v8i'
$expectedSettings = Join-Path $root 'runtime\appsettings.json'
$actualSettings = Join-Path $distribution 'appsettings.json'

foreach ($pair in @(
    @($expectedIbases, $actualIbases),
    @($expectedSettings, $actualSettings)
)) {
    if (-not (Test-Path -LiteralPath $pair[1] -PathType Leaf)) {
        throw "Required public file is missing: $($pair[1])"
    }

    $expectedHash = (Get-FileHash -LiteralPath $pair[0] -Algorithm SHA256).Hash
    $actualHash = (Get-FileHash -LiteralPath $pair[1] -Algorithm SHA256).Hash
    if ($expectedHash -ne $actualHash) {
        throw "Public runtime file differs from the anonymized repository sample: $($pair[1])"
    }
}

$textExtensions = @('.json', '.md', '.txt', '.config', '.v8i')
$sensitivePatterns = @(
    '(?i)[A-Z]:\\Users\\[^\\\r\n]+',
    '(?i)\\\\[^\\\r\n]+\\[^\r\n]+',
    '(?i)Connect\s*=.*Srvr="(?!server\.example\.local")',
    '(?i)Connect\s*=.*ws="(?!https://example\.local/)'
)

foreach ($file in Get-ChildItem -LiteralPath $distribution -File -Recurse) {
    if ($textExtensions -notcontains $file.Extension) {
        continue
    }

    $content = Get-Content -LiteralPath $file.FullName -Raw -ErrorAction Stop
    foreach ($pattern in $sensitivePatterns) {
        if ($content -match $pattern) {
            throw "Possible internal data was found in public file: $($file.FullName)"
        }
    }
}

Write-Host "Public distribution verification passed: $distribution"
