$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Push-Location $root
try {
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    dotnet stryker --config-file (Join-Path $root 'stryker-config.json')
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
