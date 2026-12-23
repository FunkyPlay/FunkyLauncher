// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

public enum LaunchResult { Ok, NotStarted, ClosedEarly, Crashed }

public sealed record LaunchReport(LaunchResult Result, TimeSpan RunTime, string? CrashFile);

/// <summary>
/// After PLAY: waits for the game process, then for it to close, and decides whether it was a normal
/// exit or a problem (never started, closed right away, or left a crash report).
/// </summary>
public static class LaunchWatcher
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan EarlyExit = TimeSpan.FromSeconds(60);

    public static async Task<LaunchReport> WatchAsync(Settings settings, Modlist ml, CancellationToken token, Action<int>? started = null, Process? mo2Process = null)
    {
        Stats.Send("play", ml.Id); // statistics (only with "Allow")
        try { return await WatchCoreAsync(settings, ml, token, started, mo2Process); }
        finally { Stats.Playing = null; }
    }

    private static async Task<LaunchReport> WatchCoreAsync(Settings settings, Modlist ml, CancellationToken token, Action<int>? started, Process? mo2Process)
    {
        var launched = DateTime.Now;
        var name = Path.GetFileNameWithoutExtension(ml.GameExe);
        if (string.IsNullOrEmpty(name)) { LaunchLog.Write("no game exe in the catalog: not watched"); return new LaunchReport(LaunchResult.Ok, TimeSpan.Zero, null); }
        var dir = settings.InstallDir(ml);
        var mo2Gone = false;

        // MO2's splash and "waiting for the game to close" window are hidden while we watch
        var mo2 = new Mo2Windows(settings.InstallDir(ml));

        // 1) wait for the game to appear
        Process? game = null;
        while (game == null)
        {
            mo2.HideAll();
            game = Process.GetProcessesByName(name).FirstOrDefault();
            if (game != null) break;
            // launch log: MO2 ended before the game appeared — say what it answered (once)
            if (!mo2Gone && mo2Process != null) { try { mo2Gone = mo2Process.HasExited; } catch { } if (mo2Gone) LaunchLog.Mo2Answer(mo2Process, dir, launched, $"MO2 ended before {name}.exe appeared"); }
            if (DateTime.Now - launched > StartTimeout)
            {
                mo2.ShowAll(); // the game never started — MO2 may be showing an error, let the player see it
                var c = FindCrash(settings, ml, launched);
                LaunchLog.Mo2Answer(mo2Process, dir, launched, $"{name}.exe did not appear in {StartTimeout.TotalMinutes:0} min" + (c != null ? " · crash file " + c : ""));
                Stats.Send("play_result", ml.Id, ok: false);
                return new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, c);
            }
            await Task.Delay(300, token);
        }

        LaunchLog.Write($"{name}.exe started pid {game.Id} after {(DateTime.Now - launched).TotalSeconds:0} s");
        Stats.Playing = ml.Id; Stats.Send("play_result", ml.Id, ok: true);
        try { started?.Invoke(game.Id); } catch { /* a listener never breaks the watch */ }

        // 2) wait for it to close
        var startTime = DateTime.Now;
        while (Process.GetProcessesByName(name).Length > 0)
        {
            mo2.HideAll();
            await Task.Delay(1000, token);
        }
        var runTime = DateTime.Now - startTime;

        // 3) normal exit or a problem?
        await Task.Delay(3000, token); // crash reporters write their files right after the exit
        mo2.ShowAll(); // MO2 normally exits with the game; if it is still there, it should be visible again
        var crash = FindCrash(settings, ml, launched);
        var result = crash != null ? LaunchResult.Crashed : runTime < EarlyExit ? LaunchResult.ClosedEarly : LaunchResult.Ok;
        LaunchLog.Write($"{name}.exe closed after {runTime.TotalMinutes:0.#} min · {result}" + (crash != null ? " · crash file " + crash : ""));
        if (result != LaunchResult.Ok) LaunchLog.Mo2Answer(mo2Process, dir, launched, "after the problem");
        return new LaunchReport(result, runTime, crash);
    }

    /// <summary>A crash report written after the launch: mod crash handlers in overwrite, or the game's own crash reporter.</summary>
    private static string? FindCrash(Settings settings, Modlist ml, DateTime since)
    {
        var places = new[]
        {
            (Path.Combine(settings.InstallDir(ml), "overwrite"), "crash-*.txt", true),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "REDEngine", "ReportQueue"), "*", true),
        };
        foreach (var (dir, pattern, recursive) in places)
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                var f = new DirectoryInfo(dir)
                    .EnumerateFiles(pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                    .Where(x => x.LastWriteTime > since)
                    .OrderByDescending(x => x.LastWriteTime)
                    .FirstOrDefault();
                if (f != null) return f.FullName;
            }
            catch { /* folder busy — skip */ }
        }
        return null;
    }

    /// <summary>The installed game is newer than the modlist's version (2.51 for a 2.5 modlist): the core mods may not be out for it yet.</summary>
    public static bool NewerGameVersion(string installed, string required) =>
        !string.IsNullOrWhiteSpace(required) && Version.TryParse(Pad(installed), out var a) && Version.TryParse(Pad(required), out var b) && a > b;

    /// <summary>"2.5" vs "2.5.0" are the same; "2.6" is not.</summary>
    public static bool SameGameVersion(string installed, string required)
    {
        if (string.IsNullOrWhiteSpace(required)) return true;
        if (Version.TryParse(Pad(installed), out var a) && Version.TryParse(Pad(required), out var b))
            return a.Major == b.Major && a.Minor == b.Minor && (b.Build <= 0 || a.Build == b.Build);
        return installed.Trim() == required.Trim();
    }

    private static string Pad(string v) => v.Count(c => c == '.') == 0 ? v + ".0" : v;
}
