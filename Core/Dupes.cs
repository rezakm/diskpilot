using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace DiskPilot.Core;

public sealed class DupFile : Obs
{
    public string Path;
    public long Size;
    public DateTime Modified;
    public string Name { get; set; }
    public string Folder { get; set; }
    public string DateText { get; set; }

    bool _checked;
    public bool Checked { get => _checked; set => Set(ref _checked, value); }
}

public sealed class DupGroup
{
    public long Size;
    public List<DupFile> Files { get; set; }
    public long Wasted => Size * (Files.Count - 1);
    public string Title { get; set; }
    public string WastedText { get; set; }
}

/// <summary>
/// Finds byte-identical files in three passes: same size → same first/last 64 KB → same full hash.
/// Only the few files that survive the cheap passes are read completely. Hard links to one file are not duplicates.
/// </summary>
public sealed class DupeFinder
{
    public volatile bool Cancel;
    public volatile int Stage;          // 1 = listing files, 2 = quick compare, 3 = full compare
    public long Done, Total;
    FastScanner _scanner;

    public long FilesSeen => _scanner?.FilesSeen ?? 0;

    static readonly string[] SystemMarks =
    {
        @":\Windows\", @"\Program Files", @":\ProgramData\", @"\$Recycle.Bin\", @"\System Volume Information\",
        @"\AppData\", @"\.git\", @"\node_modules\", @"\WindowsApps\",
    };

    // tool folders in the user profile (.vscode, .android, .gradle, .nuget …) hold copies those tools rely on
    static readonly System.Text.RegularExpressions.Regex ToolFolder =
        new System.Text.RegularExpressions.Regex(@"\\Users\\[^\\]+\\\.[^\\]+\\", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    static bool IsSystemPath(string p) =>
        SystemMarks.Any(m => p.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) || ToolFolder.IsMatch(p);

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
            .Where(f => f.Size >= minSize && (!skipSystem || !IsSystemPath(f.Path)))
            .GroupBy(f => f.Size).Where(g => g.Count() > 1).Select(g => g.ToList()).ToList();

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
        Total = candidates.Sum(l => l.Sum(f => f.Size));
        var result = new ConcurrentBag<DupGroup>();
        Parallel.ForEach(candidates, po, list =>
        {
            if (Cancel) return;
            foreach (var sub in list.GroupBy(FullHash).Where(s => s.Key != null && s.Count() > 1))
            {
                // several paths can be hard links to one physical file: deleting one would free nothing
                var distinct = sub.GroupBy(f => FileId(f.Path)).Select(x => x.First()).OrderBy(f => f.Modified).ToList();
                if (distinct.Count < 2) continue;
                result.Add(new DupGroup
                {
                    Size = distinct[0].Size,
                    Files = distinct.Select(f => new DupFile
                    {
                        Path = f.Path, Size = f.Size, Modified = f.Modified,
                        Name = Path.GetFileName(f.Path), Folder = Path.GetDirectoryName(f.Path),
                        DateText = f.Modified == DateTime.MinValue ? "" : f.Modified.ToString("yyyy-MM-dd"),
                    }).ToList(),
                });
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
            using var fs = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
            var buf = new byte[Chunk * 2];
            int n = ReadFull(fs, buf, 0, Chunk);
            if (fs.Length > Chunk * 2)
            {
                fs.Seek(-Chunk, SeekOrigin.End);
                n += ReadFull(fs, buf, n, Chunk);
            }
            else n += ReadFull(fs, buf, n, Chunk);
            using var md5 = MD5.Create();
            return Convert.ToBase64String(md5.ComputeHash(buf, 0, n));
        }
        catch { return null; }
    }

    static int ReadFull(Stream s, byte[] buf, int offset, int count)
    {
        int total = 0, r;
        while (total < count && (r = s.Read(buf, offset + total, count - total)) > 0) total += r;
        return total;
    }

    string FullHash(FileHit f)
    {
        try
        {
            using var fs = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
            using var md5 = MD5.Create();
            var buf = new byte[1 << 20];
            int r;
            while ((r = fs.Read(buf, 0, buf.Length)) > 0)
            {
                if (Cancel) return null;
                md5.TransformBlock(buf, 0, r, null, 0);
                Interlocked.Add(ref Done, r);
            }
            md5.TransformFinalBlock(buf, 0, 0);
            return Convert.ToBase64String(md5.Hash);
        }
        catch { return null; }
    }

    static string FileId(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (GetFileInformationByHandle(fs.SafeFileHandle, out var info))
                return info.VolumeSerial + ":" + info.IndexHigh + ":" + info.IndexLow;
        }
        catch { }
        return path;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BY_HANDLE_FILE_INFORMATION
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, out BY_HANDLE_FILE_INFORMATION info);
}
