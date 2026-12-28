using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BlackKeep.Services;

namespace BlackKeep.Models
{
    public enum AppLanguage
    {
        System = 0,
        ZhCn = 1,
        EnUs = 2
    }

    public enum UiStyle
    {
        Miuix = 0,
        Material = 1
    }

    public enum ThemeColorMode
    {
        System = 0,
        Light = 1,
        Dark = 2,
        PureBlack = 3
    }

    // 强调色预设选项
    public sealed class AccentOption
    {
        public string NameKey { get; }
        public string Hex { get; }

        public AccentOption(string nameKey, string hex)
        {
            NameKey = nameKey;
            Hex = hex;
        }

        public static readonly string DefaultHex = "#FF9CA8";

        public static readonly IReadOnlyList<AccentOption> Presets = new List<AccentOption>
        {
            new AccentOption("AccentSakura", "#FF9CA8"),
            new AccentOption("AccentBlue", "#2196F3"),
            new AccentOption("AccentTeal", "#009688"),
            new AccentOption("AccentGreen", "#4FAF50"),
            new AccentOption("AccentPurple", "#9C27B0"),
            new AccentOption("AccentOrange", "#FF9800"),
            new AccentOption("AccentRed", "#F44336"),
            new AccentOption("AccentSlate", "#607D8F")
        };

        // 校验并统一色值为 #RRGGBB 大写格式
        public static string NormalizeHex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return DefaultHex;
            }

            string trimmed = hex.Trim();
            if (!trimmed.StartsWith("#", StringComparison.Ordinal))
            {
                trimmed = "#" + trimmed;
            }

            if (trimmed.Length == 7 && uint.TryParse(trimmed.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
            {
                return trimmed.ToUpperInvariant();
            }

            return DefaultHex;
        }

        // 获取当前语言下的颜色名称
        public static string GetDisplayName(string hex)
        {
            string normalized = NormalizeHex(hex);
            var matched = Presets.FirstOrDefault(p => string.Equals(p.Hex, normalized, StringComparison.OrdinalIgnoreCase));
            return matched != null ? LocalizationService.T(matched.NameKey) : normalized;
        }
    }
}
