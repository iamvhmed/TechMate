using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CleanerMate.Services
{
    public sealed record ActivityLogEntry(
        string Timestamp,
        string TriggerType,
        string BeforeAfter,
        string Freed,
        string Details);

    /// <summary>
    /// Writes rotating activity logs to %LOCALAPPDATA%\CleanerMate\logs\cleanermate.log
    /// (2 MB max per file, 3 files retained).
    /// </summary>
    public sealed class LogService
    {
        public const long DefaultMaxFileBytes = 2L * 1024L * 1024L;
        public const int MaxRetainedFiles = 3;
        private const int MaxInMemoryEntries = 100;
        private const string BaseFileName = "cleanermate.log";
        private const string Archive1Name = "cleanermate.1.log";
        private const string Archive2Name = "cleanermate.2.log";

        private readonly object _sync = new object();
        private readonly string _logDirectory;
        private readonly string _activeLogPath;
        private readonly long _maxFileBytes;
        private readonly List<ActivityLogEntry> _recentEntries = new List<ActivityLogEntry>(MaxInMemoryEntries);

        public LogService(string? customLogDirectory = null, long maxFileBytes = DefaultMaxFileBytes)
        {
            _logDirectory = string.IsNullOrWhiteSpace(customLogDirectory)
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CleanerMate",
                    "logs")
                : customLogDirectory;
            _activeLogPath = Path.Combine(_logDirectory, BaseFileName);
            _maxFileBytes = Math.Max(512, maxFileBytes);

            LoadRecentEntriesFromDisk();
        }

        public string LogDirectory => _logDirectory;
        public string ActiveLogPath => _activeLogPath;

        public IReadOnlyList<ActivityLogEntry> GetRecentEntries()
        {
            lock (_sync)
            {
                return _recentEntries.ToArray();
            }
        }

        public void LogActivity(string triggerType, string beforeAfter, string freed, string details)
        {
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            ActivityLogEntry entry = new ActivityLogEntry(
                timestamp,
                SanitizeField(triggerType),
                SanitizeField(beforeAfter),
                SanitizeField(freed),
                SanitizeField(details));

            string line = $"{entry.Timestamp} | {entry.TriggerType} | {entry.BeforeAfter} | {entry.Freed} | {entry.Details}{Environment.NewLine}";
            byte[] bytes = Encoding.UTF8.GetBytes(line);

            lock (_sync)
            {
                AppendWithRotationLocked(bytes);
                _recentEntries.Insert(0, entry);
                if (_recentEntries.Count > MaxInMemoryEntries)
                {
                    _recentEntries.RemoveAt(_recentEntries.Count - 1);
                }
            }
        }

        public void LogInfo(string category, string message)
        {
            LogActivity(category, "-", "-", message);
        }

        private static string SanitizeField(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "-";
            }

            return value.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private void AppendWithRotationLocked(byte[] bytes)
        {
            try
            {
                Directory.CreateDirectory(_logDirectory);

                long currentLength = File.Exists(_activeLogPath) ? new FileInfo(_activeLogPath).Length : 0L;
                if (currentLength + bytes.Length > _maxFileBytes)
                {
                    RotateFilesLocked();
                }

                using FileStream fs = new FileStream(
                    _activeLogPath,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.Read);
                fs.Write(bytes, 0, bytes.Length);
            }
            catch
            {
                // Logging errors are swallowed safely.
            }
        }

        private void RotateFilesLocked()
        {
            string archive1 = Path.Combine(_logDirectory, Archive1Name);
            string archive2 = Path.Combine(_logDirectory, Archive2Name);

            if (File.Exists(archive2))
            {
                File.Delete(archive2);
            }

            if (File.Exists(archive1))
            {
                File.Move(archive1, archive2, overwrite: true);
            }

            if (File.Exists(_activeLogPath))
            {
                File.Move(_activeLogPath, archive1, overwrite: true);
            }
        }

        private void LoadRecentEntriesFromDisk()
        {
            try
            {
                if (!File.Exists(_activeLogPath))
                {
                    return;
                }

                const int maxTailBytes = 32 * 1024;
                string content;
                using (FileStream fs = new FileStream(_activeLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length > maxTailBytes)
                    {
                        fs.Seek(-maxTailBytes, SeekOrigin.End);
                    }

                    using StreamReader reader = new StreamReader(fs, Encoding.UTF8);
                    content = reader.ReadToEnd();
                }

                string[] lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string line in lines.Reverse())
                {
                    if (_recentEntries.Count >= MaxInMemoryEntries)
                    {
                        break;
                    }

                    string[] parts = line.Split(" | ", StringSplitOptions.None);
                    if (parts.Length >= 5)
                    {
                        _recentEntries.Add(new ActivityLogEntry(parts[0], parts[1], parts[2], parts[3], parts[4]));
                    }
                }
            }
            catch
            {
                // Ignore log hydration errors.
            }
        }
    }
}
