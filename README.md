# ClearCore

**ClearCore** is a lightweight, native Windows 11 system maintenance utility written in C# and .NET 8 (WPF). It trims unused background memory safely without interrupting active work, reclaims wasted `C:` drive cache and temporary storage without touching personal files, and surfaces heavy unused applications using real Windows execution history.

---

## Key Features

- **Safe Native RAM Optimization**
  - Trims idle background working sets via Win32 `EmptyWorkingSet` and optionally clears cached Windows Standby List pages via NT `NtSetSystemInformation`.
  - Automatically detects and protects the currently focused foreground window (`GetForegroundWindow`) and critical Windows system processes so games, editors, and calls never stutter.
  - SSD-friendly auto-clean schedules (**Smart Threshold + 15 min / 30 min Cooldown** or **30 min / 60 min Periodic**) designed to avoid pagefile thrashing and unnecessary SSD writes.

- **Ultra-Compact Desktop Capsule (`104 × 30 px`)**
  - Frosted-glass floating pill pinned directly to the Windows 11 Desktop layer (`HWND_BOTTOM`) — stays visible on the desktop (including `Win + D`) and never floats over open applications.
  - Displays a live severity-colored pulsing dot, crisp RAM percentage, and a one-click clean button.

- **Leak-Free Pulsing Notification Area Orb**
  - Reflects live memory pressure at a glance:
    - **Green (`#10B981`)** — calm, slow pulse when memory is healthy.
    - **Amber (`#F59E0B`)** — medium pulse as memory approaches your threshold.
    - **Red (`#EF4444`)** — fast urgent pulse under high memory pressure.
  - Uses a fixed pool of 24 pre-rendered `HICON` frames created once at startup and disposed cleanly via `DestroyIcon`, guaranteeing **zero GDI handle growth** and `< 0.2%` CPU usage.

- **Deep Safe `C:` Cleanup & 30-Day Monthly Auto-Clean**
  - Previews exact reclaimable space per category before removing a single byte:
    1. User & Windows Temp files (`%TEMP%`, `C:\Windows\Temp`, `> 24h` old)
    2. Windows Update download cache (`SoftwareDistribution\Download`)
    3. Delivery Optimization cache
    4. Windows Error Reporting (`WER`), crash dumps, and stale `CBS` logs (`> 7 days`)
    5. DirectX / GPU shader caches (`D3DSCache`, NVIDIA/AMD/Intel) & Explorer thumbnail cache
    6. Windows Component Store cleanup (`DISM /StartComponentCleanup`) + SSD `ReTrim`
  - **Hard Safety Boundaries:** Strictly protects `Downloads`, `Recycle Bin`, browser passwords/cookies/sessions, personal libraries (`Documents`, `Desktop`, `Pictures`, `Videos`, `Music`), and skips all NTFS symlinks, junctions, and mount points (`FileAttributes.ReparsePoint`).
  - **SSD Hardware Guard:** Queries `IOCTL_STORAGE_QUERY_PROPERTY` (`StorageDeviceTrimProperty` / `StorageDeviceSeekPenaltyProperty`) and runs `ReTrim` exclusively on SSD/NVMe drives — never defragments solid-state drives.

- **Large Unused Applications Analyzer**
  - Scans 64-bit `HKLM`, 32-bit `WOW6432Node`, `HKCU` Uninstall keys, and installed MSIX packages with deduplication and strict shared-folder guards (never misattributes `C:\Program Files` or `C:\Windows` to an individual app).
  - Cross-references application binaries against real Windows execution records (read-only `Prefetch` timestamps, `BAM`, and `UserAssist`) without fabricating dates.
  - One-click **Open Folder** and **Uninstall** (launches the vendor's official Windows uninstaller; never raw-deletes program files).

- **Instant Bilingual Interface (`EN` / `مصري`)**
  - Instant runtime switching between English and natural Egyptian Arabic (`ar-EG`) with full `RightToLeft` / `LeftToRight` layout adaptation while keeping technical terms, dates (`YYYY-MM-DD`), and numbers in crisp Western format (`en-US`).

- **Silent Administrator Startup**
  - Embedded `requireAdministrator` manifest paired with a battery-friendly Windows Task Scheduler logon task (`ClearCore AutoStart`, `RunLevel = HighestAvailable`) so ClearCore launches at login with full privileges and zero UAC prompts.

---

## Why ClearCore vs. Traditional Suites (Wise Care 365 / CCleaner)

| Capability | ClearCore | Wise Care 365 / CCleaner |
| :--- | :--- | :--- |
| **Memory Footprint** | **~24–35 MB** steady-state RAM | 120–300+ MB background services & webviews |
| **Monetization & Ads** | **100% Free & Open Source (MIT)** — zero ads or popups | Bundled offers, tray upsell popups, paid Pro gates |
| **Telemetry & Privacy** | **Zero network calls** — 100% offline local execution | Background analytics, update daemons, telemetry |
| **Registry "Cleaning"** | **Intentionally omitted** (prevents OS corruption) | Aggressive registry cleaners prone to breaking apps |
| **Downloads & Recycle Bin** | **Strictly protected** by hardcoded path guards | Easy to wipe accidentally with a single checkbox |
| **SSD Health** | Cooldown-enforced RAM trim + **SSD-only `ReTrim`** | Frequent aggressive timers & legacy defrag modules |
| **Desktop Widget** | Tiny `104 × 30 px` desktop-pinned capsule (never covers apps) | Intrusive always-on-top floating bars |

---

## Tech Stack & Architecture

- **Runtime & UI:** C# 12, .NET 8 (`net8.0-windows`), WPF Fluent UI + `System.Windows.Forms.NotifyIcon` (`PerMonitorV2` High-DPI)
- **Native Interop (`Core/NativeMethods.cs`):**
  - Memory & Process: `GlobalMemoryStatusEx`, `OpenProcess` (`PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA`), `EmptyWorkingSet`, `NtSetSystemInformation` (`SystemMemoryListInformation`), `AdjustTokenPrivileges`
  - CPU & Idle Detection: `GetSystemTimes` (zero-WMI delta sampling), `GetLastInputInfo`
  - Storage Media Inspection: `CreateFile` + `DeviceIoControl` (`IOCTL_STORAGE_QUERY_PROPERTY`)
  - Desktop Z-Order Pinning: `FindWindow` / `FindWindowEx` (`Progman` / `SHELLDLL_DefView`), `SetWindowLongPtr` (`GWLP_HWNDPARENT`), `WM_WINDOWPOSCHANGING` (`HWND_BOTTOM`), `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND`)
  - GDI Verification: `GetGuiResources` (`GR_GDIOBJECTS`), `DestroyIcon`
- **Automated Verification (`ClearCore.Tests`):** xUnit test suite covering circular icon alpha transparency, 240-tick GDI handle invariance, RAM trimming & schedule presets, NTFS junction & `Downloads`/`Recycle Bin` safety guards, 30-day monthly scheduler math, unused-app directory guards, bilingual localization parity, and end-to-end STA WPF UI controls.

---

## Requirements

- **OS:** Windows 11 (or Windows 10 21H2+) x64
- **SDK (to build from source):** [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

---

## Build, Test & Publish

```powershell
# 1. Build Release solution (zero warnings, zero errors)
dotnet build ClearCore.sln -c Release

# 2. Run the automated verification suite
dotnet test ClearCore.sln -c Release

# 3. Publish to local installation directory
dotnet publish ClearCore\ClearCore.csproj -c Release -o "$env:LOCALAPPDATA\ClearCore\App"
```

Launch `%LOCALAPPDATA%\ClearCore\App\ClearCore.exe` once as Administrator and enable **Start Silently with Windows** to register the `ClearCore AutoStart` scheduled task.

---

## License

Released under the [MIT License](LICENSE).

## Author

Built and maintained by **Ahmed Farahat**.
