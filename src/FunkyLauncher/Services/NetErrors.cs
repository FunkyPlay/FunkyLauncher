// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.27 (bot #417, 03.12): "The SSL connection could not be established" reached the player as the bare .NET text.
/// A failed secure connection gets plain steps (date and time, VPN or HTTPS checking in the antivirus, try again);
/// the technical text goes under "Details" and into the launcher journal, so it is in the error report.
/// </summary>
public static class NetErrors
{
    private static readonly string[] SslWords =
    {
        "SSL connection could not be established", "secure channel", "SSL/TLS", "remote certificate",
        "RemoteCertificate", "AuthenticationException", "certificate is invalid", "certificate chain",
    };

    public static bool IsSsl(string? text) =>
        !string.IsNullOrEmpty(text) && SslWords.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>The whole chain of an error with its types, one line each: what support needs to see.</summary>
    public static string Describe(Exception ex)
    {
        var lines = new List<string>();
        for (var e = ex; e != null && lines.Count < 6; e = e.InnerException) lines.Add($"{e.GetType().Name}: {e.Message}");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The Windows user name out of a text that goes into the journal (and so into the error report).</summary>
    public static string Mask(string text)
    {
        var name = Environment.UserName;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home)) text = text.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return string.IsNullOrEmpty(name) || name.Length < 3 ? text : text.Replace(name, "<user>", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Writes the error to the journal and returns what the player sees: the SSL steps, or <paramref name="shown"/>.</summary>
    public static string Friendly(string shown, string raw, string where)
    {
        AppLog.Write($"{where} error: " + Mask(raw).Replace(Environment.NewLine, " | "));
        return IsSsl(raw) ? Loc.T("net.ssl") : shown;
    }
}
