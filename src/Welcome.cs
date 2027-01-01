using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>The modern Windows folder picker (same as File Explorer), with a fallback.</summary>
    static class FolderPicker
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogCo { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint c, IntPtr spec);
            void SetFileTypeIndex(uint i);
            void GetFileTypeIndex(out uint i);
            void Advise(IntPtr sink, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint fos);
            void GetOptions(out uint fos);
            void SetDefaultFolder(IShellItem si);
            void SetFolder(IShellItem si);
            void GetFolder(out IShellItem si);
            void GetCurrentSelection(out IShellItem si);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem si);
            void AddPlace(IShellItem si, int where);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string ext);
            void Close(int hr);
            void SetClientGuid(ref Guid g);
            void ClearClientData();
            void SetFilter(IntPtr filter);
            void GetResults(out IntPtr items);
            void GetSelectedItems(out IntPtr items);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem si);
            void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
            void GetAttributes(uint mask, out uint attrs);
            void Compare(IShellItem si, uint hint, out int order);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

        public static string Pick(IWin32Window owner, string title, string initial)
        {
            if (Theme.IsWindows)
            {
                try
                {
                    var dlg = (IFileOpenDialog)new FileOpenDialogCo();
                    dlg.SetOptions(0x20 | 0x40 | 0x800 | 0x8); // pick folders, file system only, must exist, no chdir
                    dlg.SetTitle(title);
                    dlg.SetOkButtonLabel(L.T("Add this folder"));
                    if (!string.IsNullOrEmpty(initial) && Directory.Exists(initial))
                    {
                        try { IShellItem si; SHCreateItemFromParsingName(initial, IntPtr.Zero, typeof(IShellItem).GUID, out si); dlg.SetFolder(si); } catch { }
                    }
                    int hr = dlg.Show(owner == null ? IntPtr.Zero : owner.Handle);
                    if (hr != 0) return null; // cancelled
                    IShellItem res; dlg.GetResult(out res);
                    string path; res.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out path);
                    return path;
                }
                catch { /* fall back below */ }
            }
            string picked;
            if (Os.AskFolder(owner as Form, title, initial, out picked)) return picked;
            using (var d = new FolderBrowserDialog { Description = title, ShowNewFolderButton = false })
            {
                if (!string.IsNullOrEmpty(initial)) d.SelectedPath = initial;
                return d.ShowDialog(owner) == DialogResult.OK ? d.SelectedPath : null;
            }
        }
    }

    class FolderSuggestion
    {
        public string Path, Name;
        public int Subjects, Files;
        public double Score;
    }

    /// <summary>Looks around Documents, Desktop, Downloads and OneDrive for folders that look like school folders.</summary>
    static class FolderFinder
    {
        static readonly string[] Keywords =
        {
            "school", "schule", "ecole", "école", "college", "collège", "lycee", "lycée", "uni", "university", "université", "universite",
            "universidad", "escuela", "colegio", "study", "studies", "studying", "études", "etudes", "cours", "courses", "course", "classes",
            "class", "semester", "semestre", "term", "subjects", "matières", "matieres", "homework", "lessons", "lectures", "notes", "bac",
            "grade", "year", "revision", "exam", "exams", "مدرسة", "دراسة", "جامعة", "دروس", "الدروس", "ثانوية", "lise", "okul", "escola", "faculdade"
        };
        static readonly string[] Skip = { "appdata", "node_modules", ".git", "my games", "zoom", "windowspowershell", "custom office templates", "my music", "my pictures", "my videos", "steam", "obs" };
        static readonly string[] Docs = { ".pdf", ".doc", ".docx", ".ppt", ".pptx", ".pps", ".ppsx", ".odt", ".odp", ".rtf", ".xls", ".xlsx" };

        public static void FindAsync(IEnumerable<string> exclude, Action<List<FolderSuggestion>> done)
        {
            var ex = exclude.ToList();
            var t = new Thread(() =>
            {
                List<FolderSuggestion> res;
                try { res = Find(ex); } catch { res = new List<FolderSuggestion>(); }
                done(res);
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            t.Start();
        }

        static bool IsKeyword(string name)
        {
            string n = name.ToLowerInvariant();
            foreach (var k in Keywords)
            {
                if (n == k) return true;
                if (k.Length >= 4 && n.Contains(k)) return true;
            }
            return false;
        }

        static string[] Dirs(string d)
        {
            try
            {
                return Directory.GetDirectories(d).Where(x =>
                {
                    string n = Path.GetFileName(x);
                    if (n.StartsWith(".") || n.StartsWith("$") || Skip.Contains(n.ToLowerInvariant())) return false;
                    try { return (File.GetAttributes(x) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0; } catch { return false; }
                }).Take(80).ToArray();
            }
            catch { return new string[0]; }
        }

        static int CountDocs(string dir, int depth, ref int budget)
        {
            if (budget <= 0) return 0;
            int n = 0;
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    if (--budget <= 0) break;
                    if (Docs.Contains(Path.GetExtension(f).ToLowerInvariant())) n++;
                }
            }
            catch { }
            if (depth > 0) foreach (var d in Dirs(dir)) n += CountDocs(d, depth - 1, ref budget);
            return n;
        }

        static FolderSuggestion Evaluate(string dir, double bonus)
        {
            int subjects = 0, files = 0, budget = 4000;
            foreach (var sub in Dirs(dir).Take(40))
            {
                int c = CountDocs(sub, 2, ref budget);
                if (c > 0) { subjects++; files += c; }
            }
            bool kw = IsKeyword(Path.GetFileName(dir));
            if (subjects < 2 && !(kw && files > 0)) return null;
            return new FolderSuggestion
            {
                Path = dir, Name = Path.GetFileName(dir), Subjects = subjects, Files = files,
                Score = subjects * 3 + Math.Min(files, 200) / 10.0 + (kw ? 25 : 0) + bonus
            };
        }

        static List<FolderSuggestion> Find(List<string> exclude)
        {
            var sw = Stopwatch.StartNew();
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var bases = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(home, "Downloads"),
            };
            foreach (var v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            {
                var od = Environment.GetEnvironmentVariable(v);
                if (string.IsNullOrEmpty(od)) continue;
                bases.Add(od); bases.Add(Path.Combine(od, L.T("Documents"))); bases.Add(Path.Combine(od, "Desktop"));
            }
            bases = bases.Where(b => !string.IsNullOrEmpty(b) && Directory.Exists(b)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var found = new List<FolderSuggestion>();
            foreach (var b in bases)
            {
                if (sw.ElapsedMilliseconds > 5000) break;
                var s = Evaluate(b, -8); if (s != null) found.Add(s);
                foreach (var child in Dirs(b))
                {
                    if (sw.ElapsedMilliseconds > 5000) break;
                    var c = Evaluate(child, 0); if (c != null) found.Add(c);
                    // one level deeper too (e.g. Documents\Uni\Year 2), more of it for school-sounding folders
                    foreach (var gc in Dirs(child).Take(IsKeyword(Path.GetFileName(child)) ? 30 : 12))
                    {
                        if (sw.ElapsedMilliseconds > 5000) break;
                        var x = Evaluate(gc, -2); if (x != null) found.Add(x);
                    }
                }
            }
            var picked = new List<FolderSuggestion>();
            foreach (var f in found.OrderByDescending(f => f.Score))
            {
                Func<string, string, bool> inside = (a, p) => a.StartsWith(p.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                if (exclude.Any(e => string.Equals(e, f.Path, StringComparison.OrdinalIgnoreCase) || inside(f.Path, e))) continue;
                if (picked.Any(p => string.Equals(p.Path, f.Path, StringComparison.OrdinalIgnoreCase) || inside(f.Path, p.Path) || inside(p.Path, f.Path))) continue;
                picked.Add(f);
                if (picked.Count == 4) break;
            }
            return picked;
        }
    }

    class SuggestionCard : Painted
    {
        public readonly FolderSuggestion Item;
        bool hover;
        readonly Font nameFont, smallFont;

        public SuggestionCard(FolderSuggestion s)
        {
            Item = s; Cursor = Cursors.Hand;
            nameFont = Theme.Font(10f, FontStyle.Bold); smallFont = Theme.Font(8.75f);
            Height = Ui.Px(68);
            Ui.SetTip(this, s.Path);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, hover ? Theme.Mix(T.Surface, T.Selected, 0.6f) : T.Surface, r, Ui.Px(10));
            Theme.StrokeRound(g, hover ? T.Accent : T.Border, r, Ui.Px(10));
            var ib = new RectangleF(Ui.Px(12), (Height - Ui.Px(40)) / 2f, Ui.Px(40), Ui.Px(40));
            Theme.FillRound(g, T.Selected, ib, Ui.Px(8));
            Theme.Icon(g, Ico.Folder, RectangleF.Inflate(ib, -Ui.Px(9), -Ui.Px(9)), T.Accent, 2f);
            int addW = Math.Max(Ui.Px(50), Ui.Measure(L.T("Add"), smallFont) + Ui.Px(22));
            int x = Ui.Px(64), w = Width - x - addW - Ui.Px(20);
            Ui.Text(g, Item.Name, nameFont, new Rectangle(x, Ui.Px(10), w, Ui.Px(22)), T.Text);
            Ui.Text(g, L.N("subject", Item.Subjects) + "  \u00B7  " + L.N("file", Item.Files), smallFont, new Rectangle(x, Ui.Px(31), w, Ui.Px(18)), T.TextDim);
            Ui.Text(g, ShortPath(Item.Path), smallFont, new Rectangle(x, Ui.Px(47), w, Ui.Px(16)), Theme.Mix(T.TextDim, T.Surface, 0.3f), TextFormatFlags.PathEllipsis);
            var add = new RectangleF(Width - Ui.Px(12) - addW, (Height - Ui.Px(28)) / 2f, addW, Ui.Px(28));
            Theme.FillRound(g, hover ? T.Accent : T.Selected, add, Ui.Px(14));
            Ui.Text(g, L.T("Add"), smallFont, Rectangle.Round(add), hover ? T.AccentText : T.Accent, TextFormatFlags.HorizontalCenter);
        }

        static string ShortPath(string p)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home) && p.StartsWith(home, StringComparison.OrdinalIgnoreCase)) return "~" + p.Substring(home.Length);
            return p;
        }
    }

    /// <summary>First-run screen: drop zone, folder picker button and suggested folders.</summary>
    class WelcomeView : Painted
    {
        public event Action ChooseFolder, OpenFile, CreateSubject;
        public event Action<string> SuggestionPicked;
        public readonly IconButton ChooseBtn, FileBtn, CreateBtn;
        readonly List<SuggestionCard> cards = new List<SuggestionCard>();
        bool scanning;
        bool dragActive;
        readonly Font titleFont, subFont, bodyFont, smallBold;
        Rectangle col, zone;
        int suggestTop;

        public WelcomeView()
        {
            titleFont = Theme.Font(20f, FontStyle.Bold);
            subFont = Theme.Font(10.5f);
            bodyFont = Theme.Font(9.5f);
            smallBold = Theme.Font(9f, FontStyle.Bold);
            ChooseBtn = new IconButton(Ico.FolderPlus, null, L.T("Choose your school folder")) { Primary = true };
            ChooseBtn.Font = Theme.Font(10f, FontStyle.Bold); ChooseBtn.FitSize(); ChooseBtn.Height = Ui.Px(40); ChooseBtn.Width += Ui.Px(10);
            ChooseBtn.Click += (o, e) => { if (ChooseFolder != null) ChooseFolder(); };
            FileBtn = new IconButton(Ico.File, null, L.T("Open a single file"));
            FileBtn.Click += (o, e) => { if (OpenFile != null) OpenFile(); };
            CreateBtn = new IconButton(Ico.Plus, null, L.T("Start empty: create a subject"));
            CreateBtn.Click += (o, e) => { if (CreateSubject != null) CreateSubject(); };
            Controls.Add(ChooseBtn); Controls.Add(FileBtn); Controls.Add(CreateBtn);
            AllowDrop = true;
        }

        public bool DragActive { get { return dragActive; } set { if (dragActive != value) { dragActive = value; Invalidate(); } } }

        public void StartScan(IEnumerable<string> exclude)
        {
            scanning = true; Invalidate();
            FolderFinder.FindAsync(exclude, res =>
            {
                try { BeginInvoke((Action)(() => ShowSuggestions(res))); } catch { }
            });
        }

        void ShowSuggestions(List<FolderSuggestion> list)
        {
            scanning = false;
            foreach (var c in cards) { Controls.Remove(c); c.Dispose(); }
            cards.Clear();
            foreach (var s in list)
            {
                var c = new SuggestionCard(s);
                c.Click += (o, e) => { if (SuggestionPicked != null) SuggestionPicked(c.Item.Path); };
                cards.Add(c); Controls.Add(c);
            }
            PerformLayout(); Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int w = Math.Min(Ui.Px(680), Width - Ui.Px(48));
            int contentH = Ui.Px(64 + 44 + 30 + 24) + Ui.Px(210) + Ui.Px(24) + (cards.Count > 0 || scanning ? Ui.Px(30) + ((cards.Count + 1) / 2) * Ui.Px(78) : 0) + Ui.Px(70);
            int top = Math.Max(Ui.Px(24), (Height - contentH) / 2);
            col = new Rectangle((Width - w) / 2, top, w, contentH);
            int y = top + Ui.Px(64 + 44 + 30 + 24);
            zone = new Rectangle(col.X, y, w, Ui.Px(210));
            ChooseBtn.Location = new Point(zone.X + (zone.Width - ChooseBtn.Width) / 2, zone.Y + Ui.Px(140));
            y = zone.Bottom + Ui.Px(24);
            suggestTop = y;
            int cw = (w - Ui.Px(12)) / 2;
            for (int i = 0; i < cards.Count; i++)
            {
                cards[i].SetBounds(Ui.Fx(col.X + (i % 2) * (cw + Ui.Px(12)), cw, Width), y + Ui.Px(30) + (i / 2) * Ui.Px(78), cw, Ui.Px(68));
            }
            int after = cards.Count > 0 || scanning ? y + Ui.Px(30) + Math.Max(1, (cards.Count + 1) / 2) * Ui.Px(78) : y;
            int both = CreateBtn.Width + Ui.Px(12) + FileBtn.Width;
            CreateBtn.Location = new Point(Ui.Fx(col.X + (w - both) / 2, CreateBtn.Width, Width), after + Ui.Px(6));
            FileBtn.Location = new Point(Ui.Fx(col.X + (w - both) / 2 + CreateBtn.Width + Ui.Px(12), FileBtn.Width, Width), after + Ui.Px(6));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            int y = col.Y;
            TabStrip.Logo(g, new RectangleF(col.X + (col.Width - Ui.Px(52)) / 2f, y, Ui.Px(52), Ui.Px(52)));
            y += Ui.Px(64);
            Ui.Text(g, L.T("Set up your study shelf"), titleFont, new Rectangle(col.X, y, col.Width, Ui.Px(44)), T.Text, TextFormatFlags.HorizontalCenter);
            y += Ui.Px(44);
            Ui.Block(g, L.T("Pick the folder where you keep your school files. Each folder inside it becomes a subject tab."), subFont, new Rectangle(col.X - Ui.Px(40), y, col.Width + Ui.Px(80), Ui.Px(46)), T.TextDim, TextFormatFlags.HorizontalCenter);

            // drop zone
            var zr = new RectangleF(zone.X + 0.5f, zone.Y + 0.5f, zone.Width - 1, zone.Height - 1);
            Theme.FillRound(g, dragActive ? T.Selected : T.Surface, zr, Ui.Px(14));
            using (var p = Theme.Round(zr, Ui.Px(14)))
            using (var pen = new Pen(dragActive ? T.Accent : Theme.Mix(T.Border, T.TextDim, 0.35f), dragActive ? 2f : 1.5f) { DashPattern = new[] { 4f, 3f } })
                g.DrawPath(pen, p);
            var ic = new RectangleF(zone.X + (zone.Width - Ui.Px(52)) / 2f, zone.Y + Ui.Px(22), Ui.Px(52), Ui.Px(52));
            Theme.FillRound(g, T.Selected, ic, Ui.Px(26));
            Theme.Icon(g, Ico.Drop, RectangleF.Inflate(ic, -Ui.Px(13), -Ui.Px(13)), T.Accent, 2f);
            Ui.Text(g, dragActive ? L.T("Drop it!") : L.T("Drag your school folder here"), Theme.Font(11.5f, FontStyle.Bold), new Rectangle(zone.X, zone.Y + Ui.Px(82), zone.Width, Ui.Px(26)), T.Text, TextFormatFlags.HorizontalCenter);
            Ui.Text(g, L.T("or"), bodyFont, new Rectangle(zone.X, zone.Y + Ui.Px(108), zone.Width, Ui.Px(24)), T.TextDim, TextFormatFlags.HorizontalCenter);

            // suggestions header
            if (scanning || cards.Count > 0)
            {
                Ui.Text(g, scanning ? L.T("LOOKING FOR SCHOOL FOLDERS ON THIS PC\u2026") : L.T("FOUND ON THIS PC"), smallBold, new Rectangle(col.X + Ui.Px(2), suggestTop, col.Width, Ui.Px(22)), T.TextDim);
            }
        }
    }

    /// <summary>Shown over the window while a folder or file is dragged in.</summary>
    class DropOverlay : Painted
    {
        public string Message = L.T("Drop to add");
        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Theme.Current; var g = e.Graphics;
            g.Clear(T.Bg);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            var r = new RectangleF(Ui.Px(20), Ui.Px(20), Width - Ui.Px(40), Height - Ui.Px(40));
            Theme.FillRound(g, T.Selected, r, Ui.Px(18));
            using (var p = Theme.Round(r, Ui.Px(18)))
            using (var pen = new Pen(T.Accent, 2f) { DashPattern = new[] { 5f, 3f } }) g.DrawPath(pen, p);
            var ic = new RectangleF(Width / 2f - Ui.Px(32), Height / 2f - Ui.Px(70), Ui.Px(64), Ui.Px(64));
            Theme.Icon(g, Ico.Drop, ic, T.Accent, 1.6f);
            Ui.Text(g, Message, Theme.Font(14f, FontStyle.Bold), new Rectangle(0, Height / 2 + Ui.Px(6), Width, Ui.Px(34)), T.Text, TextFormatFlags.HorizontalCenter);
            Ui.Text(g, L.T("Folders become subject tabs \u00B7 files open right away"), Theme.Font(10f), new Rectangle(0, Height / 2 + Ui.Px(40), Width, Ui.Px(26)), T.TextDim, TextFormatFlags.HorizontalCenter);
        }
    }
}
