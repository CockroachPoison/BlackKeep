using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using BlackKeep.Models;

namespace BlackKeep.Services
{
    public sealed class SettingsService
    {
        private const string ConfigFileName = "BlackKeep.config.json";
        private readonly string _configPath;

        public string ConfigPath => _configPath;

        public SettingsService()
        {
            _configPath = ResolveConfigPath();
        }

        public SettingsService(string customPath)
        {
            if (string.IsNullOrWhiteSpace(customPath))
            {
                throw new ArgumentException("Config path cannot be empty.", nameof(customPath));
            }
            _configPath = customPath;
        }

        public AppSettings Load()
        {
            try
            {
                if (!File.Exists(_configPath))
                {
                    return new AppSettings();
                }

                byte[] bytes = File.ReadAllBytes(_configPath);
                if (bytes.Length == 0)
                {
                    return new AppSettings();
                }

                var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                using (var ms = new MemoryStream(bytes))
                {
                    var loaded = serializer.ReadObject(ms) as AppSettings;
                    if (loaded == null)
                    {
                        return new AppSettings();
                    }
                    loaded.Normalize();
                    return loaded;
                }
            }
            catch
            {
                return new AppSettings();
            }
        }

        public bool Save(AppSettings settings)
        {
            if (settings == null)
            {
                return false;
            }

            try
            {
                settings.Normalize();
                string dir = Path.GetDirectoryName(_configPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                using (var ms = new MemoryStream())
                {
                    using (var writer = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, ownsStream: false, indent: true, indentChars: "  "))
                    {
                        serializer.WriteObject(writer, settings);
                        writer.Flush();
                    }
                    File.WriteAllBytes(_configPath, ms.ToArray());
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ResolveConfigPath()
        {
            string portableDir = AppDomain.CurrentDomain.BaseDirectory;
            if (IsDirectoryWritable(portableDir))
            {
                return Path.Combine(portableDir, ConfigFileName);
            }

            string appDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "BlackKeep");
            return Path.Combine(appDataDir, ConfigFileName);
        }

        private static bool IsDirectoryWritable(string directory)
        {
            try
            {
                if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                {
                    return false;
                }

                string probeFile = Path.Combine(directory, $".blackkeep_write_test_{Guid.NewGuid():N}.tmp");
                using (File.Create(probeFile, 1, FileOptions.DeleteOnClose))
                {
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
