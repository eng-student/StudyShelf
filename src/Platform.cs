using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>What differs between Windows and Linux: file dialogs, file manager, trash, dark mode, one-window handling.</summary>
    static class Os
    {
        public static readonly bool Win = Environment.OSVersion.Platform == PlatformID.Win32NT;

        // ---------- running small helper programs (Linux) ----------

        /// <summary>Quotes one argument for Mono, which splits argument strings the way a shell does.</summary>
        static string Q(string s) { return "'" + s.Replace("'", "'\\''") + "'"; }

        public static string Args(params string[] a) { return string.Join(" ", a.Select(Q)); }

        public static string Which(string name)
        {
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin").Split(':'))
            {
                if (d.Length == 0) continue;
                string p = Path.Combine(d, name);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        /// <summary>Runs a program and returns its exit code (-1: missing or too slow). owner stays painted but can't be clicked meanwhile.</summary>
        static int Run(string exe, out string output, out string error, Form owner, int timeout, params string[] args)
        {
            output = error = "";
            string path = Which(exe);
            if (path == null) return -1;
            var so = new StringBuilder(); var se = new StringBuilder();
            using (var p = new Process())
            {
                p.StartInfo = new ProcessStartInfo(path, Args(args))
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
                p.OutputDataReceived += (o, e) => { if (e.Data != null) lock (so) so.Append(e.Data).Append('\n'); };
                p.ErrorDataReceived += (o, e) => { if (e.Data != null) lock (se) se.Append(e.Data).Append('\n'); };
                if (owner != null) owner.Enabled = false;
                try
                {
                    p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    var sw = Stopwatch.StartNew();
                    while (!p.WaitForExit(25))
                    {
                        if (owner != null) Application.DoEvents();
                        if (timeout > 0 && sw.ElapsedMilliseconds > timeout) { try { p.Kill(); } catch { } return -1; }
                    }
                    p.WaitForExit(); // flush the last lines
                }
                finally { if (owner != null && !owner.IsDisposed) { owner.Enabled = true; owner.Activate(); } }
                lock (so) output = so.ToString(); lock (se) error = se.ToString().Trim();
                return p.ExitCode;
            }
        }

        public static string FileUri(string path)
        {
            if (Win) return new Uri(path).AbsoluteUri;
            return "file://" + string.Join("/", path.Split('/').Select(Uri.EscapeDataString)).Replace("'", "%27");
        }

        [DllImport("libc", EntryPoint = "_exit")] public static extern void Quit(int code);

        // ---------- overwriting files safely ----------

        public static bool SamePath(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), Win ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        /// <summary>Moves a finished temporary file over dst. If dst is in use or can't be written, dst keeps its old content.</summary>
        public static void PutFile(string tmp, string dst)
        {
            if (!File.Exists(dst)) { File.Move(tmp, dst); return; }
            if (Win) { File.Copy(tmp, dst, true); File.Delete(tmp); return; } // refuses, without touching dst, when dst is open
            // Linux: File.Copy empties dst before it notices that it is open. Renaming swaps the whole file in one step.
            if (rename(Encoding.UTF8.GetBytes(tmp + "\0"), Encoding.UTF8.GetBytes(dst + "\0")) != 0) throw new IOException(L.T("Couldn\u2019t save") + ": " + dst);
        }

        [DllImport("libc", SetLastError = true)] static extern int rename(byte[] from, byte[] to);

        /// <summary>Copies src over dst. Does nothing when both are the same file.</summary>
        public static void CopyOver(string src, string dst)
        {
            if (SamePath(src, dst)) return;
            string tmp = dst + ".tmp" + Guid.NewGuid().ToString("N").Substring(0, 6);
            try { File.Copy(src, tmp); PutFile(tmp, dst); }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        // ---------- opening things ----------

        /// <summary>Opens a file, folder or web address in its usual program.</summary>
        public static void Open(string target)
        {
            if (Win) { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); return; }
            string x = Which("xdg-open");
            if (x == null) throw new Exception("xdg-open is missing (package xdg-utils).");
            using (Process.Start(new ProcessStartInfo(x, Args(target)) { UseShellExecute = false })) { }
        }

        /// <summary>Shows the file in the file manager, selected.</summary>
        public static void Reveal(string file)
        {
            try
            {
                if (Win) { Process.Start("explorer.exe", "/select,\"" + file + "\""); return; }
                string a, b;
                if (Run("gdbus", out a, out b, null, 4000, "call", "--session", "--dest", "org.freedesktop.FileManager1", "--object-path", "/org/freedesktop/FileManager1",
                    "--method", "org.freedesktop.FileManager1.ShowItems", "['" + FileUri(file) + "']", "") != 0)
                    Open(Path.GetDirectoryName(file));
            }
            catch { }
        }

        // ---------- recycle bin / trash ----------

        public static void Trash(string path, bool isDir)
        {
            if (Win) { WinRecycle(path, isDir); return; }
            string a, b;
            int code = Run("gio", out a, out b, null, 60000, "trash", "--", path);
            if (code != 0) throw new Exception(b.Length > 0 ? b : "gio trash");
        }

        [MethodImpl(MethodImplOptions.NoInlining)] // Microsoft.VisualBasic isn't there on Linux: only touch it on Windows
        static void WinRecycle(string path, bool isDir)
        {
            if (isDir) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        // ---------- dark mode ----------

        public static bool LinuxIsDark()
        {
            try
            {
                string a, b;
                if (Run("gsettings", out a, out b, null, 2000, "get", "org.gnome.desktop.interface", "color-scheme") == 0) return a.Contains("dark");
            }
            catch { }
            return false;
        }

        /// <summary>Mono draws scroll bars and its own dialogs in Windows 95 beige; use the app's greys instead.</summary>
        public static void SystemColors(Theme t, bool dark)
        {
            try
            {
                const BindingFlags any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                var asm = typeof(Color).Assembly;
                var old = (uint[])asm.GetType("System.Drawing.KnownColors").GetField("ArgbValues", any).GetValue(null);
                var table = asm.GetType("System.Drawing.KnownColorTable");
                table.GetMethod("EnsureColorTable", any).Invoke(null, null);
                var now = (int[])table.GetField("s_colorTable", any).GetValue(null);
                Action<KnownColor, Color> set = (k, c) => { old[(int)k] = (uint)c.ToArgb(); now[(int)k] = c.ToArgb(); };
                Color face = dark ? Theme.Mix(t.Bg, Color.White, 0.16f) : Theme.Mix(t.Bg, Color.Black, 0.05f);
                foreach (var k in new[] { KnownColor.Control, KnownColor.ControlLight, KnownColor.ButtonFace, KnownColor.Menu, KnownColor.MenuBar }) set(k, face);
                set(KnownColor.ScrollBar, t.Bg);
                foreach (var k in new[] { KnownColor.ControlLightLight, KnownColor.ButtonHighlight }) set(k, Theme.Mix(face, Color.White, dark ? 0.12f : 0.7f));
                foreach (var k in new[] { KnownColor.ControlDark, KnownColor.ButtonShadow }) set(k, Theme.Mix(face, Color.Black, 0.18f));
                set(KnownColor.ControlDarkDark, Theme.Mix(face, Color.Black, 0.35f));
                foreach (var k in new[] { KnownColor.ControlText, KnownColor.WindowText, KnownColor.MenuText }) set(k, t.Text);
                set(KnownColor.Window, t.Surface); set(KnownColor.Highlight, t.Accent); set(KnownColor.HighlightText, t.AccentText);
            }
            catch { }
        }

        public static string Short(string path)
        {
            string home = Win ? null : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return !string.IsNullOrEmpty(home) && (path + "/").StartsWith(home + "/", StringComparison.Ordinal) ? "~" + path.Substring(home.Length) : path;
        }

        // ---------- two-finger left/right (Linux) ----------
        // Mono ignores X11 buttons 6 and 7, which is how sideways scrolling arrives. Listen for them on a connection of our own.

        [StructLayout(LayoutKind.Sequential)] struct XIEventMask { public int Device, Len; public IntPtr Mask; }
        [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(string name);
        [DllImport("libX11.so.6")] static extern IntPtr XDefaultRootWindow(IntPtr d);
        [DllImport("libX11.so.6")] static extern int XQueryExtension(IntPtr d, string name, out int opcode, out int ev, out int err);
        [DllImport("libX11.so.6")] static extern int XNextEvent(IntPtr d, IntPtr ev);
        [DllImport("libX11.so.6")] static extern int XGetEventData(IntPtr d, IntPtr cookie);
        [DllImport("libX11.so.6")] static extern void XFreeEventData(IntPtr d, IntPtr cookie);
        [DllImport("libX11.so.6")] static extern int XFlush(IntPtr d);
        [DllImport("libXi.so.6")] static extern int XIQueryVersion(IntPtr d, ref int major, ref int minor);
        [DllImport("libXi.so.6")] static extern int XISelectEvents(IntPtr d, IntPtr win, ref XIEventMask mask, int n);

        public static void WatchSideways(Form form, Action<int> scroll)
        {
            var th = new Thread(() =>
            {
                try
                {
                    IntPtr d = XOpenDisplay(null);
                    if (d == IntPtr.Zero) return;
                    int op, a, b, major = 2, minor = 1;
                    if (XQueryExtension(d, "XInputExtension", out op, out a, out b) == 0 || XIQueryVersion(d, ref major, ref minor) != 0) return;
                    const int RawButtonPress = 15, GenericEvent = 35;
                    IntPtr bits = Marshal.AllocHGlobal(4); Marshal.WriteInt32(bits, 1 << RawButtonPress);
                    var m = new XIEventMask { Device = 1 /* all master devices */, Len = 4, Mask = bits };
                    XISelectEvents(d, XDefaultRootWindow(d), ref m, 1); XFlush(d);
                    IntPtr ev = Marshal.AllocHGlobal(192);
                    while (!form.IsDisposed)
                    {
                        XNextEvent(d, ev);
                        // XGenericEventCookie on 64-bit: type 0, extension 32, evtype 36, data 48; XIRawEvent: button number at 56
                        if (Marshal.ReadInt32(ev, 0) != GenericEvent || Marshal.ReadInt32(ev, 32) != op || XGetEventData(d, ev) == 0) continue;
                        int button = Marshal.ReadInt32(ev, 36) == RawButtonPress ? Marshal.ReadInt32(Marshal.ReadIntPtr(ev, 48), 56) : 0;
                        XFreeEventData(d, ev);
                        if (button == 6 || button == 7) form.BeginInvoke((Action)(() => scroll(button == 6 ? -1 : 1)));
                    }
                }
                catch { /* no XInput here: Shift + wheel still scrolls sideways */ }
            }) { IsBackground = true, Name = "sideways" };
            th.Start();
        }

        // ---------- file dialogs ----------

        static string DialogTool()
        {
            bool kde = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").IndexOf("KDE", StringComparison.OrdinalIgnoreCase) >= 0;
            string z = Which("zenity") != null ? "zenity" : null, k = Which("kdialog") != null ? "kdialog" : null;
            return kde ? k ?? z : z ?? k;
        }

        /// <summary>True when a desktop dialog was shown; files is empty if it was cancelled.</summary>
        static bool Desktop(Form owner, string title, string filter, string start, bool save, bool folder, out string[] files)
        {
            files = new string[0];
            if (Win) return false;
            string tool = DialogTool();
            if (tool == null) return false;
            var a = new List<string>();
            var f = (filter ?? "").Split('|');
            if (tool == "zenity")
            {
                a.Add("--file-selection"); a.Add("--title=" + title);
                if (folder) a.Add("--directory");
                else if (save) a.Add("--save");
                else { a.Add("--multiple"); a.Add("--separator=\n"); }
                if (!string.IsNullOrEmpty(start)) a.Add("--filename=" + start + (folder && !start.EndsWith("/") ? "/" : ""));
                for (int i = 0; i + 1 < f.Length; i += 2) a.Add("--file-filter=" + f[i].Replace("|", " ") + " | " + BothCases(f[i + 1]));
            }
            else
            {
                a.Add("--title"); a.Add(title);
                if (!folder && !save) { a.Add("--multiple"); a.Add("--separate-output"); }
                a.Add(folder ? "--getexistingdirectory" : save ? "--getsavefilename" : "--getopenfilename");
                a.Add(string.IsNullOrEmpty(start) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : start);
                if (!folder && f.Length > 1)
                {
                    var parts = new List<string>();
                    for (int i = 0; i + 1 < f.Length; i += 2) parts.Add(f[i] + " (" + BothCases(f[i + 1]) + ")");
                    a.Add(string.Join("|", parts));
                }
            }
            string so, se;
            var sw = Stopwatch.StartNew();
            int code = Run(tool, out so, out se, owner, 0, a.ToArray());
            if (code == 0) files = so.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return code == 0 || code == 1 || sw.ElapsedMilliseconds > 2500; // 1 = cancelled; another code right away: the tool doesn't work here, use the built-in dialog
        }

        /// <summary>"*.pdf;*.doc" to "*.pdf *.PDF *.doc *.DOC" (Linux file names are case sensitive).</summary>
        static string BothCases(string patterns)
        {
            if (patterns == "*.*") return "*";
            return string.Join(" ", patterns.Split(';').Select(p => p + " " + p.ToUpperInvariant()));
        }

        public static string[] AskOpen(Form owner, string title, string filter)
        {
            string[] r;
            if (Desktop(owner, title, filter, null, false, false, out r)) return r;
            using (var dlg = new OpenFileDialog { Filter = filter, Multiselect = true, Title = title })
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileNames : new string[0];
        }

        /// <summary>Where to save, or null when cancelled.</summary>
        public static string AskSave(Form owner, string title, string filter, string dir, string name)
        {
            string[] r;
            if (Desktop(owner, title, filter, Path.Combine(dir ?? "", name), true, false, out r))
            {
                if (r.Length == 0) return null;
                string ext = Path.GetExtension(name), f = r[0];
                if (!f.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                {   // the desktop dialog asked about overwriting "x", not "x.pdf"
                    f += ext;
                    if (File.Exists(f) && Ui.Msg(owner, L.F("{0} already exists. Replace it?", Path.GetFileName(f)), title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return null;
                }
                return f;
            }
            using (var dlg = new SaveFileDialog { Filter = filter, FileName = name, InitialDirectory = dir })
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
        }

        /// <summary>False: no desktop dialog available, use another one.</summary>
        public static bool AskFolder(Form owner, string title, string start, out string path)
        {
            string[] r; path = null;
            if (!Desktop(owner, title, null, Directory.Exists(start ?? "") ? start : null, false, true, out r)) return false;
            if (r.Length > 0) path = r[0];
            return true;
        }

        // ---------- one window (Linux; Windows uses a mutex and a named pipe) ----------

        static FileStream lockFile;
        static string InboxDir
        {
            get
            {
                string b = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
                if (string.IsNullOrEmpty(b) || !Directory.Exists(b)) b = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyShelf");
                return Path.Combine(b, "studyshelf-inbox");
            }
        }

        /// <summary>True for the first copy. Another copy leaves its files in a small inbox folder that the first one watches.</summary>
        public static bool TakeLock(string[] args)
        {
            try
            {
                Directory.CreateDirectory(InboxDir);
                lockFile = new FileStream(Path.Combine(InboxDir, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
                try { lockFile.Lock(0, 1); }
                catch (IOException)
                {
                    lockFile.Dispose(); lockFile = null;
                    string name = Path.Combine(InboxDir, Guid.NewGuid().ToString("N"));
                    File.WriteAllText(name + ".tmp", string.Join("\n", args) + "\n", new UTF8Encoding(false));
                    File.Move(name + ".tmp", name + ".open");
                    return false;
                }
                foreach (var f in Directory.GetFiles(InboxDir, "*.open")) File.Delete(f);
            }
            catch { }
            return true;
        }

        public static void ReleaseLock() { if (lockFile != null) { try { lockFile.Dispose(); } catch { } lockFile = null; } }

        /// <summary>File lists left by other copies since the last call.</summary>
        public static IEnumerable<string> TakeInbox()
        {
            string[] files;
            try { files = Directory.GetFiles(InboxDir, "*.open"); } catch { yield break; }
            foreach (var f in files)
            {
                string t = null;
                try { t = File.ReadAllText(f, Encoding.UTF8); File.Delete(f); } catch { }
                if (t != null) yield return t;
            }
        }
    }
}
