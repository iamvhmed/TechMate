using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace CleanerMate.Services
{
    /// <summary>
    /// Privacy-safe local crash and unhandled exception logger writing to
    /// %LOCALAPPDATA%\CleanerMate\logs\crash.log with automatic %USERPROFILE% path
    /// redaction and a 1 MB size rotation cap.
    /// </summary>
    public sealed class CrashLogger
    {
        public const long DefaultMaxCrashLogBytes = 1024L * 1024L; // 1 MB cap
        public const string CrashFileName = "crash.log";
        public const string BackupCrashFileName = "crash.prev.log";

        private static readonly Regex UsersPathRegex = new Regex(
            @"[A-Za-z]:[\\/]Users[\\/][^\\/\r\n""'<>|*?]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly object _sync = new object();
        private readonly string _logDirectory;
        private readonly string _crashLogPath;
        private readonly long _maxFileBytes;
        private readonly string _appVersion;

        public CrashLogger(
            string? customLogDirectory = null,
            long maxFileBytes = DefaultMaxCrashLogBytes,
            string? appVersionOverride = null)
        {
            _logDirectory = string.IsNullOrWhiteSpace(customLogDirectory)
                ? GetDefaultLogDirectory()
                : customLogDirectory;

            _crashLogPath = Path.Combine(_logDirectory, CrashFileName);
            _maxFileBytes = Math.Max(1024L, maxFileBytes);
            _appVersion = !string.IsNullOrWhiteSpace(appVersionOverride)
                ? appVersionOverride
                : ResolveAppVersion();
        }

        public string LogDirectory => _logDirectory;
        public string CrashLogPath => _crashLogPath;

        public static string GetDefaultLogDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CleanerMate",
                "logs");
        }

        public static bool TryOpenLogsFolder(string? customLogDirectory = null)
        {
            try
            {
                string dir = string.IsNullOrWhiteSpace(customLogDirectory)
                    ? GetDefaultLogDirectory()
                    : customLogDirectory;

                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{dir}\"",
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Redacts %USERPROFILE%, C:\Users\&lt;Username&gt;, and local Windows account names
        /// so crash reports can be attached to GitHub Issues safely without leaking personal info.
        /// </summary>
        public static string SanitizeSensitiveText(string? input, string? extraUsernameToRedact = null)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            string result = input;

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(userProfile))
            {
                string trimmedProfile = userProfile.TrimEnd('\\', '/');
                result = ReplaceIgnoreCase(result, trimmedProfile, "%USERPROFILE%");
                result = ReplaceIgnoreCase(result, trimmedProfile.Replace('\\', '/'), "%USERPROFILE%");
            }

            result = UsersPathRegex.Replace(result, "%USERPROFILE%");

            string currentUser = Environment.UserName;
            if (!string.IsNullOrWhiteSpace(currentUser) && currentUser.Length >= 3)
            {
                string domainUser = $"{Environment.UserDomainName}\\{currentUser}";
                result = ReplaceIgnoreCase(result, domainUser, @"%USERDOMAIN%\%USERNAME%");
                result = ReplaceIgnoreCase(result, currentUser, "%USERNAME%");
            }

            if (!string.IsNullOrWhiteSpace(extraUsernameToRedact) && extraUsernameToRedact.Length >= 3)
            {
                result = ReplaceIgnoreCase(result, extraUsernameToRedact, "%USERNAME%");
            }

            return result;
        }

        public void LogException(string source, Exception? exception, bool isTerminating = false)
        {
            try
            {
                string utcTimestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                string osVersion = Environment.OSVersion.VersionString;
                string runtimeVersion = Environment.Version.ToString();
                string rawDetails = exception?.ToString() ?? "(Null exception object)";
                string sanitizedDetails = SanitizeSensitiveText(rawDetails);
                string sanitizedSource = SanitizeSensitiveText(source);

                StringBuilder sb = new StringBuilder(512);
                sb.AppendLine("================================================================");
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "Timestamp (UTC) : {0}{1}",
                    utcTimestamp,
                    Environment.NewLine);
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "Cleaner Mate    : v{0} | Source: {1} | Terminating: {2}{3}",
                    _appVersion,
                    sanitizedSource,
                    isTerminating ? "Yes" : "No",
                    Environment.NewLine);
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "Environment     : {0} | .NET {1} (x64){2}",
                    osVersion,
                    runtimeVersion,
                    Environment.NewLine);
                sb.AppendLine("----------------------------------------------------------------");
                sb.AppendLine(sanitizedDetails);
                sb.AppendLine();

                byte[] payload = Encoding.UTF8.GetBytes(sb.ToString());

                lock (_sync)
                {
                    Directory.CreateDirectory(_logDirectory);
                    RotateIfNeededLocked(payload.Length);

                    using FileStream fs = new FileStream(
                        _crashLogPath,
                        FileMode.Append,
                        FileAccess.Write,
                        FileShare.Read);
                    fs.Write(payload, 0, payload.Length);
                    fs.Flush();
                }
            }
            catch
            {
                // Crash logger must never throw二次 exceptions during error handling.
            }
        }

        private void RotateIfNeededLocked(int incomingBytes)
        {
            if (!File.Exists(_crashLogPath))
            {
                return;
            }

            long existingLen = new FileInfo(_crashLogPath).Length;
            if (existingLen + incomingBytes <= _maxFileBytes && existingLen <= _maxFileBytes)
            {
                return;
            }

            string backupPath = Path.Combine(_logDirectory, BackupCrashFileName);
            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

            File.Move(_crashLogPath, backupPath, overwrite: true);
        }

        private static string ReplaceIgnoreCase(string text, string oldValue, string newValue)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(oldValue))
            {
                return text;
            }

            return Regex.Replace(
                text,
                Regex.Escape(oldValue),
                newValue.Replace("$", "$$"),
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static string ResolveAppVersion()
        {
            Version? v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null)
            {
                return "2.3.0";
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}.{1}.{2}",
                v.Major,
                v.Minor,
                Math.Max(0, v.Build));
        }
    }
}
