<#.
  Usage (from repo root, e.g. C:\Ex\ExDeanon):

    powershell -ExecutionPolicy Bypass -File .\installer\publish-windows.ps1
    powershell -ExecutionPolicy Bypass -File .\installer\publish-windows.ps1 -SelfContained

  Use -SelfContained (one word, no space). Requires .NET 8 SDK on the build machine.
.#>
param(
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release',

    [switch] $SelfContained
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path (Join-Path $repoRoot 'ExDeanon') 'ExDeanon.csproj'
$outDir = Join-Path (Join-Path $repoRoot 'publish') 'win-x64'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host ""
    Write-Host "ERROR: dotnet.exe not found in PATH."
    Write-Host "Install .NET 8 SDK (x64) from: https://dotnet.microsoft.com/download/dotnet/8.0"
    Write-Host "Restart the console after installation, then run this script again."
    exit 1
}

$sdkLines = @(dotnet --list-sdks 2>$null)
if ($sdkLines.Count -eq 0) {
    Write-Host ""
    Write-Host "ERROR: No .NET SDK on this PC (Runtime alone is not enough for publish)."
    Write-Host "Install .NET SDK 8.x (x64) from: https://dotnet.microsoft.com/download/dotnet/8.0"
    Write-Host "After install, run:  dotnet --list-sdks   (must list a line starting with 8.)"
    exit 1
}

$hasNet8 = $sdkLines | Where-Object { $_ -match '^\s*8\.' }
if (-not $hasNet8) {
    Write-Host ""
    Write-Host "WARNING: No 8.x SDK in dotnet --list-sdks. This project needs .NET 8 SDK."
    Write-Host "Install from: https://dotnet.microsoft.com/download/dotnet/8.0"
    exit 1
}

$args = @(
    'publish', $projectPath,
    '-c', $Configuration,
    '-r', 'win-x64',
    '-o', $outDir,
    '-p:PublishSingleFile=false',
    '-p:PublishReadyToRun=true'
)

if ($SelfContained) {
    $args += '--self-contained', 'true'
    $args += '-p:IncludeNativeLibrariesForSelfExtract=false'
}
else {
    $args += '--self-contained', 'false'
}

Write-Host "dotnet $($args -join ' ')"
& dotnet @args
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host ""
Write-Host "OK. Published to: $outDir"

if (-not $SelfContained) {
    Write-Host ""
    Write-Host "Копировать на другие ПК нужно ВЕСЬ каталог целиком (не только exe)."
    Write-Host "Установите .NET 8 Desktop (x64) на целевом ПК, если сборка не self-contained:"
    Write-Host "  https://dotnet.microsoft.com/download/dotnet/8.0"
    Write-Host "Если при двойном клике ничего не происходит — откройте журнал ошибок:"
    Write-Host '  %LocalAppData%\ExDeanon\startup-error.txt'
}

Write-Host ""
Write-Host "Next: open installer\ExDeanon.iss in Inno Setup -> Build -> Compile."
