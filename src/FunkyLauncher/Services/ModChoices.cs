// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.22: the player switches single mods of the base on or off in the launcher, without MO2.
/// Only the base pack's mods are listed (the add-on packs have their own switches). The choice is kept in the
/// settings and applied every time the profile is written, so an update keeps it.
/// </summary>
public static class ModChoices
{
    public sealed record Item(string Folder, string Name, bool DefaultOn, bool On, bool Core, bool HasPlugin)
    {
        /// <summary>(one modlist per game): the pack the mod comes from: "main", "high" or "heavy".</summary>
        public string Kind { get; init; } = "main";
        /// <summary>the size of its archives (what switching it on downloads), 0 if unknown.</summary>
        public long Bytes { get; init; }
        /// <summary>the mod's folder is on disk (the "Delete" button, "not downloaded").</summary>
        public bool OnDisk { get; init; }
        /// <summary>PC load 0 low, 1 medium, 2 high (processor, graphics card, memory). A first guess, see <see cref="Load"/>.</summary>
        public (int Cpu, int Gpu, int Ram) Load { get; init; }
        /// <summary>Our one-line description (RU or EN by the launcher language), empty if none yet.</summary>
        public string About { get; init; } = "";
        /// <summary>The mod's page on Nexus, empty if unknown.</summary>
        public string Url { get; init; } = "";
        /// <summary>0.1.24: the mod's author on Nexus, empty if unknown.</summary>
        public string Author { get; init; } = "";
        public bool AdultOnNexus { get; init; }
        /// <summary>the paid expansion(s) this mod needs and the player has not got (or not agreed to yet): shown off, locked.</summary>
        public string DlcNeeded { get; init; } = "";
        /// <summary>our mod that stays off because the player has this mod of his own on (Audioware, RadioExt)</summary>
        public string OffBy { get; init; } = "";
        public bool Locked => Core || DlcNeeded.Length > 0 || OffBy.Length > 0;
    }

    /// <summary>Frameworks the other mods stand on, when the order file has no "core" list (game chats can override).</summary>
    private static readonly Regex KnownCore = new(
        @"^(Cyber Engine Tweaks|RED4ext|redscript |ArchiveXL|TweakXL|Codeware|Input Loader|Mod Settings|Native Settings UI \d|Redscript Config Framework|" +
        @"F4SE Scripts|Address Library|Mod Configuration Menu$|Starfield Script Extender|Plugins\.txt Enabler|Starfield Engine Fixes)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // one rule for every place a mod name is shown — a Nexus file name's tail " <mod id, 3–7 digits> <version> <year 20xx>"
    // at the very end; all three parts must be there (else the name stays as it is: "Cyberpunk 2077", "Fallout 4", "… RU 16336 0.4.7").
    // The version starts with a digit ("2", "2.0.1", "1.3.1aio", "0.4.7-hotfix", "3.0.0-Beta-3"). Only the shown text: the data keep the full name.
    // the same tail with the day the mod was added instead of the year ("Dance Off 10615 1.1.0",
    // "Adaptive Sliders 5075"): about 70 names in Neon showed it
    private static readonly Regex NexusTail = new(@"(\s+[0-9]{3,7}\s+[vV]?[0-9][0-9A-Za-z.\-_]*\s+20[0-9]{2}|\s+[0-9]{3,7}(\s+[vV]?[0-9][0-9A-Za-z.\-_]*)?\s+\([0-9]{1,2}\.[0-9]{1,2}\))$", RegexOptions.CultureInvariant);

    /// <summary>"Alex Romanced 30777 2.0.1 2026" → "Alex Romanced" (Mods tab, Mods window, "How to play", Mod authors, add-on packs).
    /// A file name with underscores and no spaces reads with spaces.</summary>
    public static string CleanName(string name) => CleanName(name, 0);

    // our own marks at the end of a folder name: "", "", "", "", "", "",
    // "upd 0.21.0" or "upd 1.47 Blue", and the "Stab - " group mark in front: "Codeware 1.22.1" reads "Codeware 1.22.1"
    private static readonly Regex OurMark = new(@"\s*\((?:[0-9][0-9.]*\s+|FunkyPlay\s+|test\s+|beta251\s+|upd\s+|male\s+)?[0-9]{1,2}\.[0-9]{1,2}[a-z]?\)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex UpdMark = new(@"\s+upd\s+[vV]?[0-9][0-9A-Za-z.\-_]*(\s+[A-Za-z]+)?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>The same with the mod's own Nexus id: "Stab - False Encumbrance Fix 31915" reads "False Encumbrance Fix". Only that
    /// id goes, so "Lada 2105" keeps its number.</summary>
    public static string CleanName(string name, long nexusId)
    {
        var c = NexusTail.Replace(name, "").Trim();
        c = UpdMark.Replace(OurMark.Replace(c, "").Trim(), "").Trim();
        c = NexusTail.Replace(c, "").Trim();
        if (nexusId > 0) c = Regex.Replace(c, $@"\s+{nexusId}(\s+[vV]?[0-9][0-9A-Za-z.\-_]*)?(\s+20[0-9]{{2}})?$", "").Trim();
        if (c.StartsWith("Stab - ", StringComparison.Ordinal)) c = c[7..].Trim();
        if (c.Length == 0) c = name;
        if (c.Contains('_') && !c.Contains(' ')) c = string.Join(' ', c.Split('_', StringSplitOptions.RemoveEmptyEntries));
        return c;
    }

    public static bool IsCore(ModOrder order, string folder) =>
        (order.Core.Count > 0 ? order.Core.Contains(folder, StringComparer.OrdinalIgnoreCase) : KnownCore.IsMatch(folder))
        || Addons.Required(order.ModlistId).Contains(folder);

    public static IReadOnlyDictionary<string, bool> Of(Settings s, Modlist m) =>
        s.ModChoices.TryGetValue(m.Id, out var c) ? c : new Dictionary<string, bool>();

    // ---- 16.12: "Funky's modlist" or "Make it yours" instead of Standard / High / Ultra.
    // Every mod of the base and of the High and Ultra packs is in one list. Funky's modlist = the base plus the High pack
    // (the Ultra pack is off), in Fallout 4 the Ultra pack too (HeavyInFunky): the set Funky checked in the game.
    // The approved list is tests/FunkyLauncher.Tests/Approved/fallout4.txt, test 197 compares the default set with it.

    /// <summary>The packs whose mods are listed one by one (the base is "main").</summary>
    public static readonly string[] PackKinds = { "high", "heavy" };
    /// <summary>Starfield "Funky": the 18+ pack is in the modlist itself, its mods in the list with an 18+ mark.</summary>
    public static bool AdultInBuild(Modlist m) => Addons.Order(m.Id)?.AdultInBuild == true || Addons.Base(m.Id)?.Mods.Any(x => x.Adult18) == true;

    /// <summary>The wanted 18+ mods of a modlist with 18+ inside (the base's "adult18" mods and the 18+ pack's): the age window asks
    /// before the install while there is at least one.</summary>
    public static int WantedAdult(Settings s, Modlist m)
    {
        if (!AdultInBuild(m)) return 0;
        var want = Filter(s, m);
        var mods = (Addons.Base(m.Id)?.Mods.Where(x => x.Adult18) ?? Enumerable.Empty<AddonMod>()).Concat(Addons.Adult(m.Id)?.Mods ?? new());
        return mods.Count(want);
    }
    /// <summary>The listed packs of this modlist: High, Ultra and, where the 18+ pack is in the modlist, 18+.</summary>
    public static IEnumerable<string> Kinds(Modlist m) => AdultInBuild(m) ? PackKinds.Append("adult") : PackKinds;
    /// <summary>The pack's mods are in Funky's modlist.</summary>
    public static bool InFunky(Modlist m, string kind) => FunkyKinds.Contains(kind) || (kind == "adult" && AdultInBuild(m))
        || (kind == "heavy" && HeavyInFunky.Contains(m.Id));
    /// <summary>modlists whose approved list has the heavy textures too.
    /// The player can still switch them off in "Make it yours".</summary>
    private static readonly HashSet<string> HeavyInFunky = new(StringComparer.OrdinalIgnoreCase) { "fallout4" };
    /// <summary>The packs that are in Funky's modlist besides the base (High yes, Ultra only where approved: <see cref="HeavyInFunky"/>).</summary>
    public static readonly HashSet<string> FunkyKinds = new(StringComparer.OrdinalIgnoreCase) { "main", "high" };

    /// <summary>The modlist has High / Ultra packs: the page shows "Funky's modlist / Make it yours" (GTA V has its own window).</summary>
    public static bool HasChoice(Modlist m) => m.Installer != "gta" && (PackKinds.Any(k => Addons.OfKind(m.Id, k) is { Mods.Count: > 0 })
        // no High / Ultra packs, the mods outside Funky's modlist are listed off in the order file
        || (Mo2Profile.IsNexusList(m) && Addons.Order(m.Id)?.ModlistOff.Count > 0));

    /// <summary>"Make it yours": the player changed something against Funky's modlist.</summary>
    public static bool Custom(Settings s, Modlist m) { Convert(s, m); return Of(s, m).Count > 0; }

    /// <summary>
    /// Once per modlist: a player of 0.1.30 or older who installed or picked Standard / High / Ultra keeps exactly what he has:
    /// a pack that differs from Funky's modlist becomes the player's own choices for its mods. Nothing on disk changes.
    /// </summary>
    public static void Convert(Settings s, Modlist m)
    {
        if (s.LevelsConverted.Contains(m.Id) || !HasChoice(m)) return;
        s.LevelsConverted.Add(m.Id);
        if (s.IsInstalled(m) || s.GraphicsChosen.Contains(m.Id))
        {
            var map = s.ModChoices.TryGetValue(m.Id, out var c) ? c : new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var kind in Kinds(m))
            {
                if (Addons.OfKind(m.Id, kind) is not { } pack) continue;
                var on = AddonService.Prefs(s, pack).On;
                if (on == InFunky(m, kind)) continue;
                foreach (var x in pack.Mods) if (x.ModFolder.Length > 0) map[x.ModFolder] = on;
            }
            // 18+ moved into the base ("adult18"); who had the 18+ add-on off keeps those mods off
            if (Addons.Adult(m.Id) == null && Addons.Base(m.Id) is { } bs && bs.Mods.Any(x => x.Adult18)
                && !(s.Addons.TryGetValue(m.Id + "-adult", out var ap) && ap.On))
                foreach (var x in bs.Mods.Where(x => x.Adult18 && x.ModFolder.Length > 0)) map[x.ModFolder] = false;
            if (map.Count > 0) { s.ModChoices[m.Id] = map; s.ChoicesFromLevel.Add(m.Id); }
            AppLog.Write($"levels to choices {m.Id}: {map.Count} mods differ from Funky's modlist");
        }
        SyncPacks(s, m);
        s.Save();
    }

    /// <summary>A High / Ultra pack is "on" while at least one of its mods is wanted (the install and the disk check go by it).</summary>
    public static void SyncPacks(Settings s, Modlist m)
    {
        var want = Filter(s, m);
        foreach (var kind in Kinds(m))
            if (Addons.OfKind(m.Id, kind) is { } pack)
            {
                var p = AddonService.Prefs(s, pack);
                p.On = pack.Mods.Any(want);
                if (p.On) p.Level2 = true;
            }
    }

    /// <summary>Which mods of the base, High and Ultra packs are wanted (others: always). Off = not downloaded, off in MO2.</summary>
    public static Func<AddonMod, bool> Filter(Settings s, Modlist m)
    {
        // "Install without 18+" — the 18+ mods are never downloaded nor switched on
        if (s.NoAdult && AdultInBuild(m))
        {
            var rest = FilterDlc(s, m);
            var gone = WithoutAdult(m);
            return x => !gone(x) && rest(x);
        }
        return FilterDlc(s, m);
    }

    /// <summary>
    /// what "without 18+" leaves out: the 18+ mods, the mods that need them
    /// ("offWithoutAdult"), and what only follows them: translations and service folders ("forMod"), Russian copies of their plugins.
    /// </summary>
    public static Func<AddonMod, bool> WithoutAdult(Modlist m)
    {
        var pack = AdultPackKeys(m);
        var all = Addons.All(m.Id).SelectMany(a => a.Mods).ToList();
        var off = all.Where(x => IsAdult(x, pack) || x.OffWithoutAdult != null).ToList();
        var names = off.SelectMany(x => new[] { x.Id, x.ModFolder }).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ruId = Addons.Russian(m.Id)?.AddonId;
        var ruMods = Addons.All(m.Id).Where(a => a.AddonId == ruId).SelectMany(a => a.Mods).ToHashSet();
        var kept = all.Where(x => !ruMods.Contains(x) && !off.Contains(x)).SelectMany(x => x.Plugins).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var offPlugins = off.SelectMany(x => x.Plugins).Where(p => !kept.Contains(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return x => IsAdult(x, pack) || x.OffWithoutAdult != null
            || x.ForMod.Count > 0 && x.ForMod.All(names.Contains)
            || ruMods.Contains(x) && x.ForMod.Count == 0 && x.Plugins.Count > 0 && x.Plugins.All(offPlugins.Contains);
    }

    /// <summary>the plugins that "without 18+" leaves out and no kept mod brings back. The Russian-names
    /// dictionary skips their lines, so the patch never lists a master the player does not have. Empty for the full modlist.</summary>
    public static HashSet<string> PluginsGone(Settings s, Modlist m)
    {
        // the plugins of an expansion the player has not got (or whose mods are off) are left out too:
        // the Russian names have lines owned by ShatteredSpace.esm and SFBGS050.esm
        var dlc = Addons.Order(m.Id) is { } order ? Mo2Profile.DlcOffPlugins(s, m, order, Path.Combine(s.InstallDir(m), "mods")) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var res = AdultGone(s, m);
        res.UnionWith(dlc);
        return res;
    }

    /// <summary>the mod folders "without 18+" keeps off (installed earlier or not); empty for the full modlist.</summary>
    public static HashSet<string> FoldersGone(Settings s, Modlist m)
    {
        var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!s.NoAdult || !AdultInBuild(m)) return res;
        var gone = WithoutAdult(m);
        foreach (var g in Addons.All(m.Id).SelectMany(a => a.Mods).GroupBy(x => x.ModFolder, StringComparer.OrdinalIgnoreCase))
            if (g.Key.Length > 0 && g.All(gone)) res.Add(g.Key);
        return res;
    }

    private static HashSet<string> AdultGone(Settings s, Modlist m)
    {
        var none = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!s.NoAdult || !AdultInBuild(m)) return none;
        var gone = WithoutAdult(m);
        var all = Addons.All(m.Id).SelectMany(a => a.Mods).ToList();
        var kept = all.Where(x => !gone(x)).SelectMany(x => x.Plugins).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all.Where(gone).SelectMany(x => x.Plugins).Where(p => !kept.Contains(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>a mod of the 18+ part of the modlist: the base's "adult18", a Nexus page marked adult, a mod that comes only
    /// with the 18+ pack, or a mod of the 18+ pack.</summary>
    public static bool IsAdult(Modlist m, AddonMod x) => IsAdult(x, AdultPackKeys(m));

    private static bool IsAdult(AddonMod x, HashSet<string> pack) =>
        x.Adult18 || x.AdultOnNexus == true || string.Equals(x.OnlyWith, "adult", StringComparison.OrdinalIgnoreCase) || pack.Contains(x.Id + "|" + x.ModFolder);

    private static HashSet<string> AdultPackKeys(Modlist m) =>
        (Addons.Adult(m.Id)?.Mods ?? new()).Select(x => x.Id + "|" + x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static Func<AddonMod, bool> FilterDlc(Settings s, Modlist m)
    {
        // a mod that needs a paid expansion the player has not got is never downloaded nor switched on
        if (DlcService.All(m).Count > 0)
        {
            var on = DlcService.On(s, m);
            var inner = FilterChoices(s, m);
            return x => x.NeedsDlc.All(on.Contains) && inner(x);
        }
        return FilterChoices(s, m);
    }

    private static Func<AddonMod, bool> FilterChoices(Settings s, Modlist m)
    {
        if (!HasChoice(m) && Of(s, m).Count == 0) return _ => true;
        var (map, modOn, offPlugins) = Owners(s, m);
        // (Neon Nights 2.50): a mod listed off that has no row to switch it on (its 18+ pack goes by one switch): not downloaded either
        var off = new HashSet<string>(Addons.Order(m.Id)?.ModlistOff ?? new(), StringComparer.OrdinalIgnoreCase);
        // a translation follows its mods. "forMod" set: on while one of them is on. Else by its plugins (a Starfield RU mod
        // carries a copy of the mod's plugin): downloaded while one of its plugins is on; a plugin is on while one of the mods
        // that own it is on
        return x => map.TryGetValue(x.ModFolder, out var on) ? on
            : x.ForMod.Count > 0 ? x.ForMod.Any(modOn)
            : !off.Contains(x.ModFolder) && !(x.Plugins.Count > 0 && x.Plugins.All(offPlugins.Contains));
    }

    /// <summary>The choice rows (folder → on), "is this mod on" for any mod of the packs, and the plugins whose every owning mod is
    /// off (the Russian pack is never an owner: it only carries copies).</summary>
    private static (Dictionary<string, bool> Map, Func<string, bool> ModOn, HashSet<string> OffPlugins) Owners(Settings s, Modlist m)
    {
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var i in Items(s, m, convert: false)) map[i.Folder] = i.Core || i.On;
        var ru = Addons.Russian(m.Id)?.AddonId;
        var dlcOn = DlcService.All(m).Count > 0 ? DlcService.On(s, m) : null;
        var owners = new Dictionary<string, (AddonFile Pack, AddonMod Mod)>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in Addons.All(m.Id).Where(a => a.AddonId != ru))
            foreach (var x in a.Mods) owners.TryAdd(x.ModFolder, (a, x));
        var mainId = Addons.Base(m.Id)?.AddonId;
        bool ModOn(string folder) => map.TryGetValue(folder, out var on) ? on
            : !owners.TryGetValue(folder, out var o) // not in our data (a folder of the modlist itself): on
              || (o.Pack.AddonId == mainId || AddonService.Prefs(s, o.Pack).On) && (dlcOn == null || o.Mod.NeedsDlc.All(dlcOn.Contains));
        // a patch for a pair that is not a row of the list (built by the launcher, hidden) follows its pair too
        var rows = new HashSet<string>(map.Keys, StringComparer.OrdinalIgnoreCase);
        var auto = ModRules.Of(m).AllAuto.Where(x => !rows.Contains(x.Patch)).ToList();
        for (var round = 0; round < 20 && auto.Count > 0; round++)
        {
            var changed = false;
            foreach (var (patch, with) in auto)
            {
                var v = with.All(ModOn);
                if (!map.TryGetValue(patch, out var was) || was != v) { map[patch] = v; changed = true; }
            }
            if (!changed) break;
        }
        var byPlugin = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (folder, (_, x)) in owners)
            foreach (var p in x.Plugins) (byPlugin.TryGetValue(p, out var l) ? l : byPlugin[p] = new()).Add(folder);
        var off = byPlugin.Where(kv => !kv.Value.Any(ModOn)).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (map, ModOn, off);
    }

    /// <summary>plugins that stay off because every mod that owns them is off (a translation for two mods with one
    /// of them off keeps the other's plugin on and this one's copy off).</summary>
    public static HashSet<string> OffPlugins(Settings s, Modlist m) =>
        !HasChoice(m) && Of(s, m).Count == 0 && DlcService.All(m).Count == 0 ? new(StringComparer.OrdinalIgnoreCase) : Owners(s, m).OffPlugins;

    /// <summary>Plugin → the mods (folders, never the Russian pack's) that own it.</summary>
    public static Dictionary<string, List<string>> PluginOwners(Modlist m)
    {
        var ru = Addons.Russian(m.Id)?.AddonId;
        var res = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in Addons.All(m.Id).Where(a => a.AddonId != ru).SelectMany(a => a.Mods))
            foreach (var p in x.Plugins) (res.TryGetValue(p, out var l) ? l : res[p] = new()).Add(x.ModFolder);
        return res;
    }

    /// <summary>A rough PC load from the pack and the size; the game chats' measurements replace it.</summary>
    public static (int Cpu, int Gpu, int Ram) Load(string kind, long bytes, string text)
    {
        int cpu = 0, gpu = 0, ram = 0;
        if (kind == "heavy") { gpu = 2; ram = 1; }
        else if (kind == "high") { gpu = 1; ram = 1; }
        if (bytes > 2L * 1024 * 1024 * 1024) { gpu = Math.Max(gpu, 1); ram = Math.Max(ram, 1); }
        if (bytes > 6L * 1024 * 1024 * 1024) { gpu = 2; ram = Math.Max(ram, 1); }
        if (Regex.IsMatch(text, @"\b(4K|8K|2K|textures?|текстур\w*)\b", RegexOptions.IgnoreCase)) { gpu = Math.Max(gpu, 1); ram = Math.Max(ram, 1); }
        return (cpu, gpu, ram);
    }

    public static List<Item> Items(Settings s, Modlist m) => Items(s, m, convert: true);

    /// <summary>--shots only: our folder → the player's clashing mod, as if he had it on.</summary>
    internal static Func<Modlist, Dictionary<string, string>?>? AgainstForShots;

    private static List<Item> Items(Settings s, Modlist m, bool convert)
    {
        var list = new List<Item>();
        if (Addons.Base(m.Id) is not { } main || Addons.Order(m.Id) is not { } order) return list;
        if (convert) Convert(s, m);
        var choices = Of(s, m);
        var modsDir = Path.Combine(s.InstallDir(m), "mods");
        var sources = new List<(string Kind, AddonMod Mod)>(main.Mods.Select(x => ("main", x)));
        foreach (var kind in Kinds(m))
            if (Addons.OfKind(m.Id, kind) is { } pack) sources.AddRange(pack.Mods.Select(x => (kind, x)));
        var off = new HashSet<string>(order.ModlistOff, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var about = Addons.About(m.Id, out var nexusIds, out _, out var authors);
        var loads = Addons.Loads(m.Id); // the game chat's own marks win over the estimate
        var table = PcMatch.Load(m.Id); // where the game chat's table for "Match to my PC" is, the columns are its numbers
        var titles = Addons.Titles(m.Id);
        var dlcOn = DlcService.On(s, m);
        // our folder off while the player's own mod that clashes with it is on
        var against = AgainstForShots?.Invoke(m) ?? (s.IsInstalled(m) && order.NotWith.Count > 0
            ? Mo2Profile.PlayerModsAgainst(s, m, order, Mo2Profile.ProfileDir(s, m)) : new Dictionary<string, string>());
        foreach (var (kind, x) in sources)
        {
            if (x.ModFolder.Length == 0 || !seen.Add(x.ModFolder)) continue;
            var key = about.ContainsKey(x.ModFolder) || authors.ContainsKey(x.ModFolder) ? x.ModFolder : x.Id; // the texts of a mod whose folder became Latin are under its id
            if (about.TryGetValue(key, out var ab) && ab == Addons.HiddenMark) continue;
            // our service folder ("forMod": captions, names, translations of a mod) is no row of its own and
            // not counted; it goes on and off with its mod (FilterChoices, Mo2Profile)
            if (x.ForMod.Count > 0) continue;
            var def = !off.Contains(x.ModFolder) && InFunky(m, kind);
            var core = IsCore(order, x.ModFolder);
            var on = core ? true : choices.TryGetValue(x.ModFolder, out var c) ? c : def;
            var needs = DlcService.All(m).Count == 0 ? "" : string.Join(", ", x.NeedsDlc.Where(id => !dlcOn.Contains(id)).Select(id => DlcService.NameOf(m, id)));
            if (needs.Length > 0) on = false;
            var offBy = against.TryGetValue(x.ModFolder, out var his) ? CleanName(his) : "";
            if (offBy.Length > 0) on = false;
            // "Alex Romanced 30777 2.0.1 2026" → "Alex Romanced": the Nexus id, version and year are noise for the player
            var name = titles.TryGetValue(key, out var title) ? title : CleanName(Addons.ShownName(m.Id, x), x.Nexus.ModId);
            var bytes = x.Archive.Size + x.Archives.Sum(p => p.Size);
            list.Add(new Item(x.ModFolder, name.Length > 0 ? name : x.ModFolder, def, on, core, x.Plugins.Count > 0)
            {
                Kind = kind, Bytes = bytes, OnDisk = Directory.Exists(Path.Combine(modsDir, x.ModFolder)),
                Load = PcMatch.Shown(table, x.ModFolder) ?? (loads.TryGetValue(key, out var marked) ? marked : Load(kind, bytes, name + " " + (about.TryGetValue(key, out var lt) ? lt : ""))),
                About = about.TryGetValue(key, out var a) ? a : "",
                AdultOnNexus = x.AdultOnNexus == true || x.Adult18 || kind == "adult",
                DlcNeeded = needs, OffBy = offBy,
                Author = authors.TryGetValue(key, out var who) ? who : "",
                Url = x.Nexus is { ModId: > 0, Game.Length: > 0 } n
                    ? $"https://www.nexusmods.com/{n.Game}/mods/{(nexusIds.TryGetValue(key, out var fixedId) ? fixedId : n.ModId)}" : "",
            });
        }
        return Distinct(list).OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>two files of one Nexus mod showed one name ("Addictol" for "Addictol 1.8.0" and "Addictol Crash
    /// Logger", "Lada" for the 2105 and the 2110). Such names get what their folders say apart: "Addictol · Addictol Crash Logger",
    /// "Lada 2105".</summary>
    public static List<Item> Distinct(List<Item> list)
    {
        var dup = list.GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (dup.Count == 0) return list;
        return list.Select(i =>
        {
            if (!dup.Contains(i.Name)) return i;
            var f = CleanName(i.Folder);
            // "Lada 2105 30067": the general rule takes "2105 30067" for id and version; here only the id and the day go
            if (f.Equals(i.Name, StringComparison.OrdinalIgnoreCase))
                f = Regex.Replace(i.Folder, @"\s+[0-9]{3,7}\s+\([0-9]{1,2}\.[0-9]{1,2}[a-z]?\)$", "").Trim();
            var name = f.StartsWith(i.Name + " - ", StringComparison.OrdinalIgnoreCase) ? i.Name + " · " + f[(i.Name.Length + 3)..].Trim()
                : !f.Equals(i.Name, StringComparison.OrdinalIgnoreCase) ? f : i.Name;
            return i with { Name = name };
        }).ToList();
    }

    /// <summary>Keeps only what differs from the modlist's defaults, then rewrites the MO2 profile.</summary>
    /// <summary>null while the game has no "core" list; else only the required mods (and what they need) on, the rest off; patches
    /// follow their pairs. A switch the player cannot change (an expansion missing) stays as it is.</summary>
    public static Dictionary<string, bool>? CoreOnly(Settings s, Modlist m)
    {
        // only from a "core" list the game chat filled in; a guessed list is worse than none (a set without CET or
        // ArchiveXL breaks the game). Without it "Build it yourself" opens with the full set, as before.
        if (Addons.Order(m.Id) is not { Core.Count: > 0 }) return null;
        var items = Items(s, m);
        var on = items.ToDictionary(i => i.Folder, i => i.Locked ? i.On : i.Core, StringComparer.OrdinalIgnoreCase);
        ModRules.Of(m).Complete(on, items.Select(i => i.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase));
        return on;
    }

    public static void Save(Settings s, Modlist m, IEnumerable<(string Folder, bool On)> wanted)
    {
        if (s.IsInstalled(m) && AddonService.Mo2Running(s, m)) throw new PlayerError(Loc.T("addon.err.mo2"));
        var items = Items(s, m).ToDictionary(i => i.Folder, StringComparer.OrdinalIgnoreCase);
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var before = s.ModChoices.TryGetValue(m.Id, out var b) ? b : new();
        foreach (var (folder, on) in wanted)
            if (items.TryGetValue(folder, out var i) && !i.Core && i.DlcNeeded.Length == 0 && i.OffBy.Length == 0 && on != i.DefaultOn) map[folder] = on;
        // a mod locked by a missing expansion keeps the player's own earlier choice for the day it comes back
        foreach (var i in items.Values.Where(i => i.DlcNeeded.Length > 0 || i.OffBy.Length > 0))
            if (before.TryGetValue(i.Folder, out var was)) map[i.Folder] = was;
        if (map.Count == 0) s.ModChoices.Remove(m.Id); else s.ModChoices[m.Id] = map;
        // the player's own change: from now on "You changed N mods", not "Differs from Funky's modlist"
        if (map.Count != before.Count || map.Any(x => !(before.TryGetValue(x.Key, out var y) && y == x.Value))) s.ChoicesFromLevel.Remove(m.Id);
        SyncPacks(s, m);
        s.Save();
        if (s.IsInstalled(m) && Addons.Order(m.Id) is { } order)
        {
            if (AddonService.Mo2Running(s, m)) throw new PlayerError(Loc.T("addon.err.mo2"));
            Mo2Profile.Write(s, m, order, changed: map.Keys.Concat(before.Keys)
                .Where(f => !(map.TryGetValue(f, out var x) && before.TryGetValue(f, out var y) && x == y)));
            // a Wabbajack modlist (Neon Nights) keeps the High / Ultra pack mods in modlist.txt by the pack
            if (!Mo2Profile.IsNexusList(m))
                foreach (var kind in Kinds(m))
                    if (Addons.OfKind(m.Id, kind) is { } pack) AddonService.Reapply(s, m, pack);
        }
    }
}
