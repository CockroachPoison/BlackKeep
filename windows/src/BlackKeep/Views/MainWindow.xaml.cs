using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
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
    public partial class MainWindow : Window
    {
        private static readonly Geometry MoonGeometry = Geometry.Parse("M 12,3 A 9,9 0 1 0 21,12 A 7,7 0 0 1 12,3 Z");
        private static readonly Geometry CheckCircleGeometry = Geometry.Parse("M 12,2 A 10,10 0 1 0 22,12 A 10,10 0 0 0 12,2 Z M 10,16.5 L 5.8,12.3 L 7.2,10.9 L 10,13.7 L 16.8,6.9 L 18.2,8.3 Z");

        private readonly BlackoutCoordinator _coordinator;
        private readonly List<(AccentOption Option, Border Ring, Ellipse Dot)> _swatches = new List<(AccentOption, Border, Ellipse)>();
        private bool _forceExit;
        private bool _isLoadingUi;
        private bool _isRecordingHotkey;
        private bool _suppressFocusLostRestore;
        private string _transientHotkeyMessage;
        private HotkeyConflictLevel _transientHotkeyLevel;
        private bool _hasTransientHotkeyFeedback;
        private bool _transientShowSuggest;
        private bool _isDriverBusy;
        private string _driverFeedbackMessage;
        private bool _driverFeedbackIsError;
        private int _activeTabIndex; // 0 = Home, 1 = Settings

        public MainWindow(BlackoutCoordinator coordinator)
        {
            InitializeComponent();
            _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));

            var icon = AppIconFactory.CreateWpfIcon();
            if (icon != null)
            {
                Icon = icon;
            }

            DisplaysItemsControl.ItemsSource = _coordinator.Displays;
            BuildAccentSwatches();

            _coordinator.StateChanged += (s, e) => UpdateStatusUi();
            _coordinator.Tick += (s, e) => UpdateStatusUi();
            _coordinator.SettingsChanged += (s, e) => SyncUiFromSettings();
            _coordinator.DriverStatusChanged += (s, e) => UpdateDriverUi();

            if (_coordinator.ThemeService != null)
            {
                _coordinator.ThemeService.ThemeChanged += (s, palette) => ApplyVisualStyle(palette);
            }
            LocalizationService.LanguageChanged += (s, e) => RefreshLocalizedText();

            SyncUiFromSettings();
            ApplyVisualStyle(_coordinator.ThemeService?.CurrentPalette);
            UpdateDriverUi();
            UpdateStatusUi();
            UpdateDisplayHints();
            SwitchTab(0);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            AppIconFactory.ApplyWindowIcons(hwnd);
            SyncTitleBarTheme(_coordinator.ThemeService?.CurrentPalette);
        }

        private void SyncTitleBarTheme(ThemePalette palette)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            NativeMethods.ApplyFramelessWindowTheme(hwnd, palette?.IsDark ?? true);
        }

        private void ApplyVisualStyle(ThemePalette palette)
        {
            if (palette == null) return;

            SyncTitleBarTheme(palette);

            bool isMaterial = palette.UiStyle == UiStyle.Material;
            QuickStyleButton.Content = isMaterial ? "Material" : "Miuix";

            MiuixWatermarkIcon.Visibility = isMaterial ? Visibility.Collapsed : Visibility.Visible;
            MaterialRingsCanvas.Visibility = isMaterial ? Visibility.Visible : Visibility.Collapsed;

            HeroStatusTitle.FontSize = isMaterial ? 28 : 25;
            HeroStatusTitle.FontWeight = isMaterial ? FontWeights.Black : FontWeights.SemiBold;

            var switchStyle = FindResource(isMaterial ? "MaterialToggleSwitch" : "MiuixToggleSwitch") as Style;
            if (switchStyle != null)
            {
                TimerEnabledSwitch.Style = switchStyle;
                DimBrightnessSwitch.Style = switchStyle;
                AntiBurnInClockSwitch.Style = switchStyle;
                MinimizeToTraySwitch.Style = switchStyle;
                StartWithWindowsSwitch.Style = switchStyle;
            }

            UpdateAccentSwatchSelection();
            UpdateDriverUi();
            UpdateNavVisuals();
            UpdateStatusUi();
        }

        private void BuildAccentSwatches()
        {
            AccentSwatchesPanel.Children.Clear();
            _swatches.Clear();

            foreach (var option in AccentOption.Presets)
            {
                var captured = option;
                Color swatchColor = ThemeService.ParseHex(option.Hex);

                var ring = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(15),
                    BorderThickness = new Thickness(2),
                    BorderBrush = Brushes.Transparent,
                    Margin = new Thickness(0, 0, 10, 6),
                    Padding = new Thickness(2),
                    Cursor = Cursors.Hand,
                    ToolTip = LocalizationService.T(option.NameKey)
                };

                var dot = new Ellipse
                {
                    Fill = new SolidColorBrush(swatchColor),
                    Width = 22,
                    Height = 22
                };

                ring.Child = dot;
                ring.MouseLeftButtonDown += (s, e) =>
                {
                    _coordinator.UpdateTheme(
                        _coordinator.Settings.UiStyle,
                        _coordinator.Settings.ThemeColorMode,
                        captured.Hex);
                };

                _swatches.Add((option, ring, dot));
                AccentSwatchesPanel.Children.Add(ring);
            }
        }

        private void UpdateAccentSwatchSelection()
        {
            string activeHex = AccentOption.NormalizeHex(_coordinator.Settings.AccentColorHex);
            AccentNameText.Text = AccentOption.GetDisplayName(activeHex);

            var activeRingBrush = TryFindResource("Theme.Accent") as Brush ?? Brushes.Gray;
            foreach (var item in _swatches)
            {
                bool selected = string.Equals(item.Option.Hex, activeHex, StringComparison.OrdinalIgnoreCase);
                item.Ring.BorderBrush = selected ? activeRingBrush : Brushes.Transparent;
                item.Dot.Width = selected ? 20 : 22;
                item.Dot.Height = selected ? 20 : 22;
            }
        }

        private void SwitchTab(int tabIndex)
        {
            _activeTabIndex = tabIndex;
            HomePagePanel.Visibility = tabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            SettingsPagePanel.Visibility = tabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            PageTitleText.Text = tabIndex == 0 ? "BlackKeep" : LocalizationService.T("PageTitleSettings");
            UpdateNavVisuals();
        }

        private void RefreshLocalizedText()
        {
            PageTitleText.Text = _activeTabIndex == 0 ? "BlackKeep" : LocalizationService.T("PageTitleSettings");
            foreach (var item in _swatches)
            {
                item.Ring.ToolTip = LocalizationService.T(item.Option.NameKey);
            }
            _hasTransientHotkeyFeedback = false;
            SyncUiFromSettings();
            UpdateDriverUi();
            UpdateStatusUi();
        }

        private void UpdateNavVisuals()
        {
            var activeBg = TryFindResource("Theme.AccentContainer") as Brush ?? Brushes.Transparent;
            var activeFg = TryFindResource("Theme.OnAccentContainer") as Brush ?? Brushes.White;
            var inactiveFg = TryFindResource("Theme.TextSecondary") as Brush ?? Brushes.Gray;

            bool homeActive = _activeTabIndex == 0;
            NavHomeButton.Background = homeActive ? activeBg : Brushes.Transparent;
            NavHomeLabel.Foreground = homeActive ? activeFg : inactiveFg;
            NavHomeLabel.FontWeight = homeActive ? FontWeights.SemiBold : FontWeights.Medium;
            NavHomeIcon.Stroke = homeActive ? activeFg : inactiveFg;

            bool settingsActive = _activeTabIndex == 1;
            NavSettingsButton.Background = settingsActive ? activeBg : Brushes.Transparent;
            NavSettingsLabel.Foreground = settingsActive ? activeFg : inactiveFg;
            NavSettingsLabel.FontWeight = settingsActive ? FontWeights.SemiBold : FontWeights.Medium;
            NavSettingsIcon.Stroke = settingsActive ? activeFg : inactiveFg;
        }

        public void ForceClose()
        {
            _forceExit = true;
            Close();
        }

        public void RestoreFromTray()
        {
            if (!IsVisible)
            {
                Show();
            }
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Activate();
            Focus();
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.SetForegroundWindow(hwnd);
            }
        }

        private void SyncUiFromSettings()
        {
            _isLoadingUi = true;
            try
            {
                var s = _coordinator.Settings;

                StyleMiuixRadio.IsChecked = s.UiStyle == UiStyle.Miuix;
                StyleMaterialRadio.IsChecked = s.UiStyle == UiStyle.Material;

                ColorSystemRadio.IsChecked = s.ThemeColorMode == ThemeColorMode.System;
                ColorLightRadio.IsChecked = s.ThemeColorMode == ThemeColorMode.Light;
                ColorDarkRadio.IsChecked = s.ThemeColorMode == ThemeColorMode.Dark;
                ColorPureBlackRadio.IsChecked = s.ThemeColorMode == ThemeColorMode.PureBlack;

                LangSystemRadio.IsChecked = s.Language == AppLanguage.System;
                LangZhRadio.IsChecked = s.Language == AppLanguage.ZhCn;
                LangEnRadio.IsChecked = s.Language == AppLanguage.EnUs;

                ModeVirtualOffRadio.IsChecked = s.DefaultMode == BlackoutMode.VirtualDisplayOff;
                ModeOverlayRadio.IsChecked = s.DefaultMode == BlackoutMode.Overlay;
                VirtualDefaultBadge.Visibility = s.DefaultMode == BlackoutMode.VirtualDisplayOff ? Visibility.Visible : Visibility.Collapsed;
                OverlayDefaultBadge.Visibility = s.DefaultMode == BlackoutMode.Overlay ? Visibility.Visible : Visibility.Collapsed;

                UnlockQuickRadio.IsChecked = s.UnlockMode == UnlockMode.Quick;
                UnlockGuardRadio.IsChecked = s.UnlockMode == UnlockMode.Guard;

                string hotkeyText = HotkeyHelper.Format(s.HotkeyModifiers, s.HotkeyVirtualKey);
                if (!_isRecordingHotkey)
                {
                    HotkeyBox.Text = hotkeyText;
                    HotkeyBox.Foreground = TryFindResource("Theme.Accent") as Brush ?? Brushes.DeepSkyBlue;
                    RefreshHotkeyFeedbackUi();
                }

                TimerEnabledSwitch.IsChecked = s.TimerEnabled;
                TimerOptionsPanel.Visibility = s.TimerEnabled ? Visibility.Visible : Visibility.Collapsed;
                SyncTimerPresetUi(s.TimerMinutes);
                SyncTimerActionUi(s.TimerAction);

                DimBrightnessSwitch.IsChecked = s.DimBrightnessOnOverlay;
                AntiBurnInClockSwitch.IsChecked = s.ShowAntiBurnInClock;
                MinimizeToTraySwitch.IsChecked = s.MinimizeToTrayOnClose;
                StartWithWindowsSwitch.IsChecked = _coordinator.AutoStartService.IsEnabled();

                SummaryBlackoutModeText.Text = s.DefaultMode == BlackoutMode.Overlay
                    ? LocalizationService.T("ModeOverlay")
                    : LocalizationService.T("ModeVirtualOff");
                SummaryUnlockText.Text = s.UnlockMode == UnlockMode.Guard
                    ? LocalizationService.T("UnlockGuard")
                    : LocalizationService.T("UnlockQuick");
                if (!_coordinator.HotkeyService.IsHotkeyRegistered)
                {
                    SummaryHotkeyText.Text = LocalizationService.Format("HotkeyConflictTag", hotkeyText);
                    SummaryHotkeyText.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                }
                else
                {
                    SummaryHotkeyText.Text = hotkeyText;
                    SummaryHotkeyText.Foreground = TryFindResource("Theme.TextPrimary") as Brush ?? Brushes.White;
                }
                SummaryTimerText.Text = s.TimerEnabled
                    ? LocalizationService.Format("SummaryTimerFormat", s.TimerMinutes, FormatTimerAction(s.TimerAction))
                    : LocalizationService.T("StatusOff");

                UpdateAccentSwatchSelection();
                UpdateDisplayHints();
                UpdateStatusUi();
            }
            finally
            {
                _isLoadingUi = false;
            }
        }

        private static string FormatTimerAction(TimerAction action)
        {
            switch (action)
            {
                case TimerAction.Sleep: return LocalizationService.T("ActionSleep");
                case TimerAction.Shutdown: return LocalizationService.T("ActionShutdown");
                default: return LocalizationService.T("ActionExit");
            }
        }

        private void SyncTimerPresetUi(int minutes)
        {
            string targetTag = minutes.ToString();
            ComboBoxItem matched = null;
            foreach (var obj in TimerPresetCombo.Items)
            {
                if (obj is ComboBoxItem item && string.Equals(item.Tag?.ToString(), targetTag, StringComparison.Ordinal))
                {
                    matched = item;
                    break;
                }
            }

            if (matched != null)
            {
                TimerPresetCombo.SelectedItem = matched;
                CustomMinutesRow.Visibility = Visibility.Collapsed;
            }
            else
            {
                TimerPresetCombo.SelectedIndex = TimerPresetCombo.Items.Count - 1;
                CustomMinutesBox.Text = minutes.ToString();
                CustomMinutesRow.Visibility = Visibility.Visible;
            }
        }

        private void SyncTimerActionUi(TimerAction action)
        {
            string tag = action.ToString();
            foreach (var obj in TimerActionCombo.Items)
            {
                if (obj is ComboBoxItem item && string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal))
                {
                    TimerActionCombo.SelectedItem = item;
                    return;
                }
            }
            TimerActionCombo.SelectedIndex = 0;
        }

        private void UpdateDisplayHints()
        {
            int total = _coordinator.Displays.Count;
            int selected = _coordinator.Displays.Count(d => d.IsSelected);
            SelectSecondaryButton.IsEnabled = total > 1;
            PartialHintText.Visibility = (total > 1 && selected > 0 && selected < total)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void UpdateStatusUi()
        {
            var state = _coordinator.State;
            var s = _coordinator.Settings;
            string hotkeyText = HotkeyHelper.Format(s.HotkeyModifiers, s.HotkeyVirtualKey);

            if (state == ActiveSessionState.Idle)
            {
                HeroCard.Background = TryFindResource("Theme.HeroIdleBg") as Brush;
                HeroStatusTitle.Foreground = TryFindResource("Theme.HeroIdleFg") as Brush;
                HeroStatusSubtitle.Foreground = TryFindResource("Theme.HeroIdleSubFg") as Brush;
                MiuixWatermarkPath.Fill = TryFindResource("Theme.HeroIdleDecor") as Brush;
                MiuixWatermarkPath.Data = MoonGeometry;
                SetRingsBrush("Theme.HeroIdleDecor");

                ModeTagBorder.Visibility = Visibility.Collapsed;

                if (!_coordinator.HotkeyService.IsHotkeyRegistered)
                {
                    ExtraTagBorder.Visibility = Visibility.Visible;
                    ExtraTagBorder.Background = TryFindResource("Theme.DangerBg") as Brush;
                    ExtraTagText.Foreground = TryFindResource("Theme.DangerFg") as Brush;
                    ExtraTagText.Text = LocalizationService.T("TagHotkeyConflict");
                }
                else if (s.TimerEnabled)
                {
                    ExtraTagBorder.Visibility = Visibility.Visible;
                    ExtraTagBorder.Background = TryFindResource("Theme.ElevatedBg") as Brush;
                    ExtraTagText.Foreground = TryFindResource("Theme.TextSecondary") as Brush;
                    ExtraTagText.Text = LocalizationService.Format("TagTimer", s.TimerMinutes);
                }
                else
                {
                    ExtraTagBorder.Visibility = Visibility.Collapsed;
                }

                HeroStatusTitle.Text = LocalizationService.T("StatusIdle");
                HeroStatusSubtitle.Text = LocalizationService.Format("VersionLine", hotkeyText);
                StopActiveButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                HeroCard.Background = TryFindResource("Theme.HeroActiveBg") as Brush;
                HeroStatusTitle.Foreground = TryFindResource("Theme.HeroActiveFg") as Brush;
                HeroStatusSubtitle.Foreground = TryFindResource("Theme.HeroActiveSubFg") as Brush;
                MiuixWatermarkPath.Fill = TryFindResource("Theme.HeroActiveDecor") as Brush;
                MiuixWatermarkPath.Data = CheckCircleGeometry;
                SetRingsBrush("Theme.HeroActiveDecor");

                ModeTagBorder.Visibility = Visibility.Visible;
                ModeTagBorder.Background = TryFindResource("Theme.HeroTagBg") as Brush;
                ModeTagText.Foreground = TryFindResource("Theme.HeroTagFg") as Brush;
                ModeTagText.Text = state == ActiveSessionState.OverlayActive
                    ? LocalizationService.T("ModeOverlay")
                    : LocalizationService.T("ModeVirtualOff");

                bool showGuard = (state == ActiveSessionState.OverlayActive || state == ActiveSessionState.VirtualDisplayOffActive)
                    && s.UnlockMode == UnlockMode.Guard;
                ExtraTagBorder.Visibility = showGuard ? Visibility.Visible : Visibility.Collapsed;
                ExtraTagBorder.Background = TryFindResource("Theme.SecondaryContainer") as Brush;
                ExtraTagText.Foreground = TryFindResource("Theme.OnSecondaryContainer") as Brush;
                ExtraTagText.Text = LocalizationService.T("TagGuard");

                HeroStatusTitle.Text = LocalizationService.T("StatusWorking");
                if (s.TimerEnabled && _coordinator.TimerRemaining > TimeSpan.Zero)
                {
                    var r = _coordinator.TimerRemaining;
                    string remainStr = $"{(int)r.TotalHours:D2}:{r.Minutes:D2}:{r.Seconds:D2}";
                    HeroStatusSubtitle.Text = LocalizationService.Format("RemainingTime", remainStr, FormatTimerAction(s.TimerAction));
                }
                else
                {
                    var e = _coordinator.Elapsed;
                    string elapsedStr = $"{(int)e.TotalHours:D2}:{e.Minutes:D2}:{e.Seconds:D2}";
                    HeroStatusSubtitle.Text = LocalizationService.Format("ElapsedTime", elapsedStr);
                }

                StopActiveButton.Visibility = Visibility.Visible;
            }
        }

        private void SetRingsBrush(string resourceKey)
        {
            var brush = TryFindResource(resourceKey) as Brush;
            if (brush == null) return;
            foreach (var child in MaterialRingsCanvas.Children)
            {
                if (child is Ellipse ellipse)
                {
                    if (ellipse.Fill != null) ellipse.Fill = brush;
                    if (ellipse.Stroke != null) ellipse.Stroke = brush;
                }
            }
        }

        private void NavHomeButton_Click(object sender, RoutedEventArgs e) => SwitchTab(0);
        private void NavSettingsButton_Click(object sender, RoutedEventArgs e) => SwitchTab(1);
        private void GoToSettingsButton_Click(object sender, RoutedEventArgs e) => SwitchTab(1);

        private void QuickStyleButton_Click(object sender, RoutedEventArgs e)
        {
            var next = _coordinator.Settings.UiStyle == UiStyle.Miuix
                ? UiStyle.Material
                : UiStyle.Miuix;
            _coordinator.UpdateTheme(next, _coordinator.Settings.ThemeColorMode, _coordinator.Settings.AccentColorHex);
        }

        private void LanguageOption_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;

            AppLanguage lang = AppLanguage.System;
            if (LangZhRadio.IsChecked == true) lang = AppLanguage.ZhCn;
            else if (LangEnRadio.IsChecked == true) lang = AppLanguage.EnUs;

            _coordinator.UpdateLanguage(lang);
        }

        private void ThemeOption_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;

            UiStyle style = StyleMaterialRadio.IsChecked == true ? UiStyle.Material : UiStyle.Miuix;
            ThemeColorMode mode = ThemeColorMode.System;
            if (ColorLightRadio.IsChecked == true) mode = ThemeColorMode.Light;
            else if (ColorDarkRadio.IsChecked == true) mode = ThemeColorMode.Dark;
            else if (ColorPureBlackRadio.IsChecked == true) mode = ThemeColorMode.PureBlack;

            _coordinator.UpdateTheme(style, mode, _coordinator.Settings.AccentColorHex);
        }

        private void StartOverlayButton_Click(object sender, RoutedEventArgs e) => _coordinator.StartOverlay();

        private void StartVirtualOffButton_Click(object sender, RoutedEventArgs e)
        {
            var res = _coordinator.StartVirtualDisplayOff();
            if (!res.Success)
            {
                _driverFeedbackMessage = res.Error;
                _driverFeedbackIsError = true;
                UpdateDriverUi();
            }
        }

        private async void InstallVddButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isDriverBusy) return;
            _isDriverBusy = true;
            _driverFeedbackMessage = LocalizationService.T("VddInstalling");
            _driverFeedbackIsError = false;
            UpdateDriverUi();

            var res = await _coordinator.InstallVirtualDriverAsync();

            _isDriverBusy = false;
            _driverFeedbackMessage = res.Message;
            _driverFeedbackIsError = !res.Success;
            UpdateDriverUi();
        }

        private async void UninstallVddButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isDriverBusy) return;
            _isDriverBusy = true;
            _driverFeedbackMessage = LocalizationService.T("VddUninstalling");
            _driverFeedbackIsError = false;
            UpdateDriverUi();

            var res = await _coordinator.UninstallVirtualDriverAsync();

            _isDriverBusy = false;
            _driverFeedbackMessage = res.Message;
            _driverFeedbackIsError = !res.Success;
            UpdateDriverUi();
        }

        private void UpdateDriverUi()
        {
            var status = _coordinator.DriverStatus;
            VddStatusBadgeText.Text = status.SummaryText;

            if (status.IsReady)
            {
                VddStatusBadge.Background = TryFindResource("Theme.AccentContainer") as Brush;
                VddStatusBadgeText.Foreground = TryFindResource("Theme.OnAccentContainer") as Brush;
            }
            else if (status.State == VddDriverState.InstalledDisabled)
            {
                VddStatusBadge.Background = TryFindResource("Theme.DangerBg") as Brush;
                VddStatusBadgeText.Foreground = TryFindResource("Theme.DangerFg") as Brush;
            }
            else
            {
                VddStatusBadge.Background = TryFindResource("Theme.ElevatedBg") as Brush;
                VddStatusBadgeText.Foreground = TryFindResource("Theme.TextSecondary") as Brush;
            }

            if (!string.IsNullOrWhiteSpace(_driverFeedbackMessage))
            {
                VddStatusSubText.Text = _driverFeedbackMessage;
                VddStatusSubText.Foreground = _driverFeedbackIsError
                    ? new SolidColorBrush(Color.FromRgb(220, 38, 38))
                    : TryFindResource("Theme.TextSecondary") as Brush ?? Brushes.Gray;
            }
            else
            {
                VddStatusSubText.Text = status.IsReady
                    ? LocalizationService.T("VddSubReady")
                    : LocalizationService.T("VddSubNotInstalled");
                VddStatusSubText.Foreground = TryFindResource("Theme.TextSecondary") as Brush ?? Brushes.Gray;
            }

            InstallVddButton.IsEnabled = !_isDriverBusy;
            InstallVddButton.Content = status.IsInstalled
                ? LocalizationService.T("BtnReinstallDriver")
                : LocalizationService.T("BtnInstallDriver");
            UninstallVddButton.IsEnabled = !_isDriverBusy && status.IsInstalled;
        }

        private void MinimizeWindowButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void StopActiveButton_Click(object sender, RoutedEventArgs e) => _coordinator.StopActiveSession();

        private void SelectAllDisplays_Click(object sender, RoutedEventArgs e)
        {
            _coordinator.SelectAllDisplays();
            UpdateDisplayHints();
        }

        private void SelectSecondaryDisplays_Click(object sender, RoutedEventArgs e)
        {
            _coordinator.SelectSecondaryDisplaysOnly();
            UpdateDisplayHints();
        }

        private void RefreshDisplays_Click(object sender, RoutedEventArgs e)
        {
            _coordinator.RefreshDisplays();
            UpdateDisplayHints();
        }

        private void DisplayTile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string deviceName)
            {
                _coordinator.ToggleDisplaySelection(deviceName);
                UpdateDisplayHints();
            }
        }

        private void BlackoutMode_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;
            _coordinator.SetDefaultMode(ModeOverlayRadio.IsChecked == true
                ? BlackoutMode.Overlay
                : BlackoutMode.VirtualDisplayOff);
        }

        private void UnlockMode_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;
            _coordinator.Settings.UnlockMode = UnlockGuardRadio.IsChecked == true
                ? UnlockMode.Guard
                : UnlockMode.Quick;
            _coordinator.SaveSettings();
        }

        private void HotkeyBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _isRecordingHotkey = true;
            _hasTransientHotkeyFeedback = false;
            _coordinator.HotkeyService.PauseHotkey();
            HotkeyBox.Text = LocalizationService.T("HotkeyPressHint");
            HotkeyBox.Foreground = new SolidColorBrush(Color.FromRgb(217, 119, 6));
            HotkeyStatusText.Text = LocalizationService.T("HotkeyRecordTip");
            HotkeyStatusText.Foreground = TryFindResource("Theme.TextSecondary") as Brush ?? Brushes.Gray;
            SuggestHotkeyButton.Visibility = Visibility.Collapsed;
            HotkeyStatusRow.Visibility = Visibility.Visible;
        }

        private void HotkeyBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_suppressFocusLostRestore)
            {
                _suppressFocusLostRestore = false;
                return;
            }
            if (!_isRecordingHotkey) return;
            _isRecordingHotkey = false;
            _coordinator.HotkeyService.ResumeHotkey();
            SyncUiFromSettings();
        }

        private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!_isRecordingHotkey) return;
            e.Handled = true;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                Keyboard.ClearFocus();
                return;
            }

            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            if (HotkeyHelper.IsModifierVirtualKey(vk))
            {
                return;
            }

            ModifierKeys mods = Keyboard.Modifiers;
            uint winMods = 0;
            if ((mods & ModifierKeys.Control) != 0) winMods |= NativeMethods.MOD_CONTROL;
            if ((mods & ModifierKeys.Alt) != 0) winMods |= NativeMethods.MOD_ALT;
            if ((mods & ModifierKeys.Shift) != 0) winMods |= NativeMethods.MOD_SHIFT;
            if ((mods & ModifierKeys.Windows) != 0) winMods |= NativeMethods.MOD_WIN;

            string triedCombo = HotkeyHelper.Format(winMods, vk);
            var result = _coordinator.UpdateHotkey(winMods, vk);

            _isRecordingHotkey = false;
            _suppressFocusLostRestore = true;

            if (result.IsBlocked)
            {
                ShowHotkeyResult(result, triedCombo, showSuggest: true);
            }
            else if (result.HasWarning)
            {
                ShowHotkeyResult(result, triedCombo, showSuggest: true);
            }
            else
            {
                ShowHotkeyResult(result, triedCombo, showSuggest: false);
            }

            SyncUiFromSettings();
            Keyboard.ClearFocus();
        }

        private void CheckHotkeyButton_Click(object sender, RoutedEventArgs e)
        {
            string currentCombo = HotkeyHelper.Format(
                _coordinator.Settings.HotkeyModifiers,
                _coordinator.Settings.HotkeyVirtualKey);
            var result = _coordinator.CheckCurrentHotkey();
            ShowHotkeyResult(result, currentCombo, showSuggest: !result.IsAvailable);
            SyncUiFromSettings();
        }

        private void SuggestHotkeyButton_Click(object sender, RoutedEventArgs e)
        {
            var result = _coordinator.ApplyRecommendedHotkey(out string applied);
            if (!result.IsBlocked)
            {
                _hasTransientHotkeyFeedback = true;
                _transientHotkeyLevel = HotkeyConflictLevel.Available;
                _transientHotkeyMessage = LocalizationService.Format("HotkeySwitched", applied);
                _transientShowSuggest = false;
            }
            else
            {
                ShowHotkeyResult(result, string.Empty, showSuggest: false);
            }
            SyncUiFromSettings();
        }

        private void ShowHotkeyResult(HotkeyConflictResult result, string comboText, bool showSuggest)
        {
            if (result == null) return;

            _hasTransientHotkeyFeedback = true;
            _transientHotkeyLevel = result.Level;
            _transientShowSuggest = showSuggest;

            string prefix = string.IsNullOrWhiteSpace(comboText) ? string.Empty : $"{comboText} ";
            switch (result.Level)
            {
                case HotkeyConflictLevel.Conflict:
                    _transientHotkeyMessage = LocalizationService.Format("HotkeyConflictPrefix", prefix, result.Message);
                    break;
                case HotkeyConflictLevel.Warning:
                    _transientHotkeyMessage = LocalizationService.Format("HotkeyWarningPrefix", prefix, result.Message);
                    break;
                default:
                    _transientHotkeyMessage = string.IsNullOrWhiteSpace(comboText)
                        ? result.Message
                        : $"{comboText} · {result.Message}";
                    break;
            }

            RefreshHotkeyFeedbackUi();
        }

        private void RefreshHotkeyFeedbackUi()
        {
            if (_hasTransientHotkeyFeedback)
            {
                HotkeyStatusText.Text = _transientHotkeyMessage;
                HotkeyStatusText.Foreground = GetHotkeyLevelBrush(_transientHotkeyLevel);
                SuggestHotkeyButton.Visibility = _transientShowSuggest ? Visibility.Visible : Visibility.Collapsed;
                HotkeyStatusRow.Visibility = Visibility.Visible;
                return;
            }

            var last = _coordinator.HotkeyService.LastResult;
            if (!_coordinator.HotkeyService.IsHotkeyRegistered)
            {
                string msg = last != null && !string.IsNullOrWhiteSpace(last.Message)
                    ? last.Message
                    : LocalizationService.T("ConflictOccupied");
                HotkeyStatusText.Text = LocalizationService.Format("HotkeyConflictPrefix", string.Empty, msg);
                HotkeyStatusText.Foreground = GetHotkeyLevelBrush(HotkeyConflictLevel.Conflict);
                SuggestHotkeyButton.Visibility = Visibility.Visible;
                HotkeyStatusRow.Visibility = Visibility.Visible;
            }
            else if (last != null && last.HasWarning)
            {
                HotkeyStatusText.Text = LocalizationService.Format("HotkeyWarningPrefix", string.Empty, last.Message);
                HotkeyStatusText.Foreground = GetHotkeyLevelBrush(HotkeyConflictLevel.Warning);
                SuggestHotkeyButton.Visibility = Visibility.Visible;
                HotkeyStatusRow.Visibility = Visibility.Visible;
            }
            else
            {
                SuggestHotkeyButton.Visibility = Visibility.Collapsed;
                HotkeyStatusRow.Visibility = Visibility.Collapsed;
            }
        }

        private static Brush GetHotkeyLevelBrush(HotkeyConflictLevel level)
        {
            switch (level)
            {
                case HotkeyConflictLevel.Conflict:
                    return new SolidColorBrush(Color.FromRgb(220, 38, 38));
                case HotkeyConflictLevel.Warning:
                    return new SolidColorBrush(Color.FromRgb(217, 119, 6));
                default:
                    return new SolidColorBrush(Color.FromRgb(22, 163, 74));
            }
        }

        private void TimerPresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingUi) return;

            if (TimerPresetCombo.SelectedItem is ComboBoxItem item)
            {
                string tag = item.Tag?.ToString();
                if (string.Equals(tag, "custom", StringComparison.Ordinal))
                {
                    CustomMinutesRow.Visibility = Visibility.Visible;
                    CustomMinutesBox.Text = _coordinator.Settings.TimerMinutes.ToString();
                    CustomMinutesBox.Focus();
                    CustomMinutesBox.SelectAll();
                }
                else if (int.TryParse(tag, out int minutes))
                {
                    CustomMinutesRow.Visibility = Visibility.Collapsed;
                    _coordinator.Settings.TimerMinutes = minutes;
                    _coordinator.SaveSettings();
                }
            }
        }

        private void CustomMinutesBox_LostFocus(object sender, RoutedEventArgs e) => CommitCustomMinutes();

        private void CustomMinutesBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitCustomMinutes();
                Keyboard.ClearFocus();
            }
        }

        private void CommitCustomMinutes()
        {
            if (_isLoadingUi) return;
            if (int.TryParse(CustomMinutesBox.Text?.Trim(), out int minutes))
            {
                int clamped = Math.Max(1, Math.Min(1440, minutes));
                CustomMinutesBox.Text = clamped.ToString();
                _coordinator.Settings.TimerMinutes = clamped;
                _coordinator.SaveSettings();
            }
            else
            {
                CustomMinutesBox.Text = _coordinator.Settings.TimerMinutes.ToString();
            }
        }

        private void TimerSetting_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;

            _coordinator.Settings.TimerEnabled = TimerEnabledSwitch.IsChecked == true;
            TimerOptionsPanel.Visibility = _coordinator.Settings.TimerEnabled ? Visibility.Visible : Visibility.Collapsed;
            if (TimerActionCombo.SelectedItem is ComboBoxItem actionItem
                && Enum.TryParse(actionItem.Tag?.ToString(), out TimerAction parsed))
            {
                _coordinator.Settings.TimerAction = parsed;
            }
            _coordinator.SaveSettings();
        }

        private void OptionSwitch_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;

            _coordinator.Settings.DimBrightnessOnOverlay = DimBrightnessSwitch.IsChecked == true;
            _coordinator.Settings.ShowAntiBurnInClock = AntiBurnInClockSwitch.IsChecked == true;
            _coordinator.Settings.MinimizeToTrayOnClose = MinimizeToTraySwitch.IsChecked == true;
            _coordinator.SaveSettings();
        }

        private void StartWithWindowsSwitch_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;

            bool enable = StartWithWindowsSwitch.IsChecked == true;
            _coordinator.AutoStartService.SetEnabled(enable);
            _coordinator.Settings.StartWithWindows = _coordinator.AutoStartService.IsEnabled();
            _coordinator.SaveSettings();
        }

        private void HideToTrayButton_Click(object sender, RoutedEventArgs e) => Hide();

        private void OpenChannelButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://t.me/CockroachPoison")
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                // 系统无法打开外部链接时忽略
            }
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (!_forceExit && _coordinator.Settings.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            _coordinator.EmergencyRestore();
            if (!_forceExit)
            {
                Application.Current?.Shutdown(0);
            }
        }
    }
}
