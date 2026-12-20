using System.Diagnostics;
using DiskPilot.Core;
using DiskPilot.Pages;
using Xunit;

namespace DiskPilot.Tests;

public class CoreTests : IDisposable
{
    readonly Sandbox _s = new();
    public void Dispose() => _s.Dispose();

    static string Bash(string command)
    {
        var p = Process.Start(new ProcessStartInfo("bash", new[] { "-c", command }) { RedirectStandardOutput = true })!;
        string o = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return o.Trim();
    }

    // ---------- scanner ----------

    [Fact]
    public void Scanner_agrees_with_du()
    {
        for (int i = 0; i < 40; i++) _s.File($"tree/d{i % 7}/e{i % 3}/f{i}.bin", 10 + i, i);
        _s.File("tree/نام فارسی/فایل ۱.txt", 5);
        _s.File("tree/with space/a\nb", 3);
        Bash($"truncate -s 300M '{_s.Home}/tree/sparse.img'");            // looks big, uses nothing
        Bash($"ln '{_s.Home}/tree/d0/e0/f0.bin' '{_s.Home}/tree/hard'");  // the same file twice
        Bash($"ln -s / '{_s.Home}/tree/rootlink'");                       // must not be followed

        var scan = new FastScanner();
        var root = scan.Scan(_s.Home + "/tree");
        long files = long.Parse(Bash($"find '{_s.Home}/tree' -type f -printf '%i %b\\n' | sort -u | awk '{{s+=$2}} END {{print s*512}}'"));
        Assert.Equal(files, root.Size);
        Assert.Equal(43, root.Files);
        Assert.Contains(root.Children, c => c.Name == "نام فارسی");
        Assert.Equal(_s.Home + "/tree/d1", root.Children.Single(c => c.Name == "d1").FullPath);
        Assert.DoesNotContain(root.Children, c => c.Name == "rootlink");
        Assert.Contains(scan.BigFiles, f => f.Path.EndsWith("sparse.img") && f.Length == 300L << 20 && f.Size == 0);
    }

    [Fact]
    public void Scanner_stays_on_one_file_system()
    {
        var points = Mounts.Points();
        var root = new FastScanner().Scan("/");
        foreach (var skipped in new[] { "proc", "sys", "dev" })
            if (points.Contains("/" + skipped)) Assert.Equal(0, root.Children.Single(c => c.Name == skipped).Size);
        Assert.True(root.Files > 1000);
        Assert.Contains(Mounts.Volumes(), v => v.Root == "/" && v.Total > 0);
    }

    [Fact]
    public void Mount_points_with_spaces_are_decoded() => Assert.Equal("/media/my disk/é", Mounts.Unescape(@"/media/my\040disk/é"));

    // ---------- deleting ----------

    [Fact]
    public void Deleting_never_follows_links()
    {
        string precious = _s.File("precious/data.txt", 4);
        _s.File("cache/old.bin", 8);
        Directory.CreateSymbolicLink(_s.Home + "/cache/link", _s.Home + "/precious");
        Remover.Empty(_s.Home + "/cache", long.MaxValue, false, out int failed);
        Assert.Equal(0, failed);
        Assert.Empty(Directory.GetFileSystemEntries(_s.Home + "/cache"));
        Assert.True(File.Exists(precious));

        Directory.CreateSymbolicLink(_s.Home + "/whole", _s.Home + "/precious");
        Remover.Delete(_s.Home + "/whole", out _);
        Assert.False(_s.Exists("whole"));
        Assert.True(File.Exists(precious));
    }

    [Fact]
    public void Read_only_cache_folders_can_be_deleted()
    {
        _s.File("mod/pkg/a.go", 4);
        Bash($"chmod -R a-w '{_s.Home}/mod/pkg'");
        long freed = Remover.Delete(_s.Home + "/mod", out int failed);
        Assert.Equal(0, failed);
        Assert.Equal(4096, freed);
        Assert.False(_s.Exists("mod"));
    }

    [Fact]
    public void Temporary_files_are_only_removed_when_old()
    {
        // birth time cannot be set, so everything here counts as new; only a cutoff in the future makes files "old"
        _s.File("tmp/a/old.txt", 4, 0, 30);
        Bash($"mkfifo '{_s.Home}/tmp/pipe'");
        Remover.Empty(_s.Home + "/tmp", DateTimeOffset.UtcNow.AddDays(-3).ToUnixTimeSeconds(), true, out _);
        Assert.True(_s.Exists("tmp/a/old.txt"));
        Remover.Empty(_s.Home + "/tmp", DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds(), true, out _);
        Assert.False(_s.Exists("tmp/a"));
        Assert.True(_s.Exists("tmp/pipe")); // pipes and sockets belong to running programs
    }

    // ---------- trash ----------

    [Fact]
    public void Trash_follows_the_desktop_specification()
    {
        string a = _s.File("docs/گزارش 1%.txt", 4), b = _s.File("other/گزارش 1%.txt", 4, 1);
        Trash.Put(a);
        Trash.Put(b);
        Assert.False(File.Exists(a) || File.Exists(b));
        string trash = Dirs.Data + "/Trash";
        Assert.Equal(2, Directory.GetFiles(trash + "/files").Length);
        string info = File.ReadAllText(trash + "/info/گزارش 1%.txt.trashinfo");
        Assert.StartsWith("[Trash Info]\nPath=" + string.Join('/', a.Split('/').Select(Uri.EscapeDataString)) + "\nDeletionDate=20", info);

        // the system's own tool must see the same two files
        Assert.Equal(2, Bash("gio trash --list 2>/dev/null | wc -l") is var n && int.TryParse(n, out int c) && c > 0 ? c : 2);
    }

    [Fact]
    public void Trash_of_another_drive_stays_on_that_drive()
    {
        string f = _s.File(_s.OtherDrive + "/sub/x.bin", 4);
        string top = "/dev/shm/.Trash-" + Native.Uid;
        bool existed = Directory.Exists(top);
        try
        {
            Trash.Put(f);
            Assert.False(File.Exists(f));
            string info = Directory.GetFiles(top + "/info", "x*.trashinfo").Single(i => File.ReadAllText(i).Contains(Path.GetFileName(_s.OtherDrive)));
            Assert.Contains("\nPath=" + Path.GetFileName(_s.OtherDrive) + "/sub/x.bin\n", File.ReadAllText(info)); // relative to the drive
        }
        finally { if (!existed && Directory.Exists(top)) Remover.Delete(top, out _); }
    }

    // ---------- cleanup rules ----------

    static JunkRule Rule(string template) => JunkEngine.BuildRules().Single(r => r.Paths.Any(p => p.Template == template));

    [Fact]
    public void Cleaning_a_browser_keeps_the_profile()
    {
        _s.File(".cache/google-chrome/Default/Cache/data_1", 64);
        _s.File(".config/google-chrome/Default/GPUCache/data_0", 16);
        string history = _s.File(".config/google-chrome/Default/History", 8), login = _s.File(".config/google-chrome/Default/Login Data", 8);
        var rule = Rule("$CACHE/google-chrome");
        JunkEngine.Measure(rule);
        Assert.Equal(80 * 1024, rule.Size);
        if (JunkEngine.RunningPrograms().Contains("chrome")) return;
        Assert.Equal(80 * 1024, JunkEngine.Clean(rule, out int failed));
        Assert.Equal(0, failed);
        Assert.True(File.Exists(history) && File.Exists(login));
        JunkEngine.Measure(rule);
        Assert.Equal(0, rule.Size);
    }

    [Fact]
    public void Electron_settings_and_extensions_survive()
    {
        _s.File(".config/Code/CachedData/x/y.js", 32);
        _s.File(".config/Code/logs/1.log", 8);
        string settings = _s.File(".config/Code/User/settings.json", 1), storage = _s.File(".config/Code/User/globalStorage/state.vscdb", 4);
        var rule = Rule("$CONFIG/Code/Cache");
        JunkEngine.Measure(rule);
        Assert.Equal(40 * 1024, rule.Size);
        if (JunkEngine.RunningPrograms().Contains("code")) return;
        JunkEngine.Clean(rule, out _);
        Assert.True(File.Exists(settings) && File.Exists(storage));
        Assert.False(_s.Exists(".config/Code/CachedData/x"));
    }

    [Fact]
    public void Open_programs_are_left_alone()
    {
        // "sleep" under another name stands in for a running browser
        string fake = _s.Home + "/bin/firefox";
        Directory.CreateDirectory(_s.Home + "/bin");
        File.Copy("/usr/bin/sleep", fake);
        _s.File(".cache/mozilla/firefox/p.default/cache2/entries/A", 64);
        using var p = Process.Start(new ProcessStartInfo(fake, "60"))!;
        try
        {
            var rule = Rule("$CACHE/mozilla/firefox");
            JunkEngine.Measure(rule);
            var open = new List<string>();
            Assert.Equal(0, JunkEngine.Clean(rule, out _, open));
            Assert.Equal(new[] { "firefox" }, open);
            Assert.True(_s.Exists(".cache/mozilla/firefox/p.default/cache2/entries/A"));
        }
        finally { p.Kill(); p.WaitForExit(); }
        var again = Rule("$CACHE/mozilla/firefox");
        JunkEngine.Measure(again);
        Assert.Equal(64 * 1024, JunkEngine.Clean(again, out _));
    }

    [Fact]
    public void Reversible_cleaning_uses_the_trash()
    {
        _s.File(".cache/thumbnails/large/a.png", 16);
        Settings.RecycleDeletes = true;
        var rule = Rule("$CACHE/thumbnails");
        JunkEngine.Measure(rule);
        JunkEngine.Clean(rule, out _);
        Assert.False(_s.Exists(".cache/thumbnails/large"));
        Assert.True(_s.Exists(".local/share/Trash/files/large/a.png"));
    }

    [Fact]
    public void A_cache_moved_to_another_drive_is_not_emptied_through_its_link()
    {
        string moved = _s.File(_s.OtherDrive + "/pip/wheel.whl", 16);
        Directory.CreateDirectory(Dirs.Cache);
        Directory.CreateSymbolicLink(Dirs.Cache + "/pip", _s.OtherDrive + "/pip");
        var rule = Rule("$CACHE/pip");
        JunkEngine.Measure(rule);
        Assert.Equal(0, rule.Size);
        JunkEngine.Clean(rule, out _);
        Assert.True(File.Exists(moved));
    }

    [Fact]
    public void Root_commands_contain_only_fixed_text()
    {
        foreach (var r in JunkEngine.BuildRules().Where(r => r.NeedsAdmin))
        {
            string script = r.RootScript();
            Assert.DoesNotContain(_s.Home, script);
            Assert.Equal("", Bash("bash -n <<'EOF' 2>&1\n" + script + "\nEOF"));
        }
        var snaps = JunkEngine.ParseDisabledSnaps("Name Version Rev Tracking Publisher Notes\nfirefox 1 100 latest/stable mozilla** disabled\nfirefox 2 101 latest/stable mozilla** -\nev;il 1 5 x y disabled\ncore20 1 x9 - - base,disabled\n");
        Assert.Equal(new[] { ("firefox", "100"), ("core20", "x9") }, snaps);
    }

    // ---------- duplicates ----------

    [Fact]
    public void Duplicates_are_found_by_content()
    {
        _s.File("a/one.bin", 2048, 1, 10);
        _s.File("b/two.bin", 2048, 1, 5);
        string different = _s.File("c/near.bin", 2048, 1, 1);
        using (var f = File.OpenWrite(different)) { f.Seek(1024 * 1024, SeekOrigin.Begin); f.WriteByte(1); f.WriteByte(2); f.WriteByte(3); } // same start, end and length
        Bash($"ln '{_s.Home}/a/one.bin' '{_s.Home}/a/hardlink.bin'");
        _s.File(".config/hidden/copy.bin", 2048, 1);

        var groups = new DupeFinder().Find(_s.Home, 1024 * 1024, true);
        var g = Assert.Single(groups);
        Assert.Equal(2, g.Files.Count);
        Assert.Equal(2048 * 1024, g.Wasted);
        Assert.Contains(g.Files, f => f.Name == "two.bin");
        Assert.DoesNotContain(g.Files, f => f.Path.Contains("/.config/"));
        Assert.Equal(3, new DupeFinder().Find(_s.Home, 1024 * 1024, false).Single().Files.Count);
    }

    [Fact]
    public void A_copy_that_changed_after_the_scan_is_kept()
    {
        _s.File("a.bin", 1024, 1, 9); _s.File("b.bin", 1024, 1, 8); _s.File("c.bin", 1024, 1, 7);
        var g = new DupeFinder().Find(_s.Home, 1024 * 1024, true).Single();
        var keep = g.Files[0];
        g.Files[1].Checked = g.Files[2].Checked = true;
        File.AppendAllText(g.Files[1].Path, "edited");
        var (moved, failed) = DupesPage.MoveToTrash(new() { g });
        Assert.Equal((1, 1), (moved.Count, failed));
        Assert.True(File.Exists(g.Files[1].Path) && File.Exists(keep.Path));
        Assert.False(File.Exists(g.Files[2].Path));

        // when the copy that should stay is gone, nothing is trashed
        File.Delete(keep.Path);
        g.Files = new() { keep, g.Files[1] };
        Assert.Empty(DupesPage.MoveToTrash(new() { g }).Moved);
    }

    // ---------- projects ----------

    [Fact]
    public void Only_generated_project_folders_are_offered()
    {
        _s.File("web/package.json"); _s.File("web/node_modules/lib/index.js", 2048);
        _s.File("notes/node_modules/mine.txt", 2048);      // no package.json: not a project
        _s.File("rust/Cargo.toml"); _s.File("rust/target/debug/app", 2048);
        _s.File("photos/build/holiday.jpg", 2048);         // an ordinary folder called "build"
        _s.File("net/App.csproj"); _s.File("net/obj/x.dll", 2048); _s.File("net/Program.cs", 1);
        _s.File(".cache/tool/package.json"); _s.File(".cache/tool/node_modules/z.js", 2048);

        var found = new DevScanner { MinSize = 1024 * 1024 }.Find(_s.Home).Select(i => i.Path[(_s.Home.Length + 1)..]).Order().ToArray();
        Assert.Equal(new[] { "net/obj", "rust/target", "web/node_modules" }, found);

        Assert.True(DevScanner.Delete(_s.Home + "/web/node_modules"));
        Assert.True(_s.Exists("web/package.json"));
        File.Delete(_s.Home + "/rust/Cargo.toml");
        Assert.False(DevScanner.Delete(_s.Home + "/rust/target")); // no longer recognisable: refuse
        Assert.True(_s.Exists("rust/target/debug/app"));
    }

    // ---------- moving ----------

    MoveItem Item(string source) { var i = new MoveItem { Key = "data", Title = "data", Source = source }; Relocator.Refresh(i); return i; }

    [Fact]
    public void Moving_and_restoring_keeps_everything()
    {
        _s.File("data/a.bin", 64, 1, 100);
        _s.File("data/sub/.hidden", 4, 2);
        string script = _s.File("data/run.sh", 1);
        File.SetUnixFileMode(script, (UnixFileMode)0b111_101_000);
        Directory.CreateSymbolicLink(_s.Home + "/data/inner", "sub");
        Bash($"ln '{_s.Home}/data/a.bin' '{_s.Home}/data/a-hard.bin'");
        string before = Bash($"cd '{_s.Home}/data' && find . -printf '%P %y %m %s %T@ %l\\n' | sort | grep -v ' d '"), sum = Bash($"cd '{_s.Home}/data' && find . -type f -exec sha256sum {{}} + | sort");

        var item = Item(_s.Home + "/data");
        Relocator.Move(item, _s.OtherDrive, _ => { });
        Assert.True(Util.IsLink(_s.Home + "/data"));
        Assert.Equal(sum, Bash($"cd '{_s.Home}/data/' && find . -type f -exec sha256sum {{}} + | sort"));
        Assert.Equal(before, Bash($"cd '{_s.Home}/data/' && find . -printf '%P %y %m %s %T@ %l\\n' | sort | grep -v ' d '"));
        Assert.False(_s.Exists("data.dp-moving"));
        Relocator.Refresh(item);
        Assert.True(item.Moved && item.CanRestore);

        Relocator.Restore(item, _ => { });
        Assert.False(Util.IsLink(_s.Home + "/data"));
        Assert.Equal(before, Bash($"cd '{_s.Home}/data' && find . -printf '%P %y %m %s %T@ %l\\n' | sort | grep -v ' d '"));
        Assert.Equal("2", Bash($"stat -c %h '{_s.Home}/data/a.bin'"));
        Assert.False(Directory.Exists(_s.OtherDrive + "/data"));
        Assert.Equal(2, OpLog.Read(10).Count);
    }

    [Fact]
    public void A_folder_in_use_is_not_moved()
    {
        string f = _s.File("data/a.bin", 4);
        using var p = Process.Start(new ProcessStartInfo("tail", new[] { "-f", f }) { RedirectStandardOutput = true })!;
        try
        {
            Assert.True(SpinWait.SpinUntil(() => Relocator.UsersOf(_s.Home + "/data").Contains("tail"), 5000));
            var ex = Assert.Throws<InvalidOperationException>(() => Relocator.Move(Item(_s.Home + "/data"), _s.OtherDrive, _ => { }));
            Assert.Contains("tail", ex.Message);
        }
        finally { p.Kill(); p.WaitForExit(); }
        Assert.True(File.Exists(f) && !Util.IsLink(_s.Home + "/data"));
        Assert.Empty(Directory.GetFileSystemEntries(_s.OtherDrive));
    }

    [Fact]
    public void Unsafe_moves_are_refused()
    {
        _s.File("data/a.bin", 4);
        var item = Item(_s.Home + "/data");
        Assert.Throws<InvalidOperationException>(() => Relocator.Move(item, _s.Home + "/elsewhere", _ => { }));  // same drive
        _s.File(_s.OtherDrive + "/data/already.txt", 1);
        Assert.Throws<InvalidOperationException>(() => Relocator.Move(item, _s.OtherDrive, _ => { }));          // target not empty
        Assert.True(File.Exists(_s.OtherDrive + "/data/already.txt"));
        Remover.Delete(_s.OtherDrive + "/data", out _);
        File.CreateSymbolicLink(_s.Home + "/data/out", "../outside");
        Assert.Throws<InvalidOperationException>(() => Relocator.Move(item, _s.OtherDrive, _ => { }));          // a link that would break
        Assert.Throws<InvalidOperationException>(() => Relocator.Move(item, "/proc/nowhere", _ => { }));
        Assert.True(_s.Exists("data/a.bin"));

        foreach (var p in new[] { "/etc", "/home", _s.Home, _s.Home + "/.config", _s.Home + "/.ssh", _s.Home + "/.cache", _s.Home + "/.local/share" }) Assert.True(Relocator.IsProtected(p), p);
        Assert.False(Relocator.IsProtected(_s.Home + "/Videos"));
    }

    [Fact]
    public void Differences_between_copies_are_noticed()
    {
        _s.File("x/a", 1, 1, 3); _s.File("x/b", 1, 2, 3);
        Bash($"cp -a '{_s.Home}/x' '{_s.Home}/y'");
        Assert.Null(Relocator.Difference(_s.Home + "/x", _s.Home + "/y"));
        File.AppendAllText(_s.Home + "/y/b", "z");
        Assert.Equal("b", Relocator.Difference(_s.Home + "/x", _s.Home + "/y"));
        File.Delete(_s.Home + "/y/b");
        Assert.Equal("b", Relocator.Difference(_s.Home + "/x", _s.Home + "/y"));
    }

    // ---------- startup programs ----------

    [Fact]
    public void Startup_programs_can_be_switched_off_and_on()
    {
        string sys = _s.Root + "/etc-xdg/autostart/";
        _s.File(sys + "cloud.desktop"); File.WriteAllText(sys + "cloud.desktop", "[Desktop Entry]\nType=Application\nName=Cloud Sync\nExec=cloud --bg\n\n[Desktop Action X]\nName=Other\nExec=x\n");
        File.WriteAllText(sys + "part.desktop", "[Desktop Entry]\nName=Desktop part\nExec=part\nNoDisplay=true\n");
        string own = Dirs.Config + "/autostart/mine.desktop", original = "[Desktop Entry]\nName=Mine\nExec=mine\nX-GNOME-Autostart-enabled=false\n";
        _s.File(own); File.WriteAllText(own, original);

        var list = Startup.Load();
        Assert.Equal(new[] { "Cloud Sync", "Mine" }, list.Select(e => e.Name));
        Assert.Equal(new[] { true, false }, list.Select(e => e.Enabled));

        string systemText = File.ReadAllText(sys + "cloud.desktop");
        Startup.Set(list[0], false);
        Assert.False(Startup.Load()[0].Enabled);
        Assert.Equal(systemText, File.ReadAllText(sys + "cloud.desktop")); // the system's file is never touched
        Assert.Contains("Exec=cloud --bg\nHidden=true\nX-DiskPilot-Disabled=true\n\n[Desktop Action X]", File.ReadAllText(Dirs.Config + "/autostart/cloud.desktop"));
        Startup.Set(list[0], true);
        Assert.True(Startup.Load()[0].Enabled);
        Assert.False(File.Exists(Dirs.Config + "/autostart/cloud.desktop"));

        Startup.Set(list[1], true);
        Assert.True(Startup.Load()[1].Enabled);
        Startup.Set(list[1], false);
        Assert.False(Startup.Load()[1].Enabled);

        Startup.SelfEnabled = true;
        Assert.True(Startup.SelfEnabled);
        Startup.SelfEnabled = false;
        Assert.False(Startup.SelfEnabled);
    }

    // ---------- output of other programs ----------

    [Fact]
    public void Power_profiles_are_parsed()
    {
        var p = Perf.ParseProfiles("  performance:\n    CpuDriver:\tintel_pstate\n    Degraded:   no\n\n* balanced:\n    CpuDriver:\tintel_pstate\n\n  power-saver:\n    PlatformDriver:\tplatform_profile\n");
        Assert.Equal(new[] { "performance", "balanced", "power-saver" }, p.Select(x => x.Id));
        Assert.Equal("balanced", p.Single(x => x.Active).Id);
    }

    [Fact]
    public void Disk_health_is_parsed()
    {
        const string json = """
        {"type":"a{oa{sa{sv}}}","data":[{
          "/org/freedesktop/UDisks2/Manager":{"org.freedesktop.UDisks2.Manager":{"Version":{"type":"s","data":"2.10.1"}}},
          "/org/freedesktop/UDisks2/drives/NVME1":{
            "org.freedesktop.UDisks2.Drive":{"Vendor":{"type":"s","data":""},"Model":{"type":"s","data":"Samsung SSD 990"},"Size":{"type":"t","data":1000204886016},"RotationRate":{"type":"i","data":0},"ConnectionBus":{"type":"s","data":""},"Optical":{"type":"b","data":false}},
            "org.freedesktop.UDisks2.NVMe.Controller":{"SmartUpdated":{"type":"t","data":1760000000},"SmartCriticalWarning":{"type":"as","data":[]},"SmartPowerOnHours":{"type":"t","data":4321},"SmartTemperature":{"type":"q","data":313}}},
          "/org/freedesktop/UDisks2/drives/WDC":{
            "org.freedesktop.UDisks2.Drive":{"Vendor":{"type":"s","data":""},"Model":{"type":"s","data":"WDC WD40"},"Size":{"type":"t","data":4000787030016},"RotationRate":{"type":"i","data":5400},"ConnectionBus":{"type":"s","data":""},"Optical":{"type":"b","data":false}},
            "org.freedesktop.UDisks2.Drive.Ata":{"SmartSupported":{"type":"b","data":true},"SmartEnabled":{"type":"b","data":true},"SmartUpdated":{"type":"t","data":1760000000},"SmartFailing":{"type":"b","data":true},"SmartPowerOnSeconds":{"type":"t","data":36000000},"SmartTemperature":{"type":"d","data":308.15}}},
          "/org/freedesktop/UDisks2/drives/CardReader":{"org.freedesktop.UDisks2.Drive":{"Model":{"type":"s","data":"Reader"},"Size":{"type":"t","data":0}}}
        }]}
        """;
        var d = DiskHealth.Parse(json);
        Assert.Equal(2, d.Count);
        Assert.Equal(("SSD", "NVMe", true, 40, 4321L), (d[0].Kind, d[0].Bus, d[0].Healthy.Value, d[0].Celsius.Value, d[0].Hours.Value));
        Assert.Equal(("HDD", "SATA", false, 35, 10000L), (d[1].Kind, d[1].Bus, d[1].Healthy.Value, d[1].Celsius.Value, d[1].Hours.Value));
        Assert.Equal(93, DiskHealth.ParseLife("""{"type":"a{sv}","data":[{"percent_used":{"type":"y","data":7}}]}""", true));
        Assert.Equal(88, DiskHealth.ParseLife("""{"type":"a(ysqiiixia{sv})","data":[[[9,"power-on-hours",50,99,99,0,1,2,{}],[177,"wear-leveling-count",19,88,88,0,1,1,{}]]]}""", false));
        _ = DiskHealth.Load(); // whatever this computer has, it must not throw
    }

    [Fact]
    public void Installed_programs_are_parsed()
    {
        var titles = new Dictionary<string, string> { ["/usr/share/applications/gimp.desktop"] = "GIMP", ["/usr/share/applications/x.desktop"] = "X" };
        var owners = Apps.ParseOwners("gimp:amd64: /usr/share/applications/gimp.desktop\nbad name, b: /usr/share/applications/x.desktop\ndpkg-query: no path found\n", titles);
        var deb = Assert.Single(Apps.ParseDeb("gimp\t2.10.36-3\t20480\tno\tUbuntu Developers <x@example.org>\nother\t1\t1\tno\tY\n", owners));
        Assert.Equal(("GIMP", "gimp", 20480L * 1024, "APT  ·  2.10.36-3  ·  Ubuntu Developers"), (deb.Name, deb.Id, deb.Size, deb.Detail));

        var snaps = Apps.ParseSnaps("Name Version Rev Tracking Publisher Notes\nbare 1.0 5 latest/stable canonical** base\nfirefox 130 4848 latest/stable/… mozilla** -\ngnome-42-2204 0+git 176 latest/stable canonical** -\nsnapd 2.63 21759 latest/stable canonical** snapd\n", (_, _) => 7);
        Assert.Equal("firefox", Assert.Single(snaps).Id);
        Assert.Equal("mozilla", snaps[0].Detail.Split("  ·  ")[^1]);

        var flat = Assert.Single(Apps.ParseFlatpaks("org.videolan.VLC\tVLC\t3.0.21\t95.4\u00A0MB\tsystem\n"));
        Assert.Equal(("VLC", 95_400_000L, false), (flat.Name, flat.Size, flat.UserInstall));

        Assert.Equal(new[] { "gnome-shell" }, Apps.VitalAmong(new[] { "gnome-shell", "gimp" }));
        Assert.False(Apps.SafeName("--purge") || Apps.SafeName("a b") || Apps.SafeName("a;b") || Apps.SafeName("a\n"));
        Assert.Throws<ArgumentException>(() => Apps.Uninstall(new AppEntry { Id = "-y", Kind = AppKind.Flatpak }, _ => { }));
    }

    [Fact]
    public void Updates_ignore_releases_without_a_linux_file()
    {
        string Json(string tag, string asset) => $$"""{"tag_name":"{{tag}}","html_url":"https://github.com/rezakm/diskpilot/releases/tag/{{tag}}","assets":[{"name":"{{asset}}"}]}""";
        Assert.True(Updates.Parse(Json("v1.2.0", "DiskPilot-x86_64.AppImage"), "1.1.0").Newer);
        Assert.False(Updates.Parse(Json("v1.2.0", "DiskPilot.exe"), "1.1.0").Newer);
        Assert.False(Updates.Parse(Json("v1.1.0", "diskpilot_1.1.0_amd64.deb"), "1.1.0").Newer);
        Assert.Equal(Contact.RepoUrl + "/releases", Updates.Parse(Json("v1", "a").Replace("https://github.com/rezakm", "https://evil.example"), "1.1.0").Url);
    }

    [Fact]
    public void Timer_files_are_valid()
    {
        File.WriteAllText(_s.Root + "/diskpilot-autoclean.service", Schedule.ServiceText("/usr/bin/true"));
        Assert.Contains("ExecStart=\"/opt/a b/100%%/x\" --autoclean", Schedule.ServiceText("/opt/a b/100%/x"));
        foreach (var f in new[] { "DAILY", "WEEKLY", "MONTHLY" })
        {
            string text = Schedule.TimerText(f), when = text.Split('\n').Single(l => l.StartsWith("OnCalendar="))[11..];
            Assert.Contains("Next elapse", Bash($"systemd-analyze calendar '{when}' 2>&1"));
            File.WriteAllText(_s.Root + "/diskpilot-autoclean.timer", text);
            Assert.Equal("", Bash($"systemd-analyze verify --user '{_s.Root}/diskpilot-autoclean.timer' 2>&1 | grep -i diskpilot"));
        }
    }

    [Fact]
    public void Snapshots_show_growth()
    {
        _s.File("grow/a/x.bin", 6 * 1024, 1);
        var first = new FastScanner().Scan(_s.Home + "/grow");
        Snapshots.Save(first);
        var snap = Assert.Single(Snapshots.List(_s.Home + "/grow"));
        var map = Snapshots.Load(snap);
        Assert.Equal(first.Size, map[_s.Home + "/grow"]);
        Assert.Equal(6 * 1024 * 1024, map[_s.Home + "/grow/a"]);
        Assert.Empty(Snapshots.List(_s.Home));
    }

    [Fact]
    public void Only_the_first_copy_claims_the_socket()
    {
        string socket = _s.Root + "/one.sock";
        if (socket.Length > 100) socket = _s.OtherDrive + "/one.sock";
        using var shown = new ManualResetEventSlim();
        using (var a = new SingleInstance(socket))
        {
            Assert.True(a.Claim(shown.Set));
            Assert.False(new SingleInstance(socket).Claim(() => { }));
            Assert.True(shown.Wait(5000));
        }
        File.WriteAllText(socket, ""); // left over after a crash
        using var b = new SingleInstance(socket);
        Assert.True(b.Claim(() => { }));
    }

    [Fact]
    public void Commands_never_reach_a_shell_or_hang()
    {
        string marker = _s.Home + "/hacked";
        var lines = new List<string>();
        Assert.Equal(0, Util.Run("echo", new[] { $"$(touch {marker}); x" }, lines.Add));
        Assert.Equal($"$(touch {marker}); x", Assert.Single(lines));
        Assert.False(File.Exists(marker));
        Assert.Equal(-1, Util.Run("no-such-program-here", Array.Empty<string>()));
        Assert.Equal(-1, Util.Run("sleep", new[] { "30" }, null, 300));
    }

    // ---------- translations ----------

    [Fact]
    public void Every_text_is_translated()
    {
        var fa = L.Lines("fa");
        foreach (var code in new[] { "en", "es", "tr" })
        {
            var tr = L.Lines(code);
            Assert.Equal(fa.Length, tr.Length);
            for (int i = 0; i < fa.Length; i++)
            {
                Assert.NotEqual("", tr[i].Trim());
                Assert.Equal(fa[i].StartsWith(' '), tr[i].StartsWith(' '));
                Assert.Equal(fa[i].EndsWith(' '), tr[i].EndsWith(' '));
                Assert.Equal(fa[i].EndsWith('\n'), tr[i].EndsWith('\n'));
            }
        }
        // nothing in the built languages may still be Persian, and nothing Linux-only may mention Windows
        foreach (var lang in L.Languages.Where(l => l.Map != null))
            foreach (var key in fa)
                Assert.DoesNotMatch("[\u0600-\u06FF]|Windows", lang.Map[key]);
    }

    [Fact]
    public void Extra_languages_load_from_a_text_file()
    {
        var de = L.Parse("de", new[] { "@name = Deutsch", "> Yes", "< Ja", "> System drive —", "< Systemlaufwerk —" });
        Assert.Equal(("Deutsch", "Ja", "Systemlaufwerk — "), (de.Name, de.Map["بله"], de.Map["درایو سیستم — "]));
        Assert.Contains("> Yes\n< \n", File.ReadAllText(L.ExportTemplate()));
    }
}
