using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;

namespace TechMate.Services
{
    /// <summary>
    /// Formats all numbers, sizes, percentages, and dates strictly in Western ASCII digits (en-US / InvariantCulture)
    /// regardless of whether the UI language is English or Egyptian Arabic.
    /// </summary>
    public static class FormatHelper
    {
        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0)
            {
                return "0 MB";
            }

            const double kb = 1024.0;
            const double mb = kb * 1024.0;
            const double gb = mb * 1024.0;

            if (bytes >= (long)gb)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:F2} GB", bytes / gb);
            }

            if (bytes >= (long)(10 * mb))
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:F0} MB", bytes / mb);
            }

            if (bytes >= (long)mb)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:F1} MB", bytes / mb);
            }

            return string.Format(CultureInfo.InvariantCulture, "{0:F0} KB", Math.Max(1.0, bytes / kb));
        }

        public static string FormatCompactFreed(long bytes)
        {
            if (bytes <= 0)
            {
                return "-0 MB";
            }

            const double mb = 1024.0 * 1024.0;
            const double gb = mb * 1024.0;
            if (bytes >= (long)gb)
            {
                return string.Format(CultureInfo.InvariantCulture, "-{0:F1} GB", bytes / gb);
            }

            return string.Format(CultureInfo.InvariantCulture, "-{0:F0} MB", Math.Max(1.0, bytes / mb));
        }

        public static string FormatPercent(double percent)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0}%", Math.Round(percent));
        }

        public static string FormatDate(DateTime utcOrLocal)
        {
            DateTime local = utcOrLocal.Kind == DateTimeKind.Utc ? utcOrLocal.ToLocalTime() : utcOrLocal;
            return local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static string FormatDateTime(DateTime utcOrLocal)
        {
            DateTime local = utcOrLocal.Kind == DateTimeKind.Utc ? utcOrLocal.ToLocalTime() : utcOrLocal;
            return local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        public static string FormatHeaderMetrics(double usedGb, double totalGb, double availGb, double cpuPercent)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "RAM: {0:F1} / {1:F1} GB   ·   Available: {2:F1} GB   ·   CPU: {3:F0}%",
                usedGb,
                totalGb,
                availGb,
                cpuPercent);
        }
    }

    /// <summary>
    /// Runtime bilingual localization engine supporting English ("en") and natural Egyptian Arabic ("ar-EG")
    /// with instant UI binding updates and zero restart required.
    /// </summary>
    public sealed class LocalizationService : INotifyPropertyChanged
    {
        public const string LangEnglish = "en";
        public const string LangEgyptianArabic = "ar-EG";

        public static LocalizationService Instance { get; } = new LocalizationService();

        private static readonly Dictionary<string, string> EnglishStrings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AppTitle"] = "TechMate",
            ["AdminVerified"] = "✓ Admin",
            ["StandardMode"] = "Limited Mode",
            ["BtnCleanRamNow"] = "Clean RAM Now",
            ["BtnCleaning"] = "Cleaning...",
            ["TabRam"] = "RAM & Auto-Clean",
            ["TabDisk"] = "Deep C: & Monthly",
            ["TabApps"] = "Large Unused Apps",

            // Tab 1: RAM & Auto-Clean
            ["CardAutoCleanTitle"] = "Smart Auto-Clean & Timing",
            ["CardAutoCleanDesc"] = "Automatically trims unused background memory without closing apps or stressing your SSD.",
            ["ToggleAutoClean"] = "Enable Auto-Clean",
            ["LabelRamThreshold"] = "RAM Trigger Threshold (60% – 90%)",
            ["BadgeThresholdRec"] = "Recommended: 75% – 80% · SSD-Safe",
            ["LabelScheduleMode"] = "Auto-Clean Timing Schedule",
            ["SchedSmart15"] = "Smart Threshold + 15 min Cooldown",
            ["SchedSmart15Badge"] = "Recommended · Best for SSD",
            ["SchedSmart30"] = "Smart Threshold + 30 min Cooldown",
            ["SchedSmart30Badge"] = "Recommended · Extra Gentle",
            ["SchedPeriodic30"] = "Every 30 min (only when RAM > 60%)",
            ["SchedPeriodic60"] = "Every 60 min (only when RAM > 60%)",

            ["CardStandbyTitle"] = "Clear Standby List (Deep RAM Clean)",
            ["CardStandbyDesc"] = "Releases cached standby memory held by Windows that no active application is using.",

            // Appearance & 10-Color Live Themes Card
            ["CardAppearanceTitle"] = "Appearance & Color Themes",
            ["CardAppearanceDesc"] = "Switch between 10 high-contrast themes instantly for both TechMate and the desktop capsule.",
            ["LabelAppTheme"] = "App Theme",
            ["LabelCapsuleTheme"] = "Floating Capsule Theme",
            ["ToggleMatchAppTheme"] = "Match App Theme",
            ["ThemeEmerald"] = "Emerald Pulse",
            ["ThemeOcean"] = "Ocean Blue",
            ["ThemeViolet"] = "Royal Violet",
            ["ThemeCrimson"] = "Crimson Rose",
            ["ThemeAmber"] = "Sunset Amber",
            ["ThemeCyan"] = "Arctic Cyan",
            ["ThemeLime"] = "Volt Lime",
            ["ThemeCoral"] = "Warm Coral",
            ["ThemeMono"] = "Graphite Mono",
            ["ThemeFrost"] = "Frost Light",

            ["CardBehaviorTitle"] = "Desktop Capsule, Startup & Excluded Apps",
            ["ToggleFloatingCapsule"] = "Show Floating Desktop Capsule",
            ["ToggleStartWithWindows"] = "Start Silently with Windows (Admin · Zero UAC Prompt)",
            ["LabelExclusions"] = "Excluded Apps (Active foreground app & Windows core are always protected)",
            ["BtnAdd"] = "Add",
            ["BtnRemove"] = "Remove",
            ["BtnRefresh"] = "Refresh",

            // Tab 2: Deep C: Cleanup & Monthly
            ["ProtectedBadge"] = "Protected",
            ["ProtectedGuarantee"] = "Your Downloads folder, Recycle Bin, browser logins/cookies, and personal files are never touched.",
            ["CardDeepCleanTitle"] = "Deep Safe C: Cleanup Categories",
            ["BtnScanSpace"] = "Scan Reclaimable Space",
            ["BtnScanning"] = "Scanning...",
            ["BtnCleanSelected"] = "Clean Selected Now",
            ["CatTempTitle"] = "User & Windows Temp Files",
            ["CatTempDesc"] = "%TEMP% and C:\\Windows\\Temp (files older than 24 hours only)",
            ["CatWuTitle"] = "Windows Update Download Cache",
            ["CatWuDesc"] = "Old downloaded update installers in SoftwareDistribution\\Download",
            ["CatDoTitle"] = "Delivery Optimization Cache",
            ["CatDoDesc"] = "Cached Windows peer-to-peer update chunks",
            ["CatWerTitle"] = "Error Reports, Crash Dumps & Old System Logs",
            ["CatWerDesc"] = "WER queues, CrashDumps, Minidump, and unlocked CBS logs (> 7 days)",
            ["CatShaderTitle"] = "DirectX / GPU Shader Cache & Thumbnail Cache",
            ["CatShaderDesc"] = "DirectX, NVIDIA/AMD/Intel shader caches & Explorer thumbnails (auto-rebuilt safely)",
            ["CatDismTitle"] = "Windows Component Store (DISM) + SSD ReTrim",
            ["CatDismDesc"] = "Runs DISM StartComponentCleanup and SSD ReTrim (never defragments SSDs)",
            ["ScanSystemTaskBadge"] = "System Task",

            ["CardMonthlyTitle"] = "Automatic Monthly C: Cleanup (Every 30 Days)",
            ["CardMonthlyDesc"] = "Runs quietly in the background once every 30 days while your PC is idle.",
            ["ToggleMonthlyClean"] = "Enable Monthly Auto-Clean",
            ["LabelLastCleaned"] = "Last Cleaned:",
            ["LabelNextScheduled"] = "Next Scheduled Clean:",
            ["ValueNeverCleaned"] = "Not run yet",

            // Tab 3: Large Unused Apps
            ["CardAppsTitle"] = "Installed Applications Analyzer",
            ["CardAppsDesc"] = "Finds heavy applications using accurate folder measurements and real Windows execution history.",
            ["LabelSortBy"] = "Sort by:",
            ["SortLargest"] = "Largest Size",
            ["SortLongestUnused"] = "Longest Unused",
            ["Filter200Mb"] = ">= 200 MB only",
            ["Filter30Days"] = "Unused >= 30 days",
            ["ColApp"] = "Application",
            ["ColSize"] = "Size",
            ["ColLastUsed"] = "Last Used / Status",
            ["ColActions"] = "Actions",
            ["BtnOpenFolder"] = "Open Folder",
            ["BtnUninstall"] = "Uninstall",

            // Tray, Capsule & Status messages
            ["MenuCleanRam"] = "Clean RAM",
            ["MenuCleanDisk"] = "Clean C:",
            ["MenuToggleCapsule"] = "Floating Capsule",
            ["MenuOpenSettings"] = "Open Settings",
            ["MenuHideCapsule"] = "Hide Capsule",
            ["MenuPause1Hr"] = "Pause Auto-Clean (1 hr)",
            ["MenuExit"] = "Exit",
            ["StatusReady"] = "Ready · Safe optimization active",
            ["StatusSafe"] = "Chill",
            ["StatusRising"] = "Busy",
            ["StatusHigh"] = "High",
            ["MascotChillTitle"] = "Chilling & Relaxed",
            ["MascotChillCaption"] = "RAM is chill and running smoothly — nothing to worry about.",
            ["MascotTiredTitle"] = "Sweating · High RAM",
            ["MascotTiredCaption"] = "Memory pressure is high — give TechMate a click to clear some breathing room!",
            ["MascotTinkeringTitle"] = "Tinkering with Wrench",
            ["MascotTinkeringCaption"] = "Working under the hood to trim unused memory and clear safe cache...",
            ["MascotVictoryTitle"] = "Sparkling Clean!",
            ["MascotVictoryCaption"] = "All tuned up and freshly cleaned — enjoying the extra breathing room!",
            ["MascotSleepTitle"] = "Snoozing Quietly",
            ["MascotSleepCaption"] = "Resting quietly in the background while auto-clean is paused or idle.",
            ["FooterSignature"] = "TechMate v2.1.0 · Developed by Ahmed Farahat",
            ["MsgFreedRam"] = "Freed {0} of RAM ({1}% -> {2}%)",
            ["MsgScanResult"] = "Scan complete: {0} reclaimable across {1} files",
            ["MsgDiskCleaned"] = "C: cleanup complete: freed {0} ({1} files removed)",
            ["ConfirmUninstallTitle"] = "Launch Official Uninstaller",
            ["ConfirmUninstallBody"] = "Launch the official Windows uninstaller for '{0}'?"
        };

        private static readonly Dictionary<string, string> EgyptianArabicStrings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AppTitle"] = "TechMate",
            ["AdminVerified"] = "✓ Admin",
            ["StandardMode"] = "وضع محدود",
            ["BtnCleanRamNow"] = "نضّف الرام دلوقتي",
            ["BtnCleaning"] = "بينضّف...",
            ["TabRam"] = "الرام والتنضيف التلقائي",
            ["TabDisk"] = "تنضيف الـ C والشهري",
            ["TabApps"] = "البرامج التقيلة غير المستخدمة",

            // Tab 1: RAM & Auto-Clean
            ["CardAutoCleanTitle"] = "التنضيف التلقائي الذكي والتوقيت",
            ["CardAutoCleanDesc"] = "بيفضّي الـ RAM الزيادة في الخلفية بهدوء من غير ما يقفل أي برنامج أو يتعب الـ SSD.",
            ["ToggleAutoClean"] = "شغّال تلقائي",
            ["LabelRamThreshold"] = "تبدأ تنضيف لما الـ RAM توصل لـ (60% – 90%)",
            ["BadgeThresholdRec"] = "الأفضل: 75% – 80% · أمان للـ SSD",
            ["LabelScheduleMode"] = "نظام التوقيت والتكرار",
            ["SchedSmart15"] = "لما تعلى عن الحد + راحة 15 min",
            ["SchedSmart15Badge"] = "الأفضل عشان ميتعبش الهارد",
            ["SchedSmart30"] = "لما تعلى عن الحد + راحة 30 min",
            ["SchedSmart30Badge"] = "الأفضل · هادي جداً ع الـ SSD",
            ["SchedPeriodic30"] = "كل 30 min (بس لو الـ RAM فوق 60%)",
            ["SchedPeriodic60"] = "كل 60 min (بس لو الـ RAM فوق 60%)",

            ["CardStandbyTitle"] = "تفريغ الـ Standby List (تنضيف عميق للـ RAM)",
            ["CardStandbyDesc"] = "بيفضّي الـ Cache المتخزن في ويندوز ومحدش بيستخدمه حالياً عشان يوسّع للبرامج الشغالة.",

            // Appearance & 10-Color Live Themes Card
            ["CardAppearanceTitle"] = "المظهر والألوان",
            ["CardAppearanceDesc"] = "اختار بين 10 ثيمات ألوان متناسقة بتتغير فوراً للبرنامج ولكبسولة الديسكتوب.",
            ["LabelAppTheme"] = "ثيم البرنامج",
            ["LabelCapsuleTheme"] = "ثيم الكبسولة",
            ["ToggleMatchAppTheme"] = "نفس لون البرنامج",
            ["ThemeEmerald"] = "أخضر نيون",
            ["ThemeOcean"] = "أزرق سماوي",
            ["ThemeViolet"] = "بنفسجي ملكي",
            ["ThemeCrimson"] = "أحمر روبي",
            ["ThemeAmber"] = "دهبي دافي",
            ["ThemeCyan"] = "تركواز تلجي",
            ["ThemeLime"] = "أخضر فولت",
            ["ThemeCoral"] = "مرجاني برتقالي",
            ["ThemeMono"] = "رمادي فخم",
            ["ThemeFrost"] = "أبيض ناصع",

            ["CardBehaviorTitle"] = "كبسولة الديسكتوب والتشغيل والاستثناءات",
            ["ToggleFloatingCapsule"] = "إظهار كبسولة الديسكتوب المصغّرة",
            ["ToggleStartWithWindows"] = "يشتغل تلقائي مع ويندوز كـ Admin (من غير رسائل إزعاج)",
            ["LabelExclusions"] = "برامج مستثناة (البرنامج اللي شغال قدامك وملفات النظام محميين تلقائياً)",
            ["BtnAdd"] = "إضافة",
            ["BtnRemove"] = "حذف",
            ["BtnRefresh"] = "تحديث",

            // Tab 2: Deep C: Cleanup & Monthly
            ["ProtectedBadge"] = "في أمان",
            ["ProtectedGuarantee"] = "سلة المهملات وفولدر الـ Downloads وباسوردات المتصفح وملفاتك الشخصية مش بيتلمسوا أبداً.",
            ["CardDeepCleanTitle"] = "أقسام التنضيف العميق والآمن للـ C:",
            ["BtnScanSpace"] = "افحص المساحة المتاحة",
            ["BtnScanning"] = "بيفحص...",
            ["BtnCleanSelected"] = "نضّف المتحدد دلوقتي",
            ["CatTempTitle"] = "ملفات الـ Temp للمستخدم وويندوز",
            ["CatTempDesc"] = "ملفات %TEMP% و C:\\Windows\\Temp القديمة (الأقدم من 24 ساعة بس)",
            ["CatWuTitle"] = "كاش تحميلات تحديثات ويندوز (Windows Update)",
            ["CatWuDesc"] = "ملفات التحديثات القديمة المتخزنة في SoftwareDistribution\\Download",
            ["CatDoTitle"] = "كاش Delivery Optimization",
            ["CatDoDesc"] = "بواقي ملفات مشاركة التحديثات المؤقتة في ويندوز",
            ["CatWerTitle"] = "تقارير الأعطال وملفات الـ Crash والـ Logs القديمة",
            ["CatWerDesc"] = "ملفات WER و CrashDumps و Minidump وسجلات CBS القديمة (+7 أيام)",
            ["CatShaderTitle"] = "كاش كارت الشاشة (DirectX / GPU Shader) والصور المصغّرة",
            ["CatShaderDesc"] = "كاش الـ Shaders والـ Thumbnails (ويندوز بيبنيهم تاني بنضافة وقت الحاجة)",
            ["CatDismTitle"] = "تنضيف حزم ويندوز (DISM) + تحسين الـ SSD (ReTrim)",
            ["CatDismDesc"] = "بيشغّل DISM Component Cleanup مع ReTrim للـ SSD فقط (من غير Defrag نهائياً)",
            ["ScanSystemTaskBadge"] = "مهمة نظام",

            ["CardMonthlyTitle"] = "التنضيف الشهري التلقائي للـ C: (كل 30 يوم)",
            ["CardMonthlyDesc"] = "بيشتغل لوحده في الخلفية بهدوء مرة كل 30 يوم والجهاز مرتاح ومش بتستخدمه.",
            ["ToggleMonthlyClean"] = "تفعيل التنضيف الشهري التلقائي",
            ["LabelLastCleaned"] = "آخر تنضيف:",
            ["LabelNextScheduled"] = "الميعاد الجاي:",
            ["ValueNeverCleaned"] = "لسه متعملش",

            // Tab 3: Large Unused Apps
            ["CardAppsTitle"] = "تحليل البرامج التقيلة وغير المستخدمة",
            ["CardAppsDesc"] = "بيكشف البرامج اللي واخدة مساحة كبيرة بقياس حقيقي للفولدرات وآخر مرة اتفتحت في ويندوز.",
            ["LabelSortBy"] = "ترتيب حسب:",
            ["SortLargest"] = "الأكبر مساحة",
            ["SortLongestUnused"] = "الأقدم بدون استخدام",
            ["Filter200Mb"] = "أكبر من 200 MB بس",
            ["Filter30Days"] = "مش مستخدم من +30 يوم",
            ["ColApp"] = "البرنامج",
            ["ColSize"] = "المساحة",
            ["ColLastUsed"] = "آخر استخدام / الحالة",
            ["ColActions"] = "إجراءات",
            ["BtnOpenFolder"] = "افتح الفولدر",
            ["BtnUninstall"] = "إزالة التثبيت",

            // Tray, Capsule & Status messages
            ["MenuCleanRam"] = "نضّف الـ RAM",
            ["MenuCleanDisk"] = "نضّف الـ C:",
            ["MenuToggleCapsule"] = "كبسولة الديسكتوب",
            ["MenuOpenSettings"] = "الإعدادات",
            ["MenuHideCapsule"] = "اخفي الكبسولة",
            ["MenuPause1Hr"] = "وقف التلقائي ساعة (1 hr)",
            ["MenuExit"] = "خروج",
            ["StatusReady"] = "جاهز · التنضيف الآمن شغّال",
            ["StatusSafe"] = "رايق",
            ["StatusRising"] = "شغّال",
            ["StatusHigh"] = "عالي",
            ["MascotChillTitle"] = "مأنتخ ورايق",
            ["MascotChillCaption"] = "الرام تمام ومأنتخة والجهاز شغال زي الفل من غير أي ضغط.",
            ["MascotTiredTitle"] = "بينهج وعرقان",
            ["MascotTiredCaption"] = "الرام بتنهج ومضغوطة — دوس نضّف الرام دلوقتي عشان ياخد نفسه!",
            ["MascotTinkeringTitle"] = "بيصلّح بمفتاح الربط",
            ["MascotTinkeringCaption"] = "بيصلّح وينضّف الـ RAM والملفات المؤقتة الآمنة في الخلفية...",
            ["MascotVictoryTitle"] = "بيرقص فرحان بالنضافة",
            ["MascotVictoryCaption"] = "عاش! الدنيا بقت نضيفة والمساحة فاضية ومترتبة ع الآخر.",
            ["MascotSleepTitle"] = "نايم ومريّح",
            ["MascotSleepCaption"] = "نايم ومريّح بهدوء في الخلفية لحد ما تحتاجه.",
            ["FooterSignature"] = "TechMate v2.1.0 · Developed by Ahmed Farahat",
            ["MsgFreedRam"] = "تم تفريغ {0} من الـ RAM ({1}% -> {2}%)",
            ["MsgScanResult"] = "الفحص خلص: متاح توفير {0} من {1} ملف",
            ["MsgDiskCleaned"] = "تنضيف الـ C: خلص ووفّر {0} (اتمسح {1} ملف)",
            ["ConfirmUninstallTitle"] = "تشغيل برنامج الإزالة الرسمي",
            ["ConfirmUninstallBody"] = "تحب تفتح أداة إزالة التثبيت الرسمية لبرنامج '{0}'؟"
        };

        private string _currentLanguage = LangEnglish;

        public event PropertyChangedEventHandler? PropertyChanged;
        public event EventHandler? LanguageChanged;

        public string CurrentLanguage => _currentLanguage;

        public bool IsArabic => string.Equals(_currentLanguage, LangEgyptianArabic, StringComparison.OrdinalIgnoreCase);

        public FlowDirection CurrentFlowDirection => IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        public static IReadOnlyCollection<string> AllKeys => EnglishStrings.Keys;

        public string this[string key] => Get(key);

        public static bool HasKeyInLanguage(string language, string key)
        {
            Dictionary<string, string> dict = string.Equals(language, LangEgyptianArabic, StringComparison.OrdinalIgnoreCase)
                ? EgyptianArabicStrings
                : EnglishStrings;
            return dict.TryGetValue(key, out string? val) && !string.IsNullOrWhiteSpace(val);
        }

        public string Get(string key)
        {
            Dictionary<string, string> active = IsArabic ? EgyptianArabicStrings : EnglishStrings;
            if (active.TryGetValue(key, out string? val))
            {
                return val;
            }

            if (EnglishStrings.TryGetValue(key, out string? fallback))
            {
                return fallback;
            }

            return key;
        }

        public void SetLanguage(string? languageCode)
        {
            string normalized = string.Equals(languageCode, LangEgyptianArabic, StringComparison.OrdinalIgnoreCase)
                ? LangEgyptianArabic
                : LangEnglish;

            if (string.Equals(_currentLanguage, normalized, StringComparison.Ordinal))
            {
                return;
            }

            _currentLanguage = normalized;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsArabic)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentFlowDirection)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }

        public string FormatAppUsageStatus(DateTime? lastUsedUtc, DateTime? installedDateUtc)
        {
            if (lastUsedUtc.HasValue)
            {
                string dateStr = FormatHelper.FormatDate(lastUsedUtc.Value);
                int days = Math.Max(0, (int)Math.Floor((DateTime.UtcNow - lastUsedUtc.Value).TotalDays));
                string daysNum = days.ToString(CultureInfo.InvariantCulture);

                return IsArabic
                    ? $"آخر استخدام: {dateStr} (من {daysNum} days)"
                    : $"Last used: {dateStr} ({daysNum} days ago)";
            }

            if (installedDateUtc.HasValue)
            {
                string instStr = FormatHelper.FormatDate(installedDateUtc.Value);
                return IsArabic
                    ? $"ملوش استخدام قريب (Installed: {instStr})"
                    : $"No recent usage detected (Installed: {instStr})";
            }

            return IsArabic
                ? "ملوش استخدام قريب"
                : "No recent usage detected";
        }
    }
}
