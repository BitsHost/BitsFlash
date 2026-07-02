# Download BitsFlash

BitsFlash installers and portable builds are **not stored inside the Git repository**.

They are published as release assets on GitHub:

https://github.com/BitsHost/BitsFlash/releases

## Recommended downloads

| File | Use when |
| --- | --- |
| `BitsFlash-Setup-0.2.0-beta.exe` | You want a normal Windows installer |
| `BitsFlash-portable-win-x64.zip` | You want a portable app without installing |

## After download

### Installer

1. Run `BitsFlash-Setup-0.2.0-beta.exe`.
2. Install to the default location.
3. Launch `BitsFlash` from the Start Menu.
4. Run as administrator before writing to a USB drive.

### Portable zip

1. Unzip the archive to a folder such as `C:\Tools\BitsFlash\`.
2. Run `BitsFlash.exe`.
3. Run as administrator before writing to a USB drive.

## Why binaries are not in Git

- Keeps the repository small and fast to clone.
- Avoids storing large `.exe` and runtime files in source history.
- Makes GitHub Releases the single trusted download location.
- Lets each release attach checksums, release notes, and version tags cleanly.

## Build locally

If you want to build the app yourself instead of downloading a release:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

Local build outputs are written to:

```text
artifacts/release/
```

That folder is intentionally ignored by Git.
