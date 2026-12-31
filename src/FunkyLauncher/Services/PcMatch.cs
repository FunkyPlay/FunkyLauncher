// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// the fullest set of a modlist's mods this PC carries. Two steps, not one: the graphics
/// card with its memory and the processor with the RAM, each by its weaker half; a mod is on when it fits both. The steps
/// of the mods come from the game chats' tables (data/addons/&lt;modlist&gt;-levels.json); no table, no button.
/// Nothing is sent anywhere. Where a modlist is already installed, only the mods that may go mid-playthrough go off.
/// </summary>
public static class PcMatch
{
    public const int Light = 1, Balanced = 2, Maximum = 3;

    // ---------------------------------------------------------------- the data

    public sealed class GpuRule
    {
        /// <summary>Video memory from which step 2 and step 3 begin.</summary>
        [JsonPropertyName("vramGb")] public double[] VramGb { get; set; } = { 6, 8 };
        /// <summary>Less than this is below what the game itself asks for.</summary>
        [JsonPropertyName("gameMinVramGb")] public double GameMinVramGb { get; set; }
        /// <summary>with less the player is told and gets the lightest set.</summary>
        [JsonPropertyName("minVramGb")] public double MinVramGb { get; set; }
        /// <summary>The card's name counts too: a low card is step 1, step 3 only for the high ones.</summary>
        [JsonPropertyName("byTier")] public bool ByTier { get; set; }
        /// <summary>A laptop card goes one step lower, except the ones in laptopKeep.</summary>
        [JsonPropertyName("laptopDrop")] public bool LaptopDrop { get; set; }
        [JsonPropertyName("high")] public List<string> High { get; set; } = new();
        [JsonPropertyName("mid")] public List<string> Mid { get; set; } = new();
        [JsonPropertyName("low")] public List<string> Low { get; set; } = new();
        [JsonPropertyName("laptopKeep")] public List<string> LaptopKeep { get; set; } = new();
    }

    public sealed class CpuRule
    {
        [JsonPropertyName("threads")] public int Threads { get; set; }
        [JsonPropertyName("ramGb")] public double RamGb { get; set; }
        [JsonPropertyName("intelGen")] public int IntelGen { get; set; }
        [JsonPropertyName("ryzen")] public int Ryzen { get; set; }
    }

    public sealed class ModLevel
    {
        [JsonPropertyName("g")] public int G { get; set; } = 1;
        [JsonPropertyName("p")] public int P { get; set; } = 1;
        /// <summary>May be switched off in the middle of a playthrough.</summary>
        [JsonPropertyName("safe")] public bool Safe { get; set; }
        /// <summary>Changes how the world looks.</summary>
        [JsonPropertyName("look")] public bool Look { get; set; }
        /// <summary>Video memory, graphics card, processor, RAM: 0 none … 3 heavy.</summary>
        [JsonPropertyName("load")] public int[] Load { get; set; } = { 0, 0, 0, 0 };
        /// <summary>The reason by the table's row where the load alone says it wrong ("disk", "group"); empty: by the load.</summary>
        [JsonPropertyName("why")] public string Why { get; set; } = "";
        [JsonPropertyName("needs")] public List<string> Needs { get; set; } = new();
    }

    public sealed class Levels
    {
        [JsonPropertyName("modlistId")] public string ModlistId { get; set; } = "";
        [JsonPropertyName("schema")] public int Schema { get; set; }
        [JsonPropertyName("gpu")] public GpuRule Gpu { get; set; } = new();
        [JsonPropertyName("cpu")] public List<CpuRule> Cpu { get; set; } = new();
        /// <summary>The button only with mod lists of this version or newer (the columns are shown anyway). In older lists a mod
        /// switched off left its translation on (Neon Nights 2.5 before 0.1.15: the scripts of the whole game broke).</summary>
        [JsonPropertyName("minList")] public string MinList { get; set; } = "";
        [JsonPropertyName("steps")] public Dictionary<string, ModLevel> Mods { get; set; } = new();
    }

    private static readonly ModLevel Free = new();

    /// <summary>The load as the columns show it (0 low, 1 medium, 2 high) from the game chat's table; null: the mod is not in it.
    /// the same numbers the set is made by, in this window and in the mod list, so a reason never argues with the column.</summary>
    public static (int Cpu, int Gpu, int Ram)? Shown(Levels? l, string folder)
    {
        if (l == null || !l.Mods.TryGetValue(folder, out var m) || m.Load.Length < 4) return null;
        static int Of(int w) => Math.Clamp(w - 1, 0, 2);
        return (Of(m.Load[2]), Of(Math.Max(m.Load[0], m.Load[1])), Of(m.Load[3]));
    }

    /// <summary>The table of a modlist (the downloaded copy, else the built-in one); null: this modlist has none yet.</summary>
    public static Levels? Load(string modlistId)
    {
        try { return Addons.RawJson(modlistId, "levels") is { } json ? Parse(json, modlistId) : null; }
        catch (Exception e) { AppLog.Write($"levels {modlistId}: {e.Message}"); return null; }
    }

    /// <summary>The table when "Match to my PC" may be offered with the lists in use now, else null.</summary>
    public static Levels? Ready(string modlistId) =>
        Load(modlistId) is { } l && (l.MinList.Length == 0 || Addons.Base(modlistId) is { ListVersion.Length: > 0 } b && !SeparateBuild.Older(Loc.Ver(b.ListVersion), l.MinList)) ? l : null;

    public static Levels? Parse(string json, string modlistId)
    {
        var l = JsonSerializer.Deserialize<Levels>(json);
        if (l == null || l.Schema != 1 || l.ModlistId != modlistId || l.Mods.Count == 0 || l.Gpu.VramGb.Length < 2) return null;
        l.Mods = new Dictionary<string, ModLevel>(l.Mods, StringComparer.OrdinalIgnoreCase);
        return l;
    }

    // ---------------------------------------------------------------- the PC

    /// <summary>What the PC fits. Known false: the card or the processor was not read, the player picks the set himself.</summary>
    public sealed record Fit(int G, int P, bool Known, bool Guessed = false, bool BelowGame = false, bool Below = false);

    /// <summary>a new player gets the set at once, "Restore as before" is next to it. The
    /// window comes first where there is something to look at or to decide: the hardware is not certain or below the sets, there is
    /// a set already (a second press), the disk is short. A card below what the game itself asks for: the page says it. An installed build always asks first.</summary>
    public static bool AtOnce(Fit fit, bool matchedBefore, bool ownSet, bool installed, bool spaceShort) =>
        fit is { Known: true, Guessed: false, Below: false } && !matchedBefore && !ownSet && !installed && !spaceShort;

    /// <summary>The RAM as it is sold: Windows shows 31.7 of 32, a laptop with built-in graphics 13.9 of 16.</summary>
    public static double Ram(double gb)
    {
        foreach (var n in new double[] { 4, 6, 8, 12, 16, 20, 24, 32, 40, 48, 64, 96, 128, 192, 256 })
            if (gb <= n + 0.1 && gb >= n - (n >= 12 ? 2.2 : 0.9)) return n;
        return Math.Round(gb);
    }

    /// <summary>Two dedicated cards: Windows alone cannot say which one runs the game, the player is asked. A dedicated card next to
    /// the built-in graphics is no question: the dedicated one.</summary>
    public static bool AskCard(HardwareInfo h) => h.Cards.Count(c => !c.Integrated) > 1;

    public static Fit Of(HardwareInfo h, Levels l, PcRequirements? game)
    {
        var integrated = PcCheck.IsIntegrated(h.Gpu);
        if (h.Gpu.Length == 0 || (h.VramGb <= 0 && !integrated) || h.Threads <= 0 || h.RamGb <= 0) return new Fit(1, 1, false);
        var (g, guessed) = Gpu(h.Gpu, h.VramGb, l.Gpu);
        var p = Cpu(h.Cpu, h.Threads, Ram(h.RamGb), l.Cpu);
        bool Less(double min) => !integrated && h.VramGb + 0.25 < min;
        var belowGame = Less(l.Gpu.GameMinVramGb);
        var small = Less(l.Gpu.MinVramGb);
        if (small) (g, p) = (1, 1);
        var below = !belowGame && (small || game != null && (integrated || Less(game.VramGb[0]) || h.Threads < game.Threads[0] || Ram(h.RamGb) < game.RamGb[0]));
        return new Fit(g, p, true, guessed, belowGame, below);
    }

    public static (int Step, bool Guessed) Gpu(string name, double vram, GpuRule r)
    {
        if (PcCheck.IsIntegrated(name)) return (1, false);
        var step = 1 + r.VramGb.Take(2).Count(b => vram + 0.25 >= b);
        var (tier, guessed) = PcCheck.Tier(name, vram, new PcRequirements { GpuHigh = r.High, GpuMid = r.Mid, GpuLow = r.Low, LaptopKeep = r.LaptopKeep });
        if (guessed) return (Math.Min(step, Balanced), true); // not in the table: by the memory only, never above the middle
        if (r.ByTier) step = Math.Min(step, tier switch { GpuTier.High => 3, GpuTier.Mid => 2, _ => 1 });
        else if (r.LaptopDrop && step > 1 && PcCheck.IsLaptop(name) && !r.LaptopKeep.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase))) step--;
        return (step, false);
    }

    public static int Cpu(string name, int threads, double ram, IReadOnlyList<CpuRule> rules)
    {
        var step = 1;
        foreach (var r in rules)
        {
            if (threads < r.Threads || ram < r.RamGb) break;
            if (r.IntelGen > 0 && !NewEnough(name, r)) break;
            step++;
        }
        return step;
    }

    /// <summary>Eight threads of 2013 are not eight threads of 2020: by the number in the name. A name without one counts as old.</summary>
    internal static bool NewEnough(string cpu, CpuRule r)
    {
        var n = Regex.Replace(cpu, @"\((R|TM)\)|®|™", "", RegexOptions.IgnoreCase);
        if (Regex.IsMatch(n, @"Core Ultra|Core [3579] \d{3}", RegexOptions.IgnoreCase)) return true;
        if (Regex.Match(n, @"\bi[3579][- ](\d{4,5})", RegexOptions.IgnoreCase) is { Success: true } i)
        {
            var d = i.Groups[1].Value;
            var gen = d.Length == 5 || d[0] == '1' ? int.Parse(d[..2]) : d[0] - '0'; // i7-1165G7 is the 11th, i7-9750H the 9th
            return gen >= r.IntelGen;
        }
        if (Regex.IsMatch(n, @"Ryzen (AI|Z)", RegexOptions.IgnoreCase)) return true;
        if (Regex.Match(n, @"(?:Ryzen|Threadripper)\D+(?:\d )?(?:PRO )?(\d{4})", RegexOptions.IgnoreCase) is { Success: true } a)
            return int.Parse(a.Groups[1].Value) >= r.Ryzen;
        return false;
    }

    // ---------------------------------------------------------------- the mods

    public sealed record Row(string Folder, string Name, bool DefaultOn, bool On, bool Locked, bool Auto)
    {
        public string About { get; init; } = "";
        public string Author { get; init; } = "";
        public string Url { get; init; } = "";
        public bool Adult { get; init; }
        /// <summary>Processor, graphics card, memory: 0 low, 1 medium, 2 high; -1 nothing known.</summary>
        public (int Cpu, int Gpu, int Ram) Load { get; init; }
    }

    /// <summary>A modlist's mods with their steps and what goes with what; the same shape for GTA V.</summary>
    public sealed class Model
    {
        public required Levels Data { get; init; }
        public required List<Row> Rows { get; init; }
        public required ModRules Rules { get; init; }
        public HashSet<string> Known { get; private set; } = new();
        public int MaxG { get; private set; } = 1;
        public int MaxP { get; private set; } = 1;

        internal Model Ready()
        {
            Known = Rows.Select(r => r.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var byDefault = Rows.Where(r => r.DefaultOn).ToList();
            MaxG = byDefault.Select(r => LevelOf(r.Folder).G).DefaultIfEmpty(1).Max();
            MaxP = byDefault.Select(r => LevelOf(r.Folder).P).DefaultIfEmpty(1).Max();
            // the needs the tables know and the modlist's data does not; never one that Funky's modlist itself leaves off
            var on = byDefault.Select(r => r.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Rows.Where(r => !r.Auto)) // a patch for a pair follows its pair by itself; a need would hold the pair on
                foreach (var n in LevelOf(r.Folder).Needs.Where(Known.Contains))
                    if (on.Contains(n) || !on.Contains(r.Folder)) Rules.AddNeed(r.Folder, n);
            return this;
        }

        public ModLevel LevelOf(string folder) => Data.Mods.TryGetValue(folder, out var l) ? l : Free;
        public string NameOf(string folder) => Rows.FirstOrDefault(r => r.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase))?.Name ?? folder;

        /// <summary>The step as the player sees it: the highest one that has any mod is "Maximum".</summary>
        public int ShownG(int g) => g >= MaxG ? Maximum : g;
        public int ShownP(int p) => p >= MaxP ? Maximum : p;
        public int Shown(int g, int p) => Math.Min(ShownG(g), ShownP(p));

        /// <summary>The set for these two steps: Funky's modlist without the mods above them and without the mods that need those.</summary>
        public Dictionary<string, bool> Set(int g, int p)
        {
            var on = Rows.ToDictionary(r => r.Folder, r => r.DefaultOn, StringComparer.OrdinalIgnoreCase);
            foreach (var r in Rows.Where(r => r.DefaultOn && !r.Locked && !r.Auto))
                if (LevelOf(r.Folder) is var l && (l.G > g || l.P > p))
                {
                    on[r.Folder] = false;
                    foreach (var w in Rules.GoOffWith(r.Folder, on)) on[w] = false;
                }
            foreach (var r in Rows.Where(r => r.Locked)) on[r.Folder] = r.On;
            foreach (var (patch, with) in Rules.AllAuto) // off before the needs are counted: a patch of a mod gone must not call it back
                if (on.ContainsKey(patch) && with.Any(w => on.TryGetValue(w, out var v) && !v)) on[patch] = false;
            Rules.Complete(on, Known);
            return on;
        }

        /// <summary>The set with the player's own switches on top: what a mod switched on needs is on, what needs a mod switched off is off.</summary>
        public Dictionary<string, bool> With(IReadOnlyDictionary<string, bool> set, IReadOnlyDictionary<string, bool> mine)
        {
            var on = new Dictionary<string, bool>(set, StringComparer.OrdinalIgnoreCase);
            foreach (var (f, v) in mine.Where(x => Known.Contains(x.Key)).OrderBy(x => x.Value ? 0 : 1))
            {
                on[f] = v;
                if (!v) foreach (var w in Rules.GoOffWith(f, on)) on[w] = false;
            }
            Rules.Complete(on, Known);
            return on;
        }

        /// <summary>The rows the window counts: Funky's modlist and what the player added to it himself.</summary>
        public List<Row> Counted(IReadOnlyDictionary<string, bool> on) => Rows.Where(r => r.DefaultOn || (on.TryGetValue(r.Folder, out var v) && v)).ToList();

        /// <summary>Why the mod is off for these steps (a text key).</summary>
        public string Reason(string folder, int g, int p, IReadOnlyDictionary<string, bool> on)
        {
            var l = LevelOf(folder);
            var w = l.Load;
            var needOff = Rules.Needs(folder).Any(n => on.TryGetValue(n, out var v) && !v) || Rules.AllAuto.Any(a => a.Patch.Equals(folder, StringComparison.OrdinalIgnoreCase));
            var overG = l.G > g; var overP = l.P > p;
            if (needOff && (!overG && !overP || w.Max() < 2)) return "match.why.needs";
            if (l.Why is "needs" or "group" or "disk" or "vram" or "gpu" or "cpu" or "ram") return "match.why." + l.Why;
            // "a lot", "puts load on" only where the table says so; a light one gets the soft reason of the step that took it
            var g2 = overG ? Math.Max(w[0], w[1]) : 0; var p2 = overP ? Math.Max(w[2], w[3]) : 0;
            if (Math.Max(g2, p2) < 2) return overG && (!overP || g2 >= p2) ? "match.why.light.gpu" : "match.why.light.cpu";
            if (g2 >= p2) return w[0] >= w[1] ? "match.why.vram" : "match.why.gpu";
            return w[2] >= w[3] ? "match.why.cpu" : "match.why.ram";
        }

        /// <summary>An installed modlist: which of the mods on now may go, and which stay although they are too heavy. A mod goes only
        /// when everything that would go with it may go too.</summary>
        public (List<string> Off, List<string> Stay) Lighten(IReadOnlyDictionary<string, bool> now, int g, int p)
        {
            var on = new Dictionary<string, bool>(now, StringComparer.OrdinalIgnoreCase);
            var heavy = Rows.Where(r => !r.Locked && !r.Auto && on.TryGetValue(r.Folder, out var v) && v && LevelOf(r.Folder) is var l && (l.G > g || l.P > p)).Select(r => r.Folder).ToList();
            var off = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in heavy)
            {
                var with = Rules.GoOffWith(f, on).Concat(Rules.AllAuto.Where(a => on.TryGetValue(a.Patch, out var v) && v && a.With.Contains(f, StringComparer.OrdinalIgnoreCase)).Select(a => a.Patch));
                if (LevelOf(f).Safe && with.All(w => LevelOf(w).Safe)) { off.Add(f); off.UnionWith(with); }
            }
            return (off.ToList(), heavy.Where(f => !off.Contains(f)).ToList());
        }
    }

    /// <summary>The mods of a modlist by its lists; null: no table, so no button.</summary>
    public static Model? For(Settings s, Modlist m)
    {
        if (!ModChoices.HasChoice(m) || Ready(m.Id) is not { } data) return null;
        var items = ModChoices.Items(s, m);
        if (s.NoAdult && ModChoices.AdultInBuild(m))
        {
            var gone = ModChoices.WithoutAdult(m);
            var hidden = Addons.All(m.Id).SelectMany(a => a.Mods).Where(gone).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            items = items.Where(i => !hidden.Contains(i.Folder)).ToList();
        }
        var rules = ModRules.Of(m);
        return new Model
        {
            Data = data, Rules = rules,
            // a mod whose expansion is missing, or that gives way to the player's own mod, is no part of the choice
            Rows = items.Where(i => i.DlcNeeded.Length == 0 && i.OffBy.Length == 0).OrderBy(i => i.Core ? 0 : 1)
                .Select(i => new Row(i.Folder, i.Name, i.Core || i.DefaultOn, i.On, i.Core, rules.IsAuto(i.Folder))
                { About = i.About, Author = i.Author, Url = i.Url, Adult = i.AdultOnNexus, Load = i.Load }).ToList(),
        }.Ready();
    }

    /// <summary>GTA V: the same from its own lists. Funky's modlist is the main pack; the packs for NaturalVision come only by the player's hand.</summary>
    public static Model? ForGta(Settings s, string game)
    {
        if (Load(GtaInstallService.ModlistId) is not { } data || GtaInstallService.LoadCustom() is not { } custom) return null;
        var about = GtaInstallService.LoadAbout();
        var packs = new[] { "main", "high", "heavy" }.Select(GtaInstallService.LoadPack).Where(p => p != null).Cast<GtaInstallService.Pack>().ToList();
        if (packs.Count == 0) return null;
        var funky = packs[0].Mods.Where(x => !x.OnHold && x.Default != false).Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = GtaInstallService.CustomRows(custom, GtaInstallService.CustomChoices(s), GtaInstallService.HasNve(game), packs, about);
        var shown = all.Where(r => !r.Hidden && r.State is not (GtaInstallService.CustomState.NeedsNve or GtaInstallService.CustomState.Auto)).ToList();
        string? Id(string name) => shown.FirstOrDefault(r => GtaInstallService.Named(r.Mod, name))?.Mod.Id;
        var rules = ModRules.From(shown.Select(r => new AddonMod
        {
            Id = r.Mod.Id, ModFolder = r.Mod.Id,
            DependsOn = r.Needs.Select(Id).Where(n => n != null).Cast<string>().ToList(),
            ConflictsWith = custom.ConflictsWith.Where(c => GtaInstallService.Named(r.Mod, c.Key)).SelectMany(c => c.Value).Select(Id).Where(n => n != null).Cast<string>().ToList(),
        }));
        return new Model
        {
            Data = data, Rules = rules,
            Rows = shown.OrderBy(r => r.State == GtaInstallService.CustomState.Core ? 0 : 1).Select(r =>
            {
                var a = GtaInstallService.AboutOf(about, r.Mod);
                var core = r.State == GtaInstallService.CustomState.Core;
                return new Row(r.Mod.Id, r.Mod.Shown, core || funky.Contains(r.Mod.Id), r.State is GtaInstallService.CustomState.Core or GtaInstallService.CustomState.On, core, false)
                {
                    About = a?.Text ?? "", Author = a?.Author is { Length: > 0 } w ? w : r.Mod.Author,
                    Url = a?.Page is { Length: > 0 } pg ? pg : r.Mod.Nexus.ModId > 0 && r.Mod.Nexus.Game.Length > 0 ? $"https://www.nexusmods.com/{r.Mod.Nexus.Game}/mods/{r.Mod.Nexus.ModId}" : r.Mod.Install.Page,
                    Load = Shown(data, r.Mod.Id) ?? (a?.Load is { } ld ? (GtaInstallService.LoadLevel(ld.Cpu), GtaInstallService.LoadLevel(ld.Gpu), GtaInstallService.LoadLevel(ld.Ram)) : (-1, -1, -1)),
                };
            }).ToList(),
        }.Ready();
    }

    // ---------------------------------------------------------------- "Apply" and "Restore as before"

    /// <summary>What "Match to my PC" did to a build: the set, so that the player's own switches are known, and the choice before it.</summary>
    public sealed class Record
    {
        /// <summary>The level as shown (1–3); 0: only lightened in place, the set itself is the player's.</summary>
        public int Level { get; set; }
        public Dictionary<string, bool> Set { get; set; } = new();
        /// <summary>The choice before; null: there was none.</summary>
        public Dictionary<string, bool>? Before { get; set; }
        public bool BeforeFromLevel { get; set; }
        /// <summary>The card that was picked before.</summary>
        public string BeforePick { get; set; } = "";
        /// <summary>Applied to an installed build: "Restore as before" is only for the same state (after the install the old
        /// choice would switch mods off in a started game).</summary>
        public bool Installed { get; set; }
        public Record? Previous { get; set; }
        /// <summary>The card has less memory than the game asks for: the page keeps saying it.</summary>
        public bool BelowGame { get; set; }
    }

    /// <summary>The record of a build that is not installed yet, next to another one ("Build it yourself" as a draft).</summary>
    public static string DraftKey(Modlist m) => m.Id + "|draft";

    public static Record? Get(Settings s, string key) => s.PcMatch.TryGetValue(key, out var r) ? r : null;

    private static Dictionary<string, bool>? Copy(IReadOnlyDictionary<string, bool>? d) => d == null ? null : new Dictionary<string, bool>(d, StringComparer.OrdinalIgnoreCase);

    private static Record? Last(Settings s, string key)
    {
        if (Get(s, key) is not { } r) return null;
        r.Previous = null; // one step back, not a chain
        return r;
    }

    /// <summary>A new player, or "Build it yourself" next to an installed build (draft): the set becomes the choice.</summary>
    public static void Apply(Settings s, Modlist m, int level, IReadOnlyDictionary<string, bool> set, IReadOnlyDictionary<string, bool> on, string pick, bool draft, bool belowGame = false)
    {
        var key = draft ? DraftKey(m) : m.Id;
        var rec = new Record
        {
            Level = level, Set = Copy(set)!, BeforePick = pick, Installed = draft, BelowGame = belowGame,
            Before = Copy(draft ? s.CustomDraft.GetValueOrDefault(m.Id) : s.ModChoices.GetValueOrDefault(m.Id)),
            BeforeFromLevel = !draft && s.ChoicesFromLevel.Contains(m.Id), Previous = Last(s, key),
        };
        if (draft) s.CustomDraft[m.Id] = Copy(on)!;
        else ModChoices.Save(s, m, on.Select(x => (x.Key, x.Value)));
        s.PcMatch[key] = rec;
        s.Save();
        AppLog.Write($"match: {m.Id}{(draft ? " (new build)" : "")} level {level}, {on.Count(x => x.Value)} mods on");
    }

    /// <summary>GTA V: the choice of "Build it yourself" (only what is on is kept there).</summary>
    public static void ApplyGta(Settings s, int level, IReadOnlyDictionary<string, bool> set, IReadOnlyDictionary<string, bool> on, string pick, bool installed, bool belowGame = false)
    {
        const string key = GtaInstallService.CustomKey;
        s.PcMatch[key] = new Record { Level = level, Set = Copy(set)!, Before = Copy(GtaInstallService.CustomChoices(s)), BeforePick = pick, Installed = installed, BelowGame = belowGame, Previous = Last(s, key) };
        s.ModChoices[key] = on.Where(x => x.Value).ToDictionary(x => x.Key, _ => true, StringComparer.OrdinalIgnoreCase);
        s.Save();
        AppLog.Write($"match: gta5 level {level}, {on.Count(x => x.Value)} mods on");
    }

    /// <summary>GTA V, "Build it yourself" is installed: these go off in its choice; the game's own button puts it into the game.</summary>
    public static void LightenGta(Settings s, IReadOnlyCollection<string> off, string pick)
    {
        const string key = GtaInstallService.CustomKey;
        var had = Last(s, key);
        var before = Copy(GtaInstallService.CustomChoices(s));
        var set = Copy(had?.Set) ?? new();
        foreach (var f in off) { set[f] = false; GtaInstallService.CustomChoices(s).Remove(f); }
        s.PcMatch[key] = new Record { Level = had?.Level ?? 0, Set = set, Before = before, BeforePick = pick, Installed = true, Previous = had };
        s.Save();
        AppLog.Write($"match: gta5 lightened, {off.Count} mods off");
    }

    /// <summary>An installed build: only these mods go off, their files stay on the disk.</summary>
    public static void Lighten(Settings s, Modlist m, IReadOnlyCollection<string> off, string pick)
    {
        var had = Last(s, m.Id);
        var before = Copy(s.ModChoices.GetValueOrDefault(m.Id));
        var fromLevel = s.ChoicesFromLevel.Contains(m.Id);
        var gone = off.ToHashSet(StringComparer.OrdinalIgnoreCase);
        ModChoices.Save(s, m, ModChoices.Items(s, m).Select(i => (i.Folder, i.On && !gone.Contains(i.Folder))));
        var set = Copy(had?.Set) ?? new();
        foreach (var f in off) set[f] = false;
        s.PcMatch[m.Id] = new Record { Level = had?.Level ?? 0, Set = set, Before = before, BeforeFromLevel = fromLevel, BeforePick = pick, Installed = true, Previous = had };
        s.Save();
        AppLog.Write($"match: {m.Id} lightened, {off.Count} mods off");
    }

    /// <summary>"Restore as before" is there: for the state it was applied in.</summary>
    public static bool CanUndo(Settings s, string key, bool installed) => Get(s, key) is { } r && r.Installed == installed;

    /// <summary>The choice exactly as it was before the last match. Returns the card that was picked then.</summary>
    public static string Undo(Settings s, Modlist m, string key)
    {
        if (Get(s, key) is not { } r) return "";
        if (key == GtaInstallService.CustomKey) s.ModChoices[key] = Copy(r.Before) ?? new(StringComparer.OrdinalIgnoreCase);
        else if (key == DraftKey(m)) { if (r.Before == null) s.CustomDraft.Remove(m.Id); else s.CustomDraft[m.Id] = Copy(r.Before)!; }
        else
        {
            var was = r.Before ?? new();
            ModChoices.Save(s, m, ModChoices.Items(s, m).Select(i => (i.Folder, was.TryGetValue(i.Folder, out var v) ? v : i.DefaultOn || i.Core)));
            // to the letter: also what Save leaves out (a mod that is no longer in the lists)
            if (r.Before == null) s.ModChoices.Remove(m.Id); else s.ModChoices[m.Id] = Copy(r.Before)!;
            if (r.BeforeFromLevel) s.ChoicesFromLevel.Add(m.Id);
        }
        if (r.Previous == null) s.PcMatch.Remove(key); else s.PcMatch[key] = r.Previous;
        s.Save();
        AppLog.Write($"match: {key} back as it was");
        return r.BeforePick;
    }

    /// <summary>The player leaves "Recommended" for "Build it yourself" before the install: the matched set is put away and his own
    /// one, if there was any, is back. False: there was none, the card starts from the required mods.</summary>
    public static bool Leave(Settings s, Modlist m, string key)
    {
        var pick = "";
        while (Get(s, key) != null) pick = Undo(s, m, key);
        return pick == SeparateBuild.Custom;
    }

    /// <summary>The player's own switches since the match: folder → on.</summary>
    public static Dictionary<string, bool> Mine(Record r, IReadOnlyDictionary<string, bool> now, Model model) =>
        model.Rows.Where(x => !x.Locked && !x.Auto && r.Set.TryGetValue(x.Folder, out var was) && now.TryGetValue(x.Folder, out var v) && v != was)
            .ToDictionary(x => x.Folder, x => now[x.Folder], StringComparer.OrdinalIgnoreCase);
}
