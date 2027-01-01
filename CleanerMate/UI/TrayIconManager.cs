using System;
using System.Globalization;
using CleanerMate.Services;
using Microsoft.Win32;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace CleanerMate.UI
{
    /// <summary>
    /// Drives the notification-area animated running Cleaner Mate character using the pre-rendered
    /// TrayIconFrameCache (0 GDI allocations per tick):
    /// - Healthy (RAM &lt; 65% &amp; CPU &lt; 65%): Fast, energetic running stride (~120ms/frame)
    /// - Moderate Load (65%–79%): Slower tired jogging loop (~240ms/frame)
    /// - Heavy Load (&gt;= 80%): Very slow exhausted shuffling loop (~440ms/frame)
    /// </summary>
    public sealed class TrayIconManager : IDisposable
    {
        public const int HealthyRunIntervalMs = 120;
        public const int ActiveCleaningSprintIntervalMs = 95;
        public const int ModerateJogIntervalMs = 240;
        public const int HeavyShuffleIntervalMs = 440;

        private readonly TrayIconFrameCache _frameCache;
        private readonly WinForms.NotifyIcon _notifyIcon;
        private readonly WinForms.ContextMenuStrip _menu;
        private readonly WinForms.ToolStripMenuItem _cleanRamItem;
        private readonly WinForms.ToolStripMenuItem _cleanDiskItem;
        private readonly WinForms.ToolStripMenuItem _capsuleToggleItem;
        private readonly WinForms.ToolStripMenuItem _settingsItem;
        private readonly WinForms.ToolStripMenuItem _pauseItem;
        private readonly WinForms.ToolStripMenuItem _exitItem;
        private readonly WinForms.Timer _animTimer;

        private TrayPerfState _currentState = TrayPerfState.Healthy;
        private bool _isCleaning;
        private int _frameIndex;
        private TimeSpan? _remainingPause;
        private bool _disposed;

        public event EventHandler? CleanRamRequested;
        public event EventHandler? CleanDiskRequested;
        public event EventHandler? ToggleCapsuleRequested;
        public event EventHandler? OpenSettingsRequested;
        public event EventHandler? TogglePauseRequested;
        public event EventHandler? ExitRequested;

        public TrayIconManager()
        {
            _frameCache = new TrayIconFrameCache();

            _menu = new WinForms.ContextMenuStrip
            {
                ShowImageMargin = true,
                Renderer = new FluentMenuRenderer(isDark: true)
            };

            _cleanRamItem = new WinForms.ToolStripMenuItem();
            _cleanRamItem.Click += (_, _) => CleanRamRequested?.Invoke(this, EventArgs.Empty);

            _cleanDiskItem = new WinForms.ToolStripMenuItem();
            _cleanDiskItem.Click += (_, _) => CleanDiskRequested?.Invoke(this, EventArgs.Empty);

            _capsuleToggleItem = new WinForms.ToolStripMenuItem { CheckOnClick = false };
            _capsuleToggleItem.Click += (_, _) => ToggleCapsuleRequested?.Invoke(this, EventArgs.Empty);

            _settingsItem = new WinForms.ToolStripMenuItem();
            _settingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

            _pauseItem = new WinForms.ToolStripMenuItem { CheckOnClick = false };
            _pauseItem.Click += (_, _) => TogglePauseRequested?.Invoke(this, EventArgs.Empty);

            _exitItem = new WinForms.ToolStripMenuItem();
            _exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

            _menu.Items.Add(_cleanRamItem);
            _menu.Items.Add(_cleanDiskItem);
            _menu.Items.Add(new WinForms.ToolStripSeparator());
            _menu.Items.Add(_capsuleToggleItem);
            _menu.Items.Add(_settingsItem);
            _menu.Items.Add(_pauseItem);
            _menu.Items.Add(new WinForms.ToolStripSeparator());
            _menu.Items.Add(_exitItem);

            RefreshLocalizedLabels();
            LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
            SystemEvents.UserPreferenceChanged += OnSystemUserPreferenceChanged;

            _notifyIcon = new WinForms.NotifyIcon
            {
                ContextMenuStrip = _menu,
                Icon = _frameCache.GetFrame(TrayPerfState.Healthy, 0),
                Text = "Cleaner Mate",
                Visible = true
            };
            _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

            _animTimer = new WinForms.Timer { Interval = HealthyRunIntervalMs };
            _animTimer.Tick += OnAnimTick;
            _animTimer.Start();
        }

        public static TrayPerfState ComputeTrayState(uint ramPercent, double cpuPercent)
        {
            if (ramPercent >= 80U || cpuPercent >= 80.0)
            {
                return TrayPerfState.Heavy;
            }

            if (ramPercent >= 65U || cpuPercent >= 65.0)
            {
                return TrayPerfState.Moderate;
            }

            return TrayPerfState.Healthy;
        }

        public static int GetFrameIntervalMs(TrayPerfState state, bool isCleaning)
        {
            if (isCleaning)
            {
                return ActiveCleaningSprintIntervalMs;
            }

            return state switch
            {
                TrayPerfState.Heavy => HeavyShuffleIntervalMs,
                TrayPerfState.Moderate => ModerateJogIntervalMs,
                _ => HealthyRunIntervalMs
            };
        }

        public void ApplyTheme(bool isDark)
        {
            if (_disposed)
            {
                return;
            }

            _menu.Renderer = new FluentMenuRenderer(isDark);
            _menu.BackColor = isDark ? Drawing.Color.FromArgb(28, 32, 41) : Drawing.Color.FromArgb(250, 251, 253);
            _menu.ForeColor = isDark ? Drawing.Color.FromArgb(243, 246, 250) : Drawing.Color.FromArgb(15, 23, 42);
            foreach (WinForms.ToolStripItem item in _menu.Items)
            {
                item.ForeColor = _menu.ForeColor;
            }
        }

        public void UpdateMetrics(SystemMetricsSnapshot metrics, bool capsuleVisible, TimeSpan? remainingPause)
        {
            if (_disposed)
            {
                return;
            }

            _currentState = ComputeTrayState(metrics.RamUsagePercent, metrics.CpuUsagePercent);
            _remainingPause = remainingPause;
            _capsuleToggleItem.Checked = capsuleVisible;

            UpdateAnimationSpeed();
            UpdatePauseLabel();

            LocalizationService loc = LocalizationService.Instance;
            string statusWord = _currentState switch
            {
                TrayPerfState.Heavy => loc["StatusHigh"],
                TrayPerfState.Moderate => loc["StatusRising"],
                _ => loc["StatusSafe"]
            };

            string tip = string.Format(
                CultureInfo.InvariantCulture,
                "Cleaner Mate · RAM {0}% · CPU {1:F0}% · {2}",
                metrics.RamUsagePercent,
                metrics.CpuUsagePercent,
                statusWord);

            if (tip.Length > 63)
            {
                tip = tip.Substring(0, 63);
            }

            _notifyIcon.Text = tip;
        }

        public void SetCleaningState(bool isCleaning)
        {
            if (_disposed)
            {
                return;
            }

            _isCleaning = isCleaning;
            UpdateAnimationSpeed();
        }

        private void UpdateAnimationSpeed()
        {
            int targetInterval = GetFrameIntervalMs(_currentState, _isCleaning);
            if (_animTimer.Interval != targetInterval)
            {
                _animTimer.Interval = targetInterval;
            }
        }

        private void OnAnimTick(object? sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _frameIndex = (_frameIndex + 1) % TrayIconFrameCache.FramesPerState;
            TrayPerfState displayState = _isCleaning ? TrayPerfState.Healthy : _currentState;
            _notifyIcon.Icon = _frameCache.GetFrame(displayState, _frameIndex);
        }

        private void OnLanguageChanged(object? sender, EventArgs e)
        {
            if (!_disposed)
            {
                RefreshLocalizedLabels();
            }
        }

        private void OnSystemUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
            {
                bool darkTaskbar = TrayIconFrameCache.IsWindowsTaskbarDark();
                if (_frameCache.RebuildForTaskbarTheme(darkTaskbar))
                {
                    TrayPerfState displayState = _isCleaning ? TrayPerfState.Healthy : _currentState;
                    _notifyIcon.Icon = _frameCache.GetFrame(displayState, _frameIndex);
                }
            }
        }

        private void RefreshLocalizedLabels()
        {
            LocalizationService loc = LocalizationService.Instance;
            _menu.RightToLeft = loc.IsArabic ? WinForms.RightToLeft.Yes : WinForms.RightToLeft.No;
            _cleanRamItem.Text = loc["MenuCleanRam"];
            _cleanDiskItem.Text = loc["MenuCleanDisk"];
            _capsuleToggleItem.Text = loc["MenuToggleCapsule"];
            _settingsItem.Text = loc["MenuOpenSettings"];
            _exitItem.Text = loc["MenuExit"];
            UpdatePauseLabel();
        }

        private void UpdatePauseLabel()
        {
            LocalizationService loc = LocalizationService.Instance;
            if (_remainingPause.HasValue && _remainingPause.Value > TimeSpan.Zero)
            {
                int mins = Math.Max(1, (int)Math.Ceiling(_remainingPause.Value.TotalMinutes));
                _pauseItem.Checked = true;
                _pauseItem.Text = string.Format(CultureInfo.InvariantCulture, "{0} ({1} min)", loc["MenuPause1Hr"], mins);
            }
            else
            {
                _pauseItem.Checked = false;
                _pauseItem.Text = loc["MenuPause1Hr"];
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
            SystemEvents.UserPreferenceChanged -= OnSystemUserPreferenceChanged;

            _animTimer.Stop();
            _animTimer.Tick -= OnAnimTick;
            _animTimer.Dispose();

            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
            _frameCache.Dispose();
        }

        private sealed class FluentMenuRenderer : WinForms.ToolStripProfessionalRenderer
        {
            public FluentMenuRenderer(bool isDark)
                : base(new FluentMenuColorTable(isDark))
            {
                RoundedEdges = true;
            }
        }

        private sealed class FluentMenuColorTable : WinForms.ProfessionalColorTable
        {
            private readonly bool _isDark;

            public FluentMenuColorTable(bool isDark)
            {
                _isDark = isDark;
            }

            public override Drawing.Color ToolStripDropDownBackground =>
                _isDark ? Drawing.Color.FromArgb(28, 32, 41) : Drawing.Color.FromArgb(250, 251, 253);

            public override Drawing.Color MenuBorder =>
                _isDark ? Drawing.Color.FromArgb(45, 53, 69) : Drawing.Color.FromArgb(226, 232, 240);

            public override Drawing.Color MenuItemBorder =>
                _isDark ? Drawing.Color.FromArgb(59, 130, 246) : Drawing.Color.FromArgb(37, 99, 235);

            public override Drawing.Color MenuItemSelected =>
                _isDark ? Drawing.Color.FromArgb(38, 44, 56) : Drawing.Color.FromArgb(237, 242, 247);

            public override Drawing.Color ImageMarginGradientBegin => ToolStripDropDownBackground;
            public override Drawing.Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
            public override Drawing.Color ImageMarginGradientEnd => ToolStripDropDownBackground;

            public override Drawing.Color SeparatorDark =>
                _isDark ? Drawing.Color.FromArgb(45, 53, 69) : Drawing.Color.FromArgb(226, 232, 240);

            public override Drawing.Color SeparatorLight => ToolStripDropDownBackground;

            public override Drawing.Color CheckBackground =>
                _isDark ? Drawing.Color.FromArgb(59, 130, 246) : Drawing.Color.FromArgb(37, 99, 235);

            public override Drawing.Color CheckSelectedBackground => CheckBackground;
        }
    }
}
