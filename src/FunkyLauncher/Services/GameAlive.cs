// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Windows;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// PLAY while the game's process is still there. After a crash the window may be gone and the process stay in memory: the
/// launcher took it for a running game and PLAY did nothing, without a word. Now the player is asked: close it and start
/// again, or leave it. Nothing is ever closed without that answer.
/// </summary>
public static class GameAlive
{
    /// <summary>How long Windows may take to end the process.</summary>
    internal static TimeSpan CloseWait = TimeSpan.FromSeconds(15);

    private static string NameOf(string exe) => string.IsNullOrEmpty(exe) ? "" : Path.GetFileNameWithoutExtension(exe);

    /// <summary>The game's processes: "pid 123, window" / "pid 123, no window". Empty = the game is not there.</summary>
    public static List<string> Find(string gameExe)
    {
        var list = new List<string>();
        var name = NameOf(gameExe);
        if (name.Length == 0) return list;
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
            {
                try
                {
                    if (p.HasExited) continue;
                    list.Add($"pid {p.Id}, {(p.MainWindowHandle == IntPtr.Zero ? "no window" : p.Responding ? "window" : "window does not respond")}");
                }
                catch { list.Add($"pid {p.Id}, no access"); }
            }
        return list;
    }

    /// <summary>Ends the game's processes and waits until they are gone. False = Windows did not let it (or it hangs for good).</summary>
    public static async Task<bool> CloseAsync(string gameExe)
    {
        var name = NameOf(gameExe);
        if (name.Length == 0) return true;
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
                try { p.Kill(); AppLog.Write($"play: {gameExe} pid {p.Id} ended, the player asked"); }
                catch (Exception ex) { AppLog.Write($"play: {gameExe} was not ended: {ex.GetType().Name}: {ex.Message}"); }
        var waited = Stopwatch.StartNew();
        while (Find(gameExe).Count > 0)
        {
            if (waited.Elapsed > CloseWait) { AppLog.Write($"play: {gameExe} is still there after {CloseWait.TotalSeconds:0} s"); return false; }
            await Task.Delay(300);
        }
        return true;
    }

    /// <summary>The words of the window (game names): the same game, or another one that has to be closed first.</summary>
    internal static (string Text, string Yes) Words(string running, string wanted) => running == wanted
        ? (Loc.F("play.alive.text", running), Loc.T("play.alive.yes"))
        : (Loc.F("play.alive.other", running, wanted), Loc.T("play.alive.other.yes"));

    /// <summary>What the two are called in the window: the games, or the modlists when both play the same game.</summary>
    internal static (string Running, string Wanted) NamesOf(Modlist running, Modlist wanted) =>
        running.Id != wanted.Id && running.Game == wanted.Game ? (running.Name, wanted.Name) : (running.Game, wanted.Game);

    /// <summary>"The game is still running or has frozen": true = close it and start.</summary>
    public static bool Ask(Window? owner, string running, string wanted)
    {
        var (text, yes) = Words(running, wanted);
        var go = Views.Dialog.Show(owner, text, Loc.T("play.alive.title"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No,
            yes, Loc.T("addon.cancel")) == MessageBoxResult.Yes;
        AppLog.Write("play: the player chose " + (go ? "to close the game and start" : "to leave the game"));
        return go;
    }

    /// <summary>
    /// Fallout 4 and Starfield read which plugins are on from AppData\Local\&lt;game&gt;\Plugins.txt. Mod Organizer lays the
    /// profile's list over that folder, and only over one that exists. The game makes it on its own first start, so on a PC
    /// where it never ran every plugin of the modlist was off. An empty folder is enough; an existing one is not touched.
    /// </summary>
    public static bool EnsurePluginsFolder(string gameExe, string? localAppData = null)
    {
        var name = NameOf(gameExe);
        if (!name.Equals("Fallout4", StringComparison.OrdinalIgnoreCase) && !name.Equals("Starfield", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            var dir = Path.Combine(localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
            if (Directory.Exists(dir)) return false;
            SafeFile.CreateDir(dir);
            AppLog.Write($"play: AppData\\Local\\{name} was missing, made: without it the game sees no plugins of the modlist");
            return true;
        }
        catch (Exception ex) { AppLog.Write($"play: AppData\\Local\\{name} was not made: {ex.Message}"); return false; }
    }
}
