# TechMate

[![Latest Release](https://img.shields.io/github/v/release/iamvhmed/TechMate?label=Download&color=10B981)](https://github.com/iamvhmed/TechMate/releases/latest)
[![Platform](https://img.shields.io/badge/Platform-Windows%2011%20%2F%2010%20x64-0078D4)](https://github.com/iamvhmed/TechMate/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-38BDF8.svg)](LICENSE)

<p align="center">
  <img src="TechMate/Assets/techmate.png" alt="TechMate Emblem" width="108" />
  &nbsp;&nbsp;&nbsp;
  <img src="TechMate/Assets/techmate_mascot.png" alt="TechMate Mascot" height="140" />
</p>

**TechMate** is a lightweight, native Windows 11 system maintenance utility handcrafted in C# and .NET 8 (WPF). Paired with its friendly curly-haired engineer companion, TechMate safely trims unused background memory without interrupting active work, reclaims wasted `C:` drive cache and temporary storage without touching personal files, and surfaces large unused applications using real Windows execution telemetry.

---

## Download

Get the latest prebuilt Windows x64 binaries from the [**Official Releases Page**](https://github.com/iamvhmed/TechMate/releases/latest):

| Package | Best For | Prerequisites |
| :--- | :--- | :--- |
| **`TechMate-v2.1.0-win-x64-standalone.zip`** *(Recommended)* | Plug-and-play on any 64-bit Windows 10/11 PC | **None** (self-contained single executable) |
| **`TechMate-v2.1.0-win-x64-lite.zip`** | Smallest download size | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) |
| **`SHA256SUMS.txt`** | Verifying archive integrity before running | `Get-FileHash <zip> -Algorithm SHA256` |

### Quick Start
1. Download and extract **`TechMate-v2.1.0-win-x64-standalone.zip`** to a permanent folder (for example `%LOCALAPPDATA%\TechMate\App`).
2. Launch **`TechMate.exe`** (runs with Administrator privileges so standby memory purge, `DISM`, and SSD `ReTrim` work seamlessly).
3. Keep **Start Silently with Windows** enabled to register the `TechMate AutoStart` Task Scheduler task (`RunLevel = HighestAvailable`, battery-friendly) so TechMate starts silently as Admin on every boot with **zero UAC prompts**.

> **Windows SmartScreen Note:** TechMate is an independent open-source utility distributed without a paid code-signing certificate. On first launch, Windows Defender SmartScreen may show *"Windows protected your PC"*. Click **More info → Run anyway**, verify your download against `SHA256SUMS.txt`, or inspect the source code and build it locally with `dotnet build`.

---

## Meet TechMate

TechMate's curly-haired engineer companion lives cleanly inside the interface and reacts in real time to your PC's health across **5 live micro-animated states**:

- **Chill & Relaxed (`مأنتخ ورايق`):** Gently floating when RAM usage is healthy (`< 65%`).
- **Sweating / High RAM (`بينهج وعرقان`):** Wiping sweat with an urgent red pulse when memory climbs high (`>= 80%` or above threshold).
- **Tinkering with Wrench (`بيصلّح بمفتاح الربط`):** Active tinkering motion with golden sparkle bursts while scanning or cleaning RAM and `C:` caches.
- **Victory Dance (`بيرقص فرحان بالنضافة`):** Joyful celebration bounce with a floating `+X.XX GB Freed` badge after every successful cleanup.
- **Idle Sleep (`نايم ومريّح`):** Slow gentle breathing and floating `Z z z` cues while snoozing in the background.

---

## Key Features

- **Polished Windows 11 Fluent UI & 10-Color Live Theme System**
  - Clean 3-tab interface built with custom Windows 11 Fluent controls, clear typography hierarchy (`Segoe UI Variable`), and 3-tier buttons.
  - **10 Instant Live Themes** with WCAG-calibrated contrast: **Emerald Pulse**, **Ocean Blue**, **Royal Violet**, **Crimson Rose**, **Sunset Amber**, **Arctic Cyan**, **Volt Lime**, **Warm Coral**, **Graphite Mono**, and **Frost Light**.
  - Sync the Floating Desktop Capsule with the app theme or choose an independent capsule theme on the fly.

- **Instant Bilingual Interface (`EN` / `مصري`)**
  - Switch between **English** and natural **Egyptian Arabic (`ar-EG`)** instantly from the top header with full `RightToLeft` / `LeftToRight` adaptation while keeping technical terms, dates (`YYYY-MM-DD`), and numbers in crisp Western (`en-US`) format.

- **Safe Native RAM Optimization**
  - Trims idle background working sets via Win32 `EmptyWorkingSet` and optionally clears cached Windows Standby List pages via NT `NtSetSystemInformation`.
  - Automatically detects and protects the currently focused foreground window (`GetForegroundWindow`) and critical Windows system processes so games, editors, and calls never stutter.
  - SSD-friendly auto-clean schedules (**Smart Threshold + 15 min / 30 min Cooldown** or **30 min / 60 min Periodic**) that avoid unnecessary SSD pagefile writes.

- **Ultra-Compact Desktop Capsule (`104 × 30 px`) & Pulsing Tray Orb**
  - Frosted-glass pill pinned directly to the Windows 11 Desktop layer (`HWND_BOTTOM`) — stays visible on the desktop (including `Win + D`) and never floats over open applications.
  - Notification-area status orb pulses **Green (`#10B981`)** gently when chill, **Amber (`#F59E0B`)** faster when busy, and **Red (`#EF4444`)** urgently when RAM is high — backed by a pre-rendered 24-frame `HICON` pool guaranteeing **zero GDI handle growth** and `< 0.2%` CPU usage.

- **Deep Safe `C:` Cleanup & 30-Day Monthly Auto-Clean**
  - Previews exact reclaimable space across 6 safe categories before deleting:
    1. User & Windows Temp files (`%TEMP%`, `C:\Windows\Temp`, `> 24h` old)
    2. Windows Update download cache (`SoftwareDistribution\Download`)
    3. Delivery Optimization cache
    4. Windows Error Reporting (`WER`), crash dumps, and stale `CBS` logs (`> 7 days`)
    5. DirectX / GPU shader caches (`D3DSCache`, NVIDIA/AMD/Intel) & Explorer thumbnail cache
    6. Windows Component Store cleanup (`DISM /StartComponentCleanup`) + SSD `ReTrim`
  - **Hard Safety Guarantees:** Strictly protects `Downloads`, `Recycle Bin`, browser passwords/cookies/sessions, personal folders (`Documents`, `Desktop`, `Pictures`, `Videos`, `Music`), and skips all NTFS symlinks, junctions, and mount points (`FileAttributes.ReparsePoint`).
  - **SSD Hardware Guard:** Queries `IOCTL_STORAGE_QUERY_PROPERTY` and runs `ReTrim` exclusively on SSD/NVMe drives — never defragments solid-state drives.

- **Large Unused Applications Analyzer**
  - Scans 64-bit `HKLM`, 32-bit `WOW6432Node`, `HKCU` Uninstall keys, and MSIX packages with deduplication and strict root-folder guards.
  - Cross-references executables against read-only Windows `Prefetch`, `BAM`, and `UserAssist` timestamps without fabricating dates, with one-click **Open Folder** and official **Uninstall** buttons.

---

## Tech Stack

- **Runtime & UI:** C# 12, .NET 8 (`net8.0-windows`), WPF Fluent UI (`Styles/FluentStyles.xaml`, `ThemeService.cs`, `MascotAnimator.cs`, `MascotWidget.xaml`) + `System.Windows.Forms.NotifyIcon` (`PerMonitorV2` High-DPI)
- **Native Interop (`Core/NativeMethods.cs`):** `GlobalMemoryStatusEx`, `GetSystemTimes`, `GetLastInputInfo`, `OpenProcess`, `EmptyWorkingSet`, `NtSetSystemInformation`, `AdjustTokenPrivileges`, `DeviceIoControl` (`IOCTL_STORAGE_QUERY_PROPERTY`), `SetWindowLongPtr`, `WM_WINDOWPOSCHANGING` (`HWND_BOTTOM`), `SetWinEventHook`, `GetGuiResources`, and `DestroyIcon`.
- **Automated Verification (`TechMate.Tests`):** xUnit test suite verifying mascot state transitions, circular icon alpha & 7-size `.ico`, zero-GDI-leak tray orb frames, all 10 live themes, RAM trimming & schedule modes, NTFS junction & `Downloads`/`Recycle Bin` protection, 30-day scheduler math, unused-app guards, bilingual parity, and end-to-end STA UI execution.

---

## Build From Source

```powershell
# 1. Build Release solution (0 warnings, 0 errors)
dotnet build TechMate.sln -c Release

# 2. Run automated test suite
dotnet test TechMate.sln -c Release

# 3. Publish standalone single-file executable (win-x64)
dotnet publish TechMate\TechMate.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

---

## License

Released under the [MIT License](LICENSE).

## Author

Developed and maintained by **Ahmed Farahat**.
