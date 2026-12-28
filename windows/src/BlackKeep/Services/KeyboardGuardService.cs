using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using BlackKeep.Native;

namespace BlackKeep.Services
{
    public sealed class KeyboardGuardService : IDisposable
    {
        // 存住回调引用，避免被垃圾回收导致闪退
        private readonly NativeMethods.LowLevelKeyboardProc _hookProc;
        private IntPtr _hookHandle = IntPtr.Zero;
        private uint _allowedHotkeyModifiers;
        private uint _allowedHotkeyVk;
        private bool _swallowOtherKeys = true;
        private bool _escHeld;
        private DateTime _lastBlockedNotifyUtc = DateTime.MinValue;
        private bool _disposed;

        public bool IsActive => _hookHandle != IntPtr.Zero;
        public bool IsSwallowingKeys => IsActive && _swallowOtherKeys;

        public event EventHandler EscQuickPressed;
        public event EventHandler EscHoldStarted;
        public event EventHandler EscHoldCancelled;
        public event EventHandler EmergencyUnlockRequested;
        public event EventHandler BlockedKeyPressed;

        public KeyboardGuardService()
        {
            _hookProc = HookCallback;
        }

        public void Start(uint allowedHotkeyModifiers, uint allowedHotkeyVk, bool swallowOtherKeys = true)
        {
            if (_disposed) return;
            Stop();

            _allowedHotkeyModifiers = allowedHotkeyModifiers;
            _allowedHotkeyVk = allowedHotkeyVk;
            _swallowOtherKeys = swallowOtherKeys;
            _escHeld = false;

            using (var process = Process.GetCurrentProcess())
            using (var module = process.MainModule)
            {
                IntPtr moduleHandle = NativeMethods.GetModuleHandle(module?.ModuleName);
                _hookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _hookProc, moduleHandle, 0);
            }
        }

        public void Stop()
        {
            _escHeld = false;
            if (_hookHandle != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hookHandle);
                _hookHandle = IntPtr.Zero;
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && lParam != IntPtr.Zero)
            {
                try
                {
                    int message = wParam.ToInt32();
                    bool isKeyDown = message == NativeMethods.WM_KEYDOWN || message == NativeMethods.WM_SYSKEYDOWN;
                    bool isKeyUp = message == NativeMethods.WM_KEYUP || message == NativeMethods.WM_SYSKEYUP;

                    if (isKeyDown || isKeyUp)
                    {
                        var kb = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
                        uint vk = kb.vkCode;

                        bool ctrlDown = IsKeyPressed(NativeMethods.VK_CONTROL);
                        bool altDown = IsKeyPressed(NativeMethods.VK_MENU);
                        bool shiftDown = IsKeyPressed(NativeMethods.VK_SHIFT);
                        bool winDown = IsKeyPressed(NativeMethods.VK_LWIN) || IsKeyPressed(NativeMethods.VK_RWIN);

                        // 紧急退出键 Ctrl + Alt + Esc 始终放行
                        if (isKeyDown && vk == NativeMethods.VK_ESCAPE && ctrlDown && altDown)
                        {
                            EmergencyUnlockRequested?.Invoke(this, EventArgs.Empty);
                            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                        }

                        // 放行用户设置的全局快捷键
                        if (MatchesAllowedHotkey(vk, ctrlDown, altDown, shiftDown, winDown))
                        {
                            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                        }

                        // Allow modifier keys themselves to pass through
                        if (IsModifierKey(vk))
                        {
                            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                        }

                        // Track Esc press/hold
                        if (vk == NativeMethods.VK_ESCAPE)
                        {
                            if (isKeyDown && !_escHeld)
                            {
                                _escHeld = true;
                                EscQuickPressed?.Invoke(this, EventArgs.Empty);
                                EscHoldStarted?.Invoke(this, EventArgs.Empty);
                            }
                            else if (isKeyUp && _escHeld)
                            {
                                _escHeld = false;
                                EscHoldCancelled?.Invoke(this, EventArgs.Empty);
                            }
                            return _swallowOtherKeys ? new IntPtr(1) : NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                        }

                        // 虚拟屏关屏时不吞按键，让后台软件正常响应
                        if (!_swallowOtherKeys)
                        {
                            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                        }

                        // Swallow other keys while guarded in full-screen overlay mode
                        if (isKeyDown)
                        {
                            var now = DateTime.UtcNow;
                            if ((now - _lastBlockedNotifyUtc).TotalSeconds >= 2.0)
                            {
                                _lastBlockedNotifyUtc = now;
                                BlockedKeyPressed?.Invoke(this, EventArgs.Empty);
                            }
                        }

                        return new IntPtr(1);
                    }
                }
                catch
                {
                    return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                }
            }

            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        private bool MatchesAllowedHotkey(uint vk, bool ctrl, bool alt, bool shift, bool win)
        {
            if (_allowedHotkeyVk == 0 || vk != _allowedHotkeyVk)
            {
                return false;
            }

            bool needCtrl = (_allowedHotkeyModifiers & NativeMethods.MOD_CONTROL) != 0;
            bool needAlt = (_allowedHotkeyModifiers & NativeMethods.MOD_ALT) != 0;
            bool needShift = (_allowedHotkeyModifiers & NativeMethods.MOD_SHIFT) != 0;
            bool needWin = (_allowedHotkeyModifiers & NativeMethods.MOD_WIN) != 0;

            return ctrl == needCtrl && alt == needAlt && shift == needShift && win == needWin;
        }

        private static bool IsModifierKey(uint vk)
        {
            return vk == NativeMethods.VK_CONTROL
                || vk == NativeMethods.VK_LCONTROL
                || vk == NativeMethods.VK_RCONTROL
                || vk == NativeMethods.VK_MENU
                || vk == NativeMethods.VK_LMENU
                || vk == NativeMethods.VK_RMENU
                || vk == NativeMethods.VK_SHIFT
                || vk == NativeMethods.VK_LSHIFT
                || vk == NativeMethods.VK_RSHIFT
                || vk == NativeMethods.VK_LWIN
                || vk == NativeMethods.VK_RWIN;
        }

        private static bool IsKeyPressed(int vk)
        {
            return (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}
