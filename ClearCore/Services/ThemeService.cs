using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ClearCore.Core;

namespace ClearCore.Services
{
    public sealed record ThemeDefinition(
        string Id,
        string NameKey,
        bool IsDark,
        string SwatchHex,
        string AppBgHex,
        string HeaderBgHex,
        string SurfaceHex,
        string SurfaceHoverHex,
        string InputBgHex,
        string RowAltBgHex,
        string BorderHex,
        string AccentHex,
        string AccentHoverHex,
        string AccentPressedHex,
        string AccentSoftHex,
        string AccentBorderHex,
        string AccentFgHex,
        string TextPrimaryHex,
        string TextSecondaryHex,
        string TrackHex,
        string CapsuleBgHex,
        string CapsuleBorderHex,
        string CapsuleDotRingHex);

    /// <summary>
    /// Live 10-color theme engine driving DynamicResource brushes across both SettingsWindow
    /// and FloatingCapsuleWindow (with synced or independent capsule themes).
    /// </summary>
    public sealed class ThemeService : IDisposable
    {
        public const string DefaultThemeId = "emerald";

        public static readonly IReadOnlyList<ThemeDefinition> AllThemes = new ThemeDefinition[]
        {
            new(
                Id: "emerald",
                NameKey: "ThemeEmerald",
                IsDark: true,
                SwatchHex: "#10B981",
                AppBgHex: "#FF0E131B",
                HeaderBgHex: "#FF131924",
                SurfaceHex: "#FF171F2C",
                SurfaceHoverHex: "#FF202B3D",
                InputBgHex: "#FF0C1118",
                RowAltBgHex: "#FF141B26",
                BorderHex: "#26FFFFFF",
                AccentHex: "#FF10B981",
                AccentHoverHex: "#FF34D399",
                AccentPressedHex: "#FF059669",
                AccentSoftHex: "#2410B981",
                AccentBorderHex: "#6610B981",
                AccentFgHex: "#FF041C14",
                TextPrimaryHex: "#FFF3F6FA",
                TextSecondaryHex: "#FF9AA6B8",
                TrackHex: "#36FFFFFF",
                CapsuleBgHex: "#ED111722",
                CapsuleBorderHex: "#8010B981",
                CapsuleDotRingHex: "#E60A0F18"),

            new(
                Id: "ocean",
                NameKey: "ThemeOcean",
                IsDark: true,
                SwatchHex: "#38BDF8",
                AppBgHex: "#FF0A111F",
                HeaderBgHex: "#FF0F182B",
                SurfaceHex: "#FF131F36",
                SurfaceHoverHex: "#FF1C2C4A",
                InputBgHex: "#FF090F1C",
                RowAltBgHex: "#FF101A2E",
                BorderHex: "#26E2E8F0",
                AccentHex: "#FF38BDF8",
                AccentHoverHex: "#FF7DD3FC",
                AccentPressedHex: "#FF0284C7",
                AccentSoftHex: "#2438BDF8",
                AccentBorderHex: "#6638BDF8",
                AccentFgHex: "#FF061926",
                TextPrimaryHex: "#FFF1F5F9",
                TextSecondaryHex: "#FF94A3B8",
                TrackHex: "#36E2E8F0",
                CapsuleBgHex: "#ED0D1628",
                CapsuleBorderHex: "#8038BDF8",
                CapsuleDotRingHex: "#E608101E"),

            new(
                Id: "violet",
                NameKey: "ThemeViolet",
                IsDark: true,
                SwatchHex: "#A855F7",
                AppBgHex: "#FF120E1D",
                HeaderBgHex: "#FF181327",
                SurfaceHex: "#FF1E1730",
                SurfaceHoverHex: "#FF2A2142",
                InputBgHex: "#FF0F0B19",
                RowAltBgHex: "#FF191329",
                BorderHex: "#28EDE9FE",
                AccentHex: "#FFA855F7",
                AccentHoverHex: "#FFC084FC",
                AccentPressedHex: "#FF9333EA",
                AccentSoftHex: "#28A855F7",
                AccentBorderHex: "#70A855F7",
                AccentFgHex: "#FFFFFFFF",
                TextPrimaryHex: "#FFF5F3FF",
                TextSecondaryHex: "#FFB0A6CB",
                TrackHex: "#38EDE9FE",
                CapsuleBgHex: "#ED171127",
                CapsuleBorderHex: "#88A855F7",
                CapsuleDotRingHex: "#E60D0918"),

            new(
                Id: "crimson",
                NameKey: "ThemeCrimson",
                IsDark: true,
                SwatchHex: "#F43F5E",
                AppBgHex: "#FF160E13",
                HeaderBgHex: "#FF1E131A",
                SurfaceHex: "#FF24171F",
                SurfaceHoverHex: "#FF33202B",
                InputBgHex: "#FF120B10",
                RowAltBgHex: "#FF1F141B",
                BorderHex: "#28FFE4E6",
                AccentHex: "#FFF43F5E",
                AccentHoverHex: "#FFFB7185",
                AccentPressedHex: "#FFE11D48",
                AccentSoftHex: "#28F43F5E",
                AccentBorderHex: "#70F43F5E",
                AccentFgHex: "#FFFFFFFF",
                TextPrimaryHex: "#FFFFF1F2",
                TextSecondaryHex: "#FFC7A6B0",
                TrackHex: "#36FFE4E6",
                CapsuleBgHex: "#ED1C1118",
                CapsuleBorderHex: "#88F43F5E",
                CapsuleDotRingHex: "#F20E090C"),

            new(
                Id: "amber",
                NameKey: "ThemeAmber",
                IsDark: true,
                SwatchHex: "#F59E0B",
                AppBgHex: "#FF15110B",
                HeaderBgHex: "#FF1D170F",
                SurfaceHex: "#FF231C13",
                SurfaceHoverHex: "#FF31271A",
                InputBgHex: "#FF110E09",
                RowAltBgHex: "#FF1E1810",
                BorderHex: "#28FEF3C7",
                AccentHex: "#FFF59E0B",
                AccentHoverHex: "#FFFBBF24",
                AccentPressedHex: "#FFD97706",
                AccentSoftHex: "#26F59E0B",
                AccentBorderHex: "#70F59E0B",
                AccentFgHex: "#FF1A1002",
                TextPrimaryHex: "#FFFEFCE8",
                TextSecondaryHex: "#FFC2B59C",
                TrackHex: "#36FEF3C7",
                CapsuleBgHex: "#ED1B150E",
                CapsuleBorderHex: "#88F59E0B",
                CapsuleDotRingHex: "#F20E0B07"),

            new(
                Id: "cyan",
                NameKey: "ThemeCyan",
                IsDark: true,
                SwatchHex: "#06B6D4",
                AppBgHex: "#FF0A1519",
                HeaderBgHex: "#FF0E1D23",
                SurfaceHex: "#FF12242B",
                SurfaceHoverHex: "#FF1B333C",
                InputBgHex: "#FF081115",
                RowAltBgHex: "#FF0F1F26",
                BorderHex: "#28CFFAFE",
                AccentHex: "#FF06B6D4",
                AccentHoverHex: "#FF22D3EE",
                AccentPressedHex: "#FF0891B2",
                AccentSoftHex: "#2606B6D4",
                AccentBorderHex: "#6606B6D4",
                AccentFgHex: "#FF03191F",
                TextPrimaryHex: "#FFECFEFF",
                TextSecondaryHex: "#FF95B6BE",
                TrackHex: "#36CFFAFE",
                CapsuleBgHex: "#ED0D1B21",
                CapsuleBorderHex: "#8006B6D4",
                CapsuleDotRingHex: "#E6071115"),

            new(
                Id: "lime",
                NameKey: "ThemeLime",
                IsDark: true,
                SwatchHex: "#84CC16",
                AppBgHex: "#FF0F150E",
                HeaderBgHex: "#FF141D13",
                SurfaceHex: "#FF192418",
                SurfaceHoverHex: "#FF243322",
                InputBgHex: "#FF0C120B",
                RowAltBgHex: "#FF161F15",
                BorderHex: "#28ECFCCB",
                AccentHex: "#FF84CC16",
                AccentHoverHex: "#FFA3E635",
                AccentPressedHex: "#FF65A30D",
                AccentSoftHex: "#2684CC16",
                AccentBorderHex: "#6B84CC16",
                AccentFgHex: "#FF0F1C03",
                TextPrimaryHex: "#FFF7FEE7",
                TextSecondaryHex: "#FFA4B79B",
                TrackHex: "#36ECFCCB",
                CapsuleBgHex: "#ED131C12",
                CapsuleBorderHex: "#8084CC16",
                CapsuleDotRingHex: "#E60A100A"),

            new(
                Id: "coral",
                NameKey: "ThemeCoral",
                IsDark: true,
                SwatchHex: "#F97316",
                AppBgHex: "#FF17110E",
                HeaderBgHex: "#FF201814",
                SurfaceHex: "#FF261D18",
                SurfaceHoverHex: "#FF352822",
                InputBgHex: "#FF130E0C",
                RowAltBgHex: "#FF201814",
                BorderHex: "#28FFEDD5",
                AccentHex: "#FFF97316",
                AccentHoverHex: "#FFFB923C",
                AccentPressedHex: "#FFEA580C",
                AccentSoftHex: "#26F97316",
                AccentBorderHex: "#70F97316",
                AccentFgHex: "#FF1E0B02",
                TextPrimaryHex: "#FFFFF7ED",
                TextSecondaryHex: "#FFC5AEA1",
                TrackHex: "#36FFEDD5",
                CapsuleBgHex: "#ED1E1613",
                CapsuleBorderHex: "#88F97316",
                CapsuleDotRingHex: "#F20F0B09"),

            new(
                Id: "mono",
                NameKey: "ThemeMono",
                IsDark: true,
                SwatchHex: "#E2E8F0",
                AppBgHex: "#FF0D0E11",
                HeaderBgHex: "#FF13151A",
                SurfaceHex: "#FF181B21",
                SurfaceHoverHex: "#FF242831",
                InputBgHex: "#FF0B0C0F",
                RowAltBgHex: "#FF14171D",
                BorderHex: "#2AFFFFFF",
                AccentHex: "#FFE2E8F0",
                AccentHoverHex: "#FFFFFFFF",
                AccentPressedHex: "#FFCBD5E1",
                AccentSoftHex: "#24E2E8F0",
                AccentBorderHex: "#66E2E8F0",
                AccentFgHex: "#FF0F172A",
                TextPrimaryHex: "#FFF8FAFC",
                TextSecondaryHex: "#FF9CA3AF",
                TrackHex: "#36FFFFFF",
                CapsuleBgHex: "#ED121419",
                CapsuleBorderHex: "#7AE2E8F0",
                CapsuleDotRingHex: "#E608090C"),

            new(
                Id: "frost",
                NameKey: "ThemeFrost",
                IsDark: false,
                SwatchHex: "#2563EB",
                AppBgHex: "#FFF1F5F9",
                HeaderBgHex: "#FFFFFFFF",
                SurfaceHex: "#FFFFFFFF",
                SurfaceHoverHex: "#FFE8EEF6",
                InputBgHex: "#FFF8FAFC",
                RowAltBgHex: "#FFF8FAFC",
                BorderHex: "#220F172A",
                AccentHex: "#FF2563EB",
                AccentHoverHex: "#FF1D4ED8",
                AccentPressedHex: "#FF1E40AF",
                AccentSoftHex: "#1E2563EB",
                AccentBorderHex: "#552563EB",
                AccentFgHex: "#FFFFFFFF",
                TextPrimaryHex: "#FF0F172A",
                TextSecondaryHex: "#FF475569",
                TrackHex: "#240F172A",
                CapsuleBgHex: "#F2FFFFFF",
                CapsuleBorderHex: "#702563EB",
                CapsuleDotRingHex: "#260F172A")
        };

        private static readonly Dictionary<string, ThemeDefinition> ThemeMap =
            AllThemes.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);

        private ThemeDefinition _activeAppTheme = AllThemes[0];
        private ThemeDefinition _activeCapsuleTheme = AllThemes[0];
        private bool _syncCapsuleTheme = true;

        public ThemeDefinition ActiveAppTheme => _activeAppTheme;
        public ThemeDefinition ActiveCapsuleTheme => _activeCapsuleTheme;
        public bool IsDark => _activeAppTheme.IsDark;
        public bool SyncCapsuleTheme => _syncCapsuleTheme;

        public event EventHandler<ThemeDefinition>? AppThemeChanged;
        public event EventHandler<ThemeDefinition>? CapsuleThemeChanged;

        public static string NormalizeThemeId(string? id)
        {
            if (!string.IsNullOrWhiteSpace(id) && ThemeMap.TryGetValue(id.Trim(), out ThemeDefinition? found))
            {
                return found.Id;
            }

            return DefaultThemeId;
        }

        public static ThemeDefinition GetTheme(string? id)
        {
            string normalized = NormalizeThemeId(id);
            return ThemeMap[normalized];
        }

        public void ApplyThemes(string? appThemeId, string? capsuleThemeId, bool syncCapsuleTheme)
        {
            _activeAppTheme = GetTheme(appThemeId);
            _syncCapsuleTheme = syncCapsuleTheme;
            _activeCapsuleTheme = syncCapsuleTheme ? _activeAppTheme : GetTheme(capsuleThemeId);

            ApplyAppResources(_activeAppTheme);
            ApplyCapsuleResources(_activeCapsuleTheme);

            AppThemeChanged?.Invoke(this, _activeAppTheme);
            CapsuleThemeChanged?.Invoke(this, _activeCapsuleTheme);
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
                // Visual DWM attributes are optional enhancements.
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

        public static SolidColorBrush CreateFrozenBrush(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush brush = new SolidColorBrush(c);
            brush.Freeze();
            return brush;
        }

        private static void ApplyAppResources(ThemeDefinition t)
        {
            Application? app = Application.Current;
            if (app == null)
            {
                return;
            }

            ResourceDictionary res = app.Resources;
            res["AppBgBrush"] = CreateFrozenBrush(t.AppBgHex);
            res["HeaderBgBrush"] = CreateFrozenBrush(t.HeaderBgHex);
            res["SurfaceBrush"] = CreateFrozenBrush(t.SurfaceHex);
            res["SurfaceHoverBrush"] = CreateFrozenBrush(t.SurfaceHoverHex);
            res["InputBgBrush"] = CreateFrozenBrush(t.InputBgHex);
            res["RowAltBgBrush"] = CreateFrozenBrush(t.RowAltBgHex);
            res["BorderBrush"] = CreateFrozenBrush(t.BorderHex);

            res["AccentBrush"] = CreateFrozenBrush(t.AccentHex);
            res["AccentHoverBrush"] = CreateFrozenBrush(t.AccentHoverHex);
            res["AccentPressedBrush"] = CreateFrozenBrush(t.AccentPressedHex);
            res["AccentSoftBrush"] = CreateFrozenBrush(t.AccentSoftHex);
            res["AccentBorderBrush"] = CreateFrozenBrush(t.AccentBorderHex);
            res["AccentFgBrush"] = CreateFrozenBrush(t.AccentFgHex);

            res["TextPrimaryBrush"] = CreateFrozenBrush(t.TextPrimaryHex);
            res["TextSecondaryBrush"] = CreateFrozenBrush(t.TextSecondaryHex);
            res["TrackBrush"] = CreateFrozenBrush(t.TrackHex);

            res["SuccessBrush"] = CreateFrozenBrush(t.IsDark ? "#FF10B981" : "#FF059669");
            res["WarningBrush"] = CreateFrozenBrush(t.IsDark ? "#FFF59E0B" : "#FFD97706");
            res["DangerBrush"] = CreateFrozenBrush(t.IsDark ? "#FFF43F5E" : "#FFDC2626");
            res["DangerSoftBrush"] = CreateFrozenBrush(t.IsDark ? "#28F43F5E" : "#1ADC2626");
            res["DangerBorderBrush"] = CreateFrozenBrush(t.IsDark ? "#75F43F5E" : "#66DC2626");
        }

        private static void ApplyCapsuleResources(ThemeDefinition c)
        {
            Application? app = Application.Current;
            if (app == null)
            {
                return;
            }

            ResourceDictionary res = app.Resources;
            res["CapsuleBgBrush"] = CreateFrozenBrush(c.CapsuleBgHex);
            res["CapsuleBorderBrush"] = CreateFrozenBrush(c.CapsuleBorderHex);
            res["CapsuleTextBrush"] = CreateFrozenBrush(c.TextPrimaryHex);
            res["CapsuleAccentBrush"] = CreateFrozenBrush(c.AccentHex);
            res["CapsuleAccentSoftBrush"] = CreateFrozenBrush(c.AccentSoftHex);
            res["CapsuleAccentFgBrush"] = CreateFrozenBrush(c.AccentFgHex);
            res["CapsuleDotRingBrush"] = CreateFrozenBrush(c.CapsuleDotRingHex);
        }

        public void Dispose()
        {
            // Reserved for clean lifecycle parity.
        }
    }
}
