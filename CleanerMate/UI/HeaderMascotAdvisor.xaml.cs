using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using CleanerMate.Services;

namespace CleanerMate.UI
{
    public partial class HeaderMascotAdvisor : UserControl
    {
        private readonly DispatcherTimer _cleanedConfirmTimer;

        private uint _lastRamPercent;
        private double _lastCpuPercent;
        private long _reclaimableDiskBytes;
        private bool _isBusy;
        private bool _justCleanedActive;
        private long _lastFreedBytes;

        private MascotHeadMood _appliedMood = (MascotHeadMood)(-1);
        private bool _appliedBusyAnim;
        private AdvisorAction _currentAction = AdvisorAction.None;
        private string _currentMessage = string.Empty;

        public HeaderMascotAdvisor()
        {
            InitializeComponent();

            _cleanedConfirmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _cleanedConfirmTimer.Tick += (_, _) =>
            {
                _cleanedConfirmTimer.Stop();
                _justCleanedActive = false;
                RefreshAdvisor();
            };

            Loaded += (_, _) => RefreshAdvisor();
            Unloaded += OnAdvisorUnloaded;
            LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        }

        public MascotHeadMood CurrentMood => _appliedMood < 0 ? MascotHeadMood.Happy : _appliedMood;
        public AdvisorAction CurrentAction => _currentAction;
        public string CurrentMessage => _currentMessage;
        public bool IsConfirmationActive => _justCleanedActive;

        public event EventHandler<AdvisorAction>? SuggestionActionRequested;

        public void UpdateLiveContext(
            uint ramPercent,
            double cpuPercent,
            long reclaimableDiskBytes,
            bool isBusy)
        {
            _lastRamPercent = ramPercent;
            _lastCpuPercent = cpuPercent;
            _reclaimableDiskBytes = Math.Max(0L, reclaimableDiskBytes);
            _isBusy = isBusy;
            RefreshAdvisor();
        }

        public void SetReclaimableDiskBytes(long reclaimableBytes)
        {
            _reclaimableDiskBytes = Math.Max(0L, reclaimableBytes);
            RefreshAdvisor();
        }

        public void TriggerCleanedConfirmation(long freedBytes)
        {
            _lastFreedBytes = Math.Max(0L, freedBytes);
            _justCleanedActive = true;
            _cleanedConfirmTimer.Stop();
            _cleanedConfirmTimer.Start();
            RefreshAdvisor();
        }

        public void RefreshAdvisor()
        {
            MascotAdvisorRecommendation rec = MascotAdvisorLogic.Evaluate(
                _lastRamPercent,
                _lastCpuPercent,
                _reclaimableDiskBytes,
                _isBusy,
                _justCleanedActive,
                _lastFreedBytes);

            _currentAction = rec.Action;
            _currentMessage = rec.MessageText;

            SuggestionPillButton.ApplyTemplate();

            if (SuggestionPillButton.Template?.FindName("SuggestionText", SuggestionPillButton) is TextBlock txt)
            {
                txt.Text = rec.MessageText;
            }

            SolidColorBrush accentBrush = new SolidColorBrush(rec.AccentColor);
            accentBrush.Freeze();

            SolidColorBrush ringBrush = new SolidColorBrush(Color.FromArgb(0x88, rec.AccentColor.R, rec.AccentColor.G, rec.AccentColor.B));
            ringBrush.Freeze();

            SolidColorBrush auraBrush = new SolidColorBrush(Color.FromArgb(0x22, rec.AccentColor.R, rec.AccentColor.G, rec.AccentColor.B));
            auraBrush.Freeze();

            HeadMedallion.BorderBrush = ringBrush;
            HeadAuraRing.Fill = auraBrush;

            if (SuggestionPillButton.Template?.FindName("BubbleStatusDot", SuggestionPillButton) is Ellipse dot)
            {
                dot.Fill = accentBrush;
            }

            bool actionable = rec.Action != AdvisorAction.None;
            SuggestionPillButton.Tag = actionable ? "Actionable" : "Passive";
            SuggestionPillButton.Cursor = actionable ? Cursors.Hand : Cursors.Arrow;
            SuggestionPillButton.ToolTip = actionable ? LocalizationService.Instance["AdvisorActionTip"] : null;

            if (SuggestionPillButton.Template?.FindName("ActionIndicatorBadge", SuggestionPillButton) is Border badge)
            {
                badge.Visibility = actionable ? Visibility.Visible : Visibility.Collapsed;
            }

            if (SuggestionPillButton.Template?.FindName("BubbleBorder", SuggestionPillButton) is Border bubble)
            {
                if (actionable)
                {
                    bubble.BorderBrush = ringBrush;
                }
                else
                {
                    bubble.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                }
            }

            if (rec.HeadMood != _appliedMood || rec.IsActivelyBusy != _appliedBusyAnim)
            {
                ApplyHeadVisualAndMotion(rec.HeadMood, rec.IsActivelyBusy);
            }
        }

        private void ApplyHeadVisualAndMotion(MascotHeadMood mood, bool activelyBusy)
        {
            _appliedMood = mood;
            _appliedBusyAnim = activelyBusy;

            string uri = MascotAdvisorLogic.GetHeadPackUri(mood);
            HeadImage.Source = new BitmapImage(new Uri(uri, UriKind.Absolute));

            StopHeadAnimations();
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseInOut };

            switch (mood)
            {
                case MascotHeadMood.Happy:
                    HeadTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
                    {
                        From = 0.0,
                        To = -1.3,
                        Duration = TimeSpan.FromMilliseconds(1650),
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = ease
                    });
                    HeadRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
                    {
                        From = -1.5,
                        To = 1.5,
                        Duration = TimeSpan.FromMilliseconds(2200),
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = ease
                    });
                    break;

                case MascotHeadMood.Working:
                    int pulseMs = activelyBusy ? 360 : 1150;
                    DoubleAnimation pulse = new DoubleAnimation
                    {
                        From = 1.0,
                        To = activelyBusy ? 1.045 : 1.022,
                        Duration = TimeSpan.FromMilliseconds(pulseMs),
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = ease
                    };
                    HeadScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
                    HeadScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
                    HeadRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
                    {
                        From = activelyBusy ? -2.4 : -1.2,
                        To = activelyBusy ? 2.4 : 1.2,
                        Duration = TimeSpan.FromMilliseconds(pulseMs * 1.3),
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = ease
                    });
                    break;

                case MascotHeadMood.Tired:
                    HeadTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation
                    {
                        From = -1.0,
                        To = 1.0,
                        Duration = TimeSpan.FromMilliseconds(310),
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = ease
                    });
                    HeadRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
                    {
                        From = -2.2,
                        To = 1.6,
                        Duration = TimeSpan.FromMilliseconds(460),
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = ease
                    });
                    break;
            }
        }

        private void StopHeadAnimations()
        {
            HeadScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            HeadScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            HeadRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            HeadTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            HeadTranslate.BeginAnimation(TranslateTransform.YProperty, null);

            HeadScale.ScaleX = 1.0;
            HeadScale.ScaleY = 1.0;
            HeadRotate.Angle = 0.0;
            HeadTranslate.X = 0.0;
            HeadTranslate.Y = 0.0;
        }

        private void OnSuggestionPillClick(object sender, RoutedEventArgs e)
        {
            if (_currentAction != AdvisorAction.None)
            {
                SuggestionActionRequested?.Invoke(this, _currentAction);
            }
        }

        private void OnLanguageChanged(object? sender, EventArgs e)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                return;
            }

            Dispatcher.BeginInvoke(RefreshAdvisor);
        }

        public void Cleanup()
        {
            LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
            _cleanedConfirmTimer.Stop();
            StopHeadAnimations();
        }

        private void OnAdvisorUnloaded(object sender, RoutedEventArgs e)
        {
            Cleanup();
        }
    }
}
