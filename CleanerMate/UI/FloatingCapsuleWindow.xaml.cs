using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CleanerMate.Core;
using CleanerMate.Services;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace CleanerMate.UI
{
    /// <summary>
    /// Ultra-compact (106x30 px) frosted desktop capsule displaying a high-contrast pulsing
    /// severity dot, live RAM percentage in Western digits, and a 1-click clean button.
    /// Supports all 10 curated themes synced with or independent from SettingsWindow.
    /// </summary>
    public partial class FloatingCapsuleWindow : Window
    {
        private readonly SettingsService _settingsService;
        private readonly DispatcherTimer _flashTimer;
        private readonly NativeMethods.WinEventDelegate _foregroundProc;

        private IntPtr _hwnd;
        private HwndSource? _hwndSource;
        private IntPtr _foregroundHook;
        private uint _taskbarCreatedMsg;
        private bool _desktopOnly = true;
        private bool _isFlashingFreed;
        private uint _lastRamPercent;
        private RamSeverityBand _currentBand = (RamSeverityBand)(-1);

        public event EventHandler? CleanRamRequested;
        public event EventHandler? CleanDiskRequested;
        public event EventHandler? OpenSettingsRequested;
        public event EventHandler? HideRequested;
        public event EventHandler? ExitRequested;

        public FloatingCapsuleWindow(SettingsService settingsService)
        {
            _settingsService = settingsService;
            _foregroundProc = OnForegroundWindowChanged;
            InitializeComponent();

            _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2400) };
            _flashTimer.Tick += (_, _) =>
            {
                _flashTimer.Stop();
                _isFlashingFreed = false;
                PercentReadout.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "CapsuleTextBrush");
                PercentReadout.Text = FormatHelper.FormatPercent(_lastRamPercent);
            };

            SourceInitialized += OnSourceInitialized;
            Closed += OnCapsuleClosed;
            LocalizationService.Instance.LanguageChanged += OnLanguageChanged;

            QuickContextMenu.FlowDirection = LocalizationService.Instance.CurrentFlowDirection;
            ApplySettings(_settingsService.Current);
            RestoreSavedPosition();
            ApplySeverityVisuals(RamSeverityBand.SafeGreen, isCleaning: false);
        }

        public void ApplySettings(AppSettings settings)
        {
            _desktopOnly = settings.CapsuleDesktopOnly;
            Topmost = false;
            ApplyDesktopPinningState();
        }

        public void UpdateMetrics(SystemMetricsSnapshot metrics)
        {
            _lastRamPercent = metrics.RamUsagePercent;
            if (!_isFlashingFreed)
            {
                PercentReadout.Text = FormatHelper.FormatPercent(metrics.RamUsagePercent);
            }

            if (metrics.SeverityBand != _currentBand)
            {
                ApplySeverityVisuals(metrics.SeverityBand, isCleaning: false);
            }

            CapsuleBorder.ToolTip = string.Format(
                CultureInfo.InvariantCulture,
                "RAM: {0:F1} / {1:F1} GB ({2}%) · CPU: {3:F0}%",
                metrics.UsedRamGb,
                metrics.TotalRamGb,
                metrics.RamUsagePercent,
                metrics.CpuUsagePercent);
        }

        public void SetCleaningState(bool isCleaning)
        {
            QuickCleanButton.IsEnabled = !isCleaning;
            ApplySeverityVisuals(_currentBand < 0 ? RamSeverityBand.SafeGreen : _currentBand, isCleaning);
        }

        public void ShowFreedFlash(MemoryCleanResult result)
        {
            if (result.WasAlreadyRunning)
            {
                return;
            }

            _isFlashingFreed = true;
            PercentReadout.Text = FormatHelper.FormatCompactFreed(result.FreedBytes);
            PercentReadout.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SuccessBrush");
            _flashTimer.Stop();
            _flashTimer.Start();
        }

        private void ApplySeverityVisuals(RamSeverityBand band, bool isCleaning)
        {
            _currentBand = band;
            Color baseColor = ThemeService.GetBandColor(band);

            SolidColorBrush dotBrush = new SolidColorBrush(baseColor);
            dotBrush.Freeze();
            StatusDot.Fill = dotBrush;

            SolidColorBrush haloBrush = new SolidColorBrush(Color.FromArgb(0x66, baseColor.R, baseColor.G, baseColor.B));
            haloBrush.Freeze();
            DotHalo.Fill = haloBrush;

            int halfPeriodMs = isCleaning || band == RamSeverityBand.HighRed
                ? 260
                : (band == RamSeverityBand.RisingAmber ? 520 : 950);

            DoubleAnimation pulseAnim = new DoubleAnimation
            {
                From = 0.25,
                To = 0.96,
                Duration = TimeSpan.FromMilliseconds(halfPeriodMs),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            DotHalo.BeginAnimation(OpacityProperty, pulseAnim);
        }

        private void OnLanguageChanged(object? sender, EventArgs e)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                return;
            }

            Dispatcher.BeginInvoke(() => QuickContextMenu.FlowDirection = LocalizationService.Instance.CurrentFlowDirection);
        }

        private void RestoreSavedPosition()
        {
            AppSettings settings = _settingsService.Current;
            Rect primaryWork = SystemParameters.WorkArea;

            double left = primaryWork.Right - Width - 16;
            double top = primaryWork.Bottom - Height - 16;

            if (settings.CapsuleLeft.HasValue && settings.CapsuleTop.HasValue)
            {
                left = settings.CapsuleLeft.Value;
                top = settings.CapsuleTop.Value;
            }

            Left = left;
            Top = top;
            ClampToActiveMonitorWorkArea();
        }

        public void ClampToActiveMonitorWorkArea()
        {
            try
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(this);
                double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

                Drawing.Rectangle pxRect = new Drawing.Rectangle(
                    (int)Math.Round(Left * scaleX),
                    (int)Math.Round(Top * scaleY),
                    Math.Max(1, (int)Math.Round(Width * scaleX)),
                    Math.Max(1, (int)Math.Round(Height * scaleY)));

                WinForms.Screen screen = WinForms.Screen.FromRectangle(pxRect);
                Drawing.Rectangle wa = screen.WorkingArea;

                double minLeft = wa.Left / scaleX;
                double minTop = wa.Top / scaleY;
                double maxLeft = (wa.Right / scaleX) - Width;
                double maxTop = (wa.Bottom / scaleY) - Height;

                Left = Math.Clamp(Left, minLeft, Math.Max(minLeft, maxLeft));
                Top = Math.Clamp(Top, minTop, Math.Max(minTop, maxTop));
            }
            catch
            {
                Rect fallback = SystemParameters.WorkArea;
                Left = Math.Clamp(Left, fallback.Left, Math.Max(fallback.Left, fallback.Right - Width));
                Top = Math.Clamp(Top, fallback.Top, Math.Max(fallback.Top, fallback.Bottom - Height));
            }
        }

        private void OnWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed)
            {
                return;
            }

            try
            {
                DragMove();
                ClampToActiveMonitorWorkArea();
                SendToDesktopBottom();

                double savedLeft = Left;
                double savedTop = Top;
                _settingsService.Update(s =>
                {
                    s.CapsuleLeft = savedLeft;
                    s.CapsuleTop = savedTop;
                }, notify: false);
            }
            catch
            {
                // Ignore rapid mouse-release race during DragMove.
            }
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd == IntPtr.Zero)
            {
                return;
            }

            _taskbarCreatedMsg = NativeMethods.RegisterWindowMessage("TaskbarCreated");
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            _hwndSource?.AddHook(WndProc);

            long exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

            _foregroundHook = NativeMethods.SetWinEventHook(
                NativeMethods.EVENT_SYSTEM_FOREGROUND,
                NativeMethods.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero,
                _foregroundProc,
                0,
                0,
                NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);

            ClampToActiveMonitorWorkArea();
            ApplyDesktopPinningState();
        }

        private void ApplyDesktopPinningState()
        {
            Topmost = false;
            if (_hwnd == IntPtr.Zero)
            {
                return;
            }

            if (_desktopOnly)
            {
                IntPtr desktopHost = NativeMethods.FindDesktopHostWindow();
                if (desktopHost != IntPtr.Zero)
                {
                    NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_HWNDPARENT, desktopHost);
                }

                SendToDesktopBottom();
            }
            else
            {
                NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_HWNDPARENT, IntPtr.Zero);
                NativeMethods.SetWindowPos(
                    _hwnd,
                    NativeMethods.HWND_NOTOPMOST,
                    0,
                    0,
                    0,
                    0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private void SendToDesktopBottom()
        {
            if (!_desktopOnly || _hwnd == IntPtr.Zero)
            {
                return;
            }

            NativeMethods.SetWindowPos(
                _hwnd,
                NativeMethods.HWND_BOTTOM,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_NOMOVE |
                NativeMethods.SWP_NOSIZE |
                NativeMethods.SWP_NOACTIVATE |
                NativeMethods.SWP_NOSENDCHANGING);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_taskbarCreatedMsg != 0 && unchecked((uint)msg) == _taskbarCreatedMsg && _desktopOnly)
            {
                ApplyDesktopPinningState();
            }
            else if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _desktopOnly && lParam != IntPtr.Zero)
            {
                NativeMethods.WINDOWPOS pos = Marshal.PtrToStructure<NativeMethods.WINDOWPOS>(lParam);
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0 && pos.hwndInsertAfter != NativeMethods.HWND_BOTTOM)
                {
                    pos.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                    Marshal.StructureToPtr(pos, lParam, fDeleteOld: false);
                }
            }

            return IntPtr.Zero;
        }

        private void OnForegroundWindowChanged(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (!_desktopOnly || _hwnd == IntPtr.Zero || hwnd == IntPtr.Zero || hwnd == _hwnd)
            {
                return;
            }

            if (!NativeMethods.IsShellDesktopOrTrayWindow(hwnd))
            {
                SendToDesktopBottom();
            }
        }

        public void Cleanup()
        {
            LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
            _flashTimer.Stop();
            DotHalo.BeginAnimation(OpacityProperty, null);

            if (_foregroundHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_foregroundHook);
                _foregroundHook = IntPtr.Zero;
            }

            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
        }

        private void OnCapsuleClosed(object? sender, EventArgs e)
        {
            Cleanup();
        }

        private void OnCleanRamClick(object sender, RoutedEventArgs e) =>
            CleanRamRequested?.Invoke(this, EventArgs.Empty);

        private void OnCleanDiskClick(object sender, RoutedEventArgs e) =>
            CleanDiskRequested?.Invoke(this, EventArgs.Empty);

        private void OnOpenSettingsClick(object sender, RoutedEventArgs e) =>
            OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

        private void OnHideCapsuleClick(object sender, RoutedEventArgs e) =>
            HideRequested?.Invoke(this, EventArgs.Empty);

        private void OnExitClick(object sender, RoutedEventArgs e) =>
            ExitRequested?.Invoke(this, EventArgs.Empty);
    }
}
