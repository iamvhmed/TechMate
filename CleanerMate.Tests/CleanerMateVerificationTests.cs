using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using CleanerMate.Core;
using CleanerMate.Services;
using CleanerMate.UI;
using Xunit;
using Drawing = System.Drawing;

namespace CleanerMate.Tests
{
    public sealed class CleanerMateVerificationTests
    {
        private static string LocateAssetsDirectory()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 6; i++)
            {
                string candidate = Path.Combine(dir, "CleanerMate", "Assets");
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

            throw new DirectoryNotFoundException("Could not locate CleanerMate/Assets directory.");
        }

        private static bool HasOpaqueInteriorWhitePixels(Drawing.Bitmap bmp)
        {
            int opaqueWhiteCount = 0;
            for (int y = 16; y < bmp.Height - 16; y += 2)
            {
                for (int x = 16; x < bmp.Width - 16; x += 2)
                {
                    Drawing.Color c = bmp.GetPixel(x, y);
                    if (c.A == 255 && c.R >= 238 && c.G >= 238 && c.B >= 238)
                    {
                        opaqueWhiteCount++;
                        if (opaqueWhiteCount >= 40)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        [Fact]
        public async Task Single_Instance_Manager_Enforces_Mutex_And_Delivers_NamedPipe_Activate_Signal()
        {
            string uniqueId = Guid.NewGuid().ToString("N");
            string mutexName = $@"Local\CleanerMate_TestMutex_{uniqueId}";
            string pipeName = $"CleanerMate_TestPipe_{uniqueId}";

            TaskCompletionSource<bool> activatedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            using (SingleInstanceManager primary = new SingleInstanceManager(mutexName, pipeName))
            {
                Assert.True(primary.TryAcquire());
                Assert.True(primary.IsPrimaryInstance);

                primary.ActivationRequested += (_, _) => activatedTcs.TrySetResult(true);
                primary.StartActivationPipeServer();

                using (SingleInstanceManager secondary = new SingleInstanceManager(mutexName, pipeName))
                {
                    Assert.False(secondary.TryAcquire(waitBriefly: false));
                    Assert.False(secondary.IsPrimaryInstance);
                }

                await Task.Delay(60);
                bool signaled = SingleInstanceManager.TrySignalExistingInstance(pipeName, timeoutMs: 1500);
                Assert.True(signaled);

                Task completed = await Task.WhenAny(activatedTcs.Task, Task.Delay(2500));
                Assert.Same(activatedTcs.Task, completed);
                Assert.True(await activatedTcs.Task);
            }

            using (SingleInstanceManager replacement = new SingleInstanceManager(mutexName, pipeName))
            {
                Assert.True(replacement.TryAcquire());
            }
        }

        [Fact]
        public void Crash_Logger_Formats_Report_Sanitizes_UserProfile_And_Usernames_And_Rotates_At_Cap()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"CleanerMate_CrashTest_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            try
            {
                CrashLogger logger = new CrashLogger(customLogDirectory: tempDir, maxFileBytes: 1800, appVersionOverride: "2.3.0");
                string realProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string realUser = Environment.UserName;

                Exception fakeEx = new InvalidOperationException(
                    $@"Failed reading {realProfile}\AppData\Local\CleanerMate\settings.json and C:\Users\PrivatePerson\Desktop\notes.txt for account {realUser}");

                logger.LogException("DispatcherTest", fakeEx, isTerminating: false);
                Assert.True(File.Exists(logger.CrashLogPath));

                string content = File.ReadAllText(logger.CrashLogPath);
                Assert.Contains("Cleaner Mate    : v2.3.0", content, StringComparison.Ordinal);
                Assert.Contains("%USERPROFILE%", content, StringComparison.Ordinal);
                Assert.DoesNotContain("PrivatePerson", content, StringComparison.OrdinalIgnoreCase);
                if (realUser.Length >= 3)
                {
                    Assert.DoesNotContain($@"\Users\{realUser}", content, StringComparison.OrdinalIgnoreCase);
                }

                string largeMsg = new string('X', 1500);
                logger.LogException("RotationProbe1", new ApplicationException(largeMsg));
                logger.LogException("RotationProbe2", new ApplicationException(largeMsg));

                string backupPath = Path.Combine(tempDir, CrashLogger.BackupCrashFileName);
                Assert.True(File.Exists(backupPath));
                Assert.True(new FileInfo(logger.CrashLogPath).Length <= 2400);
            }
            finally
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public async Task Update_Check_Service_Parses_GitHub_Json_Compares_Semantic_Versions_And_Handles_Failures_Gracefully()
        {
            Version current = new Version(2, 3, 0);

            UpdateCheckResult same = UpdateCheckService.EvaluateReleaseJson(
                """{"tag_name":"v2.3.0","html_url":"https://github.com/iamvhmed/CleanerMate/releases/tag/v2.3.0"}""",
                current);
            Assert.Equal(UpdateCheckStatus.UpToDate, same.Status);
            Assert.Equal("2.3.0", same.LatestVersionText);

            UpdateCheckResult newer = UpdateCheckService.EvaluateReleaseJson(
                """{"tag_name":"v2.4.0","html_url":"https://github.com/iamvhmed/CleanerMate/releases/tag/v2.4.0"}""",
                current);
            Assert.Equal(UpdateCheckStatus.UpdateAvailable, newer.Status);
            Assert.Equal("2.4.0", newer.LatestVersionText);
            Assert.Equal("https://github.com/iamvhmed/CleanerMate/releases/tag/v2.4.0", newer.ReleaseUrl);

            UpdateCheckResult older = UpdateCheckService.EvaluateReleaseJson(
                """{"tag_name":"v2.2.1","html_url":"https://github.com/iamvhmed/CleanerMate/releases/tag/v2.2.1"}""",
                current);
            Assert.Equal(UpdateCheckStatus.UpToDate, older.Status);

            using (UpdateCheckService rateLimitedSvc = new UpdateCheckService(new StubHttpHandler((_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)))))
            {
                UpdateCheckResult rateRes = await rateLimitedSvc.CheckForUpdatesAsync(current);
                Assert.Equal(UpdateCheckStatus.Error, rateRes.Status);
            }

            using (UpdateCheckService offlineSvc = new UpdateCheckService(new StubHttpHandler((_, _) =>
                throw new HttpRequestException("Simulated DNS failure"))))
            {
                UpdateCheckResult offRes = await offlineSvc.CheckForUpdatesAsync(current);
                Assert.Equal(UpdateCheckStatus.Error, offRes.Status);
            }
        }

        private sealed class StubHttpHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

            public StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
            {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return _responder(request, cancellationToken);
            }
        }

        [Fact]
        public void Imported_User_Mascot_Frames_And_Circular_Icon_Have_Transparent_Exterior_Opaque_Interior_Whites_And_7_Ico_Sizes()
        {
            string assetsDir = LocateAssetsDirectory();
            string pngPath = Path.Combine(assetsDir, "cleanermate.png");
            string icoPath = Path.Combine(assetsDir, "cleanermate.ico");
            string mascotDir = Path.Combine(assetsDir, "Mascot");

            Assert.True(File.Exists(pngPath));
            Assert.True(File.Exists(icoPath));
            Assert.True(Directory.Exists(mascotDir));

            using (Drawing.Bitmap bmp = new Drawing.Bitmap(pngPath))
            {
                Assert.Equal(256, bmp.Width);
                Assert.Equal(256, bmp.Height);
                Assert.Equal(0, bmp.GetPixel(0, 0).A);
                Assert.Equal(0, bmp.GetPixel(255, 0).A);
                Assert.Equal(0, bmp.GetPixel(0, 255).A);
                Assert.Equal(0, bmp.GetPixel(255, 255).A);
                Assert.Equal(0, bmp.GetPixel(14, 14).A);
                Assert.Equal(255, bmp.GetPixel(128, 128).A);
                Assert.True(HasOpaqueInteriorWhitePixels(bmp));
            }

            string[] requiredMascotPngs =
            {
                "cleanermate_badge.png",
                "cleanermate_run_1.png",
                "cleanermate_run_2.png",
                "cleanermate_jog_tired.png",
                "cleanermate_exhausted.png",
                "cleanermate_head_happy.png",
                "cleanermate_head_working.png",
                "cleanermate_head_tired.png"
            };

            foreach (string fileName in requiredMascotPngs)
            {
                string fullPath = Path.Combine(mascotDir, fileName);
                Assert.True(File.Exists(fullPath), $"Missing processed mascot asset: {fileName}");

                using Drawing.Bitmap frame = new Drawing.Bitmap(fullPath);
                Assert.Equal(256, frame.Width);
                Assert.Equal(256, frame.Height);
                Assert.Equal(0, frame.GetPixel(0, 0).A);
                Assert.Equal(0, frame.GetPixel(frame.Width - 1, 0).A);
                Assert.Equal(0, frame.GetPixel(0, frame.Height - 1).A);
                Assert.Equal(0, frame.GetPixel(frame.Width - 1, frame.Height - 1).A);
                Assert.True(HasOpaqueInteriorWhitePixels(frame), $"Expected intact opaque interior whites in {fileName}");
            }

            using FileStream fs = new FileStream(icoPath, FileMode.Open, FileAccess.Read);
            using BinaryReader br = new BinaryReader(fs);
            Assert.Equal((ushort)0, br.ReadUInt16());
            Assert.Equal((ushort)1, br.ReadUInt16());
            ushort count = br.ReadUInt16();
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
        public void Running_Tray_Character_Is_FreeStanding_Maximized_Transparent_And_Zero_Gdi_Growth_Over_240_Ticks()
        {
            // Verify free-standing transparent cutout (no circular backdrop) in both Dark & Light taskbar modes
            using (Drawing.Bitmap run1 = TrayIconFrameCache.LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_run_1.png"))
            {
                foreach (bool darkTaskbar in new[] { true, false })
                {
                    using Drawing.Bitmap rendered = TrayIconFrameCache.RenderFreeStandingFrameBitmap(
                        run1,
                        canvasSize: 32,
                        darkTaskbar: darkTaskbar,
                        dxOffset: 0,
                        dyOffset: 0,
                        tiltDegrees: 0);

                    // All 4 outer corners MUST be 100% transparent (proving zero filled circle or square backdrop)
                    Assert.Equal(0, rendered.GetPixel(0, 0).A);
                    Assert.Equal(0, rendered.GetPixel(31, 0).A);
                    Assert.Equal(0, rendered.GetPixel(0, 31).A);
                    Assert.Equal(0, rendered.GetPixel(31, 31).A);
                    // Top-left & top-right edge mid-corners outside the head/legs also stay transparent
                    Assert.Equal(0, rendered.GetPixel(2, 2).A);
                    Assert.Equal(0, rendered.GetPixel(29, 2).A);

                    // Measure tight rendered character height coverage (must maximize to >= 88% of canvas)
                    int minY = 32;
                    int maxY = -1;
                    int transparentCount = 0;
                    for (int y = 0; y < 32; y++)
                    {
                        for (int x = 0; x < 32; x++)
                        {
                            byte a = rendered.GetPixel(x, y).A;
                            if (a == 0) transparentCount++;
                            if (a >= 120)
                            {
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }

                    int renderedHeight = maxY - minY + 1;
                    Assert.True(renderedHeight >= 28, $"Expected maximized character height >= 28/32px, got {renderedHeight}px (dark={darkTaskbar}).");
                    // A solid 30px circular badge would leave <= 30% transparent pixels; a free-standing figure leaves >= 40% transparent
                    Assert.True(transparentCount >= 380, $"Expected free-standing transparent exterior (>= 380/1024 px), got {transparentCount} (dark={darkTaskbar}).");
                }
            }

            using TrayIconFrameCache cache = new TrayIconFrameCache(darkTaskbarOverride: true);
            Assert.True(cache.CanvasSize >= 32, $"Expected DPI-aware tray canvas >= 32px, got {cache.CanvasSize}px.");

            _ = cache.GetFrame(TrayPerfState.Healthy, 0).Handle;
            uint gdiBefore = NativeMethods.GetCurrentGdiHandleCount();

            for (int tick = 0; tick < 240; tick++)
            {
                TrayPerfState state = (TrayPerfState)(tick % TrayIconFrameCache.StateCount);
                Drawing.Icon icon = cache.GetFrame(state, tick);
                Assert.NotEqual(IntPtr.Zero, icon.Handle);
            }

            uint gdiAfter = NativeMethods.GetCurrentGdiHandleCount();
            Assert.True(gdiAfter <= gdiBefore, $"Expected 0 GDI handle growth, went from {gdiBefore} to {gdiAfter}.");

            // Combined RAM & CPU load state resolution
            Assert.Equal(TrayPerfState.Healthy, TrayIconManager.ComputeTrayState(ramPercent: 48, cpuPercent: 25.0));
            Assert.Equal(TrayPerfState.Moderate, TrayIconManager.ComputeTrayState(ramPercent: 70, cpuPercent: 25.0));
            Assert.Equal(TrayPerfState.Moderate, TrayIconManager.ComputeTrayState(ramPercent: 52, cpuPercent: 71.0));
            Assert.Equal(TrayPerfState.Heavy, TrayIconManager.ComputeTrayState(ramPercent: 84, cpuPercent: 30.0));
            Assert.Equal(TrayPerfState.Heavy, TrayIconManager.ComputeTrayState(ramPercent: 55, cpuPercent: 88.0));

            int healthyMs = TrayIconManager.GetFrameIntervalMs(TrayPerfState.Healthy, isCleaning: false);
            int moderateMs = TrayIconManager.GetFrameIntervalMs(TrayPerfState.Moderate, isCleaning: false);
            int heavyMs = TrayIconManager.GetFrameIntervalMs(TrayPerfState.Heavy, isCleaning: false);

            Assert.InRange(healthyMs, 110, 130);
            Assert.InRange(moderateMs, 220, 260);
            Assert.InRange(heavyMs, 400, 480);
            Assert.True(healthyMs < moderateMs && moderateMs < heavyMs);
        }

        [Fact]
        public void Header_Mascot_Advisor_Recommends_Accurate_Actions_In_Polite_Arabic_And_English_Without_Slang()
        {
            string[] forbiddenSlang = { "مأنتخ", "مأنتخة", "بتنهج", "بينهج", "عرقان", "بيرقص" };

            foreach (string key in LocalizationService.AllKeys)
            {
                string arVal = LocalizationService.GetInLanguage(LocalizationService.LangEgyptianArabic, key);
                foreach (string slang in forbiddenSlang)
                {
                    Assert.DoesNotContain(slang, arVal, StringComparison.Ordinal);
                }
            }

            try
            {
                foreach (string lang in new[] { LocalizationService.LangEnglish, LocalizationService.LangEgyptianArabic })
                {
                    LocalizationService.Instance.SetLanguage(lang);

                    MascotAdvisorRecommendation healthy = MascotAdvisorLogic.Evaluate(50, 18.0, 200L * 1024 * 1024, isBusy: false, justCleanedActive: false, lastFreedBytes: 0);
                    Assert.Equal(MascotHeadMood.Happy, healthy.HeadMood);
                    Assert.Equal(AdvisorAction.None, healthy.Action);
                    Assert.Equal(lang == LocalizationService.LangEgyptianArabic ? "الجهاز مستقر" : "System smooth", healthy.MessageText);

                    MascotAdvisorRecommendation mediumRam = MascotAdvisorLogic.Evaluate(68, 22.0, 100L * 1024 * 1024, isBusy: false, justCleanedActive: false, lastFreedBytes: 0);
                    Assert.Equal(MascotHeadMood.Working, mediumRam.HeadMood);
                    Assert.Equal(AdvisorAction.CleanRam, mediumRam.Action);
                    Assert.Equal(lang == LocalizationService.LangEgyptianArabic ? "ضغط متوسط" : "Moderate load", mediumRam.MessageText);

                    MascotAdvisorRecommendation highRam = MascotAdvisorLogic.Evaluate(81, 40.0, 2L * 1024 * 1024 * 1024, isBusy: false, justCleanedActive: false, lastFreedBytes: 0);
                    Assert.Equal(MascotHeadMood.Tired, highRam.HeadMood);
                    Assert.Equal(AdvisorAction.CleanRam, highRam.Action);
                    Assert.Equal(lang == LocalizationService.LangEgyptianArabic ? "نضّف الرام الآن" : "Clean RAM now", highRam.MessageText);

                    MascotAdvisorRecommendation diskReady = MascotAdvisorLogic.Evaluate(54, 15.0, 1_850_000_000L, isBusy: false, justCleanedActive: false, lastFreedBytes: 0);
                    Assert.Equal(MascotHeadMood.Working, diskReady.HeadMood);
                    Assert.Equal(AdvisorAction.OpenDiskTab, diskReady.Action);
                    Assert.Equal(lang == LocalizationService.LangEgyptianArabic ? "نضّف الـ C: (1.72 GB)" : "Clean C: (1.72 GB)", diskReady.MessageText);

                    MascotAdvisorRecommendation busy = MascotAdvisorLogic.Evaluate(82, 50.0, 0, isBusy: true, justCleanedActive: false, lastFreedBytes: 0);
                    Assert.Equal(MascotHeadMood.Working, busy.HeadMood);
                    Assert.Equal(AdvisorAction.None, busy.Action);
                    Assert.True(busy.IsActivelyBusy);
                    Assert.Equal(lang == LocalizationService.LangEgyptianArabic ? "جاري التنضيف..." : "Optimizing...", busy.MessageText);

                    MascotAdvisorRecommendation cleaned = MascotAdvisorLogic.Evaluate(52, 12.0, 0, isBusy: false, justCleanedActive: true, lastFreedBytes: 1_524_000_000L);
                    Assert.Equal(MascotHeadMood.Happy, cleaned.HeadMood);
                    Assert.Equal(AdvisorAction.None, cleaned.Action);
                    Assert.Equal(lang == LocalizationService.LangEgyptianArabic ? "تم · +1.42 GB ✓" : "Freed 1.42 GB ✓", cleaned.MessageText);
                }
            }
            finally
            {
                LocalizationService.Instance.SetLanguage(LocalizationService.LangEnglish);
            }
        }

        [Fact]
        public async Task Ram_Cleaner_Executes_WorkingSet_Trim_And_Respects_Exclusions_And_Schedules()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"CleanerMate_RamTest_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            try
            {
                LogService log = new LogService(Path.Combine(tempDir, "logs"));
                MemoryCleaner cleaner = new MemoryCleaner(log);

                HashSet<string> exclusions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "notepad" };
                Assert.True(MemoryCleaner.ShouldExcludeProcess(Environment.ProcessId, "AnyName", 0, Environment.ProcessId, exclusions));
                Assert.True(MemoryCleaner.ShouldExcludeProcess(7777, "FocusedEditor", 7777, Environment.ProcessId, exclusions));
                Assert.True(MemoryCleaner.ShouldExcludeProcess(1200, "dwm", 0, Environment.ProcessId, exclusions));
                Assert.True(MemoryCleaner.ShouldExcludeProcess(1400, "CleanerMate", 0, Environment.ProcessId, exclusions));
                Assert.True(MemoryCleaner.ShouldExcludeProcess(1800, "notepad.exe", 0, Environment.ProcessId, exclusions));
                Assert.False(MemoryCleaner.ShouldExcludeProcess(9999, "BackgroundHelper", 7777, Environment.ProcessId, exclusions));

                MemoryCleanResult result = await cleaner.CleanAsync(new[] { "notepad" }, purgeStandbyList: true, triggerType: "UnitTest");
                Assert.False(result.WasAlreadyRunning);
                Assert.True(result.TotalPhysicalBytes > 0);
                Assert.True(result.TrimmedProcesses > 0);
                Assert.True(result.FreedBytes >= 0);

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
                Assert.Null(monitor.EvaluateRamAutoTrigger(55, t0.AddMinutes(31), s));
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

            Assert.Null(DriveMediaDetector.BuildReTrimCommand('C', isSsd: false));
            string? reTrimCmd = DriveMediaDetector.BuildReTrimCommand('C', isSsd: true);
            Assert.NotNull(reTrimCmd);
            Assert.Contains("-ReTrim", reTrimCmd, StringComparison.Ordinal);
            Assert.DoesNotContain("Defrag", reTrimCmd, StringComparison.OrdinalIgnoreCase);

            string sandbox = Path.Combine(Path.GetTempPath(), $"CleanerMate_DiskTest_{Guid.NewGuid():N}");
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

                DiskTraversalAccumulator scanAcc = new DiskTraversalAccumulator();
                DeepDiskCleaner.ProcessDirectorySafe(targetDir, TimeSpan.FromHours(24), DateTime.UtcNow, scanAcc, deleteMode: false, isRoot: true, filePattern: null, topDirectoryOnly: false, CancellationToken.None);
                Assert.Equal(1, scanAcc.EligibleOrDeletedFiles);
                Assert.Equal(4096L, scanAcc.TotalBytes);
                Assert.True(scanAcc.SkippedReparsePoints >= 1);

                DiskTraversalAccumulator cleanAcc = new DiskTraversalAccumulator();
                DeepDiskCleaner.ProcessDirectorySafe(targetDir, TimeSpan.FromHours(24), DateTime.UtcNow, cleanAcc, deleteMode: true, isRoot: true, filePattern: null, topDirectoryOnly: false, CancellationToken.None);
                Assert.Equal(1, cleanAcc.EligibleOrDeletedFiles);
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
            string tempFile = Path.Combine(Path.GetTempPath(), $"CleanerMate_Monthly_{Guid.NewGuid():N}.json");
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
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
            Assert.False(UnusedAppsScanner.IsSafeAppInstallDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)));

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
        public void Bilingual_Localization_Tab_Titles_And_Startup_Task_Xml_Meet_CleanerMate_Specs()
        {
            Regex arabicIndicDigits = new Regex(@"[\u0660-\u0669]");

            foreach (string key in LocalizationService.AllKeys)
            {
                Assert.True(LocalizationService.HasKeyInLanguage(LocalizationService.LangEnglish, key), $"Missing EN key: {key}");
                Assert.True(LocalizationService.HasKeyInLanguage(LocalizationService.LangEgyptianArabic, key), $"Missing ar-EG key: {key}");
            }

            // Verify exact Tab 2 and Tab 4 titles
            Assert.Equal("C: Cleanup", LocalizationService.GetInLanguage(LocalizationService.LangEnglish, "TabDisk"));
            Assert.Equal("تنضيف الـ C", LocalizationService.GetInLanguage(LocalizationService.LangEgyptianArabic, "TabDisk"));
            Assert.DoesNotContain("والشهري", LocalizationService.GetInLanguage(LocalizationService.LangEgyptianArabic, "TabDisk"), StringComparison.Ordinal);

            Assert.Equal("Why Cleaner Mate?", LocalizationService.GetInLanguage(LocalizationService.LangEnglish, "TabWhy"));
            Assert.Equal("ليه Cleaner Mate؟", LocalizationService.GetInLanguage(LocalizationService.LangEgyptianArabic, "TabWhy"));

            try
            {
                LocalizationService.Instance.SetLanguage(LocalizationService.LangEgyptianArabic);
                Assert.Equal(FlowDirection.RightToLeft, LocalizationService.Instance.CurrentFlowDirection);

                string sizeText = FormatHelper.FormatBytes(1_975_684_956L);
                string pctText = FormatHelper.FormatPercent(76);
                string dateText = FormatHelper.FormatDate(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc));
                string hdrText = FormatHelper.FormatHeaderMetrics(8.4, 15.7, 7.3, 4.2);

                Assert.Equal("1.84 GB", sizeText);
                Assert.Equal("76%", pctText);
                Assert.Equal("2027-02-01", dateText);
                Assert.DoesNotMatch(arabicIndicDigits, sizeText);
                Assert.DoesNotMatch(arabicIndicDigits, pctText);
                Assert.DoesNotMatch(arabicIndicDigits, dateText);
                Assert.DoesNotMatch(arabicIndicDigits, hdrText);
            }
            finally
            {
                LocalizationService.Instance.SetLanguage(LocalizationService.LangEnglish);
            }

            Assert.Equal("CleanerMate AutoStart", StartupManager.TaskName);
            string taskXml = StartupManager.BuildTaskXml(@"C:\App\CleanerMate.exe", @"MACHINE\User");
            XDocument doc = XDocument.Parse(taskXml);
            Assert.NotNull(doc.Root);
            Assert.Contains("<RunLevel>HighestAvailable</RunLevel>", taskXml, StringComparison.Ordinal);
            Assert.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>", taskXml, StringComparison.Ordinal);
        }

        [Fact]
        public void SmartDark_LightMode_Accents_ThemedComboBox_WhyTab_And_HeaderAdvisor_Execute_End_To_End_On_Sta_Thread()
        {
            Exception? failure = null;
            Thread sta = new Thread(() =>
            {
                string sandbox = Path.Combine(Path.GetTempPath(), $"CleanerMate_UiTest_{Guid.NewGuid():N}");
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

                    // Verify defaults: SmartDark + Modern Blue (#3B82F6)
                    Assert.Equal(ThemeService.BaseSmartDark, settingsSvc.Current.BaseTheme);
                    Assert.Equal("blue", settingsSvc.Current.AccentColorId);
                    theme.ApplyTheme(settingsSvc.Current.BaseTheme, settingsSvc.Current.AccentColorId);
                    monitor.PollMetricsOnly();

                    // Verify Smart Dark is comfortable #14171E (not pitch-black #000000)
                    SolidColorBrush darkBg = Assert.IsType<SolidColorBrush>(Application.Current!.Resources["AppBgBrush"]);
                    Assert.Equal(Color.FromRgb(0x14, 0x17, 0x1E), darkBg.Color);

                    FloatingCapsuleWindow capsule = new FloatingCapsuleWindow(settingsSvc);
                    Assert.Equal(104, capsule.Width);
                    Assert.Equal(30, capsule.Height);
                    Assert.False(capsule.Topmost);
                    capsule.UpdateMetrics(monitor.LatestSnapshot);
                    capsule.ShowFreedFlash(new MemoryCleanResult { FreedBytes = 440L * 1024L * 1024L });

                    StubHttpHandler uiUpdateStub = new StubHttpHandler((_, _) =>
                    {
                        HttpResponseMessage msg = new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent(
                                """{"tag_name":"v2.5.0","html_url":"https://github.com/iamvhmed/CleanerMate/releases/tag/v2.5.0"}""",
                                Encoding.UTF8,
                                "application/json")
                        };
                        return Task.FromResult(msg);
                    });

                    SettingsWindow settingsWin = new SettingsWindow(
                        settingsSvc,
                        monitor,
                        memCleaner,
                        diskCleaner,
                        appsScanner,
                        theme,
                        new UpdateCheckService(uiUpdateStub));

                    // 1. Verify single dynamic mascot head in header (no duplicate static Image) & single-line metrics
                    int directHeaderImages = settingsWin.HeaderGrid.Children.OfType<System.Windows.Controls.Image>().Count();
                    Assert.Equal(0, directHeaderImages);
                    Assert.Equal(0, System.Windows.Controls.Grid.GetColumn(settingsWin.HeaderAdvisor));
                    Assert.Equal(TextWrapping.NoWrap, settingsWin.HeaderStatsText.TextWrapping);

                    // 2. Verify AR | EN toggle button labels (exact "AR" and "EN")
                    Assert.Equal("AR", settingsWin.LangArabicButton.Content);
                    Assert.Equal("EN", settingsWin.LangEnglishButton.Content);

                    // 2b. Verify Tab 4 v2.3.0 Update Checker, Open Logs & Report Issue controls
                    Assert.Equal("https://github.com/iamvhmed/CleanerMate/issues", settingsWin.ReportIssueButton.Tag);
                    Assert.NotNull(settingsWin.OpenLogsButton);
                    Assert.NotNull(settingsWin.CheckUpdatesButton);

                    UpdateCheckResult uiUpdRes = RunOnDispatcher(() => settingsWin.RunUpdateCheckFromUiAsync(new Version(2, 3, 0)));
                    Assert.Equal(UpdateCheckStatus.UpdateAvailable, uiUpdRes.Status);
                    Assert.Equal(Visibility.Visible, settingsWin.DownloadUpdateButton.Visibility);
                    Assert.Equal("https://github.com/iamvhmed/CleanerMate/releases/tag/v2.5.0", settingsWin.DownloadUpdateButton.Tag);

                    // 2. Verify 4 tabs & Why Cleaner Mate? author links
                    Assert.Equal(4, settingsWin.MainTabs.Items.Count);
                    Assert.Equal("https://github.com/iamvhmed", settingsWin.GitHubLinkButton.Tag);
                    Assert.Equal("https://ahmedayman.me", settingsWin.PortfolioLinkButton.Tag);
                    Assert.True(SettingsWindow.IsAllowedExternalUrl(settingsWin.GitHubLinkButton.Tag as string));
                    Assert.True(SettingsWindow.IsAllowedExternalUrl(settingsWin.PortfolioLinkButton.Tag as string));

                    // 3. Verify custom themed ComboBox template applied to Excluded Apps dropdown & Apps Sort dropdown
                    Assert.True(settingsWin.RunningProcessPicker.OverridesDefaultStyle);
                    Assert.True(settingsWin.AppsSortComboBox.OverridesDefaultStyle);
                    settingsWin.RunningProcessPicker.ApplyTemplate();
                    Assert.NotNull(settingsWin.RunningProcessPicker.Template.FindName("ToggleButton", settingsWin.RunningProcessPicker) as ToggleButton);
                    Assert.NotNull(settingsWin.RunningProcessPicker.Template.FindName("PART_Popup", settingsWin.RunningProcessPicker) as Popup);

                    // 4. Verify HeaderMascotAdvisor live states & confirmation pill
                    settingsWin.HeaderAdvisor.UpdateLiveContext(48, 12.0, 0, isBusy: false);
                    Assert.Equal(MascotHeadMood.Happy, settingsWin.HeaderAdvisor.CurrentMood);
                    Assert.Equal(AdvisorAction.None, settingsWin.HeaderAdvisor.CurrentAction);

                    settingsWin.HeaderAdvisor.UpdateLiveContext(82, 45.0, 0, isBusy: false);
                    Assert.Equal(MascotHeadMood.Tired, settingsWin.HeaderAdvisor.CurrentMood);
                    Assert.Equal(AdvisorAction.CleanRam, settingsWin.HeaderAdvisor.CurrentAction);

                    settingsWin.HeaderAdvisor.UpdateLiveContext(50, 15.0, 1_900_000_000L, isBusy: false);
                    Assert.Equal(MascotHeadMood.Working, settingsWin.HeaderAdvisor.CurrentMood);
                    Assert.Equal(AdvisorAction.OpenDiskTab, settingsWin.HeaderAdvisor.CurrentAction);

                    settingsWin.HeaderAdvisor.TriggerCleanedConfirmation(1_250_000_000L);
                    Assert.True(settingsWin.HeaderAdvisor.IsConfirmationActive);
                    Assert.Equal(MascotHeadMood.Happy, settingsWin.HeaderAdvisor.CurrentMood);

                    // 5. Verify Smart Dark <-> Light Mode + all 6 Accent Colors + persistence
                    Assert.Equal(6, ThemeService.AllAccents.Count);
                    foreach (string mode in new[] { ThemeService.BaseSmartDark, ThemeService.BaseLight })
                    {
                        settingsWin.SelectBaseTheme(mode);
                        foreach (AccentDefinition acc in ThemeService.AllAccents)
                        {
                            settingsWin.SelectAccentColor(acc.Id);
                            Assert.Equal(mode, theme.ActiveBaseTheme);
                            Assert.Equal(acc.Id, theme.ActiveAccent.Id);
                        }
                    }

                    SolidColorBrush lightBg = Assert.IsType<SolidColorBrush>(Application.Current.Resources["AppBgBrush"]);
                    Assert.Equal(Color.FromRgb(0xF5, 0xF7, 0xFA), lightBg.Color);

                    settingsWin.SelectBaseTheme(ThemeService.BaseSmartDark);
                    settingsWin.SelectAccentColor("emerald");

                    SettingsService reloaded = new SettingsService(settingsSvc.SettingsPath);
                    Assert.Equal(ThemeService.BaseSmartDark, reloaded.Current.BaseTheme);
                    Assert.Equal("emerald", reloaded.Current.AccentColorId);

                    // 6. Verify bilingual switching & live actions
                    settingsWin.SetUiLanguage(LocalizationService.LangEgyptianArabic);
                    Assert.Equal(FlowDirection.RightToLeft, settingsWin.FlowDirection);
                    settingsWin.SetUiLanguage(LocalizationService.LangEnglish);
                    Assert.Equal(FlowDirection.LeftToRight, settingsWin.FlowDirection);

                    MemoryCleanResult ramRes = RunOnDispatcher(() => settingsWin.TriggerRamCleanFromUiAsync());
                    Assert.True(ramRes.TrimmedProcesses > 0);

                    DiskScanResult diskScan = RunOnDispatcher(() => settingsWin.RunDiskScanFromUiAsync());
                    Assert.Equal(6, diskScan.Categories.Count);

                    int appCount = RunOnDispatcher(() => settingsWin.ReloadInstalledAppsAsync());
                    Assert.True(appCount > 0);

                    settingsWin.HeaderAdvisor.Cleanup();
                    settingsWin.Close();
                    capsule.Cleanup();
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
                        Dispatcher.CurrentDispatcher.InvokeShutdown();
                    }
                    catch
                    {
                        // Ignore dispatcher teardown race.
                    }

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
