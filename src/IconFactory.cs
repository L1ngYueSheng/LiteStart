using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LiteStart
{
    internal static class IconFactory
    {
        private const string UwpRepoPackagesSubKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

        public static int GetListIconSize()
        {
            return Math.Max(18, Math.Min(32, SystemInformation.SmallIconSize.Width + 2));
        }

        public static Icon GetWindowIcon()
        {
            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (assoc != null)
                {
                    return assoc;
                }
            }
            catch
            {
                // Fallback to generated icon
            }
            int size = Math.Max(32, Math.Min(64, SystemInformation.IconSize.Width));
            return CreateAppIcon(size);
        }

        public static Icon GetTrayIcon()
        {
            int size = Math.Max(16, Math.Min(32, SystemInformation.SmallIconSize.Width));
            return CreateAppIcon(size);
        }

        public static Icon CreateAppIcon(int size)
        {
            using (Bitmap bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);

                using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                    rect,
                    Color.FromArgb(16, 148, 128),
                    Color.FromArgb(14, 108, 178),
                    45f))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.24f))
                {
                    g.FillPath(bgBrush, path);
                }

                float strokeW = Math.Max(1.6f, size * 0.115f);
                float ringR = size * 0.23f;
                float cx = size * 0.50f;
                float cy = size * 0.53f;
                RectangleF arcRect = new RectangleF(cx - ringR, cy - ringR, ringR * 2.0f, ringR * 2.0f);

                using (Pen whitePen = new Pen(Color.White, strokeW))
                {
                    whitePen.StartCap = LineCap.Round;
                    whitePen.EndCap = LineCap.Round;
                    g.DrawArc(whitePen, arcRect, -42.0f, 264.0f);
                    g.DrawLine(whitePen, cx, size * 0.22f, cx, size * 0.50f);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        public static Bitmap CreateFallbackAppBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(100, 116, 139)))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.22f))
                {
                    g.FillPath(bg, path);
                }

                using (SolidBrush dot = new SolidBrush(Color.White))
                {
                    float barH = Math.Max(2f, size * 0.16f);
                    g.FillRectangle(dot, size * 0.26f, size * 0.26f, size * 0.48f, barH);
                    g.FillRectangle(dot, size * 0.26f, size * 0.52f, size * 0.48f, size * 0.22f);
                }
            }
            return bmp;
        }

        public static Bitmap CreateMissingFileBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 38, 38)))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.22f))
                {
                    g.FillPath(bg, path);
                }

                float stroke = Math.Max(1.6f, size * 0.12f);
                using (Pen pen = new Pen(Color.White, stroke))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, size * 0.50f, size * 0.26f, size * 0.50f, size * 0.55f);
                }
                using (SolidBrush dot = new SolidBrush(Color.White))
                {
                    float r = Math.Max(1.2f, size * 0.075f);
                    g.FillEllipse(dot, size * 0.50f - r, size * 0.72f - r, r * 2f, r * 2f);
                }
            }
            return bmp;
        }

        public static Bitmap CreateUwpFallbackBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    rect,
                    Color.FromArgb(16, 148, 128),
                    Color.FromArgb(14, 108, 178),
                    45f))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.22f))
                {
                    g.FillPath(bg, path);
                }

                using (SolidBrush tile = new SolidBrush(Color.White))
                {
                    float w = size * 0.20f;
                    float gap = size * 0.08f;
                    float x1 = size * 0.26f;
                    float x2 = x1 + w + gap;
                    float y1 = size * 0.26f;
                    float y2 = y1 + w + gap;
                    g.FillRectangle(tile, x1, y1, w, w);
                    g.FillRectangle(tile, x2, y1, w, w);
                    g.FillRectangle(tile, x1, y2, w, w);
                    g.FillRectangle(tile, x2, y2, w, w);
                }
            }
            return bmp;
        }

        public static Bitmap ExtractItemIconBitmap(StartupItem item, int size)
        {
            if (item == null || !item.FileExists)
            {
                return null;
            }

            if (item.Category == StartupCategory.UwpApp)
            {
                return TryExtractUwpLogoBitmap(item.LocationPath, size);
            }

            string targetPath = item.ExecutablePath;
            if (string.IsNullOrEmpty(targetPath) || !File.Exists(targetPath))
            {
                if (item.Category == StartupCategory.StartupFolder)
                {
                    string lnkPath = Path.Combine(item.LocationPath, item.RawName);
                    if (File.Exists(lnkPath))
                    {
                        targetPath = lnkPath;
                    }
                }
            }

            if (string.IsNullOrEmpty(targetPath) || !File.Exists(targetPath))
            {
                return null;
            }

            return ExtractShellFileIconBitmap(targetPath, size);
        }

        private static Bitmap ExtractShellFileIconBitmap(string filePath, int size)
        {
            NativeMethods.SHFILEINFOW shfi = new NativeMethods.SHFILEINFOW();
            uint flags = NativeMethods.SHGFI_ICON | (size <= 20 ? NativeMethods.SHGFI_SMALLICON : NativeMethods.SHGFI_LARGEICON);
            IntPtr res = NativeMethods.SHGetFileInfoW(
                filePath,
                0u,
                ref shfi,
                (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFOW)),
                flags
            );

            if (res == IntPtr.Zero || shfi.hIcon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                using (Icon icon = Icon.FromHandle(shfi.hIcon))
                {
                    Bitmap dst = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(dst))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        g.DrawIcon(icon, new Rectangle(0, 0, size, size));
                    }
                    return dst;
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                NativeMethods.DestroyIcon(shfi.hIcon);
            }
        }

        private static Bitmap TryExtractUwpLogoBitmap(string packageFamilyName, int size)
        {
            if (string.IsNullOrEmpty(packageFamilyName))
            {
                return null;
            }

            try
            {
                int sep = packageFamilyName.LastIndexOf('_');
                if (sep <= 0 || sep >= packageFamilyName.Length - 1)
                {
                    return null;
                }
                string prefix = packageFamilyName.Substring(0, sep) + "_";
                string suffix = "_" + packageFamilyName.Substring(sep + 1);

                string packageRoot = null;
                using (RegistryKey repo = Registry.CurrentUser.OpenSubKey(UwpRepoPackagesSubKey, false))
                {
                    if (repo == null)
                    {
                        return null;
                    }
                    string[] subNames = repo.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string pkgId = subNames[i];
                        if (pkgId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                            pkgId.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        {
                            using (RegistryKey pkgKey = repo.OpenSubKey(pkgId, false))
                            {
                                if (pkgKey != null)
                                {
                                    packageRoot = pkgKey.GetValue("PackageRootFolder") as string;
                                    break;
                                }
                            }
                        }
                    }
                }

                if (string.IsNullOrEmpty(packageRoot) || !Directory.Exists(packageRoot))
                {
                    return null;
                }

                string manifestPath = Path.Combine(packageRoot, "AppxManifest.xml");
                if (!File.Exists(manifestPath))
                {
                    return null;
                }

                string xml = File.ReadAllText(manifestPath, Encoding.UTF8);
                int open = xml.IndexOf("<Logo>", StringComparison.OrdinalIgnoreCase);
                if (open < 0)
                {
                    return null;
                }
                int close = xml.IndexOf("</Logo>", open, StringComparison.OrdinalIgnoreCase);
                if (close < 0)
                {
                    return null;
                }

                string relLogo = xml.Substring(open + 6, close - (open + 6)).Trim();
                if (relLogo.Length == 0)
                {
                    return null;
                }

                string candidate = Path.Combine(packageRoot, relLogo.Replace('/', '\\'));
                string logoFile = null;
                if (File.Exists(candidate))
                {
                    logoFile = candidate;
                }
                else
                {
                    string dir = Path.GetDirectoryName(candidate);
                    string baseName = Path.GetFileNameWithoutExtension(candidate);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        string[] matches = Directory.GetFiles(dir, baseName + "*.png");
                        if (matches.Length > 0)
                        {
                            logoFile = matches[0];
                        }
                    }
                }

                if (string.IsNullOrEmpty(logoFile) || !File.Exists(logoFile))
                {
                    return null;
                }

                using (FileStream fs = new FileStream(logoFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image src = Image.FromStream(fs))
                {
                    return ResizeBitmap(src, size);
                }
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap ResizeBitmap(Image src, int size)
        {
            Bitmap dst = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(src, new Rectangle(0, 0, size, size));
            }
            return dst;
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
