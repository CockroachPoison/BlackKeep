using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Windows.Input;
using BlackKeep.Native;

namespace BlackKeep.Models
{
    [DataContract]
    public sealed class AppSettings
    {
        [DataMember]
        public BlackoutMode DefaultMode { get; set; } = BlackoutMode.VirtualDisplayOff;

        [DataMember]
        public UnlockMode UnlockMode { get; set; } = UnlockMode.Quick;

        [DataMember]
        public uint HotkeyModifiers { get; set; } = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT;

        [DataMember]
        public uint HotkeyVirtualKey { get; set; } = 0x42; // 'B'

        [DataMember]
        public List<string> SelectedDeviceNames { get; set; } = new List<string>();

        [DataMember]
        public bool DimBrightnessOnOverlay { get; set; } = false;

        [DataMember]
        public int DimTargetPercent { get; set; } = 5;

        [DataMember]
        public bool ShowAntiBurnInClock { get; set; } = false;

        [DataMember]
        public bool TimerEnabled { get; set; } = false;

        [DataMember]
        public int TimerMinutes { get; set; } = 60;

        [DataMember]
        public TimerAction TimerAction { get; set; } = TimerAction.ExitBlackout;

        [DataMember]
        public bool MinimizeToTrayOnClose { get; set; } = true;

        [DataMember]
        public bool PinTrayMenu { get; set; } = false;

        [DataMember]
        public bool StartWithWindows { get; set; } = false;

        [DataMember]
        public UiStyle UiStyle { get; set; } = UiStyle.Miuix;

        [DataMember]
        public ThemeColorMode ThemeColorMode { get; set; } = ThemeColorMode.System;

        [DataMember]
        public string AccentColorHex { get; set; } = AccentOption.DefaultHex;

        [DataMember]
        public AppLanguage Language { get; set; } = AppLanguage.System;

        public void Normalize()
        {
            if (SelectedDeviceNames == null)
            {
                SelectedDeviceNames = new List<string>();
            }
            if (DimTargetPercent < 0) DimTargetPercent = 0;
            if (DimTargetPercent > 100) DimTargetPercent = 100;
            if (TimerMinutes < 1) TimerMinutes = 1;
            if (TimerMinutes > 1440) TimerMinutes = 1440;
            if (!HotkeyHelper.IsValidHotkey(HotkeyModifiers, HotkeyVirtualKey))
            {
                HotkeyModifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT;
                HotkeyVirtualKey = 0x42;
            }
            if (!Enum.IsDefined(typeof(BlackoutMode), DefaultMode))
            {
                DefaultMode = BlackoutMode.VirtualDisplayOff;
            }
            if (!Enum.IsDefined(typeof(UnlockMode), UnlockMode))
            {
                UnlockMode = UnlockMode.Quick;
            }
            if (!Enum.IsDefined(typeof(TimerAction), TimerAction))
            {
                TimerAction = TimerAction.ExitBlackout;
            }
            if (!Enum.IsDefined(typeof(UiStyle), UiStyle))
            {
                UiStyle = UiStyle.Miuix;
            }
            if (!Enum.IsDefined(typeof(ThemeColorMode), ThemeColorMode))
            {
                ThemeColorMode = ThemeColorMode.System;
            }
            AccentColorHex = AccentOption.NormalizeHex(AccentColorHex);
            if (!Enum.IsDefined(typeof(AppLanguage), Language))
            {
                Language = AppLanguage.System;
            }
        }
    }

    public static class HotkeyHelper
    {
        public static bool IsModifierVirtualKey(uint vk)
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

        public static bool IsValidHotkey(uint modifiers, uint virtualKey)
        {
            if (virtualKey == 0 || virtualKey > 0xFF)
            {
                return false;
            }
            if (IsModifierVirtualKey(virtualKey))
            {
                return false;
            }
            // Escape alone is reserved for exiting/canceling; allow Ctrl+Alt+Esc as emergency combo
            if (virtualKey == NativeMethods.VK_ESCAPE)
            {
                return false;
            }
            // Require at least one modifier key so normal typing isn't hijacked
            uint cleanMods = modifiers & (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT | NativeMethods.MOD_WIN);
            return cleanMods != 0;
        }

        public static string Format(uint modifiers, uint virtualKey)
        {
            var parts = new List<string>(4);
            if ((modifiers & NativeMethods.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((modifiers & NativeMethods.MOD_ALT) != 0) parts.Add("Alt");
            if ((modifiers & NativeMethods.MOD_SHIFT) != 0) parts.Add("Shift");
            if ((modifiers & NativeMethods.MOD_WIN) != 0) parts.Add("Win");

            parts.Add(FormatVirtualKey(virtualKey));
            return string.Join(" + ", parts);
        }

        public static string FormatVirtualKey(uint vk)
        {
            if (vk >= 0x30 && vk <= 0x39)
            {
                return ((char)vk).ToString();
            }
            if (vk >= 0x41 && vk <= 0x5A)
            {
                return ((char)vk).ToString();
            }
            if (vk >= 0x70 && vk <= 0x87)
            {
                return $"F{vk - 0x6F}";
            }

            switch (vk)
            {
                case 0x20: return "Space";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x1B: return "Esc";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0xC0: return "`";
                case 0xBD: return "-";
                case 0xBB: return "=";
                case 0xDB: return "[";
                case 0xDD: return "]";
                case 0xDC: return "\\";
                case 0xBA: return ";";
                case 0xDE: return "'";
                case 0xBC: return ",";
                case 0xBE: return ".";
                case 0xBF: return "/";
            }

            try
            {
                Key key = KeyInterop.KeyFromVirtualKey((int)vk);
                return key == Key.None ? $"0x{vk:X2}" : key.ToString();
            }
            catch
            {
                return $"0x{vk:X2}";
            }
        }
    }
}
