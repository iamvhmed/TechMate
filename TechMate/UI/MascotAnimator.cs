using System;
using System.Windows.Media;

namespace TechMate.UI
{
    public enum MascotState
    {
        Chill = 0,
        Tired = 1,
        Tinkering = 2,
        Victory = 3,
        IdleSleep = 4
    }

    /// <summary>
    /// Deterministic state resolver and visual cue mapping for the TechMate engineer mascot.
    /// </summary>
    public static class MascotAnimator
    {
        public static MascotState DetermineState(
            uint ramPercent,
            bool isBusyCleaningOrScanning,
            bool isVictoryActive,
            bool isIdleOrPaused,
            int thresholdPercent = 75)
        {
            if (isBusyCleaningOrScanning)
            {
                return MascotState.Tinkering;
            }

            if (isVictoryActive)
            {
                return MascotState.Victory;
            }

            int clampedThreshold = Math.Clamp(thresholdPercent, 60, 90);
            if (ramPercent >= 80U || ramPercent >= (uint)clampedThreshold)
            {
                return MascotState.Tired;
            }

            if (isIdleOrPaused)
            {
                return MascotState.IdleSleep;
            }

            return MascotState.Chill;
        }

        public static string GetTitleKey(MascotState state) => state switch
        {
            MascotState.Tired => "MascotTiredTitle",
            MascotState.Tinkering => "MascotTinkeringTitle",
            MascotState.Victory => "MascotVictoryTitle",
            MascotState.IdleSleep => "MascotSleepTitle",
            _ => "MascotChillTitle"
        };

        public static string GetCaptionKey(MascotState state) => state switch
        {
            MascotState.Tired => "MascotTiredCaption",
            MascotState.Tinkering => "MascotTinkeringCaption",
            MascotState.Victory => "MascotVictoryCaption",
            MascotState.IdleSleep => "MascotSleepCaption",
            _ => "MascotChillCaption"
        };

        public static Color GetStateAccentColor(MascotState state) => state switch
        {
            MascotState.Tired => Color.FromRgb(0xEF, 0x44, 0x44),
            MascotState.Tinkering => Color.FromRgb(0xF5, 0x9E, 0x0B),
            MascotState.Victory => Color.FromRgb(0x10, 0xB9, 0x81),
            MascotState.IdleSleep => Color.FromRgb(0x60, 0xA5, 0xFA),
            _ => Color.FromRgb(0x10, 0xB9, 0x81)
        };
    }
}
