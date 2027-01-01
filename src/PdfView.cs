using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>One low-priority background thread that renders pages, newest request first.</summary>
    static class RenderQueue
    {
        class Job { public Func<bool> Valid; public Func<Bitmap> Work; public Action<Bitmap, bool> Done; }
        static readonly List<Job> jobs = new List<Job>();
        static Thread thread;

        /// <summary>done gets the picture and whether the work was tried at all (false = no longer wanted when its turn came).</summary>
        public static void Add(Func<bool> valid, Func<Bitmap> work, Action<Bitmap, bool> done)
        {
            lock (jobs)
            {
                jobs.Add(new Job { Valid = valid, Work = work, Done = done });
                if (thread == null)
                {
                    thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "render" };
                    thread.Start();
                }
                Monitor.Pulse(jobs);
            }
        }

        static void Loop()
        {
            while (true)
            {
                Job j;
                lock (jobs)
                {
                    while (jobs.Count == 0) Monitor.Wait(jobs);
                    j = jobs[jobs.Count - 1];
                    jobs.RemoveAt(jobs.Count - 1);
                }
                Bitmap b = null; bool tried = false;
                try { lock (Pdfium.Lock) { if (j.Valid()) { tried = true; b = j.Work(); } } } catch { }
                try { j.Done(b, tried); } catch { if (b != null) b.Dispose(); }
            }
        }
    }

    enum FitMode { None, Width, Page }

    /// <summary>
    /// Continuous-scroll PDF view. Only visible pages are rendered and kept in memory.
    /// Drag over text selects it, drag elsewhere moves the page; touchpad scrolls in both directions and pinch zooms.
    /// </summary>
    class PdfView : ScrollableControl
    {
        public PdfDocument Doc { get; private set; }
        public string SourcePath { get; private set; }
        public float Zoom { get; private set; }
        public FitMode Fit { get; private set; }
        public int CurrentPage { get; private set; }
        public int Tone { get; private set; } // see PdfDocument.Paper
        public bool DarkPages { get { return Tone == 2; } }
        public string Query { get; private set; }
        public int HitCount { get { return hits == null ? 0 : hits.Count; } }
        public int HitIndex { get { return curHit; } }
        public bool Searching { get; private set; }
        public bool HasSelection { get { return selA.Page >= 0 && selB.Page >= 0 && !(selA.Page == selB.Page && selA.Char == selB.Char && !selWord); } }
        public bool CanGoBack { get { return history.Count > 0; } }

        public event EventHandler PageChanged, ZoomChanged, SearchChanged, SelectionChanged;
        public event Action<string> SearchFor;
        public event Action<string> TranslateRequested;          // language code, null = the one used last
        public event EventHandler MessageClick;
        // notes
        public List<Note> Notes = new List<Note>();
        public bool NoteMode;
        public string TranslateTo;
        public event Action<Note, Point> NoteActivated;          // open the editor (point = client spot under the note)
        public event Action<int, PointF, Point> NotePlaceRequested;
        public event Action<int, bool> HighlightRequested;       // colour, with note
        public event Action<Note> NoteDeleteRequested;
        public event EventHandler Interacted;                    // any click / scroll: hide floating UI
        Note pressNote; string flashId; long flashUntil;
        readonly System.Windows.Forms.Timer flashTimer = new System.Windows.Forms.Timer { Interval = 1300 };
        public bool MessageClickable;
        public event Action<string> Notify;

        volatile int gen, visFirst = -1, visLast = -1;
        int searchGen;
        readonly float dpi;
        Rectangle[] rects = new Rectangle[0];
        Dictionary<int, Bitmap> cache = new Dictionary<int, Bitmap>();
        Dictionary<int, Bitmap> stale = new Dictionary<int, Bitmap>(); // old-zoom bitmaps shown stretched until re-rendered
        readonly HashSet<int> pending = new HashSet<int>();
        readonly HashSet<int> failed = new HashSet<int>();
        List<SearchHit> hits;
        int curHit = -1;
        string message;
        readonly Stack<KeyValuePair<int, float>> history = new Stack<KeyValuePair<int, float>>();

        // mouse
        enum Drag { None, Pan, Select, Link }
        Drag drag;
        Point dragStart, dragScroll, lastMouse;
        object pressLink;
        struct Pos { public int Page, Char; }
        Pos selA = new Pos { Page = -1 }, selB = new Pos { Page = -1 };
        bool selWord;
        readonly Dictionary<int, RectangleF[]> selRects = new Dictionary<int, RectangleF[]>();
        readonly System.Windows.Forms.Timer autoScroll = new System.Windows.Forms.Timer { Interval = 30 };
        readonly System.Windows.Forms.Timer settle = new System.Windows.Forms.Timer { Interval = 140 };
        long lastZoomTicks;
        long lastHover;
        int clickCount; long lastClick; Point lastClickPt;

        static readonly float[] Levels = { 0.1f, 0.25f, 0.33f, 0.5f, 0.67f, 0.75f, 0.9f, 1f, 1.1f, 1.25f, 1.5f, 1.75f, 2f, 2.5f, 3f, 4f, 5f, 6f };
        public const float MaxZoom = 6f;

        public PdfView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            AutoScroll = true;
            Zoom = 1f; Fit = FitMode.Width;
            using (var g = CreateGraphics()) dpi = g.DpiX;
            TabStop = true;
            autoScroll.Tick += (o, e) => AutoScrollTick();
            flashTimer.Tick += (o, e) => { flashTimer.Stop(); flashId = null; Invalidate(); };
            settle.Tick += (o, e) => { settle.Stop(); Invalidate(); };
        }

        int Px(int v) { return (int)(v * dpi / 96f); }
        int Gap { get { return Px(12); } }

        Color Back { get { return DarkPages ? Color.FromArgb(24, 24, 27) : Tone == 1 && !Theme.Current.Dark ? Color.FromArgb(233, 222, 199) : Theme.Current.Content; } }

        // ---------- document ----------

        public void Open(PdfDocument doc, string sourcePath, int startPage, string zoomSpec)
        {
            CloseDoc();
            Doc = doc; SourcePath = sourcePath; message = null;
            failed.Clear();
            if (zoomSpec == "page") Fit = FitMode.Page;
            else if (zoomSpec == "width" || string.IsNullOrEmpty(zoomSpec)) Fit = FitMode.Width;
            else
            {
                float z;
                if (float.TryParse(zoomSpec, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z) && z > 0.05f) { Fit = FitMode.None; Zoom = z; }
                else Fit = FitMode.Width;
            }
            RebuildLayout(false, null);
            GoToPage(Math.Max(0, Math.Min(startPage, doc.PageCount - 1)), false);
            CurrentPage = -1;
            Invalidate();
        }

        public string ZoomSpec { get { return Fit == FitMode.Width ? "width" : Fit == FitMode.Page ? "page" : Zoom.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); } }

        public void CloseDoc()
        {
            lock (Pdfium.Lock)
            {
                gen++; searchGen++;
                if (Doc != null) Doc.Dispose();
                Doc = null;
            }
            SourcePath = null;
            ClearCache(); ClearStale();
            hits = null; curHit = -1; Query = null; Searching = false;
            ClearSelection();
            history.Clear();
            Notes = new List<Note>();
            NoteMode = false;
            rects = new Rectangle[0];
            AutoScrollMinSize = Size.Empty;
            CurrentPage = 0;
            if (SearchChanged != null) SearchChanged(this, EventArgs.Empty);
        }

        public void ShowMessage(string text, string sourcePath)
        {
            CloseDoc();
            MessageClickable = false;
            SourcePath = sourcePath;
            message = text;
            Invalidate();
        }

        void ClearCache()
        {
            foreach (var b in cache.Values) b.Dispose();
            cache.Clear(); pending.Clear(); failed.Clear();
        }

        void ClearStale()
        {
            foreach (var b in stale.Values) b.Dispose();
            stale.Clear();
        }

        /// <summary>Free bitmaps when this view is hidden.</summary>
        public void Trim() { gen++; ClearCache(); ClearStale(); }

        /// <summary>After the window was minimized: forget unfinished work and draw again.</summary>
        public void Wake()
        {
            gen++; pending.Clear(); failed.Clear();
            if (Doc != null && Fit != FitMode.None) RebuildLayout(true, null);
            Invalidate();
        }

        public void SetTone(int tone)
        {
            if (tone == Tone) return;
            Tone = tone; gen++; ClearCache(); ClearStale(); Invalidate();
        }

        // ---------- layout & zoom ----------

        void RebuildLayout(bool keepPosition, Point? anchorClient)
        {
            if (Doc == null) return;
            int sx0 = -AutoScrollPosition.X, sy0 = -AutoScrollPosition.Y;
            int aPage = 0; float fx = 0, fy = 0; Point ap = Point.Empty;
            if (rects.Length > 0)
            {
                if (anchorClient.HasValue)
                {
                    ap = anchorClient.Value;
                    aPage = PageAt(sy0 + ap.Y);
                    var r = rects[aPage];
                    fx = (sx0 + ap.X - r.X) / (float)Math.Max(1, r.Width);
                    fy = (sy0 + ap.Y - r.Y) / (float)Math.Max(1, r.Height);
                }
                else if (keepPosition)
                {
                    aPage = PageAt(sy0);
                    var r = rects[aPage];
                    fy = Math.Max(-0.02f, (sy0 - r.Top) / (float)Math.Max(1, r.Height));
                    fx = -1;
                }
            }

            var sizes = Doc.PageSizes;
            float maxW = 1, maxH = 1;
            foreach (var s in sizes) { maxW = Math.Max(maxW, s.Width); maxH = Math.Max(maxH, s.Height); }
            int sb = SystemInformation.VerticalScrollBarWidth;
            int availW = (VerticalScroll.Visible ? ClientSize.Width : ClientSize.Width - sb) - 2 * Gap;
            int availH = ClientSize.Height - 2 * Gap;
            if (Fit == FitMode.Width) Zoom = availW / (maxW * dpi / 72f);
            else if (Fit == FitMode.Page) Zoom = Math.Min(availW / (maxW * dpi / 72f), availH / (maxH * dpi / 72f));
            Zoom = Math.Max(0.1f, Math.Min(MaxZoom, Zoom));

            float ppp = Zoom * dpi / 72f;
            var nr = new Rectangle[sizes.Length];
            int maxPx = 0;
            for (int i = 0; i < sizes.Length; i++) maxPx = Math.Max(maxPx, (int)Math.Round(sizes[i].Width * ppp));
            int totalW = maxPx + 2 * Gap;
            int areaW = Math.Max(totalW, ClientSize.Width);
            int y = Gap;
            for (int i = 0; i < sizes.Length; i++)
            {
                int w = Math.Max(1, (int)Math.Round(sizes[i].Width * ppp));
                int h = Math.Max(1, (int)Math.Round(sizes[i].Height * ppp));
                nr[i] = new Rectangle((areaW - w) / 2, y, w, h);
                y += h + Gap;
            }
            bool changed = rects.Length != nr.Length || (nr.Length > 0 && rects[0].Size != nr[0].Size);
            rects = nr;
            if (changed)
            {
                gen++;
                // keep the current pictures to show stretched while the sharp ones render
                foreach (var kv in cache) { Bitmap old; if (stale.TryGetValue(kv.Key, out old)) old.Dispose(); stale[kv.Key] = kv.Value; }
                cache = new Dictionary<int, Bitmap>();
                pending.Clear(); failed.Clear();
                foreach (var k in stale.Keys.Where(k => k < visFirst - 2 || k > visLast + 2).ToList()) { stale[k].Dispose(); stale.Remove(k); }
                lastZoomTicks = Environment.TickCount;
            }
            AutoScrollMinSize = new Size(totalW > ClientSize.Width ? totalW : 0, y);

            if (rects.Length > 0 && (keepPosition || anchorClient.HasValue))
            {
                var r = rects[Math.Min(aPage, rects.Length - 1)];
                int nx, ny;
                if (anchorClient.HasValue)
                {
                    nx = (int)Math.Round(r.X + fx * r.Width - ap.X);
                    ny = (int)Math.Round(r.Y + fy * r.Height - ap.Y);
                }
                else
                {
                    nx = Math.Max(0, (AutoScrollMinSize.Width - ClientSize.Width) / 2);
                    ny = (int)Math.Round(r.Top + fy * r.Height);
                }
                AutoScrollPosition = new Point(Math.Max(0, nx), Math.Max(0, ny));
            }
            Invalidate();
            if (changed) { settle.Stop(); settle.Start(); }
            if (ZoomChanged != null) ZoomChanged(this, EventArgs.Empty);
        }

        public void SetFit(FitMode mode) { Fit = mode; RebuildLayout(true, null); }

        public void SetZoom(float z, Point? anchor = null)
        {
            if (Interacted != null) Interacted(this, EventArgs.Empty);
            Fit = FitMode.None; Zoom = Math.Max(0.1f, Math.Min(MaxZoom, z));
            if (!anchor.HasValue) anchor = new Point(ClientSize.Width / 2, ClientSize.Height / 2);
            RebuildLayout(true, anchor);
        }

        public void ZoomStep(int dir, Point? anchor = null)
        {
            float z = Zoom;
            if (dir > 0) { foreach (var l in Levels) if (l > z + 0.01f) { SetZoom(l, anchor); return; } SetZoom(MaxZoom, anchor); }
            else { for (int i = Levels.Length - 1; i >= 0; i--) if (Levels[i] < z - 0.01f) { SetZoom(Levels[i], anchor); return; } SetZoom(0.1f, anchor); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (ClientSize.Width < Px(80) || ClientSize.Height < Px(40)) return; // Windows squeezes everything to nothing while minimized
            if (Doc != null && Fit != FitMode.None) RebuildLayout(true, null);
        }

        // ---------- navigation ----------

        int PageAt(int y)
        {
            if (rects.Length == 0) return 0;
            int lo = 0, hi = rects.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (rects[mid].Top - Gap <= y) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        void PushHistory()
        {
            if (rects.Length == 0) return;
            int top = -AutoScrollPosition.Y;
            int p = PageAt(top);
            history.Push(new KeyValuePair<int, float>(p, (top - rects[p].Top) / (float)Math.Max(1, rects[p].Height)));
            if (history.Count > 50) { var arr = history.ToArray(); history.Clear(); for (int i = 39; i >= 0; i--) history.Push(arr[i]); }
        }

        public void GoBack()
        {
            if (history.Count == 0 || rects.Length == 0) return;
            var h = history.Pop();
            int p = Math.Min(h.Key, rects.Length - 1);
            AutoScrollPosition = new Point(-AutoScrollPosition.X, (int)(rects[p].Top + h.Value * rects[p].Height));
            Invalidate();
        }

        public void GoToPage(int p, bool remember = true)
        {
            if (rects.Length == 0) return;
            p = Math.Max(0, Math.Min(rects.Length - 1, p));
            if (remember && Math.Abs(p - CurrentPage) > 1) PushHistory();
            AutoScrollPosition = new Point(-AutoScrollPosition.X, rects[p].Top - Gap);
            Invalidate();
        }

        public void ScrollBy(int dx, int dy)
        {
            if (Interacted != null) Interacted(this, EventArgs.Empty);
            AutoScrollPosition = new Point(-AutoScrollPosition.X + dx, -AutoScrollPosition.Y + dy);
            Invalidate();
        }

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right:
                case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End: case Keys.Space:
                    return true;
            }
            return base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Doc == null) return;
            if (e.Control && e.KeyCode == Keys.C) { CopySelection(); e.Handled = true; return; }
            if (e.Control && e.KeyCode == Keys.A) { SelectPage(CurrentPage); e.Handled = true; return; }
            if (e.Control || e.Alt) return;
            int line = Px(48), page = ClientSize.Height - Px(40);
            bool hScroll = AutoScrollMinSize.Width > ClientSize.Width;
            switch (e.KeyCode)
            {
                case Keys.Down: ScrollBy(0, line); break;
                case Keys.Up: ScrollBy(0, -line); break;
                case Keys.PageDown: ScrollBy(0, page); break;
                case Keys.PageUp: ScrollBy(0, -page); break;
                case Keys.Space: ScrollBy(0, e.Shift ? -page : page); break;
                case Keys.Home: GoToPage(0); break;
                case Keys.End: GoToPage(rects.Length - 1); break;
                case Keys.Right: if (hScroll) ScrollBy(line, 0); else GoToPage(CurrentPage + 1, false); break;
                case Keys.Left: if (hScroll) ScrollBy(-line, 0); else GoToPage(CurrentPage - 1, false); break;
                case Keys.Escape: if (HasSelection) { ClearSelection(); Invalidate(); } else return; break;
                default: return;
            }
            e.Handled = true;
        }

        // ---------- wheel & touchpad ----------

        const int WM_MOUSEHWHEEL = 0x020E;

        const int WM_MOUSEWHEEL = 0x020A;

        /// <summary>A wheel message that Windows or Mono sent to another control while the pointer is over this page.</summary>
        public void TakeWheel(ref Message m) { WndProc(ref m); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEWHEEL)
            {
                // read Ctrl/Shift from the message itself: touchpad pinch sends "Ctrl+wheel" without a real Ctrl key press
                long wp = (long)m.WParam;
                int keys = (int)(wp & 0xFFFF);
                int delta = (short)((wp >> 16) & 0xFFFF);
                long lp = (long)m.LParam;
                var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                bool ctrl = (keys & 0x0008) != 0 || (ModifierKeys & Keys.Control) != 0;
                bool shift = (keys & 0x0004) != 0 || (ModifierKeys & Keys.Shift) != 0;
                HandleWheel(delta, ctrl, shift, pt);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_MOUSEHWHEEL)
            {
                // two-finger left/right on a touchpad (or a tilt wheel)
                int delta = (short)((long)m.WParam >> 16 & 0xFFFF);
                if (Doc != null) ScrollBy(delta * Px(48) / 120 * 2, 0);
                m.Result = (IntPtr)1;
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Two-finger left/right on Linux (see Os.WatchSideways). notches: -1 left, 1 right.</summary>
        public bool ScrollSideways(int notches)
        {
            if (Doc == null || !Visible || !ClientRectangle.Contains(PointToClient(MousePosition))) return false;
            ScrollBy(notches * Px(48), 0);
            return true;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            // normally handled in WndProc; this is a fallback for platforms that don't send the raw message
            var he = e as HandledMouseEventArgs;
            if (he != null) he.Handled = true;
            HandleWheel(e.Delta, (ModifierKeys & Keys.Control) != 0, (ModifierKeys & Keys.Shift) != 0, e.Location);
        }

        void HandleWheel(int delta, bool ctrl, bool shift, Point at)
        {
            if (Doc == null || delta == 0) return;
            if (ctrl)
            {
                // a mouse notch zooms ~20%; touchpad pinch sends small deltas = smooth zoom, anchored under the pointer
                SetZoom((float)(Zoom * Math.Pow(1.2, delta / 120.0)), at);
                return;
            }
            // proportional, so precision touchpads (many small deltas) scroll smoothly
            int perNotch = Px(48) * Math.Max(1, SystemInformation.MouseWheelScrollLines) / 3 * 2;
            int amount = delta * perNotch / 120;
            if (shift) ScrollBy(-amount, 0); else ScrollBy(0, -amount);
        }

        // ---------- hit testing ----------

        bool HitPage(Point client, bool clamp, out int page, out PointF pt)
        {
            page = -1; pt = PointF.Empty;
            if (rects.Length == 0) return false;
            int x = client.X - AutoScrollPosition.X, y = client.Y - AutoScrollPosition.Y;
            int p = PageAt(y);
            var r = rects[p];
            if (!clamp && !r.Contains(x, y))
            {
                if (p + 1 < rects.Length && rects[p + 1].Contains(x, y)) { p++; r = rects[p]; }
                else return false;
            }
            float ppp = r.Width / Doc.PageSizes[p].Width;
            float px = Math.Max(0, Math.Min(r.Width, x - r.X)) / ppp, py = Math.Max(0, Math.Min(r.Height, y - r.Y)) / ppp;
            if (clamp && y > r.Bottom) py = r.Height / ppp;
            page = p; pt = new PointF(px, py);
            return true;
        }

        void UpdateHoverCursor(Point p)
        {
            if (Doc == null) { Cursor = MessageClickable ? Cursors.Hand : Cursors.Default; return; }
            if (NoteMode) { Cursor = Cursors.Cross; return; }
            if (StickyAt(p) != null) { Cursor = Cursors.Hand; return; }
            int page; PointF pt;
            if (!HitPage(p, false, out page, out pt)) { Cursor = Cursors.Default; return; }
            // never make the window wait: skip this check while a page is being rendered
            if (!Monitor.TryEnter(Pdfium.Lock)) return;
            try
            {
                if (Doc.LinkAt(page, pt) != null) { Cursor = Cursors.Hand; return; }
                Cursor = Doc.CharAt(page, pt, 3) >= 0 ? Cursors.IBeam : Cursors.Default;
            }
            finally { Monitor.Exit(Pdfium.Lock); }
        }

        // ---------- mouse ----------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (Doc == null) { if (MessageClickable && e.Button == MouseButtons.Left && MessageClick != null) MessageClick(this, EventArgs.Empty); return; }
            if (Interacted != null) Interacted(this, EventArgs.Empty);
            if (e.Button == MouseButtons.Right) { ShowContextMenu(e.Location); return; }
            if (e.Button == MouseButtons.Middle) { BeginPan(e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            pressNote = null;
            var sticky = StickyAt(e.Location);
            if (sticky != null) { if (NoteActivated != null) NoteActivated(sticky, BelowNote(sticky)); return; }

            long now = Environment.TickCount;
            if (now - lastClick < SystemInformation.DoubleClickTime && Math.Abs(e.X - lastClickPt.X) < 5 && Math.Abs(e.Y - lastClickPt.Y) < 5) clickCount++;
            else clickCount = 1;
            lastClick = now; lastClickPt = e.Location;

            int page; PointF pt;
            bool onPage = HitPage(e.Location, false, out page, out pt);
            if (onPage && NoteMode)
            {
                NoteMode = false; Cursor = Cursors.Default;
                if (NotePlaceRequested != null) NotePlaceRequested(page, pt, e.Location);
                return;
            }
            if (onPage) pressNote = HighlightAt(page, pt);
            if (onPage)
            {
                var link = Doc.LinkAt(page, pt);
                if (link != null && clickCount == 1) { drag = Drag.Link; pressLink = link; dragStart = e.Location; return; }
                int c = Doc.CharAt(page, pt, 3);
                if (c >= 0 || (ModifierKeys & Keys.Shift) != 0 && HasSelection)
                {
                    if ((ModifierKeys & Keys.Shift) != 0 && HasSelection)
                    {
                        int c2 = c >= 0 ? c : Doc.CharAt(page, pt, 40);
                        if (c2 >= 0) { selB = new Pos { Page = page, Char = c2 }; UpdateSelRects(); }
                    }
                    else if (clickCount == 2)
                    {
                        int a, b; Doc.WordAt(page, c, out a, out b);
                        selA = new Pos { Page = page, Char = a }; selB = new Pos { Page = page, Char = b }; selWord = true; UpdateSelRects();
                    }
                    else if (clickCount >= 3) { SelectPage(page); return; }
                    else
                    {
                        selA = new Pos { Page = page, Char = c }; selB = selA; selWord = false; UpdateSelRects();
                    }
                    drag = Drag.Select; Capture = true; dragStart = e.Location;
                    return;
                }
            }
            if (HasSelection) { ClearSelection(); Invalidate(); }
            BeginPan(e.Location);
        }

        void BeginPan(Point p)
        {
            drag = Drag.Pan; dragStart = p;
            dragScroll = new Point(-AutoScrollPosition.X, -AutoScrollPosition.Y);
            Capture = true; Cursor = Cursors.SizeAll;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            lastMouse = e.Location;
            switch (drag)
            {
                case Drag.Pan:
                    AutoScrollPosition = new Point(dragScroll.X - (e.X - dragStart.X), dragScroll.Y - (e.Y - dragStart.Y));
                    Invalidate();
                    break;
                case Drag.Select:
                    ExtendSelection(e.Location);
                    bool edge = e.Y < Px(24) || e.Y > ClientSize.Height - Px(24);
                    if (edge && !autoScroll.Enabled) autoScroll.Start();
                    else if (!edge) autoScroll.Stop();
                    break;
                case Drag.Link:
                    if (Math.Abs(e.X - dragStart.X) + Math.Abs(e.Y - dragStart.Y) > Px(6)) { drag = Drag.Pan; dragScroll = new Point(-AutoScrollPosition.X, -AutoScrollPosition.Y); }
                    break;
                default:
                    long now = Environment.TickCount;
                    if (now - lastHover > 40) { lastHover = now; UpdateHoverCursor(e.Location); }
                    break;
            }
        }

        void ExtendSelection(Point p)
        {
            int page; PointF pt;
            if (!HitPage(p, true, out page, out pt)) return;
            int c = Doc.CharAt(page, pt, 6);
            if (c < 0)
            {
                // between lines / outside text: snap to the start or end of the page's text
                int n = Doc.CharCount(page);
                if (n == 0) return;
                c = Doc.CharAt(page, pt, 60);
                if (c < 0) c = pt.Y < Doc.PageSizes[page].Height / 2 ? 0 : n - 1;
            }
            if (selB.Page == page && selB.Char == c) return;
            selB = new Pos { Page = page, Char = c }; selWord = false;
            UpdateSelRects();
        }

        void AutoScrollTick()
        {
            if (drag != Drag.Select) { autoScroll.Stop(); return; }
            int d = lastMouse.Y < Px(24) ? -Px(24) : lastMouse.Y > ClientSize.Height - Px(24) ? Px(24) : 0;
            if (d == 0) { autoScroll.Stop(); return; }
            ScrollBy(0, d);
            ExtendSelection(lastMouse);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            autoScroll.Stop();
            if (drag == Drag.Link && pressLink != null) FollowLink(pressLink);
            bool moved = Math.Abs(e.X - dragStart.X) + Math.Abs(e.Y - dragStart.Y) > Px(4);
            if (pressNote != null && !HasSelection && (drag == Drag.Select || (drag == Drag.Pan && !moved)))
            {
                // a click on a highlight opens its note
                var n = pressNote; pressNote = null;
                drag = Drag.None; Capture = false;
                if (NoteActivated != null) NoteActivated(n, BelowNote(n));
                return;
            }
            if (drag == Drag.Select && SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            drag = Drag.None; pressLink = null; Capture = false;
            UpdateHoverCursor(e.Location);
        }

        void FollowLink(object link)
        {
            if (link is int) { GoToPage((int)link); if (Notify != null) Notify(L.F("Jumped to page {0} \u00B7 Alt+\u2190 to go back", (int)link + 1)); }
            else
            {
                string uri = link as string;
                if (uri != null && (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)))
                {
                    try { Os.Open(uri); } catch { }
                }
            }
        }

        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); if (Interacted != null) Interacted(this, EventArgs.Empty); Invalidate(); }

        // ---------- selection ----------

        void Ordered(out Pos a, out Pos b)
        {
            if (selA.Page < selB.Page || (selA.Page == selB.Page && selA.Char <= selB.Char)) { a = selA; b = selB; }
            else { a = selB; b = selA; }
        }

        void UpdateSelRects()
        {
            selRects.Clear();
            if (!HasSelection || Doc == null) { Invalidate(); return; }
            Pos a, b; Ordered(out a, out b);
            if (b.Page - a.Page > 60) b = new Pos { Page = a.Page + 60, Char = int.MaxValue };
            for (int p = a.Page; p <= b.Page; p++)
            {
                int n = Doc.CharCount(p);
                if (n == 0) continue;
                int from = p == a.Page ? a.Char : 0, to = p == b.Page ? Math.Min(b.Char, n - 1) : n - 1;
                if (to >= from) selRects[p] = Doc.RangeRects(p, from, to);
            }
            Invalidate();
        }

        public void ClearSelection()
        {
            selA = new Pos { Page = -1 }; selB = selA; selWord = false; selRects.Clear();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        public void SelectPage(int p)
        {
            if (Doc == null || p < 0) return;
            int n = Doc.CharCount(p);
            if (n == 0) { if (Notify != null) Notify(L.T("This page has no selectable text (it may be a scanned image).")); return; }
            selA = new Pos { Page = p, Char = 0 }; selB = new Pos { Page = p, Char = n - 1 }; selWord = true;
            UpdateSelRects();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        public string SelectedText()
        {
            if (!HasSelection || Doc == null) return "";
            Pos a, b; Ordered(out a, out b);
            var sb = new System.Text.StringBuilder();
            for (int p = a.Page; p <= b.Page && p - a.Page <= 60; p++)
            {
                int n = Doc.CharCount(p);
                if (n == 0) continue;
                int from = p == a.Page ? a.Char : 0, to = p == b.Page ? Math.Min(b.Char, n - 1) : n - 1;
                if (sb.Length > 0) sb.Append("\r\n");
                sb.Append(Doc.Text(p, from, to));
            }
            return sb.ToString();
        }

        public void CopySelection()
        {
            string t = SelectedText();
            if (t.Length == 0) return;
            try { Clipboard.SetText(t); if (Notify != null) Notify(t.Length > 40 ? L.T("Text copied") : L.F("Copied \u201C{0}\u201D", t.Trim())); } catch { }
        }

        void ShowContextMenu(Point at)
        {
            var m = Menus.New();
            int page; PointF pt;
            bool onPage = HitPage(at, false, out page, out pt);
            var onNote = StickyAt(at) ?? (onPage ? HighlightAt(page, pt) : null);
            if (onNote != null)
            {
                var nn = onNote;
                m.Items.Add(Menus.Item(nn.Text.Trim().Length > 0 ? L.T("Edit note") : L.T("Add a note"), () => { if (NoteActivated != null) NoteActivated(nn, BelowNote(nn)); }));
                m.Items.Add(Menus.Item(nn.IsHighlight ? L.T("Remove highlight") : L.T("Delete note"), () => { if (NoteDeleteRequested != null) NoteDeleteRequested(nn); }));
                m.Items.Add(new ToolStripSeparator());
            }
            if (HasSelection)
            {
                var hl = new ToolStripMenuItem(L.T("Highlight"));
                for (int ci = 0; ci < Note.Colors.Length; ci++)
                {
                    int cc = ci;
                    var dot = new Bitmap(Px(14), Px(14));
                    using (var dg = Graphics.FromImage(dot)) { Ui.Smooth(dg); using (var b = new SolidBrush(Note.Colors[ci])) dg.FillEllipse(b, 1, 1, dot.Width - 2, dot.Height - 2); }
                    hl.DropDownItems.Add(new ToolStripMenuItem(L.T(Note.ColorNames[ci]), dot, (o, e2) => { if (HighlightRequested != null) HighlightRequested(cc, false); }));
                }
                m.Items.Add(hl);
                m.Items.Add(Menus.Item(L.T("Highlight and add a note"), () => { if (HighlightRequested != null) HighlightRequested(0, true); }));
                m.Items.Add(new ToolStripSeparator());
            }
            else if (onPage && onNote == null)
            {
                int pp = page; PointF ppt = pt; Point pat = at;
                m.Items.Add(Menus.Item(L.T("Add a note here"), () => { if (NotePlaceRequested != null) NotePlaceRequested(pp, ppt, pat); }));
                m.Items.Add(new ToolStripSeparator());
            }
            if (HasSelection)
            {
                string sel = SelectedText().Trim();
                m.Items.Add(Menus.Item(L.T("Copy"), CopySelection));
                if (sel.Length > 0)
                {
                    var tr = new ToolStripMenuItem(L.T("Translate online"));
                    for (int li = 0; li < L.Codes.Length; li++)
                    {
                        string code = L.Codes[li];
                        tr.DropDownItems.Add(Menus.Item(L.Names[li], () => { if (TranslateRequested != null) TranslateRequested(code); }, false, TranslateTo == code));
                    }
                    m.Items.Add(tr);
                }
                if (sel.Length > 0 && sel.Length < 80)
                {
                    string q = sel.Replace("\r\n", " ");
                    m.Items.Add(Menus.Item(L.F("Find \u201C{0}\u201D in this document", q.Length > 30 ? q.Substring(0, 30) + "\u2026" : q), () => { if (SearchFor != null) SearchFor(q); }));
                    m.Items.Add(Menus.Item(L.T("Search the web for it"), () => { try { Os.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(q)); } catch { } }));
                }
                m.Items.Add(new ToolStripSeparator());
            }
            if (onPage) m.Items.Add(Menus.Item(L.T("Select all text on this page"), () => SelectPage(page)));
            if (CanGoBack) m.Items.Add(Menus.Item(L.T("Go back") + "  (Alt+\u2190)", GoBack));
            m.Items.Add(Menus.Item(L.T("Fit width"), () => SetFit(FitMode.Width), false, Fit == FitMode.Width));
            m.Items.Add(Menus.Item(L.T("Fit page"), () => SetFit(FitMode.Page), false, Fit == FitMode.Page));
            Menus.Style(m);
            m.Show(this, at);
        }

        // ---------- search ----------

        public void Search(string q)
        {
            if (Doc == null) return;
            q = (q ?? "").Trim();
            int sg = ++searchGen;
            Query = q; hits = null; curHit = -1;
            if (q.Length == 0) { Searching = false; Invalidate(); if (SearchChanged != null) SearchChanged(this, EventArgs.Empty); return; }
            Searching = true;
            if (SearchChanged != null) SearchChanged(this, EventArgs.Empty);
            var doc = Doc;
            int from = Math.Max(0, CurrentPage);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var res = doc.FindAll(q, () => sg != searchGen);
                if (res == null) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (sg != searchGen) return;
                        Searching = false;
                        hits = res;
                        curHit = -1;
                        for (int i = 0; i < res.Count; i++) if (res[i].Page >= from) { curHit = i; break; }
                        if (curHit < 0 && res.Count > 0) curHit = 0;
                        if (curHit >= 0) PushHistory();
                        ShowHit();
                        if (SearchChanged != null) SearchChanged(this, EventArgs.Empty);
                    }));
                }
                catch { }
            });
        }

        public void NextHit(int dir)
        {
            if (hits == null || hits.Count == 0) return;
            curHit = (curHit + dir + hits.Count) % hits.Count;
            ShowHit();
            if (SearchChanged != null) SearchChanged(this, EventArgs.Empty);
        }

        void ShowHit()
        {
            if (hits == null || curHit < 0 || curHit >= hits.Count) { Invalidate(); return; }
            var h = hits[curHit];
            var r = rects[h.Page];
            float ppp = r.Width / Doc.PageSizes[h.Page].Width;
            var hr = h.Rects[0];
            int y = (int)(r.Top + hr.Y * ppp);
            int x = (int)(r.Left + hr.X * ppp);
            int top = -AutoScrollPosition.Y, left = -AutoScrollPosition.X;
            int nx = left, ny = top;
            if (y < top + Px(20) || y > top + ClientSize.Height - Px(60)) ny = y - ClientSize.Height / 3;
            if (x < left || x > left + ClientSize.Width - Px(40)) nx = x - ClientSize.Width / 3;
            AutoScrollPosition = new Point(Math.Max(0, nx), Math.Max(0, ny));
            Invalidate();
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var T = Theme.Current;
            g.Clear(Back);
            if (Doc == null)
            {
                Ui.Smooth(g);
                string text = message ?? L.T("Pick a file from the list");
                var ic = new RectangleF(ClientSize.Width / 2f - Px(28), ClientSize.Height / 2f - Px(80), Px(56), Px(56));
                Theme.FillRound(g, T.Dark ? T.Surface : Color.FromArgb(255, 255, 255), ic, Px(28));
                Theme.Icon(g, message == null ? Ico.File : Ico.Refresh, RectangleF.Inflate(ic, -Px(15), -Px(15)), T.TextDim, 1.8f);
                using (var f = Theme.Font(10.5f))
                    Ui.Block(g, text, f, new Rectangle(Px(30), ClientSize.Height / 2 - Px(10), ClientSize.Width - Px(60), Px(160)),
                        T.TextDim, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                return;
            }
            if (rects.Length == 0) return;

            int sx = -AutoScrollPosition.X, sy = -AutoScrollPosition.Y;
            int first = PageAt(sy);
            int last = first;
            while (last + 1 < rects.Length && rects[last + 1].Top < sy + ClientSize.Height) last++;
            visFirst = first; visLast = last;

            // while pinch-zooming, show stretched pictures and render once the zoom settles (saves CPU)
            bool settling = Environment.TickCount - lastZoomTicks < 120;
            if (!settling && last + 1 < rects.Length) Request(last + 1); // prefetch (LIFO: visible pages below win)

            g.InterpolationMode = InterpolationMode.Bilinear;
            using (var shadow = new SolidBrush(DarkPages || T.Dark ? Color.FromArgb(10, 10, 12) : Color.FromArgb(200, 203, 210)))
            using (var paper = new SolidBrush(PdfDocument.Paper(Tone)))
            {
                for (int p = first; p <= last; p++)
                {
                    var r = rects[p]; r.Offset(-sx, -sy);
                    g.FillRectangle(shadow, r.X - 1, r.Y, r.Width + 2, r.Height + 2);
                    Bitmap b, old;
                    if (cache.TryGetValue(p, out b))
                    {
                        if (b.Width == r.Width && b.Height == r.Height) g.DrawImageUnscaled(b, r.X, r.Y);
                        else g.DrawImage(b, r);
                    }
                    else
                    {
                        if (stale.TryGetValue(p, out old)) g.DrawImage(old, r);
                        else g.FillRectangle(paper, r);
                        if (!settling) Request(p);
                    }
                    DrawHits(g, p, r);
                    DrawHighlights(g, p, r);
                    DrawSelection(g, p, r);
                    DrawStickies(g, p, r);
                }
            }
            if (settling) { settle.Stop(); settle.Start(); }

            List<int> drop = null;
            foreach (var k in cache.Keys) if (k < first - 1 || k > last + 1) (drop ?? (drop = new List<int>())).Add(k);
            if (drop != null) foreach (var k in drop) { cache[k].Dispose(); cache.Remove(k); }

            int cur = PageAt(sy + ClientSize.Height / 3);
            if (cur != CurrentPage)
            {
                CurrentPage = cur;
                if (PageChanged != null) PageChanged(this, EventArgs.Empty);
            }
        }

        void DrawHits(Graphics g, int p, Rectangle r)
        {
            if (hits == null || hits.Count == 0) return;
            float ppp = r.Width / Doc.PageSizes[p].Width;
            using (var all = new SolidBrush(Color.FromArgb(90, 255, 214, 0)))
            using (var cur = new SolidBrush(Color.FromArgb(130, 255, 110, 0)))
            {
                for (int i = 0; i < hits.Count; i++)
                {
                    if (hits[i].Page != p) continue;
                    foreach (var hr in hits[i].Rects)
                        g.FillRectangle(i == curHit ? cur : all, r.X + hr.X * ppp, r.Y + hr.Y * ppp, hr.Width * ppp, hr.Height * ppp);
                }
            }
        }

        void DrawSelection(Graphics g, int p, Rectangle r)
        {
            RectangleF[] sr;
            if (!selRects.TryGetValue(p, out sr) || sr.Length == 0) return;
            float ppp = r.Width / Doc.PageSizes[p].Width;
            var a = Theme.Current.Accent;
            using (var b = new SolidBrush(Color.FromArgb(DarkPages ? 110 : 80, a.R, a.G, a.B)))
                foreach (var q in sr) g.FillRectangle(b, r.X + q.X * ppp - 0.5f, r.Y + q.Y * ppp - 0.5f, q.Width * ppp + 1, q.Height * ppp + 1);
        }

        // ---------- notes: drawing & hit testing ----------

        float Ppp(int p) { return rects[p].Width / Doc.PageSizes[p].Width; }

        Rectangle PageClient(int p) { var r = rects[p]; r.Offset(AutoScrollPosition.X, AutoScrollPosition.Y); return r; }

        Rectangle StickyRect(Note n)
        {
            var r = PageClient(n.Page); float k = Ppp(n.Page);
            int sz = Px(24);
            return new Rectangle((int)(r.X + n.X * k), (int)(r.Y + n.Y * k), sz, sz);
        }

        Note StickyAt(Point client)
        {
            if (Doc == null || Notes == null) return null;
            for (int i = Notes.Count - 1; i >= 0; i--)
            {
                var n = Notes[i];
                if (n.IsHighlight || n.Page < 0 || n.Page >= rects.Length || n.Page < visFirst - 1 || n.Page > visLast + 1) continue;
                if (StickyRect(n).Contains(client)) return n;
            }
            return null;
        }

        Note HighlightAt(int page, PointF pt)
        {
            if (Notes == null) return null;
            for (int i = Notes.Count - 1; i >= 0; i--)
            {
                var n = Notes[i];
                if (!n.IsHighlight || n.Page != page || n.Rects == null) continue;
                foreach (var q in n.Rects) if (pt.X >= q[0] - 1 && pt.X <= q[0] + q[2] + 1 && pt.Y >= q[1] - 1 && pt.Y <= q[1] + q[3] + 1) return n;
            }
            return null;
        }

        /// <summary>Where the note is on screen (client coordinates).</summary>
        public Rectangle ClientOfNote(Note n)
        {
            if (Doc == null || n.Page < 0 || n.Page >= rects.Length) return Rectangle.Empty;
            if (!n.IsHighlight) return StickyRect(n);
            var b = n.Bounds(); var r = PageClient(n.Page); float k = Ppp(n.Page);
            return new Rectangle((int)(r.X + b.X * k), (int)(r.Y + b.Y * k), Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)));
        }

        Point BelowNote(Note n) { var c = ClientOfNote(n); return new Point(c.X, c.Bottom); }

        public void ScrollToNote(Note n)
        {
            if (Doc == null || n.Page < 0 || n.Page >= rects.Length) return;
            if (Math.Abs(n.Page - CurrentPage) > 1) PushHistory();
            var b = n.IsHighlight ? n.Bounds() : new RectangleF(n.X, n.Y, 10, 10);
            float k = Ppp(n.Page);
            int y = (int)(rects[n.Page].Y + b.Y * k) - ClientSize.Height / 3;
            int x = -AutoScrollPosition.X;
            int nx = (int)(rects[n.Page].X + b.X * k);
            if (nx < x || nx > x + ClientSize.Width - Px(60)) x = nx - ClientSize.Width / 3;
            AutoScrollPosition = new Point(Math.Max(0, x), Math.Max(0, y));
            flashId = n.Id; flashTimer.Stop(); flashTimer.Start();
            Invalidate();
        }

        /// <summary>Turns the current selection into highlight notes (one per page). Returns the first.</summary>
        public Note HighlightSelection(int color)
        {
            if (!HasSelection || Doc == null) return null;
            Pos a, b; Ordered(out a, out b);
            Note first = null;
            for (int p = a.Page; p <= b.Page && p - a.Page <= 60; p++)
            {
                RectangleF[] sr;
                if (!selRects.TryGetValue(p, out sr) || sr.Length == 0) continue;
                int n = Doc.CharCount(p);
                int from = p == a.Page ? a.Char : 0, to = p == b.Page ? Math.Min(b.Char, n - 1) : n - 1;
                var note = new Note
                {
                    Id = Guid.NewGuid().ToString("N"), Page = p, Kind = "highlight", Color = color,
                    Rects = sr.Select(q => new[] { q.X, q.Y, q.Width, q.Height }).ToList(),
                    Quote = Doc.Text(p, from, to).Trim(), Created = DateTime.UtcNow.Ticks, Modified = DateTime.UtcNow.Ticks
                };
                Notes.Add(note);
                if (first == null) first = note;
            }
            ClearSelection();
            Invalidate();
            return first;
        }

        void DrawHighlights(Graphics g, int p, Rectangle r)
        {
            if (Notes == null || Notes.Count == 0) return;
            float k = r.Width / Doc.PageSizes[p].Width;
            foreach (var n in Notes)
            {
                if (!n.IsHighlight || n.Page != p || n.Rects == null) continue;
                var c = n.Fill;
                using (var b = new SolidBrush(Color.FromArgb(DarkPages ? 85 : 105, c)))
                    foreach (var q in n.Rects) g.FillRectangle(b, r.X + q[0] * k - 0.5f, r.Y + q[1] * k - 0.5f, q[2] * k + 1, q[3] * k + 1);
                var bb = n.Bounds();
                if (n.Text.Trim().Length > 0)
                {
                    // small speech dot at the end of a highlight that has a note
                    var last = n.Rects[n.Rects.Count - 1];
                    float dx = r.X + (last[0] + last[2]) * k + Px(2), dy = r.Y + last[1] * k - Px(5);
                    Ui.Smooth(g);
                    using (var b = new SolidBrush(Color.FromArgb(240, Theme.Mix(c, Color.Black, 0.25f)))) g.FillEllipse(b, dx, dy, Px(9), Px(9));
                    g.SmoothingMode = SmoothingMode.None;
                }
                if (n.Id == flashId)
                    using (var pen = new Pen(Theme.Current.Accent, 2f))
                        g.DrawRectangle(pen, r.X + bb.X * k - Px(3), r.Y + bb.Y * k - Px(3), bb.Width * k + Px(6), bb.Height * k + Px(6));
            }
        }

        void DrawStickies(Graphics g, int p, Rectangle r)
        {
            if (Notes == null || Notes.Count == 0) return;
            var st = g.Save();
            Ui.Smooth(g);
            foreach (var n in Notes)
            {
                if (n.IsHighlight || n.Page != p) continue;
                var s = StickyRect(n);
                var c = n.Fill;
                using (var sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(sh, s.X + 1, s.Y + 2, s.Width, s.Height);
                using (var path = new GraphicsPath())
                {
                    float f = s.Width * 0.32f;
                    path.AddLines(new[] { new PointF(s.X, s.Y), new PointF(s.Right, s.Y), new PointF(s.Right, s.Bottom - f), new PointF(s.Right - f, s.Bottom), new PointF(s.X, s.Bottom) });
                    path.CloseFigure();
                    using (var b = new SolidBrush(c)) g.FillPath(b, path);
                    using (var b2 = new SolidBrush(Theme.Mix(c, Color.Black, 0.2f)))
                        g.FillPolygon(b2, new[] { new PointF(s.Right, s.Bottom - f), new PointF(s.Right - f, s.Bottom - f), new PointF(s.Right - f, s.Bottom) });
                }
                using (var pen = new Pen(Color.FromArgb(150, 40, 40, 40), Math.Max(1f, Px(1)))) 
                {
                    g.DrawLine(pen, s.X + s.Width * .22f, s.Y + s.Height * .32f, s.Right - s.Width * .22f, s.Y + s.Height * .32f);
                    g.DrawLine(pen, s.X + s.Width * .22f, s.Y + s.Height * .52f, s.Right - s.Width * .38f, s.Y + s.Height * .52f);
                }
                if (n.Id == flashId) using (var pen = new Pen(Theme.Current.Accent, 2f)) g.DrawRectangle(pen, s.X - Px(3), s.Y - Px(3), s.Width + Px(6), s.Height + Px(6));
            }
            g.Restore(st);
        }

        /// <summary>Where the selection is on screen, for the floating highlight bar.</summary>
        public Rectangle? SelectionClientBounds()
        {
            if (!HasSelection || Doc == null) return null;
            Rectangle? u = null;
            foreach (var kv in selRects)
            {
                if (kv.Key < visFirst || kv.Key > visLast) continue;
                var r = PageClient(kv.Key); float k = Ppp(kv.Key);
                foreach (var q in kv.Value)
                {
                    var c = new Rectangle((int)(r.X + q.X * k), (int)(r.Y + q.Y * k), (int)Math.Ceiling(q.Width * k), (int)Math.Ceiling(q.Height * k));
                    u = u.HasValue ? Rectangle.Union(u.Value, c) : c;
                }
            }
            if (u.HasValue && !ClientRectangle.IntersectsWith(u.Value)) return null;
            return u;
        }

        void Request(int p)
        {
            if (cache.ContainsKey(p) || pending.Contains(p) || failed.Contains(p)) return;
            pending.Add(p);
            int g = gen;
            var doc = Doc;
            int w = rects[p].Width, h = rects[p].Height;
            double px = (double)w * h;
            if (px > 16e6) { double k = Math.Sqrt(16e6 / px); w = (int)(w * k); h = (int)(h * k); } // cap very deep zoom at ~16 MP
            int tone = Tone;
            RenderQueue.Add(
                () => g == gen && doc == Doc && p >= visFirst - 1 && p <= visLast + 1,
                () => doc.Render(p, w, h, tone),
                (bmp, tried) =>
                {
                    if (IsDisposed || !IsHandleCreated) { if (bmp != null) bmp.Dispose(); return; }
                    BeginInvoke((Action)(() =>
                    {
                        if (g != gen) { if (bmp != null) bmp.Dispose(); return; }
                        pending.Remove(p);
                        if (bmp == null)
                        {
                            if (p < visFirst || p > visLast) return;
                            if (tried) failed.Add(p); else Invalidate(); // skipped while out of sight, but visible again: ask again
                            return;
                        }
                        Bitmap old;
                        if (cache.TryGetValue(p, out old)) old.Dispose();
                        cache[p] = bmp;
                        if (stale.TryGetValue(p, out old)) { old.Dispose(); stale.Remove(p); }
                        Invalidate();
                    }));
                });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { CloseDoc(); autoScroll.Dispose(); settle.Dispose(); flashTimer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
