using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using BlackKeep.Models;
using BlackKeep.Views;

namespace BlackKeep.Services
{
    public sealed class BlackoutCoordinator : IDisposable
    {
        private readonly SettingsService _settingsService;
        private readonly DisplayService _displayService;
        private readonly PowerService _powerService;
        private readonly BrightnessService _brightnessService;
        private readonly HotkeyService _hotkeyService;
        private readonly KeyboardGuardService _keyboardGuard;
        private readonly AutoStartService _autoStartService;
        private readonly DisplayConfigService _displayConfigService;
        private readonly VirtualDisplayDriverService _vddService;
        private readonly ThemeService _themeService;

        private readonly List<BlackOverlayWindow> _overlays = new List<BlackOverlayWindow>();
        private readonly DispatcherTimer _sessionTimer;
        private readonly DispatcherTimer _vddEscHoldTimer;

        private DisplayTopologySnapshot _savedTopology;
        private ActiveSessionState _state = ActiveSessionState.Idle;
        private VddDriverStatus _driverStatus = new VddDriverStatus();
        private DateTime _sessionStartedUtc = DateTime.MinValue;
        private TimeSpan _timerRemaining = TimeSpan.Zero;
        private bool _disposed;

        public AppSettings Settings { get; }
        public ObservableCollection<DisplayInfo> Displays { get; } = new ObservableCollection<DisplayInfo>();
        public HotkeyService HotkeyService => _hotkeyService;
        public AutoStartService AutoStartService => _autoStartService;
        public ThemeService ThemeService => _themeService;
        public VirtualDisplayDriverService VddService => _vddService;
        public VddDriverStatus DriverStatus => _driverStatus;
        public ActiveSessionState State => _state;
        public TimeSpan Elapsed => _state == ActiveSessionState.Idle ? TimeSpan.Zero : DateTime.UtcNow - _sessionStartedUtc;
        public TimeSpan TimerRemaining => _timerRemaining;
        public bool IsGuardHookActive => _keyboardGuard.IsSwallowingKeys;

        public event EventHandler StateChanged;
        public event EventHandler Tick;
        public event EventHandler SettingsChanged;
        public event EventHandler DriverStatusChanged;

        public BlackoutCoordinator(
            SettingsService settingsService,
            DisplayService displayService,
            PowerService powerService,
            BrightnessService brightnessService,
            HotkeyService hotkeyService,
            KeyboardGuardService keyboardGuard,
            AutoStartService autoStartService,
            DisplayConfigService displayConfigService,
            VirtualDisplayDriverService vddService,
            ThemeService themeService = null)
        {
            _settingsService = settingsService;
            _displayService = displayService;
            _powerService = powerService;
            _brightnessService = brightnessService;
            _hotkeyService = hotkeyService;
            _keyboardGuard = keyboardGuard;
            _autoStartService = autoStartService;
            _displayConfigService = displayConfigService;
            _vddService = vddService;
            _themeService = themeService;

            Settings = _settingsService.Load();
            RefreshDriverStatus();
            RefreshDisplays();

            _sessionTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _sessionTimer.Tick += SessionTimer_Tick;

            _vddEscHoldTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1500)
            };
            _vddEscHoldTimer.Tick += (s, e) =>
            {
                _vddEscHoldTimer.Stop();
                if (_state == ActiveSessionState.VirtualDisplayOffActive)
                {
                    StopVirtualDisplayOff();
                }
            };

            _hotkeyService.HotkeyPressed += (s, e) => OnDispatcher(() => ToggleDefaultMode());

            _keyboardGuard.EscQuickPressed += (s, e) => OnDispatcher(() =>
            {
                if (_state == ActiveSessionState.VirtualDisplayOffActive && Settings.UnlockMode == UnlockMode.Quick)
                {
                    StopVirtualDisplayOff();
                }
            });
            _keyboardGuard.EscHoldStarted += (s, e) => OnDispatcher(() =>
            {
                if (_state == ActiveSessionState.VirtualDisplayOffActive)
                {
                    if (Settings.UnlockMode == UnlockMode.Guard)
                    {
                        _vddEscHoldTimer.Stop();
                        _vddEscHoldTimer.Start();
                    }
                    return;
                }
                foreach (var ov in _overlays) ov.NotifyEscHoldStarted();
            });
            _keyboardGuard.EscHoldCancelled += (s, e) => OnDispatcher(() =>
            {
                _vddEscHoldTimer.Stop();
                foreach (var ov in _overlays) ov.NotifyEscHoldCancelled();
            });
            _keyboardGuard.EmergencyUnlockRequested += (s, e) => OnDispatcher(() => StopActiveSession());
            _keyboardGuard.BlockedKeyPressed += (s, e) => OnDispatcher(() =>
            {
                foreach (var ov in _overlays) ov.NotifyBlockedInteraction();
            });

            _hotkeyService.Register(Settings.HotkeyModifiers, Settings.HotkeyVirtualKey);
        }

        public void RefreshDriverStatus()
        {
            _driverStatus = _vddService.GetDriverStatus();
            DriverStatusChanged?.Invoke(this, EventArgs.Empty);
        }

        public void RefreshDisplays()
        {
            var fresh = _displayService.GetDisplays();
            var savedSet = new HashSet<string>(Settings.SelectedDeviceNames ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            bool selectAll = savedSet.Count == 0;

            Displays.Clear();
            foreach (var d in fresh)
            {
                d.IsSelected = selectAll || savedSet.Contains(d.DeviceName);
                Displays.Add(d);
            }

            if (Displays.Count > 0 && Displays.All(d => !d.IsSelected))
            {
                foreach (var d in Displays)
                {
                    d.IsSelected = true;
                }
            }
        }

        public void ApplyTheme()
        {
            _themeService?.Apply(Application.Current, Settings.UiStyle, Settings.ThemeColorMode, Settings.AccentColorHex);
        }

        public void UpdateLanguage(AppLanguage language)
        {
            Settings.Language = language;
            SaveSettings();
            LocalizationService.Apply(Application.Current, language);
            foreach (var d in Displays)
            {
                d.NotifyLanguageChanged();
            }
            RefreshDriverStatus();
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        public void UpdateTheme(UiStyle style, ThemeColorMode colorMode, string accentHex)
        {
            Settings.UiStyle = style;
            Settings.ThemeColorMode = colorMode;
            Settings.AccentColorHex = AccentOption.NormalizeHex(accentHex);
            SaveSettings();
            ApplyTheme();
        }

        public void SaveSettings()
        {
            Settings.SelectedDeviceNames = Displays.Count > 0 && Displays.All(d => d.IsSelected)
                ? new List<string>()
                : Displays.Where(d => d.IsSelected).Select(d => d.DeviceName).ToList();

            _settingsService.Save(Settings);
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        public HotkeyConflictResult UpdateHotkey(uint modifiers, uint virtualKey)
        {
            var probe = _hotkeyService.ProbeHotkey(modifiers, virtualKey);
            if (probe.IsBlocked)
            {
                _hotkeyService.RegisterWithResult(Settings.HotkeyModifiers, Settings.HotkeyVirtualKey);
                SettingsChanged?.Invoke(this, EventArgs.Empty);
                return probe;
            }

            var regResult = _hotkeyService.RegisterWithResult(modifiers, virtualKey);
            if (!regResult.IsBlocked)
            {
                Settings.HotkeyModifiers = modifiers;
                Settings.HotkeyVirtualKey = virtualKey;
                SaveSettings();
                return regResult;
            }

            _hotkeyService.RegisterWithResult(Settings.HotkeyModifiers, Settings.HotkeyVirtualKey);
            SettingsChanged?.Invoke(this, EventArgs.Empty);
            return regResult;
        }

        public HotkeyConflictResult CheckCurrentHotkey()
        {
            var result = _hotkeyService.RevalidateCurrentHotkey();
            SettingsChanged?.Invoke(this, EventArgs.Empty);
            return result;
        }

        public HotkeyConflictResult ApplyRecommendedHotkey(out string appliedText)
        {
            if (_hotkeyService.FindFirstAvailableHotkey(out uint mods, out uint vk))
            {
                var result = UpdateHotkey(mods, vk);
                appliedText = !result.IsBlocked ? HotkeyHelper.Format(mods, vk) : string.Empty;
                return result;
            }

            appliedText = string.Empty;
            return HotkeyConflictResult.Conflict(
                HotkeyConflictReason.OccupiedByOtherApp,
                LocalizationService.T("ConflictNoCandidate"));
        }

        public void SelectAllDisplays()
        {
            foreach (var d in Displays) d.IsSelected = true;
            SaveSettings();
        }

        public void SelectSecondaryDisplaysOnly()
        {
            if (Displays.Count <= 1) return;
            foreach (var d in Displays)
            {
                d.IsSelected = !d.IsPrimary;
            }
            SaveSettings();
        }

        public void ToggleDisplaySelection(string deviceName)
        {
            var target = Displays.FirstOrDefault(d => string.Equals(d.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
            if (target == null) return;

            bool newValue = !target.IsSelected;
            if (!newValue && Displays.Count(d => d.IsSelected) <= 1)
            {
                return;
            }

            target.IsSelected = newValue;
            SaveSettings();
        }

        public void SetQuickTimer(bool enabled, int minutes)
        {
            Settings.TimerEnabled = enabled;
            Settings.TimerMinutes = Math.Max(1, Math.Min(1440, minutes));
            SaveSettings();

            if (_state != ActiveSessionState.Idle)
            {
                _timerRemaining = enabled ? TimeSpan.FromMinutes(Settings.TimerMinutes) : TimeSpan.Zero;
                Tick?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetDefaultMode(BlackoutMode mode)
        {
            Settings.DefaultMode = mode;
            SaveSettings();
        }

        public void SetPinTrayMenu(bool pinned)
        {
            Settings.PinTrayMenu = pinned;
            SaveSettings();
        }

        public void ToggleDefaultMode()
        {
            if (_state != ActiveSessionState.Idle)
            {
                StopActiveSession();
                return;
            }

            if (Settings.DefaultMode == BlackoutMode.Overlay)
            {
                StartOverlay();
                return;
            }

            RefreshDriverStatus();
            if (_driverStatus.IsReady)
            {
                _ = StartVirtualDisplayOffAsync();
            }
            else
            {
                StartOverlay();
            }
        }

        public void ToggleOverlay()
        {
            if (_state == ActiveSessionState.OverlayActive)
            {
                StopOverlay();
            }
            else if (_state == ActiveSessionState.VirtualDisplayOffActive)
            {
                StopVirtualDisplayOff();
            }
            else
            {
                StartOverlay();
            }
        }

        public (bool Success, string Error) StartVirtualDisplayOff()
        {
            if (_disposed) return (false, LocalizationService.T("ErrAppExiting"));

            RefreshDriverStatus();
            if (!_driverStatus.IsReady)
            {
                return (false, LocalizationService.T("ErrInstallFirst"));
            }

            if (_state == ActiveSessionState.OverlayActive)
            {
                StopOverlay();
            }
            else if (_state == ActiveSessionState.VirtualDisplayOffActive)
            {
                StopVirtualDisplayOff();
            }

            _powerService.AcquireActiveKeepAwake(keepDisplayActive: true);

            if (!_displayConfigService.SwitchToVirtualDisplayOnly(out _savedTopology, out string err))
            {
                _powerService.ReleaseAwake();
                return (false, err);
            }

            _state = ActiveSessionState.VirtualDisplayOffActive;
            _sessionStartedUtc = DateTime.UtcNow;
            _timerRemaining = Settings.TimerEnabled && Settings.TimerMinutes > 0
                ? TimeSpan.FromMinutes(Settings.TimerMinutes)
                : TimeSpan.Zero;

            // 虚拟屏模式下不拦截按键，只监听退出键和热键
            _keyboardGuard.Start(Settings.HotkeyModifiers, Settings.HotkeyVirtualKey, swallowOtherKeys: false);

            _sessionTimer.Start();
            StateChanged?.Invoke(this, EventArgs.Empty);
            Tick?.Invoke(this, EventArgs.Empty);
            return (true, string.Empty);
        }

        public void StopVirtualDisplayOff()
        {
            _vddEscHoldTimer.Stop();
            _keyboardGuard.Stop();
            _sessionTimer.Stop();

            var snapshot = _savedTopology;
            _savedTopology = null;
            _displayConfigService.RestoreTopology(snapshot);

            _powerService.ReleaseAwake();
            _timerRemaining = TimeSpan.Zero;

            if (_state != ActiveSessionState.Idle)
            {
                _state = ActiveSessionState.Idle;
                RefreshDisplays();
                StateChanged?.Invoke(this, EventArgs.Empty);
                Tick?.Invoke(this, EventArgs.Empty);
            }
        }

        public void StartOverlay(IReadOnlyList<DisplayInfo> explicitTargets = null)
        {
            if (_disposed) return;

            if (_state == ActiveSessionState.VirtualDisplayOffActive)
            {
                StopVirtualDisplayOff();
            }
            else if (_state == ActiveSessionState.OverlayActive)
            {
                StopOverlay();
            }

            RefreshDisplays();
            var targets = explicitTargets != null && explicitTargets.Count > 0
                ? explicitTargets.ToList()
                : Displays.Where(d => d.IsSelected).ToList();

            if (targets.Count == 0)
            {
                targets = Displays.ToList();
            }
            if (targets.Count == 0)
            {
                return;
            }

            bool isAllMonitors = targets.Count >= Displays.Count;
            _powerService.AcquireActiveKeepAwake(keepDisplayActive: true);

            _state = ActiveSessionState.OverlayActive;
            _sessionStartedUtc = DateTime.UtcNow;
            _timerRemaining = Settings.TimerEnabled && Settings.TimerMinutes > 0
                ? TimeSpan.FromMinutes(Settings.TimerMinutes)
                : TimeSpan.Zero;

            string hotkeyText = HotkeyHelper.Format(Settings.HotkeyModifiers, Settings.HotkeyVirtualKey);
            bool useGuard = isAllMonitors && Settings.UnlockMode == UnlockMode.Guard;

            for (int i = 0; i < targets.Count; i++)
            {
                bool isPrimaryOverlay = i == 0;
                var overlay = new BlackOverlayWindow(
                    this,
                    targets[i],
                    isPrimaryOverlay,
                    isAllMonitors,
                    Settings.UnlockMode,
                    Settings.ShowAntiBurnInClock,
                    hotkeyText);
                _overlays.Add(overlay);
                overlay.Show();
            }

            if (useGuard)
            {
                _keyboardGuard.Start(Settings.HotkeyModifiers, Settings.HotkeyVirtualKey, swallowOtherKeys: true);
            }

            if (Settings.DimBrightnessOnOverlay)
            {
                _ = _brightnessService.DimAsync(targets, isAllMonitors, Settings.DimTargetPercent);
            }

            _sessionTimer.Start();
            StateChanged?.Invoke(this, EventArgs.Empty);
            Tick?.Invoke(this, EventArgs.Empty);
        }

        public void StopOverlay()
        {
            _keyboardGuard.Stop();
            _sessionTimer.Stop();

            var toClose = _overlays.ToList();
            _overlays.Clear();
            foreach (var ov in toClose)
            {
                try
                {
                    ov.AllowClose = true;
                    ov.Close();
                }
                catch
                {
                }
            }

            _ = _brightnessService.RestoreAsync();
            _powerService.ReleaseAwake();

            _timerRemaining = TimeSpan.Zero;
            if (_state != ActiveSessionState.Idle)
            {
                _state = ActiveSessionState.Idle;
                StateChanged?.Invoke(this, EventArgs.Empty);
                Tick?.Invoke(this, EventArgs.Empty);
            }
        }

        public Task<(bool Success, string Error)> StartVirtualDisplayOffAsync()
        {
            return Task.FromResult(StartVirtualDisplayOff());
        }

        public void StopActiveSession()
        {
            if (_state == ActiveSessionState.OverlayActive)
            {
                StopOverlay();
            }
            else if (_state == ActiveSessionState.VirtualDisplayOffActive)
            {
                StopVirtualDisplayOff();
            }
        }

        public async Task<VddOperationResult> InstallVirtualDriverAsync()
        {
            var result = await _vddService.InstallAsync();
            OnDispatcher(() =>
            {
                RefreshDriverStatus();
                RefreshDisplays();
            });
            return result;
        }

        public async Task<VddOperationResult> UninstallVirtualDriverAsync()
        {
            if (_state == ActiveSessionState.VirtualDisplayOffActive)
            {
                StopVirtualDisplayOff();
            }

            var result = await _vddService.UninstallAsync();
            OnDispatcher(() =>
            {
                RefreshDriverStatus();
                RefreshDisplays();
            });
            return result;
        }

        private void SessionTimer_Tick(object sender, EventArgs e)
        {
            if (_state == ActiveSessionState.Idle)
            {
                _sessionTimer.Stop();
                return;
            }

            if (Settings.TimerEnabled && _timerRemaining > TimeSpan.Zero)
            {
                _timerRemaining = _timerRemaining - TimeSpan.FromSeconds(1);
                if (_timerRemaining <= TimeSpan.Zero)
                {
                    _timerRemaining = TimeSpan.Zero;
                    ExecuteTimerAction();
                    return;
                }
            }

            Tick?.Invoke(this, EventArgs.Empty);
        }

        private void ExecuteTimerAction()
        {
            TimerAction action = Settings.TimerAction;
            StopActiveSession();

            switch (action)
            {
                case TimerAction.Sleep:
                    _powerService.ExecuteSleep();
                    break;
                case TimerAction.Shutdown:
                    _powerService.ExecuteShutdown();
                    break;
                case TimerAction.ExitBlackout:
                case TimerAction.None:
                default:
                    break;
            }
        }

        public void EmergencyRestore()
        {
            try { _vddEscHoldTimer?.Stop(); } catch { }
            try { _keyboardGuard?.Stop(); } catch { }
            try { _sessionTimer?.Stop(); } catch { }

            if (_state == ActiveSessionState.VirtualDisplayOffActive || _savedTopology != null)
            {
                try
                {
                    var snapshot = _savedTopology;
                    _savedTopology = null;
                    _displayConfigService?.RestoreTopology(snapshot);
                }
                catch { }
            }

            try { _brightnessService?.RestoreSync(); } catch { }
            try { _powerService?.ReleaseAwake(); } catch { }
        }

        private static void OnDispatcher(Action action)
        {
            var app = Application.Current;
            if (app?.Dispatcher == null || app.Dispatcher.HasShutdownStarted)
            {
                return;
            }

            if (app.Dispatcher.CheckAccess())
            {
                action();
            }
            else
            {
                app.Dispatcher.BeginInvoke(action);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            EmergencyRestore();

            foreach (var ov in _overlays.ToList())
            {
                try
                {
                    ov.AllowClose = true;
                    ov.Close();
                }
                catch { }
            }
            _overlays.Clear();

            _keyboardGuard?.Dispose();
            _powerService?.Dispose();
        }
    }
}
