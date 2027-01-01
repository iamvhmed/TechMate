using System;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace CleanerMate.Core
{
    /// <summary>
    /// Inspects process elevation state and enables NT token privileges when running elevated.
    /// </summary>
    internal static class PrivilegeManager
    {
        public static bool IsProcessElevated()
        {
            try
            {
                using WindowsIdentity identity = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static bool TryEnablePrivilege(string privilegeName)
        {
            if (string.IsNullOrWhiteSpace(privilegeName))
            {
                return false;
            }

            IntPtr tokenHandle = IntPtr.Zero;
            try
            {
                if (!NativeMethods.OpenProcessToken(
                        NativeMethods.GetCurrentProcess(),
                        NativeMethods.TOKEN_ADJUST_PRIVILEGES | NativeMethods.TOKEN_QUERY,
                        out tokenHandle))
                {
                    return false;
                }

                if (!NativeMethods.LookupPrivilegeValue(null, privilegeName, out NativeMethods.LUID luid))
                {
                    return false;
                }

                NativeMethods.TOKEN_PRIVILEGES tokenPrivileges = new NativeMethods.TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = NativeMethods.SE_PRIVILEGE_ENABLED
                };

                bool adjusted = NativeMethods.AdjustTokenPrivileges(
                    tokenHandle,
                    false,
                    ref tokenPrivileges,
                    (uint)Marshal.SizeOf<NativeMethods.TOKEN_PRIVILEGES>(),
                    IntPtr.Zero,
                    IntPtr.Zero);

                int lastError = Marshal.GetLastWin32Error();
                return adjusted && lastError == NativeMethods.ERROR_SUCCESS;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (tokenHandle != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(tokenHandle);
                }
            }
        }

        public static bool TryEnableProfileSingleProcessPrivilege()
        {
            return TryEnablePrivilege(NativeMethods.SE_PROFILE_SINGLE_PROCESS_NAME);
        }
    }
}
