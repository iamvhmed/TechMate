using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ClearCore.Core;

namespace ClearCore.Services
{
    public enum AutoCleanScheduleMode
    {
        SmartCooldown15 = 0,
        SmartCooldown30 = 1,
        Periodic30 = 2,
        Periodic60 = 3
    }

    public sealed class AppSettings
    {
        public string Language { get; set; } = LocalizationService.LangEnglish;
        public bool EnableAutoClean { get; set; } = true;
        public int AutoCleanThresholdPercent { get; set; } = 75;
        public AutoCleanScheduleMode ScheduleMode { get; set; } = AutoCleanScheduleMode.SmartCooldown15;
        public bool PurgeStandbyList { get; set; } = true;
        public bool StartWithWindows { get; set; } = true;
        public bool ShowFloatingCapsule { get; set; } = true;
        public bool CapsuleDesktopOnly { get; set; } = true;
        public double? CapsuleLeft { get; set; }
        public double? CapsuleTop { get; set; }

        // 10-color live theme persistence (App + independent/synced Capsule)
        public string AppThemeId { get; set; } = ThemeService.DefaultThemeId;
        public string CapsuleThemeId { get; set; } = ThemeService.DefaultThemeId;
        public bool SyncCapsuleTheme { get; set; } = true;

        public List<string> ExcludedProcesses { get; set; } = new List<string>();

        // Deep C: & Monthly Cleanup settings
        public bool EnableMonthlyClean { get; set; } = true;
        public DateTime? MonthlyScheduleAnchorUtc { get; set; }
        public DateTime? LastMonthlyCleanUtc { get; set; }
        public long LastMonthlyCleanFreedBytes { get; set; }

        public void Normalize()
        {
            Language = string.Equals(Language, LocalizationService.LangEgyptianArabic, StringComparison.OrdinalIgnoreCase)
                ? LocalizationService.LangEgyptianArabic
                : LocalizationService.LangEnglish;

            AutoCleanThresholdPercent = Math.Clamp(AutoCleanThresholdPercent, 60, 90);

            if (!Enum.IsDefined(typeof(AutoCleanScheduleMode), ScheduleMode))
            {
                ScheduleMode = AutoCleanScheduleMode.SmartCooldown15;
            }

            AppThemeId = ThemeService.NormalizeThemeId(AppThemeId);
            CapsuleThemeId = ThemeService.NormalizeThemeId(CapsuleThemeId);

            if (!MonthlyScheduleAnchorUtc.HasValue)
            {
                MonthlyScheduleAnchorUtc = DateTime.UtcNow;
            }

            List<string> cleaned = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ExcludedProcesses != null)
            {
                foreach (string entry in ExcludedProcesses)
                {
                    string norm = MemoryCleaner.NormalizeProcessName(entry);
                    if (norm.Length > 0 && seen.Add(norm))
                    {
                        cleaned.Add(norm);
                    }
                }
            }

            cleaned.Sort(StringComparer.OrdinalIgnoreCase);
            ExcludedProcesses = cleaned;
        }

        public AppSettings Clone()
        {
            return new AppSettings
            {
                Language = Language,
                EnableAutoClean = EnableAutoClean,
                AutoCleanThresholdPercent = AutoCleanThresholdPercent,
                ScheduleMode = ScheduleMode,
                PurgeStandbyList = PurgeStandbyList,
                StartWithWindows = StartWithWindows,
                ShowFloatingCapsule = ShowFloatingCapsule,
                CapsuleDesktopOnly = CapsuleDesktopOnly,
                CapsuleLeft = CapsuleLeft,
                CapsuleTop = CapsuleTop,
                AppThemeId = AppThemeId,
                CapsuleThemeId = CapsuleThemeId,
                SyncCapsuleTheme = SyncCapsuleTheme,
                ExcludedProcesses = new List<string>(ExcludedProcesses),
                EnableMonthlyClean = EnableMonthlyClean,
                MonthlyScheduleAnchorUtc = MonthlyScheduleAnchorUtc,
                LastMonthlyCleanUtc = LastMonthlyCleanUtc,
                LastMonthlyCleanFreedBytes = LastMonthlyCleanFreedBytes
            };
        }
    }

    /// <summary>
    /// Persists ClearCore configuration to %LOCALAPPDATA%\ClearCore\settings.json via atomic file replacement.
    /// </summary>
    public sealed class SettingsService
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private readonly object _sync = new object();
        private readonly string _settingsPath;
        private AppSettings _current;

        public SettingsService(string? customSettingsPath = null)
        {
            if (string.IsNullOrWhiteSpace(customSettingsPath))
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ClearCore");
                _settingsPath = Path.Combine(dir, "settings.json");
            }
            else
            {
                _settingsPath = customSettingsPath;
            }

            _current = LoadFromDisk();
        }

        public string SettingsPath => _settingsPath;

        public AppSettings Current
        {
            get
            {
                lock (_sync)
                {
                    return _current.Clone();
                }
            }
        }

        public event EventHandler<AppSettings>? SettingsChanged;

        public void Update(Action<AppSettings> mutate, bool notify = true)
        {
            AppSettings snapshot;
            lock (_sync)
            {
                mutate(_current);
                _current.Normalize();
                SaveToDiskLocked(_current);
                snapshot = _current.Clone();
            }

            if (notify)
            {
                SettingsChanged?.Invoke(this, snapshot);
            }
        }

        private AppSettings LoadFromDisk()
        {
            try
            {
                if (!File.Exists(_settingsPath))
                {
                    AppSettings defaults = new AppSettings();
                    defaults.Normalize();
                    return defaults;
                }

                string json = File.ReadAllText(_settingsPath);
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded == null)
                {
                    AppSettings fallback = new AppSettings();
                    fallback.Normalize();
                    return fallback;
                }

                loaded.Normalize();
                return loaded;
            }
            catch
            {
                AppSettings fallback = new AppSettings();
                fallback.Normalize();
                return fallback;
            }
        }

        private void SaveToDiskLocked(AppSettings settings)
        {
            string? dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tmpPath = _settingsPath + ".tmp";
            byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(settings, JsonOptions);

            using (FileStream fs = new FileStream(
                tmpPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.WriteThrough))
            {
                fs.Write(utf8, 0, utf8.Length);
                fs.Flush(flushToDisk: true);
            }

            File.Move(tmpPath, _settingsPath, overwrite: true);
        }
    }
}
