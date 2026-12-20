using DiskPilot.Core;

[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace DiskPilot.Tests;

/// <summary>
/// A made-up home folder. Every test points HOME and the XDG variables at it, so nothing of the person who runs
/// the tests is ever read as settings, cleaned or moved.
/// </summary>
public sealed class Sandbox : IDisposable
{
    public readonly string Root, Home;
    /// <summary>A folder on a different file system (shared memory), standing in for a second drive.</summary>
    public readonly string OtherDrive;

    static readonly string[] Names = { "HOME", "XDG_CACHE_HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CONFIG_DIRS", "XDG_CURRENT_DESKTOP" };
    readonly Dictionary<string, string> _saved = Names.ToDictionary(n => n, Environment.GetEnvironmentVariable);

    public Sandbox()
    {
        string id = Guid.NewGuid().ToString("N")[..8];
        Root = Path.Combine(AppContext.BaseDirectory, "sandbox", id);
        Home = Path.Combine(Root, "home");
        OtherDrive = "/dev/shm/diskpilot-test-" + id;
        Directory.CreateDirectory(Home);
        Directory.CreateDirectory(OtherDrive);
        foreach (var n in Names) Environment.SetEnvironmentVariable(n, null);
        Environment.SetEnvironmentVariable("HOME", Home);
        Environment.SetEnvironmentVariable("XDG_CONFIG_DIRS", Path.Combine(Root, "etc-xdg"));
        if (Dirs.Home != Home || !Dirs.Cache.StartsWith(Home)) throw new InvalidOperationException("sandbox is not active");
    }

    /// <summary>Creates a file below the home folder, filled with a repeating pattern that depends on the seed.</summary>
    public string File(string path, int kilobytes = 1, int seed = 0, int daysOld = 0)
    {
        string full = path.StartsWith('/') ? path : Path.Combine(Home, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var data = new byte[kilobytes * 1024];
        new Random(seed).NextBytes(data);
        System.IO.File.WriteAllBytes(full, data);
        if (daysOld > 0) System.IO.File.SetLastWriteTimeUtc(full, DateTime.UtcNow.AddDays(-daysOld));
        return full;
    }

    public bool Exists(string path) => Path.Exists(Path.Combine(Home, path));

    public void Dispose()
    {
        foreach (var (n, v) in _saved) Environment.SetEnvironmentVariable(n, v);
        foreach (var d in new[] { Root, OtherDrive })
            if (Directory.Exists(d)) Remover.Delete(d, out _);
    }
}
