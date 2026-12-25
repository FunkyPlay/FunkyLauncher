// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.IO;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// several builds for one game folder. One build is in the game, the others wait in
/// &lt;game&gt;\_FunkyPlay\builds\&lt;id&gt;. A switch moves files, it never downloads again: our files of the build in the game go
/// to builds\&lt;id&gt;\files (the player's own changes travel with them), the game's files they replaced come back from the
/// backup; the other build comes back the same way, its replaced game files backed up anew from the game as it is now.
/// Every step can be done twice (a switch broken off halfway goes on or goes back from switch.txt).
/// In _FunkyPlay per build: installed.txt, backup, retired, stamps.txt, gamever.txt; shared: active.txt, clean.txt,
/// switch.txt, builds.
/// </summary>
public static partial class GtaInstallService
{
    public const string BuildFunky = "funky", BuildCurrent = "current", BuildCustom = "custom";

    private static string BuildsDir(string game) => Path.Combine(OursDir(game), "builds");
    private static string BuildDir(string game, string id) => Path.Combine(BuildsDir(game), id);
    private static string ActiveFile(string game) => Path.Combine(OursDir(game), "active.txt");
    private static string SwitchFile(string game) => Path.Combine(OursDir(game), "switch.txt");
    private static string StampsFile(string game) => Path.Combine(OursDir(game), "stamps.txt");
    private static string GameVerFile(string game) => Path.Combine(OursDir(game), "gamever.txt");
    private static string CleanFile(string game) => Path.Combine(OursDir(game), "clean.txt");
    private static readonly string[] PerBuild = { "installed.txt", "stamps.txt", "gamever.txt" };

    /// <summary>The version of GTA5_Enhanced.exe (its size when it has none).</summary>
    internal static string ExeVersion(string game)
    {
        var f = Path.Combine(game, GameExe);
        if (!File.Exists(f)) return "";
        try { var v = FileVersionInfo.GetVersionInfo(f).FileVersion; if (!string.IsNullOrWhiteSpace(v)) return v.Trim(); } catch { }
        return "size " + new FileInfo(f).Length;
    }

    private static string? Stamp(string game, string rel)
    {
        var f = Path.Combine(game, rel);
        return File.Exists(f) ? StampOf(rel, f) : null;
    }

    private static string StampOf(string rel, string file)
    {
        var i = new FileInfo(file);
        return $"{rel}\t{i.Length}\t{i.LastWriteTimeUtc.Ticks}";
    }

    private static Dictionary<string, string> ReadStamps(string file)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(file)) return d;
        foreach (var l in File.ReadAllLines(file))
        {
            var t = l.IndexOf('\t');
            if (t > 0) d[l[..t]] = l;                                  // the last line of a file wins
        }
        return d;
    }

    /// <summary>Names and sizes of the game folder before our first mod (only read, not the files' contents).</summary>
    private static void WriteCleanList(string game)
    {
        if (File.Exists(CleanFile(game))) return;
        SafeFile.CreateDir(OursDir(game));
        SafeFile.WriteAllLines(CleanFile(game), GameFiles(game).Select(r => $"{r}\t{new FileInfo(Path.Combine(game, r)).Length}"));
    }

    private static IEnumerable<string> GameFiles(string game)
    {
        var ours = OursDir(game) + "\\";
        return Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(ours, StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(game, f));
    }

    // ---------------------------------------------------------------- which build is where

    /// <summary>The build in the game: active.txt, or "current" for a game with mods from before builds (0.1.30 and older).</summary>
    public static string? ActiveBuild(string game)
    {
        if (File.Exists(ActiveFile(game)))
        {
            var id = File.ReadAllText(ActiveFile(game)).Split('\t', '\r', '\n')[0].Trim();
            if (id.Length > 0) return id;
        }
        return IsInstalled(game) ? BuildCurrent : null;
    }

    /// <summary>The version (0 Standard, 1 High, 2 Ultra) the active build was installed with, when known.</summary>
    public static int? ActiveLevel(string game)
    {
        if (!File.Exists(ActiveFile(game))) return null;
        var p = File.ReadAllText(ActiveFile(game)).Split('\t', '\r', '\n');
        return p.Length > 1 && int.TryParse(p[1], out var l) ? l : null;
    }

    public static void SetActive(string game, string id, int level)
    {
        SafeFile.CreateDir(OursDir(game));
        SafeFile.WriteAllText(ActiveFile(game), $"{id}\t{level}");
    }

    public static bool IsShelved(string game, string id) => File.Exists(Path.Combine(BuildDir(game, id), "installed.txt"));
    /// <summary>no mods in the game, but a whole build waits on the disk ("Restore clean game" sets it aside, Play brings it back).</summary>
    public static bool IsSetAside(Settings s, Modlist m)
    {
        try
        {
            return m.Installer == "gta" && m.IsReleased && s.InstallDirs.TryGetValue(GameKey, out var g) && !string.IsNullOrEmpty(g) && !IsInstalled(g)
                && new[] { BuildFunky, BuildCurrent, BuildCustom }.Any(id => IsShelved(g, id) && !IsIncomplete(g, id));
        }
        catch { return false; }
    }
    public static bool IsIncomplete(string game, string id) => File.Exists(Path.Combine(BuildDir(game, id), "incomplete"));
    public static int? ShelvedLevel(string game, string id)
    {
        var f = Path.Combine(BuildDir(game, id), "level.txt");
        return File.Exists(f) && int.TryParse(File.ReadAllText(f).Trim(), out var l) ? l : null;
    }

    private static List<string> PlusLines(IEnumerable<string> journal) =>
        journal.Where(l => l.StartsWith("+ ") && l.Length > 2).Select(l => l[2..]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // ---------------------------------------------------------------- packs NVE's list still names

    /// <summary>
    /// a pack of ours that NVE's own dlclist.xml names stays in mods\update\x64\dlcpacks when its build goes
    /// aside. The game's journal keeps such a
    /// pack as "n &lt;build&gt;\t&lt;rel&gt;": whose it is, so nothing is doubled when that build comes back.
    /// </summary>
    private const string KeptMark = "n ";
    private const string PacksRel = @"mods\update\x64\dlcpacks\";

    /// <summary>The pack folder a file of ours lies in (mods\update\x64\dlcpacks\&lt;pack&gt;\...), or null.</summary>
    internal static string? PackOf(string rel) =>
        rel.StartsWith(PacksRel, StringComparison.OrdinalIgnoreCase) && rel.Length > PacksRel.Length && rel[PacksRel.Length..].Contains('\\')
            ? rel[PacksRel.Length..].Split('\\')[0] : null;

    /// <summary>The packs NVE's list names (dlcpacks:/&lt;name&gt;/), read only. Empty without NVE's list.</summary>
    internal static HashSet<string> NveListedPacks(string game)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var file = NveDlclist(game);
        if (!File.Exists(file)) return set;
        try
        {
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file),
                         @"<Item>\s*dlcpacks:[\\/]+([^\\/<\s]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                set.Add(m.Groups[1].Value);
        }
        catch { }
        return set;
    }

    public sealed record KeptPack(string Build, string Rel);

    /// <summary>Packs left in the game for NVE: whose build and which file.</summary>
    public static List<KeptPack> NveKept(string game)
    {
        if (!File.Exists(InstalledList(game))) return new();
        return File.ReadAllLines(InstalledList(game)).Where(l => l.StartsWith(KeptMark)).Select(l => l[KeptMark.Length..].Split('\t', 2))
            .Where(p => p.Length == 2).Select(p => new KeptPack(p[0], p[1])).ToList();
    }

    /// <summary>
    /// point 3: the player took NVE away (its list is gone or no longer names the pack): the packs left for it
    /// go to their own build now, or Simple Mods Loader (it adds every pack in mods\update\x64\dlcpacks by itself, notes
    /// ) would load them into the build in the game. Called before a switch, "Play" and "Restore clean game".
    /// </summary>
    public static List<string> ReleaseNveKept(string game)
    {
        var moved = new List<string>();
        var list = InstalledList(game);
        if (!File.Exists(list)) return moved;
        var lines = File.ReadAllLines(list);
        if (!lines.Any(l => l.StartsWith(KeptMark))) return moved;
        var listed = NveListedPacks(game);
        var keep = new List<string>();
        foreach (var l in lines)
        {
            if (!l.StartsWith(KeptMark)) { keep.Add(l); continue; }
            var p = l[KeptMark.Length..].Split('\t', 2);
            if (p.Length != 2 || Path.IsPathRooted(p[1]) || p[1].Split('\\', '/').Contains("..")) continue;   // a broken line is dropped, nothing moves
            var src = Path.Combine(game, p[1]);
            if (PackOf(p[1]) is { } pk && listed.Contains(pk) && File.Exists(src)) { keep.Add(l); continue; }
            if (File.Exists(src))
            {
                var dst = Path.Combine(BuildDir(game, p[0]), "files", p[1]);
                try
                {
                    if (File.Exists(dst)) SafeFile.Delete(src);              // the build has it already: the copy here goes
                    else MoveFile(src, dst);
                    moved.Add(p[1]);
                }
                catch (Exception ex) { AppLog.Write($"gta nve kept {p[1]}: {ex.Message}"); keep.Add(l); continue; }
            }
        }
        SafeFile.WriteAllLines(list, keep);
        if (moved.Count > 0) { RemoveEmptyDirs(game); AppLog.Write($"gta nve kept: {moved.Count} packs went to their build (NVE no longer names them)"); }
        return moved;
    }

    /// <summary>A pack kept for one build that the build in the game now has too (installed or brought): it is that one's now.</summary>
    private static void DropClaimed(string game)
    {
        var list = InstalledList(game);
        if (!File.Exists(list)) return;
        var lines = File.ReadAllLines(list);
        var ours = PlusLines(lines).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var keep = lines.Where(l => !(l.StartsWith(KeptMark) && l[KeptMark.Length..].Split('\t', 2) is { Length: 2 } p && ours.Contains(p[1]))).ToList();
        if (keep.Count != lines.Length) SafeFile.WriteAllLines(list, keep);
    }

    /// <summary>The lines of NVE's list that name our packs in the game (in the build there or kept): what "Restore clean game" asks to take out.</summary>
    public static List<string> NveLinesOfOurPacks(string game)
    {
        if (!File.Exists(InstalledList(game))) return new();
        var listed = NveListedPacks(game);
        var lines = File.ReadAllLines(InstalledList(game));
        return PlusLines(lines).Concat(NveKept(game).Select(k => k.Rel)).Select(PackOf).Where(p => p != null && listed.Contains(p!))
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(p => "<Item>dlcpacks:/" + p + "/</Item>").ToList();
    }

    /// <summary>Bytes and files of a build: in the game (by its journal) or waiting in builds.</summary>
    /// <summary>For --shots only: sizes like a real build's instead of the made-up folders' few MB.</summary>
    internal static Dictionary<string, (long Bytes, int Files)>? ShotSizes;

    public static (long Bytes, int Files) BuildSize(string game, string id)
    {
        if (ShotSizes != null && ShotSizes.TryGetValue(id, out var shot)) return shot;
        if (ActiveBuild(game) == id && File.Exists(InstalledList(game)))
        {
            long b = 0; var n = 0;
            foreach (var rel in PlusLines(File.ReadAllLines(InstalledList(game))))
            {
                var f = Path.Combine(game, rel);
                if (File.Exists(f)) { b += new FileInfo(f).Length; n++; }
            }
            return (b, n);
        }
        var d = BuildDir(game, id);
        if (!Directory.Exists(d)) return (0, 0);
        // the mods' files and their data, not the build's own notes
        var files = new[] { "files", "data" }.Select(n => Path.Combine(d, n)).Where(Directory.Exists)
            .SelectMany(x => Directory.EnumerateFiles(x, "*", SearchOption.AllDirectories)).ToList();
        return (files.Sum(f => new FileInfo(f).Length), files.Count);
    }

    // ---------------------------------------------------------------- checks before anything moves

    public sealed record JournalCheck(bool Ok, string Reason, List<string> Missing);

    /// <summary>
    /// Can the build in the game be moved aside? Not when its journal cannot be read or names a path outside the game,
    /// or a saved original of a game file cannot be read (then the game is not touched, "verify files in
    /// Steam / Rockstar"). Files of ours the player deleted himself are only listed: the rest can still be moved.
    /// </summary>
    public static JournalCheck CheckJournal(string game)
    {
        var missing = new List<string>();
        string[] journal;
        try { journal = File.Exists(InstalledList(game)) ? File.ReadAllLines(InstalledList(game)) : Array.Empty<string>(); }
        catch (Exception ex) { return new(false, Loc.F("gta.sw.err.journal", FunkyLauncher.Core.PlayerError.Reason(ex)), missing); }
        foreach (var rel in PlusLines(journal))
        {
            if (Path.IsPathRooted(rel) || rel.Split('\\', '/').Contains("..")) return new(false, Loc.F("gta.sw.err.journal", rel), missing);
            if (!File.Exists(Path.Combine(game, rel)) && !File.Exists(Path.Combine(BackupDir(game), rel))) missing.Add(rel);
        }
        try
        {
            if (Directory.Exists(BackupDir(game)))
                foreach (var f in Directory.EnumerateFiles(BackupDir(game), "*", SearchOption.AllDirectories))
                    using (File.OpenRead(f)) { }
        }
        catch (Exception ex) { return new(false, Loc.F("gta.sw.err.backup", FunkyLauncher.Core.PlayerError.Reason(ex)), missing); }
        return new(true, "", missing);
    }

    public sealed record SwitchCheck(bool CanStart, string Reason, List<string> MissingFiles, List<string> MissingArchives, long ShelveBytes, long NeedBytes, bool NoSpace = false);

    /// <summary>(the "Before installing" window): not enough room for a new build in the game's disk, as a line; null = enough or unknown.</summary>
    public static string? SpaceShort(string game, Plan plan)
    {
        var need = plan.Install.Where(x => x.UserArchive == null && !string.IsNullOrEmpty(x.Archive.LocalFileName)).Sum(x => x.Archive.Size * 2);
        try
        {
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(game))!).AvailableFreeSpace;
            return free < need ? Loc.F("gta.before.space", Gb(need), Gb(free)) : null;
        }
        catch { return null; }
    }

    /// <summary>some archive of the plan is still to come from Nexus (the login is needed for it).</summary>
    public static bool NeedsNexus(Plan plan, string downloads) => plan.Install.Any(x => x.UserArchive == null && x.Download is not { Url.Length: > 0 }
        && x.Nexus.ModId > 0 && !string.IsNullOrEmpty(x.Archive.LocalFileName) && !ManualQueue.IsPresent(downloads, x.Archive.LocalFileName, x.Archive.Size));

    public static bool GameRunning() =>
        Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameExe)).Length > 0;

    /// <summary>
    /// Everything the switch needs, before any file moves: the game closed, the journal of the build in the
    /// game readable, for a build never installed here its archives downloaded and checked (and Script Hook V), room on
    /// the disk. <paramref name="plan"/> is the target's plan; null for a build waiting complete in builds.
    /// </summary>
    public static SwitchCheck CheckSwitch(string game, string to, Plan? plan, string downloads, Func<bool>? running = null)
    {
        var none = new List<string>();
        if ((running ?? GameRunning)()) return new(false, Loc.T("gta.err.running"), none, none, 0, 0);
        var from = ActiveBuild(game);
        var j = from != null ? CheckJournal(game) : new JournalCheck(true, "", none);
        if (!j.Ok) return new(false, j.Reason, j.Missing, none, 0, 0);
        var shelve = from != null ? BuildSize(game, from).Bytes : 0;
        long need = 0;
        var archives = new List<string>();
        if (!IsShelved(game, to) || IsIncomplete(game, to))
        {
            if (plan == null) return new(false, Loc.T("gta.status.blocked"), j.Missing, none, shelve, 0);
            if (plan.Blocking.Any()) return new(false, Loc.F("gta.sw.err.manual", string.Join(", ", plan.Blocking.Select(b => b.Mod.Shown))), j.Missing, none, shelve, 0);
            foreach (var x in plan.Install)
            {
                if (x.UserArchive != null || string.IsNullOrEmpty(x.Archive.LocalFileName)) continue;
                need += x.Archive.Size * 2;                                   // unpacked next to the game, then laid down
                if (!ManualQueue.IsPresent(downloads, x.Archive.LocalFileName, x.Archive.Size)) archives.Add(x.Shown);
            }
            if (archives.Count > 0) return new(false, Loc.F("gta.sw.err.archives", archives.Count), j.Missing, archives, shelve, need);
        }
        try
        {
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(game))!).AvailableFreeSpace;
            if (free < need) return new(false, Loc.F("gta.sw.err.space", Gb(need), Gb(free)), j.Missing, archives, shelve, need, NoSpace: true);
        }
        catch { }
        return new(true, "", j.Missing, archives, shelve, need);
    }

    public static string Gb(long bytes) => bytes >= 1L << 30
        ? (bytes / (double)(1L << 30)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', Loc.Lang == "ru" ? ',' : '.') + (Loc.Lang == "ru" ? " ГБ" : " GB")
        : Math.Max(1, bytes >> 20) + (Loc.Lang == "ru" ? " МБ" : " MB");

    // ---------------------------------------------------------------- moving a build aside and back

    public sealed record MoveResult(int Moved, List<string> Errors, List<string> NotRestored, bool GameUpdated);

    /// <summary>Saved originals that are only the player's or NaturalVision's, never the game's own (a game update does not touch them).</summary>
    private static bool IsPlayersFile(string rel) =>
        rel.StartsWith("onigiri\\", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(rel).StartsWith("ReShade", StringComparison.OrdinalIgnoreCase)
        || Path.GetFileName(rel).StartsWith("NVE", StringComparison.OrdinalIgnoreCase);

    /// <summary>The game version the build's backups were taken with: gamever.txt, for older journals the version the packs were made for.</summary>
    private static string BackupGameVersion(string dir, Func<string?>? packVersion)
    {
        var f = Path.Combine(dir, "gamever.txt");
        if (File.Exists(f)) return File.ReadAllText(f).Trim();
        return (packVersion ?? (() => LoadPack("main")?.GameVersion))() ?? "";
    }

    /// <summary>A copy written anew, never into the old file (a hard-linked file must not change its original).</summary>
    private static void CopyFresh(string src, string dst)
    {
        if (File.Exists(dst)) SafeFile.Delete(dst);
        SafeFile.Copy(src, dst, overwrite: false);
    }

    /// <summary>Deletes a file, trying again a few times while it is held for a moment by another program; true when it is gone.</summary>
    internal static bool DeleteSure(string f)
    {
        for (var i = 0; i < 5; i++)
        {
            try { if (File.Exists(f)) SafeFile.Delete(f); return true; }
            catch (IOException) { Thread.Sleep(100 * (i + 1)); }
            catch (UnauthorizedAccessException) { Thread.Sleep(100 * (i + 1)); }
        }
        return !File.Exists(f);
    }

    private static void MoveFile(string src, string dst)
    {
        SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
        SafeFile.Move(src, dst);
    }

    /// <summary>Does the saved original of a file go back into the game when the build is set aside (see <see cref="Shelve"/>).</summary>
    private static bool ComesBack(string rel, string ours, Dictionary<string, string> stamps, bool updated) =>
        IsPlayersFile(rel) || (stamps.TryGetValue(rel, out var st) && File.Exists(ours) ? StampOf(rel, ours) == st : !updated);

    /// <summary>
    /// Script Hook V in the game may belong to the build that is there now: it goes aside with that
    /// build, and the next one was put in without it while the launcher said "Done". Such a step of another build is not done:
    /// the player gives the archive first. A file he put in himself (not in our journal, or saved by us and going back) stays.
    /// </summary>
    internal static void MarkLeaving(Plan plan, string game, string downloads, string id, Func<string?>? packVersion = null)
    {
        var active = ActiveBuild(game);
        // in the middle of a switch the old build has already gone: what is in the game belongs to the new one
        if (active == null || active == id || PendingSwitch(game) is { Step: not "shelve" } || !File.Exists(InstalledList(game))) return;
        var ours = PlusLines(File.ReadAllLines(InstalledList(game))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stamps = ReadStamps(StampsFile(game));
        var was = BackupGameVersion(OursDir(game), packVersion);
        var updated = was.Length == 0 || was != ExeVersion(game);
        bool Stays(string file)
        {
            var rel = Path.GetRelativePath(game, file);
            return !ours.Contains(rel) || File.Exists(Path.Combine(BackupDir(game), rel)) && ComesBack(rel, file, stamps, updated);
        }
        bool StaysAll(Mod x) => x.Install.Check.Where(c => !c.Contains("{downloads}")).All(c =>
        {
            var p = Expand(c, plan.Main, game, downloads, plan.Nve);
            if (p.Contains('*')) return Directory.EnumerateFiles(Path.GetDirectoryName(p)!, Path.GetFileName(p)).Any(Stays);
            return Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Any(Stays) || !Directory.EnumerateFileSystemEntries(p).Any() : Stays(p);
        });
        for (var i = 0; i < plan.Manual.Count; i++)
            if (plan.Manual[i].Done && !StaysAll(plan.Manual[i].Mod)) plan.Manual[i] = plan.Manual[i] with { Done = false, Leaves = true };
    }

    /// <summary>
    /// The build in the game goes to builds\&lt;id&gt;: our files, the files the mods made while the game ran (scripts: the
    /// Persistence garage, the settings of script mods), the journal; the game's files come back from the backup. A saved
    /// original is not put back when the game has been updated since: then the file there is the game's new one
    /// (it is no longer ours), or for an old journal without sizes the game version differs; the original stays in
    /// builds\&lt;id&gt;\old-backup and the player is told to verify the files in Steam / Rockstar.
    /// </summary>
    public static MoveResult Shelve(string game, string id, bool incomplete = false, Func<string?>? packVersion = null, bool keepNve = true)
    {
        var b = BuildDir(game, id);
        var files = Path.Combine(b, "files");
        var errors = new List<string>();
        var notRestored = new List<string>();
        var moved = 0;
        SafeFile.CreateDir(b);
        // 1. the build's own state first (a second run finds it there and goes on). While the build is still marked as the one in
        // the game (active.txt names it: the shelve has not finished), its state is taken from the game again, so a leftover
        // file in builds\<id> from an earlier time is never trusted
        var inGame = File.Exists(ActiveFile(game)) && File.ReadAllText(ActiveFile(game)).Split('\t', '\r', '\n')[0].Trim() == id;
        if (!File.Exists(Path.Combine(b, "installed.txt")) || inGame && File.Exists(InstalledList(game)))
        {
            foreach (var n in PerBuild)
            {
                var src = Path.Combine(OursDir(game), n);
                if (File.Exists(src)) CopyFresh(src, Path.Combine(b, n));
                else if (File.Exists(Path.Combine(b, n))) SafeFile.Delete(Path.Combine(b, n)); // a leftover never stands for the game's state
            }
            if (ActiveLevel(game) is { } lvl) SafeFile.WriteAllText(Path.Combine(b, "level.txt"), lvl.ToString());
        }
        var journal = File.Exists(Path.Combine(b, "installed.txt")) ? File.ReadAllLines(Path.Combine(b, "installed.txt")) : Array.Empty<string>();
        var stamps = ReadStamps(Path.Combine(b, "stamps.txt"));
        var exeNow = ExeVersion(game);
        var updated = BackupGameVersion(b, packVersion) is var was && was.Length > 0 && was != exeNow;
        if (string.IsNullOrEmpty(BackupGameVersion(b, packVersion))) updated = true;    // not known: the game's originals are not trusted

        // 2. which originals may come back: decided before our files move (our file there unchanged = the game did not touch it)
        var backup = BackupDir(game);
        var putBack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(backup))
            foreach (var f in Directory.EnumerateFiles(backup, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(backup, f);
                if (ComesBack(rel, File.Exists(Path.Combine(game, rel)) ? Path.Combine(game, rel) : Path.Combine(files, rel), stamps, updated)) putBack.Add(rel);
            }

        // 3. our files aside; a pack NVE's list names stays where it is
        var listed = keepNve ? NveListedPacks(game) : new HashSet<string>();
        var kept = new List<string>();
        foreach (var rel in PlusLines(journal))
        {
            var src = Path.Combine(game, rel);
            var dst = Path.Combine(files, rel);
            if (!File.Exists(src) || File.Exists(dst)) continue;
            if (PackOf(rel) is { } pk && listed.Contains(pk)) { kept.Add(rel); continue; }
            // a file the game's update put over ours is the game's now: it stays
            if (File.Exists(Path.Combine(backup, rel)) && !putBack.Contains(rel) && stamps.TryGetValue(rel, out var st) && StampOf(rel, src) != st) continue;
            try { MoveFile(src, dst); moved++; } catch (Exception ex) { errors.Add(rel + ": " + ex.Message); }
        }
        if (errors.Count > 0) return new(moved, errors, notRestored, updated);

        // 4. the game's originals back (or kept aside when they would be older than the game)
        if (Directory.Exists(backup))
            foreach (var f in Directory.EnumerateFiles(backup, "*", SearchOption.AllDirectories).ToList())
            {
                var rel = Path.GetRelativePath(backup, f);
                try
                {
                    if (putBack.Contains(rel) && !File.Exists(Path.Combine(game, rel))) MoveFile(f, Path.Combine(game, rel));
                    else { MoveFile(f, Path.Combine(b, "old-backup", rel)); notRestored.Add(rel); }
                }
                catch (Exception ex) { errors.Add(rel + ": " + ex.Message); }
            }

        // 5. what the mods made while the game ran goes with the build (a folder the player had before us stays)
        var before = new HashSet<string>(journal.Where(l => l.StartsWith("x ")).Select(l => l[2..]), StringComparer.OrdinalIgnoreCase);
        foreach (var d in LeftoverDirs.Where(d => !before.Contains(d)))
        {
            var src = Path.Combine(game, d);
            if (!Directory.Exists(src)) continue;
            foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories).ToList())
            {
                var dst = Path.Combine(b, "data", Path.GetRelativePath(game, f));
                try { if (!File.Exists(dst)) MoveFile(f, dst); } catch (Exception ex) { errors.Add(Path.GetRelativePath(game, f) + ": " + ex.Message); }
            }
        }
        foreach (var n in LeftoverFilesOf(game, journal))
        {
            var src = Path.Combine(game, n);
            try { if (File.Exists(src) && !File.Exists(Path.Combine(b, "data", n))) MoveFile(src, Path.Combine(b, "data", n)); }
            catch (Exception ex) { errors.Add(n + ": " + ex.Message); }
        }
        var retired = Path.Combine(OursDir(game), "retired");
        if (Directory.Exists(retired))
            try { MoveDir(retired, Path.Combine(b, "retired")); } catch (Exception ex) { errors.Add("retired: " + ex.Message); }
        if (errors.Count > 0) return new(moved, errors, notRestored, updated);

        // 6. the game's own lines stay in the journal (what was there before us, our args.txt line); the build's go
        SafeFile.WriteAllLines(InstalledList(game), (File.Exists(InstalledList(game)) ? File.ReadAllLines(InstalledList(game)) : journal)
            .Where(l => l.StartsWith("x ") || l.StartsWith("a ") || l.StartsWith(KeptMark))
            .Concat(kept.Select(rel => KeptMark + id + "\t" + rel)).Distinct(StringComparer.OrdinalIgnoreCase));
        foreach (var n in PerBuild.Skip(1)) { var f = Path.Combine(OursDir(game), n); if (File.Exists(f)) SafeFile.Delete(f); }
        if (incomplete) SafeFile.WriteAllText(Path.Combine(b, "incomplete"), "");
        if (File.Exists(ActiveFile(game))) SafeFile.Delete(ActiveFile(game));
        TryDeleteDir(backup);
        RemoveEmptyDirs(game);
        AppLog.Write($"gta shelve {id}: {moved} files moved, {kept.Count} packs left for NVE, {notRestored.Count} originals not put back (game {(updated ? "updated" : "same")})");
        return new(moved, errors, notRestored, updated);
    }

    /// <summary>
    /// A build waiting in builds\&lt;id&gt; comes back into the game: a file of the game that is there now is saved first
    /// (taken from the game as it is today, so an update since does not matter), the build's data and journal come back.
    /// </summary>
    public static MoveResult Bring(string game, string id)
    {
        var b = BuildDir(game, id);
        var files = Path.Combine(b, "files");
        var errors = new List<string>();
        var moved = 0;
        if (!File.Exists(Path.Combine(b, "installed.txt"))) return new(0, errors, new(), false);
        var journal = File.ReadAllLines(Path.Combine(b, "installed.txt"));
        foreach (var rel in PlusLines(journal))
        {
            var src = Path.Combine(files, rel);
            if (!File.Exists(src)) continue;                          // already back, or deleted by the player before
            var dst = Path.Combine(game, rel);
            try
            {
                if (File.Exists(dst))
                {
                    var bak = Path.Combine(BackupDir(game), rel);
                    if (!File.Exists(bak)) { SafeFile.CreateDir(Path.GetDirectoryName(bak)!); SafeFile.Copy(dst, bak, overwrite: false); }
                    SafeFile.Delete(dst);
                }
                MoveFile(src, dst);
                moved++;
            }
            catch (Exception ex) { errors.Add(rel + ": " + ex.Message); }
        }
        var data = Path.Combine(b, "data");
        if (Directory.Exists(data))
            foreach (var f in Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories).ToList())
            {
                var dst = Path.Combine(game, Path.GetRelativePath(data, f));
                try { if (!File.Exists(dst)) MoveFile(f, dst); } catch (Exception ex) { errors.Add(Path.GetRelativePath(data, f) + ": " + ex.Message); }
            }
        if (errors.Count > 0) return new(moved, errors, new(), false);

        // the journal: the game's lines as they are, the build's own lines for what is in the game again
        var keep = (File.Exists(InstalledList(game)) ? File.ReadAllLines(InstalledList(game)) : Array.Empty<string>())
            .Where(l => l.StartsWith("x ") || l.StartsWith("a ") || l.StartsWith(KeptMark + id + "\t") is false && l.StartsWith(KeptMark)).ToList();
        if (keep.Count(l => !l.StartsWith(KeptMark)) == 0) keep.AddRange(journal.Where(l => l.StartsWith("x ")));
        keep.AddRange(PlusLines(journal).Where(rel => File.Exists(Path.Combine(game, rel))).Select(rel => "+ " + rel));
        SafeFile.CreateDir(OursDir(game));
        SafeFile.WriteAllLines(InstalledList(game), keep.Distinct(StringComparer.OrdinalIgnoreCase));
        DropClaimed(game);                                            // a pack it shares with a build kept for NVE is its own again
        if (File.Exists(Path.Combine(b, "stamps.txt"))) CopyFresh(Path.Combine(b, "stamps.txt"), StampsFile(game));
        else if (File.Exists(StampsFile(game))) SafeFile.Delete(StampsFile(game));
        // every file of the build is ours as it lies now (an old journal without sizes gets them here)
        var fresh = PlusLines(journal).Select(rel => Stamp(game, rel)).Where(s => s != null).ToList();
        if (fresh.Count > 0) SafeFile.AppendAllLines(StampsFile(game), fresh!);
        var was = File.Exists(Path.Combine(b, "gamever.txt")) ? File.ReadAllText(Path.Combine(b, "gamever.txt")).Trim() : "";
        var now = ExeVersion(game);
        SafeFile.WriteAllText(GameVerFile(game), now);                // the backups just taken are of this game version
        // our lines in the game's own text files (args.txt "-nobattleye") again, if "Restore clean game" took them away
        var lines = new InstallLog(game);
        foreach (var a in journal.Where(l => l.StartsWith("a ")))
        {
            var p = a[2..].Split('\t', 2);
            if (p.Length == 2) try { lines.AppendLine(Path.Combine(game, p[0]), p[1]); } catch (Exception ex) { errors.Add(p[0] + ": " + ex.Message); }
        }
        lines.Save();
        if (Directory.Exists(Path.Combine(b, "retired"))) try { MoveDir(Path.Combine(b, "retired"), Path.Combine(OursDir(game), "retired")); } catch { }
        // what could not come back (originals older than the game) is kept with the launcher's leftovers, never deleted
        if (Directory.Exists(Path.Combine(b, "old-backup")))
            try { MoveDir(Path.Combine(b, "old-backup"), Path.Combine(AppConfig.DataDir, "gta-leftovers", DateTime.Now.ToString("yyyyMMdd-HHmmss"), "old-backup")); } catch { }
        var incomplete = IsIncomplete(game, id);
        var level = ShelvedLevel(game, id) ?? 0;
        // (test 110h, now and then): the build's own state files go one by one, each checked. They were left to a delete of
        // the whole folder that could fail half way (a file still held for a moment, e.g. by an antivirus scanning what was just
        // moved); a stale installed.txt then made the build look "aside" while it is in the game, and the next switch read its
        // old journal without sizes and put an old original back over a file the game's update had written
        foreach (var n in PerBuild.Concat(new[] { "incomplete", "level.txt" }))
        {
            var f = Path.Combine(b, n);
            if (File.Exists(f) && !DeleteSure(f)) errors.Add(Loc.F("gta.err.held", n));
        }
        if (errors.Count > 0) return new(moved, errors, new(), false);
        if (!Directory.EnumerateFiles(b, "*", SearchOption.AllDirectories).Any()) TryDeleteDir(b);
        SetActive(game, id, level);
        if (incomplete) SafeFile.WriteAllText(Path.Combine(OursDir(game), "incomplete"), "");
        AppLog.Write($"gta bring {id}: {moved} files back{(was.Length > 0 && was != now ? $", game was {was}, now {now}" : "")}");
        return new(moved, errors, new(), was.Length > 0 && was != now);
    }

    // ---------------------------------------------------------------- the switch, with its own journal

    public sealed record Pending(string? From, string To, string Step, int Level);

    public static Pending? PendingSwitch(string game)
    {
        if (!File.Exists(SwitchFile(game))) return null;
        var p = File.ReadAllText(SwitchFile(game)).Trim('\r', '\n', ' ').Split('\t'); // a switch from the clean game starts with an empty "from" and a tab: never trimmed away
        return p.Length < 4 ? null : new Pending(p[0].Length > 0 ? p[0] : null, p[1], p[2], int.TryParse(p[3], out var l) ? l : 0);
    }

    private static void WriteSwitch(string game, Pending s)
    {
        SafeFile.CreateDir(OursDir(game));
        SafeFile.WriteAllText(SwitchFile(game), $"{s.From}\t{s.To}\t{s.Step}\t{s.Level}");
    }

    public sealed record SwitchResult(bool Done, List<string> Errors, List<string> NotRestored, bool GameUpdated, Result? Install);

    /// <summary>
    /// The build in the game aside, <paramref name="to"/> in: back from builds when it waits there, installed from the
    /// archives the first time. Checks are the caller's (<see cref="CheckSwitch"/>); a second call after a break goes on.
    /// </summary>
    public static async Task<SwitchResult> SwitchAsync(string game, string to, int level, Func<Plan?> plan, string downloads,
        IProgress<string> progress, CancellationToken token, Func<string?>? packVersion = null)
    {
        var s = PendingSwitch(game) ?? new Pending(ActiveBuild(game), to, "shelve", level);
        // a new build is not begun while something the player puts in himself is missing (nothing is moved yet)
        if (PendingSwitch(game) == null && (!IsShelved(game, to) || IsIncomplete(game, to)) && plan() is { } first && first.Blocking.Any())
            return new(false, new() { Loc.T("gta.status.blocked") }, new(), false, null);
        if (s.Step == "shelve") ReleaseNveKept(game);
        var errors = new List<string>();
        var notRestored = new List<string>();
        var updated = false;
        if (s.Step == "shelve")
        {
            WriteSwitch(game, s);
            if (s.From != null && s.From != s.To)
            {
                progress.Report(Loc.T("gta.sw.shelving"));
                var r = Shelve(game, s.From, packVersion: packVersion);
                notRestored.AddRange(r.NotRestored);
                updated |= r.GameUpdated;
                if (r.Errors.Count > 0) return new(false, r.Errors, notRestored, updated, null);
            }
            s = s with { Step = IsShelved(game, s.To) ? "bring" : "install" };
            WriteSwitch(game, s);
        }
        Result? inst = null;
        if (s.Step == "bring")
        {
            progress.Report(Loc.T("gta.sw.bringing"));
            var r = Bring(game, s.To);
            updated |= r.GameUpdated;
            if (r.Errors.Count > 0) return new(false, r.Errors, notRestored, updated, null);
            if (File.Exists(Path.Combine(OursDir(game), "incomplete"))) { s = s with { Step = "install" }; WriteSwitch(game, s); }
        }
        if (s.Step == "install")
        {
            var p = plan();
            if (p == null || p.Blocking.Any()) return new(false, new() { Loc.T("gta.status.blocked") }, notRestored, updated, null); // never "Done" without Script Hook V
            inst = await InstallAsync(game, downloads, p, progress, token);
            DropClaimed(game);
            SetActive(game, s.To, s.Level);
            if (inst.Errors.Count > 0 || inst.NeedManual.Count > 0 || inst.Skipped.Count > 0)
                return new(false, inst.Errors, notRestored, updated, inst);      // "Continue" installs the rest
            var flag = Path.Combine(OursDir(game), "incomplete");
            if (File.Exists(flag)) SafeFile.Delete(flag);
        }
        SetActive(game, s.To, s.Level);
        SafeFile.Delete(SwitchFile(game));
        AppLog.Write($"gta switch {s.From ?? "clean"} -> {s.To} done");
        return new(true, errors, notRestored, updated, inst);
    }

    /// <summary>"Put back as it was" after a break: what came of the new build goes aside (marked incomplete), the old one comes back.</summary>
    public static MoveResult RevertSwitch(string game, Func<string?>? packVersion = null)
    {
        var s = PendingSwitch(game);
        if (s == null) return new(0, new(), new(), false);
        var errors = new List<string>();
        if (s.Step != "shelve" && IsInstalled(game))
        {
            var fresh = s.Step == "install";
            var r = Shelve(game, s.To, incomplete: fresh || File.Exists(Path.Combine(OursDir(game), "incomplete")), packVersion: packVersion);
            if (r.Errors.Count > 0) return r;
            var flag = Path.Combine(OursDir(game), "incomplete");
            if (File.Exists(flag)) SafeFile.Delete(flag);
        }
        var back = s.From != null ? Bring(game, s.From) : new MoveResult(0, new(), new(), false);
        if (back.Errors.Count == 0) SafeFile.Delete(SwitchFile(game));
        AppLog.Write($"gta switch {s.From ?? "clean"} -> {s.To} put back ({back.Errors.Count} errors)");
        return back;
    }

    // ---------------------------------------------------------------- "Restore clean game", saves

    public sealed record CleanResult(MoveResult Moved, List<string> Foreign, List<string> MissingGameFiles, bool Known, List<string>? KeptForNve = null, bool ForceWin32Left = false);

    /// <summary>
    /// "Restore clean game": the build in the game goes aside like in a switch (it can come back), our lines leave the
    /// game's text files, then the folder is compared with its list from before our first install.
    /// </summary>
    public static CleanResult CleanGame(string game, Func<string?>? packVersion = null, bool keepNve = false)
    {
        // point 5: here the player asks for all of ours to go; packs stay with NVE only when he said so
        // (the window asked first to take the lines out of NVE's list), and a pack no longer named goes in any case
        ReleaseNveKept(game);
        var from = ActiveBuild(game);
        var moved = from != null ? Shelve(game, from, packVersion: packVersion, keepNve: keepNve) : new MoveResult(0, new(), new(), false);
        if (moved.Errors.Count > 0) return new(moved, new(), new(), File.Exists(CleanFile(game)));
        var errors = moved.Errors;
        var list = InstalledList(game);
        var forceWin32 = false;
        var shelved = from != null && File.Exists(Path.Combine(BuildDir(game, from), "installed.txt")) ? File.ReadAllLines(Path.Combine(BuildDir(game, from), "installed.txt")) : Array.Empty<string>();
        if (File.Exists(list))
        {
            var journal = File.ReadAllLines(list);
            foreach (var line in journal.Where(l => l.StartsWith("a ")))
            {
                var parts = line[2..].Split('\t', 2);
                var f = Path.Combine(game, parts[0]);
                if (parts.Length != 2 || !File.Exists(f)) continue;
                try
                {
                    var keep = File.ReadAllLines(f).Where(l => l.Trim() != parts[1]).ToList();
                    SafeFile.Delete(f);
                    if (keep.Count > 0) SafeFile.WriteAllLines(f, keep);
                }
                catch (Exception ex) { errors.Add(parts[0] + ": " + ex.Message); }
            }
            var m = 0;
            RestoreCommandLine(game, journal.Concat(shelved).ToArray(), Path.Combine(AppConfig.DataDir, "gta-leftovers", DateTime.Now.ToString("yyyyMMdd-HHmmss")), errors, ref m,
                () => forceWin32 = true);
            SafeFile.WriteAllLines(list, journal.Where(l => l.StartsWith("x ") || l.StartsWith(KeptMark)));
        }
        var keptRels = NveKept(game).Select(k => k.Rel).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var foreign = new List<string>();
        var missing = new List<string>();
        var known = File.Exists(CleanFile(game));
        if (known)
        {
            var before = File.ReadAllLines(CleanFile(game)).Select(l => l.Split('\t')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var now = GameFiles(game).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreign = now.Where(f => !before.Contains(f) && !keptRels.Contains(f)).OrderBy(f => f).ToList();
            // (the "flaky" test 112e: "A.ASI.tmp"): an antivirus' own short-lived copy beside a file it scans is no file of
            // the player's; a ".tmp" there is looked at again a moment later and left out when it is gone
            if (foreign.Any(f => f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
            {
                Thread.Sleep(700);
                foreign = foreign.Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(game, f))).ToList();
            }
            missing = before.Where(f => !now.Contains(f)).OrderBy(f => f).ToList();
        }
        AppLog.Write($"gta clean: {moved.Moved} moved aside, foreign {foreign.Count}, missing {missing.Count}, errors {errors.Count}");
        return new(moved with { Errors = errors }, foreign, missing, known, keptRels.Select(r => PackOf(r) ?? r).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList(), forceWin32);
    }

    /// <summary>The story saves: Documents\Rockstar Games\GTAV Enhanced\Profiles (the launcher only reads it).</summary>
    public static string ProfilesDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games", "GTAV Enhanced", "Profiles");

    public static string SavesCopies => Path.Combine(AppConfig.DataDir, "gta-saves");

    /// <summary>A copy of the saves before a switch and before the first start of a new build; the 5 newest are kept.</summary>
    public static string? CopySaves(string? profiles = null)
    {
        profiles ??= ProfilesDir();
        if (!Directory.Exists(profiles)) return null;
        var to = Path.Combine(SavesCopies, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        foreach (var f in Directory.EnumerateFiles(profiles, "*", SearchOption.AllDirectories))
        {
            var t = Path.Combine(to, Path.GetRelativePath(profiles, f));
            SafeFile.CreateDir(Path.GetDirectoryName(t)!);
            CopyFresh(f, t);
        }
        SafeFile.CreateDir(to);
        // older copies than the 5 newest go to the launcher's leftovers (moved, not deleted)
        foreach (var old in Directory.GetDirectories(SavesCopies).OrderByDescending(d => d, StringComparer.Ordinal).Skip(5))
            try { MoveDir(old, Path.Combine(AppConfig.DataDir, "gta-leftovers", "old-saves", Path.GetFileName(old))); } catch { }
        AppLog.Write("gta saves copied to " + to);
        return to;
    }

    /// <summary>
    /// Before a switch: the archives a build never installed here still needs, downloaded with the game untouched
    /// (Nexus through the player's login, the others directly). What needs "Slow download" comes back for the window.
    /// </summary>
    public static async Task<List<ManualItem>> PrefetchAsync(string downloads, Plan plan, IProgress<string> progress, CancellationToken token)
    {
        AddonService.NewRun("gta prefetch");
        SafeFile.CreateDir(downloads);
        var manual = new List<ManualItem>();
        var todo = plan.Install.Where(x => x.UserArchive == null && !string.IsNullOrEmpty(x.Archive.LocalFileName)
            && !ManualQueue.IsPresent(downloads, x.Archive.LocalFileName, x.Archive.Size)).ToList();
        for (var i = 0; i < todo.Count; i++)
        {
            token.ThrowIfCancellationRequested(); // "Pause" stops between files too, not only inside one
            var x = todo[i];
            var name = string.IsNullOrEmpty(x.DisplayName) ? x.Id : x.DisplayName;
            progress.Report(Loc.F("addon.downloading", i + 1, todo.Count, name));
            var archive = Path.Combine(downloads, x.Archive.LocalFileName);
            var ok = x.Download is { Url.Length: > 0 } d
                ? await DownloadUrlAsync(d.Url, archive, x.Archive.Size, token)
                : x.Nexus.ModId > 0 && await AddonService.DownloadAsync(new AddonMod { Nexus = x.Nexus, Archive = x.Archive }, archive, token);
            if (!ok && x.Nexus.ModId > 0)
                manual.Add(new ManualItem { ArchiveName = x.Archive.LocalFileName, Size = x.Archive.Size, ModName = name,
                    GameDomain = x.Nexus.Game, ModId = x.Nexus.ModId, FileId = x.Nexus.FileId });
        }
        return manual;
    }
}
