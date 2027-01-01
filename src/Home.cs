using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>Home: continue reading (with page previews) and every folder with its subjects.</summary>
    class HomeView : ScrollableControl
    {
        public class Recent { public string Path, Name, Subject; public Color Color; public int Page, Pages; public bool Office; }
        public class Card { public int Index; public string Title, Files, Last; public Color Color; }
        public class Group { public string Root, Name; public List<Card> Cards = new List<Card>(); }

        public List<Recent> Recents = new List<Recent>();
        public List<Recent> Starred = new List<Recent>();
        public StudyLog Log;
        public event Action FindFile;
        public List<Group> Groups = new List<Group>();
        public int SubjectCount, FileCount;
        public Func<Recent, Bitmap> Thumb; // returns null until the preview is ready

        public event Action<Recent> OpenRecent;
        public event Action<Recent, Point> RecentContext;
        public event Action<int> OpenSubject;
        public event Action<int, Point> SubjectContext;
        public event Action<string, Point> RootContext;
        public event Action AddFolder, ShowAllRecent;

        class Hit { public Rectangle R; public Action Click; public Action<Point> Context; public object Key; }
        readonly List<Hit> hits = new List<Hit>();
        object hoverKey;
        readonly Font hello, sub, head, cardTitle, small, tiny;
        int contentHeight;

        public HomeView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoScroll = true;
            hello = Theme.Font(20f, FontStyle.Bold);
            sub = Theme.Font(10f);
            head = Theme.Font(11.5f, FontStyle.Bold);
            cardTitle = Theme.Font(10f, FontStyle.Bold);
            small = Theme.Font(8.75f);
            tiny = Theme.Font(8f, FontStyle.Bold);
        }

        static string Greeting()
        {
            int h = DateTime.Now.Hour;
            return h < 5 ? L.T("Studying late?") : h < 12 ? L.T("Good morning") : h < 18 ? L.T("Good afternoon") : L.T("Good evening");
        }

        Hit HitAt(Point client)
        {
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(Ui.M(this, client))) return hits[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            object k = h == null ? null : h.Key;
            if (!Equals(k, hoverKey)) { hoverKey = k; Cursor = h != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hoverKey = null; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            var h = HitAt(e.Location);
            if (h == null) return;
            if (e.Button == MouseButtons.Left && h.Click != null) h.Click();
            else if (e.Button == MouseButtons.Right && h.Context != null) h.Context(e.Location);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var he = e as HandledMouseEventArgs; if (he != null) he.Handled = true;
            AutoScrollPosition = new Point(0, Math.Max(0, -AutoScrollPosition.Y - e.Delta * Ui.Px(60) / 120));
            Invalidate();
        }

        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }

        bool Hover(object key) { return key != null && Equals(key, hoverKey); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            hits.Clear();
            // positions include the scroll offset directly (Windows text drawing ignores graphics transforms)
            int pad = Ui.Px(36);
            int w = Math.Min(Ui.Px(1180), ClientSize.Width - 2 * pad);
            int x0 = Math.Max(pad, (ClientSize.Width - w) / 2) + AutoScrollPosition.X;
            int top = AutoScrollPosition.Y;
            int y = Ui.Px(30) + top;

            // ---------- greeting, search and this week ----------
            bool wide = w >= Ui.Px(720);
            int chartW = wide ? Ui.Px(330) : w, leftW = wide ? w - chartW - Ui.Px(28) : w;
            Ui.Text(g, Greeting(), hello, new Rectangle(x0, y, leftW, Ui.Px(40)), T.Text);
            Ui.Text(g, L.N("subject", SubjectCount) + "  \u00B7  " + L.N("file", FileCount), sub, new Rectangle(x0, y + Ui.Px(40), leftW, Ui.Px(24)), T.TextDim);
            {
                var r = new Rectangle(x0, y + Ui.Px(78), Math.Min(leftW, Ui.Px(440)), Ui.Px(42));
                object key = "find";
                Theme.FillRound(g, T.Surface, r, Ui.Px(10));
                Theme.StrokeRound(g, Hover(key) ? T.Accent : T.Border, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Ui.Px(10), Hover(key) ? 1.5f : 1f);
                Theme.Icon(g, Ico.Search, new RectangleF(r.X + Ui.Px(13), r.Y + Ui.Px(12), Ui.Px(18), Ui.Px(18)), T.TextDim);
                int kw = Ui.Measure("Ctrl+K", small) + Ui.Px(14);
                Ui.Text(g, L.T("Search all subjects"), sub, new Rectangle(r.X + Ui.Px(40), r.Y, r.Width - Ui.Px(56) - kw, r.Height), T.TextDim);
                var kr = new Rectangle(r.Right - kw - Ui.Px(10), r.Y + Ui.Px(10), kw, Ui.Px(22));
                Theme.FillRound(g, T.Hover, kr, Ui.Px(5));
                Ui.Text(g, "Ctrl+K", small, kr, T.TextDim, TextFormatFlags.HorizontalCenter);
                hits.Add(new Hit { R = r, Key = key, Click = () => { if (FindFile != null) FindFile(); } });
            }
            var chart = new Rectangle(wide ? x0 + w - chartW : x0, wide ? y : y + Ui.Px(138), chartW, Ui.Px(124));
            DrawWeek(g, chart);
            y = (wide ? Math.Max(chart.Bottom, y + Ui.Px(120)) : chart.Bottom) + Ui.Px(30);

            // ---------- starred ----------
            if (Starred.Count > 0)
            {
                Theme.Icon(g, Ico.Star, new RectangleF(x0, y + Ui.Px(3), Ui.Px(18), Ui.Px(18)), T.TextDim);
                Ui.Text(g, L.T("Starred"), head, new Rectangle(x0 + Ui.Px(26), y, w, Ui.Px(24)), T.Text);
                y += Ui.Px(34);
                int fw = Ui.Px(240), fh = Ui.Px(58), fg = Ui.Px(12), per = Math.Max(1, (w + fg) / (fw + fg));
                fw = (w - (per - 1) * fg) / per;
                for (int i = 0; i < Starred.Count; i++)
                {
                    var rc = Starred[i];
                    var r = new Rectangle(x0 + i % per * (fw + fg), y + i / per * (fh + fg), fw, fh);
                    bool hv = Hover(rc);
                    Theme.FillRound(g, hv ? T.Selected : T.Surface, r, Ui.Px(10));
                    Theme.StrokeRound(g, hv ? T.Accent : T.Border, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Ui.Px(10));
                    Theme.FileBadge(g, rc.Path, new RectangleF(r.X + Ui.Px(14), r.Y + Ui.Px(20), Ui.Px(28), Ui.Px(18)));
                    Ui.Text(g, rc.Name, cardTitle, new Rectangle(r.X + Ui.Px(52), r.Y + Ui.Px(9), r.Width - Ui.Px(84), Ui.Px(21)), T.Text);
                    Ui.Text(g, rc.Subject ?? "", small, new Rectangle(r.X + Ui.Px(52), r.Y + Ui.Px(30), r.Width - Ui.Px(84), Ui.Px(18)), T.TextDim);
                    Theme.FillStar(g, new RectangleF(r.Right - Ui.Px(28), r.Y + Ui.Px(21), Ui.Px(15), Ui.Px(15)));
                    hits.Add(new Hit { R = r, Key = rc, Click = () => { if (OpenRecent != null) OpenRecent(rc); }, Context = p => { if (RecentContext != null) RecentContext(rc, p); } });
                }
                y += (Starred.Count + per - 1) / per * (fh + fg) + Ui.Px(24);
            }

            // ---------- continue reading ----------
            Theme.Icon(g, Ico.Clock, new RectangleF(x0, y + Ui.Px(3), Ui.Px(18), Ui.Px(18)), T.TextDim);
            Ui.Text(g, L.T("Continue reading"), head, new Rectangle(x0 + Ui.Px(26), y, w, Ui.Px(24)), T.Text);
            y += Ui.Px(34);
            int cw = Ui.Px(176), ch = Ui.Px(246), gap = Ui.Px(14);
            int perRow = Math.Max(1, (w + gap) / (cw + gap));
            if (Recents.Count == 0)
            {
                var r = new Rectangle(x0, y, w, Ui.Px(70));
                Theme.FillRound(g, T.Surface, r, Ui.Px(12));
                Ui.Text(g, L.T("Files you open will show up here, so you can jump back to the page you were on."), sub, Rectangle.Inflate(r, -Ui.Px(20), 0), T.TextDim);
                y += Ui.Px(70) + Ui.Px(34);
            }
            else
            {
                int n = Math.Min(Recents.Count, perRow);
                for (int i = 0; i < n; i++)
                {
                    var rc = Recents[i];
                    var r = new Rectangle(x0 + i * (cw + gap), y, cw, ch);
                    DrawRecent(g, rc, r, Hover(rc));
                    hits.Add(new Hit { R = r, Key = rc, Click = () => { if (OpenRecent != null) OpenRecent(rc); }, Context = p => { if (RecentContext != null) RecentContext(rc, p); } });
                }
                y += ch + Ui.Px(38);
            }

            // ---------- folders and their subjects ----------
            int sw = Ui.Px(268), sh = Ui.Px(92), sgap = Ui.Px(12);
            int sPerRow = Math.Max(1, (w + sgap) / (sw + sgap));
            sw = (w - (sPerRow - 1) * sgap) / sPerRow;
            foreach (var grp in Groups)
            {
                var gr = grp;
                Theme.Icon(g, Ico.Folder, new RectangleF(x0, y + Ui.Px(3), Ui.Px(18), Ui.Px(18)), T.TextDim);
                int nw = Ui.Measure(grp.Name, head);
                Ui.Text(g, grp.Name, head, new Rectangle(x0 + Ui.Px(26), y, nw + Ui.Px(6), Ui.Px(24)), T.Text);
                string info = L.N("subject", grp.Cards.Count) + (grp.Root != null ? "  \u00B7  " + (L.Rtl ? "\u202A" + Os.Short(grp.Root) + "\u202C" : Os.Short(grp.Root)) : "");
                Ui.Text(g, info, small, new Rectangle(x0 + Ui.Px(34) + nw, y, w - nw - Ui.Px(80), Ui.Px(24)), T.TextDim, TextFormatFlags.PathEllipsis);
                if (grp.Root != null)
                {
                    var mb = new Rectangle(x0 + w - Ui.Px(30), y - Ui.Px(2), Ui.Px(28), Ui.Px(28));
                    object key = "root:" + grp.Root;
                    if (Hover(key)) Theme.FillRound(g, T.Hover, mb, Ui.Px(6));
                    Theme.Icon(g, Ico.More, new RectangleF(mb.X + Ui.Px(5), mb.Y + Ui.Px(5), Ui.Px(18), Ui.Px(18)), T.TextDim);
                    hits.Add(new Hit { R = mb, Key = key, Click = () => { if (RootContext != null) RootContext(gr.Root, new Point(L.Rtl ? ClientSize.Width - mb.Right : mb.Right, mb.Bottom)); } });
                }
                y += Ui.Px(34);
                for (int i = 0; i < grp.Cards.Count; i++)
                {
                    var c = grp.Cards[i];
                    var r = new Rectangle(x0 + (i % sPerRow) * (sw + sgap), y + (i / sPerRow) * (sh + sgap), sw, sh);
                    DrawSubject(g, c, r, Hover(c));
                    hits.Add(new Hit { R = r, Key = c, Click = () => { if (OpenSubject != null) OpenSubject(c.Index); }, Context = p => { if (SubjectContext != null) SubjectContext(c.Index, p); } });
                }
                y += ((grp.Cards.Count + sPerRow - 1) / sPerRow) * (sh + sgap) + Ui.Px(26);
            }

            // ---------- add folder ----------
            {
                var r = new Rectangle(x0, y, Math.Min(w, sw), Ui.Px(64));
                object key = "add";
                Theme.FillRound(g, Hover(key) ? T.Selected : Color.FromArgb(0, 0, 0, 0), r, Ui.Px(12));
                using (var p = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Ui.Px(12)))
                using (var pen = new Pen(Hover(key) ? T.Accent : Theme.Mix(T.Border, T.TextDim, 0.4f), 1.4f) { DashPattern = new[] { 4f, 3f } })
                    g.DrawPath(pen, p);
                Theme.Icon(g, Ico.FolderPlus, new RectangleF(r.X + Ui.Px(18), r.Y + (r.Height - Ui.Px(22)) / 2f, Ui.Px(22), Ui.Px(22)), T.Accent);
                Ui.Text(g, L.T("Add another folder"), cardTitle, new Rectangle(r.X + Ui.Px(52), r.Y, r.Width - Ui.Px(60), r.Height / 2 + Ui.Px(4)), T.Text, TextFormatFlags.Bottom);
                Ui.Text(g, L.T("or drop one onto this window"), small, new Rectangle(r.X + Ui.Px(52), r.Y + r.Height / 2 + Ui.Px(2), r.Width - Ui.Px(60), r.Height / 2), T.TextDim, TextFormatFlags.Top);
                hits.Add(new Hit { R = r, Key = key, Click = () => { if (AddFolder != null) AddFolder(); } });
                y += r.Height + Ui.Px(36);
            }

            int total = y - top;
            if (total != contentHeight) { contentHeight = total; AutoScrollMinSize = new Size(0, total); }
        }

        /// <summary>Reading time of the last seven days.</summary>
        void DrawWeek(Graphics g, Rectangle r)
        {
            var T = Theme.Current;
            if (Log == null) return;
            Theme.FillRound(g, T.Surface, r, Ui.Px(12));
            Theme.StrokeRound(g, T.Border, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Ui.Px(12));
            var today = DateTime.Now.Date;
            int tw = Ui.Px(128), tx = r.X + Ui.Px(18);
            Ui.Text(g, L.T("Read today"), small, new Rectangle(tx, r.Y + Ui.Px(14), tw, Ui.Px(20)), T.TextDim);
            Ui.Text(g, StudyLog.Span(Log.Seconds(today)), head, new Rectangle(tx, r.Y + Ui.Px(36), tw, Ui.Px(28)), T.Text);
            int streak = Log.Streak(today);
            Ui.Text(g, L.F("Days in a row: {0}", streak), small, new Rectangle(tx, r.Y + Ui.Px(86), tw, Ui.Px(20)), streak > 1 ? T.Accent : T.TextDim);
            int max = 30 * 60; // an axis of at least half an hour, so a few minutes don't look like a full day
            for (int i = 0; i < 7; i++) max = Math.Max(max, Log.Seconds(today.AddDays(-i)));
            int bx = tx + tw + Ui.Px(8), bw = (r.Right - Ui.Px(16) - bx) / 7, bh = Ui.Px(70), by = r.Y + Ui.Px(16);
            for (int i = 0; i < 7; i++)
            {
                var d = today.AddDays(i - 6); int s = Log.Seconds(d);
                float cw = Math.Min(Ui.Px(14), bw - Ui.Px(6)), cx = bx + i * bw + (bw - cw) / 2f, h = s == 0 ? 0 : Math.Max(Ui.Px(4), bh * (float)s / max);
                Theme.FillRound(g, T.Dark ? T.Hover : T.Bg, new RectangleF(cx, by, cw, bh), Ui.Px(4));
                if (h > 0) Theme.FillRound(g, i == 6 ? T.Accent : Theme.Mix(T.Surface, T.Accent, 0.5f), new RectangleF(cx, by + bh - h, cw, h), Math.Min(Ui.Px(4), h / 2));
                Ui.Text(g, L.Culture.DateTimeFormat.GetShortestDayName(d.DayOfWeek), small, new Rectangle(bx + i * bw - Ui.Px(4), by + bh + Ui.Px(4), bw + Ui.Px(8), Ui.Px(18)), i == 6 ? T.Text : T.TextDim, TextFormatFlags.HorizontalCenter);
            }
        }

        void DrawRecent(Graphics g, Recent rc, Rectangle r, bool hover)
        {
            var T = Theme.Current;
            Theme.FillRound(g, T.Shadow, new RectangleF(r.X, r.Y + Ui.Px(2), r.Width, r.Height), Ui.Px(12));
            Theme.FillRound(g, T.Surface, r, Ui.Px(12));
            if (hover) Theme.StrokeRound(g, T.Accent, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Ui.Px(12), 1.5f);
            // page preview
            var tr = new Rectangle(r.X + Ui.Px(10), r.Y + Ui.Px(10), r.Width - Ui.Px(20), Ui.Px(150));
            Theme.FillRound(g, T.Content, tr, Ui.Px(8));
            var bmp = Thumb != null ? Thumb(rc) : null;
            if (bmp != null)
            {
                float k = Math.Min((tr.Width - Ui.Px(12)) / (float)bmp.Width, (tr.Height - Ui.Px(10)) / (float)bmp.Height);
                int bw = (int)(bmp.Width * k), bh = (int)(bmp.Height * k);
                int bx = tr.X + (tr.Width - bw) / 2, by = tr.Y + (tr.Height - bh) / 2;
                using (var sb = new SolidBrush(T.Shadow)) g.FillRectangle(sb, bx + 1, by + 2, bw, bh);
                Ui.Picture(g, bmp, new RectangleF(bx, by, bw, bh));
            }
            else Theme.FileBadge(g, rc.Path, new RectangleF(tr.X + (tr.Width - Ui.Px(40)) / 2f, tr.Y + (tr.Height - Ui.Px(28)) / 2f, Ui.Px(40), Ui.Px(28)));

            int y = tr.Bottom + Ui.Px(10);
            var textR = new Rectangle(r.X + Ui.Px(12), y, r.Width - Ui.Px(24), Ui.Px(20));
            Ui.Text(g, rc.Name, cardTitle, textR, T.Text);
            y += Ui.Px(22);
            using (var b = new SolidBrush(rc.Color)) g.FillEllipse(b, r.X + Ui.Px(12), y + Ui.Px(6), Ui.Px(7), Ui.Px(7));
            Ui.Text(g, rc.Subject ?? "", small, new Rectangle(r.X + Ui.Px(24), y, r.Width - Ui.Px(36), Ui.Px(18)), T.TextDim);
            y += Ui.Px(24);
            float prog = rc.Pages > 0 ? Math.Min(1f, (rc.Page + 1) / (float)rc.Pages) : 0;
            var bar = new RectangleF(r.X + Ui.Px(12), y + Ui.Px(6), r.Width - Ui.Px(24) - Ui.Px(64), Ui.Px(4));
            Theme.FillRound(g, T.Dark ? T.Pressed : T.Border, bar, Ui.Px(2));
            if (rc.Pages > 0) Theme.FillRound(g, prog >= 0.999f ? Color.FromArgb(16, 185, 129) : T.Accent, new RectangleF(bar.X, bar.Y, Math.Max(Ui.Px(4), bar.Width * prog), bar.Height), Ui.Px(2));
            Ui.Text(g, rc.Pages > 0 ? L.F("p. {0} / {1}", rc.Page + 1, rc.Pages) : "", small, new Rectangle((int)bar.Right + Ui.Px(4), y - Ui.Px(2), Ui.Px(62), Ui.Px(20)), T.TextDim, TextFormatFlags.Right);
        }

        void DrawSubject(Graphics g, Card c, Rectangle r, bool hover)
        {
            var T = Theme.Current;
            Theme.FillRound(g, hover ? Theme.Mix(T.Surface, c.Color, T.Dark ? 0.10f : 0.06f) : T.Surface, r, Ui.Px(12));
            Theme.StrokeRound(g, hover ? c.Color : T.Border, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Ui.Px(12), hover ? 1.5f : 1f);
            var ib = new RectangleF(r.X + Ui.Px(14), r.Y + Ui.Px(16), Ui.Px(38), Ui.Px(38));
            Theme.FillRound(g, Color.FromArgb(T.Dark ? 60 : 36, c.Color), ib, Ui.Px(10));
            string letter = c.Title.Length > 0 ? c.Title.Substring(0, 1).ToUpperInvariant() : "?";
            Ui.Text(g, letter, head, Rectangle.Round(ib), c.Color, TextFormatFlags.HorizontalCenter);
            int tx = r.X + Ui.Px(64), tw = r.Width - Ui.Px(76);
            Ui.Text(g, c.Title, cardTitle, new Rectangle(tx, r.Y + Ui.Px(12), tw, Ui.Px(22)), T.Text);
            Ui.Text(g, c.Files, small, new Rectangle(tx, r.Y + Ui.Px(34), tw, Ui.Px(18)), T.TextDim);
            if (!string.IsNullOrEmpty(c.Last))
            {
                Theme.Icon(g, Ico.Clock, new RectangleF(tx, r.Y + Ui.Px(58), Ui.Px(13), Ui.Px(13)), T.TextDim);
                Ui.Text(g, c.Last, small, new Rectangle(tx + Ui.Px(17), r.Y + Ui.Px(54), tw - Ui.Px(17), Ui.Px(20)), T.TextDim);
            }
        }
    }
}
