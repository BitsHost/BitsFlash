# BitsFlash

**BitsFlash** is a free, open-source Windows app for creating verified bootable Linux USB drives. Download official Ubuntu, Debian, Fedora, Linux Mint, or Arch ISO images, verify SHA256 checksums, and flash them to a USB stick with a simple, auditable workflow.

Looking for a cleaner alternative to Rufus or Ventoy for Linux installers? BitsFlash focuses on verified downloads, transparent behavior, and safe USB writing.

[![Release](https://img.shields.io/github/v/release/BitsHost/BitsFlash?label=release)](https://github.com/BitsHost/BitsFlash/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%20x64-lightgrey)](#download)
[![.NET](https://img.shields.io/badge/.NET-8-purple)](#build-from-source)

## Download

**The `.exe` is not stored in this repository.**

Download the latest Windows build from GitHub Releases:

👉 **[Download BitsFlash](https://github.com/BitsHost/BitsFlash/releases/latest)**

Recommended files:

| File | Best for |
| --- | --- |
| `BitsFlash-Setup-0.2.0-beta.exe` | Normal install via setup wizard |
| `BitsFlash-portable-win-x64.zip` | Portable use without installing |

More details: [docs/DOWNLOAD.md](docs/DOWNLOAD.md)

## Why BitsFlash

- **Verified ISOs** — downloads from official release URLs and checks SHA256 before writing
- **Simple Linux-first workflow** — choose OS, verify ISO, select USB, write
- **Safer writes** — admin check, type `ERASE` confirmation, volume lock/dismount, post-write verification
- **Download cache** — restart as admin without re-downloading the same ISO
- **Session logs** — local logs saved under `%LocalAppData%\BitsFlash\logs`
- **Open source** — inspect the code, catalog, and release process

BitsFlash is intentionally simpler than Rufus for Linux hybrid ISOs. It does not try to be a universal multi-boot bootloader with hidden blobs.

## Supported Linux images

Current catalog includes:

- Ubuntu Desktop and Server
- Linux Mint
- Fedora Workstation
- Debian Live
- Arch Linux

Catalog source: [`catalog/os-catalog.json`](catalog/os-catalog.json)

## Quick start

1. Download the latest release.
2. Run `BitsFlash.exe` as **Administrator** if you plan to write a USB drive.
3. Choose a Linux ISO and click **Get / Verify ISO**.
4. Select your USB drive.
5. Click **Write USB**.
6. Type `ERASE` to confirm.
7. Boot from the USB and install Linux.

## Safety notes

BitsFlash writes directly to `\\.\PhysicalDriveN`, not just a drive letter.

Always verify:

- USB model
- capacity
- drive letters shown in the app

Use a disposable USB stick for testing.

## Project structure

```text
BitsFlash/
├── assets/                 App icon
├── catalog/                Built-in Linux ISO catalog
├── docs/                   Download and build docs
├── installer/              Inno Setup installer script
├── scripts/                Catalog update and release scripts
├── src/
│   ├── BitsFlash.App/      WPF desktop app
│   ├── BitsFlash.Core/     Catalog, download, hash, logging
│   └── BitsFlash.Windows/  USB scan and raw write logic
└── tests/                  Unit tests
```

## Build from source

Requirements:

- Windows 10/11 x64
- .NET SDK 8
- Optional: Inno Setup 6

```powershell
dotnet build
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

Local build outputs go to `artifacts/release/` and are **not committed to Git**.

More details: [docs/BUILD.md](docs/BUILD.md)

## Catalog updates

You should **not** need to hand-edit `catalog/os-catalog.json` every time a distro releases.

BitsFlash uses this model:

1. GitHub Action runs `scripts/update-catalog.ps1` weekly
2. It opens a PR with the refreshed catalog
3. After merge, app **Refresh Catalog** pulls the updated remote JSON

Manual local regeneration:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\update-catalog.ps1
```

Remote catalog URL used by the app:

```text
https://raw.githubusercontent.com/BitsHost/BitsFlash/master/catalog/os-catalog.json
```

## Should the `.exe` be in Git?

**No.** That is intentional.

Binaries belong on **GitHub Releases**, not in the source repository.

Why:

- keeps the repo lightweight
- avoids bloating Git history with large `.exe` files
- gives users one trusted download page
- makes versioned release assets easier to manage

Source code lives in Git. Installers live in Releases.

## Roadmap

- More distro coverage via automated catalog updates
- Stronger release signing and checksum publishing
- Public screenshots and website landing page
- Windows installer polish
- Optional Windows ISO support later

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT — see [LICENSE](LICENSE).

## Author

Built by [BitsHost](https://github.com/BitsHost).
