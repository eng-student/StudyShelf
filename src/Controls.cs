using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace StudyShelf
{
    static class Ui
    {
        public static float S = 1f; // DPI scale, set at startup
        public static int Px(float v) { return (int)Math.Round(v * S); }
        public static readonly ToolTip Tip = new ToolTip { InitialDelay = 450, ReshowDelay = 100, AutoPopDelay = 8000 };

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        // ---- right-to-left: controls draw as usual into a mirrored surface; text, icons and pictures are turned back upright ----
        public static void Mirror(Graphics g, Control c)
        {
            if (!L.Rtl) return;
            g.TranslateTransform(c.ClientSize.Width, 0); g.ScaleTransform(-1, 1);
        }

        /// <summary>If g is mirrored: moves r to its real place, returns true. Caller must Save/Restore g.</summary>
        public static bool Unmirror(Graphics g, ref RectangleF r)
        {
            float w;
            using (var m = g.Transform) { var e = m.Elements; if (e[0] >= 0) return false; w = e[4]; }
            r = new RectangleF(w - r.Right, r.Y, r.Width, r.Height);
            g.ResetTransform();
            return true;
        }

        /// <summary>x (left edge) of something w wide inside a parent W wide, for the current direction.</summary>
        public static int Fx(int x, int w, int W) { return L.Rtl ? W - x - w : x; }
        /// <summary>Mouse position in drawing coordinates.</summary>
        public static int Mx(Control c, int x) { return L.Rtl ? c.ClientSize.Width - 1 - x : x; }
        public static Point M(Control c, Point p) { return new Point(Mx(c, p.X), p.Y); }

        public static void SetTip(Control c, string t) { Tip.SetToolTip(c, t != null && L.ReadsRtl(t) ? "\u200F" + t.Replace("\n", "\n\u200F") : t); }

        public static void Picture(Graphics g, Image b, RectangleF r)
        {
            var st = g.Save(); Unmirror(g, ref r);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(b, r); g.Restore(st);
        }

        static TextFormatFlags Direction(string text, bool mirrored, TextFormatFlags f)
        {
            if ((f & TextFormatFlags.HorizontalCenter) == 0 && mirrored) f ^= TextFormatFlags.Right;
            if (L.ReadsRtl(text)) f |= TextFormatFlags.RightToLeft; // reading order only; alignment is set above
            return f;
        }

        /// <summary>
        /// Right-to-left text goes through GDI+. TextRenderer (GDI) also adds up the offsets of every saved Graphics state,
        /// so on Windows the offset of the mirrored surface pushes the text out of the window. r is in real (unmirrored) pixels.
        /// </summary>
        static void DrawRtl(Graphics g, string text, Font f, RectangleF r, Color c, TextFormatFlags flags, bool wrap)
        {
            if (string.IsNullOrEmpty(text) || r.Width <= 0) return;
            bool rtl = (flags & TextFormatFlags.RightToLeft) != 0, right = (flags & TextFormatFlags.Right) != 0;
            float pad = (flags & TextFormatFlags.NoPadding) != 0 ? 0 : f.GetHeight(g) / 6f; // same margin as TextRenderer
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            using (var br = new SolidBrush(c))
            {
                sf.FormatFlags = (rtl ? StringFormatFlags.DirectionRightToLeft : 0) | (wrap ? 0 : StringFormatFlags.NoWrap | StringFormatFlags.NoClip);
                sf.SetDigitSubstitution(0, StringDigitSubstitute.None);
                sf.Alignment = (flags & TextFormatFlags.HorizontalCenter) != 0 ? StringAlignment.Center : right == rtl ? StringAlignment.Near : StringAlignment.Far;
                sf.LineAlignment = wrap ? StringAlignment.Near : StringAlignment.Center;
                r.Inflate(-pad, 0);
                if (wrap) sf.Trimming = (flags & TextFormatFlags.EndEllipsis) != 0 ? StringTrimming.EllipsisWord : StringTrimming.None;
                else
                {
                    float need = g.MeasureString(text, f, PointF.Empty, sf).Width, over = need - r.Width;
                    if (over <= pad * 2 + need * 0.05f)
                    {   // fits, or is a hair too wide because GDI and GDI+ measure differently: never cut it
                        sf.Trimming = StringTrimming.None;
                        if (over > -1)
                        {
                            float grow = over + 2;
                            if (sf.Alignment == StringAlignment.Center) r.Inflate(grow / 2, 0);
                            else { if (right) r.X -= grow; r.Width += grow; }
                        }
                    }
                    else sf.Trimming = (flags & TextFormatFlags.PathEllipsis) != 0 ? StringTrimming.EllipsisPath : StringTrimming.EllipsisCharacter;
                    float low = f.GetHeight(g) * 1.3f - r.Height; // a line taller than its box must still be drawn
                    if (low > 0) r.Inflate(0, low / 2);
                }
                g.DrawString(text, f, br, r, sf);
            }
        }

        /// <summary>Wrapped text.</summary>
        public static void Block(Graphics g, string text, Font f, Rectangle r, Color c, TextFormatFlags flags)
        {
            var st = g.Save(); RectangleF q = r; bool mir = Unmirror(g, ref q);
            flags = Direction(text, mir, flags);
            if (L.Rtl) DrawRtl(g, text, f, q, c, flags, true);
            else TextRenderer.DrawText(g, text, f, Rectangle.Round(q), c, flags | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix |
                TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform);
            g.Restore(st);
        }

        public static DialogResult Msg(IWin32Window owner, string text, string title, MessageBoxButtons b, MessageBoxIcon i)
        {
            if (!Os.Win) return MsgDialog.Show(owner, text, title, b);
            return MessageBox.Show(owner, text, title, b, i, MessageBoxDefaultButton.Button1, L.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
        }

        public static void Text(Graphics g, string text, Font f, Rectangle r, Color c, TextFormatFlags extra = 0)
        {
            var st = g.Save(); RectangleF q = r; bool mir = Unmirror(g, ref q); r = Rectangle.Round(q);
            extra = Direction(text, mir, extra);
            if (!Os.Win && !L.Rtl) f = Theme.ArabicFont(text, f);
            // Preserve* flags: without them Windows ignores clipping and offsets set on the Graphics
            if (L.Rtl) DrawRtl(g, text, f, q, c, extra, false);
            else TextRenderer.DrawText(g, text, f, r, c, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
                TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform | extra);
            g.Restore(st);
        }

        public static int Measure(string text, Font f)
        {
            return TextRenderer.MeasureText(text ?? "", f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
        }
    }

    /// <summary>Base for flicker-free custom-drawn controls.</summary>
    class Painted : Control
    {
        public Painted()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
    }

    /// <summary>Flat rounded button with a line icon and optional label.</summary>
    class IconButton : Painted
    {
        public Ico Icon;
        public bool ShowIcon = true;
        public string Label;
        public bool Toggled, Primary, Outline, DropArrow;
        bool hover, down;

        public IconButton(Ico icon, string tip = null, string label = null)
        {
            Icon = icon; Label = label;
            Cursor = Cursors.Hand;
            Font = Theme.Font(9.5f);
            if (tip != null) Ui.SetTip(this, tip);
            SetStyle(ControlStyles.Selectable, false);
            FitSize();
        }

        public void FitSize()
        {
            int h = Ui.Px(32);
            if (string.IsNullOrEmpty(Label)) Size = new Size(h, h);
            else Size = new Size((ShowIcon ? Ui.Px(34) : Ui.Px(12)) + Ui.Measure(Label, Font) + Ui.Px(DropArrow ? 26 : 12), h);
        }

        public void PerformClick2() { OnClick(EventArgs.Empty); }

        public void SetLabel(string l) { if (Label == l) return; Label = l; var old = Size; FitSize(); Invalidate(); if (Parent != null && Size != old) Parent.PerformLayout(); }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            float rad = Ui.Px(6);
            Color fg = Enabled ? T.Text : Theme.Mix(T.TextDim, Parent != null ? Parent.BackColor : T.Bg, 0.45f);
            if (Primary)
            {
                Theme.FillRound(g, !Enabled ? T.Border : down ? T.AccentHover : hover ? T.AccentHover : T.Accent, r, rad);
                fg = T.AccentText;
            }
            else
            {
                if (Enabled && (down || hover || Toggled))
                    Theme.FillRound(g, down ? T.Pressed : Toggled ? T.Selected : T.Hover, r, rad);
                if (Outline) Theme.StrokeRound(g, T.Border, r, rad);
                if (Toggled && Enabled) fg = T.Accent;
            }
            int iconSz = Ui.Px(18);
            int x = string.IsNullOrEmpty(Label) ? (Width - iconSz) / 2 : Ui.Px(9);
            if (ShowIcon && Icon == Ico.Star && Toggled) Theme.FillStar(g, new RectangleF(x, (Height - iconSz) / 2f, iconSz, iconSz));
            else if (ShowIcon) Theme.Icon(g, Icon, new RectangleF(x, (Height - iconSz) / 2f, iconSz, iconSz), fg);
            if (!string.IsNullOrEmpty(Label))
            {
                int tx = ShowIcon ? Ui.Px(33) : Ui.Px(12);
                if (!ShowIcon && !DropArrow) Ui.Text(g, Label, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter);
                else Ui.Text(g, Label, Font, new Rectangle(tx, 0, Width - tx - Ui.Px(DropArrow ? 22 : 8), Height), fg);
                if (DropArrow) Theme.Icon(g, Ico.ChevronDown, new RectangleF(Width - Ui.Px(22), (Height - Ui.Px(14)) / 2f, Ui.Px(14), Ui.Px(14)), T.TextDim);
            }
        }
    }

    /// <summary>Rounded text field with icon, placeholder and clear button.</summary>
    class TextField : Painted
    {
        public readonly TextBox Box;
        readonly Label hint;
        public bool HasIcon = true, Clearable = true;
        public Ico Icon = Ico.Search;
        public bool Center;

        public TextField(string placeholder)
        {
            Font = Theme.Font(9.5f);
            Box = new TextBox { BorderStyle = BorderStyle.None, Font = Font };
            hint = new Label { Text = placeholder, AutoSize = false, Font = Font, TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.IBeam, UseMnemonic = false };
            hint.Click += (o, e) => Box.Focus();
            Box.RightToLeft = hint.RightToLeft = L.Dir;
            Controls.Add(hint); Controls.Add(Box);
            hint.BringToFront();
            Box.GotFocus += (o, e) => { Sync(); Invalidate(); };
            Box.LostFocus += (o, e) => { Sync(); Invalidate(); };
            Box.TextChanged += (o, e) => { Sync(); Invalidate(); };
            Height = Ui.Px(32);
            Cursor = Cursors.IBeam;
        }

        public string Placeholder { get { return hint.Text; } set { hint.Text = value; } }
        public override string Text { get { return Box == null ? "" : Box.Text; } set { if (Box != null) Box.Text = value; } }

        void Sync() { hint.Visible = Box.Text.Length == 0 && !Box.Focused; }

        public void ApplyTheme()
        {
            var T = Theme.Current;
            Color bg = T.Dark ? T.Bg : T.Surface;
            Box.BackColor = bg; Box.ForeColor = T.Text;
            hint.BackColor = bg; hint.ForeColor = T.TextDim;
            Box.TextAlign = Center ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            hint.TextAlign = Center ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft;
            Invalidate();
        }

        bool ShowClear { get { return Clearable && Box.Text.Length > 0; } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Box == null || hint == null) return;
            int left = HasIcon ? Ui.Px(32) : Ui.Px(8);
            int right = Clearable ? Ui.Px(28) : Ui.Px(8);
            int bh = Box.PreferredHeight;
            Box.SetBounds(Ui.Fx(left, Math.Max(10, Width - left - right), Width), (Height - bh) / 2 + 1, Math.Max(10, Width - left - right), bh);
            hint.SetBounds(Ui.Fx(left - 2, Math.Max(10, Width - left - right + 2), Width), 2, Math.Max(10, Width - left - right + 2), Height - 4);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (ShowClear && Ui.Mx(this, e.X) > Width - Ui.Px(28)) { Box.Text = ""; }
            Box.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, T.Dark ? T.Bg : T.Surface, r, Ui.Px(6));
            Theme.StrokeRound(g, Box.Focused ? T.Accent : T.Border, r, Ui.Px(6), Box.Focused ? 1.5f : 1f);
            if (HasIcon) Theme.Icon(g, Icon, new RectangleF(Ui.Px(9), (Height - Ui.Px(16)) / 2f, Ui.Px(16), Ui.Px(16)), T.TextDim);
            if (ShowClear) Theme.Icon(g, Ico.Close, new RectangleF(Width - Ui.Px(23), (Height - Ui.Px(14)) / 2f, Ui.Px(14), Ui.Px(14)), T.TextDim);
        }
    }

    /// <summary>
    /// The subject tabs: a pinned Home pill, then rounded subject pills (colour dot + file count).
    /// With many subjects: scroll arrows and a "show all" list on the right.
    /// Index 0 is always Home; subjects are 1..n.
    /// </summary>
    class TabStrip : Painted
    {
        public class Item { public string Key, Title; public int Count; public Color Color; public bool IsHome; }
        public readonly List<Item> Items = new List<Item>();
        public event EventHandler SelectedChanged;
        public event Action<int, Point> ItemContext;
        int selected = -1, hover = -1, hoverBtn = -1, scroll;
        Rectangle[] rects = new Rectangle[0];
        Rectangle btnLeft, btnRight, btnAll;
        bool overflow;
        int scrollStart, scrollEnd, maxScroll;
        readonly Font titleFont, countFont, logoFont;
        public int LogoWidth { get; private set; }

        public TabStrip()
        {
            titleFont = Theme.Font(9.75f);
            countFont = Theme.Font(8.5f);
            logoFont = Theme.Font(11f, FontStyle.Bold);
            Height = Ui.Px(48);
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value < 0 || value >= Items.Count) value = Items.Count > 0 ? 0 : -1;
                if (value == selected) return;
                selected = value; Relayout(); EnsureVisible(selected); Invalidate();
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
        }

        public void SetItems(List<Item> items, int sel)
        {
            Items.Clear(); Items.AddRange(items);
            selected = Math.Min(sel, Items.Count - 1);
            Relayout(); EnsureVisible(selected); Invalidate();
        }

        int PillWidth(Item it)
        {
            if (it.IsHome) return Ui.Px(12 + 18 + 8) + Ui.Measure(it.Title, titleFont) + Ui.Px(14);
            return Ui.Px(12 + 8 + 8) + Ui.Measure(it.Title, titleFont) + Ui.Px(8) + Ui.Measure(it.Count.ToString(), countFont) + Ui.Px(12);
        }

        void Relayout()
        {
            LogoWidth = Ui.Px(10); // tabs start at the left edge (no app name here)
            rects = new Rectangle[Items.Count];
            int h = Ui.Px(32), y = (Height - h) / 2;
            int x = LogoWidth;
            int start = 0;
            if (Items.Count > 0 && Items[0].IsHome)
            {
                rects[0] = new Rectangle(x, y, PillWidth(Items[0]), h);
                x = rects[0].Right + Ui.Px(14); // room for a thin divider
                start = 1;
            }
            scrollStart = x;
            int total = 0;
            for (int i = start; i < Items.Count; i++) total += PillWidth(Items[i]) + Ui.Px(4);
            int bw = Ui.Px(28), bgap = Ui.Px(2);
            overflow = scrollStart + total > Width - Ui.Px(6);
            scrollEnd = overflow ? Width - (3 * bw + 2 * bgap + Ui.Px(10)) : Width;
            maxScroll = overflow ? Math.Max(0, total - (scrollEnd - scrollStart) + Ui.Px(8)) : 0;
            if (scroll > maxScroll) scroll = maxScroll;
            if (scroll < 0) scroll = 0;
            x = scrollStart - scroll;
            for (int i = start; i < Items.Count; i++)
            {
                int w = PillWidth(Items[i]);
                rects[i] = new Rectangle(x, y, w, h);
                x += w + Ui.Px(4);
            }
            int bx = Width - Ui.Px(4) - bw;
            btnAll = new Rectangle(bx, y, bw, h);
            btnRight = new Rectangle(bx - bgap - bw, y, bw, h);
            btnLeft = new Rectangle(bx - 2 * (bgap + bw), y, bw, h);
        }

        void EnsureVisible(int i)
        {
            if (i < 0 || i >= rects.Length || (Items.Count > 0 && Items[i].IsHome) || !overflow) return;
            var r = rects[i];
            if (r.Right > scrollEnd - Ui.Px(4)) { scroll += r.Right - (scrollEnd - Ui.Px(4)); Relayout(); }
            else if (r.Left < scrollStart) { scroll -= scrollStart - r.Left; Relayout(); }
        }

        void ScrollBy(int d) { scroll += d; Relayout(); Invalidate(); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); EnsureVisible(selected); }

        // -1 none, -10 left arrow, -11 right arrow, -12 show all
        int HitTest(Point p)
        {
            if (overflow)
            {
                if (btnLeft.Contains(p)) return -10;
                if (btnRight.Contains(p)) return -11;
                if (btnAll.Contains(p)) return -12;
                if (p.X >= scrollEnd) return -1;
            }
            for (int i = 0; i < rects.Length; i++)
            {
                if (!rects[i].Contains(p)) continue;
                if (!Items[i].IsHome && p.X < scrollStart) continue; // scrolled under the Home pill
                return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(Ui.M(this, e.Location));
            int it = h >= 0 ? h : -1, bt = h <= -10 ? h : -1;
            if (it != hover || bt != hoverBtn)
            {
                hover = it; hoverBtn = bt; Invalidate();
                string tip = null;
                if (it >= 0) tip = Items[it].IsHome ? L.T("Home: all your folders and recent files") + " (Alt+Home)" : Items[it].Title + " \u2013 " + L.N("file", Items[it].Count);
                else if (bt == -12) tip = L.T("Show all subjects");
                else if (bt == -10) tip = L.T("Scroll left");
                else if (bt == -11) tip = L.T("Scroll right");
                Ui.SetTip(this, tip);
            }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; hoverBtn = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int h = HitTest(Ui.M(this, e.Location));
            if (h == -10) { ScrollBy(-Ui.Px(220)); return; }
            if (h == -11) { ScrollBy(Ui.Px(220)); return; }
            if (h == -12) { ShowAll(); return; }
            if (h < 0) return;
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right) SelectedIndex = h;
            if (e.Button == MouseButtons.Right && ItemContext != null && !Items[h].IsHome) ItemContext(h, e.Location);
        }

        void ShowAll()
        {
            var m = Menus.New();
            for (int i = 0; i < Items.Count; i++)
            {
                int idx = i; var it = Items[i];
                Bitmap dot = new Bitmap(Ui.Px(14), Ui.Px(14));
                using (var g = Graphics.FromImage(dot))
                {
                    Ui.Smooth(g);
                    if (it.IsHome) Theme.Icon(g, Ico.Home, new RectangleF(0, 0, dot.Width, dot.Height), Theme.Current.Text, 2f);
                    else using (var b = new SolidBrush(it.Color)) g.FillEllipse(b, Ui.Px(2), Ui.Px(2), dot.Width - Ui.Px(4), dot.Height - Ui.Px(4));
                }
                var mi = new ToolStripMenuItem(it.IsHome ? it.Title : it.Title + "   (" + it.Count + ")", dot, (o, e) => SelectedIndex = idx) { Checked = false };
                if (i == selected) mi.Font = new Font(mi.Font, FontStyle.Bold);
                m.Items.Add(mi);
                if (it.IsHome && Items.Count > 1) m.Items.Add(new ToolStripSeparator());
            }
            Menus.Style(m);
            Menus.Under(m, this, new Rectangle(Ui.Fx(btnAll.X, btnAll.Width, Width), btnAll.Y, btnAll.Width, btnAll.Height), true);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (overflow) ScrollBy(-e.Delta / 2);
        }

        public static void Logo(Graphics g, RectangleF r)
        {
            // three books on a shelf
            float w = r.Width, h = r.Height, x = r.X, y = r.Y;
            Theme.FillRound(g, Color.FromArgb(59, 130, 246), new RectangleF(x + w * .08f, y + h * .20f, w * .26f, h * .66f), w * .06f);
            Theme.FillRound(g, Color.FromArgb(245, 158, 11), new RectangleF(x + w * .37f, y + h * .10f, w * .26f, h * .76f), w * .06f);
            var st = g.Save();
            g.TranslateTransform(x + w * .80f, y + h * .52f); g.RotateTransform(14);
            Theme.FillRound(g, Color.FromArgb(239, 68, 68), new RectangleF(-w * .13f, -h * .34f, w * .26f, h * .66f), w * .06f);
            g.Restore(st);
            Theme.FillRound(g, Theme.Current.Dark ? Color.FromArgb(150, 150, 160) : Color.FromArgb(75, 85, 99), new RectangleF(x, y + h * .86f, w, h * .1f), h * .05f);
        }

        void DrawPill(Graphics g, int i)
        {
            var T = Theme.Current;
            var r = rects[i]; var it = Items[i];
            bool sel = i == selected;
            if (sel)
            {
                Theme.FillRound(g, T.Shadow, new RectangleF(r.X, r.Y + 1.5f, r.Width, r.Height), Ui.Px(8));
                Theme.FillRound(g, T.Surface, r, Ui.Px(8));
            }
            else if (i == hover) Theme.FillRound(g, T.Hover, r, Ui.Px(8));
            Color fg = sel ? T.Text : Theme.Mix(T.Text, T.TextDim, 0.35f);
            if (it.IsHome)
            {
                Theme.Icon(g, Ico.Home, new RectangleF(r.X + Ui.Px(11), r.Y + (r.Height - Ui.Px(18)) / 2f, Ui.Px(18), Ui.Px(18)), sel ? T.Accent : fg);
                Ui.Text(g, it.Title, titleFont, new Rectangle(r.X + Ui.Px(36), r.Y, r.Width - Ui.Px(36), r.Height), fg);
                return;
            }
            int dot = Ui.Px(8);
            using (var b = new SolidBrush(it.Color)) g.FillEllipse(b, r.X + Ui.Px(12), r.Y + (r.Height - dot) / 2f, dot, dot);
            int tx = r.X + Ui.Px(28);
            int tw = Ui.Measure(it.Title, titleFont);
            Ui.Text(g, it.Title, titleFont, new Rectangle(tx, r.Y, tw + Ui.Px(4), r.Height), fg);
            Ui.Text(g, it.Count.ToString(), countFont, new Rectangle(tx + tw + Ui.Px(8), r.Y, Ui.Px(40), r.Height), T.TextDim);
        }

        void DrawButton(Graphics g, Rectangle r, Ico ico, bool enabled, int id)
        {
            var T = Theme.Current;
            if (enabled && hoverBtn == id) Theme.FillRound(g, T.Hover, r, Ui.Px(7));
            float s = Ui.Px(16);
            Theme.Icon(g, ico, new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s), enabled ? T.Text : Theme.Mix(T.TextDim, T.Bg, 0.5f), 2f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);

            // scrolling subject pills, drawn into their own clip
            var st = g.Save();
            g.SetClip(new Rectangle(scrollStart, 0, Math.Max(0, scrollEnd - scrollStart), Height));
            for (int i = 0; i < rects.Length; i++)
            {
                if (Items[i].IsHome) continue;
                if (rects[i].Right < scrollStart || rects[i].Left > scrollEnd) continue;
                DrawPill(g, i);
            }
            g.Restore(st);

            // solid covers so no text can bleed under the Home pill or the buttons
            using (var bg = new SolidBrush(T.Bg))
            {
                g.FillRectangle(bg, 0, 0, scrollStart, Height);
                if (overflow) g.FillRectangle(bg, scrollEnd, 0, Width - scrollEnd, Height);
            }
            if (Items.Count > 0 && Items[0].IsHome)
            {
                DrawPill(g, 0);
                using (var p = new Pen(T.Border)) g.DrawLine(p, scrollStart - Ui.Px(7), Ui.Px(16), scrollStart - Ui.Px(7), Height - Ui.Px(16));
            }
            if (overflow)
            {
                // soft fade at both scroll edges
                int fw = Ui.Px(24);
                if (scroll > 0)
                    using (var lg = new LinearGradientBrush(new Rectangle(scrollStart - 1, 0, fw + 1, Height), T.Bg, Color.FromArgb(0, T.Bg), 0f))
                        g.FillRectangle(lg, scrollStart, 0, fw, Height);
                if (scroll < maxScroll)
                    using (var lg = new LinearGradientBrush(new Rectangle(scrollEnd - fw, 0, fw + 1, Height), Color.FromArgb(0, T.Bg), T.Bg, 0f))
                        g.FillRectangle(lg, scrollEnd - fw, 0, fw, Height);
                using (var p = new Pen(T.Border)) g.DrawLine(p, btnLeft.X - Ui.Px(5), Ui.Px(16), btnLeft.X - Ui.Px(5), Height - Ui.Px(16));
                DrawButton(g, btnLeft, Ico.ChevronLeft, scroll > 0, -10);
                DrawButton(g, btnRight, Ico.ChevronRight, scroll < maxScroll, -11);
                DrawButton(g, btnAll, Ico.ChevronDown, true, -12);
            }
            if (Items.Count <= 1)
                Ui.Text(g, L.T("Your subjects will appear here"), titleFont, new Rectangle(scrollStart + Ui.Px(6), 0, Width, Height), T.TextDim);
        }
    }

    class FileNode
    {
        public string Name, Path;
        public bool IsFolder, IsOutline;
        public int Page = -1;
        public List<FileNode> Children = new List<FileNode>();
    }

    /// <summary>Modern file list with collapsible folders.</summary>
    class FileList : ScrollableControl
    {
        class Row { public FileNode Node; public int Depth; }
        List<FileNode> roots = new List<FileNode>();
        HashSet<string> expanded = new HashSet<string>();
        readonly List<Row> rows = new List<Row>();
        int sel = -1, hover = -1;
        string empty = "";
        readonly Font font, folderFont;
        public string OpenPath; // file shown in the viewer (gets a marker)

        public event Action<string, bool> FileActivated; // path, viaKeyboard
        public event Action<FileNode, Point> NodeContext;
        public event Action<FileNode> OutlineActivated;
        public event Action<Point> EmptyContext;
        public event Action<string[], FileNode> FilesDropped; // files, target folder (null = subject root)
        public bool AcceptDrops;
        public string DropHint = "";
        bool dragActive; int dropRow = -1;
        public Func<string, bool> Starred;
        public Func<string, float> Progress; // reading progress 0..1 for a file, or < 0
        readonly Font smallFont = Theme.Font(8.5f);

        int RowH { get { return Ui.Px(30); } }

        public FileList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            AutoScroll = true;
            font = Theme.Font(9.5f);
            folderFont = Theme.Font(9.5f, FontStyle.Bold);
            TabStop = true;
        }

        public string SelectedPath { get { return sel >= 0 && sel < rows.Count ? rows[sel].Node.Path : null; } }
        public FileNode SelectedNode { get { return sel >= 0 && sel < rows.Count ? rows[sel].Node : null; } }

        public void SetData(List<FileNode> nodes, HashSet<string> exp, string selectPath, string emptyText)
        {
            roots = nodes ?? new List<FileNode>(); expanded = exp ?? new HashSet<string>(); empty = emptyText ?? "";
            Rebuild();
            sel = -1;
            if (selectPath != null) Select(selectPath, true);
            Invalidate();
        }

        public IEnumerable<FileNode> AllFiles()
        {
            var st = new Stack<FileNode>(roots.AsEnumerable().Reverse());
            while (st.Count > 0)
            {
                var n = st.Pop();
                if (!n.IsFolder) yield return n;
                for (int i = n.Children.Count - 1; i >= 0; i--) st.Push(n.Children[i]);
            }
        }

        public FileNode FirstFile() { return AllFiles().FirstOrDefault(); }

        void Rebuild()
        {
            string keep = SelectedPath;
            rows.Clear();
            Action<List<FileNode>, int> add = null;
            add = (list, depth) =>
            {
                foreach (var n in list)
                {
                    rows.Add(new Row { Node = n, Depth = depth });
                    if (n.IsFolder && expanded.Contains(n.Path)) add(n.Children, depth + 1);
                }
            };
            add(roots, 0);
            AutoScrollMinSize = new Size(0, rows.Count * RowH + Ui.Px(12));
            if (keep != null) sel = rows.FindIndex(r => r.Node.Path == keep);
        }

        /// <summary>Selects a path, expanding its folders so it is visible.</summary>
        public bool Select(string path, bool scroll)
        {
            var chain = new List<FileNode>();
            Func<List<FileNode>, bool> find = null;
            find = list =>
            {
                foreach (var n in list)
                {
                    if (string.Equals(n.Path, path, StringComparison.OrdinalIgnoreCase)) { chain.Add(n); return true; }
                    if (n.IsFolder && find(n.Children)) { chain.Add(n); return true; }
                }
                return false;
            };
            if (!find(roots)) return false;
            bool changed = false;
            foreach (var n in chain) if (n.IsFolder && expanded.Add(n.Path)) changed = true;
            if (changed) Rebuild();
            sel = rows.FindIndex(r => string.Equals(r.Node.Path, path, StringComparison.OrdinalIgnoreCase));
            if (scroll) EnsureVisible(sel);
            Invalidate();
            return true;
        }

        void EnsureVisible(int i)
        {
            if (i < 0) return;
            int top = -AutoScrollPosition.Y, y = Ui.Px(6) + i * RowH;
            if (y < top) AutoScrollPosition = new Point(0, y);
            else if (y + RowH > top + ClientSize.Height) AutoScrollPosition = new Point(0, y + RowH - ClientSize.Height + Ui.Px(6));
        }

        int RowAt(Point p)
        {
            int y = p.Y - AutoScrollPosition.Y - Ui.Px(6);
            if (y < 0) return -1;
            int i = y / RowH;
            return i < rows.Count ? i : -1;
        }

        void Toggle(FileNode n)
        {
            if (!expanded.Remove(n.Path)) expanded.Add(n.Path);
            Rebuild(); Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = RowAt(e.Location);
            if (h != hover)
            {
                hover = h; Invalidate();
                Ui.SetTip(this, h < 0 ? null : rows[h].Node.IsOutline ? rows[h].Node.Name : !rows[h].Node.IsFolder ? System.IO.Path.GetFileName(rows[h].Node.Path) : null);
            }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int i = RowAt(e.Location);
            if (i < 0) { if (e.Button == MouseButtons.Right && EmptyContext != null) EmptyContext(e.Location); return; }
            sel = i; Invalidate();
            var n = rows[i].Node;
            if (e.Button == MouseButtons.Right) { if (NodeContext != null) NodeContext(n, e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (n.IsOutline)
            {
                int cx = Ui.Px(8) + Ui.Px(8) + rows[i].Depth * Ui.Px(16) + Ui.Px(16);
                if (n.Children.Count > 0 && Ui.Mx(this, e.X) < cx) Toggle(n);
                else if (OutlineActivated != null) OutlineActivated(n);
                return;
            }
            if (n.IsFolder) Toggle(n);
            else if (FileActivated != null) FileActivated(n.Path, false);
        }

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode) { case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right: case Keys.Enter: case Keys.Home: case Keys.End: return true; }
            return base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (rows.Count == 0) return;
            int old = sel;
            var n = SelectedNode;
            switch (e.KeyCode)
            {
                case Keys.Down: sel = Math.Min(rows.Count - 1, sel + 1); break;
                case Keys.Up: sel = Math.Max(0, sel - 1); break;
                case Keys.Home: sel = 0; break;
                case Keys.End: sel = rows.Count - 1; break;
                case Keys.Right: if (n != null && n.Children.Count > 0 && !expanded.Contains(n.Path)) Toggle(n); break;
                case Keys.Left:
                    if (n != null && n.Children.Count > 0 && expanded.Contains(n.Path)) Toggle(n);
                    else if (sel > 0) { int d = rows[sel].Depth; for (int i = sel - 1; i >= 0; i--) if (rows[i].Depth < d) { sel = i; break; } }
                    break;
                case Keys.Enter:
                    if (n != null) { if (n.IsOutline) { if (OutlineActivated != null) OutlineActivated(n); } else if (n.IsFolder) Toggle(n); else if (FileActivated != null) FileActivated(n.Path, false); }
                    break;
                default: return;
            }
            e.Handled = true;
            EnsureVisible(sel); Invalidate();
            if (sel != old && sel >= 0 && !rows[sel].Node.IsFolder && !rows[sel].Node.IsOutline && FileActivated != null) FileActivated(rows[sel].Node.Path, true);
        }

        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }

        // ---- drag files in to add them ----
        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (!AcceptDrops || !e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.None; return; }
            e.Effect = DragDropEffects.Copy; dragActive = true; Invalidate();
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            if (!dragActive) return;
            e.Effect = DragDropEffects.Copy;
            int r = RowAt(PointToClient(new Point(e.X, e.Y)));
            if (r >= 0 && !rows[r].Node.IsFolder) r = -1;
            if (r != dropRow) { dropRow = r; Invalidate(); }
        }

        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); dragActive = false; dropRow = -1; Invalidate(); }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            var target = dropRow >= 0 ? rows[dropRow].Node : null;
            dragActive = false; dropRow = -1; Invalidate();
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && FilesDropped != null) FilesDropped(files, target);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var he = e as HandledMouseEventArgs; if (he != null) he.Handled = true;
            int y = -AutoScrollPosition.Y - e.Delta / 120 * RowH * 3;
            AutoScrollPosition = new Point(0, Math.Max(0, y));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(BackColor);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            if (dragActive)
            {
                var dr = new RectangleF(Ui.Px(4), Ui.Px(2), ClientSize.Width - Ui.Px(8), ClientSize.Height - Ui.Px(4));
                Theme.FillRound(g, Color.FromArgb(T.Dark ? 40 : 28, T.Accent), dr, Ui.Px(10));
                using (var pth = Theme.Round(dr, Ui.Px(10))) using (var pen = new Pen(T.Accent, 1.6f) { DashPattern = new[] { 4f, 3f } }) g.DrawPath(pen, pth);
                Ui.Text(g, dropRow >= 0 ? L.F("Drop into \u201C{0}\u201D", rows[dropRow].Node.Name) : DropHint, font,
                    new Rectangle(Ui.Px(10), ClientSize.Height - Ui.Px(40), ClientSize.Width - Ui.Px(20), Ui.Px(30)), T.Accent, TextFormatFlags.HorizontalCenter);
            }
            if (rows.Count == 0)
            {
                Ui.Block(g, empty, font, new Rectangle(Ui.Px(16), Ui.Px(16), Width - Ui.Px(32), Ui.Px(80)), T.TextDim,
                    TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            int top = -AutoScrollPosition.Y, rh = RowH;
            int first = Math.Max(0, (top - Ui.Px(6)) / rh), last = Math.Min(rows.Count - 1, (top + ClientSize.Height) / rh + 1);
            int pad = Ui.Px(8), indent = Ui.Px(16);
            for (int i = first; i <= last; i++)
            {
                var row = rows[i]; var n = row.Node;
                var r = new Rectangle(pad, Ui.Px(6) + i * rh - top, ClientSize.Width - 2 * pad, rh - Ui.Px(2));
                bool isOpen = !n.IsFolder && OpenPath != null && string.Equals(OpenPath, n.Path, StringComparison.OrdinalIgnoreCase);
                if (dragActive && i == dropRow) { Theme.FillRound(g, T.Accent, r, Ui.Px(6)); Ui.Text(g, n.Name, folderFont, new Rectangle(r.X + Ui.Px(46) + row.Depth * indent, r.Y, r.Width - Ui.Px(50), r.Height), T.AccentText); continue; }
                if (i == sel || isOpen) Theme.FillRound(g, T.Selected, r, Ui.Px(6));
                else if (i == hover) Theme.FillRound(g, T.Hover, r, Ui.Px(6));
                if (isOpen) Theme.FillRound(g, T.Accent, new RectangleF(r.X + Ui.Px(1), r.Y + Ui.Px(8), Ui.Px(3), r.Height - Ui.Px(16)), Ui.Px(1.5f));
                int x = r.X + Ui.Px(8) + row.Depth * indent;
                if (n.IsOutline)
                {
                    if (n.Children.Count > 0)
                        Theme.Icon(g, expanded.Contains(n.Path) ? Ico.ChevronDown : Ico.ChevronRight, new RectangleF(x - Ui.Px(2), r.Y + (r.Height - Ui.Px(14)) / 2f, Ui.Px(14), Ui.Px(14)), T.TextDim, 2f);
                    string pg = n.Page >= 0 ? (n.Page + 1).ToString() : "";
                    int pw = Ui.Measure(pg, smallFont) + Ui.Px(6);
                    Ui.Text(g, n.Name, row.Depth == 0 ? folderFont : font, new Rectangle(x + Ui.Px(16), r.Y, r.Right - x - Ui.Px(22) - pw, r.Height), T.Text);
                    Ui.Text(g, pg, smallFont, new Rectangle(r.Right - pw - Ui.Px(4), r.Y, pw, r.Height), T.TextDim, TextFormatFlags.Right);
                    continue;
                }
                if (n.IsFolder)
                {
                    Theme.Icon(g, expanded.Contains(n.Path) ? Ico.ChevronDown : Ico.ChevronRight, new RectangleF(x - Ui.Px(2), r.Y + (r.Height - Ui.Px(14)) / 2f, Ui.Px(14), Ui.Px(14)), T.TextDim, 2f);
                    Theme.Icon(g, Ico.Folder, new RectangleF(x + Ui.Px(14), r.Y + (r.Height - Ui.Px(18)) / 2f, Ui.Px(18), Ui.Px(18)), T.TextDim);
                    Ui.Text(g, n.Name, folderFont, new Rectangle(x + Ui.Px(38), r.Y, r.Right - x - Ui.Px(42), r.Height), T.Text);
                }
                else
                {
                    Theme.FileBadge(g, n.Path, new RectangleF(x, r.Y + (r.Height - Ui.Px(16)) / 2f, Ui.Px(24), Ui.Px(16)));
                    float prog = Progress != null ? Progress(n.Path) : -1;
                    int barW = prog >= 0 ? Ui.Px(30) : 0;
                    int right = r.Right - Ui.Px(4) - (barW > 0 ? barW + Ui.Px(8) : 0);
                    if (Starred != null && Starred(n.Path)) { right -= Ui.Px(18); Theme.FillStar(g, new RectangleF(right + Ui.Px(2), r.Y + (r.Height - Ui.Px(14)) / 2f, Ui.Px(14), Ui.Px(14))); }
                    Ui.Text(g, n.Name, font, new Rectangle(x + Ui.Px(32), r.Y, right - x - Ui.Px(32), r.Height), isOpen ? T.Accent : T.Text);
                    if (barW > 0)
                    {
                        // reading progress
                        var bar = new RectangleF(r.Right - barW - Ui.Px(8), r.Y + r.Height / 2f - Ui.Px(2), barW, Ui.Px(4));
                        Theme.FillRound(g, T.Dark ? T.Pressed : T.Border, bar, Ui.Px(2));
                        Theme.FillRound(g, prog >= 0.999f ? Color.FromArgb(16, 185, 129) : T.Accent, new RectangleF(bar.X, bar.Y, Math.Max(Ui.Px(4), bar.Width * prog), bar.Height), Ui.Px(2));
                    }
                }
            }
        }
    }

    /// <summary>Little rounded message bubble at the bottom of the reader.</summary>
    class Toast : Painted
    {
        string text = "";
        readonly Timer timer = new Timer();
        readonly Font font;

        public Toast()
        {
            font = Theme.Font(9.5f);
            Visible = false;
            timer.Tick += (o, e) => { timer.Stop(); Visible = false; };
        }

        public void Show(string t, int ms)
        {
            timer.Stop();
            if (string.IsNullOrEmpty(t)) { Visible = false; return; }
            text = t;
            int w = Ui.Measure(t, font) + Ui.Px(40);
            Size = new Size(w, Ui.Px(36));
            using (var p = Theme.Round(new RectangleF(0, 0, Width, Height), Ui.Px(18))) Region = new Region(p);
            Reposition();
            Visible = true; BringToFront(); Invalidate();
            if (ms > 0) { timer.Interval = ms; timer.Start(); }
        }

        public void Reposition()
        {
            if (Parent == null) return;
            Location = new Point((Parent.ClientSize.Width - Width) / 2, Parent.ClientSize.Height - Height - Ui.Px(22));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current;
            e.Graphics.Clear(T.Dark ? Color.FromArgb(58, 58, 66) : Color.FromArgb(32, 35, 40));
            Ui.Mirror(e.Graphics, this);
            Ui.Smooth(e.Graphics);
            using (var b = new SolidBrush(T.Accent)) e.Graphics.FillEllipse(b, Ui.Px(14), (Height - Ui.Px(8)) / 2f, Ui.Px(8), Ui.Px(8));
            Ui.Text(e.Graphics, text, font, new Rectangle(Ui.Px(28), 0, Width - Ui.Px(32), Height), Color.White);
        }
    }
}
