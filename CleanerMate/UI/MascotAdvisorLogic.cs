using System;
using System.Globalization;
using System.Windows.Media;
using CleanerMate.Services;

namespace CleanerMate.UI
{
    public enum MascotHeadMood
    {
        Happy = 0,
        Working = 1,
        Tired = 2
    }

    public enum AdvisorAction
    {
        None = 0,
        CleanRam = 1,
        OpenDiskTab = 2
    }

    public sealed record MascotAdvisorRecommendation(
        MascotHeadMood HeadMood,
        AdvisorAction Action,
        string MessageText,
        Color AccentColor,
        bool IsActivelyBusy);

    /// <summary>
    /// Evaluates live RAM, CPU, and scanned C: reclaimable space to drive the compact
    /// animated character head and smart suggestion speech pill in the top header.
    /// </summary>
    public static class MascotAdvisorLogic
    {
        public const long OneGigabyteBytes = 1024L * 1024L * 1024L;

        public static MascotAdvisorRecommendation Evaluate(
            uint ramPercent,
            double cpuPercent,
            long reclaimableDiskBytes,
            bool isBusy,
            bool justCleanedActive,
            long lastFreedBytes)
        {
            LocalizationService loc = LocalizationService.Instance;

            if (isBusy)
            {
                return new MascotAdvisorRecommendation(
                    MascotHeadMood.Working,
                    AdvisorAction.None,
                    loc["AdvisorWorking"],
                    Color.FromRgb(0x3B, 0x82, 0xF6),
                    IsActivelyBusy: true);
            }

            if (justCleanedActive)
            {
                string freedStr = FormatHelper.FormatBytes(Math.Max(0L, lastFreedBytes));
                string msg = string.Format(CultureInfo.InvariantCulture, loc["AdvisorCleaned"], freedStr);
                return new MascotAdvisorRecommendation(
                    MascotHeadMood.Happy,
                    AdvisorAction.None,
                    msg,
                    Color.FromRgb(0x10, 0xB9, 0x81),
                    IsActivelyBusy: false);
            }

            if (ramPercent >= 75U)
            {
                return new MascotAdvisorRecommendation(
                    MascotHeadMood.Tired,
                    AdvisorAction.CleanRam,
                    loc["AdvisorHighRam"],
                    Color.FromRgb(0xEF, 0x44, 0x44),
                    IsActivelyBusy: false);
            }

            if (reclaimableDiskBytes >= OneGigabyteBytes)
            {
                string diskStr = FormatHelper.FormatBytes(reclaimableDiskBytes);
                string msg = string.Format(CultureInfo.InvariantCulture, loc["AdvisorDiskSpace"], diskStr);
                return new MascotAdvisorRecommendation(
                    MascotHeadMood.Working,
                    AdvisorAction.OpenDiskTab,
                    msg,
                    Color.FromRgb(0xF5, 0x9E, 0x0B),
                    IsActivelyBusy: false);
            }

            if (ramPercent >= 65U)
            {
                return new MascotAdvisorRecommendation(
                    MascotHeadMood.Working,
                    AdvisorAction.CleanRam,
                    loc["AdvisorMediumRam"],
                    Color.FromRgb(0xF5, 0x9E, 0x0B),
                    IsActivelyBusy: false);
            }

            MascotHeadMood calmMood = cpuPercent >= 80.0 ? MascotHeadMood.Tired : MascotHeadMood.Happy;
            return new MascotAdvisorRecommendation(
                calmMood,
                AdvisorAction.None,
                loc["AdvisorHealthy"],
                Color.FromRgb(0x10, 0xB9, 0x81),
                IsActivelyBusy: false);
        }

        public static string GetHeadPackUri(MascotHeadMood mood) => mood switch
        {
            MascotHeadMood.Working => "pack://application:,,,/CleanerMate;component/Assets/Mascot/cleanermate_head_working.png",
            MascotHeadMood.Tired => "pack://application:,,,/CleanerMate;component/Assets/Mascot/cleanermate_head_tired.png",
            _ => "pack://application:,,,/CleanerMate;component/Assets/Mascot/cleanermate_head_happy.png"
        };
    }
}
