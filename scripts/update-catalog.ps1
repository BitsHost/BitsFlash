param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\catalog\os-catalog.json"),
    [int]$MaxImagesPerOs = 2
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Get-ChecksumMap {
    param(
        [string]$Content,
        [ValidateSet("SpaceSeparated", "Equals")]
        [string]$Format = "SpaceSeparated"
    )

    $map = @{}
    foreach ($line in ($Content -split "`n")) {
        $line = $line.Trim()
        if ([string]::IsNullOrWhiteSpace($line)) { continue }

        if ($Format -eq "Equals") {
            if ($line -match '^SHA256\s+\((?<file>[^)]+)\)\s*=\s*(?<hash>[a-f0-9]{64})$') {
                $map[$Matches.file] = $Matches.hash.ToLowerInvariant()
            }
        }
        else {
            if ($line -match '^(?<hash>[a-f0-9]{64})\s+\*?(?<file>.+)$') {
                $map[$Matches.file.Trim()] = $Matches.hash.ToLowerInvariant()
            }
        }
    }

    return $map
}

function New-ImageEntry {
    param(
        [string]$Id,
        [string]$Name,
        [string]$Version,
        [string]$Architecture,
        [string]$Url,
        [string]$Sha256,
        [long]$SizeBytes = 0,
        [string]$Notes
    )

    return [ordered]@{
        id = $Id
        name = $Name
        version = $Version
        architecture = $Architecture
        url = $Url
        sha256 = $Sha256
        sizeBytes = $SizeBytes
        isHybridIso = $true
        notes = $Notes
    }
}

$operatingSystems = @()

Write-Host "Fetching Ubuntu checksums..."
$ubuntuChecksums = Invoke-WebRequest -Uri "https://releases.ubuntu.com/24.04/SHA256SUMS" -UseBasicParsing
$ubuntuMap = Get-ChecksumMap -Content $ubuntuChecksums.Content
$ubuntuImages = @()
foreach ($file in @("ubuntu-24.04.4-desktop-amd64.iso", "ubuntu-24.04.4-live-server-amd64.iso")) {
    if ($ubuntuMap.ContainsKey($file)) {
        $ubuntuImages += New-ImageEntry -Id ($file -replace '\.iso$','') -Name ($file -replace '-',' ' -replace '\.iso$','') -Version "24.04.4 LTS" -Architecture "amd64" -Url "https://releases.ubuntu.com/24.04/$file" -Sha256 $ubuntuMap[$file] -Notes "Checksum from releases.ubuntu.com SHA256SUMS."
    }
}
$operatingSystems += [ordered]@{ id = "ubuntu"; name = "Ubuntu"; homepage = "https://ubuntu.com/download"; images = $ubuntuImages | Select-Object -First $MaxImagesPerOs }

Write-Host "Fetching Linux Mint checksums..."
$mintChecksums = Invoke-WebRequest -Uri "https://mirror.csclub.uwaterloo.ca/linuxmint/stable/22.1/sha256sum.txt" -UseBasicParsing
$mintMap = Get-ChecksumMap -Content $mintChecksums.Content
$mintImages = @()
foreach ($file in @("linuxmint-22.1-cinnamon-64bit.iso", "linuxmint-22.1-xfce-64bit.iso")) {
    if ($mintMap.ContainsKey($file)) {
        $mintImages += New-ImageEntry -Id ($file -replace '\.iso$','') -Name ($file -replace '-',' ' -replace '\.iso$','') -Version "22.1" -Architecture "amd64" -Url "https://mirror.csclub.uwaterloo.ca/linuxmint/stable/22.1/$file" -Sha256 $mintMap[$file] -Notes "Checksum from Linux Mint 22.1 sha256sum.txt."
    }
}
$operatingSystems += [ordered]@{ id = "linuxmint"; name = "Linux Mint"; homepage = "https://linuxmint.com/download.php"; images = $mintImages | Select-Object -First $MaxImagesPerOs }

Write-Host "Fetching Fedora checksums..."
$fedoraChecksums = Invoke-WebRequest -Uri "https://download.fedoraproject.org/pub/fedora/linux/releases/42/Workstation/x86_64/iso/Fedora-Workstation-42-1.1-x86_64-CHECKSUM" -UseBasicParsing
$fedoraMap = Get-ChecksumMap -Content $fedoraChecksums.Content -Format Equals
$fedoraFile = "Fedora-Workstation-Live-42-1.1.x86_64.iso"
$fedoraImages = @()
if ($fedoraMap.ContainsKey($fedoraFile)) {
    $fedoraImages += New-ImageEntry -Id "fedora-workstation-42-1.1-x86_64" -Name "Fedora Workstation 42" -Version "42" -Architecture "x86_64" -Url "https://download.fedoraproject.org/pub/fedora/linux/releases/42/Workstation/x86_64/iso/$fedoraFile" -Sha256 $fedoraMap[$fedoraFile] -SizeBytes 2398523392 -Notes "Checksum from Fedora-Workstation-42-1.1-x86_64-CHECKSUM."
}
$operatingSystems += [ordered]@{ id = "fedora"; name = "Fedora"; homepage = "https://fedoraproject.org/workstation/download"; images = $fedoraImages | Select-Object -First $MaxImagesPerOs }

Write-Host "Fetching Debian Live checksums..."
$debianChecksums = Invoke-WebRequest -Uri "https://cdimage.debian.org/debian-cd/current-live/amd64/iso-hybrid/SHA256SUMS" -UseBasicParsing
$debianMap = Get-ChecksumMap -Content $debianChecksums.Content
$debianImages = @()
foreach ($file in @("debian-live-13.5.0-amd64-gnome.iso", "debian-live-13.5.0-amd64-xfce.iso")) {
    if ($debianMap.ContainsKey($file)) {
        $debianImages += New-ImageEntry -Id ($file -replace '\.iso$','') -Name ($file -replace '-',' ' -replace '\.iso$','') -Version "13.5.0" -Architecture "amd64" -Url "https://cdimage.debian.org/debian-cd/current-live/amd64/iso-hybrid/$file" -Sha256 $debianMap[$file] -Notes "Checksum from Debian current-live amd64 iso-hybrid SHA256SUMS."
    }
}
$operatingSystems += [ordered]@{ id = "debian"; name = "Debian Live"; homepage = "https://www.debian.org/CD/live/"; images = $debianImages | Select-Object -First $MaxImagesPerOs }

Write-Host "Fetching Arch Linux checksums..."
$archChecksums = Invoke-WebRequest -Uri "https://geo.mirror.pkgbuild.com/iso/latest/sha256sums.txt" -UseBasicParsing
$archMap = Get-ChecksumMap -Content $archChecksums.Content
$archImages = @()
if ($archMap.ContainsKey("archlinux-x86_64.iso")) {
    $archImages += New-ImageEntry -Id "archlinux-latest-x86_64" -Name "Arch Linux Latest" -Version "latest" -Architecture "x86_64" -Url "https://geo.mirror.pkgbuild.com/iso/latest/archlinux-x86_64.iso" -Sha256 $archMap["archlinux-x86_64.iso"] -Notes "Checksum from Arch Linux latest sha256sums.txt."
}
$operatingSystems += [ordered]@{ id = "archlinux"; name = "Arch Linux"; homepage = "https://archlinux.org/download/"; images = $archImages | Select-Object -First $MaxImagesPerOs }

$catalog = [ordered]@{
    schemaVersion = "1.0"
    operatingSystems = $operatingSystems
}

$json = $catalog | ConvertTo-Json -Depth 6
$resolvedOutput = Resolve-Path -Path (Split-Path $OutputPath -Parent) -ErrorAction SilentlyContinue
if (-not $resolvedOutput) {
    New-Item -ItemType Directory -Force -Path (Split-Path $OutputPath -Parent) | Out-Null
}

Set-Content -Path $OutputPath -Value $json -Encoding UTF8
Write-Host "Catalog written to $OutputPath"
