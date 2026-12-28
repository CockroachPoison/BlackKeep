using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BlackKeep.Models;
using BlackKeep.Native;
using Microsoft.Win32;

namespace BlackKeep.Services
{
    public sealed class VirtualDisplayDriverService
    {
        public const string EmbeddedResourceName = "BlackKeep.Assets.VirtualDisplayDriver-x64.Driver.Only.zip";
        public const string InstallDir = @"C:\VirtualDisplayDriver";
        public const string HardwareId = @"Root\MttVDD";
        public const string RegistryKeyPath = @"SOFTWARE\MikeTheTech\VirtualDisplayDriver";
        public const string InstallArg = "--vdd-install";
        public const string UninstallArg = "--vdd-uninstall";

        public static bool HasEmbeddedDriverPackage()
        {
            var asm = typeof(VirtualDisplayDriverService).Assembly;
            using (Stream s = asm.GetManifestResourceStream(EmbeddedResourceName))
            {
                return s != null && s.Length > 0;
            }
        }

        public static bool IsRunningAsAdministrator()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public VddDriverStatus GetDriverStatus()
        {
            var nodes = EnumerateMttVddNodes();
            if (nodes.Count == 0)
            {
                return new VddDriverStatus { State = VddDriverState.NotInstalled };
            }

            var readyNode = nodes.FirstOrDefault(n => !n.IsDisabled);
            var target = readyNode ?? nodes[0];
            return new VddDriverStatus
            {
                State = target.IsDisabled ? VddDriverState.InstalledDisabled : VddDriverState.InstalledReady,
                DeviceName = string.IsNullOrWhiteSpace(target.Description) ? "Virtual Display Driver" : target.Description,
                InstanceId = target.InstanceId
            };
        }

        public Task<VddOperationResult> InstallAsync()
        {
            return RunElevatedOperationAsync(InstallArg, InstallDriverElevated);
        }

        public Task<VddOperationResult> UninstallAsync()
        {
            return RunElevatedOperationAsync(UninstallArg, UninstallDriverElevated);
        }

        private static async Task<VddOperationResult> RunElevatedOperationAsync(string flag, Func<VddOperationResult> directAction)
        {
            if (IsRunningAsAdministrator())
            {
                return await Task.Run(directAction).ConfigureAwait(false);
            }

            string exePath = Assembly.GetEntryAssembly()?.Location;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                return VddOperationResult.Fail(LocalizationService.T("ErrNoExePath"));
            }

            string resultFile = Path.Combine(Path.GetTempPath(), $"blackkeep_vdd_{Guid.NewGuid():N}.txt");
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = $"{flag} \"{resultFile}\"",
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                Process proc;
                try
                {
                    proc = Process.Start(psi);
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
                {
                    return VddOperationResult.Fail(LocalizationService.T("ErrUacCancelled"));
                }
                catch (Exception ex)
                {
                    return VddOperationResult.Fail(LocalizationService.Format("ErrStartAdmin", ex.Message));
                }

                if (proc == null)
                {
                    return VddOperationResult.Fail(LocalizationService.T("ErrAdminProcess"));
                }

                using (proc)
                {
                    await Task.Run(() => proc.WaitForExit()).ConfigureAwait(false);
                    if (File.Exists(resultFile))
                    {
                        return ReadResultFile(resultFile);
                    }

                    return proc.ExitCode == 0
                        ? VddOperationResult.Ok(LocalizationService.T("ErrOpDone"))
                        : VddOperationResult.Fail(LocalizationService.Format("ErrOpFailed", proc.ExitCode));
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(resultFile))
                    {
                        File.Delete(resultFile);
                    }
                }
                catch
                {
                }
            }
        }

        public static void WriteResultFile(string path, VddOperationResult result)
        {
            try
            {
                string content = string.Join("\n", new[]
                {
                    result.Success ? "1" : "0",
                    result.RebootRequired ? "1" : "0",
                    result.Message ?? string.Empty
                });
                File.WriteAllText(path, content, Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static VddOperationResult ReadResultFile(string path)
        {
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                bool success = lines.Length > 0 && lines[0] == "1";
                bool reboot = lines.Length > 1 && lines[1] == "1";
                string msg = lines.Length > 2 ? string.Join(" ", lines.Skip(2)).Trim() : string.Empty;
                return new VddOperationResult
                {
                    Success = success,
                    RebootRequired = reboot,
                    Message = msg
                };
            }
            catch
            {
                return VddOperationResult.Fail(LocalizationService.T("ErrReadResult"));
            }
        }

        public static VddOperationResult InstallDriverElevated()
        {
            try
            {
                // 1. Extract embedded driver package directly into C:\VirtualDisplayDriver
                Directory.CreateDirectory(InstallDir);
                ExtractEmbeddedDriverPackage(InstallDir);

                string infPath = Path.Combine(InstallDir, "MttVDD.inf");
                string catPath = Path.Combine(InstallDir, "MttVDD.cat");
                string xmlPath = Path.Combine(InstallDir, "vdd_settings.xml");

                if (!File.Exists(infPath))
                {
                    return VddOperationResult.Fail(LocalizationService.T("ErrMissingInf"));
                }

                // 2. 设置为 1 块虚拟屏并写入驱动路径
                EnsureSingleDisplayConfig(xmlPath);
                using (RegistryKey key = Registry.LocalMachine.CreateSubKey(RegistryKeyPath))
                {
                    key?.SetValue("VDDPATH", InstallDir, RegistryValueKind.String);
                }

                // 3. 导入驱动签名证书
                if (File.Exists(catPath))
                {
                    ImportCatalogCertificates(catPath);
                }

                // 4. 没有设备节点就先创建一个
                if (EnumerateMttVddNodes().Count == 0)
                {
                    if (!CreateRootDeviceNode(out int createErr))
                    {
                        return VddOperationResult.Fail(LocalizationService.Format("ErrCreateNode", createErr));
                    }
                }

                // 5. 安装 INF 驱动
                bool ok = NativeMethods.UpdateDriverForPlugAndPlayDevices(
                    IntPtr.Zero,
                    HardwareId,
                    infPath,
                    NativeMethods.INSTALLFLAG_FORCE,
                    out bool rebootRequired);

                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    return VddOperationResult.Fail(LocalizationService.Format("ErrInstallCode", err));
                }

                // 6. 装完先把虚拟屏关掉，避免平时多出副屏
                var displayConfig = new DisplayConfigService();
                for (int i = 0; i < 6; i++)
                {
                    Thread.Sleep(500);
                    var all = displayConfig.QueryDisplayPaths(activeOnly: false);
                    if (all.Summaries.Any(s => s.IsVirtualDisplay && s.TargetAvailable))
                    {
                        displayConfig.SwitchToPhysicalDisplaysOnly();
                        break;
                    }
                }

                return rebootRequired
                    ? VddOperationResult.Ok(LocalizationService.T("MsgInstalledReboot"), rebootRequired: true)
                    : VddOperationResult.Ok(LocalizationService.T("MsgInstalledReady"));
            }
            catch (Exception ex)
            {
                return VddOperationResult.Fail(LocalizationService.Format("ErrInstallEx", ex.Message));
            }
        }

        public static VddOperationResult UninstallDriverElevated()
        {
            try
            {
                // 卸载前先切回物理屏，防止黑屏
                var displayConfig = new DisplayConfigService();
                try
                {
                    displayConfig.SwitchToPhysicalDisplaysOnly();
                }
                catch
                {
                }

                RemoveAllMttVddNodes();
                RemovePublishedMttVddPackages();

                try
                {
                    Registry.LocalMachine.DeleteSubKeyTree(RegistryKeyPath, throwOnMissingSubKey: false);
                }
                catch
                {
                }

                try
                {
                    if (Directory.Exists(InstallDir))
                    {
                        Directory.Delete(InstallDir, recursive: true);
                    }
                }
                catch
                {
                }

                return VddOperationResult.Ok(LocalizationService.T("MsgUninstalled"));
            }
            catch (Exception ex)
            {
                return VddOperationResult.Fail(LocalizationService.Format("ErrUninstallEx", ex.Message));
            }
        }

        private static void ExtractEmbeddedDriverPackage(string destinationDir)
        {
            var asm = typeof(VirtualDisplayDriverService).Assembly;
            using (Stream stream = asm.GetManifestResourceStream(EmbeddedResourceName))
            {
                if (stream == null)
                {
                    throw new FileNotFoundException(LocalizationService.T("ErrMissingZip"));
                }

                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            continue;
                        }

                        // Flatten nested folders so MttVDD.inf/cat/dll and vdd_settings.xml sit in C:\VirtualDisplayDriver
                        string targetPath = Path.Combine(destinationDir, entry.Name);
                        using (Stream entryStream = entry.Open())
                        using (FileStream outStream = File.Create(targetPath))
                        {
                            entryStream.CopyTo(outStream);
                        }
                    }
                }
            }
        }

        private static void EnsureSingleDisplayConfig(string xmlPath)
        {
            if (!File.Exists(xmlPath))
            {
                return;
            }

            try
            {
                string xml = File.ReadAllText(xmlPath, Encoding.UTF8);
                string updated = Regex.Replace(xml, @"<count>\s*\d+\s*</count>", "<count>1</count>");
                if (!string.Equals(xml, updated, StringComparison.Ordinal))
                {
                    File.WriteAllText(xmlPath, updated, Encoding.UTF8);
                }
            }
            catch
            {
            }
        }

        private static void ImportCatalogCertificates(string catPath)
        {
            try
            {
                var collection = new X509Certificate2Collection();
                collection.Import(catPath);

                using (var store = new X509Store(StoreName.TrustedPublisher, StoreLocation.LocalMachine))
                {
                    store.Open(OpenFlags.ReadWrite);
                    foreach (var cert in collection)
                    {
                        try
                        {
                            store.Add(cert);
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
                // Continue; Windows may already trust the SignPath signature or prompt user
            }
        }

        private static bool CreateRootDeviceNode(out int errorCode)
        {
            Guid classGuid = NativeMethods.GUID_DEVCLASS_DISPLAY;
            IntPtr devInfoSet = NativeMethods.SetupDiCreateDeviceInfoList(ref classGuid, IntPtr.Zero);
            if (devInfoSet == IntPtr.Zero || devInfoSet == new IntPtr(-1))
            {
                errorCode = Marshal.GetLastWin32Error();
                return false;
            }

            try
            {
                var devInfoData = new NativeMethods.SP_DEVINFO_DATA
                {
                    cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SP_DEVINFO_DATA))
                };

                if (!NativeMethods.SetupDiCreateDeviceInfo(
                    devInfoSet,
                    "MttVDD",
                    ref classGuid,
                    "Virtual Display Driver",
                    IntPtr.Zero,
                    NativeMethods.DICD_GENERATE_ID,
                    ref devInfoData))
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }

                byte[] hwIdBytes = Encoding.Unicode.GetBytes(HardwareId + "\0\0");
                if (!NativeMethods.SetupDiSetDeviceRegistryProperty(
                    devInfoSet,
                    ref devInfoData,
                    NativeMethods.SPDRP_HARDWAREID,
                    hwIdBytes,
                    (uint)hwIdBytes.Length))
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }

                if (!NativeMethods.SetupDiCallClassInstaller(NativeMethods.DIF_REGISTERDEVICE, devInfoSet, ref devInfoData))
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }

                errorCode = 0;
                return true;
            }
            finally
            {
                NativeMethods.SetupDiDestroyDeviceInfoList(devInfoSet);
            }
        }

        private sealed class DeviceNodeInfo
        {
            public string InstanceId { get; set; } = string.Empty;
            public string Description { get; set; } = string.Empty;
            public bool IsDisabled { get; set; }
        }

        private static List<DeviceNodeInfo> EnumerateMttVddNodes()
        {
            var result = new List<DeviceNodeInfo>();
            Guid classGuid = NativeMethods.GUID_DEVCLASS_DISPLAY;
            IntPtr devInfoSet = NativeMethods.SetupDiGetClassDevs(ref classGuid, null, IntPtr.Zero, NativeMethods.DIGCF_PRESENT);
            if (devInfoSet == IntPtr.Zero || devInfoSet == new IntPtr(-1))
            {
                return result;
            }

            try
            {
                var devInfoData = new NativeMethods.SP_DEVINFO_DATA
                {
                    cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SP_DEVINFO_DATA))
                };

                for (uint i = 0; NativeMethods.SetupDiEnumDeviceInfo(devInfoSet, i, ref devInfoData); i++)
                {
                    string hwIds = GetDeviceStringProperty(devInfoSet, ref devInfoData, NativeMethods.SPDRP_HARDWAREID);
                    if (hwIds.IndexOf("MttVDD", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    var idBuilder = new StringBuilder(512);
                    NativeMethods.SetupDiGetDeviceInstanceId(devInfoSet, ref devInfoData, idBuilder, idBuilder.Capacity, out _);
                    string desc = GetDeviceStringProperty(devInfoSet, ref devInfoData, NativeMethods.SPDRP_FRIENDLYNAME);
                    if (string.IsNullOrWhiteSpace(desc))
                    {
                        desc = GetDeviceStringProperty(devInfoSet, ref devInfoData, NativeMethods.SPDRP_DEVICEDESC);
                    }

                    bool isDisabled = false;
                    if (NativeMethods.CM_Get_DevNode_Status(out uint status, out uint problem, devInfoData.DevInst, 0) == 0)
                    {
                        isDisabled = (status & NativeMethods.DN_HAS_PROBLEM) != 0 && problem == NativeMethods.CM_PROB_DISABLED;
                    }

                    result.Add(new DeviceNodeInfo
                    {
                        InstanceId = idBuilder.ToString(),
                        Description = desc,
                        IsDisabled = isDisabled
                    });
                }
            }
            finally
            {
                NativeMethods.SetupDiDestroyDeviceInfoList(devInfoSet);
            }

            return result;
        }

        private static void RemoveAllMttVddNodes()
        {
            Guid classGuid = NativeMethods.GUID_DEVCLASS_DISPLAY;
            IntPtr devInfoSet = NativeMethods.SetupDiGetClassDevs(ref classGuid, null, IntPtr.Zero, NativeMethods.DIGCF_PRESENT);
            if (devInfoSet == IntPtr.Zero || devInfoSet == new IntPtr(-1))
            {
                return;
            }

            try
            {
                var devInfoData = new NativeMethods.SP_DEVINFO_DATA
                {
                    cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SP_DEVINFO_DATA))
                };

                var toRemove = new List<NativeMethods.SP_DEVINFO_DATA>();
                for (uint i = 0; NativeMethods.SetupDiEnumDeviceInfo(devInfoSet, i, ref devInfoData); i++)
                {
                    string hwIds = GetDeviceStringProperty(devInfoSet, ref devInfoData, NativeMethods.SPDRP_HARDWAREID);
                    if (hwIds.IndexOf("MttVDD", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        toRemove.Add(devInfoData);
                    }
                }

                for (int i = 0; i < toRemove.Count; i++)
                {
                    var item = toRemove[i];
                    NativeMethods.SetupDiCallClassInstaller(NativeMethods.DIF_REMOVE, devInfoSet, ref item);
                }
            }
            finally
            {
                NativeMethods.SetupDiDestroyDeviceInfoList(devInfoSet);
            }
        }

        private static void RemovePublishedMttVddPackages()
        {
            try
            {
                var enumPsi = new ProcessStartInfo("pnputil.exe", "/enum-drivers")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                string output;
                using (var proc = Process.Start(enumPsi))
                {
                    if (proc == null) return;
                    output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(10000);
                }

                string[] blocks = Regex.Split(output, @"\r?\n\r?\n");
                foreach (string block in blocks)
                {
                    if (block.IndexOf("mttvdd.inf", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    var match = Regex.Match(block, @"oem\d+\.inf", RegexOptions.IgnoreCase);
                    if (!match.Success)
                    {
                        continue;
                    }

                    string oemInf = match.Value;
                    var delPsi = new ProcessStartInfo("pnputil.exe", $"/delete-driver {oemInf} /uninstall /force")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (var proc = Process.Start(delPsi))
                    {
                        proc?.WaitForExit(15000);
                    }
                }
            }
            catch
            {
            }
        }

        private static string GetDeviceStringProperty(IntPtr devInfoSet, ref NativeMethods.SP_DEVINFO_DATA devInfoData, uint property)
        {
            byte[] buffer = new byte[1024];
            if (NativeMethods.SetupDiGetDeviceRegistryProperty(
                devInfoSet,
                ref devInfoData,
                property,
                out _,
                buffer,
                (uint)buffer.Length,
                out uint required) && required > 0)
            {
                return Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(required, (uint)buffer.Length)).TrimEnd('\0');
            }
            return string.Empty;
        }
    }
}
