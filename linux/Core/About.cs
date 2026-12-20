using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace DiskPilot.Core;

/// <summary>Author contact. The address is never shown in the UI and is stored encoded, not as plain text.</summary>
public static class Contact
{
    public const string Author = "Reza Kane";
    public const string Repo = "rezakm/diskpilot";
    public const string RepoUrl = "https://github.com/" + Repo;
    public const string License = "GNU GPL v3.0";
    public const string LicenseUrl = RepoUrl + "/blob/main/LICENSE";

    public static string Address()
    {
        var data = Convert.FromBase64String("LC5rbmpua2hraBo9NzszNnQ5NTc=");
        for (int i = 0; i < data.Length; i++) data[i] ^= 0x5A;
        return Encoding.UTF8.GetString(data);
    }

    public static string Version
    {
        get { var v = Assembly.GetExecutingAssembly().GetName().Version!; return v.Major + "." + v.Minor + "." + v.Build; }
    }

    static string System
    {
        get
        {
            try { return File.ReadLines("/etc/os-release").First(l => l.StartsWith("PRETTY_NAME=", StringComparison.Ordinal))[12..].Trim('"'); }
            catch { return "Linux"; }
        }
    }

    /// <summary>Opens the mail program with a pre-filled feedback message. Returns false if that is not possible.</summary>
    public static bool SendFeedback()
    {
        string body = "\n\n\n---\nDiskPilot " + Version + "\n" + System + ", " + Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") + "\n";
        return Util.Open("mailto:" + Address() + "?subject=" + Uri.EscapeDataString("DiskPilot " + Version + " - Feedback") + "&body=" + Uri.EscapeDataString(body));
    }
}

public sealed class UpdateInfo
{
    public bool Failed, Newer;
    public string Latest, Url;
}

/// <summary>Compares the latest GitHub release with this build. Nothing is downloaded: the user is only offered the release page.</summary>
public static class Updates
{
    public static async Task<UpdateInfo> Check()
    {
        try
        {
            using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            web.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("DiskPilot", Contact.Version));
            return Parse(await web.GetStringAsync("https://api.github.com/repos/" + Contact.Repo + "/releases/latest"), Contact.Version);
        }
        catch { return new UpdateInfo { Failed = true }; }
    }

    public static UpdateInfo Parse(string json, string mine)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var info = new UpdateInfo { Latest = r.GetProperty("tag_name").GetString()!.TrimStart('v', 'V'), Url = r.GetProperty("html_url").GetString() };
        if (!info.Url!.StartsWith("https://github.com/", StringComparison.Ordinal)) info.Url = Contact.RepoUrl + "/releases";
        // the project also publishes Windows-only releases, which are not updates for this edition
        bool linux = r.GetProperty("assets").EnumerateArray().Any(a => a.GetProperty("name").GetString() is { } n && (n.EndsWith(".AppImage") || n.EndsWith(".deb")));
        if (global::System.Version.TryParse(info.Latest, out var latest) && global::System.Version.TryParse(mine, out var current)) info.Newer = linux && latest > current;
        else info.Failed = true;
        return info;
    }
}

/// <summary>Only one copy runs per user; starting the program again brings the first window back.</summary>
public sealed class SingleInstance : IDisposable
{
    readonly string _path;
    Socket _listener;

    public SingleInstance(string path = null) { _path = path ?? Path.Combine(Dirs.Runtime, "diskpilot-" + Native.Uid + ".sock"); }

    /// <summary>True for the first copy. Otherwise the running copy has been asked to show itself.</summary>
    public bool Claim(Action show)
    {
        var address = new UnixDomainSocketEndPoint(_path);
        try
        {
            using var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            s.Connect(address);
            return false;
        }
        catch (SocketException) { /* nobody is listening: a file left by a crash may remain */ }

        try
        {
            File.Delete(_path);
            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(address);
            _listener.Listen(4);
            new Thread(() =>
            {
                while (true)
                {
                    try { _listener.Accept().Dispose(); }
                    catch { return; }
                    show();
                }
            }) { IsBackground = true }.Start();
        }
        catch { /* without the socket the app still works, only without this convenience */ }
        return true;
    }

    public void Dispose()
    {
        if (_listener == null) return;
        _listener.Dispose();
        _listener = null;
        try { File.Delete(_path); } catch { }
    }
}
