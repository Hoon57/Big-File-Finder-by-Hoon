using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Big File Finder by Hoon")]
[assembly: AssemblyProduct("Big File Finder by Hoon")]
[assembly: AssemblyCompany("Hoon")]
[assembly: AssemblyDescription("Find the biggest files on your drives")]
[assembly: AssemblyVersion("2.4.0.0")]
[assembly: AssemblyFileVersion("2.4.0.0")]

namespace BigFileFinder
{
    // ------------------------------------------------------------------ entry point
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        static int reported;

        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Report(e.ExceptionObject as Exception); };
            try
            {
                try { if (Ui.IsWindows) SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Report(e.Exception); };
                Application.Run(new MainForm(args));
            }
            catch (Exception ex) { Report(ex); }
        }

        static void Report(Exception ex)
        {
            string log = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "BigFileFinder-error.log");
            try { File.AppendAllText(log, DateTime.Now + "\r\n" + (ex == null ? "Unknown error" : ex.ToString()) + "\r\n\r\n"); } catch { }
            if (++reported > 2) return;
            try
            {
                MessageBox.Show("Big File Finder ran into a problem:\r\n\r\n" + (ex == null ? "Unknown error" : ex.GetType().Name + ": " + ex.Message) +
                    "\r\n\r\nDetails were saved to:\r\n" + log, "Big File Finder", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ settings
    static class Settings
    {
        public static bool Dark = true;
        public static int MinIndex = 1;          // index into DriveView.Chips
        public static bool ShowSystem = true;
        static string FilePath
        {
            get
            {
                return System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "BigFileFinder", "settings.ini");
            }
        }

        public static void Load()
        {
            bool haveDark = false;
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath))
                    {
                        string[] kv = line.Split('=');
                        if (kv.Length != 2) continue;
                        if (kv[0] == "dark") { Dark = kv[1].Trim() == "1"; haveDark = true; }
                        if (kv[0] == "sys") { ShowSystem = kv[1].Trim() != "0"; }
                        if (kv[0] == "min") { int v; if (int.TryParse(kv[1].Trim(), out v) && v >= 0 && v < 4) MinIndex = v; }
                    }
                }
            }
            catch { }
            if (!haveDark)
            {
                // first launch: follow the Windows app theme if we can read it
                try
                {
                    if (Ui.IsWindows)
                    {
                        object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null);
                        if (v is int) Dark = ((int)v) == 0;
                    }
                }
                catch { }
            }
        }

        public static void Save()
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(FilePath);
                Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, "dark=" + (Dark ? "1" : "0") + "\r\nmin=" + MinIndex + "\r\nsys=" + (ShowSystem ? "1" : "0") + "\r\n");
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ theme / ui helpers
    static class Theme
    {
        public static bool Dark = true;
        public static Color Bg, Surface, SurfaceHover, Border, Text, Dim, Track, Accent, Accent2, Danger, Strong;

        public static void Apply(bool dark)
        {
            Dark = dark;
            Accent = Color.FromArgb(59, 130, 246);
            Accent2 = Color.FromArgb(168, 85, 247);
            Danger = Color.FromArgb(239, 68, 68);
            Strong = dark ? Color.White : Color.FromArgb(22, 23, 29);
            if (dark)
            {
                Bg = Color.FromArgb(11, 11, 15);
                Surface = Color.FromArgb(24, 24, 29);
                SurfaceHover = Color.FromArgb(33, 33, 40);
                Border = Color.FromArgb(42, 42, 50);
                Text = Color.FromArgb(243, 243, 246);
                Dim = Color.FromArgb(150, 150, 165);
                Track = Color.FromArgb(44, 44, 53);
            }
            else
            {
                Bg = Color.FromArgb(243, 244, 248);
                Surface = Color.FromArgb(255, 255, 255);
                SurfaceHover = Color.FromArgb(238, 241, 249);
                Border = Color.FromArgb(225, 228, 238);
                Text = Color.FromArgb(22, 23, 29);
                Dim = Color.FromArgb(106, 110, 124);
                Track = Color.FromArgb(230, 233, 241);
            }
        }
    }

    static class Ui
    {
        public static float Scale = 1f;
        public static bool IsWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static float F(float v) { return v * Scale; }
        public static void Init()
        {
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f; } catch { Scale = 1f; }
            if (Scale < 1f) Scale = 1f;
        }
    }

    static class Fonts
    {
        public static Font Title, H1, H2, Body, BodyBold, Small, SmallBold, Badge, BadgeBig, RowName, RowPath, RowSize, Label14;
        static Font Mk(string fam, float pt, FontStyle st) { return new Font(fam, pt, st, GraphicsUnit.Point); }
        public static void Init()
        {
            HashSet<string> names = new HashSet<string>();
            foreach (FontFamily f in FontFamily.Families) names.Add(f.Name);
            string fam = names.Contains("Segoe UI") ? "Segoe UI" : FontFamily.GenericSansSerif.Name;
            string semi = names.Contains("Segoe UI Semibold") ? "Segoe UI Semibold" : fam;
            FontStyle semiStyle = names.Contains("Segoe UI Semibold") ? FontStyle.Regular : FontStyle.Bold;
            Title = Mk(semi, 26f, semiStyle);
            H1 = Mk(semi, 15f, semiStyle);
            H2 = Mk(semi, 11f, semiStyle);
            Body = Mk(fam, 10f, FontStyle.Regular);
            BodyBold = Mk(semi, 10f, semiStyle);
            Small = Mk(fam, 9f, FontStyle.Regular);
            SmallBold = Mk(semi, 9f, semiStyle);
            Badge = Mk(fam, 7.5f, FontStyle.Bold);
            BadgeBig = Mk(fam, 8.5f, FontStyle.Bold);
            Label14 = Mk(fam, 14f, FontStyle.Regular);
            RowName = Mk(semi, 12.5f, semiStyle);
            RowSize = Mk(semi, 12.5f, semiStyle);
            RowPath = Mk(fam, 10f, FontStyle.Regular);
        }
    }

    static class Gfx
    {
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static void FillRound(Graphics g, Brush b, RectangleF r, float rad)
        {
            using (GraphicsPath p = Round(r, rad)) g.FillPath(b, p);
        }
        public static void FillRound(Graphics g, Color c, RectangleF r, float rad)
        {
            using (SolidBrush b = new SolidBrush(c)) FillRound(g, b, r, rad);
        }
        public static void StrokeRound(Graphics g, Color c, float w, RectangleF r, float rad)
        {
            RectangleF rr = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (GraphicsPath p = Round(rr, rad))
            using (Pen pen = new Pen(c, w)) g.DrawPath(pen, p);
        }
        public static void FillGradient(Graphics g, RectangleF r, float rad, Color a, Color b)
        {
            if (r.Width < 1 || r.Height < 1) return;
            using (LinearGradientBrush lg = new LinearGradientBrush(r, a, b, LinearGradientMode.Horizontal))
                FillRound(g, lg, r, rad);
        }
        public static Color A(Color c, int a) { return Color.FromArgb(a, c.R, c.G, c.B); }
        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static string Size(long b)
        {
            double gb = b / 1073741824.0;
            if (gb >= 1024) return (gb / 1024.0).ToString("0.00") + " TB";
            if (gb >= 100) return gb.ToString("0") + " GB";
            if (gb >= 1) return gb.ToString("0.00") + " GB";
            double mb = b / 1048576.0;
            if (mb >= 1) return mb.ToString("0") + " MB";
            return (b / 1024.0).ToString("0") + " KB";
        }
        public static string SizeShort(long b)
        {
            double gb = b / 1073741824.0;
            if (gb >= 1024) return (gb / 1024.0).ToString("0.0") + " TB";
            if (gb >= 100) return gb.ToString("0") + " GB";
            if (gb >= 1) return gb.ToString("0.0") + " GB";
            return (b / 1048576.0).ToString("0") + " MB";
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h, StringAlignment v, StringTrimming trim)
        {
            using (StringFormat sf = new StringFormat())
            using (SolidBrush br = new SolidBrush(c))
            {
                sf.Alignment = h; sf.LineAlignment = v; sf.Trimming = trim;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(s, f, br, r, sf);
            }
        }
        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h, StringAlignment v)
        {
            Text(g, s, f, c, r, h, v, StringTrimming.EllipsisCharacter);
        }

        // ---- icons (all drawn, no image files)
        public static void DriveIcon(Graphics g, RectangleF r, Color c, bool usb, bool system, Color ring)
        {
            float w = r.Width, h = r.Height;
            float sw = Math.Max(2f, w * 0.055f);
            using (Pen pen = new Pen(c, sw))
            using (SolidBrush fill = new SolidBrush(A(c, 40)))
            using (SolidBrush solid = new SolidBrush(c))
            {
                pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                if (!usb)
                {
                    RectangleF body = new RectangleF(r.X + w * 0.08f, r.Y + h * 0.28f, w * 0.84f, h * 0.46f);
                    FillRound(g, fill, body, w * 0.10f);
                    using (GraphicsPath p = Round(body, w * 0.10f)) g.DrawPath(pen, p);
                    g.DrawLine(pen, body.X, r.Y + h * 0.50f, body.Right, r.Y + h * 0.50f);
                    g.DrawLine(pen, body.X + w * 0.14f, r.Y + h * 0.62f, body.X + w * 0.32f, r.Y + h * 0.62f);
                    float dr = w * 0.045f;
                    g.FillEllipse(solid, body.Right - w * 0.17f - dr, r.Y + h * 0.62f - dr, dr * 2, dr * 2);
                }
                else
                {
                    RectangleF body = new RectangleF(r.X + w * 0.34f, r.Y + h * 0.30f, w * 0.58f, h * 0.40f);
                    FillRound(g, fill, body, w * 0.08f);
                    using (GraphicsPath p = Round(body, w * 0.08f)) g.DrawPath(pen, p);
                    RectangleF con = new RectangleF(r.X + w * 0.08f, r.Y + h * 0.40f, w * 0.26f, h * 0.20f);
                    using (GraphicsPath p = Round(con, w * 0.03f)) g.DrawPath(pen, p);
                    g.FillRectangle(solid, r.X + w * 0.14f, r.Y + h * 0.46f, w * 0.05f, h * 0.08f);
                    g.FillRectangle(solid, r.X + w * 0.23f, r.Y + h * 0.46f, w * 0.05f, h * 0.08f);
                    float dr = w * 0.04f;
                    g.FillEllipse(solid, body.Right - w * 0.14f - dr, body.Y + h * 0.14f - dr, dr * 2, dr * 2);
                }
                if (system)
                {
                    float rad = w * 0.19f;
                    float cx = r.Right - w * 0.10f, cy = r.Bottom - h * 0.16f;
                    using (SolidBrush rb = new SolidBrush(ring)) g.FillEllipse(rb, cx - rad - 2, cy - rad - 2, (rad + 2) * 2, (rad + 2) * 2);
                    g.FillEllipse(solid, cx - rad, cy - rad, rad * 2, rad * 2);
                    float q = rad * 0.40f, gap = rad * 0.10f;
                    using (SolidBrush wb = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(wb, cx - q - gap / 2, cy - q - gap / 2, q, q);
                        g.FillRectangle(wb, cx + gap / 2, cy - q - gap / 2, q, q);
                        g.FillRectangle(wb, cx - q - gap / 2, cy + gap / 2, q, q);
                        g.FillRectangle(wb, cx + gap / 2, cy + gap / 2, q, q);
                    }
                }
            }
        }

        public static void AllIcon(Graphics g, RectangleF r, Color c)
        {
            float w = r.Width, h = r.Height;
            float sw = Math.Max(2f, w * 0.055f);
            using (Pen pen = new Pen(c, sw))
            using (SolidBrush fill = new SolidBrush(A(c, 40)))
            using (SolidBrush solid = new SolidBrush(c))
            {
                pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                for (int i = 0; i < 3; i++)
                {
                    RectangleF row = new RectangleF(r.X + w * 0.10f, r.Y + h * (0.14f + 0.25f * i), w * 0.80f, h * 0.20f);
                    FillRound(g, fill, row, h * 0.07f);
                    using (GraphicsPath p = Round(row, h * 0.07f)) g.DrawPath(pen, p);
                    float cy = row.Y + row.Height / 2f, dr = w * 0.035f;
                    g.FillEllipse(solid, row.Right - w * 0.15f - dr, cy - dr, dr * 2, dr * 2);
                    g.DrawLine(pen, row.X + w * 0.12f, cy, row.X + w * 0.28f, cy);
                }
            }
        }

        public static void Sun(Graphics g, PointF c, float rad, Color col)
        {
            using (SolidBrush b = new SolidBrush(col))
            using (Pen p = new Pen(col, Math.Max(1.5f, rad * 0.18f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                float cr = rad * 0.42f;
                g.FillEllipse(b, c.X - cr, c.Y - cr, cr * 2, cr * 2);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    float x1 = c.X + (float)Math.Cos(a) * rad * 0.68f, y1 = c.Y + (float)Math.Sin(a) * rad * 0.68f;
                    float x2 = c.X + (float)Math.Cos(a) * rad * 0.98f, y2 = c.Y + (float)Math.Sin(a) * rad * 0.98f;
                    g.DrawLine(p, x1, y1, x2, y2);
                }
            }
        }

        public static void Moon(Graphics g, PointF c, float rad, Color col, Color bgUnder)
        {
            float r = rad * 0.82f;
            using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
            using (SolidBrush b2 = new SolidBrush(bgUnder)) g.FillEllipse(b2, c.X - r + r * 0.65f, c.Y - r - r * 0.35f, r * 1.7f, r * 1.7f);
        }

        // dark-mode switch: on = dark
        public static void Toggle(Graphics g, Rectangle r, bool on, bool hover)
        {
            RectangleF rf = r;
            if (on)
            {
                using (LinearGradientBrush lg = new LinearGradientBrush(rf, Color.FromArgb(79, 70, 229), Color.FromArgb(168, 85, 247), LinearGradientMode.Horizontal))
                    FillRound(g, lg, rf, r.Height / 2f);
            }
            else
            {
                FillRound(g, Color.FromArgb(hover ? 190 : 170, 255, 255, 255), rf, r.Height / 2f);
            }
            float k = r.Height - 6;
            float kx = on ? r.Right - 3 - k : r.X + 3;
            RectangleF knob = new RectangleF(kx, r.Y + 3, k, k);
            using (SolidBrush kb = new SolidBrush(Color.White)) g.FillEllipse(kb, knob);
            PointF c = new PointF(knob.X + k / 2f, knob.Y + k / 2f);
            if (on) Moon(g, c, k * 0.34f, Color.FromArgb(79, 70, 229), Color.White);
            else Sun(g, c, k * 0.34f, Color.FromArgb(245, 158, 11));
        }

        public static void Switch(Graphics g, Rectangle r, bool on, bool hover)
        {
            RectangleF rf = r;
            if (on)
            {
                Color a = Theme.Accent, b = Theme.Accent2;
                if (hover) { a = Mix(a, Color.White, 0.15f); b = Mix(b, Color.White, 0.15f); }
                FillGradient(g, rf, r.Height / 2f, a, b);
            }
            else
            {
                FillRound(g, Mix(Theme.Track, Theme.Dim, hover ? 0.35f : 0.22f), rf, r.Height / 2f);
            }
            float k = r.Height - 6;
            float kx = on ? r.Right - 3 - k : r.X + 3;
            using (SolidBrush kb = new SolidBrush(Color.White)) g.FillEllipse(kb, kx, r.Y + 3, k, k);
        }

        public static void Chevron(Graphics g, RectangleF r, Color c)
        {
            using (Pen p = new Pen(c, Math.Max(2f, r.Width * 0.09f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, s = r.Width * 0.18f;
                g.DrawLines(p, new PointF[] { new PointF(cx + s * 0.6f, cy - s * 1.2f), new PointF(cx - s * 0.7f, cy), new PointF(cx + s * 0.6f, cy + s * 1.2f) });
            }
        }

        public static void Magnifier(Graphics g, RectangleF r, Color c)
        {
            using (Pen p = new Pen(c, Math.Max(1.6f, r.Width * 0.11f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                float rad = r.Width * 0.30f;
                float cx = r.X + r.Width * 0.44f, cy = r.Y + r.Height * 0.44f;
                g.DrawEllipse(p, cx - rad, cy - rad, rad * 2, rad * 2);
                g.DrawLine(p, cx + rad * 0.72f, cy + rad * 0.72f, r.Right - r.Width * 0.12f, r.Bottom - r.Height * 0.12f);
            }
        }
    }

    // ------------------------------------------------------------------ data
    class DriveEntry
    {
        public string Root, Label;
        public long Total, Free;
        public bool Removable, IsSystem, IsAll;
        public int Count;
        public Color Color;
        public string[] Roots;
        public long Used { get { return Math.Max(0, Total - Free); } }

        public static List<DriveEntry> Load(bool demo, string demoRoot)
        {
            List<DriveEntry> list = new List<DriveEntry>();
            Color[] pal = {
                Color.FromArgb(34, 197, 94), Color.FromArgb(168, 85, 247), Color.FromArgb(251, 146, 60),
                Color.FromArgb(236, 72, 153), Color.FromArgb(20, 184, 166), Color.FromArgb(234, 179, 8) };
            Color blue = Color.FromArgb(59, 130, 246);
            int pi = 0;
            const long GB = 1073741824L;
            if (demo)
            {
                list.Add(new DriveEntry { Root = demoRoot, Label = "Local Disk (C:)", Total = 931 * GB, Free = 412 * GB, IsSystem = true, Color = blue });
                list.Add(new DriveEntry { Root = demoRoot, Label = "Games (D:)", Total = 1863 * GB, Free = 1100 * GB, Color = pal[pi++] });
                list.Add(new DriveEntry { Root = demoRoot, Label = "USB Drive (E:)", Total = 64 * GB, Free = 6 * GB, Removable = true, Color = pal[pi++] });
                list.Add(new DriveEntry { Root = demoRoot, Label = "Backup (F:)", Total = 3726 * GB, Free = 300 * GB, Color = pal[pi++] });
            }
            else
            {
                string sysRoot = "";
                try { sysRoot = Path.GetPathRoot(Environment.SystemDirectory); } catch { }
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady) continue;
                        if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                        bool rem = d.DriveType == DriveType.Removable;
                        string letter = d.Name.TrimEnd('\\', '/');
                        if (letter.Length == 0) letter = d.Name;
                        string vol = d.VolumeLabel;
                        if (string.IsNullOrEmpty(vol)) vol = rem ? "Removable Disk" : "Local Disk";
                        bool sys = string.Equals(d.Name, sysRoot, StringComparison.OrdinalIgnoreCase);
                        DriveEntry e = new DriveEntry();
                        e.Root = d.Name; e.Label = vol + " (" + letter + ")";
                        e.Total = d.TotalSize; e.Free = d.TotalFreeSpace;
                        e.Removable = rem; e.IsSystem = sys;
                        e.Color = sys ? blue : pal[pi++ % pal.Length];
                        list.Add(e);
                    }
                    catch { }
                }
            }
            if (list.Count >= 2)
            {
                DriveEntry all = new DriveEntry();
                all.IsAll = true; all.Label = "All Drives"; all.Count = list.Count;
                all.Color = Color.FromArgb(14, 165, 233);
                foreach (DriveEntry d in list) { all.Total += d.Total; all.Free += d.Free; }
                all.Roots = list.Select(d => d.Root).Distinct().ToArray();
                list.Insert(0, all);
            }
            return list;
        }

        public string[] ScanRoots { get { return Roots != null ? Roots : new string[] { Root }; } }
    }

    class Item
    {
        public long Size;
        public DateTime Modified;
        public string Dir, Name;
        public bool IsSystem;
        public string Full { get { return Dir + System.IO.Path.DirectorySeparatorChar + Name; } }
        public string DirShown { get { return (Dir.Length == 2 && Dir[1] == ':') ? Dir + "\\" : Dir; } }
        public string Ext
        {
            get
            {
                int i = Name.LastIndexOf('.');
                return (i > 0 && i < Name.Length - 1) ? Name.Substring(i + 1).ToUpperInvariant() : "";
            }
        }
    }

    static class Kinds
    {
        public static Color ColorFor(string ext)
        {
            switch (ext)
            {
                case "MP4": case "MKV": case "AVI": case "MOV": case "WMV": case "FLV": case "WEBM": case "M4V": case "TS": case "MPG": case "MPEG":
                    return Color.FromArgb(168, 85, 247);
                case "ZIP": case "RAR": case "7Z": case "TAR": case "GZ": case "BZ2": case "XZ": case "CAB": case "TGZ":
                    return Color.FromArgb(251, 146, 60);
                case "ISO": case "IMG": case "VHD": case "VHDX": case "VMDK": case "VDI": case "WIM": case "ESD": case "BIN": case "OVA": case "QCOW2":
                    return Color.FromArgb(59, 130, 246);
                case "WAV": case "FLAC": case "MP3": case "AIFF": case "M4A": case "AAC": case "OGG":
                    return Color.FromArgb(236, 72, 153);
                case "SYS": case "DMP": case "MDMP": case "ETL": case "TMP":
                    return Color.FromArgb(239, 68, 68);
                case "PAK": case "DB": case "SQLITE": case "MDF": case "LDF": case "NDF": case "DAT": case "SAV": case "PCK": case "BUNDLE": case "VPK": case "UASSET": case "UEXP": case "UCAS": case "UTOC": case "PKG": case "BAK": case "ARC": case "BIG": case "ASSETS":
                    return Color.FromArgb(34, 197, 94);
                case "PSD": case "BLEND": case "FBX": case "AEP": case "PRPROJ": case "MAX": case "C4D":
                    return Color.FromArgb(20, 184, 166);
                default:
                    return Color.FromArgb(148, 163, 184);
            }
        }
    }

    // ------------------------------------------------------------------ scanner
    class Scanner
    {
        public readonly List<Item> Items = new List<Item>();
        public readonly object Lock = new object();
        public volatile bool Stop;
        public volatile bool Running;
        public long FilesChecked, BytesSeen;
        public long UsedBytes;
        public volatile string Current = "";
        public int Version;
        public readonly long Threshold;
        readonly string[] roots;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string name, int infoLevel, out WIN32_FIND_DATA data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool FindNextFileW(IntPtr h, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);
        static readonly IntPtr INVALID = new IntPtr(-1);

        public Scanner(string[] roots, long threshold, long usedBytes)
        {
            this.roots = roots; Threshold = threshold; UsedBytes = usedBytes;
        }

        public void Start()
        {
            Running = true;
            Thread t = new Thread(Run, 16 * 1024 * 1024);
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        void Run()
        {
            try
            {
                foreach (string root in roots)
                {
                    if (Stop) break;
                    if (Ui.IsWindows) WalkWin("\\\\?\\" + root.TrimEnd('\\', '/'), false, true);
                    else WalkPortable(root, false, true);
                }
            }
            catch { }
            finally { Running = false; }
        }

        static string Strip(string p) { return p.StartsWith("\\\\?\\") ? p.Substring(4) : p; }

        static bool IsSysDirName(string n)
        {
            if (n.StartsWith("$")) return true;
            return n.Equals("Windows", StringComparison.OrdinalIgnoreCase) || n.Equals("Windows.old", StringComparison.OrdinalIgnoreCase) ||
                   n.Equals("Recovery", StringComparison.OrdinalIgnoreCase) || n.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) ||
                   n.Equals("Config.Msi", StringComparison.OrdinalIgnoreCase) || n.Equals("MSOCache", StringComparison.OrdinalIgnoreCase);
        }
        static bool IsSysFileName(string n)
        {
            return n.Equals("pagefile.sys", StringComparison.OrdinalIgnoreCase) || n.Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase) ||
                   n.Equals("swapfile.sys", StringComparison.OrdinalIgnoreCase) || n.Equals("DumpStack.log.tmp", StringComparison.OrdinalIgnoreCase);
        }

        void Add(string dir, string name, long size, DateTime mod, bool sys)
        {
            Item it = new Item();
            it.Dir = Strip(dir); it.Name = name; it.Size = size; it.Modified = mod; it.IsSystem = sys;
            lock (Lock) { Items.Add(it); Version++; }
        }

        void WalkWin(string dir, bool sys, bool atRoot)
        {
            if (Stop) return;
            WIN32_FIND_DATA fd;
            IntPtr h = FindFirstFileExW(dir + "\\*", 1, out fd, 0, IntPtr.Zero, 2);
            if (h == INVALID || h == IntPtr.Zero) return;
            Current = Strip(dir);
            try
            {
                do
                {
                    if (Stop) break;
                    string n = fd.cFileName;
                    if (n == "." || n == "..") continue;
                    uint a = fd.dwFileAttributes;
                    if ((a & 0x10) != 0)
                    {
                        if ((a & 0x400) != 0) continue;          // junction / symlink
                        WalkWin(dir + "\\" + n, sys || (a & 0x4) != 0 || (atRoot && IsSysDirName(n)), false);
                    }
                    else
                    {
                        Interlocked.Increment(ref FilesChecked);
                        if ((a & (0x1000 | 0x40000 | 0x400000)) != 0) continue;   // cloud-only placeholders
                        long size = ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                        Interlocked.Add(ref BytesSeen, size);
                        if (size >= Threshold)
                        {
                            long ft = ((long)(uint)fd.ftLastWriteTime.dwHighDateTime << 32) | (uint)fd.ftLastWriteTime.dwLowDateTime;
                            DateTime dt;
                            try { dt = DateTime.FromFileTimeUtc(ft).ToLocalTime(); } catch { dt = DateTime.MinValue; }
                            Add(dir, n, size, dt, sys || (a & 0x4) != 0 || IsSysFileName(n));
                        }
                    }
                } while (FindNextFileW(h, out fd));
            }
            finally { FindClose(h); }
        }

        // used only when running outside Windows (UI preview)
        void WalkPortable(string dir, bool sys, bool atRoot)
        {
            if (Stop) return;
            Current = dir;
            try
            {
                DirectoryInfo di = new DirectoryInfo(dir);
                foreach (FileSystemInfo fi in di.EnumerateFileSystemInfos())
                {
                    if (Stop) return;
                    if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if ((fi.Attributes & FileAttributes.Directory) != 0) { WalkPortable(fi.FullName, sys || (atRoot && IsSysDirName(fi.Name)), false); continue; }
                    FileInfo f = (FileInfo)fi;
                    Interlocked.Increment(ref FilesChecked);
                    Interlocked.Add(ref BytesSeen, f.Length);
                    if (f.Length >= Threshold) Add(dir, f.Name, f.Length, f.LastWriteTime, sys || IsSysFileName(f.Name));
                }
            }
            catch { }
        }

        public double Progress
        {
            get
            {
                if (!Running) return 1.0;
                if (UsedBytes <= 0) return 0.0;
                double p = Interlocked.Read(ref BytesSeen) / (double)UsedBytes;
                return Math.Min(0.99, Math.Max(0.0, p));
            }
        }
    }

    // ------------------------------------------------------------------ base control
    class Surface : Control
    {
        public Surface()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected static void Quality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }
    }

    // ------------------------------------------------------------------ home screen
    class HomeView : Surface
    {
        public event Action<DriveEntry> DriveChosen;
        public event Action ThemeToggle;

        List<DriveEntry> items = new List<DriveEntry>();
        List<Rectangle> rects = new List<Rectangle>();
        Rectangle banner, toggleR;
        int hover = -1, scroll, contentH, sectionY;
        bool hoverToggle;
        Bitmap art;
        Size artSize;
        bool artDark;

        public void SetDrives(List<DriveEntry> drives)
        {
            items = drives; DoLayout(); Invalidate();
        }

        void DoLayout()
        {
            int pad = Ui.S(28);
            banner = new Rectangle(pad, pad, Math.Max(100, Width - pad * 2), Ui.S(172));
            toggleR = new Rectangle(banner.Right - Ui.S(24) - Ui.S(58), banner.Y + Ui.S(20), Ui.S(58), Ui.S(30));
            sectionY = banner.Bottom + Ui.S(28);
            int gridTop = sectionY + Ui.S(70);
            int gap = Ui.S(16), cw = Ui.S(250), ch = Ui.S(184);
            int avail = Width - pad * 2;
            int cols = Math.Max(1, (avail + gap) / (cw + gap));
            rects.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                int row = i / cols;
                int inRow = Math.Min(cols, items.Count - row * cols);
                int total = inRow * cw + (inRow - 1) * gap;
                int x0 = (Width - total) / 2;
                rects.Add(new Rectangle(x0 + (i % cols) * (cw + gap), gridTop + row * (ch + gap), cw, ch));
            }
            int rows = (items.Count + cols - 1) / cols;
            contentH = gridTop + rows * (ch + gap) + pad;
            int max = Math.Max(0, contentH - Height);
            if (scroll > max) scroll = max;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int max = Math.Max(0, contentH - Height);
            scroll = Math.Max(0, Math.Min(max, scroll - e.Delta / 120 * Ui.S(70)));
            Invalidate();
        }

        int HitCard(Point p)
        {
            Point q = new Point(p.X, p.Y + scroll);
            for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(q)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitCard(e.Location);
            bool t = toggleR.Contains(new Point(e.X, e.Y + scroll));
            if (h != hover || t != hoverToggle) { hover = h; hoverToggle = t; Cursor = (h >= 0 || t) ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; hoverToggle = false; Cursor = Cursors.Default; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (toggleR.Contains(new Point(e.X, e.Y + scroll))) { if (ThemeToggle != null) ThemeToggle(); return; }
            int h = HitCard(e.Location);
            if (h >= 0 && DriveChosen != null) DriveChosen(items[h]);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Quality(g);
            g.Clear(Theme.Bg);
            g.TranslateTransform(0, -scroll);
            DrawBanner(g);

            int pad = Ui.S(28);
            Gfx.Text(g, "Your drives", Fonts.H1, Theme.Text, new RectangleF(0, sectionY, Width, Ui.S(30)), StringAlignment.Center, StringAlignment.Center);
            Gfx.Text(g, "Pick a drive to see its biggest files, largest first.", Fonts.Body, Theme.Dim,
                new RectangleF(0, sectionY + Ui.S(28), Width, Ui.S(22)), StringAlignment.Center, StringAlignment.Center);

            if (items.Count == 0)
            {
                Gfx.Text(g, "No drives found.", Fonts.Body, Theme.Dim, new RectangleF(0, sectionY + Ui.S(70), Width, 30), StringAlignment.Center, StringAlignment.Center);
                return;
            }
            for (int i = 0; i < items.Count; i++)
            {
                Rectangle r = rects[i];
                if (r.Bottom - scroll < 0 || r.Top - scroll > Height) continue;
                DrawCard(g, r, items[i], i == hover);
            }
        }

        void EnsureArt()
        {
            if (art != null && artSize == banner.Size && artDark == Theme.Dark) return;
            if (art != null) art.Dispose();
            art = new Bitmap(Math.Max(1, banner.Width), Math.Max(1, banner.Height), PixelFormat.Format32bppPArgb);
            using (Graphics ag = Graphics.FromImage(art))
            {
                ag.SmoothingMode = SmoothingMode.AntiAlias;
                ag.PixelOffsetMode = PixelOffsetMode.HighQuality;
                DrawBannerArt(ag, new RectangleF(0, 0, art.Width, art.Height));
            }
            artSize = banner.Size; artDark = Theme.Dark;
        }

        void DrawBannerArt(Graphics g, RectangleF br)
        {
            bool dk = Theme.Dark;
            Color c1 = dk ? Color.FromArgb(5, 9, 28) : Color.FromArgb(59, 130, 246);
            Color c2 = dk ? Color.FromArgb(28, 14, 66) : Color.FromArgb(139, 92, 246);
            Color lineA = dk ? Color.FromArgb(56, 189, 248) : Color.White;
            Color lineB = dk ? Color.FromArgb(168, 85, 247) : Color.FromArgb(224, 231, 255);
            using (GraphicsPath clip = Gfx.Round(br, Ui.S(18)))
            {
                using (LinearGradientBrush lg = new LinearGradientBrush(br, c1, c2, LinearGradientMode.Horizontal)) g.FillPath(lg, clip);
                g.SetClip(clip, CombineMode.Intersect);

                // fine grid across the whole banner
                float step = Ui.S(26);
                using (Pen gp = new Pen(Color.FromArgb(dk ? 16 : 24, lineA), 1f))
                {
                    for (float x = br.X + step; x < br.Right; x += step) g.DrawLine(gp, x, br.Y, x, br.Bottom);
                    for (float y = br.Y + step; y < br.Bottom; y += step) g.DrawLine(gp, br.X, y, br.Right, y);
                }
                // scattered nodes
                Random dots = new Random(3);
                using (SolidBrush db = new SolidBrush(Color.FromArgb(dk ? 70 : 90, lineA)))
                    for (int i = 0; i < 34; i++)
                    {
                        float dx = br.X + (float)dots.NextDouble() * br.Width, dy = br.Y + (float)dots.NextDouble() * br.Height;
                        float dr = Ui.S(1) + (float)dots.NextDouble() * Ui.S(2);
                        g.FillEllipse(db, dx, dy, dr * 2, dr * 2);
                    }

                // data buses entering from the left edge
                DrawBus(g, br.X - 4, br.Y + br.Height * 0.20f, br.Width * 0.30f, -1, lineA, dk);
                DrawBus(g, br.X - 4, br.Y + br.Height * 0.86f, br.Width * 0.36f, -1, lineB, dk);
                DrawBus(g, br.X + br.Width * 0.18f, br.Y - 4 + br.Height, br.Width * 0.22f, -1, lineA, dk);

                // chips with traces that run all the way to the edges
                DrawChip(g, br, br.X + br.Width * 0.45f, br.Y + br.Height * 0.72f, Ui.S(20), 3, 11, dk, lineA, lineB);
                DrawChip(g, br, br.X + br.Width * 0.74f, br.Y + br.Height * 0.50f, Ui.S(32), 5, 7, dk, lineA, lineB);
                DrawChip(g, br, br.X + br.Width * 0.92f, br.Y + br.Height * 0.80f, Ui.S(15), 2, 21, dk, lineB, lineA);

                // very light fade behind the text so it stays readable, circuits remain visible
                RectangleF fade = new RectangleF(br.X - 1, br.Y - 1, br.Width * 0.50f, br.Height + 2);
                using (LinearGradientBrush fb = new LinearGradientBrush(fade, Color.FromArgb(dk ? 150 : 100, c1), Color.FromArgb(0, c1), LinearGradientMode.Horizontal))
                {
                    // fully transparent well before the fill ends, so no visible seam is left behind
                    ColorBlend blend = new ColorBlend(3);
                    blend.Positions = new float[] { 0f, 0.85f, 1f };
                    blend.Colors = new Color[] { Color.FromArgb(dk ? 150 : 100, c1), Color.FromArgb(0, c1), Color.FromArgb(0, c1) };
                    fb.InterpolationColors = blend;
                    SmoothingMode oldSm = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.None;
                    g.FillRectangle(fb, (int)fade.X, (int)fade.Y, (int)(fade.Width * 0.86f), (int)Math.Ceiling(fade.Height));
                    g.SmoothingMode = oldSm;
                }
            }
        }

        void DrawBus(Graphics g, float x0, float y0, float len, int dirY, Color c, bool dk)
        {
            float l1 = len * 0.45f, jog = Ui.S(30), l2 = len * 0.55f;
            for (int k = 0; k < 3; k++)
            {
                float dy = (k - 1) * Ui.S(8);
                PointF[] pts = {
                    new PointF(x0, y0 + dy), new PointF(x0 + l1, y0 + dy),
                    new PointF(x0 + l1 + jog, y0 + dy + dirY * jog), new PointF(x0 + l1 + jog + l2, y0 + dy + dirY * jog) };
                using (Pen glow = new Pen(Color.FromArgb(dk ? 20 : 26, c), Ui.S(5))) { glow.LineJoin = LineJoin.Round; g.DrawLines(glow, pts); }
                using (Pen p = new Pen(Color.FromArgb(dk ? 120 : 150, c), Math.Max(1.2f, Ui.F(1.4f)))) { p.LineJoin = LineJoin.Round; g.DrawLines(p, pts); }
                PointF e = pts[3]; float nr = Ui.S(3);
                using (Pen np = new Pen(Color.FromArgb(200, c), 1.4f)) g.DrawEllipse(np, e.X - nr, e.Y - nr, nr * 2, nr * 2);
            }
        }

        void DrawChip(Graphics g, RectangleF br, float cx, float cy, float half, int n, int seed, bool dk, Color lineA, Color lineB)
        {
            for (int i = 4; i >= 1; i--)
            {
                float gr = half + i * Ui.S(12);
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(dk ? 9 : 10, lineA))) g.FillEllipse(gb, cx - gr, cy - gr, gr * 2, gr * 2);
            }
            Random rnd = new Random(seed);
            for (int side = 0; side < 4; side++)
            {
                for (int i = 0; i < n; i++)
                {
                    float t = (i + 1f) / (n + 1);
                    PointF p0, dir, perp;
                    float sign = (t < 0.5f) ? -1f : 1f;
                    if (n > 2 && i == n / 2) sign = rnd.Next(2) == 0 ? -1f : 1f;
                    if (side == 0) { p0 = new PointF(cx - half, cy - half + 2 * half * t); dir = new PointF(-1, 0); perp = new PointF(0, sign); }
                    else if (side == 1) { p0 = new PointF(cx + half, cy - half + 2 * half * t); dir = new PointF(1, 0); perp = new PointF(0, sign); }
                    else if (side == 2) { p0 = new PointF(cx - half + 2 * half * t, cy - half); dir = new PointF(0, -1); perp = new PointF(sign, 0); }
                    else { p0 = new PointF(cx - half + 2 * half * t, cy + half); dir = new PointF(0, 1); perp = new PointF(sign, 0); }
                    float l1 = Ui.S(6) + rnd.Next(Ui.S(26)), ld = Ui.S(10) + rnd.Next(Ui.S(34));
                    PointF p1 = new PointF(p0.X + dir.X * l1, p0.Y + dir.Y * l1);
                    PointF p2 = new PointF(p1.X + (dir.X + perp.X) * ld, p1.Y + (dir.Y + perp.Y) * ld);
                    float dist = side == 0 ? p2.X - br.X : (side == 1 ? br.Right - p2.X : (side == 2 ? p2.Y - br.Y : br.Bottom - p2.Y));
                    if (dist < Ui.S(12)) dist = Ui.S(12);
                    bool exit = ((i + side) % 2 == 0);
                    float l2 = exit ? dist + Ui.S(12) : dist * (0.25f + 0.70f * (float)rnd.NextDouble());
                    PointF p3 = new PointF(p2.X + dir.X * l2, p2.Y + dir.Y * l2);
                    PointF[] pts = { p0, p1, p2, p3 };
                    Color tc = (i + side) % 2 == 0 ? lineA : lineB;
                    using (Pen glow = new Pen(Color.FromArgb(dk ? 24 : 30, tc), Ui.S(6))) { glow.LineJoin = LineJoin.Round; g.DrawLines(glow, pts); }
                    using (Pen tp = new Pen(Color.FromArgb(dk ? 165 : 200, tc), Math.Max(1.3f, Ui.F(1.5f)))) { tp.LineJoin = LineJoin.Round; g.DrawLines(tp, pts); }
                    if (!exit)
                    {
                        float nr = Ui.S(4);
                        using (Pen np = new Pen(Color.FromArgb(230, tc), 1.6f)) g.DrawEllipse(np, p3.X - nr, p3.Y - nr, nr * 2, nr * 2);
                        using (SolidBrush nb = new SolidBrush(Color.FromArgb(dk ? 60 : 90, tc))) g.FillEllipse(nb, p3.X - nr, p3.Y - nr, nr * 2, nr * 2);
                    }
                    if ((i + side) % 3 == 0)
                    {
                        PointF m = new PointF(p2.X + dir.X * l2 * 0.55f, p2.Y + dir.Y * l2 * 0.55f);
                        if (m.X > br.X + br.Width * 0.38f)
                        using (Pen pk = new Pen(Color.FromArgb(240, 255, 255, 255), Math.Max(2f, Ui.F(2.2f))))
                        {
                            pk.StartCap = LineCap.Round; pk.EndCap = LineCap.Round;
                            g.DrawLine(pk, m.X - dir.X * Ui.S(9), m.Y - dir.Y * Ui.S(9), m.X + dir.X * Ui.S(9), m.Y + dir.Y * Ui.S(9));
                        }
                    }
                }
            }
            RectangleF chip = new RectangleF(cx - half, cy - half, half * 2, half * 2);
            Gfx.FillRound(g, dk ? Color.FromArgb(235, 8, 12, 34) : Color.FromArgb(70, 255, 255, 255), chip, Ui.S(7));
            Gfx.StrokeRound(g, Color.FromArgb(230, lineA), 2f, chip, Ui.S(7));
            RectangleF inner = RectangleF.Inflate(chip, -half * 0.30f, -half * 0.30f);
            Gfx.StrokeRound(g, Color.FromArgb(150, lineB), 1.5f, inner, Ui.S(3));
            RectangleF core = RectangleF.Inflate(chip, -half * 0.64f, -half * 0.64f);
            using (LinearGradientBrush cb = new LinearGradientBrush(core, lineA, lineB, LinearGradientMode.ForwardDiagonal)) Gfx.FillRound(g, cb, core, Ui.S(2));
        }

        void DrawBanner(Graphics g)
        {
            RectangleF br = banner;
            EnsureArt();
            g.DrawImageUnscaled(art, banner.X, banner.Y);

            // title
            float tx = br.X + Ui.S(34), ty = br.Y + Ui.S(30);
            SizeF ts = g.MeasureString("Big File Finder", Fonts.Title);
            RectangleF tr = new RectangleF(tx, ty, ts.Width + 4, ts.Height);
            if (Theme.Dark)
            {
                using (LinearGradientBrush tb = new LinearGradientBrush(tr, Color.FromArgb(96, 165, 250), Color.FromArgb(192, 132, 252), LinearGradientMode.Horizontal))
                    g.DrawString("Big File Finder", Fonts.Title, tb, tx, ty);
            }
            else
            {
                using (SolidBrush tb = new SolidBrush(Color.White)) g.DrawString("Big File Finder", Fonts.Title, tb, tx, ty);
            }
            Gfx.Text(g, "Find what's taking up space on your drives.", Fonts.H2, Color.FromArgb(225, 255, 255, 255),
                new RectangleF(tx + 2, ty + Ui.S(54), Ui.S(520), Ui.S(26)), StringAlignment.Near, StringAlignment.Center);

            // creator credit (plain text, no bubble)
            Gfx.Text(g, "By Hoon", Fonts.BodyBold, Color.FromArgb(235, 255, 255, 255),
                new RectangleF(tx + 2, br.Bottom - Ui.S(46), Ui.S(200), Ui.S(26)), StringAlignment.Near, StringAlignment.Center);

            // dark mode switch
            Gfx.Text(g, "Dark Mode", Fonts.Label14, Color.White,
                new RectangleF(toggleR.X - Ui.S(150), toggleR.Y - Ui.S(4), Ui.S(140), toggleR.Height + Ui.S(8)), StringAlignment.Far, StringAlignment.Center);
            Gfx.Toggle(g, toggleR, Theme.Dark, hoverToggle);
        }

        void DrawCard(Graphics g, Rectangle r, DriveEntry d, bool hov)
        {
            Color fill = hov ? Theme.SurfaceHover : Theme.Surface;
            float rad = Ui.S(14);
            Gfx.FillRound(g, fill, r, rad);
            Gfx.StrokeRound(g, hov ? Gfx.A(d.Color, 170) : Theme.Border, 1f, r, rad);

            float isz = Ui.S(58);
            RectangleF ic = new RectangleF(r.X + r.Width / 2f - isz / 2f, r.Y + Ui.S(20), isz, isz);
            if (d.IsAll) Gfx.AllIcon(g, ic, d.Color);
            else Gfx.DriveIcon(g, ic, d.Color, d.Removable, d.IsSystem, fill);

            Gfx.Text(g, d.Label, Fonts.H2, Theme.Text, new RectangleF(r.X + Ui.S(12), r.Y + Ui.S(90), r.Width - Ui.S(24), Ui.S(24)), StringAlignment.Center, StringAlignment.Center);
            string sub = d.IsAll
                ? Gfx.SizeShort(d.Free) + " free of " + Gfx.SizeShort(d.Total) + " (" + d.Count + " drives)"
                : Gfx.SizeShort(d.Free) + " free of " + Gfx.SizeShort(d.Total);
            Gfx.Text(g, sub, Fonts.Small, Theme.Dim, new RectangleF(r.X + Ui.S(12), r.Y + Ui.S(114), r.Width - Ui.S(24), Ui.S(20)), StringAlignment.Center, StringAlignment.Center);

            double used = d.Total > 0 ? Math.Min(1.0, d.Used / (double)d.Total) : 0;
            RectangleF bar = new RectangleF(r.X + Ui.S(26), r.Bottom - Ui.S(34), r.Width - Ui.S(52), Ui.S(6));
            Gfx.FillRound(g, Theme.Track, bar, bar.Height / 2f);
            Color fc = used > 0.90 ? Theme.Danger : (used > 0.75 ? Color.FromArgb(249, 115, 22) : d.Color);
            if (used > 0) Gfx.FillRound(g, fc, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, (float)(bar.Width * used)), bar.Height), bar.Height / 2f);
            Gfx.Text(g, ((int)Math.Round(used * 100)) + "% used", Fonts.Small, Theme.Dim,
                new RectangleF(bar.X, bar.Bottom + Ui.S(2), bar.Width, Ui.S(18)), StringAlignment.Near, StringAlignment.Center);
        }
    }

    // ------------------------------------------------------------------ menu theming
    class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.SurfaceHover; } }
        public override Color MenuItemSelected { get { return Theme.SurfaceHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.SurfaceHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.SurfaceHover; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Border; } }
    }
    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = (e.Item.Tag as string) == "danger" ? Theme.Danger : Theme.Text;
            base.OnRenderItemText(e);
        }
    }

    // ------------------------------------------------------------------ themed dialog
    class ConfirmDialog : Form
    {
        string title, message, okText;
        bool showCancel, danger;
        Rectangle okR, cancelR;
        int hover;

        public static bool Ask(IWin32Window owner, string title, string message, string okText, bool showCancel, bool danger)
        {
            using (ConfirmDialog d = new ConfirmDialog(title, message, okText, showCancel, danger))
                return d.ShowDialog(owner) == DialogResult.OK;
        }

        ConfirmDialog(string title, string message, string okText, bool showCancel, bool danger)
        {
            this.title = title; this.message = message; this.okText = okText; this.showCancel = showCancel; this.danger = danger;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            ClientSize = new Size(Ui.S(500), Ui.S(240));
            BackColor = Theme.Surface;
            int bw = Ui.S(150), bh = Ui.S(38), pad = Ui.S(26);
            okR = new Rectangle(ClientSize.Width - pad - bw, ClientSize.Height - pad - bh, bw, bh);
            cancelR = new Rectangle(okR.X - Ui.S(12) - Ui.S(110), okR.Y, Ui.S(110), bh);
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = okR.Contains(e.Location) ? 1 : (showCancel && cancelR.Contains(e.Location) ? 2 : 0);
            if (h != hover) { hover = h; Cursor = h > 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (okR.Contains(e.Location)) { DialogResult = DialogResult.OK; Close(); }
            else if (showCancel && cancelR.Contains(e.Location)) { DialogResult = DialogResult.Cancel; Close(); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Theme.Surface);
            using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            int pad = Ui.S(26);
            Gfx.Text(g, title, Fonts.H1, Theme.Text, new RectangleF(pad, pad, Width - pad * 2, Ui.S(32)), StringAlignment.Near, StringAlignment.Center);
            using (StringFormat sf = new StringFormat())
            using (SolidBrush b = new SolidBrush(Theme.Dim))
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(message, Fonts.Body, b, new RectangleF(pad, pad + Ui.S(44), Width - pad * 2, Ui.S(100)), sf);
            }
            if (showCancel)
            {
                Gfx.FillRound(g, hover == 2 ? Theme.SurfaceHover : Theme.Surface, cancelR, Ui.S(10));
                Gfx.StrokeRound(g, Theme.Border, 1f, cancelR, Ui.S(10));
                Gfx.Text(g, "Cancel", Fonts.BodyBold, Theme.Text, cancelR, StringAlignment.Center, StringAlignment.Center);
            }
            Color a = danger ? Color.FromArgb(239, 68, 68) : Theme.Accent;
            Color b2 = danger ? Color.FromArgb(220, 38, 38) : Theme.Accent2;
            if (hover == 1) { a = Gfx.Mix(a, Color.White, 0.12f); b2 = Gfx.Mix(b2, Color.White, 0.12f); }
            Gfx.FillGradient(g, okR, Ui.S(10), a, b2);
            Gfx.Text(g, okText, Fonts.BodyBold, Color.White, okR, StringAlignment.Center, StringAlignment.Center);
        }
    }

    // ------------------------------------------------------------------ drive screen
    class DriveView : Surface
    {
        public event Action BackClicked;
        public event Action ThemeToggle;

        static readonly long[] ChipBytes = { 500L * 1048576, 1073741824L, 5L * 1073741824, 10L * 1073741824 };
        static readonly string[] ChipText = { "500 MB", "1 GB", "5 GB", "10 GB" };

        DriveEntry drive;
        Scanner scanner;
        long scanMin;
        int minIdx = 1;
        List<Item> rows = new List<Item>();
        long maxSize = 1, totalSize;
        int lastVersion = -1;
        bool lastRunning;
        Item selItem;
        int scroll, hoverRow = -1;
        System.Windows.Forms.Timer timer;
        TextBox search;
        bool placeholderOn = true;
        const string Placeholder = "Filter by name or folder";

        Rectangle backR, toggleR, searchR, actionR, listR, footerR, trackR, thumbR;
        Rectangle[] chipR = new Rectangle[4];
        bool hoverBack, hoverToggle, hoverAction, hoverSys, draggingThumb;
        Rectangle sysR, sysZone;
        bool showSys = true;
        int hiddenSys;
        int hoverChip = -1, dragOffset;

        int RowH { get { return Ui.S(80); } }
        int Pad { get { return Ui.S(28); } }

        public DriveView()
        {
            search = new TextBox();
            search.BorderStyle = BorderStyle.None;
            search.Font = Fonts.Body;
            search.TextChanged += delegate { if (!placeholderOn) { scroll = 0; Rebuild(); } };
            search.GotFocus += delegate { if (placeholderOn) { placeholderOn = false; search.Text = ""; ApplySearchColors(); } };
            search.LostFocus += delegate { if (search.Text.Length == 0) { placeholderOn = true; search.Text = Placeholder; ApplySearchColors(); } };
            search.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { search.Text = ""; Focus(); } };
            Controls.Add(search);
            placeholderOn = true; search.Text = Placeholder;

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 200;
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        void ApplySearchColors()
        {
            search.BackColor = Theme.Surface;
            search.ForeColor = placeholderOn ? Theme.Dim : Theme.Text;
        }

        public void ThemeChanged() { ApplySearchColors(); Invalidate(); }

        string FilterText()
        {
            if (placeholderOn) return null;
            string t = search.Text.Trim();
            return t.Length == 0 ? null : t;
        }

        // ---- lifecycle
        public void Open(DriveEntry d, int minIndex)
        {
            drive = d;
            minIdx = minIndex;
            placeholderOn = true; search.Text = Placeholder; ApplySearchColors();
            scroll = 0; selItem = null; hoverRow = -1;
            showSys = Settings.ShowSystem;
            StartScan();
            Focus();
        }

        public void CloseView()
        {
            if (scanner != null) scanner.Stop = true;
            scanner = null;
        }

        public void StartScan()
        {
            if (scanner != null) scanner.Stop = true;
            scanMin = ChipBytes[minIdx];
            scanner = new Scanner(drive.ScanRoots, scanMin, drive.IsAll ? drive.Used : drive.Used);
            lastVersion = -1;
            rows = new List<Item>();
            scanner.Start();
            Rebuild();
        }

        void Tick()
        {
            if (!Visible || scanner == null) return;
            bool running = scanner.Running;
            if (scanner.Version != lastVersion || running != lastRunning) Rebuild();
            lastRunning = running;
            if (running) Invalidate();
        }

        void Rebuild()
        {
            if (scanner == null) return;
            List<Item> snap;
            lock (scanner.Lock) { snap = new List<Item>(scanner.Items); lastVersion = scanner.Version; }
            string q = FilterText();
            long min = ChipBytes[minIdx];
            List<Item> keep = new List<Item>();
            int hid = 0;
            foreach (Item i in snap)
            {
                if (i.Size < min) continue;
                if (q != null && i.Full.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!showSys && i.IsSystem) { hid++; continue; }
                keep.Add(i);
            }
            hiddenSys = hid;
            rows = keep.OrderByDescending(i => i.Size).ToList();
            maxSize = rows.Count > 0 ? Math.Max(1, rows[0].Size) : 1;
            totalSize = 0; foreach (Item i in rows) totalSize += i.Size;
            ClampScroll();
            Invalidate();
        }

        // ---- layout
        void DoLayout()
        {
            int w = Width, h = Height, pad = Pad;
            int headerH = Ui.S(96), ctrlH = Ui.S(82), footerH = Ui.S(46);
            backR = new Rectangle(pad, (headerH - Ui.S(42)) / 2 + Ui.S(4), Ui.S(42), Ui.S(42));
            toggleR = new Rectangle(w - pad - Ui.S(58), (headerH - Ui.S(30)) / 2 + Ui.S(4), Ui.S(58), Ui.S(30));

            int y = headerH + Ui.S(26), cx = pad;
            for (int i = 0; i < 4; i++) { chipR[i] = new Rectangle(cx, y + Ui.S(10), Ui.S(72), Ui.S(36)); cx += Ui.S(72) + Ui.S(8); }
            sysZone = new Rectangle(cx + Ui.S(8), y + Ui.S(10), Ui.S(180), Ui.S(36));
            sysR = new Rectangle(sysZone.Right - Ui.S(44), sysZone.Y + (sysZone.Height - Ui.S(24)) / 2, Ui.S(44), Ui.S(24));
            actionR = new Rectangle(w - pad - Ui.S(104), y + Ui.S(10), Ui.S(104), Ui.S(36));
            int availS = actionR.X - Ui.S(12) - (sysZone.Right + Ui.S(12));
            int sw = Math.Max(Ui.S(120), Math.Min(Ui.S(300), availS));
            searchR = new Rectangle(actionR.X - Ui.S(12) - sw, y + Ui.S(10), sw, Ui.S(36));

            int listTop = headerH + ctrlH + Ui.S(6);
            listR = new Rectangle(0, listTop, w, Math.Max(10, h - listTop - footerH));
            footerR = new Rectangle(0, h - footerH, w, footerH);

            search.Font = Fonts.Body;
            int th = search.PreferredHeight;
            search.SetBounds(searchR.X + Ui.S(38), searchR.Y + (searchR.Height - th) / 2, Math.Max(20, searchR.Width - Ui.S(38) - Ui.S(12)), th);
            ApplySearchColors();

            int contentH = rows.Count * RowH + Ui.S(8);
            int viewH = listR.Height;
            trackR = new Rectangle(w - Ui.S(14), listR.Y + Ui.S(4), Ui.S(10), Math.Max(10, listR.Height - Ui.S(8)));
            if (contentH > viewH)
            {
                int thumbH = Math.Max(Ui.S(40), (int)((long)trackR.Height * viewH / contentH));
                int maxScroll = contentH - viewH;
                int ty = trackR.Y + (int)((long)(trackR.Height - thumbH) * scroll / Math.Max(1, maxScroll));
                thumbR = new Rectangle(trackR.X, ty, trackR.Width, thumbH);
            }
            else thumbR = Rectangle.Empty;
        }

        int MaxScroll { get { return Math.Max(0, rows.Count * RowH + Ui.S(8) - listR.Height); } }
        void ClampScroll() { DoLayout(); if (scroll > MaxScroll) scroll = MaxScroll; if (scroll < 0) scroll = 0; DoLayout(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); ClampScroll(); }

        Rectangle RowRect(int i)
        {
            int rw = listR.Width - Pad * 2 - Ui.S(10);
            return new Rectangle(Pad, listR.Y + i * RowH - scroll + Ui.S(4), rw, RowH - Ui.S(8));
        }

        int RowAt(Point p)
        {
            if (!listR.Contains(p)) return -1;
            int i = (p.Y - listR.Y + scroll - Ui.S(4)) / RowH;
            if (p.Y - listR.Y + scroll - Ui.S(4) < 0) return -1;
            if (i < 0 || i >= rows.Count) return -1;
            return RowRect(i).Contains(p) ? i : -1;
        }

        void EnsureVisible(int i)
        {
            int top = i * RowH, bottom = top + RowH;
            if (top < scroll) scroll = top;
            else if (bottom + Ui.S(8) > scroll + listR.Height) scroll = bottom + Ui.S(8) - listR.Height;
            ClampScroll(); Invalidate();
        }

        // ---- painting
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Quality(g);
            g.Clear(Theme.Bg);
            if (drive == null) return;
            DoLayout();
            DrawHeader(g);
            DrawControls(g);
            DrawList(g);
            DrawFooter(g);
            DrawScrollbar(g);
        }

        void DrawHeader(Graphics g)
        {
            Gfx.FillRound(g, hoverBack ? Theme.SurfaceHover : Theme.Surface, backR, backR.Height / 2f);
            Gfx.StrokeRound(g, Theme.Border, 1f, backR, backR.Height / 2f);
            Gfx.Chevron(g, backR, Theme.Text);

            float isz = Ui.S(46);
            RectangleF ic = new RectangleF(backR.Right + Ui.S(18), backR.Y - Ui.S(2), isz, isz);
            if (drive.IsAll) Gfx.AllIcon(g, ic, drive.Color); else Gfx.DriveIcon(g, ic, drive.Color, drive.Removable, drive.IsSystem, Theme.Bg);
            float tx = ic.Right + Ui.S(14);
            Gfx.Text(g, drive.Label, Fonts.H1, Theme.Strong, new RectangleF(tx, backR.Y - Ui.S(10), toggleR.X - tx - Ui.S(170), Ui.S(32)), StringAlignment.Near, StringAlignment.Center);
            string sub = Gfx.SizeShort(drive.Free) + " free of " + Gfx.SizeShort(drive.Total);
            Gfx.Text(g, sub, Fonts.Label14, Theme.Strong, new RectangleF(tx, backR.Y + Ui.S(22), toggleR.X - tx - Ui.S(170), Ui.S(32)), StringAlignment.Near, StringAlignment.Center);

            Gfx.Text(g, "Dark Mode", Fonts.Label14, Theme.Strong, new RectangleF(toggleR.X - Ui.S(150), toggleR.Y - Ui.S(4), Ui.S(140), toggleR.Height + Ui.S(8)), StringAlignment.Far, StringAlignment.Center);
            // toggle sits on a themed pill outline in light mode so the white track is visible
            if (!Theme.Dark) Gfx.FillRound(g, Color.FromArgb(200, 204, 218), new RectangleF(toggleR.X - 1, toggleR.Y - 1, toggleR.Width + 2, toggleR.Height + 2), (toggleR.Height + 2) / 2f);
            Gfx.Toggle(g, toggleR, Theme.Dark, hoverToggle);
        }

        void DrawControls(Graphics g)
        {
            Gfx.Text(g, "Show files over", Fonts.Label14, Theme.Strong, new RectangleF(chipR[0].X, chipR[0].Y - Ui.S(36), Ui.S(320), Ui.S(30)), StringAlignment.Near, StringAlignment.Center);
            for (int i = 0; i < 4; i++)
            {
                Rectangle r = chipR[i];
                bool sel = i == minIdx;
                if (sel) Gfx.FillGradient(g, r, r.Height / 2f, Theme.Accent, Theme.Accent2);
                else
                {
                    Gfx.FillRound(g, i == hoverChip ? Theme.SurfaceHover : Theme.Surface, r, r.Height / 2f);
                    Gfx.StrokeRound(g, Theme.Border, 1f, r, r.Height / 2f);
                }
                Gfx.Text(g, ChipText[i], Fonts.BodyBold, sel ? Color.White : Theme.Text, r, StringAlignment.Center, StringAlignment.Center);
            }

            // system files switch
            Gfx.Text(g, "Show system files", Fonts.Body, Theme.Text, new RectangleF(sysZone.X, sysZone.Y, sysZone.Width - Ui.S(52), sysZone.Height), StringAlignment.Near, StringAlignment.Center);
            Gfx.Switch(g, sysR, showSys, hoverSys);

            // search pill
            Gfx.FillRound(g, Theme.Surface, searchR, searchR.Height / 2f);
            Gfx.StrokeRound(g, search.Focused ? Gfx.A(Theme.Accent, 200) : Theme.Border, 1f, searchR, searchR.Height / 2f);
            Gfx.Magnifier(g, new RectangleF(searchR.X + Ui.S(13), searchR.Y + Ui.S(9), Ui.S(18), Ui.S(18)), Theme.Dim);

            // rescan / stop
            bool running = scanner != null && scanner.Running;
            if (running)
            {
                Gfx.FillRound(g, hoverAction ? Theme.SurfaceHover : Theme.Surface, actionR, actionR.Height / 2f);
                Gfx.StrokeRound(g, Theme.Border, 1f, actionR, actionR.Height / 2f);
                Gfx.Text(g, "Stop", Fonts.BodyBold, Theme.Text, actionR, StringAlignment.Center, StringAlignment.Center);
            }
            else
            {
                Color a = Theme.Accent, b = Theme.Accent2;
                if (hoverAction) { a = Gfx.Mix(a, Color.White, 0.15f); b = Gfx.Mix(b, Color.White, 0.15f); }
                Gfx.FillGradient(g, actionR, actionR.Height / 2f, a, b);
                Gfx.Text(g, "Rescan", Fonts.BodyBold, Color.White, actionR, StringAlignment.Center, StringAlignment.Center);
            }
        }

        void DrawList(Graphics g)
        {
            GraphicsState st = g.Save();
            g.SetClip(listR);
            bool running = scanner != null && scanner.Running;
            if (rows.Count == 0)
            {
                string t1, t2;
                if (running) { t1 = "Scanning..."; t2 = "Large files will show up here as they are found."; }
                else if (hiddenSys > 0 && !showSys) { t1 = "Only system files found"; t2 = "Turn on \"Show system files\" above to see them."; }
                else if (FilterText() != null) { t1 = "No matches"; t2 = "Nothing in the results matches that filter."; }
                else { t1 = "No files this big"; t2 = "Nothing over " + ChipText[minIdx] + " here. Try a lower size above."; }
                Gfx.Text(g, t1, Fonts.H1, Theme.Text, new RectangleF(0, listR.Y + listR.Height / 2f - Ui.S(40), listR.Width, Ui.S(34)), StringAlignment.Center, StringAlignment.Center);
                Gfx.Text(g, t2, Fonts.Body, Theme.Dim, new RectangleF(0, listR.Y + listR.Height / 2f - Ui.S(4), listR.Width, Ui.S(26)), StringAlignment.Center, StringAlignment.Center);
                g.Restore(st);
                return;
            }

            int first = Math.Max(0, (scroll - Ui.S(4)) / RowH);
            int last = Math.Min(rows.Count - 1, (scroll + listR.Height) / RowH + 1);
            bool wide = listR.Width > Ui.S(840);
            for (int i = first; i <= last; i++)
            {
                Item it = rows[i];
                Rectangle rr = RowRect(i);
                bool sel = ReferenceEquals(it, selItem);
                bool hov = i == hoverRow;
                float rad = Ui.S(14);
                Gfx.FillRound(g, (sel || hov) ? Theme.SurfaceHover : Theme.Surface, rr, rad);
                Gfx.StrokeRound(g, sel ? Gfx.A(Theme.Accent, 220) : Theme.Border, 1f, rr, rad);

                // type badge
                Color kc = Kinds.ColorFor(it.Ext);
                int bs = Ui.S(50);
                RectangleF bd = new RectangleF(rr.X + Ui.S(16), rr.Y + (rr.Height - bs) / 2f, bs, bs);
                Gfx.FillRound(g, Gfx.A(kc, Theme.Dark ? 45 : 36), bd, Ui.S(12));
                Gfx.StrokeRound(g, Gfx.A(kc, 110), 1f, bd, Ui.S(12));
                string ext = it.Ext.Length == 0 ? "FILE" : (it.Ext.Length > 4 ? it.Ext.Substring(0, 4) : it.Ext);
                Gfx.Text(g, ext, Fonts.BadgeBig, kc, bd, StringAlignment.Center, StringAlignment.Center);

                // right block: size + bar
                int sizeW = Ui.S(150);
                int sx = rr.Right - Ui.S(20) - sizeW;
                Gfx.Text(g, Gfx.Size(it.Size), Fonts.RowSize, Theme.Text, new RectangleF(sx, rr.Y + Ui.S(9), sizeW, Ui.S(30)), StringAlignment.Far, StringAlignment.Center);
                RectangleF bar = new RectangleF(sx, rr.Y + Ui.S(50), sizeW, Ui.S(7));
                Gfx.FillRound(g, Theme.Track, bar, bar.Height / 2f);
                float frac = (float)it.Size / maxSize;
                Gfx.FillGradient(g, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * frac), bar.Height), bar.Height / 2f, Theme.Accent, Theme.Accent2);

                int right = sx - Ui.S(20);
                if (wide)
                {
                    int dw = Ui.S(130);
                    string ds = it.Modified == DateTime.MinValue ? "" : it.Modified.ToString("MMM d, yyyy");
                    Gfx.Text(g, ds, Fonts.RowPath, Theme.Dim, new RectangleF(right - dw, rr.Y, dw, rr.Height), StringAlignment.Far, StringAlignment.Center);
                    right -= dw + Ui.S(20);
                }
                float nx = bd.Right + Ui.S(16);
                float nw = Math.Max(20, right - nx);
                Gfx.Text(g, it.Name, Fonts.RowName, Theme.Text, new RectangleF(nx, rr.Y + Ui.S(8), nw, Ui.S(30)), StringAlignment.Near, StringAlignment.Center);
                Gfx.Text(g, it.DirShown, Fonts.RowPath, Theme.Dim, new RectangleF(nx, rr.Y + Ui.S(40), nw, Ui.S(24)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisPath);
            }
            g.Restore(st);
        }

        void DrawFooter(Graphics g)
        {
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, footerR.Y, Width, footerR.Y);
            if (scanner == null) return;
            bool running = scanner.Running;
            int pad = Pad;
            string left;
            if (running)
            {
                string cur = scanner.Current ?? "";
                left = "Scanning " + cur;
            }
            else
            {
                string q = FilterText() != null ? " matching" : "";
                left = rows.Count + " file" + (rows.Count == 1 ? "" : "s") + q + " over " + ChipText[minIdx] + "  |  " + Gfx.Size(totalSize) + " in total  |  " +
                       Interlocked.Read(ref scanner.FilesChecked).ToString("N0") + " files checked" +
                       (hiddenSys > 0 && !showSys ? "  |  " + hiddenSys + " system file" + (hiddenSys == 1 ? "" : "s") + " hidden" : "");
            }
            int barW = running ? Ui.S(230) : 0;
            int byW = Ui.S(72);
            Gfx.Text(g, "By Hoon", Fonts.SmallBold, Gfx.A(Theme.Dim, 230), new RectangleF(Width - pad - byW, footerR.Y, byW, footerR.Height), StringAlignment.Far, StringAlignment.Center);
            Gfx.Text(g, left, Fonts.Small, Theme.Dim, new RectangleF(pad, footerR.Y, Width - pad * 2 - barW - byW - Ui.S(70), footerR.Height), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisPath);
            if (running)
            {
                double pr = scanner.Progress;
                RectangleF bar = new RectangleF(Width - pad - byW - Ui.S(14) - barW, footerR.Y + footerR.Height / 2f - Ui.S(3), barW - Ui.S(50), Ui.S(6));
                Gfx.FillRound(g, Theme.Track, bar, bar.Height / 2f);
                Gfx.FillGradient(g, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, (float)(bar.Width * pr)), bar.Height), bar.Height / 2f, Theme.Accent, Theme.Accent2);
                Gfx.Text(g, ((int)(pr * 100)) + "%", Fonts.SmallBold, Theme.Text, new RectangleF(bar.Right + Ui.S(6), footerR.Y, Ui.S(44), footerR.Height), StringAlignment.Far, StringAlignment.Center);
            }
        }

        void DrawScrollbar(Graphics g)
        {
            if (thumbR.IsEmpty) return;
            Color c = draggingThumb ? Theme.Dim : Gfx.A(Theme.Dim, 120);
            Gfx.FillRound(g, c, new RectangleF(thumbR.X + Ui.S(2), thumbR.Y, thumbR.Width - Ui.S(4), thumbR.Height), (thumbR.Width - Ui.S(4)) / 2f);
        }

        // ---- input
        protected override bool IsInputKey(Keys k)
        {
            switch (k) { case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End: return true; }
            return base.IsInputKey(k);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            scroll -= e.Delta / 120 * RowH;
            ClampScroll(); Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (draggingThumb)
            {
                int range = trackR.Height - thumbR.Height;
                if (range > 0)
                {
                    int ty = Math.Max(0, Math.Min(range, e.Y - dragOffset - trackR.Y));
                    scroll = (int)((long)ty * MaxScroll / range);
                    Invalidate();
                }
                return;
            }
            bool hb = backR.Contains(e.Location), ht = toggleR.Contains(e.Location), ha = actionR.Contains(e.Location), hs = sysZone.Contains(e.Location);
            int hc = -1; for (int i = 0; i < 4; i++) if (chipR[i].Contains(e.Location)) hc = i;
            int hr = RowAt(e.Location);
            bool hand = hb || ht || ha || hs || hc >= 0 || hr >= 0 || (!thumbR.IsEmpty && thumbR.Contains(e.Location));
            Cursor = hand ? Cursors.Hand : Cursors.Default;
            if (hb != hoverBack || ht != hoverToggle || ha != hoverAction || hs != hoverSys || hc != hoverChip || hr != hoverRow)
            {
                hoverBack = hb; hoverToggle = ht; hoverAction = ha; hoverSys = hs; hoverChip = hc; hoverRow = hr;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hoverBack = hoverToggle = hoverAction = hoverSys = false; hoverChip = -1; hoverRow = -1; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left && !thumbR.IsEmpty && thumbR.Contains(e.Location))
            {
                draggingThumb = true; dragOffset = e.Y - thumbR.Y; return;
            }
            if (!thumbR.IsEmpty && e.Button == MouseButtons.Left && trackR.Contains(e.Location))
            {
                scroll += (e.Y < thumbR.Y ? -1 : 1) * listR.Height; ClampScroll(); Invalidate(); return;
            }
            int r = RowAt(e.Location);
            if (r >= 0 && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right)) { selItem = rows[r]; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (draggingThumb) { draggingThumb = false; Invalidate(); return; }
            if (e.Button == MouseButtons.Right)
            {
                int r = RowAt(e.Location);
                if (r >= 0) { selItem = rows[r]; Invalidate(); ShowMenu(Cursor.Position); }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (backR.Contains(e.Location)) { if (BackClicked != null) BackClicked(); return; }
            if (toggleR.Contains(e.Location)) { if (ThemeToggle != null) ThemeToggle(); return; }
            if (sysZone.Contains(e.Location))
            {
                showSys = !showSys;
                Settings.ShowSystem = showSys; Settings.Save();
                scroll = 0; Rebuild();
                return;
            }
            for (int i = 0; i < 4; i++)
                if (chipR[i].Contains(e.Location)) { ChooseChip(i); return; }
            if (actionR.Contains(e.Location))
            {
                if (scanner != null && scanner.Running) { scanner.Stop = true; }
                else StartScan();
                Invalidate();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && RowAt(e.Location) >= 0) ShowInExplorer();
        }

        void ChooseChip(int i)
        {
            if (i == minIdx) return;
            minIdx = i;
            Settings.MinIndex = i; Settings.Save();
            scroll = 0;
            if (ChipBytes[i] < scanMin) StartScan();   // need smaller files than we scanned for
            else Rebuild();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int idx = selItem == null ? -1 : rows.IndexOf(selItem);
            int page = Math.Max(1, listR.Height / RowH - 1);
            int n = rows.Count;
            if (n == 0) { base.OnKeyDown(e); return; }
            switch (e.KeyCode)
            {
                case Keys.Down: idx = Math.Min(n - 1, idx + 1); break;
                case Keys.Up: idx = idx < 0 ? 0 : Math.Max(0, idx - 1); break;
                case Keys.PageDown: idx = Math.Min(n - 1, Math.Max(0, idx) + page); break;
                case Keys.PageUp: idx = Math.Max(0, Math.Max(0, idx) - page); break;
                case Keys.Home: idx = 0; break;
                case Keys.End: idx = n - 1; break;
                case Keys.Enter: ShowInExplorer(); return;
                case Keys.Delete: DeleteSelected(); return;
                case Keys.C: if (e.Control) { CopyPath(); } return;
                default: base.OnKeyDown(e); return;
            }
            if (idx < 0) idx = 0;
            selItem = rows[idx];
            EnsureVisible(idx);
            e.Handled = true;
        }

        // ---- actions
        void ShowMenu(Point screen)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new MenuRenderer();
            m.BackColor = Theme.Surface;
            m.ForeColor = Theme.Text;
            m.Font = Fonts.Body;
            m.ShowImageMargin = false;
            ToolStripMenuItem a = new ToolStripMenuItem("Show in Explorer"); a.Click += delegate { ShowInExplorer(); };
            ToolStripMenuItem b = new ToolStripMenuItem("Copy full path"); b.Click += delegate { CopyPath(); };
            ToolStripMenuItem c = new ToolStripMenuItem("Move to Recycle Bin..."); c.Tag = "danger"; c.ForeColor = Theme.Danger; c.Click += delegate { DeleteSelected(); };
            m.Items.Add(a); m.Items.Add(b); m.Items.Add(new ToolStripSeparator()); m.Items.Add(c);
            m.Show(screen);
        }

        void ShowInExplorer()
        {
            if (selItem == null) return;
            try
            {
                if (Ui.IsWindows) Process.Start("explorer.exe", "/select,\"" + selItem.Full + "\"");
            }
            catch { }
        }

        void CopyPath()
        {
            if (selItem == null) return;
            try { Clipboard.SetText(selItem.Full); } catch { }
        }

        void DeleteSelected()
        {
            if (selItem == null || scanner == null) return;
            if (scanner.Running)
            {
                ConfirmDialog.Ask(FindForm(), "Scan in progress", "Please wait for the scan to finish (or press Stop) before deleting files.", "OK", false, false);
                return;
            }
            Item it = selItem;
            string msg = it.Name + "\r\n" + it.DirShown + "\r\n\r\nSize: " + Gfx.Size(it.Size) +
                         "\r\n\r\nIf the file is too large for the Recycle Bin, Windows will ask before deleting it permanently.";
            if (!ConfirmDialog.Ask(FindForm(), "Move to Recycle Bin?", msg, "Move to Recycle Bin", true, true)) return;
            try
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(it.Full,
                    Microsoft.VisualBasic.FileIO.UIOption.AllDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                ConfirmDialog.Ask(FindForm(), "Couldn't delete the file", ex.Message, "OK", false, false);
                return;
            }
            if (File.Exists(it.Full)) return;     // user declined in the Windows dialog
            lock (scanner.Lock) { scanner.Items.Remove(it); scanner.Version++; }
            selItem = null;
            Rebuild();
        }
    }

    // ------------------------------------------------------------------ main window
    class MainForm : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        HomeView home;
        DriveView drive;
        bool demo;
        string demoRoot = "";

        public MainForm(string[] args)
        {
            int openIdx = -1;
            bool forceLight = false, hideSys = false;
            foreach (string a in args)
            {
                if (a == "--demo") demo = true;
                else if (a.StartsWith("--root=")) demoRoot = a.Substring(7);
                else if (a.StartsWith("--open=")) int.TryParse(a.Substring(7), out openIdx);
                else if (a == "--light") forceLight = true;
                else if (a == "--hidesys") hideSys = true;
            }
            Ui.Init();
            Fonts.Init();
            Settings.Load();
            if (forceLight) Settings.Dark = false;
            if (hideSys) Settings.ShowSystem = false;
            Theme.Apply(Settings.Dark);

            Text = "Big File Finder";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Ui.S(1120), Ui.S(760));
            MinimumSize = new Size(Ui.S(860), Ui.S(560));
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            home = new HomeView(); home.Dock = DockStyle.Fill;
            drive = new DriveView(); drive.Dock = DockStyle.Fill; drive.Visible = false;
            Controls.Add(drive);
            Controls.Add(home);

            home.DriveChosen += OpenDrive;
            home.ThemeToggle += ToggleTheme;
            drive.ThemeToggle += ToggleTheme;
            drive.BackClicked += delegate
            {
                drive.CloseView();
                drive.Visible = false;
                home.Visible = true;
                home.Focus();
                RefreshDrivesInBackground();   // never block the UI while a scan is hammering the disk
            };

            List<DriveEntry> drives = DriveEntry.Load(demo, demoRoot);
            home.SetDrives(drives);
            ApplyTheme();
            if (openIdx >= 0 && openIdx < drives.Count)
                Shown += delegate { OpenDrive(drives[openIdx]); };
        }

        void RefreshDrivesInBackground()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DriveEntry> fresh = null;
                try { fresh = DriveEntry.Load(demo, demoRoot); } catch { }
                if (fresh == null) return;
                try { BeginInvoke(new Action(delegate { home.SetDrives(fresh); })); } catch { }
            });
        }

        void OpenDrive(DriveEntry d)
        {
            home.Visible = false;
            drive.Visible = true;
            drive.Open(d, Settings.MinIndex);
        }

        void ToggleTheme()
        {
            Settings.Dark = !Settings.Dark;
            Settings.Save();
            ApplyTheme();
        }

        void ApplyTheme()
        {
            Theme.Apply(Settings.Dark);
            BackColor = Theme.Bg;
            drive.ThemeChanged();
            home.Invalidate();
            drive.Invalidate();
            SetTitleBar();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetTitleBar(); }

        void SetTitleBar()
        {
            if (!Ui.IsWindows || !IsHandleCreated) return;
            try
            {
                int v = Theme.Dark ? 1 : 0;
                if (DwmSetWindowAttribute(Handle, 20, ref v, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref v, 4);
            }
            catch { }
        }
    }
}
