// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.27: "The SSL connection could not be established" reached the player as the bare .NET text.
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

    // 0.1.29: the network or the server did not answer in time — worth one more try
    private static readonly string[] NoAnswerWords =
    {
        "HttpClient.Timeout", "timed out", "The operation has timed out", "No such host", "connection was reset",
        "forcibly closed", "response ended prematurely", "Unable to read data from the transport connection",
        "no answer for ", "no data for ", "the connection closed at ", // our own Downloader's words
        "Too Many Requests", "Bad Gateway", "Service Unavailable", "Gateway Timeout",
    };

    public static bool IsNoAnswer(string? text) =>
        !string.IsNullOrEmpty(text) && !IsSsl(text) && NoAnswerWords.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>A failure of the network or of the server (time-out, broken connection, 429/5xx), not of the file itself.</summary>
    public static bool IsNetwork(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is TaskCanceledException or TimeoutException or IOException or System.Net.Sockets.SocketException) return true;
            if (e is System.Net.Http.HttpRequestException h)
                return h.StatusCode is null || (int)h.StatusCode.Value == 429 || (int)h.StatusCode.Value >= 500;
        }
        return false;
    }

    /// <summary>The whole chain of an error with its types, one line each: what support needs to see.</summary>
    public static string Describe(Exception ex)
    {
        var lines = new List<string>();
        for (var e = ex; e != null && lines.Count < 6; e = e.InnerException) lines.Add($"{e.GetType().Name}: {e.Message}");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The Windows user name out of a text that goes into the journal (and so into the error report).</summary>
    public static string Mask(string text) => ReportMask.Text(text);

    /// <summary>Writes the error to the journal and returns what the player sees: the SSL steps, or <paramref name="shown"/>.</summary>
    public static string Friendly(string shown, string raw, string where)
    {
        AppLog.Write($"{where} error: " + Mask(raw).Replace(Environment.NewLine, " | "));
        return IsSsl(raw) ? Loc.T("net.ssl") : IsNoAnswer(raw) ? Loc.T("net.noanswer") : shown;
    }
}
