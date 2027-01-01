using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>Row of colour dots to pick a subject colour.</summary>
    class ColorPicker : Painted
    {
        public int Selected;
        int hover = -1;
        public ColorPicker() { Height = Ui.Px(30); Width = Theme.SubjectColors.Length * Ui.Px(30); Cursor = Cursors.Hand; }
        int At(int x) { int i = x / Ui.Px(30); return i >= 0 && i < Theme.SubjectColors.Length ? i : -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = At(Ui.Mx(this, e.X)); if (h != hover) { hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); int i = At(Ui.Mx(this, e.X)); if (i >= 0) { Selected = i; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var T = Theme.Current;
            g.Clear(Parent != null ? Parent.BackColor : T.Surface);
            Ui.Mirror(g, this);
            Ui.Smooth(g);
            for (int i = 0; i < Theme.SubjectColors.Length; i++)
            {
                float cx = i * Ui.Px(30) + Ui.Px(15), cy = Height / 2f, r = Ui.Px(i == hover ? 10 : 9);
                if (i == Selected) using (var p = new Pen(Theme.SubjectColors[i], 2f)) g.DrawEllipse(p, cx - Ui.Px(13), cy - Ui.Px(13), Ui.Px(26), Ui.Px(26));
                using (var b = new SolidBrush(Theme.SubjectColors[i])) g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
            }
        }
    }

    /// <summary>Message box in the app's own style (Linux, where Mono's is hard to read).</summary>
    class MsgDialog : Form
    {
        public static DialogResult Show(IWin32Window owner, string text, string title, MessageBoxButtons buttons)
        {
            using (var d = new MsgDialog(text, title, buttons, owner == null))
                return d.ShowDialog(owner);
        }

        MsgDialog(string text, string title, MessageBoxButtons buttons, bool alone)
        {
            var T = Theme.Current;
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = alone;
            StartPosition = alone ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            BackColor = T.Surface; ForeColor = T.Text; Font = Theme.Font(9.5f); KeyPreview = true; RightToLeft = L.Dir;
            int pad = Ui.Px(24), w = Ui.Px(440), y = Ui.Px(20);
            Controls.Add(new Label { Text = title, Font = Theme.Font(13f, FontStyle.Bold), AutoSize = false, Bounds = new Rectangle(pad, y, w - 2 * pad, Ui.Px(30)), ForeColor = T.Text });
            y += Ui.Px(38);
            int h = TextRenderer.MeasureText(text, Font, new Size(w - 2 * pad - Ui.Px(10), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Ui.Px(12);
            h = Math.Min(h, Ui.Px(420));
            Controls.Add(new Label { Text = text, UseMnemonic = false, AutoSize = false, Bounds = new Rectangle(pad, y, w - 2 * pad, h), ForeColor = T.Text });
            y += h + Ui.Px(14);
            bool yesNo = buttons == MessageBoxButtons.YesNo;
            DialogResult good = yesNo ? DialogResult.Yes : DialogResult.OK, bad = yesNo ? DialogResult.No : buttons == MessageBoxButtons.OKCancel ? DialogResult.Cancel : DialogResult.OK;
            var ok = new IconButton(Ico.Plus, null, L.T(yesNo ? "Yes" : "OK")) { Primary = true, ShowIcon = false }; ok.FitSize();
            ok.SetBounds(w - pad - Math.Max(ok.Width, Ui.Px(96)), y, Math.Max(ok.Width, Ui.Px(96)), ok.Height);
            ok.Click += (o, e) => { DialogResult = good; };
            Controls.Add(ok);
            if (bad != good)
            {
                var no = new IconButton(Ico.Close, null, L.T(yesNo ? "No" : "Cancel")) { Outline = true, ShowIcon = false }; no.FitSize();
                int nw = Math.Max(no.Width, Ui.Px(88)); no.SetBounds(ok.Left - Ui.Px(10) - nw, y, nw, no.Height);
                no.Click += (o, e) => { DialogResult = bad; };
                Controls.Add(no);
            }
            ClientSize = new Size(w, y + ok.Height + Ui.Px(20));
            KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Enter) { DialogResult = good; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) DialogResult = bad;
                else if (e.Control && e.KeyCode == Keys.C) { try { Clipboard.SetText(title + "\n\n" + text); } catch { } }
            };
        }
    }

    /// <summary>Small themed dialog: a name field, plus optional location list and colour picker.</summary>
    class AskDialog : Form
    {
        public readonly TextField Field;
        public ComboBox Where;
        public ColorPicker Colors;
        readonly Label error;
        readonly IconButton ok, cancel;
        readonly List<string> places = new List<string>();
        public Func<string, string> Validate; // returns an error message or null
        int y;

        AskDialog(string title, string message, string okText)
        {
            var T = Theme.Current;
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = T.Surface; ForeColor = T.Text;
            Font = Theme.Font(9.5f);
            KeyPreview = true;
            RightToLeft = L.Dir;
            int w = Ui.Px(440), pad = Ui.Px(24);
            y = Ui.Px(20);
            var head = new Label { Text = title, Font = Theme.Font(13f, FontStyle.Bold), AutoSize = false, Bounds = new Rectangle(pad, y, w - 2 * pad, Ui.Px(30)), ForeColor = T.Text };
            Controls.Add(head); y += Ui.Px(32);
            if (!string.IsNullOrEmpty(message))
            {
                var msg = new Label { Text = message, AutoSize = false, Bounds = new Rectangle(pad, y, w - 2 * pad, Ui.Px(52)), ForeColor = T.TextDim };
                Controls.Add(msg); y += Ui.Px(54);
            }
            Field = new TextField("") { HasIcon = false, Bounds = new Rectangle(pad, y, w - 2 * pad, Ui.Px(34)) };
            Field.ApplyTheme();
            Controls.Add(Field); y += Ui.Px(36);
            error = new Label { AutoSize = false, Bounds = new Rectangle(pad, y, w - 2 * pad, Ui.Px(20)), ForeColor = Color.FromArgb(220, 60, 60), Font = Theme.Font(8.75f) };
            Controls.Add(error); y += Ui.Px(24);
            ok = new IconButton(Ico.Plus, null, okText) { Primary = true, ShowIcon = false }; ok.FitSize();
            cancel = new IconButton(Ico.Close, null, L.T("Cancel")) { Outline = true, ShowIcon = false }; cancel.FitSize();
            ok.Width = Math.Max(ok.Width, Ui.Px(96)); cancel.Width = Math.Max(cancel.Width, Ui.Px(88));
            ok.Click += (o, e) => TryOk();
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok); Controls.Add(cancel);
            ClientSize = new Size(w, y);
            Field.Box.TextChanged += (o, e) => error.Text = "";
            KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Enter && !(ActiveControl is ComboBox && ((ComboBox)ActiveControl).DroppedDown)) { TryOk(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
            HandleCreated += (o, e) => Theme.TitleBar(this);
            Shown += (o, e) => { Field.Box.Focus(); Field.Box.SelectAll(); };
        }

        void AddRowLabel(string text)
        {
            int pad = Ui.Px(24);
            Controls.Add(new Label { Text = text, AutoSize = false, Bounds = new Rectangle(pad, y, ClientSize.Width - 2 * pad, Ui.Px(22)), ForeColor = Theme.Current.TextDim, Font = Theme.Font(8.75f, FontStyle.Bold) });
            y += Ui.Px(24);
        }

        void AddWhere(List<string> roots, string selected)
        {
            int pad = Ui.Px(24);
            AddRowLabel(L.T("SAVE IN"));
            Where = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Bounds = new Rectangle(pad, y, ClientSize.Width - 2 * pad, Ui.Px(30)), BackColor = Theme.Current.Dark ? Theme.Current.Bg : Theme.Current.Surface, ForeColor = Theme.Current.Text };
            foreach (var r in roots) { places.Add(r); Where.Items.Add(PlaceLabel(r)); }
            Where.Items.Add(L.T("Choose another folder\u2026"));
            int si = places.FindIndex(p => string.Equals(p, selected, StringComparison.OrdinalIgnoreCase));
            Where.SelectedIndex = Math.Max(0, si);
            int last = Where.SelectedIndex;
            Where.SelectedIndexChanged += (o, e) =>
            {
                if (Where.SelectedIndex != Where.Items.Count - 1) { last = Where.SelectedIndex; return; }
                string p = FolderPicker.Pick(this, L.T("Where should the new subject be saved?"), places.Count > 0 ? places[Math.Max(0, last)] : null);
                if (p == null) { Where.SelectedIndex = last; return; }
                places.Add(p); Where.Items.Insert(Where.Items.Count - 1, PlaceLabel(p));
                Where.SelectedIndex = last = places.Count - 1;
            };
            Controls.Add(Where); y += Ui.Px(40);
        }

        static string PlaceLabel(string root)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string shown = !string.IsNullOrEmpty(home) && root.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + root.Substring(home.Length) : root;
            return Path.GetFileName(root.TrimEnd('\\', '/')) + "   \u2014   " + shown;
        }

        void AddColors(int selected)
        {
            int pad = Ui.Px(24);
            AddRowLabel(L.T("COLOUR"));
            Colors = new ColorPicker { Selected = selected };
            Colors.Location = new Point(Ui.Fx(pad - Ui.Px(2), Colors.Width, ClientSize.Width), y);
            Controls.Add(Colors); y += Ui.Px(40);
        }

        void Finish()
        {
            int pad = Ui.Px(24);
            y += Ui.Px(8);
            int okX = ClientSize.Width - pad - ok.Width;
            ok.Location = new Point(Ui.Fx(okX, ok.Width, ClientSize.Width), y);
            cancel.Location = new Point(Ui.Fx(okX - Ui.Px(8) - cancel.Width, cancel.Width, ClientSize.Width), y);
            ClientSize = new Size(ClientSize.Width, y + ok.Height + Ui.Px(20));
        }

        void TryOk()
        {
            string name = Field.Text.Trim();
            string err = NameError(name) ?? (Validate != null ? Validate(name) : null);
            if (err != null) { error.Text = err; Field.Box.Focus(); return; }
            DialogResult = DialogResult.OK; Close();
        }

        public static string NameError(string name)
        {
            if (name.Length == 0) return L.T("Please type a name.");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return L.T("A name can\u2019t contain:") + "  \\ / : * ? \" < > |";
            if (name == "." || name == ".." || name.EndsWith(".")) return L.T("Please choose another name.");
            if (name.Length > 120) return L.T("That name is too long.");
            return null;
        }

        public string SelectedPlace { get { return Where == null || places.Count == 0 ? null : places[Math.Max(0, Math.Min(places.Count - 1, Where.SelectedIndex))]; } }

        /// <summary>Asks for a single name. Returns null if cancelled.</summary>
        public static string AskName(IWin32Window owner, string title, string message, string initial, string okText, Func<string, string> validate)
        {
            using (var d = new AskDialog(title, message, okText))
            {
                d.Field.Text = initial ?? "";
                d.Validate = validate;
                d.Finish();
                return d.ShowDialog(owner) == DialogResult.OK ? d.Field.Text.Trim() : null;
            }
        }

        /// <summary>New subject: name, where to save it, colour.</summary>
        public static bool NewSubject(IWin32Window owner, List<string> roots, string selectedRoot, out string name, out string root, out int color)
        {
            name = null; root = null; color = 0;
            using (var d = new AskDialog(L.T("New subject"), L.T("A subject is a folder on your PC. Add your PDFs, Word and PowerPoint files to it."), L.T("Create")))
            {
                d.Field.Placeholder = L.T("e.g. Mathematics");
                d.AddWhere(roots, selectedRoot);
                d.AddColors(new Random().Next(Theme.SubjectColors.Length));
                d.Validate = n =>
                {
                    string place = d.SelectedPlace;
                    if (place == null) return L.T("Choose where to save it.");
                    return Directory.Exists(Path.Combine(place, n)) ? L.F("There is already a folder called \u201C{0}\u201D there.", n) : null;
                };
                d.Finish();
                if (d.ShowDialog(owner) != DialogResult.OK) return false;
                name = d.Field.Text.Trim(); root = d.SelectedPlace; color = d.Colors.Selected;
                return true;
            }
        }
    }
}
