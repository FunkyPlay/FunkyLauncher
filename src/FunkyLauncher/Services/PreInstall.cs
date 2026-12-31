// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Net.Http;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// Stage 1 of the stable launcher plan: what is checked before "Install" instead of
/// failing in the middle of it. The review of 30 versions found 19 places where a problem showed up only mid-install.
/// </summary>
public static class PreInstall
{
    /// <summary>The Nexus API Wabbajack downloads through. Any answer (even 401 without a key) means it is reachable;
    /// no page is read. Tests point it at a local port.</summary>
    internal static string NexusUrl = "https://api.nexusmods.com/";
    internal static TimeSpan NexusTimeout = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Item 3: a short check of the connection to Nexus, on the player's click on "Install" (two tries of 8 s), instead of
    /// about 8.5 minutes of pauses on the first file. True = Nexus answered.
    /// </summary>
    public static async Task<bool> NexusReachableAsync(CancellationToken token)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var http = new HttpClient { Timeout = NexusTimeout };
                using var req = new HttpRequestMessage(HttpMethod.Head, NexusUrl);
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token);
                return true; // any status code: the server is there
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex) { AppLog.Write($"Nexus connection check, try {attempt}: {ex.GetType().Name}: {ReportMask.Text(ex.Message)}"); }
        }
        return false;
    }

    /// <summary>Folders found writable in this launcher run (a failure is tried again every time).</summary>
    private static readonly HashSet<string> Writable = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Item 4: a test file written and deleted in the folder (or the nearest folder that exists: nothing is created).
    /// Null = it can be written; otherwise Windows' reason (no rights, Defender's protected folders, a read-only drive).
    /// </summary>
    public static string? CannotWrite(string dir)
    {
        string? d;
        try { d = Path.GetFullPath(dir); } catch (Exception ex) { return ex.Message; }
        while (d != null && !Directory.Exists(d)) d = Path.GetDirectoryName(d);
        if (d == null) return null; // a drive that is not there: the folder check says so
        // a test launcher's closed folder (the game, whose loader files are already right) is not probed: the probe is a
        // write itself, its refusal looked like a game folder without rights and stopped the install
        if (SafeFile.KeptOut(d)) { AppLog.Write($"write test: {ReportMask.Text(d)}: closed for this test, not tried"); return null; }
        // the shots mode writes nothing outside its test folder (sandbox): a folder there is not probed, as for a player
        // whose folders are fine; the picture shows the screen, not this PC's rights
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX") == "1" && FunkyLauncher.Core.DevShots.On) return null;
        lock (Writable) if (Writable.Contains(d)) return null;
        // (a player's log): a refusal may be over in a moment (an antivirus looking at the new file), so three tries
        string? why = null;
        for (var i = 1; i <= 3; i++)
        {
            if (i > 1) Thread.Sleep(RetryPause);
            why = TryWrite(d, i);
            if (why == null) return null;
        }
        return why;
    }

    internal static TimeSpan RetryPause = TimeSpan.FromMilliseconds(400);

    private static string? TryWrite(string d, int attempt)
    {
        var f = Path.Combine(d, $"funky-write-test-{Guid.NewGuid():N}.tmp");
        try
        {
            SafeFile.WriteAllBytes(f, new byte[] { 1 });
            SafeFile.Delete(f);
            // (a player's report): a folder may take files and refuse new folders; the install starts with "downloads" in it
            SafeFile.CreateDir(f);
            SafeFile.DeleteDir(f, false);
            lock (Writable) Writable.Add(d);
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            try { if (File.Exists(f)) SafeFile.Delete(f); else if (Directory.Exists(f)) SafeFile.DeleteDir(f, false); } catch { }
            AppLog.Write($"write test, try {attempt}: {ReportMask.Text(d)}: {ex.GetType().Name}: {ReportMask.Text(ex.Message)}");
            return FunkyLauncher.Core.PlayerError.Reason(ex); // the player's language, not Windows' English
        }
    }

    /// <summary>Item 4: FAT32 takes no file over 4 GB (some mod archives are bigger).</summary>
    public static bool IsFat32(string dir)
    {
        try { return string.Equals(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).DriveFormat, "FAT32", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
}
