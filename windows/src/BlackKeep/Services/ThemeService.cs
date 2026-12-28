using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BlackKeep.Models;
using Microsoft.Win32;

namespace BlackKeep.Services
{
    public sealed class ThemePalette
    {
        public bool IsDark { get; set; }
        public bool IsPureBlack { get; set; }
        public UiStyle UiStyle { get; set; }
        public string AccentHex { get; set; }

        public Color PageBg { get; set; }
        public Color CardBg { get; set; }
        public Color CardHoverBg { get; set; }
        public Color CardBorder { get; set; }
        public Color ElevatedBg { get; set; }
        public Color FloatingBarBg { get; set; }
        public Color FloatingBarBorder { get; set; }

        public Color TextPrimary { get; set; }
        public Color TextSecondary { get; set; }
        public Color TextMuted { get; set; }
        public Color Divider { get; set; }

        public Color Accent { get; set; }
        public Color OnAccent { get; set; }
        public Color AccentContainer { get; set; }
        public Color OnAccentContainer { get; set; }
        public Color SecondaryContainer { get; set; }
        public Color OnSecondaryContainer { get; set; }

        public Color HeroIdleBg { get; set; }
        public Color HeroIdleFg { get; set; }
        public Color HeroIdleSubFg { get; set; }
        public Color HeroIdleDecor { get; set; }

        public Color HeroActiveBg { get; set; }
        public Color HeroActiveFg { get; set; }
        public Color HeroActiveSubFg { get; set; }
        public Color HeroActiveDecor { get; set; }

        public Color HeroTagBg { get; set; }
        public Color HeroTagFg { get; set; }

        public Color SwitchTrackOff { get; set; }
        public Color SwitchTrackBorderOff { get; set; }
        public Color SwitchThumbOff { get; set; }
        public Color SwitchTrackOn { get; set; }
        public Color SwitchThumbOn { get; set; }

        public Color DangerBg { get; set; }
        public Color DangerFg { get; set; }

        public Color PopupBg { get; set; }
        public Color PopupBorder { get; set; }

        public double HeroRadius { get; set; }
        public double TileRadius { get; set; }
        public double CardRadius { get; set; }
        public double ButtonRadius { get; set; }
        public double InnerItemRadius { get; set; }
        public double RowGap { get; set; }
    }

    public sealed class ThemeService
    {
        public ThemePalette CurrentPalette { get; private set; }

        public event EventHandler<ThemePalette> ThemeChanged;

        public static bool DetectSystemDarkMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    object val = key?.GetValue("AppsUseLightTheme");
                    if (val is int intVal)
                    {
                        return intVal == 0;
                    }
                }
            }
            catch
            {
                // Default to dark if registry lookup is unavailable
            }

            return true;
        }

        public ThemePalette Apply(Application app, UiStyle style, ThemeColorMode colorMode, string accentHex)
        {
            var palette = BuildPalette(style, colorMode, accentHex);
            CurrentPalette = palette;

            if (app != null)
            {
                ApplyToApplication(app, palette);
            }

            ThemeChanged?.Invoke(this, palette);
            return palette;
        }

        public static ThemePalette BuildPalette(UiStyle style, ThemeColorMode colorMode, string accentHex)
        {
            bool isDark;
            bool isPureBlack = false;
            switch (colorMode)
            {
                case ThemeColorMode.Light:
                    isDark = false;
                    break;
                case ThemeColorMode.Dark:
                    isDark = true;
                    break;
                case ThemeColorMode.PureBlack:
                    isDark = true;
                    isPureBlack = true;
                    break;
                case ThemeColorMode.System:
                default:
                    isDark = DetectSystemDarkMode();
                    break;
            }

            string normalizedHex = AccentOption.NormalizeHex(accentHex);
            Color seed = ParseHex(normalizedHex);

            return style == UiStyle.Material
                ? BuildMaterialPalette(seed, normalizedHex, isDark, isPureBlack)
                : BuildMiuixPalette(seed, normalizedHex, isDark, isPureBlack);
        }

        private static ThemePalette BuildMiuixPalette(Color seed, string normalizedHex, bool isDark, bool isPureBlack)
        {
            Color accent = isDark ? Mix(seed, Colors.White, 0.12) : Mix(seed, Colors.Black, 0.08);
            // Keep bright colors like Sakura readable in light mode text/accent slots
            if (!isDark && RelativeLuminance(seed) > 0.48)
            {
                accent = Mix(seed, Color.FromRgb(120, 48, 66), 0.28);
            }
            Color onAccent = GetContrastForeground(accent);

            if (!isDark)
            {
                Color pageBg = Color.FromRgb(247, 247, 247); // #F7F7F7
                Color cardBg = Colors.White;
                Color cardHover = Color.FromRgb(242, 242, 244);
                Color elevated = Color.FromRgb(239, 239, 241); // #EFEFF1
                Color accentContainer = Mix(seed, Colors.White, 0.80);
                Color onAccentContainer = Mix(accent, Color.FromRgb(24, 24, 28), 0.45);
                Color secondaryContainer = Color.FromRgb(239, 240, 244);
                Color onSecondaryContainer = Color.FromRgb(42, 46, 56);

                Color heroActiveBg = Mix(seed, Color.FromRgb(255, 255, 255), 0.78);
                Color heroActiveFg = Mix(accent, Color.FromRgb(18, 20, 24), 0.55);
                Color heroActiveSub = Mix(accent, Color.FromRgb(58, 64, 74), 0.58);

                return new ThemePalette
                {
                    IsDark = false,
                    IsPureBlack = false,
                    UiStyle = UiStyle.Miuix,
                    AccentHex = normalizedHex,
                    PageBg = pageBg,
                    CardBg = cardBg,
                    CardHoverBg = cardHover,
                    CardBorder = Color.FromArgb(14, 0, 0, 0),
                    ElevatedBg = elevated,
                    FloatingBarBg = Color.FromArgb(245, 255, 255, 255),
                    FloatingBarBorder = Color.FromArgb(20, 0, 0, 0),
                    TextPrimary = Color.FromRgb(24, 25, 28),
                    TextSecondary = Color.FromRgb(98, 102, 112),
                    TextMuted = Color.FromRgb(142, 146, 156),
                    Divider = Color.FromArgb(18, 0, 0, 0),
                    Accent = accent,
                    OnAccent = onAccent,
                    AccentContainer = accentContainer,
                    OnAccentContainer = onAccentContainer,
                    SecondaryContainer = secondaryContainer,
                    OnSecondaryContainer = onSecondaryContainer,
                    HeroIdleBg = Colors.White,
                    HeroIdleFg = Color.FromRgb(24, 25, 28),
                    HeroIdleSubFg = Color.FromRgb(106, 110, 120),
                    HeroIdleDecor = Mix(accent, Color.FromRgb(200, 206, 218), 0.55),
                    HeroActiveBg = heroActiveBg,
                    HeroActiveFg = heroActiveFg,
                    HeroActiveSubFg = heroActiveSub,
                    HeroActiveDecor = accent,
                    HeroTagBg = Mix(accent, Colors.White, 0.65),
                    HeroTagFg = heroActiveFg,
                    SwitchTrackOff = Color.FromRgb(226, 228, 232),
                    SwitchTrackBorderOff = Color.FromArgb(0, 0, 0, 0),
                    SwitchThumbOff = Colors.White,
                    SwitchTrackOn = accent,
                    SwitchThumbOn = Colors.White,
                    DangerBg = Color.FromRgb(254, 226, 226),
                    DangerFg = Color.FromRgb(185, 28, 28),
                    PopupBg = Colors.White,
                    PopupBorder = Color.FromArgb(26, 0, 0, 0),
                    HeroRadius = 16,
                    TileRadius = 16,
                    CardRadius = 16,
                    ButtonRadius = 12,
                    InnerItemRadius = 0,
                    RowGap = 0
                };
            }
            else
            {
                Color pageBg = isPureBlack ? Colors.Black : Color.FromRgb(18, 18, 20); // #121214
                Color cardBg = isPureBlack ? Color.FromRgb(20, 20, 22) : Color.FromRgb(30, 30, 34); // #1E1E22
                Color cardHover = isPureBlack ? Color.FromRgb(30, 30, 34) : Color.FromRgb(40, 40, 46);
                Color elevated = isPureBlack ? Color.FromRgb(30, 30, 34) : Color.FromRgb(42, 42, 48);
                Color accentContainer = Mix(seed, cardBg, 0.72);
                Color onAccentContainer = Mix(seed, Colors.White, 0.62);
                Color secondaryContainer = isPureBlack ? Color.FromRgb(34, 34, 38) : Color.FromRgb(46, 47, 54);
                Color onSecondaryContainer = Color.FromRgb(228, 230, 236);

                Color heroActiveBg = Mix(seed, isPureBlack ? Color.FromRgb(14, 14, 16) : Color.FromRgb(22, 22, 26), 0.74);
                Color heroActiveFg = Color.FromRgb(245, 246, 248);
                Color heroActiveSub = Mix(seed, Color.FromRgb(210, 214, 222), 0.62);

                return new ThemePalette
                {
                    IsDark = true,
                    IsPureBlack = isPureBlack,
                    UiStyle = UiStyle.Miuix,
                    AccentHex = normalizedHex,
                    PageBg = pageBg,
                    CardBg = cardBg,
                    CardHoverBg = cardHover,
                    CardBorder = Color.FromArgb(isPureBlack ? (byte)24 : (byte)16, 255, 255, 255),
                    ElevatedBg = elevated,
                    FloatingBarBg = isPureBlack ? Color.FromArgb(242, 22, 22, 26) : Color.FromArgb(242, 34, 34, 40),
                    FloatingBarBorder = Color.FromArgb(26, 255, 255, 255),
                    TextPrimary = Color.FromRgb(242, 242, 245),
                    TextSecondary = Color.FromRgb(166, 170, 180),
                    TextMuted = Color.FromRgb(120, 124, 134),
                    Divider = Color.FromArgb(20, 255, 255, 255),
                    Accent = accent,
                    OnAccent = onAccent,
                    AccentContainer = accentContainer,
                    OnAccentContainer = onAccentContainer,
                    SecondaryContainer = secondaryContainer,
                    OnSecondaryContainer = onSecondaryContainer,
                    HeroIdleBg = cardBg,
                    HeroIdleFg = Color.FromRgb(242, 242, 245),
                    HeroIdleSubFg = Color.FromRgb(158, 162, 172),
                    HeroIdleDecor = Mix(accent, Color.FromRgb(110, 114, 124), 0.62),
                    HeroActiveBg = heroActiveBg,
                    HeroActiveFg = heroActiveFg,
                    HeroActiveSubFg = heroActiveSub,
                    HeroActiveDecor = accent,
                    HeroTagBg = Mix(seed, cardBg, 0.56),
                    HeroTagFg = Mix(seed, Colors.White, 0.68),
                    SwitchTrackOff = isPureBlack ? Color.FromRgb(44, 44, 50) : Color.FromRgb(58, 59, 66),
                    SwitchTrackBorderOff = Color.FromArgb(0, 0, 0, 0),
                    SwitchThumbOff = Color.FromRgb(220, 222, 228),
                    SwitchTrackOn = accent,
                    SwitchThumbOn = onAccent,
                    DangerBg = Color.FromRgb(92, 26, 30),
                    DangerFg = Color.FromRgb(254, 202, 202),
                    PopupBg = isPureBlack ? Color.FromRgb(22, 22, 26) : Color.FromRgb(34, 34, 40),
                    PopupBorder = Color.FromArgb(28, 255, 255, 255),
                    HeroRadius = 16,
                    TileRadius = 16,
                    CardRadius = 16,
                    ButtonRadius = 12,
                    InnerItemRadius = 0,
                    RowGap = 0
                };
            }
        }

        private static ThemePalette BuildMaterialPalette(Color seed, string normalizedHex, bool isDark, bool isPureBlack)
        {
            Color accent = isDark ? Mix(seed, Colors.White, 0.18) : Mix(seed, Color.FromRgb(40, 24, 32), 0.14);
            if (!isDark && RelativeLuminance(seed) > 0.48)
            {
                accent = Mix(seed, Color.FromRgb(112, 34, 56), 0.34);
            }
            Color onAccent = GetContrastForeground(accent);

            if (!isDark)
            {
                // M3 tonal surfaceContainer tint from seed
                Color pageBg = Mix(seed, Color.FromRgb(246, 245, 248), 0.94);
                Color cardBg = Mix(seed, Colors.White, 0.985);
                Color cardHover = Mix(seed, Color.FromRgb(236, 234, 240), 0.90);
                Color elevated = Mix(seed, Color.FromRgb(235, 232, 239), 0.88);
                Color accentContainer = Mix(seed, Colors.White, 0.68);
                Color onAccentContainer = Mix(accent, Color.FromRgb(20, 14, 18), 0.48);
                Color secondaryContainer = Mix(seed, Color.FromRgb(232, 228, 236), 0.82);
                Color onSecondaryContainer = Color.FromRgb(34, 30, 40);

                Color heroIdleBg = Mix(seed, Color.FromRgb(238, 234, 242), 0.88);
                Color heroActiveBg = accentContainer;

                return new ThemePalette
                {
                    IsDark = false,
                    IsPureBlack = false,
                    UiStyle = UiStyle.Material,
                    AccentHex = normalizedHex,
                    PageBg = pageBg,
                    CardBg = cardBg,
                    CardHoverBg = cardHover,
                    CardBorder = Color.FromArgb(0, 0, 0, 0),
                    ElevatedBg = elevated,
                    FloatingBarBg = Mix(seed, Color.FromRgb(242, 239, 246), 0.88),
                    FloatingBarBorder = Color.FromArgb(18, 0, 0, 0),
                    TextPrimary = Color.FromRgb(28, 25, 31),
                    TextSecondary = Color.FromRgb(82, 76, 88),
                    TextMuted = Color.FromRgb(126, 120, 134),
                    Divider = pageBg,
                    Accent = accent,
                    OnAccent = onAccent,
                    AccentContainer = accentContainer,
                    OnAccentContainer = onAccentContainer,
                    SecondaryContainer = secondaryContainer,
                    OnSecondaryContainer = onSecondaryContainer,
                    HeroIdleBg = heroIdleBg,
                    HeroIdleFg = Color.FromRgb(28, 25, 31),
                    HeroIdleSubFg = Color.FromRgb(82, 76, 88),
                    HeroIdleDecor = Mix(accent, heroIdleBg, 0.78),
                    HeroActiveBg = heroActiveBg,
                    HeroActiveFg = onAccentContainer,
                    HeroActiveSubFg = Mix(onAccentContainer, heroActiveBg, 0.25),
                    HeroActiveDecor = Mix(accent, heroActiveBg, 0.65),
                    HeroTagBg = onAccentContainer,
                    HeroTagFg = heroActiveBg,
                    SwitchTrackOff = elevated,
                    SwitchTrackBorderOff = Color.FromRgb(126, 120, 134),
                    SwitchThumbOff = Color.FromRgb(118, 112, 126),
                    SwitchTrackOn = accent,
                    SwitchThumbOn = onAccent,
                    DangerBg = Color.FromRgb(255, 218, 214),
                    DangerFg = Color.FromRgb(147, 0, 10),
                    PopupBg = Mix(seed, Color.FromRgb(246, 243, 249), 0.92),
                    PopupBorder = Color.FromArgb(24, 0, 0, 0),
                    HeroRadius = 28,
                    TileRadius = 22,
                    CardRadius = 22,
                    ButtonRadius = 20,
                    InnerItemRadius = 10,
                    RowGap = 3
                };
            }
            else
            {
                Color pageBg = isPureBlack ? Colors.Black : Mix(seed, Color.FromRgb(19, 18, 22), 0.94);
                Color cardBg = isPureBlack ? Mix(seed, Color.FromRgb(22, 21, 27), 0.94) : Mix(seed, Color.FromRgb(30, 29, 35), 0.92);
                Color cardHover = isPureBlack ? Mix(seed, Color.FromRgb(34, 33, 40), 0.90) : Mix(seed, Color.FromRgb(42, 40, 48), 0.90);
                Color elevated = isPureBlack ? Mix(seed, Color.FromRgb(36, 35, 42), 0.90) : Mix(seed, Color.FromRgb(44, 42, 52), 0.88);
                Color accentContainer = Mix(seed, isPureBlack ? Color.FromRgb(20, 18, 24) : Color.FromRgb(34, 30, 40), 0.62);
                Color onAccentContainer = Mix(seed, Colors.White, 0.66);
                Color secondaryContainer = Mix(seed, isPureBlack ? Color.FromRgb(34, 32, 40) : Color.FromRgb(48, 45, 56), 0.80);
                Color onSecondaryContainer = Mix(seed, Color.FromRgb(234, 230, 238), 0.78);

                Color heroIdleBg = cardBg;
                Color heroActiveBg = accentContainer;

                return new ThemePalette
                {
                    IsDark = true,
                    IsPureBlack = isPureBlack,
                    UiStyle = UiStyle.Material,
                    AccentHex = normalizedHex,
                    PageBg = pageBg,
                    CardBg = cardBg,
                    CardHoverBg = cardHover,
                    CardBorder = Color.FromArgb(isPureBlack ? (byte)20 : (byte)0, 255, 255, 255),
                    ElevatedBg = elevated,
                    FloatingBarBg = isPureBlack ? Mix(seed, Color.FromRgb(24, 23, 29), 0.92) : Mix(seed, Color.FromRgb(38, 36, 44), 0.90),
                    FloatingBarBorder = Color.FromArgb(24, 255, 255, 255),
                    TextPrimary = Color.FromRgb(234, 230, 236),
                    TextSecondary = Color.FromRgb(184, 178, 190),
                    TextMuted = Color.FromRgb(138, 132, 146),
                    Divider = pageBg,
                    Accent = accent,
                    OnAccent = onAccent,
                    AccentContainer = accentContainer,
                    OnAccentContainer = onAccentContainer,
                    SecondaryContainer = secondaryContainer,
                    OnSecondaryContainer = onSecondaryContainer,
                    HeroIdleBg = heroIdleBg,
                    HeroIdleFg = Color.FromRgb(234, 230, 236),
                    HeroIdleSubFg = Color.FromRgb(176, 170, 182),
                    HeroIdleDecor = Mix(accent, heroIdleBg, 0.80),
                    HeroActiveBg = heroActiveBg,
                    HeroActiveFg = onAccentContainer,
                    HeroActiveSubFg = Mix(onAccentContainer, heroActiveBg, 0.28),
                    HeroActiveDecor = Mix(accent, heroActiveBg, 0.58),
                    HeroTagBg = onAccentContainer,
                    HeroTagFg = heroActiveBg,
                    SwitchTrackOff = elevated,
                    SwitchTrackBorderOff = Color.FromRgb(144, 138, 152),
                    SwitchThumbOff = Color.FromRgb(150, 144, 158),
                    SwitchTrackOn = accent,
                    SwitchThumbOn = onAccent,
                    DangerBg = Color.FromRgb(147, 0, 10),
                    DangerFg = Color.FromRgb(255, 218, 214),
                    PopupBg = isPureBlack ? Color.FromRgb(26, 25, 31) : Mix(seed, Color.FromRgb(38, 36, 44), 0.92),
                    PopupBorder = Color.FromArgb(28, 255, 255, 255),
                    HeroRadius = 28,
                    TileRadius = 22,
                    CardRadius = 22,
                    ButtonRadius = 20,
                    InnerItemRadius = 10,
                    RowGap = 3
                };
            }
        }

        public static void ApplyToApplication(Application app, ThemePalette p)
        {
            var r = app.Resources;
            SetBrush(r, "Theme.PageBg", p.PageBg);
            SetBrush(r, "Theme.CardBg", p.CardBg);
            SetBrush(r, "Theme.CardHoverBg", p.CardHoverBg);
            SetBrush(r, "Theme.CardBorder", p.CardBorder);
            SetBrush(r, "Theme.ElevatedBg", p.ElevatedBg);
            SetBrush(r, "Theme.FloatingBarBg", p.FloatingBarBg);
            SetBrush(r, "Theme.FloatingBarBorder", p.FloatingBarBorder);

            SetBrush(r, "Theme.TextPrimary", p.TextPrimary);
            SetBrush(r, "Theme.TextSecondary", p.TextSecondary);
            SetBrush(r, "Theme.TextMuted", p.TextMuted);
            SetBrush(r, "Theme.Divider", p.Divider);

            SetBrush(r, "Theme.Accent", p.Accent);
            SetBrush(r, "Theme.OnAccent", p.OnAccent);
            SetBrush(r, "Theme.AccentContainer", p.AccentContainer);
            SetBrush(r, "Theme.OnAccentContainer", p.OnAccentContainer);
            SetBrush(r, "Theme.SecondaryContainer", p.SecondaryContainer);
            SetBrush(r, "Theme.OnSecondaryContainer", p.OnSecondaryContainer);

            SetBrush(r, "Theme.HeroIdleBg", p.HeroIdleBg);
            SetBrush(r, "Theme.HeroIdleFg", p.HeroIdleFg);
            SetBrush(r, "Theme.HeroIdleSubFg", p.HeroIdleSubFg);
            SetBrush(r, "Theme.HeroIdleDecor", p.HeroIdleDecor);

            SetBrush(r, "Theme.HeroActiveBg", p.HeroActiveBg);
            SetBrush(r, "Theme.HeroActiveFg", p.HeroActiveFg);
            SetBrush(r, "Theme.HeroActiveSubFg", p.HeroActiveSubFg);
            SetBrush(r, "Theme.HeroActiveDecor", p.HeroActiveDecor);

            SetBrush(r, "Theme.HeroTagBg", p.HeroTagBg);
            SetBrush(r, "Theme.HeroTagFg", p.HeroTagFg);

            SetBrush(r, "Theme.SwitchTrackOff", p.SwitchTrackOff);
            SetBrush(r, "Theme.SwitchTrackBorderOff", p.SwitchTrackBorderOff);
            SetBrush(r, "Theme.SwitchThumbOff", p.SwitchThumbOff);
            SetBrush(r, "Theme.SwitchTrackOn", p.SwitchTrackOn);
            SetBrush(r, "Theme.SwitchThumbOn", p.SwitchThumbOn);

            SetBrush(r, "Theme.DangerBg", p.DangerBg);
            SetBrush(r, "Theme.DangerFg", p.DangerFg);

            SetBrush(r, "Theme.PopupBg", p.PopupBg);
            SetBrush(r, "Theme.PopupBorder", p.PopupBorder);

            r["Theme.HeroCorner"] = new CornerRadius(p.HeroRadius);
            r["Theme.TileCorner"] = new CornerRadius(p.TileRadius);
            r["Theme.CardCorner"] = new CornerRadius(p.CardRadius);
            r["Theme.PillCorner"] = new CornerRadius(p.ButtonRadius);
            r["Theme.InnerItemCorner"] = new CornerRadius(p.InnerItemRadius);
        }

        private static void SetBrush(ResourceDictionary resources, string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }

        public static Color ParseHex(string hex)
        {
            string normalized = AccentOption.NormalizeHex(hex);
            byte r = byte.Parse(normalized.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte g = byte.Parse(normalized.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte b = byte.Parse(normalized.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromRgb(r, g, b);
        }

        private static Color Mix(Color a, Color b, double weightB)
        {
            double w = Math.Max(0.0, Math.Min(1.0, weightB));
            double inv = 1.0 - w;
            byte r = (byte)Math.Round(a.R * inv + b.R * w);
            byte g = (byte)Math.Round(a.G * inv + b.G * w);
            byte bl = (byte)Math.Round(a.B * inv + b.B * w);
            return Color.FromRgb(r, g, bl);
        }

        private static double RelativeLuminance(Color c)
        {
            double r = c.R / 255.0;
            double g = c.G / 255.0;
            double b = c.B / 255.0;
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }

        private static Color GetContrastForeground(Color background)
        {
            return RelativeLuminance(background) > 0.56
                ? Color.FromRgb(26, 22, 24)
                : Colors.White;
        }
    }
}
