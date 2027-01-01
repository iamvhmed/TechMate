using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ClearCore.Core;
using ClearCore.Services;

namespace ClearCore.UI
{
    public partial class SettingsWindow : Window
    {
        private readonly SettingsService _settingsService;
        private readonly MonitorService _monitorService;
        private readonly MemoryCleaner _memoryCleaner;
        private readonly DeepDiskCleaner _diskCleaner;
        private readonly UnusedAppsScanner _appsScanner;
        private readonly ThemeManager _themeManager;

        private readonly ObservableCollection<string> _exclusions = new ObservableCollection<string>();
        private readonly ObservableCollection<InstalledAppInfo> _displayedApps = new ObservableCollection<InstalledAppInfo>();
        private IReadOnlyList<InstalledAppInfo> _allScannedApps = Array.Empty<InstalledAppInfo>();
        private bool _appsLoadedOnce;
        private bool _isInitializing = true;

        public SettingsWindow(
            SettingsService settingsService,
            MonitorService monitorService,
            MemoryCleaner memoryCleaner,
            DeepDiskCleaner diskCleaner,
            UnusedAppsScanner appsScanner,
            ThemeManager themeManager)
        {
            _settingsService = settingsService;
            _monitorService = monitorService;
            _memoryCleaner = memoryCleaner;
            _diskCleaner = diskCleaner;
            _appsScanner = appsScanner;
            _themeManager = themeManager;

            InitializeComponent();

            ExclusionsListBox.ItemsSource = _exclusions;
            AppsDataGrid.ItemsSource = _displayedApps;

            SourceInitialized += (_, _) => ThemeManager.ApplyWindowDwmAttributes(this, _themeManager.IsDark);
            Closed += OnWindowClosed;

            _monitorService.MetricsUpdated += OnMetricsUpdated;
            _monitorService.RamCleanCompleted += OnRamCleanCompleted;
            _monitorService.DiskCleanCompleted += OnDiskCleanCompleted;
            _memoryCleaner.CleaningStateChanged += OnCleaningStateChanged;
            _themeManager.ThemeChanged += OnThemeChanged;
            LocalizationService.Instance.LanguageChanged += OnLanguageChanged;

            LoadControlsFromSettings();
            RefreshRunningProcesses();
            UpdateAdminBadge();
            UpdateLanguageSwitcherVisuals();
            UpdateMonthlyScheduleTexts();
            ApplyMetrics(_monitorService.LatestSnapshot);
            FooterStatusText.Text = LocalizationService.Instance["StatusReady"];

            _isInitializing = false;
        }

        private void LoadControlsFromSettings()
        {
            AppSettings s = _settingsService.Current;

            EnableAutoCleanToggle.IsChecked = s.EnableAutoClean;
            ThresholdSlider.Value = Math.Clamp(s.AutoCleanThresholdPercent, 60, 90);
            ThresholdValueText.Text = FormatHelper.FormatPercent(ThresholdSlider.Value);

            switch (s.ScheduleMode)
            {
                case AutoCleanScheduleMode.SmartCooldown30:
                    SchedSmart30Radio.IsChecked = true;
                    break;
                case AutoCleanScheduleMode.Periodic30:
                    SchedPeriodic30Radio.IsChecked = true;
                    break;
                case AutoCleanScheduleMode.Periodic60:
                    SchedPeriodic60Radio.IsChecked = true;
                    break;
                default:
                    SchedSmart15Radio.IsChecked = true;
                    break;
            }

            PurgeStandbyToggle.IsChecked = s.PurgeStandbyList;
            ShowCapsuleToggle.IsChecked = s.ShowFloatingCapsule;

            bool registered = StartupManager.IsStartupRegistered(fallbackSetting: s.StartWithWindows);
            StartWithWindowsToggle.IsChecked = registered;
            MonthlyCleanToggle.IsChecked = s.EnableMonthlyClean;

            foreach (object item in ThemeComboBox.Items)
            {
                if (item is ComboBoxItem cbi &&
                    string.Equals(cbi.Tag as string, s.ThemeMode, StringComparison.OrdinalIgnoreCase))
                {
                    ThemeComboBox.SelectedItem = cbi;
                    break;
                }
            }

            _exclusions.Clear();
            foreach (string proc in s.ExcludedProcesses)
            {
                _exclusions.Add(proc);
            }
        }

        private void UpdateAdminBadge()
        {
            bool elevated = PrivilegeManager.IsProcessElevated();
            LocalizationService loc = LocalizationService.Instance;
            if (elevated)
            {
                AdminBadgeText.Text = loc["AdminVerified"];
                AdminBadgeBorder.SetResourceReference(Border.BackgroundProperty, "BadgeBgBrush");
                AdminBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "BadgeTextBrush");
            }
            else
            {
                AdminBadgeText.Text = loc["StandardMode"];
                AdminBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            }
        }

        private void UpdateLanguageSwitcherVisuals()
        {
            bool isArabic = LocalizationService.Instance.IsArabic;
            Brush activeBg = (Brush)FindResource("AccentBrush");
            Brush inactiveBg = Brushes.Transparent;
            Brush activeFg = Brushes.White;
            Brush inactiveFg = (Brush)FindResource("TextSecondaryBrush");

            LangArabicButton.Background = isArabic ? activeBg : inactiveBg;
            LangArabicButton.Foreground = isArabic ? activeFg : inactiveFg;

            LangEnglishButton.Background = !isArabic ? activeBg : inactiveBg;
            LangEnglishButton.Foreground = !isArabic ? activeFg : inactiveFg;
        }

        private void UpdateMonthlyScheduleTexts()
        {
            AppSettings s = _settingsService.Current;
            LastCleanedValueText.Text = MonthlyCleanScheduler.FormatLastCleanedText(s);
            NextScheduledValueText.Text = MonthlyCleanScheduler.FormatNextScheduledText(s, DateTime.UtcNow);
        }

        private void ApplyMetrics(SystemMetricsSnapshot metrics)
        {
            HeaderStatsText.Text = FormatHelper.FormatHeaderMetrics(
                metrics.UsedRamGb,
                metrics.TotalRamGb,
                metrics.AvailableRamGb,
                metrics.CpuUsagePercent);
        }

        private void RefreshRunningProcesses()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Process[] processes;
            try
            {
                processes = Process.GetProcesses();
            }
            catch
            {
                processes = Array.Empty<Process>();
            }

            foreach (Process p in processes)
            {
                try
                {
                    if (p.Id > 4)
                    {
                        string norm = MemoryCleaner.NormalizeProcessName(p.ProcessName);
                        if (norm.Length > 0)
                        {
                            names.Add(norm);
                        }
                    }
                }
                catch
                {
                    // Skip exited process.
                }
                finally
                {
                    p.Dispose();
                }
            }

            RunningProcessPicker.ItemsSource = names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void OnSwitchArabicClick(object sender, RoutedEventArgs e)
        {
            SetUiLanguage(LocalizationService.LangEgyptianArabic);
        }

        private void OnSwitchEnglishClick(object sender, RoutedEventArgs e)
        {
            SetUiLanguage(LocalizationService.LangEnglish);
        }

        internal void SetUiLanguage(string langCode)
        {
            LocalizationService.Instance.SetLanguage(langCode);
            _settingsService.Update(s => s.Language = LocalizationService.Instance.CurrentLanguage, notify: false);
        }

        private void OnLanguageChanged(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                UpdateLanguageSwitcherVisuals();
                UpdateAdminBadge();
                UpdateMonthlyScheduleTexts();
                FooterStatusText.Text = LocalizationService.Instance["StatusReady"];
                ApplyAppFiltersAndSorting();
            });
        }

        private void OnMetricsUpdated(object? sender, SystemMetricsSnapshot metrics)
        {
            Dispatcher.BeginInvoke(() => ApplyMetrics(metrics));
        }

        private void OnCleaningStateChanged(object? sender, bool isCleaning)
        {
            Dispatcher.BeginInvoke(() =>
            {
                CleanRamHeaderButton.IsEnabled = !isCleaning;
                CleanRamHeaderButton.Content = isCleaning
                    ? LocalizationService.Instance["BtnCleaning"]
                    : LocalizationService.Instance["BtnCleanRamNow"];
            });
        }

        private void OnRamCleanCompleted(object? sender, MemoryCleanResult result)
        {
            if (result.WasAlreadyRunning)
            {
                return;
            }

            Dispatcher.BeginInvoke(() =>
            {
                FooterStatusText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    LocalizationService.Instance["MsgFreedRam"],
                    FormatHelper.FormatBytes(result.FreedBytes),
                    result.BeforeUsagePercent,
                    result.AfterUsagePercent);
            });
        }

        private void OnDiskCleanCompleted(object? sender, DiskCleanResult result)
        {
            if (result.WasAlreadyRunning)
            {
                return;
            }

            Dispatcher.BeginInvoke(() =>
            {
                UpdateMonthlyScheduleTexts();
                FooterStatusText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    LocalizationService.Instance["MsgDiskCleaned"],
                    FormatHelper.FormatBytes(result.FreedBytes),
                    result.DeletedFiles);
            });
        }

        private void OnThemeChanged(object? sender, bool isDark)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ThemeManager.ApplyWindowDwmAttributes(this, isDark);
                UpdateLanguageSwitcherVisuals();
            });
        }

        private async void OnCleanRamClick(object sender, RoutedEventArgs e)
        {
            await TriggerRamCleanFromUiAsync();
        }

        internal async Task<MemoryCleanResult> TriggerRamCleanFromUiAsync()
        {
            return await _monitorService.TriggerManualRamCleanAsync().ConfigureAwait(true);
        }

        private void OnThresholdSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            int val = Math.Clamp((int)Math.Round(e.NewValue), 60, 90);
            if (ThresholdValueText != null)
            {
                ThresholdValueText.Text = FormatHelper.FormatPercent(val);
            }

            if (!_isInitializing)
            {
                _settingsService.Update(s => s.AutoCleanThresholdPercent = val);
                _monitorService.PollMetricsOnly();
            }
        }

        private void OnScheduleRadioChecked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            AutoCleanScheduleMode mode = AutoCleanScheduleMode.SmartCooldown15;
            if (SchedSmart30Radio.IsChecked == true)
            {
                mode = AutoCleanScheduleMode.SmartCooldown30;
            }
            else if (SchedPeriodic30Radio.IsChecked == true)
            {
                mode = AutoCleanScheduleMode.Periodic30;
            }
            else if (SchedPeriodic60Radio.IsChecked == true)
            {
                mode = AutoCleanScheduleMode.Periodic60;
            }

            _settingsService.Update(s => s.ScheduleMode = mode);
        }

        private void OnRamSettingsControlChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            _settingsService.Update(s =>
            {
                s.EnableAutoClean = EnableAutoCleanToggle.IsChecked == true;
                s.PurgeStandbyList = PurgeStandbyToggle.IsChecked == true;
            });
        }

        private void OnBehaviorToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            _settingsService.Update(s =>
            {
                s.ShowFloatingCapsule = ShowCapsuleToggle.IsChecked == true;
            });
        }

        private void OnStartWithWindowsToggled(object sender, RoutedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            bool desired = StartWithWindowsToggle.IsChecked == true;
            bool ok = desired
                ? StartupManager.RegisterStartup(out string msg)
                : StartupManager.UnregisterStartup(out msg);

            if (ok)
            {
                _settingsService.Update(s => s.StartWithWindows = desired);
                FooterStatusText.Text = msg;
            }
            else
            {
                _isInitializing = true;
                StartWithWindowsToggle.IsChecked = !desired;
                _isInitializing = false;
                FooterStatusText.Text = msg;
            }
        }

        private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || ThemeComboBox.SelectedItem is not ComboBoxItem cbi)
            {
                return;
            }

            string mode = cbi.Tag as string ?? "System";
            _settingsService.Update(s => s.ThemeMode = mode);
            _themeManager.ApplyTheme(mode);
        }

        private void OnAddExclusionClick(object sender, RoutedEventArgs e)
        {
            string raw = !string.IsNullOrWhiteSpace(ExclusionInputBox.Text)
                ? ExclusionInputBox.Text
                : (RunningProcessPicker.SelectedItem as string ?? string.Empty);

            AddExclusionByName(raw);
            ExclusionInputBox.Clear();
        }

        internal bool AddExclusionByName(string rawName)
        {
            string norm = MemoryCleaner.NormalizeProcessName(rawName);
            if (norm.Length == 0 || _exclusions.Any(x => string.Equals(x, norm, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            _exclusions.Add(norm);
            SaveExclusions();
            return true;
        }

        internal bool RemoveExclusionByName(string name)
        {
            string? target = _exclusions.FirstOrDefault(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
            if (target == null)
            {
                return false;
            }

            _exclusions.Remove(target);
            SaveExclusions();
            return true;
        }

        private void OnExclusionInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                OnAddExclusionClick(sender, e);
            }
        }

        private void OnRemoveExclusionClick(object sender, RoutedEventArgs e)
        {
            if (ExclusionsListBox.SelectedItem is string selected)
            {
                RemoveExclusionByName(selected);
            }
        }

        private void SaveExclusions()
        {
            List<string> sorted = _exclusions.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            _exclusions.Clear();
            foreach (string item in sorted)
            {
                _exclusions.Add(item);
            }

            _settingsService.Update(s => s.ExcludedProcesses = sorted);
        }

        internal IReadOnlyList<DiskCleanCategory> GetSelectedDiskCategories()
        {
            List<DiskCleanCategory> selected = new List<DiskCleanCategory>(6);
            if (CatTempCheck.IsChecked == true) selected.Add(DiskCleanCategory.UserAndWindowsTemp);
            if (CatWuCheck.IsChecked == true) selected.Add(DiskCleanCategory.WindowsUpdateCache);
            if (CatDoCheck.IsChecked == true) selected.Add(DiskCleanCategory.DeliveryOptimization);
            if (CatWerCheck.IsChecked == true) selected.Add(DiskCleanCategory.ErrorReportsAndLogs);
            if (CatShaderCheck.IsChecked == true) selected.Add(DiskCleanCategory.ShaderAndThumbCache);
            if (CatDismCheck.IsChecked == true) selected.Add(DiskCleanCategory.ComponentStoreAndTrim);
            return selected;
        }

        private async void OnScanDiskClick(object sender, RoutedEventArgs e)
        {
            await RunDiskScanFromUiAsync();
        }

        internal async Task<DiskScanResult> RunDiskScanFromUiAsync()
        {
            ScanDiskButton.IsEnabled = false;
            ScanDiskButton.Content = LocalizationService.Instance["BtnScanning"];
            try
            {
                DiskScanResult scan = await _diskCleaner.ScanAsync(DeepDiskCleaner.AllMonthlyCategories).ConfigureAwait(true);
                foreach (CategoryScanSummary item in scan.Categories)
                {
                    string formatted = item.IsSystemTaskOnly
                        ? LocalizationService.Instance["ScanSystemTaskBadge"]
                        : FormatHelper.FormatBytes(item.ReclaimableBytes);

                    switch (item.Category)
                    {
                        case DiskCleanCategory.UserAndWindowsTemp:
                            CatTempSizeText.Text = formatted;
                            break;
                        case DiskCleanCategory.WindowsUpdateCache:
                            CatWuSizeText.Text = formatted;
                            break;
                        case DiskCleanCategory.DeliveryOptimization:
                            CatDoSizeText.Text = formatted;
                            break;
                        case DiskCleanCategory.ErrorReportsAndLogs:
                            CatWerSizeText.Text = formatted;
                            break;
                        case DiskCleanCategory.ShaderAndThumbCache:
                            CatShaderSizeText.Text = formatted;
                            break;
                        case DiskCleanCategory.ComponentStoreAndTrim:
                            CatDismSizeText.Text = formatted;
                            break;
                    }
                }

                FooterStatusText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    LocalizationService.Instance["MsgScanResult"],
                    FormatHelper.FormatBytes(scan.TotalReclaimableBytes),
                    scan.TotalEligibleFiles);

                return scan;
            }
            finally
            {
                ScanDiskButton.Content = LocalizationService.Instance["BtnScanSpace"];
                ScanDiskButton.IsEnabled = true;
            }
        }

        private async void OnCleanDiskClick(object sender, RoutedEventArgs e)
        {
            IReadOnlyList<DiskCleanCategory> selected = GetSelectedDiskCategories();
            if (selected.Count == 0)
            {
                return;
            }

            CleanDiskButton.IsEnabled = false;
            ScanDiskButton.IsEnabled = false;
            try
            {
                Progress<string> progress = new Progress<string>(step =>
                {
                    FooterStatusText.Text = $"{LocalizationService.Instance["BtnCleaning"]} {step}";
                });

                DiskCleanResult res = await _diskCleaner.CleanAsync(selected, "Manual Deep C:", progress).ConfigureAwait(true);
                if (!res.WasAlreadyRunning)
                {
                    MonthlyCleanScheduler.RecordCompleted(_settingsService, DateTime.UtcNow, res.FreedBytes);
                    UpdateMonthlyScheduleTexts();
                    FooterStatusText.Text = string.Format(
                        CultureInfo.InvariantCulture,
                        LocalizationService.Instance["MsgDiskCleaned"],
                        FormatHelper.FormatBytes(res.FreedBytes),
                        res.DeletedFiles);
                }

                await RunDiskScanFromUiAsync().ConfigureAwait(true);
            }
            finally
            {
                CleanDiskButton.IsEnabled = true;
                ScanDiskButton.IsEnabled = true;
            }
        }

        private void OnMonthlyCleanToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            bool enabled = MonthlyCleanToggle.IsChecked == true;
            _settingsService.Update(s =>
            {
                s.EnableMonthlyClean = enabled;
                if (enabled && !s.MonthlyScheduleAnchorUtc.HasValue)
                {
                    s.MonthlyScheduleAnchorUtc = DateTime.UtcNow;
                }
            });
            UpdateMonthlyScheduleTexts();
        }

        private async void OnMainTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(e.OriginalSource, MainTabs))
            {
                return;
            }

            if (ReferenceEquals(MainTabs.SelectedItem, UnusedAppsTab) && !_appsLoadedOnce)
            {
                _appsLoadedOnce = true;
                await ReloadInstalledAppsAsync();
            }
        }

        private async void OnRefreshAppsClick(object sender, RoutedEventArgs e)
        {
            await ReloadInstalledAppsAsync();
        }

        internal async Task<int> ReloadInstalledAppsAsync()
        {
            RefreshAppsButton.IsEnabled = false;
            try
            {
                _allScannedApps = await _appsScanner.ScanInstalledAppsAsync().ConfigureAwait(true);
                ApplyAppFiltersAndSorting();
                return _displayedApps.Count;
            }
            finally
            {
                RefreshAppsButton.IsEnabled = true;
            }
        }

        private void OnAppsFilterOrSortChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitializing)
            {
                ApplyAppFiltersAndSorting();
            }
        }

        private void OnAppsFilterClick(object sender, RoutedEventArgs e)
        {
            if (!_isInitializing)
            {
                ApplyAppFiltersAndSorting();
            }
        }

        internal void ApplyAppFiltersAndSorting()
        {
            if (AppsSortComboBox == null)
            {
                return;
            }

            IEnumerable<InstalledAppInfo> query = _allScannedApps;

            if (Filter200MbCheckBox?.IsChecked == true)
            {
                const long minBytes = 200L * 1024L * 1024L;
                query = query.Where(a => a.SizeBytes >= minBytes);
            }

            if (Filter30DaysCheckBox?.IsChecked == true)
            {
                query = query.Where(a => !a.DaysSinceLastUsed.HasValue || a.DaysSinceLastUsed.Value >= 30);
            }

            string sortTag = (AppsSortComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Size";
            if (string.Equals(sortTag, "Unused", StringComparison.OrdinalIgnoreCase))
            {
                // Apps with oldest LastUsedUtc (or no recent usage detected + large size) sort first
                query = query
                    .OrderBy(a => a.LastUsedUtc ?? DateTime.MinValue)
                    .ThenByDescending(a => a.SizeBytes);
            }
            else
            {
                query = query.OrderByDescending(a => a.SizeBytes);
            }

            List<InstalledAppInfo> materialized = query.ToList();
            _displayedApps.Clear();
            foreach (InstalledAppInfo app in materialized)
            {
                _displayedApps.Add(app);
            }
        }

        private void OnOpenAppFolderClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: InstalledAppInfo app })
            {
                _ = UnusedAppsScanner.TryOpenInstallFolder(app);
            }
        }

        private void OnUninstallAppClick(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: InstalledAppInfo app })
            {
                return;
            }

            LocalizationService loc = LocalizationService.Instance;
            MessageBoxResult confirm = MessageBox.Show(
                this,
                string.Format(CultureInfo.InvariantCulture, loc["ConfirmUninstallBody"], app.DisplayName),
                loc["ConfirmUninstallTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm == MessageBoxResult.Yes)
            {
                _ = UnusedAppsScanner.TryLaunchOfficialUninstaller(app);
            }
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            _monitorService.MetricsUpdated -= OnMetricsUpdated;
            _monitorService.RamCleanCompleted -= OnRamCleanCompleted;
            _monitorService.DiskCleanCompleted -= OnDiskCleanCompleted;
            _memoryCleaner.CleaningStateChanged -= OnCleaningStateChanged;
            _themeManager.ThemeChanged -= OnThemeChanged;
            LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
        }
    }
}
