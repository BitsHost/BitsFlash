param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path $PSScriptRoot -Parent
$dotnet = "C:\Program Files\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) {
    $dotnet = "dotnet"
}

$publishDir = Join-Path $repoRoot "artifacts\release\BitsFlash-portable-$Runtime"
$zipPath = "$publishDir.zip"

Write-Host "Publishing BitsFlash..."
& $dotnet publish (Join-Path $repoRoot "src\BitsFlash.App\BitsFlash.App.csproj") `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:UseAppHost=true `
    -o $publishDir

Write-Host "Creating zip..."
if (Test-Path $zipPath) {
    Remove-Item $zipPath -Force
}

Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force
Write-Host "Portable release ready: $zipPath"

$iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if ($iscc) {
    Write-Host "Building installer with Inno Setup..."
    & $iscc (Join-Path $repoRoot "installer\BitsFlash.iss")
}
else {
    Write-Host "Inno Setup not found. Portable zip is ready; install Inno Setup 6 to build the installer."
}
