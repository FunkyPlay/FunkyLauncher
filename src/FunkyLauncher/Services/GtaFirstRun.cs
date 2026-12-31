// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.IO;
using System.Windows;
using FunkyLauncher.Core;
using FunkyLauncher.Views;

namespace FunkyLauncher.Services;

/// <summary>
/// GTA V, the first start with the modlist. Simple Mods Loader then does its one-time work
/// before the game window: the RPF encryption tables (ng_encrypt_material.bin, ~33 s) and gen8 → gen9 conversion of the
/// audio packs (~7 s), on top of preparing the changed files (~40 s on every start). While it builds these files for the
/// first time the game crashes itself in "System Init" (02.12, 04.12, 25.12: an access violation, crashcontext.log "Game State :
/// System Init"). Why is not known: it is not simply the time, one copy waited 75 s and went on. The second
/// start reuses the cache and gets in.
/// So: when the cache was not there before Play, and the game crashed in System Init within a few minutes while the cache
/// has appeared since, the launcher starts the game once more by itself and says why. Only once per Play.
/// Rockstar Games Launcher was still closing after the crash and threw the second start away
/// ("Ignoring steam Launch Request - Launcher shutdown in process"). So the launcher waits for it to close, starts the game,
/// looks that the game is really there, and if not says so in a window that stays until the player closes it.
/// </summary>
public static class GtaFirstRun
{
    public const string Cache = "ng_encrypt_material.bin";
    private static readonly TimeSpan WaitForGame = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan EarlyExit = TimeSpan.FromMinutes(4);
    private static int _watching;
    private static int _plays;

    /// <summary>How long Rockstar Games Launcher may take to close (one the player keeps open never closes: started anyway).</summary>
    internal static TimeSpan RockstarWait = TimeSpan.FromSeconds(40);
    /// <summary>How long the game may take to appear after the second start.</summary>
    internal static TimeSpan ComeUp = TimeSpan.FromSeconds(100);

    /// <summary>Tests only: a stand-in for Rockstar's programs, and what the player is told instead of the real windows.</summary>
    internal static Func<bool>? RockstarForTests;
    internal static Action<string>? ToldForTests;

    /// <summary>PLAY was pressed: a retry still waiting from an earlier start gives way to the player's own.</summary>
    public static void NewPlay() => Interlocked.Increment(ref _plays);

    /// <summary>Tests only: another place of the crash note (never the player's real one).</summary>
    internal static string? CrashContextForTests;

    private static string CrashContext => CrashContextForTests ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rockstar Games", "GTAV Enhanced", "CrashLogs", "crashcontext.log");

    /// <summary>Call right before the game is started: true when this start will build the loader's cache.</summary>
    public static bool IsFirstStart(string game) =>
        File.Exists(Path.Combine(game, "DSOUND.dll")) || File.Exists(Path.Combine(game, "SimpleModsLoader.asi"))
            ? !File.Exists(Path.Combine(game, Cache)) : false;

    /// <summary>Watches the game started by <paramref name="restart"/> and runs it once more after a first-start crash.</summary>
    public static void Watch(string game, Action restart)
    {
        if (Interlocked.Exchange(ref _watching, 1) == 1) return;
        var started = DateTime.Now;
        var play = Volatile.Read(ref _plays);
        _ = Task.Run(async () =>
        {
            try
            {
                var p = await FindGameAsync(game);
                if (p == null) { AppLog.Write("gta first start: the game process was not seen, not watching"); return; }
                await p.WaitForExitAsync();
                var lived = DateTime.Now - started;
                var crashedInInit = CrashedInInit(started);
                var cache = File.Exists(Path.Combine(game, Cache));
                AppLog.Write($"gta first start: the game ended after {lived.TotalSeconds:0} s, crash in System Init: {crashedInInit}, cache now: {cache}");
                if (lived > EarlyExit || !crashedInInit || !cache) return;
                Tell("gta.firstrun.text");
                await RetryAsync(game, play, restart);
            }
            catch (Exception ex) { AppLog.Write("gta first start watch failed: " + ex.Message); }
            finally { Interlocked.Exchange(ref _watching, 0); }
        });
    }

    /// <summary>Waits for Rockstar Games Launcher to close after the game (at most <see cref="RockstarWait"/>).</summary>
    public static async Task RockstarClosedAsync()
    {
        var waited = Stopwatch.StartNew();
        while (RockstarRunning() && waited.Elapsed < RockstarWait) await Task.Delay(500);
        AppLog.Write($"gta start: waited {waited.Elapsed.TotalSeconds:0} s for Rockstar Games Launcher, still open: {RockstarRunning()}");
    }

    private static async Task RetryAsync(string game, int play, Action restart)
    {
        await RockstarClosedAsync();
        // the player was faster: their own start goes on, a second one would only get in its way
        bool Theirs() => play != Volatile.Read(ref _plays);
        if (Theirs()) { AppLog.Write("gta first start: the player pressed Play, not starting it a second time"); return; }
        try
        {
            restart();
            AppLog.Write("gta first start: asked for the second start");
            using var p = await FindGameAsync(game, ComeUp, Theirs);
            if (p != null)
            {
                AppLog.Write("gta first start: the game is running again");
                var again = DateTime.Now;
                await p.WaitForExitAsync();
                // the second start fell over in the same place: the launcher does not try a third time, it says what to do
                if (Theirs() || DateTime.Now - again > EarlyExit || !CrashedInInit(again)) return;
                AppLog.Write("gta first start: the second start crashed in System Init too, told the player");
                Tell("gta.firstrun.again");
                return;
            }
        }
        catch (Exception ex) { AppLog.Write("gta first start: the second start failed: " + ex.Message); }
        if (Theirs()) return;
        AppLog.Write("gta first start: the game did not come up again, told the player");
        Tell("gta.firstrun.failed");
    }

    /// <summary>A corner message, or for a second start that did not work a window that stays. A failing message never stops the retry.</summary>
    private static void Tell(string key)
    {
        if (ToldForTests != null) { ToldForTests(key); return; }
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                if (key == "gta.firstrun.text") { ScreenToast.Message(Loc.T("gta.firstrun.title"), Loc.T(key)); return; }
                // a minimized launcher would hide a window it owns
                var main = Application.Current.MainWindow;
                Dialog.Show(main is { IsVisible: true } && main.WindowState != WindowState.Minimized ? main : null,
                    Loc.T(key), Loc.T("gta.firstrun.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex) { AppLog.Write("gta first start: message not shown: " + ex.Message); }
        });
    }

    /// <summary>PlayGTAV.exe or Rockstar's Launcher.exe is there. "Launcher" is a common name, so its folder counts too;
    /// a process whose folder Windows does not tell is taken for Rockstar's (worst case the wait runs out).</summary>
    private static bool RockstarRunning()
    {
        if (RockstarForTests != null) return RockstarForTests();
        var any = false;
        foreach (var name in new[] { "PlayGTAV", "Launcher" })
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                {
                    try { any |= name != "Launcher" || p.MainModule?.FileName.Contains("Rockstar Games", StringComparison.OrdinalIgnoreCase) != false; }
                    catch { try { any |= !p.HasExited; } catch { any = true; } }
                }
        return any;
    }

    /// <summary>GTA5_Enhanced.exe from this game folder (PlayGTAV.exe and the Rockstar launcher start it a bit later).</summary>
    private static async Task<Process?> FindGameAsync(string game, TimeSpan? wait = null, Func<bool>? stop = null)
    {
        var exe = Path.GetFullPath(Path.Combine(game, GtaInstallService.GameExe));
        var until = DateTime.Now + (wait ?? WaitForGame);
        while (DateTime.Now < until && stop?.Invoke() != true)
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GtaInstallService.GameExe)))
            {
                try { if (string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return p; }
                catch { /* another user's or a protected process */ }
            }
            await Task.Delay(1000);
        }
        return null;
    }

    /// <summary>The game wrote its crash note after <paramref name="since"/> and it was still in "System Init".</summary>
    internal static bool CrashedInInit(DateTime since, string? file = null)
    {
        try
        {
            var f = new FileInfo(file ?? CrashContext);
            if (!f.Exists || f.LastWriteTime < since) return false;
            using var r = new StreamReader(new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            for (var i = 0; i < 12 && r.ReadLine() is { } line; i++)
                if (line.StartsWith("Game State", StringComparison.OrdinalIgnoreCase))
                    return line.Contains("System Init", StringComparison.OrdinalIgnoreCase);
        }
        catch { }
        return false;
    }
}
