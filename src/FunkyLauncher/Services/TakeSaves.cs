// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// a new build goes into its own folder, and a game whose saves lie inside the modlist
/// (Starfield, Fallout 4, a profile with saves of its own) starts there with none. One button copies them all over from the build
/// the player had. The source is only read; a save with the same name is never replaced unless the player says so (the replaced one
/// is set aside first); what could not be copied is named.
/// A "save" is one name: "Save12" with .sfs, .fos and its .f4se beside it, or a folder (Cyberpunk: AutoSave-4).
/// </summary>
public static class TakeSaves
{
    public sealed record Offer(string Kind, string From, string To, List<string> New, List<string> Same, int Newer, long Bytes);
    public sealed record Result(int Copied, List<string> Failed, string Reason);

    /// <summary>Where a build in this folder keeps its saves; null when they are in the game's common folder (then every build sees them).</summary>
    internal static string? FolderOf(Modlist m, string installDir, bool source)
    {
        if (m.Installer == "gta" || string.IsNullOrEmpty(m.SaveFolder)) return null;
        var own = ProfileSaves.Dir(installDir, m.Mo2Profile);
        var inside = m.SaveFolder.Contains("{InstallDir}", StringComparison.OrdinalIgnoreCase);
        if (inside) own = Path.GetFullPath(m.SaveFolder.Replace("{InstallDir}", installDir, StringComparison.OrdinalIgnoreCase));
        else if (!ProfileSaves.On(installDir, m.Mo2Profile)) return null;
        if (!source) return own;
        // the profile this install was last opened with (Mod Organizer writes it down), then ours
        if (Selected(installDir) is { } sel && ProfileSaves.Dir(installDir, sel) is var his && Files(his).Any() && (inside || ProfileSaves.On(installDir, sel))) return his;
        if (Files(own).Any()) return own;
        // the player kept his game in another profile of that build: the one played last
        var profiles = Path.Combine(installDir, "profiles");
        return !Directory.Exists(profiles) ? own : Directory.EnumerateDirectories(profiles).Select(p => Path.Combine(p, "saves"))
            .Where(d => Files(d).Any() && (inside || ProfileSaves.On(installDir, Path.GetFileName(Path.GetDirectoryName(d)!))))
            .OrderByDescending(d => Files(d).Max(File.GetLastWriteTimeUtc)).FirstOrDefault() ?? own;
    }

    private static string? Selected(string installDir)
    {
        try
        {
            var ini = Path.Combine(installDir, "ModOrganizer.ini");
            var l = File.Exists(ini) ? File.ReadLines(ini).FirstOrDefault(x => x.StartsWith("selected_profile=", StringComparison.OrdinalIgnoreCase)) : null;
            var v = l?[(l.IndexOf('=') + 1)..].Trim();
            if (v != null && v.StartsWith("@ByteArray(") && v.EndsWith(')')) v = v[11..^1];
            return v is { Length: > 0 } && v.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? v : null;
        }
        catch { return null; }
    }

    private static IEnumerable<string> Files(string dir) => Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories) : [];

    internal static string NameOf(string rel)
    {
        var i = rel.IndexOfAny(['\\', '/']);
        if (i > 0) return rel[..i];
        return Path.GetFileNameWithoutExtension(rel.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ? rel[..^4] : rel);
    }

    private static Dictionary<string, List<string>> Saves(string dir) => Files(dir).Select(f => Path.GetRelativePath(dir, f))
        .Where(r => !r.EndsWith(Part, StringComparison.Ordinal)).GroupBy(NameOf, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The tests put their own answer here (the real game may be running on this PC).</summary>
    internal static Func<Modlist, bool> Running = BackupService.GameRunning;

    internal const string Part = ".fl-part";

    /// <summary>The saves of the build the player had that the build in use lacks; null when there is nothing to take. "Current" comes
    /// first, then the other separate build; nothing is offered while "Current" itself is in use.</summary>
    public static Offer? For(Settings s, Modlist m)
    {
        try
        {
            var active = SeparateBuild.Active(s, m);
            if (active == SeparateBuild.Current || !s.IsInstalled(m) || FolderOf(m, s.InstallDir(m), false) is not { } to) return null;
            foreach (var kind in new[] { SeparateBuild.Current, SeparateBuild.Funky, SeparateBuild.Custom }.Where(k => k != active))
            {
                if (!SeparateBuild.Installed(s, m, kind) || FolderOf(m, SeparateBuild.Dir(s, m, kind)!, true) is not { } from) continue;
                if (string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) continue;
                var theirs = Saves(from); var have = Saves(to);
                var fresh = theirs.Keys.Where(n => !have.ContainsKey(n)).ToList();
                var same = theirs.Keys.Where(n => have.ContainsKey(n) && theirs[n].Any(r => !SameFile(Path.Combine(from, r), Path.Combine(to, r)))).ToList();
                // he played the old build again after the first copy (chat Starfield: the ship tidied up there first): a save of the same
                // name that is newer there is offered too; one he has played on here since is not
                DateTime Last(string d, List<string> l) => l.Max(r => File.GetLastWriteTimeUtc(Path.Combine(d, r)));
                var newer = same.Count(n => Last(from, theirs[n]) > Last(to, have[n]));
                if (fresh.Count + newer == 0) continue;
                return new(kind, from, to, fresh, same, newer, fresh.Concat(same).SelectMany(n => theirs[n]).Sum(r => new FileInfo(Path.Combine(from, r)).Length));
            }
        }
        catch (Exception e) { AppLog.Write($"take saves {m.Id}: {e.Message}"); }
        return null;
    }

    private static bool SameFile(string a, string b) => File.Exists(b) && new FileInfo(a).Length == new FileInfo(b).Length
        && File.GetLastWriteTimeUtc(a) == File.GetLastWriteTimeUtc(b);

    /// <summary>Copies them. <paramref name="replace"/>: the player agreed to replace the same-named ones (his are set aside first;
    /// when that fails nothing is replaced). A save whose files did not all arrive leaves nothing behind and is named.</summary>
    public static Result Copy(Settings s, Modlist m, Offer o, bool replace)
    {
        if (Running(m)) throw new PlayerError(Loc.T("backup.err.running"));
        var need = o.Bytes + 200_000_000;
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(o.To))!).AvailableFreeSpace < need) throw new PlayerError(Loc.F("saves.own.space", Math.Max(1, Math.Ceiling(need / 1e9))));
        if (replace && o.Same.Count > 0) SaveKeeper.SetAsideSaves(s.InstallDir(m), Path.GetDirectoryName(o.To)!, "before taking saves");
        var theirs = Saves(o.From);
        var failed = new List<string>(); var reason = ""; var done = 0;
        foreach (var name in o.New.Concat(replace ? o.Same : []))
        {
            if (!theirs.TryGetValue(name, out var files)) continue; // gone since the offer
            var parts = new List<string>(); var put = new List<string>();
            try
            {
                // every file of the save first beside its place, then all of them in: never half a save under its name
                foreach (var r in files)
                {
                    var from = Path.Combine(o.From, r); var part = Path.Combine(o.To, r) + Part;
                    SafeFile.CreateDir(Path.GetDirectoryName(part)!);
                    parts.Add(part);
                    SafeFile.Copy(from, part);
                    if (new FileInfo(part).Length != new FileInfo(from).Length) throw new IOException("not copied whole: " + r);
                }
                var old = o.Same.Contains(name);
                foreach (var p in parts) { SafeFile.Move(p, p[..^Part.Length], overwrite: old); if (!old) put.Add(p[..^Part.Length]); }
                done++;
            }
            catch (Exception e)
            {
                failed.Add(name); if (reason.Length == 0) reason = PlayerError.Reason(e);
                AppLog.Write($"take saves {m.Id}: {name}: {e.Message}");
                foreach (var p in parts.Concat(put)) try { if (File.Exists(p)) SafeFile.Delete(p); } catch { }
            }
        }
        AppLog.Write($"take saves {m.Id}: {done} copied from {o.From} into {o.To}, same names {o.Same.Count} ({(replace ? "replaced" : "kept")}), failed {failed.Count}");
        return new(done, failed, reason);
    }
}
