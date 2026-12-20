using System.Text.RegularExpressions;
using Avalonia.Media;

namespace DiskPilot.Core;

public enum Risk { Safe, Caution }

/// <summary>One place to clean: a path template, and the program that must be closed while it is cleaned.</summary>
public sealed record JunkPath(string Template, string Program = null);

/// <summary>One category of removable files (a set of path templates plus safety metadata).</summary>
public sealed class JunkRule : Obs
{
    public string Title { get; set; }
    public string Desc { get; set; }
    public Risk Risk { get; set; }
    public JunkPath[] Paths { get; set; } = Array.Empty<JunkPath>();
    /// <summary>Only files older than this many days are touched (protects files in use right now).</summary>
    public int MinAgeDays { get; set; }
    /// <summary>Only files that belong to the current user (for shared folders such as /tmp).</summary>
    public bool OwnFilesOnly { get; set; }
    public bool IsTrash { get; set; }

    /// <summary>System files: a fixed shell command run as root. It must never contain anything read from the computer unchecked.</summary>
    public Func<string> RootScript { get; set; }
    /// <summary>System files are measured with their own rule instead of <see cref="Paths"/>.</summary>
    public Func<(long Bytes, int Files)> RootMeasure { get; set; }

    public List<(string Path, string Program)> Resolved = new();

    long _size; int _files; bool _checked; string _status = "";

    public long Size { get => _size; set { if (Set(ref _size, value)) Raise(nameof(SizeText)); } }
    public int Files { get => _files; set => Set(ref _files, value); }
    public bool Checked { get => _checked; set => Set(ref _checked, value); }
    public string Status { get => _status; set => Set(ref _status, value); }

    public bool NeedsAdmin => RootScript != null;
    public bool Blocked => NeedsAdmin && !Util.CanElevate;
    public string SizeText => Size > 0 ? Util.Size(Size) : "—";
    public string RiskText => Risk == Risk.Safe ? L.T("بی‌خطر") : L.T("با احتیاط");
    public IBrush RiskBrush => Risk == Risk.Safe ? Brushes2.Good : Brushes2.Warn;
    public string AdminText => NeedsAdmin && !Util.IsRoot ? L.T("نیاز به رمز سیستم") : "";
}

public static class JunkEngine
{
    static JunkPath[] P(params string[] templates) => templates.Select(t => new JunkPath(t)).ToArray();
    static IEnumerable<JunkPath> For(string program, params string[] templates) => templates.Select(t => new JunkPath(t, program));

    public static List<JunkRule> BuildRules()
    {
        // Electron programs keep their caches next to their settings, so only these named sub-folders are touched
        var electronDirs = new[] { "Cache", "Code Cache", "GPUCache", "CachedData", "CachedExtensionVSIXs", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "Service Worker/CacheStorage", "logs" };
        var electronApps = new (string Folder, string Program)[]
        {
            ("Code", "code"), ("Code - OSS", "code-oss"), ("VSCodium", "codium"), ("Cursor", "cursor"), ("Windsurf", "windsurf"),
            ("discord", "Discord"), ("Slack", "slack"), ("Postman", "postman"), ("obsidian", "obsidian"),
            ("teams-for-linux", "teams-for-linux"), ("Element", "element-desktop"), ("GitHub Desktop", "github-desktop"), ("Antigravity", "antigravity"),
        };
        string[] Profile(string dir) => new[]
        {
            dir + "/*/GPUCache", dir + "/*/Service Worker/CacheStorage", dir + "/*/Service Worker/ScriptCache", dir + "/ShaderCache", dir + "/GrShaderCache",
        };

        var rules = new List<JunkRule>
        {
            // ---------- safe: regenerated automatically, no user data ----------
            new() { Title = L.T("فایل‌های موقت کاربر"), Desc = L.T("فایل‌های خودتان در ‎/tmp و ‎/var/tmp که بیش از سه روز دست نخورده‌اند"), MinAgeDays = 3, OwnFilesOnly = true,
                Paths = P("/tmp", "/var/tmp") },
            new() { Title = L.T("کش تصاویر بندانگشتی"), Desc = L.T("پیش‌نمایش فایل‌ها در مدیر فایل؛ خودکار دوباره ساخته می‌شود"),
                Paths = P("$CACHE/thumbnails") },
            new() { Title = L.T("کش Google Chrome"), Desc = L.T("فقط کش؛ تاریخچه، رمزها و بوکمارک‌ها دست نمی‌خورند"),
                Paths = For("chrome", new[] { "$CACHE/google-chrome", "$HOME/.var/app/com.google.Chrome/cache/google-chrome" }.Concat(Profile("$CONFIG/google-chrome")).ToArray()).ToArray() },
            new() { Title = L.T("کش Firefox"), Desc = L.T("فقط کش مرورگر"),
                Paths = For("firefox", "$CACHE/mozilla/firefox", "$HOME/snap/firefox/common/.cache/mozilla/firefox", "$HOME/.var/app/org.mozilla.firefox/cache/mozilla/firefox").ToArray() },
            new() { Title = L.T("کش Chromium / Edge / Brave"), Desc = L.T("فقط کش مرورگر"),
                Paths = For("chromium", new[] { "$CACHE/chromium", "$HOME/snap/chromium/common/.cache/chromium", "$HOME/.var/app/org.chromium.Chromium/cache/chromium" }.Concat(Profile("$CONFIG/chromium")).ToArray())
                    .Concat(For("msedge", new[] { "$CACHE/microsoft-edge", "$HOME/.var/app/com.microsoft.Edge/cache/microsoft-edge" }.Concat(Profile("$CONFIG/microsoft-edge")).ToArray()))
                    .Concat(For("brave", new[] { "$CACHE/BraveSoftware", "$HOME/.var/app/com.brave.Browser/cache/BraveSoftware" }.Concat(Profile("$CONFIG/BraveSoftware/Brave-Browser")).ToArray())).ToArray() },
            new() { Title = L.T("کش برنامه‌ها (VS Code، Cursor، Discord، Slack…)"), Desc = L.T("کش و لاگ برنامه‌های Electron؛ تنظیمات و افزونه‌ها می‌مانند"),
                Paths = electronApps.SelectMany(a => For(a.Program, electronDirs.Select(d => "$CONFIG/" + a.Folder + "/" + d).ToArray())).ToArray() },
            new() { Title = L.T("کش شیدرهای گرافیکی"), Desc = L.T("کش شیدر Mesa و NVIDIA"),
                Paths = P("$CACHE/mesa_shader_cache", "$CACHE/mesa_shader_cache_db", "$CACHE/radv_builtin_shaders*", "$CACHE/nvidia/GLCache", "$HOME/.nv/GLCache") },
        };

        // ---------- system files: root commands made only of fixed text ----------
        if (Util.Has("apt-get"))
            rules.Add(new() { Title = L.T("بسته‌های دانلودشدهٔ APT"), Desc = L.T("فایل نصب بسته‌هایی که قبلاً نصب شده‌اند"),
                RootMeasure = () => Match("/var/cache/apt/archives", 0, n => n.EndsWith(".deb")), RootScript = () => "apt-get clean" });
        if (Util.Has("dnf"))
            rules.Add(new() { Title = L.T("بسته‌های دانلودشدهٔ DNF"), Desc = L.T("فایل نصب بسته‌هایی که قبلاً نصب شده‌اند"),
                RootMeasure = () => Add(Match("/var/cache/dnf", 0, n => n.EndsWith(".rpm")), Match("/var/cache/libdnf5", 0, n => n.EndsWith(".rpm"))), RootScript = () => "dnf clean packages" });
        if (Util.Has("journalctl"))
            rules.Add(new() { Title = L.T("گزارش‌های قدیمی systemd"), Desc = L.T("گزارش‌های journal قدیمی‌تر از ۷ روز"),
                RootMeasure = () => Match("/var/log/journal", 7, n => n.Contains('@') && n.Contains(".journal")), RootScript = () => "journalctl --vacuum-time=7d" });
        rules.Add(new() { Title = L.T("لاگ‌های قدیمی سیستم"), Desc = L.T("نسخه‌های بایگانی‌شدهٔ ‎/var/log که بیش از ۷ روز از آن‌ها گذشته است"),
            RootMeasure = () => Match("/var/log", 7, n => OldLog.IsMatch(n), "journal"),
            RootScript = () => "find /var/log -xdev -path /var/log/journal -prune -o -type f -mtime +6 \\( -name '*.gz' -o -name '*.xz' -o -name '*.old' -o -name '*.[0-9]' -o -name '*.[0-9][0-9]' \\) -delete" });
        rules.Add(new() { Title = L.T("دامپ‌های کرش و گزارش خطا"), Desc = L.T("گزارش‌های ‎/var/crash و core dumpهای systemd"),
            RootMeasure = () => Add(Match("/var/crash", 0, _ => true), Match("/var/lib/systemd/coredump", 0, _ => true)),
            RootScript = () => "for d in /var/crash /var/lib/systemd/coredump; do [ -d \"$d\" ] && find \"$d\" -xdev -mindepth 1 -type f -delete; done; true" });

        rules.AddRange(new JunkRule[]
        {
            // ---------- caution: safe for the system, but must be re-downloaded / rebuilt ----------
            new() { Title = L.T("سطل زباله (همهٔ درایوها)"), Desc = L.T("فایل‌هایی که خودتان حذف کرده‌اید برای همیشه پاک می‌شوند"), Risk = Risk.Caution, IsTrash = true },
            new() { Title = L.T("کش برنامه‌های Flatpak"), Desc = L.T("پوشهٔ کش هر برنامهٔ Flatpak؛ بهتر است برنامه‌ها بسته باشند"), Risk = Risk.Caution,
                Paths = P("$HOME/.var/app/*/cache") },
            new() { Title = L.T("کش npm"), Desc = L.T("در نصب بعدی، پکیج‌ها دوباره دانلود می‌شوند"), Risk = Risk.Caution, Paths = P("$HOME/.npm/_cacache") },
            new() { Title = L.T("کش Yarn"), Desc = L.T("در نصب بعدی، پکیج‌ها دوباره دانلود می‌شوند"), Risk = Risk.Caution, Paths = P("$CACHE/yarn", "$HOME/.yarn/berry/cache") },
            new() { Title = L.T("کش pip"), Desc = L.T("wheelهای دانلودشدهٔ پایتون"), Risk = Risk.Caution, Paths = P("$CACHE/pip") },
            new() { Title = L.T("کش uv"), Desc = L.T("کش پکیج‌های پایتون uv؛ دوباره دانلود می‌شود"), Risk = Risk.Caution, Paths = P("$CACHE/uv") },
            new() { Title = L.T("کش Go"), Desc = L.T("خروجی‌های میانی کامپایل؛ build بعدی کندتر است"), Risk = Risk.Caution, Paths = P("$CACHE/go-build") },
            new() { Title = L.T("کش Cargo"), Desc = L.T("crateهای دانلودشدهٔ Rust؛ دوباره دانلود می‌شوند"), Risk = Risk.Caution, Paths = P("$HOME/.cargo/registry/cache", "$HOME/.cargo/registry/src") },
            new() { Title = L.T("کش Gradle"), Desc = L.T("وابستگی‌ها و توزیع‌های Gradle؛ build بعدی کندتر است"), Risk = Risk.Caution,
                Paths = P("$HOME/.gradle/caches", "$HOME/.gradle/daemon", "$HOME/.gradle/wrapper/dists") },
            new() { Title = L.T("کش NuGet"), Desc = L.T("پکیج‌های ‎.NET؛ در restore بعدی دوباره دانلود می‌شوند"), Risk = Risk.Caution,
                Paths = P("$HOME/.nuget/packages", "$HOME/.local/share/NuGet/v3-cache", "$HOME/.local/share/NuGet/http-cache") },
            new() { Title = L.T("Snapshotهای شبیه‌ساز اندروید"), Desc = L.T("شبیه‌سازها می‌مانند ولی بار بعد از صفر بوت می‌شوند"), Risk = Risk.Caution,
                Paths = P("$HOME/.android/avd/*/snapshots") },
        });
        if (Util.Has("snap"))
            rules.Add(new() { Title = L.T("نسخه‌های قدیمی Snap"), Desc = L.T("نسخه‌های غیرفعال برنامه‌های Snap؛ بعد از حذف، برگشت به نسخهٔ قبل ممکن نیست"), Risk = Risk.Caution,
                RootMeasure = () =>
                {
                    long b = 0; int n = 0;
                    foreach (var (name, rev) in DisabledSnaps())
                        if (Native.Stat("/var/lib/snapd/snaps/" + name + "_" + rev + ".snap", out var st)) { b += st.DiskSize; n++; }
                    return (b, n);
                },
                RootScript = () => string.Join("\n", DisabledSnaps().Select(s => "snap remove " + s.Name + " --revision=" + s.Revision)) });

        return rules.OrderBy(r => r.Risk).ToList();
    }

    static readonly Regex OldLog = new(@"\.(gz|xz|old|\d{1,2})$", RegexOptions.Compiled);

    /// <summary>Superseded snap revisions. Names and revisions are checked strictly because they end up in a root command.</summary>
    public static List<(string Name, string Revision)> ParseDisabledSnaps(string snapListAll)
    {
        var list = new List<(string, string)>();
        foreach (var line in snapListAll.Split('\n').Skip(1))
        {
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length >= 6 && f[^1].Split(',').Contains("disabled") && Regex.IsMatch(f[0], @"\A[a-z0-9][a-z0-9_-]*\z") && Regex.IsMatch(f[2], @"\Ax?[0-9]+\z")) list.Add((f[0], f[2]));
        }
        return list;
    }

    static List<(string Name, string Revision)> DisabledSnaps() => ParseDisabledSnaps(Util.Capture("snap", "list", "--all"));

    static (long, int) Add((long B, int F) a, (long B, int F) b) => (a.B + b.B, a.F + b.F);

    /// <summary>Size of the files below a system folder whose names match. Folders that cannot be read count as empty.</summary>
    static (long, int) Match(string dir, int minAgeDays, Func<string, bool> name, string skipDir = null)
    {
        long bytes = 0; int files = 0;
        long cutoff = minAgeDays > 0 ? DateTimeOffset.UtcNow.AddDays(-minAgeDays).ToUnixTimeSeconds() : long.MaxValue;
        void Walk(string d)
        {
            FileSystemInfo[] entries;
            try { entries = new DirectoryInfo(d).GetFileSystemInfos(); } catch { return; }
            foreach (var e in entries)
            {
                if (!Native.Stat(e.FullName, out var st)) continue;
                if (st.IsDir) { if (e.Name != skipDir) Walk(e.FullName); }
                else if (st.IsFile && st.ModifiedSeconds <= cutoff && name(e.Name)) { bytes += st.DiskSize; files++; }
            }
        }
        Walk(dir);
        return (bytes, files);
    }

    // ---------- path templates ----------

    public static List<string> Resolve(string template)
    {
        string p = template.Replace("$CACHE", Dirs.Cache).Replace("$CONFIG", Dirs.Config).Replace("$HOME", Dirs.Home);
        var current = new List<string> { "/" };
        foreach (var part in p.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = new List<string>();
            foreach (var c in current)
            {
                try
                {
                    if (part.Contains('*')) next.AddRange(Directory.GetFileSystemEntries(c, part));
                    else
                    {
                        string q = Path.Combine(c, part);
                        if (Directory.Exists(q) || File.Exists(q)) next.Add(q);
                    }
                }
                catch { }
            }
            current = next;
        }
        return current;
    }

    /// <summary>Names of the programs running now, in lower case.</summary>
    public static HashSet<string> RunningPrograms()
    {
        var set = new HashSet<string>();
        foreach (var d in Directory.GetDirectories("/proc"))
        {
            if (!char.IsDigit(Path.GetFileName(d)[0])) continue;
            try
            {
                set.Add(File.ReadAllText(d + "/comm").Trim().ToLowerInvariant());
                if (new FileInfo(d + "/exe").LinkTarget is { } exe) set.Add(Path.GetFileName(exe).ToLowerInvariant());
            }
            catch { }
        }
        return set;
    }

    // "comm" is cut to 15 characters by the kernel
    static bool IsRunning(string program, HashSet<string> running) =>
        program != null && (running.Contains(program.ToLowerInvariant()) || (program.Length > 15 && running.Contains(program[..15].ToLowerInvariant())));

    // ---------- measure ----------

    public static void Measure(JunkRule r)
    {
        long total = 0; int files = 0;
        if (r.IsTrash) Trash.Measure(out total, out files);
        else if (r.RootMeasure != null)
        {
            try { (total, files) = r.RootMeasure(); } catch { }
        }
        else
        {
            r.Resolved = r.Paths.SelectMany(p => Resolve(p.Template).Select(x => (x, p.Program))).DistinctBy(x => x.x).Where(x => !Util.IsLink(x.x)).ToList();
            foreach (var (p, _) in r.Resolved)
            {
                FastScanner.Measure(p, r.MinAgeDays, r.OwnFilesOnly, out long b, out int f);
                total += b; files += f;
            }
        }
        r.Size = total;
        r.Files = files;
        r.Status = total == 0 ? L.T("چیزی برای حذف نیست") : files + L.T(" فایل");
    }

    // ---------- clean ----------

    /// <summary>Cleans a rule that only concerns the user's own files. Returns freed bytes; <paramref name="skipped"/> names programs that are open.</summary>
    public static long Clean(JunkRule r, out int failed, List<string> skipped = null)
    {
        failed = 0;
        if (r.NeedsAdmin) throw new InvalidOperationException("system rules go through CleanSystem");
        if (r.IsTrash) return Trash.Empty(out failed);

        var running = r.Resolved.Any(x => x.Program != null) ? RunningPrograms() : null;
        long cutoff = r.MinAgeDays > 0 ? DateTimeOffset.UtcNow.AddDays(-r.MinAgeDays).ToUnixTimeSeconds() : long.MaxValue;
        bool filtered = r.MinAgeDays > 0 || r.OwnFilesOnly, recycle = Settings.RecycleDeletes;
        long freed = 0;
        foreach (var (p, program) in r.Resolved)
        {
            if (running != null && IsRunning(program, running))
            {
                // Linux would happily delete files a running browser is using, so leave them alone
                if (skipped != null && !skipped.Contains(program)) skipped.Add(program);
                continue;
            }
            if (!Native.Stat(p, out var st) || st.IsLink) continue;
            int f = 0;
            if (recycle && !filtered) freed += ToTrash(st.IsDir ? Directory.GetFileSystemEntries(p) : new[] { p }, ref f);
            else if (st.IsDir) freed += Remover.Empty(p, cutoff, r.OwnFilesOnly, out f);
            else freed += Remover.Delete(p, out f);
            failed += f;
        }
        return freed;
    }

    static long ToTrash(string[] entries, ref int failed)
    {
        long moved = 0;
        foreach (var e in entries)
        {
            FastScanner.Measure(e, out long size, out _);
            try { Trash.Put(e); moved += size; } catch { failed++; }
        }
        return moved;
    }

    /// <summary>Cleans all chosen system rules with a single password prompt. Returns pkexec's or the shell's exit code.</summary>
    public static int CleanSystem(IEnumerable<JunkRule> rules, Action<string> log = null)
    {
        string script = string.Join("\n", rules.Where(r => r.NeedsAdmin).Select(r => r.RootScript()).Where(s => s.Length > 0));
        return script.Length == 0 ? 0 : Util.RunRoot(new[] { "/bin/sh", "-c", "PATH=/usr/sbin:/usr/bin:/sbin:/bin\n" + script + "\nexit 0" }, log);
    }
}
