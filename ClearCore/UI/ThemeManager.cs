using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ClearCore.Core;
using ClearCore.Services;
using Microsoft.Win32;

namespace ClearCore.UI
{
    /// <summary>
    /// Manages Windows 11 Dark/Light Fluent theme brushes and DWM window attributes.
    /// </summary>
    public sealed class ThemeManager : IDisposable
    {
        private string _themeMode = "System";
        private bool _isDark = true;
        private bool _disposed;

        public bool IsDark => _isDark;
        public string ThemeMode => _themeMode;

        public event EventHandler<bool>? ThemeChanged;

        public ThemeManager()
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }

        public void ApplyTheme(string mode)
        {
            _themeMode = mode is "Dark" or "Light" ? mode : "System";
            bool dark = _themeMode switch
            {
                "Dark" => true,
                "Light" => false,
                _ => DetectSystemPrefersDark()
            };

            _isDark = dark;
            UpdateApplicationBrushes(dark);
            ThemeChanged?.Invoke(this, dark);
        }

        public static bool DetectSystemPrefersDark()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                object? val = key?.GetValue("AppsUseLightTheme");
                if (val is int intVal)
                {
                    return intVal == 0;
                }
            }
            catch
            {
                // Default to dark theme.
            }

            return true;
        }

        public static void ApplyWindowDwmAttributes(Window window, bool isDark, bool roundCorners = true)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                {
                    return;
                }

                int darkVal = isDark ? 1 : 0;
                _ = NativeMethods.DwmSetWindowAttribute(
                    hwnd,
                    NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE,
                    ref darkVal,
                    sizeof(int));

                if (roundCorners)
                {
                    int cornerVal = NativeMethods.DWMWCP_ROUND;
                    _ = NativeMethods.DwmSetWindowAttribute(
                        hwnd,
                        NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                        ref cornerVal,
                        sizeof(int));
                }
            }
            catch
            {
                // Visual DWM attributes are optional.
            }
        }

        public static Color GetBandColor(RamSeverityBand band)
        {
            return band switch
            {
                RamSeverityBand.HighRed => Color.FromRgb(0xEF, 0x44, 0x44),
                RamSeverityBand.RisingAmber => Color.FromRgb(0xF5, 0x9E, 0x0B),
                _ => Color.FromRgb(0x10, 0xB9, 0x81)
            };
        }

        private static SolidColorBrush MakeFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static void UpdateApplicationBrushes(bool dark)
        {
            Application? app = Application.Current;
            if (app == null)
            {
                return;
            }

            ResourceDictionary res = app.Resources;
            if (dark)
            {
                res["WindowBgBrush"] = MakeFrozenBrush(0xFF, 0x13, 0x17, 0x20);
                res["HeaderBgBrush"] = MakeFrozenBrush(0xFF, 0x18, 0x1D, 0x27);
                res["CapsuleBgBrush"] = MakeFrozenBrush(0xEB, 0x14, 0x19, 0x23);
                res["CardBgBrush"] = MakeFrozenBrush(0xFF, 0x1C, 0x22, 0x2E);
                res["CardBorderBrush"] = MakeFrozenBrush(0x28, 0xFF, 0xFF, 0xFF);
                res["CardHoverBrush"] = MakeFrozenBrush(0xFF, 0x25, 0x2C, 0x3B);
                res["TextPrimaryBrush"] = MakeFrozenBrush(0xFF, 0xF3, 0xF5, 0xF8);
                res["TextSecondaryBrush"] = MakeFrozenBrush(0xFF, 0x9B, 0xA4, 0xB4);
                res["AccentBrush"] = MakeFrozenBrush(0xFF, 0x10, 0xB9, 0x81);
                res["AccentHoverBrush"] = MakeFrozenBrush(0xFF, 0x34, 0xD3, 0x99);
                res["AccentPressedBrush"] = MakeFrozenBrush(0xFF, 0x05, 0x96, 0x69);
                res["BadgeBgBrush"] = MakeFrozenBrush(0x26, 0x10, 0xB9, 0x81);
                res["BadgeTextBrush"] = MakeFrozenBrush(0xFF, 0x34, 0xD3, 0x99);
                res["GaugeTrackBrush"] = MakeFrozenBrush(0x36, 0xFF, 0xFF, 0xFF);
                res["SuccessBrush"] = MakeFrozenBrush(0xFF, 0x10, 0xB9, 0x81);
                res["WarningBrush"] = MakeFrozenBrush(0xFF, 0xF5, 0x9E, 0x0B);
                res["DangerBrush"] = MakeFrozenBrush(0xFF, 0xEF, 0x44, 0x44);
                res["InputBgBrush"] = MakeFrozenBrush(0xFF, 0x10, 0x14, 0x1C);
                res["RowAltBgBrush"] = MakeFrozenBrush(0xFF, 0x18, 0x1D, 0x28);
            }
            else
            {
                res["WindowBgBrush"] = MakeFrozenBrush(0xFF, 0xF3, 0xF6, 0xFA);
                res["HeaderBgBrush"] = MakeFrozenBrush(0xFF, 0xFF, 0xFF, 0xFF);
                res["CapsuleBgBrush"] = MakeFrozenBrush(0xF0, 0xFF, 0xFF, 0xFF);
                res["CardBgBrush"] = MakeFrozenBrush(0xFF, 0xFF, 0xFF, 0xFF);
                res["CardBorderBrush"] = MakeFrozenBrush(0x1E, 0x0F, 0x17, 0x2A);
                res["CardHoverBrush"] = MakeFrozenBrush(0xFF, 0xEE, 0xF2, 0xF7);
                res["TextPrimaryBrush"] = MakeFrozenBrush(0xFF, 0x0F, 0x17, 0x2A);
                res["TextSecondaryBrush"] = MakeFrozenBrush(0xFF, 0x47, 0x55, 0x69);
                res["AccentBrush"] = MakeFrozenBrush(0xFF, 0x0D, 0x94, 0x88);
                res["AccentHoverBrush"] = MakeFrozenBrush(0xFF, 0x0F, 0x76, 0x6E);
                res["AccentPressedBrush"] = MakeFrozenBrush(0xFF, 0x11, 0x5E, 0x59);
                res["BadgeBgBrush"] = MakeFrozenBrush(0x22, 0x0D, 0x94, 0x88);
                res["BadgeTextBrush"] = MakeFrozenBrush(0xFF, 0x0F, 0x76, 0x6E);
                res["GaugeTrackBrush"] = MakeFrozenBrush(0x24, 0x0F, 0x17, 0x2A);
                res["SuccessBrush"] = MakeFrozenBrush(0xFF, 0x05, 0x96, 0x69);
                res["WarningBrush"] = MakeFrozenBrush(0xFF, 0xD9, 0x77, 0x06);
                res["DangerBrush"] = MakeFrozenBrush(0xFF, 0xDC, 0x26, 0x26);
                res["InputBgBrush"] = MakeFrozenBrush(0xFF, 0xF8, 0xFA, 0xFC);
                res["RowAltBgBrush"] = MakeFrozenBrush(0xFF, 0xF8, 0xFA, 0xFC);
            }
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (_themeMode != "System")
            {
                return;
            }

            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
            {
                Application.Current?.Dispatcher.BeginInvoke(() => ApplyTheme("System"));
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }
    }
}
