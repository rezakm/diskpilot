using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using Microsoft.Win32;

namespace DiskPilot
{
    /// <summary>XAML usage: Text="{l:T 'متن فارسی'}". The Persian source text is the lookup key.</summary>
    public sealed class TExtension : MarkupExtension
    {
        readonly string _key;
        public TExtension(string key) { _key = key; }
        public override object ProvideValue(IServiceProvider serviceProvider) => Core.L.T(_key);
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
    /// Localization. Persian is the source language, English is built in, and any number of extra
    /// languages can be dropped into a "lang" folder next to the exe as plain text files.
    /// </summary>
    public static class L
    {
        public static readonly List<Lang> Languages = new List<Lang>();
        public static Lang Current { get; private set; }

        const string RegKey = @"Software\DiskPilot";

        public static string LangDir =>
            Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".", "lang");

        static L()
        {
            Languages.Add(new Lang { Code = "fa", Name = "فارسی", Rtl = true });
            Languages.Add(new Lang { Code = "en", Name = "English", Map = Strings.En });
            Languages.Add(new Lang { Code = "es", Name = "Español", Map = Strings.Es });
            Languages.Add(new Lang { Code = "tr", Name = "Türkçe", Map = Strings.Tr });
            LoadExternal();

            string saved = null;
            try { using var k = Registry.CurrentUser.OpenSubKey(RegKey); saved = k?.GetValue("Lang") as string; } catch { }
            Current = Languages.FirstOrDefault(l => l.Code == saved) ?? Languages.First(l => l.Code == DefaultCode());
        }

        /// <summary>Persian when the user has a Persian keyboard or UI, English otherwise.</summary>
        static string DefaultCode()
        {
            try
            {
                if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fa") return "fa";
                foreach (System.Windows.Forms.InputLanguage il in System.Windows.Forms.InputLanguage.InstalledInputLanguages)
                    if (il.Culture.TwoLetterISOLanguageName == "fa") return "fa";
            }
            catch { }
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
            return Strings.En.TryGetValue(fa, out s) ? s : fa;
        }

        public static void Set(Lang lang)
        {
            Current = lang;
            try { using var k = Registry.CurrentUser.CreateSubKey(RegKey); k.SetValue("Lang", lang.Code); } catch { }
        }

        // ---------- external language files ----------
        //
        //   @name = Deutsch
        //   @rtl = false
        //   > English text
        //   < translated text
        //
        // Line breaks inside a text are written as \n. Missing entries fall back to English.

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

        static Lang Parse(string code, string[] lines)
        {
            var lang = new Lang { Code = code, Name = code, Map = new Dictionary<string, string>() };
            var byEnglish = new Dictionary<string, string>();
            string pending = null;
            foreach (var raw in lines)
            {
                string line = raw.TrimStart('﻿');
                if (line.StartsWith("@"))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string key = line.Substring(1, eq - 1).Trim().ToLowerInvariant(), val = line.Substring(eq + 1).Trim();
                    if (key == "name" && val.Length > 0) lang.Name = val;
                    else if (key == "rtl") lang.Rtl = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
                else if (line.StartsWith(">")) pending = Unescape(line.Substring(1)).Trim();
                else if (line.StartsWith("<") && pending != null)
                {
                    string tr = Unescape(line.Substring(1)).Trim();
                    if (tr.Length > 0) byEnglish[pending] = tr;
                    pending = null;
                }
            }

            // Entries are matched on trimmed English; the original leading/trailing spaces are put back,
            // so a text editor that strips trailing whitespace cannot break fragments like " files".
            foreach (var pair in Strings.En)
            {
                string en = pair.Value, core = en.Trim();
                if (!byEnglish.TryGetValue(core, out var tr)) continue;
                int lead = en.Length - en.TrimStart().Length, trail = en.Length - en.TrimEnd().Length;
                lang.Map[pair.Key] = en.Substring(0, lead) + tr + en.Substring(en.Length - trail);
            }
            return lang;
        }

        static string Unescape(string s) => s.Replace("\\n", "\n");
        static string Escape(string s) => s.Replace("\r", "").Replace("\n", "\\n");

        /// <summary>Writes lang\template.txt listing every English text, ready to be translated. Returns its path.</summary>
        public static string ExportTemplate()
        {
            Directory.CreateDirectory(LangDir);
            string path = Path.Combine(LangDir, "template.txt");
            var sb = new StringBuilder();
            sb.AppendLine("# DiskPilot language file");
            sb.AppendLine("# 1. Copy this file and name it after the language code, for example de.txt or tr.txt");
            sb.AppendLine("# 2. Fill in every line that starts with <   (lines starting with > are the English original; do not change them)");
            sb.AppendLine("# 3. Keep it in this \"lang\" folder, save as UTF-8, and restart DiskPilot. The language appears in the language list.");
            sb.AppendLine("# Keep placeholders such as {0} and line breaks written as \\n.");
            sb.AppendLine();
            sb.AppendLine("@name = Language name as it should appear in the list");
            sb.AppendLine("@rtl = false");
            sb.AppendLine();
            foreach (var en in Strings.En.Values.Select(v => v.Trim()).Where(v => v.Length > 0).Distinct())
            {
                sb.AppendLine("> " + Escape(en));
                sb.AppendLine("< ");
                sb.AppendLine();
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return path;
        }
    }
}
