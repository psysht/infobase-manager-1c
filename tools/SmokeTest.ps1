[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Path,
    [ValidateRange(5, 120)]
    [int]$TimeoutSeconds = 30
)

$ErrorActionPreference = 'Stop'
$distribution = [IO.Path]::GetFullPath($Path)
if (-not (Test-Path -LiteralPath $distribution -PathType Container)) {
    throw "Distribution directory was not found: $distribution"
}

$sourceExe = Join-Path $distribution 'InfobaseManager1C.exe'
if (-not (Test-Path -LiteralPath $sourceExe -PathType Leaf)) {
    throw "Application executable was not found: $sourceExe"
}

$smokeRoot = Join-Path ([IO.Path]::GetTempPath()) ("InfobaseManager1C.Smoke." + [Guid]::NewGuid().ToString('N'))
$process = $null
try {
    Copy-Item -LiteralPath $distribution -Destination $smokeRoot -Recurse
    $smokeExe = Join-Path $smokeRoot 'InfobaseManager1C.exe'
    $markerPath = Join-Path $smokeRoot 'smoke-test.ok'
    $crashLogPath = Join-Path $smokeRoot 'crash.log'

    $process = Start-Process -FilePath $smokeExe -ArgumentList '--smoke-test' -WorkingDirectory $smokeRoot -PassThru
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        throw "Application did not complete the smoke test within $TimeoutSeconds seconds."
    }

    if ($process.ExitCode -ne 0) {
        throw "Application smoke test exited with code $($process.ExitCode)."
    }

    if (-not (Test-Path -LiteralPath $markerPath -PathType Leaf)) {
        throw 'Application exited without confirming that the main window was rendered.'
    }

    if ((Test-Path -LiteralPath $crashLogPath -PathType Leaf) -and
        (Get-Content -LiteralPath $crashLogPath -Raw) -match '(?m)^Source:') {
        throw "Application recorded an unhandled exception during smoke test: $crashLogPath"
    }

    Write-Host "Application smoke test passed: $sourceExe"
}
finally {
    if ($null -ne $process -and -not $process.HasExited) {
        Stop-Process -Id $process.Id -Force
        $process.WaitForExit()
    }

    if (Test-Path -LiteralPath $smokeRoot) {
        Remove-Item -LiteralPath $smokeRoot -Recurse -Force
    }
}
