using System.IO;
using System.Text.Json;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// "Funky's modlist" or "Build it yourself" installed in its own folder while the
/// player's current modlist stays as it is. The launcher keeps working with one folder per modlist (Settings.InstallDirs);
/// switching builds puts that build's folder there and swaps the modlist's own settings (mod choices, versions, packs, language)
/// with the copy each build keeps in its folder. Big game files the two builds share byte for byte are one file on disk
/// (hard links, same NTFS disk); everything else is the build's own copy. Nothing ever writes into a file in place (SafeFile).
/// </summary>
public static class SeparateBuild
{
    public const string Current = "current", Funky = "funky", Custom = "custom";
    public const string StateName = "funkylauncher-build.json";

    /// <summary>Only these are shared by a hard link: nobody edits them in place. Plugins, .xl, .nif/.tri
    /// (BodySlide), texts, ini, json, dll are always the build's own copy.</summary>
    public static readonly HashSet<string> LinkExt = new(StringComparer.OrdinalIgnoreCase) { ".archive", ".ba2", ".bsa", ".dds", ".wem", ".bk2", ".xwm", ".mesh" }; // .xwm (voices) and .mesh (Starfield models) too; .mp3 never (players retag their radio)

    /// <summary>"Current" of a game with the build cards keeps its version and its mods: no update in place,
    /// "Verify files" and "Reinstall" use the lists it was installed from; a new version goes in as "Funky's modlist" beside it.</summary>
    /// («на следующее обновление чтоб все сделал как должно быть», first task: the build updates in place
    /// as before 0.2.0, also for players who came with an old build): no build keeps its version any more.
    /// kept only across the step where the set of mods changes to our own
    /// (catalog "ownModsFrom"); every other new version updates in place.
    public static bool KeepsCurrent(Settings s, Modlist m) =>
        m.Installer != "gta" && m.OwnModsFrom.Length > 0 && ModChoices.HasChoice(m) && Active(s, m) == Current
        && s.InstalledVersion(m) is { Length: > 0 } v && Older(v, m.OwnModsFrom);

    /// <summary>The installed build is from before our own mods came and the catalog's version has them: taking the new version
    /// changes the set of mods (authors' mods out, ours in).</summary>
    public static bool CrossesOwnMods(Settings s, Modlist m) =>
        m.Installer != "gta" && m.OwnModsFrom.Length > 0 && s.InstalledVersion(m) is { Length: > 0 } v && Older(v, m.OwnModsFrom) && !Older(m.Version, m.OwnModsFrom);

    /// <summary>players of 0.2.0 keep the build they play; most players of 0.2.0 installed by the card "Funky's modlist". Such a build from
    /// before our own mods becomes "Current" when that place is free: only the name in the launcher's settings changes, no file of
    /// the build is touched; the new "Funky's modlist" then goes in beside it. "Build it yourself" stays as it is. Not in the
    /// middle of a separate install. True when renamed.</summary>
    public static bool KeepOldAsCurrent(Settings s, Modlist m)
    {
        try
        {
            if (!ModChoices.HasChoice(m) || !CrossesOwnMods(s, m) || Active(s, m) != Funky || s.BuildStarted.ContainsKey(m.Id) || !s.IsInstalled(m)) return false;
            var here = s.InstallDir(m).TrimEnd('\\', '/');
            s.BuildDirs.TryGetValue(m.Id, out var d);
            static bool Same(string a, string b) => string.Equals(a.TrimEnd('\\', '/'), b, StringComparison.OrdinalIgnoreCase);
            if (d != null && d.TryGetValue(Current, out var cur) && cur.Length > 0 && !Same(cur, here) && Directory.Exists(cur)) return false; // the place of "Current" is taken
            if (d != null && d.TryGetValue(Funky, out var fun) && fun.Length > 0 && !Same(fun, here) && Directory.Exists(fun)) return false; // not the build we think it is
            s.ActiveBuild.Remove(m.Id); // no record = "Current"
            if (d != null) { d.Remove(Current); d.Remove(Funky); if (d.Count == 0) s.BuildDirs.Remove(m.Id); }
            s.Save();
            AppLog.Write($"build: {m.Id} \"Funky's modlist\" {s.InstalledVersion(m)} stays as \"Current\" (our own mods come from {m.OwnModsFrom})");
            return true;
        }
        catch (Exception e) { AppLog.Write($"build: {m.Id} not kept as Current: {e.Message}"); return false; }
    }

    public static void KeepOld(Settings s, IEnumerable<Modlist> lists)
    {
        foreach (var m in lists.ToList()) KeepOldAsCurrent(s, m);
    }

    /// <summary>"0.1.7" is older than "0.1.8" (numbers part by part; anything that is no number counts as 0).</summary>
    public static bool Older(string a, string b)
    {
        static int[] P(string v) => v.Trim().TrimStart('v', 'V').Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).ToArray();
        var x = P(a); var y = P(b);
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var d = (i < x.Length ? x[i] : 0) - (i < y.Length ? y[i] : 0);
            if (d != 0) return d < 0;
        }
        return false;
    }

    /// <summary>what the player picks under a card whose build is not installed yet (language, packs, 18+). Kept apart
    /// from the build in use, so nothing of "Current" changes; it becomes that build's own when its install starts (Begin).</summary>
    public sealed class Planned
    {
        public string? Lang { get; set; }
        public Dictionary<string, bool> Packs { get; } = new(StringComparer.Ordinal);
        public bool? Adult { get; set; }
    }

    private static readonly Dictionary<string, Planned> _plans = new(StringComparer.Ordinal);

    public static Planned Plan(Modlist m, string kind) =>
        _plans.TryGetValue(m.Id + "|" + kind, out var p) ? p : _plans[m.Id + "|" + kind] = new Planned();

    /// <summary>A new build starts with the language, packs and 18+ the player has now; what was picked for it wins.</summary>
    public static string LangFor(Settings s, Modlist m, string kind) => Plan(m, kind).Lang ?? s.LangOf(m.Id);
    public static bool PackOn(Settings s, Modlist m, string kind, AddonFile pack) =>
        Plan(m, kind).Packs.TryGetValue(pack.AddonId, out var v) ? v : s.Addons.TryGetValue(pack.AddonId, out var p) ? p.On : AddonService.Prefs(new Settings(), pack).On;
    public static bool AdultFor(Settings s, Modlist m, string kind) => Plan(m, kind).Adult ?? s.AdultWanted.Contains(m.Id);

    private static void ApplyPlan(Settings s, Modlist m, string kind)
    {
        if (!_plans.Remove(m.Id + "|" + kind, out var p)) return;
        if (p.Lang != null) s.ModlistLang[m.Id] = p.Lang;
        foreach (var (id, on) in p.Packs) { if (!s.Addons.TryGetValue(id, out var pr)) s.Addons[id] = pr = new AddonPrefs(); pr.On = on; }
        if (p.Adult is { } a) { if (a) s.AdultWanted.Add(m.Id); else s.AdultWanted.Remove(m.Id); }
    }

    public static string Active(Settings s, Modlist m) => s.ActiveBuild.TryGetValue(m.Id, out var k) && k.Length > 0 ? k : Current;

    public static string? Dir(Settings s, Modlist m, string kind) =>
        kind == Active(s, m) ? s.InstallDir(m)
        : s.BuildDirs.TryGetValue(m.Id, out var d) && d.TryGetValue(kind, out var x) && x.Length > 0 ? x : null;

    public static bool Installed(Settings s, Modlist m, string kind) => Dir(s, m, kind) is { } d && Settings.IsInstalledIn(d);

    /// <summary>A separate install of this kind was started and not finished: CONTINUE.</summary>
    public static bool Started(Settings s, Modlist m, string kind) =>
        s.BuildStarted.TryGetValue(m.Id, out var v) && v.Split('|')[0] == kind;

    /// <summary>The installed version of a build (from its folder when it is not the one in use).</summary>
    public static string? VersionOf(Settings s, Modlist m, string kind)
    {
        if (kind == Active(s, m)) return s.InstalledVersion(m);
        return Dir(s, m, kind) is { } d && Read(d) is { } st && st.InstalledVersion is { Length: > 0 } v ? v : null;
    }

    // ---- each build's own settings, kept in its folder

    private sealed class State
    {
        public string Modlist { get; set; } = "";
        public Dictionary<string, bool>? ModChoices { get; set; }
        public List<string>? DlcOn { get; set; }
        public List<string>? DlcMissing { get; set; }
        public bool LevelsConverted { get; set; }
        public bool ChoicesFromLevel { get; set; }
        public string? InstalledVersion { get; set; }
        public PreviousInstall? Previous { get; set; }
        public string? Lang { get; set; }
        public bool Adult { get; set; }
        public bool GraphicsChosen { get; set; }
        public Dictionary<string, AddonPrefs>? Packs { get; set; }
        public PcMatch.Record? Match { get; set; }
    }

    private static State? Read(string dir)
    {
        try { var f = Path.Combine(dir, StateName); return File.Exists(f) ? JsonSerializer.Deserialize<State>(File.ReadAllText(f)) : null; }
        catch { return null; }
    }

    private static bool Ours(Modlist m, string addonId) => addonId == m.Id || addonId.StartsWith(m.Id + "-", StringComparison.Ordinal);

    private static void Save(Settings s, Modlist m, string dir)
    {
        if (!Directory.Exists(dir)) return;
        var st = new State
        {
            Modlist = m.Id,
            ModChoices = s.ModChoices.TryGetValue(m.Id, out var c) ? c : null,
            DlcOn = s.DlcOn.TryGetValue(m.Id, out var on) ? on : null,
            DlcMissing = s.DlcMissing.TryGetValue(m.Id, out var miss) ? miss : null,
            LevelsConverted = s.LevelsConverted.Contains(m.Id),
            ChoicesFromLevel = s.ChoicesFromLevel.Contains(m.Id),
            InstalledVersion = s.InstalledVersions.TryGetValue(m.Id, out var v) ? v : null,
            Previous = s.Previous.TryGetValue(m.Id, out var p) ? p : null,
            Lang = s.ModlistLang.TryGetValue(m.Id, out var l) ? l : null,
            Adult = s.AdultWanted.Contains(m.Id),
            GraphicsChosen = s.GraphicsChosen.Contains(m.Id),
            Match = s.PcMatch.GetValueOrDefault(m.Id),
            Packs = s.Addons.Where(x => Ours(m, x.Key)).ToDictionary(x => x.Key, x => x.Value),
        };
        SafeFile.WriteAllText(Path.Combine(dir, StateName), JsonSerializer.Serialize(st, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Load(Settings s, Modlist m, State? st)
    {
        st ??= new State { Modlist = m.Id };
        void Put<T>(Dictionary<string, T> d, T? v) where T : class { if (v != null) d[m.Id] = v; else d.Remove(m.Id); }
        void Flag(HashSet<string> h, bool on) { if (on) h.Add(m.Id); else h.Remove(m.Id); }
        Put(s.ModChoices, st.ModChoices == null ? null : new Dictionary<string, bool>(st.ModChoices, StringComparer.OrdinalIgnoreCase));
        Put(s.DlcOn, st.DlcOn);
        Put(s.DlcMissing, st.DlcMissing);
        Flag(s.LevelsConverted, st.LevelsConverted);
        Flag(s.ChoicesFromLevel, st.ChoicesFromLevel);
        Put(s.InstalledVersions, st.InstalledVersion);
        Put(s.PcMatch, st.Match);
        Put(s.Previous, st.Previous);
        Put(s.ModlistLang, st.Lang);
        Flag(s.AdultWanted, st.Adult);
        Flag(s.GraphicsChosen, st.GraphicsChosen);
        if (st.Packs != null)
        {
            foreach (var k in s.Addons.Keys.Where(k => Ours(m, k)).ToList()) s.Addons.Remove(k);
            foreach (var (k, v) in st.Packs) s.Addons[k] = v;
        }
    }

    private static void Remember(Settings s, Modlist m, string kind, string dir)
    {
        if (!s.BuildDirs.TryGetValue(m.Id, out var d)) s.BuildDirs[m.Id] = d = new();
        d[kind] = dir;
    }

    /// <summary>Puts the build of this kind in use: its folder, its settings. The one in use keeps its settings in its folder.</summary>
    public static void Switch(Settings s, Modlist m, string kind)
    {
        var from = Active(s, m);
        if (kind == from) return;
        var to = Dir(s, m, kind) ?? throw new InvalidOperationException("no build " + kind);
        var cur = s.InstallDir(m);
        Save(s, m, cur);
        Remember(s, m, from, cur);
        s.InstallDirs[m.Id] = to;
        Load(s, m, Read(to));
        s.ActiveBuild[m.Id] = kind;
        s.Save();
        AppLog.Write($"build: {m.Id} {from} -> {kind} ({to})");
    }

    /// <summary>A new folder next to the current one, Latin letters only, never someone else's folder.</summary>
    public static string NewDir(Settings s, Modlist m, string kind)
    {
        if (Started(s, m, kind) && s.BuildDirs.TryGetValue(m.Id, out var d) && d.TryGetValue(kind, out var was) && was.Length > 0) return was; // CONTINUE
        var cur = s.InstallDir(m).TrimEnd('\\', '/');
        var parent = Path.GetDirectoryName(cur) ?? Path.GetPathRoot(cur) ?? "C:\\";
        var name = m.Id + "-" + kind;
        var dir = Path.Combine(parent, name);
        if (!SystemCheck.IsPlainPath(dir)) dir = Path.Combine(Path.GetPathRoot(cur) ?? "C:\\", "Games", name);
        var basis = dir;
        for (var n = 2; Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(); n++) dir = basis + "-" + n;
        return dir;
    }

    /// <summary>Starts (or continues) installing a build of this kind into its folder: the folder and a fresh set of the modlist's
    /// settings go in use; the build the player had stays in its folder with its settings. "funky": Funky's set (no choices).</summary>
    public static void Begin(Settings s, Modlist m, string kind, string dir, Dictionary<string, bool>? choices)
    {
        var from = Active(s, m);
        var cur = s.InstallDir(m);
        Save(s, m, cur);
        Remember(s, m, from, cur);
        Remember(s, m, kind, dir);
        SafeFile.CreateDir(dir);
        var st = Read(dir) ?? Read(cur) ?? new State { Modlist = m.Id };
        if (Read(dir) == null)
        {
            // the new build: Funky's set or the given choices, nothing installed yet; the language and packs as the player has them
            st.ModChoices = choices; st.ChoicesFromLevel = false; st.InstalledVersion = null; st.Previous = null; st.DlcMissing = null; st.Match = null;
        }
        s.InstallDirs[m.Id] = dir;
        Load(s, m, st);
        // the set matched for "Build it yourself" goes with it; the choice before it is of no use once the install began
        if (kind == Custom && s.PcMatch.Remove(PcMatch.DraftKey(m), out var match)) { match.Installed = false; match.Previous = null; s.PcMatch[m.Id] = match; }
        ApplyPlan(s, m, kind); // what the player picked under this card before the install
        s.ActiveBuild[m.Id] = kind;
        s.BuildStarted[m.Id] = kind + "|" + (s.BuildStarted.TryGetValue(m.Id, out var v) && v.Split('|') is { Length: 2 } p && p[0] == kind ? p[1] : from);
        s.Save();
        AppLog.Write($"build: {m.Id} separate install of {kind} into {dir} (from {from})");
    }

    /// <summary>The separate install finished: the new build stays in use.</summary>
    public static void Finished(Settings s, Modlist m)
    {
        if (!s.BuildStarted.Remove(m.Id)) return;
        Save(s, m, s.InstallDir(m));
        s.Save();
    }

    /// <summary>The separate install stopped (Stop, error, no space): back to the build the player had; CONTINUE stays.</summary>
    public static void Back(Settings s, Modlist m)
    {
        if (!s.BuildStarted.TryGetValue(m.Id, out var v) || v.Split('|') is not { Length: 2 } p) return;
        if (Active(s, m) == p[0] && Dir(s, m, p[1]) != null) Switch(s, m, p[1]);
    }

    /// <summary>At start: a launcher closed in the middle of a separate install goes back to the build the player had.</summary>
    public static void AfterStart(Settings s, IEnumerable<Modlist> lists)
    {
        foreach (var m in lists.Where(x => s.BuildStarted.ContainsKey(x.Id)))
            try { Back(s, m); } catch (Exception e) { AppLog.Write($"build: {m.Id} not switched back: {e.Message}"); }
    }

    // ---- shared files

    /// <summary>Where the same mod sits in the build the install was started from (its folder may have the Russian name).</summary>
    public static Func<string, string?>? Twin(Settings s, Modlist m)
    {
        if (!s.BuildStarted.TryGetValue(m.Id, out var v) || v.Split('|') is not { Length: 2 } p || Dir(s, m, p[1]) is not { } src) return null;
        var mods = Path.Combine(src, "mods");
        var back = (Addons.Order(m.Id)?.LatinFolders ?? new()).ToDictionary(x => x.Value, x => x.Key, StringComparer.OrdinalIgnoreCase);
        return folder =>
        {
            var d = Path.Combine(mods, folder);
            if (Directory.Exists(d)) return d;
            return back.TryGetValue(folder, out var ru) && Directory.Exists(Path.Combine(mods, ru)) ? Path.Combine(mods, ru) : null;
        };
    }

    /// <summary>Files of the freshly unpacked mod (made from the archive, so exactly what the modlist wants) that the other build
    /// has byte for byte become one file with it. Returns the bytes saved; stops at the first link that cannot be made (another disk).</summary>
    public static long LinkSame(string fresh, string? twin)
    {
        if (twin == null || !Directory.Exists(twin)) return 0;
        long saved = 0;
        foreach (var f in Directory.EnumerateFiles(fresh, "*", SearchOption.AllDirectories).Where(f => LinkExt.Contains(Path.GetExtension(f))).ToList())
        {
            var other = Path.Combine(twin, Path.GetRelativePath(fresh, f));
            try
            {
                var len = new FileInfo(f).Length;
                if (!File.Exists(other) || new FileInfo(other).Length != len || !SameBytes(f, other)) continue;
                var tmp = f + ".fl-link";
                if (File.Exists(tmp)) SafeFile.Delete(tmp);
                if (!HardLink.TryCreate(tmp, other)) { AppLog.Write($"build: hard links not possible here ({Path.GetPathRoot(f)} / {Path.GetPathRoot(other)}), copies"); return saved; }
                SafeFile.Replace(tmp, f);
                saved += len;
            }
            catch (Exception e) { AppLog.Write($"build: {f} kept as a copy: {e.Message}"); }
        }
        return saved;
    }

    private static bool SameBytes(string a, string b)
    {
        if (HardLink.Same(a, b)) return true;
        const int N = 1 << 20;
        using var x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.Read, N, FileOptions.SequentialScan);
        using var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.Read, N, FileOptions.SequentialScan);
        var bx = new byte[N]; var by = new byte[N];
        while (true)
        {
            var n = x.ReadAtLeast(bx, N, false);
            var k = y.ReadAtLeast(by, N, false);
            if (n != k || !bx.AsSpan(0, n).SequenceEqual(by.AsSpan(0, k))) return false;
            if (n < N) return true;
        }
    }

    /// <summary>Bytes the other build holds in files that can be shared (the mods of this set it has in the same Nexus file).</summary>
    public static long Shareable(Settings s, Modlist m)
    {
        if (Twin(s, m) is not { } twin) return 0;
        var want = ModChoices.Filter(s, m);
        long n = 0;
        foreach (var x in Addons.All(m.Id).SelectMany(a => a.Mods).Where(want).Where(x => x.ModFolder.Length > 0))
            if (twin(x.ModFolder) is { } d && AddonService.IsCurrentAt(d, x))
                n += Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Where(f => LinkExt.Contains(Path.GetExtension(f))).Sum(f => new FileInfo(f).Length);
        return n;
    }
}
