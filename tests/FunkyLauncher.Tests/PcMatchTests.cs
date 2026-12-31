// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>("Match to my PC"): the hardware's steps, the sets on the real lists of data/addons, "Apply" and "Restore as
/// before" on a throwaway install. No game and no real folder is touched.</summary>
public static class PcMatchTests
{
    private static readonly string[] Lists = { "fallout4", "starfield", "neon-nights-251" };

    public static void Run(string data)
    {
        Hardware();
        var copied = new List<string>();
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), "*.json"))
        {
            var n = Path.GetFileName(f);
            if (!n.StartsWith("fallout4-") && !n.StartsWith("starfield-") && !n.StartsWith("gta5") && !n.StartsWith("neon-nights-")) continue;
            var to = Path.Combine(OnlineData.AddonsCache, n);
            if (File.Exists(to)) continue;
            File.Copy(f, to); copied.Add(to);
        }
        try
        {
            T.True("pm6d Neon Nights 2.5: the load columns are there; the button only with the repaired lists (0.1.15 and newer)",
                PcMatch.Load("neon-nights") is { MinList: "0.1.15" } && (PcMatch.Ready("neon-nights") != null) == !SeparateBuild.Older(Addons.Base("neon-nights")?.ListVersion ?? "", "0.1.15"), Addons.Base("neon-nights")?.ListVersion ?? "");
            OldLists(data);
            foreach (var id in Lists) { Sets(data, id); NewPlayer(data, id); Installed(data, id); NextToCurrent(data, id); }
            Gta(data);
        }
        finally { foreach (var f in copied) File.Delete(f); }
    }

    /// <summary>a build installed with lists where translations did not follow their mods is not offered the match,
    /// with the first repaired lists (their "-test" builds too) it is.</summary>
    private static void OldLists(string data)
    {
        var was = Addons.InstalledListsDir;
        try
        {
            foreach (var (id, version, want) in new[]
            {
                ("neon-nights-251", "0.1.12", false), ("neon-nights-251", "0.1.13", false), ("neon-nights-251", "0.1.14", true), ("neon-nights-251", "0.1.16-test2", true),
                ("starfield", "0.1.4", false), ("starfield", "0.2.0-test", true), ("starfield", "0.2.2", true),
                ("neon-nights", "0.1.14", false), ("neon-nights", "0.1.15", true),
            })
            {
                var dir = Path.Combine(data, "match-old", id + "-" + version); Directory.CreateDirectory(dir);
                var text = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", id + "-main.json"));
                File.WriteAllText(Path.Combine(dir, id + "-main.json"), new System.Text.RegularExpressions.Regex("\"listVersion\": *\"[^\"]*\"").Replace(text, $"\"listVersion\": \"{version}\"", 1));
                Addons.InstalledListsDir = x => x == id ? dir : null;
                T.Is($"pm6e {id} installed with lists {version}: the button; the columns are there anyway", $"{Addons.Base(id)?.ListVersion} {PcMatch.Ready(id) != null} {PcMatch.Load(id) != null}", $"{version} {want} True");
            }
        }
        finally { Addons.InstalledListsDir = was; }
    }

    private static HardwareInfo Pc(string gpu, double vram, string cpu, int threads, double ram) => new() { Gpu = gpu, VramGb = vram, Cpu = cpu, Threads = threads, Cores = threads / 2, RamGb = ram };

    private static PcMatch.Levels File_(string id) =>
        PcMatch.Parse(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", id + "-levels.json")), id)!;

    private static void Hardware()
    {
        foreach (var (n, laptop, inner) in new[]
        {
            ("NVIDIA GeForce RTX 4080 Laptop GPU", true, false), ("NVIDIA GeForce RTX 2080 with Max-Q Design", true, false), ("NVIDIA GeForce GTX 1060", false, false),
            ("NVIDIA GeForce GTX 960M", true, false), ("AMD Radeon RX 6800M", true, false), ("AMD Radeon RX 6800S", true, false), ("AMD Radeon RX 7600M XT", true, false),
            ("AMD Radeon RX 7900 XTX", false, false), ("AMD Radeon RX 6800 XT", false, false), ("AMD Radeon RX Vega 56", false, false), ("AMD Radeon RX 580 Series", false, false),
            ("AMD Radeon(TM) Graphics", false, true), ("AMD Radeon 780M Graphics", false, true), ("AMD Radeon(TM) Vega 8 Graphics", false, true), ("Radeon RX Vega 11 Graphics", false, true),
            ("Intel(R) UHD Graphics 630", false, true), ("Intel(R) Iris(R) Xe Graphics", false, true), ("Intel(R) Arc(TM) 140V GPU (16GB)", false, true), ("Intel(R) Arc(TM) Graphics", false, true),
            ("Intel(R) Arc(TM) A770 Graphics", false, false), ("Intel(R) Arc(TM) B580 Graphics", false, false), ("Intel(R) Arc(TM) A370M Graphics", true, false),
        })
            T.Is("pm1 " + n, $"laptop {PcCheck.IsLaptop(n)}, built-in {PcCheck.IsIntegrated(n)}", $"laptop {laptop}, built-in {inner}");
        foreach (var (gb, want) in new[] { (31.7, 32.0), (15.9, 16), (13.9, 16), (7.8, 8), (11.9, 12), (63.8, 64), (9.0, 9) }) T.Is($"pm2 {gb} GB of RAM", PcMatch.Ram(gb), want);

        var f4 = File_("fallout4"); var sf = File_("starfield"); var gta = File_("gta5");
        // a new player gets the set at once; the window first where there is something to decide
        {
            var sure = new PcMatch.Fit(2, 3, true);
            T.Is("pm05 the set at once: a new player only; not with a match or an own set, an installed build, a short disk, hardware unknown, guessed or below; a card below the game itself: at once, the page says it",
                string.Join("", new[]
                {
                    PcMatch.AtOnce(sure, false, false, false, false), PcMatch.AtOnce(sure, true, false, false, false), PcMatch.AtOnce(sure, false, true, false, false),
                    PcMatch.AtOnce(sure, false, false, true, false), PcMatch.AtOnce(sure, false, false, false, true), PcMatch.AtOnce(sure with { Known = false }, false, false, false, false),
                    PcMatch.AtOnce(sure with { Guessed = true }, false, false, false, false), PcMatch.AtOnce(sure with { Below = true }, false, false, false, false),
                    PcMatch.AtOnce(sure with { BelowGame = true }, false, false, false, false),
                }.Select(x => x ? "1" : "0")), "100000001");
        }
        string Fit(PcMatch.Levels l, HardwareInfo h) { var f = PcMatch.Of(h, l, null); return !f.Known ? "unknown" : $"{f.G}/{f.P}" + (f.Guessed ? " guessed" : "") + (f.BelowGame ? " below game" : "") + (f.Below ? " below" : ""); }
        const string I13 = "13th Gen Intel(R) Core(TM) i7-13700HX";
        var funky = Pc("NVIDIA GeForce RTX 4080 Laptop GPU", 11.99, I13, 24, 31.7);
        T.Is("pm3 Funky's laptop: the full set in every game", $"{Fit(f4, funky)} {Fit(sf, funky)} {Fit(gta, funky)}", "3/2 3/3 3/3");
        foreach (var (l, name, h, want) in new (PcMatch.Levels, string, HardwareInfo, string)[]
        {
            (f4, "Fallout 4, RTX 3060 Laptop 6 GB, 16 GB", Pc("NVIDIA GeForce RTX 3060 Laptop GPU", 6, "12th Gen Intel(R) Core(TM) i5-12500H", 16, 15.7), "1/1 below"),
            (f4, "Fallout 4, GTX 1050 Ti 4 GB, 4 threads", Pc("NVIDIA GeForce GTX 1050 Ti", 4, "Intel(R) Core(TM) i5-4460  CPU @ 3.20GHz", 4, 7.9), "1/1 below"),
            (f4, "Fallout 4, 8 threads but 8 GB", Pc("NVIDIA GeForce RTX 3070", 8, I13, 24, 7.9), "3/1"),
            (sf, "Starfield, RTX 4060 8 GB is a low card", Pc("NVIDIA GeForce RTX 4060", 8, I13, 24, 31.7), "1/3"),
            (sf, "Starfield, RTX 3060 12 GB is a low card", Pc("NVIDIA GeForce RTX 3060", 12, I13, 24, 31.7), "1/3"),
            (sf, "Starfield, RTX 3080 10 GB", Pc("NVIDIA GeForce RTX 3080", 10, I13, 12, 15.9), "2/2"),
            (sf, "Starfield, RTX 4070 Laptop 8 GB: one lower", Pc("NVIDIA GeForce RTX 4070 Laptop GPU", 8, I13, 24, 31.7), "2/3"),
            (sf, "Starfield, RX 6800M 12 GB: a laptop card", Pc("AMD Radeon RX 6800M", 12, "AMD Ryzen 9 5900HX with Radeon Graphics", 16, 15.4), "2/2"),
            (sf, "Starfield, 6 GB: less than the game asks for", Pc("NVIDIA GeForce RTX 2060", 6, I13, 24, 31.7), "1/1 below game"),
            (gta, "GTA V, an 8-thread i7 of 2013 is old", Pc("NVIDIA GeForce RTX 3060", 12, "Intel(R) Core(TM) i7-4770 CPU @ 3.40GHz", 8, 15.9), "3/1"),
            (gta, "GTA V, i5-9600K", Pc("NVIDIA GeForce RTX 3060", 12, "Intel(R) Core(TM) i5-9600K CPU @ 3.70GHz", 6, 15.9), "3/2"),
            (gta, "GTA V, Ryzen 5 3600", Pc("AMD Radeon RX 6600 XT", 8, "AMD Ryzen 5 3600 6-Core Processor", 12, 31.9), "2/2"),
            (gta, "GTA V, Ryzen 7 5800X", Pc("AMD Radeon RX 6700 XT", 12, "AMD Ryzen 7 5800X 8-Core Processor", 16, 31.9), "3/3"),
            (gta, "GTA V, i7-1165G7 is the 11th", Pc("NVIDIA GeForce MX450", 2, "11th Gen Intel(R) Core(TM) i7-1165G7 @ 2.80GHz", 8, 15.8), "1/1 guessed below game"),
            (f4, "a card that is not in the table: never above the middle", Pc("NVIDIA GeForce RTX 9090", 48, I13, 24, 63.8), "2/2 guessed"),
            (f4, "built-in graphics: the lightest", Pc("Intel(R) Arc(TM) 140V GPU (16GB)", 16, "Intel(R) Core(TM) Ultra 7 258V", 8, 31.5), "1/2"),
            (f4, "no card read", Pc("", 0, I13, 24, 31.7), "unknown"), (f4, "no processor read", Pc("NVIDIA GeForce RTX 3070", 8, "", 0, 31.7), "unknown"),
        }) T.Is("pm4 " + name, Fit(l, h), want);
        // 8 GB is the least in every game; with less a warning and the lightest set, nothing is forbidden
        foreach (var id in Lists.Append("neon-nights").Append("gta5"))
        {
            var l = File_(id);
            var six = PcMatch.Of(Pc("NVIDIA GeForce RTX 2060", 6, I13, 24, 31.7), l, null);
            var eight = PcMatch.Of(Pc("NVIDIA GeForce RTX 3070", 7.99, I13, 24, 31.7), l, null);
            T.True($"pm4b {id}: 6 GB is warned about and gets the lightest set, 8 GB is not", six is { Known: true, G: 1, P: 1 } && (six.Below || six.BelowGame) && !eight.Below && !eight.BelowGame && eight.P > 1, $"{six} {eight}");
        }
        var two = Pc("NVIDIA GeForce RTX 3060 Laptop GPU", 6, I13, 24, 16);
        two.Cards.Add(new("NVIDIA GeForce RTX 3060 Laptop GPU", 6, false)); two.Cards.Add(new("Intel(R) UHD Graphics", 0.1, true));
        T.True("pm5 a dedicated card and the built-in graphics: no question", !PcMatch.AskCard(two));
        two.Cards.Add(new("AMD Radeon RX 7800 XT", 16, false));
        T.True("pm5b two dedicated cards: the player is asked", PcMatch.AskCard(two));
        T.True("pm6 a table of a newer kind is not read", PcMatch.Parse(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "fallout4-levels.json")).Replace("\"schema\": 1", "\"schema\": 2"), "fallout4") == null);
        T.True("pm6b no table, no button", PcMatch.Load("witcher3") == null && PcMatch.Ready("witcher3") == null);
        foreach (var id in Lists.Append("gta5"))
        {
            var text = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", id + "-levels.json"));
            T.True($"pm6c {id}: names and numbers only, no notes of ours", !System.Text.RegularExpressions.Regex.IsMatch(text, @"C:\\|OneDrive|чат|Funky \d|замер|оценка|nexus:|МБ"));
        }
    }

    private static string On(IReadOnlyDictionary<string, bool> d) => string.Join("|", d.Where(x => x.Value).Select(x => x.Key).OrderBy(x => x, StringComparer.OrdinalIgnoreCase));

    private static Modlist M(string data, string id)
    {
        var src = Catalog.Find(id);
        return new Modlist
        {
            Id = id, Game = id == "fallout4" ? "Fallout 4" : id == "starfield" ? "Starfield" : "Cyberpunk 2077", Installer = "nexus", Version = src?.Version ?? "9.9.9", Title = id, GameExe = "no-such-game-" + id + ".exe",
            DefaultInstallDir = Path.Combine(data, "match", id),
        };
    }

    private static void Check(string id, PcMatch.Model model)
    {
        var full = model.Set(3, 3);
        var differ = model.Rows.Where(r => full[r.Folder] != r.DefaultOn).Select(r => r.Folder).ToList();
        T.Is($"pm10 {id}: the highest steps are Funky's modlist, nothing else", string.Join(", ", differ.Take(6)), "");
        if (!id.Contains(' ')) // the full list: a mod without a switch of its own (a preset, our service folder) may be in the table, a heavy one may not
        {
            var dir = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons");
            var lists = string.Concat(Directory.GetFiles(dir, id + "-*.json").Where(f => !f.EndsWith("-levels.json") && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), $"^{id}-(main|high|heavy|adult|upscaling)\\.json$")).Select(File.ReadAllText));
            T.Is($"pm10b {id}: every mod of the table is a mod of the lists", string.Join(", ", model.Data.Mods.Keys.Where(k => !lists.Contains(System.Text.Json.JsonSerializer.Serialize(k, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))).Take(8)), "");
            T.Is($"pm10c {id}: every mod above step 1 has a switch", string.Join(", ", model.Data.Mods.Where(x => (x.Value.G > 1 || x.Value.P > 1) && !model.Known.Contains(x.Key)).Select(x => x.Key).Take(8)), "");
        }
        var bad = new List<string>(); var sizes = new List<string>();
        for (var g = 1; g <= 3; g++)
            for (var p = 1; p <= 3; p++)
            {
                var on = model.Set(g, p);
                sizes.Add($"{g}/{p} {on.Count(x => x.Value)}");
                foreach (var r in model.Rows.Where(r => on[r.Folder]))
                {
                    foreach (var n in model.Rules.Needs(r.Folder).Where(model.Known.Contains)) if (!on[n]) bad.Add($"{g}/{p} {r.Folder} needs {n}");
                    if (!r.Locked && !r.Auto && r.DefaultOn && (model.LevelOf(r.Folder).G > g || model.LevelOf(r.Folder).P > p)) bad.Add($"{g}/{p} {r.Folder} is too heavy");
                    if (!full[r.Folder] && !r.Auto) bad.Add($"{g}/{p} {r.Folder} is not in Funky's modlist");
                }
                bad.AddRange(model.Rows.Where(r => r.Locked && r.On && !on[r.Folder]).Select(r => $"{g}/{p} required {r.Folder} is off"));
                foreach (var (patch, with) in model.Rules.AllAuto.Where(a => model.Known.Contains(a.Patch)))
                    if (on[patch] != with.All(w => on.TryGetValue(w, out var v) && v)) bad.Add($"{g}/{p} patch {patch}");
                if (g < 3 && model.Set(g + 1, p).Count(x => x.Value) < on.Count(x => x.Value) || p < 3 && model.Set(g, p + 1).Count(x => x.Value) < on.Count(x => x.Value)) bad.Add($"{g}/{p} a stronger PC gets less");
                foreach (var r in model.Rows.Where(r => r.DefaultOn && !on[r.Folder])) if (Loc.T(model.Reason(r.Folder, g, p, on)).StartsWith("match.")) bad.Add("no reason text");
            }
        T.Is($"pm11 {id}: all 9 combinations: needs on, required on, nothing too heavy, a stronger PC never gets less", string.Join(" ; ", bad.Distinct().Take(6)), "", true, string.Join(", ", sizes));
    }

    private static void Sets(string data, string id)
    {
        var s = new Settings(); var m = M(data, id);
        var model = PcMatch.For(s, m)!;
        T.True($"pm9 {id}: there is a table", model != null);
        Check(id, model!);
        // the reason and the columns come from one table, in this window and in the mod list
        var items = ModChoices.Items(s, m).ToDictionary(i => i.Folder, i => i.Load, StringComparer.OrdinalIgnoreCase);
        foreach (var g in new[] { 1, 3 })
        {
            var straight = Views.PcMatchWindow.Straight(model!, new PcMatch.Fit(g, g, true));
            T.True($"pm12b {id}: at once at step {g}: the same set as the window's, Funky's modlist only at the top, nothing above it", straight.IsFull(model!) == (g == 3)
                && straight.On.Count(x => x.Value) == model!.Set(g, g).Count(x => x.Value) && !model.Rows.Any(r => straight.On[r.Folder] && !r.DefaultOn && !r.Auto)
                && Views.PcMatchSheets.Result.For(model, new PcMatch.Record { Level = straight.Level }, straight.On) is var said && said.Full == (g == 3) && said.On <= said.Of && !said.Text.Contains('{'));
        }
        if (id == "starfield") // on in his build, so it stays on with 12 GB, whatever the screen
            T.True("pm12c starfield: the 8K planets stay with an RTX 4080 Laptop, 12 GB", PcMatch.Gpu("NVIDIA GeForce RTX 4080 Laptop GPU", 12, model!.Data.Gpu).Step is var step && model.Set(step, 3)["High-Resolution Planet Textures"]);
        T.Is($"pm13 {id}: the load columns are the table's, the same in both windows", string.Join(", ", model!.Rows.Where(r => PcMatch.Shown(model.Data, r.Folder) is { } l && (r.Load != l || items[r.Folder] != l)).Select(r => r.Folder).Take(5)), "");
        var low = model.Set(1, 1);
        T.Is($"pm13b {id}: no \"puts load on\" next to a low column", string.Join(", ", model.Rows.Where(r => r.DefaultOn && !low[r.Folder]).Where(r => model.Reason(r.Folder, 1, 1, low) switch
            { "match.why.gpu" or "match.why.vram" => r.Load.Gpu < 1, "match.why.cpu" => r.Load.Cpu < 1, "match.why.ram" => r.Load.Ram < 1, _ => false }).Select(r => r.Folder).Take(5)), "");
        if (id == "starfield") // we 28.12: 375/380/380; 378/385/387; 379/386/388 with our two service folders, which are no rows here
            T.Is("pm12 starfield: mods on for graphics 1-3 by processor 1-3, as the chat counted, less our two service folders", string.Join("; ", new[] { 1, 2, 3 }.Select(g => string.Join("/", new[] { 1, 2, 3 }.Select(p => { var on = model!.Set(g, p); return model.Counted(on).Count(r => on[r.Folder]); })))), "371/376/376; 374/381/383; 375/382/384"); // 0.2.3: two mods out (Plugins.txt Enabler, Simple Ship Crew Command Skill)
        s.AdultAnswer = "none";
        Check(id + " without 18+", PcMatch.For(s, m)!);
    }

    private static string Choice(Settings s, string id) => s.ModChoices.TryGetValue(id, out var c) ? string.Join("|", c.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value)) : "none";

    private static void NewPlayer(string data, string id)
    {
        var s = new Settings(); var m = M(Path.Combine(data, "new"), id);
        s.ModChoices.Clear();
        var model = PcMatch.For(s, m)!;
        var set = model.Set(1, 1);
        PcMatch.Apply(s, m, 1, set, set, "funky", draft: false);
        var now = ModChoices.Items(s, m).ToDictionary(i => i.Folder, i => i.On);
        T.Is($"pm20 {id}: a new player: the choice is the set", string.Join(", ", model.Rows.Where(r => now[r.Folder] != set[r.Folder]).Select(r => r.Folder)), "");
        var want = ModChoices.Filter(s, m);
        var heavy = Addons.All(id).SelectMany(a => a.Mods).FirstOrDefault(x => model.LevelOf(x.ModFolder).G > 1 && set.TryGetValue(x.ModFolder, out var v) && !v);
        T.True($"pm20b {id}: what is off is not downloaded", heavy != null && !want(heavy));
        // the player's own switches are known and kept by the next match
        var flip = model.Rows.First(r => !r.Locked && !r.Auto && r.DefaultOn && !set[r.Folder] && model.Rules.Needs(r.Folder).Count == 0).Folder;
        ModChoices.Save(s, m, now.Select(x => (x.Key, x.Key == flip || x.Value)));
        var again = PcMatch.For(s, m)!;
        var mine = PcMatch.Mine(PcMatch.Get(s, id)!, again.Rows.ToDictionary(r => r.Folder, r => r.On), again);
        T.Is($"pm21 {id}: \"changed by you\"", string.Join(",", mine.Keys), flip);
        T.True($"pm21b {id}: the next match keeps it", again.With(again.Set(2, 1), mine)[flip]);
        T.True($"pm22 {id}: \"Restore as before\" is there before the install, not after it", PcMatch.CanUndo(s, id, false) && !PcMatch.CanUndo(s, id, true));
        T.Is($"pm22b {id}: ...and gives back Funky's modlist", PcMatch.Undo(s, m, id) + " " + Choice(s, id) + " " + s.PcMatch.Count, "funky none 0");
        // an own set before it comes back to the letter
        ModChoices.Save(s, m, model.Rows.Select((r, i) => (r.Folder, i % 3 != 0 && r.On)));
        var own = Choice(s, id);
        PcMatch.Apply(s, m, 1, set, set, "custom", draft: false);
        var reread = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(s))!; // the launcher restarted
        T.Is($"pm23 {id}: an own set comes back to the letter, after a restart too", PcMatch.Undo(reread, m, id) + " " + (Choice(reread, id) == own), "custom True");
    }

    private static string Snap(string dir) => string.Join("\n", Directory.GetFiles(dir, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal)
        .Where(f => Path.GetFileName(f) is not (SeparateBuild.StateName or Settings.FolderStateName)).Select(f => f + " " + Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(f)))));

    private static string Profile(Settings s, Modlist m, bool plugins = true)
    {
        var dir = Mo2Profile.ProfileDir(s, m);
        return string.Join("\n--\n", (plugins ? new[] { "modlist.txt", "plugins.txt", "loadorder.txt" } : ["modlist.txt"]).Select(f => Path.Combine(dir, f)).Where(File.Exists).Select(File.ReadAllText));
    }

    /// <summary>A throwaway "installed" modlist: Mod Organizer's marker, every wanted mod's folder with its (empty) plugins, the profile written.</summary>
    private static (Settings S, Modlist M) Make(string data, string id)
    {
        var m = M(data, id);
        var s = new Settings { };
        s.ModlistLang[id] = "en";
        var dir = m.DefaultInstallDir;
        Directory.CreateDirectory(dir);
        s.InstallDirs[id] = dir;
        File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
        foreach (var x in Addons.All(id).Where(a => a.AddonId != Addons.Russian(id)?.AddonId).SelectMany(a => a.Mods).Where(x => x.ModFolder.Length > 0))
        {
            var d = Path.Combine(dir, "mods", x.ModFolder);
            Directory.CreateDirectory(d);
            foreach (var p in x.Plugins) File.WriteAllText(Path.Combine(d, p), "");
        }
        s.MarkInstalled(m, dir, m.Version, notify: false);
        ModChoices.Save(s, m, ModChoices.Items(s, m).Select(i => (i.Folder, i.On)));
        return (s, m);
    }

    private static void Installed(string data, string id)
    {
        var (s, m) = Make(Path.Combine(data, "inst"), id);
        var model = PcMatch.For(s, m)!;
        var now = model.Rows.ToDictionary(r => r.Folder, r => r.On);
        var before = Profile(s, m); var choice = Choice(s, id);
        T.True($"pm30 {id}: the throwaway install has a profile", before.Contains("+") && before.Length > 1000);
        var (off, stay) = model.Lighten(now, 1, 1);
        T.True($"pm31 {id}: an installed modlist: some mods go, some stay", off.Count > 0 && stay.Count > 0, $"off {off.Count}, stay {stay.Count}");
        T.Is($"pm31b {id}: only mods marked for it go", string.Join(", ", off.Where(f => !model.LevelOf(f).Safe)), "");
        var after = new Dictionary<string, bool>(now); foreach (var f in off) after[f] = false;
        T.Is($"pm31c {id}: nothing that stays needs one that goes", string.Join(", ", model.Rows.Where(r => after[r.Folder] && model.Rules.Needs(r.Folder).Any(n => after.TryGetValue(n, out var v) && !v)).Select(r => r.Folder)), "");
        var mods = Directory.GetDirectories(Path.Combine(m.DefaultInstallDir, "mods")).Length;
        PcMatch.Lighten(s, m, off, "current");
        var lines = File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt"));
        var was = before.Split("\n--\n")[0].Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var changed = was.Where(l => l.StartsWith('+')).Except(lines.Where(l => l.StartsWith('+'))).Select(l => l[1..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        T.Is($"pm32 {id}: exactly these went off in the profile", string.Join(" | ", off.Where(f => !changed.Contains(f)).Concat(changed.Where(c => !off.Contains(c, StringComparer.OrdinalIgnoreCase)))), "");
        T.Is($"pm32b {id}: nothing went on", string.Join(" | ", lines.Where(l => l.StartsWith('+')).Except(was.Where(l => l.StartsWith('+')))), "");
        T.Is($"pm32c {id}: every file stays on the disk", Directory.GetDirectories(Path.Combine(m.DefaultInstallDir, "mods")).Length, mods);
        T.Is($"pm33 {id}: a second time there is nothing more to take off", PcMatch.For(s, m)!.Lighten(PcMatch.For(s, m)!.Rows.ToDictionary(r => r.Folder, r => r.On), 1, 1).Off.Count, 0);
        T.True($"pm34 {id}: \"Restore as before\" is there", PcMatch.CanUndo(s, id, true));
        PcMatch.Undo(s, m, id);
        T.True($"pm34b {id}: the choice and the profile are as before, byte for byte", Choice(s, id) == choice && Profile(s, m) == before && s.PcMatch.Count == 0);
    }

    private static void NextToCurrent(string data, string id)
    {
        var (s, m) = Make(Path.Combine(data, "side"), id);
        var snap = Snap(m.DefaultInstallDir); var choice = Choice(s, id);
        var model = PcMatch.For(s, m)!;
        var set = model.Set(2, 1);
        PcMatch.Apply(s, m, 2, set, set, "current", draft: true);
        T.True($"pm40 {id}: a set for a new build: the installed one keeps its choice, its folder is as it was", Choice(s, id) == choice && Snap(m.DefaultInstallDir) == snap);
        T.True($"pm40b {id}: it waits for \"Build it yourself\"", On(s.CustomDraft[id]) == On(set) && PcMatch.CanUndo(s, PcMatch.DraftKey(m), true));
        PcMatch.Undo(s, m, PcMatch.DraftKey(m));
        T.True($"pm41 {id}: \"Restore as before\" drops it", !s.CustomDraft.ContainsKey(id) && s.PcMatch.Count == 0);
        PcMatch.Apply(s, m, 2, set, set, "current", draft: true);
        var start = Views.SetupView.CustomStart(s, m);
        s.CustomDraft.Remove(id);
        var dir = SeparateBuild.NewDir(s, m, SeparateBuild.Custom);
        SeparateBuild.Begin(s, m, SeparateBuild.Custom, dir, start);
        var got = ModChoices.Items(s, m).ToDictionary(i => i.Folder, i => i.On);
        T.Is($"pm42 {id}: the new build installs exactly the set", string.Join(", ", model.Rows.Where(r => got[r.Folder] != set[r.Folder]).Select(r => r.Folder).Take(5)), "");
        T.True($"pm42b {id}: it knows its set; no way back that would switch mods off in a started game", PcMatch.Get(s, id)?.Level == 2 && !PcMatch.CanUndo(s, id, true) && PcMatch.Get(s, PcMatch.DraftKey(m)) == null);
        SeparateBuild.Back(s, m);
        T.True($"pm43 {id}: back on the player's build: its choice, no set, every file as it was", s.InstallDir(m) == m.DefaultInstallDir && Choice(s, id) == choice && PcMatch.Get(s, id) == null && Snap(m.DefaultInstallDir) == snap);
        // cancelled at the question about space, then CONTINUE: the set is not lost
        T.True($"pm44 {id}: after a cancel the install is CONTINUE into the same folder", SeparateBuild.Started(s, m, SeparateBuild.Custom) && SeparateBuild.NewDir(s, m, SeparateBuild.Custom) == dir);
        SeparateBuild.Begin(s, m, SeparateBuild.Custom, dir, null);
        got = ModChoices.Items(s, m).ToDictionary(i => i.Folder, i => i.On);
        T.Is($"pm44b {id}: ...with the same set", string.Join(", ", model.Rows.Where(r => got[r.Folder] != set[r.Folder]).Select(r => r.Folder).Take(5)), "");
        T.True($"pm44c {id}: ...and it still knows its set", PcMatch.Get(s, id)?.Level == 2);
        SeparateBuild.Back(s, m);
    }

    private static void Gta(string data)
    {
        var game = Path.Combine(data, "match-gta"); Directory.CreateDirectory(game);
        var s = new Settings();
        var model = PcMatch.ForGta(s, game)!;
        T.True("pm50 GTA V: there is a table", model != null);
        // the table also names the mods for NaturalVision and the other variant of a mod: they are no rows of a game without it
        var rows = model!.Known;
        var full = model.Set(3, 3);
        T.Is("pm51 GTA V: the highest steps are Funky's modlist", string.Join(", ", model.Rows.Where(r => full[r.Folder] != r.DefaultOn).Select(r => r.Folder)), "", true, $"{full.Count(x => x.Value)} of {rows.Count}");
        var bad = new List<string>();
        for (var g = 1; g <= 3; g++) for (var p = 1; p <= 3; p++)
        {
            var on = model.Set(g, p);
            foreach (var r in model.Rows.Where(r => on[r.Folder])) foreach (var n in model.Rules.Needs(r.Folder)) if (!on[n]) bad.Add($"{g}/{p} {r.Folder} needs {n}");
            bad.AddRange(model.Rows.Where(r => r.Locked && !on[r.Folder]).Select(r => $"{g}/{p} {r.Folder} required"));
        }
        T.Is("pm52 GTA V: all 9 combinations hold together", string.Join("; ", bad), "");
        var weak = model.Set(1, 1);
        T.Is("pm53 GTA V: the weakest PC goes without these", string.Join(", ", model.Rows.Where(r => r.DefaultOn && !weak[r.Folder]).Select(r => r.Folder)), "Dispatch V FEAR Edition, Satellite Map");
        // the player sees "Recommended", "Funky's modlist", "Build it yourself", "Current" and no names of levels
        var named = new System.Text.RegularExpressions.Regex("лёгк(ий|ого|ому) |«лёгк|сбалансированн(ый|ого)»? набор|«сбалансир|«максимальн|набор(а|ы)? пол(е|ё)гче|уровн|light(est)? set|“light|“balanced|“maximum|levels?\\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var lang = Loc.Lang;
        try
        {
            foreach (var l in new[] { "ru", "en" })
            {
                Loc.Set(l);
                T.Is($"pm53c {l}: no text of the matching names a level", string.Join(", ", Loc.Keys().Where(k => k.StartsWith("match.") && named.IsMatch(Loc.T(k)))), "");
                var r3 = new PcMatch.Record { Level = 1, Set = weak };
                T.True($"pm53d {l}: the card's text has no gaps", new[] { Views.PcMatchSheets.RecommendText(null, null, 0), Views.PcMatchSheets.RecommendText(r3, null, 2), Views.PcMatchSheets.RecommendText(r3, Views.PcMatchSheets.Result.For(model, r3, weak), 1) }
                    .All(x => x.Length > 10 && !x.Contains('{') && !x.Contains("match.")));
                T.True($"pm53e {l}: the number of mods stays on one line with its word", System.Text.RegularExpressions.Regex.IsMatch(Views.PcMatchSheets.Result.For(model, r3, weak).Text, "\\d\u00A0(мод|mod)"));
            }
        }
        finally { Loc.Set(lang); }
        T.Is("pm53b GTA V: step 2 is already everything: \"Maximum\"", model.Shown(2, 2), 3);
        GtaInstallService.CustomChoices(s)["Urban Car Pack"] = true;
        var own = Choice(s, GtaInstallService.CustomKey);
        PcMatch.ApplyGta(s, 1, weak, weak, "funky", installed: false);
        var packs = new[] { "main", "high", "heavy" }.Select(GtaInstallService.LoadPack).Where(p => p != null).Cast<GtaInstallService.Pack>().ToList();
        var filter = GtaInstallService.CustomFilter(GtaInstallService.LoadCustom()!, GtaInstallService.CustomChoices(s), false, packs);
        var mods = packs.SelectMany(p => p.Mods).GroupBy(x => x.Id).Select(g => g.First()).ToList();
        T.Is("pm54 GTA V: \"Build it yourself\" installs exactly the set", string.Join(", ", model.Rows.Where(r => filter(mods.First(x => x.Id == r.Folder)) != weak[r.Folder]).Select(r => r.Folder)), "");
        T.Is("pm55 GTA V: \"Restore as before\"", PcMatch.Undo(s, new Modlist { Id = "gta5" }, GtaInstallService.CustomKey) + " " + (Choice(s, GtaInstallService.CustomKey) == own), "funky True");
        // "Recommended" twice, then "Build it yourself": the player's own set is back; with none before, only the required mods
        PcMatch.ApplyGta(s, 1, weak, weak, "custom", installed: false);
        PcMatch.ApplyGta(s, 3, full, full, "custom", installed: false);
        T.True("pm56 GTA V: from \"Recommended\" to \"Build it yourself\": the own set is back", PcMatch.Leave(s, new Modlist { Id = "gta5" }, GtaInstallService.CustomKey)
            && Choice(s, GtaInstallService.CustomKey) == own && PcMatch.Get(s, GtaInstallService.CustomKey) == null);
        GtaInstallService.CustomChoices(s).Clear();
        PcMatch.ApplyGta(s, 1, weak, weak, "funky", installed: false);
        T.True("pm57 GTA V: ...with no own set nothing is left of the matched one", !PcMatch.Leave(s, new Modlist { Id = "gta5" }, GtaInstallService.CustomKey) && GtaInstallService.CustomChoices(s).Count == 0);
    }
}
