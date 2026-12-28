using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using BlackKeep.Models;

namespace BlackKeep.Services
{
    // 多语言切换服务：把词条写入资源字典，界面无需重启即可刷新
    public static class LocalizationService
    {
        private static readonly Dictionary<string, string> ZhCn = new Dictionary<string, string>
        {
            // 顶部与导航
            ["NavHome"] = "主页",
            ["NavSettings"] = "设置",
            ["PageTitleSettings"] = "设置",
            ["TipSwitchStyle"] = "切换 Miuix / Material 风格",
            ["TipMinimize"] = "最小化",
            ["TipClose"] = "关闭",

            // 主页状态卡
            ["TagGuard"] = "防误触",
            ["TagHotkeyConflict"] = "快捷键冲突",
            ["TagTimer"] = "定时 {0}m",
            ["ModeOverlay"] = "纯黑遮罩",
            ["ModeVirtualOff"] = "虚拟屏关屏",
            ["StatusIdle"] = "待机中",
            ["StatusWorking"] = "工作中",
            ["VersionLine"] = "版本 1.0.0 · {0}",
            ["RemainingTime"] = "剩余 {0} · {1}",
            ["ElapsedTime"] = "已运行 {0}",
            ["BtnStop"] = "停止",

            // 主页功能卡片
            ["TileScreenOff"] = "关闭屏幕",
            ["TileScreenOffSub"] = "关屏后继续运行",
            ["TileOverlay"] = "纯黑遮罩",
            ["TileOverlaySub"] = "纯黑盖住屏幕",

            // 虚拟显示器卡片
            ["VddTitle"] = "虚拟显示器",
            ["DriverInstalled"] = "已安装",
            ["DriverDisabled"] = "已禁用",
            ["DriverNotInstalled"] = "未安装",
            ["VddSubReady"] = "关屏后软件继续跑",
            ["VddSubNotInstalled"] = "先安装驱动才能关屏",
            ["VddInstalling"] = "正在安装驱动...",
            ["VddUninstalling"] = "正在卸载驱动...",
            ["BtnInstallDriver"] = "安装驱动",
            ["BtnReinstallDriver"] = "重新安装",
            ["BtnUninstallDriver"] = "卸载驱动",

            // 显示器列表
            ["SectionDisplays"] = "显示器",
            ["BtnAll"] = "全部",
            ["BtnSecondaryOnly"] = "仅副屏",
            ["BtnRefresh"] = "刷新",
            ["DisplayTitle"] = "显示器 {0}",
            ["Primary"] = "主屏",
            ["Secondary"] = "副屏",
            ["PartialHint"] = "未选中的屏幕可正常使用",

            // 配置概览
            ["SectionSummary"] = "当前设置",
            ["LabelUnlockMode"] = "解锁方式",
            ["LabelHotkey"] = "全局快捷键",
            ["LabelTimer"] = "定时任务",
            ["UnlockQuick"] = "轻触退出",
            ["UnlockGuard"] = "长按 Esc",
            ["StatusOff"] = "已关闭",
            ["SummaryTimerFormat"] = "{0} 分钟 · {1}",
            ["HotkeyConflictTag"] = "{0} · 冲突",

            // 设置 - 外观与语言
            ["SectionAppearance"] = "外观",
            ["LabelUiStyle"] = "界面风格",
            ["LabelColorMode"] = "颜色模式",
            ["ColorSystem"] = "跟随系统",
            ["ColorLight"] = "浅色",
            ["ColorDark"] = "深色",
            ["ColorPureBlack"] = "纯黑",
            ["LabelAccent"] = "强调色",
            ["LabelLanguage"] = "语言",
            ["LangSystem"] = "跟随系统",
            ["LangZh"] = "简体中文",
            ["LangEn"] = "English",

            // 强调色名称
            ["AccentSakura"] = "樱花",
            ["AccentBlue"] = "蓝色",
            ["AccentTeal"] = "青绿",
            ["AccentGreen"] = "绿色",
            ["AccentPurple"] = "紫色",
            ["AccentOrange"] = "橙色",
            ["AccentRed"] = "红色",
            ["AccentSlate"] = "灰蓝",

            // 设置 - 控制
            ["SectionControl"] = "控制",
            ["LabelBlackoutMode"] = "熄屏方式",
            ["BlackoutModeDesc"] = "快捷键触发时默认使用",
            ["TagDefault"] = "默认",
            ["UnlockDesc"] = "长按 Esc 只在全屏时生效",
            ["HotkeyDesc"] = "点击右侧按下新键",
            ["BtnCheck"] = "检测",
            ["TipCheckHotkey"] = "检查快捷键是否冲突",
            ["BtnSuggestHotkey"] = "换个可用按键",
            ["HotkeyPressHint"] = "请按下组合键...",
            ["HotkeyRecordTip"] = "需带 Ctrl / Alt / Shift / Win，Esc 取消",
            ["HotkeySwitched"] = "已改为 {0} · 无冲突",
            ["HotkeyConflictPrefix"] = "冲突 · {0}{1}",
            ["HotkeyWarningPrefix"] = "已生效 · {0}{1}",
            ["HotkeyOk"] = "已生效 · 无冲突",
            ["HotkeyAvailable"] = "无冲突",

            // 快捷键冲突原因
            ["ConflictEmergency"] = "与紧急退出键冲突",
            ["ConflictInvalid"] = "至少需要一个修饰键，不能单用 Esc",
            ["ConflictSystemSafe"] = "与系统安全键冲突",
            ["ConflictTaskMgr"] = "与任务管理器键冲突",
            ["ConflictAltTab"] = "与切换窗口键冲突",
            ["ConflictAltF4"] = "与关闭窗口键冲突",
            ["ConflictWinL"] = "与锁屏键冲突",
            ["ConflictCommonEdit"] = "与常用键（{0}）冲突，请改用 Ctrl + Alt",
            ["ConflictCopy"] = "复制",
            ["ConflictPaste"] = "粘贴",
            ["ConflictCut"] = "剪切",
            ["ConflictUndo"] = "撤销",
            ["ConflictSelectAll"] = "全选",
            ["ConflictSave"] = "保存",
            ["WarnIme"] = "可能与输入法切换冲突",
            ["WarnFullWidth"] = "可能与全角半角切换冲突",
            ["WarnWinMenu"] = "可能与窗口菜单冲突",
            ["WarnCommonApp"] = "可能与常用软件冲突，建议用 Ctrl + Alt",
            ["WarnScreenshot"] = "可能与截图快捷键冲突",
            ["WarnWechatShot"] = "可能与微信截图冲突",
            ["ConflictOccupied"] = "已被其他程序占用",
            ["ConflictRegFailed"] = "注册失败 (错误码 {0})",
            ["ConflictProbeFailed"] = "检测失败 (错误码 {0})",
            ["ConflictNotReady"] = "窗口未准备好",
            ["ConflictNoCandidate"] = "常用按键都被占用了，请手动录制",

            // 定时任务
            ["TimerDesc"] = "到点自动执行",
            ["Preset30"] = "30 分钟",
            ["Preset60"] = "60 分钟",
            ["Preset120"] = "120 分钟",
            ["Preset180"] = "180 分钟",
            ["PresetCustom"] = "自定义",
            ["ActionExit"] = "解除黑屏",
            ["ActionSleep"] = "睡眠",
            ["ActionShutdown"] = "关机",
            ["LabelDuration"] = "时长",
            ["LabelMinutesRange"] = "分钟 (1–1440)",

            // 设置 - 常规
            ["SectionGeneral"] = "常规",
            ["LabelDim"] = "降低亮度",
            ["DimDesc"] = "遮罩时变暗，退出还原",
            ["LabelClock"] = "屏保时钟",
            ["ClockDesc"] = "微光显示时间并换位置",
            ["LabelTray"] = "最小化到托盘",
            ["TrayDesc"] = "点关闭时缩到右下角",
            ["LabelAutoStart"] = "开机自启",
            ["AutoStartDesc"] = "开机后在托盘启动",

            // 设置 - 关于
            ["SectionAbout"] = "关于",
            ["AboutVersion"] = "1.0.0",
            ["LabelEmergencyExit"] = "紧急退出",
            ["LabelChannel"] = "Telegram 频道",

            // 遮罩层
            ["OverlayHoldEsc"] = "按住 Esc 解锁",
            ["OverlayHintQuick"] = "按 Esc、双击或 {0} 退出",
            ["OverlayHintGuard"] = "长按 Esc 或按 {0} 退出",
            ["OverlayElapsed"] = "已挂机 {0}",

            // 托盘菜单
            ["TrayScreenOff"] = "关闭屏幕 ({0})",
            ["TrayRestoreScreen"] = "恢复屏幕 ({0})",
            ["TrayOverlay"] = "纯黑遮罩",
            ["TrayStopOverlay"] = "停止遮罩",
            ["TrayDisplays"] = "显示器",
            ["TrayTimer"] = "定时任务",
            ["TrayTimerOff"] = "关闭",
            ["TrayTimerHours"] = "{0} 小时",
            ["TrayOpen"] = "打开主界面",
            ["TrayExit"] = "退出",
            ["TrayPin"] = "锁定不收起",
            ["TrayPinned"] = "已锁定，点击取消",
            ["TrayClose"] = "收起菜单",
            ["TrayTipIdle"] = "BlackKeep · 待机中",
            ["TrayTipOverlay"] = "BlackKeep · 遮罩中",
            ["TrayTipVirtualOff"] = "BlackKeep · 关屏中",

            // 驱动与运行错误提示
            ["ErrAppExiting"] = "软件正在退出",
            ["ErrInstallFirst"] = "请先安装虚拟显示器驱动",
            ["ErrQueryDisplay"] = "读取显示器信息失败",
            ["ErrNoVirtualOutput"] = "没找到虚拟屏幕，请重装驱动或重启",
            ["ErrSwitchVirtual"] = "切换虚拟屏失败 (错误码 {0})",
            ["ErrNoExePath"] = "找不到程序路径",
            ["ErrUacCancelled"] = "已取消管理员授权",
            ["ErrStartAdmin"] = "启动授权窗口失败：{0}",
            ["ErrAdminProcess"] = "无法启动授权进程",
            ["ErrOpDone"] = "已完成",
            ["ErrOpFailed"] = "操作失败 (退出码 {0})",
            ["ErrReadResult"] = "读取结果失败",
            ["ErrMissingInf"] = "驱动包缺少 MttVDD.inf",
            ["ErrMissingZip"] = "未找到内置驱动包",
            ["ErrCreateNode"] = "创建虚拟设备失败 (错误码 {0})",
            ["ErrInstallCode"] = "安装失败 (错误码 {0})",
            ["MsgInstalledReboot"] = "已安装，重启后生效",
            ["MsgInstalledReady"] = "驱动已安装",
            ["ErrInstallEx"] = "安装出错：{0}",
            ["MsgUninstalled"] = "驱动已卸载",
            ["ErrUninstallEx"] = "卸载出错：{0}",
            ["ErrUnexpected"] = "遇到错误，已恢复系统设置。\n\n{0}"
        };

        private static readonly Dictionary<string, string> EnUs = new Dictionary<string, string>
        {
            // Top bar & navigation
            ["NavHome"] = "Home",
            ["NavSettings"] = "Settings",
            ["PageTitleSettings"] = "Settings",
            ["TipSwitchStyle"] = "Switch Miuix / Material style",
            ["TipMinimize"] = "Minimize",
            ["TipClose"] = "Close",

            // Home hero card
            ["TagGuard"] = "Guard",
            ["TagHotkeyConflict"] = "Key conflict",
            ["TagTimer"] = "Timer {0}m",
            ["ModeOverlay"] = "Black Overlay",
            ["ModeVirtualOff"] = "Virtual Off",
            ["StatusIdle"] = "Idle",
            ["StatusWorking"] = "Active",
            ["VersionLine"] = "v1.0.0 · {0}",
            ["RemainingTime"] = "Left {0} · {1}",
            ["ElapsedTime"] = "Running {0}",
            ["BtnStop"] = "Stop",

            // Home action tiles
            ["TileScreenOff"] = "Screen Off",
            ["TileScreenOffSub"] = "Keep apps running",
            ["TileOverlay"] = "Black Overlay",
            ["TileOverlaySub"] = "Pure black cover",

            // Virtual display card
            ["VddTitle"] = "Virtual Display",
            ["DriverInstalled"] = "Installed",
            ["DriverDisabled"] = "Disabled",
            ["DriverNotInstalled"] = "Not installed",
            ["VddSubReady"] = "Apps keep running when off",
            ["VddSubNotInstalled"] = "Install driver first",
            ["VddInstalling"] = "Installing driver...",
            ["VddUninstalling"] = "Removing driver...",
            ["BtnInstallDriver"] = "Install",
            ["BtnReinstallDriver"] = "Reinstall",
            ["BtnUninstallDriver"] = "Uninstall",

            // Display list
            ["SectionDisplays"] = "Displays",
            ["BtnAll"] = "All",
            ["BtnSecondaryOnly"] = "Secondary",
            ["BtnRefresh"] = "Refresh",
            ["DisplayTitle"] = "Display {0}",
            ["Primary"] = "Primary",
            ["Secondary"] = "Secondary",
            ["PartialHint"] = "Unselected screens stay usable",

            // Summary card
            ["SectionSummary"] = "Overview",
            ["LabelUnlockMode"] = "Unlock",
            ["LabelHotkey"] = "Shortcut",
            ["LabelTimer"] = "Timer",
            ["UnlockQuick"] = "Tap / Esc",
            ["UnlockGuard"] = "Hold Esc",
            ["StatusOff"] = "Off",
            ["SummaryTimerFormat"] = "{0} min · {1}",
            ["HotkeyConflictTag"] = "{0} · Conflict",

            // Settings - Appearance & Language
            ["SectionAppearance"] = "Appearance",
            ["LabelUiStyle"] = "UI Style",
            ["LabelColorMode"] = "Color Mode",
            ["ColorSystem"] = "System",
            ["ColorLight"] = "Light",
            ["ColorDark"] = "Dark",
            ["ColorPureBlack"] = "Black",
            ["LabelAccent"] = "Accent",
            ["LabelLanguage"] = "Language",
            ["LangSystem"] = "System",
            ["LangZh"] = "简体中文",
            ["LangEn"] = "English",

            // Accent names
            ["AccentSakura"] = "Sakura",
            ["AccentBlue"] = "Blue",
            ["AccentTeal"] = "Teal",
            ["AccentGreen"] = "Green",
            ["AccentPurple"] = "Purple",
            ["AccentOrange"] = "Orange",
            ["AccentRed"] = "Red",
            ["AccentSlate"] = "Slate",

            // Settings - Control
            ["SectionControl"] = "Control",
            ["LabelBlackoutMode"] = "Screen-Off Mode",
            ["BlackoutModeDesc"] = "Default mode for global shortcut",
            ["TagDefault"] = "Default",
            ["UnlockDesc"] = "Hold Esc applies to full screen",
            ["HotkeyDesc"] = "Click to set shortcut",
            ["BtnCheck"] = "Check",
            ["TipCheckHotkey"] = "Check for shortcut conflicts",
            ["BtnSuggestHotkey"] = "Use free key",
            ["HotkeyPressHint"] = "Press keys...",
            ["HotkeyRecordTip"] = "Use Ctrl / Alt / Shift / Win, Esc cancels",
            ["HotkeySwitched"] = "Set to {0} · Ready",
            ["HotkeyConflictPrefix"] = "Conflict · {0}{1}",
            ["HotkeyWarningPrefix"] = "Active · {0}{1}",
            ["HotkeyOk"] = "Active · Ready",
            ["HotkeyAvailable"] = "Available",

            // Hotkey conflict messages
            ["ConflictEmergency"] = "Matches emergency exit key",
            ["ConflictInvalid"] = "Add Ctrl/Alt/Shift/Win (not Esc alone)",
            ["ConflictSystemSafe"] = "Reserved by Windows",
            ["ConflictTaskMgr"] = "Matches Task Manager shortcut",
            ["ConflictAltTab"] = "Matches window switcher",
            ["ConflictAltF4"] = "Matches close window shortcut",
            ["ConflictWinL"] = "Matches lock screen shortcut",
            ["ConflictCommonEdit"] = "Matches common key ({0}), use Ctrl + Alt",
            ["ConflictCopy"] = "Copy",
            ["ConflictPaste"] = "Paste",
            ["ConflictCut"] = "Cut",
            ["ConflictUndo"] = "Undo",
            ["ConflictSelectAll"] = "Select All",
            ["ConflictSave"] = "Save",
            ["WarnIme"] = "May clash with input method",
            ["WarnFullWidth"] = "May clash with IME width toggle",
            ["WarnWinMenu"] = "May clash with window menu",
            ["WarnCommonApp"] = "Common app key, Ctrl + Alt is safer",
            ["WarnScreenshot"] = "May clash with screenshot tool",
            ["WarnWechatShot"] = "May clash with WeChat screenshot",
            ["ConflictOccupied"] = "Already used by another app",
            ["ConflictRegFailed"] = "Failed to register (code {0})",
            ["ConflictProbeFailed"] = "Check failed (code {0})",
            ["ConflictNotReady"] = "Window not ready",
            ["ConflictNoCandidate"] = "Preset keys are busy, record your own",

            // Timer
            ["TimerDesc"] = "Run action when timer ends",
            ["Preset30"] = "30 min",
            ["Preset60"] = "60 min",
            ["Preset120"] = "120 min",
            ["Preset180"] = "180 min",
            ["PresetCustom"] = "Custom",
            ["ActionExit"] = "Restore",
            ["ActionSleep"] = "Sleep",
            ["ActionShutdown"] = "Shut down",
            ["LabelDuration"] = "Length",
            ["LabelMinutesRange"] = "min (1–1440)",

            // Settings - General
            ["SectionGeneral"] = "General",
            ["LabelDim"] = "Dim Screen",
            ["DimDesc"] = "Dim while active, restore on exit",
            ["LabelClock"] = "Clock",
            ["ClockDesc"] = "Dim clock that shifts position",
            ["LabelTray"] = "Minimize to Tray",
            ["TrayDesc"] = "Hide to tray when closed",
            ["LabelAutoStart"] = "Launch at Login",
            ["AutoStartDesc"] = "Start quietly in tray",

            // Settings - About
            ["SectionAbout"] = "About",
            ["AboutVersion"] = "1.0.0",
            ["LabelEmergencyExit"] = "Emergency Exit",
            ["LabelChannel"] = "Telegram Channel",

            // Overlay
            ["OverlayHoldEsc"] = "Hold Esc to unlock",
            ["OverlayHintQuick"] = "Press Esc, double-click, or {0}",
            ["OverlayHintGuard"] = "Hold Esc or press {0}",
            ["OverlayElapsed"] = "Elapsed {0}",

            // Tray menu
            ["TrayScreenOff"] = "Screen Off ({0})",
            ["TrayRestoreScreen"] = "Restore Screen ({0})",
            ["TrayOverlay"] = "Black Overlay",
            ["TrayStopOverlay"] = "Stop Overlay",
            ["TrayDisplays"] = "Displays",
            ["TrayTimer"] = "Timer",
            ["TrayTimerOff"] = "Off",
            ["TrayTimerHours"] = "{0} h",
            ["TrayOpen"] = "Open",
            ["TrayExit"] = "Exit",
            ["TrayPin"] = "Pin open",
            ["TrayPinned"] = "Pinned (click to unpin)",
            ["TrayClose"] = "Close menu",
            ["TrayTipIdle"] = "BlackKeep · Idle",
            ["TrayTipOverlay"] = "BlackKeep · Overlay",
            ["TrayTipVirtualOff"] = "BlackKeep · Screen Off",

            // Driver & runtime messages
            ["ErrAppExiting"] = "App is closing",
            ["ErrInstallFirst"] = "Install virtual display driver first",
            ["ErrQueryDisplay"] = "Could not read displays",
            ["ErrNoVirtualOutput"] = "Virtual display not found, reinstall or reboot",
            ["ErrSwitchVirtual"] = "Failed to switch display (code {0})",
            ["ErrNoExePath"] = "Executable path not found",
            ["ErrUacCancelled"] = "Admin prompt cancelled",
            ["ErrStartAdmin"] = "Failed to elevate: {0}",
            ["ErrAdminProcess"] = "Could not start admin helper",
            ["ErrOpDone"] = "Done",
            ["ErrOpFailed"] = "Failed (exit code {0})",
            ["ErrReadResult"] = "Could not read result",
            ["ErrMissingInf"] = "Missing MttVDD.inf in driver package",
            ["ErrMissingZip"] = "Embedded driver package not found",
            ["ErrCreateNode"] = "Failed to create device node (code {0})",
            ["ErrInstallCode"] = "Install failed (code {0})",
            ["MsgInstalledReboot"] = "Installed, reboot to finish",
            ["MsgInstalledReady"] = "Driver installed",
            ["ErrInstallEx"] = "Install error: {0}",
            ["MsgUninstalled"] = "Driver removed",
            ["ErrUninstallEx"] = "Uninstall error: {0}",
            ["ErrUnexpected"] = "An error occurred. System settings were restored.\n\n{0}"
        };

        public static AppLanguage CurrentLanguage { get; private set; } = AppLanguage.System;
        public static bool IsEnglish { get; private set; } = DetectSystemEnglish();

        public static event EventHandler LanguageChanged;

        public static IEnumerable<string> AllKeys => ZhCn.Keys;

        public static bool DetectSystemEnglish()
        {
            try
            {
                string twoLetter = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                return !string.Equals(twoLetter, "zh", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static void Apply(Application app, AppLanguage language)
        {
            CurrentLanguage = language;
            switch (language)
            {
                case AppLanguage.ZhCn:
                    IsEnglish = false;
                    break;
                case AppLanguage.EnUs:
                    IsEnglish = true;
                    break;
                case AppLanguage.System:
                default:
                    IsEnglish = DetectSystemEnglish();
                    break;
            }

            if (app != null)
            {
                var table = IsEnglish ? EnUs : ZhCn;
                foreach (var kv in table)
                {
                    app.Resources["Str." + kv.Key] = kv.Value;
                }
            }

            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }

        public static string T(string key)
        {
            var table = IsEnglish ? EnUs : ZhCn;
            if (table.TryGetValue(key, out string value))
            {
                return value;
            }
            return ZhCn.TryGetValue(key, out string fallback) ? fallback : key;
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }
    }
}
