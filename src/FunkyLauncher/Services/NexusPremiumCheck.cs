using System.IO;
using System.Text.Json;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>What the Nexus login Wabbajack downloads with can do.</summary>
public enum NexusPremium { Unknown, Yes, No, Failed, Expired }

/// <summary>
/// (variant "в",
/// ): right after the player logs in, and when they press Install, the launcher downloads ONE small file of the
/// modlist through Wabbajack (the same download the install would do; the file stays in the downloads folder and the
/// install uses it). Wabbajack's own answer tells whether this login downloads by itself (Premium) or not.
/// our conditions: only after the player's click, one file, the result is remembered and never repeated in the
/// background; "no Premium" only on Wabbajack's "Premium is required", any other failure is "could not check".
/// Nothing is read from the Wabbajack login itself (only the file's time, to know a new login), no web page is read.
/// </summary>
public static class NexusPremiumCheck
{
    private sealed class Saved
    {
        public long Login { get; set; }
        public NexusPremium Result { get; set; }
        public DateTime At { get; set; }
    }

    private static string FilePath => Path.Combine(AppConfig.DataDir, "nexus-premium.json");

    /// <summary>The login file's time: a new login (or a re-login) gives a new one, so an old result is not used for it.</summary>
    private static long LoginStamp()
    {
        try { var f = new FileInfo(WabbajackService.NexusLoginFile); return f.Exists ? f.LastWriteTimeUtc.Ticks ^ f.Length : 0; }
        catch { return 0; }
    }

    private static Saved? Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath)) : null; }
        catch { return null; }
    }

    /// <summary>The remembered result for the current login: Yes / No, or Unknown (not checked, or the login changed).</summary>
    public static NexusPremium Current
    {
        get
        {
            if (!WabbajackService.IsNexusLoggedIn) return NexusPremium.Unknown;
            var s = Load();
            return s != null && s.Login == LoginStamp() && s.Result is NexusPremium.Yes or NexusPremium.No ? s.Result : NexusPremium.Unknown;
        }
    }

    /// <summary>Remember a result for the current login (only Yes / No: "could not check" is never remembered).</summary>
    internal static void Remember(NexusPremium r)
    {
        if (r is not (NexusPremium.Yes or NexusPremium.No) || !WabbajackService.IsNexusLoggedIn) return;
        if (Current == r) return;
        try
        {
            SafeFile.CreateDir(AppConfig.DataDir);
            SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(new Saved { Login = LoginStamp(), Result = r, At = DateTime.UtcNow }));
            AppLog.Write($"Nexus login check: {(r == NexusPremium.Yes ? "downloads by itself (Premium)" : "Premium is required (no Premium)")}");
        }
        catch (Exception e) { AppLog.Write("Nexus login check: could not save the result: " + e.Message); }
        Changed?.Invoke();
    }

    /// <summary>The remembered result changed (the side panel shows it).</summary>
    public static event Action? Changed;

    /// <summary>The file the check downloads: the smallest Nexus file of the modlist's main list that is not downloaded yet.</summary>
    internal static AddonMod? Probe(Settings s, Modlist ml)
    {
        if (!Mo2Profile.IsNexusList(ml) || Addons.Base(ml.Id) is not { } main) return null;
        var downloads = s.DownloadsDir(ml);
        lock (AddonService.UnknownGames)
            return main.Mods
                .Where(x => !x.Blocked && x.Nexus.ModId > 0 && x.Nexus.FileId > 0 && string.IsNullOrEmpty(x.Url) && string.IsNullOrEmpty(x.Embedded)
                    && x.Archive.Size > 0 && x.Archive.Nexus == null && !string.IsNullOrEmpty(x.Archive.LocalFileName)
                    && !AddonService.UnknownGames.Contains(x.Nexus.Game)
                    && !ManualQueue.IsPresent(downloads, x.Archive.LocalFileName, x.Archive.Size))
                .OrderBy(x => x.Archive.Size)
                .FirstOrDefault();
    }

    /// <summary>
    /// The check itself: one try of one file, no pauses, no repeats. Yes / No are remembered; Failed is not (the next
    /// click checks again). Unknown: nothing to check (not a Nexus-list modlist, no login, every file already downloaded).
    /// </summary>
    public static async Task<NexusPremium> CheckAsync(Settings s, Modlist ml, CancellationToken token)
    {
        if (!WabbajackService.IsNexusLoggedIn || !Mo2Profile.IsNexusList(ml)) return NexusPremium.Unknown;
        if (Current is NexusPremium.Yes or NexusPremium.No) return Current;
        try
        {
            if (!await Addons.EnsureListsAsync(ml.Id, token)) return NexusPremium.Failed;
            if (WabbajackService.FindCli() == null) await WabbajackService.DownloadAsync(new Progress<int>(_ => { }), token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { AppLog.Write("Nexus login check: not ready: " + e.Message); return NexusPremium.Failed; }
        if (Probe(s, ml) is not { } x) return NexusPremium.Unknown;
        var archive = Path.Combine(s.DownloadsDir(ml), x.Archive.LocalFileName);
        AppLog.Write($"Nexus login check: one file {x.Nexus.ModId}/{x.Nexus.FileId} ({x.Archive.Size} bytes)");
        var kind = await AddonService.TryOnceAsync(x, archive, token);
        var r = kind switch
        {
            // a whole file came (even another one than the list expects): the login downloads by itself
            AddonService.CliResult.Ok or AddonService.CliResult.WrongFile => NexusPremium.Yes,
            AddonService.CliResult.NeedsPremium => NexusPremium.No,
            AddonService.CliResult.LoginExpired => NexusPremium.Expired, // stage 1: 401, a new login is needed (not remembered)
            _ => NexusPremium.Failed,
        };
        if (r is NexusPremium.Failed or NexusPremium.Expired) AppLog.Write($"Nexus login check: could not check ({kind})");
        Remember(r);
        return r;
    }

    /// <summary>A re-login: the old result is not for it (the stamp would tell too; this is for a login file rewritten in the same second).</summary>
    public static void Forget()
    {
        try { if (File.Exists(FilePath)) SafeFile.Delete(FilePath); } catch { }
        Changed?.Invoke();
    }
}
