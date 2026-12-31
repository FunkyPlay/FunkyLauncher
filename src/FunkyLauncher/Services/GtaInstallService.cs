// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.23: GTA V Enhanced — no MO2 here: the mods go straight into the game folder. Three versions from three packs
/// (addons/gta5v3-main.json = Standard, + gta5v3-high.json = High, + gta5v3-heavy.json = Ultra; High and Ultra need
/// NaturalVision Enhanced, which the player installs himself). Every file we write is listed in
/// &lt;game&gt;\_FunkyPlay\installed.txt and every file we overwrite is kept in &lt;game&gt;\_FunkyPlay\backup, so
/// "Restore clean game" puts the folder back exactly. NVE's own files are never edited or replaced:
/// add-on packs go through Simple Mods Loader (mods\update\x64\dlcpacks), our overrides into its update.rpf layer.
/// </summary>
public static partial class GtaInstallService
{
    public const string ModlistId = "gta5";

    /// <summary>
    /// The packs of 0.1.25 and later. Launchers up to 0.1.24.2 download gta5-*.json from main by themselves and know neither
    /// iniOnce, "{ru?…}" nor retire: they would write these as they are and leave Benny's pack next to SPA II (endless
    /// "GTA Online" loading, found in a test). So the new data has its own name and gta5-*.json stays as 0.1.24 left it.
    /// </summary>
    // 0.2.1: "gta5v3" (our own mods for the game without NVE). Launcher 0.2.0 goes on reading "gta5v2", which stays as it was,
    // so nothing changes for its players until they update the launcher
    public static string PackFile(string kind) => $"{_scheme ?? "gta5v3"}-{kind}.json";
    /// <summary>set while the plan of a "Current" that was Funky's build of 0.2.0 is made: it is read by the lists it was
    /// installed from (gta5v2), never by the new ones. Per thread: a plan is made in one go.</summary>
    [ThreadStatic] private static string? _scheme;
    public const string GameExe = "GTA5_Enhanced.exe";
    /// <summary>Settings.InstallDirs key of the game folder (the modlist's own install folder keeps the downloads).</summary>
    public const string GameKey = "gta5-game";

    /// <summary>Installed into the game folder the player picked (Settings.IsInstalled for this modlist).</summary>
    public static bool IsInstalled(Settings s) => s.InstallDirs.TryGetValue(GameKey, out var g) && !string.IsNullOrEmpty(g) && IsInstalled(g);

    // ---------------------------------------------------------------- data

    public sealed class Pack
    {
        [JsonPropertyName("addonId")] public string AddonId { get; set; } = "";
        [JsonPropertyName("listVersion")] public string ListVersion { get; set; } = "";
        [JsonPropertyName("gameVersion")] public string GameVersion { get; set; } = "";
        [JsonPropertyName("tokens")] public Dictionary<string, Dictionary<string, string>> Tokens { get; set; } = new();
        [JsonPropertyName("merge")] public List<Merge> Merge { get; set; } = new();
        [JsonPropertyName("mods")] public List<Mod> Mods { get; set; } = new();
    }

    public sealed class Merge
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("when")] public string? When { get; set; }
        [JsonPropertyName("enabled")] public bool? Enabled { get; set; }
        [JsonPropertyName("copy")] public string? Copy { get; set; }
    }

    public sealed class Mod
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("displayName")] public string DisplayName { get; set; } = "";
        /// <summary>The name the player sees: a variant's mark ("(standard)", "(NVE)", "(as ASI, with NVE)") is never shown.</summary>
        [JsonIgnore] public string Shown => VariantMark.Replace(DisplayName.Length > 0 ? DisplayName : Id, "");
        /// <summary>0.1.24: shown on the page under the versions.</summary>
        [JsonPropertyName("author")] public string Author { get; set; } = "";
        [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
        [JsonPropertyName("nexus")] public AddonNexus Nexus { get; set; } = new();
        [JsonPropertyName("download")] public Download? Download { get; set; }
        [JsonPropertyName("archive")] public AddonArchive Archive { get; set; } = new();
        [JsonPropertyName("install")] public Install Install { get; set; } = new();
        [JsonPropertyName("nested")] public Dictionary<string, List<List<string>>> Nested { get; set; } = new();
        [JsonPropertyName("iniSet")] public Dictionary<string, Dictionary<string, Dictionary<string, string>>> IniSet { get; set; } = new();
        [JsonPropertyName("jsonSet")] public Dictionary<string, Dictionary<string, JsonElement>> JsonSet { get; set; } = new();
        // iniSet only into a file this install creates: an update or a repair keeps what the player chose
        [JsonPropertyName("iniOnce")] public bool IniOnce { get; set; }
        [JsonPropertyName("iniIf")] public Dictionary<string, Dictionary<string, Dictionary<string, string>>> IniIf { get; set; } = new();
        [JsonPropertyName("settingsNote")] public LocText SettingsNote { get; set; } = new();
        [JsonPropertyName("userArchive")] public UserArchive? UserArchive { get; set; }
        [JsonPropertyName("mapAfterPick")] public List<List<string>> MapAfterPick { get; set; } = new();
        [JsonPropertyName("when")] public string? When { get; set; }
        [JsonPropertyName("hold")] public JsonElement? Hold { get; set; }
        [JsonPropertyName("required")] public bool Required { get; set; }
        [JsonPropertyName("default")] public bool? Default { get; set; }
        [JsonPropertyName("noOverwrite")] public bool NoOverwrite { get; set; }
        [JsonPropertyName("provides")] public string? Provides { get; set; }
        // files of ours from an older version that must be gone before this mod is laid down (SPA II: Benny's bennys_sp pack)
        [JsonPropertyName("retire")] public List<string> Retire { get; set; } = new();
        /// <summary>"How to play" of the mod (keys, menu, setup), shown by the Library button.</summary>
        [JsonPropertyName("guide")] public Core.ModGuide? Guide { get; set; }

        public bool OnHold => Hold is { ValueKind: JsonValueKind.Object };
        public bool IsManual => Install.Type == "manual";
        private static readonly System.Text.RegularExpressions.Regex VariantMark =
            new(@"\s*\((?:standard|NVE|as ASI, with NVE)\)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    public sealed class Download
    {
        [JsonPropertyName("url")] public string Url { get; set; } = "";
        [JsonPropertyName("urls")] public List<string> Urls { get; set; } = new();
    }

    public sealed class Install
    {
        [JsonPropertyName("type")] public string Type { get; set; } = "files";
        [JsonPropertyName("map")] public List<List<string>> Map { get; set; } = new();
        [JsonPropertyName("page")] public string Page { get; set; } = "";
        [JsonPropertyName("check")] public List<string> Check { get; set; } = new();
        [JsonPropertyName("note")] public LocText Note { get; set; } = new();
    }

    public sealed class UserArchive
    {
        [JsonPropertyName("expect")] public string Expect { get; set; } = "";
        [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };

    /// <summary>Standard / High / Ultra packs: the cached online copy first, the one built into the launcher otherwise.</summary>
    public static Pack? LoadPack(string kind)
    {
        try
        {
            string? json = null;
            var cached = Path.Combine(OnlineData.AddonsCache, PackFile(kind));
            if (File.Exists(cached)) json = File.ReadAllText(cached);
            if (json == null)
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{PackFile(kind)}"));
                if (r == null) return null;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            return ParsePack(json);
        }
        catch (Exception ex) { AppLog.Write($"gta pack {kind}: {ex.Message}"); return null; }
    }

    internal static Pack? ParsePack(string json) => JsonSerializer.Deserialize<Pack>(json, Json);

    /// <summary>
    /// before every PLAY. The Rockstar Games Launcher may write args.txt anew after its update and
    /// drop our "-nobattleye": then BattlEye starts and the script mods do not. Only a game with our journal gets it back
    /// (on the same journal line, so "Restore clean game" still takes it away). True when the line was missing.
    /// </summary>
    public static bool EnsureNoBattlEye(string game)
    {
        if (!IsInstalled(game)) return false;
        var args = Path.Combine(game, "args.txt");
        if (File.Exists(args) && File.ReadAllLines(args).Any(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Contains(NoBattlEye, StringComparer.OrdinalIgnoreCase))) return false;
        var log = new InstallLog(game);
        log.AppendLine(args, NoBattlEye);
        log.Save();
        AppLog.Write("gta play: -nobattleye was missing in args.txt, put back");
        return true;
    }

    public const string NoBattlEye = "-nobattleye";

    /// <summary>The processes of BattlEye for GTA V Enhanced: the game's own BE start file and BattlEye's service.</summary>
    public static readonly string[] BattlEyeProcesses = { "GTA5_Enhanced_BE", "BEService", "BEService_x64" };

    /// <summary>the mods with a "How to play" guide in the version the player chose (Standard / High / Ultra),
    /// only what this game folder gets (NVE or not), in the packs' order.</summary>
    public static List<Core.GuideEntry> Guides(Settings s, int level)
    {
        var game = s.InstallDirs.TryGetValue(GameKey, out var g) ? g : null;
        var nve = game != null && Directory.Exists(game) && HasNve(game);
        var list = new List<Core.GuideEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in new[] { "main", "high", "heavy" }.Take(level + 1))
            foreach (var x in LoadPack(k)?.Mods ?? new())
            {
                if (x.Guide is not { IsEmpty: false } guide || !seen.Add(x.Id)) continue;
                if (game != null && (x.When == "nve" && !nve || x.When == "std" && nve)) continue;
                var page = x.Nexus.ModId > 0 && x.Nexus.Game.Length > 0 ? $"https://www.nexusmods.com/{x.Nexus.Game}/mods/{x.Nexus.ModId}"
                    : x.Install.Page.Length > 0 ? x.Install.Page : x.Download?.Url ?? "";
                list.Add(new Core.GuideEntry(x.Shown, x.Author, page, guide));
            }
        return list;
    }

    // ---------------------------------------------------------------- the game folder

    /// <summary>NaturalVision Enhanced is installed (its loader and its update pack are in the game folder).</summary>
    public static bool HasNve(string game) =>
        File.Exists(Path.Combine(game, "NVE.asi")) && File.Exists(Path.Combine(game, "onigiri.asi"))
        && Directory.Exists(Path.Combine(game, "onigiri", "dlcpacks", "NVE_update"));

    /// <summary>NVE's own pack list: with NVE the game reads this one (onigiri layer), not the one Simple Mods Loader extends.</summary>
    public static string NveDlclist(string game) => Path.Combine(game, "onigiri", "common", "data", "dlclist.xml");

    /// <summary>
    /// The lines NVE's dlclist.xml still lacks for our add-on packs (mods\update\x64\dlcpacks\&lt;name&gt;\dlc.rpf: cars,
    /// Benny's, Real LA Peds). The file is only read: — NVE's terms forbid us to change its files, so the
    /// player adds the lines himself (the page shows them with "Copy"). Null when there is no such file.
    /// </summary>
    public static List<string>? MissingNveDlcItems(string game)
    {
        var file = NveDlclist(game);
        var packs = Path.Combine(game, "mods", "update", "x64", "dlcpacks");
        if (!File.Exists(file)) return null;
        string text;
        try { text = File.ReadAllText(file); } catch { return null; }
        if (!Directory.Exists(packs)) return new();
        return Directory.EnumerateDirectories(packs)
            .Where(d => File.Exists(Path.Combine(d, "dlc.rpf")))
            .Select(d => "dlcpacks:/" + Path.GetFileName(d) + "/")
            .Where(item => text.IndexOf(item, StringComparison.OrdinalIgnoreCase) < 0)
            .Select(item => "\t\t<Item>" + item + "</Item>")
            .ToList();
    }

    /// <summary>
    /// The lines of our retired packs (Benny's bennys_sp) the player once pasted into NVE's dlclist.xml: only read, never
    /// edited - the page shows them and he takes them out himself. A line of a pack still there is not ours to name.
    /// </summary>
    public static List<string> StaleNveDlcItems(string game)
    {
        var file = NveDlclist(game);
        if (!File.Exists(file)) return new();
        string text;
        try { text = File.ReadAllText(file); } catch { return new(); }
        return (LoadPack("main")?.Mods ?? new()).SelectMany(x => x.Retire)
            .Where(r => r.StartsWith("{dlcpacks}/", StringComparison.Ordinal))
            .Select(r => r["{dlcpacks}/".Length..].Split('/')[0])
            .Where(p => !File.Exists(Path.Combine(game, "mods", "update", "x64", "dlcpacks", p, "dlc.rpf")))
            .Select(p => "dlcpacks:/" + p + "/")
            .Where(item => text.IndexOf(item, StringComparison.OrdinalIgnoreCase) >= 0)
            .Select(item => "<Item>" + item + "</Item>")
            .Distinct().ToList();
    }

    private static string OursDir(string game) => Path.Combine(game, "_FunkyPlay");
    private static string InstalledList(string game) => Path.Combine(OursDir(game), "installed.txt");
    private static string BackupDir(string game) => Path.Combine(OursDir(game), "backup");

    /// <summary>Mods of ours in the game: a journal with files.</summary>
    public static bool IsInstalled(string game)
    {
        try { return File.Exists(InstalledList(game)) && File.ReadLines(InstalledList(game)).Any(l => l.StartsWith("+ ")); }
        catch { return false; }
    }

    /// <summary>{gameRoot}, {downloads}, {nested} and the NVE / standard table of the main pack.</summary>
    private static string Expand(string path, Pack main, string game, string downloads, bool nve)
    {
        var p = path.Replace("{gameRoot}", game).Replace("{downloads}", downloads);
        if (main.Tokens.TryGetValue(nve ? "nve" : "std", out var t))
            foreach (var (k, v) in t) p = p.Replace(k, v);
        p = p.Replace('/', '\\');
        return Path.IsPathRooted(p) ? Path.GetFullPath(p) : Path.GetFullPath(Path.Combine(game, p));
    }

    // ---------------------------------------------------------------- plan

    /// <summary><paramref name="Leaves"/>: it is in the game now, but goes aside together with the build it came with.</summary>
    public sealed record ManualStep(Mod Mod, bool Done, bool Required, bool Leaves = false);

    public sealed class Plan
    {
        public List<Mod> Install { get; } = new();
        public List<ManualStep> Manual { get; } = new();
        public List<Merge> Merges { get; } = new();
        public bool Nve { get; init; }
        public Pack Main { get; init; } = new();
        /// <summary>Required manual steps not done yet (Script Hook V; NVE for High/Ultra): the install cannot start.</summary>
        public IEnumerable<ManualStep> Blocking => Manual.Where(x => x.Required && !x.Done);
    }

    /// <summary>What a version (0 Standard, 1 High, 2 Ultra) installs into this game folder.</summary>
    public static Plan? MakePlan(string game, string downloads, int level, Func<Mod, bool>? keep = null)
    {
        if (LoadPack("main") is not { } main) return null;
        var packs = new List<Pack> { main };
        if (level >= 1 && LoadPack("high") is { } high) packs.Add(high);
        if (level >= 2 && LoadPack("heavy") is { } heavy) packs.Add(heavy);
        var nve = HasNve(game);
        var plan = new Plan { Nve = nve, Main = main };
        foreach (var x in packs.SelectMany(p => p.Mods))
        {
            if (x.OnHold) continue;                                    // waiting for the author's answer (Drive V, Deformation)
            if (keep != null && !keep(x)) continue;                    // "Build it yourself" without this mod
            if (x.When == "nve" && !nve || x.When == "std" && nve) continue;
            // a file the player downloads himself (Script Hook V, Dispatch V): installed from his archive when it is found;
            // a required one without its archive (and not in the game yet) blocks INSTALL like any manual step
            if (x.IsManual && x.UserArchive != null)
            {
                var inGame = x.Install.Check.Count > 0 && x.Install.Check.Where(c => !c.Contains("{downloads}"))
                    .All(c => CheckOne(c, main, game, downloads, nve)) && x.Install.Check.Any(c => !c.Contains("{downloads}"));
                if (FindUserArchive(x, main, game, downloads, nve) != null) { plan.Install.Add(x); continue; }
                plan.Manual.Add(new ManualStep(x, inGame, x.Required));
                continue;
            }
            if (x.IsManual && x.UserArchive == null)
            {
                var done = x.Install.Check.Count > 0 && x.Install.Check.All(c => CheckOne(c, main, game, downloads, nve));
                plan.Manual.Add(new ManualStep(x, done, x.Required));
                continue;
            }
            if (x.Default == false && keep == null) continue;          // optional, shown as a link only (switched on in "Build it yourself")
            plan.Install.Add(x);
        }
        // a merge takes a file of one mod's
        // archive ("Dispatch 3.gameconfigs/..."): it goes only with that mod in this install
        plan.Merges.AddRange(main.Merge.Where(mg => !string.IsNullOrEmpty(mg.Copy) && (mg.When == null || (mg.When == "nve") == nve)
            && MergeSource(mg, plan.Install) != null));
        return plan;
    }

    /// <summary>The mod whose archive a copy merge reads: "Dispatch 3.gameconfigs/High/gameconfig.xml" → the player's own
    /// archive of the mod named "Dispatch …". Null when that mod is not among <paramref name="mods"/>.</summary>
    internal static Mod? MergeSource(Merge mg, IEnumerable<Mod> mods)
    {
        var from = (mg.Copy ?? "").Split("->", 2)[0].Trim();
        var word = from.Split(' ', 2)[0];
        if (word.Length == 0 || !from.Contains(' ')) return null;
        return mods.FirstOrDefault(x => x.UserArchive != null && x.Id.StartsWith(word + " ", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Tests only: another place of the player's Downloads (the real one may hold a Script Hook V).</summary>
    internal static string? DownloadsForTests;
    private static string PlayerDownloads => DownloadsForTests ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>
    /// The player's own archive of a mod: a "{downloads}/…" pattern from its check list (Dispatch V), or a file named as
    /// "userArchive.expect" in the modlist's downloads or the player's Downloads folder (Script Hook V).
    /// </summary>
    public static string? FindUserArchive(Mod x, Pack main, string game, string downloads, bool nve)
    {
        if (x.UserArchive == null) return null;
        try
        {
            foreach (var c in x.Install.Check.Where(c => c.Contains("{downloads}")))
            {
                var p = Expand(c, main, game, downloads, nve);
                var dir = Path.GetDirectoryName(p)!;
                if (Directory.Exists(dir) && Directory.EnumerateFiles(dir, Path.GetFileName(p)).FirstOrDefault() is { } f) return f;
            }
            var expect = x.UserArchive.Expect;
            if (expect.Length > 0 && expect.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
                foreach (var dir in new[] { downloads, PlayerDownloads })
                {
                    var f = Path.Combine(dir, expect);
                    if (File.Exists(f)) return f;
                }
        }
        catch { }
        return null;
    }

    /// <summary>The file is the very archive the list was made with (no checksum in the list: any is taken, as before).</summary>
    internal static bool IsUserArchive(Mod x, string file)
    {
        if (x.UserArchive is not { Sha256.Length: > 0 } u) return true;
        using var f = File.OpenRead(file);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f)).Equals(u.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Every file the mod is known by lies in the set-aside build (archives in the downloads folder say nothing about it).</summary>
    private static bool InShelved(string game, string id, Mod x, Plan plan)
    {
        var files = Path.Combine(BuildDir(game, id), "files");
        var checks = x.Install.Check.Where(c => !c.Contains("{downloads}")).ToList();
        return checks.Count > 0 && checks.All(c => CheckOne(c, plan.Main, files, "", plan.Nve));
    }

    private static bool CheckOne(string check, Pack main, string game, string downloads, bool nve)
    {
        var p = Expand(check, main, game, downloads, nve);
        if (p.Contains('*'))
        {
            var dir = Path.GetDirectoryName(p)!;
            return Directory.Exists(dir) && Directory.EnumerateFiles(dir, Path.GetFileName(p)).Any();
        }
        return File.Exists(p) || Directory.Exists(p);
    }

    // ---------------------------------------------------------------- install

    public sealed record Result(int Installed, List<ManualItem> NeedManual, List<string> Errors, List<string> Skipped);

    /// <summary>
    /// Downloads what is missing (Nexus through the player's login, GitHub directly), checks every archive, lays the
    /// files into the game folder and writes the settings. Files from Nexus that need "Slow download" come back in
    /// <see cref="Result.NeedManual"/> — the caller shows the download window and runs this again.
    /// </summary>
    public static async Task<Result> InstallAsync(string game, string downloads, Plan plan, IProgress<string> progress, CancellationToken token)
    {
        AddonService.NewRun("install gta"); // the count of failed tries starts again with every install
        SafeFile.CreateDir(downloads);
        SafeFile.CreateDir(OursDir(game));
        var log = new InstallLog(game);
        var manual = new List<ManualItem>();
        var errors = new List<string>();
        var skipped = new List<string>();
        var done = 0;
        var work = Path.Combine(Path.GetTempPath(), "fl-gta-unpack");
        // the unpacked archives of the player's own files (Script Hook V, Dispatch V), by mod: a merge reads its own mod's
        var userDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < plan.Install.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var x = plan.Install[i];
            var name = x.Shown;
            var retired = new List<string>();
            try
            {
                string archive = "";
                string? looseDir = null;
                if (x.Download is { Urls.Count: > 0 } loose && string.IsNullOrEmpty(x.Archive.LocalFileName))
                {
                    // single files from GitHub (ReShade effects pinned to a commit): no archive, kept in downloads\<mod>
                    looseDir = Path.Combine(downloads, Safe(x.ModFolder));
                    SafeFile.CreateDir(looseDir);
                    progress.Report(Loc.F("addon.downloading", i + 1, plan.Install.Count, name));
                    var failed = false;
                    foreach (var u in loose.Urls)
                    {
                        var f = Path.Combine(looseDir, Uri.UnescapeDataString(u[(u.LastIndexOf('/') + 1)..]));
                        if (!File.Exists(f) && !await DownloadUrlAsync(u, f, 0, token)) { failed = true; break; }
                    }
                    if (failed) { errors.Add(Loc.F("gta.err.download", name, Loc.T("setup.resume"))); continue; }
                }
                else if (x.UserArchive != null)
                {
                    // a file the player downloads himself
                    var found = FindUserArchive(x, plan.Main, game, downloads, plan.Nve);
                    if (found == null) { skipped.Add(name); continue; }
                    progress.Report(Loc.F("addon.checking", i + 1, plan.Install.Count, name));
                    if (!string.Equals(await AddonService.Sha256Async(found, token), x.UserArchive.Sha256, StringComparison.OrdinalIgnoreCase))
                    { errors.Add(Loc.F("addon.err.hash", name)); continue; }
                    archive = found;
                }
                else
                {
                    archive = Path.Combine(downloads, x.Archive.LocalFileName);
                    if (!ManualQueue.IsPresent(downloads, x.Archive.LocalFileName, x.Archive.Size))
                    {
                        progress.Report(Loc.F("addon.downloading", i + 1, plan.Install.Count, name));
                        var ok = x.Download is { Url.Length: > 0 } d
                            ? await DownloadUrlAsync(d.Url, archive, x.Archive.Size, token)
                            : x.Nexus.ModId > 0 && await AddonService.DownloadAsync(new AddonMod { Nexus = x.Nexus, Archive = x.Archive }, archive, token);
                        if (!ok)
                        {
                            if (x.Nexus.ModId > 0)
                                manual.Add(new ManualItem { ArchiveName = x.Archive.LocalFileName, Size = x.Archive.Size, ModName = name,
                                    GameDomain = x.Nexus.Game, ModId = x.Nexus.ModId, FileId = x.Nexus.FileId });
                            else errors.Add(Loc.F("gta.err.download", name, Loc.T("setup.resume")));
                            continue;
                        }
                    }
                    progress.Report(Loc.F("addon.checking", i + 1, plan.Install.Count, name));
                    if (!string.IsNullOrEmpty(x.Archive.Sha256)
                        && !string.Equals(await AddonService.Sha256Async(archive, token), x.Archive.Sha256, StringComparison.OrdinalIgnoreCase))
                    { errors.Add(Loc.F("addon.err.hash", name)); continue; }
                }

                progress.Report(Loc.F("addon.unpacking", i + 1, plan.Install.Count, name));
                var tmp = looseDir ?? Path.Combine(work, Safe(x.ModFolder));
                if (looseDir == null)
                {
                    if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
                    SafeFile.CreateDir(tmp);
                    await Archives.ExtractAsync(archive, tmp, token);
                }
                var map = x.UserArchive != null ? x.MapAfterPick : x.Install.Map;
                // right before the files, once the archive is here and checked: never a moment with both of them in the game
                var foreign = x.Retire.Select(r => Expand(r, plan.Main, game, downloads, plan.Nve))
                    .FirstOrDefault(f => File.Exists(f) && !log.IsOurs(f));
                if (foreign != null) { errors.Add(Loc.F("gta.err.retire", name, Path.GetRelativePath(game, foreign))); continue; }
                foreach (var f in x.Retire.Select(r => Expand(r, plan.Main, game, downloads, plan.Nve)).Where(File.Exists))
                {
                    log.Retire(f);
                    retired.Add(f);
                }
                var keep = x.IniOnce
                    ? x.IniSet.Keys.Concat(x.IniIf.Keys).Where(rel => FindModFile(x, plan, game, rel) != null).ToHashSet(StringComparer.OrdinalIgnoreCase)
                    : null;
                foreach (var pair in map)
                {
                    if (pair.Count < 2) continue;
                    // 0.2.1: "{ru?scripts:en}/FunkyTaxi.ini": our own mods bring their settings file in the window's language (comments too)
                    var src = Resolve(tmp, LangCond.Replace(pair[0], m => Loc.Lang == "ru" ? m.Groups[1].Value : m.Groups[2].Value));
                    if (pair[1].StartsWith("{nested}/", StringComparison.Ordinal))
                    {
                        var key = pair[1]["{nested}/".Length..];
                        if (File.Exists(src) && x.Nested.TryGetValue(key, out var inner)) LayNested(src, inner, plan, game, downloads, log, x.NoOverwrite);
                        else errors.Add(Loc.F("gta.err.missing", name, Path.GetFileName(pair[0])));
                        continue;
                    }
                    if (pair[1].StartsWith("{merge}/", StringComparison.Ordinal)) continue; // inputs of a paused merge
                    var dst = Expand(pair[1], plan.Main, game, downloads, plan.Nve);
                    // iniOnce: the settings file already there is the player's (his menu writes it too) - not laid over again
                    if (keep != null && File.Exists(dst)
                        && keep.Any(rel => dst.EndsWith("\\" + rel.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase)))
                    {
                        log.Keep(dst);
                        continue;
                    }
                    if (File.Exists(src)) log.Put(src, dst, x.NoOverwrite);
                    else if (Directory.Exists(src))
                        foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
                            log.Put(f, Path.Combine(dst, Path.GetRelativePath(src, f)), x.NoOverwrite);
                    else errors.Add(Loc.F("gta.err.missing", name, Path.GetFileName(pair[0].TrimEnd('/'))));
                }
                ApplySettings(x, plan, game, log, keep);
                if (x.UserArchive != null) userDirs[x.Id] = tmp; else if (looseDir == null) TryDeleteDir(tmp);
                done++;
            }
            catch (OperationCanceledException) { log.Save(); throw; }
            catch (Exception ex)
            {
                errors.Add(PlayerError.Mod(name, ex));
                // not laid down: the retired files come back (a mod whose dll is already in the game needs them gone)
                var dllIn = x.Install.Map.Where(p => p.Count > 1 && p[1].EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    .Any(p => File.Exists(Expand(p[1], plan.Main, game, downloads, plan.Nve)));
                if (!dllIn)
                    foreach (var f in retired)
                        try { log.Unretire(f); } catch (Exception e) { AppLog.Write($"gta unretire {f}: {e.Message}"); }
            }
            // after every mod: a crash or a closed launcher halfway must still leave every file we wrote on the list
            finally { log.Save(); }
        }

        // settings of a file the player installs himself:
        // applied when his step is done, the file itself is kept in the backup so "Restore" puts it back
        foreach (var step in plan.Manual.Where(m => m.Done && m.Mod.UserArchive == null && (m.Mod.IniSet.Count > 0 || m.Mod.JsonSet.Count > 0)))
        {
            try { ApplySettings(step.Mod, plan, game, log); }
            catch (Exception ex) { errors.Add(PlayerError.Mod(step.Mod.Shown, ex)); }
            finally { log.Save(); }
        }

        // simple merges: a file of the player's Dispatch V copy laid down as is ("gameconfig-std"). from that mod's
        // own archive (was: the last archive of the player's files, Script Hook V when Dispatch V was not picked); a mod
        // that failed to unpack has said so already
        foreach (var mg in plan.Merges)
        {
            var parts = mg.Copy!.Split("->", 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || MergeSource(mg, plan.Install) is not { } source || !userDirs.TryGetValue(source.Id, out var dir)) continue;
            var src = Path.Combine(dir, parts[0][(parts[0].IndexOf(' ') + 1)..].Replace('/', '\\'));
            if (File.Exists(src)) log.Put(src, Expand(parts[1], plan.Main, game, downloads, plan.Nve), false);
            else errors.Add(Loc.F("gta.err.missing", source.Shown, Path.GetFileName(src)));
        }
        foreach (var dir in userDirs.Values) TryDeleteDir(dir);
        TryDeleteDir(work);

        // BattlEye blocks script mods in story mode: start without it (args.txt is read by the game itself)
        log.AppendLine(Path.Combine(game, "args.txt"), NoBattlEye);
        log.Save();
        // the player's own archive (Script Hook V, Dispatch V) may be deleted after the install: "Verify
        // files" and "Update" took its files for leftovers of the previous version and removed them, and still said "Done"
        foreach (var step in plan.Manual.Where(m => m.Mod.UserArchive != null)) KeepLaid(step.Mod, plan, game, downloads, log);
        // only a complete install may clean up what the previous version had (a half one would lose files still to come)
        var pruned = errors.Count == 0 && manual.Count == 0 && skipped.Count == 0 ? log.Prune() : 0;
        if (pruned > 0) RemoveEmptyDirs(game);
        AppLog.Write($"gta install: {done}/{plan.Install.Count}, manual {manual.Count}, errors {errors.Count}, skipped {skipped.Count}, old files removed {pruned}");
        return new Result(done, manual, errors, skipped);
    }

    /// <summary>What an earlier install laid down from the player's own archive stays (the archive is not there now).</summary>
    private static void KeepLaid(Mod x, Plan plan, string game, string downloads, InstallLog log)
    {
        void Keep(string to) => log.KeepUnder(Expand(to, plan.Main, game, downloads, plan.Nve));
        foreach (var pair in x.MapAfterPick.Where(p => p.Count > 1 && !p[1].StartsWith("{merge}/", StringComparison.Ordinal)))
            if (!pair[1].StartsWith("{nested}/", StringComparison.Ordinal)) Keep(pair[1]);
            else if (x.Nested.TryGetValue(pair[1]["{nested}/".Length..], out var inner))
                foreach (var p in inner.Where(p => p.Count > 1)) Keep(p[1]);
        foreach (var mg in plan.Main.Merge.Where(mg => !string.IsNullOrEmpty(mg.Copy) && (mg.When == null || (mg.When == "nve") == plan.Nve)))
            if (MergeSource(mg, new[] { x }) != null && mg.Copy!.Split("->", 2, StringSplitOptions.TrimEntries) is { Length: 2 } parts) Keep(parts[1]);
    }

    private static void LayNested(string oiv, List<List<string>> map, Plan plan, string game, string downloads, InstallLog log, bool noOverwrite)
    {
        using var zip = ZipFile.OpenRead(oiv);
        foreach (var pair in map)
        {
            if (pair.Count < 2) continue;
            var e = zip.Entries.FirstOrDefault(z => string.Equals(z.FullName.Replace('\\', '/'), pair[0], StringComparison.OrdinalIgnoreCase));
            if (e == null) throw new FileNotFoundException(pair[0]);
            var tmp = Path.Combine(Path.GetTempPath(), "fl-gta-" + Guid.NewGuid().ToString("N"));
            SafeFile.Guard(tmp); e.ExtractToFile(tmp);
            try { log.Put(tmp, Expand(pair[1], plan.Main, game, downloads, plan.Nve), noOverwrite); }
            finally { try { SafeFile.Delete(tmp); } catch { } }
        }
    }

    private static async Task<bool> DownloadUrlAsync(string url, string file, long size, CancellationToken token)
    {
        // through Downloader: a break continues from the same byte; the .part is kept for the next try
        try { await Downloader.GetFileAsync(url, file, size, null, token); return true; }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { AppLog.Write($"gta download {url}: {ex.Message}"); return false; }
    }

    // ---------------------------------------------------------------- settings in mod files

    private static readonly Regex NveCond = new(@"\{nve\?([^:}]*):([^}]*)\}", RegexOptions.CultureInvariant);

    // "{ru?ru:en-GB}": the launcher's language
    private static readonly Regex LangCond = new(@"\{ru\?([^:}]*):([^}]*)\}", RegexOptions.CultureInvariant);

    /// <summary>before PLAY the menus of Fumes, STEAVN Vehicle HUD and Bare Minimum take the launcher's language,
    /// only while the file still has our value of the other language: the player's own choice stays. Returns the files changed.</summary>
    public static int MenuLanguage(string game)
    {
        var changed = 0;
        if (!IsInstalled(game)) return 0;
        foreach (var pack in new[] { "main", "high", "heavy" }.Select(LoadPack).Where(p => p != null).Cast<Pack>())
        {
            var plan = new Plan { Main = pack };
            foreach (var x in pack.Mods)
                foreach (var (rel, sections) in x.IniSet.Where(i => i.Value.Any(v => v.Value.Any(k => LangCond.IsMatch(k.Value)))))
                {
                    if (FindModFile(x, plan, game, rel) is not { } file) continue;
                    var lines = File.ReadAllLines(file).ToList();
                    var any = false;
                    foreach (var (section, keys) in sections)
                        foreach (var (key, raw) in keys)
                        {
                            if (LangCond.Match(raw) is not { Success: true } c) continue;
                            var (want, other) = Loc.Lang == "ru" ? (c.Groups[1].Value, c.Groups[2].Value) : (c.Groups[2].Value, c.Groups[1].Value);
                            if (!string.Equals(GetIni(lines, section, key), other, StringComparison.OrdinalIgnoreCase)) continue;
                            SetIni(lines, section, key, want);
                            any = true;
                        }
                    if (!any) continue;
                    SafeFile.Delete(file); // written anew: never into a hard-linked original
                    SafeFile.WriteAllLines(file, lines);
                    changed++;
                    AppLog.Write($"gta play: {rel}: the menu takes the launcher's language");
                }
        }
        return changed;
    }

    private static void ApplySettings(Mod x, Plan plan, string game, InstallLog log, HashSet<string>? keep = null)
    {
        foreach (var (rel, sections) in x.IniSet)
        {
            if (keep != null && keep.Contains(rel)) continue;         // the player's file from before: left as he set it
            var file = FindModFile(x, plan, game, rel);
            if (file == null) { AppLog.Write($"gta ini: {rel} not found"); continue; }
            var lines = File.ReadAllLines(file).ToList();
            foreach (var (section, keys) in sections)
                foreach (var (key, raw) in keys)
                    SetIni(lines, section, key, LangCond.Replace(NveCond.Replace(raw, m => plan.Nve ? m.Groups[1].Value : m.Groups[2].Value),
                                                                 m => Loc.Lang == "ru" ? m.Groups[1].Value : m.Groups[2].Value));
            log.Edit(file);
            SafeFile.Delete(file);                                        // written anew: never into a hard-linked original
            SafeFile.WriteAllLines(file, lines);
        }
        // iniIf "F11>F6": a key clash moved only while the value is still the author's one - the player's own choice stays
        // applied to a kept file too, so players who have the mod get it
        foreach (var (rel, sections) in x.IniIf)
        {
            var file = FindModFile(x, plan, game, rel);
            if (file == null) { AppLog.Write($"gta ini: {rel} not found"); continue; }
            var lines = File.ReadAllLines(file).ToList();
            var changed = false;
            foreach (var (section, keys) in sections)
                foreach (var (key, rule) in keys)
                {
                    var gt = rule.IndexOf('>');
                    if (gt < 0) continue;
                    // "120|122>79": any of the old values (ours from before, the author's) moves to the new one
                    var cur = GetIni(lines, section, key);
                    if (!rule[..gt].Split('|').Any(v => string.Equals(cur, v.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                    SetIni(lines, section, key, rule[(gt + 1)..].Trim());
                    changed = true;
                }
            if (!changed) continue;
            log.Edit(file);
            SafeFile.Delete(file);
            SafeFile.WriteAllLines(file, lines);
        }
        foreach (var (rel, values) in x.JsonSet)
        {
            var file = FindModFile(x, plan, game, rel);
            if (file == null) { AppLog.Write($"gta json: {rel} not found"); continue; }
            var root = JsonNode.Parse(File.ReadAllText(file));
            if (root == null) continue;
            foreach (var (path, value) in values)
            {
                // "Hotkeys.Teleport Key": the last dot separates the object from the key (keys may have spaces)
                var dot = path.LastIndexOf('.');
                var obj = dot < 0 ? root : root[path[..dot]];
                if (obj is JsonObject o) o[dot < 0 ? path : path[(dot + 1)..]] = JsonNode.Parse(value.GetRawText());
            }
            var text = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            log.Edit(file);
            SafeFile.Delete(file);
            SafeFile.WriteAllText(file, text);
        }
    }

    /// <summary>The installed copy of a mod's file named by its path under the game folder or by its file name in the map.</summary>
    private static string? FindModFile(Mod x, Plan plan, string game, string rel)
    {
        var direct = Path.Combine(game, rel.Replace('/', '\\'));
        if (File.Exists(direct)) return direct;
        foreach (var pair in x.Install.Map)
            if (pair.Count >= 2 && pair[1].EndsWith("/" + rel, StringComparison.OrdinalIgnoreCase))
            {
                var p = Expand(pair[1], plan.Main, game, "", plan.Nve);
                if (File.Exists(p)) return p;
            }
        return null;
    }

    /// <summary>Only the value after "=" changes; a comment after ";" stays. Section "" = keys before any [section].</summary>
    /// <summary>The value of a key (without a ";" comment), or null when the key is not there.</summary>
    internal static string? GetIni(List<string> lines, string section, string key)
    {
        var inSection = section.Length == 0;
        foreach (var line in lines)
        {
            var t = line.Trim();
            if (t.StartsWith('[') && t.EndsWith(']')) { inSection = string.Equals(t[1..^1].Trim(), section, StringComparison.OrdinalIgnoreCase); continue; }
            if (!inSection) continue;
            var eq = line.IndexOf('=');
            if (eq < 0 || !string.Equals(line[..eq].Trim(), key, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = line[(eq + 1)..];
            var semi = rest.IndexOf(';');
            return (semi >= 0 ? rest[..semi] : rest).Trim();
        }
        return null;
    }

    internal static void SetIni(List<string> lines, string section, string key, string value)
    {
        var inSection = section.Length == 0;
        var lastInSection = section.Length == 0 ? -1 : -2;
        for (var i = 0; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (t.StartsWith('[') && t.EndsWith(']'))
            {
                if (section.Length == 0) break;
                inSection = string.Equals(t[1..^1].Trim(), section, StringComparison.OrdinalIgnoreCase);
                if (inSection) lastInSection = i;
                continue;
            }
            if (!inSection) continue;
            lastInSection = i;
            var eq = lines[i].IndexOf('=');
            if (eq < 0 || !string.Equals(lines[i][..eq].Trim(), key, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = lines[i][(eq + 1)..];
            var semi = rest.IndexOf(';');
            var comment = semi >= 0 ? " " + rest[semi..].TrimStart() : "";
            lines[i] = lines[i][..(eq + 1)] + (lines[i][(eq + 1)..].StartsWith(' ') ? " " : "") + value + comment;
            return;
        }
        // not there yet: add it at the end of the section (or a new section at the end)
        if (lastInSection >= -1) lines.Insert(lastInSection + 1, $"{key}={value}");
        else { lines.Add($"[{section}]"); lines.Add($"{key}={value}"); }
    }

    // ---------------------------------------------------------------- Script Hook V from the player's own archive

    /// <summary>
    /// Script Hook V: the player downloads it from the author's site (no redistribution); the launcher only finds that
    /// archive (ScriptHookV_*.zip in the modlist's downloads or the player's Downloads) and copies its bin folder.
    /// </summary>
    public static string? FindScriptHookArchive(string downloads)
    {
        foreach (var dir in new[] { downloads, PlayerDownloads })
            try
            {
                if (!Directory.Exists(dir)) continue;
                var f = Directory.EnumerateFiles(dir, "ScriptHookV_*.zip").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (f != null) return f;
            }
            catch { }
        return null;
    }

    /// <summary>Copies the bin folder of a Script Hook V zip into the game folder (on the file journal, so Restore removes it).</summary>
    public static int InstallScriptHook(string game, string zip)
    {
        SafeFile.CreateDir(OursDir(game));
        var log = new InstallLog(game);
        var n = 0;
        using (var z = ZipFile.OpenRead(zip))
            foreach (var e in z.Entries)
            {
                var name = e.FullName.Replace('\\', '/');
                var i = name.IndexOf("bin/", StringComparison.OrdinalIgnoreCase);
                if (i < 0 || name.EndsWith('/')) continue;
                var rel = name[(i + 4)..];
                if (rel.Length == 0 || rel.Contains('/')) continue;                  // only the files right in bin
                var tmp = Path.Combine(Path.GetTempPath(), "fl-shv-" + Guid.NewGuid().ToString("N"));
                SafeFile.Guard(tmp); e.ExtractToFile(tmp);
                try { log.Put(tmp, Path.Combine(game, rel), false); n++; }
                finally { try { SafeFile.Delete(tmp); } catch { } }
            }
        log.Save();
        AppLog.Write($"gta: Script Hook V from {Path.GetFileName(zip)}, {n} files");
        return n;
    }

    // ---------------------------------------------------------------- restore

    /// <summary>"Restore clean game": removes every file we laid down and puts back what we replaced.</summary>
    public static (int Removed, int Restored, List<string> Errors) Restore(string game)
    {
        var errors = new List<string>();
        int removed = 0, restored = 0;
        var list = InstalledList(game);
        if (File.Exists(list))
            foreach (var line in File.ReadAllLines(list).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var rel = line.StartsWith("+ ") ? line[2..] : line.StartsWith("a ") || line.StartsWith("x ") ? null : line;
                if (rel == null || rel.Length == 0) continue;
                var f = Path.Combine(game, rel);
                try { if (File.Exists(f)) { SafeFile.Delete(f); removed++; } } catch (Exception ex) { errors.Add(rel + ": " + ex.Message); }
            }
        var backup = BackupDir(game);
        if (Directory.Exists(backup))
            foreach (var f in Directory.EnumerateFiles(backup, "*", SearchOption.AllDirectories))
            {
                var dst = Path.Combine(game, Path.GetRelativePath(backup, f));
                try { SafeFile.CreateDir(Path.GetDirectoryName(dst)!); if (File.Exists(dst)) SafeFile.Delete(dst); SafeFile.Copy(f, dst, overwrite: false); restored++; }
                catch (Exception ex) { errors.Add(dst + ": " + ex.Message); }
            }
        // lines we appended to the game's own text files (args.txt)
        if (File.Exists(list))
            foreach (var line in File.ReadAllLines(list).Where(l => l.StartsWith("a ")))
            {
                var parts = line[2..].Split('\t', 2);
                if (parts.Length != 2) continue;
                var f = Path.Combine(game, parts[0]);
                try
                {
                    if (!File.Exists(f)) continue;
                    var keep = File.ReadAllLines(f).Where(l => l.Trim() != parts[1]).ToList();
                    SafeFile.Delete(f);                                   // written anew: never into a hard-linked original
                    if (keep.Count > 0) SafeFile.WriteAllLines(f, keep);
                }
                catch (Exception ex) { errors.Add(parts[0] + ": " + ex.Message); }
            }
        var moved = MoveLeftovers(game, list, errors);
        if (errors.Count == 0)
        {
            RemoveEmptyDirs(game);
            TryDeleteDir(OursDir(game));
        }
        AppLog.Write($"gta restore: removed {removed}, restored {restored}, leftovers moved {moved}, errors {errors.Count}");
        return (removed, restored, errors);
    }

    /// <summary>Folders the mods create while the game runs: SML's copies in .tmp, saves and ini of scripts.</summary>
    private static readonly string[] LeftoverDirs = { ".tmp", "scripts" };
    /// <summary>Files the mods write into the game folder while the game runs (logs, ReShade's second ini).</summary>
    private static readonly string[] LeftoverFiles =
    {
        "DSOUND.log", "ScriptHookV.log", "ScriptHookVDotNet.log", "SHVDN.log", "TweaksV.log", "asiloader.log",
        "iFruitAddon2.log", "SPA II.log", "SPA II.txt", "SimpleTaxiMission.log", "ReShade2.ini",
        // 0.1.27: Simple Mods Loader's one-time cache of the RPF encryption tables (~44 MB); with the
        // mods back it builds it again in ~30 s
        "ng_encrypt_material.bin",
        // the logs
        // we saw in the test folders; any "<plugin>.log" of a plugin we installed goes too (LeftoverFilesOf)
        "CombatTweaksNG.log", "DirectStorageFix.log", "HeapAdjuster.log", "PackfileLimitAdjusterEnhanced.log", "ReShade.log",
    };

    /// <summary>The files the mods of this install wrote into the game folder: the known ones and "&lt;plugin&gt;.log" of each
    /// .asi/.dll it put in the game's own folder. A file the game had before our first install (clean.txt) is never one.</summary>
    internal static List<string> LeftoverFilesOf(string game, IEnumerable<string> journal)
    {
        var plugins = journal.Where(l => l.StartsWith("+ ", StringComparison.Ordinal)).Select(l => l[2..].Split('\t')[0])
            .Where(r => r.IndexOfAny(new[] { '/', '\\' }) < 0 && (r.EndsWith(".asi", StringComparison.OrdinalIgnoreCase) || r.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            .Select(r => Path.GetFileNameWithoutExtension(r) + ".log");
        var clean = Path.Combine(OursDir(game), "clean.txt");
        var had = File.Exists(clean)
            ? new HashSet<string>(File.ReadAllLines(clean).Select(l => l.Split('\t')[0].Trim()), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return LeftoverFiles.Concat(plugins).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !had.Contains(n)).ToList();
    }

    // ---------- commandline.txt ----------
    // Simple Mods Loader (DSOUND.dll without NVE, SimpleModsLoader.asi with it) writes "-forcewin32" into
    // <game>\commandline.txt at every start of the game: without a file it creates one, a file without the line gets it.
    // The line is the same as a player's own, so the first install notes what was there before (journal, "x" lines
    // that older launchers skip). "Restore clean game" then takes the line away only when it was not there before us,
    // and only once the loader itself is gone (with the loader in the folder the next start would write it again).
    private const string CmdFile = "commandline.txt", ForceWin32 = "-forcewin32";
    private const string CmdNone = "x " + CmdFile + ":none", CmdLines = "x " + CmdFile + ":lines", CmdHad = "x " + CmdFile + ":forcewin32";
    private static readonly string[] SmlFiles = { "SimpleModsLoader.asi", "DSOUND.dll" };

    private static bool IsForceWin32(string line) => line.Trim().Equals(ForceWin32, StringComparison.OrdinalIgnoreCase);

    /// <summary>The journal line for commandline.txt as it is before our first install.</summary>
    private static string CmdBefore(string game)
    {
        var f = Path.Combine(game, CmdFile);
        return !File.Exists(f) ? CmdNone : File.ReadAllLines(f).Any(IsForceWin32) ? CmdHad : CmdLines;
    }

    /// <summary>
    /// Takes our "-forcewin32" out of commandline.txt: a file left with nothing else goes to the leftovers folder (moved,
    /// not deleted), a file with the player's own lines is written anew without it (never into a hard-linked original).
    /// </summary>
    private static void RestoreCommandLine(string game, string[] journal, string leftovers, List<string> errors, ref int moved, Action? leftForPlayer = null)
    {
        var f = Path.Combine(game, CmdFile);
        if (!File.Exists(f)) return;
        var set = new HashSet<string>(journal, StringComparer.OrdinalIgnoreCase);
        if (!SmlFiles.Any(s => set.Contains("+ " + s))) return;                   // not our loader: not our line
        if (SmlFiles.Any(s => File.Exists(Path.Combine(game, s)))) return;        // the loader is still there: it writes it back
        if (set.Contains(CmdHad)) return;                                         // the player had the line before us
        try
        {
            var lines = File.ReadAllLines(f);
            if (!lines.Any(IsForceWin32)) return;
            var keep = lines.Where(l => !IsForceWin32(l)).ToList();
            var known = set.Contains(CmdNone) || set.Contains(CmdLines);
            // an install before 0.1.27 has no note: the line counts as ours only when the file holds nothing else
            if (!known && keep.Any(l => l.Trim().Length > 0)) { leftForPlayer?.Invoke(); return; }
            if (keep.All(l => l.Trim().Length == 0))
            {
                var dst = Path.Combine(leftovers, CmdFile);
                SafeFile.CreateDir(leftovers);
                SafeFile.Copy(f, dst);
                SafeFile.Delete(f);
                moved++;
            }
            else
            {
                SafeFile.Delete(f);
                SafeFile.WriteAllLines(f, keep);
            }
            AppLog.Write($"gta restore: {ForceWin32} taken out of {CmdFile} ({(keep.Any(l => l.Trim().Length > 0) ? "the player's lines kept" : "file moved to the leftovers")})");
        }
        catch (Exception ex) { errors.Add(CmdFile + ": " + ex.Message); }
    }

    /// <summary>
    /// "Restore clean game" also takes away what the mods created while the game ran. Nothing is deleted: it is
    /// moved to &lt;launcher data&gt;\gta-leftovers\&lt;time&gt; (the player's saves of script mods stay there). A folder that
    /// was in the game folder before our first install ("x name" in the journal) stays.
    /// </summary>
    private static int MoveLeftovers(string game, string list, List<string> errors)
    {
        var before = File.Exists(list)
            ? new HashSet<string>(File.ReadAllLines(list).Where(l => l.StartsWith("x ")).Select(l => l[2..]), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var to = Path.Combine(AppConfig.DataDir, "gta-leftovers", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        var moved = 0;
        void Move(string rel, bool dir)
        {
            var src = Path.Combine(game, rel);
            if (dir ? !Directory.Exists(src) : !File.Exists(src)) return;
            var dst = Path.Combine(to, rel);
            try
            {
                if (dir) MoveDir(src, dst);
                else { SafeFile.CreateDir(Path.GetDirectoryName(dst)!); SafeFile.Copy(src, dst); SafeFile.Delete(src); }
                moved++;
            }
            catch (Exception ex) { errors.Add(rel + ": " + ex.Message); }
        }
        foreach (var d in LeftoverDirs) if (!before.Contains(d)) Move(d, true);
        foreach (var f in LeftoverFilesOf(game, File.Exists(list) ? File.ReadAllLines(list) : Array.Empty<string>())) Move(f, false);
        RestoreCommandLine(game, File.Exists(list) ? File.ReadAllLines(list) : Array.Empty<string>(), to, errors, ref moved);
        if (moved > 0) AppLog.Write($"gta restore: {moved} leftovers moved to {to}");
        return moved;
    }

    /// <summary>Copies a folder over and removes the source (the launcher data may be on another disk than the game).</summary>
    private static void MoveDir(string src, string dst)
    {
        foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            var t = Path.Combine(dst, Path.GetRelativePath(src, f));
            SafeFile.CreateDir(Path.GetDirectoryName(t)!);
            SafeFile.Copy(f, t);
        }
        SafeFile.CreateDir(dst);
        SafeFile.DeleteDir(src, true);
    }

    private static void RemoveEmptyDirs(string game)
    {
        // only the folders mods create (never the game's own: those always hold files)
        foreach (var top in new[] { "mods", "scripts", "RampageFiles", "reshade-shaders" })
        {
            var d = Path.Combine(game, top);
            if (!Directory.Exists(d)) continue;
            foreach (var sub in Directory.EnumerateDirectories(d, "*", SearchOption.AllDirectories).OrderByDescending(s => s.Length).Append(d))
                try { if (!Directory.EnumerateFileSystemEntries(sub).Any()) SafeFile.DeleteDir(sub); } catch { }
        }
    }

    // ---------------------------------------------------------------- the file journal

    /// <summary>installed.txt: "+ rel" = a file we created or replaced (the replaced original is in backup\rel); "a rel\tline" = a line we appended.</summary>
    private sealed class InstallLog
    {
        private readonly string _game;
        private readonly List<string> _lines = new();
        private readonly HashSet<string> _known;

        public InstallLog(string game)
        {
            _game = game;
            _known = File.Exists(InstalledList(game))
                ? new HashSet<string>(File.ReadAllLines(InstalledList(game)), StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // first install into this folder: note the mod folders the player already had ("Restore" leaves them)
            if (_known.Count == 0)
            {
                foreach (var d in LeftoverDirs)
                    if (Directory.Exists(Path.Combine(game, d))) { _known.Add("x " + d); _lines.Add("x " + d); }
                var cmd = CmdBefore(game); // 0.1.27: was commandline.txt there, and with "-forcewin32"?
                _known.Add(cmd); _lines.Add(cmd);
                // the game as it was before any mod of ours ("Restore clean game" compares with it) and its version
                // (a backup of a game file is only good for the same version)
                WriteCleanList(game);
            }
            if (!File.Exists(GameVerFile(game)) && !_known.Any(l => l.StartsWith("+ "))) { SafeFile.CreateDir(OursDir(game)); SafeFile.WriteAllText(GameVerFile(game), ExeVersion(game)); }
        }

        public void Put(string src, string dst, bool noOverwrite)
        {
            var root = Path.GetFullPath(_game).TrimEnd('\\') + "\\";
            if (!dst.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("outside the game folder: " + dst);
            var rel = dst[root.Length..];
            var line = "+ " + rel;
            // a pack left in the game for NVE is ours as well: no "game's original" of it
            var ours = _known.Contains(line) || _known.Any(l => l.StartsWith("n ") && l.EndsWith("\t" + rel, StringComparison.OrdinalIgnoreCase));
            if (File.Exists(dst))
            {
                if (noOverwrite && !ours) return;                     // the player's / NVE's own file stays
                // NaturalVision's own files are never replaced: a file of ours that meets one there stops
                if (!ours && rel.StartsWith("onigiri\\", StringComparison.OrdinalIgnoreCase))
                    throw new PlayerError(Loc.F("gta.err.nvefile", rel));
                if (!ours)
                {
                    var bak = Path.Combine(BackupDir(_game), rel);
                    if (!File.Exists(bak)) { SafeFile.CreateDir(Path.GetDirectoryName(bak)!); SafeFile.Copy(dst, bak, overwrite: false); }
                }
            }
            SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
            // delete first, never write into the old file: a hard link (a test copy of the game) must not change its original
            if (File.Exists(dst)) SafeFile.Delete(dst);
            SafeFile.Copy(src, dst, overwrite: false);
            _written.Add(line);
            if (_known.Add(line)) _lines.Add(line);
        }

        private readonly HashSet<string> _written = new(StringComparer.OrdinalIgnoreCase);

        private string Line(string file)
        {
            var root = Path.GetFullPath(_game).TrimEnd('\\') + "\\";
            var full = Path.GetFullPath(file);
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("outside the game folder: " + file);
            return "+ " + full[root.Length..];
        }

        /// <summary>On our journal (laid down by this or an earlier install)?</summary>
        public bool IsOurs(string file) => _known.Contains(Line(file));

        private string RetiredCopy(string file) => Path.Combine(OursDir(_game), "retired", Line(file)[2..]);

        /// <summary>A file of ours leaves the game: kept in _FunkyPlay\retired, its line leaves the journal.</summary>
        public void Retire(string file)
        {
            var line = Line(file);
            if (!_known.Contains(line)) throw new InvalidOperationException("not ours: " + file);
            var to = RetiredCopy(file);
            SafeFile.CreateDir(Path.GetDirectoryName(to)!);
            SafeFile.Move(file, to, true);
            Save();
            SafeFile.WriteAllLines(InstalledList(_game), File.ReadAllLines(InstalledList(_game)).Where(l => !l.Equals(line, StringComparison.OrdinalIgnoreCase)));
            _known.Remove(line);
            AppLog.Write("gta retired " + line[2..]);
        }

        /// <summary>The mod that needed it gone was not installed: back where it was.</summary>
        public void Unretire(string file)
        {
            var line = Line(file);
            SafeFile.CreateDir(Path.GetDirectoryName(file)!);
            SafeFile.Move(RetiredCopy(file), file);
            _written.Add(line);
            if (_known.Add(line)) _lines.Add(line);
        }

        /// <summary>A file of ours that stays as the player has it (iniOnce): this version still has it, so Prune must not remove it.</summary>
        public void Keep(string file)
        {
            var root = Path.GetFullPath(_game).TrimEnd('\\') + "\\";
            var full = Path.GetFullPath(file);
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;
            var line = "+ " + full[root.Length..];
            if (_known.Contains(line)) _written.Add(line);            // not on our list = the player's own file, Prune never sees it
        }

        /// <summary>The same for a file or a whole folder of ours.</summary>
        public void KeepUnder(string path)
        {
            var line = Line(path).TrimEnd('\\');
            foreach (var l in _known.Where(l => l.Equals(line, StringComparison.OrdinalIgnoreCase) || l.StartsWith(line + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
                _written.Add(l);
        }

        /// <summary>Before we change a file in place: one that is not ours (the player's / NVE's) goes to the backup first.</summary>
        public void Edit(string file)
        {
            var root = Path.GetFullPath(_game).TrimEnd('\\') + "\\";
            var full = Path.GetFullPath(file);
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("outside the game folder: " + file);
            var rel = full[root.Length..];
            var line = "+ " + rel;
            if (!_known.Contains(line) && File.Exists(full))
            {
                var bak = Path.Combine(BackupDir(_game), rel);
                if (!File.Exists(bak)) { SafeFile.CreateDir(Path.GetDirectoryName(bak)!); SafeFile.Copy(full, bak, overwrite: false); }
            }
            _written.Add(line);
            if (_known.Add(line)) _lines.Add(line);
        }

        /// <summary>
        /// After a complete install: files of ours from an earlier install that this version no longer has (another
        /// version picked, NVE added or removed — SML is DSOUND.dll without NVE and SimpleModsLoader.asi with it, GTA
        /// chat 25.11) are removed, and a game file they had replaced comes back from the backup.
        /// </summary>
        public int Prune()
        {
            Save();
            var list = InstalledList(_game);
            if (!File.Exists(list)) return 0;
            var keep = new List<string>();
            var removed = 0;
            foreach (var line in File.ReadAllLines(list).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!line.StartsWith("+ ") || _written.Contains(line)) { keep.Add(line); continue; }
                var rel = line[2..];
                var f = Path.Combine(_game, rel);
                var bak = Path.Combine(BackupDir(_game), rel);
                try
                {
                    if (File.Exists(bak)) { if (File.Exists(f)) SafeFile.Delete(f); SafeFile.Move(bak, f); }
                    else if (File.Exists(f)) SafeFile.Delete(f);
                    removed++;
                }
                catch (Exception ex) { AppLog.Write($"gta prune {rel}: {ex.Message}"); keep.Add(line); }
            }
            SafeFile.WriteAllLines(list, keep);
            _known.Clear();
            foreach (var l in keep) _known.Add(l);
            return removed;
        }

        public void AppendLine(string file, string text)
        {
            var root = Path.GetFullPath(_game).TrimEnd('\\') + "\\";
            var rel = Path.GetFullPath(file)[root.Length..];
            // already there as a word of any line ("-nobattleye -noBE" from Script Hook V's own args.txt counts)
            if (File.Exists(file) && File.ReadAllLines(file).Any(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Contains(text, StringComparer.OrdinalIgnoreCase))) return;
            var old = File.Exists(file) ? File.ReadAllText(file) : "";
            // written anew, never appended: a hard-linked args.txt must not change its original
            if (File.Exists(file)) SafeFile.Delete(file);
            SafeFile.WriteAllText(file, old + (old.Length > 0 && !old.EndsWith('\n') ? Environment.NewLine : "") + text + Environment.NewLine);
            var line = $"a {rel}\t{text}";
            if (_known.Add(line)) _lines.Add(line);
        }

        public void Save()
        {
            SafeFile.CreateDir(OursDir(_game));
            if (_lines.Count > 0) SafeFile.AppendAllLines(InstalledList(_game), _lines);
            _lines.Clear();
            // size and time of every file we wrote: later a different file there means the game's update replaced it
            var stamps = _written.Where(l => l.StartsWith("+ ") && _stamped.Add(l)).Select(l => Stamp(_game, l[2..])).Where(s => s != null).ToList();
            if (stamps.Count > 0) SafeFile.AppendAllLines(StampsFile(_game), stamps!);
        }

        private readonly HashSet<string> _stamped = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A path inside the unpacked archive. Archive names may carry accents the list lost ("Mapa Satélite" vs
    /// "Mapa Satelite"): when the exact path is missing, each folder is matched ignoring case and accents.
    /// </summary>
    private static string Resolve(string root, string rel)
    {
        var exact = Path.Combine(root, rel.Replace('/', '\\'));
        if (File.Exists(exact) || Directory.Exists(exact)) return exact;
        var cur = root;
        foreach (var part in rel.Split('/', '\\', StringSplitOptions.RemoveEmptyEntries))
        {
            var direct = Path.Combine(cur, part);
            if (File.Exists(direct) || Directory.Exists(direct)) { cur = direct; continue; }
            if (!Directory.Exists(cur)) return exact;
            var key = Plain(part);
            var hit = Directory.EnumerateFileSystemEntries(cur).FirstOrDefault(e => Plain(Path.GetFileName(e)) == key);
            if (hit == null) return exact;
            cur = hit;
        }
        return cur;
    }

    private static string Plain(string s) =>
        string.Concat(s.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark))
            .ToLowerInvariant();

    private static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    private static void TryDeleteDir(string d) { try { if (Directory.Exists(d)) SafeFile.DeleteDir(d, true); } catch { } }
}
