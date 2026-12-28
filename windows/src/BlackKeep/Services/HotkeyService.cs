using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using BlackKeep.Models;
using BlackKeep.Native;

namespace BlackKeep.Services
{
    public sealed class HotkeyService : IDisposable
    {
        private const int HotkeyId = 0xB1AC;
        private const int ProbeHotkeyId = 0xB1AD;
        private const int ErrorHotkeyAlreadyRegistered = 1409;
        public static readonly uint ShowMainWindowMessage = NativeMethods.RegisterWindowMessage("BlackKeep_ShowMainWindow_v1");

        private HwndSource _hwndSource;
        private IntPtr _powerNotifyHandle;
        private uint _currentModifiers;
        private uint _currentVirtualKey;
        private bool _isRegistered;
        private bool _isPaused;
        private bool _disposed;

        public IntPtr MessageWindowHandle => _hwndSource?.Handle ?? IntPtr.Zero;
        public bool IsHotkeyRegistered => _isRegistered;
        public HotkeyConflictResult LastResult { get; private set; } = HotkeyConflictResult.Available();

        public event EventHandler HotkeyPressed;
        public event EventHandler<int> DisplayPowerStateChanged;
        public event EventHandler ShowMainWindowRequested;

        public HotkeyService()
        {
            var parameters = new HwndSourceParameters("BlackKeepMessageSink")
            {
                Width = 0,
                Height = 0,
                PositionX = 0,
                PositionY = 0,
                WindowStyle = 0,
                ParentWindow = NativeMethods.HWND_MESSAGE
            };

            _hwndSource = new HwndSource(parameters);
            _hwndSource.AddHook(WndProc);

            Guid displayStateGuid = NativeMethods.GUID_CONSOLE_DISPLAY_STATE;
            _powerNotifyHandle = NativeMethods.RegisterPowerSettingNotification(
                _hwndSource.Handle,
                ref displayStateGuid,
                NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);
        }

        public bool Register(uint modifiers, uint virtualKey)
        {
            return !RegisterWithResult(modifiers, virtualKey).IsBlocked;
        }

        public HotkeyConflictResult RegisterWithResult(uint modifiers, uint virtualKey)
        {
            if (_disposed || _hwndSource == null || _hwndSource.Handle == IntPtr.Zero)
            {
                return HotkeyConflictResult.Conflict(HotkeyConflictReason.RegistrationFailed, LocalizationService.T("ConflictNotReady"));
            }

            var staticCheck = HotkeyConflictRules.EvaluateStaticConflict(modifiers, virtualKey);
            if (staticCheck.IsBlocked)
            {
                LastResult = staticCheck;
                return staticCheck;
            }

            // 每次注册前先解除暂停，确保真的调用系统检查
            _isPaused = false;
            UnregisterInternal();
            _currentModifiers = modifiers;
            _currentVirtualKey = virtualKey;

            bool registered = NativeMethods.RegisterHotKey(
                _hwndSource.Handle,
                HotkeyId,
                modifiers | NativeMethods.MOD_NOREPEAT,
                virtualKey);

            if (registered)
            {
                _isRegistered = true;
                LastResult = staticCheck.HasWarning
                    ? staticCheck
                    : HotkeyConflictResult.Available(LocalizationService.T("HotkeyOk"));
                return LastResult;
            }

            int err = Marshal.GetLastWin32Error();
            _isRegistered = false;
            LastResult = err == ErrorHotkeyAlreadyRegistered
                ? HotkeyConflictResult.Conflict(HotkeyConflictReason.OccupiedByOtherApp, LocalizationService.T("ConflictOccupied"), err)
                : HotkeyConflictResult.Conflict(HotkeyConflictReason.RegistrationFailed, LocalizationService.Format("ConflictRegFailed", err), err);
            return LastResult;
        }

        public HotkeyConflictResult ProbeHotkey(uint modifiers, uint virtualKey)
        {
            if (_disposed || _hwndSource == null || _hwndSource.Handle == IntPtr.Zero)
            {
                return HotkeyConflictResult.Conflict(HotkeyConflictReason.RegistrationFailed, LocalizationService.T("ConflictNotReady"));
            }

            var staticCheck = HotkeyConflictRules.EvaluateStaticConflict(modifiers, virtualKey);
            if (staticCheck.IsBlocked)
            {
                return staticCheck;
            }

            if (_isRegistered && _currentModifiers == modifiers && _currentVirtualKey == virtualKey)
            {
                return staticCheck.HasWarning
                    ? staticCheck
                    : HotkeyConflictResult.Available(LocalizationService.T("HotkeyOk"));
            }

            bool ok = NativeMethods.RegisterHotKey(
                _hwndSource.Handle,
                ProbeHotkeyId,
                modifiers | NativeMethods.MOD_NOREPEAT,
                virtualKey);

            if (ok)
            {
                NativeMethods.UnregisterHotKey(_hwndSource.Handle, ProbeHotkeyId);
                return staticCheck.HasWarning
                    ? staticCheck
                    : HotkeyConflictResult.Available(LocalizationService.T("HotkeyAvailable"));
            }

            int err = Marshal.GetLastWin32Error();
            return err == ErrorHotkeyAlreadyRegistered
                ? HotkeyConflictResult.Conflict(HotkeyConflictReason.OccupiedByOtherApp, LocalizationService.T("ConflictOccupied"), err)
                : HotkeyConflictResult.Conflict(HotkeyConflictReason.RegistrationFailed, LocalizationService.Format("ConflictProbeFailed", err), err);
        }

        public HotkeyConflictResult RevalidateCurrentHotkey()
        {
            if (_isRegistered)
            {
                var staticCheck = HotkeyConflictRules.EvaluateStaticConflict(_currentModifiers, _currentVirtualKey);
                LastResult = staticCheck.HasWarning
                    ? staticCheck
                    : HotkeyConflictResult.Available(LocalizationService.T("HotkeyOk"));
                return LastResult;
            }

            return RegisterWithResult(_currentModifiers, _currentVirtualKey);
        }

        public bool FindFirstAvailableHotkey(out uint modifiers, out uint virtualKey)
        {
            foreach (var candidate in HotkeyConflictRules.RecommendedCandidates)
            {
                var probe = ProbeHotkey(candidate.Modifiers, candidate.VirtualKey);
                if (probe.IsAvailable)
                {
                    modifiers = candidate.Modifiers;
                    virtualKey = candidate.VirtualKey;
                    return true;
                }
            }

            modifiers = 0;
            virtualKey = 0;
            return false;
        }

        public void PauseHotkey()
        {
            _isPaused = true;
            UnregisterInternal();
        }

        public bool ResumeHotkey()
        {
            if (!_isPaused && _isRegistered)
            {
                return true;
            }

            _isPaused = false;
            if (_currentVirtualKey != 0 && _currentModifiers != 0)
            {
                return !RegisterWithResult(_currentModifiers, _currentVirtualKey).IsBlocked;
            }
            return false;
        }

        private void UnregisterInternal()
        {
            if (_isRegistered && _hwndSource != null && _hwndSource.Handle != IntPtr.Zero)
            {
                NativeMethods.UnregisterHotKey(_hwndSource.Handle, HotkeyId);
            }
            _isRegistered = false;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                handled = true;
                HotkeyPressed?.Invoke(this, EventArgs.Empty);
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WM_POWERBROADCAST && wParam.ToInt32() == NativeMethods.PBT_POWERSETTINGCHANGE && lParam != IntPtr.Zero)
            {
                try
                {
                    var setting = Marshal.PtrToStructure<NativeMethods.POWERBROADCAST_SETTING>(lParam);
                    if (setting.PowerSetting == NativeMethods.GUID_CONSOLE_DISPLAY_STATE)
                    {
                        DisplayPowerStateChanged?.Invoke(this, setting.Data);
                    }
                }
                catch
                {
                    // Ignore malformed broadcast payload
                }
                return IntPtr.Zero;
            }

            if (ShowMainWindowMessage != 0 && msg == (int)ShowMainWindowMessage)
            {
                handled = true;
                ShowMainWindowRequested?.Invoke(this, EventArgs.Empty);
                return IntPtr.Zero;
            }

            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            UnregisterInternal();

            if (_powerNotifyHandle != IntPtr.Zero)
            {
                NativeMethods.UnregisterPowerSettingNotification(_powerNotifyHandle);
                _powerNotifyHandle = IntPtr.Zero;
            }

            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource.Dispose();
                _hwndSource = null;
            }
        }
    }
}
