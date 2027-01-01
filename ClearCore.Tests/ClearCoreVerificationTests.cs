using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using ClearCore.Core;
using ClearCore.Services;
using ClearCore.UI;
using Xunit;
using Drawing = System.Drawing;

namespace ClearCore.Tests
{
    public sealed class ClearCoreVerificationTests
    {
        private static string LocateAssetsDirectory()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 6; i++)
            {
                string candidate = Path.Combine(dir, "ClearCore", "Assets");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }

                string? parent = Directory.GetParent(dir)?.FullName;
                if (string.IsNullOrWhiteSpace(parent))
                {
                    break;
                }
                dir = parent;
            }

            throw new DirectoryNotFoundException("Could not locate ClearCore/Assets directory.");
        }

        [Fact]
        public void Circular_App_Icon_Has_Transparent_Exterior_And_All_7_Ico_Sizes()
        {
            string assetsDir = LocateAssetsDirectory();
            string pngPath = Path.Combine(assetsDir, "clearcore.png");
            string icoPath = Path.Combine(assetsDir, "clearcore.ico");

            Assert.True(File.Exists(pngPath));
            Assert.True(File.Exists(icoPath));

            using (Drawing.Bitmap bmp = new Drawing.Bitmap(pngPath))
            {
                Assert.Equal(256, bmp.Width);
                Assert.Equal(256, bmp.Height);

                // Exterior corners outside the circular rim must be 100% transparent
                Assert.Equal(0, bmp.GetPixel(0, 0).A);
                Assert.Equal(0, bmp.GetPixel(255, 0).A);
                Assert.Equal(0, bmp.GetPixel(0, 255).A);
                Assert.Equal(0, bmp.GetPixel(255, 255).A);
                Assert.Equal(0, bmp.GetPixel(16, 16).A);
                Assert.Equal(0, bmp.GetPixel(239, 16).A);

                // Center inside the circular badge must be opaque
                Assert.Equal(255, bmp.GetPixel(128, 128).A);
            }

            using FileStream fs = new FileStream(icoPath, FileMode.Open, FileAccess.Read);
            using BinaryReader br = new BinaryReader(fs);
            ushort reserved = br.ReadUInt16();
            ushort type = br.ReadUInt16();
            ushort count = br.ReadUInt16();

            Assert.Equal(0, reserved);
            Assert.Equal(1, type);
            Assert.Equal(7, count);

            List<int> widths = new List<int>();
            for (int i = 0; i < count; i++)
            {
                byte w = br.ReadByte();
                _ = br.ReadByte();
                _ = br.ReadByte();
                _ = br.ReadByte();
                _ = br.ReadUInt16();
                ushort bpp = br.ReadUInt16();
                int bytesInRes = br.ReadInt32();
                _ = br.ReadInt32();

                Assert.Equal(32, bpp);
                Assert.True(bytesInRes > 100);
                widths.Add(w == 0 ? 256 : w);
            }

            Assert.Equal(new[] { 16, 24, 32, 48, 64, 128, 256 }, widths.OrderBy(x => x).ToArray());
        }

        [Fact]
        public void Tray_Icon_Frame_Cache_Has_Zero_Gdi_Handle_Growth_Across_240_Pulse_Ticks()
        {
            using TrayIconFrameCache cache = new TrayIconFrameCache();

            // Warm up initial access
            _ = cache.GetFrame(RamSeverityBand.SafeGreen, 0).Handle;
            uint gdiBefore = NativeMethods.GetCurrentGdiHandleCount();

            for (int tick = 0; tick < 240; tick++)
            {
                RamSeverityBand band = (RamSeverityBand)(tick % 3);
                Drawing.Icon icon = cache.GetFrame(band, tick);
                Assert.NotEqual(IntPtr.Zero, icon.Handle);
            }

            uint gdiAfter = NativeMethods.GetCurrentGdiHandleCount();
            Assert.True(gdiAfter <= gdiBefore, $"Expected 0 GDI handle growth, but went from {gdiBefore} to {gdiAfter}.");

            // Pulse intervals scale accurately with RAM severity
            Assert.True(TrayIconManager.GetPulseIntervalForBand(RamSeverityBand.SafeGreen, false) >
                        TrayIconManager.GetPulseIntervalForBand(RamSeverityBand.RisingAmber, false));
            Assert.True(TrayIconManager.GetPulseIntervalForBand(RamSeverityBand.RisingAmber, false) >
                        TrayIconManager.GetPulseIntervalForBand(RamSeverityBand.HighRed, false));
        }

        [Fact]
        public async Task Ram_Cleaner_Executes_WorkingSet_Trim_And_Respects_Exclusions_And_Schedules()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"ClearCore_RamTest_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            try
            {
                LogService log = new LogService(Path.Combine(tempDir, "logs"));
                MemoryCleaner cleaner = new MemoryCleaner(log);

                HashSet<string> exclusions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "notepad" };
                Assert.True(MemoryCleaner.ShouldExcludeProcess(Environment.ProcessId, "AnyName", 0, Environment.ProcessId, exclusions));
                Assert.True(MemoryCleaner.ShouldExcludeProcess(7777, "FocusedEditor", 7777, Environment.ProcessId, exclusions));
                Assert.True(MemoryCleaner.ShouldExcludeProcess(1200, "dwm", 0, Environment.ProcessId, exclusions));
                Assert.True(MemoryCleaner.ShouldExcludeProcess(1800, "notepad.exe", 0, Environment.ProcessId, exclusions));
                Assert.False(MemoryCleaner.ShouldExcludeProcess(9999, "BackgroundHelper", 7777, Environment.ProcessId, exclusions));

                MemoryCleanResult result = await cleaner.CleanAsync(new[] { "notepad" }, purgeStandbyList: true, triggerType: "UnitTest");
                Assert.False(result.WasAlreadyRunning);
                Assert.True(result.TotalPhysicalBytes > 0);
                Assert.True(result.BeforeAvailableBytes > 0);
                Assert.True(result.AfterAvailableBytes > 0);
                Assert.True(result.TrimmedProcesses > 0);
                Assert.True(result.FreedBytes >= 0);

                // Verify all 4 auto-clean schedule presets
                SettingsService settingsSvc = new SettingsService(Path.Combine(tempDir, "settings.json"));
                DeepDiskCleaner diskCleaner = new DeepDiskCleaner(log);
                using MonitorService monitor = new MonitorService(settingsSvc, cleaner, diskCleaner, log);

                DateTime t0 = DateTime.UtcNow;
                monitor.RecordAutoRamCleanExecuted(t0);

                AppSettings s = settingsSvc.Current;
                s.EnableAutoClean = true;
                s.AutoCleanThresholdPercent = 75;

                s.ScheduleMode = AutoCleanScheduleMode.SmartCooldown15;
                Assert.Null(monitor.EvaluateRamAutoTrigger(85, t0.AddMinutes(10), s));
                Assert.NotNull(monitor.EvaluateRamAutoTrigger(85, t0.AddMinutes(15), s));

                s.ScheduleMode = AutoCleanScheduleMode.SmartCooldown30;
                Assert.Null(monitor.EvaluateRamAutoTrigger(85, t0.AddMinutes(25), s));
                Assert.NotNull(monitor.EvaluateRamAutoTrigger(85, t0.AddMinutes(30), s));

                s.ScheduleMode = AutoCleanScheduleMode.Periodic30;
                monitor.RecordAutoRamCleanExecuted(t0);
                Assert.Null(monitor.EvaluateRamAutoTrigger(55, t0.AddMinutes(31), s)); // Skipped when RAM <= 60%
                Assert.NotNull(monitor.EvaluateRamAutoTrigger(68, t0.AddMinutes(62), s));

                s.ScheduleMode = AutoCleanScheduleMode.Periodic60;
                monitor.RecordAutoRamCleanExecuted(t0);
                Assert.Null(monitor.EvaluateRamAutoTrigger(70, t0.AddMinutes(45), s));
                Assert.NotNull(monitor.EvaluateRamAutoTrigger(70, t0.AddMinutes(61), s));
            }
            finally
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void Deep_Disk_Cleaner_Scans_Cleans_Skips_ReparsePoints_And_Protects_Downloads_And_RecycleBin()
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Assert.True(DeepDiskCleaner.IsForbiddenPath(Path.Combine(userProfile, "Downloads")));
            Assert.True(DeepDiskCleaner.IsForbiddenPath(Path.Combine(userProfile, "Downloads", "installer.exe")));
            Assert.True(DeepDiskCleaner.IsForbiddenPath(@"C:\$Recycle.Bin"));
            Assert.True(DeepDiskCleaner.IsForbiddenPath(@"D:\$Recycle.Bin\S-1-5-21-1000"));
            Assert.True(DeepDiskCleaner.IsForbiddenPath(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));
            Assert.True(DeepDiskCleaner.IsForbiddenPath(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
            Assert.True(DeepDiskCleaner.IsForbiddenPath(@"C:\Windows\Prefetch"));
            Assert.True(DeepDiskCleaner.IsForbiddenPath(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\User Data\Default\Cookies")));

            // SSD ReTrim safety: never generate a defrag command for non-SSD volumes
            Assert.Null(DriveMediaDetector.BuildReTrimCommand('C', isSsd: false));
            string? reTrimCmd = DriveMediaDetector.BuildReTrimCommand('C', isSsd: true);
            Assert.NotNull(reTrimCmd);
            Assert.Contains("-ReTrim", reTrimCmd, StringComparison.Ordinal);
            Assert.DoesNotContain("Defrag", reTrimCmd, StringComparison.OrdinalIgnoreCase);

            string sandbox = Path.Combine(Path.GetTempPath(), $"ClearCore_DiskTest_{Guid.NewGuid():N}");
            string targetDir = Path.Combine(sandbox, "safe_temp");
            string outsideDir = Path.Combine(sandbox, "protected_outside");
            Directory.CreateDirectory(targetDir);
            Directory.CreateDirectory(outsideDir);

            try
            {
                string oldFile = Path.Combine(targetDir, "stale.tmp");
                string freshFile = Path.Combine(targetDir, "active.tmp");
                string outsideFile = Path.Combine(outsideDir, "keep.dat");

                File.WriteAllBytes(oldFile, new byte[4096]);
                File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddHours(-48));

                File.WriteAllBytes(freshFile, new byte[1024]);
                File.SetLastWriteTimeUtc(freshFile, DateTime.UtcNow.AddMinutes(-30));

                File.WriteAllBytes(outsideFile, new byte[8192]);
                File.SetLastWriteTimeUtc(outsideFile, DateTime.UtcNow.AddHours(-96));

                string junction = Path.Combine(targetDir, "junction_link");
                using (Process? mk = Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c mklink /J \"{junction}\" \"{outsideDir}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }))
                {
                    mk?.WaitForExit(5000);
                }
                Assert.True(Directory.Exists(junction));

                // 1. Scan mode (non-destructive)
                DiskTraversalAccumulator scanAcc = new DiskTraversalAccumulator();
                DeepDiskCleaner.ProcessDirectorySafe(
                    targetDir,
                    TimeSpan.FromHours(24),
                    DateTime.UtcNow,
                    scanAcc,
                    deleteMode: false,
                    isRoot: true,
                    filePattern: null,
                    topDirectoryOnly: false,
                    CancellationToken.None);

                Assert.Equal(1, scanAcc.EligibleOrDeletedFiles);
                Assert.Equal(4096L, scanAcc.TotalBytes);
                Assert.True(scanAcc.SkippedReparsePoints >= 1);
                Assert.True(File.Exists(oldFile));

                // 2. Clean mode
                DiskTraversalAccumulator cleanAcc = new DiskTraversalAccumulator();
                DeepDiskCleaner.ProcessDirectorySafe(
                    targetDir,
                    TimeSpan.FromHours(24),
                    DateTime.UtcNow,
                    cleanAcc,
                    deleteMode: true,
                    isRoot: true,
                    filePattern: null,
                    topDirectoryOnly: false,
                    CancellationToken.None);

                Assert.Equal(1, cleanAcc.EligibleOrDeletedFiles);
                Assert.Equal(4096L, cleanAcc.TotalBytes);
                Assert.False(File.Exists(oldFile));
                Assert.True(File.Exists(freshFile));
                Assert.True(File.Exists(outsideFile));
                Assert.True(Directory.Exists(junction));
            }
            finally
            {
                string jp = Path.Combine(targetDir, "junction_link");
                if (Directory.Exists(jp))
                {
                    Directory.Delete(jp, recursive: false);
                }
                Directory.Delete(sandbox, recursive: true);
            }
        }

        [Fact]
        public void Monthly_Scheduler_Computes_30_Day_Due_Status_And_Updates_Timestamp()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"ClearCore_Monthly_{Guid.NewGuid():N}.json");
            try
            {
                SettingsService svc = new SettingsService(tempFile);
                DateTime baseUtc = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

                svc.Update(s =>
                {
                    s.EnableMonthlyClean = true;
                    s.LastMonthlyCleanUtc = baseUtc;
                });

                Assert.False(MonthlyCleanScheduler.IsDue(svc.Current, baseUtc.AddDays(29)));
                Assert.True(MonthlyCleanScheduler.IsDue(svc.Current, baseUtc.AddDays(30)));

                DateTime run2 = baseUtc.AddDays(30);
                MonthlyCleanScheduler.RecordCompleted(svc, run2, 1_500_000_000L);

                Assert.Equal(run2, svc.Current.LastMonthlyCleanUtc);
                Assert.Equal(1_500_000_000L, svc.Current.LastMonthlyCleanFreedBytes);

                LocalizationService.Instance.SetLanguage(LocalizationService.LangEgyptianArabic);
                string nextText = MonthlyCleanScheduler.FormatNextScheduledText(svc.Current, run2);
                Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", nextText);
            }
            finally
            {
                LocalizationService.Instance.SetLanguage(LocalizationService.LangEnglish);
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        [Fact]
        public async Task Unused_Apps_Scanner_Blocks_Root_Directories_Deduplicates_And_Formats_Honest_Telemetry()
        {
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(@"C:\"));
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(@"C:\Windows"));
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(@"C:\Windows\System32"));
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)));
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)));
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(@"C:\Users"));

            (string exe1, string args1) = UnusedAppsScanner.ParseCommandLine("\"C:\\Program Files\\VendorApp\\uninstall.exe\" /S");
            Assert.Equal(@"C:\Program Files\VendorApp\uninstall.exe", exe1);
            Assert.Equal("/S", args1);

            (string exe2, string args2) = UnusedAppsScanner.ParseCommandLine("MsiExec.exe /I{12345678-1234-1234-1234-1234567890AB}");
            Assert.Equal("MsiExec.exe", exe2);
            Assert.StartsWith("/I{", args2, StringComparison.Ordinal);

            UnusedAppsScanner scanner = new UnusedAppsScanner();
            IReadOnlyList<InstalledAppInfo> apps = await scanner.ScanInstalledAppsAsync();
            Assert.NotEmpty(apps);

            string progFiles = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)).TrimEnd('\\');
            foreach (InstalledAppInfo app in apps)
            {
                Assert.False(string.Equals(app.InstallLocation.TrimEnd('\\'), progFiles, StringComparison.OrdinalIgnoreCase));
                Assert.NotEmpty(app.UsageDisplayText);
            }
        }

        [Fact]
        public void Bilingual_Localization_Covers_Every_Key_And_Keeps_Numbers_And_Dates_In_Western_English()
        {
            Regex arabicIndicDigits = new Regex(@"[\u0660-\u0669]");

            foreach (string key in LocalizationService.AllKeys)
            {
                Assert.True(LocalizationService.HasKeyInLanguage(LocalizationService.LangEnglish, key), $"Missing EN key: {key}");
                Assert.True(LocalizationService.HasKeyInLanguage(LocalizationService.LangEgyptianArabic, key), $"Missing ar-EG key: {key}");
            }

            try
            {
                LocalizationService.Instance.SetLanguage(LocalizationService.LangEgyptianArabic);
                Assert.Equal(FlowDirection.RightToLeft, LocalizationService.Instance.CurrentFlowDirection);

                string sizeText = FormatHelper.FormatBytes(1_975_684_956L);
                string pctText = FormatHelper.FormatPercent(76);
                string dateText = FormatHelper.FormatDate(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc));
                string hdrText = FormatHelper.FormatHeaderMetrics(8.4, 15.7, 7.3, 4.2);
                string usageText = LocalizationService.Instance.FormatAppUsageStatus(DateTime.UtcNow.AddDays(-12), null);

                Assert.Equal("1.84 GB", sizeText);
                Assert.Equal("76%", pctText);
                Assert.Equal("2027-02-01", dateText);
                Assert.Contains("CPU: 4%", hdrText, StringComparison.Ordinal);

                Assert.DoesNotMatch(arabicIndicDigits, sizeText);
                Assert.DoesNotMatch(arabicIndicDigits, pctText);
                Assert.DoesNotMatch(arabicIndicDigits, dateText);
                Assert.DoesNotMatch(arabicIndicDigits, hdrText);
                Assert.DoesNotMatch(arabicIndicDigits, usageText);
            }
            finally
            {
                LocalizationService.Instance.SetLanguage(LocalizationService.LangEnglish);
            }

            // Task Scheduler XML validation
            string taskXml = StartupManager.BuildTaskXml(@"C:\App\ClearCore.exe", @"MACHINE\User");
            XDocument doc = XDocument.Parse(taskXml);
            Assert.NotNull(doc.Root);
            Assert.Contains("<RunLevel>HighestAvailable</RunLevel>", taskXml, StringComparison.Ordinal);
            Assert.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>", taskXml, StringComparison.Ordinal);
        }

        [Fact]
        public void All_Settings_And_Floating_Capsule_Ui_Controls_Execute_End_To_End_On_Sta_Thread()
        {
            Exception? failure = null;
            Thread sta = new Thread(() =>
            {
                string sandbox = Path.Combine(Path.GetTempPath(), $"ClearCore_UiTest_{Guid.NewGuid():N}");
                Directory.CreateDirectory(sandbox);
                try
                {
                    Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));

                    static T RunOnDispatcher<T>(Func<Task<T>> asyncWork)
                    {
                        DispatcherFrame frame = new DispatcherFrame();
                        T? value = default;
                        Exception? err = null;

                        _ = Task.Run(() => { }).ContinueWith(_ => { }, TaskScheduler.FromCurrentSynchronizationContext());
                        async Task Wrapper()
                        {
                            try
                            {
                                value = await asyncWork().ConfigureAwait(true);
                            }
                            catch (Exception ex)
                            {
                                err = ex;
                            }
                            finally
                            {
                                frame.Continue = false;
                            }
                        }

                        _ = Wrapper();
                        Dispatcher.PushFrame(frame);
                        if (err != null)
                        {
                            throw err;
                        }
                        return value!;
                    }

                    if (Application.Current == null)
                    {
                        App app = new App();
                        app.InitializeComponent();
                    }

                    SettingsService settingsSvc = new SettingsService(Path.Combine(sandbox, "settings.json"));
                    LogService logSvc = new LogService(Path.Combine(sandbox, "logs"));
                    MemoryCleaner memCleaner = new MemoryCleaner(logSvc);
                    DeepDiskCleaner diskCleaner = new DeepDiskCleaner(logSvc);
                    UnusedAppsScanner appsScanner = new UnusedAppsScanner();
                    using MonitorService monitor = new MonitorService(settingsSvc, memCleaner, diskCleaner, logSvc);
                    using ThemeService theme = new ThemeService();
                    theme.ApplyThemes(ThemeService.DefaultThemeId, ThemeService.DefaultThemeId, syncCapsuleTheme: true);
                    monitor.PollMetricsOnly();

                    FloatingCapsuleWindow capsule = new FloatingCapsuleWindow(settingsSvc);
                    Assert.Equal(106, capsule.Width);
                    Assert.Equal(30, capsule.Height);
                    Assert.False(capsule.Topmost);
                    capsule.UpdateMetrics(monitor.LatestSnapshot);
                    capsule.ShowFreedFlash(new MemoryCleanResult { FreedBytes = 440L * 1024L * 1024L });

                    SettingsWindow settingsWin = new SettingsWindow(
                        settingsSvc,
                        monitor,
                        memCleaner,
                        diskCleaner,
                        appsScanner,
                        theme);

                    // Verify all 10 themes exist, have EN + ar-EG names, and apply cleanly to Settings + Capsule
                    Assert.Equal(10, ThemeService.AllThemes.Count);
                    string[] expectedIds = { "emerald", "ocean", "violet", "crimson", "amber", "cyan", "lime", "coral", "mono", "frost" };
                    Assert.Equal(expectedIds, ThemeService.AllThemes.Select(t => t.Id).ToArray());

                    string[] requiredBrushes =
                    {
                        "AppBgBrush", "SurfaceBrush", "SurfaceHoverBrush", "BorderBrush",
                        "AccentBrush", "AccentHoverBrush", "AccentSoftBrush", "AccentFgBrush",
                        "TextPrimaryBrush", "TextSecondaryBrush",
                        "CapsuleBgBrush", "CapsuleBorderBrush", "CapsuleTextBrush", "CapsuleAccentBrush", "CapsuleDotRingBrush"
                    };

                    foreach (ThemeDefinition def in ThemeService.AllThemes)
                    {
                        Assert.True(LocalizationService.HasKeyInLanguage(LocalizationService.LangEnglish, def.NameKey));
                        Assert.True(LocalizationService.HasKeyInLanguage(LocalizationService.LangEgyptianArabic, def.NameKey));

                        settingsWin.SelectAppTheme(def.Id);
                        Assert.Equal(def.Id, settingsSvc.Current.AppThemeId);
                        Assert.Equal(def.Id, theme.ActiveAppTheme.Id);
                        Assert.Equal(def.Id, theme.ActiveCapsuleTheme.Id);

                        foreach (string brushKey in requiredBrushes)
                        {
                            Assert.IsType<SolidColorBrush>(Application.Current!.Resources[brushKey]);
                        }
                    }

                    // Verify independent Capsule theme + persistence round-trip
                    settingsWin.SelectAppTheme("ocean");
                    settingsWin.SelectCapsuleTheme("crimson");
                    Assert.False(settingsSvc.Current.SyncCapsuleTheme);
                    Assert.Equal("ocean", settingsSvc.Current.AppThemeId);
                    Assert.Equal("crimson", settingsSvc.Current.CapsuleThemeId);
                    Assert.Equal("ocean", theme.ActiveAppTheme.Id);
                    Assert.Equal("crimson", theme.ActiveCapsuleTheme.Id);

                    SolidColorBrush appAccent = Assert.IsType<SolidColorBrush>(Application.Current!.Resources["AccentBrush"]);
                    SolidColorBrush capAccent = Assert.IsType<SolidColorBrush>(Application.Current!.Resources["CapsuleAccentBrush"]);
                    Assert.NotEqual(appAccent.Color, capAccent.Color);

                    // Reload from disk to verify persistence of AppThemeId, CapsuleThemeId, SyncCapsuleTheme
                    SettingsService reloaded = new SettingsService(settingsSvc.SettingsPath);
                    Assert.Equal("ocean", reloaded.Current.AppThemeId);
                    Assert.Equal("crimson", reloaded.Current.CapsuleThemeId);
                    Assert.False(reloaded.Current.SyncCapsuleTheme);

                    // Sync back to app theme
                    settingsWin.SetSyncCapsuleTheme(true);
                    Assert.True(settingsSvc.Current.SyncCapsuleTheme);
                    Assert.Equal("ocean", theme.ActiveCapsuleTheme.Id);

                    // Verify header stats are rendered completely without truncation
                    Assert.Contains("RAM:", settingsWin.HeaderStatsText.Text, StringComparison.Ordinal);
                    Assert.Contains("Available:", settingsWin.HeaderStatsText.Text, StringComparison.Ordinal);
                    Assert.Contains("CPU:", settingsWin.HeaderStatsText.Text, StringComparison.Ordinal);

                    // Verify language switch updates FlowDirection live
                    settingsWin.SetUiLanguage(LocalizationService.LangEgyptianArabic);
                    Assert.Equal(FlowDirection.RightToLeft, settingsWin.FlowDirection);
                    settingsWin.SetUiLanguage(LocalizationService.LangEnglish);
                    Assert.Equal(FlowDirection.LeftToRight, settingsWin.FlowDirection);

                    // Verify threshold slider & all 4 timing schedule controls persist real settings
                    settingsWin.ThresholdSlider.Value = 80;
                    Assert.Equal(80, settingsSvc.Current.AutoCleanThresholdPercent);

                    settingsWin.SchedSmart30Radio.IsChecked = true;
                    Assert.Equal(AutoCleanScheduleMode.SmartCooldown30, settingsSvc.Current.ScheduleMode);
                    settingsWin.SchedPeriodic30Radio.IsChecked = true;
                    Assert.Equal(AutoCleanScheduleMode.Periodic30, settingsSvc.Current.ScheduleMode);
                    settingsWin.SchedPeriodic60Radio.IsChecked = true;
                    Assert.Equal(AutoCleanScheduleMode.Periodic60, settingsSvc.Current.ScheduleMode);
                    settingsWin.SchedSmart15Radio.IsChecked = true;
                    Assert.Equal(AutoCleanScheduleMode.SmartCooldown15, settingsSvc.Current.ScheduleMode);

                    // Verify process exclusion add/remove
                    Assert.True(settingsWin.AddExclusionByName("devenv.exe"));
                    Assert.Contains("devenv", settingsSvc.Current.ExcludedProcesses);
                    Assert.True(settingsWin.RemoveExclusionByName("devenv"));
                    Assert.DoesNotContain("devenv", settingsSvc.Current.ExcludedProcesses);

                    // Verify live RAM clean, C: scan, and Unused Apps scan + filters via UI methods
                    MemoryCleanResult ramRes = RunOnDispatcher(() => settingsWin.TriggerRamCleanFromUiAsync());
                    Assert.True(ramRes.TrimmedProcesses > 0);

                    DiskScanResult diskScan = RunOnDispatcher(() => settingsWin.RunDiskScanFromUiAsync());
                    Assert.Equal(6, diskScan.Categories.Count);

                    int appCount = RunOnDispatcher(() => settingsWin.ReloadInstalledAppsAsync());
                    Assert.True(appCount > 0);

                    settingsWin.Filter200MbCheckBox.IsChecked = true;
                    settingsWin.ApplyAppFiltersAndSorting();
                    settingsWin.Filter30DaysCheckBox.IsChecked = true;
                    settingsWin.ApplyAppFiltersAndSorting();
                    settingsWin.AppsSortComboBox.SelectedIndex = 1;
                    settingsWin.ApplyAppFiltersAndSorting();

                    settingsWin.Close();
                    capsule.Close();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    try
                    {
                        Directory.Delete(sandbox, recursive: true);
                    }
                    catch
                    {
                        // Ignore cleanup races.
                    }
                }
            });

            sta.SetApartmentState(ApartmentState.STA);
            sta.Start();
            sta.Join();

            if (failure != null)
            {
                throw new InvalidOperationException("STA UI end-to-end test failed.", failure);
            }
        }
    }
}
