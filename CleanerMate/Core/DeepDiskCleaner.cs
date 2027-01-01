using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using CleanerMate.Services;

namespace CleanerMate.Core
{
    public enum DiskCleanCategory
    {
        UserAndWindowsTemp = 0,
        WindowsUpdateCache = 1,
        DeliveryOptimization = 2,
        ErrorReportsAndLogs = 3,
        ShaderAndThumbCache = 4,
        ComponentStoreAndTrim = 5
    }

    public sealed class CategoryScanSummary
    {
        public DiskCleanCategory Category { get; init; }
        public long ReclaimableBytes { get; init; }
        public int EligibleFileCount { get; init; }
        public bool IsSystemTaskOnly { get; init; }
    }

    public sealed class DiskScanResult
    {
        public IReadOnlyList<CategoryScanSummary> Categories { get; init; } = Array.Empty<CategoryScanSummary>();
        public long TotalReclaimableBytes => Categories.Sum(c => c.ReclaimableBytes);
        public int TotalEligibleFiles => Categories.Sum(c => c.EligibleFileCount);
    }

    public sealed class DiskCleanResult
    {
        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
        public string TriggerType { get; init; } = string.Empty;
        public int DeletedFiles { get; init; }
        public int DeletedDirectories { get; init; }
        public int SkippedLockedOrDenied { get; init; }
        public int SkippedRecentFiles { get; init; }
        public int SkippedReparsePoints { get; init; }
        public long FreedBytes { get; init; }
        public bool DismExecuted { get; init; }
        public bool ReTrimExecuted { get; init; }
        public bool WasAlreadyRunning { get; init; }
    }

    internal sealed class DiskTraversalAccumulator
    {
        public int EligibleOrDeletedFiles;
        public int DeletedDirectories;
        public int SkippedLockedOrDenied;
        public int SkippedRecentFiles;
        public int SkippedReparsePoints;
        public long TotalBytes;
    }

    internal readonly record struct CleanPathSpec(
        string DirectoryPath,
        TimeSpan MinAge,
        string? FilePattern = null,
        bool TopDirectoryOnly = false);

    /// <summary>
    /// Deep safe C: storage scanner and cleaner.
    /// Strictly protects Downloads, Recycle Bin, personal user folders, browser credentials/sessions,
    /// and NTFS symlinks/junctions (ReparsePoint). Never defragments SSDs.
    /// </summary>
    public sealed class DeepDiskCleaner
    {
        private static readonly TimeSpan TempMinAge = TimeSpan.FromHours(24);
        private static readonly TimeSpan CacheMinAge = TimeSpan.FromHours(6);
        private static readonly TimeSpan SystemLogsMinAge = TimeSpan.FromDays(7);

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly LogService _logService;
        private volatile bool _isBusy;

        public DeepDiskCleaner(LogService logService)
        {
            _logService = logService;
        }

        public bool IsBusy => _isBusy;

        public static IReadOnlyList<DiskCleanCategory> DefaultQuickCategories { get; } = new[]
        {
            DiskCleanCategory.UserAndWindowsTemp,
            DiskCleanCategory.WindowsUpdateCache,
            DiskCleanCategory.DeliveryOptimization,
            DiskCleanCategory.ErrorReportsAndLogs,
            DiskCleanCategory.ShaderAndThumbCache
        };

        public static IReadOnlyList<DiskCleanCategory> AllMonthlyCategories { get; } = new[]
        {
            DiskCleanCategory.UserAndWindowsTemp,
            DiskCleanCategory.WindowsUpdateCache,
            DiskCleanCategory.DeliveryOptimization,
            DiskCleanCategory.ErrorReportsAndLogs,
            DiskCleanCategory.ShaderAndThumbCache,
            DiskCleanCategory.ComponentStoreAndTrim
        };

        /// <summary>
        /// Hard safety boundary: returns true if a path points to or inside Downloads,
        /// Recycle Bin, personal document libraries, or browser profile/session directories.
        /// </summary>
        public static bool IsForbiddenPath(string? candidatePath)
        {
            if (string.IsNullOrWhiteSpace(candidatePath))
            {
                return true;
            }

            string full;
            try
            {
                full = Path.GetFullPath(candidatePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return true;
            }

            if (full.Length <= 3) // Drive root such as "C:"
            {
                return true;
            }

            // Never touch Recycle Bin or volume metadata on any drive
            if (full.Contains(@"$Recycle.Bin", StringComparison.OrdinalIgnoreCase) ||
                full.Contains(@"\Recycler", StringComparison.OrdinalIgnoreCase) ||
                full.Contains(@"System Volume Information", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] protectedFolders =
            {
                !string.IsNullOrWhiteSpace(userProfile) ? Path.Combine(userProfile, "Downloads") : string.Empty,
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
                Environment.GetFolderPath(Environment.SpecialFolder.Favorites)
            };

            foreach (string pf in protectedFolders)
            {
                if (string.IsNullOrWhiteSpace(pf))
                {
                    continue;
                }

                string normPf = Path.GetFullPath(pf).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (full.Equals(normPf, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(normPf + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // Never touch browser passwords, cookies, sessions, or user profiles
            string[] browserSegments =
            {
                @"\Google\Chrome\User Data",
                @"\Microsoft\Edge\User Data",
                @"\BraveSoftware\Brave-Browser\User Data",
                @"\Mozilla\Firefox\Profiles",
                @"\Opera Software\Opera Stable",
                @"\Vivaldi\User Data"
            };

            foreach (string seg in browserSegments)
            {
                if (full.Contains(seg, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // Never touch Windows Prefetch (used read-only by UnusedAppsScanner)
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(winDir))
            {
                string prefetch = Path.Combine(winDir, "Prefetch");
                if (full.Equals(prefetch, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(prefetch + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        internal static IReadOnlyList<CleanPathSpec> GetSpecsForCategory(DiskCleanCategory category)
        {
            string userTemp = Path.GetTempPath();
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

            List<CleanPathSpec> specs = new List<CleanPathSpec>();

            switch (category)
            {
                case DiskCleanCategory.UserAndWindowsTemp:
                    if (!string.IsNullOrWhiteSpace(userTemp))
                    {
                        specs.Add(new CleanPathSpec(userTemp, TempMinAge));
                    }
                    if (!string.IsNullOrWhiteSpace(winDir))
                    {
                        specs.Add(new CleanPathSpec(Path.Combine(winDir, "Temp"), TempMinAge));
                    }
                    break;

                case DiskCleanCategory.WindowsUpdateCache:
                    if (!string.IsNullOrWhiteSpace(winDir))
                    {
                        specs.Add(new CleanPathSpec(Path.Combine(winDir, "SoftwareDistribution", "Download"), TempMinAge));
                    }
                    break;

                case DiskCleanCategory.DeliveryOptimization:
                    if (!string.IsNullOrWhiteSpace(winDir))
                    {
                        specs.Add(new CleanPathSpec(
                            Path.Combine(winDir, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache"),
                            CacheMinAge));
                        specs.Add(new CleanPathSpec(
                            Path.Combine(winDir, "SoftwareDistribution", "DeliveryOptimization"),
                            CacheMinAge));
                    }
                    break;

                case DiskCleanCategory.ErrorReportsAndLogs:
                    if (!string.IsNullOrWhiteSpace(localApp))
                    {
                        specs.Add(new CleanPathSpec(Path.Combine(localApp, "CrashDumps"), TempMinAge));
                    }
                    if (!string.IsNullOrWhiteSpace(programData))
                    {
                        specs.Add(new CleanPathSpec(Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportQueue"), TempMinAge));
                        specs.Add(new CleanPathSpec(Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportArchive"), TempMinAge));
                        specs.Add(new CleanPathSpec(Path.Combine(programData, "Microsoft", "Windows", "WER", "Temp"), TempMinAge));
                    }
                    if (!string.IsNullOrWhiteSpace(winDir))
                    {
                        specs.Add(new CleanPathSpec(Path.Combine(winDir, "Minidump"), SystemLogsMinAge));
                        specs.Add(new CleanPathSpec(Path.Combine(winDir, "Logs", "CBS"), SystemLogsMinAge, "*.log", TopDirectoryOnly: true));
                    }
                    break;

                case DiskCleanCategory.ShaderAndThumbCache:
                    if (!string.IsNullOrWhiteSpace(localApp))
                    {
                        specs.Add(new CleanPathSpec(Path.Combine(localApp, "D3DSCache"), CacheMinAge));
                        specs.Add(new CleanPathSpec(Path.Combine(localApp, "NVIDIA", "DXCache"), CacheMinAge));
                        specs.Add(new CleanPathSpec(Path.Combine(localApp, "NVIDIA", "GLCache"), CacheMinAge));
                        specs.Add(new CleanPathSpec(Path.Combine(localApp, "AMD", "DxCache"), CacheMinAge));
                        specs.Add(new CleanPathSpec(Path.Combine(localApp, "AMD", "DxcCache"), CacheMinAge));
                        specs.Add(new CleanPathSpec(Path.Combine(localApp, "Intel", "ShaderCache"), CacheMinAge));
                        specs.Add(new CleanPathSpec(
                            Path.Combine(localApp, "Microsoft", "Windows", "Explorer"),
                            TimeSpan.Zero,
                            "thumbcache_*.db",
                            TopDirectoryOnly: true));
                    }
                    break;
            }

            return specs;
        }

        public async Task<DiskScanResult> ScanAsync(
            IReadOnlyCollection<DiskCleanCategory> categories,
            CancellationToken cancellationToken = default)
        {
            return await Task.Run(() =>
            {
                DateTime utcNow = DateTime.UtcNow;
                List<CategoryScanSummary> list = new List<CategoryScanSummary>();

                foreach (DiskCleanCategory category in categories.Distinct())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (category == DiskCleanCategory.ComponentStoreAndTrim)
                    {
                        list.Add(new CategoryScanSummary
                        {
                            Category = category,
                            ReclaimableBytes = 0,
                            EligibleFileCount = 0,
                            IsSystemTaskOnly = true
                        });
                        continue;
                    }

                    DiskTraversalAccumulator acc = new DiskTraversalAccumulator();
                    foreach (CleanPathSpec spec in GetSpecsForCategory(category))
                    {
                        ProcessDirectorySafe(
                            spec.DirectoryPath,
                            spec.MinAge,
                            utcNow,
                            acc,
                            deleteMode: false,
                            isRoot: true,
                            spec.FilePattern,
                            spec.TopDirectoryOnly,
                            cancellationToken);
                    }

                    list.Add(new CategoryScanSummary
                    {
                        Category = category,
                        ReclaimableBytes = acc.TotalBytes,
                        EligibleFileCount = acc.EligibleOrDeletedFiles
                    });
                }

                return new DiskScanResult { Categories = list };
            }, cancellationToken).ConfigureAwait(false);
        }

        public async Task<DiskCleanResult> CleanAsync(
            IReadOnlyCollection<DiskCleanCategory> categories,
            string triggerType,
            IProgress<string>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            {
                return new DiskCleanResult
                {
                    TimestampUtc = DateTime.UtcNow,
                    TriggerType = triggerType,
                    WasAlreadyRunning = true
                };
            }

            _isBusy = true;
            try
            {
                return await Task.Run(() =>
                {
                    DateTime utcNow = DateTime.UtcNow;
                    DiskTraversalAccumulator acc = new DiskTraversalAccumulator();
                    HashSet<DiskCleanCategory> selected = new HashSet<DiskCleanCategory>(categories);

                    foreach (DiskCleanCategory cat in selected)
                    {
                        if (cat == DiskCleanCategory.ComponentStoreAndTrim)
                        {
                            continue;
                        }

                        cancellationToken.ThrowIfCancellationRequested();
                        progress?.Report(cat.ToString());

                        foreach (CleanPathSpec spec in GetSpecsForCategory(cat))
                        {
                            ProcessDirectorySafe(
                                spec.DirectoryPath,
                                spec.MinAge,
                                utcNow,
                                acc,
                                deleteMode: true,
                                isRoot: true,
                                spec.FilePattern,
                                spec.TopDirectoryOnly,
                                cancellationToken);
                        }
                    }

                    bool dismRan = false;
                    bool reTrimRan = false;

                    if (selected.Contains(DiskCleanCategory.ComponentStoreAndTrim) &&
                        PrivilegeManager.IsProcessElevated())
                    {
                        long freeBefore = GetDriveAvailableFreeBytes("C:\\");

                        progress?.Report("DISM Component Cleanup");
                        dismRan = RunDismStartComponentCleanup(cancellationToken);

                        if (DriveMediaDetector.IsDriveSsd('C'))
                        {
                            progress?.Report("SSD ReTrim");
                            reTrimRan = RunSsdReTrim('C', cancellationToken);
                        }

                        long freeAfter = GetDriveAvailableFreeBytes("C:\\");
                        if (freeAfter > freeBefore)
                        {
                            acc.TotalBytes += (freeAfter - freeBefore);
                        }
                    }

                    DiskCleanResult result = new DiskCleanResult
                    {
                        TimestampUtc = DateTime.UtcNow,
                        TriggerType = triggerType,
                        DeletedFiles = acc.EligibleOrDeletedFiles,
                        DeletedDirectories = acc.DeletedDirectories,
                        SkippedLockedOrDenied = acc.SkippedLockedOrDenied,
                        SkippedRecentFiles = acc.SkippedRecentFiles,
                        SkippedReparsePoints = acc.SkippedReparsePoints,
                        FreedBytes = acc.TotalBytes,
                        DismExecuted = dismRan,
                        ReTrimExecuted = reTrimRan
                    };

                    _logService.LogActivity(
                        triggerType: result.TriggerType,
                        beforeAfter: $"{result.DeletedFiles} files, {result.DeletedDirectories} dirs",
                        freed: FormatHelper.FormatBytes(result.FreedBytes),
                        details: $"DISM={result.DismExecuted}, ReTrim={result.ReTrimExecuted}, ReparseSkipped={result.SkippedReparsePoints}");

                    return result;
                }, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _isBusy = false;
                _gate.Release();
            }
        }

        internal static void ProcessDirectorySafe(
            string rootPath,
            TimeSpan minAge,
            DateTime utcNow,
            DiskTraversalAccumulator acc,
            bool deleteMode,
            bool isRoot,
            string? filePattern,
            bool topDirectoryOnly,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || IsForbiddenPath(rootPath) || !Directory.Exists(rootPath))
            {
                return;
            }

            FileAttributes rootAttrs;
            try
            {
                rootAttrs = File.GetAttributes(rootPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                acc.SkippedLockedOrDenied++;
                return;
            }

            if ((rootAttrs & FileAttributes.ReparsePoint) != 0)
            {
                acc.SkippedReparsePoints++;
                return;
            }

            DateTime cutoffUtc = utcNow - minAge;

            if (!string.IsNullOrWhiteSpace(filePattern))
            {
                IEnumerable<string> matchedFiles;
                try
                {
                    matchedFiles = Directory.EnumerateFiles(rootPath, filePattern, SearchOption.TopDirectoryOnly);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    acc.SkippedLockedOrDenied++;
                    return;
                }

                foreach (string file in matchedFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!IsForbiddenPath(file))
                    {
                        ProcessSingleFile(file, cutoffUtc, acc, deleteMode);
                    }
                }

                if (topDirectoryOnly)
                {
                    return;
                }
            }

            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(rootPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                acc.SkippedLockedOrDenied++;
                return;
            }

            foreach (string entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsForbiddenPath(entry))
                {
                    continue;
                }

                FileAttributes attrs;
                try
                {
                    attrs = File.GetAttributes(entry);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or FileNotFoundException or DirectoryNotFoundException)
                {
                    acc.SkippedLockedOrDenied++;
                    continue;
                }

                if ((attrs & FileAttributes.ReparsePoint) != 0)
                {
                    acc.SkippedReparsePoints++;
                    continue;
                }

                if ((attrs & FileAttributes.Directory) != 0)
                {
                    if (!topDirectoryOnly)
                    {
                        ProcessDirectorySafe(
                            entry,
                            minAge,
                            utcNow,
                            acc,
                            deleteMode,
                            isRoot: false,
                            filePattern: null,
                            topDirectoryOnly: false,
                            cancellationToken);

                        if (deleteMode)
                        {
                            TryDeleteEmptySubdirectory(entry, cutoffUtc, acc);
                        }
                    }
                }
                else if (string.IsNullOrWhiteSpace(filePattern))
                {
                    ProcessSingleFile(entry, cutoffUtc, acc, deleteMode);
                }
            }
        }

        private static void ProcessSingleFile(
            string filePath,
            DateTime cutoffUtc,
            DiskTraversalAccumulator acc,
            bool deleteMode)
        {
            try
            {
                FileAttributes attrs = File.GetAttributes(filePath);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                {
                    acc.SkippedReparsePoints++;
                    return;
                }

                FileInfo info = new FileInfo(filePath);
                if (!info.Exists)
                {
                    return;
                }

                if (info.LastWriteTimeUtc > cutoffUtc && cutoffUtc < DateTime.UtcNow)
                {
                    acc.SkippedRecentFiles++;
                    return;
                }

                long fileSize = info.Length;
                if (!deleteMode)
                {
                    if (!IsFileExclusivelyLocked(filePath))
                    {
                        acc.EligibleOrDeletedFiles++;
                        acc.TotalBytes += fileSize;
                    }
                    else
                    {
                        acc.SkippedLockedOrDenied++;
                    }
                    return;
                }

                if ((attrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(filePath, attrs & ~FileAttributes.ReadOnly);
                }

                File.Delete(filePath);
                acc.EligibleOrDeletedFiles++;
                acc.TotalBytes += fileSize;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                acc.SkippedLockedOrDenied++;
            }
        }

        private static bool IsFileExclusivelyLocked(string filePath)
        {
            try
            {
                using FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.None);
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static void TryDeleteEmptySubdirectory(string dirPath, DateTime cutoffUtc, DiskTraversalAccumulator acc)
        {
            try
            {
                if (IsForbiddenPath(dirPath))
                {
                    return;
                }

                FileAttributes attrs = File.GetAttributes(dirPath);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                {
                    acc.SkippedReparsePoints++;
                    return;
                }

                if (Directory.GetLastWriteTimeUtc(dirPath) > cutoffUtc)
                {
                    return;
                }

                if (!Directory.EnumerateFileSystemEntries(dirPath).Any())
                {
                    Directory.Delete(dirPath, recursive: false);
                    acc.DeletedDirectories++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                acc.SkippedLockedOrDenied++;
            }
        }

        private static long GetDriveAvailableFreeBytes(string rootName)
        {
            try
            {
                DriveInfo di = new DriveInfo(rootName);
                return di.IsReady ? di.AvailableFreeSpace : 0L;
            }
            catch
            {
                return 0L;
            }
        }

        private static bool RunDismStartComponentCleanup(CancellationToken cancellationToken)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "dism.exe",
                    Arguments = "/Online /Cleanup-Image /StartComponentCleanup /Quiet /NoRestart",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using Process? process = Process.Start(psi);
                if (process == null)
                {
                    return false;
                }

                while (!process.WaitForExit(1000))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return false;
                    }
                }

                return process.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool RunSsdReTrim(char driveLetter, CancellationToken cancellationToken)
        {
            bool isSsd = DriveMediaDetector.IsDriveSsd(driveLetter);
            string? psCmd = DriveMediaDetector.BuildReTrimCommand(driveLetter, isSsd);
            if (string.IsNullOrWhiteSpace(psCmd))
            {
                return false;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"{psCmd}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using Process? process = Process.Start(psi);
                if (process == null)
                {
                    return false;
                }

                while (!process.WaitForExit(500))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return false;
                    }
                }

                return process.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }
    }
}
