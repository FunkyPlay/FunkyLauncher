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
/// audio packs (~7 s), on top of preparing the changed files (~40 s on every start). Together that is longer than the game
/// waits in "System Init": at about 66 s the game crashes itself (02.12 and 04.12: the same access violation at the same
/// place, crashcontext.log "Game State : System Init"). The second start reuses the cache and gets in.
/// So: when the cache was not there before Play, and the game crashed in System Init within a few minutes while the cache
/// has appeared since, the launcher starts the game once more by itself and says why. Only once per Play.
/// </summary>
public static class GtaFirstRun
{
    public const string Cache = "ng_encrypt_material.bin";
    private static readonly TimeSpan WaitForGame = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan EarlyExit = TimeSpan.FromMinutes(4);
    private static int _watching;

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
                // the game first: a failing message must never cancel the restart
                restart();
                AppLog.Write("gta first start: started the game again (the loader's cache is ready now)");
                try { Application.Current?.Dispatcher.Invoke(() => ScreenToast.Message(Loc.T("gta.firstrun.title"), Loc.T("gta.firstrun.text"))); }
                catch (Exception ex) { AppLog.Write("gta first start: message not shown: " + ex.Message); }
            }
            catch (Exception ex) { AppLog.Write("gta first start watch failed: " + ex.Message); }
            finally { Interlocked.Exchange(ref _watching, 0); }
        });
    }

    /// <summary>GTA5_Enhanced.exe from this game folder (PlayGTAV.exe and the Rockstar launcher start it a bit later).</summary>
    private static async Task<Process?> FindGameAsync(string game)
    {
        var exe = Path.GetFullPath(Path.Combine(game, GtaInstallService.GameExe));
        var until = DateTime.Now + WaitForGame;
        while (DateTime.Now < until)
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
