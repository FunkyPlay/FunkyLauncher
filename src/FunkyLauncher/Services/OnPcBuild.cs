// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>"&lt;modlist&gt;-onpc.json": our mod folders made on the player's PC from the files he downloaded.
/// Only names, settings and SHA-256 sums are in the data, never anybody's files.</summary>
public sealed class OnPcData
{
    [JsonPropertyName("modlistId")] public string ModlistId { get; set; } = "";
    [JsonPropertyName("bodySlide")] public BodySlideSpec? BodySlide { get; set; }
    [JsonPropertyName("copies")] public List<OnPcCopy> Copies { get; set; } = new();
}

/// <summary>The body and the clothes built by BodySlide into one shape.</summary>
public sealed class BodySlideSpec
{
    /// <summary>The switch in the data: false = not built, our folder stays off.</summary>
    [JsonPropertyName("on")] public bool On { get; set; } = true;
    [JsonPropertyName("folder")] public string Folder { get; set; } = "";
    /// <summary>The mod folder of BodySlide itself (its Tools\BodySlide holds BodySlide.exe).</summary>
    [JsonPropertyName("tool")] public string Tool { get; set; } = "";
    /// <summary>Mod folders whose Tools\BodySlide\SliderSets are built, in this order; only those that are on.</summary>
    [JsonPropertyName("sources")] public List<string> Sources { get; set; } = new();
    [JsonPropertyName("preset")] public string Preset { get; set; } = "";
    [JsonPropertyName("group")] public string Group { get; set; } = "FunkyPlay Build";
    /// <summary>Output (OutputPath\OutputFile) → the set that makes it when several sets write the same file (the body).</summary>
    [JsonPropertyName("prefer")] public Dictionary<string, string> Prefer { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>a build that writes no new file this long is stopped (counted from the last new file, not the start).</summary>
    [JsonPropertyName("idleMinutes")] public double IdleMinutes { get; set; } = 5;
    /// <summary>The built folder's size, for the disk space count.</summary>
    [JsonPropertyName("bytes")] public long Bytes { get; set; }
    /// <summary>Free space wanted on the modlist's disk before a build (the work folder, a copy when links do not work, the result).</summary>
    [JsonPropertyName("needBytes")] public long NeedBytes { get; set; }
}

/// <summary>A folder of copies of the player's own files under other names, one setting changed at most.</summary>
public sealed class OnPcCopy
{
    [JsonPropertyName("on")] public bool On { get; set; } = true;
    [JsonPropertyName("folder")] public string Folder { get; set; } = "";
    /// <summary>The mod folder the files come from; our folder is on only while this mod is on.</summary>
    [JsonPropertyName("mod")] public string Mod { get; set; } = "";
    [JsonPropertyName("files")] public List<OnPcFile> Files { get; set; } = new();
}

public sealed class OnPcFile
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("to")] public string To { get; set; } = "";
    /// <summary>SHA-256 of the author's file the copy is made from (another version: not made).</summary>
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    /// <summary>One INI line changed in the copy: [section] key=value (empty = a plain copy).</summary>
    [JsonPropertyName("section")] public string Section { get; set; } = "";
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("value")] public string Value { get; set; } = "";
    /// <summary>SHA-256 of the copy made (empty = the same as sha256).</summary>
    [JsonPropertyName("result")] public string Result { get; set; } = "";
}

/// <summary>
/// our mod folders made on the player's PC.
/// BodySlide: the body and every outfit of the mods that are on, built into one shape (CBBE Curvy with LooksMenu morphs) by the
/// player's own BodySlide, in a work folder of hard links next to the modlist; the authors' folders are never written. A first
/// build that fails holds the whole 18+ pack back (the caller switches it off; the next install tries again). A rebuild for a
/// player who already plays goes into a new folder and replaces the old one only when every file is there; a failed rebuild
/// leaves the old clothes and the old mods as they were. Nothing built leaves the PC (no report, no upload).
/// Copies: the old female body textures from CBBE under the old body's names, LooksMenu's f4ee.ini with its Skin menu off.
/// </summary>
public static class OnPcBuild
{
    // ---------------------------------------------------------------- data
    public static OnPcData? Data(string modlistId)
    {
        if (AppConfig.NexusEdition) return null;
        try
        {
            string? json = null;
            var cached = Path.Combine(OnlineData.AddonsCache, $"{modlistId}-onpc.json");
            if (File.Exists(cached)) try { json = File.ReadAllText(cached); } catch { }
            if (json == null)
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-onpc.json"));
                if (r == null) return null;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            return Parse(json, modlistId);
        }
        catch { return null; }
    }

    public static OnPcData? Parse(string json, string modlistId)
    {
        try { return JsonSerializer.Deserialize<OnPcData>(json) is { } d && d.ModlistId == modlistId ? d : null; }
        catch { return null; }
    }

    /// <summary>Is a mod folder on now (its pack on, the player's own choice of the mod; the same as the profile).</summary>
    public static Func<string, bool> ModOn(Settings s, Modlist m)
    {
        var wanted = Mo2Profile.Wanted(s, m);
        var order = Addons.Order(m.Id);
        var choices = ModChoices.Of(s, m);
        var inOrder = new HashSet<string>(order?.Modlist ?? [], StringComparer.OrdinalIgnoreCase);
        // as the profile does: the player's own choice of a mod wins over the pack's default (never for the core)
        var gone = ModChoices.FoldersGone(s, m); // "without 18+": off here too, as in the profile
        return f => !gone.Contains(f) && (order != null && inOrder.Contains(f) && !ModChoices.IsCore(order, f) && choices.TryGetValue(f, out var c) ? c && PackOn(s, m, f)
            : wanted.TryGetValue(f, out var w) && w);
    }

    private static bool PackOn(Settings s, Modlist m, string folder)
    {
        var mainId = Addons.Base(m.Id)?.AddonId;
        var a = Addons.All(m.Id).FirstOrDefault(p => p.Mods.Any(x => x.ModFolder.Equals(folder, StringComparison.OrdinalIgnoreCase)));
        return a == null || a.AddonId == mainId || AddonService.Prefs(s, a).On;
    }

    /// <summary>Our folders and whether each is on in the profile: on while its mods are on and it is complete.</summary>
    public static IEnumerable<(string Folder, bool On)> Folders(Settings s, Modlist m, Func<string, bool> modOn)
    {
        if (Data(m.Id) is not { } d) yield break;
        var install = s.InstallDir(m);
        foreach (var c in d.Copies.Where(c => c.Folder.Length > 0))
            yield return (c.Folder, c.On && modOn(c.Mod) && File.Exists(Path.Combine(install, "mods", c.Folder, Marker)));
        if (d.BodySlide is { Folder.Length: > 0 } b)
            yield return (b.Folder, b.On && modOn(b.Tool) && b.Sources.Any(modOn) && ReadState(install) is { Held: false, Fingerprint.Length: > 0 }
                && Directory.Exists(Path.Combine(install, "mods", b.Folder)));
    }

    /// <summary>The built folder's size for the disk count: the 18+ pack is on and the clothes are not built yet.</summary>
    public static long PendingBytes(Settings s, Modlist m)
    {
        if (Data(m.Id)?.BodySlide is not { On: true } b) return 0;
        return Directory.Exists(Path.Combine(s.InstallDir(m), "mods", b.Folder)) ? 0 : b.Bytes;
    }

    private const string Marker = "funkyplay-made.txt";

    // ---------------------------------------------------------------- copies
    /// <summary>Makes the copy folders whose mod is on (each file checked by SHA-256 before and after); a folder that cannot
    /// be made is left without its marker, so it stays off. Returns the folders not made (for the log).</summary>
    public static List<string> MakeCopies(Settings s, Modlist m, string installDir, Func<string, bool> modOn)
    {
        var failed = new List<string>();
        if (Data(m.Id) is not { } d) return failed;
        foreach (var c in d.Copies.Where(c => c.On && c.Folder.Length > 0 && modOn(c.Mod)))
        {
            var dir = Path.Combine(installDir, "mods", c.Folder);
            var marker = Path.Combine(dir, Marker);
            var stamp = string.Join("|", c.Files.Select(f => f.To + ":" + (f.Result.Length > 0 ? f.Result : f.Sha256)));
            try
            {
                // the author's files checked every time: another version of his mod makes our copy wrong, so it goes off
                var sources = c.Files.Select(f => (f, Bytes: Path.Combine(installDir, "mods", c.Mod, Rel(f.From)) is var src && File.Exists(src) ? File.ReadAllBytes(src) : null)).ToList();
                var bad = sources.FirstOrDefault(x => x.Bytes == null || !Sha(x.Bytes).Equals(x.f.Sha256, StringComparison.OrdinalIgnoreCase));
                if (bad.f != null)
                {
                    if (File.Exists(marker)) SafeFile.Delete(marker);
                    throw new InvalidDataException(c.Mod + ": " + (bad.Bytes == null ? "no " : "another version of ") + bad.f.From);
                }
                if (File.Exists(marker) && File.ReadAllText(marker) == stamp && c.Files.All(f => File.Exists(Path.Combine(dir, Rel(f.To))))) continue;
                if (File.Exists(marker)) SafeFile.Delete(marker);
                foreach (var (f, read) in sources)
                {
                    var src = Path.Combine(installDir, "mods", c.Mod, Rel(f.From));
                    var bytes = read!;
                    if (f.Key.Length > 0) bytes = SetIni(bytes, f.Section, f.Key, f.Value);
                    var want = f.Result.Length > 0 ? f.Result : f.Sha256;
                    if (!Sha(bytes).Equals(want, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(f.To + ": the copy is not the checked file");
                    var dst = Path.Combine(dir, Rel(f.To));
                    SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
                    if (File.Exists(dst)) SafeFile.Delete(dst); // never written through: a hard link would change the author's file
                    if (f.Key.Length > 0 || !HardLink.TryCreate(dst, src)) SafeFile.WriteAllBytes(dst, bytes);
                }
                SafeFile.WriteAllText(marker, stamp);
                Mo2Profile.RememberOurs(s, m, c.Folder);
            }
            catch (Exception ex) { failed.Add(c.Folder); AppLog.Write($"onpc copy {c.Folder}: {ex.Message}"); }
        }
        return failed;
    }

    private static string Rel(string p) => p.Replace('/', '\\');

    /// <summary>One INI value changed in place: the line's ending, comment and every other byte stay as the author wrote them.</summary>
    internal static byte[] SetIni(byte[] file, string section, string key, string value)
    {
        var text = Encoding.Latin1.GetString(file);
        var sb = new StringBuilder(text.Length);
        var cur = "";
        var done = false;
        foreach (var line in System.Text.RegularExpressions.Regex.Split(text, "(?<=\n)"))
        {
            var t = line.Trim();
            if (t.StartsWith('[') && t.Contains(']')) cur = t[1..t.IndexOf(']')];
            var m = System.Text.RegularExpressions.Regex.Match(line, @"^(\s*" + System.Text.RegularExpressions.Regex.Escape(key) + @"\s*=\s*)([^;\r\n]*?)(\s*(;[^\r\n]*)?\r?\n?)$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!done && m.Success && cur.Equals(section, StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(m.Groups[1].Value).Append(value).Append(m.Groups[3].Value);
                done = true;
            }
            else sb.Append(line);
        }
        if (!done) throw new InvalidDataException($"[{section}] {key} not found");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    // ---------------------------------------------------------------- BodySlide
    public sealed record BodySlideResult(bool Built, bool Failed, bool HeldAdult, string Problem);

    /// <summary>The last build of this run (the install window tells the player and offers "Повторить").</summary>
    public static BodySlideResult? Last { get; private set; }

    private sealed class State
    {
        [JsonPropertyName("fingerprint")] public string Fingerprint { get; set; } = "";
        [JsonPropertyName("files")] public int Files { get; set; }
        /// <summary>A first build failed: the 18+ pack was switched off by us (not by the player) and comes back at the next install.</summary>
        [JsonPropertyName("held")] public bool Held { get; set; }
        [JsonPropertyName("problem")] public string Problem { get; set; } = "";
    }

    private static string StateFile(string installDir) => Path.Combine(installDir, "FunkyPlay", "bodyslide.json");
    private static State? ReadState(string installDir)
    {
        try { return File.Exists(StateFile(installDir)) ? JsonSerializer.Deserialize<State>(File.ReadAllText(StateFile(installDir))) : null; }
        catch { return null; }
    }
    private static void WriteState(string installDir, State st)
    {
        SafeFile.CreateDir(Path.GetDirectoryName(StateFile(installDir))!);
        SafeFile.WriteAllText(StateFile(installDir), JsonSerializer.Serialize(st));
    }

    /// <summary>The 18+ pack was held back by a failed first build (the next install switches it on again and builds).</summary>
    public static bool Held(string installDir) => ReadState(installDir) is { Held: true };

    /// <summary>the clothes were held back because a wanted 18+ mod, or
    /// what BodySlide builds from, is not on the disk yet. Looked up on the disk every time, so it is right for older installs too.</summary>
    public static bool NotLoaded(Settings s, Modlist m)
    {
        try
        {
            var mods = Path.Combine(s.InstallDir(m), "mods");
            bool There(string f) => Directory.Exists(Path.Combine(mods, f)) && Directory.EnumerateFileSystemEntries(Path.Combine(mods, f))
                .Any(e => !Path.GetFileName(e).Equals("meta.ini", StringComparison.OrdinalIgnoreCase));
            var want = ModChoices.Filter(s, m);
            var needed = Data(m.Id)?.BodySlide is { } b ? b.Sources.Append(b.Tool).ToHashSet(StringComparer.OrdinalIgnoreCase) : new();
            var adult = Addons.Adult(m.Id);
            return Addons.All(m.Id).Any(a => a.Mods.Any(x => x.ModFolder.Length > 0 && (a == adult && x.Nexus.ModId > 0 || needed.Contains(x.ModFolder))
                && want(x) && !There(x.ModFolder)));
        }
        catch (Exception ex) { AppLog.Write("bodyslide: what is on the disk not read: " + ex.Message); return false; }
    }

    /// <summary>The set BodySlide builds: its name and the file it writes (OutputPath\OutputFile, without .nif).</summary>
    public sealed record SliderSet(string Name, string Output, string Osp);

    /// <summary>Every set of the sources' SliderSets\*.osp, in the sources' order, then the files' names, then the file's order.</summary>
    public static List<SliderSet> ReadSets(IEnumerable<string> bodySlideDirs)
    {
        var res = new List<SliderSet>();
        foreach (var dir in bodySlideDirs)
        {
            var sets = Path.Combine(dir, "SliderSets");
            if (!Directory.Exists(sets)) continue;
            foreach (var osp in Directory.GetFiles(sets, "*.osp").OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
                foreach (var e in XDocument.Load(osp).Descendants("SliderSet"))
                {
                    var name = (string?)e.Attribute("name") ?? "";
                    var path = ((string?)e.Element("OutputPath") ?? "").Trim().Replace('/', '\\').Trim('\\');
                    var file = ((string?)e.Element("OutputFile") ?? "").Trim();
                    if (name.Length == 0 || file.Length == 0) continue;
                    res.Add(new SliderSet(name, path.Length > 0 ? path + "\\" + file : file, osp));
                }
        }
        return res;
    }

    /// <summary>One set per output file (several sets writing one file make BodySlide ask in a window): the preferred one,
    /// else the first.</summary>
    public static List<SliderSet> Pick(List<SliderSet> sets, IReadOnlyDictionary<string, string> prefer)
    {
        var res = new List<SliderSet>();
        foreach (var g in sets.GroupBy(x => x.Output, StringComparer.OrdinalIgnoreCase))
            res.Add(prefer.TryGetValue(g.Key, out var p) && g.FirstOrDefault(x => x.Name.Equals(p, StringComparison.OrdinalIgnoreCase)) is { } pick ? pick : g.First());
        return res;
    }

    /// <summary>The files a complete build has: a .nif and (with --trimorphs) a .tri per set, paths from the mod folder's root.</summary>
    public static List<string> Expected(IEnumerable<SliderSet> group) => group.SelectMany(x => new[] { x.Output + ".nif", x.Output + ".tri" }).ToList();

    /// <summary>Tests: runs instead of BodySlide.exe (writes into the target folder, fails, hangs).</summary>
    internal static Func<BodySlideRun, CancellationToken, Task<(int Code, string? Problem)>>? Runner;
    public sealed record BodySlideRun(string Exe, string WorkDir, string Group, string TargetDir, string Preset, TimeSpan Idle);

    /// <summary>Builds when the sets, the preset or BodySlide changed since the last good build (or nothing is built yet).</summary>
    /// <remarks>one at a time. "Повторить" pressed twice ran two builds in one work folder, each deleted the
    /// other's files; the second one now waits and finds the clothes built.</remarks>
    public static async Task<BodySlideResult> BodySlideAsync(Settings s, Modlist m, string installDir, Func<string, bool> modOn, CancellationToken token)
    {
        await One.WaitAsync(token);
        try { return await BuildClothesAsync(s, m, installDir, modOn, token); }
        finally { One.Release(); }
    }
    private static readonly SemaphoreSlim One = new(1, 1);

    private static async Task<BodySlideResult> BuildClothesAsync(Settings s, Modlist m, string installDir, Func<string, bool> modOn, CancellationToken token)
    {
        Last = null;
        if (Data(m.Id)?.BodySlide is not { On: true, Folder.Length: > 0 } b) return Done(new(false, false, false, ""));
        var mods = Path.Combine(installDir, "mods");
        string ToolDir(string folder) => Path.Combine(mods, folder, "Tools", "BodySlide");
        var sources = b.Sources.Where(modOn).Where(f => Directory.Exists(ToolDir(f))).ToList();
        if (!modOn(b.Tool) || !b.Sources.Any(modOn)) return Done(new(false, false, false, "")); // 18+ is off: nothing to build, our folder goes off
        var st = ReadState(installDir);
        var outDir = Path.Combine(mods, b.Folder);
        var hadGood = st is { Held: false, Fingerprint.Length: > 0 } && Directory.Exists(outDir);
        BodySlideResult Fail(string why)
        {
            AppLog.Write("bodyslide: " + why);
            if (!hadGood) WriteState(installDir, new State { Held = true, Problem = why });
            return Done(new(false, true, !hadGood, why));
        }
        var exe = Path.Combine(ToolDir(b.Tool), "BodySlide.exe");
        if (!File.Exists(exe)) return Fail("no BodySlide.exe");
        if (sources.Count == 0) return Fail("no sets");
        List<SliderSet> group;
        try { group = Pick(ReadSets(sources.Select(ToolDir)), b.Prefer); }
        catch (Exception ex) { return Fail("sets: " + ex.Message); }
        if (group.Count == 0) return Fail("no sets");
        var expected = Expected(group);
        var fp = Fingerprint(b, exe, group);
        if (hadGood && st!.Fingerprint == fp && expected.All(f => File.Exists(Path.Combine(outDir, f)))) return Done(new(false, false, false, ""));

        var work = Path.Combine(installDir, "FunkyPlay", "bodyslide");
        try
        {
            if (b.NeedBytes > 0 && Free(installDir) is { } free && free < b.NeedBytes)
                return Fail($"disk: {free / 1048576} MB free, {b.NeedBytes / 1048576} MB needed");
            // a build stopped while the old clothes were in the work folder: they go back before the folder is cleared
            if (Directory.Exists(Path.Combine(work, "old")) && !Directory.Exists(outDir)) SafeFile.MoveDir(Path.Combine(work, "old"), outDir);
            if (Directory.Exists(work)) SafeFile.DeleteDir(work, true);
            var bs = Path.Combine(work, "Data", "Tools", "BodySlide");
            foreach (var dir in new[] { ToolDir(b.Tool) }.Concat(sources.Select(ToolDir))) Link(dir, bs);
            WriteConfig(Path.Combine(ToolDir(b.Tool), "Config.xml"), Path.Combine(bs, "Config.xml"), Path.Combine(work, "Data") + "\\");
            var groups = Path.Combine(bs, "SliderGroups");
            SafeFile.CreateDir(groups);
            var xml = new XDocument(new XDeclaration("1.0", "UTF-8", null), new XElement("SliderGroups",
                new XElement("Group", new XAttribute("name", b.Group), group.Select(x => new XElement("Member", new XAttribute("name", x.Name))))));
            using (var f = SafeFile.Create(Path.Combine(groups, b.Group + ".xml"))) xml.Save(f);
            var target = Path.Combine(work, "out");
            SafeFile.CreateDir(target);
            var run = new BodySlideRun(Path.Combine(bs, "BodySlide.exe"), bs, b.Group, target, b.Preset, TimeSpan.FromMinutes(b.IdleMinutes));
            // the journal says when the step began, where it writes, how it ended and how long it took
            AppLog.Write($"bodyslide: start, {group.Count} sets, preset {b.Preset}, writes into {target}");
            var clock = Stopwatch.StartNew();
            int code; string? problem;
            // on its own thread: the page's work never holds up the watch
            try { (code, problem) = await (Runner != null ? Runner(run, token) : Task.Run(() => RunAsync(run, token), CancellationToken.None)); }
            catch (OperationCanceledException) { AppLog.Write($"bodyslide: stopped by the player after {clock.Elapsed.TotalSeconds:0} s"); throw; }
            AppLog.Write($"bodyslide: end after {clock.Elapsed.TotalSeconds:0} s, {(problem != null ? "stopped: " + problem : "exit code " + code)}");
            if (problem != null) { LogTail(bs); return Fail(problem); }
            if (code != 0) { LogTail(bs); return Fail("exit code " + code); }
            var missing = expected.Where(x => !(new FileInfo(Path.Combine(target, x)) is { Exists: true, Length: > 0 })).ToList();
            if (missing.Count > 0) LogTail(bs);
            if (missing.Count > 0) return Fail($"{missing.Count} of {expected.Count} files missing, e.g. {missing[0]}");
            // complete: the new folder takes the old one's place (the old one goes only now)
            SafeFile.WriteAllText(Path.Combine(target, "meta.ini"), "[General]\r\ngameName=Fallout4\r\nmodid=0\r\nversion=1.0\r\nnotes=FunkyPlay: built by BodySlide on this PC\r\n");
            // the old folder is moved back if the new one cannot take its place (a folder held while the game runs): the player
            // is never left without clothes while 18+ is on
            var old = Path.Combine(work, "old");
            var movedOut = false;
            try
            {
                if (Directory.Exists(outDir)) { SafeFile.MoveDir(outDir, old); movedOut = true; }
                SafeFile.MoveDir(target, outDir);
            }
            catch
            {
                if (movedOut && !Directory.Exists(outDir)) SafeFile.MoveDir(old, outDir);
                throw;
            }
            WriteState(installDir, new State { Fingerprint = fp, Files = expected.Count });
            Mo2Profile.RememberOurs(s, m, b.Folder);
            AppLog.Write($"bodyslide: built {group.Count} sets, {expected.Count} files");
            return Done(new(true, false, false, ""));
        }
        catch (OperationCanceledException) { if (!hadGood) WriteState(installDir, new State { Held = true, Problem = "stopped" }); throw; }
        catch (Exception ex) { return Fail(ex.Message); }
        finally
        {
            // the old clothes moved into the work folder and could not go back: they are put back first, the work folder stays
            // if even that fails (never deleted with the player's clothes inside; the next build starts from it)
            var oldOut = Path.Combine(work, "old");
            try { if (Directory.Exists(oldOut) && !Directory.Exists(outDir)) SafeFile.MoveDir(oldOut, outDir); } catch (Exception ex) { AppLog.Write("bodyslide: the old folder could not go back yet: " + ex.Message); }
            try { if (Directory.Exists(work) && !(Directory.Exists(oldOut) && !Directory.Exists(outDir))) SafeFile.DeleteDir(work, true); }
            catch (Exception ex) { AppLog.Write("bodyslide: the work folder stays for now: " + ex.Message); }
        }
    }

    /// <summary>what BodySlide itself wrote about a failed build goes to the journal before the work folder is cleared
    /// (its errors, else its last lines).</summary>
    private static void LogTail(string bodySlideDir)
    {
        try
        {
            var file = Path.Combine(bodySlideDir, "Log_BS.txt");
            if (!File.Exists(file)) { AppLog.Write("bodyslide log: none"); return; }
            using var sr = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            var lines = sr.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var bad = lines.Where(l => l.Contains("fail", StringComparison.OrdinalIgnoreCase) || l.Contains("error", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var l in bad.Take(8).Concat(lines.TakeLast(4)).Distinct()) AppLog.Write("bodyslide log: " + (l.Length > 300 ? l[..300] : l));
        }
        catch (Exception ex) { AppLog.Write("bodyslide log: " + ex.Message); }
    }

    private static BodySlideResult Done(BodySlideResult r) { Last = r; return r; }

    private static long? Free(string dir)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).AvailableFreeSpace; } catch { return null; }
    }

    /// <summary>The work folder: hard links to the mods' BodySlide files (a copy where links do not work); the files BodySlide
    /// writes itself at its root are never linked (it would write into the author's file).</summary>
    private static void Link(string from, string to)
    {
        foreach (var src in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, src);
            if (!rel.Contains('\\') && OwnFiles.Contains(rel)) continue;
            var dst = Path.Combine(to, rel);
            if (File.Exists(dst)) continue;
            SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
            if (!HardLink.TryCreate(dst, src)) SafeFile.Copy(src, dst, false);
        }
    }
    private static readonly HashSet<string> OwnFiles = new(StringComparer.OrdinalIgnoreCase) { "Config.xml", "BodySlide.xml", "BuildSelection.xml", "Log_BS.txt" };

    /// <summary>A copy of BodySlide's Config.xml: Fallout 4, no question about the game's folder, the work folder as the game's data.</summary>
    internal static void WriteConfig(string authors, string dst, string data)
    {
        var x = File.Exists(authors) ? XDocument.Load(authors) : new XDocument(new XElement("Config"));
        var root = x.Root!;
        XElement El(XElement parent, string name) { var e = parent.Element(name); if (e == null) parent.Add(e = new XElement(name)); return e; }
        El(root, "TargetGame").Value = "3";
        El(root, "WarnMissingGamePath").Value = "false";
        El(root, "GameDataPath").Value = data;
        El(El(root, "GameDataPaths"), "Fallout4").Value = data;
        SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
        using var f = SafeFile.Create(dst);
        x.Save(f);
    }

    private static string Fingerprint(BodySlideSpec b, string exe, List<SliderSet> group)
    {
        var sb = new StringBuilder();
        sb.Append(b.Preset).Append('|').Append(b.Group).Append('|').Append(new FileInfo(exe).Length).Append('\n');
        foreach (var osp in group.Select(x => x.Osp).Distinct(StringComparer.OrdinalIgnoreCase))
            sb.Append(Path.GetFileName(osp)).Append(':').Append(Sha(File.ReadAllBytes(osp))).Append('\n');
        foreach (var x in group) sb.Append(x.Name).Append('>').Append(x.Output).Append('\n');
        return Sha(Encoding.UTF8.GetBytes(sb.ToString()));
    }

    private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    /// <summary>BodySlide.exe hidden; stopped (only this process) when it writes no new file for the idle time, or a window of it
    /// shows (a question, an error). Its progress window is not a question:
    /// it is hidden and the build goes on. --quiet (BodySlide 6.1): no dialogs, what failed is only in its log; the files are
    /// counted after it anyway.</summary>
    internal static async Task<(int Code, string? Problem)> RunAsync(BodySlideRun r, CancellationToken token)
    {
        var psi = new ProcessStartInfo(r.Exe, $"--groupbuild \"{r.Group}\" --targetdir \"{r.TargetDir}\" --preset \"{r.Preset}\" --trimorphs --quiet")
        {
            WorkingDirectory = r.WorkDir, UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("BodySlide did not start");
        var problem = await WatchAsync(() => p.HasExited, () => { try { p.Kill(); } catch { } },
            () => Directory.Exists(r.TargetDir) ? Directory.EnumerateFiles(r.TargetDir, "*", SearchOption.AllDirectories).Count() : 0,
            () => ShownWindow(p.Id), r.Idle, TimeSpan.FromMilliseconds(250), token);
        // stopped: it is waited for (up to 10 s), else it still holds the work folder (its own folder) when that is cleared
        if (problem != null) { try { p.WaitForExit(10_000); } catch { } return (-1, problem); }
        p.WaitForExit();
        return (p.ExitCode, null);
    }

    /// <summary>Waits for the process. Stopped: no new file for "idle" (from the last new file), a window shown, or cancel.</summary>
    internal static async Task<string?> WatchAsync(Func<bool> exited, Action kill, Func<int> files, Func<string?> window,
        TimeSpan idle, TimeSpan poll, CancellationToken token)
    {
        var count = files();
        var since = DateTime.UtcNow;
        while (!exited())
        {
            if (token.IsCancellationRequested) { kill(); token.ThrowIfCancellationRequested(); }
            if (window() is { } w) { kill(); return "a window: " + w; }
            var now = files();
            if (now != count) { count = now; since = DateTime.UtcNow; }
            else if (DateTime.UtcNow - since > idle) { kill(); return $"no new file for {idle.TotalMinutes:0.#} min ({count} written)"; }
            await Task.Delay(poll, CancellationToken.None);
        }
        return null;
    }

    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder sb, int max);

    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr h, EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr h, int cmd);

    /// <summary>BodySlide's own progress window ("Processing Outfits"): a dialog too, known by its progress bar (any language) or title.</summary>
    internal static bool IsProgress(string title, bool hasBar) => hasBar || title.StartsWith("Processing Outfits", StringComparison.OrdinalIgnoreCase);

    private static bool HasBar(IntPtr h)
    {
        var bar = false;
        EnumChildWindows(h, (c, _) =>
        {
            var n = new StringBuilder(64); GetClassName(c, n, 64);
            bar = n.ToString().Equals("msctls_progress32", StringComparison.OrdinalIgnoreCase);
            return !bar;
        }, IntPtr.Zero);
        return bar;
    }

    /// <summary>A shown window of the process that is a question or an error (a dialog, or "Choose output set", "Error", "Warning").
    /// The progress window is put out of sight and is not one.</summary>
    internal static string? ShownWindow(int pid)
    {
        string? found = null;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var owner);
            if (owner != (uint)pid || !IsWindowVisible(h)) return true;
            var t = new StringBuilder(256); GetWindowText(h, t, 256);
            var c = new StringBuilder(64); GetClassName(h, c, 64);
            var title = t.ToString();
            if (IsProgress(title, HasBar(h))) { ShowWindowAsync(h, 0); return true; }
            if (c.ToString() == "#32770" || new[] { "Choose output set", "Error", "Warning" }.Any(w => title.Contains(w, StringComparison.OrdinalIgnoreCase)))
            { found = title.Length > 0 ? title : c.ToString(); return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
