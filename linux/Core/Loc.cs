using System.Reflection;
using System.Text;
using Avalonia.Media;
using DiskPilot.Core;

namespace DiskPilot
{
    /// <summary>XAML usage: Text="{l:T 'متن فارسی'}". The Persian source text is the lookup key.</summary>
    public sealed class TExtension
    {
        readonly string _key;
        public TExtension(string key) { _key = key; }
        public string ProvideValue(IServiceProvider _) => L.T(_key);
    }
}

namespace DiskPilot.Core
{
    public sealed class Lang
    {
        public string Code { get; set; }
        public string Name { get; set; }
        public bool Rtl { get; set; }
        /// <summary>Persian source text → translated text. Null for Persian itself.</summary>
        public Dictionary<string, string> Map;
        public override string ToString() => Name;
    }

    /// <summary>
    /// Localization. Persian is the source language. Texts shared with the Windows edition come from its generated
    /// Core/Strings.cs; texts that exist only on Linux are in linux/strings/*.txt (same line order in every file).
    /// More languages can be added as text files in ~/.config/diskpilot/lang.
    /// </summary>
    public static class L
    {
        public static readonly List<Lang> Languages = new();
        public static Lang Current { get; private set; }
        static readonly Dictionary<string, string> English;

        public static string LangDir => Path.Combine(Dirs.AppConfig, "lang");

        static L()
        {
            var fa = Lines("fa");
            English = Merge(Strings.En, fa, "en");
            Languages.Add(new Lang { Code = "fa", Name = "فارسی", Rtl = true });
            Languages.Add(new Lang { Code = "en", Name = "English", Map = English });
            Languages.Add(new Lang { Code = "es", Name = "Español", Map = Merge(Strings.Es, fa, "es") });
            Languages.Add(new Lang { Code = "tr", Name = "Türkçe", Map = Merge(Strings.Tr, fa, "tr") });
            LoadExternal();

            string saved = Settings.Get("Lang");
            Current = Languages.FirstOrDefault(l => l.Code == saved) ?? Languages.First(l => l.Code == DefaultCode());
        }

        public static string[] Lines(string code)
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("strings." + code + ".txt");
            using var r = new StreamReader(s!, Encoding.UTF8);
            return r.ReadToEnd().TrimEnd('\n', '\r').Split('\n').Select(l => Unescape(l.TrimEnd('\r').Replace('\u2423', ' '))).ToArray();
        }

        static Dictionary<string, string> Merge(Dictionary<string, string> shared, string[] fa, string code)
        {
            var map = new Dictionary<string, string>(shared);
            var tr = Lines(code);
            for (int i = 0; i < fa.Length && i < tr.Length; i++) map[fa[i]] = tr[i];
            return map;
        }

        /// <summary>The desktop language when it is built in, English otherwise.</summary>
        static string DefaultCode()
        {
            foreach (var name in new[] { "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG" })
            {
                string v = Environment.GetEnvironmentVariable(name);
                if (string.IsNullOrEmpty(v)) continue;
                string code = v.Split(':')[0].Split('_', '.', '@')[0].ToLowerInvariant();
                return Languages.Any(l => l.Code == code) ? code : "en";
            }
            return "en";
        }

        public static bool Rtl => Current.Rtl;
        public static FlowDirection Flow => Current.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        public static string T(string fa)
        {
            var map = Current.Map;
            if (map == null || fa == null) return fa;
            if (map.TryGetValue(fa, out var s)) return s;
            // an incomplete external language falls back to English, then to the source text
            return English.TryGetValue(fa, out s) ? s : fa;
        }

        public static void Set(Lang lang, bool save = true)
        {
            Current = lang;
            if (save) Settings.Set("Lang", lang.Code);
        }

        // ---------- external language files (same format as the Windows edition) ----------

        static void LoadExternal()
        {
            try
            {
                if (!Directory.Exists(LangDir)) return;
                foreach (var file in Directory.GetFiles(LangDir, "*.txt"))
                {
                    string code = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    if (code == "template" || Languages.Any(l => l.Code == code)) continue;
                    try
                    {
                        var lang = Parse(code, File.ReadAllLines(file, Encoding.UTF8));
                        if (lang.Map.Count > 0) Languages.Add(lang);
                    }
                    catch { /* a broken file must never stop the app from starting */ }
                }
            }
            catch { }
        }

        public static Lang Parse(string code, string[] lines)
        {
            var lang = new Lang { Code = code, Name = code, Map = new() };
            var byEnglish = new Dictionary<string, string>();
            string pending = null;
            foreach (var raw in lines)
            {
                string line = raw.TrimStart('\uFEFF');
                if (line.StartsWith('@'))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string key = line[1..eq].Trim().ToLowerInvariant(), val = line[(eq + 1)..].Trim();
                    if (key == "name" && val.Length > 0) lang.Name = val;
                    else if (key == "rtl") lang.Rtl = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
                else if (line.StartsWith('>')) pending = Unescape(line[1..]).Trim();
                else if (line.StartsWith('<') && pending != null)
                {
                    string tr = Unescape(line[1..]).Trim();
                    if (tr.Length > 0) byEnglish[pending] = tr;
                    pending = null;
                }
            }

            // matched on trimmed English; the original leading/trailing spaces are put back afterwards
            foreach (var pair in English)
            {
                string en = pair.Value, core = en.Trim();
                if (!byEnglish.TryGetValue(core, out var tr)) continue;
                int lead = en.Length - en.TrimStart().Length, trail = en.Length - en.TrimEnd().Length;
                lang.Map[pair.Key] = en[..lead] + tr + en[(en.Length - trail)..];
            }
            return lang;
        }

        static string Unescape(string s) => s.Replace("\\n", "\n");

        /// <summary>Writes template.txt listing every English text, ready to be translated. Returns its path.</summary>
        public static string ExportTemplate()
        {
            Directory.CreateDirectory(LangDir);
            string path = Path.Combine(LangDir, "template.txt");
            var sb = new StringBuilder();
            sb.Append("# DiskPilot language file\n");
            sb.Append("# 1. Copy this file and name it after the language code, for example de.txt or fr.txt\n");
            sb.Append("# 2. Fill in every line that starts with <   (lines starting with > are the English original; do not change them)\n");
            sb.Append("# 3. Keep it in this \"lang\" folder, save as UTF-8, and restart DiskPilot. The language appears in the language list.\n");
            sb.Append("# Keep placeholders such as {0} and line breaks written as \\n.\n\n");
            sb.Append("@name = Language name as it should appear in the list\n@rtl = false\n\n");
            foreach (var en in English.Values.Select(v => v.Trim()).Where(v => v.Length > 0).Distinct())
                sb.Append("> " + en.Replace("\r", "").Replace("\n", "\\n") + "\n< \n\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }
    }
}
