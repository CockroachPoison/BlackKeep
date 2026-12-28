using System;
using System.Drawing;
using System.Windows.Forms;
using BlackKeep.Models;
using BlackKeep.Native;
using BlackKeep.Views;

namespace BlackKeep.Services
{
    // 系统托盘图标服务（右键弹出 WPF 浮窗菜单）
    public sealed class TrayService : IDisposable
    {
        private readonly BlackoutCoordinator _coordinator;
        private readonly ThemeService _themeService;
        private readonly NotifyIcon _notifyIcon;
        private TrayMenuWindow _activeMenu;
        private DateTime _lastMenuClosedUtc = DateTime.MinValue;
        private Icon _idleIcon;
        private Icon _activeIcon;
        private bool _disposed;

        public event EventHandler ShowMainWindowRequested;
        public event EventHandler ExitRequested;

        public TrayService(BlackoutCoordinator coordinator, ThemeService themeService = null)
        {
            _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
            _themeService = themeService;
            _idleIcon = AppIconFactory.CreateTrayIcon(isActive: false);
            _activeIcon = AppIconFactory.CreateTrayIcon(isActive: true);

            _notifyIcon = new NotifyIcon
            {
                Icon = _idleIcon,
                Text = LocalizationService.T("TrayTipIdle"),
                Visible = true
            };
            _notifyIcon.MouseClick += NotifyIcon_MouseClick;
            _notifyIcon.MouseUp += NotifyIcon_MouseUp;

            _coordinator.StateChanged += (s, e) => UpdateTrayVisual();
            LocalizationService.LanguageChanged += OnLanguageChanged;
            UpdateTrayVisual();
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            UpdateTrayVisual();
        }

        private void NotifyIcon_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_activeMenu != null && !_activeMenu.IsPinned)
                {
                    _activeMenu.CloseAnimated();
                }
                ShowMainWindowRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        private void NotifyIcon_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                ToggleOrShowPopupMenu();
            }
        }

        private void ToggleOrShowPopupMenu()
        {
            if (_disposed) return;

            var app = System.Windows.Application.Current;
            if (app?.Dispatcher == null) return;

            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed) return;

                if (_activeMenu != null)
                {
                    if (_activeMenu.IsClosing)
                    {
                        return;
                    }
                    if (_activeMenu.IsPinned)
                    {
                        _activeMenu.BringToFront();
                    }
                    else
                    {
                        _activeMenu.CloseAnimated();
                    }
                    return;
                }

                // 防止右键刚收起菜单又立刻弹出
                if ((DateTime.UtcNow - _lastMenuClosedUtc).TotalMilliseconds < 250)
                {
                    return;
                }

                _activeMenu = new TrayMenuWindow(
                    _coordinator,
                    () => ShowMainWindowRequested?.Invoke(this, EventArgs.Empty),
                    () => ExitRequested?.Invoke(this, EventArgs.Empty),
                    ShowBalloon);
                _activeMenu.Closed += (s, args) =>
                {
                    _lastMenuClosedUtc = DateTime.UtcNow;
                    _activeMenu = null;
                };
                _activeMenu.ShowAtCursor();
            }));
        }

        private void ClosePopupMenu()
        {
            if (_activeMenu != null)
            {
                _activeMenu.CloseImmediate();
                _activeMenu = null;
            }
        }

        public void UpdateTrayVisual()
        {
            if (_disposed || _notifyIcon == null) return;

            bool isActive = _coordinator.State != ActiveSessionState.Idle;
            _notifyIcon.Icon = isActive ? _activeIcon : _idleIcon;

            switch (_coordinator.State)
            {
                case ActiveSessionState.OverlayActive:
                    _notifyIcon.Text = LocalizationService.T("TrayTipOverlay");
                    break;
                case ActiveSessionState.VirtualDisplayOffActive:
                    _notifyIcon.Text = LocalizationService.T("TrayTipVirtualOff");
                    break;
                default:
                    _notifyIcon.Text = LocalizationService.T("TrayTipIdle");
                    break;
            }
        }

        public void ShowBalloon(string title, string text)
        {
            if (_disposed || _notifyIcon == null) return;
            try
            {
                _notifyIcon.ShowBalloonTip(2500, title, text, ToolTipIcon.Info);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            LocalizationService.LanguageChanged -= OnLanguageChanged;
            ClosePopupMenu();

            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            _idleIcon?.Dispose();
            _activeIcon?.Dispose();
        }
    }
}
