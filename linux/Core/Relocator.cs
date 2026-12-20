using Avalonia.Media;

namespace DiskPilot.Core;

/// <summary>A folder that can live on another drive (cache, SDK data, models…).</summary>
public sealed class MoveItem : Obs
{
    public string Key { get; set; }          // folder name used on the target drive
    public string Title { get; set; }
    public string Desc { get; set; }
    public string Source { get; set; }

    long _size; bool _exists, _moved, _busy; string _target = "";

    public long Size { get => _size; set { if (Set(ref _size, value)) Raise(nameof(SizeText)); } }
    public bool Exists { get => _exists; set { if (Set(ref _exists, value)) RaiseState(); } }
    public bool Moved { get => _moved; set { if (Set(ref _moved, value)) RaiseState(); } }
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) RaiseState(); } }
    public string Target { get => _target; set { if (Set(ref _target, value)) RaiseState(); } }

    void RaiseState()
    {
        Raise(nameof(StateText)); Raise(nameof(StateBrush)); Raise(nameof(CanMove)); Raise(nameof(CanRestore)); Raise(nameof(SizeText));
    }

    public string SizeText => Exists ? Util.Size(Size) : "—";
    public string StateText => Busy ? L.T("در حال پردازش…") : !Exists ? L.T("موجود نیست") : Moved ? L.T("منتقل‌شده به  ") + Target : L.T("روی درایو اصلی");
    public IBrush StateBrush => Busy ? Brushes2.Warn : !Exists ? Brushes2.Sub : Moved ? Brushes2.Good : Brushes2.Accent;
    public bool CanMove => Exists && !Moved && !Busy;
    public bool CanRestore => Exists && Moved && !Busy;
}

/// <summary>
/// Moves a folder to another drive and leaves a symbolic link behind, so every program keeps working unchanged.
/// The original stays untouched until a complete copy has been made and compared.
/// </summary>
public static class Relocator
{
    public static List<MoveItem> BuildItems()
    {
        MoveItem I(string key, string title, string desc, string path) => new() { Key = key, Title = title, Desc = desc, Source = path };
        string home = Dirs.Home, cache = Dirs.Cache, data = Dirs.Data;
        return new List<MoveItem>
        {
            I("uv-cache", L.T("کش uv"), L.T("کش پکیج‌های پایتون uv"), cache + "/uv"),
            I("npm-cache", L.T("کش npm"), L.T("کش پکیج‌های Node.js"), home + "/.npm"),
            I("yarn-cache", L.T("کش Yarn"), L.T("کش پکیج‌های Yarn"), cache + "/yarn"),
            I("pnpm-store", L.T("مخزن pnpm"), "content-addressable store", data + "/pnpm/store"),
            I("pip-cache", L.T("کش pip"), L.T("wheelهای دانلودشدهٔ پایتون"), cache + "/pip"),
            I("gradle", "Gradle", L.T("کش وابستگی‌ها، دیمن و wrapper"), home + "/.gradle"),
            I("maven-repo", L.T("مخزن Maven"), "\u200E.m2/repository", home + "/.m2/repository"),
            I("nuget-packages", L.T("پکیج‌های NuGet"), "global packages folder", home + "/.nuget/packages"),
            I("cargo-registry", L.T("رجیستری Cargo"), L.T("crateهای دانلودشدهٔ Rust"), home + "/.cargo/registry"),
            I("go-modules", L.T("ماژول‌های Go"), L.T("ماژول‌های دانلودشدهٔ Go"), home + "/go/pkg/mod"),
            I("android-avd", L.T("شبیه‌سازهای اندروید (AVD)"), L.T("ایمیج و دیتای شبیه‌سازها"), home + "/.android/avd"),
            I("android-sdk", "Android SDK", L.T("پلتفرم‌ها، build-tools و system-imageها"), home + "/Android/Sdk"),
            I("playwright", L.T("مرورگرهای Playwright"), L.T("Chromium / Firefox / WebKit تست"), cache + "/ms-playwright"),
            I("huggingface", L.T("مدل‌های HuggingFace"), L.T("مدل‌ها و دیتاست‌های دانلودشده"), cache + "/huggingface"),
            I("lmstudio", "LM Studio", L.T("مدل‌های زبانی دانلودشده"), home + "/.lmstudio"),
            I("ollama", "Ollama", L.T("مدل‌های زبانی دانلودشده"), home + "/.ollama/models"),
            I("conda-pkgs", L.T("پکیج‌های Conda"), L.T("کش پکیج‌های conda"), home + "/.conda/pkgs"),
            I("virtualbox-vms", "VirtualBox VMs", L.T("دیسک ماشین‌های مجازی"), home + "/VirtualBox VMs"),
            I("gnome-boxes", "GNOME Boxes", L.T("دیسک ماشین‌های مجازی"), data + "/gnome-boxes/images"),
        };
    }

    public static void Refresh(MoveItem it)
    {
        bool exists = Directory.Exists(it.Source);
        bool moved = exists && Util.IsLink(it.Source);
        string target = moved ? TargetOf(it.Source) ?? "" : "";
        long size = 0;
        if (exists) FastScanner.Measure(moved && target.Length > 0 ? target : it.Source, out size, out _);

        it.Target = target;
        it.Size = size;
        it.Moved = moved;
        it.Exists = exists;
    }

    static string TargetOf(string link) => new DirectoryInfo(link).ResolveLinkTarget(true)?.FullName;

    /// <summary>Reasons why a folder chosen by the user must not be moved.</summary>
    public static bool IsProtected(string path)
    {
        path = path.TrimEnd('/');
        string home = Dirs.Home;
        if (!path.StartsWith(home + "/", StringComparison.Ordinal)) return true; // only things inside the user's own home folder
        string top = path[(home.Length + 1)..];
        return top is ".config" or ".local" or ".local/share" or ".local/bin" or ".local/state" or ".cache" or ".ssh" or ".gnupg" or ".var" or ".var/app" or "snap" or ".dbus" or ".pki"
            || path == Dirs.Config || path == Dirs.Data || path == Dirs.Cache || path.StartsWith(Dirs.Data + "/Trash", StringComparison.Ordinal);
    }

    /// <summary>Moves item.Source into targetRoot/Key and leaves a link behind. Throws with a readable message on failure.</summary>
    public static void Move(MoveItem it, string targetRoot, Action<string> log)
    {
        string src = it.Source.TrimEnd('/'), dst = Path.Combine(targetRoot, it.Key);

        if (!Native.Stat(src, out var st)) throw new InvalidOperationException(L.T("پوشهٔ مبدأ وجود ندارد."));
        if (st.IsLink) throw new InvalidOperationException(L.T("این پوشه قبلاً منتقل شده است."));
        if (!st.IsDir || Mounts.IsPoint(src)) throw new InvalidOperationException(L.T("انتقال این پوشه امن نیست (پوشهٔ سیستمی یا ریشهٔ پروفایل)."));
        if (Native.DeviceOf(dst) == Native.DeviceOf(src)) throw new InvalidOperationException(L.T("مقصد باید روی درایو دیگری باشد."));
        if (Util.IsLink(dst) || File.Exists(dst) || (Directory.Exists(dst) && Directory.GetFileSystemEntries(dst).Length > 0))
            throw new InvalidOperationException(L.T("پوشهٔ مقصد خالی نیست:  ") + dst);
        string old = src + ".dp-moving";
        if (Native.Stat(old, out _)) throw new InvalidOperationException(L.T("یک انتقال ناتمام قبلی پیدا شد:  ") + old);
        CheckIdle(src);
        CheckLinks(src);

        FastScanner.Measure(src, out long size, out _);
        try { Directory.CreateDirectory(dst); }
        catch (Exception ex) { throw new InvalidOperationException(L.T("در مقصد نمی‌توان نوشت:\n") + ex.Message); }
        try
        {
            if (!KeepsPermissions(dst)) throw new InvalidOperationException(L.T("فایل‌سیستم مقصد مجوزها و لینک‌های لینوکس را نگه نمی‌دارد (مثلاً NTFS یا exFAT). درایوی با ext4، Btrfs یا XFS انتخاب کنید."));
            if (new DriveInfo(dst).AvailableFreeSpace < size + 512L * 1024 * 1024) throw new InvalidOperationException(L.T("فضای خالی درایو مقصد کافی نیست."));

            log(L.T("کپی به  ") + dst + " …");
            Copy(src, dst);
            log(L.T("مقایسهٔ نسخهٔ کپی‌شده با اصل…"));
            if (Difference(src, dst) is { } diff) throw new IOException(L.T("نسخهٔ کپی‌شده با اصل یکی نیست؛ شاید پوشه هم‌زمان تغییر کرده است:  ") + diff);
            CheckIdle(src);
        }
        catch
        {
            Remover.Delete(dst, out _); // it was empty before, so this only removes the unfinished copy
            throw;
        }

        // the swap itself takes two renames, so programs never see a missing folder for longer than a moment
        log(L.T("ساخت لینک در مسیر قبلی…"));
        Directory.Move(src, old);
        try { Directory.CreateSymbolicLink(src, dst); }
        catch
        {
            Directory.Move(old, src);
            Remover.Delete(dst, out _);
            throw;
        }

        log(L.T("حذف نسخهٔ قدیمی…"));
        Remover.Delete(old, out int failed);
        if (failed > 0) log(L.T("بخشی از نسخهٔ قدیمی حذف نشد؛ آن را خودتان پاک کنید:  ") + old);
        OpLog.Add("move", src + "  ->  " + dst, size);
        log(L.T("انتقال «") + it.Title + L.T("» کامل شد."));
    }

    /// <summary>Brings a relocated folder back to its original place.</summary>
    public static void Restore(MoveItem it, Action<string> log)
    {
        string src = it.Source.TrimEnd('/');
        if (!Util.IsLink(src)) throw new InvalidOperationException(L.T("این پوشه منتقل نشده است."));
        string dst = TargetOf(src);
        if (string.IsNullOrEmpty(dst) || !Directory.Exists(dst) || Mounts.IsPoint(dst)) throw new InvalidOperationException(L.T("مقصد لینک پیدا نشد."));
        CheckIdle(dst);

        FastScanner.Measure(dst, out long size, out _);
        if (new DriveInfo(Path.GetDirectoryName(src)!).AvailableFreeSpace < size + 512L * 1024 * 1024)
            throw new InvalidOperationException(L.T("فضای خالی درایو اصلی برای بازگردانی کافی نیست."));
        string copy = src + ".dp-restoring";
        if (Native.Stat(copy, out _)) throw new InvalidOperationException(L.T("یک انتقال ناتمام قبلی پیدا شد:  ") + copy);

        log(L.T("بازگردانی به  ") + src + " …");
        try
        {
            Directory.CreateDirectory(copy);
            Copy(dst, copy);
            log(L.T("مقایسهٔ نسخهٔ کپی‌شده با اصل…"));
            if (Difference(dst, copy) is { } diff) throw new IOException(L.T("نسخهٔ کپی‌شده با اصل یکی نیست؛ شاید پوشه هم‌زمان تغییر کرده است:  ") + diff);
        }
        catch
        {
            Remover.Delete(copy, out _);
            throw;
        }

        File.Delete(src); // removes only the link, never the data
        Directory.Move(copy, src);
        Remover.Delete(dst, out int failed);
        if (failed > 0) log(L.T("بخشی از نسخهٔ قدیمی حذف نشد؛ آن را خودتان پاک کنید:  ") + dst);
        OpLog.Add("restore", dst + "  ->  " + src, size);
        log(L.T("بازگردانی «") + it.Title + L.T("» کامل شد."));
    }

    // ---------- helpers ----------

    static void Copy(string from, string to)
    {
        string error = "";
        // -a keeps permissions, times, links and hard links; "/." copies the content including hidden files
        int code = Util.Run("cp", new[] { "-a", "--", from + "/.", to }, l => error = l);
        if (code != 0) throw new IOException(L.T("کپی کامل نشد: ") + error);
    }

    /// <summary>Compares two trees by names, types, link targets, sizes and times. Returns the first difference, or null.</summary>
    public static string Difference(string a, string b)
    {
        var stack = new Stack<string>();
        stack.Push("");
        while (stack.Count > 0)
        {
            string rel = stack.Pop(), da = Path.Combine(a, rel), db = Path.Combine(b, rel);
            var na = Directory.GetFileSystemEntries(da).Select(Path.GetFileName).ToHashSet();
            var nb = Directory.GetFileSystemEntries(db).Select(Path.GetFileName).ToHashSet();
            if (!na.SetEquals(nb)) return Path.Combine(rel, na.Except(nb).Concat(nb.Except(na)).First()!);
            foreach (var n in na)
            {
                string r = Path.Combine(rel, n!), pa = Path.Combine(a, r), pb = Path.Combine(b, r);
                if (!Native.Stat(pa, out var sa) || !Native.Stat(pb, out var sb) || sa.Mode != sb.Mode) return r;
                if (sa.IsDir) stack.Push(r);
                else if (sa.IsLink) { if (new FileInfo(pa).LinkTarget != new FileInfo(pb).LinkTarget) return r; }
                else if (sa.Size != sb.Size || sa.ModifiedSeconds != sb.ModifiedSeconds) return r;
            }
        }
        return null;
    }

    static bool KeepsPermissions(string dir)
    {
        string probe = Path.Combine(dir, ".dp-probe"), link = probe + "-link";
        try
        {
            File.WriteAllText(probe, "");
            File.SetUnixFileMode(probe, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            File.CreateSymbolicLink(link, probe);
            return File.GetUnixFileMode(probe) == (UnixFileMode.UserRead | UnixFileMode.UserExecute) && Util.IsLink(link);
        }
        catch { return false; }
        finally
        {
            try { File.Delete(link); } catch { }
            try { File.Delete(probe); } catch { }
        }
    }

    /// <summary>A relative link that leaves the folder would point somewhere else after the move.</summary>
    static void CheckLinks(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
            foreach (var e in Directory.GetFileSystemEntries(stack.Pop()))
            {
                if (!Native.Stat(e, out var st)) continue;
                if (st.IsDir) stack.Push(e);
                else if (st.IsLink && new FileInfo(e).LinkTarget is { } t && !t.StartsWith('/')
                         && !(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(e)!, t)) + "/").StartsWith(root + "/", StringComparison.Ordinal))
                    throw new InvalidOperationException(L.T("در این پوشه لینکی نسبی به بیرون وجود دارد که بعد از انتقال خراب می‌شود:  ") + e);
            }
    }

    static void CheckIdle(string folder)
    {
        var users = UsersOf(folder);
        if (users.Count > 0)
            throw new InvalidOperationException(L.T("پوشه در حال استفاده است. برنامه‌هایی که از آن استفاده می‌کنند را ببندید و دوباره تلاش کنید.\n") + string.Join(", ", users));
    }

    /// <summary>Programs of this user that have a file open inside the folder, run from it, or work in it.</summary>
    public static List<string> UsersOf(string folder)
    {
        string inside = folder.TrimEnd('/') + "/";
        bool In(string target) => target != null && (target + "/").StartsWith(inside, StringComparison.Ordinal);
        var names = new SortedSet<string>();
        foreach (var d in Directory.GetDirectories("/proc"))
        {
            string pid = Path.GetFileName(d);
            if (!char.IsDigit(pid[0]) || pid == Environment.ProcessId.ToString()) continue;
            try
            {
                if (In(new FileInfo(d + "/cwd").LinkTarget) || In(new FileInfo(d + "/exe").LinkTarget)
                    || Directory.GetFileSystemEntries(d + "/fd").Any(f => In(new FileInfo(f).LinkTarget))
                    || File.ReadLines(d + "/maps").Any(l => l.Contains(" " + inside)))
                    names.Add(File.ReadAllText(d + "/comm").Trim());
            }
            catch { /* a process of another user, or one that has just ended */ }
        }
        return names.ToList();
    }
}
