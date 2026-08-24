[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [string]$Path,

    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9A-Fa-f ]{40}$')]
    [string]$CertificateThumbprint,

    [Parameter(Mandatory)]
    [ValidatePattern('^https://')]
    [string]$TimestampServer
)

$ErrorActionPreference = 'Stop'
$distribution = [IO.Path]::GetFullPath($Path)
if (-not (Test-Path -LiteralPath $distribution -PathType Container)) {
    throw "Distribution directory was not found: $distribution"
}

$thumbprint = $CertificateThumbprint.Replace(' ', '').ToUpperInvariant()
$certificate = Get-ChildItem -LiteralPath Cert:\CurrentUser\My | Where-Object Thumbprint -EQ $thumbprint
if (-not $certificate) {
    throw "Code-signing certificate was not found in Cert:\CurrentUser\My: $thumbprint"
}
if (-not $certificate.HasPrivateKey) {
    throw "The selected certificate has no accessible private key."
}
if ($certificate.NotAfter -le [DateTime]::Now) {
    throw "The selected certificate has expired: $($certificate.NotAfter.ToString('u'))"
}
$codeSigningOid = '1.3.6.1.5.5.7.3.3'
$supportsCodeSigning = $certificate.EnhancedKeyUsageList.ObjectId.Value -contains $codeSigningOid
if (-not $supportsCodeSigning) {
    throw 'The selected certificate is not valid for code signing.'
}

$signToolCommand = Get-Command signtool.exe -ErrorAction SilentlyContinue
$signToolPath = if ($signToolCommand) {
    $signToolCommand.Source
} else {
    $kitsRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    Get-ChildItem -LiteralPath $kitsRoot -Filter signtool.exe -File -Recurse -ErrorAction SilentlyContinue |
        Where-Object FullName -Match '\\x64\\signtool\.exe$' |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}
if ([string]::IsNullOrWhiteSpace($signToolPath)) {
    throw 'signtool.exe was not found. Install the Windows SDK signing tools.'
}

$files = @(
    Get-ChildItem -LiteralPath $distribution -Filter 'InfobaseManager1C*.dll' -File | Sort-Object Name
    Get-Item -LiteralPath (Join-Path $distribution 'InfobaseManager1C.exe') -ErrorAction Stop
)

foreach ($file in $files) {
    if (-not $PSCmdlet.ShouldProcess($file.FullName, 'Sign executable with Authenticode')) {
        continue
    }

    & $signToolPath sign /sha1 $thumbprint /fd SHA256 /tr $TimestampServer /td SHA256 $file.FullName
    if ($LASTEXITCODE -ne 0) {
        throw "signtool failed while signing: $($file.FullName)"
    }

    & $signToolPath verify /pa /all /v $file.FullName
    if ($LASTEXITCODE -ne 0) {
        throw "Signature verification failed: $($file.FullName)"
    }
}

Write-Host "Signed and verified application files: $($files.Count)"
