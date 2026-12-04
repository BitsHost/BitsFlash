# BitsFlash

### Verified Linux USB creator for Windows

**BitsFlash** helps you download official Linux ISOs, verify SHA256 checksums, and create a bootable USB stick — simply, safely, and openly.

Built for people who want a clean Linux installer USB without Rufus complexity or Ventoy-style multi-boot blobs.

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-lightgrey)](#download)
[![Status](https://img.shields.io/badge/status-public%20beta-orange)](https://github.com/BitsHost/BitsFlash/releases)
[![Catalog](https://img.shields.io/badge/catalog-Ubuntu%20%7C%20Debian%20%7C%20Fedora%20%7C%20Mint%20%7C%20Arch-0F172A)](catalog/os-catalog.json)

---

## In a hurry?

1. Open **[Releases](https://github.com/BitsHost/BitsFlash/releases)**
2. Download one of these:
   - **`BitsFlash-Setup-*.exe`** → normal installer
   - **`BitsFlash-portable-win-x64.zip`** → unzip and run
3. Run **`BitsFlash.exe` as Administrator**
4. Choose Linux ISO → **Get / Verify ISO** → select USB → **Write USB** → type **`ERASE`**

That’s it.

> First public stable release is coming after more testing. Current builds may be marked **beta / pre-release**.

---

## Download

**Installers are not stored in this Git repo.**  
Always download from GitHub Releases:

👉 **[Download BitsFlash](https://github.com/BitsHost/BitsFlash/releases)**

| File | Choose this if… |
| --- | --- |
| `BitsFlash-Setup-*.exe` | You want a normal Windows install |
| `BitsFlash-portable-win-x64.zip` | You want a portable folder, no setup |

More detail: [docs/DOWNLOAD.md](docs/DOWNLOAD.md)

---

## What BitsFlash does

| Step | What happens |
| --- | --- |
| 1 | Pick Ubuntu, Debian, Fedora, Linux Mint, or Arch |
| 2 | Download the official ISO (or reuse a verified local cache) |
| 3 | Verify SHA256 before writing |
| 4 | Select a removable USB drive |
| 5 | Confirm by typing `ERASE` |
| 6 | Write + verify the USB image |

### Why people use it

- **Verified downloads** from official distro URLs
- **SHA256 checks** before flashing
- **Safer USB writes** with admin guard + typed confirmation
- **No multi-boot blob layer** — writes the ISO directly
- **Open source** — catalog, code, and release process are inspectable
- **Auto-updated catalog** via GitHub Actions + in-app **Refresh Catalog**

BitsFlash is a Linux-first tool. It is intentionally simpler than Rufus for hybrid Linux ISOs.

---

## Supported Linux catalogs

Current catalog includes:

- Ubuntu Desktop / Server
- Debian Live
- Fedora Workstation
- Linux Mint
- Arch Linux

Live catalog file: [`catalog/os-catalog.json`](catalog/os-catalog.json)

Click **Refresh Catalog** in the app to pull the latest published catalog from GitHub.

---

## Quick start

1. Download from [Releases](https://github.com/BitsHost/BitsFlash/releases)
2. Install or unzip
3. Right-click `BitsFlash.exe` → **Run as administrator**
4. Choose an OS image
5. Click **Get / Verify ISO**
6. Select your USB stick
7. Click **Write USB** and type `ERASE`
8. Boot the PC from USB and install Linux

### Safety checklist

- Confirm USB **model**, **size**, and **drive letters**
- Use a disposable stick for first tests
- BitsFlash writes to `\\.\PhysicalDriveN` (full disk erase)

Logs are saved under:

```text
%LocalAppData%\BitsFlash\logs
```

ISO cache:

```text
%LocalAppData%\BitsFlash\downloads
```

---

## Project structure

```text
BitsFlash/
├── assets/                 App icon
├── catalog/                Built-in Linux ISO catalog
├── docs/                   Download / build docs
├── installer/              Inno Setup script
├── scripts/                Catalog + release scripts
├── src/
│   ├── BitsFlash.App/      WPF desktop UI
│   ├── BitsFlash.Core/     Catalog, download, hashing, logs
│   └── BitsFlash.Windows/  USB scan + raw write
└── tests/                  Unit tests
```

---

## Build from source

Requirements:

- Windows 10/11 x64
- .NET SDK 8
- Optional: Inno Setup 6

```powershell
dotnet build
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

Output goes to `artifacts/release/` (gitignored).

More: [docs/BUILD.md](docs/BUILD.md)

---

## Catalog updates

You do **not** need to hand-edit `os-catalog.json` every week.

Flow:

1. GitHub Action runs `scripts/update-catalog.ps1`
2. Opens a PR with refreshed official checksums
3. After merge, app **Refresh Catalog** downloads the updated JSON

Remote catalog:

```text
https://raw.githubusercontent.com/BitsHost/BitsFlash/master/catalog/os-catalog.json
```

---

## FAQ

### Where is the `.exe`?
On **[GitHub Releases](https://github.com/BitsHost/BitsFlash/releases)** — not in the source tree.

### Is this a Rufus / Ventoy clone?
No. BitsFlash focuses on **verified Linux ISO download + direct USB write**.  
It is not a multi-ISO boot menu tool.

### Does Refresh Catalog find new distro versions automatically?
Refresh pulls the published GitHub catalog.  
New versions get into that catalog through the weekly automation / PR flow.

### Windows ISO support?
Not yet. Linux hybrid ISOs first.

### Write fails with `Win32 21` / “device is not ready”?
Some older or budget USB sticks are unstable on **USB 3.x (xHCI)** ports — flash and boot can both fail even when the stick works on **USB 2.0**.

Try:
1. Plug the stick into a **USB 2.0** port (often black, not blue/Type-C)
2. Run BitsFlash again as Administrator
3. Boot the target PC from the same USB 2.0 port

If it still fails on USB 2.0 with verify errors or impossible write speeds, replace the stick (or test it with H2testw/F3).

---

## Roadmap

- Release asset checksums
- More distros / recovery images
- UI polish and screenshots
- Optional Windows ISO support later

---

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT — [LICENSE](LICENSE)

## Author

Built by [BitsHost](https://github.com/BitsHost)
