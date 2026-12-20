using System.Text;

namespace DiskPilot.Core;

/// <summary>Permanent deletion. Never follows symbolic links and never crosses into another mounted file system.</summary>
public static class Remover
{
    /// <summary>Deletes a file, link or whole folder. Returns the bytes freed.</summary>
    public static long Delete(string path, out int failed)
    {
        failed = 0;
        long freed = 0;
        Entry(path, long.MaxValue, false, true, Mounts.Points(), ref freed, ref failed);
        return freed;
    }

    /// <summary>Empties a folder but keeps the folder itself; optionally only files older than a moment and owned by this user.</summary>
    public static long Empty(string dir, long newestAllowed, bool ownOnly, out int failed)
    {
        failed = 0;
        long freed = 0;
        Entry(dir, newestAllowed, ownOnly, false, Mounts.Points(), ref freed, ref failed);
        return freed;
    }

    static void Entry(string path, long newestAllowed, bool ownOnly, bool removeSelf, HashSet<string> mounts, ref long freed, ref int failed)
    {
        if (!Native.Stat(path, out var st)) return;
        bool filtered = newestAllowed != long.MaxValue || ownOnly;

        if (!st.IsDir)
        {
            // with an age or owner filter only plain files qualify: a socket or pipe in /tmp belongs to a running program
            if (filtered && (!st.IsFile || st.Newest > newestAllowed || (ownOnly && st.Uid != Native.Uid))) return;
            try
            {
                File.Delete(path);
                if (st.IsFile && st.Nlink <= 1) freed += st.DiskSize;
            }
            catch { failed++; }
            return;
        }

        if (mounts.Contains(path)) return;
        string[] entries;
        try { entries = Directory.GetFileSystemEntries(path); }
        catch { failed++; return; }

        // tools such as Go mark cached folders read-only, which would block deleting what is inside
        if (entries.Length > 0 && !filtered && st.Uid == Native.Uid && (st.Mode & 0x80) == 0)
            try { File.SetUnixFileMode(path, (UnixFileMode)(st.Mode & 0xFFF) | UnixFileMode.UserWrite); } catch { }

        foreach (var e in entries) Entry(e, newestAllowed, ownOnly, true, mounts, ref freed, ref failed);

        if (!removeSelf || (ownOnly && st.Uid != Native.Uid)) return;
        // a filtered pass must not remove folders that were empty or fresh before: a program may be about to use them
        if (filtered && st.ModifiedSeconds > newestAllowed) return;
        try { Directory.Delete(path, false); }
        catch { if (!filtered) failed++; }
    }
}

/// <summary>The desktop's trash, following the freedesktop.org Trash specification, so files can be restored from the file manager.</summary>
public static class Trash
{
    static string HomeTrash => Path.Combine(Dirs.Data, "Trash");

    /// <summary>Trash folders of this user on every drive.</summary>
    public static List<string> Folders()
    {
        var list = new List<string> { HomeTrash };
        foreach (var v in Mounts.Volumes().Where(v => !v.Network))
        {
            list.Add(Path.Combine(v.Root, ".Trash-" + Native.Uid));
            list.Add(Path.Combine(v.Root, ".Trash", Native.Uid.ToString()));
        }
        return list.Distinct().Where(d => Directory.Exists(d) && !Util.IsLink(d)).ToList();
    }

    /// <summary>Moves a file or folder to the trash of its own drive; nothing is copied between drives. Throws when it cannot.</summary>
    public static void Put(string path)
    {
        path = Path.GetFullPath(path);
        if (!Native.Stat(path, out var st)) throw new FileNotFoundException(path);

        ulong device = st.Device;
        string trash, stored; // "stored" is how the original location is written: relative to the drive outside the home trash
        Directory.CreateDirectory(Path.Combine(HomeTrash, "files"), Private);
        Directory.CreateDirectory(Path.Combine(HomeTrash, "info"), Private);
        if (Native.DeviceOf(Path.Combine(HomeTrash, "files")) == device) { trash = HomeTrash; stored = path; }
        else
        {
            string top = TopOf(path, device);
            trash = ForDrive(top);
            stored = Path.GetRelativePath(top, path);
            Directory.CreateDirectory(Path.Combine(trash, "files"), Private);
            Directory.CreateDirectory(Path.Combine(trash, "info"), Private);
        }

        string name = Path.GetFileName(path), stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
        for (int n = 1; n < 100000; n++)
        {
            string candidate = n == 1 ? name : stem + "." + n + ext;
            string info = Path.Combine(trash, "info", candidate + ".trashinfo"), target = Path.Combine(trash, "files", candidate);
            if (Native.Stat(target, out _)) continue;
            try
            {
                // creating the info file first (and exclusively) reserves the name
                using var fs = new FileStream(info, FileMode.CreateNew, FileAccess.Write);
                fs.Write(Encoding.UTF8.GetBytes("[Trash Info]\nPath=" + Escape(stored) + "\nDeletionDate=" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\n"));
            }
            catch (IOException) when (File.Exists(info)) { continue; }

            try
            {
                if (st.IsDir) Directory.Move(path, target);
                else File.Move(path, target);
                return;
            }
            catch
            {
                try { File.Delete(info); } catch { }
                throw;
            }
        }
        throw new IOException("trash: no free name for " + name);
    }

    const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    static string ForDrive(string top)
    {
        // an administrator may provide a shared, sticky $top/.Trash; otherwise $top/.Trash-$uid is used
        string shared = Path.Combine(top, ".Trash");
        if (Native.Stat(shared, out var st) && st.IsDir && (st.Mode & 0x200) != 0) return Path.Combine(shared, Native.Uid.ToString());
        return Path.Combine(top, ".Trash-" + Native.Uid);
    }

    static string TopOf(string path, ulong device)
    {
        string top = Path.GetDirectoryName(path);
        while (Path.GetDirectoryName(top) is { } up && Native.Stat(up, out var st) && st.Device == device) top = up;
        return top;
    }

    static string Escape(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    public static void Measure(out long bytes, out int files)
    {
        bytes = 0; files = 0;
        foreach (var t in Folders())
        {
            string inside = Path.Combine(t, "files");
            FastScanner.Measure(inside, out long b, out _);
            bytes += b;
            try { files += Directory.GetFileSystemEntries(inside).Length; } catch { }
        }
    }

    public static long Empty(out int failed)
    {
        failed = 0;
        long freed = 0;
        foreach (var t in Folders())
            foreach (var part in new[] { "files", "info", "expunged" })
            {
                string dir = Path.Combine(t, part);
                if (!Directory.Exists(dir) || Util.IsLink(dir)) continue;
                long got = Remover.Empty(dir, long.MaxValue, false, out int f);
                if (part != "info") freed += got;
                failed += f;
            }
        return freed;
    }
}
