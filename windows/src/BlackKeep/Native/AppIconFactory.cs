using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;

namespace BlackKeep.Native
{
    public static class AppIconFactory
    {
        private const string IconPackUri = "pack://application:,,,/Assets/BlackKeep.ico";
        private static Icon _windowBigIcon;
        private static Icon _windowSmallIcon;

        public static Icon CreateTrayIcon(bool isActive)
        {
            Icon baseIcon = LoadBaseIcon(32);
            if (!isActive)
            {
                return baseIcon;
            }

            using (baseIcon)
            using (var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawIcon(baseIcon, new Rectangle(0, 0, 32, 32));

                using (var ringBrush = new SolidBrush(Color.FromArgb(255, 11, 13, 18)))
                using (var dotBrush = new SolidBrush(Color.FromArgb(255, 34, 197, 94)))
                {
                    g.FillEllipse(ringBrush, 19, 19, 12, 12);
                    g.FillEllipse(dotBrush, 21, 21, 8, 8);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var tempIcon = Icon.FromHandle(hIcon))
                    {
                        return (Icon)tempIcon.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        public static BitmapSource CreateWpfIcon()
        {
            try
            {
                Stream iconStream = OpenIconStream();
                if (iconStream != null)
                {
                    using (iconStream)
                    {
                        var decoder = new IconBitmapDecoder(
                            iconStream,
                            BitmapCreateOptions.PreservePixelFormat,
                            BitmapCacheOption.OnLoad);

                        var largest = decoder.Frames
                            .OrderByDescending(f => f.PixelWidth)
                            .ThenByDescending(f => f.PixelHeight)
                            .FirstOrDefault();

                        if (largest != null)
                        {
                            largest.Freeze();
                            return largest;
                        }
                    }
                }
            }
            catch
            {
                // Fallback below
            }

            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(IconPackUri, UriKind.Absolute);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch
            {
                return null;
            }
        }

        public static void ApplyWindowIcons(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;

            try
            {
                int bigSize = Math.Max(48, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXICON));
                int smallSize = Math.Max(24, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSMICON));

                _windowBigIcon?.Dispose();
                _windowSmallIcon?.Dispose();

                _windowBigIcon = LoadBaseIcon(bigSize);
                _windowSmallIcon = LoadBaseIcon(smallSize);

                NativeMethods.SendMessage(hwnd, NativeMethods.WM_SETICON, new IntPtr(NativeMethods.ICON_BIG), _windowBigIcon.Handle);
                NativeMethods.SendMessage(hwnd, NativeMethods.WM_SETICON, new IntPtr(NativeMethods.ICON_SMALL), _windowSmallIcon.Handle);
            }
            catch
            {
                // Non-critical fallback to embedded Win32 exe icon
            }
        }

        public static void DisposeWindowIcons()
        {
            _windowBigIcon?.Dispose();
            _windowBigIcon = null;
            _windowSmallIcon?.Dispose();
            _windowSmallIcon = null;
        }

        private static Stream OpenIconStream()
        {
            try
            {
                var resourceInfo = Application.GetResourceStream(new Uri(IconPackUri, UriKind.Absolute));
                if (resourceInfo?.Stream != null)
                {
                    return resourceInfo.Stream;
                }
            }
            catch
            {
                // Running outside WPF pack context (e.g. unit tests)
            }

            try
            {
                var asm = typeof(AppIconFactory).Assembly;
                using (var resStream = asm.GetManifestResourceStream(asm.GetName().Name + ".g.resources"))
                {
                    if (resStream != null)
                    {
                        using (var reader = new System.Resources.ResourceReader(resStream))
                        {
                            var enumerator = reader.GetEnumerator();
                            while (enumerator.MoveNext())
                            {
                                string key = enumerator.Key as string;
                                if (key != null && key.Equals("assets/blackkeep.ico", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (enumerator.Value is Stream entryStream)
                                    {
                                        var ms = new MemoryStream();
                                        entryStream.CopyTo(ms);
                                        ms.Position = 0;
                                        return ms;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            string diskPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "BlackKeep.ico");
            if (File.Exists(diskPath))
            {
                return File.OpenRead(diskPath);
            }

            return null;
        }

        private static Icon LoadBaseIcon(int size)
        {
            try
            {
                Stream stream = OpenIconStream();
                if (stream != null)
                {
                    using (stream)
                    using (var icon = new Icon(stream, new System.Drawing.Size(size, size)))
                    {
                        return (Icon)icon.Clone();
                    }
                }
            }
            catch
            {
            }

            return RenderFallbackIcon(size);
        }

        private static Icon RenderFallbackIcon(int size)
        {
            using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var bgBrush = new SolidBrush(Color.FromArgb(255, 15, 17, 21)))
                using (var borderPen = new Pen(Color.FromArgb(255, 52, 62, 82), 1.5f))
                {
                    g.FillEllipse(bgBrush, 1, 1, size - 2, size - 2);
                    g.DrawEllipse(borderPen, 1, 1, size - 2, size - 2);
                }

                float d = size * 0.58f;
                float x = (size - d) * 0.48f;
                float y = (size - d) * 0.50f;
                using (var outer = new GraphicsPath())
                using (var cut = new GraphicsPath())
                {
                    outer.AddEllipse(x, y, d, d);
                    cut.AddEllipse(x + d * 0.31f, y - d * 0.05f, d * 0.78f, d * 0.78f);
                    using (var region = new Region(outer))
                    using (var moonBrush = new SolidBrush(Color.FromArgb(255, 59, 130, 246)))
                    {
                        region.Exclude(cut);
                        g.FillRegion(moonBrush, region);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var tempIcon = Icon.FromHandle(hIcon))
                    {
                        return (Icon)tempIcon.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }
    }
}
