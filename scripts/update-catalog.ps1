param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\catalog\os-catalog.json"),
    [int]$MaxImagesPerOs = 2
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function ConvertTo-TextContent {
    param($Content)

    if ($null -eq $Content) {
        return ""
    }

    if ($Content -is [byte[]]) {
        return [System.Text.Encoding]::UTF8.GetString($Content)
    }

    return [string]$Content
}

function Get-ChecksumMap {
    param(
        $Content,
        [ValidateSet("SpaceSeparated", "Equals")]
        [string]$Format = "SpaceSeparated"
    )

    $text = ConvertTo-TextContent -Content $Content
    $map = @{}
    foreach ($line in ($text -split "`r?`n")) {
        $line = $line.Trim()
        if ([string]::IsNullOrWhiteSpace($line)) { continue }

        if ($Format -eq "Equals") {
            if ($line -match '^SHA256\s+\((?<file>[^)]+)\)\s*=\s*(?<hash>[a-f0-9]{64})$') {
                $map[$Matches.file] = $Matches.hash.ToLowerInvariant()
            }
        }
        elseif ($line -match '^(?<hash>[a-f0-9]{64})\s+\*?(?<file>.+)$') {
            $map[$Matches.file.Trim()] = $Matches.hash.ToLowerInvariant()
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

function ConvertTo-JsonArrayLiteral {
    param([object[]]$Items)

    # Windows PowerShell ConvertTo-Json collapses 0/1-item arrays into objects.
    if ($null -eq $Items -or $Items.Count -eq 0) {
        return "[]"
    }

    $parts = foreach ($item in $Items) {
        ($item | ConvertTo-Json -Depth 6 -Compress)
    }

    return "[" + ($parts -join ",") + "]"
}

function ConvertTo-OsJson {
    param(
        [string]$Id,
        [string]$Name,
        [string]$Homepage,
        [object[]]$Images
    )

    $imagesJson = ConvertTo-JsonArrayLiteral -Items $Images
    $meta = [ordered]@{
        id = $Id
        name = $Name
        homepage = $Homepage
    } | ConvertTo-Json -Compress

    return $meta.TrimEnd('}') + ',"images":' + $imagesJson + '}'
}

$operatingSystemJsonParts = New-Object System.Collections.Generic.List[string]

function Try-AddDistro {
    param(
        [string]$Label,
        [scriptblock]$Fetch
    )

    try {
        Write-Host "Fetching $Label checksums..."
        & $Fetch
    }
    catch {
        Write-Warning "Skipping $Label : $($_.Exception.Message)"
    }
}

Try-AddDistro -Label "Ubuntu" -Fetch {
    $ubuntuChecksums = Invoke-WebRequest -Uri "https://releases.ubuntu.com/24.04/SHA256SUMS" -UseBasicParsing
    $ubuntuMap = Get-ChecksumMap -Content $ubuntuChecksums.Content
    $ubuntuImages = New-Object System.Collections.Generic.List[object]

    $desktop = $ubuntuMap.Keys |
        Where-Object { $_ -match '^ubuntu-(\d+\.\d+(?:\.\d+)?)-desktop-amd64\.iso$' } |
        Sort-Object { [version]($_.Substring(7, $_.IndexOf('-desktop') - 7)) } -Descending |
        Select-Object -First 1

    $server = $ubuntuMap.Keys |
        Where-Object { $_ -match '^ubuntu-(\d+\.\d+(?:\.\d+)?)-live-server-amd64\.iso$' } |
        Sort-Object { [version]($_.Substring(7, $_.IndexOf('-live-server') - 7)) } -Descending |
        Select-Object -First 1

    foreach ($file in @($desktop, $server)) {
        if ([string]::IsNullOrWhiteSpace($file) -or -not $ubuntuMap.ContainsKey($file)) { continue }
        $version = if ($file -match '^ubuntu-(\d+\.\d+(?:\.\d+)?)') { $Matches[1] + " LTS" } else { "24.04 LTS" }
        $name = if ($file -like '*desktop*') { "Ubuntu Desktop $version" } else { "Ubuntu Server $version" }
        $ubuntuImages.Add((New-ImageEntry -Id ($file -replace '\.iso$','') -Name $name -Version $version -Architecture "amd64" -Url "https://releases.ubuntu.com/24.04/$file" -Sha256 $ubuntuMap[$file] -Notes "Checksum from releases.ubuntu.com SHA256SUMS."))
    }

    if ($ubuntuImages.Count -gt 0) {
        $operatingSystemJsonParts.Add((ConvertTo-OsJson -Id "ubuntu" -Name "Ubuntu" -Homepage "https://ubuntu.com/download" -Images @($ubuntuImages | Select-Object -First $MaxImagesPerOs)))
    }
}

Try-AddDistro -Label "Linux Mint" -Fetch {
    $mintChecksums = Invoke-WebRequest -Uri "https://mirror.csclub.uwaterloo.ca/linuxmint/stable/22.1/sha256sum.txt" -UseBasicParsing
    $mintMap = Get-ChecksumMap -Content $mintChecksums.Content
    $mintImages = New-Object System.Collections.Generic.List[object]
    $mintNames = @{
        "linuxmint-22.1-cinnamon-64bit.iso" = "Linux Mint 22.1 Cinnamon"
        "linuxmint-22.1-xfce-64bit.iso" = "Linux Mint 22.1 Xfce"
    }
    foreach ($file in @("linuxmint-22.1-cinnamon-64bit.iso", "linuxmint-22.1-xfce-64bit.iso")) {
        if ($mintMap.ContainsKey($file)) {
            $mintImages.Add((New-ImageEntry -Id ($file -replace '\.iso$','') -Name $mintNames[$file] -Version "22.1" -Architecture "amd64" -Url "https://mirror.csclub.uwaterloo.ca/linuxmint/stable/22.1/$file" -Sha256 $mintMap[$file] -Notes "Checksum from Linux Mint 22.1 sha256sum.txt."))
        }
    }
    if ($mintImages.Count -gt 0) {
        $operatingSystemJsonParts.Add((ConvertTo-OsJson -Id "linuxmint" -Name "Linux Mint" -Homepage "https://linuxmint.com/download.php" -Images @($mintImages | Select-Object -First $MaxImagesPerOs)))
    }
}

Try-AddDistro -Label "Fedora" -Fetch {
    $releasesPage = Invoke-WebRequest -Uri "https://download.fedoraproject.org/pub/fedora/linux/releases/" -UseBasicParsing
    $latestVersion = $releasesPage.Links |
        Where-Object { $_.href -match '^\d+/$' } |
        ForEach-Object { [int]($_.href.TrimEnd('/')) } |
        Sort-Object -Descending |
        Select-Object -First 1

    if (-not $latestVersion) {
        throw "Could not determine the latest Fedora release."
    }

    $isoDirUrl = "https://download.fedoraproject.org/pub/fedora/linux/releases/$latestVersion/Workstation/x86_64/iso/"
    $isoPage = Invoke-WebRequest -Uri $isoDirUrl -UseBasicParsing
    $checksumFile = $isoPage.Links |
        Where-Object { $_.href -like 'Fedora-Workstation-*-x86_64-CHECKSUM' } |
        Select-Object -ExpandProperty href -First 1
    $isoFile = $isoPage.Links |
        Where-Object { $_.href -like 'Fedora-Workstation-Live-*.x86_64.iso' } |
        Select-Object -ExpandProperty href -First 1

    if ([string]::IsNullOrWhiteSpace($checksumFile) -or [string]::IsNullOrWhiteSpace($isoFile)) {
        throw "Could not find Fedora Workstation ISO/checksum for release $latestVersion."
    }

    $fedoraChecksums = Invoke-WebRequest -Uri ($isoDirUrl + $checksumFile) -UseBasicParsing
    $fedoraMap = Get-ChecksumMap -Content $fedoraChecksums.Content -Format Equals
    $fedoraImages = New-Object System.Collections.Generic.List[object]
    if ($fedoraMap.ContainsKey($isoFile)) {
        $id = ($isoFile -replace '\.iso$','').ToLowerInvariant()
        $fedoraImages.Add((New-ImageEntry -Id $id -Name "Fedora Workstation $latestVersion" -Version "$latestVersion" -Architecture "x86_64" -Url ($isoDirUrl + $isoFile) -Sha256 $fedoraMap[$isoFile] -Notes "Checksum from $checksumFile."))
    }
    if ($fedoraImages.Count -gt 0) {
        $operatingSystemJsonParts.Add((ConvertTo-OsJson -Id "fedora" -Name "Fedora" -Homepage "https://fedoraproject.org/workstation/download" -Images @($fedoraImages | Select-Object -First $MaxImagesPerOs)))
    }
}

Try-AddDistro -Label "Debian Live" -Fetch {
    $debianChecksums = Invoke-WebRequest -Uri "https://cdimage.debian.org/debian-cd/current-live/amd64/iso-hybrid/SHA256SUMS" -UseBasicParsing
    $debianMap = Get-ChecksumMap -Content $debianChecksums.Content
    $debianImages = New-Object System.Collections.Generic.List[object]

    $gnome = $debianMap.Keys | Where-Object { $_ -match '^debian-live-.*-amd64-gnome\.iso$' } | Sort-Object -Descending | Select-Object -First 1
    $xfce = $debianMap.Keys | Where-Object { $_ -match '^debian-live-.*-amd64-xfce\.iso$' } | Sort-Object -Descending | Select-Object -First 1

    foreach ($file in @($gnome, $xfce)) {
        if ([string]::IsNullOrWhiteSpace($file) -or -not $debianMap.ContainsKey($file)) { continue }
        $version = if ($file -match 'debian-live-([0-9.]+)-') { $Matches[1] } else { "current" }
        $desktop = if ($file -like '*gnome*') { 'GNOME' } else { 'Xfce' }
        $debianImages.Add((New-ImageEntry -Id ($file -replace '\.iso$','') -Name "Debian Live $version $desktop" -Version $version -Architecture "amd64" -Url "https://cdimage.debian.org/debian-cd/current-live/amd64/iso-hybrid/$file" -Sha256 $debianMap[$file] -Notes "Checksum from Debian current-live amd64 iso-hybrid SHA256SUMS."))
    }

    if ($debianImages.Count -gt 0) {
        $operatingSystemJsonParts.Add((ConvertTo-OsJson -Id "debian" -Name "Debian Live" -Homepage "https://www.debian.org/CD/live/" -Images @($debianImages | Select-Object -First $MaxImagesPerOs)))
    }
}

Try-AddDistro -Label "Arch Linux" -Fetch {
    $archChecksums = Invoke-WebRequest -Uri "https://geo.mirror.pkgbuild.com/iso/latest/sha256sums.txt" -UseBasicParsing
    $archMap = Get-ChecksumMap -Content $archChecksums.Content
    $archImages = New-Object System.Collections.Generic.List[object]
    if ($archMap.ContainsKey("archlinux-x86_64.iso")) {
        $archImages.Add((New-ImageEntry -Id "archlinux-latest-x86_64" -Name "Arch Linux Latest" -Version "latest" -Architecture "x86_64" -Url "https://geo.mirror.pkgbuild.com/iso/latest/archlinux-x86_64.iso" -Sha256 $archMap["archlinux-x86_64.iso"] -Notes "Checksum from Arch Linux latest sha256sums.txt."))
    }
    if ($archImages.Count -gt 0) {
        $operatingSystemJsonParts.Add((ConvertTo-OsJson -Id "archlinux" -Name "Arch Linux" -Homepage "https://archlinux.org/download/" -Images @($archImages | Select-Object -First $MaxImagesPerOs)))
    }
}

if ($operatingSystemJsonParts.Count -eq 0) {
    throw "Catalog generation produced no operating systems."
}

$catalogJson = '{"schemaVersion":"1.0","operatingSystems":[' + ($operatingSystemJsonParts -join ",") + "]}"
$outputDirectory = Split-Path -Parent $OutputPath
if (-not (Test-Path $outputDirectory)) {
    New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
}

$resolvedOutput = [System.IO.Path]::GetFullPath($OutputPath)
[System.IO.File]::WriteAllText($resolvedOutput, $catalogJson)
Write-Host "Catalog written to $resolvedOutput"
