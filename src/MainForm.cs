using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>One subject = one tab.</summary>
    class Subject
    {
        public string Key, Title, Folder;
        public bool TopOnly, IsOpened;
        public PdfView View;
        public string OpenFile, PendingFile;
        public List<FileNode> Nodes = new List<FileNode>();
        public List<FileNode> Outline = new List<FileNode>();
        public List<Note> Notes = new List<Note>();
        public HashSet<string> Expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> OutlineExpanded = new HashSet<string>();
        public bool Filled;
        public string Filter = "";
        public int Count;
    }

    class MainForm : Form, IMessageFilter
    {
        static readonly string[] Supported = { ".pdf", ".doc", ".docx", ".docm", ".dot", ".dotx", ".rtf", ".odt",
            ".ppt", ".pptx", ".pptm", ".pps", ".ppsx", ".pot", ".potx", ".odp", ".xls", ".xlsx", ".xlsm", ".ods" };
        const string OpenedKey = "*opened";
        public static string PipeName { get { return "StudyShelf-" + Environment.UserName.Replace(" ", "_"); } }

        readonly Settings S = new Settings();
        readonly List<string> roots, opened, hidden;
        readonly List<Subject> subjects = new List<Subject>();
        Subject cur;

        // layout
        readonly Bar header, toolbar;
        readonly TabStrip strip;
        readonly IconButton addBtn, fileBtn, gearBtn, sidePlus;
        readonly Panel body, sidebar, card, viewHost;
        readonly Splitter splitter;
        readonly SideHeader sideHead;
        readonly Segmented seg;
        readonly TextField filter;
        readonly FileList files, outline;
        readonly WelcomeView welcome;
        readonly DropOverlay overlay;
        readonly Toast toast;
        readonly NotesList notesList;
        readonly NoteEditor editor;
        readonly SelectionBar selBar;
        IconButton btnNote, exportBtn;
        readonly System.Windows.Forms.Timer noteSave = new System.Windows.Forms.Timer { Interval = 600 };
        Subject noteSubject; // whose notes are waiting to be saved
        Subject undoSubject; Note undoNote;
        readonly HomeView home;
        bool homeOn;
        readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();
        readonly HashSet<string> thumbPending = new HashSet<string>();

        // toolbar
        IconButton btnSidebar, btnBack, btnZoomOut, btnZoom, btnZoomIn, btnFitW, btnFitP, btnNight, btnPrev, btnNext, btnMore;
        TitleLabel title;
        TextField pageField, search;
        TextLabel pageCount, hitLbl;

        readonly System.Windows.Forms.Timer refreshTimer = new System.Windows.Forms.Timer { Interval = 1200 };
        readonly System.Windows.Forms.Timer keyOpenTimer = new System.Windows.Forms.Timer { Interval = 320 };
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        int tone; StudyLog log; PageStrip pages; IconButton btnStar, timerBtn;
        readonly System.Windows.Forms.Timer studyTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        DateTime focusEnd; int focusLen, studyTicks; bool focusDone;
        bool sidebarOn, focusMode, suppress, closing, toastIsConv;
        int sidebarWidth;
        string keyOpenPath, startTab;
        FormWindowState preFocusState;

        public MainForm(string[] args)
        {
            L.Init(S["lang"]);
            using (var g = CreateGraphics()) Ui.S = g.DpiX / 96f;
            Font = Theme.Font(9.5f);
            Text = "StudyShelf";
            try
            {
                if (Os.Win) Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                else using (var ico = GetType().Assembly.GetManifestResourceStream("app.ico")) Icon = new Icon(ico, 48, 48);
            }
            catch { }
            AllowDrop = true;
            KeyPreview = true;

            Converter.CacheDir = Path.Combine(S.Dir, "Converted");
            NoteStore.Dir = Path.Combine(S.Dir, "Notes");
            roots = S.GetList("root.").Where(Directory.Exists).ToList();
            opened = S.GetList("opened.").Where(File.Exists).ToList();
            hidden = S.GetList("hidden.");
            sidebarOn = S.GetBool("sidebar", true);
            tone = Math.Max(0, Math.Min(2, S.GetInt("tone", S.GetBool("dark", false) ? 2 : 0)));
            log = new StudyLog(S);
            sidebarWidth = Math.Max(Ui.Px(200), S.GetInt("sidebarWidth", Ui.Px(290)));
            Theme.SetAccent(S.GetInt("accent", 0));
            Theme.Apply(S["theme"] ?? "system");
            startTab = S["tab"];

            // ---------- header ----------
            header = new Bar { Dock = DockStyle.Top, Height = Ui.Px(54), Padding = new Padding(0, 0, Ui.Px(12), 0), Gap = Ui.Px(6), FillFullHeight = true };
            strip = new TabStrip();
            strip.SelectedChanged += (o, e) => { if (suppress) return; if (strip.SelectedIndex <= 0) ShowHome(); else SelectSubject(strip.SelectedIndex - 1); };
            strip.ItemContext += (i, p) => ShowSubjectMenu(i - 1, p, strip);
            addBtn = new IconButton(Ico.FolderPlus, L.T("New subject or folder"));
            addBtn.Click += (o, e) => ShowFolderMenu();
            fileBtn = new IconButton(Ico.FilePlus, L.T("Add files"));
            fileBtn.Click += (o, e) => ShowFileMenu();
            gearBtn = new IconButton(Ico.Gear, L.T("Settings and more"));
            gearBtn.Click += (o, e) => ShowSettingsMenu();
            header.SetFill(strip);
            timerBtn = new IconButton(Ico.Timer, L.T("Focus timer"));
            timerBtn.Click += (o, e) => ShowTimerMenu();
            header.AddRight(gearBtn, timerBtn, new Sep(), fileBtn, addBtn);
            studyTimer.Tick += (o, e) => StudyTick();
            studyTimer.Start();

            // ---------- sidebar ----------
            sidebar = new Panel { Dock = L.Rtl ? DockStyle.Right : DockStyle.Left, Width = sidebarWidth };
            sideHead = new SideHeader();
            seg = new Segmented(new[] { L.T("Files"), L.T("Contents"), L.T("Pages"), L.T("Notes") }, new[] { Ico.File, Ico.List, Ico.Pages, Ico.Note });
            pages = new PageStrip { Visible = false };
            pages.PageChosen += p => { if (V != null) { V.GoToPage(p); FocusView(); } };
            seg.Changed += (o, e) => ShowSideMode();
            filter = new TextField(L.T("Filter files\u2026") + "  (Ctrl+L)");
            filter.Box.TextChanged += (o, e) => { if (!suppress && cur != null) { cur.Filter = filter.Text.Trim(); FillFiles(cur, true); } };
            filter.Box.KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Enter) { files.Focus(); e.SuppressKeyPress = true; if (e.KeyCode == Keys.Enter) { var f = files.FirstFile(); if (f != null) OpenIn(cur, f.Path); } }
                else if (e.KeyCode == Keys.Escape) { filter.Text = ""; e.SuppressKeyPress = true; }
            };
            files = new FileList();
            files.FileActivated += (path, kb) =>
            {
                if (cur == null) return;
                if (kb) { keyOpenPath = path; keyOpenTimer.Stop(); keyOpenTimer.Start(); }
                else if (path != cur.OpenFile || cur.View.Doc == null) OpenIn(cur, path);
            };
            files.NodeContext += (n, p) => ShowNodeMenu(n, p);
            files.Progress = Progress;
            files.Starred = IsStarred;
            outline = new FileList { Visible = false };
            outline.OutlineActivated += n => { if (cur != null && n.Page >= 0) { cur.View.GoToPage(n.Page); cur.View.Focus(); } };
            sidePlus = new IconButton(Ico.Plus, L.T("Add files or a new folder to this subject"));
            sidePlus.Click += (o, e) => ShowSidebarPlusMenu();
            files.AcceptDrops = true;
            files.FilesDropped += (items, target) =>
            {
                if (cur == null) return;
                if (cur.IsOpened) { foreach (var f in items) OpenExternal(f); return; }
                CopyInto(target != null ? target.Path : cur.Folder, items, cur);
            };
            files.EmptyContext += p =>
            {
                if (cur == null || cur.IsOpened) return;
                var m = Menus.New();
                m.Items.Add(Menus.Item(L.T("Add files\u2026"), () => AddFilesDialog(cur, cur.Folder)));
                m.Items.Add(Menus.Item(L.T("New folder\u2026"), () => NewFolder(cur, cur.Folder)));
                Menus.Style(m); m.Show(files, p);
            };
            notesList = new NotesList { Visible = false };
            notesList.NoteChosen += n => { if (V != null) { V.ScrollToNote(n); V.Focus(); } };
            notesList.NoteContext += (n, p) => ShowNoteMenu(n, notesList, p);
            exportBtn = new IconButton(Ico.Save, L.T("Save your notes as a PDF copy or a text file"), L.T("Export notes\u2026")) { Outline = true, Visible = false };
            exportBtn.Click += (o, e) => ShowExportMenu(exportBtn, new Point(L.Rtl ? exportBtn.Width : 0, exportBtn.Height + Ui.Px(4)));
            sidebar.Controls.AddRange(new Control[] { sideHead, sidePlus, seg, filter, exportBtn, files, outline, pages, notesList });
            sidebar.Layout += (o, e) => LayoutSidebar();
            splitter = new Splitter { Dock = L.Rtl ? DockStyle.Right : DockStyle.Left, Width = Ui.Px(6), MinSize = Ui.Px(200), MinExtra = Ui.Px(360) };
            splitter.SplitterMoved += (o, e) => { sidebarWidth = sidebar.Width; };

            // ---------- reader card ----------
            card = new Panel { Dock = DockStyle.Fill };
            toolbar = new Bar { Dock = DockStyle.Top, Height = Ui.Px(52), Padding = new Padding(Ui.Px(8), 0, Ui.Px(8), 0), Gap = Ui.Px(2), BottomLine = true };
            BuildToolbar();
            viewHost = new Panel { Dock = DockStyle.Fill };
            toast = new Toast();
            viewHost.Controls.Add(toast);
            editor = new NoteEditor();
            editor.Changed += n => { var s = editor.Tag as Subject; if (s != null) NotesChanged(s); };
            editor.DeleteRequested += n => DeleteNote(editor.Tag as Subject, n);
            editor.Closed += n =>
            {
                var s = editor.Tag as Subject;
                if (s == null) return;
                if (!n.IsHighlight && n.Text.Trim().Length == 0) { s.Notes.Remove(n); } // empty sticky note: discard
                NotesChanged(s); FlushNotes();
                if (s.View != null) s.View.Focus();
            };
            selBar = new SelectionBar();
            selBar.Highlight += c => DoHighlight(c, false);
            selBar.NoteClicked += () => DoHighlight(0, true);
            selBar.CopyClicked += () => { if (V != null) V.CopySelection(); selBar.Visible = false; };
            selBar.TranslateClicked += () => Translate(null);
            viewHost.Controls.Add(editor);
            viewHost.Controls.Add(selBar);
            noteSave.Tick += (o, e) => FlushNotes();
            viewHost.Resize += (o, e) => toast.Reposition();
            card.Controls.Add(viewHost);
            card.Controls.Add(toolbar);
            card.Resize += (o, e) => RoundCard();

            body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Ui.Px(L.Rtl ? 10 : 4), 0, Ui.Px(L.Rtl ? 4 : 10), Ui.Px(10)) };
            body.Controls.Add(card);
            body.Controls.Add(splitter);
            body.Controls.Add(sidebar);

            welcome = new WelcomeView { Visible = false };
            welcome.ChooseFolder += AddRootDialog;
            welcome.OpenFile += OpenFileDialogAndShow;
            welcome.CreateSubject += NewSubjectDialog;
            welcome.SuggestionPicked += p => AddRoot(p);
            welcome.DragEnter += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.Copy; welcome.DragActive = true; } };
            welcome.DragLeave += (o, e) => welcome.DragActive = false;
            welcome.DragDrop += (o, e) => { welcome.DragActive = false; HandleDrop(e); };
            overlay = new DropOverlay { Visible = false, AllowDrop = true };
            overlay.DragEnter += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            overlay.DragLeave += (o, e) => overlay.Visible = false;
            overlay.DragDrop += (o, e) => { overlay.Visible = false; HandleDrop(e); };
            home = new HomeView { Visible = false };
            home.Thumb = ThumbFor;
            home.FindFile += FindAnyFile;
            home.Log = log;
            home.OpenRecent += r => OpenExternal(r.Path);
            home.RecentContext += (r, p) =>
            {
                var m = Menus.New();
                m.Items.Add(Menus.Item(L.T("Open"), () => OpenExternal(r.Path)));
                m.Items.Add(Menus.Item(IsStarred(r.Path) ? L.T("Remove star") : L.T("Add star"), () => ToggleStar(r.Path)));
                m.Items.Add(Menus.Item(L.T("Show in File Explorer"), () => Os.Reveal(r.Path)));
                if (S["seen." + r.Path] != null) m.Items.Add(Menus.Item(L.T("Remove from Continue reading"), () => { S["seen." + r.Path] = null; S.Save(); BuildHome(); }));
                Menus.Style(m); m.Show(home, p);
            };
            home.OpenSubject += i => SelectSubject(i);
            home.SubjectContext += (i, p) => ShowSubjectMenu(i, p, home);
            home.RootContext += (root, p) =>
            {
                var m = Menus.New();
                m.Items.Add(Menus.Item(L.T("Open in File Explorer"), () => Shell(root)));
                m.Items.Add(Menus.Item(L.T("Remove from StudyShelf"), () => RemoveRoot(root)));
                Menus.Style(m); m.Show(home, new Point(L.Rtl ? p.X : p.X - m.PreferredSize.Width, p.Y), ToolStripDropDownDirection.BelowRight);
            };
            home.AddFolder += AddRootDialog;
            body.Controls.Add(home);
            body.Controls.Add(welcome);
            body.Controls.Add(overlay);
            body.Resize += (o, e) => { welcome.Bounds = body.ClientRectangle; overlay.Bounds = body.ClientRectangle; home.Bounds = HomeBounds(); };

            Controls.Add(body);
            Controls.Add(header);

            refreshTimer.Tick += (o, e) => { refreshTimer.Stop(); RefreshLibrary(); };
            keyOpenTimer.Tick += (o, e) => { keyOpenTimer.Stop(); if (cur != null && keyOpenPath != null && keyOpenPath != cur.OpenFile) OpenIn(cur, keyOpenPath); };
            Converter.Status += msg => { try { BeginInvoke((Action)(() => ConvStatus(msg))); } catch { } };
            Theme.Changed += ApplyTheme;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnSystemPrefs;

            // window placement
            StartPosition = FormStartPosition.Manual;
            var wa = Screen.PrimaryScreen.WorkingArea;
            var b = new Rectangle(S.GetInt("win.x", wa.X + wa.Width / 12), S.GetInt("win.y", wa.Y + wa.Height / 14),
                                  S.GetInt("win.w", wa.Width * 10 / 12), S.GetInt("win.h", wa.Height * 12 / 14));
            if (!Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(b))) b = new Rectangle(wa.X + 40, wa.Y + 40, wa.Width * 8 / 10, wa.Height * 8 / 10);
            Bounds = b;
            if (S.GetBool("win.max", false)) WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(Ui.Px(760), Ui.Px(480)); Application.AddMessageFilter(this);

            SetSidebar(sidebarOn);
            ApplyTheme();
            RefreshLibrary();
            foreach (var a in args) OpenExternal(a);
            HandleCreated += (o, e) => { Theme.TitleBar(this); if (Os.Win) StartPipeServer(); };
            if (!Os.Win) Load += (o, e) => StartPipeServer(); // on Mono the handle already exists here
        }

        // ======================= building =======================

        void BuildToolbar()
        {
            btnSidebar = new IconButton(Ico.Sidebar, L.T("Show / hide the file list") + " (Ctrl+B)");
            btnSidebar.Click += (o, e) => SetSidebar(!sidebarOn);
            btnBack = new IconButton(Ico.Back, L.T("Go back") + " (Alt+\u2190)") { Visible = false };
            btnBack.Click += (o, e) => { if (V != null) V.GoBack(); UpdateUi(); };
            title = new TitleLabel();
            btnStar = new IconButton(Ico.Star, L.T("Star this file to keep it on Home")) { Visible = false };
            btnStar.Click += (o, e) => { if (cur != null && cur.OpenFile != null) ToggleStar(cur.OpenFile); };

            pageField = new TextField("") { HasIcon = false, Clearable = false, Center = true, Width = Ui.Px(48) };
            Ui.SetTip(pageField.Box, L.T("Go to page") + " (Ctrl+G)");
            pageField.Box.KeyDown += (o, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                int p; if (int.TryParse(pageField.Text, out p) && V != null) V.GoToPage(p - 1);
                FocusView(); e.SuppressKeyPress = true;
            };
            pageField.Box.LostFocus += (o, e) => UpdatePageUi();
            pageCount = new TextLabel { MinWidth = Ui.Px(36) };

            btnZoomOut = new IconButton(Ico.Minus, L.T("Zoom out") + " (Ctrl+\u2212)");
            btnZoomOut.Click += (o, e) => { if (V != null) V.ZoomStep(-1); };
            btnZoom = new IconButton(Ico.Search, L.T("Zoom options"), "100%") { ShowIcon = false, DropArrow = true };
            btnZoom.FitSize();
            btnZoom.Click += (o, e) => ShowZoomMenu();
            btnZoomIn = new IconButton(Ico.Plus, L.T("Zoom in") + " (Ctrl++)");
            btnZoomIn.Click += (o, e) => { if (V != null) V.ZoomStep(1); };
            btnFitW = new IconButton(Ico.FitWidth, L.T("Fit width") + " (Ctrl+0)");
            btnFitW.Click += (o, e) => { if (V != null) { V.SetFit(FitMode.Width); S["fit"] = "width"; } };
            btnFitP = new IconButton(Ico.FitPage, L.T("Fit page") + " (Ctrl+9)");
            btnFitP.Click += (o, e) => { if (V != null) { V.SetFit(FitMode.Page); S["fit"] = "page"; } };
            btnNote = new IconButton(Ico.Note, L.T("Add a note: click this, then click anywhere on the page (Ctrl+Shift+M).\nTo highlight, just select text."));
            btnNote.Click += (o, e) =>
            {
                if (V == null || V.Doc == null) return;
                V.NoteMode = !V.NoteMode; btnNote.Toggled = V.NoteMode; btnNote.Invalidate();
                if (V.NoteMode) ShowToast(L.T("Click where you want the note"), 2500);
                V.Focus();
            };
            btnNight = new IconButton(Ico.Moon, L.T("Page colour: white, warm, night") + " (Ctrl+D)");
            btnNight.Click += (o, e) =>
            {
                var m = Menus.New();
                AddToneItems(m.Items);
                Menus.Style(m); Menus.Under(m, btnNight, btnNight.ClientRectangle, false);
            };

            search = new TextField(L.T("Find in document")) { Width = Ui.Px(170) };
            search.Box.KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Enter) { DoSearch(e.Shift ? -1 : 1); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { search.Text = ""; if (V != null) V.Search(""); FocusView(); e.SuppressKeyPress = true; }
            };
            search.Box.TextChanged += (o, e) => { if (search.Text.Length == 0 && V != null && !string.IsNullOrEmpty(V.Query)) V.Search(""); };
            hitLbl = new TextLabel(8.75f);
            btnPrev = new IconButton(Ico.ChevronUp, L.T("Previous match") + " (Shift+F3)");
            btnPrev.Click += (o, e) => DoSearch(-1);
            btnNext = new IconButton(Ico.ChevronDown, L.T("Next match") + " (F3)");
            btnNext.Click += (o, e) => DoSearch(1);
            btnMore = new IconButton(Ico.More, L.T("More: print, save, open in its program\u2026"));
            btnMore.Click += (o, e) => ShowMoreMenu();

            toolbar.AddLeft(btnSidebar, btnBack, btnStar);
            toolbar.SetFill(title);
            // listed right-to-left
            toolbar.AddRight(btnMore, new Sep(), btnNext, btnPrev, hitLbl, search, new Sep(), btnNight, btnNote, btnFitP, btnFitW, new Sep(),
                             btnZoomIn, btnZoom, btnZoomOut, new Sep(), pageCount, pageField);
        }

        void LayoutSidebar()
        {
            int w = sidebar.ClientSize.Width, h = sidebar.ClientSize.Height;
            int pad = Ui.Px(12), y = Ui.Px(6);
            sideHead.SetBounds(Ui.Fx(pad, w - 2 * pad - Ui.Px(36), w), y, w - 2 * pad - Ui.Px(36), Ui.Px(52));
            sidePlus.Location = new Point(Ui.Fx(w - pad - sidePlus.Width, sidePlus.Width, w), y + Ui.Px(4));
            sidePlus.Visible = cur != null && !cur.IsOpened;
            y += Ui.Px(56);
            seg.SetBounds(pad, y, w - 2 * pad, Ui.Px(32)); y += Ui.Px(40);
            filter.Visible = seg.Selected == 0;
            exportBtn.Visible = seg.Selected == 3 && cur != null && cur.Notes.Count > 0;
            if (seg.Selected == 0) { filter.SetBounds(pad, y, w - 2 * pad, Ui.Px(32)); y += Ui.Px(38); }
            else if (exportBtn.Visible) { exportBtn.Location = new Point(Ui.Fx(pad, exportBtn.Width, w), y); y += Ui.Px(40); }
            files.SetBounds(Ui.Px(4), y, w - Ui.Px(8), Math.Max(10, h - y - Ui.Px(4)));
            outline.SetBounds(Ui.Px(4), y, w - Ui.Px(8), Math.Max(10, h - y - Ui.Px(4)));
            notesList.SetBounds(Ui.Px(4), y, w - Ui.Px(8), Math.Max(10, h - y - Ui.Px(4)));
            pages.SetBounds(Ui.Px(4), y, w - Ui.Px(8), Math.Max(10, h - y - Ui.Px(4)));
        }

        void RoundCard()
        {
            if (focusMode) { card.Region = null; return; }
            if (card.Width < Ui.Px(40) || card.Height < Ui.Px(40)) return; // minimized
            using (var p = Theme.Round(new RectangleF(0, 0, card.Width, card.Height), Ui.Px(10))) card.Region = new Region(p);
        }

        void ApplyTheme()
        {
            var T = Theme.Current;
            BackColor = T.Bg;
            header.BackColor = body.BackColor = sidebar.BackColor = splitter.BackColor = T.Bg;
            files.BackColor = outline.BackColor = notesList.BackColor = pages.BackColor = T.Bg;
            card.BackColor = toolbar.BackColor = T.Surface;
            viewHost.BackColor = T.Content;
            filter.ApplyTheme(); search.ApplyTheme(); pageField.ApplyTheme();
            Theme.TitleBar(this);
            Theme.Scrollbars(files); Theme.Scrollbars(outline); Theme.Scrollbars(pages);
            foreach (var s in subjects) if (s.View != null) { Theme.Scrollbars(s.View); s.View.Invalidate(); }
            InvalidateAll(this);
        }

        static void InvalidateAll(Control c)
        {
            c.Invalidate();
            foreach (Control k in c.Controls) InvalidateAll(k);
        }

        void OnSystemPrefs(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        {
            if (Theme.Mode != "system") return;
            try { BeginInvoke((Action)(() => { bool dark = Theme.SystemIsDark(); if (dark != Theme.Current.Dark) Theme.Apply("system"); })); } catch { }
        }

        PdfView V { get { return cur == null ? null : cur.View; } }

        // ======================= library =======================

        static bool IsHidden(string path)
        {
            string n = Path.GetFileName(path);
            if (n.StartsWith(".") || n.StartsWith("~$") || n.StartsWith("$")) return true;
            try { var a = File.GetAttributes(path); return (a & (FileAttributes.Hidden | FileAttributes.System)) != 0; } catch { return true; }
        }

        static bool IsSupported(string path) { return Supported.Contains(Path.GetExtension(path).ToLowerInvariant()); }
        static string[] SafeFiles(string dir) { try { return Directory.GetFiles(dir); } catch { return new string[0]; } }
        static string[] SafeDirs(string dir) { try { return Directory.GetDirectories(dir); } catch { return new string[0]; } }

        Color ColorOf(Subject s)
        {
            int i = S.GetInt("color." + s.Key, -1);
            if (i < 0) { int h = 0; foreach (char c in s.Title.ToLowerInvariant()) h = h * 31 + c; i = Math.Abs(h) % Theme.SubjectColors.Length; }
            return Theme.SubjectColors[i % Theme.SubjectColors.Length];
        }

        void RefreshLibrary()
        {
            if (closing) return;
            var wanted = new List<Tuple<string, string, string, bool>>();
            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) continue;
                string rootName = Path.GetFileName(root.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(rootName)) rootName = root;
                var subs = SafeDirs(root).Where(d => !IsHidden(d)).OrderBy(d => Path.GetFileName(d), NaturalComparer.Instance).ToList();
                bool topFiles = SafeFiles(root).Any(f => IsSupported(f) && !IsHidden(f));
                if (topFiles || subs.Count == 0) { titles.Add(rootName); wanted.Add(Tuple.Create(root + "|top", rootName, root, subs.Count > 0)); }
                foreach (var d in subs)
                {
                    string t = Path.GetFileName(d);
                    if (!titles.Add(t)) t = t + " \u00B7 " + rootName;
                    wanted.Add(Tuple.Create(d, t, d, false));
                }
            }
            opened.RemoveAll(f => !File.Exists(f));
            if (opened.Count > 0) wanted.Add(Tuple.Create(OpenedKey, L.T("Opened files"), (string)null, false));
            wanted.RemoveAll(w => hidden.Contains(w.Item1, StringComparer.OrdinalIgnoreCase));

            var existing = subjects.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
            var list = new List<Subject>();
            foreach (var w in wanted)
            {
                Subject s;
                if (!existing.TryGetValue(w.Item1, out s))
                {
                    s = new Subject { Key = w.Item1, Folder = w.Item3, TopOnly = w.Item4, IsOpened = w.Item1 == OpenedKey, PendingFile = S["open." + w.Item1] };
                }
                s.Title = w.Item2; s.TopOnly = w.Item4;
                BuildNodes(s);
                list.Add(s);
            }
            foreach (var old in subjects.Where(x => !list.Contains(x)).ToList())
            {
                if (old.View != null) { viewHost.Controls.Remove(old.View); old.View.Dispose(); old.View = null; }
                if (old == cur) cur = null;
            }
            subjects.Clear(); subjects.AddRange(list);

            suppress = true;
            var items = new List<TabStrip.Item> { new TabStrip.Item { Key = "*home", Title = L.T("Home"), IsHome = true } };
            items.AddRange(subjects.Select(x => new TabStrip.Item { Key = x.Key, Title = x.Title, Count = x.Count, Color = ColorOf(x) }));
            strip.SetItems(items, homeOn || cur == null ? 0 : subjects.IndexOf(cur) + 1);
            suppress = false;

            bool empty = subjects.Count == 0;
            welcome.Visible = empty;
            if (empty) { home.Visible = false; homeOn = false; welcome.Bounds = body.ClientRectangle; welcome.BringToFront(); welcome.StartScan(roots); }
            SetupWatchers();
            if (S.GetBool("autoConvert", false)) foreach (var s in subjects) ConvertAll(s, false);
            if (homeOn && !empty) BuildHome();
            else if (cur == null && subjects.Count > 0)
            {
                int si = startTab == null ? -1 : subjects.FindIndex(x => string.Equals(x.Key, startTab, StringComparison.OrdinalIgnoreCase));
                startTab = null;
                if (si >= 0) SelectSubject(si); else ShowHome();
            }
            else if (cur != null) { ShowSubjectInfo(); FillFiles(cur, false); }
            UpdateUi();
        }

        void BuildNodes(Subject s)
        {
            int count = 0;
            var nodes = new List<FileNode>();
            if (s.IsOpened) foreach (var f in opened) { nodes.Add(FileNodeOf(f)); count++; }
            else AddDir(nodes, s.Folder, !s.TopOnly, ref count, 0);
            s.Nodes = nodes; s.Count = count;
            if (!s.Filled)
            {
                // first time: open folders (all of them if there are only a few)
                var folders = new List<FileNode>();
                Action<List<FileNode>> walk = null;
                walk = l => { foreach (var n in l) if (n.IsFolder) { folders.Add(n); walk(n.Children); } };
                walk(nodes);
                foreach (var f in folders.Count <= 12 ? folders : nodes.Where(n => n.IsFolder).ToList()) s.Expanded.Add(f.Path);
                s.Filled = true;
            }
        }

        static FileNode FileNodeOf(string f) { return new FileNode { Name = Path.GetFileNameWithoutExtension(f), Path = f }; }

        static bool AddDir(List<FileNode> into, string dir, bool recurse, ref int count, int depth)
        {
            bool any = false;
            if (recurse && depth < 8)
                foreach (var d in SafeDirs(dir).Where(x => !IsHidden(x)).OrderBy(x => Path.GetFileName(x), NaturalComparer.Instance))
                {
                    var n = new FileNode { Name = Path.GetFileName(d), Path = d, IsFolder = true };
                    AddDir(n.Children, d, true, ref count, depth + 1);
                    into.Add(n); any = true; // empty folders show too, so new ones can be filled
                }
            foreach (var f in SafeFiles(dir).Where(x => IsSupported(x) && !IsHidden(x)).OrderBy(x => Path.GetFileName(x), NaturalComparer.Instance))
            {
                into.Add(FileNodeOf(f)); count++; any = true;
            }
            return any;
        }

        static List<FileNode> FilterNodes(List<FileNode> nodes, string q, HashSet<string> openAll)
        {
            var res = new List<FileNode>();
            foreach (var n in nodes)
            {
                if (n.IsFolder)
                {
                    var kids = FilterNodes(n.Children, q, openAll);
                    if (kids.Count > 0) { res.Add(new FileNode { Name = n.Name, Path = n.Path, IsFolder = true, Children = kids }); openAll.Add(n.Path); }
                }
                else if (Path.GetFileName(n.Path).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) res.Add(n);
            }
            return res;
        }

        void FillFiles(Subject s, bool keepScroll)
        {
            if (s != cur) return;
            files.OpenPath = s.OpenFile;
            string empty = s.Count == 0 ? L.T("No PDF, Word or PowerPoint files in this folder yet.\nFiles you add to it will show up here.") : L.F("No files match \u201C{0}\u201D", s.Filter);
            if (s.Filter.Length > 0)
            {
                var exp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                files.SetData(FilterNodes(s.Nodes, s.Filter, exp), exp, s.OpenFile, empty);
            }
            else files.SetData(s.Nodes, s.Expanded, s.OpenFile, empty);
        }

        void FillOutline(Subject s)
        {
            if (s != cur) return;
            outline.SetData(s.Outline, s.OutlineExpanded, null, s.View == null || s.View.Doc == null ? L.T("Open a file to see its contents.") : L.T("This document has no table of contents."));
            seg.Enabled2[1] = true;
            seg.Invalidate();
        }

        void ShowSubjectInfo()
        {
            sidePlus.Visible = cur != null && !cur.IsOpened;
            files.DropHint = cur == null ? "" : cur.IsOpened ? L.T("Drop to open") : L.F("Drop to add to \u201C{0}\u201D", cur.Title);
            if (cur == null) { sideHead.Set("", "", Color.Gray); return; }
            string where = cur.IsOpened ? L.T("Files you opened directly") : L.Rtl ? "\u202A" + Os.Short(cur.Folder) + "\u202C" : Os.Short(cur.Folder);
            sideHead.Set(cur.Title, L.N("file", cur.Count) + "  \u00B7  " + where, ColorOf(cur));
        }

        void ShowSideMode()
        {
            files.Visible = seg.Selected == 0;
            outline.Visible = seg.Selected == 1;
            pages.Visible = seg.Selected == 2;
            notesList.Visible = seg.Selected == 3;
            FillPages();
            if (cur != null && seg.Selected == 1) FillOutline(cur);
            if (seg.Selected == 3) FillNotes();
            LayoutSidebar();
        }

        // ======================= notes =======================

        void FillNotes()
        {
            var s = cur;
            int n = s == null || homeOn ? 0 : s.Notes.Count;
            seg.Badge[3] = n;
            seg.Invalidate();
            notesList.BackColor = Theme.Current.Bg;
            notesList.SetNotes(s == null ? null : s.Notes, s == null || s.View == null || s.View.Doc == null
                ? L.T("Open a file to see its notes.")
                : L.T("No notes yet.\n\nSelect text to highlight it, or use the note button in the toolbar to stick a note anywhere on the page."));
            if (seg.Selected == 3) LayoutSidebar(); else if (seg.Selected == 2) FillPages();
        }

        void NotesChanged(Subject s)
        {
            noteSubject = s;
            noteSave.Stop(); noteSave.Start();
            if (s.View != null) s.View.Invalidate();
            if (s == cur) FillNotes();
        }

        void FlushNotes()
        {
            noteSave.Stop();
            var s = noteSubject; noteSubject = null;
            if (s != null && s.OpenFile != null) NoteStore.Save(s.OpenFile, s.Notes);
        }

        void OpenEditor(Subject s, Note n, Point at)
        {
            selBar.Visible = false;
            if (editor.Visible && editor.Current != n) editor.Close();
            editor.Tag = s;
            editor.Open(n, at, viewHost.ClientSize);
        }

        void CloseFloating()
        {
            selBar.Visible = false;
            if (editor.Visible) editor.Close();
        }

        void PlaceNote(Subject s, int page, PointF pt, Point at)
        {
            if (s.View == null || s.View.Doc == null) return;
            var n = new Note { Id = Guid.NewGuid().ToString("N"), Page = page, Kind = "note", X = Math.Max(0, pt.X - 6), Y = Math.Max(0, pt.Y - 6), Color = 0, Created = DateTime.UtcNow.Ticks, Modified = DateTime.UtcNow.Ticks };
            s.Notes.Add(n);
            s.View.Notes = s.Notes;
            NotesChanged(s);
            btnNote.Toggled = false; btnNote.Invalidate();
            OpenEditor(s, n, new Point(at.X, at.Y + Ui.Px(20)));
        }

        void DoHighlight(int color, bool withNote)
        {
            var s = cur;
            if (s == null || V == null || !V.HasSelection) return;
            V.Notes = s.Notes;
            var n = V.HighlightSelection(color);
            selBar.Visible = false;
            if (n == null) return;
            NotesChanged(s);
            if (withNote) { var r = V.ClientOfNote(n); OpenEditor(s, n, new Point(r.X, r.Bottom)); }
        }

        void DeleteNote(Subject s, Note n)
        {
            if (s == null || n == null) return;
            if (editor.Visible && editor.Current == n) { editor.Visible = false; editor.Current = null; }
            s.Notes.Remove(n);
            undoSubject = s; undoNote = n;
            NotesChanged(s);
            ShowToast((n.IsHighlight ? L.T("Highlight removed") : L.T("Note deleted")) + "  \u00B7  " + L.T("Ctrl+Z to undo"), 4000);
        }

        void UndoDelete()
        {
            if (undoNote == null || undoSubject == null || !subjects.Contains(undoSubject)) return;
            undoSubject.Notes.Add(undoNote);
            if (undoSubject.View != null) undoSubject.View.Notes = undoSubject.Notes;
            NotesChanged(undoSubject);
            ShowToast(L.T("Restored"), 1500);
            undoNote = null; undoSubject = null;
        }

        void ShowSelectionBar(PdfView v)
        {
            if (v != V || !v.HasSelection) { selBar.Visible = false; return; }
            var b = v.SelectionClientBounds();
            if (!b.HasValue) { selBar.Visible = false; return; }
            int x = b.Value.X + b.Value.Width / 2 - selBar.Width / 2;
            int y = b.Value.Top - selBar.Height - Ui.Px(10);
            if (y < Ui.Px(6)) y = b.Value.Bottom + Ui.Px(10);
            x = Math.Max(Ui.Px(6), Math.Min(viewHost.ClientSize.Width - selBar.Width - Ui.Px(6), x));
            y = Math.Max(Ui.Px(6), Math.Min(viewHost.ClientSize.Height - selBar.Height - Ui.Px(6), y));
            selBar.Location = new Point(x, y);
            selBar.Visible = true; selBar.BringToFront();
        }

        void ShowNoteMenu(Note n, Control owner, Point at)
        {
            var s = cur;
            var m = Menus.New();
            m.Items.Add(Menus.Item(L.T("Go to it"), () => { if (V != null) V.ScrollToNote(n); }));
            m.Items.Add(Menus.Item(n.Text.Trim().Length > 0 ? L.T("Edit note") : L.T("Add a note"), () =>
            {
                if (V == null) return;
                V.ScrollToNote(n);
                var r = V.ClientOfNote(n); OpenEditor(s, n, new Point(r.X, r.Bottom));
            }));
            var col = new ToolStripMenuItem(L.T("Colour"));
            for (int i = 0; i < Note.Colors.Length; i++)
            {
                int ci = i;
                var dot = new Bitmap(Ui.Px(14), Ui.Px(14));
                using (var g = Graphics.FromImage(dot)) { Ui.Smooth(g); using (var b = new SolidBrush(Note.Colors[i])) g.FillEllipse(b, 1, 1, dot.Width - 2, dot.Height - 2); }
                col.DropDownItems.Add(new ToolStripMenuItem(L.T(Note.ColorNames[i]), dot, (o, e) => { n.Color = ci; NotesChanged(s); }) { Checked = n.Color == i });
            }
            m.Items.Add(col);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Menus.Item(n.IsHighlight ? L.T("Remove highlight") : L.T("Delete note"), () => DeleteNote(s, n)));
            Menus.Style(m);
            m.Show(owner, at);
        }

        void ShowExportMenu(Control owner, Point at)
        {
            var s = cur;
            if (s == null || s.View == null || s.View.Doc == null) return;
            var m = Menus.New();
            bool any = s.Notes.Count > 0;
            m.Items.Add(Menus.Item(L.T("Save a PDF copy with my notes\u2026"), () => ExportPdfWithNotes(s))); m.Items[m.Items.Count - 1].Enabled = any;
            m.Items.Add(Menus.Item(L.T("Save notes as a text file\u2026"), () => ExportNotesText(s))); m.Items[m.Items.Count - 1].Enabled = any;
            m.Items.Add(Menus.Item(L.T("Copy all notes"), () => { try { Clipboard.SetText(NoteStore.AsText(s.OpenFile, s.Notes)); ShowToast(L.T("Notes copied"), 2000); } catch { } })); m.Items[m.Items.Count - 1].Enabled = any;
            Menus.Style(m);
            m.Show(owner, at);
        }

        void ExportPdfWithNotes(Subject s)
        {
            FlushNotes();
            string to = Os.AskSave(this, L.T("Save a PDF copy\u2026"), "PDF|*.pdf", Path.GetDirectoryName(s.OpenFile), Path.GetFileNameWithoutExtension(s.OpenFile) + " (" + L.T("with notes") + ").pdf");
            if (to == null) return;
            Cursor = Cursors.WaitCursor;
            string err = NoteExport.Export(s.View.Doc.Path, s.Notes, to);
            Cursor = Cursors.Default;
            if (err != null) Ui.Msg(this, err, L.T("Couldn\u2019t save"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else ShowToast(L.F("Saved {0}", Path.GetFileName(to)) + "  \u00B7  " + L.T("notes show in any PDF reader"), 4000);
        }

        void ExportNotesText(Subject s)
        {
            string to = Os.AskSave(this, L.T("Save notes as a text file\u2026"), L.T("Text file") + "|*.txt", Path.GetDirectoryName(s.OpenFile), Path.GetFileNameWithoutExtension(s.OpenFile) + " - " + L.T("Notes") + ".txt");
            if (to == null) return;
            try { File.WriteAllText(to, NoteStore.AsText(s.OpenFile, s.Notes), new System.Text.UTF8Encoding(true)); ShowToast(L.F("Saved {0}", Path.GetFileName(to)), 2500); }
            catch (Exception ex) { Ui.Msg(this, ex.Message, L.T("Couldn\u2019t save"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void SetupWatchers()
        {
            foreach (var w in watchers) { w.EnableRaisingEvents = false; w.Dispose(); }
            watchers.Clear();
            foreach (var r in roots)
            {
                try
                {
                    var w = new FileSystemWatcher(r) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName, SynchronizingObject = this };
                    FileSystemEventHandler h = (o, e) => { refreshTimer.Stop(); refreshTimer.Start(); };
                    w.Created += h; w.Deleted += h; w.Renamed += (o, e) => { refreshTimer.Stop(); refreshTimer.Start(); };
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch { }
            }
        }

        void AddRootDialog()
        {
            string start = roots.Count > 0 ? Path.GetDirectoryName(roots[roots.Count - 1]) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string p = FolderPicker.Pick(this, L.T("Choose your school folder (one folder per subject inside)"), start);
            if (p != null) AddRoot(p);
        }

        void AddRoot(string path)
        {
            try { path = Path.GetFullPath(path); } catch { return; }
            if (!Directory.Exists(path)) return;
            bool isNew = !roots.Any(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase));
            if (isNew) roots.Add(path);
            hidden.RemoveAll(h => h.StartsWith(path, StringComparison.OrdinalIgnoreCase));
            S.SetList("root.", roots); S.SetList("hidden.", hidden); S.Save();
            bool firstEver = subjects.Count == 0;
            RefreshLibrary();
            if (subjects.Count > 0) ShowHome();
            int added = subjects.Count(s => s.Folder != null && s.Folder.StartsWith(path, StringComparison.OrdinalIgnoreCase));
            ShowToast(isNew ? L.F("Added {0} from \u201C{1}\u201D", L.N("subject", added), Path.GetFileName(path)) + (firstEver ? "  \u00B7  " + L.T("pick a subject to start") : "") : L.T("That folder is already on your shelf"), 4500);
        }

        void RemoveRoot(string root)
        {
            roots.RemoveAll(r => string.Equals(r, root, StringComparison.OrdinalIgnoreCase));
            S.SetList("root.", roots); S.Save(); RefreshLibrary();
            ShowToast(L.F("Removed \u201C{0}\u201D from StudyShelf (your files are untouched)", Path.GetFileName(root)), 3500);
        }

        string RootOf(Subject s)
        {
            if (s == null || s.Folder == null) return null;
            return roots.Where(r => s.Folder.StartsWith(r, StringComparison.OrdinalIgnoreCase)).OrderByDescending(r => r.Length).FirstOrDefault();
        }

        // ======================= subjects =======================

        void SelectSubject(int i)
        {
            if (i < 0 || i >= subjects.Count) { cur = null; ShowSubjectInfo(); UpdateUi(); return; }
            var s = subjects[i];
            CloseFloating(); FlushNotes();
            if (homeOn) { homeOn = false; home.Visible = false; }
            if (cur != null && cur != s && cur.View != null) { RememberPage(cur); cur.View.Trim(); cur.View.Visible = false; }
            cur = s;
            if (s.View == null) CreateView(s);
            s.View.Visible = true; s.View.BringToFront(); toast.BringToFront();
            suppress = true;
            if (strip.SelectedIndex != i + 1) strip.SelectedIndex = i + 1;
            filter.Text = s.Filter;
            suppress = false;
            S["tab"] = s.Key;
            ShowSubjectInfo();
            FillFiles(s, false);
            if (seg.Selected == 1) FillOutline(s);
            FillNotes();
            btnNote.Toggled = s.View != null && s.View.NoteMode;
            if (s.PendingFile != null)
            {
                string f = s.PendingFile; s.PendingFile = null;
                if (File.Exists(f)) OpenIn(s, f);
            }
            s.View.Invalidate();
            UpdateUi();
            FocusView(); // or the wheel and the arrow keys keep going to the tabs
        }

        Rectangle HomeBounds() { return new Rectangle(0, 0, body.ClientSize.Width, body.ClientSize.Height); }

        void ShowHome()
        {
            if (subjects.Count == 0) return;
            if (cur != null && cur.View != null) { RememberPage(cur); cur.View.Trim(); }
            CloseFloating(); FlushNotes();
            homeOn = true;
            S["tab"] = "*home";
            suppress = true; if (strip.SelectedIndex != 0) strip.SelectedIndex = 0; suppress = false;
            BuildHome();
            home.Bounds = HomeBounds();
            home.Visible = true; home.BringToFront();
            if (overlay.Visible) overlay.BringToFront();
            Text = "StudyShelf";
            home.Focus();
        }

        Subject HostOf(string path)
        {
            return subjects.Where(t => t.Folder != null && !t.IsOpened &&
                    path.StartsWith(t.Folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    (!t.TopOnly || string.Equals(Path.GetDirectoryName(path), t.Folder, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(t => t.Folder.Length).FirstOrDefault()
                ?? subjects.FirstOrDefault(t => t.IsOpened && opened.Contains(path, StringComparer.OrdinalIgnoreCase));
        }

        void BuildHome()
        {
            home.SubjectCount = subjects.Count(x => !x.IsOpened);
            home.FileCount = subjects.Sum(x => x.Count);
            Func<string, HomeView.Recent> info = f =>
            {
                var h = HostOf(f);
                return new HomeView.Recent
                {
                    Path = f, Name = Path.GetFileNameWithoutExtension(f), Subject = h != null ? h.Title : Path.GetFileName(Path.GetDirectoryName(f)),
                    Color = h != null ? ColorOf(h) : Color.Gray, Page = Math.Max(0, S.GetPage(f)), Pages = S.GetInt("pages." + f, 0), Office = Converter.IsOffice(f)
                };
            };
            home.Recents = RecentFiles(12).Select(info).ToList();
            home.Starred = S.Keys.Where(k => k.StartsWith("star.", StringComparison.Ordinal)).OrderByDescending(k => S.GetLong(k)).Select(k => k.Substring(5)).Where(File.Exists).Take(12).Select(info).ToList();
            var groups = new List<HomeView.Group>();
            foreach (var r in roots)
            {
                var gr = new HomeView.Group { Root = r, Name = Path.GetFileName(r.TrimEnd('\\', '/')) };
                for (int i = 0; i < subjects.Count; i++)
                {
                    var x = subjects[i];
                    if (x.IsOpened || x.Folder == null || string.Equals(RootOf(x), r, StringComparison.OrdinalIgnoreCase) == false) continue;
                    gr.Cards.Add(SubjectCard(i));
                }
                if (gr.Cards.Count > 0) groups.Add(gr);
            }
            int oi = subjects.FindIndex(x => x.IsOpened);
            if (oi >= 0) { var og = new HomeView.Group { Name = L.T("Opened files") }; og.Cards.Add(SubjectCard(oi)); groups.Add(og); }
            home.Groups = groups;
            home.Invalidate();
        }

        HomeView.Card SubjectCard(int i)
        {
            var x = subjects[i];
            string last = S["open." + x.Key];
            return new HomeView.Card
            {
                Index = i, Title = x.Title, Color = ColorOf(x),
                Files = L.N("file", x.Count),
                Last = last != null && File.Exists(last) ? Path.GetFileNameWithoutExtension(last) : null
            };
        }

        /// <summary>Small preview of the page you were on; made in the background, kept in memory.</summary>
        Bitmap ThumbFor(HomeView.Recent r)
        {
            string pdf = r.Office ? Converter.CachedPdfPath(r.Path) : r.Path;
            string key = pdf + "|" + r.Page;
            Bitmap b;
            if (thumbs.TryGetValue(key, out b)) return b;
            if (thumbPending.Contains(key) || !File.Exists(pdf)) return null;
            thumbPending.Add(key);
            int page = r.Page, w = Ui.Px(150);
            RenderQueue.Add(() => homeOn, () =>
            {
                int err;
                using (var d = PdfDocument.Open(pdf, null, out err))
                {
                    if (d == null) return null;
                    int p = Math.Min(page, d.PageCount - 1);
                    var sz = d.PageSizes[p];
                    int h = (int)(w * sz.Height / sz.Width);
                    if (h > w * 2) h = w * 2;
                    return d.Render(p, w, Math.Max(1, h), 0);
                }
            }, (bmp, tried) =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        thumbPending.Remove(key);
                        if (bmp == null) return;
                        if (thumbs.Count > 24) { foreach (var v in thumbs.Values) v.Dispose(); thumbs.Clear(); }
                        thumbs[key] = bmp;
                        home.Invalidate();
                    }));
                }
                catch { if (bmp != null) bmp.Dispose(); }
            });
            return null;
        }

        void CreateView(Subject s)
        {
            var v = new PdfView { Dock = DockStyle.Fill, Visible = false };
            v.SetTone(tone);
            v.PageChanged += (o, e) => { if (s == cur) { UpdatePageUi(); if (v.Doc != null) { S.SetPage(v.SourcePath, v.CurrentPage); files.Invalidate(); if (seg.Selected == 2) pages.SetCurrent(v.CurrentPage, true); } } };
            v.ZoomChanged += (o, e) => { if (s == cur) UpdateZoomUi(); if (v.Doc != null) S["zoom." + v.SourcePath] = v.ZoomSpec; };
            v.SearchChanged += (o, e) => { if (s == cur) UpdateSearchUi(); };
            v.SearchFor += q => { search.Text = q; if (V != null) V.Search(q); };
            v.Notify += m => ShowToast(m, 2500);
            v.MessageClick += (o, e) => { if (s.OpenFile != null && v.Doc == null && Converter.IsOffice(s.OpenFile)) OpenIn(s, s.OpenFile); };
            v.SelectionChanged += (o, e) => ShowSelectionBar(v);
            v.TranslateTo = S["translate"];
            v.TranslateRequested += Translate;
            v.Interacted += (o, e) => { if (v == V) CloseFloating(); };
            v.NoteActivated += (n, at) => OpenEditor(s, n, at);
            v.NotePlaceRequested += (page, pt, at) => PlaceNote(s, page, pt, at);
            v.HighlightRequested += (c, withNote) => DoHighlight(c, withNote);
            v.NoteDeleteRequested += n => DeleteNote(s, n);
            v.MouseUp += (o, e) => UpdateBack();
            v.KeyUp += (o, e) => UpdateBack();
            s.View = v;
            viewHost.Controls.Add(v);
            Theme.Scrollbars(v);
        }

        void ShowSubjectMenu(int i, Point at, Control owner)
        {
            if (i < 0 || i >= subjects.Count) return;
            var s = subjects[i];
            var m = Menus.New();
            if (!s.IsOpened)
            {
                m.Items.Add(Menus.Item(L.T("Add files\u2026"), () => AddFilesDialog(s, s.Folder)));
                m.Items.Add(Menus.Item(L.T("New folder inside\u2026"), () => NewFolder(s, s.Folder)));
                m.Items.Add(new ToolStripSeparator());
            }
            if (s.Folder != null) m.Items.Add(Menus.Item(L.T("Open folder in File Explorer"), () => Shell(s.Folder)));
            if (!s.IsOpened && !s.Key.EndsWith("|top")) m.Items.Add(Menus.Item(L.T("Rename subject\u2026"), () => RenamePath(s.Folder, true)));
            var colors = new ToolStripMenuItem(L.T("Colour"));
            int curColor = Array.IndexOf(Theme.SubjectColors, ColorOf(s));
            for (int c = 0; c < Theme.SubjectColors.Length; c++)
            {
                int ci = c;
                var bmp = new Bitmap(Ui.Px(14), Ui.Px(14));
                using (var g = Graphics.FromImage(bmp)) { Ui.Smooth(g); using (var b = new SolidBrush(Theme.SubjectColors[c])) g.FillEllipse(b, 1, 1, bmp.Width - 2, bmp.Height - 2); }
                var it = new ToolStripMenuItem(L.T(Theme.SubjectColorNames[c]), bmp, (o, e) => { S["color." + s.Key] = ci.ToString(); S.Save(); RefreshLibrary(); }) { Checked = c == curColor };
                colors.DropDownItems.Add(it);
            }
            m.Items.Add(colors);
            m.Items.Add(Menus.Item(L.T("Convert all Word / PowerPoint files now"), () => ConvertAll(s, true)));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Menus.Item(L.T("Hide this subject"), () =>
            {
                hidden.Add(s.Key); S.SetList("hidden.", hidden); S.Save(); RefreshLibrary();
                ShowToast(L.F("\u201C{0}\u201D is hidden \u00B7 show it again from Settings \u2192 Hidden subjects", s.Title), 4000);
            }));
            string root = RootOf(s);
            if (root != null) m.Items.Add(Menus.Item(L.F("Remove \u201C{0}\u201D from StudyShelf", Path.GetFileName(root)), () => RemoveRoot(root)));
            if (!s.IsOpened && !s.Key.EndsWith("|top")) m.Items.Add(Menus.Item(L.T("Move subject folder to the Recycle Bin\u2026"), () => RecyclePath(s.Folder, true)));
            if (s.IsOpened) m.Items.Add(Menus.Item(L.T("Clear this list"), () => { opened.Clear(); S.SetList("opened.", opened); RefreshLibrary(); }));
            Menus.Style(m);
            m.Show(owner, at);
        }

        // ======================= opening files =======================

        void OpenExternal(string path)
        {
            try
            {
                if (Directory.Exists(path)) { AddRoot(path); return; }
                if (!File.Exists(path) || !IsSupported(path)) return;
                path = Path.GetFullPath(path);
                var host = HostOf(path);
                if (host != null && host.IsOpened) { opened.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)); opened.Insert(0, path); S.SetList("opened.", opened); }
                if (host == null)
                {
                    opened.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
                    opened.Insert(0, path);
                    S.SetList("opened.", opened);
                    RefreshLibrary();
                    host = subjects.FirstOrDefault(t => t.IsOpened);
                }
                if (host == null) return;
                SelectSubject(subjects.IndexOf(host));
                OpenIn(host, path);
            }
            catch (Exception ex) { ShowToast(ex.Message, 4000); }
        }

        void OpenFileDialogAndShow()
        {
            foreach (var f in Os.AskOpen(this, L.T("Open files"), L.T("Documents") + "|*.pdf;*.doc;*.docx;*.rtf;*.odt;*.ppt;*.pptx;*.pps;*.ppsx;*.odp;*.xls;*.xlsx;*.ods|PDF|*.pdf|" + L.T("All files") + "|*.*")) OpenExternal(f);
        }

        void RememberPage(Subject s)
        {
            if (s != null && s.View != null && s.View.Doc != null && s.View.CurrentPage >= 0) S.SetPage(s.View.SourcePath, s.View.CurrentPage);
        }

        void OpenIn(Subject s, string path)
        {
            keyOpenTimer.Stop();
            CloseFloating(); FlushNotes();
            if (s.View == null) CreateView(s);
            RememberPage(s);
            s.OpenFile = path; s.PendingFile = null;
            s.Outline = new List<FileNode>(); s.OutlineExpanded.Clear();
            S["open." + s.Key] = path; S["tab"] = s.Key;
            S.Save();
            files.OpenPath = cur == s ? path : files.OpenPath;
            if (cur == s) { files.Select(path, true); files.Invalidate(); }
            if (!File.Exists(path)) { s.View.ShowMessage(L.T("This file was moved or deleted."), path); UpdateUi(); return; }

            if (!Converter.IsOffice(path)) LoadPdf(s, path, path);
            else
            {
                string cached = Converter.CachedPdfPath(path);
                if (File.Exists(cached)) LoadPdf(s, cached, path);
                else
                {
                    s.View.ShowMessage(L.F("Turning \u201C{0}\u201D into a PDF\u2026\n\nThis only happens the first time you open it.", Path.GetFileName(path)), path);
                    Converter.Enqueue(path, (pdf, err) =>
                    {
                        try
                        {
                            BeginInvoke((Action)(() =>
                            {
                                if (s.View == null || s.OpenFile != path || s.View.Doc != null) return;
                                if (err != null)
                                {
                                    s.View.ShowMessage(L.F("Couldn\u2019t convert \u201C{0}\u201D.", Path.GetFileName(path)) + "\n\n" + err + "\n\n" + L.T("Click here to try again") + "\n" + L.T("or use \u2026 \u2192 \u201COpen in its own program\u201D"), path);
                                    s.View.MessageClickable = true;
                                }
                                else LoadPdf(s, pdf, path);
                                UpdateUi();
                            }));
                        }
                        catch { }
                    }, true);
                }
            }
            UpdateUi();
            if (s == cur && !files.Focused && !filter.Box.Focused) FocusView();
        }

        void LoadPdf(Subject s, string pdfPath, string sourcePath)
        {
            int err;
            var doc = PdfDocument.Open(pdfPath, null, out err);
            while (doc == null && err == Pdfium.ERR_PASSWORD)
            {
                string pw = PasswordPrompt.Ask(this, Path.GetFileName(sourcePath));
                if (pw == null) { s.View.ShowMessage(L.T("This PDF is password protected."), sourcePath); return; }
                doc = PdfDocument.Open(pdfPath, pw, out err);
            }
            if (doc == null)
            {
                if (pdfPath != sourcePath) { try { File.Delete(pdfPath); } catch { } }
                s.View.ShowMessage(L.F(err == 2 ? "Couldn\u2019t open \u201C{0}\u201D.\nThe file may be damaged or in use by another program." : "Couldn\u2019t open \u201C{0}\u201D.\nThe file may be damaged.", Path.GetFileName(sourcePath)), sourcePath);
                return;
            }
            s.View.Open(doc, sourcePath, S.GetPage(sourcePath), S["zoom." + sourcePath] ?? S["fit"] ?? "width");
            s.Notes = NoteStore.Load(sourcePath);
            s.View.Notes = s.Notes;
            if (s == cur) FillNotes();
            S["pages." + sourcePath] = doc.PageCount.ToString();
            S.SetPage(sourcePath, S.GetPage(sourcePath));
            try { s.Outline = doc.Outline(); } catch { s.Outline = new List<FileNode>(); }
            if (s.Outline.Count <= 12) foreach (var n in s.Outline) s.OutlineExpanded.Add(n.Path);
            if (s == cur && seg.Selected == 1) FillOutline(s);
            files.Invalidate();
            UpdateUi();
        }

        float Progress(string path)
        {
            int total = S.GetInt("pages." + path, 0);
            if (total <= 1 || S["page." + path] == null) return -1;
            return Math.Min(1f, (S.GetPage(path) + 1) / (float)total);
        }

        void ConvertAll(Subject s, bool tell)
        {
            if (s == null) return;
            var list = new List<string>();
            Action<List<FileNode>> walk = null;
            walk = l => { foreach (var n in l) { if (n.IsFolder) walk(n.Children); else if (Converter.IsOffice(n.Path) && !Converter.IsConverted(n.Path)) list.Add(n.Path); } };
            walk(s.Nodes);
            foreach (var f in list) Converter.Enqueue(f, null, false);
            if (tell) ShowToast(list.Count == 0 ? L.F("Everything in \u201C{0}\u201D is already converted", s.Title) : L.F("Converting in the background: {0}", L.N("file", list.Count)), 3000);
        }

        void ClearConverted()
        {
            if (Ui.Msg(this, L.T("Delete all converted PDFs? They are re-created when you open the files again.\nYour original files are not touched."), "StudyShelf", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            foreach (var s in subjects) if (s.View != null && s.View.Doc != null && s.View.Doc.Path != s.View.SourcePath) { RememberPage(s); s.View.CloseDoc(); s.PendingFile = s.OpenFile; s.OpenFile = null; }
            try { foreach (var f in Directory.GetFiles(Converter.CacheDir, "*.pdf")) { try { File.Delete(f); } catch { } } } catch { }
            ShowToast(L.T("Converted PDFs cleared"), 2500);
            if (cur != null) SelectSubject(subjects.IndexOf(cur));
        }

        void SavePdfAs()
        {
            if (V == null || V.Doc == null) return;
            string to = Os.AskSave(this, L.T("Save a PDF copy\u2026"), "PDF|*.pdf", Path.GetDirectoryName(V.SourcePath), Path.GetFileNameWithoutExtension(V.SourcePath) + ".pdf");
            if (to == null) return;
            try { Os.CopyOver(V.Doc.Path, to); ShowToast(L.F("Saved {0}", Path.GetFileName(to)), 2500); }
            catch (Exception ex) { Ui.Msg(this, ex.Message, L.T("Couldn\u2019t save"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void SavePdfNextTo(string src)
        {
            string target = Path.ChangeExtension(src, ".pdf");
            Action<string> copy = pdf =>
            {
                if (File.Exists(target) && Ui.Msg(this, L.F("{0} already exists. Replace it?", Path.GetFileName(target)), "StudyShelf", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                try { Os.CopyOver(pdf, target); ShowToast(L.F("Saved {0}", Path.GetFileName(target)), 2500); }
                catch (Exception ex) { Ui.Msg(this, ex.Message, L.T("Couldn\u2019t save"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            string cached = Converter.CachedPdfPath(src);
            if (File.Exists(cached)) { copy(cached); return; }
            Converter.Enqueue(src, (pdf, err) =>
            {
                try { BeginInvoke((Action)(() => { if (err != null) ShowToast(L.F("Couldn\u2019t convert: {0}", err), 5000); else copy(pdf); })); } catch { }
            }, true);
        }

        void ShowNodeMenu(FileNode n, Point at)
        {
            var m = Menus.New();
            if (!n.IsFolder)
            {
                string f = n.Path;
                m.Items.Add(Menus.Item(L.T("Open"), () => OpenIn(cur, f)));
                m.Items.Add(Menus.Item(IsStarred(f) ? L.T("Remove star") : L.T("Add star"), () => ToggleStar(f)));
                m.Items.Add(Menus.Item(L.T("Open in its own program"), () => Shell(f)));
                m.Items.Add(Menus.Item(L.T("Show in File Explorer"), () => Os.Reveal(f)));
                if (Converter.IsOffice(f))
                {
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Menus.Item(L.T("Save PDF next to the original"), () => SavePdfNextTo(f)));
                    m.Items.Add(Menus.Item(L.T("Convert again"), () =>
                    {
                        string c = Converter.CachedPdfPath(f);
                        if (cur.OpenFile == f) cur.View.CloseDoc();
                        try { if (File.Exists(c)) File.Delete(c); } catch { }
                        OpenIn(cur, f);
                    }));
                }
                if (S["page." + f] != null)
                    m.Items.Add(Menus.Item(L.T("Reset reading progress"), () => { S["page." + f] = null; S["seen." + f] = null; files.Invalidate(); }));
                if (!cur.IsOpened)
                {
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Menus.Item(L.T("Rename\u2026"), () => RenamePath(f, false)));
                    m.Items.Add(Menus.Item(L.T("Move to the Recycle Bin\u2026"), () => RecyclePath(f, false)));
                }
                if (cur.IsOpened)
                {
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Menus.Item(L.T("Remove from this list"), () =>
                    {
                        opened.RemoveAll(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase));
                        if (cur.OpenFile == f) { cur.View.CloseDoc(); cur.OpenFile = null; }
                        S.SetList("opened.", opened); RefreshLibrary();
                    }));
                }
            }
            else
            {
                string d = n.Path;
                m.Items.Add(Menus.Item(L.T("Add files here\u2026"), () => AddFilesDialog(cur, d)));
                m.Items.Add(Menus.Item(L.T("New folder inside\u2026"), () => NewFolder(cur, d)));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Menus.Item(L.T("Open folder in File Explorer"), () => Shell(d)));
                m.Items.Add(Menus.Item(L.T("Rename\u2026"), () => RenamePath(d, true)));
                m.Items.Add(Menus.Item(L.T("Move to the Recycle Bin\u2026"), () => RecyclePath(d, true)));
            }
            m.Show(files, at);
        }

        static void Shell(string path)
        {
            try { Os.Open(path); }
            catch (Exception ex) { Ui.Msg(null, ex.Message, "StudyShelf", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // ======================= creating & adding =======================

        void ShowFolderMenu()
        {
            var m = Menus.New();
            m.Items.Add(Menus.Item(L.T("New subject\u2026") + "   (Ctrl+N)", NewSubjectDialog));
            if (!homeOn && cur != null && !cur.IsOpened)
                m.Items.Add(Menus.Item(L.F("New folder in \u201C{0}\u201D\u2026", cur.Title) + "   (Ctrl+Shift+N)", () => NewFolder(cur, cur.Folder)));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Menus.Item(L.T("Add a folder from your PC\u2026"), AddRootDialog));
            Menus.Style(m);
            Menus.Under(m, addBtn, addBtn.ClientRectangle, true);
        }

        void ShowFileMenu()
        {
            var m = Menus.New();
            if (!homeOn && cur != null && !cur.IsOpened)
                m.Items.Add(Menus.Item(L.F("Add files to \u201C{0}\u201D\u2026", cur.Title), () => AddFilesDialog(cur, cur.Folder)));
            var to = new ToolStripMenuItem(homeOn || cur == null ? L.T("Add files to a subject") : L.T("Add files to another subject"));
            foreach (var x in subjects.Where(x => !x.IsOpened))
            {
                var sx = x;
                var dot = new Bitmap(Ui.Px(14), Ui.Px(14));
                using (var g = Graphics.FromImage(dot)) { Ui.Smooth(g); using (var b = new SolidBrush(ColorOf(sx))) g.FillEllipse(b, Ui.Px(2), Ui.Px(2), dot.Width - Ui.Px(4), dot.Height - Ui.Px(4)); }
                to.DropDownItems.Add(new ToolStripMenuItem(sx.Title, dot, (o, e) => AddFilesDialog(sx, sx.Folder)));
            }
            to.DropDownItems.Add(new ToolStripSeparator());
            to.DropDownItems.Add(Menus.Item(L.T("New subject\u2026"), NewSubjectDialog));
            m.Items.Add(to);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Menus.Item(L.T("Open a file without adding it\u2026") + "   (Ctrl+O)", OpenFileDialogAndShow));
            Menus.Style(m);
            Menus.Under(m, fileBtn, fileBtn.ClientRectangle, true);
        }

        void ShowSidebarPlusMenu()
        {
            if (cur == null || cur.IsOpened) return;
            var m = Menus.New();
            m.Items.Add(Menus.Item(L.T("Add files\u2026"), () => AddFilesDialog(cur, cur.Folder)));
            m.Items.Add(Menus.Item(L.T("New folder\u2026"), () => NewFolder(cur, cur.Folder)));
            Menus.Style(m);
            Menus.Under(m, sidePlus, sidePlus.ClientRectangle, true);
        }

        string DefaultNewRoot()
        {
            string r = cur != null && !homeOn ? RootOf(cur) : null;
            return r ?? roots.FirstOrDefault() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "StudyShelf");
        }

        void NewSubjectDialog()
        {
            var places = roots.ToList();
            string def = DefaultNewRoot();
            if (!places.Contains(def, StringComparer.OrdinalIgnoreCase)) places.Insert(0, def);
            string name, root; int color;
            if (!AskDialog.NewSubject(this, places, def, out name, out root, out color)) return;
            string dir = Path.Combine(root, name);
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) { Ui.Msg(this, ex.Message, L.T("Couldn\u2019t create the subject"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (!roots.Any(r => string.Equals(r, root, StringComparison.OrdinalIgnoreCase))) roots.Add(root);
            S["color." + dir] = color.ToString();
            S.SetList("root.", roots); S.Save();
            RefreshLibrary();
            int i = subjects.FindIndex(x => string.Equals(x.Folder, dir, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) SelectSubject(i);
            ShowToast(L.F("Created \u201C{0}\u201D \u00B7 add files with + or drop them on the list", name), 5000);
        }

        void NewFolder(Subject s, string parent)
        {
            if (s == null || parent == null) return;
            string name = AskDialog.AskName(this, L.T("New folder"), L.F("Inside \u201C{0}\u201D, for example a chapter or a term.", Path.GetFileName(parent.TrimEnd('\\', '/'))), "", L.T("Create"),
                n => Directory.Exists(Path.Combine(parent, n)) ? L.T("There is already a folder with that name.") : null);
            if (name == null) return;
            string dir = Path.Combine(parent, name);
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) { Ui.Msg(this, ex.Message, L.T("Couldn\u2019t create the folder"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            s.Expanded.Add(parent); s.Expanded.Add(dir);
            RefreshLibrary();
            ShowToast(L.F("Created folder \u201C{0}\u201D \u00B7 drop files onto it to fill it", name), 4000);
        }

        void AddFilesDialog(Subject s, string dir)
        {
            if (s == null || dir == null) return;
            var picked = Os.AskOpen(this, L.F("Add files to {0}", Path.GetFileName(dir.TrimEnd('\\', '/'))), L.T("Documents") + "|*.pdf;*.doc;*.docx;*.rtf;*.odt;*.ppt;*.pptx;*.pps;*.ppsx;*.odp;*.xls;*.xlsx;*.ods|" + L.T("All files") + "|*.*");
            if (picked.Length > 0) CopyInto(dir, picked, s);
        }

        static string UniquePath(string p)
        {
            if (!File.Exists(p) && !Directory.Exists(p)) return p;
            string dir = Path.GetDirectoryName(p), name = Path.GetFileNameWithoutExtension(p), ext = Path.GetExtension(p);
            for (int i = 2; ; i++)
            {
                string q = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(q) && !Directory.Exists(q)) return q;
            }
        }

        static int CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            int n = 0;
            foreach (var f in Directory.GetFiles(src)) { File.Copy(f, UniquePath(Path.Combine(dst, Path.GetFileName(f)))); n++; }
            foreach (var d in Directory.GetDirectories(src)) n += CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
            return n;
        }

        /// <summary>Copies files (or whole folders) into a subject folder. Originals stay where they are.</summary>
        void CopyInto(string dir, string[] items, Subject s)
        {
            string where = Path.GetFileName(dir.TrimEnd('\\', '/'));
            ShowToast(L.F("Adding to \u201C{0}\u201D\u2026", where), 0);
            var t = new Thread(() =>
            {
                int count = 0; string last = null, err = null;
                foreach (var it in items)
                {
                    try
                    {
                        if (Directory.Exists(it))
                        {
                            string dst = Path.Combine(dir, Path.GetFileName(it.TrimEnd('\\', '/')));
                            if (dst.StartsWith(it, StringComparison.OrdinalIgnoreCase)) continue; // can't copy a folder into itself
                            count += CopyDir(it, UniquePath(dst));
                        }
                        else if (File.Exists(it))
                        {
                            if (string.Equals(Path.GetDirectoryName(it), dir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) continue; // already there
                            string dst = UniquePath(Path.Combine(dir, Path.GetFileName(it)));
                            File.Copy(it, dst);
                            count++; last = dst;
                        }
                    }
                    catch (Exception ex) { err = ex.Message; }
                }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        RefreshLibrary();
                        if (s != null) s.Expanded.Add(dir);
                        if (err != null && count == 0) { ShowToast(L.F("Couldn\u2019t add: {0}", err), 6000); return; }
                        ShowToast(count == 0 ? L.F("Those files are already in \u201C{0}\u201D", where) : L.F("Added {0} to \u201C{1}\u201D", L.N("file", count), where), 3500);
                        if (count == 1 && last != null && IsSupported(last) && s != null && subjects.Contains(s)) { SelectSubject(subjects.IndexOf(s)); OpenIn(s, last); }
                    }));
                }
                catch { }
            }) { IsBackground = true };
            t.Start();
        }

        void CloseViewsUnder(string path)
        {
            foreach (var x in subjects)
            {
                if (x.View == null || x.OpenFile == null) continue;
                if (string.Equals(x.OpenFile, path, StringComparison.OrdinalIgnoreCase) || x.OpenFile.StartsWith(path.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                { RememberPage(x); x.View.CloseDoc(); x.OpenFile = null; }
            }
        }

        void MoveKeys(string oldPath, string newPath)
        {
            foreach (var k in S.Keys.ToList())
            {
                int dot = k.IndexOf('.');
                if (dot < 0) continue;
                string rest = k.Substring(dot + 1);
                string np = null;
                if (string.Equals(rest, oldPath, StringComparison.OrdinalIgnoreCase)) np = newPath;
                else if (rest.StartsWith(oldPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) np = newPath + rest.Substring(oldPath.Length);
                if (np == null) continue;
                S[k.Substring(0, dot + 1) + np] = S[k]; S[k] = null;
            }
            foreach (var k in S.Keys.ToList())
            {
                string v = S[k];
                if (k.StartsWith("open.", StringComparison.Ordinal) && v != null && (string.Equals(v, oldPath, StringComparison.OrdinalIgnoreCase) || v.StartsWith(oldPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                    S[k] = newPath + v.Substring(oldPath.Length);
            }
        }

        void RenamePath(string path, bool isDir)
        {
            string parent = Path.GetDirectoryName(path);
            string ext = isDir ? "" : Path.GetExtension(path);
            string oldName = isDir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            string name = AskDialog.AskName(this, isDir ? L.T("Rename folder") : L.T("Rename file"), null, oldName, L.T("Rename"), n =>
            {
                string np = Path.Combine(parent, n + ext);
                return !string.Equals(n, oldName, StringComparison.Ordinal) && (File.Exists(np) || Directory.Exists(np)) && !string.Equals(n, oldName, StringComparison.OrdinalIgnoreCase) ? L.T("Something with that name already exists here.") : null;
            });
            if (name == null || name == oldName) return;
            string target = Path.Combine(parent, name + ext);
            CloseViewsUnder(path);
            try
            {
                if (isDir)
                {
                    if (string.Equals(path, target, StringComparison.OrdinalIgnoreCase)) { string tmp = path + "~ren"; Directory.Move(path, tmp); Directory.Move(tmp, target); }
                    else Directory.Move(path, target);
                }
                else File.Move(path, target);
            }
            catch (Exception ex) { Ui.Msg(this, ex.Message, L.T("Couldn\u2019t rename"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            MoveKeys(path, target);
            FlushNotes();
            NoteStore.Move(path, target);
            opened.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
            S.Save();
            RefreshLibrary();
            if (isDir) { int i = subjects.FindIndex(x => string.Equals(x.Folder, target, StringComparison.OrdinalIgnoreCase)); if (i >= 0) SelectSubject(i); }
            ShowToast(L.F("Renamed to \u201C{0}\u201D", name + ext), 2500);
        }

        void RecyclePath(string path, bool isDir)
        {
            string name = Path.GetFileName(path.TrimEnd('\\', '/'));
            string msg = isDir ? L.F("Move the folder \u201C{0}\u201D and everything in it to the Recycle Bin?", name) : L.F("Move \u201C{0}\u201D to the Recycle Bin?", name);
            if (Ui.Msg(this, msg + "\n\n" + L.T("You can restore it from the Recycle Bin later."), L.T("Move to Recycle Bin"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            CloseViewsUnder(path);
            try
            {
                Os.Trash(path, isDir);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Ui.Msg(this, ex.Message, L.T("Couldn\u2019t move it to the Recycle Bin"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            RefreshLibrary();
            ShowToast(L.F("Moved \u201C{0}\u201D to the Recycle Bin", name), 3000);
        }

        // ======================= menus =======================

        void ShowSettingsMenu()
        {
            var m = Menus.New();
            var look = new ToolStripMenuItem(L.T("Appearance"));
            look.DropDownItems.Add(Menus.Item(L.T("Match Windows"), () => SetTheme("system"), false, Theme.Mode == "system"));
            look.DropDownItems.Add(Menus.Item(L.T("Light"), () => SetTheme("light"), false, Theme.Mode == "light"));
            look.DropDownItems.Add(Menus.Item(L.T("Dark"), () => SetTheme("dark"), false, Theme.Mode == "dark"));
            look.DropDownItems.Add(new ToolStripSeparator());
            for (int ai = 0; ai < Theme.AccentNames.Length; ai++)
            {
                int ac = ai; var dot = new Bitmap(Ui.Px(14), Ui.Px(14));
                using (var dg = Graphics.FromImage(dot)) { Ui.Smooth(dg); using (var br = new SolidBrush(Theme.AccentSample(ai))) dg.FillEllipse(br, 1, 1, dot.Width - 2, dot.Height - 2); }
                bool on = S.GetInt("accent", 0) == ai;
                look.DropDownItems.Add(new ToolStripMenuItem(L.T(Theme.AccentNames[ai]) + (on ? "  \u2713" : ""), dot, (o, e) => { S["accent"] = ac.ToString(); S.Save(); Theme.SetAccent(ac); Theme.Apply(Theme.Mode); }));
            }
            m.Items.Add(look);
            var lang = new ToolStripMenuItem(L.Code == "en" ? "Language" : L.T("Language") + "  (Language)");
            lang.DropDownItems.Add(Menus.Item(L.T("Match Windows"), () => SetLanguage(null), false, S["lang"] == null));
            lang.DropDownItems.Add(new ToolStripSeparator());
            for (int li = 0; li < L.Codes.Length; li++)
            {
                string code = L.Codes[li];
                lang.DropDownItems.Add(Menus.Item(L.Names[li], () => SetLanguage(code), false, S["lang"] == code));
            }
            m.Items.Add(lang);
            var tones = new ToolStripMenuItem(L.T("Page colour"));
            AddToneItems(tones.DropDownItems);
            m.Items.Add(tones);
            m.Items.Add(new ToolStripSeparator());

            var recent = new ToolStripMenuItem(L.T("Recent files"));
            foreach (var f in RecentFiles(10))
            {
                string ff = f;
                recent.DropDownItems.Add(Menus.Item(Path.GetFileName(f), () => OpenExternal(ff)));
            }
            if (recent.DropDownItems.Count == 0) recent.DropDownItems.Add(new ToolStripMenuItem(L.T("(nothing yet)")) { Enabled = false });
            m.Items.Add(recent);
            m.Items.Add(Menus.Item(L.T("Open a file\u2026") + "  (Ctrl+O)", OpenFileDialogAndShow));

            var folders = new ToolStripMenuItem(L.T("Your folders"));
            foreach (var r in roots)
            {
                string root = r;
                var it = new ToolStripMenuItem(Path.GetFileName(root)) { ToolTipText = root };
                it.DropDownItems.Add(Menus.Item(L.T("Open in File Explorer"), () => Shell(root)));
                it.DropDownItems.Add(Menus.Item(L.T("Remove from StudyShelf"), () => RemoveRoot(root)));
                folders.DropDownItems.Add(it);
            }
            if (roots.Count > 0) folders.DropDownItems.Add(new ToolStripSeparator());
            folders.DropDownItems.Add(Menus.Item(L.T("Add a folder\u2026"), AddRootDialog));
            m.Items.Add(folders);
            if (hidden.Count > 0)
            {
                var hid = new ToolStripMenuItem(L.T("Hidden subjects"));
                foreach (var h in hidden.ToList())
                {
                    string key = h;
                    string name = key.EndsWith("|top") ? Path.GetFileName(key.Substring(0, key.Length - 4)) : key == OpenedKey ? L.T("Opened files") : Path.GetFileName(key);
                    hid.DropDownItems.Add(Menus.Item(L.F("Show \u201C{0}\u201D", name), () => { hidden.Remove(key); S.SetList("hidden.", hidden); S.Save(); RefreshLibrary(); }));
                }
                m.Items.Add(hid);
            }
            m.Items.Add(Menus.Item(L.T("Refresh") + "  (F5)", RefreshLibrary));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Menus.Item(L.T("Pre-convert Word / PowerPoint files in the background"), () =>
            {
                bool on = !S.GetBool("autoConvert", false); S.SetBool("autoConvert", on); S.Save();
                if (on) foreach (var s in subjects) ConvertAll(s, false);
                ShowToast(on ? L.T("New Word / PowerPoint files will be converted ahead of time") : L.T("Files will be converted when you open them"), 3000);
            }, false, S.GetBool("autoConvert", false)));
            m.Items.Add(Menus.Item(L.T("Open the converted-PDF folder"), () => { Directory.CreateDirectory(Converter.CacheDir); Shell(Converter.CacheDir); }));
            m.Items.Add(Menus.Item(L.T("Delete converted PDFs\u2026"), ClearConverted));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Menus.Item(L.T("Keyboard shortcuts") + "  (F1)", ShowHelp));
            m.Items.Add(Menus.Item(L.T("About StudyShelf"), () =>
                Ui.Msg(this, "StudyShelf " + Application.ProductVersion + "\n\n" + L.T("A light PDF reader for school: subjects as tabs, Word and PowerPoint turned into PDFs automatically.") + "\n\n" + L.T("PDF engine: PDFium (Google, BSD licence).") + "\n" + L.F("Word / PowerPoint conversion: {0}", (Converter.ConverterName() ?? L.T("none found")) + (Converter.FindBundled() != null ? " (LibreOffice, MPL 2.0)" : "")),
                    L.T("About StudyShelf"), MessageBoxButtons.OK, MessageBoxIcon.Information)));
            Menus.Style(m);
            Menus.Under(m, gearBtn, gearBtn.ClientRectangle, true);
        }

        IEnumerable<string> RecentFiles(int n)
        {
            return S.Keys.Where(k => k.StartsWith("seen.", StringComparison.Ordinal))
                .Select(k => new { Path = k.Substring(5), T = S.GetLong(k) })
                .OrderByDescending(x => x.T).Select(x => x.Path).Where(File.Exists).Take(n);
        }

        void ShowZoomMenu()
        {
            if (V == null || V.Doc == null) return;
            var m = Menus.New();
            m.Items.Add(Menus.Item(L.T("Fit width"), () => { V.SetFit(FitMode.Width); S["fit"] = "width"; }, false, V.Fit == FitMode.Width));
            m.Items.Add(Menus.Item(L.T("Fit page"), () => { V.SetFit(FitMode.Page); S["fit"] = "page"; }, false, V.Fit == FitMode.Page));
            m.Items.Add(new ToolStripSeparator());
            foreach (var z in new[] { 50, 75, 100, 125, 150, 200, 300, 400 })
            {
                int zz = z;
                m.Items.Add(Menus.Item(z + "%", () => V.SetZoom(zz / 100f), false, V.Fit == FitMode.None && Math.Abs(V.Zoom * 100 - z) < 0.5));
            }
            Menus.Style(m);
            Menus.Under(m, btnZoom, btnZoom.ClientRectangle, false);
        }

        void ShowMoreMenu()
        {
            var m = Menus.New();
            bool has = V != null && V.Doc != null;
            string src = cur == null ? null : cur.OpenFile;
            m.Items.Add(Menus.Item(L.T("Copy selected text") + "  (Ctrl+C)", () => V.CopySelection()));
            m.Items[m.Items.Count - 1].Enabled = has && V.HasSelection;
            m.Items.Add(Menus.Item(L.T("Print\u2026") + "  (Ctrl+P)", DoPrint)); m.Items[m.Items.Count - 1].Enabled = has;
            m.Items.Add(Menus.Item(L.T("Save a PDF copy\u2026"), SavePdfAs)); m.Items[m.Items.Count - 1].Enabled = has;
            m.Items.Add(Menus.Item(L.T("Save a PDF copy with my notes\u2026"), () => ExportPdfWithNotes(cur))); m.Items[m.Items.Count - 1].Enabled = has && cur.Notes.Count > 0;
            m.Items.Add(Menus.Item(L.T("Save notes as a text file\u2026"), () => ExportNotesText(cur))); m.Items[m.Items.Count - 1].Enabled = has && cur.Notes.Count > 0;
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Menus.Item(L.T("Open in its own program"), () => Shell(src))); m.Items[m.Items.Count - 1].Enabled = src != null;
            m.Items.Add(Menus.Item(L.T("Show in File Explorer"), () => Os.Reveal(src))); m.Items[m.Items.Count - 1].Enabled = src != null;
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Menus.Item(L.T("Focus mode") + "  (F11)", ToggleFocus, false, focusMode));
            Menus.Style(m);
            Menus.Under(m, btnMore, btnMore.ClientRectangle, true);
        }

        void DoPrint()
        {
            if (V == null || V.Doc == null) return;
            Printer.Print(this, V.Doc, V.CurrentPage, Path.GetFileName(V.SourcePath));
        }

        // ======================= view state =======================

        void FocusView() { if (V != null) V.Focus(); }

        void SetSidebar(bool on)
        {
            sidebarOn = on;
            sidebar.Visible = on && !focusMode;
            splitter.Visible = on && !focusMode;
            if (btnSidebar != null) { btnSidebar.Toggled = !on; btnSidebar.Invalidate(); }
        }

        void SetTone(int t)
        {
            tone = t; btnNight.Toggled = t != 0; btnNight.Invalidate();
            foreach (var s in subjects) if (s.View != null) s.View.SetTone(t);
            FillPages();
        }

        void AddToneItems(ToolStripItemCollection items)
        {
            string[] names = { "White", "Warm", "Night" };
            for (int i = 0; i < names.Length; i++) { int t = i; items.Add(Menus.Item(L.T(names[i]), () => SetTone(t), false, tone == t)); }
        }

        void FillPages()
        {
            if (seg.Selected != 2 || cur == null || homeOn) { pages.Clear(); return; }
            var d = V == null ? null : V.Doc;
            pages.Set(d, d == null ? null : V.SourcePath, d == null ? -1 : Math.Max(0, V.CurrentPage), tone, cur.Notes.Select(n => n.Page), L.T("Open a file to see its pages."));
        }

        // ======================= stars, quick open, study time =======================

        bool IsStarred(string path) { return S["star." + path] != null; }

        void ToggleStar(string path)
        {
            bool on = !IsStarred(path);
            S["star." + path] = on ? DateTime.UtcNow.Ticks.ToString() : null; S.Save();
            files.Invalidate(); UpdateStar();
            if (homeOn) BuildHome(); else ShowToast(on ? L.T("Starred. You will find it on Home.") : L.T("Star removed"), 2200);
        }

        void UpdateStar()
        {
            bool has = cur != null && cur.OpenFile != null;
            bool was = btnStar.Visible;
            btnStar.Toggled = has && IsStarred(cur.OpenFile);
            btnStar.Visible = has; btnStar.Invalidate();
            if (was != has) toolbar.PerformLayout();
        }

        void FindAnyFile()
        {
            var list = new List<FileNode>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in subjects)
            {
                Action<List<FileNode>> walk = null;
                walk = l => { foreach (var n in l) { if (n.IsFolder) walk(n.Children); else if (seen.Add(n.Path)) list.Add(new FileNode { Path = n.Path, Name = n.Name + "  \u00B7  " + s.Title }); } };
                walk(s.Nodes);
            }
            string f = QuickOpen.Ask(this, list, null);
            if (f != null) OpenExternal(f);
        }

        void StudyTick()
        {
            if (focusLen > 0)
            {
                var left = focusEnd - DateTime.Now;
                if (left <= TimeSpan.Zero)
                {
                    int len = focusLen; focusLen = 0; focusDone = true;
                    timerBtn.Primary = true; timerBtn.SetLabel(L.T("Take a break"));
                    try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
                    if (!homeOn) ShowToast(L.F("{0} minutes done. Time for a break.", len), 8000);
                }
                else timerBtn.SetLabel(((int)Math.Ceiling(left.TotalSeconds) / 60).ToString("00") + ":" + ((int)Math.Ceiling(left.TotalSeconds) % 60).ToString("00"));
            }
            if (++studyTicks % 10 != 0) return;
            log.Tick(ActiveForm == this && !homeOn && V != null && V.Doc != null, DateTime.Now);
            if (studyTicks % 120 == 0) S.Save();
        }

        void StartFocus(int minutes)
        {
            focusDone = false; focusLen = minutes; timerBtn.Primary = false; timerBtn.Toggled = minutes > 0;
            if (minutes > 0) { focusEnd = DateTime.Now.AddMinutes(minutes); log.LastInput = DateTime.Now; StudyTick(); }
            else { timerBtn.SetLabel(null); timerBtn.Invalidate(); }
        }

        void ShowTimerMenu()
        {
            if (focusDone) { StartFocus(0); return; }
            var m = Menus.New();
            foreach (int min in new[] { 15, 25, 45, 60 }) { int mm = min; m.Items.Add(Menus.Item(L.F("Focus for {0} minutes", min), () => StartFocus(mm), false, focusLen == min)); }
            if (focusLen > 0) { m.Items.Add(new ToolStripSeparator()); m.Items.Add(Menus.Item(L.T("Stop the timer"), () => StartFocus(0))); }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem(L.T("Read today") + ": " + StudyLog.Span(log.Seconds(DateTime.Now))) { Enabled = false });
            Menus.Style(m);
            Menus.Under(m, timerBtn, timerBtn.ClientRectangle, true);
        }

        /// <summary>Saves the language and reopens the window in it (same tab, file and page).</summary>
        void SetLanguage(string code)
        {
            string old = L.Code;
            S["lang"] = code; S.Save();
            L.Init(code);
            string now = L.Code;
            L.Init(old); // keep this window consistent until it closes
            if (now == old) return;
            if (Os.Win) try
            {
                // the "Add to StudyShelf" entry in File Explorer follows too
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\Directory\shell\StudyShelf", true))
                    if (k != null) { L.Init(now); k.SetValue("", L.T("Add to StudyShelf")); L.Init(old); }
            }
            catch { }
            Program.Reopen = true;
            Close();
        }

        void SetTheme(string mode)
        {
            S["theme"] = mode; S.Save();
            Theme.Apply(mode);
        }

        void ToggleFocus()
        {
            focusMode = !focusMode;
            if (focusMode)
            {
                preFocusState = WindowState;
                header.Visible = false; toolbar.Visible = false;
                body.Padding = Padding.Empty;
                FormBorderStyle = FormBorderStyle.None;
                if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
                WindowState = FormWindowState.Maximized;
                ShowToast(L.T("Focus mode \u00B7 press Esc or F11 to leave"), 2500);
            }
            else
            {
                header.Visible = true; toolbar.Visible = true;
                body.Padding = new Padding(Ui.Px(L.Rtl ? 10 : 4), 0, Ui.Px(L.Rtl ? 4 : 10), Ui.Px(10));
                FormBorderStyle = FormBorderStyle.Sizable;
                WindowState = preFocusState;
                Theme.TitleBar(this);
            }
            SetSidebar(sidebarOn);
            RoundCard();
            FocusView();
        }

        void DoSearch(int dir)
        {
            if (V == null || V.Doc == null) return;
            string q = search.Text.Trim();
            if (q != (V.Query ?? "")) V.Search(q);
            else V.NextHit(dir);
        }

        void ShowToast(string text, int ms) { toastIsConv = false; toast.Show(text, ms); }

        void ConvStatus(string msg)
        {
            if (string.IsNullOrEmpty(msg)) { if (toastIsConv) { toast.Show("", 0); toastIsConv = false; } return; }
            toastIsConv = true; toast.Show(msg, 0);
        }

        void UpdateBack() { bool b = V != null && V.CanGoBack; if (btnBack.Visible != b) { btnBack.Visible = b; toolbar.PerformLayout(); } }

        void UpdateUi()
        {
            var s = cur;
            bool has = V != null && V.Doc != null;
            string name = s != null && s.OpenFile != null ? Path.GetFileName(s.OpenFile) : null;
            Text = name != null ? name + "  \u2013  StudyShelf" : "StudyShelf";
            string sub = "";
            if (has && s.OpenFile != null)
            {
                var k = Converter.KindOf(s.OpenFile);
                sub = (k == OfficeKind.PowerPoint ? "PowerPoint" : k == OfficeKind.Word ? "Word" : k == OfficeKind.Excel ? "Excel" : "PDF") + " \u00B7 " + L.N("page", V.Doc.PageCount);
                if (s.Folder != null && Path.GetDirectoryName(s.OpenFile) != s.Folder.TrimEnd('\\', '/'))
                {
                    string rel = Path.GetDirectoryName(s.OpenFile);
                    if (rel.StartsWith(s.Folder, StringComparison.OrdinalIgnoreCase)) rel = rel.Substring(s.Folder.Length).Trim('\\', '/');
                    if (rel.Length > 0) sub += " \u00B7 " + rel;
                }
            }
            title.Set(name != null ? Path.GetFileNameWithoutExtension(name) : (s != null ? s.Title : ""), sub);
            foreach (var c in new Control[] { btnZoomIn, btnZoomOut, btnZoom, btnFitW, btnFitP, btnPrev, btnNext, pageField, search, btnNote })
                c.Enabled = has;
            btnNight.Toggled = tone != 0;
            UpdateStar(); FillPages();
            UpdatePageUi(); UpdateZoomUi(); UpdateSearchUi(); UpdateBack();
            toolbar.Invalidate(true);
        }

        void UpdatePageUi()
        {
            bool has = V != null && V.Doc != null;
            if (!pageField.Box.Focused) pageField.Text = has ? (Math.Max(0, V.CurrentPage) + 1).ToString() : "";
            pageCount.Text = !has ? "" : L.Rtl ? V.Doc.PageCount + " /" : "/ " + V.Doc.PageCount;
        }

        void UpdateZoomUi()
        {
            bool has = V != null && V.Doc != null;
            btnZoom.SetLabel(!has ? "100%" : V.Fit == FitMode.Width ? L.T("Width") : V.Fit == FitMode.Page ? L.T("Page") : Math.Round(V.Zoom * 100) + "%");
            btnFitW.Toggled = has && V.Fit == FitMode.Width; btnFitP.Toggled = has && V.Fit == FitMode.Page;
            btnFitW.Invalidate(); btnFitP.Invalidate();
        }

        void UpdateSearchUi()
        {
            if (V == null || V.Doc == null || string.IsNullOrEmpty(V.Query)) { hitLbl.Text = ""; if (!search.Box.Focused) search.Text = V == null ? "" : V.Query ?? ""; return; }
            if (!search.Box.Focused) search.Text = V.Query;
            hitLbl.Text = V.Searching ? L.T("searching\u2026") : V.HitCount == 0 ? L.T("no matches") : (V.HitIndex + 1) + " / " + V.HitCount;
            UpdateBack();
        }

        void ShowHelp() { using (var d = new ShortcutsDialog()) d.ShowDialog(this); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var v = V;
            switch (keyData)
            {
                case Keys.Control | Keys.O: OpenFileDialogAndShow(); return true;
                case Keys.Control | Keys.N: NewSubjectDialog(); return true;
                case Keys.Control | Keys.Shift | Keys.N: if (!homeOn && cur != null && !cur.IsOpened) NewFolder(cur, cur.Folder); return true;
                case Keys.Control | Keys.F: if (focusMode) ToggleFocus(); search.Box.Focus(); search.Box.SelectAll(); return true;
                case Keys.Control | Keys.G: pageField.Box.Focus(); pageField.Box.SelectAll(); return true;
                case Keys.Control | Keys.L: if (!sidebarOn) SetSidebar(true); seg.Selected = 0; filter.Box.Focus(); filter.Box.SelectAll(); return true;
                case Keys.Control | Keys.B: SetSidebar(!sidebarOn); return true;
                case Keys.Control | Keys.D: SetTone((tone + 1) % 3); return true;
                case Keys.Control | Keys.K: if (subjects.Count > 0) FindAnyFile(); return true;
                case Keys.Control | Keys.P: DoPrint(); return true;
                case Keys.Control | Keys.Shift | Keys.M: if (V != null && V.Doc != null) btnNote.PerformClick2(); return true;
                case Keys.Control | Keys.Shift | Keys.H: if (V != null && V.HasSelection) DoHighlight(0, false); return true;
                case Keys.Control | Keys.T: if (V != null && V.HasSelection) Translate(null); return true;
                case Keys.Control | Keys.Z: if (!(search.Box.Focused || filter.Box.Focused || pageField.Box.Focused || editor.Box.Focused) && undoNote != null) { UndoDelete(); return true; } break;
                case Keys.Control | Keys.Tab: case Keys.Control | Keys.PageDown: if (subjects.Count > 0) strip.SelectedIndex = (strip.SelectedIndex + 1) % (subjects.Count + 1); return true;
                case Keys.Control | Keys.Shift | Keys.Tab: case Keys.Control | Keys.PageUp: if (subjects.Count > 0) strip.SelectedIndex = (strip.SelectedIndex - 1 + subjects.Count + 1) % (subjects.Count + 1); return true;
                case Keys.Alt | Keys.Home: ShowHome(); return true;
                case Keys.F5: RefreshLibrary(); return true;
                case Keys.F1: ShowHelp(); return true;
                case Keys.F11: ToggleFocus(); return true;
                case Keys.Escape: if (focusMode) { ToggleFocus(); return true; } break;
                case Keys.F3: DoSearch(1); return true;
                case Keys.Shift | Keys.F3: DoSearch(-1); return true;
                case Keys.Alt | Keys.Left: if (v != null) { v.GoBack(); UpdateBack(); } return true;
            }
            if (v != null && v.Doc != null)
            {
                bool inText = search.Box.Focused || filter.Box.Focused || pageField.Box.Focused;
                switch (keyData)
                {
                    case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Add: case Keys.Control | Keys.Shift | Keys.Oemplus: v.ZoomStep(1); return true;
                    case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract: v.ZoomStep(-1); return true;
                    case Keys.Control | Keys.D0: case Keys.Control | Keys.NumPad0: v.SetFit(FitMode.Width); S["fit"] = "width"; return true;
                    case Keys.Control | Keys.D9: v.SetFit(FitMode.Page); S["fit"] = "page"; return true;
                    case Keys.Control | Keys.D1: v.SetZoom(1f); return true;
                    case Keys.Control | Keys.C: if (!inText && v.HasSelection) { v.CopySelection(); return true; } break;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ======================= translate =======================

        /// <summary>Opens Google Translate in the browser with the selected text. Only happens when the user asks for it.</summary>
        void Translate(string lang)
        {
            if (V == null || !V.HasSelection) return;
            string text = V.SelectedText().Trim();
            if (text.Length == 0) return;
            if (lang == null) lang = S["translate"];
            if (Array.IndexOf(L.Codes, lang) < 0)
            {   // first time: ask for the language, then remember it
                var m = Menus.New();
                m.Items.Add(new ToolStripMenuItem(L.T("Translate into")) { Enabled = false });
                for (int i = 0; i < L.Codes.Length; i++) { string code = L.Codes[i]; m.Items.Add(Menus.Item(L.Names[i], () => Translate(code))); }
                Menus.Style(m);
                if (selBar.Visible) m.Show(selBar, new Point(0, selBar.Height + Ui.Px(4))); else m.Show(V, new Point(Ui.Px(40), Ui.Px(40)));
                return;
            }
            if (S["translate"] != lang) { S["translate"] = lang; S.Save(); }
            foreach (var x in subjects) if (x.View != null) x.View.TranslateTo = lang;
            selBar.Visible = false;
            string url = "https://translate.google.com/?sl=auto&tl=" + lang + "&op=translate", q = Uri.EscapeDataString(text.Replace("\r\n", "\n"));
            try
            {
                if (q.Length < 1800) Os.Open(url + "&text=" + q);
                else
                {   // too long for a web address
                    Clipboard.SetText(text);
                    Os.Open(url);
                    ShowToast(L.T("Text copied. Paste it into the page with Ctrl+V."), 7000);
                }
            }
            catch (Exception ex) { Ui.Msg(this, ex.Message, L.T("Translate online"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // ======================= wheel & focus =======================

        /// <summary>Scrolls what is under the pointer. Without this the wheel goes to the control with the keyboard focus, so the page looks frozen.</summary>
        public bool PreFilterMessage(ref Message m)
        {
            const int Wheel = 0x020A, SideWheel = 0x020E;
            if ((m.Msg >= 0x0100 && m.Msg <= 0x0109) || (m.Msg >= 0x0200 && m.Msg <= 0x020E)) log.LastInput = DateTime.Now;
            if (m.Msg != Wheel && m.Msg != SideWheel) return false;
            var from = FromHandle(m.HWnd) ?? FromChildHandle(m.HWnd);
            if (from == null || from.FindForm() != this) return false; // a menu or a dialog
            Control c = this;
            while (true)
            {
                var next = c.GetChildAtPoint(c.PointToClient(MousePosition), GetChildAtPointSkip.Invisible);
                if (next == null) break;
                c = next;
            }
            if (c == this || c == from || c is TextBoxBase) return false;
            var page = c as PdfView;
            if (page != null) { page.TakeWheel(ref m); return true; }
            if (m.Msg == SideWheel) return false;
            int delta = (short)((long)m.WParam >> 16 & 0xFFFF);
            var at = c.PointToClient(MousePosition);
            typeof(Control).GetMethod("OnMouseWheel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(c, new object[] { new HandledMouseEventArgs(MouseButtons.None, 0, at.X, at.Y, delta) });
            return true;
        }

        bool wasMinimized;

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (WindowState == FormWindowState.Minimized) { wasMinimized = true; return; }
            if (wasMinimized && IsHandleCreated) { wasMinimized = false; BeginInvoke((Action)Restored); }
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (IsHandleCreated) BeginInvoke((Action)RefocusPage);
        }

        void Restored()
        {
            if (IsDisposed) return;
            RoundCard();
            if (V != null && !homeOn) V.Wake();
            Invalidate(true);
            RefocusPage();
        }

        /// <summary>Gives the page the keyboard again, unless the user is typing somewhere.</summary>
        void RefocusPage()
        {
            if (IsDisposed || homeOn || V == null || !V.Visible || ActiveForm != this) return;
            if (search.Box.Focused || filter.Box.Focused || pageField.Box.Focused || editor.Visible) return;
            if (!V.Focused) V.Focus();
        }

        // ======================= drag & drop =======================

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Effect = DragDropEffects.Copy;
            if (welcome.Visible) { welcome.DragActive = true; return; }
            var items = e.Data.GetData(DataFormats.FileDrop) as string[];
            bool dirs = items != null && items.Any(Directory.Exists);
            overlay.Message = dirs ? L.T("Drop to add this folder to your shelf") : homeOn || cur == null || cur.IsOpened ? L.T("Drop to open") : L.T("Drop to open") + " \u00B7 " + L.F("or drop on the file list to add to \u201C{0}\u201D", cur.Title);
            overlay.Bounds = homeOn || !sidebar.Visible ? body.ClientRectangle : card.Bounds;
            overlay.Visible = true; overlay.BringToFront();
        }

        protected override void OnDragDrop(DragEventArgs e) { base.OnDragDrop(e); overlay.Visible = false; HandleDrop(e); }

        void HandleDrop(DragEventArgs e)
        {
            var items = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (items == null) return;
            BeginInvoke((Action)(() => { foreach (var f in items) OpenExternal(f); }));
        }

        // ======================= single instance =======================

        void OpenFromOtherCopy(string text)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate(); BringToFront();
            foreach (var f in text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)) OpenExternal(f.Trim());
        }

        void StartPipeServer()
        {
            if (!Os.Win)
            {
                var poll = new System.Windows.Forms.Timer { Interval = 400 };
                poll.Tick += (o, e) => { if (closing) poll.Stop(); else foreach (var x in Os.TakeInbox().ToList()) OpenFromOtherCopy(x); };
                poll.Start();
                Os.WatchSideways(this, n => { if (Form.ActiveForm == this && V != null) V.ScrollSideways(n); });
                return;
            }
            var t = new Thread(() =>
            {
                while (!closing)
                {
                    try
                    {
                        using (var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1))
                        {
                            server.WaitForConnection();
                            string text;
                            using (var r = new StreamReader(server)) text = r.ReadToEnd();
                            BeginInvoke((Action)(() => OpenFromOtherCopy(text)));
                        }
                    }
                    catch { Thread.Sleep(1000); }
                }
            }) { IsBackground = true, Name = "single-instance" };
            t.Start();
        }

        // ======================= closing =======================

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            closing = true;
            if (focusMode) ToggleFocus();
            foreach (var s in subjects) { RememberPage(s); if (s.OpenFile != null) S["open." + s.Key] = s.OpenFile; }
            S.SetBool("sidebar", sidebarOn);
            S["tone"] = tone.ToString(); S["dark"] = null;
            S["sidebarWidth"] = sidebarWidth.ToString();
            S.SetBool("win.max", WindowState == FormWindowState.Maximized);
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            S["win.x"] = b.X.ToString(); S["win.y"] = b.Y.ToString(); S["win.w"] = b.Width.ToString(); S["win.h"] = b.Height.ToString();
            S.SetList("root.", roots);
            S.SetList("opened.", opened);
            S.Save();
            if (editor.Visible) editor.Close();
            FlushNotes();
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnSystemPrefs;
            Theme.Changed -= ApplyTheme;
            foreach (var w in watchers) w.Dispose();
            foreach (var s in subjects) if (s.View != null) s.View.CloseDoc();
            Converter.Shutdown();
        }
    }

    static class PasswordPrompt
    {
        public static string Ask(IWin32Window owner, string file)
        {
            using (var f = new Form { RightToLeft = L.Dir, Text = L.T("Password needed"), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Font = Theme.Font(9.5f), Padding = new Padding(12), BackColor = Theme.Current.Surface, ForeColor = Theme.Current.Text })
            {
                var lay = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill };
                var lbl = new Label { Text = L.F("\u201C{0}\u201D is protected. Enter its password:", file), AutoSize = true };
                var tb = new TextBox { UseSystemPasswordChar = true, Width = Ui.Px(300) };
                var ok = new Button { Text = L.T("Open"), DialogResult = DialogResult.OK, AutoSize = true };
                var cancel = new Button { Text = L.T("Cancel"), DialogResult = DialogResult.Cancel, AutoSize = true };
                var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true };
                btns.Controls.Add(ok); btns.Controls.Add(cancel);
                lay.Controls.Add(lbl); lay.Controls.Add(tb); lay.Controls.Add(btns);
                f.Controls.Add(lay);
                f.AcceptButton = ok; f.CancelButton = cancel;
                f.HandleCreated += (o, e) => Theme.TitleBar(f);
                return f.ShowDialog(owner) == DialogResult.OK ? tb.Text : null;
            }
        }
    }
}
