using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace DiskPilot.Core;

public sealed class DirNode
{
    public string Name;
    public DirNode Parent;
    public List<DirNode> Children;
    public long OwnSize, OwnRecent, Size, Recent;
    public int OwnFiles, Files;
    /// <summary>Newest file timestamp (FILETIME, UTC) directly in this folder / anywhere below it.</summary>
    public long OwnNewest, Newest;
    public bool Denied;

    public string FullPath
    {
        get
        {
            if (Parent == null) return Name;
            var parts = new Stack<string>();
            var n = this;
            while (n.Parent != null) { parts.Push(n.Name); n = n.Parent; }
            var sb = new StringBuilder(n.Name);
            if (sb.Length == 0 || sb[sb.Length - 1] != '\\') sb.Append('\\');
            bool first = true;
            foreach (var p in parts)
            {
                if (!first) sb.Append('\\');
                sb.Append(p);
                first = false;
            }
            return sb.ToString();
        }
    }
}

public sealed class FileHit
{
    public string Path;
    public long Size;
    public DateTime Modified;
    public bool Recent;
}

/// <summary>
/// Multi-threaded directory walker built on FindFirstFileEx (basic info + large fetch),
/// which is several times faster than System.IO enumeration. Junctions/symlinks are never followed.
/// </summary>
public sealed class FastScanner
{
    public long FilesSeen, DirsSeen, BytesSeen;
    public volatile bool Cancel;
    public int RecentDays = 30;
    public long BigFileThreshold = 50L * 1024 * 1024;
    /// <summary>When set, only files whose newest timestamp is older than this are counted.</summary>
    public DateTime? OnlyOlderThanUtc;
    public readonly ConcurrentBag<FileHit> BigFiles = new ConcurrentBag<FileHit>();

    readonly ConcurrentStack<DirNode> _stack = new ConcurrentStack<DirNode>();
    int _pending;
    long _recentCutoff, _maxTime;

    public DirNode Scan(string root)
    {
        root = Path.GetFullPath(root);
        var rootNode = new DirNode { Name = root };
        _recentCutoff = DateTime.UtcNow.AddDays(-RecentDays).ToFileTimeUtc();
        _maxTime = OnlyOlderThanUtc.HasValue ? OnlyOlderThanUtc.Value.ToFileTimeUtc() : long.MaxValue;

        _pending = 1;
        _stack.Push(rootNode);

        int workers = Math.Max(4, Math.Min(16, Environment.ProcessorCount));
        var threads = new Thread[workers];
        for (int i = 0; i < workers; i++)
        {
            threads[i] = new Thread(Worker, 4 * 1024 * 1024) { IsBackground = true, Name = "scan-" + i };
            threads[i].Start();
        }
        foreach (var t in threads) t.Join();

        Rollup(rootNode);
        return rootNode;
    }

    void Worker()
    {
        while (true)
        {
            if (_stack.TryPop(out var node))
            {
                try { if (!Cancel) Process(node); }
                catch { node.Denied = true; }
                finally { Interlocked.Decrement(ref _pending); }
            }
            else if (Volatile.Read(ref _pending) == 0) return;
            else Thread.Sleep(1);
        }
    }

    void Process(DirNode node)
    {
        string path = node.FullPath.TrimEnd('\\');
        string pattern = (path.StartsWith(@"\\") ? path : @"\\?\" + path) + @"\*";

        IntPtr h = FindFirstFileExW(pattern, 1 /*FindExInfoBasic*/, out var fd, 0, IntPtr.Zero, 2 /*LARGE_FETCH*/);
        if (h == Invalid)
        {
            int err = Marshal.GetLastWin32Error();
            if (err != 2 && err != 18) node.Denied = true;
            return;
        }

        long files = 0, bytes = 0;
        try
        {
            do
            {
                uint a = fd.dwFileAttributes;
                string name = fd.cFileName;
                if ((a & 0x10) != 0) // directory
                {
                    if (name == "." || name == "..") continue;
                    if ((a & 0x400) != 0) continue; // reparse point: junction / symlink
                    var child = new DirNode { Name = name, Parent = node };
                    (node.Children ??= new List<DirNode>()).Add(child);
                    Interlocked.Increment(ref DirsSeen);
                    Interlocked.Increment(ref _pending);
                    _stack.Push(child);
                }
                else
                {
                    long size = ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                    // cloud placeholders (OneDrive online-only) occupy no local space
                    if ((a & 0x400000) != 0 || (a & 0x1000) != 0) size = 0;

                    long wt = ToLong(fd.ftLastWriteTime), ct = ToLong(fd.ftCreationTime);
                    long newest = Math.Max(wt, ct);
                    if (newest > _maxTime) continue;

                    node.OwnSize += size;
                    node.OwnFiles++;
                    if (newest > node.OwnNewest) node.OwnNewest = newest;
                    bool recent = newest >= _recentCutoff;
                    if (recent) node.OwnRecent += size;
                    files++;
                    bytes += size;

                    if (size >= BigFileThreshold)
                    {
                        DateTime mod;
                        try { mod = DateTime.FromFileTimeUtc(newest).ToLocalTime(); }
                        catch { mod = DateTime.MinValue; }
                        BigFiles.Add(new FileHit { Path = path + "\\" + name, Size = size, Modified = mod, Recent = recent });
                    }
                }
            } while (FindNextFileW(h, out fd));
        }
        finally
        {
            FindClose(h);
            Interlocked.Add(ref FilesSeen, files);
            Interlocked.Add(ref BytesSeen, bytes);
        }
    }

    static long ToLong(FILETIME ft) => ((long)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;

    static void Rollup(DirNode n)
    {
        n.Size = n.OwnSize;
        n.Recent = n.OwnRecent;
        n.Files = n.OwnFiles;
        n.Newest = n.OwnNewest;
        if (n.Children == null) return;
        foreach (var c in n.Children)
        {
            Rollup(c);
            if (c.Newest > n.Newest) n.Newest = c.Newest;
            n.Size += c.Size;
            n.Recent += c.Recent;
            n.Files += c.Files;
        }
    }

    /// <summary>Total size and file count under a folder (or of a single file).</summary>
    public static void Measure(string path, int minAgeDays, out long bytes, out int files)
    {
        bytes = 0; files = 0;
        try
        {
            if (File.Exists(path))
            {
                var fi = new FileInfo(path);
                if (minAgeDays <= 0 || fi.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-minAgeDays)) { bytes = fi.Length; files = 1; }
                return;
            }
            if (!Directory.Exists(path)) return;
            var s = new FastScanner { BigFileThreshold = long.MaxValue };
            if (minAgeDays > 0) s.OnlyOlderThanUtc = DateTime.UtcNow.AddDays(-minAgeDays);
            var root = s.Scan(path);
            bytes = root.Size;
            files = root.Files;
        }
        catch { }
    }

    static readonly IntPtr Invalid = new IntPtr(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WIN32_FIND_DATA
    {
        public uint dwFileAttributes;
        public FILETIME ftCreationTime, ftLastAccessTime, ftLastWriteTime;
        public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr FindFirstFileExW(string lpFileName, int fInfoLevelId, out WIN32_FIND_DATA lpFindFileData, int fSearchOp, IntPtr lpSearchFilter, int dwAdditionalFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATA lpFindFileData);

    [DllImport("kernel32.dll")]
    static extern bool FindClose(IntPtr hFindFile);
}
