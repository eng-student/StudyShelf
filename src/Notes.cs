using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>A highlight (on selected text) or a sticky note (anywhere on a page). Coordinates are page points, top-left origin.</summary>
    [DataContract]
    class Note
    {
        [DataMember] public string Id;
        [DataMember] public int Page;
        [DataMember] public string Kind = "note"; // "note" | "highlight"
        [DataMember] public float X, Y;           // sticky note position
        [DataMember] public List<float[]> Rects;  // highlight boxes: x, y, w, h
        [DataMember] public string Text = "";     // what you wrote
        [DataMember] public string Quote = "";    // highlighted text
        [DataMember] public int Color;
        [DataMember] public long Created, Modified;

        public bool IsHighlight { get { return Kind == "highlight"; } }

        public static readonly System.Drawing.Color[] Colors =
        {
            System.Drawing.Color.FromArgb(255, 212, 59), System.Drawing.Color.FromArgb(105, 219, 124), System.Drawing.Color.FromArgb(116, 192, 252), System.Drawing.Color.FromArgb(247, 131, 172), System.Drawing.Color.FromArgb(255, 169, 77)
        };
        public static readonly string[] ColorNames = { "Yellow", "Green", "Blue", "Pink", "Orange" };
        public System.Drawing.Color Fill { get { return Colors[Math.Max(0, Math.Min(Colors.Length - 1, Color))]; } }

        public RectangleF Bounds()
        {
            if (!IsHighlight || Rects == null || Rects.Count == 0) return new RectangleF(X, Y, 16, 16);
            float l = Rects.Min(r => r[0]), t = Rects.Min(r => r[1]), rr = Rects.Max(r => r[0] + r[2]), b = Rects.Max(r => r[1] + r[3]);
            return RectangleF.FromLTRB(l, t, rr, b);
        }
    }

    [DataContract]
    class NoteFile
    {
        [DataMember] public string Source;
        [DataMember] public List<Note> Notes = new List<Note>();
    }

    /// <summary>Notes live next to StudyShelf's settings, one small file per document. Your PDFs are never changed.</summary>
    static class NoteStore
    {
        public static string Dir;

        static string FileFor(string source)
        {
            using (var sha = SHA1.Create())
            {
                string h = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(source.ToLowerInvariant()))).Replace("-", "").Substring(0, 20).ToLowerInvariant();
                return Path.Combine(Dir, h + ".json");
            }
        }

        static NoteFile Read(string file)
        {
            try
            {
                using (var fs = File.OpenRead(file))
                    return (NoteFile)new DataContractJsonSerializer(typeof(NoteFile)).ReadObject(fs);
            }
            catch { return null; }
        }

        public static List<Note> Load(string source)
        {
            if (string.IsNullOrEmpty(source)) return new List<Note>();
            var f = Read(FileFor(source));
            var list = f != null && f.Notes != null ? f.Notes : new List<Note>();
            foreach (var n in list) { if (n.Text == null) n.Text = ""; if (n.Quote == null) n.Quote = ""; }
            return list;
        }

        public static int Count(string source)
        {
            if (string.IsNullOrEmpty(source)) return 0;
            string file = FileFor(source);
            if (!File.Exists(file)) return 0;
            var f = Read(file);
            return f == null || f.Notes == null ? 0 : f.Notes.Count;
        }

        public static void Save(string source, List<Note> notes)
        {
            if (string.IsNullOrEmpty(source)) return;
            try
            {
                Directory.CreateDirectory(Dir);
                string file = FileFor(source);
                if (notes == null || notes.Count == 0) { if (File.Exists(file)) File.Delete(file); return; }
                string tmp = file + ".tmp";
                using (var fs = File.Create(tmp))
                    new DataContractJsonSerializer(typeof(NoteFile)).WriteObject(fs, new NoteFile { Source = source, Notes = notes });
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            catch { }
        }

        /// <summary>Keep notes when a file or folder is renamed.</summary>
        public static void Move(string oldPath, string newPath)
        {
            try
            {
                if (!Directory.Exists(Dir)) return;
                foreach (var file in Directory.GetFiles(Dir, "*.json"))
                {
                    var f = Read(file);
                    if (f == null || f.Source == null) continue;
                    string np = null;
                    if (string.Equals(f.Source, oldPath, StringComparison.OrdinalIgnoreCase)) np = newPath;
                    else if (f.Source.StartsWith(oldPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) np = newPath + f.Source.Substring(oldPath.Length);
                    if (np == null) continue;
                    Save(np, f.Notes);
                    try { File.Delete(file); } catch { }
                }
            }
            catch { }
        }

        public static string AsText(string source, List<Note> notes)
        {
            var sb = new StringBuilder();
            sb.Append(L.F("Notes \u2013 {0}", Path.GetFileName(source))).Append("\r\n");
            sb.Append(L.F("Exported from StudyShelf on {0}", DateTime.Now.ToString("d MMMM yyyy", L.Culture))).Append("\r\n\r\n");
            foreach (var g in notes.OrderBy(n => n.Page).ThenBy(n => n.Bounds().Y).GroupBy(n => n.Page))
            {
                sb.Append(L.F("Page {0}", g.Key + 1)).Append("\r\n");
                foreach (var n in g)
                {
                    if (n.IsHighlight && n.Quote.Length > 0) sb.Append("  \u201C").Append(n.Quote.Replace("\r\n", " ").Trim()).Append("\u201D\r\n");
                    if (n.Text.Trim().Length > 0) sb.Append(n.IsHighlight ? "    \u2192 " : "  \u2022 ").Append(n.Text.Trim().Replace("\r\n", "\r\n      ")).Append("\r\n");
                }
                sb.Append("\r\n");
            }
            return sb.ToString();
        }
    }

    /// <summary>Writes the notes into a copy of the PDF as real PDF annotations (highlights and sticky notes).</summary>
    static class NoteExport
    {
        [StructLayout(LayoutKind.Sequential)] struct FS_RECTF { public float left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)] struct FS_QUADPOINTSF { public float x1, y1, x2, y2, x3, y3, x4, y4; }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int WriteWin(IntPtr self, IntPtr data, uint size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int WriteNix(IntPtr self, IntPtr data, ulong size);

        const string DLL = "pdfium";
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr FPDFPage_CreateAnnot(IntPtr page, int subtype);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int FPDFAnnot_SetRect(IntPtr annot, ref FS_RECTF rect);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int FPDFAnnot_SetColor(IntPtr annot, int type, uint r, uint g, uint b, uint a);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int FPDFAnnot_AppendAttachmentPoints(IntPtr annot, ref FS_QUADPOINTSF quad);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int FPDFAnnot_SetStringValue(IntPtr annot, [MarshalAs(UnmanagedType.LPStr)] string key, [MarshalAs(UnmanagedType.LPWStr)] string value);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern void FPDFPage_CloseAnnot(IntPtr annot);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int FPDF_SaveAsCopy(IntPtr doc, IntPtr fileWrite, uint flags);

        const int TEXT = 1, HIGHLIGHT = 9;

        public static string Export(string pdfPath, List<Note> notes, string dst)
        {
            if (Os.SamePath(pdfPath, dst)) return L.T("That is the original file. Choose another name, so the original stays as it is.");
            int err;
            var doc = PdfDocument.Open(pdfPath, null, out err);
            if (doc == null) return L.T("Couldn\u2019t open the PDF.");
            string tmp = dst + ".tmp";
            try
            {
                lock (Pdfium.Lock)
                {
                    const int S = 8;
                    foreach (var grp in notes.GroupBy(n => n.Page))
                    {
                        if (grp.Key < 0 || grp.Key >= doc.PageCount) continue;
                        IntPtr page = Pdfium.FPDF_LoadPage(doc.Handle, grp.Key);
                        if (page == IntPtr.Zero) continue;
                        var sz = doc.PageSizes[grp.Key];
                        int sx = (int)(sz.Width * S), sy = (int)(sz.Height * S);
                        Func<float, float, PointF> toPage = (x, y) =>
                        {
                            double px, py;
                            Pdfium.FPDF_DeviceToPage(page, 0, 0, sx, sy, 0, (int)(x * S), (int)(y * S), out px, out py);
                            return new PointF((float)px, (float)py);
                        };
                        foreach (var n in grp)
                        {
                            var c = n.Fill;
                            if (n.IsHighlight && n.Rects != null && n.Rects.Count > 0)
                            {
                                IntPtr a = FPDFPage_CreateAnnot(page, HIGHLIGHT);
                                if (a == IntPtr.Zero) continue;
                                FPDFAnnot_SetColor(a, 0, c.R, c.G, c.B, 255);
                                float l = float.MaxValue, t = float.MinValue, r = float.MinValue, b = float.MaxValue;
                                foreach (var q in n.Rects)
                                {
                                    var tl = toPage(q[0], q[1]); var br = toPage(q[0] + q[2], q[1] + q[3]);
                                    float x1 = Math.Min(tl.X, br.X), x2 = Math.Max(tl.X, br.X), y1 = Math.Max(tl.Y, br.Y), y2 = Math.Min(tl.Y, br.Y);
                                    var quad = new FS_QUADPOINTSF { x1 = x1, y1 = y1, x2 = x2, y2 = y1, x3 = x1, y3 = y2, x4 = x2, y4 = y2 };
                                    FPDFAnnot_AppendAttachmentPoints(a, ref quad);
                                    l = Math.Min(l, x1); r = Math.Max(r, x2); t = Math.Max(t, y1); b = Math.Min(b, y2);
                                }
                                var rect = new FS_RECTF { left = l, top = t, right = r, bottom = b };
                                FPDFAnnot_SetRect(a, ref rect);
                                if (n.Text.Trim().Length > 0) FPDFAnnot_SetStringValue(a, "Contents", n.Text.Trim());
                                FPDFAnnot_SetStringValue(a, "T", Environment.UserName);
                                FPDFPage_CloseAnnot(a);
                            }
                            else
                            {
                                IntPtr a = FPDFPage_CreateAnnot(page, TEXT);
                                if (a == IntPtr.Zero) continue;
                                FPDFAnnot_SetColor(a, 0, c.R, c.G, c.B, 255);
                                var p = toPage(n.X, n.Y);
                                var rect = new FS_RECTF { left = p.X, top = p.Y, right = p.X + 20, bottom = p.Y - 20 };
                                FPDFAnnot_SetRect(a, ref rect);
                                FPDFAnnot_SetStringValue(a, "Contents", n.Text.Trim());
                                FPDFAnnot_SetStringValue(a, "T", Environment.UserName);
                                FPDFPage_CloseAnnot(a);
                            }
                        }
                        Pdfium.FPDF_ClosePage(page);
                    }

                    using (var fs = File.Create(tmp))
                    {
                        Func<IntPtr, long, int> write = (data, size) =>
                        {
                            try { var buf = new byte[size]; Marshal.Copy(data, buf, 0, (int)size); fs.Write(buf, 0, buf.Length); return 1; } catch { return 0; }
                        };
                        Delegate keep; IntPtr fp;
                        if (Theme.IsWindows) { WriteWin w = (self, data, size) => write(data, size); keep = w; fp = Marshal.GetFunctionPointerForDelegate(w); }
                        else { WriteNix w = (self, data, size) => write(data, (long)size); keep = w; fp = Marshal.GetFunctionPointerForDelegate(w); }
                        // struct FPDF_FILEWRITE { int version; WriteBlock* } -> x64 layout: 0, 8
                        IntPtr fw = Marshal.AllocHGlobal(16);
                        try
                        {
                            Marshal.WriteInt32(fw, 0, 1);
                            Marshal.WriteIntPtr(fw, 8, fp);
                            if (FPDF_SaveAsCopy(doc.Handle, fw, 2 /* no incremental */) == 0) return L.T("The PDF couldn\u2019t be saved.");
                        }
                        finally { Marshal.FreeHGlobal(fw); GC.KeepAlive(keep); }
                    }
                }
                doc.Dispose(); doc = null;
                Os.PutFile(tmp, dst);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
            finally { if (doc != null) doc.Dispose(); try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
    }

    /// <summary>Sidebar list of all notes and highlights in the open document.</summary>
    class NotesList : ScrollableControl
    {
        List<Note> notes = new List<Note>();
        readonly List<Rectangle> rows = new List<Rectangle>();
        int hover = -1;
        public string Selected;
        public string Empty = "";
        public event Action<Note> NoteChosen;
        public event Action<Note, Point> NoteContext;
        readonly Font head = Theme.Font(8.5f, FontStyle.Bold), quote = Theme.Font(9f, FontStyle.Italic), body = Theme.Font(9.5f);

        public NotesList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoScroll = true;
        }

        public void SetNotes(List<Note> list, string empty)
        {
            notes = (list ?? new List<Note>()).OrderBy(n => n.Page).ThenBy(n => n.Bounds().Y).ThenBy(n => n.Bounds().X).ToList();
            Empty = empty;
            Invalidate();
        }

        int RowAt(Point p)
        {
            var q = new Point(p.X, p.Y - AutoScrollPosition.Y);
            for (int i = 0; i < rows.Count; i++) if (rows[i].Contains(q)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = RowAt(e.Location); if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = RowAt(e.Location);
            if (i < 0 || i >= notes.Count) return;
            Selected = notes[i].Id; Invalidate();
            if (e.Button == MouseButtons.Left && NoteChosen != null) NoteChosen(notes[i]);
            if (e.Button == MouseButtons.Right && NoteContext != null) NoteContext(notes[i], e.Location);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var he = e as HandledMouseEventArgs; if (he != null) he.Handled = true;
            AutoScrollPosition = new Point(0, Math.Max(0, -AutoScrollPosition.Y - e.Delta * Ui.Px(60) / 120)); Invalidate();
        }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(BackColor);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            rows.Clear();
            if (notes.Count == 0)
            {
                Ui.Block(g, Empty, body, new Rectangle(Ui.Px(16), Ui.Px(16), Width - Ui.Px(32), Ui.Px(140)), T.TextDim,
                    TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            int y = Ui.Px(4) + AutoScrollPosition.Y, w = ClientSize.Width - Ui.Px(16);
            int lastPage = -1;
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                if (n.Page != lastPage)
                {
                    lastPage = n.Page;
                    Ui.Text(g, L.F("Page {0}", n.Page + 1), head, new Rectangle(Ui.Px(14), y + Ui.Px(4), w, Ui.Px(20)), T.TextDim);
                    y += Ui.Px(26);
                }
                bool hasQuote = n.IsHighlight && n.Quote.Trim().Length > 0, hasText = n.Text.Trim().Length > 0;
                int textH = hasText ? Math.Min(Ui.Px(54), TextRenderer.MeasureText(g, n.Text.Trim(), body, new Size(w - Ui.Px(30), 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height) : 0;
                int h = Ui.Px(14) + (hasQuote ? Ui.Px(20) : 0) + (hasText ? textH : Ui.Px(18)) + Ui.Px(8);
                var r = new Rectangle(Ui.Px(8), y, w, h);
                rows.Add(new Rectangle(r.X, r.Y - AutoScrollPosition.Y, r.Width, r.Height));
                if (n.Id == Selected) Theme.FillRound(g, T.Selected, r, Ui.Px(8));
                else if (i == hover) Theme.FillRound(g, T.Hover, r, Ui.Px(8));
                Theme.FillRound(g, n.Fill, new RectangleF(r.X + Ui.Px(6), r.Y + Ui.Px(8), Ui.Px(4), r.Height - Ui.Px(16)), Ui.Px(2));
                int tx = r.X + Ui.Px(18), ty = r.Y + Ui.Px(7);
                if (hasQuote)
                {
                    Ui.Text(g, "\u201C" + n.Quote.Replace("\r\n", " ").Trim() + "\u201D", quote, new Rectangle(tx, ty, r.Width - Ui.Px(24), Ui.Px(20)), T.TextDim);
                    ty += Ui.Px(20);
                }
                if (hasText)
                    Ui.Block(g, n.Text.Trim(), body, new Rectangle(tx, ty, r.Width - Ui.Px(24), textH), T.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                else
                    Ui.Text(g, n.IsHighlight ? L.T("Highlight \u00B7 click to add a note") : L.T("Empty note"), body, new Rectangle(tx, ty, r.Width - Ui.Px(24), Ui.Px(18)), Theme.Mix(T.TextDim, BackColor, 0.3f));
                y += h + Ui.Px(4);
            }
            int total = y - AutoScrollPosition.Y + Ui.Px(8);
            if (AutoScrollMinSize.Height != total) AutoScrollMinSize = new Size(0, total);
        }
    }

    /// <summary>The little card where you type a note. Saves as you type.</summary>
    class NoteEditor : Painted
    {
        public Note Current;
        public readonly TextBox Box;
        public event Action<Note> Changed, DeleteRequested, Closed;
        Rectangle[] dots = new Rectangle[0];
        Rectangle delBtn, closeBtn;
        readonly Font small = Theme.Font(8.5f), quote = Theme.Font(9f, FontStyle.Italic);
        bool loading;

        public NoteEditor()
        {
            Size = new Size(Ui.Px(320), Ui.Px(206));
            Visible = false;
            Box = new TextBox { Multiline = true, BorderStyle = BorderStyle.None, Font = Theme.Font(10f), AcceptsReturn = true, ScrollBars = ScrollBars.None, WordWrap = true };
            Controls.Add(Box);
            Box.TextChanged += (o, e) => { if (loading || Current == null) return; Current.Text = Box.Text; Current.Modified = DateTime.UtcNow.Ticks; if (Changed != null) Changed(Current); };
            Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); } };
            using (var p = Theme.Round(new RectangleF(0, 0, Width, Height), Ui.Px(12))) Region = new Region(p);
        }

        public void Open(Note n, Point near, Size host)
        {
            Current = n; loading = true; Box.Text = n.Text ?? ""; loading = false;
            var T = Theme.Current;
            BackColor = T.Surface; Box.BackColor = T.Surface; Box.ForeColor = T.Text;
            int top = Ui.Px(44) + (n.IsHighlight && n.Quote.Length > 0 ? Ui.Px(24) : 0);
            Box.RightToLeft = L.Dir;
            Box.SetBounds(Ui.Fx(Ui.Px(14), Width - Ui.Px(24), Width), top, Width - Ui.Px(24), Height - top - Ui.Px(30));
            int x = Math.Max(Ui.Px(8), Math.Min(near.X, host.Width - Width - Ui.Px(8)));
            int y = near.Y + Ui.Px(8);
            if (y + Height > host.Height - Ui.Px(8)) y = Math.Max(Ui.Px(8), near.Y - Height - Ui.Px(30));
            Location = new Point(x, y);
            Visible = true; BringToFront(); Invalidate();
            Box.Focus(); Box.SelectionStart = Box.Text.Length;
        }

        public void Close()
        {
            if (!Visible) return;
            Visible = false;
            var n = Current; Current = null;
            if (n != null && Closed != null) Closed(n);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Current == null) return;
            for (int i = 0; i < dots.Length; i++)
                if (dots[i].Contains(Ui.M(this, e.Location))) { Current.Color = i; Current.Modified = DateTime.UtcNow.Ticks; if (Changed != null) Changed(Current); Invalidate(); return; }
            if (delBtn.Contains(Ui.M(this, e.Location))) { var n = Current; Visible = false; Current = null; if (DeleteRequested != null) DeleteRequested(n); return; }
            if (closeBtn.Contains(Ui.M(this, e.Location))) { Close(); return; }
            Box.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(T.Surface);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            if (Current == null) return;
            using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Ui.Px(12)))
            using (var pen = new Pen(T.Dark ? T.Pressed : Theme.Mix(T.Border, T.TextDim, 0.3f), 1.2f)) g.DrawPath(pen, p);
            Theme.FillRound(g, Current.Fill, new RectangleF(0, 0, Width, Ui.Px(5)), 0);
            // colour dots
            dots = new Rectangle[StudyShelf.Note.Colors.Length];
            for (int i = 0; i < dots.Length; i++)
            {
                dots[i] = new Rectangle(Ui.Px(12) + i * Ui.Px(26), Ui.Px(14), Ui.Px(22), Ui.Px(22));
                if (i == Current.Color) using (var pen = new Pen(T.Text, 1.6f)) g.DrawEllipse(pen, dots[i].X + 1, dots[i].Y + 1, dots[i].Width - 2, dots[i].Height - 2);
                using (var b = new SolidBrush(StudyShelf.Note.Colors[i])) g.FillEllipse(b, dots[i].X + Ui.Px(4), dots[i].Y + Ui.Px(4), dots[i].Width - Ui.Px(8), dots[i].Height - Ui.Px(8));
            }
            delBtn = new Rectangle(Width - Ui.Px(64), Ui.Px(12), Ui.Px(26), Ui.Px(26));
            closeBtn = new Rectangle(Width - Ui.Px(34), Ui.Px(12), Ui.Px(26), Ui.Px(26));
            Theme.Icon(g, Ico.Trash, new RectangleF(delBtn.X + Ui.Px(4), delBtn.Y + Ui.Px(4), Ui.Px(18), Ui.Px(18)), T.TextDim);
            Theme.Icon(g, Ico.Close, new RectangleF(closeBtn.X + Ui.Px(5), closeBtn.Y + Ui.Px(5), Ui.Px(16), Ui.Px(16)), T.TextDim);
            Ui.SetTip(this, null);
            if (Current.IsHighlight && Current.Quote.Length > 0)
                Ui.Text(g, "\u201C" + Current.Quote.Replace("\r\n", " ").Trim() + "\u201D", quote, new Rectangle(Ui.Px(14), Ui.Px(44), Width - Ui.Px(28), Ui.Px(20)), T.TextDim);
            Ui.Text(g, L.F("Page {0}", Current.Page + 1) + "  \u00B7  " + L.T("saved automatically") + "  \u00B7  " + L.T("Esc to close"), small, new Rectangle(Ui.Px(14), Height - Ui.Px(26), Width - Ui.Px(28), Ui.Px(20)), T.TextDim);
        }
    }

    /// <summary>Floating bar shown above selected text: highlighter colours, add note, copy.</summary>
    class SelectionBar : Painted
    {
        public event Action<int> Highlight;
        public event Action NoteClicked, CopyClicked, TranslateClicked;
        int hover = -1;
        const int N = 5, Buttons = 3; // colours, then: note, copy, translate

        public SelectionBar()
        {
            Size = new Size(Ui.Px(12 + N * 28 + 10 + Buttons * 32 + 8), Ui.Px(40));
            Visible = false;
            Cursor = Cursors.Hand;
            using (var p = Theme.Round(new RectangleF(0, 0, Width, Height), Ui.Px(20))) Region = new Region(p);
        }

        Rectangle Slot(int i)
        {
            if (i < N) return new Rectangle(Ui.Px(10) + i * Ui.Px(28), Ui.Px(6), Ui.Px(28), Ui.Px(28));
            return new Rectangle(Ui.Px(10) + N * Ui.Px(28) + Ui.Px(10) + (i - N) * Ui.Px(32), Ui.Px(4), Ui.Px(32), Ui.Px(32));
        }

        int At(Point p) { for (int i = 0; i < N + Buttons; i++) if (Slot(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = At(Ui.M(this, e.Location));
            if (h != hover)
            {
                hover = h; Invalidate();
                Ui.SetTip(this, h < 0 ? null : h < N ? L.T("Highlight") + ": " + L.T(Note.ColorNames[h]) : h == N ? L.T("Highlight and add a note") : h == N + 1 ? L.T("Copy") + " (Ctrl+C)" : L.T("Translate online") + " (Ctrl+T)");
            }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = At(Ui.M(this, e.Location));
            if (i < 0) return;
            if (i < N) { if (Highlight != null) Highlight(i); }
            else if (i == N) { if (NoteClicked != null) NoteClicked(); }
            else if (i == N + 1) { if (CopyClicked != null) CopyClicked(); }
            else if (TranslateClicked != null) TranslateClicked();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            var bg = T.Dark ? Color.FromArgb(58, 58, 66) : Color.FromArgb(32, 35, 40);
            g.Clear(bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            for (int i = 0; i < N; i++)
            {
                var s = Slot(i);
                float r = Ui.Px(hover == i ? 10 : 8);
                using (var b = new SolidBrush(Note.Colors[i])) g.FillEllipse(b, s.X + s.Width / 2f - r, s.Y + s.Height / 2f - r, 2 * r, 2 * r);
            }
            using (var p = new Pen(Color.FromArgb(90, 255, 255, 255))) g.DrawLine(p, Slot(N).X - Ui.Px(5), Ui.Px(10), Slot(N).X - Ui.Px(5), Height - Ui.Px(10));
            for (int i = N; i < N + Buttons; i++)
            {
                var s = Slot(i);
                if (hover == i) Theme.FillRound(g, Color.FromArgb(50, 255, 255, 255), s, Ui.Px(8));
                Theme.Icon(g, i == N ? Ico.Note : i == N + 1 ? Ico.Copy : Ico.Globe, new RectangleF(s.X + Ui.Px(7), s.Y + Ui.Px(7), Ui.Px(18), Ui.Px(18)), Color.White);
            }
        }
    }
}
