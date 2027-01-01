using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;

namespace CleanerMate.Services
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
                "RAM: {0:F1} / {1:F1} GB · Available: {2:F1} GB · CPU: {3:F0}%",
                usedGb,
                totalGb,
                availGb,
                cpuPercent);
        }
    }

    /// <summary>
    /// Runtime bilingual localization engine supporting English ("en") and polite everyday Egyptian Arabic ("ar-EG")
    /// with instant UI binding updates and zero restart required.
    /// </summary>
    public sealed class LocalizationService : INotifyPropertyChanged
    {
        public const string LangEnglish = "en";
        public const string LangEgyptianArabic = "ar-EG";

        public static LocalizationService Instance { get; } = new LocalizationService();

        private static readonly Dictionary<string, string> EnglishStrings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AppTitle"] = "Cleaner Mate",
            ["AdminVerified"] = "✓ Admin",
            ["StandardMode"] = "Limited Mode",
            ["BtnCleanRamNow"] = "Clean RAM Now",
            ["BtnCleaning"] = "Cleaning...",
            ["TabRam"] = "RAM & Auto-Clean",
            ["TabDisk"] = "C: Cleanup",
            ["TabApps"] = "Large Unused Apps",
            ["TabWhy"] = "Why Cleaner Mate?",

            // Header Mascot Advisor Ultra-Short Status Labels
            ["AdvisorHealthy"] = "System smooth",
            ["AdvisorHighRam"] = "Clean RAM now",
            ["AdvisorMediumRam"] = "Moderate load",
            ["AdvisorDiskSpace"] = "Clean C: ({0})",
            ["AdvisorWorking"] = "Optimizing...",
            ["AdvisorCleaned"] = "Freed {0} ✓",
            ["AdvisorActionTip"] = "Click to execute recommended action",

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

            // Appearance: Smart Dark / Light + Single Accent Color Button
            ["CardAppearanceTitle"] = "Appearance & Accent",
            ["CardAppearanceDesc"] = "Comfortable Smart Dark or crisp Light Mode with a customizable accent color.",
            ["ModeSmartDark"] = "Smart Dark",
            ["ModeLight"] = "Light Mode",
            ["BtnAccentColor"] = "Accent",
            ["AccentBlue"] = "Modern Blue",
            ["AccentCyan"] = "Arctic Cyan",
            ["AccentEmerald"] = "Emerald",
            ["AccentViolet"] = "Violet",
            ["AccentAmber"] = "Amber",
            ["AccentMono"] = "Monochrome",

            ["CardBehaviorTitle"] = "Desktop Capsule, Startup & Excluded Apps",
            ["ToggleFloatingCapsule"] = "Show Floating Desktop Capsule",
            ["ToggleStartWithWindows"] = "Start Silently with Windows (Admin · Zero UAC Prompt)",
            ["LabelExclusions"] = "Excluded Apps (Active foreground app & Windows core are always protected)",
            ["PlaceholderSelectProcess"] = "Select running app...",
            ["BtnAdd"] = "Add",
            ["BtnRemove"] = "Remove",
            ["BtnRefresh"] = "Refresh",

            // Tab 2: C: Cleanup (+ Automatic Monthly Cleanup)
            ["ProtectedBadge"] = "Protected",
            ["ProtectedGuarantee"] = "Your Downloads folder, Recycle Bin, browser logins/cookies, and personal files are never touched.",
            ["CardDeepCleanTitle"] = "Safe C: Cleanup Categories",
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

            // Tab 4: Why Cleaner Mate?
            ["WhyHeroTitle"] = "Built for Speed, Safety & Zero Bloat",
            ["WhyHeroDesc"] = "Cleaner Mate is a native .NET 8 Windows 11 utility engineered to reclaim memory and C: storage safely — with zero ads, zero telemetry, SSD-safe defaults, foreground-app protection, and 100% open-source transparency.",
            ["WhyPillNative"] = "< 40 MB RAM · < 0.2% CPU",
            ["WhyPillSafe"] = "Downloads & Recycle Bin Protected",
            ["WhyPillAdmin"] = "Silent Admin Startup",
            ["WhyTableTitle"] = "How Cleaner Mate Compares",
            ["ColCriterion"] = "Feature / Guarantee",
            ["ColCleanerMate"] = "Cleaner Mate",
            ["ColCCleaner"] = "CCleaner",
            ["ColWiseCare"] = "Wise Care 365",
            ["ColPcManager"] = "MS PC Manager",
            ["CmpNoAds"] = "Zero Ads, Popups & Paid Upsells",
            ["CmpNoTelemetry"] = "Zero Telemetry & Background Tracking",
            ["CmpOpenSource"] = "100% Open-Source Code",
            ["CmpLightRam"] = "Featherlight Footprint (< 40 MB RAM)",
            ["CmpSsdSafe"] = "SSD-Safe Cooldowns & ReTrim Only",
            ["CmpProtectsFiles"] = "Always Protects Downloads & Recycle Bin",
            ["CmpBilingual"] = "Egyptian Arabic + English Fluent UI",
            ["WhyAuthorTitle"] = "Crafted by Ahmed Farahat",
            ["WhyAuthorDesc"] = "Independent open-source Windows software engineered with care. Feedback, stars, and contributions are always welcome.",
            ["BtnGitHub"] = "GitHub · @iamvhmed",
            ["BtnPortfolio"] = "Portfolio · ahmedayman.me",
            ["VersionPillText"] = "v2.3.0",
            ["BtnCheckUpdates"] = "Check for Updates",
            ["UpdateChecking"] = "Checking...",
            ["UpdateLatest"] = "You're on the latest version (v{0}) ✓",
            ["UpdateAvailable"] = "New version v{0} available",
            ["BtnDownloadUpdate"] = "Download",
            ["UpdateError"] = "Couldn't check — try again later",
            ["BtnOpenLogs"] = "Open Logs",
            ["BtnReportIssue"] = "Report Issue",

            // Tray, Capsule & Status messages
            ["MenuCleanRam"] = "Clean RAM",
            ["MenuCleanDisk"] = "Clean C:",
            ["MenuToggleCapsule"] = "Floating Capsule",
            ["MenuOpenSettings"] = "Open Settings",
            ["MenuHideCapsule"] = "Hide Capsule",
            ["MenuPause1Hr"] = "Pause Auto-Clean (1 hr)",
            ["MenuExit"] = "Exit",
            ["StatusReady"] = "Ready · Safe optimization active",
            ["StatusSafe"] = "Healthy",
            ["StatusRising"] = "Moderate",
            ["StatusHigh"] = "High Load",
            ["FooterSignature"] = "Cleaner Mate v2.3.0 · Developed by Ahmed Farahat",
            ["MsgFreedRam"] = "Freed {0} of RAM ({1}% -> {2}%)",
            ["MsgScanResult"] = "Scan complete: {0} reclaimable across {1} files",
            ["MsgDiskCleaned"] = "C: cleanup complete: freed {0} ({1} files removed)",
            ["ConfirmUninstallTitle"] = "Launch Official Uninstaller",
            ["ConfirmUninstallBody"] = "Launch the official Windows uninstaller for '{0}'?"
        };

        private static readonly Dictionary<string, string> EgyptianArabicStrings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AppTitle"] = "Cleaner Mate",
            ["AdminVerified"] = "✓ Admin",
            ["StandardMode"] = "وضع محدود",
            ["BtnCleanRamNow"] = "نضّف الرام دلوقتي",
            ["BtnCleaning"] = "جاري التنضيف...",
            ["TabRam"] = "الرام والتنضيف التلقائي",
            ["TabDisk"] = "تنضيف الـ C",
            ["TabApps"] = "البرامج التقيلة غير المستخدمة",
            ["TabWhy"] = "ليه Cleaner Mate؟",

            // Header Mascot Advisor Ultra-Short Status Labels (Polite, concise Egyptian Arabic)
            ["AdvisorHealthy"] = "الجهاز مستقر",
            ["AdvisorHighRam"] = "نضّف الرام الآن",
            ["AdvisorMediumRam"] = "ضغط متوسط",
            ["AdvisorDiskSpace"] = "نضّف الـ C: ({0})",
            ["AdvisorWorking"] = "جاري التنضيف...",
            ["AdvisorCleaned"] = "تم · +{0} ✓",
            ["AdvisorActionTip"] = "اضغط لتنفيذ الإجراء المقترح",

            // Tab 1: RAM & Auto-Clean
            ["CardAutoCleanTitle"] = "التنضيف التلقائي الذكي والتوقيت",
            ["CardAutoCleanDesc"] = "بيفرّغ الـ RAM غير المستخدمة في الخلفية بهدوء من غير ما يقفل أي برنامج أو يجهد الـ SSD.",
            ["ToggleAutoClean"] = "تفعيل التلقائي",
            ["LabelRamThreshold"] = "يبدأ تنضيف لما الـ RAM توصل لـ (60% – 90%)",
            ["BadgeThresholdRec"] = "الأفضل: 75% – 80% · أمان للـ SSD",
            ["LabelScheduleMode"] = "نظام التوقيت والتكرار",
            ["SchedSmart15"] = "عند تخطي الحد + فترة راحة 15 min",
            ["SchedSmart15Badge"] = "الأفضل لحماية الـ SSD",
            ["SchedSmart30"] = "عند تخطي الحد + فترة راحة 30 min",
            ["SchedSmart30Badge"] = "الأفضل · هادي جداً على الـ SSD",
            ["SchedPeriodic30"] = "كل 30 min (فقط لو الـ RAM فوق 60%)",
            ["SchedPeriodic60"] = "كل 60 min (فقط لو الـ RAM فوق 60%)",

            ["CardStandbyTitle"] = "تفريغ الـ Standby List (تنضيف عميق للـ RAM)",
            ["CardStandbyDesc"] = "بيفرّغ الـ Cache المحجوز في ويندوز بدون استخدام فعلي عشان يوفّر مساحة للبرامج الشغالة.",

            // Appearance: Smart Dark / Light + Single Accent Color Button
            ["CardAppearanceTitle"] = "المظهر ولون التمييز",
            ["CardAppearanceDesc"] = "اختار بين الوضع الداكن المريح للعين أو الوضع الفاتح مع تخصيص لون الأزرار.",
            ["ModeSmartDark"] = "Smart Dark",
            ["ModeLight"] = "Light Mode",
            ["BtnAccentColor"] = "اللون",
            ["AccentBlue"] = "أزرق هادي",
            ["AccentCyan"] = "تركواز",
            ["AccentEmerald"] = "أخضر زمردي",
            ["AccentViolet"] = "بنفسجي",
            ["AccentAmber"] = "كهرماني",
            ["AccentMono"] = "أحادي هادي",

            ["CardBehaviorTitle"] = "كبسولة الديسكتوب والتشغيل والاستثناءات",
            ["ToggleFloatingCapsule"] = "إظهار كبسولة الديسكتوب المصغّرة",
            ["ToggleStartWithWindows"] = "تشغيل تلقائي صامت مع ويندوز بصلاحيات Admin",
            ["LabelExclusions"] = "برامج مستثناة (النافذة النشطة أمامك وعمليات النظام محمية تلقائياً)",
            ["PlaceholderSelectProcess"] = "اختار برنامج شغال...",
            ["BtnAdd"] = "إضافة",
            ["BtnRemove"] = "حذف",
            ["BtnRefresh"] = "تحديث",

            // Tab 2: C: Cleanup (+ Automatic Monthly Cleanup)
            ["ProtectedBadge"] = "في أمان",
            ["ProtectedGuarantee"] = "سلة المهملات وفولدر الـ Downloads وبيانات المتصفح وملفاتك الشخصية محمية ومش بتتلمس أبداً.",
            ["CardDeepCleanTitle"] = "أقسام التنضيف الآمن للـ C:",
            ["BtnScanSpace"] = "افحص المساحة المتاحة",
            ["BtnScanning"] = "جاري الفحص...",
            ["BtnCleanSelected"] = "نضّف المحدد دلوقتي",
            ["CatTempTitle"] = "ملفات الـ Temp للمستخدم وويندوز",
            ["CatTempDesc"] = "ملفات %TEMP% و C:\\Windows\\Temp المؤقتة (الأقدم من 24 ساعة فقط)",
            ["CatWuTitle"] = "كاش تحميلات تحديثات ويندوز (Windows Update)",
            ["CatWuDesc"] = "ملفات التحديثات القديمة المخزنة في SoftwareDistribution\\Download",
            ["CatDoTitle"] = "كاش Delivery Optimization",
            ["CatDoDesc"] = "الملفات المؤقتة لمشاركة تحديثات ويندوز",
            ["CatWerTitle"] = "تقارير الأعطال وملفات الـ Crash والسجلات القديمة",
            ["CatWerDesc"] = "ملفات WER و CrashDumps و Minidump وسجلات CBS القديمة (+7 أيام)",
            ["CatShaderTitle"] = "كاش كارت الشاشة (DirectX / GPU Shader) والصور المصغّرة",
            ["CatShaderDesc"] = "كاش الـ Shaders والـ Thumbnails (ويندوز بيعيد بناءهم تلقائياً عند الحاجة)",
            ["CatDismTitle"] = "تنضيف حزم ويندوز (DISM) + تحسين الـ SSD (ReTrim)",
            ["CatDismDesc"] = "بيشغّل DISM Component Cleanup مع ReTrim للـ SSD فقط (بدون Defrag نهائياً)",
            ["ScanSystemTaskBadge"] = "مهمة نظام",

            ["CardMonthlyTitle"] = "التنضيف الشهري التلقائي للـ C: (كل 30 يوم)",
            ["CardMonthlyDesc"] = "بيشتغل في الخلفية بهدوء مرة كل 30 يوم في وقت خمول الجهاز.",
            ["ToggleMonthlyClean"] = "تفعيل التنضيف الشهري التلقائي",
            ["LabelLastCleaned"] = "آخر تنضيف:",
            ["LabelNextScheduled"] = "الموعد القادم:",
            ["ValueNeverCleaned"] = "لم يعمل بعد",

            // Tab 3: Large Unused Apps
            ["CardAppsTitle"] = "تحليل البرامج التقيلة وغير المستخدمة",
            ["CardAppsDesc"] = "بيساعدك تعرف البرامج الكبيرة بحجمها الفعلي وآخر تاريخ استخدام حقيقي على ويندوز.",
            ["LabelSortBy"] = "ترتيب حسب:",
            ["SortLargest"] = "الأكبر مساحة",
            ["SortLongestUnused"] = "الأقدم بدون استخدام",
            ["Filter200Mb"] = "أكبر من 200 MB فقط",
            ["Filter30Days"] = "غير مستخدم من +30 يوم",
            ["ColApp"] = "البرنامج",
            ["ColSize"] = "المساحة",
            ["ColLastUsed"] = "آخر استخدام / الحالة",
            ["ColActions"] = "إجراءات",
            ["BtnOpenFolder"] = "افتح الفولدر",
            ["BtnUninstall"] = "إزالة التثبيت",

            // Tab 4: Why Cleaner Mate?
            ["WhyHeroTitle"] = "مصمّم للسرعة والأمان بدون أي إزعاج",
            ["WhyHeroDesc"] = "برنامج Cleaner Mate مبني خصيصاً لويندوز 11 بتقنية .NET 8 عشان يحسّن استهلاك الـ RAM وينضّف الـ C: بأمان تام — بدون إعلانات، بدون تتبّع، بحماية كاملة للـ SSD وملفاتك الشخصية، وبكود مفتوح المصدر بالكامل.",
            ["WhyPillNative"] = "أقل من 40 MB RAM · خفيف جداً",
            ["WhyPillSafe"] = "حماية الـ Downloads وسلة المهملات",
            ["WhyPillAdmin"] = "تشغيل Admin صامت تلقائياً",
            ["WhyTableTitle"] = "مقارنة Cleaner Mate مع البرامج التانية",
            ["ColCriterion"] = "الميزة / الضمان",
            ["ColCleanerMate"] = "Cleaner Mate",
            ["ColCCleaner"] = "CCleaner",
            ["ColWiseCare"] = "Wise Care 365",
            ["ColPcManager"] = "MS PC Manager",
            ["CmpNoAds"] = "بدون إعلانات أو نوافذ مزعجة أو عروض مدفوعة",
            ["CmpNoTelemetry"] = "بدون تتبّع أو جمع بيانات في الخلفية",
            ["CmpOpenSource"] = "مفتوح المصدر بالكامل (Open Source)",
            ["CmpLightRam"] = "استهلاك خفيف جداً في الخلفية (< 40 MB RAM)",
            ["CmpSsdSafe"] = "توقيت آمن للـ SSD و ReTrim فقط بدون Defrag",
            ["CmpProtectsFiles"] = "حماية دائمة للـ Downloads وسلة المهملات",
            ["CmpBilingual"] = "واجهة عربي مصري طبيعي + English",
            ["WhyAuthorTitle"] = "تطوير Ahmed Farahat",
            ["WhyAuthorDesc"] = "مشروع مفتوح المصدر مصمّم بعناية لمستخدمي ويندوز. يسعدني دايماً متابعتك أو مشاركة رأيك.",
            ["BtnGitHub"] = "GitHub · @iamvhmed",
            ["BtnPortfolio"] = "Portfolio · ahmedayman.me",
            ["VersionPillText"] = "v2.3.0",
            ["BtnCheckUpdates"] = "فحص التحديثات",
            ["UpdateChecking"] = "جاري الفحص...",
            ["UpdateLatest"] = "أنت على آخر إصدار (v{0}) ✓",
            ["UpdateAvailable"] = "يتوفر إصدار جديد v{0}",
            ["BtnDownloadUpdate"] = "تحميل",
            ["UpdateError"] = "تعذّر الاتصال — جرّب لاحقاً",
            ["BtnOpenLogs"] = "فتح السجل",
            ["BtnReportIssue"] = "إبلاغ عن مشكلة",

            // Tray, Capsule & Status messages
            ["MenuCleanRam"] = "نضّف الـ RAM",
            ["MenuCleanDisk"] = "نضّف الـ C:",
            ["MenuToggleCapsule"] = "كبسولة الديسكتوب",
            ["MenuOpenSettings"] = "الإعدادات",
            ["MenuHideCapsule"] = "إخفاء الكبسولة",
            ["MenuPause1Hr"] = "إيقاف التلقائي مؤقتاً (1 hr)",
            ["MenuExit"] = "خروج",
            ["StatusReady"] = "جاهز · التحسين الآمن مفعّل",
            ["StatusSafe"] = "مستقر",
            ["StatusRising"] = "ضغط متوسط",
            ["StatusHigh"] = "ضغط عالي",
            ["FooterSignature"] = "Cleaner Mate v2.3.0 · Developed by Ahmed Farahat",
            ["MsgFreedRam"] = "تم تفريغ {0} من الـ RAM ({1}% -> {2}%)",
            ["MsgScanResult"] = "اكتمل الفحص: متاح توفير {0} عبر {1} ملف",
            ["MsgDiskCleaned"] = "اكتمل تنضيف الـ C: وتوفّر {0} (تم حذف {1} ملف)",
            ["ConfirmUninstallTitle"] = "تشغيل أداة الإزالة الرسمية",
            ["ConfirmUninstallBody"] = "هل تريد فتح أداة إزالة التثبيت الرسمية لبرنامج '{0}'؟"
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

        public static string GetInLanguage(string language, string key)
        {
            Dictionary<string, string> dict = string.Equals(language, LangEgyptianArabic, StringComparison.OrdinalIgnoreCase)
                ? EgyptianArabicStrings
                : EnglishStrings;
            return dict.TryGetValue(key, out string? val) ? val : key;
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
                    ? $"آخر استخدام: {dateStr} (منذ {daysNum} days)"
                    : $"Last used: {dateStr} ({daysNum} days ago)";
            }

            if (installedDateUtc.HasValue)
            {
                string instStr = FormatHelper.FormatDate(installedDateUtc.Value);
                return IsArabic
                    ? $"لا يوجد استخدام قريب (Installed: {instStr})"
                    : $"No recent usage detected (Installed: {instStr})";
            }

            return IsArabic
                ? "لا يوجد استخدام قريب"
                : "No recent usage detected";
        }
    }
}
