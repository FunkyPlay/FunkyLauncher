// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>What is left on the disk after a run of the game: a crash report, the mod loader's own log, the exit code.
/// Only read, never written; anything unreadable counts as "not known".</summary>
public static class RunSigns
{
    /// <summary>Tests only: another "Documents\My Games".</summary>
    internal static string? MyGamesForTests;

    private static string MyGames(Modlist ml) =>
        Path.Combine(MyGamesForTests ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games"), ml.MyGamesFolder);

    /// <summary>Where crash reports appear: mod crash handlers in overwrite, Cyberpunk's own reporter, and for Fallout 4 and
    /// Starfield the script extender's folder in Documents (the same places the error report takes them from).</summary>
    internal static List<(string Dir, string Pattern, bool Recursive)> CrashPlaces(string installDir, Modlist ml)
    {
        var list = new List<(string, string, bool)> { (Path.Combine(installDir, "overwrite"), "crash-*.txt", true) };
        if (ml.Game.Contains("Cyberpunk", StringComparison.OrdinalIgnoreCase))
            list.Add((Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "REDEngine", "ReportQueue"), "*", true));
        if (ml.MyGamesFolder.Length > 0)
        {
            list.Add((Path.Combine(MyGames(ml), "F4SE"), "crash-*.log", false));
            list.Add((Path.Combine(MyGames(ml), "SFSE", "Crashlogs"), "*.log", false));
        }
        return list;
    }

    /// <summary>The newest crash report written after the launch, or null.</summary>
    public static string? Crash(string installDir, Modlist ml, DateTime since)
    {
        foreach (var (dir, pattern, recursive) in CrashPlaces(installDir, ml))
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
            catch { /* folder busy: skip */ }
        }
        return null;
    }

    /// <summary>The exit codes Windows gives a program that fell over: access violation, illegal instruction, stack overflow,
    /// a broken heap, "fail fast", an unhandled C++ error. Any other code says nothing: games end with codes of their own.</summary>
    public static bool IsCrashCode(int? code) => code is { } c
        && unchecked((uint)c) is 0xC0000005 or 0xC000001D or 0xC00000FD or 0xC0000374 or 0xC0000409 or 0xE06D7363;

    public static string CodeText(int code) => "0x" + unchecked((uint)code).ToString("X8");

    /// <summary>Did the mod loader work in this run? false = the game ran without the modlist's mods: Cyberpunk's RED4ext or the
    /// script extender of Fallout 4 / Starfield left no fresh log, or RED4ext says it loaded 0 plugins. null = not known.</summary>
    public static bool? ModsLoaded(string installDir, string? gamePath, Modlist ml, DateTime since)
    {
        try
        {
            if (ml.Game.Contains("Cyberpunk", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(gamePath) || !File.Exists(Path.Combine(gamePath, "red4ext", "RED4ext.dll"))) return null;
                var log = new[] { Path.Combine(gamePath, "red4ext", "logs"), Path.Combine(installDir, "overwrite", "red4ext", "logs") }
                    .Where(Directory.Exists).SelectMany(d => new DirectoryInfo(d).EnumerateFiles("red4ext-*.log"))
                    .Where(f => f.LastWriteTime > since).OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                if (log == null) return false;
                using var r = new StreamReader(new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                var n = Regex.Match(r.ReadToEnd(), @"(\d+) plugin\(s\) loaded");
                return n.Success ? n.Groups[1].Value != "0" : null;
            }
            if (ml.MyGamesFolder.Length == 0) return null;
            // a player whose script extender has never written here (another Documents folder): nothing can be said
            var file = new[] { Path.Combine(MyGames(ml), "F4SE", "f4se.log"), Path.Combine(MyGames(ml), "SFSE", "Logs", "sfse.txt") }.FirstOrDefault(File.Exists);
            return file == null ? null : File.GetLastWriteTime(file) > since;
        }
        catch { return null; }
    }
}
