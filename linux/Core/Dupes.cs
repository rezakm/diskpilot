using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace DiskPilot.Core;

public sealed class DupFile : Obs
{
    public string Path;
    public long Size;
    public long ModifiedSeconds, Arrived;
    public string Name { get; set; }
    public string Folder { get; set; }
    public string DateText { get; set; }

    bool _checked;
    public bool Checked { get => _checked; set => Set(ref _checked, value); }

    /// <summary>False when the file changed after it was compared, so it may no longer be a copy.</summary>
    public bool Unchanged() => Native.Stat(Path, out var st) && st.IsFile && (long)st.Size == Size && st.ModifiedSeconds == ModifiedSeconds;
}

public sealed class DupGroup : Obs
{
    public long Size;
    List<DupFile> _files;
    public List<DupFile> Files { get => _files; set => Set(ref _files, value); }
    public string Title { get; set; }
    public string WastedText { get; set; }
    public long Wasted => Size * (Files.Count - 1);
}

/// <summary>
/// Finds files with identical content: same length, then same hash of the first and last 64 KB, then same full hash.
/// The scanner already counts hard links to one file only once, so they are never reported as copies.
/// </summary>
public sealed class DupeFinder
{
    public volatile bool Cancel;
    public volatile int Stage;          // 1 = listing files, 2 = quick compare, 3 = full compare
    public long Done, Total;
    FastScanner _scanner;

    public long FilesSeen => _scanner?.FilesSeen ?? 0;

    static bool IsSystemPath(string p) => SystemPaths.Contains(p) || p.Contains("/.git/") || p.Contains("/node_modules/") || p.Contains("/.Trash-");

    public void Stop()
    {
        Cancel = true;
        if (_scanner != null) _scanner.Cancel = true;
    }

    public List<DupGroup> Find(string root, long minSize, bool skipSystem)
    {
        Stage = 1;
        _scanner = new FastScanner { BigFileThreshold = minSize };
        _scanner.Scan(root);
        if (Cancel) return null;

        var bySize = _scanner.BigFiles
            .Where(f => f.Length >= minSize && (!skipSystem || !IsSystemPath(f.Path)))
            .GroupBy(f => f.Length).Where(g => g.Count() > 1).Select(g => g.ToList()).ToList();

        var po = new ParallelOptions { MaxDegreeOfParallelism = 4 };

        Stage = 2;
        Done = 0;
        Total = bySize.Sum(g => (long)g.Count);
        var candidates = new ConcurrentBag<List<FileHit>>();
        Parallel.ForEach(bySize, po, g =>
        {
            if (Cancel) return;
            foreach (var sub in g.GroupBy(QuickHash).Where(s => s.Key != null && s.Count() > 1)) candidates.Add(sub.ToList());
            Interlocked.Add(ref Done, g.Count);
        });
        if (Cancel) return null;

        Stage = 3;
        Done = 0;
        Total = candidates.Sum(l => l.Sum(f => f.Length));
        var result = new ConcurrentBag<DupGroup>();
        Parallel.ForEach(candidates, po, list =>
        {
            if (Cancel) return;
            foreach (var sub in list.GroupBy(FullHash).Where(s => s.Key != null && s.Count() > 1))
            {
                var files = new List<DupFile>();
                foreach (var f in sub)
                {
                    if (!Native.Stat(f.Path, out var st)) continue;
                    files.Add(new DupFile
                    {
                        Path = f.Path, Size = f.Length, ModifiedSeconds = st.ModifiedSeconds,
                        Name = Path.GetFileName(f.Path), Folder = Path.GetDirectoryName(f.Path), DateText = DateTimeOffset.FromUnixTimeSeconds(st.ModifiedSeconds).LocalDateTime.ToString("yyyy-MM-dd"), Arrived = st.Newest,
                    });
                }
                // oldest first; copies that kept the date are told apart by when they appeared on this drive
                files = files.OrderBy(f => f.ModifiedSeconds).ThenBy(f => f.Arrived).ThenBy(f => f.Path, StringComparer.Ordinal).ToList();
                if (files.Count > 1) result.Add(new DupGroup { Size = files[0].Size, Files = files });
            }
        });
        if (Cancel) return null;
        return result.OrderByDescending(g => g.Wasted).Take(1000).ToList();
    }

    const int Chunk = 64 * 1024;

    static string QuickHash(FileHit f)
    {
        try
        {
            using var fs = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096);
            var buf = new byte[Chunk * 2];
            int n = fs.ReadAtLeast(buf.AsSpan(0, Chunk), Chunk, false);
            if (fs.Length > Chunk * 2) fs.Seek(-Chunk, SeekOrigin.End);
            n += fs.ReadAtLeast(buf.AsSpan(n, Chunk), Chunk, false);
            return Convert.ToHexString(SHA256.HashData(buf.AsSpan(0, n)));
        }
        catch { return null; }
    }

    string FullHash(FileHit f)
    {
        try
        {
            using var fs = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buf = new byte[1 << 20];
            int r;
            while ((r = fs.Read(buf, 0, buf.Length)) > 0)
            {
                if (Cancel) return null;
                sha.AppendData(buf, 0, r);
                Interlocked.Add(ref Done, r);
            }
            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch { return null; }
    }
}
