using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace ClearCore.Core
{
    /// <summary>
    /// Configures silent Administrator logon startup via Windows Task Scheduler ("ClearCore AutoStart")
    /// with battery-friendly settings and handles clean migration from legacy RamPulse installations.
    /// </summary>
    public static class StartupManager
    {
        public const string TaskName = "ClearCore AutoStart";
        private const string LegacyTaskName = "RamPulse";

        public static string BuildTaskXml(string exePath, string userId)
        {
            string exeDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
            string escapedUser = SecurityElement.Escape(userId) ?? string.Empty;
            string escapedExe = SecurityElement.Escape(exePath) ?? string.Empty;
            string escapedDir = SecurityElement.Escape(exeDirectory) ?? string.Empty;

            return $"""
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Author>Ahmed Farahat</Author>
    <Description>ClearCore silent elevated logon task for memory optimization and safe C: maintenance.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{escapedUser}</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>{escapedUser}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>{escapedExe}</Command>
      <Arguments>--autostart</Arguments>
      <WorkingDirectory>{escapedDir}</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
""";
        }

        public static bool IsStartupRegistered(bool fallbackSetting = false)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = $"/Query /TN \"{TaskName}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using Process? process = Process.Start(psi);
                if (process == null)
                {
                    return fallbackSetting;
                }

                string stdErr = process.StandardError.ReadToEnd();
                process.WaitForExit(5000);

                if (process.ExitCode == 0)
                {
                    return true;
                }

                if (stdErr.Contains("Access is denied", StringComparison.OrdinalIgnoreCase))
                {
                    return fallbackSetting;
                }

                return false;
            }
            catch
            {
                return fallbackSetting;
            }
        }

        public static bool RegisterStartup(out string message, string? customExePath = null)
        {
            string? exePath = string.IsNullOrWhiteSpace(customExePath) ? Environment.ProcessPath : customExePath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                message = "Could not locate ClearCore executable path.";
                return false;
            }

            string userId = GetCurrentUserId();
            string xmlContent = BuildTaskXml(exePath, userId);

            string appDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ClearCore");
            string xmlPath = Path.Combine(appDir, "clearcore_autostart.xml");

            try
            {
                Directory.CreateDirectory(appDir);
                File.WriteAllText(xmlPath, xmlContent, Encoding.Unicode);

                string arguments = $"/Create /TN \"{TaskName}\" /XML \"{xmlPath}\" /F";
                bool ok = RunSchtasks(arguments, out message);
                if (ok && string.IsNullOrWhiteSpace(message))
                {
                    message = "Silent elevated startup registered.";
                }

                return ok;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
            finally
            {
                try
                {
                    if (File.Exists(xmlPath))
                    {
                        File.Delete(xmlPath);
                    }
                }
                catch
                {
                    // Ignore temporary XML removal error.
                }
            }
        }

        public static bool UnregisterStartup(out string message)
        {
            string arguments = $"/Delete /TN \"{TaskName}\" /F";
            bool ok = RunSchtasks(arguments, out message);
            if (ok && string.IsNullOrWhiteSpace(message))
            {
                message = "Silent elevated startup removed.";
            }

            return ok;
        }

        /// <summary>
        /// Cleanly retires legacy RamPulse startup tasks, shortcuts, registry entries,
        /// and running background instance so RamPulse and ClearCore never run side-by-side.
        /// </summary>
        public static void MigrateLegacyRamPulse()
        {
            // 1. Remove legacy Run registry value if any
            try
            {
                using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run",
                    writable: true);
                if (runKey?.GetValue(LegacyTaskName) != null)
                {
                    runKey.DeleteValue(LegacyTaskName, throwOnMissingValue: false);
                }
            }
            catch
            {
                // Ignore if absent.
            }

            // 2. Remove legacy Start Menu shortcut
            try
            {
                string legacyShortcut = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft",
                    "Windows",
                    "Start Menu",
                    "Programs",
                    "RamPulse.lnk");
                if (File.Exists(legacyShortcut))
                {
                    File.Delete(legacyShortcut);
                }
            }
            catch
            {
                // Ignore.
            }

            if (!PrivilegeManager.IsProcessElevated())
            {
                return;
            }

            // 3. Remove legacy scheduled task
            try
            {
                using Process? p = Process.Start(new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = $"/Delete /TN \"{LegacyTaskName}\" /F",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                });
                p?.WaitForExit(5000);
            }
            catch
            {
                // Ignore if task was already deleted.
            }

            // 4. Stop superseded RamPulse process only (never touches user apps)
            try
            {
                Process[] legacyProcs = Process.GetProcessesByName(LegacyTaskName);
                foreach (Process proc in legacyProcs)
                {
                    try
                    {
                        if (proc.Id != Environment.ProcessId)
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
                        // Ignore.
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
            catch
            {
                // Ignore.
            }

            // 5. Remove legacy %LOCALAPPDATA%\RamPulse folder once unlocked
            try
            {
                string legacyDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    LegacyTaskName);
                if (Directory.Exists(legacyDir))
                {
                    Directory.Delete(legacyDir, recursive: true);
                }
            }
            catch
            {
                // Leave if a file handle is still closing.
            }
        }

        private static string GetCurrentUserId()
        {
            try
            {
                using WindowsIdentity identity = WindowsIdentity.GetCurrent();
                if (!string.IsNullOrWhiteSpace(identity.Name))
                {
                    return identity.Name;
                }
            }
            catch
            {
                // Fallback below.
            }

            return string.IsNullOrWhiteSpace(Environment.UserDomainName)
                ? Environment.UserName
                : $"{Environment.UserDomainName}\\{Environment.UserName}";
        }

        private static bool RunSchtasks(string arguments, out string message)
        {
            bool elevated = PrivilegeManager.IsProcessElevated();

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = arguments
                };

                if (elevated)
                {
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                }
                else
                {
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                }

                using Process? process = Process.Start(psi);
                if (process == null)
                {
                    message = "Failed to launch schtasks.exe.";
                    return false;
                }

                string stdOut = elevated ? process.StandardOutput.ReadToEnd() : string.Empty;
                string stdErr = elevated ? process.StandardError.ReadToEnd() : string.Empty;
                if (!process.WaitForExit(15000))
                {
                    message = "Task Scheduler command timed out.";
                    return false;
                }

                if (process.ExitCode == 0)
                {
                    message = stdOut.Trim();
                    return true;
                }

                message = string.IsNullOrWhiteSpace(stdErr)
                    ? $"schtasks exited with code {process.ExitCode}."
                    : stdErr.Trim();
                return false;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                message = "Administrator approval was cancelled.";
                return false;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }
    }
}
