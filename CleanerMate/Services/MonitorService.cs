using System;
using System.Threading;
using System.Threading.Tasks;
using CleanerMate.Core;

namespace CleanerMate.Services
{
    public enum RamSeverityBand
    {
        SafeGreen = 0,
        RisingAmber = 1,
        HighRed = 2
    }

    public readonly record struct SystemMetricsSnapshot(
        ulong TotalRamBytes,
        ulong AvailableRamBytes,
        uint RamUsagePercent,
        double CpuUsagePercent,
        RamSeverityBand SeverityBand,
        bool IsAutoCleanPaused,
        DateTime? PausedUntilLocal)
    {
        public ulong UsedRamBytes => TotalRamBytes >= AvailableRamBytes ? TotalRamBytes - AvailableRamBytes : 0UL;
        public double TotalRamGb => TotalRamBytes / (1024.0 * 1024.0 * 1024.0);
        public double UsedRamGb => UsedRamBytes / (1024.0 * 1024.0 * 1024.0);
        public double AvailableRamGb => AvailableRamBytes / (1024.0 * 1024.0 * 1024.0);
    }

    /// <summary>
    /// Lightweight 5-second background monitor driving live RAM/CPU metrics,
    /// SSD-safe auto-clean timing schedules, and monthly idle C: cleanup.
    /// </summary>
    public sealed class MonitorService : IDisposable
    {
        public const uint PeriodicMinRamPercent = 60;
        public static readonly TimeSpan MonthlyIdleRequirement = TimeSpan.FromMinutes(10);
        public const long MonthlyBootGraceMs = 120_000;

        private readonly SettingsService _settingsService;
        private readonly MemoryCleaner _memoryCleaner;
        private readonly DeepDiskCleaner _diskCleaner;
        private readonly LogService _logService;

        private CancellationTokenSource? _cts;
        private Task? _loopTask;

        private ulong _prevIdleTime;
        private ulong _prevKernelTime;
        private ulong _prevUserTime;
        private bool _hasCpuBaseline;

        private DateTime? _pausedUntilUtc;
        private DateTime _lastAutoRamCleanUtc = DateTime.MinValue;
        private DateTime _lastPeriodicCheckUtc = DateTime.UtcNow;
        private SystemMetricsSnapshot _latestSnapshot;

        public MonitorService(
            SettingsService settingsService,
            MemoryCleaner memoryCleaner,
            DeepDiskCleaner diskCleaner,
            LogService logService)
        {
            _settingsService = settingsService;
            _memoryCleaner = memoryCleaner;
            _diskCleaner = diskCleaner;
            _logService = logService;
        }

        public SystemMetricsSnapshot LatestSnapshot => _latestSnapshot;

        public event EventHandler<SystemMetricsSnapshot>? MetricsUpdated;
        public event EventHandler<MemoryCleanResult>? RamCleanCompleted;
        public event EventHandler<DiskCleanResult>? DiskCleanCompleted;

        public static RamSeverityBand ComputeSeverityBand(uint ramPercent, int userThresholdPercent)
        {
            int threshold = Math.Clamp(userThresholdPercent, 60, 90);
            if (ramPercent >= 80U || ramPercent >= (uint)threshold)
            {
                return RamSeverityBand.HighRed;
            }

            if (ramPercent >= 65U || ramPercent >= (uint)Math.Max(55, threshold - 10))
            {
                return RamSeverityBand.RisingAmber;
            }

            return RamSeverityBand.SafeGreen;
        }

        public void Start()
        {
            if (_loopTask != null)
            {
                return;
            }

            _lastPeriodicCheckUtc = DateTime.UtcNow;
            _cts = new CancellationTokenSource();
            PollMetricsOnly();
            _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));
        }

        public void Stop()
        {
            if (_cts == null)
            {
                return;
            }

            try
            {
                _cts.Cancel();
                _loopTask?.Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
                // Ignore cancellation during shutdown.
            }
            finally
            {
                _cts.Dispose();
                _cts = null;
                _loopTask = null;
            }
        }

        public bool IsAutoCleanPaused(DateTime? utcNow = null)
        {
            DateTime now = utcNow ?? DateTime.UtcNow;
            if (!_pausedUntilUtc.HasValue)
            {
                return false;
            }

            if (now >= _pausedUntilUtc.Value)
            {
                _pausedUntilUtc = null;
                return false;
            }

            return true;
        }

        public TimeSpan? GetRemainingPause(DateTime? utcNow = null)
        {
            DateTime now = utcNow ?? DateTime.UtcNow;
            if (!_pausedUntilUtc.HasValue || now >= _pausedUntilUtc.Value)
            {
                _pausedUntilUtc = null;
                return null;
            }

            return _pausedUntilUtc.Value - now;
        }

        public bool TogglePauseOneHour()
        {
            if (IsAutoCleanPaused())
            {
                _pausedUntilUtc = null;
                _logService.LogInfo("Resume", "Auto-clean resumed");
                PollMetricsOnly();
                return false;
            }

            _pausedUntilUtc = DateTime.UtcNow.AddHours(1);
            _logService.LogInfo("Pause", "Auto-clean paused for 1 hour");
            PollMetricsOnly();
            return true;
        }

        public void RecordAutoRamCleanExecuted(DateTime utcNow)
        {
            _lastAutoRamCleanUtc = utcNow;
            _lastPeriodicCheckUtc = utcNow;
        }

        public string? EvaluateRamAutoTrigger(uint currentRamPercent, DateTime utcNow, AppSettings settings)
        {
            if (!settings.EnableAutoClean || IsAutoCleanPaused(utcNow) || _memoryCleaner.IsCleaning)
            {
                return null;
            }

            int threshold = Math.Clamp(settings.AutoCleanThresholdPercent, 60, 90);

            switch (settings.ScheduleMode)
            {
                case AutoCleanScheduleMode.SmartCooldown15:
                    if (currentRamPercent >= (uint)threshold &&
                        (utcNow - _lastAutoRamCleanUtc) >= TimeSpan.FromMinutes(15))
                    {
                        return "Auto (Smart 15m)";
                    }
                    break;

                case AutoCleanScheduleMode.SmartCooldown30:
                    if (currentRamPercent >= (uint)threshold &&
                        (utcNow - _lastAutoRamCleanUtc) >= TimeSpan.FromMinutes(30))
                    {
                        return "Auto (Smart 30m)";
                    }
                    break;

                case AutoCleanScheduleMode.Periodic30:
                    if ((utcNow - _lastPeriodicCheckUtc) >= TimeSpan.FromMinutes(30))
                    {
                        _lastPeriodicCheckUtc = utcNow;
                        if (currentRamPercent > PeriodicMinRamPercent)
                        {
                            return "Auto (Periodic 30m)";
                        }
                    }
                    break;

                case AutoCleanScheduleMode.Periodic60:
                    if ((utcNow - _lastPeriodicCheckUtc) >= TimeSpan.FromMinutes(60))
                    {
                        _lastPeriodicCheckUtc = utcNow;
                        if (currentRamPercent > PeriodicMinRamPercent)
                        {
                            return "Auto (Periodic 60m)";
                        }
                    }
                    break;
            }

            return null;
        }

        public async Task<MemoryCleanResult> TriggerManualRamCleanAsync(CancellationToken cancellationToken = default)
        {
            AppSettings settings = _settingsService.Current;
            MemoryCleanResult result = await _memoryCleaner.CleanAsync(
                settings.ExcludedProcesses,
                settings.PurgeStandbyList,
                "Manual RAM",
                cancellationToken).ConfigureAwait(false);

            PollMetricsOnly();
            RamCleanCompleted?.Invoke(this, result);
            return result;
        }

        public async Task<DiskCleanResult> TriggerManualQuickDiskCleanAsync(CancellationToken cancellationToken = default)
        {
            DiskCleanResult result = await _diskCleaner.CleanAsync(
                DeepDiskCleaner.DefaultQuickCategories,
                "Quick C: Clean",
                progress: null,
                cancellationToken).ConfigureAwait(false);

            DiskCleanCompleted?.Invoke(this, result);
            return result;
        }

        private async Task RunLoopAsync(CancellationToken cancellationToken)
        {
            using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
            try
            {
                while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                {
                    SystemMetricsSnapshot metrics = PollMetricsOnly();
                    DateTime utcNow = DateTime.UtcNow;
                    AppSettings settings = _settingsService.Current;

                    string? ramTrigger = EvaluateRamAutoTrigger(metrics.RamUsagePercent, utcNow, settings);
                    if (ramTrigger != null)
                    {
                        RecordAutoRamCleanExecuted(utcNow);
                        MemoryCleanResult result = await _memoryCleaner.CleanAsync(
                            settings.ExcludedProcesses,
                            settings.PurgeStandbyList,
                            ramTrigger,
                            cancellationToken).ConfigureAwait(false);

                        PollMetricsOnly();
                        RamCleanCompleted?.Invoke(this, result);
                    }

                    await TryRunMonthlyIdleCleanAsync(utcNow, settings, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }

        private async Task TryRunMonthlyIdleCleanAsync(
            DateTime utcNow,
            AppSettings settings,
            CancellationToken cancellationToken)
        {
            if (_diskCleaner.IsBusy || IsAutoCleanPaused(utcNow))
            {
                return;
            }

            if (Environment.TickCount64 < MonthlyBootGraceMs)
            {
                return;
            }

            if (!MonthlyCleanScheduler.IsDue(settings, utcNow))
            {
                return;
            }

            if (NativeMethods.GetSystemIdleTime() < MonthlyIdleRequirement)
            {
                return;
            }

            DiskCleanResult result = await _diskCleaner.CleanAsync(
                DeepDiskCleaner.AllMonthlyCategories,
                "Monthly Auto C:",
                progress: null,
                cancellationToken).ConfigureAwait(false);

            if (!result.WasAlreadyRunning)
            {
                MonthlyCleanScheduler.RecordCompleted(_settingsService, utcNow, result.FreedBytes);
                DiskCleanCompleted?.Invoke(this, result);
            }
        }

        public SystemMetricsSnapshot PollMetricsOnly()
        {
            MemorySnapshot mem = MemoryCleaner.GetMemorySnapshot();
            double cpuPercent = SampleCpuPercent();
            AppSettings settings = _settingsService.Current;
            RamSeverityBand band = ComputeSeverityBand(mem.LoadPercent, settings.AutoCleanThresholdPercent);

            bool paused = IsAutoCleanPaused();
            DateTime? pausedUntilLocal = paused && _pausedUntilUtc.HasValue
                ? _pausedUntilUtc.Value.ToLocalTime()
                : null;

            SystemMetricsSnapshot snapshot = new SystemMetricsSnapshot(
                mem.TotalBytes,
                mem.AvailableBytes,
                mem.LoadPercent,
                cpuPercent,
                band,
                paused,
                pausedUntilLocal);

            _latestSnapshot = snapshot;
            MetricsUpdated?.Invoke(this, snapshot);
            return snapshot;
        }

        private double SampleCpuPercent()
        {
            if (!NativeMethods.GetSystemTimes(out ulong idle, out ulong kernel, out ulong user))
            {
                return 0.0;
            }

            if (!_hasCpuBaseline)
            {
                _prevIdleTime = idle;
                _prevKernelTime = kernel;
                _prevUserTime = user;
                _hasCpuBaseline = true;
                return 0.0;
            }

            ulong idleDelta = idle >= _prevIdleTime ? idle - _prevIdleTime : 0UL;
            ulong kernelDelta = kernel >= _prevKernelTime ? kernel - _prevKernelTime : 0UL;
            ulong userDelta = user >= _prevUserTime ? user - _prevUserTime : 0UL;

            _prevIdleTime = idle;
            _prevKernelTime = kernel;
            _prevUserTime = user;

            ulong total = kernelDelta + userDelta;
            if (total == 0)
            {
                return 0.0;
            }

            double busy = total >= idleDelta ? (total - idleDelta) : 0.0;
            return Math.Clamp((busy / total) * 100.0, 0.0, 100.0);
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
