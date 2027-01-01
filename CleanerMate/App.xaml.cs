using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CleanerMate.Core;
using CleanerMate.Services;
using CleanerMate.UI;

namespace CleanerMate
{
    public partial class App : Application
    {
        private SingleInstanceManager? _singleInstance;
        private CrashLogger? _crashLogger;

        private SettingsService? _settingsService;
        private LogService? _logService;
        private MemoryCleaner? _memoryCleaner;
        private DeepDiskCleaner? _diskCleaner;
        private UnusedAppsScanner? _appsScanner;
        private MonitorService? _monitorService;
        private ThemeService? _themeService;
        private TrayIconManager? _trayIconManager;
        private FloatingCapsuleWindow? _capsuleWindow;
        private SettingsWindow? _settingsWindow;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            _crashLogger = new CrashLogger();
            RegisterGlobalExceptionHandlers();

            if (TryGetArgValue(e.Args, "--self-check", out string? selfCheckReportPath))
            {
                int exitCode = RunPublishedBinarySelfCheck(selfCheckReportPath!);
                Shutdown(exitCode);
                return;
            }

            if (e.Args.Any(a => string.Equals(a, "--uninstall-cleanup", StringComparison.OrdinalIgnoreCase)))
            {
                StopOtherCleanerMateInstances();
                StartupManager.PerformUninstallCleanup();
                Shutdown(0);
                return;
            }

            bool isAutostart = e.Args.Any(a => string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase));
            bool setupAutostart = e.Args.Any(a => string.Equals(a, "--setup-autostart", StringComparison.OrdinalIgnoreCase));
            bool replaceRunning = e.Args.Any(a => string.Equals(a, "--replace-running", StringComparison.OrdinalIgnoreCase));

            if (replaceRunning && PrivilegeManager.IsProcessElevated())
            {
                StopOtherCleanerMateInstances();
                CleanupRenamedUpdateArtifacts();
            }

            _singleInstance = new SingleInstanceManager();
            if (!_singleInstance.TryAcquire(waitBriefly: replaceRunning))
            {
                if (setupAutostart)
                {
                    PerformMigrationAndAutostartSetup();
                }

                if (!isAutostart && !setupAutostart)
                {
                    _ = SingleInstanceManager.TrySignalExistingInstance();
                    _singleInstance.Dispose();
                    _singleInstance = null;
                    Environment.Exit(0);
                }

                _singleInstance.Dispose();
                _singleInstance = null;
                Shutdown(0);
                return;
            }

            _singleInstance.ActivationRequested += (_, _) =>
            {
                Dispatcher.BeginInvoke(BringSettingsWindowToForeground);
            };
            _singleInstance.StartActivationPipeServer();

            _settingsService = new SettingsService();
            AppSettings initialSettings = _settingsService.Current;
            LocalizationService.Instance.SetLanguage(initialSettings.Language);

            _logService = new LogService();
            _memoryCleaner = new MemoryCleaner(_logService);
            _diskCleaner = new DeepDiskCleaner(_logService);
            _appsScanner = new UnusedAppsScanner();
            _monitorService = new MonitorService(_settingsService, _memoryCleaner, _diskCleaner, _logService);
            _themeService = new ThemeService();
            _trayIconManager = new TrayIconManager();

            _themeService.ThemeChanged += OnThemeChanged;
            _themeService.ApplyTheme(initialSettings.BaseTheme, initialSettings.AccentColorId);

            if (setupAutostart || PrivilegeManager.IsProcessElevated())
            {
                StartupManager.MigrateLegacyInstallations();
                CleanupRenamedUpdateArtifacts();
                if (setupAutostart || initialSettings.StartWithWindows)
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

            if (setupAutostart)
            {
                Shutdown(0);
                return;
            }

            _trayIconManager.CleanRamRequested += (_, _) => _ = RunManualRamCleanAsync();
            _trayIconManager.CleanDiskRequested += (_, _) => _ = RunQuickDiskCleanAsync();
            _trayIconManager.ToggleCapsuleRequested += (_, _) => ToggleFloatingCapsule();
            _trayIconManager.OpenSettingsRequested += (_, _) => BringSettingsWindowToForeground();
            _trayIconManager.TogglePauseRequested += (_, _) => _monitorService?.TogglePauseOneHour();
            _trayIconManager.ExitRequested += (_, _) => Shutdown();

            _capsuleWindow = new FloatingCapsuleWindow(_settingsService);
            _capsuleWindow.CleanRamRequested += (_, _) => _ = RunManualRamCleanAsync();
            _capsuleWindow.CleanDiskRequested += (_, _) => _ = RunQuickDiskCleanAsync();
            _capsuleWindow.OpenSettingsRequested += (_, _) => BringSettingsWindowToForeground();
            _capsuleWindow.HideRequested += (_, _) => SetFloatingCapsuleVisible(false);
            _capsuleWindow.ExitRequested += (_, _) => Shutdown();

            _settingsService.SettingsChanged += OnSettingsChanged;
            _memoryCleaner.CleaningStateChanged += OnCleaningStateChanged;
            _monitorService.MetricsUpdated += OnMetricsUpdated;
            _monitorService.RamCleanCompleted += OnRamCleanCompleted;

            if (initialSettings.ShowFloatingCapsule)
            {
                _capsuleWindow.Show();
            }

            if (!isAutostart)
            {
                ShowSettingsWindow();
            }

            _monitorService.Start();
            ScheduleColdPageTrim(1400);
        }

        private void RegisterGlobalExceptionHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        private void UnregisterGlobalExceptionHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException -= OnAppDomainUnhandledException;
            DispatcherUnhandledException -= OnDispatcherUnhandledException;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        }

        private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            _crashLogger?.LogException("AppDomain.UnhandledException", e.ExceptionObject as Exception, e.IsTerminating);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            _crashLogger?.LogException("Application.DispatcherUnhandledException", e.Exception, isTerminating: false);
            e.Handled = true;
        }

        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            _crashLogger?.LogException("TaskScheduler.UnobservedTaskException", e.Exception, isTerminating: false);
            e.SetObserved();
        }

        private static bool TryGetArgValue(string[] args, string flag, out string? value)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    value = args[i + 1];
                    return true;
                }
            }

            value = null;
            return false;
        }

        /// <summary>
        /// Isolated self-check for verifying standalone/lite single-file release builds.
        /// </summary>
        private static int RunPublishedBinarySelfCheck(string reportPath)
        {
            string sandbox = Path.Combine(Path.GetTempPath(), $"CleanerMate_SelfCheck_{Guid.NewGuid():N}");
            Directory.CreateDirectory(sandbox);
            try
            {
                SettingsService settings = new SettingsService(Path.Combine(sandbox, "settings.json"));
                LogService logs = new LogService(Path.Combine(sandbox, "logs"));
                CrashLogger crashLogger = new CrashLogger(Path.Combine(sandbox, "logs"));
                crashLogger.LogException("SelfCheckProbe", new InvalidOperationException(@"C:\Users\SampleUser\probe.txt"));
                bool crashRedacted = File.Exists(crashLogger.CrashLogPath) &&
                                     !File.ReadAllText(crashLogger.CrashLogPath).Contains("SampleUser", StringComparison.OrdinalIgnoreCase);

                UpdateCheckResult upd = UpdateCheckService.EvaluateReleaseJson(
                    """{"tag_name":"v2.3.0","html_url":"https://github.com/iamvhmed/CleanerMate/releases/tag/v2.3.0"}""",
                    new Version(2, 3, 0));
                bool updateOk = upd.Status == UpdateCheckStatus.UpToDate;

                MemoryCleaner memCleaner = new MemoryCleaner(logs);
                DeepDiskCleaner diskCleaner = new DeepDiskCleaner(logs);
                UnusedAppsScanner appsScanner = new UnusedAppsScanner();
                using MonitorService monitor = new MonitorService(settings, memCleaner, diskCleaner, logs);
                using ThemeService themeService = new ThemeService();
                using TrayIconFrameCache trayCache = new TrayIconFrameCache();
                monitor.PollMetricsOnly();

                FloatingCapsuleWindow capsule = new FloatingCapsuleWindow(settings);
                SettingsWindow win = new SettingsWindow(settings, monitor, memCleaner, diskCleaner, appsScanner, themeService);

                int appliedCombos = 0;
                foreach (string baseMode in new[] { ThemeService.BaseSmartDark, ThemeService.BaseLight })
                {
                    foreach (AccentDefinition acc in ThemeService.AllAccents)
                    {
                        themeService.ApplyTheme(baseMode, acc.Id);
                        appliedCombos++;
                    }
                }

                win.HeaderAdvisor.UpdateLiveContext(50, 12.0, 0, isBusy: false);
                bool happyOk = win.HeaderAdvisor.CurrentMood == MascotHeadMood.Happy;
                win.HeaderAdvisor.UpdateLiveContext(82, 30.0, 0, isBusy: false);
                bool tiredOk = win.HeaderAdvisor.CurrentMood == MascotHeadMood.Tired;
                win.HeaderAdvisor.UpdateLiveContext(50, 20.0, 0, isBusy: true);
                bool workingOk = win.HeaderAdvisor.CurrentMood == MascotHeadMood.Working;

                bool trayIconsOk =
                    trayCache.GetFrame(TrayPerfState.Healthy, 0).Handle != IntPtr.Zero &&
                    trayCache.GetFrame(TrayPerfState.Moderate, 0).Handle != IntPtr.Zero &&
                    trayCache.GetFrame(TrayPerfState.Heavy, 0).Handle != IntPtr.Zero;

                LocalizationService.Instance.SetLanguage(LocalizationService.LangEgyptianArabic);
                bool rtlOk = win.FlowDirection == FlowDirection.RightToLeft;
                LocalizationService.Instance.SetLanguage(LocalizationService.LangEnglish);
                bool ltrOk = win.FlowDirection == FlowDirection.LeftToRight;

                int tabCount = win.MainTabs.Items.Count;

                win.HeaderAdvisor.Cleanup();
                win.Close();
                capsule.Cleanup();
                capsule.Close();

                FileVersionInfo? fvi = !string.IsNullOrWhiteSpace(Environment.ProcessPath)
                    ? FileVersionInfo.GetVersionInfo(Environment.ProcessPath)
                    : null;

                var report = new
                {
                    Passed = appliedCombos == 12 && happyOk && tiredOk && workingOk && trayIconsOk && rtlOk && ltrOk && tabCount == 4 && crashRedacted && updateOk,
                    Elevated = PrivilegeManager.IsProcessElevated(),
                    ThemeAccentCombosVerified = appliedCombos,
                    HeaderAdvisorVerified = happyOk && tiredOk && workingOk,
                    TrayRunningFramesVerified = trayIconsOk,
                    CrashLoggerRedactionVerified = crashRedacted,
                    UpdateCheckerVerified = updateOk,
                    BilingualSwitchVerified = rtlOk && ltrOk,
                    TabCount = tabCount,
                    ProductName = fvi?.ProductName,
                    FileVersion = fvi?.FileVersion,
                    CompanyName = fvi?.CompanyName,
                    ProcessPath = Environment.ProcessPath
                };

                string? outDir = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrWhiteSpace(outDir))
                {
                    Directory.CreateDirectory(outDir);
                }
                File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
                return report.Passed ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(reportPath, JsonSerializer.Serialize(new { Passed = false, Error = CrashLogger.SanitizeSensitiveText(ex.ToString()) }));
                return 2;
            }
            finally
            {
                try
                {
                    Directory.Delete(sandbox, recursive: true);
                }
                catch
                {
                    // Ignore sandbox cleanup error.
                }
            }
        }

        private static void StopOtherCleanerMateInstances()
        {
            try
            {
                int myPid = Environment.ProcessId;
                foreach (Process proc in Process.GetProcessesByName("CleanerMate"))
                {
                    try
                    {
                        if (proc.Id != myPid)
                        {
                            if (proc.MainWindowHandle != IntPtr.Zero)
                            {
                                _ = proc.CloseMainWindow();
                                _ = proc.WaitForExit(1500);
                            }

                            if (!proc.HasExited)
                            {
                                proc.Kill();
                                _ = proc.WaitForExit(2000);
                            }
                        }
                    }
                    catch
                    {
                        // Ignore race on already exited instance.
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
            catch
            {
                // Ignore enumeration error.
            }
        }

        private static void CleanupRenamedUpdateArtifacts()
        {
            try
            {
                string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
                if (string.IsNullOrWhiteSpace(exeDir) || !Directory.Exists(exeDir))
                {
                    return;
                }

                foreach (string oldFile in Directory.EnumerateFiles(exeDir, "*.old_*"))
                {
                    try
                    {
                        File.Delete(oldFile);
                    }
                    catch
                    {
                        // Ignore if still closing.
                    }
                }
            }
            catch
            {
                // Ignore cleanup failure.
            }
        }

        private static void PerformMigrationAndAutostartSetup()
        {
            StartupManager.MigrateLegacyInstallations();
            bool ok = StartupManager.RegisterStartup(out string msg);
            WriteSetupStatusReport(ok, msg);
        }

        private static void WriteSetupStatusReport(bool registered, string message)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CleanerMate");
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

        private void OnThemeChanged(object? sender, EventArgs e)
        {
            if (_themeService != null)
            {
                _trayIconManager?.ApplyTheme(_themeService.IsDark);
            }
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
                _themeService == null)
            {
                return;
            }

            if (_settingsWindow != null)
            {
                if (_settingsWindow.WindowState == WindowState.Minimized)
                {
                    _settingsWindow.WindowState = WindowState.Normal;
                }
                if (!_settingsWindow.IsVisible)
                {
                    _settingsWindow.Show();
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
                _themeService);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                ScheduleColdPageTrim(1200);
            };
            _settingsWindow.Show();
        }

        private void BringSettingsWindowToForeground()
        {
            ShowSettingsWindow();
            if (_settingsWindow == null)
            {
                return;
            }

            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            // Brief Topmost pulse ensures Windows brings the existing elevated window cleanly to front
            _settingsWindow.Topmost = true;
            _settingsWindow.Activate();
            _settingsWindow.Topmost = false;
            _settingsWindow.Focus();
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
            UnregisterGlobalExceptionHandlers();

            _settingsWindow?.Close();
            _capsuleWindow?.Close();
            _monitorService?.Dispose();
            _trayIconManager?.Dispose();
            _themeService?.Dispose();
            _singleInstance?.Dispose();
            _singleInstance = null;

            base.OnExit(e);
        }
    }
}
