using System;

namespace CleanerMate.Services
{
    /// <summary>
    /// Computes 30-day automatic monthly C: maintenance due dates and formats status readouts in Western digits.
    /// </summary>
    public static class MonthlyCleanScheduler
    {
        public static readonly TimeSpan MonthlyInterval = TimeSpan.FromDays(30);

        public static DateTime GetNextScheduledUtc(AppSettings settings, DateTime fallbackNowUtc)
        {
            if (settings.LastMonthlyCleanUtc.HasValue)
            {
                return settings.LastMonthlyCleanUtc.Value + MonthlyInterval;
            }

            DateTime anchor = settings.MonthlyScheduleAnchorUtc ?? fallbackNowUtc;
            return anchor + MonthlyInterval;
        }

        public static bool IsDue(AppSettings settings, DateTime utcNow)
        {
            if (!settings.EnableMonthlyClean)
            {
                return false;
            }

            DateTime nextUtc = GetNextScheduledUtc(settings, utcNow);
            return utcNow >= nextUtc;
        }

        public static void RecordCompleted(SettingsService settingsService, DateTime completedUtc, long freedBytes)
        {
            settingsService.Update(s =>
            {
                s.LastMonthlyCleanUtc = completedUtc;
                s.LastMonthlyCleanFreedBytes = Math.Max(0L, freedBytes);
            });
        }

        public static string FormatLastCleanedText(AppSettings settings)
        {
            if (!settings.LastMonthlyCleanUtc.HasValue)
            {
                return LocalizationService.Instance["ValueNeverCleaned"];
            }

            string date = FormatHelper.FormatDate(settings.LastMonthlyCleanUtc.Value);
            string freed = FormatHelper.FormatBytes(settings.LastMonthlyCleanFreedBytes);
            return $"{date} ({freed})";
        }

        public static string FormatNextScheduledText(AppSettings settings, DateTime utcNow)
        {
            if (!settings.EnableMonthlyClean)
            {
                return "—";
            }

            DateTime nextUtc = GetNextScheduledUtc(settings, utcNow);
            return FormatHelper.FormatDate(nextUtc);
        }
    }
}
