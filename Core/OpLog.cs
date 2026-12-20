using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace DiskPilot.Core;

public sealed class OpEntry
{
    public string Time { get; set; }
    public string Kind;
    public string KindText { get; set; }
    public string Detail { get; set; }
    public string SizeText { get; set; }
}

/// <summary>Small user preferences kept in HKCU\Software\DiskPilot.</summary>
public static class Settings
{
    const string RegKey = @"Software\DiskPilot";

    /// <summary>When on, cleanup moves files to the Recycle Bin instead of deleting them for good.</summary>
    public static bool RecycleDeletes
    {
        get
        {
            try { using var k = Registry.CurrentUser.OpenSubKey(RegKey); return k?.GetValue("Recycle") is int v && v == 1; }
            catch { return false; }
        }
        set
        {
            try { using var k = Registry.CurrentUser.CreateSubKey(RegKey); k.SetValue("Recycle", value ? 1 : 0); } catch { }
        }
    }
}

/// <summary>A plain-text record of everything the app deleted, moved or ran, so nothing happens without a trace.</summary>
public static class OpLog
{
    public static string LogFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskPilot", "operations.log");
    static readonly object Gate = new object();

    public static void Add(string kind, string detail, long bytes)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + kind + "\t" + bytes + "\t" + (detail ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace("\r", "");
                File.AppendAllText(LogFile, line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch { /* logging must never break the operation itself */ }
    }

    /// <summary>The newest entries first.</summary>
    public static List<OpEntry> Read(int max)
    {
        var list = new List<OpEntry>();
        try
        {
            if (!File.Exists(LogFile)) return list;
            foreach (var line in File.ReadAllLines(LogFile, Encoding.UTF8).Reverse().Take(max))
            {
                var p = line.Split('\t');
                if (p.Length < 4) continue;
                long.TryParse(p[2], out long bytes);
                list.Add(new OpEntry { Time = p[0], Kind = p[1], Detail = p[3], SizeText = bytes > 0 ? Util.Size(bytes) : "" });
            }
        }
        catch { }
        return list;
    }

    public static void Clear()
    {
        try { lock (Gate) File.Delete(LogFile); } catch { }
    }
}

public static class Shell
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string pTo;
        public ushort fFlags;
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperationW(ref SHFILEOPSTRUCT op);

    /// <summary>Sends files and folders to the Recycle Bin without any dialog. Items in use are skipped.</summary>
    public static void Recycle(IList<string> paths)
    {
        const int batch = 300;
        for (int i = 0; i < paths.Count; i += batch)
        {
            // the API takes one string of null-separated paths ending with a double null
            var sb = new StringBuilder();
            foreach (var p in paths.Skip(i).Take(batch)) sb.Append(p).Append('\0');
            sb.Append('\0');
            var op = new SHFILEOPSTRUCT
            {
                wFunc = 3, // FO_DELETE
                pFrom = sb.ToString(),
                fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400, // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI
            };
            try { SHFileOperationW(ref op); } catch { }
        }
    }
}
