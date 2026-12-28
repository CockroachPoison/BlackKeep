using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using BlackKeep.Models;
using BlackKeep.Native;
using BlackKeep.Services;

namespace BlackKeep.Views
{
    public partial class BlackOverlayWindow : Window
    {
        private const double HoldDurationSeconds = 1.5;
        private const double ProgressBarMaxWidth = 212.0;

        private readonly BlackoutCoordinator _coordinator;
        private readonly DisplayInfo _display;
        private readonly bool _isPrimaryOverlay;
        private readonly bool _isAllMonitors;
        private readonly UnlockMode _unlockMode;
        private readonly bool _showClock;
        private readonly string _hotkeyText;
        private readonly Random _rng = new Random();

        private readonly DispatcherTimer _hintTimer;
        private readonly DispatcherTimer _holdTimer;
        private readonly DispatcherTimer _clockTimer;

        private DateTime _holdStartUtc = DateTime.MinValue;
        private DateTime _lastHintUtc = DateTime.MinValue;
        private DateTime _lastClockJumpUtc = DateTime.MinValue;
        private HwndSource _hwndSource;
        private bool _isHoldingEsc;
        private bool _isPositioned;

        public bool AllowClose { get; set; }

        public BlackOverlayWindow(
            BlackoutCoordinator coordinator,
            DisplayInfo display,
            bool isPrimaryOverlay,
            bool isAllMonitors,
            UnlockMode unlockMode,
            bool showClock,
            string hotkeyText)
        {
            InitializeComponent();

            _coordinator = coordinator;
            _display = display;
            _isPrimaryOverlay = isPrimaryOverlay;
            _isAllMonitors = isAllMonitors;
            _unlockMode = unlockMode;
            _showClock = showClock && isPrimaryOverlay;
            _hotkeyText = hotkeyText;

            // 只遮罩部分屏幕时，不抢其他屏幕焦点
            ShowActivated = isAllMonitors && isPrimaryOverlay;

            _hintTimer = new DispatcherTimer();
            _hintTimer.Tick += HintTimer_Tick;

            _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _holdTimer.Tick += HoldTimer_Tick;

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += ClockTimer_Tick;

            SourceInitialized += BlackOverlayWindow_SourceInitialized;
            Loaded += BlackOverlayWindow_Loaded;
            Closing += BlackOverlayWindow_Closing;
            Closed += BlackOverlayWindow_Closed;
        }

        private void BlackOverlayWindow_SourceInitialized(object sender, EventArgs e)
        {
            var helper = new WindowInteropHelper(this);
            IntPtr hwnd = helper.Handle;
            if (hwnd == IntPtr.Zero) return;

            // 不在 Alt+Tab 窗口列表里显示遮罩
            long exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle | NativeMethods.WS_EX_TOOLWINDOW));

            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(WndProc);

            ApplyExactPhysicalBounds(hwnd);
        }

        private void BlackOverlayWindow_Loaded(object sender, RoutedEventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            ApplyExactPhysicalBounds(hwnd);

            if (_isAllMonitors && _isPrimaryOverlay)
            {
                Activate();
                Focus();
            }

            if (_isPrimaryOverlay)
            {
                string hint = _unlockMode == UnlockMode.Guard && _isAllMonitors
                    ? LocalizationService.Format("OverlayHintGuard", _hotkeyText)
                    : LocalizationService.Format("OverlayHintQuick", _hotkeyText);
                ShowTemporaryHint(hint, 1.8);
            }

            if (_showClock)
            {
                ClockCanvas.Visibility = Visibility.Visible;
                UpdateClockText();
                RepositionClock();
                _clockTimer.Start();
            }
        }

        private void ApplyExactPhysicalBounds(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || _display == null) return;

            uint flags = NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_FRAMECHANGED;
            if (!(_isAllMonitors && _isPrimaryOverlay))
            {
                flags |= NativeMethods.SWP_NOACTIVATE;
            }

            NativeMethods.SetWindowPos(
                hwnd,
                NativeMethods.HWND_TOPMOST,
                _display.Left,
                _display.Top,
                _display.Width,
                _display.Height,
                flags);

            _isPositioned = true;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_DPICHANGED && _isPositioned)
            {
                // 跨缩放比例屏幕时保持物理像素位置不变
                handled = true;
                ApplyExactPhysicalBounds(hwnd);
                return IntPtr.Zero;
            }
            return IntPtr.Zero;
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.SystemKey == Key.Escape)
            {
                // Emergency Ctrl + Alt + Esc fallback even when hook isn't active
                if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == (ModifierKeys.Control | ModifierKeys.Alt))
                {
                    e.Handled = true;
                    _coordinator.StopOverlay();
                    return;
                }

                if (_unlockMode == UnlockMode.Quick || !_isAllMonitors)
                {
                    e.Handled = true;
                    _coordinator.StopOverlay();
                    return;
                }

                // Fallback hold-Esc detection when LL hook is inactive
                if (!_coordinator.IsGuardHookActive && !_isHoldingEsc)
                {
                    e.Handled = true;
                    NotifyEscHoldStarted();
                }
                return;
            }

            if (_unlockMode == UnlockMode.Guard && _isAllMonitors)
            {
                e.Handled = true;
                NotifyBlockedInteraction();
            }
        }

        private void Window_KeyUp(object sender, KeyEventArgs e)
        {
            if ((e.Key == Key.Escape || e.SystemKey == Key.Escape) && !_coordinator.IsGuardHookActive && _isHoldingEsc)
            {
                e.Handled = true;
                NotifyEscHoldCancelled();
            }
        }

        private void Window_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (_unlockMode == UnlockMode.Quick || !_isAllMonitors)
            {
                e.Handled = true;
                _coordinator.StopOverlay();
            }
            else
            {
                NotifyBlockedInteraction();
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_unlockMode == UnlockMode.Guard && _isAllMonitors)
            {
                NotifyBlockedInteraction();
            }
        }

        public void NotifyEscHoldStarted()
        {
            if (!_isPrimaryOverlay || _isHoldingEsc) return;

            _isHoldingEsc = true;
            _holdStartUtc = DateTime.UtcNow;
            HoldProgressFill.Width = 0;
            HoldProgressPanel.Visibility = Visibility.Visible;
            _holdTimer.Start();
        }

        public void NotifyEscHoldCancelled()
        {
            if (!_isHoldingEsc) return;

            _isHoldingEsc = false;
            _holdTimer.Stop();
            HoldProgressFill.Width = 0;
            HoldProgressPanel.Visibility = Visibility.Collapsed;
        }

        public void NotifyBlockedInteraction()
        {
            if (!_isPrimaryOverlay || _isHoldingEsc) return;

            var now = DateTime.UtcNow;
            if ((now - _lastHintUtc).TotalSeconds < 2.0) return;

            _lastHintUtc = now;
            ShowTemporaryHint(LocalizationService.Format("OverlayHintGuard", _hotkeyText), 1.2);
        }

        private void HoldTimer_Tick(object sender, EventArgs e)
        {
            if (!_isHoldingEsc)
            {
                _holdTimer.Stop();
                return;
            }

            double elapsed = (DateTime.UtcNow - _holdStartUtc).TotalSeconds;
            double progress = Math.Max(0.0, Math.Min(1.0, elapsed / HoldDurationSeconds));
            HoldProgressFill.Width = progress * ProgressBarMaxWidth;

            if (progress >= 1.0)
            {
                _holdTimer.Stop();
                _isHoldingEsc = false;
                HoldProgressPanel.Visibility = Visibility.Collapsed;
                _coordinator.StopOverlay();
            }
        }

        private void ShowTemporaryHint(string message, double visibleSeconds)
        {
            _hintTimer.Stop();
            HintPill.BeginAnimation(OpacityProperty, null);

            HintText.Text = message;
            HintPill.Opacity = 1.0;
            HintPill.Visibility = Visibility.Visible;

            _hintTimer.Interval = TimeSpan.FromSeconds(visibleSeconds);
            _hintTimer.Start();
        }

        private void HintTimer_Tick(object sender, EventArgs e)
        {
            _hintTimer.Stop();
            var fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(380));
            fade.Completed += (s, args) =>
            {
                HintPill.Visibility = Visibility.Collapsed;
                HintPill.BeginAnimation(OpacityProperty, null);
                HintPill.Opacity = 1.0;
            };
            HintPill.BeginAnimation(OpacityProperty, fade);
        }

        private void ClockTimer_Tick(object sender, EventArgs e)
        {
            if (!_showClock) return;
            UpdateClockText();

            if ((DateTime.UtcNow - _lastClockJumpUtc).TotalSeconds >= 45.0)
            {
                RepositionClock();
            }
        }

        private void UpdateClockText()
        {
            ClockTimeText.Text = DateTime.Now.ToString("HH:mm");
            TimeSpan elapsed = _coordinator.Elapsed;
            string elapsedText = elapsed.TotalHours >= 1
                ? $"{(int)elapsed.TotalHours:D2}:{elapsed.Minutes:D2}"
                : $"{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
            ClockElapsedText.Text = LocalizationService.Format("OverlayElapsed", elapsedText);
        }

        private void RepositionClock()
        {
            _lastClockJumpUtc = DateTime.UtcNow;

            double canvasW = RootGrid.ActualWidth > 0 ? RootGrid.ActualWidth : _display.Width;
            double canvasH = RootGrid.ActualHeight > 0 ? RootGrid.ActualHeight : _display.Height;

            ClockPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double panelW = ClockPanel.DesiredSize.Width > 0 ? ClockPanel.DesiredSize.Width : 160;
            double panelH = ClockPanel.DesiredSize.Height > 0 ? ClockPanel.DesiredSize.Height : 90;

            double minX = canvasW * 0.15;
            double maxX = Math.Max(minX, canvasW * 0.85 - panelW);
            double minY = canvasH * 0.15;
            double maxY = Math.Max(minY, canvasH * 0.85 - panelH);

            double x = minX + _rng.NextDouble() * (maxX - minX);
            double y = minY + _rng.NextDouble() * (maxY - minY);

            Canvas.SetLeft(ClockPanel, Math.Round(x));
            Canvas.SetTop(ClockPanel, Math.Round(y));
        }

        private void BlackOverlayWindow_Closing(object sender, CancelEventArgs e)
        {
            if (!AllowClose)
            {
                e.Cancel = true;
            }
        }

        private void BlackOverlayWindow_Closed(object sender, EventArgs e)
        {
            _hintTimer.Stop();
            _holdTimer.Stop();
            _clockTimer.Stop();

            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
        }
    }
}
