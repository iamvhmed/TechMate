using System;
using System.Globalization;
using ClearCore.Services;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace ClearCore.UI
{
    /// <summary>
    /// Drives the notification-area pulsing status orb using the pre-rendered TrayIconFrameCache.
    /// Pulse speed scales with real memory pressure:
    /// Green = slow calm pulse (220ms), Amber = medium pulse (120ms), Red = fast urgent pulse (65ms).
    /// </summary>
    public sealed class TrayIconManager : IDisposable
    {
        public const int SafeGreenIntervalMs = 220;
        public const int RisingAmberIntervalMs = 120;
        public const int HighRedIntervalMs = 65;

        private readonly TrayIconFrameCache _frameCache;
        private readonly WinForms.NotifyIcon _notifyIcon;
        private readonly WinForms.ContextMenuStrip _menu;
        private readonly WinForms.ToolStripMenuItem _cleanRamItem;
        private readonly WinForms.ToolStripMenuItem _cleanDiskItem;
        private readonly WinForms.ToolStripMenuItem _capsuleToggleItem;
        private readonly WinForms.ToolStripMenuItem _settingsItem;
        private readonly WinForms.ToolStripMenuItem _pauseItem;
        private readonly WinForms.ToolStripMenuItem _exitItem;
        private readonly WinForms.Timer _pulseTimer;

        private RamSeverityBand _currentBand = RamSeverityBand.SafeGreen;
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

            _notifyIcon = new WinForms.NotifyIcon
            {
                ContextMenuStrip = _menu,
                Icon = _frameCache.GetFrame(RamSeverityBand.SafeGreen, 0),
                Text = "ClearCore",
                Visible = true
            };
            _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

            _pulseTimer = new WinForms.Timer { Interval = SafeGreenIntervalMs };
            _pulseTimer.Tick += OnPulseTick;
            _pulseTimer.Start();
        }

        public static int GetPulseIntervalForBand(RamSeverityBand band, bool isCleaning)
        {
            if (isCleaning || band == RamSeverityBand.HighRed)
            {
                return HighRedIntervalMs;
            }

            if (band == RamSeverityBand.RisingAmber)
            {
                return RisingAmberIntervalMs;
            }

            return SafeGreenIntervalMs;
        }

        public void ApplyTheme(bool isDark)
        {
            if (_disposed)
            {
                return;
            }

            _menu.Renderer = new FluentMenuRenderer(isDark);
            _menu.BackColor = isDark ? Drawing.Color.FromArgb(26, 31, 42) : Drawing.Color.FromArgb(250, 251, 253);
            _menu.ForeColor = isDark ? Drawing.Color.FromArgb(243, 245, 248) : Drawing.Color.FromArgb(15, 23, 42);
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

            _currentBand = metrics.SeverityBand;
            _remainingPause = remainingPause;
            _capsuleToggleItem.Checked = capsuleVisible;

            UpdatePulseSpeed();
            UpdatePauseLabel();

            LocalizationService loc = LocalizationService.Instance;
            string statusWord = _currentBand switch
            {
                RamSeverityBand.HighRed => loc["StatusHigh"],
                RamSeverityBand.RisingAmber => loc["StatusRising"],
                _ => loc["StatusSafe"]
            };

            string tip = string.Format(
                CultureInfo.InvariantCulture,
                "ClearCore · RAM {0}% ({1:F1}/{2:F1} GB) · {3}",
                metrics.RamUsagePercent,
                metrics.UsedRamGb,
                metrics.TotalRamGb,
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
            UpdatePulseSpeed();
        }

        private void UpdatePulseSpeed()
        {
            int targetInterval = GetPulseIntervalForBand(_currentBand, _isCleaning);
            if (_pulseTimer.Interval != targetInterval)
            {
                _pulseTimer.Interval = targetInterval;
            }
        }

        private void OnPulseTick(object? sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _frameIndex = (_frameIndex + 1) % TrayIconFrameCache.FramesPerBand;
            _notifyIcon.Icon = _frameCache.GetFrame(_currentBand, _frameIndex);
        }

        private void OnLanguageChanged(object? sender, EventArgs e)
        {
            if (!_disposed)
            {
                RefreshLocalizedLabels();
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

            _pulseTimer.Stop();
            _pulseTimer.Tick -= OnPulseTick;
            _pulseTimer.Dispose();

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
                _isDark ? Drawing.Color.FromArgb(26, 31, 42) : Drawing.Color.FromArgb(250, 251, 253);

            public override Drawing.Color MenuBorder =>
                _isDark ? Drawing.Color.FromArgb(58, 66, 84) : Drawing.Color.FromArgb(215, 222, 232);

            public override Drawing.Color MenuItemBorder =>
                _isDark ? Drawing.Color.FromArgb(16, 185, 129) : Drawing.Color.FromArgb(13, 148, 136);

            public override Drawing.Color MenuItemSelected =>
                _isDark ? Drawing.Color.FromArgb(40, 48, 64) : Drawing.Color.FromArgb(226, 242, 236);

            public override Drawing.Color ImageMarginGradientBegin => ToolStripDropDownBackground;
            public override Drawing.Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
            public override Drawing.Color ImageMarginGradientEnd => ToolStripDropDownBackground;

            public override Drawing.Color SeparatorDark =>
                _isDark ? Drawing.Color.FromArgb(52, 60, 76) : Drawing.Color.FromArgb(220, 225, 235);

            public override Drawing.Color SeparatorLight => ToolStripDropDownBackground;

            public override Drawing.Color CheckBackground =>
                _isDark ? Drawing.Color.FromArgb(16, 185, 129) : Drawing.Color.FromArgb(13, 148, 136);

            public override Drawing.Color CheckSelectedBackground => CheckBackground;
        }
    }
}
