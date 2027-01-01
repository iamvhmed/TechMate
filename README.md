# Cleaner Mate

[![Latest Release](https://img.shields.io/github/v/release/iamvhmed/CleanerMate?label=Download%20v2.2.1&style=for-the-badge&color=3B82F6)](https://github.com/iamvhmed/CleanerMate/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%7C%2011%20(x64)-2563EB?style=for-the-badge)](https://github.com/iamvhmed/CleanerMate/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-0F172A?style=for-the-badge)](LICENSE)

<p align="center">
  <img src="CleanerMate/Assets/cleanermate.png" alt="Cleaner Mate Icon" width="124" />
</p>

**Cleaner Mate** is a lightweight, open-source Windows 11 RAM optimizer, safe `C:` drive cleaner, and heavy unused application analyzer built natively in C# and .NET 8 WPF by **Ahmed Farahat**.

Designed as a fast, zero-bloat alternative to traditional PC suites, Cleaner Mate runs quietly in the background (`< 40 MB` RAM, `< 0.2%` idle CPU) with zero ads, zero telemetry, SSD-preserving defaults, and strict protection for your personal files.

---

## Download Cleaner Mate `v2.2.1` (Windows 10/11 64-bit)

Grab the latest ready-to-run package from [**GitHub Releases (`releases/latest`)**](https://github.com/iamvhmed/CleanerMate/releases/latest):

| Package | Download Size | Prerequisites | Best For |
| --- | --- | --- | --- |
| **`CleanerMate-v2.2.1-win-x64-standalone.zip`** *(Recommended)* | ~63.8 MB | **None** (100% self-contained) | Instant setup on any Windows 10/11 64-bit PC |
| **`CleanerMate-v2.2.1-win-x64-lite.zip`** | ~0.9 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | Smallest download when .NET 8 Desktop Runtime is already installed |

> **Windows SmartScreen & Checksum Verification:**
> Cleaner Mate is an independent open-source project distributed without a paid commercial Authenticode certificate, so Windows SmartScreen may display an *"Unrecognized app"* prompt on first launch. Click **More info → Run anyway**, verify your download against `SHA256SUMS.txt` (`Get-FileHash <file.zip> -Algorithm SHA256`), or build directly from source below.

---

## What Makes Cleaner Mate Different

### 1. Minimal Wrench App Icon, Single Dynamic Header Head & Free-Standing Tray Runner
- **Single Dynamic Header Head & Ultra-Short Status Pill:** One animated character head leads the header beside `Cleaner Mate`, paired with an inline 2–3 word clickable status pill (`System smooth` / `الجهاز مستقر`, `Clean RAM now` / `نضّف الرام الآن`, `Clean C: (X.XX GB)` / `نضّف الـ C: (X.XX GB)`) and a clean single-line RAM/CPU readout.
- **Free-Standing Running Character on the Windows 11 Taskbar:** Drag the icon out of the hidden-icons overflow onto your taskbar to watch Cleaner Mate run freely with **zero circular background**, tight-cropped maximum figure scale at native DPI (`>= 32×32`), automatic Windows dark/light taskbar detection (thin white outer sticker contour on dark taskbars, pure cutout on light taskbars), and load-driven speed:
  - **Healthy (`< 65%`):** Smooth, energetic running stride (`~120 ms`/frame)
  - **Moderate Load (`65%–79%`):** Slower tired jog (`~240 ms`/frame)
  - **Heavy Load (`>= 80%`):** Exhausted slow shuffle (`~440 ms`/frame)
  - Pre-rendered into a fixed 12-icon `HICON` pool at startup (**0 GDI handle growth**).

### 2. Streamlined Appearance & Windows 11 Fluent Craft
- **Smart Dark & Light Mode:** Comfortable dark charcoal/slate (`#14171E` background, `#1C2029` cards, `#262C38` elevated controls) or crisp Light Mode (`#F5F7FA` / `#FFFFFF`), plus a single **Accent Color** button with 6 curated accents (Modern Blue `#3B82F6` default, Cyan, Emerald, Violet, Amber, Monochrome).
- **Desktop-Pinned Floating Capsule (`104 × 30 px`):** Frosted pill pinned strictly to the Windows desktop layer (never floats over active apps) with live RAM `%` and 1-click cleanup.
- **Bilingual (`AR | EN`):** Instant runtime switching between English and respectful everyday Egyptian Arabic while keeping all numbers, sizes, percentages, and `YYYY-MM-DD` dates in crisp Western digits.

### 3. Safe Native Optimization Engine
- **Non-Disruptive RAM Optimization:** Uses Win32 `EmptyWorkingSet` and optional `NtSetSystemInformation` Standby List purging while **automatically excluding your active foreground window** and critical Windows processes so active work or games never stutter.
- **Safe `C:` Cleanup & 30-Day Monthly Auto-Clean:** Scans and cleans User/Windows Temp (>24h), Windows Update download cache, Delivery Optimization cache, WER/CrashDumps/old CBS logs, GPU Shader & Explorer thumbnail caches, and optional `DISM /StartComponentCleanup` + **SSD-only `ReTrim`** (never defragments SSDs).
- **Strict File Safety Boundaries:** Hard-coded path and NTFS `ReparsePoint` guards ensure **`Downloads`**, **`Recycle Bin`**, browser logins/cookies/sessions, and personal folders are **never** touched.
- **Large Unused Apps Analyzer:** Deduplicated Win32 Registry + MSIX scanner combining bounded folder size measurement with read-only Windows Prefetch, BAM, and UserAssist execution timestamps.
- **Permanent Silent Admin Startup:** Registers `\CleanerMate AutoStart` in Windows Task Scheduler (`ONLOGON`, `RunLevel = HighestAvailable`, battery-friendly) so Cleaner Mate starts elevated at login without UAC prompts.

---

## Cleaner Mate vs. Traditional PC Utilities

| Feature / Guarantee | **Cleaner Mate** | CCleaner | Wise Care 365 | MS PC Manager |
| --- | :---: | :---: | :---: | :---: |
| Zero Ads, Popups & Paid Upsells | **Yes** | No | No | Yes |
| Zero Telemetry & Background Tracking | **Yes** | No | No | No |
| 100% Open-Source Code | **Yes** | No | No | No |
| Featherlight Footprint (`< 40 MB` RAM) | **Yes** | No | No | No |
| SSD-Safe Cooldowns & `ReTrim` Only | **Yes** | No | No | Yes |
| Always Protects `Downloads` & `Recycle Bin` | **Yes** | No | No | No |
| Egyptian Arabic + English Fluent UI | **Yes** | No | No | No |

---

## Tech Stack & Project Structure

- **Runtime & UI:** C# 12, .NET 8 (`net8.0-windows`), WPF (`FluentStyles.xaml` custom templates), Windows Forms `NotifyIcon`
- **Native Interop:** `psapi.dll` (`EmptyWorkingSet`), `ntdll.dll` (`NtSetSystemInformation`), `kernel32.dll` (`GlobalMemoryStatusEx`, `GetSystemTimes`, `DeviceIoControl` storage TRIM/seek-penalty descriptors), `user32.dll`, `dwmapi.dll`

```text
CleanerMate.sln
├── CleanerMate/
│   ├── Assets/          # Circular cleanermate.ico/.png + Mascot/ transparent PNG frames
│   ├── Core/            # NativeMethods, MemoryCleaner, DeepDiskCleaner, DriveMediaDetector,
│   │                    # UnusedAppsScanner, PrivilegeManager, StartupManager
│   ├── Services/        # MonitorService, SettingsService, ThemeService, LocalizationService,
│   │                    # MonthlyCleanScheduler, LogService
│   ├── Styles/          # FluentStyles.xaml (Smart Dark/Light, custom ComboBox & controls)
│   └── UI/              # SettingsWindow, HeaderMascotAdvisor, MascotAdvisorLogic,
│                        # FloatingCapsuleWindow, TrayIconManager, TrayIconFrameCache
└── CleanerMate.Tests/   # xUnit automated verification suite (assets, GDI, safety, STA UI)
```

## Build & Run from Source

### Prerequisites
- Windows 10 or Windows 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)

```powershell
git clone https://github.com/iamvhmed/CleanerMate.git
cd CleanerMate

# Build Release (0 warnings, 0 errors)
dotnet build CleanerMate.sln -c Release

# Run automated verification suite
dotnet test CleanerMate.sln -c Release

# Publish standalone single-file executable
dotnet publish CleanerMate/CleanerMate.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ./publish
```

---

## Author & Links

Crafted by **Ahmed Farahat**
- **GitHub:** [github.com/iamvhmed](https://github.com/iamvhmed)
- **Portfolio:** [ahmedayman.me](https://ahmedayman.me)

Licensed under the [MIT License](LICENSE).
