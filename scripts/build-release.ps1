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

$releaseRoot = Join-Path $repoRoot "artifacts\release"
$publishDir = Join-Path $releaseRoot "BitsFlash-portable-$Runtime"
$latestDir = Join-Path $releaseRoot "BitsFlash-LATEST"
$zipPath = "$publishDir.zip"

# Remove experimental test folders from earlier debug cycles.
$junkNames = @(
    "BitsFlash-BETA", "BitsFlash-BETA2", "BitsFlash-GO", "BitsFlash-RUN-ME",
    "BitsFlash-USE-THIS", "BitsFlash-USE-THIS-2", "BitsFlash-CANARY", "_publish_tmp",
    "BitsFlash-portable-win-x64-cache-fix", "BitsFlash-portable-win-x64-handle-fix",
    "BitsFlash-portable-win-x64-next", "BitsFlash-portable-win-x64-ui-refresh"
)
foreach ($name in $junkNames) {
    $path = Join-Path $releaseRoot $name
    if (Test-Path $path) {
        Write-Host "Removing junk: $name"
        Remove-Item $path -Recurse -Force -ErrorAction SilentlyContinue
    }
}
Get-ChildItem $releaseRoot -File -Filter "BitsFlash-portable-win-x64-*-fix.zip" -ErrorAction SilentlyContinue |
    ForEach-Object { Write-Host "Removing junk zip: $($_.Name)"; Remove-Item $_.FullName -Force -ErrorAction SilentlyContinue }

Write-Host "Publishing BitsFlash to $publishDir ..."
if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force -ErrorAction SilentlyContinue
}
New-Item -ItemType Directory -Path $publishDir -Force | Out-Null

& $dotnet publish (Join-Path $repoRoot "src\BitsFlash.App\BitsFlash.App.csproj") `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:UseAppHost=true `
    -o $publishDir

$catalogOut = Join-Path $publishDir "catalog\os-catalog.json"
if (-not (Test-Path $catalogOut)) {
    New-Item -ItemType Directory -Path (Join-Path $publishDir "catalog") -Force | Out-Null
    Copy-Item (Join-Path $repoRoot "catalog\os-catalog.json") $catalogOut -Force
    Write-Host "Copied bundled catalog manually (publish omitted Content)."
}

if (Test-Path $latestDir) {
    Remove-Item $latestDir -Recurse -Force -ErrorAction SilentlyContinue
}
Copy-Item $publishDir $latestDir -Recurse -Force
Set-Content -Path (Join-Path $latestDir "CITESTE-MA.txt") -Value @"
Ruleaza BitsFlash.exe din ACEST folder ca Administrator.
La pornire in log trebuie sa apara:
  Write engine: raw-hardened-20261204
Daca vezi un alt Write engine, rulezi un build vechi — inchide tot BitsFlash si redeschide din acest folder.
"@

if (Test-Path $zipPath) {
    Remove-Item $zipPath -Force
}
Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force
Write-Host "Portable: $zipPath"
Write-Host "Test path: $latestDir\BitsFlash.exe"

$iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if ($iscc) {
    Write-Host "Building installer..."
    & $iscc (Join-Path $repoRoot "installer\BitsFlash.iss")
}
else {
    Write-Host "Inno Setup not found; portable only."
}
