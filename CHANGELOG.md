# Changelog

All notable changes to BitsFlash are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- SEO-focused README with “In a hurry?” download path and clearer product positioning.
- Clear download instructions pointing to GitHub Releases instead of storing binaries in Git.
- GitHub Action to refresh `catalog/os-catalog.json` weekly from official checksum sources.
- Hardened catalog generator so PowerShell no longer collapses image arrays into objects.
- Remote catalog refresh now prefers a successful GitHub fetch and cache-busts raw URLs.

### Changed
- USB writer engine `raw-hardened-20261204`: unbuffered raw I/O, GUID volume locks, `IOCTL_DISK_GET_LENGTH_INFO`, partition-table clear, sector-aligned transfers, generic media-failure messages, background write so the UI stays responsive.
- ISO downloads write to a `.part` file and rename only after completion.
- Bundled `os-catalog.json` is copied on publish (`CopyToPublishDirectory`).

### Fixed
- Catalog refresh JSON deserialize error (`images` must be arrays, not objects).
- Fedora catalog generation now tracks the latest Workstation release dynamically.
- Early canary verify after first 8 MiB + lock `HarddiskNPartitionM`; clear errors when USB reports impossible write speed (often fake-capacity / dead media).
- Duplicate “Write engine” session-log line at startup.

## [0.2.0-beta] - 2026-06-30

### Added
- App identity: `BitsFlash.exe`, icon, version `0.2.0-beta`.
- Write safety dialog requiring the user to type `ERASE`.
- Session logs under `%LocalAppData%\BitsFlash\logs`.
- Catalog automation script: `scripts/update-catalog.ps1`.
- Inno Setup installer script and release build script.
- Polished WPF UI with catalog status card and accent styling.
- Remote catalog refresh with local cache.
- Download cache reuse after restart as administrator.

### Fixed
- Raw USB write handle mode for synchronous Windows physical drive access.
- Post-write verification and volume lock/dismount before writing.

## [0.1.0-beta] - 2026-06-30

### Added
- Initial public beta of BitsFlash.
- Built-in Linux ISO catalog for Ubuntu, Linux Mint, Fedora, Debian Live, and Arch Linux.
- Official ISO download with SHA256 verification.
- Removable USB drive detection on Windows.
- Administrator guard before destructive USB writes.
- Raw image write to `\\.\PhysicalDriveN` with post-write byte verification.
- Portable Windows x64 release package.

[Unreleased]: https://github.com/BitsHost/BitsFlash/compare/v0.2.0-beta...HEAD
[0.2.0-beta]: https://github.com/BitsHost/BitsFlash/compare/v0.1.0-beta...v0.2.0-beta
[0.1.0-beta]: https://github.com/BitsHost/BitsFlash/releases/tag/v0.1.0-beta
