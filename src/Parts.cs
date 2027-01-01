using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Linq;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>Horizontal bar that lays out controls left, right and one filler in the middle.</summary>
    class Bar : Panel
    {
        public readonly List<Control> LeftItems = new List<Control>(), RightItems = new List<Control>();
        public Control Fill;
        public int Gap = 4;
        public bool BottomLine, FillFullHeight;

        public Bar()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        public void AddLeft(params Control[] cs) { foreach (var c in cs) { LeftItems.Add(c); Controls.Add(c); } }
        public void AddRight(params Control[] cs) { foreach (var c in cs) { RightItems.Add(c); Controls.Add(c); } }
        public void SetFill(Control c) { Fill = c; Controls.Add(c); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = Padding.Left;
            foreach (var c in LeftItems)
            {
                if (!c.Visible && c.Parent == this && !(c is Sep)) continue;
                if (!c.Visible) continue;
                c.Location = new Point(Ui.Fx(x, c.Width, Width), (Height - c.Height) / 2);
                x += c.Width + Gap;
            }
            int xr = Width - Padding.Right;
            foreach (var c in RightItems)
            {
                if (!c.Visible) continue;
                xr -= c.Width;
                c.Location = new Point(Ui.Fx(xr, c.Width, Width), (Height - c.Height) / 2);
                xr -= Gap;
            }
            if (Fill != null)
            {
                int w = Math.Max(0, xr - x - Gap);
                if (FillFullHeight) Fill.SetBounds(Ui.Fx(x, w, Width), 0, w, Height);
                else Fill.SetBounds(Ui.Fx(x, w, Width), (Height - Fill.Height) / 2, w, Fill.Height);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (BottomLine) using (var p = new Pen(Theme.Current.Border)) e.Graphics.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    class Sep : Painted
    {
        public Sep() { Size = new Size(Ui.Px(9), Ui.Px(22)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Current.Surface);
            Ui.Mirror(e.Graphics, this);
            using (var p = new Pen(Theme.Current.Border)) e.Graphics.DrawLine(p, Width / 2, 2, Width / 2, Height - 2);
        }
    }

    /// <summary>Plain single-line text (optionally dim), sizes itself.</summary>
    class TextLabel : Painted
    {
        string text = "";
        public bool Dim = true;
        public int MinWidth;
        public TextLabel(float size = 9.5f) { Font = Theme.Font(size); Height = Ui.Px(30); }
        public override string Text
        {
            get { return text; }
            set
            {
                value = value ?? "";
                if (value == text) return;
                text = value;
                Width = Math.Max(MinWidth, Ui.Measure(text, Font) + Ui.Px(6));
                Invalidate();
                if (Parent != null) Parent.PerformLayout();
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Current.Surface);
            Ui.Mirror(e.Graphics, this);
            Ui.Text(e.Graphics, text, Font, ClientRectangle, Dim ? Theme.Current.TextDim : Theme.Current.Text);
        }
    }

    /// <summary>File name + small subtitle in the reader toolbar.</summary>
    class TitleLabel : Painted
    {
        public string Title = "", Sub = "";
        readonly Font tf = Theme.Font(10.5f, FontStyle.Bold), sf = Theme.Font(8.5f);
        public TitleLabel() { Height = Ui.Px(40); }
        public void Set(string t, string s) { Title = t ?? ""; Sub = s ?? ""; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Surface);
            Ui.Mirror(g, this);
            if (Sub.Length == 0) { Ui.Text(g, Title, tf, ClientRectangle, T.Text); return; }
            Ui.Text(g, Title, tf, new Rectangle(0, 0, Width, Height / 2 + Ui.Px(3)), T.Text, TextFormatFlags.Bottom);
            Ui.Text(g, Sub, sf, new Rectangle(0, Height / 2 + Ui.Px(2), Width, Height / 2 - Ui.Px(2)), T.TextDim, TextFormatFlags.Top);
        }
    }

    /// <summary>Two-option switch ("Files | Contents").</summary>
    class Segmented : Painted
    {
        public readonly string[] Options; readonly Ico[] icons;
        public readonly int[] Badge;
        public readonly bool[] Enabled2;
        int sel, hover = -1;
        public event EventHandler Changed;
        readonly Font f = Theme.Font(9.25f), bf = Theme.Font(7.5f, FontStyle.Bold);

        /// <summary>The chosen part shows its name; the others only an icon (name in the tip).</summary>
        public Segmented(string[] options, Ico[] icons)
        {
            Options = options; this.icons = icons; Badge = new int[options.Length];
            Enabled2 = options.Select(o => true).ToArray(); Height = Ui.Px(32); Cursor = Cursors.Hand;
        }

        public int Selected { get { return sel; } set { if (value == sel) return; sel = value; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); } }

        Rectangle Part(int i)
        {
            int small = Math.Min(Ui.Px(46), Width / (Options.Length + 1)), big = Width - small * (Options.Length - 1);
            return new Rectangle(i * small + (i > sel ? big - small : 0), 0, i == sel ? big : small, Height);
        }

        int At(int x) { x = Ui.Mx(this, x); for (int i = 0; i < Options.Length; i++) if (Part(i).Contains(x, 1)) return i; return -1; }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); int i = At(e.X); if (i >= 0 && Enabled2[i]) Selected = i; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = At(e.X);
            if (h != hover) { hover = h; Invalidate(); Ui.SetTip(this, h >= 0 && h != sel ? Options[h] : null); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            Theme.FillRound(g, T.Dark ? T.Surface : T.Pressed, new RectangleF(0, 0, Width, Height), Ui.Px(8));
            for (int i = 0; i < Options.Length; i++)
            {
                var q = Part(i); var r = Rectangle.Inflate(q, -Ui.Px(3), -Ui.Px(3));
                if (i == sel) Theme.FillRound(g, T.Dark ? T.Pressed : T.Surface, r, Ui.Px(6));
                var c = i == sel ? T.Accent : i == hover ? T.Text : T.TextDim;
                int ic = Ui.Px(17);
                if (i != sel)
                {
                    Theme.Icon(g, icons[i], new RectangleF(r.X + (r.Width - ic) / 2f, r.Y + (r.Height - ic) / 2f, ic, ic), c);
                    if (Badge[i] > 0) using (var b = new SolidBrush(T.Accent)) g.FillEllipse(b, r.X + r.Width / 2f + Ui.Px(6), r.Y + Ui.Px(3), Ui.Px(7), Ui.Px(7));
                    continue;
                }
                string t = Options[i] + (Badge[i] > 0 ? "  " + Badge[i] : "");
                int tw = Math.Min(Ui.Measure(t, f) + Ui.Px(8), r.Width - ic - Ui.Px(12)), x = r.X + (r.Width - tw - ic - Ui.Px(4)) / 2;
                Theme.Icon(g, icons[i], new RectangleF(x, r.Y + (r.Height - ic) / 2f, ic, ic), c);
                Ui.Text(g, t, f, new Rectangle(x + ic + Ui.Px(4), r.Y, tw, r.Height), T.Text);
            }
        }
    }

    /// <summary>Subject name and info above the file list.</summary>
    class SideHeader : Painted
    {
        public string Title = "", Sub = "";
        public Color Dot = Color.Gray;
        readonly Font tf = Theme.Font(13f, FontStyle.Bold), sf = Theme.Font(8.75f);
        public SideHeader() { Height = Ui.Px(52); }
        public void Set(string t, string s, Color c) { Title = t; Sub = s; Dot = c; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            using (var b = new SolidBrush(Dot)) g.FillEllipse(b, Ui.Px(2), Ui.Px(12), Ui.Px(10), Ui.Px(10));
            Ui.Text(g, Title, tf, new Rectangle(Ui.Px(20), 0, Width - Ui.Px(20), Ui.Px(34)), T.Text);
            Ui.Text(g, Sub, sf, new Rectangle(Ui.Px(20), Ui.Px(30), Width - Ui.Px(20), Ui.Px(20)), T.TextDim, TextFormatFlags.PathEllipsis);
        }
    }

    /// <summary>Keyboard shortcuts, nicely laid out.</summary>
    class ShortcutsDialog : Form
    {
        static readonly string[,] Items =
        {
            { "Ctrl + O", "Open a file" }, { "Ctrl + N", "New subject" }, { "Ctrl + Shift + N", "New folder in this subject" }, { "Ctrl + F", "Find text in the document" }, { "F3 / Shift + F3", "Next / previous match" },
            { "Ctrl + C", "Copy selected text" }, { "Ctrl + Shift + H", "Highlight selected text" }, { "Ctrl + Shift + M", "Add a sticky note" }, { "Ctrl + T", "Translate online" }, { "Ctrl + K", "Find a file in any subject" }, { "Double / triple click", "Select a word / the whole page" },
            { "Ctrl + G", "Go to page" }, { "Alt + \u2190", "Go back after a jump" },
            { "Ctrl + wheel / pinch", "Zoom around the pointer" }, { "Two fingers \u2194 / Shift + wheel", "Scroll left / right" },
            { "Ctrl + 0  /  Ctrl + 9  /  Ctrl + 1", "Fit width / fit page / 100%" },
            { "Ctrl + Tab", "Next subject" }, { "Ctrl + Shift + Tab", "Previous subject" }, { "Alt + Home", "Home: folders and recent files" },
            { "Ctrl + L", "Filter files" }, { "Ctrl + B", "Show / hide sidebar" }, { "Ctrl + D", "Page colour: white, warm, night" },
            { "Ctrl + P", "Print" }, { "F11", "Focus mode (Esc to leave)" }, { "F5", "Refresh folders" },
            { "Space / Page Down", "Next screen" },
        };

        public ShortcutsDialog()
        {
            Text = L.T("Keyboard shortcuts");
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Current.Surface;
            ClientSize = new Size(Ui.Px(560), Ui.Px(40) + (Items.GetLength(0) + 1) / 2 * Ui.Px(52));
            KeyPreview = true;
            KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F1) Close(); };
            HandleCreated += (o, e) => Theme.TitleBar(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            using (var kf = Theme.Font(9f, FontStyle.Bold)) using (var df = Theme.Font(9.25f))
            {
                int n = Items.GetLength(0), colW = (ClientSize.Width - Ui.Px(48)) / 2;
                for (int i = 0; i < n; i++)
                {
                    int col = i % 2, row = i / 2;
                    int x = Ui.Px(20) + col * (colW + Ui.Px(8)), y = Ui.Px(18) + row * Ui.Px(52);
                    string k = L.T(Items[i, 0]);
                    int kw = Math.Min(colW, Ui.Measure(k, kf) + Ui.Px(16));
                    Theme.FillRound(g, T.Bg, new RectangleF(x, y, kw, Ui.Px(24)), Ui.Px(5));
                    Theme.StrokeRound(g, T.Border, new RectangleF(x, y, kw, Ui.Px(24)), Ui.Px(5));
                    Ui.Text(g, k, kf, new Rectangle(x, y, kw, Ui.Px(24)), T.Text, TextFormatFlags.HorizontalCenter);
                    Ui.Text(g, L.T(Items[i, 1]), df, new Rectangle(x, y + Ui.Px(25), colW, Ui.Px(22)), T.TextDim);
                }
            }
        }
    }

    /// <summary>Prints PDF pages through the normal Windows print dialog.</summary>
    static class Printer
    {
        public static void Print(IWin32Window owner, PdfDocument doc, int currentPage, string name)
        {
            using (var pd = new PrintDocument())
            {
                pd.DocumentName = name;
                pd.PrinterSettings.MinimumPage = 1;
                pd.PrinterSettings.MaximumPage = doc.PageCount;
                pd.PrinterSettings.FromPage = 1;
                pd.PrinterSettings.ToPage = doc.PageCount;
                using (var dlg = new PrintDialog { Document = pd, AllowSomePages = true, AllowCurrentPage = true, UseEXDialog = true })
                {
                    if (dlg.ShowDialog(owner) != DialogResult.OK) return;
                    int from = 0, to = doc.PageCount - 1;
                    if (pd.PrinterSettings.PrintRange == PrintRange.SomePages) { from = Math.Max(0, pd.PrinterSettings.FromPage - 1); to = Math.Min(doc.PageCount - 1, pd.PrinterSettings.ToPage - 1); }
                    else if (pd.PrinterSettings.PrintRange == PrintRange.CurrentPage) { from = to = Math.Max(0, currentPage); }
                    int page = from;
                    pd.QueryPageSettings += (o, e) =>
                    {
                        var sz = doc.PageSizes[page];
                        e.PageSettings.Landscape = sz.Width > sz.Height;
                    };
                    pd.PrintPage += (o, e) =>
                    {
                        var sz = doc.PageSizes[page];
                        var area = e.MarginBounds; // hundredths of an inch
                        float scale = Math.Min(area.Width / (sz.Width / 72f * 100f), area.Height / (sz.Height / 72f * 100f));
                        float w = sz.Width / 72f * 100f * scale, h = sz.Height / 72f * 100f * scale;
                        // render at ~200 dpi, enough for text without huge memory use
                        int pw = (int)(w / 100f * 200), ph = (int)(h / 100f * 200);
                        Bitmap bmp;
                        lock (Pdfium.Lock) bmp = doc.Render(page, pw, ph, 0);
                        if (bmp != null)
                        {
                            using (bmp)
                                e.Graphics.DrawImage(bmp, area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
                        }
                        page++;
                        e.HasMorePages = page <= to;
                    };
                    try { pd.Print(); }
                    catch (Exception ex) { Ui.Msg(owner, ex.Message, L.T("Couldn\u2019t print"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            }
        }
    }
}
