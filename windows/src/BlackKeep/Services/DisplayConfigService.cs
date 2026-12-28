using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using BlackKeep.Native;

namespace BlackKeep.Services
{
    public sealed class DisplayPathSummary
    {
        public string AdapterDevicePath { get; set; } = string.Empty;
        public string FriendlyName { get; set; } = string.Empty;
        public uint OutputTechnology { get; set; }
        public bool IsActive { get; set; }
        public bool TargetAvailable { get; set; }
        public bool IsVirtualDisplay { get; set; }
    }

    public sealed class DisplayTopologySnapshot
    {
        internal NativeMethods.DISPLAYCONFIG_PATH_INFO[] Paths { get; set; } = Array.Empty<NativeMethods.DISPLAYCONFIG_PATH_INFO>();
        internal NativeMethods.DISPLAYCONFIG_MODE_INFO[] Modes { get; set; } = Array.Empty<NativeMethods.DISPLAYCONFIG_MODE_INFO>();
        public List<DisplayPathSummary> Summaries { get; set; } = new List<DisplayPathSummary>();
    }

    public sealed class DisplayConfigService
    {
        private const int ErrorSuccess = 0;
        private const int ErrorInsufficientBuffer = 122;

        public DisplayTopologySnapshot QueryDisplayPaths(bool activeOnly)
        {
            uint flags = activeOnly ? NativeMethods.QDC_ONLY_ACTIVE_PATHS : NativeMethods.QDC_ALL_PATHS;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                int err = NativeMethods.GetDisplayConfigBufferSizes(flags, out uint pathCount, out uint modeCount);
                if (err != ErrorSuccess)
                {
                    return new DisplayTopologySnapshot();
                }

                var paths = new NativeMethods.DISPLAYCONFIG_PATH_INFO[Math.Max(1, pathCount)];
                var modes = new NativeMethods.DISPLAYCONFIG_MODE_INFO[Math.Max(1, modeCount)];

                err = NativeMethods.QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                if (err == ErrorInsufficientBuffer)
                {
                    continue;
                }
                if (err != ErrorSuccess)
                {
                    return new DisplayTopologySnapshot();
                }

                var trimmedPaths = paths.Take((int)pathCount).ToArray();
                var trimmedModes = modes.Take((int)modeCount).ToArray();
                var summaries = trimmedPaths.Select(BuildSummary).ToList();

                return new DisplayTopologySnapshot
                {
                    Paths = trimmedPaths,
                    Modes = trimmedModes,
                    Summaries = summaries
                };
            }

            return new DisplayTopologySnapshot();
        }

        public bool SwitchToVirtualDisplayOnly(out DisplayTopologySnapshot savedSnapshot, out string error)
        {
            savedSnapshot = QueryDisplayPaths(activeOnly: true);
            if (savedSnapshot.Paths.Length == 0)
            {
                error = LocalizationService.T("ErrQueryDisplay");
                return false;
            }

            var all = QueryDisplayPaths(activeOnly: false);
            int virtualIdx = -1;
            for (int i = 0; i < all.Paths.Length; i++)
            {
                if (all.Summaries[i].IsVirtualDisplay && all.Summaries[i].TargetAvailable)
                {
                    virtualIdx = i;
                    break;
                }
            }

            if (virtualIdx < 0)
            {
                error = LocalizationService.T("ErrNoVirtualOutput");
                return false;
            }

            var vPath = all.Paths[virtualIdx];
            vPath.flags |= NativeMethods.DISPLAYCONFIG_PATH_ACTIVE;
            vPath.sourceInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
            vPath.targetInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
            vPath.sourceInfo.id = 0;

            // 不保存进系统显示数据库，重启会自动恢复物理屏幕
            uint applyFlags = NativeMethods.SDC_APPLY
                | NativeMethods.SDC_USE_SUPPLIED_DISPLAY_CONFIG
                | NativeMethods.SDC_ALLOW_CHANGES;

            int result = NativeMethods.SetDisplayConfig(1, new[] { vPath }, 0, null, applyFlags);
            if (result != ErrorSuccess)
            {
                error = LocalizationService.Format("ErrSwitchVirtual", result);
                return false;
            }

            error = string.Empty;
            return true;
        }

        public bool SwitchToPhysicalDisplaysOnly()
        {
            var all = QueryDisplayPaths(activeOnly: false);
            var selected = new List<NativeMethods.DISPLAYCONFIG_PATH_INFO>();
            var usedAdapters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Prefer already-active physical paths first
            for (int i = 0; i < all.Paths.Length; i++)
            {
                var summary = all.Summaries[i];
                if (summary.IsVirtualDisplay || !summary.TargetAvailable || !summary.IsActive)
                {
                    continue;
                }

                string targetKey = $"{all.Paths[i].targetInfo.adapterId.HighPart}:{all.Paths[i].targetInfo.adapterId.LowPart}:{all.Paths[i].targetInfo.id}";
                if (usedTargets.Add(targetKey))
                {
                    var p = all.Paths[i];
                    p.flags |= NativeMethods.DISPLAYCONFIG_PATH_ACTIVE;
                    p.sourceInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
                    p.targetInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
                    selected.Add(p);
                    usedAdapters.Add($"{p.sourceInfo.adapterId.HighPart}:{p.sourceInfo.adapterId.LowPart}");
                }
            }

            // If no physical path is currently active (e.g. exiting virtual-only mode), pick available physical targets
            if (selected.Count == 0)
            {
                var nextSourcePerAdapter = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < all.Paths.Length; i++)
                {
                    var summary = all.Summaries[i];
                    if (summary.IsVirtualDisplay || !summary.TargetAvailable)
                    {
                        continue;
                    }

                    string targetKey = $"{all.Paths[i].targetInfo.adapterId.HighPart}:{all.Paths[i].targetInfo.adapterId.LowPart}:{all.Paths[i].targetInfo.id}";
                    if (!usedTargets.Add(targetKey))
                    {
                        continue;
                    }

                    var p = all.Paths[i];
                    string adapterKey = $"{p.sourceInfo.adapterId.HighPart}:{p.sourceInfo.adapterId.LowPart}";
                    if (!nextSourcePerAdapter.TryGetValue(adapterKey, out uint sourceId))
                    {
                        sourceId = 0;
                    }
                    p.sourceInfo.id = sourceId;
                    nextSourcePerAdapter[adapterKey] = sourceId + 1;
                    p.flags |= NativeMethods.DISPLAYCONFIG_PATH_ACTIVE;
                    p.sourceInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
                    p.targetInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
                    selected.Add(p);
                }
            }

            if (selected.Count == 0)
            {
                return false;
            }

            uint applyFlags = NativeMethods.SDC_APPLY
                | NativeMethods.SDC_USE_SUPPLIED_DISPLAY_CONFIG
                | NativeMethods.SDC_ALLOW_CHANGES;

            int err = NativeMethods.SetDisplayConfig((uint)selected.Count, selected.ToArray(), 0, null, applyFlags);
            if (err == ErrorSuccess)
            {
                return true;
            }

            // Fallback: try first physical display alone
            return NativeMethods.SetDisplayConfig(1, new[] { selected[0] }, 0, null, applyFlags) == ErrorSuccess;
        }

        public bool RestoreTopology(DisplayTopologySnapshot snapshot)
        {
            uint applyFlags = NativeMethods.SDC_APPLY
                | NativeMethods.SDC_USE_SUPPLIED_DISPLAY_CONFIG
                | NativeMethods.SDC_ALLOW_CHANGES;

            // Tier 1: exact saved paths & modes
            if (snapshot != null && snapshot.Paths != null && snapshot.Paths.Length > 0)
            {
                if (snapshot.Modes != null && snapshot.Modes.Length > 0)
                {
                    int err1 = NativeMethods.SetDisplayConfig(
                        (uint)snapshot.Paths.Length,
                        snapshot.Paths,
                        (uint)snapshot.Modes.Length,
                        snapshot.Modes,
                        applyFlags);
                    if (err1 == ErrorSuccess)
                    {
                        return true;
                    }
                }

                // Tier 2: saved paths with automatic mode selection
                var pathsAutoMode = (NativeMethods.DISPLAYCONFIG_PATH_INFO[])snapshot.Paths.Clone();
                for (int i = 0; i < pathsAutoMode.Length; i++)
                {
                    pathsAutoMode[i].sourceInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
                    pathsAutoMode[i].targetInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
                }

                int err2 = NativeMethods.SetDisplayConfig((uint)pathsAutoMode.Length, pathsAutoMode, 0, null, applyFlags);
                if (err2 == ErrorSuccess)
                {
                    return true;
                }
            }

            // Tier 3: physical-only scan or Windows built-in topology recovery
            if (SwitchToPhysicalDisplaysOnly())
            {
                return true;
            }

            if (NativeMethods.SetDisplayConfig(0, null, 0, null, NativeMethods.SDC_APPLY | NativeMethods.SDC_TOPOLOGY_INTERNAL) == ErrorSuccess)
            {
                return true;
            }

            return NativeMethods.SetDisplayConfig(0, null, 0, null, NativeMethods.SDC_APPLY | NativeMethods.SDC_TOPOLOGY_EXTEND) == ErrorSuccess;
        }

        private static DisplayPathSummary BuildSummary(NativeMethods.DISPLAYCONFIG_PATH_INFO path)
        {
            string adapterPath = GetAdapterDevicePath(path.targetInfo.adapterId);
            string friendlyName = GetTargetFriendlyName(path.targetInfo.adapterId, path.targetInfo.id);

            bool isVirtual =
                path.targetInfo.outputTechnology == NativeMethods.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INDIRECT_WIRED
                || path.targetInfo.outputTechnology == NativeMethods.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INDIRECT_VIRTUAL
                || ContainsIgnoreCase(adapterPath, "mttvdd")
                || ContainsIgnoreCase(adapterPath, "ROOT#DISPLAY")
                || ContainsIgnoreCase(friendlyName, "Virtual Display")
                || ContainsIgnoreCase(friendlyName, "MttVDD")
                || ContainsIgnoreCase(friendlyName, "VDD by MTT");

            return new DisplayPathSummary
            {
                AdapterDevicePath = adapterPath,
                FriendlyName = friendlyName,
                OutputTechnology = path.targetInfo.outputTechnology,
                IsActive = (path.flags & NativeMethods.DISPLAYCONFIG_PATH_ACTIVE) != 0,
                TargetAvailable = path.targetInfo.targetAvailable,
                IsVirtualDisplay = isVirtual
            };
        }

        private static string GetAdapterDevicePath(NativeMethods.LUID adapterId)
        {
            try
            {
                var adapterName = new NativeMethods.DISPLAYCONFIG_ADAPTER_NAME
                {
                    header = new NativeMethods.DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = NativeMethods.DISPLAYCONFIG_DEVICE_INFO_GET_ADAPTER_NAME,
                        size = (uint)Marshal.SizeOf(typeof(NativeMethods.DISPLAYCONFIG_ADAPTER_NAME)),
                        adapterId = adapterId,
                        id = 0
                    }
                };

                if (NativeMethods.DisplayConfigGetDeviceInfo(ref adapterName) == ErrorSuccess)
                {
                    return adapterName.adapterDevicePath ?? string.Empty;
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        private static string GetTargetFriendlyName(NativeMethods.LUID adapterId, uint targetId)
        {
            try
            {
                var targetName = new NativeMethods.DISPLAYCONFIG_TARGET_DEVICE_NAME
                {
                    header = new NativeMethods.DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = NativeMethods.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                        size = (uint)Marshal.SizeOf(typeof(NativeMethods.DISPLAYCONFIG_TARGET_DEVICE_NAME)),
                        adapterId = adapterId,
                        id = targetId
                    }
                };

                if (NativeMethods.DisplayConfigGetDeviceInfo(ref targetName) == ErrorSuccess)
                {
                    return targetName.monitorFriendlyDeviceName ?? string.Empty;
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        private static bool ContainsIgnoreCase(string source, string needle)
        {
            return !string.IsNullOrEmpty(source)
                && source.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
