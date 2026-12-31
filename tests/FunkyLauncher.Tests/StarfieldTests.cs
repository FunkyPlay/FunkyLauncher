// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>the places where the GTA test found mistakes, checked for Starfield:
/// raw English errors, and steps that need files of mods that are not chosen. On the real lists of data/addons.</summary>
public static class StarfieldTests
{
    private static string Src(params string[] p) => File.ReadAllText(Path.Combine(new[] { BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher" }.Concat(p).ToArray()));

    public static void Run(string data)
    {
        Errors();
        var copied = new List<string>();
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), "starfield-*.json"))
        {
            var to = Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f));
            if (File.Exists(to)) continue;
            File.Copy(f, to); copied.Add(to);
        }
        try { Choices(data); EngineFixesIni(data); OwnMods(); }
        finally { foreach (var f in copied) File.Delete(f); }
    }

    /// <summary>bFixStarmapMenuDatabaseLocationCrash=0 in Starfield Engine Fixes' INI for
    /// everyone (with 1 game 1.16.244 crashes loading after death). Set at every profile write, the author's other lines stay;
    /// the mod reinstalled or updated (its INI back to 1) gets 0 again at the next write.</summary>
    /// <summary>11 own mods of Nova Nights
    /// in place of 40 authors' mods, as in the profile he tested; the files are the ones we named.</summary>
    private static void OwnMods()
    {
        var order = Addons.Order("starfield")!;
        var all = Addons.All("starfield").SelectMany(a => a.Mods).ToList();
        var files = new (string Mod, string File, string Sha)[]
        {
            ("Shipyard", "SFSE/Plugins/FunkyPlay_Shipyard.dll", "cfb01951"), ("Shipyard", "SFSE/Plugins/FunkyPlay_Shipyard.ini", "2ba5e7fd"),
            ("Comforts", "FunkyPlay_Comforts.esm", "053fe06e"), ("World", "FunkyPlay_World.esm", "5ba0d9dc"),
            ("Fast Exit", "SFSE/Plugins/FunkyPlay_FastExit.dll", "df27ce6b"), ("Fast Exit", "SFSE/Plugins/FunkyPlay_FastExit.ini", "a624728d"),
            ("High Priority", "SFSE/Plugins/FunkyPlay_HighPriority.dll", "288f8ab4"), ("High Priority", "SFSE/Plugins/FunkyPlay_HighPriority.ini", "39b5e031"),
            ("Economy", "FunkyPlay_Economy.esm", "4b44a366"), ("Food", "FunkyPlay_Food.esm", "5f6f70d7"),
            ("Combat", "FunkyPlay_Combat.esm", "31e390ba"), ("Combat", "FunkyPlay_Combat_SS.esm", "893f161f"), ("Life", "FunkyPlay_Life.esm", "f1c6b459"),
            ("Enemies", "FunkyPlay_Enemies.esm", "92ab76b5"), ("Enemies", "FunkyPlay_Enemies_SS.esm", "a9d79874"), ("Enemies", "FunkyPlay_Enemies_TA.esm", "0279838f"),
            ("Space Combat", "FunkyPlay_SpaceCombat.esm", "7022fda9"),
        };
        var names = files.Select(f => f.Mod).Distinct().ToList();
        var root = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons");
        static string Sha(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
        // an update keeps the player's values in the .ini of our own mods, whatever else the new file has
        var ik = Path.Combine(Path.GetTempPath(), "fl-ini-keep-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Path.Combine(ik, "old", "P")); Directory.CreateDirectory(Path.Combine(ik, "new", "P"));
        File.WriteAllText(Path.Combine(ik, "old", "P", "a.ini"), "; old note\r\n[A]\r\nX = 0\r\nGone=5\r\nY=1\r\n[B]\r\nX=7\r\n"); File.WriteAllText(Path.Combine(ik, "new", "P", "a.ini"), "; new note X=3\r\n[A]\r\nX=1\r\nY=1\r\nNew=2\r\n[B]\r\nX=1\r\n[C]\r\nX=1");
        File.WriteAllText(Path.Combine(ik, "old", "meta.ini"), "[General]\r\nmodid=1\r\n"); File.WriteAllText(Path.Combine(ik, "new", "meta.ini"), "[General]\r\nmodid=2\r\n");
        AddonService.KeepIniValues(Path.Combine(ik, "old"), Path.Combine(ik, "new"));
        T.Is("sf44 the player's values stay, the rest is the new file's", File.ReadAllText(Path.Combine(ik, "new", "P", "a.ini")).Replace("\r\n", "/"), "; new note X=3/[A]/X=0/Y=1/New=2/[B]/X=7/[C]/X=1");
        T.Is("sf44a MO2's own file is the new one", File.ReadAllLines(Path.Combine(ik, "new", "meta.ini"))[1], "modid=2");
        Directory.Delete(ik, true);
        var bad = new List<string>();
        foreach (var n in names)
        {
            var x = all.FirstOrDefault(m => m.ModFolder == "FunkyPlay - " + n);
            if (x == null) { bad.Add(n + ": not in the list"); continue; }
            var f = Path.Combine(root, x.Embedded.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(f)) { bad.Add(n + ": no file in the launcher"); continue; }
            var bytes = File.ReadAllBytes(f);
            if (bytes.Length != x.Archive.Size || Sha(bytes) != x.Archive.Sha256) bad.Add(n + ": the list names another file");
            var want = files.Where(z => z.Mod == n).ToList();
            // every mod is an archive: its files, our licence and the note beside them
            if (x.Install.Type != "copyAll") bad.Add(n + ": not an archive with the licence");
            else
            {
                using var zip = System.IO.Compression.ZipFile.OpenRead(f);
                var got = zip.Entries.ToDictionary(e => e.FullName, e => { using var st = e.Open(); using var ms = new MemoryStream(); st.CopyTo(ms); return ms.ToArray(); });
                if (got.Count != want.Count + 2 || want.Any(z => !got.TryGetValue(z.File, out var h) || !Sha(h).StartsWith(z.Sha))) bad.Add(n + ": not the tested files (" + string.Join(", ", got.Keys) + ")");
                string Txt(string name) => got.TryGetValue(name, out var t) ? System.Text.Encoding.UTF8.GetString(t) : "";
                var lic = Txt("FunkyPlay-Starfield-mods-LICENSE.txt"); var note = Txt("FunkyPlay-Starfield-mods-README.txt");
                if (!lic.Contains("Copyright (C) 2026 Funky (FunkyPlay)") || !lic.Contains("not covered by the GPL license of Funky Launcher") || !lic.Contains("Game data inside the plugins belongs to Bethesda")
                    || !lic.Contains("Лицензия GPL лаунчера Funky Launcher на эти файлы не распространяется")) bad.Add(n + ": the licence is not Legal's text");
                if (!note.Contains("SFSE, installed separately") || !note.Contains("not affiliated with Bethesda") || !note.Contains("не связаны с Bethesda")) bad.Add(n + ": the note is not Legal's text");
                if (got.Keys.Any(k => k.Contains("sfse_loader", StringComparison.OrdinalIgnoreCase) || k.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) || k.Contains("README.md", StringComparison.OrdinalIgnoreCase)))
                    bad.Add(n + ": SFSE itself, debug files or the chat's notes inside");
            }
            var esm = want.Where(z => z.File.EndsWith(".esm")).Select(z => z.File).ToList();
            if (!x.Plugins.SequenceEqual(esm)) bad.Add(n + ": plugins " + string.Join(",", x.Plugins));
            if (esm.Count == 0 && !x.DependsOn.Any(d => d.StartsWith("Starfield Script Extender"))) bad.Add(n + ": a dll without SFSE named");
        }
        T.Is("sf40 the 11 own mods: in the list, the launcher carries the very files Funky tested, with our licence and note (25.12)", string.Join("; ", bad), "");
        var notices = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "licenses", "THIRD-PARTY-NOTICES.txt"));
        T.True("sf40b the same notice is in the launcher's licence file", notices.Contains("FunkyPlay mods for Starfield (inside Funky Launcher). Copyright (C) 2026 Funky (FunkyPlay).")
            && notices.Contains("FunkyPlay Shipyard, Comforts, World, Fast Exit, High Priority, Economy, Food,") && notices.Contains("Combat, Life, Enemies, Space Combat."));
        var plugins = new[] { "Comforts", "World", "Economy", "Food", "Combat", "Life", "Enemies", "SpaceCombat", "Enemies_TA", "Combat_SS", "Enemies_SS" }.Select(p => $"FunkyPlay_{p}.esm").ToList();
        T.Is("sf41 their plugins load after every mod of the build (the names plugins made on the player's PC come after them)", string.Join(" ", order.Plugins.TakeLast(11)), string.Join(" ", plugins));
        T.Is("sf41b the folders are the top of the order", string.Join("|", order.Modlist.Take(11)), string.Join("|", names.Select(n => "FunkyPlay - " + n)));
        T.True("sf41c the Shattered Space and Terran Armada parts only with their DLC", new[] { ("FunkyPlay_Combat_SS.esm", "SS"), ("FunkyPlay_Enemies_SS.esm", "SS"), ("FunkyPlay_Enemies_TA.esm", "TA") }
            .All(z => order.PluginsNeedDlc.TryGetValue(z.Item1, out var d) && d.SequenceEqual(new[] { z.Item2 })));
        var gone = new[] { "Easy Speech - Easy Speech", "Easy Digipick - Easy Digipick", "Richer Merchants", "Baka Quit Game Fix", "Starfield High Priority Launcher - SF High Priority Launcher",
            "Gluttony - Food and Drink Overhaul - Gluttony", "Stealth Overhaul", "Improved Combat AI", "Better NPCs", "El Jefe Space Combat AI", "No Cockpit Limit - Cockpit-Count-Mod-SFSE",
            "Grounded Enemies (Ai - No Sponges - Height Variations) - Grounded Enemies", "Better Explosives - An Explosive Overhaul - Better Explosives", "Better Explosives - An Explosive Overhaul - RU",
            "RU++ - Gluttony", "RU++ - GroundedEnemies", "RU++ - El Jefe Space Combat AI", "RU++ - BreatheWithoutBackpack", "RU++ - OutpostShipbuilderUnlocked", "RU++ - ScientificGorillaBetterGalbankShipLoot",
            "Plugins.txt Enabler - SFPTE-1_3 (SFSE-1_12_30)", "Simple Ship Crew Command Skill", "RU++ - x2357simplecommandskill" };
        // the lists the launcher does not read itself (the full list for "Build it yourself" data, the Russian text folders) too
        var rawLists = new HashSet<string>();
        using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "starfield-order.json"))))
            foreach (var key in new[] { "ruTexts", "modlistFull" })
                foreach (var e in doc.RootElement.GetProperty(key).EnumerateArray()) rawLists.Add(e.GetString() ?? "");
        T.Is("sf42 the authors' mods they stand for are in no list and no order", string.Join(", ", gone.Where(g => all.Any(x => x.ModFolder == g) || order.Modlist.Contains(g) || rawLists.Contains(g))), "");
        T.Is("sf42b ...and each is switched off in a build that had it (dropped)", string.Join(", ", gone.Where(g => !order.Dropped.Contains(g))), "");
        T.Is("sf42c 50 folders left: 42 mods, 7 Russian text folders, 1 translation (28.12: Plugins.txt Enabler, Simple Ship Crew Command Skill and its text)", order.Dropped.Count, 6 + 50);
        var gonePlugins = new[] { "Gluttony.esm", "GroundedEnemies.esm", "GroundedEnemiesSS.esm", "GroundedEnemiesTA.esm", "Better Explosives.esm", "Stealth Overhaul.esm", "Richer Merchants.esm", "RD_Varuun_SS_AI_Overhaul.esm", "BetterNPCs.esm" };
        T.Is("sf42d none of their plugins is in the order or asked for by a mod that stays", string.Join(", ", gonePlugins.Where(p => order.Plugins.Contains(p, StringComparer.OrdinalIgnoreCase)
            || all.Any(x => x.Plugins.Contains(p, StringComparer.OrdinalIgnoreCase)) || order.PluginsNeedDlc.Keys.Contains(p, StringComparer.OrdinalIgnoreCase))), "");
        T.True("sf42e no Russian text delta is asked for a mod that left", Addons.RuDeltas("starfield") is { } rd && !rd.Files.Any(f => gone.Contains(f.ModFolder)));
        T.True("sf43 what the chat said stays does stay (24.12)", new[] { "Improved Follower Behavior", "Gun Kata", "Shotgunner" }.All(k => all.Any(x => x.ModFolder.Contains(k, StringComparison.OrdinalIgnoreCase))),
            string.Join(", ", new[] { "Improved Follower Behavior", "Gun Kata", "Shotgunner" }.Where(k => !all.Any(x => x.ModFolder.Contains(k, StringComparison.OrdinalIgnoreCase)))));
    }

    private static void EngineFixesIni(string data)
    {
        const string Folder = "Starfield Engine Fixes - SFSE - Starfield Engine Fixes - Game version 1.16.244", Key = "bFixStarmapMenuDatabaseLocationCrash";
        var real = Addons.Order("starfield")!;
        var fp = real.FilePatches.SingleOrDefault(f => f.Key == Key);
        T.True("sf30 the Starfield order sets the Engine Fixes key to 0 in its INI", fp != null && fp.ModFolder == Folder
            && fp.File == "SFSE/Plugins/StarfieldEngineFixes.ini" && fp.Section == "Settings" && fp.Value == "0" && string.IsNullOrEmpty(fp.OnlyWith));
        T.True("sf30b ...and the mod is in the modlist under that folder", real.Modlist.Contains(Folder));
        if (fp == null) return;
        var m = new Modlist { Id = "tsef", Game = "Starfield", Installer = "nexus", Mo2IniName = "StarfieldCustom.ini", DefaultInstallDir = Path.Combine(data, "tsef") };
        if (Directory.Exists(m.DefaultInstallDir)) Held.DeleteDir(m.DefaultInstallDir, true);
        var order = new ModOrder { ModlistId = "tsef", Modlist = new() { Folder }, FilePatches = new() { fp } };
        var ini = Path.Combine(m.DefaultInstallDir, "mods", Folder, "SFSE", "Plugins", "StarfieldEngineFixes.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
        // the author's lines around it, as in Starfield Engine Fixes 22.0
        var author = new[] { "[Settings]", "bFixPlayerElevationInThirdPersonSightedWeaponAnim=1", Key + "=1", "bFixActorRotation=1", "", "[Other]", Key + "=1" };
        File.WriteAllLines(ini, author);
        var s = new Settings();
        Mo2Profile.Write(s, m, order, full: true);
        var after = author.ToArray(); after[2] = Key + "=0";
        T.Is("sf31 after the profile is written: 0 in [Settings], every other line as the author's", string.Join("|", File.ReadAllLines(ini)), string.Join("|", after));
        File.WriteAllLines(ini, author);
        Mo2Profile.Write(s, m, order, full: true);
        T.Is("sf31b the mod reinstalled or updated (1 again): the next write puts 0 back", string.Join("|", File.ReadAllLines(ini)), string.Join("|", after));
        Mo2Profile.Write(s, m, order, full: true);
        T.Is("sf31c written once more: nothing else changes", string.Join("|", File.ReadAllLines(ini)), string.Join("|", after));
        Held.DeleteDir(m.DefaultInstallDir, true);
    }

    private static void Errors()
    {
        var was = Loc.Lang;
        try
        {
            foreach (var lang in new[] { "ru", "en" })
            {
                Loc.Set(lang);
                var held = new IOException("The process cannot access the file", unchecked((int)0x80070020));
                T.Is($"sf1 {lang} a held file", PlayerError.Mod("X", held), Loc.F("addon.err.unpack", "X", Loc.T("err.reason.held")));
                T.Is($"sf2 {lang} a full disk", PlayerError.Reason(new IOException("disk", unchecked((int)0x80070070))), Loc.T("err.reason.disk"));
                T.Is($"sf3 {lang} no right to write", PlayerError.Reason(new UnauthorizedAccessException("Access denied")), Loc.T("err.reason.denied"));
                T.Is($"sf4 {lang} a technical error", PlayerError.Mod("X", new InvalidDataException("unmapped link 0000")), Loc.F("addon.err.unpack", "X", Loc.T("err.reason.report")));
                T.Is($"sf5 {lang} a file the archive does not have: its name only", PlayerError.Mod("X", new NotInArchive("*/Data/a.esm")), Loc.F("gta.err.missing", "X", "a.esm"));
                T.Is($"sf6 {lang} our own text goes through as it is", PlayerError.Say(new PlayerError(Loc.T("addon.err.mo2"))), Loc.T("addon.err.mo2"));
                T.Is($"sf7 {lang} a download that stopped answering", PlayerError.Say(new IOException("no data for 60 s")), Loc.T("net.noanswer"));
                T.Is($"sf8 {lang} anything else", PlayerError.Say(new InvalidOperationException("no kept version")), Loc.F("err.action", Loc.T("err.reason.report")));
            }
        }
        finally { Loc.Set(was); }
        // no raw exception text on the install, the mod list, the PLAY and the GTA screens, nor in the install's error list
        var raw = new List<string>();
        foreach (var p in new[] { new[] { "Views", "SetupView.xaml.cs" }, new[] { "Views", "LibraryView.xaml.cs" }, new[] { "Views", "AddonWindow.cs" }, new[] { "Views", "ModsWindow.cs" },
                     new[] { "Views", "GtaWindow.cs" }, new[] { "Services", "AddonService.cs" }, new[] { "Services", "NexusInstallService.cs" } })
            foreach (var line in Src(p).Split('\n').Where(l => l.Contains("ex.Message")))
            {
                var rest = System.Text.RegularExpressions.Regex.Replace(line, @"AppLog\.Write\((?:[^()]|\([^()]*\))*\)", "");
                if (rest.Contains("ex.Message") && System.Text.RegularExpressions.Regex.IsMatch(rest, @"(Text \+?= |Dialog\.Show\(|rrors\.Add\(|Status\(|Loc\.F\()[^;]*ex\.Message")
                    && !rest.Contains("ReportSummary.Problem") && rest.Trim() != "ProgressText.Text = ex.Message;") // the last one: GameCheckException, our words
                    raw.Add(p[1] + ": " + rest.Trim());
            }
        T.Is("sf9 no raw exception text reaches the player on these screens", string.Join(" | ", raw.Take(5)), "");
    }

    private static void Choices(string data)
    {
        var m = BuildChoiceTests.CatalogLists().First(x => x.Id == "starfield");
        var mods = Addons.All("starfield").SelectMany(a => a.Mods).ToList();
        var made = mods.Where(x => !string.IsNullOrEmpty(x.Build)).ToList();
        T.True("sf10 the list has a mod made on the PC", made.Count > 0);
        Settings New(string dlc = "SS,TA", string age = "all")
        {
            var s = new Settings { AdultAnswer = age };
            s.ModlistLang["starfield"] = "ru";
            s.SetInstallDir(m, Path.Combine(data, "sf-none"));
            s.DlcOn["starfield"] = dlc.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            s.DlcMissing["starfield"] = new[] { "SS", "TA" }.Where(x => !dlc.Contains(x)).ToList();
            return s;
        }
        string Bad(Settings s)
        {
            var want = ModChoices.Filter(s, m);
            var on = mods.Where(want).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var bad = made.Where(x => on.Contains(x.ModFolder) && !on.Contains(x.BuildFrom!.ModFolder)).Select(x => x.ModFolder + " without " + x.BuildFrom!.ModFolder)
                .Concat(mods.Where(x => on.Contains(x.ModFolder) && !x.NeedsDlc.All(s.DlcOn["starfield"].Contains)).Select(x => x.ModFolder + " without its expansion")).ToList();
            if (s.NoAdult) bad.AddRange(mods.Where(x => x.Adult18 && on.Contains(x.ModFolder)).Select(x => x.ModFolder + " 18+"));
            return string.Join(", ", bad);
        }
        foreach (var dlc in new[] { "SS,TA", "SS", "TA", "" }) foreach (var age in new[] { "all", "none" })
            T.Is($"sf11 expansions [{dlc}], 18+ {age}: no step needs a mod left out", Bad(New(dlc, age)), "");
        var core = New();
        T.True("sf12 the required mods only can be chosen", ModChoices.CoreOnly(core, m) is { Count: > 0 });
        core.ModChoices["starfield"] = new(ModChoices.CoreOnly(New(), m)!, StringComparer.OrdinalIgnoreCase);
        T.Is("sf12b 'Build it yourself' with the required mods only", Bad(core), "");
        // every mod of the list switched off alone
        var alone = new List<string>();
        foreach (var x in mods.Where(x => made.Any(b => b.BuildFrom!.ModFolder == x.ModFolder || x.AutoWith.Count > 0)).Select(x => x.ModFolder).Concat(made.Select(x => x.BuildFrom!.ModFolder)).Distinct())
        {
            var s = New();
            s.ModChoices["starfield"] = new(StringComparer.OrdinalIgnoreCase) { [x] = false };
            if (Bad(s) is { Length: > 0 } b) alone.Add(x + ": " + b);
        }
        // Place Doors Yourself is off in Funky's modlist, the player can switch it on himself
        const string pdy = "Place Doors Yourself", patch = "Patch - SPE x Place Doors Yourself - Patch SBExPDY";
        var offs = New(); var w = ModChoices.Filter(offs, m);
        T.True("sf14 Place Doors Yourself and its patch are off by default", !mods.Where(x => x.ModFolder is pdy or patch).Any(w) && ModChoices.OffPlugins(offs, m).IsSupersetOf(new[] { "PlaceDoorsYourself.esm", "Patch-SPE-PDY.esm" }));
        var all = ModChoices.Items(offs, m).ToDictionary(i => i.Folder, i => i.On, StringComparer.OrdinalIgnoreCase);
        all[pdy] = true; ModRules.Of(m).Complete(all, all.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
        T.True("sf15 switched on in 'Build it yourself': the patch comes with it", all[patch]);
        offs.ModChoices["starfield"] = new(StringComparer.OrdinalIgnoreCase) { [pdy] = true, [patch] = all[patch] };
        var w2 = ModChoices.Filter(offs, m); var order = Addons.Order("starfield")!;
        T.True("sf15b both are put in, both plugins on and in their places of the order", mods.Where(x => x.ModFolder is pdy or patch).All(w2) && !ModChoices.OffPlugins(offs, m).Overlaps(new[] { "PlaceDoorsYourself.esm", "Patch-SPE-PDY.esm" })
            && order.Plugins.Contains("PlaceDoorsYourself.esm") && order.Plugins.Contains("Patch-SPE-PDY.esm") && order.PluginsOff.Count == 0);
        T.Is("sf13 the source of our mod switched off alone: our mod goes with it", string.Join(" | ", alone), "");
    }
}
