using System.Runtime.InteropServices;
using System.Text;

namespace DiskPilot.Core;

/// <summary>The few libc calls that System.IO does not expose: raw directory reading, statx and user ids.</summary>
public static unsafe class Native
{
    // struct statx has the same layout on every CPU architecture
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    public struct Statx
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(16)] public uint Nlink;
        [FieldOffset(20)] public uint Uid;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Ino;
        [FieldOffset(40)] public ulong Size;
        [FieldOffset(48)] public ulong Blocks;
        [FieldOffset(80)] public long BirthSeconds;
        [FieldOffset(112)] public long ModifiedSeconds;
        [FieldOffset(136)] public uint DevMajor;
        [FieldOffset(140)] public uint DevMinor;

        /// <summary>Space really used on the disk (sparse files are smaller than their length).</summary>
        public long DiskSize => (long)Blocks * 512;
        public bool IsFile => (Mode & 0xF000) == 0x8000;
        public bool IsDir => (Mode & 0xF000) == 0x4000;
        public bool IsLink => (Mode & 0xF000) == 0xA000;
        public ulong Device => ((ulong)DevMajor << 32) | DevMinor;
        /// <summary>When the file last changed or first appeared here, whichever is later (Unix seconds).</summary>
        public long Newest => (Mask & 0x800) != 0 ? Math.Max(ModifiedSeconds, BirthSeconds) : ModifiedSeconds;
    }

    const int AtFdCwd = -100, NoFollow = 0x100, NoAutomount = 0x800;
    const uint WantedFields = 0xFFF; // basic stats + birth time

    [DllImport("libc", SetLastError = true)] static extern int statx(int dirfd, byte* path, int flags, uint mask, Statx* buf);
    [DllImport("libc", SetLastError = true)] public static extern IntPtr opendir(byte* name);
    [DllImport("libc")] public static extern byte* readdir(IntPtr dir);
    [DllImport("libc")] public static extern int closedir(IntPtr dir);
    [DllImport("libc")] public static extern int dirfd(IntPtr dir);
    [DllImport("libc")] static extern uint geteuid();

    public static readonly uint Uid = geteuid();

    public static byte[] Utf8(string s)
    {
        var b = new byte[Encoding.UTF8.GetByteCount(s) + 1];
        Encoding.UTF8.GetBytes(s, 0, s.Length, b, 0);
        return b;
    }

    /// <summary>Information about the entry itself; symbolic links are not followed.</summary>
    public static bool Stat(string path, out Statx st)
    {
        fixed (byte* p = Utf8(path)) return Stat(AtFdCwd, p, out st);
    }

    public static bool Stat(int dir, byte* name, out Statx st)
    {
        Statx s;
        bool ok = statx(dir, name, NoFollow | NoAutomount, WantedFields, &s) == 0;
        st = ok ? s : default;
        return ok;
    }

    /// <summary>The device that holds a path, or that of its nearest existing parent folder.</summary>
    public static ulong DeviceOf(string path)
    {
        for (string p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
        {
            if (!Directory.Exists(p) && !File.Exists(p)) continue;
            // resolve links first: the question is where the data lives
            string real = new DirectoryInfo(p).ResolveLinkTarget(true)?.FullName ?? p;
            if (Stat(real, out var st)) return st.Device;
        }
        return 0;
    }
}
