# Build BitsFlash

## Requirements

- Windows 10/11 x64
- .NET SDK 8
- Optional: Inno Setup 6 for the Windows installer

## Quick build

```powershell
dotnet build
```

If `dotnet` is not on PATH:

```powershell
& "C:\Program Files\dotnet\dotnet.exe" build
```

## Release build

Creates a portable zip and, if Inno Setup is installed, a setup executable:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

## Output locations

After a release build:

```text
artifacts/release/BitsFlash-portable-win-x64/     # portable app folder
artifacts/release/BitsFlash-portable-win-x64.zip  # portable zip
artifacts/release/BitsFlash-Setup-0.2.0-beta.exe # installer (if Inno Setup is installed)
```

The main executable name is:

```text
BitsFlash.exe
```

## Update the ISO catalog

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\update-catalog.ps1
```

This regenerates `catalog/os-catalog.json` from official distro checksum sources.
