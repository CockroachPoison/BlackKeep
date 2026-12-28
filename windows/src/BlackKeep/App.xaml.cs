using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using BlackKeep.Native;
using BlackKeep.Services;
using BlackKeep.Views;
using Microsoft.Win32;

namespace BlackKeep
{
    public partial class App : Application
    {
        private const string SingleInstanceMutexName = @"Local\BlackKeep_SingleInstance_Mutex_v1";
        private static readonly IntPtr HwndBroadcast = new IntPtr(0xFFFF);

        private Mutex _instanceMutex;
        private HotkeyService _hotkeyService;
        private ThemeService _themeService;
        private BlackoutCoordinator _coordinator;
        private TrayService _trayService;
        private MainWindow _mainWindow;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // 提权安装/卸载虚拟屏驱动时，跳过单实例锁直接执行
            if (TryHandleElevatedDriverArgs(e.Args))
            {
                return;
            }

            _instanceMutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
            if (!createdNew)
            {
                if (HotkeyService.ShowMainWindowMessage != 0)
                {
                    NativeMethods.PostMessage(HwndBroadcast, HotkeyService.ShowMainWindowMessage, IntPtr.Zero, IntPtr.Zero);
                }
                Shutdown(0);
                return;
            }

            bool startMinimized = e.Args != null && e.Args.Any(a =>
                string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)
                || string.Equals(a, "-m", StringComparison.OrdinalIgnoreCase));

            DispatcherUnhandledException += App_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            SystemEvents.SessionEnding += SystemEvents_SessionEnding;

            var settingsService = new SettingsService();
            var initialSettings = settingsService.Load();
            LocalizationService.Apply(this, initialSettings.Language);
            _themeService = new ThemeService();
            _themeService.Apply(this, initialSettings.UiStyle, initialSettings.ThemeColorMode, initialSettings.AccentColorHex);

            var displayService = new DisplayService();
            var powerService = new PowerService();
            var brightnessService = new BrightnessService();
            _hotkeyService = new HotkeyService();
            var keyboardGuard = new KeyboardGuardService();
            var autoStartService = new AutoStartService();
            var displayConfigService = new DisplayConfigService();
            var vddService = new VirtualDisplayDriverService();

            _coordinator = new BlackoutCoordinator(
                settingsService,
                displayService,
                powerService,
                brightnessService,
                _hotkeyService,
                keyboardGuard,
                autoStartService,
                displayConfigService,
                vddService,
                _themeService);

            _mainWindow = new MainWindow(_coordinator);
            MainWindow = _mainWindow;

            _trayService = new TrayService(_coordinator, _themeService);
            _trayService.ShowMainWindowRequested += (s, args) => Dispatcher.Invoke(() => _mainWindow.RestoreFromTray());
            _trayService.ExitRequested += (s, args) => ExitApplication();

            _hotkeyService.ShowMainWindowRequested += (s, args) => Dispatcher.Invoke(() => _mainWindow.RestoreFromTray());

            if (!startMinimized)
            {
                _mainWindow.Show();
            }
        }

        private bool TryHandleElevatedDriverArgs(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }

            bool isInstall = string.Equals(args[0], VirtualDisplayDriverService.InstallArg, StringComparison.OrdinalIgnoreCase);
            bool isUninstall = string.Equals(args[0], VirtualDisplayDriverService.UninstallArg, StringComparison.OrdinalIgnoreCase);
            if (!isInstall && !isUninstall)
            {
                return false;
            }

            string resultPath = args.Length > 1 ? args[1] : null;
            var result = isInstall
                ? VirtualDisplayDriverService.InstallDriverElevated()
                : VirtualDisplayDriverService.UninstallDriverElevated();

            if (!string.IsNullOrWhiteSpace(resultPath))
            {
                VirtualDisplayDriverService.WriteResultFile(resultPath, result);
            }

            Shutdown(result.Success ? 0 : 1);
            return true;
        }

        private void ExitApplication()
        {
            try
            {
                _coordinator?.EmergencyRestore();
                _trayService?.Dispose();
                _mainWindow?.ForceClose();
            }
            finally
            {
                Shutdown(0);
            }
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            _coordinator?.EmergencyRestore();
            e.Handled = true;
            MessageBox.Show(
                LocalizationService.Format("ErrUnexpected", e.Exception.Message),
                "BlackKeep",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            _coordinator?.EmergencyRestore();
        }

        private void SystemEvents_SessionEnding(object sender, SessionEndingEventArgs e)
        {
            _coordinator?.EmergencyRestore();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemEvents.SessionEnding -= SystemEvents_SessionEnding;
            DispatcherUnhandledException -= App_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException -= CurrentDomain_UnhandledException;

            _coordinator?.EmergencyRestore();
            _trayService?.Dispose();
            _coordinator?.Dispose();
            _hotkeyService?.Dispose();
            AppIconFactory.DisposeWindowIcons();

            if (_instanceMutex != null)
            {
                try
                {
                    _instanceMutex.ReleaseMutex();
                }
                catch { }
                _instanceMutex.Dispose();
                _instanceMutex = null;
            }

            base.OnExit(e);
        }
    }
}
