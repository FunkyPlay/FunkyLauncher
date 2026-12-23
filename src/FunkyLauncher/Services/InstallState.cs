// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// where an install or an update of a modlist stands, so the
/// launcher can go on with it at its next start. "run": it was running when the launcher closed (or the PC restarted): goes on by
/// itself. "paused": the player pressed "Pause": only by the button. "stopped": a reason the player has to fix (an old Nexus login,
/// the limit, manual downloads, an error): only by the button, never in a loop. Nothing in the Windows start-up.
/// </summary>
public static class InstallState
{
    public const string Run = "run", Paused = "paused", Stopped = "stopped";

    /// <summary>Nexus' hourly limit: it asks to wait; the launcher does not try again before the next full hour plus a margin.</summary>
    internal static TimeSpan LimitWait = TimeSpan.FromHours(1);

    public static void Set(Settings s, Modlist m, string state, string? updateDir = null, double? percent = null)
    {
        var keep = s.InstallRuns.TryGetValue(m.Id, out var old) ? old.Percent : 0;
        s.InstallRuns[m.Id] = new InstallRun { State = state, UpdateDir = updateDir, At = DateTime.Now, Percent = percent ?? keep };
        s.Save();
    }

    public static void Clear(Settings s, Modlist m)
    {
        if (s.InstallRuns.Remove(m.Id)) s.Save();
    }

    public static (string? State, string? UpdateDir) Of(Settings s, Modlist m) =>
        s.InstallRuns.TryGetValue(m.Id, out var r) ? (r.State, r.UpdateDir) : (null, null);

    /// <summary>how far the stopped install got (0..1), so the bar stays on its percent after "Pause" or the limit.</summary>
    public static double PercentOf(Settings s, Modlist m) => s.InstallRuns.TryGetValue(m.Id, out var r) ? r.Percent : 0;

    /// <summary>The install ended one way or another: done (forgotten), paused, or stopped for a reason; the Nexus limit also
    /// says until when Nexus asked to wait.</summary>

    public static void After(Settings s, Modlist m, InstallOutcome outcome, bool paused, bool limit, string? updateDir, double percent = 0)
    {
        if (outcome == InstallOutcome.Success) { Clear(s, m); return; }
        if (limit)
        {
            s.NexusWaitUntil = DateTime.Now + LimitWait;
            AppLog.Write($"Nexus limit: not again before {s.NexusWaitUntil:HH:mm}");
        }
        // "Pause" is the only stop button of an install; a cancelled run is never continued by itself. the Nexus
        // limit without a pause goes on by itself once Nexus' time is over (the launcher open, or at its next start)
        Set(s, m, outcome == InstallOutcome.Cancelled ? Paused : limit ? Run : Stopped, updateDir, percent);
        if (outcome == InstallOutcome.Cancelled) AppLog.Write($"install {m.Id}: {(paused ? "paused" : "stopped")}, goes on only by the button");
    }

    /// <summary>The modlist whose install goes on by itself now, if any: not while its game runs, not before Nexus' limit is over.</summary>
    public static Modlist? ToResume(Settings s, IEnumerable<Modlist> modlists, Func<Modlist, bool> gameRunning, DateTime now)
    {
        if (s.NexusWaitUntil is { } until && until > now) { AppLog.Write($"unfinished install: Nexus asked to wait until {until:HH:mm}"); return null; }
        foreach (var m in modlists)
        {
            if (!s.InstallRuns.TryGetValue(m.Id, out var r) || r.State != Run || m.Installer == "gta") continue;
            if (gameRunning(m)) { AppLog.Write($"unfinished install {m.Id}: the game runs, not now"); continue; }
            return m;
        }
        return null;
    }
}

/// <summary>one modlist's install or update that has not ended (see <see cref="InstallState"/>).</summary>
public sealed class InstallRun
{
    public string State { get; set; } = InstallState.Run;
    public string? UpdateDir { get; set; }
    public DateTime At { get; set; }
    public double Percent { get; set; }
}
