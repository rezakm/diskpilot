using System;
using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace DiskPilot.Core;

/// <summary>Author contact. The address is never shown in the UI and is stored encoded, not as plain text.</summary>
public static class Contact
{
    public const string Author = "Reza Kane";
    public const string RepoUrl = "https://github.com/" + Updates.Repo;
    public const string License = "GNU GPL v3.0";
    public const string LicenseUrl = RepoUrl + "/blob/main/LICENSE";

    static string Address()
    {
        var data = Convert.FromBase64String("LC5rbmpua2hraBo9NzszNnQ5NTc=");
        for (int i = 0; i < data.Length; i++) data[i] ^= 0x5A;
        return Encoding.UTF8.GetString(data);
    }

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v.Major + "." + v.Minor + "." + v.Build;
        }
    }

    /// <summary>Opens the user's mail program with a pre-filled feedback message. Returns false if no mail program is available.</summary>
    public static bool SendFeedback()
    {
        string subject = "DiskPilot " + Version + " - Feedback";
        string body = "\n\n\n---\nDiskPilot " + Version + "\n" + Environment.OSVersion.VersionString + "\n";
        try
        {
            Process.Start(new ProcessStartInfo("mailto:" + Address() + "?subject=" + Uri.EscapeDataString(subject) + "&body=" + Uri.EscapeDataString(body))
            {
                UseShellExecute = true,
            });
            return true;
        }
        catch { return false; }
    }

    public static void CopyAddress() => System.Windows.Clipboard.SetText(Address());
}