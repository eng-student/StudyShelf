using System.Collections.Generic;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace StudyShelf
{
    enum Ico
    {
        Sidebar, Plus, Minus, Search, FitWidth, FitPage, Moon, External, Save, ChevronUp, ChevronDown,
        ChevronRight, ChevronLeft, Folder, FolderPlus, Gear, Close, Refresh, File, Drop, More, Print, Focus, List, Back, Home, Clock, FilePlus, Edit, Trash, Note, Copy, Globe, Star, Timer, Pages
    }

    /// <summary>Fluent-style colours, fonts and vector icons. Follows the Windows light/dark setting.</summary>
    class Theme
    {
        public bool Dark;
        public Color Bg, Surface, Content, Border, Text, TextDim, Hover, Pressed, Selected, Accent, AccentHover, AccentText, Shadow;

        public static readonly Theme Light = new Theme
        {
            Dark = false,
            Bg = C(0xF3F4F6), Surface = C(0xFFFFFF), Content = C(0xE8EAEE), Border = C(0xE0E3E8),
            Text = C(0x1F2328), TextDim = C(0x6B7280), Hover = C(0xE7E9ED), Pressed = C(0xDCDFE4),
            Selected = C(0xE1EAFD), Accent = C(0x2563EB), AccentHover = C(0x1D4ED8), AccentText = C(0xFFFFFF), Shadow = C(0xC9CDD4)
        };

        public static readonly Theme DarkTheme = new Theme
        {
            Dark = true,
            Bg = C(0x1E1E22), Surface = C(0x27272C), Content = C(0x161619), Border = C(0x34343B),
            Text = C(0xECECEF), TextDim = C(0x9FA0A8), Hover = C(0x323238), Pressed = C(0x3A3A42),
            Selected = C(0x2A3550), Accent = C(0x5B9BFF), AccentHover = C(0x7AAEFF), AccentText = C(0x0B1220), Shadow = C(0x0A0A0C)
        };

        public static Theme Current = Light;
        public static event Action Changed;
        public static string Mode = "system"; // system | light | dark

        public static readonly Color[] SubjectColors =
        {
            C(0x3B82F6), C(0x8B5CF6), C(0x10B981), C(0xF59E0B), C(0xEC4899), C(0x14B8A6), C(0xEF4444), C(0x6366F1), C(0x84CC16), C(0xF97316)
        };
        public static readonly string[] SubjectColorNames = { "Blue", "Violet", "Green", "Amber", "Pink", "Teal", "Red", "Indigo", "Lime", "Orange" };

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static bool SystemIsDark()
        {
            if (!Os.Win) return Os.LinuxIsDark();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        public static void Apply(string mode)
        {
            Mode = mode ?? "system";
            bool dark = Mode == "dark" || (Mode == "system" && SystemIsDark());
            Current = dark ? DarkTheme : Light;
            if (!Os.Win) Os.SystemColors(Current, dark);
            if (Changed != null) Changed();
        }

        // ---------- fonts ----------
        static readonly Dictionary<string, Font> arabic = new Dictionary<string, Font>();

        /// <summary>Linux: a plain Arabic font for Arabic names, because the automatic choice can be a calligraphic one.</summary>
        public static Font ArabicFont(string text, Font f)
        {
            if (text == null || !text.Any(ch => ch >= 0x0600 && ch <= 0x06FF)) return f;
            string key = f.SizeInPoints + "/" + (int)f.Style;
            Font a;
            if (!arabic.TryGetValue(key, out a))
            {
                try { a = new Font("Noto Sans Arabic", f.SizeInPoints, f.Style); if (a.Name != "Noto Sans Arabic") a = null; } catch { a = null; }
                arabic[key] = a;
            }
            return a ?? f;
        }

        static string family;
        public static string Family
        {
            get
            {
                if (family == null)
                {
                    try
                    {
                        using (var fc = new InstalledFontCollection())
                        {
                            var names = fc.Families.Select(f => f.Name).ToList();
                            family = (L.Rtl ? new[] { "Segoe UI", "Noto Sans Arabic", "Inter" } : new[] { "Segoe UI Variable Text", "Segoe UI", "Inter", "Adwaita Sans", "Noto Sans" }).FirstOrDefault(n => names.Contains(n)) ?? SystemFonts.MessageBoxFont.FontFamily.Name;
                        }
                    }
                    catch { family = SystemFonts.MessageBoxFont.FontFamily.Name; }
                }
                return family;
            }
        }

        public static Font Font(float size, FontStyle style = FontStyle.Regular)
        {
            string fam = Family;
            if (style == FontStyle.Bold && fam == "Segoe UI Variable Text") return new Font("Segoe UI Variable Display", size, FontStyle.Bold);
            return new Font(fam, size, style);
        }

        // ---------- drawing helpers ----------
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
        {
            using (var p = Round(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void StrokeRound(Graphics g, Color c, RectangleF r, float radius, float width = 1f)
        {
            using (var p = Round(r, radius)) using (var pen = new Pen(c, width)) g.DrawPath(pen, p);
        }

        /// <summary>Draws a line icon designed on a 24×24 grid into rect r.</summary>
        static PointF[] StarPoints()
        {
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5, rad = i % 2 == 0 ? 9.2 : 4.1;
                pts[i] = new PointF((float)(12 + rad * Math.Cos(a)), (float)(12.6 + rad * Math.Sin(a)));
            }
            return pts;
        }

        public static readonly Color StarColor = Color.FromArgb(245, 166, 11);

        public static void FillStar(Graphics g, RectangleF r)
        {
            var st = g.Save(); Ui.Unmirror(g, ref r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Math.Min(r.Width, r.Height) / 24f;
            g.TranslateTransform(r.X, r.Y); g.ScaleTransform(k, k);
            using (var b = new SolidBrush(StarColor)) using (var p = new Pen(StarColor, 1.6f) { LineJoin = LineJoin.Round }) { g.FillPolygon(b, StarPoints()); g.DrawPolygon(p, StarPoints()); }
            g.Restore(st);
        }

        // ---------- accent colour ----------
        static readonly Color[] accents = { C(0x2563EB), C(0x7C3AED), C(0x0B7F58), C(0xC92A68), C(0xB9500B), C(0x0B7285) };
        public static readonly string[] AccentNames = { "Blue", "Violet", "Green", "Pink", "Orange", "Teal" };
        public static Color AccentSample(int i) { return accents[i]; }

        public static void SetAccent(int i)
        {
            if (i < 0 || i >= accents.Length) i = 0;
            var a = accents[i];
            Light.Accent = a; Light.AccentHover = Mix(a, Color.Black, 0.16f); Light.Selected = Mix(Light.Surface, a, 0.14f);
            DarkTheme.Accent = Mix(a, Color.White, 0.42f); DarkTheme.AccentHover = Mix(a, Color.White, 0.55f); DarkTheme.Selected = Mix(DarkTheme.Surface, a, 0.34f);
        }

        public static void Icon(Graphics g, Ico ico, RectangleF r, Color c, float stroke = 1.75f)
        {
            var st = g.Save();
            if (ico != Ico.ChevronLeft && ico != Ico.ChevronRight && ico != Ico.Back && ico != Ico.Sidebar && ico != Ico.List && ico != Ico.External) Ui.Unmirror(g, ref r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Math.Min(r.Width, r.Height) / 24f;
            g.TranslateTransform(r.X + (r.Width - 24 * k) / 2, r.Y + (r.Height - 24 * k) / 2);
            g.ScaleTransform(k, k);
            using (var p = new Pen(c, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(c))
            {
                switch (ico)
                {
                    case Ico.Sidebar:
                        using (var rr = Round(new RectangleF(3, 4.5f, 18, 15), 3)) g.DrawPath(p, rr);
                        g.DrawLine(p, 9, 4.5f, 9, 19.5f);
                        break;
                    case Ico.Plus: g.DrawLine(p, 12, 5, 12, 19); g.DrawLine(p, 5, 12, 19, 12); break;
                    case Ico.Minus: g.DrawLine(p, 5, 12, 19, 12); break;
                    case Ico.Search: g.DrawEllipse(p, 4.5f, 4.5f, 11, 11); g.DrawLine(p, 14, 14, 19.5f, 19.5f); break;
                    case Ico.FitWidth:
                        using (var rr = Round(new RectangleF(3, 5, 18, 14), 2.5f)) g.DrawPath(p, rr);
                        g.DrawLine(p, 7, 12, 17, 12); g.DrawLines(p, new[] { new PointF(9, 10), new PointF(7, 12), new PointF(9, 14) });
                        g.DrawLines(p, new[] { new PointF(15, 10), new PointF(17, 12), new PointF(15, 14) });
                        break;
                    case Ico.FitPage:
                        using (var rr = Round(new RectangleF(6, 3, 12, 18), 2.5f)) g.DrawPath(p, rr);
                        g.DrawLine(p, 9, 8, 15, 8); g.DrawLine(p, 9, 12, 15, 12); g.DrawLine(p, 9, 16, 13, 16);
                        break;
                    case Ico.Moon:
                        g.DrawPolygon(p, Crescent());
                        break;
                    case Ico.External:
                        g.DrawLines(p, new[] { new PointF(13, 4), new PointF(20, 4), new PointF(20, 11) });
                        g.DrawLine(p, 20, 4, 11, 13);
                        g.DrawLines(p, new[] { new PointF(18, 14.5f), new PointF(18, 20), new PointF(4, 20), new PointF(4, 6), new PointF(9.5f, 6) });
                        break;
                    case Ico.Save:
                        g.DrawLine(p, 12, 3.5f, 12, 15); g.DrawLines(p, new[] { new PointF(7, 10.5f), new PointF(12, 15.5f), new PointF(17, 10.5f) });
                        g.DrawLines(p, new[] { new PointF(4, 16), new PointF(4, 20), new PointF(20, 20), new PointF(20, 16) });
                        break;
                    case Ico.ChevronUp: g.DrawLines(p, new[] { new PointF(6, 15), new PointF(12, 9), new PointF(18, 15) }); break;
                    case Ico.ChevronDown: g.DrawLines(p, new[] { new PointF(6, 9), new PointF(12, 15), new PointF(18, 9) }); break;
                    case Ico.ChevronRight: g.DrawLines(p, new[] { new PointF(9, 6), new PointF(15, 12), new PointF(9, 18) }); break;
                    case Ico.ChevronLeft: g.DrawLines(p, new[] { new PointF(15, 6), new PointF(9, 12), new PointF(15, 18) }); break;
                    case Ico.Folder:
                    case Ico.FolderPlus:
                        g.DrawLines(p, new[] { new PointF(3, 18), new PointF(3, 6), new PointF(9, 6), new PointF(11, 8.5f), new PointF(21, 8.5f), new PointF(21, 18), new PointF(3, 18) });
                        if (ico == Ico.FolderPlus) { g.DrawLine(p, 12, 11, 12, 16); g.DrawLine(p, 9.5f, 13.5f, 14.5f, 13.5f); }
                        break;
                    case Ico.Gear:
                        g.DrawEllipse(p, 8.5f, 8.5f, 7, 7);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            g.DrawLine(p, 12 + (float)Math.Cos(a) * 6.3f, 12 + (float)Math.Sin(a) * 6.3f, 12 + (float)Math.Cos(a) * 8.8f, 12 + (float)Math.Sin(a) * 8.8f);
                        }
                        g.DrawEllipse(p, 5.7f, 5.7f, 12.6f, 12.6f);
                        break;
                    case Ico.Close: g.DrawLine(p, 6.5f, 6.5f, 17.5f, 17.5f); g.DrawLine(p, 17.5f, 6.5f, 6.5f, 17.5f); break;
                    case Ico.Refresh:
                        g.DrawArc(p, 5, 5, 14, 14, -30, 290);
                        g.DrawLines(p, new[] { new PointF(19.2f, 4.5f), new PointF(19.2f, 8.8f), new PointF(15, 8.8f) });
                        break;
                    case Ico.File:
                        g.DrawLines(p, new[] { new PointF(14, 3), new PointF(6, 3), new PointF(6, 21), new PointF(18, 21), new PointF(18, 7), new PointF(14, 3), new PointF(14, 7), new PointF(18, 7) });
                        break;
                    case Ico.More:
                        g.FillEllipse(b, 4.5f, 10.5f, 3, 3); g.FillEllipse(b, 10.5f, 10.5f, 3, 3); g.FillEllipse(b, 16.5f, 10.5f, 3, 3);
                        break;
                    case Ico.Print:
                        g.DrawLines(p, new[] { new PointF(7, 9), new PointF(7, 3.5f), new PointF(17, 3.5f), new PointF(17, 9) });
                        using (var rr = Round(new RectangleF(3.5f, 9, 17, 8), 2)) g.DrawPath(p, rr);
                        g.DrawLines(p, new[] { new PointF(7, 14), new PointF(7, 20.5f), new PointF(17, 20.5f), new PointF(17, 14), new PointF(7, 14) });
                        break;
                    case Ico.Focus:
                        g.DrawLines(p, new[] { new PointF(4, 9), new PointF(4, 4), new PointF(9, 4) });
                        g.DrawLines(p, new[] { new PointF(15, 4), new PointF(20, 4), new PointF(20, 9) });
                        g.DrawLines(p, new[] { new PointF(20, 15), new PointF(20, 20), new PointF(15, 20) });
                        g.DrawLines(p, new[] { new PointF(9, 20), new PointF(4, 20), new PointF(4, 15) });
                        break;
                    case Ico.List:
                        g.DrawLine(p, 9, 7, 20, 7); g.DrawLine(p, 9, 12, 20, 12); g.DrawLine(p, 9, 17, 20, 17);
                        g.FillEllipse(b, 3.6f, 5.6f, 2.8f, 2.8f); g.FillEllipse(b, 3.6f, 10.6f, 2.8f, 2.8f); g.FillEllipse(b, 3.6f, 15.6f, 2.8f, 2.8f);
                        break;
                    case Ico.FilePlus:
                        g.DrawLines(p, new[] { new PointF(13, 3), new PointF(6, 3), new PointF(6, 21), new PointF(18, 21), new PointF(18, 8), new PointF(13, 3), new PointF(13, 8), new PointF(18, 8) });
                        g.DrawLine(p, 12, 11.5f, 12, 17.5f); g.DrawLine(p, 9, 14.5f, 15, 14.5f);
                        break;
                    case Ico.Note:
                        g.DrawLines(p, new[] { new PointF(4, 4), new PointF(20, 4), new PointF(20, 14), new PointF(14, 20), new PointF(4, 20), new PointF(4, 4) });
                        g.DrawLines(p, new[] { new PointF(20, 14), new PointF(14, 14), new PointF(14, 20) });
                        g.DrawLine(p, 8, 9, 16, 9); g.DrawLine(p, 8, 13, 11.5f, 13);
                        break;
                    case Ico.Copy:
                        using (var rr = Round(new RectangleF(8, 8, 12, 12), 2)) g.DrawPath(p, rr);
                        g.DrawLines(p, new[] { new PointF(5, 16), new PointF(4, 16), new PointF(4, 4), new PointF(16, 4), new PointF(16, 5) });
                        break;
                    case Ico.Star:
                        g.DrawPolygon(p, StarPoints());
                        break;
                    case Ico.Timer:
                        g.DrawEllipse(p, 4.5f, 6.5f, 15, 15);
                        g.DrawLine(p, 12, 10.5f, 12, 14); g.DrawLine(p, 10, 3, 14, 3); g.DrawLine(p, 12, 3, 12, 6.5f); g.DrawLine(p, 18, 6.5f, 19.5f, 8);
                        break;
                    case Ico.Pages:
                        foreach (var q in new[] { new PointF(4, 4), new PointF(13.5f, 4), new PointF(4, 13.5f), new PointF(13.5f, 13.5f) }) using (var rr = Round(new RectangleF(q.X, q.Y, 6.5f, 6.5f), 1.5f)) g.DrawPath(p, rr);
                        break;
                    case Ico.Globe:
                        g.DrawEllipse(p, 3.5f, 3.5f, 17, 17);
                        g.DrawEllipse(p, 8, 3.5f, 8, 17);
                        g.DrawLine(p, 3.5f, 12, 20.5f, 12);
                        break;
                    case Ico.Edit:
                        g.DrawLines(p, new[] { new PointF(4, 20), new PointF(4.5f, 16), new PointF(15.5f, 5), new PointF(19, 8.5f), new PointF(8, 19.5f), new PointF(4, 20) });
                        g.DrawLine(p, 13, 7.5f, 16.5f, 11);
                        break;
                    case Ico.Trash:
                        g.DrawLine(p, 4, 7, 20, 7); g.DrawLines(p, new[] { new PointF(9, 7), new PointF(9.5f, 4), new PointF(14.5f, 4), new PointF(15, 7) });
                        g.DrawLines(p, new[] { new PointF(6, 7), new PointF(7, 20), new PointF(17, 20), new PointF(18, 7) });
                        g.DrawLine(p, 10, 11, 10, 16.5f); g.DrawLine(p, 14, 11, 14, 16.5f);
                        break;
                    case Ico.Home:
                        g.DrawLines(p, new[] { new PointF(3.5f, 11), new PointF(12, 4), new PointF(20.5f, 11) });
                        g.DrawLines(p, new[] { new PointF(6, 9.5f), new PointF(6, 20), new PointF(18, 20), new PointF(18, 9.5f) });
                        g.DrawLines(p, new[] { new PointF(10, 20), new PointF(10, 14.5f), new PointF(14, 14.5f), new PointF(14, 20) });
                        break;
                    case Ico.Clock:
                        g.DrawEllipse(p, 4, 4, 16, 16);
                        g.DrawLines(p, new[] { new PointF(12, 7.5f), new PointF(12, 12), new PointF(15, 14) });
                        break;
                    case Ico.Back:
                        g.DrawLine(p, 5, 12, 19, 12); g.DrawLines(p, new[] { new PointF(11, 6), new PointF(5, 12), new PointF(11, 18) });
                        break;
                    case Ico.Drop:
                        g.DrawLine(p, 12, 3, 12, 13); g.DrawLines(p, new[] { new PointF(8, 9), new PointF(12, 13), new PointF(16, 9) });
                        g.DrawLines(p, new[] { new PointF(3, 13), new PointF(3, 20), new PointF(21, 20), new PointF(21, 13) });
                        break;
                }
            }
            g.Restore(st);
        }

        static PointF[] crescent;
        static PointF[] Crescent()
        {
            if (crescent != null) return crescent;
            // points on the big circle outside the cut-out circle, then the cut-out arc back
            float c1x = 12, c1y = 12.5f, r1 = 8.2f, c2x = 17f, c2y = 7.5f, r2 = 7.2f;
            Func<float, float, bool> inC2 = (x, y) => (x - c2x) * (x - c2x) + (y - c2y) * (y - c2y) < r2 * r2;
            Func<float, float, bool> inC1 = (x, y) => (x - c1x) * (x - c1x) + (y - c1y) * (y - c1y) < r1 * r1;
            Func<float, float, float, Func<float, float, bool>, bool, List<PointF>> arc = (cx, cy, r, test, want) =>
            {
                var pts = new List<PointF>(); var ok = new List<bool>();
                for (int i = 0; i < 120; i++) { double t = i * Math.PI * 2 / 120; float x = cx + r * (float)Math.Cos(t), y = cy + r * (float)Math.Sin(t); pts.Add(new PointF(x, y)); ok.Add(test(x, y) == want); }
                int start = 0; for (int i = 0; i < 120; i++) if (ok[i] && !ok[(i + 119) % 120]) { start = i; break; }
                var res = new List<PointF>(); for (int k = 0; k < 120; k++) { int i = (start + k) % 120; if (!ok[i]) break; res.Add(pts[i]); }
                return res;
            };
            var outer = arc(c1x, c1y, r1, inC2, false);
            var inner = arc(c2x, c2y, r2, inC1, true);
            var last = outer[outer.Count - 1];
            Func<PointF, PointF, float> dist = (u, v) => (u.X - v.X) * (u.X - v.X) + (u.Y - v.Y) * (u.Y - v.Y);
            if (inner.Count > 0 && dist(inner[0], last) > dist(inner[inner.Count - 1], last)) inner.Reverse();
            outer.AddRange(inner);
            return crescent = outer.ToArray();
        }

        /// <summary>Small coloured badge for a file type (PDF, W, P, X).</summary>
        public static void FileBadge(Graphics g, string path, RectangleF r)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            var kind = Converter.KindOf(path);
            Color c; string t;
            if (ext == ".pdf") { c = C(0xE5484D); t = "PDF"; }
            else if (kind == OfficeKind.Word) { c = C(0x2B6CD9); t = "W"; }
            else if (kind == OfficeKind.PowerPoint) { c = C(0xE5662C); t = "P"; }
            else { c = C(0x1E8E50); t = "X"; }
            var st = g.Save();
            Ui.Unmirror(g, ref r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            FillRound(g, c, r, r.Height * 0.22f);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var f = new Font(Family, Math.Max(5f, r.Height * (t.Length > 1 ? 0.56f : 0.70f)), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(t, f, Brushes.White, new RectangleF(r.X - 2, r.Y + 0.5f, r.Width + 4, r.Height), sf);
            g.Restore(st);
        }

        // ---------- native dark mode for title bar and scrollbars ----------
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        public static bool IsWindows { get { return Environment.OSVersion.Platform == PlatformID.Win32NT; } }

        public static void TitleBar(Form f)
        {
            if (!IsWindows || !f.IsHandleCreated) return;
            try
            {
                int v = Current.Dark ? 1 : 0;
                if (DwmSetWindowAttribute(f.Handle, 20, ref v, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref v, 4);
                int round = 2; DwmSetWindowAttribute(f.Handle, 33, ref round, 4); // rounded corners on Windows 11
            }
            catch { }
        }

        public static void Scrollbars(Control c)
        {
            if (!IsWindows || !c.IsHandleCreated) return;
            try { SetWindowTheme(c.Handle, Current.Dark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
        }
    }

    /// <summary>Themed colours for drop-down menus.</summary>
    class MenuColors : ProfessionalColorTable
    {
        Theme T { get { return Theme.Current; } }
        public override Color ToolStripDropDownBackground { get { return T.Surface; } }
        public override Color ImageMarginGradientBegin { get { return T.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return T.Surface; } }
        public override Color ImageMarginGradientEnd { get { return T.Surface; } }
        public override Color MenuBorder { get { return T.Border; } }
        public override Color MenuItemBorder { get { return T.Hover; } }
        public override Color MenuItemSelected { get { return T.Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return T.Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return T.Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return T.Pressed; } }
        public override Color MenuItemPressedGradientEnd { get { return T.Pressed; } }
        public override Color SeparatorDark { get { return T.Border; } }
        public override Color SeparatorLight { get { return T.Border; } }
        public override Color CheckBackground { get { return T.Selected; } }
        public override Color CheckSelectedBackground { get { return T.Selected; } }
        public override Color CheckPressedBackground { get { return T.Selected; } }
    }

    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Current.Text : Theme.Current.TextDim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            if (Os.Win) base.OnRenderImageMargin(e); // Mono paints a beige strip here
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Current.TextDim;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.FillRound(e.Graphics, Theme.Current.Hover, new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2), 4);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Theme.Current.Accent, Math.Max(1.5f, r.Height / 9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                e.Graphics.DrawLines(p, new[] { new PointF(r.X + r.Width * .2f, r.Y + r.Height * .52f), new PointF(r.X + r.Width * .42f, r.Y + r.Height * .74f), new PointF(r.X + r.Width * .82f, r.Y + r.Height * .28f) });
        }
    }

    static class Menus
    {
        public static ContextMenuStrip New()
        {
            var m = new ContextMenuStrip { RightToLeft = L.Dir, Renderer = new MenuRenderer(), ShowImageMargin = true, Font = Theme.Font(9.5f) };
            m.Padding = new Padding(2, 4, 2, 4);
            return m;
        }

        public static ToolStripMenuItem Item(string text, Action click, bool check = false, bool isChecked = false)
        {
            var it = new ToolStripMenuItem(text) { Checked = isChecked, Padding = new Padding(0, 3, 0, 3) };
            if (click != null) it.Click += (o, e) => click();
            return it;
        }

        /// <summary>Opens a menu under a button, lined up with its start or end edge.</summary>
        public static void Under(ContextMenuStrip m, Control c, Rectangle r, bool end)
        {
            int w = m.PreferredSize.Width;
            bool rightAlign = end != L.Rtl;
            m.Show(c, new Point(rightAlign ? r.Right - w : r.Left, r.Bottom + Ui.Px(4)), ToolStripDropDownDirection.BelowRight);
        }

        public static void Style(ToolStripDropDown dd)
        {
            dd.Renderer = new MenuRenderer(); dd.RightToLeft = L.Dir;
            foreach (ToolStripItem i in dd.Items)
            {
                var mi = i as ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems) Style(mi.DropDown);
            }
        }
    }
}
