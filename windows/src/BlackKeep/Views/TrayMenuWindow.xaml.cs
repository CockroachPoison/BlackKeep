using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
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
        private bool _closing;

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

            SourceInitialized += TrayMenuWindow_SourceInitialized;
            Loaded += TrayMenuWindow_Loaded;

            RefreshContent();
        }

        public void ShowAtCursor()
        {
            NativeMethods.GetCursorPos(out _anchorPt);
            Left = -10000;
            Top = -10000;
            Show();
        }

        private void TrayMenuWindow_SourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            // 不在 Alt+Tab 中显示
            long exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle | NativeMethods.WS_EX_TOOLWINDOW));
        }

        private void TrayMenuWindow_Loaded(object sender, RoutedEventArgs e)
        {
            RepositionNearAnchor();
            Activate();
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.SetForegroundWindow(hwnd);
            }
        }

        private void RepositionNearAnchor()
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
            double workTop = 0;
            double workRight = SystemParameters.WorkArea.Right;
            double workBottom = SystemParameters.WorkArea.Bottom;

            if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
            {
                Point tl = fromDevice.Transform(new Point(info.rcWork.Left, info.rcWork.Top));
                Point br = fromDevice.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom));
                workLeft = tl.X;
                workTop = tl.Y;
                workRight = br.X;
                workBottom = br.Y;
            }

            double targetLeft = cursorDip.X - ActualWidth * 0.5;
            double targetTop = cursorDip.Y - ActualHeight - 4;

            if (targetTop < workTop + 6)
            {
                targetTop = cursorDip.Y + 6;
            }

            Left = Math.Max(workLeft + 6, Math.Min(targetLeft, workRight - ActualWidth - 6));
            Top = Math.Max(workTop + 6, Math.Min(targetTop, workBottom - ActualHeight - 6));
        }

        private void RefreshContent()
        {
            var s = _coordinator.Settings;
            string hotkey = HotkeyHelper.Format(s.HotkeyModifiers, s.HotkeyVirtualKey);
            HotkeyPillText.Text = hotkey.Replace(" + ", "+");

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
                RepositionNearAnchor();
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
                    RepositionNearAnchor();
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
                    RepositionNearAnchor();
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

        private void ToggleDisplaysDrawer_Click(object sender, RoutedEventArgs e)
        {
            bool expand = DisplaysDrawer.Visibility != Visibility.Visible;
            DisplaysDrawer.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
            DisplaysChevron.Data = Geometry.Parse(expand ? "M 0,4 L 4,0 L 8,4" : "M 0,0 L 4,4 L 8,0");
            if (expand)
            {
                TimerDrawer.Visibility = Visibility.Collapsed;
                TimerChevron.Data = Geometry.Parse("M 0,0 L 4,4 L 8,0");
            }
            RepositionNearAnchor();
        }

        private void ToggleTimerDrawer_Click(object sender, RoutedEventArgs e)
        {
            bool expand = TimerDrawer.Visibility != Visibility.Visible;
            TimerDrawer.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
            TimerChevron.Data = Geometry.Parse(expand ? "M 0,4 L 4,0 L 8,4" : "M 0,0 L 4,4 L 8,0");
            if (expand)
            {
                DisplaysDrawer.Visibility = Visibility.Collapsed;
                DisplaysChevron.Data = Geometry.Parse("M 0,0 L 4,4 L 8,0");
            }
            RepositionNearAnchor();
        }

        private void ScreenOffButton_Click(object sender, RoutedEventArgs e)
        {
            CloseSafe();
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
            CloseSafe();
            _coordinator.ToggleOverlay();
        }

        private void OpenMainButton_Click(object sender, RoutedEventArgs e)
        {
            CloseSafe();
            _onOpenMain?.Invoke();
        }

        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            CloseSafe();
            _onExit?.Invoke();
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            CloseSafe();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                CloseSafe();
            }
        }

        public void CloseSafe()
        {
            if (_closing) return;
            _closing = true;
            try
            {
                Close();
            }
            catch
            {
            }
        }
    }
}
