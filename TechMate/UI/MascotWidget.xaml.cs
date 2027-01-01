using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TechMate.Services;

namespace TechMate.UI
{
    public partial class MascotWidget : UserControl
    {
        private readonly DispatcherTimer _victoryTimer;
        private MascotState _currentState = (MascotState)(-1);
        private bool _isVictoryActive;

        public MascotWidget()
        {
            InitializeComponent();

            _victoryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _victoryTimer.Tick += (_, _) =>
            {
                _victoryTimer.Stop();
                _isVictoryActive = false;
                HideVictoryBadge();
                VictoryCompleted?.Invoke(this, EventArgs.Empty);
            };

            LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
            Unloaded += OnWidgetUnloaded;

            ApplyState(MascotState.Chill);
        }

        public MascotState CurrentState => _currentState;
        public bool IsVictoryActive => _isVictoryActive;

        public event EventHandler? VictoryCompleted;

        public void TriggerVictory(long freedBytes)
        {
            _isVictoryActive = true;
            string formatted = FormatHelper.FormatBytes(freedBytes);
            VictoryFreedText.Text = $"+{formatted} Freed";

            ApplyState(MascotState.Victory);
            ShowVictoryBadge();

            _victoryTimer.Stop();
            _victoryTimer.Start();
        }

        public void UpdateLiveState(
            uint ramPercent,
            bool isBusyCleaningOrScanning,
            bool isIdleOrPaused,
            int thresholdPercent)
        {
            MascotState next = MascotAnimator.DetermineState(
                ramPercent,
                isBusyCleaningOrScanning,
                _isVictoryActive,
                isIdleOrPaused,
                thresholdPercent);

            ApplyState(next);
        }

        public void ApplyState(MascotState state)
        {
            if (state == _currentState)
            {
                RefreshLocalizedLabels();
                return;
            }

            _currentState = state;
            StopAllAnimations();
            RefreshLocalizedLabels();

            Color accent = MascotAnimator.GetStateAccentColor(state);
            SolidColorBrush accentBrush = new SolidColorBrush(accent);
            accentBrush.Freeze();

            SolidColorBrush auraBrush = new SolidColorBrush(Color.FromArgb(0x28, accent.R, accent.G, accent.B));
            auraBrush.Freeze();

            SolidColorBrush borderBrush = new SolidColorBrush(Color.FromArgb(0x66, accent.R, accent.G, accent.B));
            borderBrush.Freeze();

            StateAura.Fill = auraBrush;
            StatePillBorder.Background = auraBrush;
            StatePillBorder.BorderBrush = borderBrush;
            StateTitleText.Foreground = accentBrush;

            SweatOverlay.Visibility = state == MascotState.Tired ? Visibility.Visible : Visibility.Collapsed;
            SparkleOverlay.Visibility = state is MascotState.Tinkering or MascotState.Victory ? Visibility.Visible : Visibility.Collapsed;
            SleepOverlay.Visibility = state == MascotState.IdleSleep ? Visibility.Visible : Visibility.Collapsed;

            MascotImage.Opacity = state == MascotState.IdleSleep ? 0.88 : 1.0;

            switch (state)
            {
                case MascotState.Chill:
                    StartChillAnimation();
                    break;
                case MascotState.Tired:
                    StartTiredAnimation();
                    break;
                case MascotState.Tinkering:
                    StartTinkeringAnimation();
                    break;
                case MascotState.Victory:
                    StartVictoryAnimation();
                    break;
                case MascotState.IdleSleep:
                    StartIdleSleepAnimation();
                    break;
            }
        }

        private void StartChillAnimation()
        {
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            MascotTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 0,
                To = -3.0,
                Duration = TimeSpan.FromMilliseconds(1400),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = ease
            });
            MascotRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
            {
                From = -1.2,
                To = 1.2,
                Duration = TimeSpan.FromMilliseconds(2200),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = ease
            });
        }

        private void StartTiredAnimation()
        {
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            MascotScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation
            {
                From = 1.0,
                To = 0.96,
                Duration = TimeSpan.FromMilliseconds(480),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = ease
            });
            MascotTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 0,
                To = 2.5,
                Duration = TimeSpan.FromMilliseconds(480),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = ease
            });
            StateAura.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                From = 0.35,
                To = 0.95,
                Duration = TimeSpan.FromMilliseconds(420),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });

            SweatDrop1Y.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 0,
                To = 15,
                Duration = TimeSpan.FromMilliseconds(850),
                RepeatBehavior = RepeatBehavior.Forever
            });
            SweatDrop1.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                From = 0.95,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(850),
                RepeatBehavior = RepeatBehavior.Forever
            });
            SweatDrop2Y.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 0,
                To = 12,
                BeginTime = TimeSpan.FromMilliseconds(350),
                Duration = TimeSpan.FromMilliseconds(900),
                RepeatBehavior = RepeatBehavior.Forever
            });
            SweatDrop2.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                From = 0.85,
                To = 0.0,
                BeginTime = TimeSpan.FromMilliseconds(350),
                Duration = TimeSpan.FromMilliseconds(900),
                RepeatBehavior = RepeatBehavior.Forever
            });
        }

        private void StartTinkeringAnimation()
        {
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            MascotRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
            {
                From = -4.8,
                To = 5.5,
                Duration = TimeSpan.FromMilliseconds(260),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = ease
            });
            MascotTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 0,
                To = -3.0,
                Duration = TimeSpan.FromMilliseconds(260),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });

            StartSparkleTwinkle(Spark1, Spark1Scale, 0);
            StartSparkleTwinkle(Spark2, Spark2Scale, 180);
            StartSparkleTwinkle(Spark3, Spark3Scale, 320);
        }

        private void StartVictoryAnimation()
        {
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseOut };
            MascotTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 0,
                To = -9.0,
                Duration = TimeSpan.FromMilliseconds(280),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = ease
            });
            MascotRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
            {
                From = -5.5,
                To = 5.5,
                Duration = TimeSpan.FromMilliseconds(340),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });

            StartSparkleTwinkle(Spark1, Spark1Scale, 0);
            StartSparkleTwinkle(Spark2, Spark2Scale, 120);
            StartSparkleTwinkle(Spark3, Spark3Scale, 240);
        }

        private void StartIdleSleepAnimation()
        {
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            MascotScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation
            {
                From = 1.0,
                To = 1.028,
                Duration = TimeSpan.FromMilliseconds(1800),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = ease
            });

            SleepZ1Y.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 4,
                To = -10,
                Duration = TimeSpan.FromMilliseconds(1900),
                RepeatBehavior = RepeatBehavior.Forever
            });
            SleepZ1.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                From = 0.9,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(1900),
                RepeatBehavior = RepeatBehavior.Forever
            });
            SleepZ2Y.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 4,
                To = -12,
                BeginTime = TimeSpan.FromMilliseconds(750),
                Duration = TimeSpan.FromMilliseconds(2100),
                RepeatBehavior = RepeatBehavior.Forever
            });
            SleepZ2.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                From = 0.9,
                To = 0.0,
                BeginTime = TimeSpan.FromMilliseconds(750),
                Duration = TimeSpan.FromMilliseconds(2100),
                RepeatBehavior = RepeatBehavior.Forever
            });
        }

        private static void StartSparkleTwinkle(UIElement spark, ScaleTransform scale, int delayMs)
        {
            spark.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                From = 0.15,
                To = 1.0,
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                Duration = TimeSpan.FromMilliseconds(320),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });
            DoubleAnimation scaleAnim = new DoubleAnimation
            {
                From = 0.5,
                To = 1.15,
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                Duration = TimeSpan.FromMilliseconds(320),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        private void ShowVictoryBadge()
        {
            VictoryFreedBadge.Visibility = Visibility.Visible;
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            VictoryFreedBadge.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            VictoryBadgeY.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10.0, 0.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        }

        private void HideVictoryBadge()
        {
            DoubleAnimation fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(300));
            fade.Completed += (_, _) =>
            {
                if (!_isVictoryActive)
                {
                    VictoryFreedBadge.Visibility = Visibility.Collapsed;
                }
            };
            VictoryFreedBadge.BeginAnimation(OpacityProperty, fade);
            VictoryBadgeY.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6.0, TimeSpan.FromMilliseconds(300)));
        }

        private void StopAllAnimations()
        {
            MascotTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            MascotRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            MascotScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            StateAura.BeginAnimation(OpacityProperty, null);
            SweatDrop1Y.BeginAnimation(TranslateTransform.YProperty, null);
            SweatDrop1.BeginAnimation(OpacityProperty, null);
            SweatDrop2Y.BeginAnimation(TranslateTransform.YProperty, null);
            SweatDrop2.BeginAnimation(OpacityProperty, null);
            Spark1.BeginAnimation(OpacityProperty, null);
            Spark2.BeginAnimation(OpacityProperty, null);
            Spark3.BeginAnimation(OpacityProperty, null);
            Spark1Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            Spark1Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Spark2Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            Spark2Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Spark3Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            Spark3Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            SleepZ1Y.BeginAnimation(TranslateTransform.YProperty, null);
            SleepZ1.BeginAnimation(OpacityProperty, null);
            SleepZ2Y.BeginAnimation(TranslateTransform.YProperty, null);
            SleepZ2.BeginAnimation(OpacityProperty, null);

            MascotTranslate.Y = 0;
            MascotRotate.Angle = 0;
            MascotScale.ScaleY = 1;
            StateAura.Opacity = 0.85;
        }

        private void RefreshLocalizedLabels()
        {
            if ((int)_currentState < 0)
            {
                return;
            }

            LocalizationService loc = LocalizationService.Instance;
            StateTitleText.Text = loc[MascotAnimator.GetTitleKey(_currentState)];
            StateCaptionText.Text = loc[MascotAnimator.GetCaptionKey(_currentState)];
        }

        private void OnLanguageChanged(object? sender, EventArgs e)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                return;
            }

            Dispatcher.BeginInvoke(RefreshLocalizedLabels);
        }

        public void Cleanup()
        {
            LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
            _victoryTimer.Stop();
            StopAllAnimations();
        }

        private void OnWidgetUnloaded(object sender, RoutedEventArgs e)
        {
            Cleanup();
        }
    }
}
