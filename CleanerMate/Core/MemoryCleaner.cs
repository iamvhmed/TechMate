using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using CleanerMate.Services;

namespace CleanerMate.Core
{
    public readonly record struct MemorySnapshot(
        ulong TotalBytes,
        ulong AvailableBytes,
        uint LoadPercent)
    {
        public ulong UsedBytes => TotalBytes >= AvailableBytes ? TotalBytes - AvailableBytes : 0UL;
        public double TotalGb => TotalBytes / (1024.0 * 1024.0 * 1024.0);
        public double UsedGb => UsedBytes / (1024.0 * 1024.0 * 1024.0);
        public double AvailableGb => AvailableBytes / (1024.0 * 1024.0 * 1024.0);
    }

    public sealed class MemoryCleanResult
    {
        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
        public string TriggerType { get; init; } = string.Empty;
        public ulong BeforeAvailableBytes { get; init; }
        public ulong AfterAvailableBytes { get; init; }
        public ulong TotalPhysicalBytes { get; init; }
        public uint BeforeUsagePercent { get; init; }
        public uint AfterUsagePercent { get; init; }
        public long FreedBytes { get; init; }
        public double FreedMegabytes => FreedBytes / (1024.0 * 1024.0);
        public int TrimmedProcesses { get; init; }
        public int SkippedProcesses { get; init; }
        public int ForegroundPid { get; init; }
        public string ForegroundProcessName { get; init; } = string.Empty;
        public bool StandbyPurged { get; init; }
        public bool WasAlreadyRunning { get; init; }
    }

    /// <summary>
    /// Safely trims unused process working sets via EmptyWorkingSet and optionally
    /// purges the Windows Standby List via NtSetSystemInformation. Never closes applications.
    /// </summary>
    public sealed class MemoryCleaner
    {
        public static readonly string[] ProtectedProcessNames =
        {
            "System",
            "Idle",
            "Registry",
            "smss",
            "csrss",
            "wininit",
            "services",
            "lsass",
            "dwm",
            "audiodg",
            "Memory Compression",
            "CleanerMate"
        };

        private static readonly HashSet<string> ProtectedProcessSet =
            new HashSet<string>(ProtectedProcessNames, StringComparer.OrdinalIgnoreCase);

        private readonly SemaphoreSlim _cleanGate = new SemaphoreSlim(1, 1);
        private readonly LogService _logService;
        private readonly int _selfProcessId = Environment.ProcessId;
        private volatile bool _isCleaning;

        public MemoryCleaner(LogService logService)
        {
            _logService = logService;
        }

        public bool IsCleaning => _isCleaning;

        public event EventHandler<bool>? CleaningStateChanged;

        public static string NormalizeProcessName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            string trimmed = name.Trim();
            if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 4);
            }

            return trimmed.Trim();
        }

        public static MemorySnapshot GetMemorySnapshot()
        {
            NativeMethods.MEMORYSTATUSEX status = NativeMethods.MEMORYSTATUSEX.Create();
            if (!NativeMethods.GlobalMemoryStatusEx(ref status))
            {
                return new MemorySnapshot(0, 0, 0);
            }

            return new MemorySnapshot(status.ullTotalPhys, status.ullAvailPhys, status.dwMemoryLoad);
        }

        public static (int Pid, string ProcessName) GetForegroundProcessInfo()
        {
            IntPtr hWnd = NativeMethods.GetForegroundWindow();
            if (hWnd == IntPtr.Zero)
            {
                return (0, string.Empty);
            }

            _ = NativeMethods.GetWindowThreadProcessId(hWnd, out uint rawPid);
            if (rawPid == 0)
            {
                return (0, string.Empty);
            }

            int pid = unchecked((int)rawPid);
            string processName = string.Empty;
            try
            {
                using Process proc = Process.GetProcessById(pid);
                processName = NormalizeProcessName(proc.ProcessName);
            }
            catch
            {
                // Foreground process may be protected or already exited; PID exclusion still applies.
            }

            return (pid, processName);
        }

        public static bool ShouldExcludeProcess(
            int pid,
            string? processName,
            int foregroundPid,
            int selfPid,
            ISet<string> userExclusions)
        {
            if (pid <= 4 || pid == selfPid || (foregroundPid > 0 && pid == foregroundPid))
            {
                return true;
            }

            string normalized = NormalizeProcessName(processName);
            if (normalized.Length == 0)
            {
                return true;
            }

            if (ProtectedProcessSet.Contains(normalized))
            {
                return true;
            }

            return userExclusions.Contains(normalized);
        }

        public async Task<MemoryCleanResult> CleanAsync(
            IReadOnlyCollection<string> userExclusions,
            bool purgeStandbyList,
            string triggerType,
            CancellationToken cancellationToken = default)
        {
            if (!await _cleanGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            {
                MemorySnapshot current = GetMemorySnapshot();
                return new MemoryCleanResult
                {
                    TimestampUtc = DateTime.UtcNow,
                    TriggerType = triggerType,
                    BeforeAvailableBytes = current.AvailableBytes,
                    AfterAvailableBytes = current.AvailableBytes,
                    TotalPhysicalBytes = current.TotalBytes,
                    BeforeUsagePercent = current.LoadPercent,
                    AfterUsagePercent = current.LoadPercent,
                    FreedBytes = 0,
                    WasAlreadyRunning = true
                };
            }

            _isCleaning = true;
            CleaningStateChanged?.Invoke(this, true);

            try
            {
                return await Task.Run(
                    () => ExecuteClean(userExclusions, purgeStandbyList, triggerType, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _isCleaning = false;
                CleaningStateChanged?.Invoke(this, false);
                _cleanGate.Release();
            }
        }

        private MemoryCleanResult ExecuteClean(
            IReadOnlyCollection<string> userExclusions,
            bool purgeStandbyList,
            string triggerType,
            CancellationToken cancellationToken)
        {
            MemorySnapshot before = GetMemorySnapshot();
            (int foregroundPid, string foregroundName) = GetForegroundProcessInfo();

            HashSet<string> normalizedUserExclusions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string entry in userExclusions)
            {
                string norm = NormalizeProcessName(entry);
                if (norm.Length > 0)
                {
                    normalizedUserExclusions.Add(norm);
                }
            }

            int trimmedCount = 0;
            int skippedCount = 0;
            Process[] processes;
            try
            {
                processes = Process.GetProcesses();
            }
            catch
            {
                processes = Array.Empty<Process>();
            }

            foreach (Process proc in processes)
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    int pid;
                    string procName;
                    try
                    {
                        pid = proc.Id;
                        procName = proc.ProcessName;
                    }
                    catch
                    {
                        skippedCount++;
                        continue;
                    }

                    if (ShouldExcludeProcess(pid, procName, foregroundPid, _selfProcessId, normalizedUserExclusions))
                    {
                        skippedCount++;
                        continue;
                    }

                    IntPtr hProcess = NativeMethods.OpenProcess(
                        NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION | NativeMethods.PROCESS_SET_QUOTA,
                        false,
                        pid);

                    if (hProcess == IntPtr.Zero)
                    {
                        skippedCount++;
                        continue;
                    }

                    try
                    {
                        if (NativeMethods.EmptyWorkingSet(hProcess))
                        {
                            trimmedCount++;
                        }
                        else
                        {
                            skippedCount++;
                        }
                    }
                    catch
                    {
                        skippedCount++;
                    }
                    finally
                    {
                        NativeMethods.CloseHandle(hProcess);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    skippedCount++;
                }
                finally
                {
                    proc.Dispose();
                }
            }

            bool standbyPurged = false;
            if (purgeStandbyList && PrivilegeManager.IsProcessElevated())
            {
                if (PrivilegeManager.TryEnableProfileSingleProcessPrivilege())
                {
                    int command = NativeMethods.MemoryPurgeStandbyList;
                    int ntStatus = NativeMethods.NtSetSystemInformation(
                        NativeMethods.SystemMemoryListInformation,
                        ref command,
                        sizeof(int));
                    standbyPurged = ntStatus == 0;
                }
            }

            MemorySnapshot after = GetMemorySnapshot();
            long freedBytes = Math.Max(0L, (long)after.AvailableBytes - (long)before.AvailableBytes);

            MemoryCleanResult result = new MemoryCleanResult
            {
                TimestampUtc = DateTime.UtcNow,
                TriggerType = triggerType,
                BeforeAvailableBytes = before.AvailableBytes,
                AfterAvailableBytes = after.AvailableBytes,
                TotalPhysicalBytes = after.TotalBytes > 0 ? after.TotalBytes : before.TotalBytes,
                BeforeUsagePercent = before.LoadPercent,
                AfterUsagePercent = after.LoadPercent,
                FreedBytes = freedBytes,
                TrimmedProcesses = trimmedCount,
                SkippedProcesses = skippedCount,
                ForegroundPid = foregroundPid,
                ForegroundProcessName = foregroundName,
                StandbyPurged = standbyPurged
            };

            string standbyNote = standbyPurged ? "Standby cleared" : "Working sets trimmed";
            string fgNote = foregroundPid > 0
                ? $"FG protected: {(string.IsNullOrEmpty(foregroundName) ? foregroundPid.ToString() : foregroundName)}"
                : "FG protected: none";

            _logService.LogActivity(
                triggerType: result.TriggerType,
                beforeAfter: $"{result.BeforeUsagePercent}% -> {result.AfterUsagePercent}%",
                freed: FormatHelper.FormatBytes(result.FreedBytes),
                details: $"Trimmed {result.TrimmedProcesses}, skipped {result.SkippedProcesses} | {standbyNote} | {fgNote}");

            return result;
        }
    }
}
