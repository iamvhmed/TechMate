using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using CleanerMate.Core;

namespace CleanerMate.Services
{
    public sealed record AccentDefinition(
        string Id,
        string NameKey,
        string SwatchHex,
        string DarkAccentHex,
        string DarkHoverHex,
        string DarkPressedHex,
        string DarkSoftHex,
        string DarkBorderHex,
        string DarkFgHex,
        string LightAccentHex,
        string LightHoverHex,
        string LightPressedHex,
        string LightSoftHex,
        string LightBorderHex,
        string LightFgHex);

    /// <summary>
    /// Streamlined 2-mode theme engine (Smart Dark + Light Mode) paired with 6 refined accent colors,
    /// updating SettingsWindow, custom ComboBox popups, and FloatingCapsuleWindow live without restart.
    /// </summary>
    public sealed class ThemeService : IDisposable
    {
        public const string BaseSmartDark = "SmartDark";
        public const string BaseLight = "Light";
        public const string DefaultAccentId = "blue";

        public static readonly IReadOnlyList<AccentDefinition> AllAccents = new AccentDefinition[]
        {
            new(
                Id: "blue",
                NameKey: "AccentBlue",
                SwatchHex: "#3B82F6",
                DarkAccentHex: "#FF3B82F6",
                DarkHoverHex: "#FF60A5FA",
                DarkPressedHex: "#FF2563EB",
                DarkSoftHex: "#243B82F6",
                DarkBorderHex: "#663B82F6",
                DarkFgHex: "#FFFFFFFF",
                LightAccentHex: "#FF2563EB",
                LightHoverHex: "#FF1D4ED8",
                LightPressedHex: "#FF1E40AF",
                LightSoftHex: "#1A2563EB",
                LightBorderHex: "#552563EB",
                LightFgHex: "#FFFFFFFF"),

            new(
                Id: "cyan",
                NameKey: "AccentCyan",
                SwatchHex: "#06B6D4",
                DarkAccentHex: "#FF06B6D4",
                DarkHoverHex: "#FF22D3EE",
                DarkPressedHex: "#FF0891B2",
                DarkSoftHex: "#2406B6D4",
                DarkBorderHex: "#6606B6D4",
                DarkFgHex: "#FF041C22",
                LightAccentHex: "#FF0891B2",
                LightHoverHex: "#FF0E7490",
                LightPressedHex: "#FF155E75",
                LightSoftHex: "#1A0891B2",
                LightBorderHex: "#550891B2",
                LightFgHex: "#FFFFFFFF"),

            new(
                Id: "emerald",
                NameKey: "AccentEmerald",
                SwatchHex: "#10B981",
                DarkAccentHex: "#FF10B981",
                DarkHoverHex: "#FF34D399",
                DarkPressedHex: "#FF059669",
                DarkSoftHex: "#2410B981",
                DarkBorderHex: "#6610B981",
                DarkFgHex: "#FF041D15",
                LightAccentHex: "#FF059669",
                LightHoverHex: "#FF047857",
                LightPressedHex: "#FF065F46",
                LightSoftHex: "#1A059669",
                LightBorderHex: "#55059669",
                LightFgHex: "#FFFFFFFF"),

            new(
                Id: "violet",
                NameKey: "AccentViolet",
                SwatchHex: "#8B5CF6",
                DarkAccentHex: "#FF8B5CF6",
                DarkHoverHex: "#FFA78BFA",
                DarkPressedHex: "#FF7C3AED",
                DarkSoftHex: "#268B5CF6",
                DarkBorderHex: "#6B8B5CF6",
                DarkFgHex: "#FFFFFFFF",
                LightAccentHex: "#FF7C3AED",
                LightHoverHex: "#FF6D28D9",
                LightPressedHex: "#FF5B21B6",
                LightSoftHex: "#1A7C3AED",
                LightBorderHex: "#557C3AED",
                LightFgHex: "#FFFFFFFF"),

            new(
                Id: "amber",
                NameKey: "AccentAmber",
                SwatchHex: "#F59E0B",
                DarkAccentHex: "#FFF59E0B",
                DarkHoverHex: "#FFFBBF24",
                DarkPressedHex: "#FFD97706",
                DarkSoftHex: "#24F59E0B",
                DarkBorderHex: "#66F59E0B",
                DarkFgHex: "#FF1C1002",
                LightAccentHex: "#FFD97706",
                LightHoverHex: "#FFB45309",
                LightPressedHex: "#FF92400E",
                LightSoftHex: "#1AD97706",
                LightBorderHex: "#55D97706",
                LightFgHex: "#FFFFFFFF"),

            new(
                Id: "mono",
                NameKey: "AccentMono",
                SwatchHex: "#94A3B8",
                DarkAccentHex: "#FFE2E8F0",
                DarkHoverHex: "#FFFFFFFF",
                DarkPressedHex: "#FFCBD5E1",
                DarkSoftHex: "#22E2E8F0",
                DarkBorderHex: "#60E2E8F0",
                DarkFgHex: "#FF0F172A",
                LightAccentHex: "#FF1E293B",
                LightHoverHex: "#FF334155",
                LightPressedHex: "#FF0F172A",
                LightSoftHex: "#181E293B",
                LightBorderHex: "#4D1E293B",
                LightFgHex: "#FFFFFFFF")
        };

        private static readonly Dictionary<string, AccentDefinition> AccentMap =
            AllAccents.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);

        private string _activeBaseTheme = BaseSmartDark;
        private AccentDefinition _activeAccent = AllAccents[0];

        public string ActiveBaseTheme => _activeBaseTheme;
        public AccentDefinition ActiveAccent => _activeAccent;
        public bool IsDark => string.Equals(_activeBaseTheme, BaseSmartDark, StringComparison.OrdinalIgnoreCase);

        public event EventHandler? ThemeChanged;

        public static string NormalizeBaseTheme(string? baseTheme)
        {
            if (!string.IsNullOrWhiteSpace(baseTheme) &&
                string.Equals(baseTheme.Trim(), BaseLight, StringComparison.OrdinalIgnoreCase))
            {
                return BaseLight;
            }

            return BaseSmartDark;
        }

        public static string NormalizeAccentId(string? accentId)
        {
            if (!string.IsNullOrWhiteSpace(accentId) &&
                AccentMap.TryGetValue(accentId.Trim(), out AccentDefinition? found))
            {
                return found.Id;
            }

            return DefaultAccentId;
        }

        public static AccentDefinition GetAccent(string? accentId)
        {
            return AccentMap[NormalizeAccentId(accentId)];
        }

        public void ApplyTheme(string? baseTheme, string? accentColorId)
        {
            _activeBaseTheme = NormalizeBaseTheme(baseTheme);
            _activeAccent = GetAccent(accentColorId);

            ApplyResources(IsDark, _activeAccent);
            ThemeChanged?.Invoke(this, EventArgs.Empty);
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

        private static void ApplyResources(bool isDark, AccentDefinition accent)
        {
            Application? app = Application.Current;
            if (app == null)
            {
                return;
            }

            ResourceDictionary res = app.Resources;

            if (isDark)
            {
                // Smart Dark: comfortable charcoal/slate (#14171E bg, #1C2029 cards, #262C38 controls, #2D3545 borders)
                res["AppBgBrush"] = CreateFrozenBrush("#FF14171E");
                res["HeaderBgBrush"] = CreateFrozenBrush("#FF181C25");
                res["SurfaceBrush"] = CreateFrozenBrush("#FF1C2029");
                res["SurfaceHoverBrush"] = CreateFrozenBrush("#FF262C38");
                res["InputBgBrush"] = CreateFrozenBrush("#FF262C38");
                res["PopupBgBrush"] = CreateFrozenBrush("#FF1F2430");
                res["RowAltBgBrush"] = CreateFrozenBrush("#FF191D26");
                res["BorderBrush"] = CreateFrozenBrush("#FF2D3545");
                res["TextPrimaryBrush"] = CreateFrozenBrush("#FFF3F6FA");
                res["TextSecondaryBrush"] = CreateFrozenBrush("#FF9BA6B8");
                res["TrackBrush"] = CreateFrozenBrush("#FF343D4F");
                res["MascotPlateBrush"] = CreateFrozenBrush("#FFF1F5F9");

                res["AccentBrush"] = CreateFrozenBrush(accent.DarkAccentHex);
                res["AccentHoverBrush"] = CreateFrozenBrush(accent.DarkHoverHex);
                res["AccentPressedBrush"] = CreateFrozenBrush(accent.DarkPressedHex);
                res["AccentSoftBrush"] = CreateFrozenBrush(accent.DarkSoftHex);
                res["AccentBorderBrush"] = CreateFrozenBrush(accent.DarkBorderHex);
                res["AccentFgBrush"] = CreateFrozenBrush(accent.DarkFgHex);

                res["SuccessBrush"] = CreateFrozenBrush("#FF10B981");
                res["SuccessSoftBrush"] = CreateFrozenBrush("#2410B981");
                res["WarningBrush"] = CreateFrozenBrush("#FFF59E0B");
                res["DangerBrush"] = CreateFrozenBrush("#FFF43F5E");
                res["DangerSoftBrush"] = CreateFrozenBrush("#26F43F5E");
                res["DangerBorderBrush"] = CreateFrozenBrush("#70F43F5E");

                res["CapsuleBgBrush"] = CreateFrozenBrush("#F0181C25");
                res["CapsuleBorderBrush"] = CreateFrozenBrush(accent.DarkBorderHex);
                res["CapsuleTextBrush"] = CreateFrozenBrush("#FFF3F6FA");
                res["CapsuleAccentBrush"] = CreateFrozenBrush(accent.DarkAccentHex);
                res["CapsuleAccentSoftBrush"] = CreateFrozenBrush(accent.DarkSoftHex);
                res["CapsuleAccentFgBrush"] = CreateFrozenBrush(accent.DarkFgHex);
                res["CapsuleDotRingBrush"] = CreateFrozenBrush("#E60D1016");
            }
            else
            {
                // Light Mode: crisp #F5F7FA bg, #FFFFFF cards, #E2E8F0 borders, #0F172A text
                res["AppBgBrush"] = CreateFrozenBrush("#FFF5F7FA");
                res["HeaderBgBrush"] = CreateFrozenBrush("#FFFFFFFF");
                res["SurfaceBrush"] = CreateFrozenBrush("#FFFFFFFF");
                res["SurfaceHoverBrush"] = CreateFrozenBrush("#FFEDF2F7");
                res["InputBgBrush"] = CreateFrozenBrush("#FFF8FAFC");
                res["PopupBgBrush"] = CreateFrozenBrush("#FFFFFFFF");
                res["RowAltBgBrush"] = CreateFrozenBrush("#FFF8FAFC");
                res["BorderBrush"] = CreateFrozenBrush("#FFE2E8F0");
                res["TextPrimaryBrush"] = CreateFrozenBrush("#FF0F172A");
                res["TextSecondaryBrush"] = CreateFrozenBrush("#FF475569");
                res["TrackBrush"] = CreateFrozenBrush("#FFCBD5E1");
                res["MascotPlateBrush"] = CreateFrozenBrush("#FFF8FAFC");

                res["AccentBrush"] = CreateFrozenBrush(accent.LightAccentHex);
                res["AccentHoverBrush"] = CreateFrozenBrush(accent.LightHoverHex);
                res["AccentPressedBrush"] = CreateFrozenBrush(accent.LightPressedHex);
                res["AccentSoftBrush"] = CreateFrozenBrush(accent.LightSoftHex);
                res["AccentBorderBrush"] = CreateFrozenBrush(accent.LightBorderHex);
                res["AccentFgBrush"] = CreateFrozenBrush(accent.LightFgHex);

                res["SuccessBrush"] = CreateFrozenBrush("#FF059669");
                res["SuccessSoftBrush"] = CreateFrozenBrush("#1C059669");
                res["WarningBrush"] = CreateFrozenBrush("#FFD97706");
                res["DangerBrush"] = CreateFrozenBrush("#FFDC2626");
                res["DangerSoftBrush"] = CreateFrozenBrush("#18DC2626");
                res["DangerBorderBrush"] = CreateFrozenBrush("#66DC2626");

                res["CapsuleBgBrush"] = CreateFrozenBrush("#F5FFFFFF");
                res["CapsuleBorderBrush"] = CreateFrozenBrush(accent.LightBorderHex);
                res["CapsuleTextBrush"] = CreateFrozenBrush("#FF0F172A");
                res["CapsuleAccentBrush"] = CreateFrozenBrush(accent.LightAccentHex);
                res["CapsuleAccentSoftBrush"] = CreateFrozenBrush(accent.LightSoftHex);
                res["CapsuleAccentFgBrush"] = CreateFrozenBrush(accent.LightFgHex);
                res["CapsuleDotRingBrush"] = CreateFrozenBrush("#220F172A");
            }
        }

        public void Dispose()
        {
            // Reserved for clean lifecycle parity.
        }
    }
}
