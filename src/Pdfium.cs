using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace StudyShelf
{
    /// <summary>Thin P/Invoke wrapper around Google's PDFium (pdfium.dll).</summary>
    static class Pdfium
    {
        const string DLL = "pdfium";
        /// <summary>PDFium is not thread-safe: every call goes through this lock.</summary>
        public static readonly object Lock = new object();
        static bool inited;

        public static void Init()
        {
            lock (Lock) { if (!inited) { FPDF_InitLibrary(); inited = true; } }
        }

        public const int ERR_PASSWORD = 4;

        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern void FPDF_InitLibrary();
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDF_LoadCustomDocument(IntPtr access, [MarshalAs(UnmanagedType.LPStr)] string password);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern void FPDF_CloseDocument(IntPtr doc);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern uint FPDF_GetLastError();
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDF_GetPageCount(IntPtr doc);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDF_GetPageSizeByIndex(IntPtr doc, int index, out double width, out double height);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDF_LoadPage(IntPtr doc, int index);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern void FPDF_ClosePage(IntPtr page);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFBitmap_CreateEx(int w, int h, int format, IntPtr firstScan, int stride);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFBitmap_FillRect(IntPtr bmp, int left, int top, int w, int h, ulong color);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern void FPDFBitmap_Destroy(IntPtr bmp);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern void FPDF_RenderPageBitmap(IntPtr bmp, IntPtr page, int x, int y, int sx, int sy, int rotate, int flags);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDF_PageToDevice(IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, double pageX, double pageY, out int devX, out int devY);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFText_LoadPage(IntPtr page);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern void FPDFText_ClosePage(IntPtr textPage);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFText_FindStart(IntPtr textPage, [MarshalAs(UnmanagedType.LPWStr)] string findWhat, ulong flags, int startIndex);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFText_FindNext(IntPtr handle);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFText_GetSchResultIndex(IntPtr handle);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFText_GetSchCount(IntPtr handle);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern void FPDFText_FindClose(IntPtr handle);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFText_CountRects(IntPtr textPage, int start, int count);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFText_GetRect(IntPtr textPage, int index, out double left, out double top, out double right, out double bottom);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFText_CountChars(IntPtr textPage);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFText_GetCharIndexAtPos(IntPtr textPage, double x, double y, double xTol, double yTol);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFText_GetText(IntPtr textPage, int start, int count, [Out] ushort[] result);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern uint FPDFText_GetUnicode(IntPtr textPage, int index);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDF_DeviceToPage(IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int devX, int devY, out double pageX, out double pageY);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFLink_GetLinkAtPoint(IntPtr page, double x, double y);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFLink_GetDest(IntPtr doc, IntPtr link);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFLink_GetAction(IntPtr link);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern uint FPDFAction_GetType(IntPtr action);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFAction_GetDest(IntPtr doc, IntPtr action);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern uint FPDFAction_GetURIPath(IntPtr doc, IntPtr action, [Out] byte[] buf, ulong len);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern int FPDFDest_GetDestPageIndex(IntPtr doc, IntPtr dest);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFBookmark_GetFirstChild(IntPtr doc, IntPtr bookmark);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFBookmark_GetNextSibling(IntPtr doc, IntPtr bookmark);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern uint FPDFBookmark_GetTitle(IntPtr bookmark, [Out] byte[] buf, ulong len);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFBookmark_GetDest(IntPtr doc, IntPtr bookmark);
        [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr FPDFBookmark_GetAction(IntPtr bookmark);
    }

    class SearchHit
    {
        public int Page;
        public RectangleF[] Rects; // in PDF points, top-left origin
    }

    /// <summary>An open PDF. The file is streamed from disk (not loaded into RAM).</summary>
    class PdfDocument : IDisposable
    {
        // "unsigned long" is 32-bit on Windows and 64-bit on Linux, so two callback shapes.
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetBlockWin(IntPtr param, uint position, IntPtr buf, uint size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetBlockNix(IntPtr param, ulong position, IntPtr buf, ulong size);

        public IntPtr Handle { get; private set; }
        public int PageCount { get; private set; }
        public SizeF[] PageSizes { get; private set; }
        public string Path { get; private set; }

        FileStream fs;
        IntPtr access;
        Delegate keepAlive;
        byte[] buffer = new byte[64 * 1024];

        PdfDocument() { }

        /// <summary>Opens a PDF. Returns null on failure and sets error (Pdfium.ERR_PASSWORD = needs password).</summary>
        public static PdfDocument Open(string path, string password, out int error)
        {
            error = 0;
            var d = new PdfDocument();
            d.Path = path;
            try
            {
                d.fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.RandomAccess);
            }
            catch { error = 2; return null; }

            bool win = Environment.OSVersion.Platform == PlatformID.Win32NT;
            IntPtr fp;
            if (win)
            {
                GetBlockWin cb = (p, pos, buf, size) => d.Read((long)pos, buf, (int)size);
                d.keepAlive = cb; fp = Marshal.GetFunctionPointerForDelegate(cb);
            }
            else
            {
                GetBlockNix cb = (p, pos, buf, size) => d.Read((long)pos, buf, (int)size);
                d.keepAlive = cb; fp = Marshal.GetFunctionPointerForDelegate(cb);
            }
            // struct FPDF_FILEACCESS { unsigned long m_FileLen; GetBlock*; void* m_Param; } (x64 layout: 0, 8, 16)
            d.access = Marshal.AllocHGlobal(24);
            Marshal.WriteInt64(d.access, 0, d.fs.Length);
            Marshal.WriteIntPtr(d.access, 8, fp);
            Marshal.WriteIntPtr(d.access, 16, IntPtr.Zero);

            lock (Pdfium.Lock)
            {
                d.Handle = Pdfium.FPDF_LoadCustomDocument(d.access, password);
                if (d.Handle == IntPtr.Zero)
                {
                    error = (int)Pdfium.FPDF_GetLastError();
                    if (error == 0) error = 1;
                    d.Dispose();
                    return null;
                }
                d.PageCount = Pdfium.FPDF_GetPageCount(d.Handle);
                d.PageSizes = new SizeF[d.PageCount];
                for (int i = 0; i < d.PageCount; i++)
                {
                    double w, h;
                    if (Pdfium.FPDF_GetPageSizeByIndex(d.Handle, i, out w, out h) == 0 || w <= 0 || h <= 0) { w = 612; h = 792; }
                    d.PageSizes[i] = new SizeF((float)w, (float)h);
                }
            }
            return d;
        }

        int Read(long pos, IntPtr buf, int size)
        {
            try
            {
                if (buffer.Length < size) buffer = new byte[size];
                fs.Position = pos;
                int total = 0;
                while (total < size)
                {
                    int n = fs.Read(buffer, total, size - total);
                    if (n <= 0) return 0;
                    total += n;
                }
                Marshal.Copy(buffer, 0, buf, size);
                return 1;
            }
            catch { return 0; }
        }

        static byte[] darkLut;

        // page colours: 0 = as in the file, 1 = warm (sepia), 2 = night
        public static Color Paper(int tone) { return tone == 1 ? Color.FromArgb(250, 240, 219) : tone == 2 ? Color.FromArgb(40, 40, 44) : Color.White; }

        /// <summary>Renders one page. Caller must hold Pdfium.Lock.</summary>
        public unsafe Bitmap Render(int index, int w, int h, int tone)
        {
            if (Handle == IntPtr.Zero || w < 1 || h < 1) return null;
            IntPtr page = Pdfium.FPDF_LoadPage(Handle, index);
            if (page == IntPtr.Zero) return null;
            Bitmap bmp = null;
            try
            {
                bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
                try
                {
                    IntPtr fb = Pdfium.FPDFBitmap_CreateEx(w, h, 4 /* BGRA */, data.Scan0, data.Stride);
                    Pdfium.FPDFBitmap_FillRect(fb, 0, 0, w, h, 0xFFFFFFFF);
                    Pdfium.FPDF_RenderPageBitmap(fb, page, 0, 0, w, h, 0, 0x01 /* FPDF_ANNOT */);
                    Pdfium.FPDFBitmap_Destroy(fb);
                    if (tone == 1)
                    {
                        // warm: white becomes cream, black becomes dark brown, colours stay recognisable
                        var R = new byte[256]; var G = new byte[256]; var B = new byte[256]; var pc = Paper(1);
                        for (int i = 0; i < 256; i++) { R[i] = (byte)(48 + i * (pc.R - 48) / 255); G[i] = (byte)(38 + i * (pc.G - 38) / 255); B[i] = (byte)(28 + i * (pc.B - 28) / 255); }
                        for (int y = 0; y < h; y++)
                        {
                            byte* p = (byte*)data.Scan0 + (long)y * data.Stride;
                            for (int x = 0; x < w; x++, p += 4) { p[0] = B[p[0]]; p[1] = G[p[1]]; p[2] = R[p[2]]; }
                        }
                    }
                    if (tone == 2)
                    {
                        // night mode: flip brightness but keep colours (red stays red), then soften the contrast
                        if (darkLut == null)
                        {
                            var lut = new byte[256];
                            for (int i = 0; i < 256; i++) lut[i] = (byte)(0x22 + i * (0xD8 - 0x22) / 255);
                            darkLut = lut;
                        }
                        fixed (byte* L = darkLut)
                        {
                            for (int y = 0; y < h; y++)
                            {
                                byte* p = (byte*)data.Scan0 + (long)y * data.Stride;
                                for (int x = 0; x < w; x++, p += 4)
                                {
                                    int bl = p[0], gr = p[1], rd = p[2];
                                    int mx = rd > gr ? (rd > bl ? rd : bl) : (gr > bl ? gr : bl);
                                    int mn = rd < gr ? (rd < bl ? rd : bl) : (gr < bl ? gr : bl);
                                    int shift = 255 - mx - mn;
                                    p[0] = L[bl + shift]; p[1] = L[gr + shift]; p[2] = L[rd + shift];
                                }
                            }
                        }
                    }
                }
                finally { bmp.UnlockBits(data); }
            }
            catch { if (bmp != null) bmp.Dispose(); bmp = null; }
            finally { Pdfium.FPDF_ClosePage(page); }
            return bmp;
        }

        /// <summary>Finds every match of query. Runs on a background thread, takes the lock per page.</summary>
        public List<SearchHit> FindAll(string query, Func<bool> cancelled)
        {
            var res = new List<SearchHit>();
            for (int i = 0; i < PageCount && res.Count < 5000; i++)
            {
                lock (Pdfium.Lock)
                {
                    if (cancelled() || Handle == IntPtr.Zero) return null;
                    IntPtr page = Pdfium.FPDF_LoadPage(Handle, i);
                    if (page == IntPtr.Zero) continue;
                    IntPtr tp = Pdfium.FPDFText_LoadPage(page);
                    if (tp != IntPtr.Zero)
                    {
                        IntPtr sh = Pdfium.FPDFText_FindStart(tp, query, 0, 0);
                        if (sh != IntPtr.Zero)
                        {
                            int sx = (int)(PageSizes[i].Width * S), sy = (int)(PageSizes[i].Height * S);
                            while (Pdfium.FPDFText_FindNext(sh) != 0)
                            {
                                int idx = Pdfium.FPDFText_GetSchResultIndex(sh);
                                int cnt = Pdfium.FPDFText_GetSchCount(sh);
                                int n = Pdfium.FPDFText_CountRects(tp, idx, cnt);
                                var rects = new List<RectangleF>();
                                for (int k = 0; k < n; k++)
                                {
                                    double l, t, r, b;
                                    if (Pdfium.FPDFText_GetRect(tp, k, out l, out t, out r, out b) == 0) continue;
                                    int x1, y1, x2, y2;
                                    Pdfium.FPDF_PageToDevice(page, 0, 0, sx, sy, 0, l, t, out x1, out y1);
                                    Pdfium.FPDF_PageToDevice(page, 0, 0, sx, sy, 0, r, b, out x2, out y2);
                                    float fx = Math.Min(x1, x2) / (float)S, fy = Math.Min(y1, y2) / (float)S;
                                    rects.Add(new RectangleF(fx - 1, fy - 1, Math.Abs(x2 - x1) / (float)S + 2, Math.Abs(y2 - y1) / (float)S + 2));
                                }
                                if (rects.Count > 0) res.Add(new SearchHit { Page = i, Rects = rects.ToArray() });
                            }
                            Pdfium.FPDFText_FindClose(sh);
                        }
                        Pdfium.FPDFText_ClosePage(tp);
                    }
                    Pdfium.FPDF_ClosePage(page);
                }
            }
            return res;
        }

        // ---------- text, links, outline (all take the lock) ----------

        class TextPage { public int Index; public IntPtr Page, Text; }
        readonly List<TextPage> tps = new List<TextPage>();
        const int S = 8;

        TextPage GetTP(int i)
        {
            if (Handle == IntPtr.Zero || i < 0 || i >= PageCount) return null;
            foreach (var t in tps) if (t.Index == i) return t;
            IntPtr page = Pdfium.FPDF_LoadPage(Handle, i);
            if (page == IntPtr.Zero) return null;
            var tp = new TextPage { Index = i, Page = page, Text = Pdfium.FPDFText_LoadPage(page) };
            tps.Add(tp);
            if (tps.Count > 4) { CloseTP(tps[0]); tps.RemoveAt(0); }
            return tp;
        }

        static void CloseTP(TextPage t)
        {
            if (t.Text != IntPtr.Zero) Pdfium.FPDFText_ClosePage(t.Text);
            if (t.Page != IntPtr.Zero) Pdfium.FPDF_ClosePage(t.Page);
        }

        void ToPage(TextPage t, PointF pt, out double px, out double py)
        {
            var sz = PageSizes[t.Index];
            Pdfium.FPDF_DeviceToPage(t.Page, 0, 0, (int)(sz.Width * S), (int)(sz.Height * S), 0, (int)(pt.X * S), (int)(pt.Y * S), out px, out py);
        }

        RectangleF ToDevice(TextPage t, double l, double top, double r, double b)
        {
            var sz = PageSizes[t.Index];
            int sx = (int)(sz.Width * S), sy = (int)(sz.Height * S), x1, y1, x2, y2;
            Pdfium.FPDF_PageToDevice(t.Page, 0, 0, sx, sy, 0, l, top, out x1, out y1);
            Pdfium.FPDF_PageToDevice(t.Page, 0, 0, sx, sy, 0, r, b, out x2, out y2);
            return new RectangleF(Math.Min(x1, x2) / (float)S, Math.Min(y1, y2) / (float)S, Math.Abs(x2 - x1) / (float)S, Math.Abs(y2 - y1) / (float)S);
        }

        /// <summary>Character under a point (page points, top-left origin), or -1.</summary>
        public int CharAt(int i, PointF pt, double tol)
        {
            lock (Pdfium.Lock)
            {
                var t = GetTP(i); if (t == null || t.Text == IntPtr.Zero) return -1;
                double px, py; ToPage(t, pt, out px, out py);
                int c = Pdfium.FPDFText_GetCharIndexAtPos(t.Text, px, py, tol, tol);
                return c >= 0 ? c : -1;
            }
        }

        public int CharCount(int i)
        {
            lock (Pdfium.Lock) { var t = GetTP(i); return t == null || t.Text == IntPtr.Zero ? 0 : Math.Max(0, Pdfium.FPDFText_CountChars(t.Text)); }
        }

        public RectangleF[] RangeRects(int i, int from, int to)
        {
            lock (Pdfium.Lock)
            {
                var t = GetTP(i); if (t == null || t.Text == IntPtr.Zero || to < from) return new RectangleF[0];
                int n = Pdfium.FPDFText_CountRects(t.Text, from, to - from + 1);
                var res = new List<RectangleF>();
                for (int k = 0; k < n; k++)
                {
                    double l, tp, r, b;
                    if (Pdfium.FPDFText_GetRect(t.Text, k, out l, out tp, out r, out b) != 0) res.Add(ToDevice(t, l, tp, r, b));
                }
                return res.ToArray();
            }
        }

        public string Text(int i, int from, int to)
        {
            lock (Pdfium.Lock)
            {
                var t = GetTP(i); if (t == null || t.Text == IntPtr.Zero || to < from) return "";
                int count = to - from + 1;
                var buf = new ushort[count + 1];
                int n = Pdfium.FPDFText_GetText(t.Text, from, count, buf);
                var sb = new System.Text.StringBuilder(count);
                for (int k = 0; k < Math.Max(0, n - 1); k++) if (buf[k] != 0) sb.Append((char)buf[k]);
                return sb.ToString().Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n").Replace("\u0002", "").Replace("\uFFFE", "");
            }
        }

        public void WordAt(int i, int idx, out int a, out int b)
        {
            a = b = idx;
            lock (Pdfium.Lock)
            {
                var t = GetTP(i); if (t == null || t.Text == IntPtr.Zero) return;
                int n = Pdfium.FPDFText_CountChars(t.Text);
                Func<int, bool> word = k => { uint u = Pdfium.FPDFText_GetUnicode(t.Text, k); if (u > 0xFFFF) return true; char c = (char)u; return char.IsLetterOrDigit(c) || c == '\'' || c == '_' || c == '\u2019'; };
                if (!word(idx)) return;
                while (a > 0 && word(a - 1)) a--;
                while (b < n - 1 && word(b + 1)) b++;
            }
        }

        /// <summary>Link under a point: an int (page index) or a string (web address), or null.</summary>
        public object LinkAt(int i, PointF pt)
        {
            lock (Pdfium.Lock)
            {
                var t = GetTP(i); if (t == null) return null;
                double px, py; ToPage(t, pt, out px, out py);
                IntPtr link = Pdfium.FPDFLink_GetLinkAtPoint(t.Page, px, py);
                if (link == IntPtr.Zero) return null;
                IntPtr dest = Pdfium.FPDFLink_GetDest(Handle, link);
                if (dest != IntPtr.Zero) { int p = Pdfium.FPDFDest_GetDestPageIndex(Handle, dest); return p >= 0 ? (object)p : null; }
                IntPtr act = Pdfium.FPDFLink_GetAction(link);
                return ActionTarget(act);
            }
        }

        object ActionTarget(IntPtr act)
        {
            if (act == IntPtr.Zero) return null;
            uint type = Pdfium.FPDFAction_GetType(act);
            if (type == 1)
            {
                IntPtr d = Pdfium.FPDFAction_GetDest(Handle, act);
                if (d == IntPtr.Zero) return null;
                int p = Pdfium.FPDFDest_GetDestPageIndex(Handle, d);
                return p >= 0 ? (object)p : null;
            }
            if (type == 3)
            {
                uint len = Pdfium.FPDFAction_GetURIPath(Handle, act, null, 0);
                if (len == 0 || len > 8192) return null;
                var buf = new byte[len];
                Pdfium.FPDFAction_GetURIPath(Handle, act, buf, len);
                string uri = System.Text.Encoding.ASCII.GetString(buf).TrimEnd('\0').Trim();
                return uri.Length > 0 ? uri : null;
            }
            return null;
        }

        /// <summary>The document's table of contents (bookmarks).</summary>
        public List<FileNode> Outline()
        {
            var res = new List<FileNode>();
            int budget = 3000;
            lock (Pdfium.Lock)
            {
                if (Handle == IntPtr.Zero) return res;
                AddOutline(IntPtr.Zero, res, 0, ref budget, "");
            }
            return res;
        }

        void AddOutline(IntPtr parent, List<FileNode> into, int depth, ref int budget, string prefix)
        {
            if (depth > 10) return;
            IntPtr bm = Pdfium.FPDFBookmark_GetFirstChild(Handle, parent);
            int n = 0;
            while (bm != IntPtr.Zero && budget-- > 0)
            {
                string title = "";
                uint len = Pdfium.FPDFBookmark_GetTitle(bm, null, 0);
                if (len > 2 && len < 4096)
                {
                    var buf = new byte[len];
                    Pdfium.FPDFBookmark_GetTitle(bm, buf, len);
                    title = System.Text.Encoding.Unicode.GetString(buf).TrimEnd('\0').Trim();
                }
                int page = -1;
                IntPtr dest = Pdfium.FPDFBookmark_GetDest(Handle, bm);
                if (dest != IntPtr.Zero) page = Pdfium.FPDFDest_GetDestPageIndex(Handle, dest);
                else { var tgt = ActionTarget(Pdfium.FPDFBookmark_GetAction(bm)); if (tgt is int) page = (int)tgt; }
                string id = prefix + "/" + (n++);
                var node = new FileNode { Name = title.Length > 0 ? title : "(untitled)", Path = id, Page = page, IsOutline = true };
                AddOutline(bm, node.Children, depth + 1, ref budget, id);
                into.Add(node);
                bm = Pdfium.FPDFBookmark_GetNextSibling(Handle, bm);
            }
        }

        public void Dispose()
        {
            lock (Pdfium.Lock)
            {
                foreach (var t in tps) CloseTP(t);
                tps.Clear();
                if (Handle != IntPtr.Zero) { Pdfium.FPDF_CloseDocument(Handle); Handle = IntPtr.Zero; }
                if (access != IntPtr.Zero) { Marshal.FreeHGlobal(access); access = IntPtr.Zero; }
                if (fs != null) { fs.Dispose(); fs = null; }
            }
        }
    }
}
