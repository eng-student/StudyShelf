using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace StudyShelf
{
    enum OfficeKind { None, Word, PowerPoint, Excel }

    /// <summary>
    /// Converts Word / PowerPoint / Excel files to PDF, once, into a cache folder.
    /// Uses Microsoft Office if installed (best quality), otherwise LibreOffice.
    /// Runs on one background thread so the UI never freezes.
    /// </summary>
    static class Converter
    {
        static readonly string[] WordExt = { ".doc", ".docx", ".docm", ".dot", ".dotx", ".rtf", ".odt" };
        static readonly string[] PptExt = { ".ppt", ".pptx", ".pptm", ".pps", ".ppsx", ".pot", ".potx", ".odp" };
        static readonly string[] XlsExt = { ".xls", ".xlsx", ".xlsm", ".ods" };

        public static string CacheDir;

        public static event Action<string> Status;

        class Job { public string Src; public Action<string, string> Done; }
        static readonly LinkedList<Job> queue = new LinkedList<Job>();
        static Thread thread;
        static string busyWith;

        static object word, ppt, excel;

        public static OfficeKind KindOf(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (WordExt.Contains(ext)) return OfficeKind.Word;
            if (PptExt.Contains(ext)) return OfficeKind.PowerPoint;
            if (XlsExt.Contains(ext)) return OfficeKind.Excel;
            return OfficeKind.None;
        }

        public static bool IsOffice(string path) { return KindOf(path) != OfficeKind.None; }

        /// <summary>Cache file name depends on path + modified time + size, so edited files are re-converted.</summary>
        public static string CachedPdfPath(string src)
        {
            var fi = new FileInfo(src);
            string key = src.ToLowerInvariant() + "|" + (fi.Exists ? fi.LastWriteTimeUtc.Ticks + "|" + fi.Length : "");
            string hash;
            using (var sha = SHA1.Create())
                hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").Substring(0, 12).ToLowerInvariant();
            string name = Path.GetFileNameWithoutExtension(src);
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (name.Length > 60) name = name.Substring(0, 60);
            return Path.Combine(CacheDir, name + "_" + hash + ".pdf");
        }

        public static bool IsConverted(string src) { return File.Exists(CachedPdfPath(src)); }

        public static int PendingCount { get { lock (queue) return queue.Count + (busyWith != null ? 1 : 0); } }

        /// <summary>Queue a conversion. done(pdfPath, error) is called on the converter thread.</summary>
        public static void Enqueue(string src, Action<string, string> done, bool urgent)
        {
            lock (queue)
            {
                var existing = queue.FirstOrDefault(j => string.Equals(j.Src, src, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    if (done != null) existing.Done += done;
                    if (urgent) { queue.Remove(existing); queue.AddFirst(existing); }
                }
                else
                {
                    var j = new Job { Src = src, Done = done };
                    if (urgent) queue.AddFirst(j); else queue.AddLast(j);
                }
                if (thread == null)
                {
                    thread = new Thread(Loop) { IsBackground = true, Name = "converter" };
                    thread.SetApartmentState(ApartmentState.STA); // Office COM wants STA
                    thread.Start();
                }
                Monitor.Pulse(queue);
            }
            RaiseStatus();
        }

        static void RaiseStatus()
        {
            var s = Status;
            if (s == null) return;
            int n = PendingCount;
            string b = busyWith;
            s(n == 0 ? "" : (b != null ? L.F("Converting \u201C{0}\u201D\u2026", Path.GetFileName(b)) : L.T("Converting\u2026")) + (n > 1 ? "  (+" + (n - 1) + ")" : ""));
        }

        static void Loop()
        {
            while (true)
            {
                Job j;
                lock (queue)
                {
                    while (queue.Count == 0)
                    {
                        if (quitting) { ReleaseApps(); return; }
                        // idle for a few seconds: close Office so it doesn't sit in memory
                        if (!Monitor.Wait(queue, 4000)) ReleaseApps();
                    }
                    j = queue.First.Value;
                    queue.RemoveFirst();
                    busyWith = j.Src;
                }
                RaiseStatus();
                string err = null, dst = null;
                try
                {
                    dst = CachedPdfPath(j.Src);
                    if (!File.Exists(dst)) ConvertOne(j.Src, dst);
                }
                catch (Exception ex) { err = Clean(ex); }
                lock (queue) busyWith = null;
                RaiseStatus();
                if (j.Done != null) { try { j.Done(err == null ? dst : null, err); } catch { } }
            }
        }

        static string Clean(Exception ex)
        {
            while ((ex is TargetInvocationException || ex is AggregateException) && ex.InnerException != null) ex = ex.InnerException;
            return ex.Message;
        }

        static void ConvertOne(string src, string dst)
        {
            if (!File.Exists(src)) throw new FileNotFoundException(L.T("File not found."), src);
            Directory.CreateDirectory(CacheDir);
            var kind = KindOf(src);
            string tmp = Path.Combine(CacheDir, "_tmp_" + Guid.NewGuid().ToString("N") + ".pdf");
            Exception officeErr = null;
            // 1) the converter that ships inside StudyShelf (no other app needed)
            string bundled = FindBundled();
            Exception bundledErr = null;
            if (bundled != null)
            {
                try { LibreConvert(bundled, src, dst); return; }
                catch (Exception ex) { bundledErr = ex; }
            }
            // 2) Microsoft Office, if installed, as a backup
            bool officeExists = HasProgId(ProgId(kind));
            if (officeExists)
            {
                // try twice: the 2nd time with a fresh Office, a plain copy of the file (simple name, no
                // "downloaded from the internet" mark) and Word's other PDF method
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    string copy = null;
                    try
                    {
                        string input = src;
                        if (attempt == 1) { Thread.Sleep(700); copy = PlainCopy(src); input = copy; }
                        OfficeConvert(kind, input, tmp, attempt == 1);
                        Finish(tmp, dst);
                        return;
                    }
                    catch (Exception ex)
                    {
                        officeErr = ex;
                        ResetApp(kind);
                        TryDelete(tmp);
                    }
                    finally { if (copy != null) TryDelete(copy); }
                }
            }
            // 3) a separately installed LibreOffice
            string so = FindSoffice();
            if (so != null && so != bundled)
            {
                LibreConvert(so, src, dst);
                return;
            }
            if (bundledErr != null) throw new Exception(L.F("The built-in converter couldn\u2019t convert this file: {0}\nIt may be damaged, or saved in a very old format.", Clean(bundledErr)));
            if (officeErr != null) throw new Exception(Friendly(kind, officeErr));
            throw new Exception(L.T("No converter found.\nInstall Microsoft Office or the free LibreOffice (libreoffice.org), then open the file again."));
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool DeleteFileW(string path);

        /// <summary>Copy to a temp file with a plain name; drop the "from the internet" mark that can block Office.</summary>
        static string PlainCopy(string src)
        {
            string p = Path.Combine(Path.GetTempPath(), "StudyShelf_" + Guid.NewGuid().ToString("N").Substring(0, 10) + Path.GetExtension(src));
            File.Copy(src, p, true);
            try { File.SetAttributes(p, FileAttributes.Normal); } catch { }
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) { try { DeleteFileW(p + ":Zone.Identifier"); } catch { } }
            return p;
        }

        static string Friendly(OfficeKind kind, Exception ex)
        {
            while ((ex is TargetInvocationException || ex is AggregateException) && ex.InnerException != null) ex = ex.InnerException;
            string app = kind == OfficeKind.PowerPoint ? "PowerPoint" : kind == OfficeKind.Excel ? "Excel" : "Word";
            uint hr = (uint)ex.HResult;
            if (hr == 0x80010114 || hr == 0x800706BA || hr == 0x80010108 || hr == 0x800706BE || hr == 0x80010001 || hr == 0x8001010A)
                return L.F("{0} stopped responding while converting.\nOpen this file once in {0} (close any sign-in, activation or repair message there), then try again.", app);
            if (ex.Message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
                return L.T("This file is password protected, so it can\u2019t be converted.");
            return L.F("{0} couldn\u2019t convert this file: {1}", app, ex.Message);
        }

        static bool Alive(object app)
        {
            if (app == null) return false;
            try { dynamic a = app; object v = a.Version; return v != null; } catch { return false; }
        }

        static void Finish(string tmp, string dst)
        {
            if (!File.Exists(tmp) || new FileInfo(tmp).Length == 0) throw new Exception(L.T("The converter produced no PDF."));
            TryDelete(dst);
            File.Move(tmp, dst);
        }

        static void TryDelete(string p) { try { if (File.Exists(p)) File.Delete(p); } catch { } }

        static bool HasProgId(string id)
        {
            try { return Type.GetTypeFromProgID(id) != null; } catch { return false; }
        }

        static string ProgId(OfficeKind k)
        {
            return k == OfficeKind.Word ? "Word.Application" : k == OfficeKind.PowerPoint ? "PowerPoint.Application" : "Excel.Application";
        }

        // ---------- Microsoft Office (late-bound COM, no Office SDK needed) ----------

        static void OfficeConvert(OfficeKind kind, string src, string tmp, bool alt)
        {
            // an Office window we kept from earlier may have been closed: start a fresh one
            if (kind == OfficeKind.Word && word != null && !Alive(word)) { Release(word); word = null; }
            if (kind == OfficeKind.PowerPoint && ppt != null && !Alive(ppt)) { Release(ppt); ppt = null; }
            if (kind == OfficeKind.Excel && excel != null && !Alive(excel)) { Release(excel); excel = null; }
            if (kind == OfficeKind.Word)
            {
                if (word == null)
                {
                    dynamic w = Activator.CreateInstance(Type.GetTypeFromProgID("Word.Application"));
                    word = w;
                    w.Visible = false;
                    w.DisplayAlerts = 0;
                    try { w.AutomationSecurity = 3; } catch { } // disable macros
                }
                dynamic app = word;
                dynamic doc = app.Documents.Open(FileName: src, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false,
                    PasswordDocument: "\u0001nopassword", Visible: false, NoEncodingDialog: true);
                try
                {
                    if (alt) doc.SaveAs2(FileName: tmp, FileFormat: 17, AddToRecentFiles: false); // wdFormatPDF
                    else doc.ExportAsFixedFormat(OutputFileName: tmp, ExportFormat: 17, OpenAfterExport: false, OptimizeFor: 0, CreateBookmarks: 1);
                }
                finally { try { doc.Close(SaveChanges: 0); } catch { } Release(doc); }
            }
            else if (kind == OfficeKind.PowerPoint)
            {
                if (ppt == null)
                {
                    dynamic p = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application"));
                    ppt = p;
                    try { p.DisplayAlerts = 1; } catch { } // ppAlertsNone
                    try { p.AutomationSecurity = 3; } catch { }
                }
                dynamic app = ppt;
                dynamic pres = app.Presentations.Open(src, -1 /*ReadOnly*/, 0 /*Untitled*/, 0 /*WithWindow*/);
                try { pres.SaveAs(tmp, 32 /* ppSaveAsPDF */); }
                finally { try { pres.Close(); } catch { } Release(pres); }
            }
            else
            {
                if (excel == null)
                {
                    dynamic x = Activator.CreateInstance(Type.GetTypeFromProgID("Excel.Application"));
                    excel = x;
                    x.Visible = false;
                    x.DisplayAlerts = false;
                    try { x.AutomationSecurity = 3; } catch { }
                }
                dynamic app = excel;
                dynamic wb = app.Workbooks.Open(Filename: src, UpdateLinks: 0, ReadOnly: true, Password: "\u0001nopassword",
                    IgnoreReadOnlyRecommended: true, AddToMru: false);
                try { wb.ExportAsFixedFormat(0, tmp); }
                finally { try { wb.Close(false); } catch { } Release(wb); }
            }
        }

        static void Release(object o)
        {
            try { if (o != null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o); } catch { }
        }

        static void ResetApp(OfficeKind k)
        {
            if (k == OfficeKind.Word) { QuitWord(); }
            else if (k == OfficeKind.PowerPoint) { QuitPpt(); }
            else { QuitExcel(); }
        }

        static void QuitWord()
        {
            if (word == null) return;
            try { dynamic w = word; if ((int)w.Documents.Count == 0) w.Quit(0); } catch { }
            Release(word); word = null;
        }

        static void QuitPpt()
        {
            if (ppt == null) return;
            // PowerPoint is single-instance: only quit if the user has nothing open in it
            try { dynamic p = ppt; if ((int)p.Presentations.Count == 0) p.Quit(); } catch { }
            Release(ppt); ppt = null;
        }

        static void QuitExcel()
        {
            if (excel == null) return;
            try { dynamic x = excel; if ((int)x.Workbooks.Count == 0) x.Quit(); } catch { }
            Release(excel); excel = null;
        }

        static void ReleaseApps()
        {
            if (word == null && ppt == null && excel == null) return;
            QuitWord(); QuitPpt(); QuitExcel();
            GC.Collect(); GC.WaitForPendingFinalizers();
        }

        // ---------- LibreOffice fallback ----------

        /// <summary>The LibreOffice engine bundled next to StudyShelf.exe (installer puts it in "converter").</summary>
        public static string FindBundled()
        {
            try
            {
                string dir = Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath);
                string p = Path.Combine(dir, "converter", "program", "soffice.exe");
                return File.Exists(p) ? p : null;
            }
            catch { return null; }
        }

        public static string FindSoffice()
        {
            if (!Os.Win)
            {
                string f = Os.Which("soffice") ?? Os.Which("libreoffice");
                if (f != null) return f;
                try { return Directory.GetDirectories("/opt", "libreoffice*").Select(o => Path.Combine(o, "program", "soffice")).LastOrDefault(File.Exists); } catch { return null; }
            }
            var bases = new[]
            {
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetEnvironmentVariable("ProgramFiles"),
                Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
            };
            foreach (var b in bases)
            {
                if (string.IsNullOrEmpty(b)) continue;
                foreach (var name in new[] { "LibreOffice", "LibreOffice 7", "LibreOffice 24", "LibreOffice 25" })
                {
                    string p = Path.Combine(b, name, "program", "soffice.exe");
                    if (File.Exists(p)) return p;
                }
            }
            return null;
        }

        public static string ConverterName()
        {
            if (FindBundled() != null) return L.T("the built-in converter");
            if (HasProgId("Word.Application") || HasProgId("PowerPoint.Application"))
                return "Microsoft Office";
            if (FindSoffice() != null) return "LibreOffice";
            return null;
        }

        /// <summary>Stops a stuck soffice.bin that belongs to this converter (never touches other programs).</summary>
        static void KillEngine(string soffice)
        {
            if (!Os.Win)
            {   // only the copy that uses StudyShelf's private profile, never the user's own LibreOffice
                string mark = Os.FileUri(Path.Combine(Path.GetDirectoryName(CacheDir), "lo-profile"));
                foreach (var d in Directory.GetDirectories("/proc"))
                {
                    int pid;
                    if (!int.TryParse(Path.GetFileName(d), out pid) || pid == Process.GetCurrentProcess().Id) continue;
                    try { if (File.ReadAllText(d + "/cmdline").Contains(mark)) Process.GetProcessById(pid).Kill(); } catch { }
                }
                return;
            }
            string dir = Path.GetDirectoryName(soffice);
            foreach (var pr in Process.GetProcessesByName("soffice.bin").Concat(Process.GetProcessesByName("soffice")))
            {
                try
                {
                    string path = pr.MainModule.FileName;
                    if (path.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) pr.Kill();
                }
                catch { }
            }
        }

        static void LibreConvert(string soffice, string src, string dst)
        {
            // without a UTF-8 locale LibreOffice for Linux can't open names with accents or Arabic letters: give it a plain name
            string plain = !Os.Win && src.Any(ch => ch > 126) ? PlainCopy(src) : null;
            try { LibreRun(soffice, plain ?? src, dst); }
            finally { if (plain != null) TryDelete(plain); }
        }

        static void LibreRun(string soffice, string src, string dst)
        {
            string outDir = Path.Combine(Path.GetTempPath(), "StudyShelf_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outDir);
            // a private profile lets this work even while LibreOffice is open
            string profile = Path.Combine(Path.GetDirectoryName(CacheDir), "lo-profile");
            Directory.CreateDirectory(profile);
            string profileUrl = Os.FileUri(profile); // file:///C:/Users/My%20Name/...
            var psi = new ProcessStartInfo(soffice, !Os.Win
                ? Os.Args("-env:UserInstallation=" + profileUrl, "--headless", "--norestore", "--nologo", "--nodefault", "--nolockcheck", "--convert-to", "pdf", "--outdir", outDir, src)
                : "-env:UserInstallation=\"" + profileUrl + "\" --headless --norestore --nologo --nodefault --nolockcheck --convert-to pdf --outdir \"" + outDir + "\" \"" + src + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            try
            {
                using (var p = Process.Start(psi))
                {
                    try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    if (!p.WaitForExit(180000))
                    {
                        try { p.Kill(); } catch { }
                        KillEngine(soffice);
                        throw new Exception(L.T("The conversion took too long."));
                    }
                }
                string produced = Path.Combine(outDir, Path.GetFileNameWithoutExtension(src) + ".pdf");
                if (!File.Exists(produced))
                {
                    produced = Directory.GetFiles(outDir, "*.pdf").FirstOrDefault();
                    if (produced == null) throw new Exception(L.T("LibreOffice could not convert this file."));
                }
                Finish(produced, dst);
            }
            finally { try { Directory.Delete(outDir, true); } catch { } }
        }

        static volatile bool quitting;

        /// <summary>On app exit: drop queued work and let the converter thread close Office.</summary>
        public static void Shutdown()
        {
            Thread t;
            lock (queue) { queue.Clear(); quitting = true; Monitor.Pulse(queue); t = thread; }
            if (t != null) t.Join(6000);
        }
    }
}
