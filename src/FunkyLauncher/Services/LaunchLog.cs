// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 01.12 (Cyberpunk chat 29.11, main): the launch in the launcher's log — PLAY pressed, how Mod Organizer was started,
/// whether the game appeared, and what MO2 answered (its exit code, its open windows, the warnings in its own log) —
/// so "MO2 opened, the game didn't start" can be read from a report instead of guessed. Only the local log file.
/// </summary>
public static class LaunchLog
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder s, int max);

    public static void Write(string line) => AppLog.Write("launch: " + line);

    public static void Pressed(Settings s, Modlist m, string? profile) =>
        Write($"PLAY {m.Id} {s.InstalledVersion(m)} · profile {(string.IsNullOrEmpty(profile) ? m.Mo2Profile : profile)} · game {m.Game} · dir {s.InstallDir(m)}");

    public static void Mo2Started(ProcessStartInfo psi, Process? p) =>
        Write($"MO2 started pid {(p?.Id.ToString() ?? "?")}: \"{psi.FileName}\" {psi.Arguments}");

    public static void Mo2Failed(ProcessStartInfo psi, Exception ex) =>
        Write($"MO2 did not start: \"{psi.FileName}\" {psi.Arguments} - {ex.GetType().Name}: {ex.Message}");

    /// <summary>What MO2 says right now: alive or its exit code, its window titles, the new warnings/errors in its own log.</summary>
    public static void Mo2Answer(Process? mo2, string installDir, DateTime since, string why)
    {
        try
        {
            var state = "unknown";
            if (mo2 != null)
                try { mo2.Refresh(); state = mo2.HasExited ? $"exited, code {mo2.ExitCode}" : "still running"; } catch (Exception ex) { state = "no access: " + ex.Message; }
            var titles = Titles(mo2);
            Write($"{why} · MO2 {state}" + (titles.Count > 0 ? " · windows: " + string.Join(" | ", titles.Select(t => $"\"{t}\"")) : ""));
            foreach (var l in Mo2LogLines(installDir, since)) Write("  mo2: " + l);
        }
        catch (Exception ex) { Write("MO2 answer: " + ex.Message); }
    }

    private static List<string> Titles(Process? mo2)
    {
        var list = new List<string>();
        if (mo2 == null) return list;
        uint id;
        try { if (mo2.HasExited) return list; id = (uint)mo2.Id; } catch { return list; }
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var pid);
            if (pid != id) return true;
            var sb = new StringBuilder(256);
            if (GetWindowText(h, sb, sb.Capacity) > 0) list.Add(sb.ToString());
            return true;
        }, IntPtr.Zero);
        return list.Distinct().Take(6).ToList();
    }

    /// <summary>Warnings and errors MO2 wrote to logs\mo_interface.log during this launch (the newest 15).</summary>
    public static List<string> Mo2LogLines(string installDir, DateTime since)
    {
        var file = Path.Combine(installDir, "logs", "mo_interface.log");
        if (!File.Exists(file) || File.GetLastWriteTime(file) < since) return new();
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs);
            var lines = r.ReadToEnd().Split('\n').Select(x => x.TrimEnd('\r')).ToList();
            // MO2 lines: "[2026-12-01 18:42:10.123 W] text"; W = warning, E = error
            return lines.Where(l => (l.Contains(" W]") || l.Contains(" E]")) && Stamp(l) is DateTime d && d >= since.AddSeconds(-2))
                .TakeLast(15).Select(l => l.Length > 300 ? l[..300] + "…" : l).ToList();
        }
        catch (Exception ex) { return new() { "mo_interface.log: " + ex.Message }; }
    }

    private static DateTime? Stamp(string l) =>
        l.Length > 20 && l[0] == '[' && DateTime.TryParse(l.AsSpan(1, 19), out var d) ? d : null;
}
