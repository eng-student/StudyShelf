using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>App language. Texts live in lang.txt (built into the exe); English is the key and the fallback.</summary>
    static class L
    {
        public static readonly string[] Codes = { "en", "ar", "fr", "es", "de", "tr" };
        public static readonly string[] Names = { "English", "\u0627\u0644\u0639\u0631\u0628\u064A\u0629", "Fran\u00E7ais", "Espa\u00F1ol", "Deutsch", "T\u00FCrk\u00E7e" };
        public static string Code = "en";
        public static bool Rtl;
        public static CultureInfo Culture = CultureInfo.GetCultureInfo("en");
        static Dictionary<string, string> d = new Dictionary<string, string>();

        /// <summary>saved = the user's choice; otherwise the installer's language, otherwise the Windows display language.</summary>
        public static void Init(string saved)
        {
            string c = saved;
            if (Array.IndexOf(Codes, c) < 0)
            {
                c = null;
                try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\StudyShelf")) c = k == null ? null : k.GetValue("Language") as string; } catch { }
            }
            if (Array.IndexOf(Codes, c) < 0) c = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            int col = Array.IndexOf(Codes, c);
            if (col < 0) { col = 0; c = "en"; }
            Code = c; Rtl = c == "ar";
            try { Culture = CultureInfo.GetCultureInfo(c == "ar" ? "ar-DZ" : c); } catch { }
            var nd = new Dictionary<string, string>();
            if (col > 0)
            {
                using (var s = typeof(L).Assembly.GetManifestResourceStream("lang.txt"))
                    if (s != null)
                        using (var r = new StreamReader(s, Encoding.UTF8))
                        {
                            string line;
                            while ((line = r.ReadLine()) != null)
                            {
                                if (line.Length == 0 || line[0] == '#') continue;
                                var p = line.Split('\u00A6');
                                if (p.Length > col) nd[p[0].Replace("\\n", "\n")] = p[col].Replace("\\n", "\n");
                            }
                        }
            }
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                using (var s = typeof(L).Assembly.GetManifestResourceStream("lang-linux.txt"))
                    if (s != null)
                        using (var r = new StreamReader(s, Encoding.UTF8))
                        {
                            string line;
                            while ((line = r.ReadLine()) != null)
                            {
                                var p = line.Split('\u00A6');
                                if (line.StartsWith("#") || p.Length <= col + 1 || p[col + 1].Length == 0) continue;
                                nd[p[0].Replace("\\n", "\n")] = p[col + 1].Replace("\\n", "\n");
                            }
                        }
            d = nd;
        }

        public static string T(string en) { string v; return en != null && d.TryGetValue(en, out v) ? v : en; }
        public static string F(string en, params object[] a) { return string.Format(T(en), a); }

        /// <summary>"3 files" with the right plural for each language. what: file | subject | page.</summary>
        public static string N(string what, int n)
        {
            int w = what == "file" ? 0 : what == "subject" ? 1 : 2;
            if (Code == "ar")
            {
                // one, two, 3-10, 11-99, other
                string[][] f =
                {
                    new[] { "ملف واحد", "ملفان", "{0} ملفات", "{0} ملفا", "{0} ملف" },
                    new[] { "مادة واحدة", "مادتان", "{0} مواد", "{0} مادة", "{0} مادة" },
                    new[] { "صفحة واحدة", "صفحتان", "{0} صفحات", "{0} صفحة", "{0} صفحة" },
                };
                int h = n % 100;
                int i = n == 1 ? 0 : n == 2 ? 1 : h >= 3 && h <= 10 ? 2 : h >= 11 ? 3 : 4;
                return string.Format(f[w][i], n);
            }
            string[] one, many;
            switch (Code)
            {
                case "fr": one = new[] { "fichier", "matière", "page" }; many = new[] { "fichiers", "matières", "pages" }; break;
                case "es": one = new[] { "archivo", "asignatura", "página" }; many = new[] { "archivos", "asignaturas", "páginas" }; break;
                case "de": one = new[] { "Datei", "Fach", "Seite" }; many = new[] { "Dateien", "Fächer", "Seiten" }; break;
                case "tr": one = new[] { "dosya", "ders", "sayfa" }; many = one; break;
                default: one = new[] { "file", "subject", "page" }; many = new[] { "files", "subjects", "pages" }; break;
            }
            return n + " " + (n == 1 || (Code == "fr" && n == 0) ? one : many)[w];
        }

        static bool IsRtlChar(char c) { return (c >= 0x0590 && c <= 0x08FF) || (c >= 0xFB1D && c <= 0xFDFF) || (c >= 0xFE70 && c <= 0xFEFC); }

        /// <summary>Reading direction of a text, from its first letter (so C:\ paths and Latin names stay readable in Arabic).</summary>
        public static bool ReadsRtl(string s)
        {
            if (s != null) foreach (char c in s) { if (IsRtlChar(c)) return true; if (char.IsLetter(c)) return false; }
            return false;
        }

        public static RightToLeft Dir { get { return Rtl ? RightToLeft.Yes : RightToLeft.No; } }
    }
}
