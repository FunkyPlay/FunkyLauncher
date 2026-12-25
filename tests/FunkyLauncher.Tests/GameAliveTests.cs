// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// PLAY while the game's process is still in memory, and the folder Fallout 4 and Starfield read their plugins from.
using System.Diagnostics;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

internal static class GameAliveTests
{
    private static string Src(params string[] p) => File.ReadAllText(Path.Combine(new[] { BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher" }.Concat(p).ToArray())).Replace("\r\n", "\n");

    public static void Run(string data)
    {
        // a stand-in process without a window, under a name no game has
        var dir = Path.Combine(data, "alive");
        Directory.CreateDirectory(dir);
        const string exe = "FlStandInGame.exe";
        var file = Path.Combine(dir, exe);
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), file, true);
        Process Start() => Process.Start(new ProcessStartInfo(file, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        T.Is("ga1 no process: nothing in the way", GameAlive.Find(exe).Count, 0);
        T.Is("ga1a no game exe in the catalog: nothing in the way", GameAlive.Find("").Count, 0);
        using (var p = Start())
        {
            var f = GameAlive.Find(exe);
            T.True("ga2 a process without a window is found", f.Count == 1 && f[0] == $"pid {p.Id}, no window", string.Join("; ", f));
            T.True("ga3 closed on the player's word", GameAlive.CloseAsync(exe).GetAwaiter().GetResult() && p.WaitForExit(5000) && GameAlive.Find(exe).Count == 0);
        }
        using (var a = Start()) using (var b = Start())
            T.True("ga4 two of them: both closed", GameAlive.Find(exe).Count == 2 && GameAlive.CloseAsync(exe).GetAwaiter().GetResult() && a.HasExited && b.HasExited);

        bool had = false; int without = 0;
        bool Gone(params bool?[] looks) { had = false; without = 0; var n = 0; foreach (var l in looks) if (Services.Build.Hang.WindowGone(l, ref had, ref without)) n++; return n == 1; }
        T.True("ga5 the window was there and is gone for six looks: told once", Gone(true, false, false, false, false, false, false, false, false));
        T.True("ga5a five looks: not yet", !Gone(true, false, false, false, false, false));
        T.True("ga5b a long start without a window yet: never told", !Gone(false, false, false, false, false, false, false, false));
        T.True("ga5c the window came back in between: counted anew", !Gone(true, false, false, false, true, false, false, false, false, false));
        T.True("ga5d the process is gone: never told", !Gone(true, null, null, null, null, null, null, null));

        var local = Path.Combine(dir, "Local");
        Directory.CreateDirectory(local);
        foreach (var g in new[] { "Fallout4", "Starfield" })
        {
            T.True($"ga6 {g}: the folder is made when it is missing", GameAlive.EnsurePluginsFolder(g + ".exe", local) && Directory.Exists(Path.Combine(local, g)));
            var own = Path.Combine(local, g, "Plugins.txt");
            File.WriteAllText(own, "*mine.esp");
            T.True($"ga6a {g}: one that is there is not touched", !GameAlive.EnsurePluginsFolder(g + ".exe", local) && File.ReadAllText(own) == "*mine.esp");
        }
        foreach (var g in new[] { "Cyberpunk2077.exe", "GTA5_Enhanced.exe", "" }) GameAlive.EnsurePluginsFolder(g, local);
        T.Is("ga6b other games: no folder", string.Join(",", Directory.GetDirectories(local).Select(Path.GetFileName).OrderBy(x => x)), "Fallout4,Starfield");
        File.WriteAllText(Path.Combine(dir, "afile"), "");
        T.True("ga6c it cannot be made: PLAY goes on, no error", !GameAlive.EnsurePluginsFolder("Fallout4.exe", Path.Combine(dir, "afile")));
        var online = BuildChoiceTests.CatalogLists().Where(m => m.Mo2IniName.Length > 0).Select(m => m.GameExe).Distinct().OrderBy(x => x);
        T.Is("ga6d the catalog's games with such a plugins list are these two", string.Join(",", online), "Fallout4.exe,Starfield.exe");

        var was = Loc.Lang;
        foreach (var l in new[] { "ru", "en" })
        {
            Loc.Set(l);
            var same = GameAlive.Words("Fallout 4", "Fallout 4"); var other = GameAlive.Words("Fallout 4", "Starfield");
            T.True($"ga7 {l}: the same game and another one have their own words", same.Text != other.Text && same.Yes != other.Yes && same.Text.StartsWith("Fallout 4 ") && other.Text.Contains("Starfield")
                && !(same.Text + other.Text).Contains('{') && !(same.Text + other.Text).Contains('—'));
        }
        Loc.Set(was);
        Modlist Of(string id) => BuildChoiceTests.CatalogLists().First(m => m.Id == id);
        T.Is("ga7a two games: their own names", GameAlive.NamesOf(Of("fallout4"), Of("starfield")), ("Fallout 4", "Starfield"));
        T.Is("ga7b the same modlist: the game's name", GameAlive.NamesOf(Of("fallout4"), Of("fallout4")), ("Fallout 4", "Fallout 4"));
        T.Is("ga7c two modlists of one game: the modlists' names", GameAlive.NamesOf(Of("neon-nights"), new Modlist { Id = "other", Title = "RUNNER NIGHTS", Game = Of("neon-nights").Game }), ("Neon Nights", "Runner Nights"));

        var lib = Src("Views", "LibraryView.xaml.cs");
        var click = lib[lib.IndexOf("private async void MainButton_Click", StringComparison.Ordinal)..];
        click = click[..click.IndexOf("private async Task<bool> GameGoneAsync", StringComparison.Ordinal)];
        T.True("ga8 PLAY has no silent way out while a game is watched", !click.Contains("if (_watching) return;") && click.Contains("if (!await GameGoneAsync(m)) return;"));
        T.True("ga8e PLAY can be pressed while the game is watched", click.IndexOf("MainButton.IsEnabled = true; // a grey", StringComparison.Ordinal) is > 0 and var on && on < click.IndexOf("LaunchWatcher.WatchAsync(", StringComparison.Ordinal));
        T.True("ga8a the folder is there before Mod Organizer starts, from PLAY and from its own button",
            click.IndexOf("GameAlive.EnsurePluginsFolder(", StringComparison.Ordinal) is > 0 and var e && e < click.IndexOf("PlayService.Play(", StringComparison.Ordinal)
            && lib.IndexOf("GameAlive.EnsurePluginsFolder(m.GameExe);\n        try { PlayService.OpenMo2(", StringComparison.Ordinal) > 0);
        var main = Src("MainWindow.xaml.cs");
        T.True("ga8b a shortcut and the tray go the same way", !main.Contains("_library.Playing") && main.Contains("_library.Play(profile);"));
        T.True("ga8c GTA V asks too", Src("Views", "GtaWindow.cs").Contains("GameAlive.Ask(this, _m.Game, _m.Game)"));
        T.True("ga8d a game closed to start it again: the PC is not put to sleep or switched off",
            Src("Services", "Build", "AfterGame.cs").Contains("if (BuildTools.ExpectedExit)")
            && click.IndexOf("RaiseGameExited(", StringComparison.Ordinal) < click.IndexOf("ExpectedExit = false; // after", StringComparison.Ordinal));
        // the only places that end a game: the player's answer in the window, and "Game hung"
        var kills = Directory.EnumerateFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains("\\obj\\") && !f.Contains("\\bin\\") && File.ReadAllText(f).Contains("GameAlive.CloseAsync(")).Select(Path.GetFileName).OrderBy(x => x);
        T.Is("ga9 the game is closed only from the two PLAY buttons", string.Join(",", kills), "GtaWindow.cs,LibraryView.xaml.cs");
    }
}
