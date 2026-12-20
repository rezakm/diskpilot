using System;
using System.Net;
using System.Text.RegularExpressions;

namespace DiskPilot.Core;

public sealed class UpdateInfo
{
    public bool Configured, Failed, Newer;
    public string Latest, Url, Error;
}

/// <summary>
/// Looks at the latest GitHub release of the project and compares its tag with this build's version.
/// Nothing is downloaded or installed: the user is only offered the release page.
/// </summary>
public static class Updates
{
    /// <summary>GitHub repository that publishes releases, as "owner/name". When empty, the update check is off.</summary>
    public const string Repo = "rezakm/diskpoilot";

    public static UpdateInfo Check()
    {
        var info = new UpdateInfo { Configured = Repo.Length > 0 };
        if (!info.Configured) return info;
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using var web = new WebClient();
            web.Headers[HttpRequestHeader.UserAgent] = "DiskPilot";
            web.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            string json = web.DownloadString("https://api.github.com/repos/" + Repo + "/releases/latest");

            string tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
            info.Url = Regex.Match(json, "\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+/releases/[^\"]+)\"").Groups[1].Value;
            info.Latest = tag.TrimStart('v', 'V');
            if (Version.TryParse(Pad(info.Latest), out var latest) && Version.TryParse(Pad(Contact.Version), out var mine))
                info.Newer = latest > mine;
            else info.Failed = true;
        }
        catch (Exception ex)
        {
            info.Failed = true;
            info.Error = ex.Message;
        }
        return info;
    }

    // "1.2" and "1.2.0" must compare as equal
    static string Pad(string v)
    {
        var parts = v.Split('.');
        return parts.Length >= 3 ? v : parts.Length == 2 ? v + ".0" : v + ".0.0";
    }
}
