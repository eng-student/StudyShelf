using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace StudyShelf
{
    /// <summary>Tiny key/value settings file (tab separated). Portable if "portable.txt" sits next to the exe.</summary>
    class Settings
    {
        readonly Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly string Dir;
        readonly string file;

        public Settings()
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            if (File.Exists(Path.Combine(exeDir, "portable.txt"))) Dir = Path.Combine(exeDir, "data");
            else Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyShelf");
            Directory.CreateDirectory(Dir);
            file = Path.Combine(Dir, "settings.txt");
            try
            {
                if (File.Exists(file))
                    foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
                    {
                        int i = line.IndexOf('\t');
                        if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1);
                    }
            }
            catch { }
        }

        public string this[string key]
        {
            get { string v; return d.TryGetValue(key, out v) ? v : null; }
            set { if (value == null) d.Remove(key); else d[key] = value.Replace("\r", "").Replace("\n", " ").Replace("\t", " "); }
        }

        public int GetInt(string key, int def)
        {
            int v; return int.TryParse(this[key], out v) ? v : def;
        }

        public IEnumerable<string> Keys { get { return new List<string>(d.Keys); } }

        public long GetLong(string key) { long v; long.TryParse(this[key], out v); return v; }

        public bool GetBool(string key, bool def)
        {
            var v = this[key]; return v == null ? def : v == "1";
        }

        public void SetBool(string key, bool v) { this[key] = v ? "1" : "0"; }

        public List<string> GetList(string prefix)
        {
            var l = new List<string>();
            for (int i = 0; ; i++) { var v = this[prefix + i]; if (v == null) break; l.Add(v); }
            return l;
        }

        public void SetList(string prefix, List<string> items)
        {
            for (int i = 0; this[prefix + i] != null; i++) d.Remove(prefix + i);
            for (int i = 0; i < items.Count; i++) this[prefix + i] = items[i];
        }

        /// <summary>Remembers the page you were on in each file (keeps the 400 most recent).</summary>
        public void SetPage(string path, int page)
        {
            if (string.IsNullOrEmpty(path)) return;
            this["page." + path] = page.ToString();
            this["seen." + path] = DateTime.UtcNow.Ticks.ToString();
        }

        public int GetPage(string path) { return GetInt("page." + path, 0); }

        public void Save()
        {
            try
            {
                var seen = new List<KeyValuePair<string, long>>();
                foreach (var kv in d)
                    if (kv.Key.StartsWith("seen.", StringComparison.Ordinal))
                    {
                        long t; long.TryParse(kv.Value, out t);
                        seen.Add(new KeyValuePair<string, long>(kv.Key.Substring(5), t));
                    }
                if (seen.Count > 400)
                {
                    seen.Sort((a, b) => b.Value.CompareTo(a.Value));
                    for (int i = 400; i < seen.Count; i++) { d.Remove("seen." + seen[i].Key); d.Remove("page." + seen[i].Key); }
                }
                var sb = new StringBuilder();
                foreach (var kv in d) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            catch { }
        }
    }

    /// <summary>Sorts "Chapter 2" before "Chapter 10".</summary>
    class NaturalComparer : IComparer<string>
    {
        public static readonly NaturalComparer Instance = new NaturalComparer();
        public int Compare(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    int c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    int c = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }
    }
}
