using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BlackKeep.Models;
using BlackKeep.Native;
using BlackKeep.Services;

namespace BlackKeep.Tests
{
    internal static class Program
    {
        private const uint MOD_NONE = 0x0000;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint VK_CONTROL = 0x11;
        private const uint VK_ESCAPE = 0x1B;

        private static int _passed;
        private static int _failed;

        [STAThread]
        private static int Main()
        {
            Console.WriteLine("BlackKeep v1.0 Automated Smoke Tests");
            Console.WriteLine("------------------------------------");

            RunTest("TestDisplayEnumeration", TestDisplayEnumeration);
            RunTest("TestSettingsRoundTripAndFallback", TestSettingsRoundTripAndFallback);
            RunTest("TestHotkeyFormattingAndValidation", TestHotkeyFormattingAndValidation);
            RunTest("TestPowerKeepAwakeAndRestore", TestPowerKeepAwakeAndRestore);
            RunTest("TestIconFactory", TestIconFactory);
            RunTest("TestAutoStartPathFormatting", TestAutoStartPathFormatting);
            RunTest("TestThemeServicePalettes", TestThemeServicePalettes);
            RunTest("TestHotkeyConflictDetection", TestHotkeyConflictDetection);
            RunTest("TestEmbeddedDriverPackage", TestEmbeddedDriverPackage);
            RunTest("TestVirtualDriverAndTopologyReadOnly", TestVirtualDriverAndTopologyReadOnly);
            RunTest("TestFullSizeWpfIcon", TestFullSizeWpfIcon);
            RunTest("TestLocalizationSwitching", TestLocalizationSwitching);
            RunTest("TestTrayMenuOutsideClickHitTest", TestTrayMenuOutsideClickHitTest);

            Console.WriteLine("------------------------------------");
            Console.WriteLine($"Total: {_passed + _failed}, Passed: {_passed}, Failed: {_failed}");
            return _failed == 0 ? 0 : 1;
        }

        private static void RunTest(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"[PASS] {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine($"[FAIL] {name}: {ex.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static readonly bool IsCi =
            string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase);

        private static void TestDisplayEnumeration()
        {
            var service = new DisplayService();
            var displays = service.GetDisplays();
            Assert(displays != null, "Display list should not be null.");
            if (IsCi && displays.Count == 0)
            {
                Console.WriteLine("       -> CI headless environment (0 displays)");
                return;
            }
            Assert(displays.Count >= 1, "Expected at least 1 display.");
            Assert(displays.Any(d => d.IsPrimary), "Expected at least 1 primary display.");

            foreach (var d in displays)
            {
                Assert(d.Width > 0 && d.Height > 0, $"Invalid dimensions for {d.DeviceName}: {d.Width}x{d.Height}");
                Assert(d.Index >= 1, $"Invalid index: {d.Index}");
                Assert(!string.IsNullOrWhiteSpace(d.TitleText), "TitleText should not be empty.");
                Console.WriteLine($"       -> {d.TitleText} [{d.DeviceName}] {d.ResolutionText} @ ({d.Left},{d.Top})");
            }
        }

        private static void TestSettingsRoundTripAndFallback()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"BlackKeepTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            string tempFile = Path.Combine(tempDir, "BlackKeep.config.json");

            try
            {
                var service = new SettingsService(tempFile);
                var original = new AppSettings
                {
                    DefaultMode = BlackoutMode.Overlay,
                    UnlockMode = UnlockMode.Guard,
                    HotkeyModifiers = MOD_CONTROL | MOD_SHIFT,
                    HotkeyVirtualKey = 0x4B, // 'K'
                    SelectedDeviceNames = new List<string> { @"\\.\DISPLAY2" },
                    DimBrightnessOnOverlay = true,
                    DimTargetPercent = 12,
                    ShowAntiBurnInClock = true,
                    TimerEnabled = true,
                    TimerMinutes = 90,
                    TimerAction = TimerAction.Sleep,
                    MinimizeToTrayOnClose = false,
                    PinTrayMenu = true,
                    StartWithWindows = true,
                    UiStyle = UiStyle.Material,
                    ThemeColorMode = ThemeColorMode.PureBlack,
                    AccentColorHex = "#2196F3",
                    Language = AppLanguage.EnUs
                };

                Assert(service.Save(original), "Save should succeed.");
                Assert(File.Exists(tempFile), "Config file should exist after Save.");

                var reloaded = service.Load();
                Assert(reloaded.DefaultMode == BlackoutMode.Overlay, "DefaultMode mismatch.");
                Assert(reloaded.UnlockMode == UnlockMode.Guard, "UnlockMode mismatch.");
                Assert(reloaded.HotkeyModifiers == original.HotkeyModifiers, "HotkeyModifiers mismatch.");
                Assert(reloaded.HotkeyVirtualKey == 0x4B, "HotkeyVirtualKey mismatch.");
                Assert(reloaded.SelectedDeviceNames.Count == 1 && reloaded.SelectedDeviceNames[0] == @"\\.\DISPLAY2", "SelectedDeviceNames mismatch.");
                Assert(reloaded.DimBrightnessOnOverlay, "DimBrightnessOnOverlay mismatch.");
                Assert(reloaded.DimTargetPercent == 12, "DimTargetPercent mismatch.");
                Assert(reloaded.ShowAntiBurnInClock, "ShowAntiBurnInClock mismatch.");
                Assert(reloaded.TimerEnabled, "TimerEnabled mismatch.");
                Assert(reloaded.TimerMinutes == 90, "TimerMinutes mismatch.");
                Assert(reloaded.TimerAction == TimerAction.Sleep, "TimerAction mismatch.");
                Assert(!reloaded.MinimizeToTrayOnClose, "MinimizeToTrayOnClose mismatch.");
                Assert(reloaded.PinTrayMenu, "PinTrayMenu mismatch.");
                Assert(reloaded.StartWithWindows, "StartWithWindows mismatch.");
                Assert(reloaded.UiStyle == UiStyle.Material, "UiStyle mismatch.");
                Assert(reloaded.ThemeColorMode == ThemeColorMode.PureBlack, "ThemeColorMode mismatch.");
                Assert(reloaded.AccentColorHex == "#2196F3", "AccentColorHex mismatch.");
                Assert(reloaded.Language == AppLanguage.EnUs, "Language mismatch.");

                // Invalid enum & hex & corrupt JSON fallback
                reloaded.DefaultMode = (BlackoutMode)99;
                reloaded.AccentColorHex = "not-a-color";
                reloaded.Normalize();
                Assert(reloaded.DefaultMode == BlackoutMode.VirtualDisplayOff, "Invalid DefaultMode should fall back to VirtualDisplayOff.");
                Assert(reloaded.AccentColorHex == AccentOption.DefaultHex, "Invalid accent hex should fall back to Sakura default.");

                File.WriteAllText(tempFile, "{ invalid json !!!");
                var fallback = service.Load();
                Assert(fallback != null, "Fallback settings should not be null.");
                Assert(fallback.UnlockMode == UnlockMode.Quick, "Fallback UnlockMode should be default Quick.");
                Assert(fallback.HotkeyVirtualKey == 0x42, "Fallback HotkeyVirtualKey should be default 'B'.");
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }

        private static void TestHotkeyFormattingAndValidation()
        {
            string formatted = HotkeyHelper.Format(MOD_CONTROL | MOD_ALT, 0x42);
            Assert(formatted == "Ctrl + Alt + B", $"Unexpected format: {formatted}");

            string fKey = HotkeyHelper.Format(MOD_ALT | MOD_SHIFT, 0x78); // F9
            Assert(fKey == "Alt + Shift + F9", $"Unexpected F-key format: {fKey}");

            Assert(HotkeyHelper.IsValidHotkey(MOD_CONTROL | MOD_ALT, 0x42), "Ctrl+Alt+B should be valid.");
            Assert(!HotkeyHelper.IsValidHotkey(MOD_CONTROL, VK_CONTROL), "Modifier-only should be rejected.");
            Assert(!HotkeyHelper.IsValidHotkey(MOD_NONE, 0x42), "Key without modifier should be rejected.");
            Assert(!HotkeyHelper.IsValidHotkey(MOD_CONTROL, VK_ESCAPE), "Esc combo should be rejected.");
        }

        private static void TestPowerKeepAwakeAndRestore()
        {
            using (var power = new PowerService())
            {
                uint prev1 = power.AcquireActiveKeepAwake(true);
                uint prev2 = power.ReleaseAwake();
                Assert(prev1 != 0, "AcquireActiveKeepAwake returned 0 (Win32 failure).");
                Assert(prev2 != 0, "ReleaseAwake returned 0 (Win32 failure).");
            }
        }

        private static void TestIconFactory()
        {
            using (var idle = AppIconFactory.CreateTrayIcon(false))
            using (var active = AppIconFactory.CreateTrayIcon(true))
            {
                Assert(idle != null && idle.Width > 0 && idle.Height > 0, "Idle tray icon invalid.");
                Assert(active != null && active.Width > 0 && active.Height > 0, "Active tray icon invalid.");
            }
        }

        private static void TestAutoStartPathFormatting()
        {
            string cmd = AutoStartService.FormatCommand(@"C:\Program Files\BlackKeep\BlackKeep.exe");
            Assert(cmd == "\"C:\\Program Files\\BlackKeep\\BlackKeep.exe\" --minimized", $"Unexpected command: {cmd}");

            string quoted = AutoStartService.FormatCommand("\"D:\\Tools\\BlackKeep.exe\"");
            Assert(quoted == "\"D:\\Tools\\BlackKeep.exe\" --minimized", $"Unexpected re-quoted command: {quoted}");
        }

        private static void TestThemeServicePalettes()
        {
            var miuixLight = ThemeService.BuildPalette(UiStyle.Miuix, ThemeColorMode.Light, "#FF9CA8");
            var miuixDark = ThemeService.BuildPalette(UiStyle.Miuix, ThemeColorMode.Dark, "#FF9CA8");
            var miuixPure = ThemeService.BuildPalette(UiStyle.Miuix, ThemeColorMode.PureBlack, "#FF9CA8");
            var matLight = ThemeService.BuildPalette(UiStyle.Material, ThemeColorMode.Light, "#2196F3");
            var matPure = ThemeService.BuildPalette(UiStyle.Material, ThemeColorMode.PureBlack, "invalid-hex");

            Assert(!miuixLight.IsDark && miuixDark.IsDark && miuixPure.IsPureBlack, "Color mode flags mismatch.");
            Assert(miuixPure.PageBg.R == 0 && miuixPure.PageBg.G == 0 && miuixPure.PageBg.B == 0, "Miuix PureBlack page bg should be #000000.");
            Assert(matPure.PageBg.R == 0 && matPure.PageBg.G == 0 && matPure.PageBg.B == 0, "Material PureBlack page bg should be #000000.");
            Assert(matPure.AccentHex == AccentOption.DefaultHex, "Invalid hex should fall back to default Sakura hex.");
            Assert(matLight.HeroRadius > miuixLight.HeroRadius, "Material hero radius should be larger than Miuix hero radius.");
            Assert(matLight.TileRadius > miuixLight.TileRadius, "Material tile radius should be larger than Miuix tile radius.");
            Assert(matLight.PageBg != miuixLight.PageBg, "Material and Miuix light backgrounds should differ.");
        }

        private static void TestHotkeyConflictDetection()
        {
            // Static rules
            var emergency = HotkeyConflictRules.EvaluateStaticConflict(MOD_CONTROL | MOD_ALT, VK_ESCAPE);
            Assert(emergency.IsBlocked && emergency.Reason == HotkeyConflictReason.ReservedEmergency, "Ctrl+Alt+Esc should be blocked as emergency conflict.");

            var copy = HotkeyConflictRules.EvaluateStaticConflict(MOD_CONTROL, 0x43); // Ctrl+C
            Assert(copy.IsBlocked && copy.Reason == HotkeyConflictReason.SystemReserved, "Ctrl+C should be blocked as system reserved.");

            var altF4 = HotkeyConflictRules.EvaluateStaticConflict(MOD_ALT, 0x73); // Alt+F4
            Assert(altF4.IsBlocked && altF4.Reason == HotkeyConflictReason.SystemReserved, "Alt+F4 should be blocked as system reserved.");

            var winL = HotkeyConflictRules.EvaluateStaticConflict(0x0008, 0x4C); // Win+L
            Assert(winL.IsBlocked && winL.Reason == HotkeyConflictReason.SystemReserved, "Win+L should be blocked as system reserved.");

            var taskMgr = HotkeyConflictRules.EvaluateStaticConflict(MOD_CONTROL | MOD_SHIFT, VK_ESCAPE);
            Assert(taskMgr.IsBlocked && taskMgr.Reason == HotkeyConflictReason.SystemReserved, "Ctrl+Shift+Esc should be blocked as system reserved.");

            var ime = HotkeyConflictRules.EvaluateStaticConflict(MOD_CONTROL, 0x20); // Ctrl+Space
            Assert(ime.HasWarning && ime.Reason == HotkeyConflictReason.CommonAppShortcut, "Ctrl+Space should warn as common app shortcut.");

            // Live Win32 conflict probing + pause bypass regression test
            using (var svc1 = new HotkeyService())
            using (var svc2 = new HotkeyService())
            {
                Assert(svc1.FindFirstAvailableHotkey(out uint mods, out uint vk), "Expected at least one available candidate hotkey.");

                var res1 = svc1.RegisterWithResult(mods, vk);
                Assert(!res1.IsBlocked && svc1.IsHotkeyRegistered, "First registration should succeed.");

                var probe = svc2.ProbeHotkey(mods, vk);
                Assert(probe.IsBlocked && probe.Reason == HotkeyConflictReason.OccupiedByOtherApp && probe.Win32Error == 1409,
                    $"Expected OccupiedByOtherApp (1409), got {probe.Reason} ({probe.Win32Error}).");

                // Regression: paused service must still run real Win32 RegisterHotKey
                svc2.PauseHotkey();
                var resPaused = svc2.RegisterWithResult(mods, vk);
                Assert(resPaused.IsBlocked && resPaused.Reason == HotkeyConflictReason.OccupiedByOtherApp,
                    "RegisterWithResult must detect conflict even after PauseHotkey().");

                svc1.Dispose();
                var probeAfter = svc2.ProbeHotkey(mods, vk);
                Assert(probeAfter.IsAvailable, "Hotkey should be available after owner releases it.");

                var recovered = svc2.RevalidateCurrentHotkey();
                Assert(!recovered.IsBlocked && svc2.IsHotkeyRegistered, "RevalidateCurrentHotkey should recover registration.");
                Console.WriteLine($"       -> Probed live conflict & recovery on {HotkeyHelper.Format(mods, vk)}");
            }
        }

        private static void TestEmbeddedDriverPackage()
        {
            Assert(VirtualDisplayDriverService.HasEmbeddedDriverPackage(), "Embedded VDD zip resource is missing.");

            var asm = typeof(VirtualDisplayDriverService).Assembly;
            using (var stream = asm.GetManifestResourceStream(VirtualDisplayDriverService.EmbeddedResourceName))
            using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read))
            {
                var names = archive.Entries.Select(e => e.Name).ToList();
                Assert(names.Any(n => n.Equals("MttVDD.inf", StringComparison.OrdinalIgnoreCase)), "MttVDD.inf missing in embedded zip.");
                Assert(names.Any(n => n.Equals("MttVDD.cat", StringComparison.OrdinalIgnoreCase)), "MttVDD.cat missing in embedded zip.");
                Assert(names.Any(n => n.Equals("MttVDD.dll", StringComparison.OrdinalIgnoreCase)), "MttVDD.dll missing in embedded zip.");
                Console.WriteLine($"       -> Embedded VDD zip verified ({stream.Length} bytes, {names.Count} files)");
            }
        }

        private static void TestVirtualDriverAndTopologyReadOnly()
        {
            var vdd = new VirtualDisplayDriverService();
            var status = vdd.GetDriverStatus();
            Assert(status != null && !string.IsNullOrWhiteSpace(status.SummaryText), "VDD status query failed.");

            var config = new DisplayConfigService();
            var active = config.QueryDisplayPaths(activeOnly: true);
            Assert(active != null, "QueryDisplayPaths returned null.");
            if (!IsCi)
            {
                Assert(active.Summaries.Count >= 1, "Expected >= 1 active display path from QueryDisplayConfig.");
            }
            Console.WriteLine($"       -> VDD status: {status.SummaryText}; Active paths: {active.Summaries.Count}");
        }

        private static void TestFullSizeWpfIcon()
        {
            var icon = AppIconFactory.CreateWpfIcon();
            Assert(icon != null, "CreateWpfIcon returned null.");
            Assert(icon.PixelWidth >= 48 && icon.PixelHeight >= 48, $"Expected high-res WPF icon frame >= 48px, got {icon.PixelWidth}x{icon.PixelHeight}.");
            Console.WriteLine($"       -> WPF icon decoded largest frame: {icon.PixelWidth}x{icon.PixelHeight}");
        }

        private static void TestLocalizationSwitching()
        {
            try
            {
                LocalizationService.Apply(null, AppLanguage.ZhCn);
                Assert(LocalizationService.T("NavHome") == "主页", "ZhCn NavHome mismatch.");
                Assert(!LocalizationService.T("AboutVersion").Contains("离线"), "ZhCn AboutVersion should not contain 离线.");
                Assert(AccentOption.GetDisplayName("#FF9CA8") == "樱花", "ZhCn accent name mismatch.");
                var d = new DisplayInfo { Index = 1, IsPrimary = true };
                Assert(d.PrimaryTag == "主屏" && d.TitleText == "显示器 1", "ZhCn display label mismatch.");
                var zhConflict = HotkeyConflictRules.EvaluateStaticConflict(MOD_CONTROL, 0x43);
                Assert(zhConflict.Message.Contains("复制"), "ZhCn conflict text mismatch.");

                LocalizationService.Apply(null, AppLanguage.EnUs);
                Assert(LocalizationService.T("NavHome") == "Home", "EnUs NavHome mismatch.");
                Assert(!LocalizationService.T("AboutVersion").Contains("Offline"), "EnUs AboutVersion should not contain Offline.");
                Assert(AccentOption.GetDisplayName("#FF9CA8") == "Sakura", "EnUs accent name mismatch.");
                Assert(d.PrimaryTag == "Primary" && d.TitleText == "Display 1", "EnUs display label mismatch.");
                var enConflict = HotkeyConflictRules.EvaluateStaticConflict(MOD_CONTROL, 0x43);
                Assert(enConflict.Message.Contains("Copy"), "EnUs conflict text mismatch.");
            }
            finally
            {
                LocalizationService.Apply(null, AppLanguage.System);
            }
        }

        private static void TestTrayMenuOutsideClickHitTest()
        {
            Assert(Views.TrayMenuWindow.IsPointInsideRect(100, 100, 50, 50, 200, 200), "Inside point should hit.");
            Assert(Views.TrayMenuWindow.IsPointInsideRect(50, 50, 50, 50, 200, 200), "Top-left boundary should hit.");
            Assert(Views.TrayMenuWindow.IsPointInsideRect(200, 200, 50, 50, 200, 200), "Bottom-right boundary should hit.");
            Assert(!Views.TrayMenuWindow.IsPointInsideRect(49, 100, 50, 50, 200, 200), "Left outside point should miss.");
            Assert(!Views.TrayMenuWindow.IsPointInsideRect(201, 100, 50, 50, 200, 200), "Right outside point should miss.");
            Assert(!Views.TrayMenuWindow.IsPointInsideRect(100, 49, 50, 50, 200, 200), "Top outside point should miss.");
            Assert(!Views.TrayMenuWindow.IsPointInsideRect(100, 201, 50, 50, 200, 200), "Bottom outside point should miss.");
        }
    }
}
