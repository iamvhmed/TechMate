using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ClearCore.Core;
using ClearCore.Services;
using ClearCore.UI;

namespace ClearCore
{
    public partial class App : Application
    {
        private const string SingleInstanceMutexName = @"Local\ClearCore_SingleInstance_Mutex_v2";
        private const string ActivateEventName = @"Local\ClearCore_Activate_Event_v2";

        private Mutex? _singleInstanceMutex;
        private EventWaitHandle? _activateEvent;
        private CancellationTokenSource? _activateListenerCts;

        private SettingsService? _settingsService;
        private LogService? _logService;
        private MemoryCleaner? _memoryCleaner;
        private DeepDiskCleaner? _diskCleaner;
        private UnusedAppsScanner? _appsScanner;
        private MonitorService? _monitorService;
        private ThemeManager? _themeManager;
        private TrayIconManager? _trayIconManager;
        private FloatingCapsuleWindow? _capsuleWindow;
        private SettingsWindow? _settingsWindow;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            bool isAutostart = e.Args.Any(a => string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase));
            bool setupAutostart = e.Args.Any(a => string.Equals(a, "--setup-autostart", StringComparison.OrdinalIgnoreCase));

            if (!AcquireSingleInstance())
            {
                if (setupAutostart)
                {
                    PerformMigrationAndAutostartSetup();
                }

                SignalExistingInstance();
                Shutdown(0);
                return;
            }

            StartActivateListener();

            _settingsService = new SettingsService();
            LocalizationService.Instance.SetLanguage(_settingsService.Current.Language);

            _logService = new LogService();
            _memoryCleaner = new MemoryCleaner(_logService);
            _diskCleaner = new DeepDiskCleaner(_logService);
            _appsScanner = new UnusedAppsScanner();
            _monitorService = new MonitorService(_settingsService, _memoryCleaner, _diskCleaner, _logService);
            _themeManager = new ThemeManager();
            _trayIconManager = new TrayIconManager();

            _themeManager.ThemeChanged += OnThemeChanged;
            _themeManager.ApplyTheme(_settingsService.Current.ThemeMode);

            if (setupAutostart || PrivilegeManager.IsProcessElevated())
            {
                StartupManager.MigrateLegacyRamPulse();
                if (setupAutostart || _settingsService.Current.StartWithWindows)
                {
                    if (StartupManager.RegisterStartup(out string msg))
                    {
                        _settingsService.Update(s => s.StartWithWindows = true, notify: false);
                        WriteSetupStatusReport(registered: true, msg);
                    }
                    else if (setupAutostart)
                    {
                        WriteSetupStatusReport(registered: false, msg);
                    }
                }
            }

            _trayIconManager.CleanRamRequested += (_, _) => _ = RunManualRamCleanAsync();
            _trayIconManager.CleanDiskRequested += (_, _) => _ = RunQuickDiskCleanAsync();
            _trayIconManager.ToggleCapsuleRequested += (_, _) => ToggleFloatingCapsule();
            _trayIconManager.OpenSettingsRequested += (_, _) => ShowSettingsWindow();
            _trayIconManager.TogglePauseRequested += (_, _) => _monitorService?.TogglePauseOneHour();
            _trayIconManager.ExitRequested += (_, _) => Shutdown();

            _capsuleWindow = new FloatingCapsuleWindow(_settingsService);
            _capsuleWindow.CleanRamRequested += (_, _) => _ = RunManualRamCleanAsync();
            _capsuleWindow.CleanDiskRequested += (_, _) => _ = RunQuickDiskCleanAsync();
            _capsuleWindow.OpenSettingsRequested += (_, _) => ShowSettingsWindow();
            _capsuleWindow.HideRequested += (_, _) => SetFloatingCapsuleVisible(false);
            _capsuleWindow.ExitRequested += (_, _) => Shutdown();

            _settingsService.SettingsChanged += OnSettingsChanged;
            _memoryCleaner.CleaningStateChanged += OnCleaningStateChanged;
            _monitorService.MetricsUpdated += OnMetricsUpdated;
            _monitorService.RamCleanCompleted += OnRamCleanCompleted;

            if (_settingsService.Current.ShowFloatingCapsule)
            {
                _capsuleWindow.Show();
            }

            // Open Settings window on explicit direct user launch, stay silent on logon --autostart
            if (!isAutostart && !setupAutostart)
            {
                ShowSettingsWindow();
            }

            _monitorService.Start();
            ScheduleColdPageTrim(1400);
        }

        private static void PerformMigrationAndAutostartSetup()
        {
            StartupManager.MigrateLegacyRamPulse();
            bool ok = StartupManager.RegisterStartup(out string msg);
            WriteSetupStatusReport(ok, msg);
        }

        private static void WriteSetupStatusReport(bool registered, string message)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ClearCore");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "setup_status.json");

                var payload = new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Elevated = PrivilegeManager.IsProcessElevated(),
                    TaskName = StartupManager.TaskName,
                    StartupRegistered = registered,
                    ProcessPath = Environment.ProcessPath,
                    Message = message
                };

                File.WriteAllText(path, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Non-critical diagnostic output.
            }
        }

        private bool AcquireSingleInstance()
        {
            _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
            if (createdNew)
            {
                return true;
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            return false;
        }

        private static void SignalExistingInstance()
        {
            try
            {
                using EventWaitHandle evt = EventWaitHandle.OpenExisting(ActivateEventName);
                evt.Set();
            }
            catch
            {
                // Existing instance may still be initializing.
            }
        }

        private void StartActivateListener()
        {
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _activateListenerCts = new CancellationTokenSource();
            CancellationToken token = _activateListenerCts.Token;

            Task.Run(() =>
            {
                WaitHandle[] handles = { _activateEvent, token.WaitHandle };
                while (!token.IsCancellationRequested)
                {
                    int idx = WaitHandle.WaitAny(handles);
                    if (idx == 0)
                    {
                        Dispatcher.BeginInvoke(ShowSettingsWindow);
                    }
                    else
                    {
                        break;
                    }
                }
            }, token);
        }

        private void OnThemeChanged(object? sender, bool isDark)
        {
            _trayIconManager?.ApplyTheme(isDark);
        }

        private void OnSettingsChanged(object? sender, AppSettings settings)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _capsuleWindow?.ApplySettings(settings);
                if (settings.ShowFloatingCapsule)
                {
                    _capsuleWindow?.Show();
                }
                else
                {
                    _capsuleWindow?.Hide();
                }
            });
        }

        private void OnMetricsUpdated(object? sender, SystemMetricsSnapshot metrics)
        {
            Dispatcher.BeginInvoke(() =>
            {
                bool capsuleVisible = _capsuleWindow?.IsVisible == true;
                TimeSpan? remainingPause = _monitorService?.GetRemainingPause();
                _trayIconManager?.UpdateMetrics(metrics, capsuleVisible, remainingPause);
                _capsuleWindow?.UpdateMetrics(metrics);
            });
        }

        private void OnCleaningStateChanged(object? sender, bool isCleaning)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _trayIconManager?.SetCleaningState(isCleaning);
                _capsuleWindow?.SetCleaningState(isCleaning);
            });
        }

        private void OnRamCleanCompleted(object? sender, MemoryCleanResult result)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _capsuleWindow?.ShowFreedFlash(result);
            });
        }

        private async Task RunManualRamCleanAsync()
        {
            if (_monitorService == null)
            {
                return;
            }

            try
            {
                await _monitorService.TriggerManualRamCleanAsync().ConfigureAwait(false);
            }
            catch
            {
                // Isolate errors from UI thread.
            }
        }

        private async Task RunQuickDiskCleanAsync()
        {
            if (_monitorService == null)
            {
                return;
            }

            try
            {
                await _monitorService.TriggerManualQuickDiskCleanAsync().ConfigureAwait(false);
            }
            catch
            {
                // Isolate errors from UI thread.
            }
        }

        private void ToggleFloatingCapsule()
        {
            bool nextVisible = _capsuleWindow?.IsVisible != true;
            SetFloatingCapsuleVisible(nextVisible);
        }

        private void SetFloatingCapsuleVisible(bool visible)
        {
            if (_settingsService == null || _capsuleWindow == null)
            {
                return;
            }

            _settingsService.Update(s => s.ShowFloatingCapsule = visible);
            if (visible)
            {
                _capsuleWindow.Show();
            }
            else
            {
                _capsuleWindow.Hide();
            }

            if (_monitorService != null)
            {
                _trayIconManager?.UpdateMetrics(
                    _monitorService.LatestSnapshot,
                    visible,
                    _monitorService.GetRemainingPause());
            }
        }

        private void ShowSettingsWindow()
        {
            if (_settingsService == null ||
                _monitorService == null ||
                _memoryCleaner == null ||
                _diskCleaner == null ||
                _appsScanner == null ||
                _themeManager == null)
            {
                return;
            }

            if (_settingsWindow != null)
            {
                if (_settingsWindow.WindowState == WindowState.Minimized)
                {
                    _settingsWindow.WindowState = WindowState.Normal;
                }
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(
                _settingsService,
                _monitorService,
                _memoryCleaner,
                _diskCleaner,
                _appsScanner,
                _themeManager);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                ScheduleColdPageTrim(1200);
            };
            _settingsWindow.Show();
        }

        private static void ScheduleColdPageTrim(int delayMs)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(delayMs).ConfigureAwait(false);
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                _ = NativeMethods.EmptyWorkingSet(NativeMethods.GetCurrentProcess());
            });
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _activateListenerCts?.Cancel();
            _activateListenerCts?.Dispose();
            _activateEvent?.Dispose();

            _settingsWindow?.Close();
            _capsuleWindow?.Close();
            _monitorService?.Dispose();
            _trayIconManager?.Dispose();
            _themeManager?.Dispose();

            if (_singleInstanceMutex != null)
            {
                try
                {
                    _singleInstanceMutex.ReleaseMutex();
                }
                catch
                {
                    // Ignore if not owned.
                }
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
            }

            base.OnExit(e);
        }
    }
}
