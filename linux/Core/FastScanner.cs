using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace DiskPilot.Core;

public sealed class DirNode
{
    public string Name;
    public DirNode Parent;
    public List<DirNode> Children;
    public long OwnSize, OwnRecent, Size, Recent;
    public int OwnFiles, Files;
    /// <summary>Newest file time (Unix seconds) directly in this folder / anywhere below it.</summary>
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
            return n.Name.TrimEnd('/') + "/" + string.Join('/', parts);
        }
    }
}

public sealed class FileHit
{
    public string Path;
    /// <summary>Space used on disk.</summary>
    public long Size;
    /// <summary>Length of the content; differs from <see cref="Size"/> for sparse and compressed files.</summary>
    public long Length;
    public DateTime Modified;
    public bool Recent;
}

/// <summary>
/// Multi-threaded directory walker on top of readdir + statx. Symbolic links are never followed, other file
/// systems mounted below the start folder are skipped, and a file with several hard links is counted once.
/// </summary>
public sealed unsafe class FastScanner
{
    public long FilesSeen, DirsSeen, BytesSeen;
    public volatile bool Cancel;
    public int RecentDays = 30;
    public long BigFileThreshold = 50L * 1024 * 1024;
    /// <summary>When set, only files whose newest timestamp is older than this are counted.</summary>
    public DateTime? OnlyOlderThanUtc;
    /// <summary>When set, only files that belong to the current user are counted.</summary>
    public bool OwnFilesOnly;
    public readonly ConcurrentBag<FileHit> BigFiles = new();

    readonly ConcurrentStack<DirNode> _stack = new();
    readonly ConcurrentDictionary<(ulong, ulong), byte> _linked = new();
    HashSet<string> _mounts;
    int _pending;
    long _recentCutoff, _maxTime;

    public DirNode Scan(string root)
    {
        root = Path.GetFullPath(root);
        if (root.Length > 1) root = root.TrimEnd('/');
        var rootNode = new DirNode { Name = root };
        _recentCutoff = new DateTimeOffset(DateTime.UtcNow.AddDays(-RecentDays)).ToUnixTimeSeconds();
        _maxTime = OnlyOlderThanUtc.HasValue ? new DateTimeOffset(OnlyOlderThanUtc.Value).ToUnixTimeSeconds() : long.MaxValue;
        _mounts = Mounts.Points();

        _pending = 1;
        _stack.Push(rootNode);

        var threads = new Thread[Math.Clamp(Environment.ProcessorCount, 2, 16)];
        for (int i = 0; i < threads.Length; i++)
        {
            threads[i] = new Thread(Worker, 1024 * 1024) { IsBackground = true, Name = "scan-" + i };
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
        string path = node.FullPath;
        if (node.Parent != null && _mounts.Contains(path)) return; // another file system

        IntPtr dir;
        fixed (byte* p = Native.Utf8(path)) dir = Native.opendir(p);
        if (dir == IntPtr.Zero)
        {
            node.Denied = Marshal.GetLastPInvokeError() is 13 or 1; // EACCES, EPERM
            return;
        }

        long files = 0, bytes = 0;
        try
        {
            int fd = Native.dirfd(dir);
            byte* e;
            while ((e = Native.readdir(dir)) != null && !Cancel)
            {
                // struct dirent: d_ino (8), d_off (8), d_reclen (2), d_type (1), d_name
                byte type = e[18];
                byte* name = e + 19;
                if (name[0] == '.' && (name[1] == 0 || (name[1] == '.' && name[2] == 0))) continue;

                Native.Statx st = default;
                if (type == 0) // some file systems do not report the type
                {
                    if (!Native.Stat(fd, name, out st)) continue;
                    type = st.IsDir ? (byte)4 : st.IsFile ? (byte)8 : (byte)1;
                }

                if (type == 4) // directory
                {
                    var child = new DirNode { Name = Text(name), Parent = node };
                    (node.Children ??= new List<DirNode>()).Add(child);
                    Interlocked.Increment(ref DirsSeen);
                    Interlocked.Increment(ref _pending);
                    _stack.Push(child);
                    continue;
                }
                if (type != 8) continue; // links, sockets, pipes and devices use no space of their own
                if (st.Mask == 0 && !Native.Stat(fd, name, out st)) continue;

                long newest = st.Newest;
                if (newest > _maxTime || (OwnFilesOnly && st.Uid != Native.Uid)) continue;
                if (st.Nlink > 1 && !_linked.TryAdd((st.Device, st.Ino), 0)) continue;

                long size = st.DiskSize;
                node.OwnSize += size;
                node.OwnFiles++;
                if (newest > node.OwnNewest) node.OwnNewest = newest;
                bool recent = newest >= _recentCutoff;
                if (recent) node.OwnRecent += size;
                files++;
                bytes += size;

                if (Math.Max(size, (long)st.Size) >= BigFileThreshold)
                    BigFiles.Add(new FileHit
                    {
                        Path = Path.Combine(path, Text(name)), Size = size, Length = (long)st.Size, Recent = recent,
                        Modified = DateTimeOffset.FromUnixTimeSeconds(newest).LocalDateTime,
                    });
            }
        }
        finally
        {
            Native.closedir(dir);
            Interlocked.Add(ref FilesSeen, files);
            Interlocked.Add(ref BytesSeen, bytes);
        }
    }

    static string Text(byte* name) => Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(name));

    static void Rollup(DirNode root)
    {
        // iterative, so extremely deep folder trees cannot overflow the stack
        var order = new List<DirNode> { root };
        for (int i = 0; i < order.Count; i++)
            if (order[i].Children != null) order.AddRange(order[i].Children);

        for (int i = order.Count - 1; i >= 0; i--)
        {
            var n = order[i];
            n.Size += n.OwnSize;
            n.Recent += n.OwnRecent;
            n.Files += n.OwnFiles;
            n.Newest = Math.Max(n.Newest, n.OwnNewest);
            if (n.Parent == null) continue;
            n.Parent.Size += n.Size;
            n.Parent.Recent += n.Recent;
            n.Parent.Files += n.Files;
            n.Parent.Newest = Math.Max(n.Parent.Newest, n.Newest);
        }
    }

    /// <summary>Total size and file count under a folder (or of a single file).</summary>
    public static void Measure(string path, int minAgeDays, bool ownOnly, out long bytes, out int files)
    {
        bytes = 0; files = 0;
        try
        {
            if (!Native.Stat(path, out var st)) return;
            if (st.IsFile)
            {
                if (minAgeDays > 0 && st.Newest > new DateTimeOffset(DateTime.UtcNow.AddDays(-minAgeDays)).ToUnixTimeSeconds()) return;
                if (ownOnly && st.Uid != Native.Uid) return;
                bytes = st.DiskSize; files = 1;
                return;
            }
            if (!st.IsDir) return;
            var s = new FastScanner { BigFileThreshold = long.MaxValue, OwnFilesOnly = ownOnly };
            if (minAgeDays > 0) s.OnlyOlderThanUtc = DateTime.UtcNow.AddDays(-minAgeDays);
            var root = s.Scan(path);
            bytes = root.Size;
            files = root.Files;
        }
        catch { }
    }

    public static void Measure(string path, out long bytes, out int files) => Measure(path, 0, false, out bytes, out files);
}
