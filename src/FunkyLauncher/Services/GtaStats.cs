// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// GTA V Funky sends the same signals as the
/// other modlists, in the same fields and only with "Allow" (<see cref="Stats"/>). Only the install and the start of our own
/// modlist from the launcher: nothing of the Rockstar or Steam account, no paths, no names, no text of an error; nothing is
/// added to the game or to GTA Online. A clean game started from the launcher is not told.
/// </summary>
public static class GtaStats
{
    /// <summary>One install or update: a start, then exactly one end.</summary>
    public sealed class Install(bool update)
    {
        private bool _open;
        public void Start() { if (_open) return; _open = true; Stats.Send(update ? "update_start" : "install_start", GtaInstallService.ModlistId); }
        public void Done() { if (End()) Stats.Send(update ? "update_done" : "install_done", GtaInstallService.ModlistId); }
        public void Failed(string step) { if (End()) Stats.Send("install_error", GtaInstallService.ModlistId, Stats.Step(update, step)); }
        private bool End() { var was = _open; _open = false; return was; }
    }

    /// <summary>Why the check before the game folder said no, by its kind.</summary>
    internal static string StepOf(GtaInstallService.SwitchCheck c, string? fetch) => c.NoSpace ? "disk" : c.MissingArchives.Count > 0 ? fetch ?? "download" : "check";

    /// <summary>The step of a switch that did not end; <paramref name="fetch"/> = what went wrong in the download before it.</summary>
    internal static string StepOf(GtaInstallService.SwitchResult r, string? fetch) => r.Install is { NeedManual.Count: > 0 } ? "manual" : r.Install != null && fetch != null ? fetch : "install";

    private static int _run;
    private static readonly TimeSpan StartWait = TimeSpan.FromMinutes(5), ComesBack = TimeSpan.FromMinutes(2);

    /// <summary>After PLAY with our mods in the game: the press, whether the game came up, and "playing" for the minute signal while
    /// it runs. After the first start the launcher may start the game once more, so it is watched a little longer. The times and
    /// "is it running" are given by the tests.</summary>
    public static async Task PlayAsync(Func<bool>? running = null, TimeSpan? poll = null, TimeSpan? startWait = null, TimeSpan? comesBack = null)
    {
        var run = Interlocked.Increment(ref _run);
        bool Mine() => run == Volatile.Read(ref _run);
        running ??= GtaInstallService.GameRunning;
        var every = poll ?? TimeSpan.FromSeconds(3);
        const string id = GtaInstallService.ModlistId;
        Stats.Send("play", id);
        try
        {
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (!running())
            {
                if (!Mine()) return;
                if (wait.Elapsed > (startWait ?? StartWait)) { Stats.Send("play_result", id, ok: false); return; }
                await Task.Delay(every).ConfigureAwait(false);
            }
            if (!Mine()) return;
            Stats.Playing = id;
            Stats.Send("play_result", id, ok: true);
            var gone = System.Diagnostics.Stopwatch.StartNew();
            while (Mine() && gone.Elapsed < (comesBack ?? ComesBack))
            {
                await Task.Delay(every).ConfigureAwait(false);
                if (!Mine()) return;
                if (running()) { gone.Restart(); Stats.Playing = id; }
                else if (Stats.Playing == id) Stats.Playing = null;
            }
        }
        catch (Exception ex) { AppLog.Write("gta stats: " + ex.Message); }
        finally { if (Mine() && Stats.Playing == id) Stats.Playing = null; }
    }
}
