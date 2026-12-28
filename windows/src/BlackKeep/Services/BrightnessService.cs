using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using BlackKeep.Models;
using BlackKeep.Native;

namespace BlackKeep.Services
{
    public sealed class BrightnessService
    {
        private readonly object _sync = new object();
        private readonly List<SavedWmiBrightness> _savedWmi = new List<SavedWmiBrightness>();
        private readonly List<SavedDdcBrightness> _savedDdc = new List<SavedDdcBrightness>();
        private bool _isDimmed;

        private sealed class SavedWmiBrightness
        {
            public string InstanceName { get; set; }
            public byte OriginalLevel { get; set; }
        }

        private sealed class SavedDdcBrightness
        {
            public IntPtr MonitorHandle { get; set; }
            public uint PhysicalIndex { get; set; }
            public uint OriginalBrightness { get; set; }
        }

        public Task DimAsync(IReadOnlyList<DisplayInfo> targetDisplays, bool includeAllDisplays, int targetPercent)
        {
            if (targetDisplays == null || targetDisplays.Count == 0)
            {
                return Task.CompletedTask;
            }

            int clamped = Math.Max(0, Math.Min(100, targetPercent));
            var snapshot = targetDisplays.Select(d => new { d.MonitorHandle, d.IsPrimary }).ToList();

            return Task.Run(() =>
            {
                lock (_sync)
                {
                    if (_isDimmed)
                    {
                        RestoreInternal();
                    }

                    bool targetIncludesPrimary = includeAllDisplays || snapshot.Any(d => d.IsPrimary);
                    if (targetIncludesPrimary)
                    {
                        DimWmiInternal((byte)clamped);
                    }

                    foreach (var d in snapshot)
                    {
                        if (d.MonitorHandle != IntPtr.Zero)
                        {
                            DimDdcInternal(d.MonitorHandle, clamped);
                        }
                    }

                    _isDimmed = _savedWmi.Count > 0 || _savedDdc.Count > 0;
                }
            });
        }

        public Task RestoreAsync()
        {
            return Task.Run(() => RestoreSync());
        }

        public void RestoreSync()
        {
            lock (_sync)
            {
                RestoreInternal();
            }
        }

        private void DimWmiInternal(byte targetPercent)
        {
            try
            {
                var scope = new ManagementScope("root\\WMI");
                using (var query = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness")))
                using (var results = query.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            string instanceName = obj["InstanceName"]?.ToString();
                            object currentObj = obj["CurrentBrightness"];
                            if (string.IsNullOrEmpty(instanceName) || currentObj == null)
                            {
                                continue;
                            }

                            byte current = Convert.ToByte(currentObj);
                            if (current > targetPercent)
                            {
                                if (SetWmiBrightness(instanceName, targetPercent))
                                {
                                    _savedWmi.Add(new SavedWmiBrightness
                                    {
                                        InstanceName = instanceName,
                                        OriginalLevel = current
                                    });
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Desktops / monitors without WMI internal panel brightness silently ignore
            }
        }

        private static bool SetWmiBrightness(string instanceName, byte brightness)
        {
            try
            {
                var scope = new ManagementScope("root\\WMI");
                using (var query = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName FROM WmiMonitorBrightnessMethods")))
                using (var results = query.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            if (string.Equals(obj["InstanceName"]?.ToString(), instanceName, StringComparison.OrdinalIgnoreCase))
                            {
                                obj.InvokeMethod("WmiSetBrightness", new object[] { 1u, brightness });
                                return true;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore unsupported WMI call
            }

            return false;
        }

        private void DimDdcInternal(IntPtr hMonitor, int targetPercent)
        {
            try
            {
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
                {
                    return;
                }

                var physicalMonitors = new NativeMethods.PHYSICAL_MONITOR[count];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, physicalMonitors))
                {
                    return;
                }

                try
                {
                    for (uint i = 0; i < count; i++)
                    {
                        IntPtr handle = physicalMonitors[i].hPhysicalMonitor;
                        if (handle == IntPtr.Zero) continue;

                        if (NativeMethods.GetMonitorBrightness(handle, out uint min, out uint current, out uint max) && max > min)
                        {
                            uint target = min + (uint)Math.Round((max - min) * (targetPercent / 100.0));
                            if (current > target)
                            {
                                if (NativeMethods.SetMonitorBrightness(handle, target))
                                {
                                    _savedDdc.Add(new SavedDdcBrightness
                                    {
                                        MonitorHandle = hMonitor,
                                        PhysicalIndex = i,
                                        OriginalBrightness = current
                                    });
                                }
                            }
                        }
                    }
                }
                finally
                {
                    NativeMethods.DestroyPhysicalMonitors(count, physicalMonitors);
                }
            }
            catch
            {
                // Monitors without DDC/CI silently ignore
            }
        }

        private void RestoreInternal()
        {
            foreach (var item in _savedWmi)
            {
                try
                {
                    SetWmiBrightness(item.InstanceName, item.OriginalLevel);
                }
                catch
                {
                }
            }
            _savedWmi.Clear();

            foreach (var group in _savedDdc.GroupBy(x => x.MonitorHandle))
            {
                try
                {
                    if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(group.Key, out uint count) || count == 0)
                    {
                        continue;
                    }

                    var physicalMonitors = new NativeMethods.PHYSICAL_MONITOR[count];
                    if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(group.Key, count, physicalMonitors))
                    {
                        continue;
                    }

                    try
                    {
                        foreach (var saved in group)
                        {
                            if (saved.PhysicalIndex < count && physicalMonitors[saved.PhysicalIndex].hPhysicalMonitor != IntPtr.Zero)
                            {
                                NativeMethods.SetMonitorBrightness(physicalMonitors[saved.PhysicalIndex].hPhysicalMonitor, saved.OriginalBrightness);
                            }
                        }
                    }
                    finally
                    {
                        NativeMethods.DestroyPhysicalMonitors(count, physicalMonitors);
                    }
                }
                catch
                {
                }
            }
            _savedDdc.Clear();

            _isDimmed = false;
        }
    }
}
