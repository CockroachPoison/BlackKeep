using System;
using System.Reflection;
using Microsoft.Win32;

namespace BlackKeep.Services
{
    public sealed class AutoStartService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "BlackKeep";

        public static string FormatCommand(string executablePath)
        {
            string trimmed = (executablePath ?? string.Empty).Trim().Trim('"');
            return $"\"{trimmed}\" --minimized";
        }

        public bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false))
                {
                    var value = key?.GetValue(ValueName) as string;
                    return !string.IsNullOrWhiteSpace(value);
                }
            }
            catch
            {
                return false;
            }
        }

        public bool SetEnabled(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true))
                {
                    if (key == null) return false;

                    if (enable)
                    {
                        string exePath = Assembly.GetEntryAssembly()?.Location;
                        if (string.IsNullOrWhiteSpace(exePath))
                        {
                            return false;
                        }
                        key.SetValue(ValueName, FormatCommand(exePath), RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(ValueName, throwOnMissingValue: false);
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
