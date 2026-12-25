param(
    [Parameter(Mandatory)][int]$ProcessId,
    [Parameter(Mandatory)][string]$TargetDirectory,
    [Parameter(Mandatory)][string]$StageDirectory,
    [switch]$SkipLaunch
)

$ErrorActionPreference = 'Stop'
$target = [IO.Path]::GetFullPath($TargetDirectory)
$stage = [IO.Path]::GetFullPath($StageDirectory)
$files = Join-Path $stage 'files'
$backup = Join-Path $stage 'previous-files'
$protected = @('ibases.v8i', 'appsettings.json', 'crash.log', 'operations.log', 'operations.previous.log')
$installed = [System.Collections.Generic.List[string]]::new()

try {
    if (-not (Test-Path -LiteralPath (Join-Path $target 'InfobaseManager1C.exe') -PathType Leaf) -or
        -not (Test-Path -LiteralPath (Join-Path $files 'InfobaseManager1C.exe') -PathType Leaf)) {
        throw 'Каталог программы или обновления не найден.'
    }
    Wait-Process -Id $ProcessId -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    $incoming = @(Get-ChildItem -LiteralPath $files -File)
    foreach ($file in $incoming) {
        if ($protected -contains $file.Name -or $file.Extension -eq '.bak' -or $file.Name -like '*.log') { continue }
        $destination = Join-Path $target $file.Name
        if (Test-Path -LiteralPath $destination) {
            Copy-Item -LiteralPath $destination -Destination (Join-Path $backup $file.Name) -ErrorAction Stop
        }
        $installed.Add($file.Name)
        Copy-Item -LiteralPath $file.FullName -Destination $destination -Force -ErrorAction Stop
    }
    if (-not $SkipLaunch) {
        Start-Process -FilePath (Join-Path $target 'InfobaseManager1C.exe')
    }
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
} catch {
    foreach ($name in $installed) {
        $destination = Join-Path $target $name
        $original = Join-Path $backup $name
        if (Test-Path -LiteralPath $original) {
            Copy-Item -LiteralPath $original -Destination $destination -Force -ErrorAction SilentlyContinue
        } else {
            Remove-Item -LiteralPath $destination -Force -ErrorAction SilentlyContinue
        }
    }
    if ($SkipLaunch) { throw }
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show("Не удалось установить обновление: $($_.Exception.Message)`nРезервные копии файлов: $backup", 'Менеджер списков баз 1С') | Out-Null
}
