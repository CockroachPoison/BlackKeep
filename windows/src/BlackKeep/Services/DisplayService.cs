using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using BlackKeep.Models;
using BlackKeep.Native;

namespace BlackKeep.Services
{
    public sealed class DisplayService
    {
        public List<DisplayInfo> GetDisplays()
        {
            var raw = new List<DisplayInfo>();

            NativeMethods.EnumDisplayMonitors(
                IntPtr.Zero,
                IntPtr.Zero,
                (IntPtr hMonitor, IntPtr hdcMonitor, ref NativeMethods.RECT lprcMonitor, IntPtr dwData) =>
                {
                    var info = new NativeMethods.MONITORINFOEX
                    {
                        cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFOEX))
                    };

                    if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
                    {
                        int width = Math.Max(0, info.rcMonitor.Right - info.rcMonitor.Left);
                        int height = Math.Max(0, info.rcMonitor.Bottom - info.rcMonitor.Top);
                        if (width > 0 && height > 0)
                        {
                            string deviceName = info.szDevice ?? string.Empty;
                            bool isPrimary = (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0;
                            raw.Add(new DisplayInfo
                            {
                                DeviceName = deviceName,
                                FriendlyName = TryGetFriendlyMonitorName(deviceName),
                                MonitorHandle = hMonitor,
                                Left = info.rcMonitor.Left,
                                Top = info.rcMonitor.Top,
                                Width = width,
                                Height = height,
                                IsPrimary = isPrimary
                            });
                        }
                    }

                    return true;
                },
                IntPtr.Zero);

            // Sort primary first, then left-to-right, top-to-bottom for intuitive numbering
            var ordered = raw
                .OrderByDescending(d => d.IsPrimary)
                .ThenBy(d => d.Left)
                .ThenBy(d => d.Top)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                ordered[i].Index = i + 1;
                if (string.IsNullOrWhiteSpace(ordered[i].FriendlyName))
                {
                    ordered[i].FriendlyName = ordered[i].TitleText;
                }
            }

            return ordered;
        }

        private static string TryGetFriendlyMonitorName(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName))
            {
                return string.Empty;
            }

            try
            {
                var displayDevice = new NativeMethods.DISPLAY_DEVICE
                {
                    cb = Marshal.SizeOf(typeof(NativeMethods.DISPLAY_DEVICE))
                };

                if (NativeMethods.EnumDisplayDevices(deviceName, 0, ref displayDevice, 0))
                {
                    if (!string.IsNullOrWhiteSpace(displayDevice.DeviceString)
                        && !displayDevice.DeviceString.Equals("Generic PnP Monitor", StringComparison.OrdinalIgnoreCase))
                    {
                        return displayDevice.DeviceString.Trim();
                    }
                }
            }
            catch
            {
                // Non-critical metadata lookup
            }

            return string.Empty;
        }
    }
}
