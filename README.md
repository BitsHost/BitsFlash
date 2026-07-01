# BitsFlash

BitsFlash is a Windows-first MVP for downloading verified Linux hybrid ISOs and writing them to a selected removable USB drive.

## MVP Scope

- Built-in Linux ISO catalog with repo-side update script.
- Startup catalog refresh from the BitsFlash remote catalog, cached under the user's local app data.
- Download selected ISO from the official release URL, or reuse a previously downloaded local copy.
- Verify SHA256 before writing.
- Detect removable USB drive candidates on Windows.
- Require typing `ERASE` before destructive USB writes.
- Lock/dismount mounted USB volumes, write the ISO byte-for-byte, then verify the written bytes.
- Persist session logs under `%LocalAppData%\\BitsFlash\\logs`.

## Release Build

Publish a portable zip and optionally build the Inno Setup installer:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

Update the catalog from official checksum sources:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\update-catalog.ps1
```

## Test A Portable Build

Create a self-contained Windows x64 test package:

```powershell
& "C:\Program Files\dotnet\dotnet.exe" publish "src\BitsFlash.App\BitsFlash.App.csproj" -c Release -r win-x64 --self-contained true -p:UseAppHost=true -o "artifacts\release\BitsFlash-portable-win-x64"
Compress-Archive -Path "artifacts\release\BitsFlash-portable-win-x64\*" -DestinationPath "artifacts\release\BitsFlash-portable-win-x64.zip" -Force
```

Unzip the package on a test machine and run `BitsFlash.App.exe` as administrator when writing USB drives.

## Download Cache

Downloaded ISOs are stored in:

```text
%LocalAppData%\BitsFlash\downloads
```

If the app is restarted as administrator after a non-admin download, click `Get / Verify ISO` again. BitsFlash will detect the cached ISO, verify its SHA256, and reuse it without downloading again. If verification fails, the cached file is deleted.

## Catalog Refresh

The app ships with `catalog/os-catalog.json`, then checks the remote catalog at startup:

```text
https://raw.githubusercontent.com/BitsHost/BitsFlash/master/catalog/os-catalog.json
```

If the remote catalog is valid and has at least as many image entries as the local catalog, BitsFlash caches it in `%LocalAppData%\BitsFlash\catalog\os-catalog.json`.

The next step is a repo-side catalog generator that scans official distro release/checksum pages and keeps the latest one or two safe ISO entries per OS.

## Build

Install the .NET 8 SDK, then run:

```powershell
dotnet build
```

If Cursor has not refreshed PATH after installing .NET, use:

```powershell
& "C:\Program Files\dotnet\dotnet.exe" build
```

## Safety Notes

BitsFlash writes to `\\.\PhysicalDriveN`, not a drive letter. Always verify the model, size, and drive letters shown in the confirmation dialog before continuing.
