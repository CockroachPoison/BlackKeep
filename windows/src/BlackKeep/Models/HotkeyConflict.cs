using System.Collections.Generic;
using BlackKeep.Native;
using BlackKeep.Services;

namespace BlackKeep.Models
{
    public enum HotkeyConflictLevel
    {
        Available = 0,
        Warning = 1,
        Conflict = 2
    }

    public enum HotkeyConflictReason
    {
        None = 0,
        InvalidFormat = 1,
        ReservedEmergency = 2,
        SystemReserved = 3,
        CommonAppShortcut = 4,
        OccupiedByOtherApp = 5,
        RegistrationFailed = 6
    }

    public sealed class HotkeyConflictResult
    {
        public HotkeyConflictLevel Level { get; set; }
        public HotkeyConflictReason Reason { get; set; }
        public string Message { get; set; } = string.Empty;
        public int Win32Error { get; set; }

        public bool IsBlocked => Level == HotkeyConflictLevel.Conflict;
        public bool HasWarning => Level == HotkeyConflictLevel.Warning;
        public bool IsAvailable => Level == HotkeyConflictLevel.Available;

        public static HotkeyConflictResult Available(string message = null)
        {
            return new HotkeyConflictResult
            {
                Level = HotkeyConflictLevel.Available,
                Reason = HotkeyConflictReason.None,
                Message = message ?? LocalizationService.T("HotkeyAvailable")
            };
        }

        public static HotkeyConflictResult Warning(HotkeyConflictReason reason, string message)
        {
            return new HotkeyConflictResult
            {
                Level = HotkeyConflictLevel.Warning,
                Reason = reason,
                Message = message
            };
        }

        public static HotkeyConflictResult Conflict(HotkeyConflictReason reason, string message, int win32Error = 0)
        {
            return new HotkeyConflictResult
            {
                Level = HotkeyConflictLevel.Conflict,
                Reason = reason,
                Message = message,
                Win32Error = win32Error
            };
        }
    }

    // 常见系统/应用快捷键冲突规则
    public static class HotkeyConflictRules
    {
        private const uint ModifierMask = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT | NativeMethods.MOD_WIN;

        public static readonly IReadOnlyList<(uint Modifiers, uint VirtualKey)> RecommendedCandidates =
            new List<(uint Modifiers, uint VirtualKey)>
            {
                (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x42),   // Ctrl + Alt + B
                (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x4B),   // Ctrl + Alt + K
                (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x48),   // Ctrl + Alt + H
                (NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT, 0x42), // Ctrl + Shift + B
                (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x78),   // Ctrl + Alt + F9
                (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x79),   // Ctrl + Alt + F10
                (NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT, 0x78), // Ctrl + Shift + F9
                (NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT, 0x42)      // Alt + Shift + B
            };

        public static HotkeyConflictResult EvaluateStaticConflict(uint modifiers, uint virtualKey)
        {
            uint mods = modifiers & ModifierMask;

            if (mods == (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT) && virtualKey == NativeMethods.VK_ESCAPE)
            {
                return HotkeyConflictResult.Conflict(
                    HotkeyConflictReason.ReservedEmergency,
                    LocalizationService.T("ConflictEmergency"));
            }

            // 先检查含 Esc / Delete 的系统键，提示更准确
            if (mods == (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT) && virtualKey == 0x2E)
            {
                return HotkeyConflictResult.Conflict(HotkeyConflictReason.SystemReserved, LocalizationService.T("ConflictSystemSafe"));
            }
            if (mods == (NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT) && virtualKey == NativeMethods.VK_ESCAPE)
            {
                return HotkeyConflictResult.Conflict(HotkeyConflictReason.SystemReserved, LocalizationService.T("ConflictTaskMgr"));
            }

            if (!HotkeyHelper.IsValidHotkey(mods, virtualKey))
            {
                return HotkeyConflictResult.Conflict(
                    HotkeyConflictReason.InvalidFormat,
                    LocalizationService.T("ConflictInvalid"));
            }

            if (mods == NativeMethods.MOD_ALT && virtualKey == 0x09)
            {
                return HotkeyConflictResult.Conflict(HotkeyConflictReason.SystemReserved, LocalizationService.T("ConflictAltTab"));
            }
            if (mods == NativeMethods.MOD_ALT && virtualKey == 0x73)
            {
                return HotkeyConflictResult.Conflict(HotkeyConflictReason.SystemReserved, LocalizationService.T("ConflictAltF4"));
            }
            if (mods == NativeMethods.MOD_WIN && virtualKey == 0x4C)
            {
                return HotkeyConflictResult.Conflict(HotkeyConflictReason.SystemReserved, LocalizationService.T("ConflictWinL"));
            }

            // 常用编辑快捷键
            if (mods == NativeMethods.MOD_CONTROL)
            {
                string labelKey = null;
                switch (virtualKey)
                {
                    case 0x43: labelKey = "ConflictCopy"; break;
                    case 0x56: labelKey = "ConflictPaste"; break;
                    case 0x58: labelKey = "ConflictCut"; break;
                    case 0x5A: labelKey = "ConflictUndo"; break;
                    case 0x41: labelKey = "ConflictSelectAll"; break;
                    case 0x53: labelKey = "ConflictSave"; break;
                }
                if (labelKey != null)
                {
                    return HotkeyConflictResult.Conflict(
                        HotkeyConflictReason.SystemReserved,
                        LocalizationService.Format("ConflictCommonEdit", LocalizationService.T(labelKey)));
                }
            }

            // 可能会撞车的快捷键，仅提醒不阻止
            if (virtualKey == 0x20)
            {
                if (mods == NativeMethods.MOD_CONTROL)
                {
                    return HotkeyConflictResult.Warning(HotkeyConflictReason.CommonAppShortcut, LocalizationService.T("WarnIme"));
                }
                if (mods == NativeMethods.MOD_SHIFT)
                {
                    return HotkeyConflictResult.Warning(HotkeyConflictReason.CommonAppShortcut, LocalizationService.T("WarnFullWidth"));
                }
                if (mods == NativeMethods.MOD_ALT)
                {
                    return HotkeyConflictResult.Warning(HotkeyConflictReason.CommonAppShortcut, LocalizationService.T("WarnWinMenu"));
                }
            }

            if (mods == NativeMethods.MOD_CONTROL)
            {
                switch (virtualKey)
                {
                    case 0x57:
                    case 0x54:
                    case 0x4E:
                    case 0x46:
                    case 0x52:
                    case 0x50:
                    case 0x59:
                        return HotkeyConflictResult.Warning(
                            HotkeyConflictReason.CommonAppShortcut,
                            LocalizationService.T("WarnCommonApp"));
                }
            }

            if (mods == (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT) && virtualKey == 0x41)
            {
                return HotkeyConflictResult.Warning(HotkeyConflictReason.CommonAppShortcut, LocalizationService.T("WarnScreenshot"));
            }
            if (mods == NativeMethods.MOD_ALT && virtualKey == 0x41)
            {
                return HotkeyConflictResult.Warning(HotkeyConflictReason.CommonAppShortcut, LocalizationService.T("WarnWechatShot"));
            }

            return HotkeyConflictResult.Available();
        }
    }
}
