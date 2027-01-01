using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CleanerMate.Services;
using Microsoft.Win32;

namespace CleanerMate.Core
{
    public sealed class InstalledAppInfo
    {
        public string DisplayName { get; init; } = string.Empty;
        public string Publisher { get; init; } = string.Empty;
        public string DisplayVersion { get; init; } = string.Empty;
        public string InstallLocation { get; init; } = string.Empty;
        public string UninstallString { get; init; } = string.Empty;
        public string? MsixPackageFullName { get; init; }
        public long SizeBytes { get; init; }
        public DateTime? LastUsedUtc { get; init; }
        public DateTime? InstalledDateUtc { get; init; }

        public bool HasInstallFolder =>
            !string.IsNullOrWhiteSpace(InstallLocation) && Directory.Exists(InstallLocation);

        public bool CanUninstall =>
            !string.IsNullOrWhiteSpace(UninstallString) || !string.IsNullOrWhiteSpace(MsixPackageFullName);

        public string SizeFormatted => FormatHelper.FormatBytes(SizeBytes);

        public int? DaysSinceLastUsed =>
            LastUsedUtc.HasValue
                ? Math.Max(0, (int)Math.Floor((DateTime.UtcNow - LastUsedUtc.Value).TotalDays))
                : null;

        public string UsageDisplayText =>
            LocalizationService.Instance.FormatAppUsageStatus(LastUsedUtc, InstalledDateUtc);
    }

    /// <summary>
    /// Fast, accurate scanner for installed Win32 and MSIX applications combining
    /// safe directory size measurement with real Windows execution telemetry
    /// (read-only Prefetch timestamps, BAM, and UserAssist). Never fabricates dates.
    /// </summary>
    public sealed class UnusedAppsScanner
    {
        private static readonly string[] IgnoredMsixPrefixes =
        {
            "Microsoft.VCLibs",
            "Microsoft.NET.Native",
            "Microsoft.UI.Xaml",
            "Microsoft.WindowsAppRuntime",
            "Microsoft.Services.Store",
            "Microsoft.DesktopAppInstaller",
            "Microsoft.SecHealthUI",
            "Microsoft.AAD.BrokerPlugin",
            "Microsoft.AccountsControl",
            "Microsoft.AsyncTextService",
            "Microsoft.BioEnrollment",
            "Microsoft.CredDialogHost",
            "Microsoft.ECApp",
            "Microsoft.LockApp",
            "Microsoft.Win32WebViewHost",
            "Microsoft.XboxGameCallableUI",
            "MicrosoftWindows.Client",
            "Windows.CBSPreview",
            "Windows.PrintDialog"
        };

        /// <summary>
        /// Strictly rejects drive roots, C:\Windows, top-level Program Files / ProgramData,
        /// user profile roots, and shared AppData directories so sizes are never inflated.
        /// </summary>
        public static bool IsSafeAppInstallDirectory(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string clean = path.Trim().Trim('"');
            if (clean.Length < 4)
            {
                return false;
            }

            string full;
            try
            {
                full = Path.GetFullPath(clean).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return false;
            }

            string? root = Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(root) || full.Equals(root, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Require at least depth >= 2 below drive root (e.g. C:\Program Files\VendorApp)
            string relative = full.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string[] segments = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2)
            {
                return false;
            }

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(winDir))
            {
                string normWin = Path.GetFullPath(winDir).TrimEnd(Path.DirectorySeparatorChar);
                if (full.Equals(normWin, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(normWin + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            string[] sharedRoots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            };

            foreach (string sr in sharedRoots)
            {
                if (string.IsNullOrWhiteSpace(sr))
                {
                    continue;
                }

                string normSr = Path.GetFullPath(sr).TrimEnd(Path.DirectorySeparatorChar);
                if (full.Equals(normSr, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            // Reject top-level Users root and user profile root folders
            if (segments[0].Equals("Users", StringComparison.OrdinalIgnoreCase) && segments.Length <= 2)
            {
                return false;
            }

            return Directory.Exists(full);
        }

        public async Task<IReadOnlyList<InstalledAppInfo>> ScanInstalledAppsAsync(CancellationToken cancellationToken = default)
        {
            return await Task.Run(() => ScanInstalledAppsCore(cancellationToken), cancellationToken).ConfigureAwait(false);
        }

        private static IReadOnlyList<InstalledAppInfo> ScanInstalledAppsCore(CancellationToken cancellationToken)
        {
            Dictionary<string, DateTime> exeNameTelemetry = CollectExecutionTelemetryByExeName();
            List<RawAppRecord> rawList = new List<RawAppRecord>();

            CollectRegistryUninstallApps(RegistryHive.LocalMachine, RegistryView.Registry64, rawList, cancellationToken);
            CollectRegistryUninstallApps(RegistryHive.LocalMachine, RegistryView.Registry32, rawList, cancellationToken);
            CollectRegistryUninstallApps(RegistryHive.CurrentUser, RegistryView.Registry64, rawList, cancellationToken);
            CollectMsixRepositoryApps(rawList, cancellationToken);

            // Detect shared InstallLocations so two distinct apps pointing to a shared parent folder do not double-count it
            Dictionary<string, int> locationCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (RawAppRecord rec in rawList)
            {
                if (!string.IsNullOrWhiteSpace(rec.NormalizedLocation))
                {
                    locationCounts.TryGetValue(rec.NormalizedLocation, out int c);
                    locationCounts[rec.NormalizedLocation] = c + 1;
                }
            }

            // Deduplicate by DisplayName
            Dictionary<string, RawAppRecord> deduped = new Dictionary<string, RawAppRecord>(StringComparer.OrdinalIgnoreCase);
            foreach (RawAppRecord rec in rawList)
            {
                string key = rec.DisplayName.Trim();
                if (!deduped.TryGetValue(key, out RawAppRecord? existing))
                {
                    deduped[key] = rec;
                }
                else if (rec.Score > existing.Score)
                {
                    deduped[key] = rec;
                }
            }

            List<InstalledAppInfo> results = new List<InstalledAppInfo>(deduped.Count);
            foreach (RawAppRecord rec in deduped.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();

                bool isUniqueSafeDir =
                    !string.IsNullOrWhiteSpace(rec.NormalizedLocation) &&
                    IsSafeAppInstallDirectory(rec.NormalizedLocation) &&
                    (!locationCounts.TryGetValue(rec.NormalizedLocation, out int count) || count <= 1);

                long sizeBytes = rec.EstimatedSizeBytes;
                if (isUniqueSafeDir && (sizeBytes < 1024L * 1024L || sizeBytes > 250L * 1024L * 1024L * 1024L))
                {
                    long measured = MeasureDirectorySizeBounded(rec.NormalizedLocation!, maxFiles: 12000);
                    if (measured > sizeBytes)
                    {
                        sizeBytes = measured;
                    }
                }

                if (sizeBytes <= 0)
                {
                    continue;
                }

                DateTime? lastUsedUtc = ResolveLastUsedUtc(rec, isUniqueSafeDir, exeNameTelemetry);

                results.Add(new InstalledAppInfo
                {
                    DisplayName = rec.DisplayName,
                    Publisher = rec.Publisher,
                    DisplayVersion = rec.DisplayVersion,
                    InstallLocation = isUniqueSafeDir ? rec.NormalizedLocation! : string.Empty,
                    UninstallString = rec.UninstallString,
                    MsixPackageFullName = rec.MsixPackageFullName,
                    SizeBytes = sizeBytes,
                    LastUsedUtc = lastUsedUtc,
                    InstalledDateUtc = rec.InstalledDateUtc
                });
            }

            return results
                .OrderByDescending(a => a.SizeBytes)
                .ToList();
        }

        private static void CollectRegistryUninstallApps(
            RegistryHive hive,
            RegistryView view,
            List<RawAppRecord> destination,
            CancellationToken cancellationToken)
        {
            const string uninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? uninstallKey = baseKey.OpenSubKey(uninstallSubKey);
                if (uninstallKey == null)
                {
                    return;
                }

                foreach (string subName in uninstallKey.GetSubKeyNames())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        using RegistryKey? itemKey = uninstallKey.OpenSubKey(subName);
                        if (itemKey == null)
                        {
                            continue;
                        }

                        if (Convert.ToInt32(itemKey.GetValue("SystemComponent", 0), CultureInfo.InvariantCulture) == 1)
                        {
                            continue;
                        }

                        string? releaseType = itemKey.GetValue("ReleaseType") as string;
                        if (!string.IsNullOrWhiteSpace(releaseType) &&
                            (releaseType.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
                             releaseType.Contains("Hotfix", StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(itemKey.GetValue("ParentKeyName") as string))
                        {
                            continue;
                        }

                        string? displayName = (itemKey.GetValue("DisplayName") as string)?.Trim();
                        if (string.IsNullOrWhiteSpace(displayName) ||
                            displayName.Equals("Cleaner Mate", StringComparison.OrdinalIgnoreCase) ||
                            displayName.Equals("CleanerMate", StringComparison.OrdinalIgnoreCase) ||
                            displayName.Equals("TechMate", StringComparison.OrdinalIgnoreCase) ||
                            displayName.Equals("ClearCore", StringComparison.OrdinalIgnoreCase) ||
                            displayName.Equals("RamPulse", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string uninstallString = ((itemKey.GetValue("QuietUninstallString") as string) == null
                            ? (itemKey.GetValue("UninstallString") as string)
                            : (itemKey.GetValue("UninstallString") as string))?.Trim() ?? string.Empty;

                        string rawLocation = (itemKey.GetValue("InstallLocation") as string)?.Trim() ?? string.Empty;
                        string displayIcon = (itemKey.GetValue("DisplayIcon") as string)?.Trim() ?? string.Empty;

                        if (string.IsNullOrWhiteSpace(rawLocation) && !string.IsNullOrWhiteSpace(displayIcon))
                        {
                            string? iconExe = ExtractExecutablePath(displayIcon);
                            if (!string.IsNullOrWhiteSpace(iconExe))
                            {
                                string? dir = Path.GetDirectoryName(iconExe);
                                if (IsSafeAppInstallDirectory(dir))
                                {
                                    rawLocation = dir!;
                                }
                            }
                        }

                        long estimatedBytes = 0;
                        object? estObj = itemKey.GetValue("EstimatedSize");
                        if (estObj != null)
                        {
                            long kb = Convert.ToInt64(estObj, CultureInfo.InvariantCulture);
                            if (kb > 0 && kb < 500_000_000L)
                            {
                                estimatedBytes = kb * 1024L;
                            }
                        }

                        DateTime? installDate = ParseInstallDate(itemKey.GetValue("InstallDate") as string);
                        string? normLoc = NormalizeDirectory(rawLocation);
                        if (!installDate.HasValue && !string.IsNullOrWhiteSpace(normLoc) && IsSafeAppInstallDirectory(normLoc))
                        {
                            try
                            {
                                DateTime created = Directory.GetCreationTimeUtc(normLoc);
                                if (created.Year >= 2005 && created <= DateTime.UtcNow.AddDays(1))
                                {
                                    installDate = created;
                                }
                            }
                            catch
                            {
                                // Ignore timestamp errors.
                            }
                        }

                        destination.Add(new RawAppRecord
                        {
                            DisplayName = displayName,
                            Publisher = (itemKey.GetValue("Publisher") as string)?.Trim() ?? string.Empty,
                            DisplayVersion = (itemKey.GetValue("DisplayVersion") as string)?.Trim() ?? string.Empty,
                            NormalizedLocation = normLoc,
                            DisplayIcon = displayIcon,
                            UninstallString = uninstallString,
                            EstimatedSizeBytes = estimatedBytes,
                            InstalledDateUtc = installDate
                        });
                    }
                    catch
                    {
                        // Skip unreadable subkey.
                    }
                }
            }
            catch
            {
                // Skip unreadable hive.
            }
        }

        private static void CollectMsixRepositoryApps(List<RawAppRecord> destination, CancellationToken cancellationToken)
        {
            const string msixKeyPath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            try
            {
                using RegistryKey? packagesKey = Registry.CurrentUser.OpenSubKey(msixKeyPath);
                if (packagesKey == null)
                {
                    return;
                }

                foreach (string pkgFullName in packagesKey.GetSubKeyNames())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (IgnoredMsixPrefixes.Any(p => pkgFullName.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    try
                    {
                        using RegistryKey? pkgKey = packagesKey.OpenSubKey(pkgFullName);
                        if (pkgKey == null)
                        {
                            continue;
                        }

                        string? rootFolder = (pkgKey.GetValue("PackageRootFolder") as string)?.Trim();
                        if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
                        {
                            continue;
                        }

                        string? displayName = (pkgKey.GetValue("DisplayName") as string)?.Trim();
                        if (string.IsNullOrWhiteSpace(displayName) || displayName.StartsWith("@{", StringComparison.Ordinal))
                        {
                            int underscore = pkgFullName.IndexOf('_');
                            displayName = underscore > 0 ? pkgFullName.Substring(0, underscore) : pkgFullName;
                            int lastDot = displayName.LastIndexOf('.');
                            if (lastDot > 0 && lastDot < displayName.Length - 1)
                            {
                                displayName = displayName.Substring(lastDot + 1);
                            }
                        }

                        string? normLoc = NormalizeDirectory(rootFolder);
                        DateTime? installedUtc = null;
                        if (!string.IsNullOrWhiteSpace(normLoc))
                        {
                            try
                            {
                                installedUtc = Directory.GetCreationTimeUtc(normLoc);
                            }
                            catch
                            {
                                // Ignore.
                            }
                        }

                        destination.Add(new RawAppRecord
                        {
                            DisplayName = displayName,
                            Publisher = "Microsoft Store / MSIX",
                            NormalizedLocation = normLoc,
                            MsixPackageFullName = pkgFullName,
                            InstalledDateUtc = installedUtc
                        });
                    }
                    catch
                    {
                        // Ignore unreadable package entry.
                    }
                }
            }
            catch
            {
                // Ignore MSIX repository scan errors.
            }
        }

        private static Dictionary<string, DateTime> CollectExecutionTelemetryByExeName()
        {
            Dictionary<string, DateTime> map = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

            // 1. Read-only Windows Prefetch .pf timestamps (available when running elevated)
            try
            {
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string prefetchDir = Path.Combine(winDir, "Prefetch");
                if (Directory.Exists(prefetchDir))
                {
                    foreach (string pfPath in Directory.EnumerateFiles(prefetchDir, "*.pf", SearchOption.TopDirectoryOnly))
                    {
                        string fileName = Path.GetFileNameWithoutExtension(pfPath);
                        int lastDash = fileName.LastIndexOf('-');
                        if (lastDash <= 0)
                        {
                            continue;
                        }

                        string exeName = fileName.Substring(0, lastDash);
                        DateTime lastWrite = File.GetLastWriteTimeUtc(pfPath);
                        RecordNewestTimestamp(map, exeName, lastWrite);
                    }
                }
            }
            catch
            {
                // Non-elevated runs cannot read Prefetch; fallback to BAM & UserAssist below.
            }

            // 2. Background Activity Moderator (BAM) execution timestamps
            try
            {
                string? sid = WindowsIdentity.GetCurrent().User?.Value;
                if (!string.IsNullOrWhiteSpace(sid))
                {
                    using RegistryKey? bamKey = Registry.LocalMachine.OpenSubKey(
                        $@"SYSTEM\CurrentControlSet\Services\bam\State\UserSettings\{sid}");
                    if (bamKey != null)
                    {
                        foreach (string valueName in bamKey.GetValueNames())
                        {
                            if (!valueName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (bamKey.GetValue(valueName) is byte[] data && data.Length >= 8)
                            {
                                long ft = BitConverter.ToInt64(data, 0);
                                if (ft > 0)
                                {
                                    DateTime utc = DateTime.FromFileTimeUtc(ft);
                                    if (utc.Year >= 2015 && utc <= DateTime.UtcNow.AddDays(1))
                                    {
                                        RecordNewestTimestamp(map, Path.GetFileName(valueName), utc);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore BAM read errors.
            }

            // 3. Explorer UserAssist ROT13 execution records
            try
            {
                const string uaPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";
                using RegistryKey? uaKey = Registry.CurrentUser.OpenSubKey(uaPath);
                if (uaKey != null)
                {
                    foreach (string encodedName in uaKey.GetValueNames())
                    {
                        string decoded = DecodeRot13(encodedName);
                        if (!decoded.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (uaKey.GetValue(encodedName) is byte[] bytes && bytes.Length >= 68)
                        {
                            long ft = BitConverter.ToInt64(bytes, 60);
                            if (ft > 0)
                            {
                                DateTime utc = DateTime.FromFileTimeUtc(ft);
                                if (utc.Year >= 2015 && utc <= DateTime.UtcNow.AddDays(1))
                                {
                                    string exeName = Path.GetFileName(decoded);
                                    RecordNewestTimestamp(map, exeName, utc);
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore UserAssist read errors.
            }

            return map;
        }

        private static void RecordNewestTimestamp(Dictionary<string, DateTime> map, string exeName, DateTime utc)
        {
            if (string.IsNullOrWhiteSpace(exeName) || utc.Year < 2015 || utc > DateTime.UtcNow.AddDays(1))
            {
                return;
            }

            if (!map.TryGetValue(exeName, out DateTime existing) || utc > existing)
            {
                map[exeName] = utc;
            }
        }

        private static DateTime? ResolveLastUsedUtc(
            RawAppRecord rec,
            bool isUniqueSafeDir,
            Dictionary<string, DateTime> exeNameTelemetry)
        {
            HashSet<string> candidateExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string? iconExe = ExtractExecutablePath(rec.DisplayIcon);
            if (!string.IsNullOrWhiteSpace(iconExe))
            {
                string fn = Path.GetFileName(iconExe);
                if (!IsGenericInstallerBinary(fn))
                {
                    candidateExes.Add(fn);
                }
            }

            if (isUniqueSafeDir && !string.IsNullOrWhiteSpace(rec.NormalizedLocation))
            {
                try
                {
                    foreach (string exe in Directory.EnumerateFiles(rec.NormalizedLocation, "*.exe", SearchOption.TopDirectoryOnly).Take(25))
                    {
                        string fn = Path.GetFileName(exe);
                        if (!IsGenericInstallerBinary(fn))
                        {
                            candidateExes.Add(fn);
                        }
                    }

                    foreach (string subDir in Directory.EnumerateDirectories(rec.NormalizedLocation).Take(12))
                    {
                        FileAttributes subAttrs = File.GetAttributes(subDir);
                        if ((subAttrs & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        foreach (string exe in Directory.EnumerateFiles(subDir, "*.exe", SearchOption.TopDirectoryOnly).Take(15))
                        {
                            string fn = Path.GetFileName(exe);
                            if (!IsGenericInstallerBinary(fn))
                            {
                                candidateExes.Add(fn);
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore inaccessible subfolders.
                }
            }

            DateTime? newest = null;
            foreach (string exeName in candidateExes)
            {
                if (exeNameTelemetry.TryGetValue(exeName, out DateTime ts))
                {
                    if (!newest.HasValue || ts > newest.Value)
                    {
                        newest = ts;
                    }
                }
            }

            return newest;
        }

        private static bool IsGenericInstallerBinary(string fileName)
        {
            string lower = fileName.ToLowerInvariant();
            return lower.StartsWith("unins", StringComparison.Ordinal) ||
                   lower.Contains("uninstall", StringComparison.Ordinal) ||
                   lower is "setup.exe" or "msiexec.exe" or "update.exe" or "crashpad_handler.exe" or "createdump.exe";
        }

        private static long MeasureDirectorySizeBounded(string dirPath, int maxFiles)
        {
            long total = 0;
            int count = 0;
            Stack<string> stack = new Stack<string>();
            stack.Push(dirPath);

            while (stack.Count > 0 && count < maxFiles)
            {
                string current = stack.Pop();
                try
                {
                    FileAttributes attrs = File.GetAttributes(current);
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }

                    foreach (string file in Directory.EnumerateFiles(current))
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(file);
                            if ((fi.Attributes & FileAttributes.ReparsePoint) == 0)
                            {
                                total += fi.Length;
                                count++;
                                if (count >= maxFiles)
                                {
                                    break;
                                }
                            }
                        }
                        catch
                        {
                            // Skip inaccessible file.
                        }
                    }

                    foreach (string sub in Directory.EnumerateDirectories(current))
                    {
                        stack.Push(sub);
                    }
                }
                catch
                {
                    // Skip inaccessible folder.
                }
            }

            return total;
        }

        public static (string FileName, string Arguments) ParseCommandLine(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine))
            {
                return (string.Empty, string.Empty);
            }

            string trimmed = commandLine.Trim();
            if (trimmed.StartsWith('"'))
            {
                int endQuote = trimmed.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    string exe = trimmed.Substring(1, endQuote - 1).Trim();
                    string args = trimmed.Substring(endQuote + 1).Trim();
                    return (exe, args);
                }
            }

            int exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
            {
                int splitPos = exeIdx + 4;
                string exe = trimmed.Substring(0, splitPos).Trim();
                string args = splitPos < trimmed.Length ? trimmed.Substring(splitPos).Trim() : string.Empty;
                return (exe, args);
            }

            int space = trimmed.IndexOf(' ');
            if (space > 0)
            {
                return (trimmed.Substring(0, space), trimmed.Substring(space + 1).Trim());
            }

            return (trimmed, string.Empty);
        }

        public static bool TryOpenInstallFolder(InstalledAppInfo app)
        {
            if (!app.HasInstallFolder)
            {
                return false;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{app.InstallLocation}\"",
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryLaunchOfficialUninstaller(InstalledAppInfo app)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(app.UninstallString))
                {
                    (string fileName, string args) = ParseCommandLine(app.UninstallString);
                    if (string.IsNullOrWhiteSpace(fileName))
                    {
                        return false;
                    }

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = fileName,
                        Arguments = args,
                        UseShellExecute = true
                    });
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(app.MsixPackageFullName))
                {
                    string escaped = app.MsixPackageFullName.Replace("'", "''");
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -WindowStyle Hidden -Command \"Remove-AppxPackage -Package '{escaped}'\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                    return true;
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private static string? ExtractExecutablePath(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            string cleaned = raw.Trim();
            int comma = cleaned.LastIndexOf(',');
            if (comma > 0 && cleaned.Substring(comma + 1).All(c => char.IsDigit(c) || c == '-' || c == ' '))
            {
                cleaned = cleaned.Substring(0, comma).Trim();
            }

            cleaned = cleaned.Trim('"');
            return cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(cleaned)
                ? cleaned
                : null;
        }

        private static string? NormalizeDirectory(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                return null;
            }

            try
            {
                string full = Path.GetFullPath(dir.Trim().Trim('"')).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return Directory.Exists(full) ? full : null;
            }
            catch
            {
                return null;
            }
        }

        private static DateTime? ParseInstallDate(string? yyyymmdd)
        {
            if (string.IsNullOrWhiteSpace(yyyymmdd))
            {
                return null;
            }

            if (DateTime.TryParseExact(
                    yyyymmdd.Trim(),
                    "yyyyMMdd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out DateTime dt) &&
                dt.Year >= 2005 &&
                dt <= DateTime.UtcNow.AddDays(1))
            {
                return dt;
            }

            return null;
        }

        private static string DecodeRot13(string input)
        {
            StringBuilder sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (c is >= 'a' and <= 'z')
                {
                    sb.Append((char)('a' + ((c - 'a' + 13) % 26)));
                }
                else if (c is >= 'A' and <= 'Z')
                {
                    sb.Append((char)('A' + ((c - 'A' + 13) % 26)));
                }
                else
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }

        private sealed class RawAppRecord
        {
            public string DisplayName { get; init; } = string.Empty;
            public string Publisher { get; init; } = string.Empty;
            public string DisplayVersion { get; init; } = string.Empty;
            public string? NormalizedLocation { get; init; }
            public string DisplayIcon { get; init; } = string.Empty;
            public string UninstallString { get; init; } = string.Empty;
            public string? MsixPackageFullName { get; init; }
            public long EstimatedSizeBytes { get; init; }
            public DateTime? InstalledDateUtc { get; init; }

            public int Score =>
                (EstimatedSizeBytes > 0 ? 4 : 0) +
                (!string.IsNullOrWhiteSpace(NormalizedLocation) ? 2 : 0) +
                (!string.IsNullOrWhiteSpace(UninstallString) ? 2 : 0) +
                (InstalledDateUtc.HasValue ? 1 : 0);
        }
    }
}
