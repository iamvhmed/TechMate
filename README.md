<div align="center">

<img src="CleanerMate/Assets/cleanermate.png" alt="Cleaner Mate Icon" width="108" />

# Cleaner Mate

**A featherlight, open-source Windows 11 RAM optimizer & safe `C:` cleaner featuring a free-standing running taskbar companion — zero ads, zero telemetry, `< 40 MB` footprint.**

[![Latest Release](https://img.shields.io/github/v/release/iamvhmed/CleanerMate?label=Release%20v2.3.0&style=for-the-badge&color=3B82F6)](https://github.com/iamvhmed/CleanerMate/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%7C%2011%20(x64)-2563EB?style=for-the-badge)](https://github.com/iamvhmed/CleanerMate/releases/latest)
[![.NET 8](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=for-the-badge)](CleanerMate/CleanerMate.csproj)
[![Zero Telemetry](https://img.shields.io/badge/Privacy-Zero%20Telemetry-10B981?style=for-the-badge)](#security-smartscreen--virustotal-verification)
[![License: MIT](https://img.shields.io/badge/License-MIT-0F172A?style=for-the-badge)](LICENSE)

<br />

<img src="docs/media/cleaner-mate-demo.gif" alt="Cleaner Mate v2.3.0 Live Demo & Taskbar Runner" width="840" />

</div>

---

## Download Cleaner Mate `v2.3.0` (Windows 10 / 11 64-bit)

Download from [**GitHub Releases (`releases/latest`)**](https://github.com/iamvhmed/CleanerMate/releases/latest):

| Edition | Download | Size | Requirements | Best For |
| --- | --- | :---: | --- | --- |
| **Official Installer** *(Recommended)* | [**`CleanerMate-v2.3.0-Setup.exe`**](https://github.com/iamvhmed/CleanerMate/releases/download/v2.3.0/CleanerMate-v2.3.0-Setup.exe) | ~65.0 MB | **None** | 1-click setup, Start Menu shortcut, silent Admin startup & 100% clean uninstaller |
| **Standalone Portable** | [**`CleanerMate-v2.3.0-win-x64-standalone.zip`**](https://github.com/iamvhmed/CleanerMate/releases/download/v2.3.0/CleanerMate-v2.3.0-win-x64-standalone.zip) | ~63.6 MB | **None** | Extract and run anywhere with zero .NET prerequisites |
| **Lite Portable** | [**`CleanerMate-v2.3.0-win-x64-lite.zip`**](https://github.com/iamvhmed/CleanerMate/releases/download/v2.3.0/CleanerMate-v2.3.0-win-x64-lite.zip) | ~0.71 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | Ultra-tiny download when .NET 8 Desktop Runtime is already installed |

---

## Smart Dark & Light Mode (`EN` + `AR`)

| Smart Dark (`EN`) | Light Mode (`AR` — Natural Egyptian Arabic) |
| :---: | :---: |
| <img src="docs/media/screenshot-dark.png" alt="Cleaner Mate Smart Dark Mode English" width="440" /> | <img src="docs/media/screenshot-light-ar.png" alt="Cleaner Mate Light Mode Egyptian Arabic" width="440" /> |

---

## Why Cleaner Mate?

| Feature / Guarantee | **Cleaner Mate** | CCleaner | Wise Care 365 | MS PC Manager |
| --- | :---: | :---: | :---: | :---: |
| Zero Ads, Popups & Paid Upsells | **✓ Yes** | ✗ No | ✗ No | ✓ Yes |
| Zero Telemetry & Background Tracking | **✓ Yes** | ✗ No | ✗ No | ✗ No |
| 100% Open-Source Code | **✓ Yes** | ✗ No | ✗ No | ✗ No |
| Featherlight Footprint (`< 40 MB` RAM, `< 0.2%` CPU) | **✓ Yes** | ✗ No | ✗ No | ✗ No |
| SSD-Safe Cooldowns & `ReTrim` Only (Never Defrags SSDs) | **✓ Yes** | ✗ No | ✗ No | ✓ Yes |
| Always Protects `Downloads` & `Recycle Bin` | **✓ Yes** | ✗ No | ✗ No | ✗ No |
| Egyptian Arabic (`AR`) + English (`EN`) Fluent UI | **✓ Yes** | ✗ No | ✗ No | ✗ No |

---

## Core Highlights

- **Free-Standing Taskbar Runner (`0` GDI Handle Growth):** Drag Cleaner Mate onto your visible Windows 11 taskbar to watch him run directly on transparent glass (no circle backdrop, thin white sticker contour on dark taskbars, pure monochrome cutout on light taskbars) at a pace driven by live RAM & CPU load (`120 ms` healthy run · `240 ms` moderate jog · `440 ms` heavy shuffle).
- **Non-Disruptive Native RAM Optimization:** Trims background working sets via Win32 `EmptyWorkingSet` and optionally purges the Windows Standby List via `NtSetSystemInformation` while **automatically excluding your active foreground window** so active apps or games never stutter.
- **Desktop-Pinned Floating Capsule (`104 × 30 px`):** Sleek frosted pill anchored strictly to the Windows desktop layer (never floats over active apps) with live RAM `%` and 1-click cleanup.
- **Safe `C:` Cleanup & 30-Day Monthly Scheduler:** Cleans stale User/Windows Temp (`> 24h`), Windows Update download cache, Delivery Optimization cache, WER/CrashDumps/old CBS logs, GPU Shader & thumbnail caches, and optional `DISM /StartComponentCleanup` + **SSD-only `ReTrim`** — while strictly forbidding access to `Downloads`, `Recycle Bin`, browser logins/cookies, personal folders, and NTFS `ReparsePoint` symlinks/junctions.
- **Large Unused Apps Analyzer:** Deduplicated Win32 Registry + MSIX scanner combining bounded directory size measurement with read-only Windows Prefetch, BAM, and UserAssist execution telemetry.
- **Production Reliability (`v2.3.0`):**
  - **Single-Instance Guard & IPC Activation:** Named `Mutex` + `NamedPipeServerStream` ensures zero duplicate tray processes and brings the running window smoothly to the foreground on relaunch.
  - **Permanent Silent Admin Startup:** Registers `\CleanerMate AutoStart` (`RunLevel = HighestAvailable`, battery-friendly) so Cleaner Mate starts elevated on Windows logon with zero UAC popups.
  - **Built-in Update Checker & Sanitized Crash Logs:** 1-click GitHub Releases version check and local `crash.log` rotation (`1 MB` cap) that automatically redacts `%USERPROFILE%` and Windows usernames before writing to disk.

---

## Security, SmartScreen & VirusTotal Verification

Every official release binary is built directly from this open-source repository and verified via `SHA-256` checksums.

### VirusTotal Direct Hash Verification
- **`CleanerMate-v2.3.0-Setup.exe` (Official Installer):**
  [View on VirusTotal](https://www.virustotal.com/gui/file/0e382ed3c1876273d186a0313b10eee9941d4f166fedb35598e96c616e6c3be2)
- **`CleanerMate.exe` (Standalone `win-x64` Binary inside Setup & Standalone Zip):**
  [View on VirusTotal](https://www.virustotal.com/gui/file/f999e146617bd91dbfeb28bc5d6c8576f1822b3854be7ca49225f95333132927)
- **`CleanerMate.exe` (Lite `win-x64` Binary inside Lite Zip):**
  [View on VirusTotal](https://www.virustotal.com/gui/file/9ede7ea7af4c30bfbd30852407f0d8b5eb41ff000d007cb9e69428aee1af05b0)

### `SHA-256` Checksums ([`SHA256SUMS.txt`](https://github.com/iamvhmed/CleanerMate/releases/download/v2.3.0/SHA256SUMS.txt))
```text
0e382ed3c1876273d186a0313b10eee9941d4f166fedb35598e96c616e6c3be2  CleanerMate-v2.3.0-Setup.exe
d2def234ec85ebbb4566d24fa20af4dcd8a3fa6d38209b486c5c841e4c2576fc  CleanerMate-v2.3.0-win-x64-standalone.zip
201f42d6d80829f655a48fb37e04aae8d2208d22d91410de7884873f3424eaa9  CleanerMate-v2.3.0-win-x64-lite.zip
```

Verify any downloaded file in Windows PowerShell:
```powershell
Get-FileHash .\CleanerMate-v2.3.0-Setup.exe -Algorithm SHA256
```

> **Note on Windows SmartScreen:**
> Cleaner Mate is an independent open-source utility distributed for free without a commercial paid Authenticode certificate (`~$400/yr`). Because of that, Windows SmartScreen may show an *"Windows protected your PC / Unrecognized app"* notice on first launch before reputation builds. You can verify the `SHA-256` hash above, click **More info → Run anyway**, or audit and compile the entire project yourself from source in seconds.

---

## Tech Stack & Build from Source

- **Framework & UI:** C# 12, .NET 8 (`net8.0-windows`), WPF (`FluentStyles.xaml` custom control templates), Windows Forms `NotifyIcon`, Inno Setup 6 (`installer/CleanerMate.iss`)
- **Win32 / NT Native Interop:** `psapi.dll` (`EmptyWorkingSet`), `ntdll.dll` (`NtSetSystemInformation`), `kernel32.dll` (`GlobalMemoryStatusEx`, `GetSystemTimes`, `DeviceIoControl` SSD TRIM & seek-penalty queries), `user32.dll`, `dwmapi.dll`

```powershell
git clone https://github.com/iamvhmed/CleanerMate.git
cd CleanerMate

# 1. Build Release (0 warnings, 0 errors)
dotnet build CleanerMate.sln -c Release

# 2. Run automated xUnit verification suite
dotnet test CleanerMate.sln -c Release

# 3. Publish standalone single-file executable
dotnet publish CleanerMate/CleanerMate.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ./publish
```

---

## Author & Links

Handcrafted by **Ahmed Farahat**
- **GitHub:** [github.com/iamvhmed](https://github.com/iamvhmed)
- **Portfolio:** [ahmedayman.me](https://ahmedayman.me)
- **Issues & Feedback:** [github.com/iamvhmed/CleanerMate/issues](https://github.com/iamvhmed/CleanerMate/issues)

Licensed under the [MIT License](LICENSE).
