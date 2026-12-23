// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// the archives of a GTA V build whose download did not end (the launcher or the GTA
/// window closed in the middle) are downloaded on by themselves when the launcher opens. Only into the downloads folder: the game
/// folder is written only by the player's "Install". Not after "Pause", not while the game runs.
/// </summary>
public static class GtaBackground
{
    private static CancellationTokenSource? _cts;
    private static Task? _task;

    public static bool Running => _task is { IsCompleted: false };

    /// <summary>What the install state keeps for GTA V: the build, the version its plan was made with, the game folder.</summary>
    public static string Key(string to, int level, string game) => $"{to}|{level}|{game}";

    public static (string To, int Level, string Game)? Parse(string? key)
    {
        var p = key?.Split('|', 3);
        return p is { Length: 3 } && int.TryParse(p[1], out var level) ? (p[0], level, p[2]) : null;
    }

    /// <summary>At the launcher's start: an unfinished GTA V download goes on in the background, quietly; a note when it is done.</summary>
    public static void Start(Settings s, Modlist m, Action<string> done)
    {
        var (state, key) = InstallState.Of(s, m);
        if (state != InstallState.Run || Running) return;
        if (Parse(key) is not { } k || !Directory.Exists(k.Game)) { InstallState.Set(s, m, InstallState.Stopped, key); return; }
        if (GtaInstallService.GameRunning()) { AppLog.Write("gta: the game runs, its unfinished download waits"); return; }
        var downloads = s.DownloadsDir(m);
        GtaInstallService.Plan? plan;
        try { plan = GtaInstallService.PlanFor(s, k.Game, downloads, k.To, k.Level); }
        catch (Exception ex) { AppLog.Write("gta background: " + ex.Message); plan = null; }
        if (plan == null) { InstallState.Set(s, m, InstallState.Stopped, key); return; }
        AppLog.Write($"gta: the download of {k.To} did not end, it goes on by itself (the game folder waits for the button)");
        var cts = _cts = new CancellationTokenSource();
        _task = Run();
        async Task Run()
        {
            try
            {
                var manual = await GtaInstallService.PrefetchAsync(downloads, plan, new Progress<string>(_ => { }), cts.Token);
                // "Slow download" files need the player: they come in the GTA window
                InstallState.Clear(s, m);
                AppLog.Write($"gta background: done, {manual.Count} file(s) left for \"Slow download\"");
                done(Loc.T("gta.fetch.done"));
            }
            catch (OperationCanceledException) { AppLog.Write("gta background: stopped (the GTA window took it over)"); }
            catch (Exception ex) { AppLog.Write("gta background: " + ex.Message); }
        }
    }

    /// <summary>The GTA window downloads itself now: the background one stops first (never two downloads of one file).</summary>
    public static async Task StopAsync()
    {
        _cts?.Cancel();
        try { if (_task != null) await _task; } catch { }
    }
}
