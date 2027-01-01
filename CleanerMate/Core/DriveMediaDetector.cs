using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CleanerMate.Core
{
    /// <summary>
    /// Detects whether a Windows volume resides on solid-state storage (SSD / NVMe)
    /// using Win32 IOCTL_STORAGE_QUERY_PROPERTY so ReTrim is never run as defragmentation.
    /// </summary>
    public static class DriveMediaDetector
    {
        public static bool IsDriveSsd(char driveLetter)
        {
            char upper = char.ToUpperInvariant(driveLetter);
            if (upper < 'A' || upper > 'Z')
            {
                return false;
            }

            string devicePath = $@"\\.\{upper}:";
            try
            {
                using SafeFileHandle handle = NativeMethods.CreateFile(
                    devicePath,
                    dwDesiredAccess: 0, // Metadata-only query; works with or without elevation.
                    dwShareMode: NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                    lpSecurityAttributes: IntPtr.Zero,
                    dwCreationDisposition: NativeMethods.OPEN_EXISTING,
                    dwFlagsAndAttributes: 0,
                    hTemplateFile: IntPtr.Zero);

                if (handle.IsInvalid)
                {
                    return false;
                }

                NativeMethods.STORAGE_PROPERTY_QUERY trimQuery = new NativeMethods.STORAGE_PROPERTY_QUERY
                {
                    PropertyId = NativeMethods.StorageDeviceTrimProperty,
                    QueryType = NativeMethods.PropertyStandardQuery
                };

                if (NativeMethods.DeviceIoControl(
                        handle,
                        NativeMethods.IOCTL_STORAGE_QUERY_PROPERTY,
                        ref trimQuery,
                        Marshal.SizeOf<NativeMethods.STORAGE_PROPERTY_QUERY>(),
                        out NativeMethods.DEVICE_TRIM_DESCRIPTOR trimDesc,
                        Marshal.SizeOf<NativeMethods.DEVICE_TRIM_DESCRIPTOR>(),
                        out uint bytesReturned,
                        IntPtr.Zero) &&
                    bytesReturned >= Marshal.SizeOf<NativeMethods.DEVICE_TRIM_DESCRIPTOR>() &&
                    trimDesc.TrimEnabled)
                {
                    return true;
                }

                NativeMethods.STORAGE_PROPERTY_QUERY seekQuery = new NativeMethods.STORAGE_PROPERTY_QUERY
                {
                    PropertyId = NativeMethods.StorageDeviceSeekPenaltyProperty,
                    QueryType = NativeMethods.PropertyStandardQuery
                };

                if (NativeMethods.DeviceIoControl(
                        handle,
                        NativeMethods.IOCTL_STORAGE_QUERY_PROPERTY,
                        ref seekQuery,
                        Marshal.SizeOf<NativeMethods.STORAGE_PROPERTY_QUERY>(),
                        out NativeMethods.DEVICE_SEEK_PENALTY_DESCRIPTOR seekDesc,
                        Marshal.SizeOf<NativeMethods.DEVICE_SEEK_PENALTY_DESCRIPTOR>(),
                        out bytesReturned,
                        IntPtr.Zero) &&
                    bytesReturned >= Marshal.SizeOf<NativeMethods.DEVICE_SEEK_PENALTY_DESCRIPTOR>())
                {
                    return !seekDesc.IncursSeekPenalty;
                }
            }
            catch
            {
                // Safe fallback: treat unknown devices conservatively (skip ReTrim).
            }

            return false;
        }

        /// <summary>
        /// Builds the PowerShell command for SSD ReTrim ONLY. Returns null for non-SSD drives
        /// so ClearCore never triggers defragmentation.
        /// </summary>
        public static string? BuildReTrimCommand(char driveLetter, bool isSsd)
        {
            if (!isSsd)
            {
                return null;
            }

            char upper = char.ToUpperInvariant(driveLetter);
            if (upper < 'A' || upper > 'Z')
            {
                return null;
            }

            return $"Optimize-Volume -DriveLetter {upper} -ReTrim -ErrorAction SilentlyContinue";
        }
    }
}
