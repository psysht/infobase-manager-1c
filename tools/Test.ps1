param(
    [int]$MinimumLineCoverage = 75
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $root 'InfobaseManager1C.sln'
$results = Join-Path $root 'TestResults'
$runResults = Join-Path $results ("run-" + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff'))
$report = Join-Path $runResults 'coverage-report'

dotnet tool restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet restore $solution
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet build $solution -c Release --no-restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet format $solution --verify-no-changes --no-restore --severity warn
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet test $solution -c Release --no-build --no-restore `
    --collect:'XPlat Code Coverage' `
    --settings (Join-Path $root 'tests\coverlet.runsettings') `
    --results-directory $runResults
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet reportgenerator `
    "-reports:$runResults/**/coverage.cobertura.xml" `
    "-targetdir:$report" `
    '-reporttypes:Html;TextSummary'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$coverageFile = Get-ChildItem -Path $runResults -Filter 'coverage.cobertura.xml' -Recurse |
    Sort-Object LastWriteTimeUtc -Descending |
    Select-Object -First 1
if ($null -eq $coverageFile) {
    throw 'Coverage file coverage.cobertura.xml was not found.'
}

[xml]$coverage = Get-Content -LiteralPath $coverageFile.FullName -Raw
$lineRate = [double]::Parse(
    $coverage.coverage.'line-rate',
    [Globalization.CultureInfo]::InvariantCulture)
$lineCoverage = [Math]::Round($lineRate * 100, 2)
Write-Host "Core line coverage: $lineCoverage% (minimum: $MinimumLineCoverage%)"

if ($lineCoverage -lt $MinimumLineCoverage) {
    throw "Core line coverage is below the threshold: $lineCoverage% < $MinimumLineCoverage%."
}
