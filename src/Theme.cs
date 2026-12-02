using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Microsoft.Win32;

namespace UniversalBrightnessSlider
{
    internal sealed class Palette
    {
        public bool Dark;
        public Color Back;
        public Color Border;
        public Color Separator;
        public Color Text;
        public Color SubText;
        public Color Disabled;
        public Color Track;
        public Color Accent;
        public Color OnAccent;
        public Color ThumbOuter;
        public Color ThumbBorder;
    }

    /// <summary>Colours that follow the Windows light/dark setting, and the drawn sun symbol.</summary>
    internal static class Theme
    {
        private const string PersonalizeKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize";

        /// <summary>True when the taskbar and flyouts are light. Older Windows without the setting counts as dark.</summary>
        public static bool SystemUsesLight()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, false))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("SystemUsesLightTheme");
                        if (v is int)
                        {
                            return (int)v != 0;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        public static bool IsWindows11()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", false))
                {
                    if (key != null)
                    {
                        int build;
                        if (int.TryParse(key.GetValue("CurrentBuildNumber") as string, out build))
                        {
                            return build >= 22000;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        private static Color SystemAccent()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\DWM", false))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("AccentColor");
                        if (v is int)
                        {
                            // Stored as 0xAABBGGRR.
                            uint abgr = unchecked((uint)(int)v);
                            return Color.FromArgb((int)(abgr & 0xFF), (int)((abgr >> 8) & 0xFF), (int)((abgr >> 16) & 0xFF));
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return Color.FromArgb(0, 120, 212);
        }

        private static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        private static double Luminance(Color c)
        {
            return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
        }

        public static Palette Current()
        {
            Palette p = new Palette();
            Color accent = SystemAccent();
            p.Dark = !SystemUsesLight();
            if (p.Dark)
            {
                p.Back = Color.FromArgb(44, 44, 44);
                p.Border = Color.FromArgb(72, 72, 72);
                p.Separator = Color.FromArgb(62, 62, 62);
                p.Text = Color.FromArgb(255, 255, 255);
                p.SubText = Color.FromArgb(200, 200, 200);
                p.Disabled = Color.FromArgb(125, 125, 125);
                p.Track = Color.FromArgb(138, 138, 138);
                p.ThumbOuter = Color.FromArgb(69, 69, 69);
                p.ThumbBorder = Color.FromArgb(90, 90, 90);
                // A dark accent is hard to see on a dark flyout, so lift it the way Windows does.
                p.Accent = Luminance(accent) < 0.55 ? Blend(accent, Color.White, 0.45) : accent;
                p.OnAccent = Color.FromArgb(20, 20, 20);
            }
            else
            {
                p.Back = Color.FromArgb(243, 243, 243);
                p.Border = Color.FromArgb(200, 200, 200);
                p.Separator = Color.FromArgb(222, 222, 222);
                p.Text = Color.FromArgb(27, 27, 27);
                p.SubText = Color.FromArgb(92, 92, 92);
                p.Disabled = Color.FromArgb(160, 160, 160);
                p.Track = Color.FromArgb(138, 138, 138);
                p.ThumbOuter = Color.FromArgb(255, 255, 255);
                p.ThumbBorder = Color.FromArgb(196, 196, 196);
                p.Accent = Luminance(accent) > 0.6 ? Blend(accent, Color.Black, 0.35) : accent;
                p.OnAccent = Color.White;
            }
            return p;
        }

        /// <summary>Draws a sun: a ring (or disc) with eight rays, fitted into the given square.</summary>
        public static void DrawSun(Graphics g, RectangleF box, Color color, bool filled)
        {
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            float radius = Math.Min(box.Width, box.Height) / 2f;
            float core = radius * (filled ? 0.44f : 0.40f);
            float penWidth = Math.Max(1f, radius * 0.17f);
            using (Pen pen = new Pen(color, penWidth))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (filled)
                {
                    g.FillEllipse(brush, cx - core, cy - core, core * 2f, core * 2f);
                }
                else
                {
                    g.DrawEllipse(pen, cx - core, cy - core, core * 2f, core * 2f);
                }
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float cos = (float)Math.Cos(a);
                    float sin = (float)Math.Sin(a);
                    g.DrawLine(pen,
                        cx + cos * radius * 0.70f, cy + sin * radius * 0.70f,
                        cx + cos * radius * 0.96f, cy + sin * radius * 0.96f);
                }
            }
        }

        /// <summary>Renders the tray icon at the exact pixel size Windows asks for. The caller owns the handle.</summary>
        public static Icon MakeTrayIcon(int size, bool lightTaskbar, out IntPtr handle)
        {
            handle = IntPtr.Zero;
            Color color = lightTaskbar ? Color.FromArgb(20, 20, 20) : Color.White;
            using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    DrawSun(g, new RectangleF(0f, 0f, size, size), color, true);
                }
                handle = bmp.GetHicon();
                return Icon.FromHandle(handle);
            }
        }
    }
}
