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
using System.Windows.Shapes;
using CleanerMate.Core;
using CleanerMate.Services;

namespace CleanerMate.UI
{
    public partial class SettingsWindow : Window
    {
        public const string AuthorGitHubUrl = "https://github.com/iamvhmed";
        public const string AuthorPortfolioUrl = "https://ahmedayman.me";
        public const string IssuesUrl = UpdateCheckService.IssuesPageUrl;

        private readonly SettingsService _settingsService;
        private readonly MonitorService _monitorService;
        private readonly MemoryCleaner _memoryCleaner;
        private readonly DeepDiskCleaner _diskCleaner;
        private readonly UnusedAppsScanner _appsScanner;
        private readonly ThemeService _themeService;
        private readonly UpdateCheckService _updateCheckService;

        private readonly ObservableCollection<string> _exclusions = new ObservableCollection<string>();
        private readonly ObservableCollection<InstalledAppInfo> _displayedApps = new ObservableCollection<InstalledAppInfo>();
        private readonly Dictionary<string, Border> _accentSwatchRings = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Button> _accentSwatchButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);

        private IReadOnlyList<InstalledAppInfo> _allScannedApps = Array.Empty<InstalledAppInfo>();
        private UpdateCheckResult? _lastUpdateCheckResult;
        private long _latestReclaimableDiskBytes;
        private bool _appsLoadedOnce;
        private bool _isDiskWorking;
        private bool _isCheckingUpdates;
        private bool _isInitializing = true;

        public SettingsWindow(
            SettingsService settingsService,
            MonitorService monitorService,
            MemoryCleaner memoryCleaner,
            DeepDiskCleaner diskCleaner,
            UnusedAppsScanner appsScanner,
            ThemeService themeService,
            UpdateCheckService? updateCheckService = null)
        {
            _settingsService = settingsService;
            _monitorService = monitorService;
            _memoryCleaner = memoryCleaner;
            _diskCleaner = diskCleaner;
            _appsScanner = appsScanner;
            _themeService = themeService;
            _updateCheckService = updateCheckService ?? new UpdateCheckService();

            InitializeComponent();

            ExclusionsListBox.ItemsSource = _exclusions;
            AppsDataGrid.ItemsSource = _displayedApps;

            BuildAccentSwatches();

            SourceInitialized += (_, _) => ThemeService.ApplyWindowDwmAttributes(this, _themeService.IsDark);
            Loaded += OnWindowLoaded;
            Closed += OnWindowClosed;

            _monitorService.MetricsUpdated += OnMetricsUpdated;
            _monitorService.RamCleanCompleted += OnRamCleanCompleted;
            _monitorService.DiskCleanCompleted += OnDiskCleanCompleted;
            _memoryCleaner.CleaningStateChanged += OnCleaningStateChanged;
            _themeService.ThemeChanged += OnThemeChanged;
            LocalizationService.Instance.LanguageChanged += OnLanguageChanged;

            HeaderAdvisor.RecommendationUpdated += OnAdvisorRecommendationUpdated;

            LoadControlsFromSettings();
            RefreshRunningProcesses();
            UpdateAdminBadge();
            UpdateLanguageSwitcherVisuals();
            UpdateAppearanceVisuals();
            UpdateMonthlyScheduleTexts();
            ApplyMetrics(_monitorService.LatestSnapshot);
            FooterStatusText.Text = LocalizationService.Instance["StatusReady"];

            _isInitializing = false;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            // Quiet background scan of reclaimable C: space so HeaderAdvisor can recommend C: cleanup when >= 1 GB
            _ = Task.Run(async () =>
            {
                try
                {
                    DiskScanResult scan = await _diskCleaner.ScanAsync(DeepDiskCleaner.DefaultQuickCategories).ConfigureAwait(false);
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        _latestReclaimableDiskBytes = scan.TotalReclaimableBytes;
                        SyncHeaderAdvisor();
                    });
                }
                catch
                {
                    // Non-critical initial advisor estimate.
                }
            });
        }

        private void BuildAccentSwatches()
        {
            AccentSwatchesPanel.Children.Clear();
            _accentSwatchRings.Clear();
            _accentSwatchButtons.Clear();

            foreach (AccentDefinition accent in ThemeService.AllAccents)
            {
                Border outerRing = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    BorderThickness = new Thickness(2),
                    BorderBrush = Brushes.Transparent,
                    Background = Brushes.Transparent,
                    Padding = new Thickness(2)
                };

                Ellipse dot = new Ellipse
                {
                    Width = 18,
                    Height = 18,
                    Fill = ThemeService.CreateFrozenBrush(accent.SwatchHex),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                outerRing.Child = dot;

                Button btn = new Button
                {
                    Content = outerRing,
                    Tag = accent.Id,
                    Width = 30,
                    Height = 30,
                    Margin = new Thickness(0, 0, 8, 0),
                    Cursor = Cursors.Hand,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(0),
                    ToolTip = LocalizationService.Instance[accent.NameKey]
                };

                ControlTemplate flatTemplate = new ControlTemplate(typeof(Button));
                FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
                presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
                presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
                flatTemplate.VisualTree = presenter;
                btn.Template = flatTemplate;

                string capturedId = accent.Id;
                btn.Click += (_, _) => SelectAccentColor(capturedId);

                _accentSwatchRings[accent.Id] = outerRing;
                _accentSwatchButtons[accent.Id] = btn;
                AccentSwatchesPanel.Children.Add(btn);
            }
        }

        internal void SelectBaseTheme(string baseTheme)
        {
            string normalized = ThemeService.NormalizeBaseTheme(baseTheme);
            _settingsService.Update(s => s.BaseTheme = normalized);
            AppSettings current = _settingsService.Current;
            _themeService.ApplyTheme(current.BaseTheme, current.AccentColorId);
            UpdateAppearanceVisuals();
        }

        internal void SelectAccentColor(string accentId)
        {
            string normalized = ThemeService.NormalizeAccentId(accentId);
            _settingsService.Update(s => s.AccentColorId = normalized);
            AppSettings current = _settingsService.Current;
            _themeService.ApplyTheme(current.BaseTheme, current.AccentColorId);
            UpdateAppearanceVisuals();
        }

        private void OnSelectSmartDarkClick(object sender, RoutedEventArgs e)
        {
            SelectBaseTheme(ThemeService.BaseSmartDark);
        }

        private void OnSelectLightModeClick(object sender, RoutedEventArgs e)
        {
            SelectBaseTheme(ThemeService.BaseLight);
        }

        private void OnToggleAccentStripClick(object sender, RoutedEventArgs e)
        {
            AccentSwatchStripBorder.Visibility = AccentSwatchStripBorder.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void UpdateAppearanceVisuals()
        {
            AppSettings s = _settingsService.Current;
            bool isDark = string.Equals(ThemeService.NormalizeBaseTheme(s.BaseTheme), ThemeService.BaseSmartDark, StringComparison.OrdinalIgnoreCase);
            AccentDefinition activeAccent = ThemeService.GetAccent(s.AccentColorId);
            LocalizationService loc = LocalizationService.Instance;

            Brush activeBg = TryFindResource("AccentBrush") as Brush ?? Brushes.DodgerBlue;
            Brush activeFg = TryFindResource("AccentFgBrush") as Brush ?? Brushes.White;
            Brush inactiveBg = Brushes.Transparent;
            Brush inactiveFg = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;

            SmartDarkModeButton.Background = isDark ? activeBg : inactiveBg;
            SmartDarkModeButton.Foreground = isDark ? activeFg : inactiveFg;

            LightModeButton.Background = !isDark ? activeBg : inactiveBg;
            LightModeButton.Foreground = !isDark ? activeFg : inactiveFg;

            SelectedAccentNameText.Text = loc[activeAccent.NameKey];

            Brush activeRingBrush = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White;
            Brush inactiveRingBrush = TryFindResource("BorderBrush") as Brush ?? Brushes.Transparent;

            foreach (AccentDefinition acc in ThemeService.AllAccents)
            {
                if (_accentSwatchButtons.TryGetValue(acc.Id, out Button? btn))
                {
                    btn.ToolTip = loc[acc.NameKey];
                }

                if (_accentSwatchRings.TryGetValue(acc.Id, out Border? ring))
                {
                    bool selected = string.Equals(acc.Id, activeAccent.Id, StringComparison.OrdinalIgnoreCase);
                    ring.BorderBrush = selected ? activeRingBrush : inactiveRingBrush;
                    ring.BorderThickness = selected ? new Thickness(2.2) : new Thickness(1);
                }
            }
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
                AdminBadgeBorder.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
                AdminBadgeBorder.SetResourceReference(Border.BorderBrushProperty, "AccentBorderBrush");
                AdminBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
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
            Brush activeBg = TryFindResource("AccentBrush") as Brush ?? Brushes.DodgerBlue;
            Brush activeFg = TryFindResource("AccentFgBrush") as Brush ?? Brushes.White;
            Brush inactiveBg = Brushes.Transparent;
            Brush inactiveFg = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;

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
            SyncHeaderAdvisor(metrics);
        }

        internal void SyncHeaderAdvisor(SystemMetricsSnapshot? snapshotOverride = null)
        {
            SystemMetricsSnapshot metrics = snapshotOverride ?? _monitorService.LatestSnapshot;
            bool isBusy = _memoryCleaner.IsCleaning || _diskCleaner.IsBusy || _isDiskWorking;
            HeaderAdvisor.UpdateLiveContext(
                metrics.RamUsagePercent,
                metrics.CpuUsagePercent,
                _latestReclaimableDiskBytes,
                isBusy);
        }

        private void OnAdvisorRecommendationUpdated(object? sender, MascotAdvisorRecommendation rec)
        {
            ApplyAdvisorPillVisuals(rec);
        }

        private void ApplyAdvisorPillVisuals(MascotAdvisorRecommendation rec)
        {
            AdvisorStatusPillButton.ApplyTemplate();

            if (AdvisorStatusPillButton.Template?.FindName("PillText", AdvisorStatusPillButton) is TextBlock txt)
            {
                txt.Text = rec.MessageText;
            }

            SolidColorBrush accentBrush = new SolidColorBrush(rec.AccentColor);
            accentBrush.Freeze();

            SolidColorBrush ringBrush = new SolidColorBrush(Color.FromArgb(0x88, rec.AccentColor.R, rec.AccentColor.G, rec.AccentColor.B));
            ringBrush.Freeze();

            if (AdvisorStatusPillButton.Template?.FindName("PillDot", AdvisorStatusPillButton) is Ellipse dot)
            {
                dot.Fill = accentBrush;
            }

            bool actionable = rec.Action != AdvisorAction.None;
            AdvisorStatusPillButton.Tag = actionable ? "Actionable" : "Passive";
            AdvisorStatusPillButton.Cursor = actionable ? Cursors.Hand : Cursors.Arrow;
            AdvisorStatusPillButton.ToolTip = actionable ? LocalizationService.Instance["AdvisorActionTip"] : null;

            if (AdvisorStatusPillButton.Template?.FindName("PillActionGlyph", AdvisorStatusPillButton) is TextBlock glyph)
            {
                glyph.Visibility = actionable ? Visibility.Visible : Visibility.Collapsed;
            }

            if (AdvisorStatusPillButton.Template?.FindName("PillBorder", AdvisorStatusPillButton) is Border pillBorder)
            {
                if (actionable)
                {
                    pillBorder.BorderBrush = ringBrush;
                }
                else
                {
                    pillBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                }
            }
        }

        private async void OnAdvisorStatusPillClick(object sender, RoutedEventArgs e)
        {
            switch (HeaderAdvisor.CurrentAction)
            {
                case AdvisorAction.CleanRam:
                    await TriggerRamCleanFromUiAsync();
                    break;
                case AdvisorAction.OpenDiskTab:
                    MainTabs.SelectedItem = DiskCleanupTab;
                    await RunDiskScanFromUiAsync();
                    break;
            }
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

            List<string> ordered = names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            RunningProcessPicker.ItemsSource = ordered;
            if (ordered.Count > 0 && RunningProcessPicker.SelectedIndex < 0)
            {
                RunningProcessPicker.SelectedIndex = 0;
            }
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
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                return;
            }

            Dispatcher.BeginInvoke(() =>
            {
                UpdateLanguageSwitcherVisuals();
                UpdateAdminBadge();
                UpdateAppearanceVisuals();
                UpdateMonthlyScheduleTexts();
                RefreshUpdateStatusVisuals();
                SyncHeaderAdvisor();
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
                SyncHeaderAdvisor();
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
                HeaderAdvisor.TriggerCleanedConfirmation(result.FreedBytes);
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
                _latestReclaimableDiskBytes = Math.Max(0L, _latestReclaimableDiskBytes - result.FreedBytes);
                HeaderAdvisor.SetReclaimableDiskBytes(_latestReclaimableDiskBytes);
                HeaderAdvisor.TriggerCleanedConfirmation(result.FreedBytes);
                UpdateMonthlyScheduleTexts();
                FooterStatusText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    LocalizationService.Instance["MsgDiskCleaned"],
                    FormatHelper.FormatBytes(result.FreedBytes),
                    result.DeletedFiles);
            });
        }

        private void OnThemeChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ThemeService.ApplyWindowDwmAttributes(this, _themeService.IsDark);
                UpdateLanguageSwitcherVisuals();
                UpdateAppearanceVisuals();
                SyncHeaderAdvisor();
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
            _isDiskWorking = true;
            SyncHeaderAdvisor();
            ScanDiskButton.IsEnabled = false;
            ScanDiskButton.Content = LocalizationService.Instance["BtnScanning"];
            try
            {
                DiskScanResult scan = await _diskCleaner.ScanAsync(DeepDiskCleaner.AllMonthlyCategories).ConfigureAwait(true);
                _latestReclaimableDiskBytes = scan.TotalReclaimableBytes;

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
                _isDiskWorking = false;
                SyncHeaderAdvisor();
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

            _isDiskWorking = true;
            SyncHeaderAdvisor();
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
                    HeaderAdvisor.TriggerCleanedConfirmation(res.FreedBytes);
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
                _isDiskWorking = false;
                SyncHeaderAdvisor();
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

        private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
        {
            await RunUpdateCheckFromUiAsync();
        }

        internal async Task<UpdateCheckResult> RunUpdateCheckFromUiAsync(Version? currentVersionOverride = null)
        {
            if (_isCheckingUpdates)
            {
                return _lastUpdateCheckResult ?? new UpdateCheckResult(
                    UpdateCheckStatus.Error,
                    UpdateCheckService.FormatSemanticVersion(UpdateCheckService.GetCurrentAppVersion()),
                    UpdateCheckService.FormatSemanticVersion(UpdateCheckService.GetCurrentAppVersion()),
                    UpdateCheckService.FallbackReleasesPageUrl);
            }

            _isCheckingUpdates = true;
            CheckUpdatesButton.IsEnabled = false;
            DownloadUpdateButton.Visibility = Visibility.Collapsed;
            UpdateStatusText.Text = LocalizationService.Instance["UpdateChecking"];
            UpdateStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

            try
            {
                UpdateCheckResult res = await _updateCheckService
                    .CheckForUpdatesAsync(currentVersionOverride)
                    .ConfigureAwait(true);

                _lastUpdateCheckResult = res;
                _isCheckingUpdates = false;
                RefreshUpdateStatusVisuals();
                return res;
            }
            finally
            {
                _isCheckingUpdates = false;
                CheckUpdatesButton.IsEnabled = true;
            }
        }

        private void RefreshUpdateStatusVisuals()
        {
            if (_isCheckingUpdates)
            {
                UpdateStatusText.Text = LocalizationService.Instance["UpdateChecking"];
                DownloadUpdateButton.Visibility = Visibility.Collapsed;
                return;
            }

            if (_lastUpdateCheckResult == null)
            {
                UpdateStatusText.Text = string.Empty;
                DownloadUpdateButton.Visibility = Visibility.Collapsed;
                return;
            }

            LocalizationService loc = LocalizationService.Instance;
            switch (_lastUpdateCheckResult.Status)
            {
                case UpdateCheckStatus.UpToDate:
                    UpdateStatusText.Text = string.Format(
                        CultureInfo.InvariantCulture,
                        loc["UpdateLatest"],
                        _lastUpdateCheckResult.CurrentVersionText);
                    UpdateStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
                    DownloadUpdateButton.Visibility = Visibility.Collapsed;
                    break;

                case UpdateCheckStatus.UpdateAvailable:
                    UpdateStatusText.Text = string.Format(
                        CultureInfo.InvariantCulture,
                        loc["UpdateAvailable"],
                        _lastUpdateCheckResult.LatestVersionText);
                    UpdateStatusText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                    DownloadUpdateButton.Tag = _lastUpdateCheckResult.ReleaseUrl;
                    DownloadUpdateButton.ToolTip = _lastUpdateCheckResult.ReleaseUrl;
                    DownloadUpdateButton.Visibility = Visibility.Visible;
                    break;

                default:
                    UpdateStatusText.Text = loc["UpdateError"];
                    UpdateStatusText.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
                    DownloadUpdateButton.Visibility = Visibility.Collapsed;
                    break;
            }
        }

        private void OnOpenLogsClick(object sender, RoutedEventArgs e)
        {
            _ = CrashLogger.TryOpenLogsFolder();
        }

        internal void ApplyShowcaseSampleState(
            SystemMetricsSnapshot sampleMetrics,
            bool forceAdminVerified = true,
            UpdateCheckResult? sampleUpdateState = null)
        {
            List<string> sampleProcs = new List<string> { "chrome", "code", "discord", "obs64", "spotify" };
            RunningProcessPicker.ItemsSource = sampleProcs;
            RunningProcessPicker.SelectedIndex = 0;

            if (forceAdminVerified)
            {
                AdminBadgeText.Text = LocalizationService.Instance["AdminVerified"];
                AdminBadgeBorder.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
                AdminBadgeBorder.SetResourceReference(Border.BorderBrushProperty, "AccentBorderBrush");
                AdminBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            }

            if (sampleUpdateState != null)
            {
                _lastUpdateCheckResult = sampleUpdateState;
                RefreshUpdateStatusVisuals();
            }

            ApplyMetrics(sampleMetrics);
        }

        private void OnExternalLinkButtonClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string url } && IsAllowedExternalUrl(url))
            {
                TryOpenExternalUrl(url);
            }
        }

        internal static bool IsAllowedExternalUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            return Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed) &&
                   string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool TryOpenExternalUrl(string url)
        {
            if (!IsAllowedExternalUrl(url))
            {
                return false;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            HeaderAdvisor.RecommendationUpdated -= OnAdvisorRecommendationUpdated;
            HeaderAdvisor.Cleanup();
            _updateCheckService.Dispose();
            _monitorService.MetricsUpdated -= OnMetricsUpdated;
            _monitorService.RamCleanCompleted -= OnRamCleanCompleted;
            _monitorService.DiskCleanCompleted -= OnDiskCleanCompleted;
            _memoryCleaner.CleaningStateChanged -= OnCleaningStateChanged;
            _themeService.ThemeChanged -= OnThemeChanged;
            LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
        }
    }
}
