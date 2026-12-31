// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Security.Cryptography;
using System.Text.Json;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// A few loader files (CET, RED4ext, redscript for Cyberpunk) are read by Windows / the game from the game folder
/// before Mod Organizer 2 starts its virtual file system, so MO2 cannot provide them. Before PLAY they are copied
/// from the modlist folder into the game folder; the launcher remembers what it put there, and
/// "Restore clean game" takes exactly that back out (and returns the player's own files it had replaced).
/// The list comes from the catalog ("gameLoaders", "gameCleanup").
/// </summary>
public static class GameLoaders
{
    private sealed class Manifest
    {
        public string GamePath { get; set; } = "";
        public List<Entry> Files { get; set; } = new();
        /// <summary>Mods the player already had in the game folder (some of their files were there before us).</summary>
        public List<string> PlayerMods { get; set; } = new();
    }

    private sealed class Entry
    {
        public string Path { get; set; } = "";
        public string Mod { get; set; } = "";
        public string Sha256 { get; set; } = "";
        /// <summary>The player's own file was there before; a copy is kept in the backup folder.</summary>
        public bool Replaced { get; set; }
    }

    public sealed record Conflict(string Path, string Mod);

    private static string Dir => System.IO.Path.Combine(AppConfig.DataDir, "gamefiles");
    private static string ManifestPath(Modlist ml) => System.IO.Path.Combine(Dir, ml.Id + ".json");
    private static string BackupDir(Modlist ml) => System.IO.Path.Combine(Dir, "backup", ml.Id);

    public static bool Has(Modlist ml) => ml.GameLoaders.Count > 0;

    private static Manifest Load(Modlist ml)
    {
        try
        {
            if (File.Exists(ManifestPath(ml)))
                return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(ManifestPath(ml))) ?? new();
        }
        catch { }
        return new();
    }

    private static void Save(Modlist ml, Manifest m)
    {
        SafeFile.CreateDir(Dir);
        SafeFile.WriteAllText(ManifestPath(ml), JsonSerializer.Serialize(m, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Hash(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    private static string Norm(string rel) => rel.Replace('/', System.IO.Path.DirectorySeparatorChar);

    /// <summary>Enabled mods of the MO2 profile ("+Name" lines of modlist.txt).</summary>
    private static HashSet<string> EnabledMods(Settings s, Modlist ml)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var f = System.IO.Path.Combine(s.InstallDir(ml), "profiles", ml.Mo2Profile, "modlist.txt");
            foreach (var line in File.ReadLines(f))
                if (line.StartsWith('+')) set.Add(line[1..].Trim());
        }
        catch { }
        return set;
    }

    /// <summary>The file inside the modlist: mods\&lt;folder starting with "mod"&gt;\path, an enabled folder first.</summary>
    private static string? Source(Settings s, Modlist ml, GameLoader l, HashSet<string> enabled)
    {
        var mods = System.IO.Path.Combine(s.InstallDir(ml), "mods");
        if (!Directory.Exists(mods)) return null;
        return Directory.GetDirectories(mods)
            .Where(d => System.IO.Path.GetFileName(d).StartsWith(l.Mod, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(d => enabled.Contains(System.IO.Path.GetFileName(d)))
            .Select(d => System.IO.Path.Combine(d, Norm(l.Path)))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Every file the modlist wants in the game folder is there already, byte for byte, and the version about to be installed
    /// brings the same ones: nothing has to be written there. Anything not known for sure (no such mod, another file of it in
    /// the new version, a file that cannot be read) is false.
    /// </summary>
    public static bool AllInPlace(Settings s, Modlist ml, string gamePath)
    {
        try
        {
            if (!Has(ml)) return true;
            // always the newest list: "Current" reads its own old one, but the update brings the newest files
            var next = Mo2Profile.IsNexusList(ml) ? Addons.Newest(ml.Id, "main") : null;
            if (next == null && (Mo2Profile.IsNexusList(ml) || s.InstalledVersion(ml) != ml.Version)) return false;
            // the build in use and the player's other builds of this modlist: a build started beside the old one is still empty
            var mods = new[] { s.InstallDir(ml) }.Concat(s.BuildDirs.TryGetValue(ml.Id, out var d) ? d.Values : Enumerable.Empty<string>())
                .Select(x => System.IO.Path.Combine(x, "mods")).Where(Directory.Exists)
                .SelectMany(Directory.GetDirectories).ToList();
            foreach (var l in ml.GameLoaders)
            {
                var dst = System.IO.Path.Combine(gamePath, Norm(l.Path));
                if (!File.Exists(dst)) return false;
                bool Named(string folder) => folder.StartsWith(l.Mod, StringComparison.OrdinalIgnoreCase);
                var want = next?.Mods.Where(x => Named(x.ModFolder)).ToList();
                var src = mods.Where(f => Named(System.IO.Path.GetFileName(f)) && File.Exists(System.IO.Path.Combine(f, Norm(l.Path)))
                    && (want == null || AddonService.InstalledFileId(f) != 0 && want.Any(x => AddonService.IsCurrentAt(f, x)))).ToList();
                var hash = Hash(dst);
                if (src.Count == 0 || src.Any(f => Hash(System.IO.Path.Combine(f, Norm(l.Path))) != hash)) return false;
            }
            return true;
        }
        catch (Exception ex) { AppLog.Write($"loaders {ml.Id}: not compared: {ex.Message}"); return false; }
    }

    /// <summary>Player's own (not ours) loader files that differ from the modlist's ones.</summary>
    public static List<Conflict> Conflicts(Settings s, Modlist ml, string gamePath)
    {
        var man = Load(ml);
        var enabled = EnabledMods(s, ml);
        var list = new List<Conflict>();
        foreach (var l in ml.GameLoaders)
        {
            var src = Source(s, ml, l, enabled);
            var dst = System.IO.Path.Combine(gamePath, Norm(l.Path));
            if (src == null || !File.Exists(dst)) continue;
            if (man.Files.Any(e => e.Path.Equals(l.Path, StringComparison.OrdinalIgnoreCase))) continue;
            if (!Hash(src).Equals(Hash(dst), StringComparison.OrdinalIgnoreCase)) list.Add(new Conflict(l.Path, l.Mod));
        }
        return list;
    }

    /// <summary>
    /// Puts the loaders into the game folder. <paramref name="replaceOwn"/>: the player agreed to replace
    /// their own different files (they are backed up). Returns the loaders that could not be found in the modlist.
    /// </summary>
    public static List<string> Ensure(Settings s, Modlist ml, string gamePath, bool replaceOwn) => Ensure(s, ml, gamePath, replaceOwn, out _);

    /// <summary>The same; <paramref name="restored"/> = loaders that were gone from the modlist folder and came back from their archive.</summary>
    public static List<string> Ensure(Settings s, Modlist ml, string gamePath, bool replaceOwn, out List<string> restored)
    {
        var man = Load(ml);
        if (!string.Equals(man.GamePath, gamePath, StringComparison.OrdinalIgnoreCase) && man.Files.Count == 0) man.GamePath = gamePath;
        var enabled = EnabledMods(s, ml);
        var missing = new List<string>();
        restored = new List<string>();
        AppLog.Write($"loaders {ml.Id}: {ml.GameLoaders.Count} files → game folder {gamePath}");
        foreach (var l in ml.GameLoaders)
        {
            var src = Source(s, ml, l, enabled);
            if (src == null)
            {
                LogMissing(s, ml, l);
                // (player 041: an antivirus removed RED4ext.dll and CET from the modlist folder): take the file
                // back out of the mod's own archive in downloads. Not in the Nexus version.
                if (!AppConfig.NexusEdition && Repair(s, ml, l, enabled) is { } back) { src = back; restored.Add(l.Path); }
                else { missing.Add(l.Path); continue; }
            }
            var dst = System.IO.Path.Combine(gamePath, Norm(l.Path));
            var srcHash = Hash(src);
            var ours = man.Files.FirstOrDefault(e => e.Path.Equals(l.Path, StringComparison.OrdinalIgnoreCase));
            if (File.Exists(dst))
            {
                var dstHash = Hash(dst);
                if (dstHash.Equals(srcHash, StringComparison.OrdinalIgnoreCase))
                {
                    if (ours != null) ours.Sha256 = srcHash;
                    else if (!man.PlayerMods.Contains(l.Mod)) man.PlayerMods.Add(l.Mod);
                    continue; // already the right file (ours, or the player's identical one: then it stays theirs)
                }
                if (ours == null)
                {
                    if (!man.PlayerMods.Contains(l.Mod)) man.PlayerMods.Add(l.Mod);
                if (!replaceOwn) continue;
                    var bak = System.IO.Path.Combine(BackupDir(ml), Norm(l.Path));
                    SafeFile.CreateDir(System.IO.Path.GetDirectoryName(bak)!);
                    SafeFile.Copy(dst, bak);
                    ours = new Entry { Path = l.Path, Mod = l.Mod, Replaced = true };
                    man.Files.Add(ours);
                }
            }
            else if (ours == null)
            {
                ours = new Entry { Path = l.Path, Mod = l.Mod };
                man.Files.Add(ours);
            }
            SafeFile.CreateDir(System.IO.Path.GetDirectoryName(dst)!);
            SafeFile.Copy(src, dst);
            ours.Sha256 = srcHash;
            man.GamePath = gamePath;
            Save(ml, man);
        }
        Save(ml, man);
        return missing;
    }

    /// <summary>(Cyberpunk chat, player 041): which file was not found and where it was looked for.</summary>
    private static void LogMissing(Settings s, Modlist ml, GameLoader l)
    {
        try
        {
            var mods = System.IO.Path.Combine(s.InstallDir(ml), "mods");
            var dirs = Directory.Exists(mods)
                ? Directory.GetDirectories(mods).Where(d => System.IO.Path.GetFileName(d).StartsWith(l.Mod, StringComparison.OrdinalIgnoreCase)).ToList()
                : new List<string>();
            AppLog.Write($"loader missing: {l.Path} (mod \"{l.Mod}*\") — " + (dirs.Count == 0
                ? $"no folder {mods}\\{l.Mod}*" + (Directory.Exists(mods) ? "" : " (no mods folder)")
                : "looked in " + string.Join(" | ", dirs.Select(d => System.IO.Path.Combine(d, Norm(l.Path))))));
        }
        catch (Exception ex) { AppLog.Write($"loader missing: {l.Path} — {ex.Message}"); }
    }

    /// <summary>
    /// The loader is gone from its mod folder: find the mod's archive in the downloads folder (meta.ini installationFile,
    /// or an archive named like the mod) and take just that file out of it into the mod folder. null = not possible.
    /// </summary>
    private static string? Repair(Settings s, Modlist ml, GameLoader l, HashSet<string> enabled)
    {
        try
        {
            var mods = System.IO.Path.Combine(s.InstallDir(ml), "mods");
            var dir = Directory.Exists(mods) ? Directory.GetDirectories(mods)
                .Where(d => System.IO.Path.GetFileName(d).StartsWith(l.Mod, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => enabled.Contains(System.IO.Path.GetFileName(d))).FirstOrDefault() : null;
            if (dir == null) { AppLog.Write($"loader repair {l.Path}: no mod folder"); return null; }
            var downloads = s.DownloadsDir(ml);
            var candidates = new List<string>();
            var meta = System.IO.Path.Combine(dir, "meta.ini");
            if (File.Exists(meta) && File.ReadLines(meta).FirstOrDefault(x => x.StartsWith("installationFile=", StringComparison.OrdinalIgnoreCase)) is { } line)
            {
                var name = System.IO.Path.GetFileName(line[17..].Trim().Replace('/', '\\')); // the path is from the modlist author's PC: the name only
                if (name.Length > 0) candidates.Add(System.IO.Path.Combine(downloads, name));
            }
            if (Directory.Exists(downloads))
                candidates.AddRange(Directory.EnumerateFiles(downloads)
                    .Where(f => Letters(System.IO.Path.GetFileName(f)).StartsWith(Letters(l.Mod), StringComparison.Ordinal)) // "RED4ext 2380" ↔ "RED4ext-2380-176919.zip"
                    .Where(f => System.IO.Path.GetExtension(f).ToLowerInvariant() is ".zip" or ".7z" or ".rar"));
            var dst = System.IO.Path.Combine(dir, Norm(l.Path));
            foreach (var a in candidates.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists))
            {
                try
                {
                    if (Archives.ExtractOne(a, l.Path, dst) is { } key)
                    {
                        AppLog.Write($"loader repaired: {l.Path} ← {System.IO.Path.GetFileName(a)} ({key}) → {dst}");
                        return dst;
                    }
                }
                catch (Exception ex) { AppLog.Write($"loader repair {l.Path} from {System.IO.Path.GetFileName(a)}: {ex.Message}"); }
            }
            AppLog.Write($"loader repair {l.Path}: no archive with it in {downloads} (tried {candidates.Distinct(StringComparer.OrdinalIgnoreCase).Count(File.Exists)})");
        }
        catch (Exception ex) { AppLog.Write($"loader repair {l.Path}: {ex.Message}"); }
        return null;
    }

    private static string Letters(string x) => new(x.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Something of ours is in the game folder.</summary>
    public static bool Placed(Modlist ml) => Load(ml).Files.Count > 0;

    /// <summary>
    /// 0.1.21: mods the player put into the game folder by hand. They load together with the modlist and often
    /// break it (support #176: an old ACU plugin stopped the game at start). Cyberpunk 2077 only, for now; the
    /// launcher only warns, it never moves or deletes them. Paths from we.
    /// </summary>
    public static List<string> ForeignMods(Modlist ml, string gamePath)
    {
        var found = new List<string>();
        if (!ml.Game.Contains("cyberpunk", StringComparison.OrdinalIgnoreCase) && ml.Id != "neon-nights") return found;
        var ours = new HashSet<string>(ml.GameLoaders.Select(l => Norm(l.Path))
            .Concat(ml.GameCleanup.Select(c => Norm(c.Path))), StringComparer.OrdinalIgnoreCase);
        // the game itself puts an empty mods\.stub: not a player's mod
        bool Skip(string rel) => ours.Contains(rel) || rel.EndsWith(".log", StringComparison.OrdinalIgnoreCase)
            || System.IO.Path.GetFileName(rel).Equals(".stub", StringComparison.OrdinalIgnoreCase);
        void Scan(string relDir, string pattern, bool folders)
        {
            try
            {
                var dir = System.IO.Path.Combine(gamePath, Norm(relDir));
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.EnumerateFiles(dir, pattern))
                {
                    var rel = System.IO.Path.GetRelativePath(gamePath, f);
                    if (!Skip(rel)) found.Add(rel);
                }
                if (!folders) return;
                foreach (var d in Directory.EnumerateDirectories(dir))
                {
                    var rel = System.IO.Path.GetRelativePath(gamePath, d);
                    if (!Skip(rel) && Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)
                            .Any(x => !x.EndsWith(".log", StringComparison.OrdinalIgnoreCase)))
                        found.Add(rel + System.IO.Path.DirectorySeparatorChar);
                }
            }
            catch { /* an unreadable folder is not worth stopping PLAY */ }
        }
        Scan(@"bin\x64\plugins\cyber_engine_tweaks\mods", "*", true);
        Scan(@"red4ext\plugins", "*", true);
        Scan(@"archive\pc\mod", "*", true);
        Scan("mods", "*", true);
        Scan(@"r6\scripts", "*", true);
        Scan(@"r6\tweaks", "*", true);
        Scan(@"r6\input", "*.xml", false);
        Scan(@"bin\x64", "*.asi", false);
        // proxy DLLs other loaders use; 0.1.23 (support 9000000000031): a stray CET version.dll in CrashReporter stopped
        // the game at start (error 126). Ours (CET's own bin\x64\version.dll) are skipped by the gameLoaders list.
        foreach (var dll in new[] { "dinput8.dll", "d3d11.dll", "dxgi.dll", "version.dll", "winmm.dll", @"CrashReporter\version.dll" })
        {
            var rel = System.IO.Path.Combine("bin", "x64", dll);
            if (File.Exists(System.IO.Path.Combine(gamePath, rel)) && !Skip(rel)) found.Add(rel);
        }
        return found;
    }

    /// <summary>Where the game itself keeps the mods installed in its own menu (mod.io, 5784 = Cyberpunk 2077), for all Windows users.</summary>
    internal static string ModIoFolder = System.IO.Path.Combine(Environment.GetEnvironmentVariable("PUBLIC") is { Length: > 0 } p ? p
        : System.IO.Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments)) ?? "", "mod.io", "5784", "mods");

    /// <summary>(support 108, 116): how many mods installed in the game's own menu there are. They load together with Runner Nights
    /// and it crashed in the main menu; taking them out helped, switching them off did not. Only Runner Nights: game 2.5 has not such a menu.</summary>
    public static int ModIoMods(Modlist ml)
    {
        try
        {
            return ml.Id != "neon-nights-251" || !Directory.Exists(ModIoFolder) ? 0
                : Directory.EnumerateDirectories(ModIoFolder).Count(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any());
        }
        catch { return 0; }
    }

    /// <summary>
    /// Takes our loaders out of the game folder (only files that are still exactly ours), puts the player's
    /// replaced files back, and removes what those mods created next to them (logs, settings).
    /// Returns files that were left because the player changed them.
    /// </summary>
    public static List<string> Clean(Modlist ml)
    {
        var man = Load(ml);
        var kept = new List<string>();
        if (man.Files.Count == 0 || string.IsNullOrEmpty(man.GamePath)) return kept;
        var game = man.GamePath;
        var ourMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in man.Files)
        {
            var dst = System.IO.Path.Combine(game, Norm(e.Path));
            try
            {
                if (File.Exists(dst) && !Hash(dst).Equals(e.Sha256, StringComparison.OrdinalIgnoreCase)) { kept.Add(e.Path); continue; }
                var bak = System.IO.Path.Combine(BackupDir(ml), Norm(e.Path));
                if (e.Replaced && File.Exists(bak)) SafeFile.Copy(bak, dst);
                else if (File.Exists(dst)) SafeFile.Delete(dst);
                if (!man.PlayerMods.Contains(e.Mod)) ourMods.Add(e.Mod);
            }
            catch { kept.Add(e.Path); }
        }
        // what the mods created themselves — only for mods the player did not have before
        foreach (var c in ml.GameCleanup.Where(c => ourMods.Contains(c.Mod)))
        {
            var p = System.IO.Path.Combine(game, Norm(c.Path));
            try
            {
                if (Directory.Exists(p)) SafeFile.DeleteDir(p, true);
                else if (File.Exists(p)) SafeFile.Delete(p);
            }
            catch { kept.Add(c.Path); }
        }
        // empty folders left behind (e.g. red4ext, bin\x64\plugins)
        foreach (var e in man.Files.Select(e => e.Path).Concat(ml.GameCleanup.Select(c => c.Path)))
        {
            var d = System.IO.Path.GetDirectoryName(System.IO.Path.Combine(game, Norm(e)));
            while (d != null && d.Length > game.Length && Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any())
            {
                try { SafeFile.DeleteDir(d); } catch { break; }
                d = System.IO.Path.GetDirectoryName(d);
            }
        }
        if (kept.Count == 0)
        {
            try { SafeFile.Delete(ManifestPath(ml)); } catch { }
            try { if (Directory.Exists(BackupDir(ml))) SafeFile.DeleteDir(BackupDir(ml), true); } catch { }
        }
        else
        {
            man.Files = man.Files.Where(e => kept.Contains(e.Path)).ToList();
            Save(ml, man);
        }
        return kept;
    }
}
