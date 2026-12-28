using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using BlackKeep.Models;
using BlackKeep.Native;
using BlackKeep.Services;

namespace BlackKeep.Views
{
    public partial class TrayMenuWindow : Window
    {
        private readonly BlackoutCoordinator _coordinator;
        private readonly Action _onOpenMain;
        private readonly Action _onExit;
        private readonly Action<string, string> _onNotify;

        private NativeMethods.POINT _anchorPt;
        private IntPtr _hwnd = IntPtr.Zero;
        private IntPtr _mouseHookHandle = IntPtr.Zero;
        private readonly NativeMethods.LowLevelMouseProc _mouseHookProc;
        private DispatcherTimer _focusRecoveryTimer;
        private bool _focusRecoveryAttempted;
        private bool _isPinned;
        private bool _isClosing;
        private bool _isClosed;
        private bool _opensUpward = true;
        private bool _hasUserDragged;
        private double _anchorBottomY;
        private double _workTop;
        private double _workBottom;
        private DateTime _openedUtc;
        private bool _displaysExpanded;
        private bool _timerExpanded;
        private int _displaysAnimGen;
        private int _timerAnimGen;

        public bool IsPinned => _isPinned;
        public bool IsClosing => _isClosing || _isClosed;

        public static bool IsPointInsideRect(int x, int y, int left, int top, int right, int bottom)
        {
            return x >= left && x <= right && y >= top && y <= bottom;
        }

        public TrayMenuWindow(
            BlackoutCoordinator coordinator,
            Action onOpenMain,
            Action onExit,
            Action<string, string> onNotify)
        {
            InitializeComponent();
            _coordinator = coordinator;
            _onOpenMain = onOpenMain;
            _onExit = onExit;
            _onNotify = onNotify;
            _isPinned = _coordinator.Settings.PinTrayMenu;
            _mouseHookProc = MouseHookCallback;

            SourceInitialized += TrayMenuWindow_SourceInitialized;
            Loaded += TrayMenuWindow_Loaded;
            Closed += TrayMenuWindow_Closed;

            _coordinator.StateChanged += OnExternalChanged;
            _coordinator.SettingsChanged += OnExternalChanged;
            LocalizationService.LanguageChanged += OnExternalChanged;
            if (Application.Current != null)
            {
                Application.Current.Exit += OnApplicationExit;
            }

            UpdatePinUi(animate: false);
            RefreshContent();
        }

        public void ShowAtCursor()
        {
            NativeMethods.GetCursorPos(out _anchorPt);
            Left = -10000;
            Top = -10000;
            Show();
        }

        // 锁定时再次右键托盘：前置窗口并轻弹提示
        public void BringToFront()
        {
            if (_isClosing) return;
            Activate();
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.SetForegroundWindow(hwnd);
            }

            var pulse = new DoubleAnimation(1.0, 1.025, TimeSpan.FromMilliseconds(85))
            {
                AutoReverse = true,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            MenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
            MenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse.Clone());
        }

        private void OnApplicationExit(object sender, ExitEventArgs e)
        {
            CloseImmediate();
        }

        private void OnExternalChanged(object sender, EventArgs e)
        {
            if (_isClosing || _isClosed) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing || _isClosed) return;
                bool pinnedSetting = _coordinator.Settings.PinTrayMenu;
                if (_isPinned != pinnedSetting)
                {
                    _isPinned = pinnedSetting;
                    UpdatePinUi(animate: true);
                    SyncOutsideClickHook();
                }
                else
                {
                    UpdatePinUi(animate: false);
                }
                RefreshContent();
            }));
        }

        private void TrayMenuWindow_Closed(object sender, EventArgs e)
        {
            _isClosed = true;
            _isClosing = true;
            StopFocusRecoveryTimer();
            UninstallOutsideClickHook();

            _coordinator.StateChanged -= OnExternalChanged;
            _coordinator.SettingsChanged -= OnExternalChanged;
            LocalizationService.LanguageChanged -= OnExternalChanged;
            if (Application.Current != null)
            {
                Application.Current.Exit -= OnApplicationExit;
            }
        }

        private void TrayMenuWindow_SourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd == IntPtr.Zero) return;

            // 不在 Alt+Tab 中显示
            long exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle | NativeMethods.WS_EX_TOOLWINDOW));
        }

        private void TrayMenuWindow_Loaded(object sender, RoutedEventArgs e)
        {
            RepositionNearAnchor(initial: true);
            _openedUtc = DateTime.UtcNow;
            Activate();
            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.SetForegroundWindow(_hwnd);
            }
            SyncOutsideClickHook();
            PlayOpenAnimation();
        }

        // 未锁定时监听全局鼠标点击，点菜单外部就收起
        private void SyncOutsideClickHook()
        {
            if (_isPinned || _isClosing || _isClosed)
            {
                StopFocusRecoveryTimer();
                UninstallOutsideClickHook();
            }
            else if (IsLoaded)
            {
                InstallOutsideClickHook();
            }
        }

        private void InstallOutsideClickHook()
        {
            if (_mouseHookHandle != IntPtr.Zero || _isPinned || _isClosing || _isClosed) return;
            try
            {
                using (var process = Process.GetCurrentProcess())
                using (var module = process.MainModule)
                {
                    IntPtr moduleHandle = NativeMethods.GetModuleHandle(module?.ModuleName);
                    _mouseHookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseHookProc, moduleHandle, 0);
                }
            }
            catch
            {
                _mouseHookHandle = IntPtr.Zero;
            }
        }

        private void UninstallOutsideClickHook()
        {
            if (_mouseHookHandle != IntPtr.Zero)
            {
                try
                {
                    NativeMethods.UnhookWindowsHookEx(_mouseHookHandle);
                }
                catch
                {
                }
                _mouseHookHandle = IntPtr.Zero;
            }
        }

        private void StopFocusRecoveryTimer()
        {
            if (_focusRecoveryTimer != null)
            {
                _focusRecoveryTimer.Stop();
                _focusRecoveryTimer = null;
            }
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && lParam != IntPtr.Zero && !_isPinned && !_isClosing && !_isClosed && _hwnd != IntPtr.Zero)
            {
                int msg = wParam.ToInt32();
                bool isClickDown = msg == NativeMethods.WM_LBUTTONDOWN
                    || msg == NativeMethods.WM_RBUTTONDOWN
                    || msg == NativeMethods.WM_MBUTTONDOWN
                    || msg == NativeMethods.WM_NCLBUTTONDOWN
                    || msg == NativeMethods.WM_NCRBUTTONDOWN;

                if (isClickDown && (DateTime.UtcNow - _openedUtc).TotalMilliseconds >= 100)
                {
                    try
                    {
                        var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                        if (NativeMethods.GetWindowRect(_hwnd, out var rect)
                            && !IsPointInsideRect(info.pt.X, info.pt.Y, rect.Left, rect.Top, rect.Right, rect.Bottom))
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (!_isPinned && !_isClosing && !_isClosed)
                                {
                                    CloseAnimated();
                                }
                            }));
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return NativeMethods.CallNextHookEx(_mouseHookHandle, nCode, wParam, lParam);
        }

        private void PlayOpenAnimation()
        {
            double startY = _opensUpward ? 12 : -12;
            var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };

            MenuCard.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = easeOut });

            var scaleAnim = new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = easeOut };
            MenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            MenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim.Clone());

            MenuCardTranslate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(startY, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = easeOut });
        }

        public void CloseAnimated()
        {
            if (_isClosing || _isClosed) return;
            _isClosing = true;
            StopFocusRecoveryTimer();
            UninstallOutsideClickHook();
            IsHitTestVisible = false;

            double endY = _opensUpward ? 8 : -8;
            var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
            var duration = TimeSpan.FromMilliseconds(115);

            var fadeOut = new DoubleAnimation(MenuCard.Opacity, 0, duration) { EasingFunction = easeIn };
            fadeOut.Completed += (s, e) => TryCloseWindow();

            var scaleAnim = new DoubleAnimation(MenuCardScale.ScaleX, 0.96, duration) { EasingFunction = easeIn };
            MenuCard.BeginAnimation(OpacityProperty, fadeOut);
            MenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            MenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim.Clone());
            MenuCardTranslate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(MenuCardTranslate.Y, endY, duration) { EasingFunction = easeIn });
        }

        public void CloseImmediate()
        {
            if (_isClosed) return;
            StopFocusRecoveryTimer();
            UninstallOutsideClickHook();
            _isClosing = true;
            TryCloseWindow();
        }

        public void CloseSafe()
        {
            CloseImmediate();
        }

        private void TryCloseWindow()
        {
            try
            {
                Close();
            }
            catch
            {
            }
        }

        private void RepositionNearAnchor(bool initial)
        {
            UpdateLayout();
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget == null) return;

            Matrix fromDevice = source.CompositionTarget.TransformFromDevice;
            Point cursorDip = fromDevice.Transform(new Point(_anchorPt.X, _anchorPt.Y));

            IntPtr hMonitor = NativeMethods.MonitorFromPoint(_anchorPt, NativeMethods.MONITOR_DEFAULTTONEAREST);
            var info = new NativeMethods.MONITORINFOEX
            {
                cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFOEX))
            };

            double workLeft = 0;
            double workRight = SystemParameters.WorkArea.Right;
            _workTop = 0;
            _workBottom = SystemParameters.WorkArea.Bottom;

            if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
            {
                Point tl = fromDevice.Transform(new Point(info.rcWork.Left, info.rcWork.Top));
                Point br = fromDevice.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom));
                workLeft = tl.X;
                _workTop = tl.Y;
                workRight = br.X;
                _workBottom = br.Y;
            }

            if (initial)
            {
                _opensUpward = (cursorDip.Y - ActualHeight - 4) >= _workTop + 6;
                MenuCard.RenderTransformOrigin = new Point(0.5, _opensUpward ? 1.0 : 0.0);
            }

            double targetLeft = cursorDip.X - ActualWidth * 0.5;
            double targetTop = _opensUpward ? cursorDip.Y - ActualHeight - 4 : cursorDip.Y + 6;
            // 从隐藏托盘弹出时鼠标偏高，贴近任务栏显示避免悬空
            if (initial && _opensUpward && cursorDip.Y >= _workBottom - 260)
            {
                targetTop = _workBottom - ActualHeight - 8;
            }

            Left = Math.Max(workLeft + 6, Math.Min(targetLeft, workRight - ActualWidth - 6));
            Top = Math.Max(_workTop + 6, Math.Min(targetTop, _workBottom - ActualHeight - 6));
            _anchorBottomY = Top + ActualHeight;
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_hasUserDragged || !IsLoaded || _isClosing) return;

            if (_opensUpward)
            {
                Top = Math.Max(_workTop + 6, _anchorBottomY - ActualHeight);
            }
            else if (Top + ActualHeight > _workBottom - 6)
            {
                Top = Math.Max(_workTop + 6, _workBottom - 6 - ActualHeight);
            }
        }

        private void UpdatePinUi(bool animate)
        {
            var bg = _isPinned ? TryFindResource("Theme.AccentContainer") as Brush : Brushes.Transparent;
            var fg = _isPinned
                ? TryFindResource("Theme.OnAccentContainer") as Brush
                : TryFindResource("Theme.TextSecondary") as Brush;

            PinButton.Background = bg ?? Brushes.Transparent;
            PinIcon.Fill = fg ?? Brushes.Gray;
            PinButton.ToolTip = LocalizationService.T(_isPinned ? "TrayPinned" : "TrayPin");
            CloseMenuButton.Visibility = _isPinned ? Visibility.Visible : Visibility.Collapsed;

            double targetAngle = _isPinned ? 0 : 45;
            if (animate)
            {
                PinIconRotate.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(targetAngle, TimeSpan.FromMilliseconds(160))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
            }
            else
            {
                PinIconRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                PinIconRotate.Angle = targetAngle;
            }
        }

        private void RefreshContent()
        {
            var s = _coordinator.Settings;
            string hotkey = HotkeyHelper.Format(s.HotkeyModifiers, s.HotkeyVirtualKey);
            string compactHotkey = hotkey.Replace(" + ", "+");
            HotkeyPillText.Text = compactHotkey;
            OverlayHotkeyPillText.Text = compactHotkey;
            ScreenOffHotkeyPill.Visibility = s.DefaultMode == BlackoutMode.VirtualDisplayOff ? Visibility.Visible : Visibility.Collapsed;
            OverlayHotkeyPill.Visibility = s.DefaultMode == BlackoutMode.Overlay ? Visibility.Visible : Visibility.Collapsed;

            switch (_coordinator.State)
            {
                case ActiveSessionState.VirtualDisplayOffActive:
                    StatusBadge.Background = TryFindResource("Theme.AccentContainer") as Brush;
                    StatusBadgeText.Foreground = TryFindResource("Theme.OnAccentContainer") as Brush;
                    StatusBadgeText.Text = LocalizationService.T("ModeVirtualOff");
                    ScreenOffTitleText.Text = LocalizationService.Format("TrayRestoreScreen", string.Empty).Replace(" ()", string.Empty).Trim();
                    break;

                case ActiveSessionState.OverlayActive:
                    StatusBadge.Background = TryFindResource("Theme.AccentContainer") as Brush;
                    StatusBadgeText.Foreground = TryFindResource("Theme.OnAccentContainer") as Brush;
                    StatusBadgeText.Text = LocalizationService.T("ModeOverlay");
                    ScreenOffTitleText.Text = LocalizationService.T("TileScreenOff");
                    break;

                default:
                    StatusBadge.Background = TryFindResource("Theme.ElevatedBg") as Brush;
                    StatusBadgeText.Foreground = TryFindResource("Theme.TextSecondary") as Brush;
                    StatusBadgeText.Text = LocalizationService.T("StatusIdle");
                    ScreenOffTitleText.Text = LocalizationService.T("TileScreenOff");
                    break;
            }

            OverlayTitleText.Text = _coordinator.State == ActiveSessionState.OverlayActive
                ? LocalizationService.T("TrayStopOverlay")
                : LocalizationService.T("TrayOverlay");

            RebuildDisplaysDrawer();
            RebuildTimerDrawer();
        }

        private void RebuildDisplaysDrawer()
        {
            var displays = _coordinator.Displays;
            int selectedCount = displays.Count(d => d.IsSelected);
            DisplaysSummaryText.Text = selectedCount == displays.Count
                ? $"{LocalizationService.T("BtnAll")} ({displays.Count})"
                : $"{selectedCount}/{displays.Count}";

            DisplaysQuickPanel.Children.Clear();
            DisplaysListPanel.Children.Clear();

            var allBtn = CreateMiniPill(LocalizationService.T("BtnAll"), selectedCount == displays.Count);
            allBtn.Click += (s, e) =>
            {
                _coordinator.SelectAllDisplays();
                RefreshContent();
            };
            DisplaysQuickPanel.Children.Add(allBtn);

            if (displays.Count > 1)
            {
                bool onlySec = displays.Where(d => d.IsPrimary).All(d => !d.IsSelected)
                    && displays.Where(d => !d.IsPrimary).All(d => d.IsSelected);
                var secBtn = CreateMiniPill(LocalizationService.T("BtnSecondaryOnly"), onlySec);
                secBtn.Click += (s, e) =>
                {
                    _coordinator.SelectSecondaryDisplaysOnly();
                    RefreshContent();
                };
                DisplaysQuickPanel.Children.Add(secBtn);
            }

            var accentBrush = TryFindResource("Theme.Accent") as Brush ?? Brushes.DeepSkyBlue;
            var mutedBrush = TryFindResource("Theme.TextMuted") as Brush ?? Brushes.Gray;
            var primaryText = TryFindResource("Theme.TextPrimary") as Brush ?? Brushes.White;

            foreach (var d in displays)
            {
                var captured = d;
                var rowBtn = new Button
                {
                    Style = FindResource("MenuRowButton") as Style,
                    Padding = new Thickness(0)
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var dot = new Ellipse
                {
                    Width = 8,
                    Height = 8,
                    Fill = captured.IsSelected ? accentBrush : Brushes.Transparent,
                    Stroke = captured.IsSelected ? accentBrush : mutedBrush,
                    StrokeThickness = 1.5,
                    Margin = new Thickness(2, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(dot, 0);

                var label = new TextBlock
                {
                    Text = $"{captured.TitleText} · {captured.PrimaryTag} ({captured.ResolutionText})",
                    FontSize = 11.5,
                    Foreground = primaryText,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(label, 1);

                grid.Children.Add(dot);
                grid.Children.Add(label);
                rowBtn.Content = grid;
                rowBtn.Click += (s, e) =>
                {
                    _coordinator.ToggleDisplaySelection(captured.DeviceName);
                    RefreshContent();
                };
                DisplaysListPanel.Children.Add(rowBtn);
            }
        }

        private void RebuildTimerDrawer()
        {
            var s = _coordinator.Settings;
            if (!s.TimerEnabled)
            {
                TimerSummaryText.Text = LocalizationService.T("StatusOff");
            }
            else if (s.TimerMinutes % 60 == 0 && s.TimerMinutes >= 60)
            {
                TimerSummaryText.Text = LocalizationService.Format("TrayTimerHours", s.TimerMinutes / 60);
            }
            else
            {
                TimerSummaryText.Text = LocalizationService.T("Preset30").Replace("30", s.TimerMinutes.ToString());
            }

            TimerDrawer.Children.Clear();

            var offBtn = CreateMiniPill(LocalizationService.T("TrayTimerOff"), !s.TimerEnabled);
            offBtn.Click += (sender, args) =>
            {
                _coordinator.SetQuickTimer(false, s.TimerMinutes);
                RefreshContent();
            };
            TimerDrawer.Children.Add(offBtn);

            int[] presets = { 30, 60, 120 };
            foreach (int minutes in presets)
            {
                int captured = minutes;
                string label = minutes == 30
                    ? LocalizationService.T("Preset30")
                    : LocalizationService.Format("TrayTimerHours", minutes / 60);
                var btn = CreateMiniPill(label, s.TimerEnabled && s.TimerMinutes == captured);
                btn.Click += (sender, args) =>
                {
                    _coordinator.SetQuickTimer(true, captured);
                    RefreshContent();
                };
                TimerDrawer.Children.Add(btn);
            }
        }

        private Button CreateMiniPill(string text, bool isSelected)
        {
            var btn = new Button
            {
                Style = FindResource("MiniPillButton") as Style,
                Content = text
            };

            if (isSelected)
            {
                btn.Background = TryFindResource("Theme.AccentContainer") as Brush;
                btn.Foreground = TryFindResource("Theme.OnAccentContainer") as Brush;
                btn.FontWeight = FontWeights.SemiBold;
            }
            return btn;
        }

        private void AnimateDrawer(Border host, FrameworkElement inner, RotateTransform chevronRotate, bool expand, ref int animGen)
        {
            int gen = ++animGen;

            chevronRotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(expand ? 180 : 0, TimeSpan.FromMilliseconds(170))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });

            if (expand)
            {
                host.Visibility = Visibility.Visible;
                double startH = double.IsNaN(host.Height) ? host.ActualHeight : host.Height;
                host.BeginAnimation(HeightProperty, null);

                double availableWidth = Math.Max(200, Width - 34);
                inner.Measure(new Size(availableWidth, double.PositiveInfinity));
                double targetH = inner.DesiredSize.Height;

                var hAnim = new DoubleAnimation(startH, targetH, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                int capturedGen = gen;
                bool isDisplaysHost = ReferenceEquals(host, DisplaysDrawerHost);
                hAnim.Completed += (s, e) =>
                {
                    int currentGen = isDisplaysHost ? _displaysAnimGen : _timerAnimGen;
                    if (currentGen == capturedGen)
                    {
                        host.BeginAnimation(HeightProperty, null);
                        host.Height = double.NaN;
                    }
                };
                host.BeginAnimation(HeightProperty, hAnim);
                host.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(host.Opacity, 1, TimeSpan.FromMilliseconds(150)));
            }
            else
            {
                double startH = host.ActualHeight;
                host.BeginAnimation(HeightProperty, null);
                host.Height = startH;

                var hAnim = new DoubleAnimation(startH, 0, TimeSpan.FromMilliseconds(150))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
                };
                int capturedGen = gen;
                bool isDisplaysHost = ReferenceEquals(host, DisplaysDrawerHost);
                hAnim.Completed += (s, e) =>
                {
                    int currentGen = isDisplaysHost ? _displaysAnimGen : _timerAnimGen;
                    if (currentGen == capturedGen)
                    {
                        host.Visibility = Visibility.Collapsed;
                        host.BeginAnimation(HeightProperty, null);
                        host.Height = 0;
                    }
                };
                host.BeginAnimation(HeightProperty, hAnim);
                host.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(host.Opacity, 0, TimeSpan.FromMilliseconds(120)));
            }
        }

        private void ToggleDisplaysDrawer_Click(object sender, RoutedEventArgs e)
        {
            _displaysExpanded = !_displaysExpanded;
            AnimateDrawer(DisplaysDrawerHost, DisplaysDrawer, DisplaysChevronRotate, _displaysExpanded, ref _displaysAnimGen);

            if (_displaysExpanded && _timerExpanded)
            {
                _timerExpanded = false;
                AnimateDrawer(TimerDrawerHost, TimerDrawer, TimerChevronRotate, false, ref _timerAnimGen);
            }
        }

        private void ToggleTimerDrawer_Click(object sender, RoutedEventArgs e)
        {
            _timerExpanded = !_timerExpanded;
            AnimateDrawer(TimerDrawerHost, TimerDrawer, TimerChevronRotate, _timerExpanded, ref _timerAnimGen);

            if (_timerExpanded && _displaysExpanded)
            {
                _displaysExpanded = false;
                AnimateDrawer(DisplaysDrawerHost, DisplaysDrawer, DisplaysChevronRotate, false, ref _displaysAnimGen);
            }
        }

        private void PinButton_Click(object sender, RoutedEventArgs e)
        {
            _isPinned = !_isPinned;
            _coordinator.SetPinTrayMenu(_isPinned);
            UpdatePinUi(animate: true);
            SyncOutsideClickHook();
        }

        private void CloseMenuButton_Click(object sender, RoutedEventArgs e)
        {
            CloseAnimated();
        }

        private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            try
            {
                DragMove();
                _hasUserDragged = true;
            }
            catch
            {
            }
        }

        private void ScreenOffButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_isPinned) CloseImmediate();
            if (_coordinator.State == ActiveSessionState.VirtualDisplayOffActive)
            {
                _coordinator.StopVirtualDisplayOff();
            }
            else
            {
                var res = _coordinator.StartVirtualDisplayOff();
                if (!res.Success)
                {
                    _onNotify?.Invoke("BlackKeep", res.Error);
                    _onOpenMain?.Invoke();
                }
            }
        }

        private void OverlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_isPinned) CloseImmediate();
            _coordinator.ToggleOverlay();
        }

        private void OpenMainButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_isPinned) CloseAnimated();
            _onOpenMain?.Invoke();
        }

        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            CloseImmediate();
            _onExit?.Invoke();
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            if (_isClosing || _isClosed || _isPinned) return;
            // 隐藏托盘刚关闭时会抢一次焦点：尝试抢回一次，否则靠外部点击钩子收起
            if ((DateTime.UtcNow - _openedUtc).TotalMilliseconds < 220)
            {
                if (!_focusRecoveryAttempted)
                {
                    _focusRecoveryAttempted = true;
                    StopFocusRecoveryTimer();
                    _focusRecoveryTimer = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(100)
                    };
                    _focusRecoveryTimer.Tick += (s, args) =>
                    {
                        StopFocusRecoveryTimer();
                        if (!_isClosing && !_isClosed && !_isPinned && !IsActive)
                        {
                            Activate();
                            if (_hwnd != IntPtr.Zero)
                            {
                                NativeMethods.SetForegroundWindow(_hwnd);
                            }
                        }
                    };
                    _focusRecoveryTimer.Start();
                }
                return;
            }
            CloseAnimated();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                CloseAnimated();
            }
        }
    }
}
