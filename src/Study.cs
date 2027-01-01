using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>Counts reading time per day. Kept only in the settings file on this computer.</summary>
    class StudyLog
    {
        readonly Settings s;
        DateTime last = DateTime.MinValue;
        public DateTime LastInput = DateTime.Now;
        public static readonly TimeSpan Idle = TimeSpan.FromMinutes(3);

        public StudyLog(Settings s) { this.s = s; }

        static string Key(DateTime d) { return "study." + d.ToString("yyyyMMdd", CultureInfo.InvariantCulture); }

        public int Seconds(DateTime d) { return s.GetInt(Key(d), 0); }

        /// <summary>Call every few seconds. Time counts while a document is open in the active window and the user did something lately.</summary>
        public void Tick(bool reading, DateTime now)
        {
            double gap = (now - last).TotalSeconds;
            last = now;
            if (!reading || gap <= 0 || gap > 60 || now - LastInput > Idle) return;
            s[Key(now)] = (Seconds(now) + (int)Math.Round(gap)).ToString();
        }

        /// <summary>Days in a row with at least one minute; today may still be empty.</summary>
        public int Streak(DateTime today)
        {
            int n = 0;
            var d = today.Date;
            if (Seconds(d) < 60) d = d.AddDays(-1);
            while (Seconds(d) >= 60) { n++; d = d.AddDays(-1); }
            return n;
        }

        public static string Span(int seconds)
        {
            int m = seconds / 60;
            return m < 60 ? L.F("{0} min", m) : L.F("{0} h {1} min", m / 60, m % 60);
        }
    }

    /// <summary>Small pictures of every page, two per row. Only the visible ones are drawn and kept.</summary>
    class PageStrip : ScrollableControl
    {
        PdfDocument doc; string key;
        int current = -1, hover = -1, gen;
        string empty = "";
        readonly Dictionary<int, Bitmap> cache = new Dictionary<int, Bitmap>();
        readonly HashSet<int> pending = new HashSet<int>();
        readonly Font font = Theme.Font(8.5f);
        volatile int from, to;
        public int Tone;
        public HashSet<int> Marked = new HashSet<int>(); // pages with notes
        public event Action<int> PageChosen;

        public PageStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoScroll = true;
        }

        int CellW { get { return Math.Max(Ui.Px(60), (Width - SystemInformation.VerticalScrollBarWidth - Ui.Px(12)) / 2); } } // always leaves room for the scroll bar
        int CellH { get { return CellW * 4 / 3 + Ui.Px(18); } }
        // Mono does not take the scroll bar out of ClientSize; in right-to-left layouts the first column would sit under it
        int Shift { get { return L.Rtl && VerticalScroll.Visible && ClientSize.Width == Width ? SystemInformation.VerticalScrollBarWidth : 0; } }
        int Count { get { return doc == null ? 0 : doc.PageCount; } }

        public void Set(PdfDocument d, string path, int page, int tone, IEnumerable<int> marked, string emptyText)
        {
            empty = emptyText;
            Marked = new HashSet<int>(marked);
            if (d != doc || path != key || tone != Tone)
            {
                Clear(); bool other = d != doc; doc = d; key = path; Tone = tone; current = -1;
                if (other) AutoScrollPosition = Point.Empty;
            }
            Relayout();
            SetCurrent(page, true);
            Invalidate();
        }

        /// <summary>Forget the document (it is about to be closed) and free the pictures.</summary>
        public void Clear()
        {
            gen++; doc = null; key = null;
            foreach (var b in cache.Values) b.Dispose();
            cache.Clear(); pending.Clear();
        }

        void Relayout()
        {
            int h = Count == 0 ? 0 : (Count + 1) / 2 * CellH + Ui.Px(12);
            if (AutoScrollMinSize.Height != h) AutoScrollMinSize = new Size(0, h);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (ClientSize.Width > Ui.Px(40)) Relayout(); }

        public void SetCurrent(int page, bool scroll)
        {
            if (page == current) return;
            current = page;
            if (scroll && page >= 0 && Count > 0)
            {
                int top = -AutoScrollPosition.Y, y = Ui.Px(6) + page / 2 * CellH;
                if (y < top || y + CellH > top + ClientSize.Height) AutoScrollPosition = new Point(0, Math.Max(0, y - (ClientSize.Height - CellH) / 2));
            }
            Invalidate();
        }

        Rectangle Cell(int i) { return new Rectangle(Shift + Ui.Px(6) + i % 2 * CellW, Ui.Px(6) + i / 2 * CellH + AutoScrollPosition.Y, CellW, CellH); }

        int At(Point client)
        {
            var p = Ui.M(this, client);
            int row = (p.Y - AutoScrollPosition.Y - Ui.Px(6)) / CellH, col = (p.X - Shift - Ui.Px(6)) / CellW;
            int i = row * 2 + col;
            return p.Y - AutoScrollPosition.Y < Ui.Px(6) || p.X < Shift + Ui.Px(6) || col > 1 || i < 0 || i >= Count ? -1 : i;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = At(e.Location);
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = At(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left && PageChosen != null) PageChosen(i);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var he = e as HandledMouseEventArgs; if (he != null) he.Handled = true;
            AutoScrollPosition = new Point(0, Math.Max(0, -AutoScrollPosition.Y - e.Delta * Ui.Px(90) / 120));
            Invalidate();
        }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(BackColor);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            if (Count == 0)
            {
                Ui.Block(g, empty, font, new Rectangle(Ui.Px(16), Ui.Px(16), Width - Ui.Px(32), Ui.Px(80)), T.TextDim, TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            int top = -AutoScrollPosition.Y;
            int first = Math.Max(0, (top - Ui.Px(6)) / CellH * 2), last = Math.Min(Count - 1, ((top + ClientSize.Height) / CellH + 1) * 2 - 1);
            from = first; to = last;
            for (int i = last; i >= first; i--) Want(i); // the queue takes the newest first, so the top pages appear first
            for (int i = first; i <= last; i++)
            {
                var c = Cell(i);
                var box = new Rectangle(c.X + Ui.Px(3), c.Y + Ui.Px(3), c.Width - Ui.Px(6), c.Height - Ui.Px(6));
                if (i == current) Theme.FillRound(g, T.Selected, box, Ui.Px(8));
                else if (i == hover) Theme.FillRound(g, T.Hover, box, Ui.Px(8));
                var area = new Rectangle(box.X + Ui.Px(7), box.Y + Ui.Px(7), box.Width - Ui.Px(14), box.Height - Ui.Px(26));
                var sz = doc.PageSizes[i];
                float k = Math.Min(area.Width / sz.Width, area.Height / sz.Height);
                var r = new RectangleF(area.X + (area.Width - sz.Width * k) / 2, area.Y + (area.Height - sz.Height * k) / 2, sz.Width * k, sz.Height * k);
                using (var sh = new SolidBrush(T.Shadow)) g.FillRectangle(sh, r.X + 1, r.Y + 1, r.Width, r.Height);
                Bitmap b;
                if (cache.TryGetValue(i, out b)) Ui.Picture(g, b, r);
                else using (var br = new SolidBrush(PdfDocument.Paper(Tone))) g.FillRectangle(br, r);
                if (i == current) using (var p = new Pen(T.Accent, Ui.Px(2))) g.DrawRectangle(p, r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2);
                if (Marked.Contains(i)) using (var br = new SolidBrush(Color.FromArgb(245, 180, 0))) g.FillEllipse(br, r.Right - Ui.Px(6), r.Y - Ui.Px(3), Ui.Px(9), Ui.Px(9));
                Ui.Text(g, (i + 1).ToString(), font, new Rectangle(box.X, box.Bottom - Ui.Px(19), box.Width, Ui.Px(18)), i == current ? T.Accent : T.TextDim, TextFormatFlags.HorizontalCenter);
            }
            foreach (var i in cache.Keys.Where(i => i < first - 12 || i > last + 12).ToList()) { cache[i].Dispose(); cache.Remove(i); }
        }

        void Want(int i)
        {
            if (cache.ContainsKey(i) || pending.Contains(i)) return;
            pending.Add(i);
            int g = gen, tone = Tone; var d = doc; var sz = d.PageSizes[i];
            float k = Math.Min((CellW - Ui.Px(20)) / sz.Width, (CellH - Ui.Px(32)) / sz.Height);
            int w = Math.Max(1, (int)(sz.Width * k)), h = Math.Max(1, (int)(sz.Height * k));
            RenderQueue.Add(() => g == gen && i >= from - 2 && i <= to + 2, () => d.Render(i, w, h, tone), (bmp, tried) =>
            {
                if (IsDisposed || !IsHandleCreated) { if (bmp != null) bmp.Dispose(); return; }
                BeginInvoke((Action)(() =>
                {
                    if (g != gen) { if (bmp != null) bmp.Dispose(); return; }
                    if (bmp == null) { if (!tried) { pending.Remove(i); if (i >= from && i <= to) Invalidate(); } return; }
                    pending.Remove(i);
                    cache[i] = bmp; Invalidate();
                }));
            });
        }

        protected override void Dispose(bool disposing) { if (disposing) Clear(); base.Dispose(disposing); }
    }

    /// <summary>Ctrl+K: type part of a name and open the file, whatever subject it is in.</summary>
    class QuickOpen : Form
    {
        readonly TextField box;
        readonly FileList list;
        readonly List<FileNode> all;
        public string Chosen;

        public static string Ask(Form owner, List<FileNode> files, string openFile)
        {
            using (var d = new QuickOpen(files)) return d.ShowDialog(owner) == DialogResult.OK ? d.Chosen : null;
        }

        QuickOpen(List<FileNode> files)
        {
            all = files;
            var T = Theme.Current;
            Text = L.T("Find a file");
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent; BackColor = T.Surface; RightToLeft = L.Dir;
            ClientSize = new Size(Ui.Px(560), Ui.Px(430));
            box = new TextField(L.T("Search all subjects")) { Bounds = new Rectangle(Ui.Px(16), Ui.Px(16), Ui.Px(528), Ui.Px(36)) };
            list = new FileList { Bounds = new Rectangle(Ui.Px(8), Ui.Px(60), Ui.Px(544), Ui.Px(362)), BackColor = T.Surface };
            Controls.Add(box); Controls.Add(list);
            box.ApplyTheme(); Theme.Scrollbars(list);
            box.Box.TextChanged += (o, e) => Fill();
            box.Box.KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Down) { var f = list.FirstFile(); if (f != null) { list.Select(f.Path, true); list.Focus(); } e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter) { var f = list.FirstFile(); if (f != null) Done(f.Path); e.SuppressKeyPress = true; }
            };
            list.FileActivated += (p, kb) => { if (!kb) Done(p); };
            KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            HandleCreated += (o, e) => Theme.TitleBar(this);
            Shown += (o, e) => box.Box.Focus();
            Fill();
        }

        void Done(string p) { Chosen = p; DialogResult = DialogResult.OK; }

        void Fill()
        {
            var words = box.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var hit = all.Where(n => { string t = n.Name.ToLowerInvariant(); return words.All(t.Contains); });
            if (words.Length > 0) hit = hit.OrderBy(n => n.Name.StartsWith(words[0], StringComparison.OrdinalIgnoreCase) ? 0 : 1);
            list.SetData(hit.Take(200).ToList(), null, null, L.T("No file with that name."));
        }
    }
}
