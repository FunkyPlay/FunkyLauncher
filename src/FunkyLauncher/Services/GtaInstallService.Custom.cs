// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// "Build it yourself" for GTA V. All three packs are the list; the required
/// mods are locked on, a mod that needs NaturalVision Enhanced is locked off without it, "Swap we Ride .ini" follows
/// "Swap we Ride", the mods installed by hand are marked. The player's choices: Settings.ModChoices["gta5-custom"].
/// </summary>
public static partial class GtaInstallService
{
    public const string CustomKey = "gta5-custom";
    public const string NveName = "NaturalVision Enhanced";

    public sealed class CustomRule
    {
        [JsonPropertyName("dependsOn")] public List<string> DependsOn { get; set; } = new();
        [JsonPropertyName("autoWith")] public List<string> AutoWith { get; set; } = new();
    }

    public sealed class CustomData
    {
        [JsonPropertyName("core")] public List<string> Core { get; set; } = new();
        [JsonPropertyName("mods")] public Dictionary<string, CustomRule> Mods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        [JsonPropertyName("conflictsWith")] public Dictionary<string, List<string>> ConflictsWith { get; set; } = new();
        [JsonPropertyName("offInBuildYourself")] public List<string> Off { get; set; } = new();
        [JsonPropertyName("manualOnly")] public List<string> ManualOnly { get; set; } = new();
        /// <summary>No written yes of the author yet (Drive V, Deformation): not in the list, the count, the authors.</summary>
        [JsonPropertyName("hiddenUntilPermission")] public List<string> Hidden { get; set; } = new();
    }

    // ---------------------------------------------------------------- the mods' descriptions

    public sealed class AboutLoad
    {
        [JsonPropertyName("cpu")] public string Cpu { get; set; } = "";
        [JsonPropertyName("gpu")] public string Gpu { get; set; } = "";
        [JsonPropertyName("ram")] public string Ram { get; set; } = "";
    }

    public sealed class AboutKey
    {
        [JsonPropertyName("key")] public string Key { get; set; } = "";
        [JsonPropertyName("was")] public string Was { get; set; } = "";
        [JsonPropertyName("ru")] public string Ru { get; set; } = "";
        [JsonPropertyName("en")] public string En { get; set; } = "";
        /// <summary>Where to change it back: file, section, line, the author's key.</summary>
        [JsonPropertyName("where")] public AboutText? Where { get; set; }
    }

    public sealed class AboutText
    {
        [JsonPropertyName("ru")] public string Ru { get; set; } = "";
        [JsonPropertyName("en")] public string En { get; set; } = "";
        public override string ToString() => Loc.Lang == "en" ? En : Ru;
    }

    public sealed class AboutEntry
    {
        [JsonPropertyName("ru")] public string Ru { get; set; } = "";
        [JsonPropertyName("en")] public string En { get; set; } = "";
        [JsonPropertyName("author")] public string Author { get; set; } = "";
        [JsonPropertyName("page")] public string Page { get; set; } = "";
        [JsonPropertyName("load")] public AboutLoad? Load { get; set; }
        [JsonPropertyName("ourKeys")] public List<AboutKey> OurKeys { get; set; } = new();
        [JsonPropertyName("hidden")] public bool Hidden { get; set; }
        /// <summary>A setting we changed that is no key (Bare Minimum's needs, a menu's language),.</summary>
        [JsonPropertyName("ourNote")] public AboutText? OurNote { get; set; }
        public string Text => Loc.Lang == "en" ? En : Ru;
    }

    private sealed class AboutFile
    {
        [JsonPropertyName("mods")] public Dictionary<string, AboutEntry> Mods { get; set; } = new();
    }

    internal static Dictionary<string, AboutEntry> ParseAbout(string json) =>
        new(JsonSerializer.Deserialize<AboutFile>(json, Json)?.Mods ?? new(), StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, AboutEntry>? _about;

    /// <summary>gta5-about.json: the online copy when there is one, else the one inside the launcher. Empty when neither reads.</summary>
    public static Dictionary<string, AboutEntry> LoadAbout()
    {
        if (_about != null) return _about;
        try
        {
            var cached = Path.Combine(OnlineData.AddonsCache, "gta5-about.json");
            string? json = File.Exists(cached) ? File.ReadAllText(cached) : null;
            if (json == null)
            {
                var r = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/gta5-about.json"));
                if (r == null) return new(StringComparer.OrdinalIgnoreCase);
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            return _about = ParseAbout(json);
        }
        catch (Exception ex) { AppLog.Write($"gta about: {ex.Message}"); return new(StringComparer.OrdinalIgnoreCase); }
    }

    public static AboutEntry? AboutOf(IReadOnlyDictionary<string, AboutEntry> about, Mod x) =>
        about.TryGetValue(x.Id, out var a) ? a : about.FirstOrDefault(p => Named(x, p.Key)).Value;

    /// <summary>"low" / "medium" / "high" as 0 / 1 / 2; nothing known is -1 (the cell stays empty).</summary>
    public static int LoadLevel(string v) => v switch { "low" => 0, "medium" => 1, "high" => 2, _ => -1 };

    internal static CustomData? ParseCustom(string json)
    {
        var d = JsonSerializer.Deserialize<CustomData>(json, Json);
        if (d != null) d.Mods = new(d.Mods, StringComparer.OrdinalIgnoreCase);
        return d;
    }

    public static CustomData? LoadCustom()
    {
        try
        {
            var cached = Path.Combine(OnlineData.AddonsCache, PackFile("custom"));
            string? json = File.Exists(cached) ? File.ReadAllText(cached) : null;
            if (json == null)
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{PackFile("custom")}"));
                if (r == null) return null;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            return ParseCustom(json);
        }
        catch (Exception ex) { AppLog.Write($"gta custom: {ex.Message}"); return null; }
    }

    /// <summary>A name of the custom list matches a mod by its id, shown name or folder.</summary>
    public static bool Named(Mod x, string name) =>
        string.Equals(x.Id, name, StringComparison.OrdinalIgnoreCase) || string.Equals(x.DisplayName, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(x.ModFolder, name, StringComparison.OrdinalIgnoreCase);

    private static bool In(IEnumerable<string> names, Mod x) => names.Any(n => Named(x, n));

    public enum CustomState { On, Off, Core, NeedsNve, Auto }

    /// <summary>One row of the mod list: the mod, its state, its own choice and whether it is installed by hand.</summary>
    public sealed record CustomRow(Mod Mod, CustomState State, bool Manual, List<string> Needs, bool Hidden = false);

    /// <summary>
    /// Not a row of its own for the player: waiting for the author's yes, the variant of a mod this game does
    /// not use (with or without NVE: Simple Mods Loader, E.R.O), or a part of another mod.
    /// </summary>
    private static bool HiddenRow(CustomData d, IReadOnlyDictionary<string, AboutEntry> about, Mod x, bool nve, IReadOnlyList<Mod> mods) =>
        x.OnHold || In(d.Hidden, x) || (IsVariant(x, mods) ? (x.When == "nve" ? !nve : nve) : OtherGame(d, x, nve) || AboutOf(about, x)?.Hidden == true);

    /// <summary>0.2.1: a mod of the other kind of game is no row. Without NVE the build has our own mods ("std"), with NVE the
    /// authors' ones stay ("nve"); a mod that itself needs NVE (Benny's, GTA SPA II) still shows with its lock.</summary>
    private static bool OtherGame(CustomData d, Mod x, bool nve) =>
        x.When == "std" ? nve : x.When == "nve" && !nve
            && d.Mods.FirstOrDefault(r => Named(x, r.Key)).Value?.DependsOn.Any(n => string.Equals(n, NveName, StringComparison.OrdinalIgnoreCase)) != true;

    /// <summary>One of two variants of the same mod (Simple Mods Loader, E.R.O): the other one has the opposite "when".
    /// A mod for NVE only (Benny's, GTA SPA II) is no variant: without NVE it shows with a lock "needs NVE".</summary>
    private static bool IsVariant(Mod x, IReadOnlyList<Mod> mods)
    {
        if (x.When is not ("nve" or "std")) return false;
        static string Base(Mod m) => m.Id.Split(" (")[0].Trim();
        return mods.Any(o => o.Id != x.Id && o.When is "nve" or "std" && o.When != x.When && Base(o).Equals(Base(x), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Every mod of the three packs once, with its state for this game: required (locked on), needs NVE (locked off
    /// without it), on / off by the player's choice or the list's default, auto (follows another mod).
    /// </summary>
    public static List<CustomRow> CustomRows(CustomData d, IReadOnlyDictionary<string, bool> choices, bool nve, IEnumerable<Pack> packs,
        IReadOnlyDictionary<string, AboutEntry>? about = null)
    {
        about ??= LoadAbout();
        var mods = new List<Mod>();
        foreach (var x in packs.SelectMany(p => p.Mods))
            if (!mods.Any(m => m.Id == x.Id)) mods.Add(x);
        // "Build it yourself" opens with the required mods only, in every game
        bool Chosen(Mod x) => choices.TryGetValue(x.Id, out var on) && on;
        var state = new Dictionary<string, CustomState>();
        CustomState Of(Mod x, int depth = 0)
        {
            if (state.TryGetValue(x.Id, out var s)) return s;
            if (In(d.Core, x)) return state[x.Id] = CustomState.Core;
            if (Named(x, NveName)) return state[x.Id] = nve ? CustomState.Core : Chosen(x) ? CustomState.On : CustomState.Off;
            var rule = d.Mods.FirstOrDefault(r => Named(x, r.Key)).Value;
            // a part of another mod (no row of its own) follows it; a mod with a row keeps its own switch
            if (rule?.AutoWith.Count > 0 && HiddenRow(d, about, x, nve, mods) && !x.OnHold && !In(d.Hidden, x))
                return state[x.Id] = CustomState.Auto;
            if (rule?.DependsOn.Any(n => string.Equals(n, NveName, StringComparison.OrdinalIgnoreCase)) == true && !nve) return state[x.Id] = CustomState.NeedsNve;
            return state[x.Id] = Chosen(x) ? CustomState.On : CustomState.Off;
        }
        return mods.Select(x =>
        {
            var rule = d.Mods.FirstOrDefault(r => Named(x, r.Key)).Value;
            return new CustomRow(x, Of(x), In(d.ManualOnly, x) || x.IsManual, rule?.DependsOn.ToList() ?? new(), HiddenRow(d, about, x, nve, mods));
        }).ToList();
    }

    /// <summary>Is the mod in the custom build (an auto one goes with its lead, a dependent one only with what it needs)?</summary>
    public static Func<Mod, bool> CustomFilter(CustomData d, IReadOnlyDictionary<string, bool> choices, bool nve, IEnumerable<Pack> packs,
        IReadOnlyDictionary<string, AboutEntry>? about = null)
    {
        var rows = CustomRows(d, choices, nve, packs, about);
        // waiting for the author's yes: never installed, whatever was chosen before
        bool On(CustomRow r) => r.State is CustomState.On or CustomState.Core && !r.Mod.OnHold && !In(d.Hidden, r.Mod);
        var on = new HashSet<string>(rows.Where(On).Select(r => r.Mod.Id), StringComparer.OrdinalIgnoreCase);
        // what depends on a mod that is off goes off too (Benny's without SPA II)
        for (var pass = 0; pass < 5; pass++)
            foreach (var r in rows.Where(r => on.Contains(r.Mod.Id) && r.State != CustomState.Core))
                if (r.Needs.Any(n => !string.Equals(n, NveName, StringComparison.OrdinalIgnoreCase) && rows.FirstOrDefault(o => Named(o.Mod, n)) is { } dep && !on.Contains(dep.Mod.Id)))
                    on.Remove(r.Mod.Id);
        // two mods that write the same files: the second one stays out (Dispatch V and Drive V)
        foreach (var (a, list) in d.ConflictsWith)
            if (rows.FirstOrDefault(o => Named(o.Mod, a)) is { } ra && on.Contains(ra.Mod.Id))
                foreach (var b in list)
                    if (rows.FirstOrDefault(o => Named(o.Mod, b)) is { } rb && rb.State != CustomState.Core && string.Compare(ra.Mod.Id, rb.Mod.Id, StringComparison.Ordinal) < 0)
                        on.Remove(rb.Mod.Id);
        foreach (var r in rows.Where(r => r.State == CustomState.Auto))
        {
            var rule = d.Mods.FirstOrDefault(m => Named(r.Mod, m.Key)).Value;
            if (rule != null && rows.Any(o => In(rule.AutoWith, o.Mod) && on.Contains(o.Mod.Id))) on.Add(r.Mod.Id);
        }
        return x => on.Contains(x.Id);
    }

    /// <summary>what a build installs now, as one line.
    /// Kept per build when it is installed; "Update" shows only when the data has moved on since (a new pack version; for
    /// "Build it yourself" also its list of mods changed and not installed yet). Unknown (installed before) = no update.</summary>
    public static string VersionKey(string id) => "gta5-build:" + id;

    public static string? BuildVersion(Settings s, string id)
    {
        if (id == BuildFunky) return LoadPack("main")?.ListVersion;
        if (id != BuildCustom) return null;
        var packs = string.Join("|", new[] { "main", "high", "heavy" }.Select(k => LoadPack(k)?.ListVersion ?? ""));
        var chosen = string.Join(",", CustomChoices(s).OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase).Select(c => c.Key + "=" + (c.Value ? 1 : 0)));
        return packs + "|" + chosen;
    }

    public static bool HasUpdate(Settings s, string id) =>
        s.InstalledVersions.TryGetValue(VersionKey(id), out var was) && was.Length > 0 && BuildVersion(s, id) is { } now && now != was;

    public static void MarkInstalled(Settings s, string id)
    {
        if (BuildVersion(s, id) is { } v) s.InstalledVersions[VersionKey(id)] = v;
    }

    public const string OldScheme = "gta5v2";
    private static string CurrentListsFile(string game) => Path.Combine(OursDir(game), "current-lists.txt");
    public static bool CurrentByOldLists(string game) =>
        File.Exists(CurrentListsFile(game)) && File.ReadAllText(CurrentListsFile(game)).Trim() == OldScheme;

    /// <summary>(variant "в"; we: «установленная сборка остаётся «Текущей» со своими списками и без
    /// «Обновить» на новый состав, новая ставится рядом как «Сборка Funky» (GTA через переключение сборок)»). Funky's build
    /// installed before our own mods came (catalog "ownModsFrom", the version of the main list) becomes "Current": nothing in
    /// the game is touched, only its name in our notes. With NVE the set of mods is the old one, so there it is an ordinary
    /// update. Not done when the player already has a "Current" (one slot), or in the middle of a switch. True when renamed.</summary>
    public static bool KeepOldAsCurrent(Settings s, Modlist m, string game)
    {
        try
        {
            if (m.OwnModsFrom.Length == 0 || HasNve(game) || PendingSwitch(game) != null) return false;
            if (!s.InstalledVersions.TryGetValue(VersionKey(BuildFunky), out var was) || was.Length == 0 || !SeparateBuild.Older(was, m.OwnModsFrom)) return false;
            if (Directory.Exists(BuildDir(game, BuildCurrent))) return false;
            var active = ActiveBuild(game);
            if (active == BuildFunky && IsInstalled(game)) SetActive(game, BuildCurrent, ActiveLevel(game) ?? 0);
            else if (active != BuildCurrent && IsShelved(game, BuildFunky) && !IsIncomplete(game, BuildFunky)) SafeFile.MoveDir(BuildDir(game, BuildFunky), BuildDir(game, BuildCurrent));
            else return false;
            SafeFile.WriteAllText(CurrentListsFile(game), OldScheme);
            s.InstalledVersions.Remove(VersionKey(BuildFunky));
            s.Save();
            AppLog.Write($"gta: Funky's build of list {was} stays as \"Current\" (our own mods come from {m.OwnModsFrom})");
            return true;
        }
        catch (Exception ex) { AppLog.Write("gta: the old build not kept as Current: " + ex.Message); return false; }
    }

    /// <summary>Funky's build in the game is from before our own mods and could not be kept as "Current" (the
    /// player already has one): "Update" changes its set of mods, so the window asks first.</summary>
    public static bool CrossesOwnMods(Settings s, Modlist m, string game, string id) =>
        id == BuildFunky && m.OwnModsFrom.Length > 0 && !HasNve(game)
        && s.InstalledVersions.TryGetValue(VersionKey(BuildFunky), out var was) && was.Length > 0 && SeparateBuild.Older(was, m.OwnModsFrom);

    public static Dictionary<string, bool> CustomChoices(Settings s) =>
        s.ModChoices.TryGetValue(CustomKey, out var c) ? c : s.ModChoices[CustomKey] = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The plan of a build: Funky's (the main pack on the game's own graphics), the current one at its version, or the player's own.</summary>
    public static Plan? PlanFor(Settings s, string game, string downloads, string id, int currentLevel)
    {
        var plan = PlanOf(s, game, downloads, id, currentLevel);
        // (chat GTA 5): a whole build that waits on the disk brings back what the player once put in himself (Script Hook V):
        // it is checked in the build's own files, so he is not sent to download it again
        // what lies in the game only because of the build there now goes aside with it: it is not "done" for another build
        if (plan != null) MarkLeaving(plan, game, downloads, id);
        if (plan != null && id != ActiveBuild(game) && IsShelved(game, id))
            for (var i = 0; i < plan.Manual.Count; i++)
                if (!plan.Manual[i].Done && InShelved(game, id, plan.Manual[i].Mod, plan)) plan.Manual[i] = plan.Manual[i] with { Done = true, Leaves = false };
        return plan;
    }

    private static Plan? PlanOf(Settings s, string game, string downloads, string id, int currentLevel)
    {
        if (id == BuildFunky)
        {
            // Funky's modlist: by hand only Script Hook V and Dispatch V; the other hand-installed mods are for "Build it yourself"
            var plan = MakePlan(game, downloads, 0);
            // a mod installed by hand is shown only when the build has it
            plan?.Manual.RemoveAll(m => !m.Required && m.Mod.Default == false);
            return plan;
        }
        if (id != BuildCustom)
        {
            // "Current" that was Funky's build before our own mods is shown by the lists it was installed from
            if (!CurrentByOldLists(game)) return MakePlan(game, downloads, currentLevel);
            try { _scheme = OldScheme; return MakePlan(game, downloads, currentLevel); }
            finally { _scheme = null; }
        }
        if (LoadCustom() is not { } d) return null;
        var packs = new[] { "main", "high", "heavy" }.Select(LoadPack).Where(p => p != null).Cast<Pack>().ToList();
        return MakePlan(game, downloads, 2, CustomFilter(d, CustomChoices(s), HasNve(game), packs));
    }
}
