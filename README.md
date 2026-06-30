# BitsFlash

BitsFlash is a Windows-first MVP for downloading verified Linux hybrid ISOs and writing them to a selected removable USB drive.

## MVP Scope

- Built-in Linux ISO catalog.
- Download selected ISO from the official release URL.
- Verify SHA256 before writing.
- Detect removable USB drive candidates on Windows.
- Require explicit destructive confirmation.
- Write the ISO byte-for-byte to the selected physical drive.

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
