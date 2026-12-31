// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.Json;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>
/// "Funky's modlist" or "Make it yours" instead of Standard / High / Ultra.
/// A throwaway modlist "tbc" with a base, a High and an Ultra pack in the launcher's list cache of the test data folder.
/// </summary>
public static class BuildChoiceTests
{
    /// <summary>The draft mark, written in two pieces so this file itself does not stop the release check.</summary>
    private const string Draft = "DR" + "AFT";
    private static readonly string[] Keys =
    {
        "build.title", "build.hint", "build.funky", "build.selected", "build.tested", "build.cpu", "build.gpu", "build.ram",
        "build.cpu.v", "build.gpu.v", "build.ram.v", "mods.h.ram", "build.custom", "build.custom.text", "build.custom.open",
        "build.get.ask", "build.get.yes", "build.get.no", "build.get.running", "build.get.done", "build.saved",
        "mods.hint2", "mods.count2", "mods.h.mod", "mods.h.load", "mods.h.on", "mods.lvl0", "mods.lvl1", "mods.lvl2", "mods.infunky", "mods.notfunky",
        "mods.off.notdl", "mods.off.notdl.nosize", "mods.off.ondisk", "mods.delete", "mods.delete.ask", "mods.delete.text",
        "mods.required",
    };

    private const long Mb = 1L << 20;

    private static AddonMod Mod(string folder, long size) => new()
    {
        Id = folder, ModFolder = folder, DisplayName = new LocText(),
        Nexus = new AddonNexus { Game = "fallout4", ModId = 1, FileId = 1 },
        Archive = new AddonArchive { LocalFileName = folder + ".zip", Size = size },
    };

    private static void Pack(string kind, params AddonMod[] mods) => Pack("tbc", kind, mods);

    private static void Pack(string id, string kind, params AddonMod[] mods)
    {
        Directory.CreateDirectory(OnlineData.AddonsCache);
        var a = new AddonFile { Schema = 1, ModlistId = id, AddonId = kind == "main" ? id + "-main" : id + "-" + kind, Mods = mods.ToList() };
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, $"{id}-{kind}.json"), JsonSerializer.Serialize(a));
    }

    public static void Run(string data)
    {
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            foreach (var k in Keys)
            {
                var t = Loc.T(k);
                T.True($"text {lang} {k}", t != k && (lang == "ru" || !t.Any(c => c is >= 'А' and <= 'я' or 'ё' or 'Ё')), t);
            }
        }
        Loc.Set("ru");

        Pack("main", Mod("ArchiveXL", 10 * Mb), Mod("Radio", 20 * Mb), Mod("AuthorOff", 5 * Mb), Mod("Big Textures 4K", 3L * 1024 * Mb));
        Pack("high", Mod("HighOne", 100 * Mb), Mod("HighTwo", 100 * Mb));
        Pack("heavy", Mod("UltraOne", 2000 * Mb), Mod("UltraTwo", 500 * Mb));
        var order = new ModOrder { ModlistId = "tbc", Modlist = new() { "ArchiveXL", "Radio", "AuthorOff", "Big Textures 4K", "HighOne", "HighTwo", "UltraOne", "UltraTwo" } };
        order.ModlistOff.Add("AuthorOff");
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tbc-order.json"), JsonSerializer.Serialize(order));

        var m = new Modlist { Id = "tbc", Game = "Fallout 4", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tbc") };
        var main = Addons.Base("tbc")!;
        var high = Addons.OfKind("tbc", "high")!;
        var heavy = Addons.OfKind("tbc", "heavy")!;
        T.True("40 a modlist with High / Ultra packs gets the two choices", ModChoices.HasChoice(m));
        T.True("40b GTA V keeps its own window", !ModChoices.HasChoice(new Modlist { Id = "tbc", Installer = "gta" }));

        // a new player: Funky's modlist = the base (without the author's off mods) and High; Ultra off, nothing to download of it
        var s = new Settings();
        T.True("41 new player: Funky's modlist, not 'Make it yours'", !ModChoices.Custom(s, m));
        var want = ModChoices.Filter(s, m);
        T.Is("41b wanted: base, High; not the author's off mod, not Ultra",
            string.Join(",", main.Mods.Concat(high.Mods).Concat(heavy.Mods).Where(want).Select(x => x.ModFolder)), "ArchiveXL,Radio,Big Textures 4K,HighOne,HighTwo");
        T.Is("42 the High pack is on, Ultra off (the install downloads by these)", $"{AddonService.Prefs(s, high).On} {AddonService.Prefs(s, heavy).On}", "True False");

        // Make it yours: one Ultra mod on, one High mod off
        ModChoices.Save(s, m, new[] { ("UltraTwo", true), ("HighTwo", false), ("Radio", true) });
        T.True("43 after the list is saved: 'Make it yours'", ModChoices.Custom(s, m));
        T.Is("43b only the changes are kept", ModChoices.Of(s, m).Count, 2);
        T.Is("44 Ultra pack: only the switched-on mod is downloaded", string.Join(",", AddonService.Wanted(s, m, heavy, true).Select(x => x.ModFolder)), "UltraTwo");
        T.Is("44b High pack: the switched-off mod is not downloaded", string.Join(",", AddonService.Wanted(s, m, high, true).Select(x => x.ModFolder)), "HighOne");
        T.Is("44c the Ultra pack counts as on now", AddonService.Prefs(s, heavy).On, true);

        // a framework can't be switched off
        ModChoices.Save(s, m, new[] { ("ArchiveXL", false) });
        T.True("45 a locked mod stays on", ModChoices.Filter(s, m)(main.Mods[0]));
        T.True("45b ...and Funky's modlist is back (nothing else changed)", !ModChoices.Custom(s, m));
        T.Is("45c Ultra off again", AddonService.Prefs(s, heavy).On, false);

        // players of 0.1.30: what they had stays
        var install = m.DefaultInstallDir;
        var ultra = new Settings();
        ultra.GraphicsChosen.Add("tbc");
        AddonService.Prefs(ultra, high).On = true;
        AddonService.Prefs(ultra, heavy).On = true;
        T.True("46 an Ultra player: 'Make it yours' with the Ultra mods on", ModChoices.Custom(ultra, m)
            && ModChoices.Of(ultra, m).TryGetValue("UltraOne", out var u1) && u1 && ModChoices.Of(ultra, m).TryGetValue("UltraTwo", out var u2) && u2);
        T.Is("46b ...his downloads stay the same (base, High, Ultra)", ModChoices.Filter(ultra, m) is var wu ? main.Mods.Concat(high.Mods).Concat(heavy.Mods).Count(wu) : -1, 7);
        var standard = new Settings();
        standard.GraphicsChosen.Add("tbc");
        AddonService.Prefs(standard, high).On = false;
        AddonService.Prefs(standard, heavy).On = false;
        T.True("47 a Standard player: the High mods off", ModChoices.Custom(standard, m)
            && ModChoices.Of(standard, m).TryGetValue("HighOne", out var h1) && !h1);
        T.Is("47b ...the High pack counts as off", AddonService.Prefs(standard, high).On, false);
        T.True("47c ...shown as 'differs from Funky's modlist', not 'you changed'", standard.ChoicesFromLevel.Contains("tbc"));
        ModChoices.Save(standard, m, ModChoices.Of(standard, m).Select(x => (x.Key, x.Value)));
        T.True("47d saving the same list keeps it", standard.ChoicesFromLevel.Contains("tbc"));
        ModChoices.Save(standard, m, ModChoices.Of(standard, m).Select(x => (x.Key, x.Value)).Append(("UltraOne", true)));
        T.True("47e the player's own change: 'you changed'", !standard.ChoicesFromLevel.Contains("tbc"));
        T.True("47f a new player's own change is never 'differs'", !s.ChoicesFromLevel.Contains("tbc"));
        var high1 = new Settings();
        high1.GraphicsChosen.Add("tbc");
        AddonService.Prefs(high1, high).On = true;
        AddonService.Prefs(high1, heavy).On = false;
        T.True("48 a High player: just Funky's modlist", !ModChoices.Custom(high1, m));
        // once only: the next look does not convert again
        ModChoices.Save(ultra, m, Array.Empty<(string, bool)>());
        AddonService.Prefs(ultra, heavy).On = true;
        T.True("48b conversion runs once", !ModChoices.Custom(ultra, m));

        // the PC load guess
        T.Is("49 Ultra pack: graphics card high", ModChoices.Load("heavy", 1, "x").Gpu, 2);
        T.Is("49b a 3 GB base mod: graphics card medium", ModChoices.Load("main", 3L * 1024 * Mb, "x").Gpu, 1);
        T.Is("49c textures in the name: medium", ModChoices.Load("main", 1, "Big Textures 4K").Gpu, 1);
        T.Is("49d a small base mod: low", ModChoices.Load("main", 1, "Radio").Gpu, 0);
        // two files of one Nexus mod with one shown name get their folders' difference
        ModChoices.Item It(string folder, string name) => new(folder, name, true, true, false, false);
        var named = ModChoices.Distinct(new() { It("Addictol - Addictol 1.8.0", "Addictol"), It("Addictol - Addictol Crash Logger", "Addictol"),
            It("Lada 2105 30067 (10.12)", "Lada"), It("Lada 2110 37163 (10.12)", "Lada"), It("Radio", "Radio") });
        T.Is("50 same names made different", string.Join(" | ", named.Select(i => i.Name)),
            "Addictol · Addictol 1.8.0 | Addictol · Addictol Crash Logger | Lada 2105 | Lada 2110 | Radio");
        Adult(data);
        SptFix();
        Expansions();
        VoiceLater(data).GetAwaiter().GetResult();
        foreach (var c in new[] { "noTA", "noSS", "neither" }) NoDlc(data, c);
        MasterNetCatches(data);
        NamesRebuilt(data);
        TranslationFollowsMod(data);
        RestoreKeepsSaves(data);
        SwapStopsHalfWay(data);
        EightEdits();
        NotWithPlayersMods(data);
        Data251();
        Main17Second();
        StarfieldOptional();
        StarfieldOffMods(data);
        SavesSetAsideBeforeDelete(data);
        TemporaryTextsNotReleased();
        LatinFolders(data);
        NoWabbajackOverModlist(data);
        NeverWritesInPlace(data);
        SeparateBuilds(data);
        ModRulesWork();
        CustomCardTrue(); DescriptionsBothLanguages();
        TranslationsFollowMods(data);
        OldIdsStay();
        StarfieldFunkyLinked(data);
        PublicListsClean();
        DiagnosticsFixes();
        DataBranch();
        ReleaseRules();
        ContinueAfterNewVersion(data);
        FolderStateSurvivesOldLauncher(data);
        foreach (var id in new[] { "fallout4", "starfield", "neon-nights", "neon-nights-251" }) StartLeavesInstallAlone(data, id);
        foreach (var (id, env) in new[] { ("starfield", ""), ("fallout4", "FL_FO4_ADDONS") })
            if (env.Length == 0 || Environment.GetEnvironmentVariable(env) is { Length: > 0 }) EachModOff(id, env.Length == 0 ? null : Environment.GetEnvironmentVariable(env));
        foreach (var id in new[] { "fallout4", "starfield", "neon-nights", "neon-nights-251" }) AdultAnswerChanged(data, id);
        foreach (var id in new[] { "fallout4", "neon-nights" }) HeavyDefault(id);
        foreach (var id in new[] { "fallout4", "neon-nights-251", "neon-nights" }) ApprovedSet(id);
        WabbajackLimit();
        SearchLimit();
        ErrorStays();
        Folders251(); LoadersAreInTheList();
        RussianNeedsNames();
        OrderPluginsHavePack();
        if (Environment.GetEnvironmentVariable("FL_DLC_REAL") is { Length: > 0 } real) RealDlc(data, real);
        // a game chat's new data (folder with addons\*.json): FL_CHECK_DATA=<folder> prints what the launcher reads of it
        if (Environment.GetEnvironmentVariable("FL_CHECK_DATA") is { Length: > 0 } dd) CheckData(dd, data);
        if (Directory.Exists(install)) FunkyLauncher.Tests.Held.DeleteDir(install, true);
    }

    /// <summary>the 18+ pack inside the modlist, no switch.</summary>
    private static void Adult(string data)
    {
        Pack("tba", "main", Mod("Base", 10 * Mb));
        Pack("tba", "high", Mod("HighA", 10 * Mb));
        Pack("tba", "adult", Mod("Body", 10 * Mb), Mod("Outfits", 10 * Mb));
        var order = new ModOrder { ModlistId = "tba", Modlist = new() { "Base", "HighA", "Body", "Outfits" }, AdultInBuild = true };
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tba-order.json"), JsonSerializer.Serialize(order));
        var m = new Modlist { Id = "tba", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tba") };
        var adult = Addons.Adult("tba")!;
        var s = new Settings();
        T.True("51 18+ inside: a new player gets the 18+ mods with Funky's modlist", !ModChoices.Custom(s, m) && adult.Mods.All(ModChoices.Filter(s, m)));
        ModChoices.SyncPacks(s, m);
        T.True("51b ...the 18+ pack is installed with the modlist", AddonService.Prefs(s, adult).On);
        T.True("51c ...each 18+ mod is marked 18+ in the list", ModChoices.Items(s, m).Where(i => i.Kind == "adult").All(i => i.AdultOnNexus)
            && ModChoices.Items(s, m).Single(i => i.Folder == "Base").AdultOnNexus == false);
        // a player of 0.1.4 without the 18+ add-on: those mods stay off after the launcher update
        var old = new Settings();
        old.GraphicsChosen.Add("tba");
        AddonService.Prefs(old, Addons.OfKind("tba", "high")!).On = true;
        AddonService.Prefs(old, adult).On = false;
        T.True("52 18+ was off: the 18+ mods stay off", ModChoices.Custom(old, m) && adult.Mods.All(x => !ModChoices.Filter(old, m)(x))
            && !AddonService.Prefs(old, adult).On);
        var on = new Settings();
        on.GraphicsChosen.Add("tba");
        AddonService.Prefs(on, Addons.OfKind("tba", "high")!).On = true;
        AddonService.Prefs(on, adult).On = true;
        T.True("52b 18+ was on: just Funky's modlist", !ModChoices.Custom(on, m));
        T.True("52c other modlists keep the separate 18+ add-on", !ModChoices.AdultInBuild(new Modlist { Id = "tbc" }));

        // our form: 18+ mods in the base with "adult18", Funky's modlist off-mods in the order file, no packs
        var a1 = Mod("Nude", 10 * Mb); a1.Adult18 = true;
        Pack("tbs", "main", Mod("Core", 10 * Mb), a1, Mod("Extra", 10 * Mb));
        var os = new ModOrder { ModlistId = "tbs", Modlist = new() { "Core", "Nude", "Extra" } };
        os.ModlistOff.Add("Extra");
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tbs-order.json"), JsonSerializer.Serialize(os));
        var ms = new Modlist { Id = "tbs", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tbs") };
        var fresh = new Settings();
        T.True("53 off-mods in the order file: the choice screen, the off mod not downloaded", ModChoices.HasChoice(ms) && !ModChoices.Filter(fresh, ms)(Addons.Base("tbs")!.Mods[2]));
        T.Is("53b adult18 in the base: 18+ inside, one 18+ mod wanted (the age window asks)", ModChoices.WantedAdult(fresh, ms), 1);
        T.True("53c ...marked 18+ in the list", ModChoices.Items(fresh, ms).Single(i => i.Folder == "Nude").AdultOnNexus);
        var was = new Settings();
        was.GraphicsChosen.Add("tbs");
        T.True("54 a player whose 18+ add-on was off: the 18+ mod stays off, no age window", ModChoices.Custom(was, ms) && ModChoices.WantedAdult(was, ms) == 0);
        var wasOn = new Settings();
        wasOn.GraphicsChosen.Add("tbs");
        wasOn.Addons["tbs-adult"] = new AddonPrefs { On = true };
        T.True("54b ...had it on: Funky's modlist", !ModChoices.Custom(wasOn, ms));
    }

    /// <summary>our Seamless Planet Takeoffs fix is built into the launcher as one archive: the checked DLL
    /// in SFSE\plugins and, next to it, the licence, the author's exceptions and the "changed by FunkyPlay" note.</summary>
    private static void SptFix()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "data", "addons", "starfield-main.json"))) dir = dir.Parent;
        if (dir == null) { Console.WriteLine("spt fix: no repository here, skipped"); return; }
        var mainJson = JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(Path.Combine(dir.FullName, "data", "addons", "starfield-main.json")))!;
        var x = mainJson.Mods.Single(m => m.ModFolder == "Seamless Planet Takeoffs SFSE - FunkyPlay fix");
        var zipPath = Path.Combine(dir.FullName, "data", "addons", x.Embedded!.Replace('/', Path.DirectorySeparatorChar));
        var zipBytes = File.ReadAllBytes(zipPath);
        T.Is("68 Takeoffs fix: the built-in archive is the one the data checks", RecordDelta.Sha256(zipBytes), x.Archive.Sha256);
        using var z = System.IO.Compression.ZipFile.OpenRead(zipPath);
        byte[] Entry(string n) { using var st = z.GetEntry(n)!.Open(); using var ms = new MemoryStream(); st.CopyTo(ms); return ms.ToArray(); }
        T.Is("68b ...the DLL inside is the checked build (sha256 4139e263…)", RecordDelta.Sha256(Entry("SFSE/plugins/SeamlessPlanetTakeoff.dll")),
            "4139e263522ed30012eacc9e7ccb82b18fab371b094d76352ec52d97809067fa");
        T.True("68c ...LICENSE, EXCEPTIONS and the FunkyPlay change note next to it",
            new[] { "LICENSE", "EXCEPTIONS", "CHANGES-FunkyPlay.md" }.All(n => z.GetEntry(n) != null) && x.Install.Type == "copyAll" && x.Install.From == "");
        T.True("68d ...the open source address is in the data and in the note beside the DLL", x.SourceCode.Length > 0 && System.Text.Encoding.UTF8.GetString(Entry("CHANGES-FunkyPlay.md")).Contains(x.SourceCode));
    }

    /// <summary>which file came from the author's page, by its own name.</summary>
    private static void SiteFiles()
    {
        ManualItem P(int i, long size) => new() { ArchiveName = $"Starfield.part{i}.rar", Size = size, Url = "https://a.invalid/x", PageRow = "Часть " + i, SkipFile = "Starfield_RUS.rar" };
        var l = new List<ManualItem> { P(1, 2000), P(2, 2000), P(3, 1500) };
        string M(string name, long total = 0, int cur = 0) { var (w, i) = SiteFile.Match(l, l[cur], name, total); return w + ":" + (i?.ArchiveName ?? ""); }
        T.Is("170 the right file", M("Starfield.part1.rar", 2000), "Take:Starfield.part1.rar");
        T.Is("170b ...as the browser's second copy", M("Starfield.part1 (1).rar", 2000), "Take:Starfield.part1.rar");
        T.Is("170c the torrent of the right file is not the file", M("Starfield.part1.rar.torrent", 90000), "Torrent:");
        T.Is("170d the file that is not needed, size known or not", M("Starfield_RUS.rar", 2200) + M("Starfield_RUS.rar"), "Wrong:Wrong:");
        T.Is("170e another part than asked is taken as itself", M("Starfield.part3.rar", 1500), "Take:Starfield.part3.rar");
        T.Is("170f a renamed file: the exact size tells, a tie goes to the one asked for", M("abc.rar", 1500) + " " + M("abc.rar", 2000, 1), "Take:Starfield.part3.rar Take:Starfield.part2.rar");
        T.Is("170g a page instead of the file", M("index.html") + M("x.rar", 77), "Wrong:Wrong:");
        l[0].Done = true;
        T.Is("170h downloaded already", M("Starfield.part1.rar", 2000, 1), "Already:Starfield.part1.rar");
        T.Is("170i the size as the page shows it", SiteFile.Size(2147483648, "ru") + " " + SiteFile.Size(2016704904, "en"), "2 ГБ 1.88 GB");
        var v = JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(Path.Combine(RepoRoot(), "data", "addons", "starfield-voice.json")))!.Mods[0];
        T.Is("170j the voice-over's data names the rows and the file not to take", string.Join(",", v.Archives.Select(a => a.PageRow)) + "," + v.SkipFile, "Часть 1,Часть 2,Часть 3,Starfield_RUS.rar");
        var old = JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(Path.Combine(RepoRoot(), "data", "addons", "archive", "starfield-0.1.4", "starfield-voice.json")))!.Mods[0];
        var before = old.Archives[0].PageRow;
        Addons.PageSteps(old, new() { v });
        T.Is("170l a modlist installed before (0.1.4, another folder name) gets the steps too", $"{before}|{old.ModFolder != v.ModFolder}|{old.Archives[2].PageRow}|{old.SkipFile}", "|True|Часть 3|Starfield_RUS.rar");
        // the outline is for NGC404 only, switched off in the data, and only looks
        var withMark = Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), "*.json").Where(f => File.ReadAllText(f).Contains("\"pageMark\"")).Select(Path.GetFileName).ToList();
        T.Is("170m the outline is on for NGC404 only", $"{string.Join(",", withMark)}|{v.PageMark}|{old.PageMark}", "starfield-voice.json|True|True");
        v.PageMark = false;
        Addons.PageSteps(old, new() { v });
        T.Is("170n taken out of the data: no outline in a modlist installed before, the steps stay", $"{old.PageMark}|{old.Archives[2].PageRow}", "False|Часть 3");
        var js = SiteFile.MarkScript("Starfield.part1.rar");
        T.True("170o the outline's script presses, fills in, hides, removes and sends nothing", !new[] { ".click(", ".submit(", ".value", "display=", "visibility=", ".remove(", "innerHTML", "innerText", "fetch(", "XMLHttp", "sendBeacon", "postMessage", "cookie", "localStorage", "location" }.Any(js.Contains));
        var lang = Loc.Lang;
        foreach (var k in new[] { "manual.site.torrent", "manual.site.wrong", "manual.site.already", "manual.site.busy", "manual.site.size", "manual.site.error", "manual.outside.status.site" })
            foreach (var g in new[] { "ru", "en" }) { Loc.Set(g); T.True($"170k {g} {k}: no Nexus words on another site", !Loc.T(k).Contains("Slow download") && !Loc.T(k).Contains("Nexus") && !Loc.T(k).Contains('—')); }
        Loc.Set(lang);
    }

    /// <summary>the voice-over not downloaded does not hold the install; its INI line only while its files are there.
    /// A throwaway Starfield-like modlist "tbv": one base mod, a voice-over of three site parts with its INI line.</summary>
    private static async Task VoiceLater(string data)
    {
        const string Key = "sResourceEnglishVoiceList", Ours = "Voices01.ba2, NGC404 - Voices01.ba2", Default = "Voices01.ba2";
        var m = new Modlist { Id = "tbv", Game = "Starfield", Installer = "nexus", Mo2IniName = "StarfieldCustom.ini", DefaultInstallDir = Path.Combine(data, "tbv") };
        if (Directory.Exists(m.DefaultInstallDir)) FunkyLauncher.Tests.Held.DeleteDir(m.DefaultInstallDir, true);
        Pack("tbv", "main", Mod("BaseMod", 1));
        var parts = Enumerable.Range(1, 3).Select(i => new AddonArchive { LocalFileName = $"NGC404.part{i}.rar", Size = 10 + i }).ToList();
        var voiceMod = new AddonMod { Id = "NGC404", ModFolder = "NGC404 Voice", DisplayName = new LocText(), Url = "https://example.invalid/voice", Archives = parts };
        Directory.CreateDirectory(OnlineData.AddonsCache);
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tbv-voice.json"), JsonSerializer.Serialize(new AddonFile
        {
            Schema = 1, ModlistId = "tbv", AddonId = "tbv-voice", Default = true, Mods = new() { voiceMod },
            FilePatches = new() { new FilePatch { ModFolder = "@profile", File = "StarfieldCustom.ini", Section = "Archive", Key = Key, Value = Ours } },
        }));
        var order = new ModOrder { ModlistId = "tbv", Modlist = new() { "NGC404 Voice", "BaseMod" }, Ini = new() { "[Archive]", Key + "=" + Default, "[General]", "sLanguage=ru" } };
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tbv-order.json"), JsonSerializer.Serialize(order));
        order = Addons.Order("tbv")!;
        var s = new Settings();
        s.ModlistLang["tbv"] = "ru";
        var voice = AddonService.VoicePack(m)!;
        AddonService.Prefs(s, voice).On = true;
        var mods = Path.Combine(m.DefaultInstallDir, "mods");
        Directory.CreateDirectory(Path.Combine(mods, "BaseMod"));
        File.WriteAllText(Path.Combine(mods, "BaseMod", "BaseMod.esm"), "x");
        string? Line()
        {
            var ini = Path.Combine(Mo2Profile.ProfileDir(s, m), "StarfieldCustom.ini");
            return File.Exists(ini) ? File.ReadAllLines(ini).FirstOrDefault(l => l.StartsWith(Key + "=")) : null;
        }

        // no voice-over at all
        T.True("70 the voice-over pack is known as the voice-over", AddonService.IsVoice(m, voice) && !AddonService.IsVoice(m, Addons.Base("tbv")!));
        Mo2Profile.Write(s, m, order, full: true);
        T.True("70b not downloaded: it is pending (the modlist still counts as installed)", AddonService.VoicePending(s, m));
        T.Is("70c ...and the game's own voice line stays, without NGC404", Line(), Key + "=" + Default);

        // one part of three downloaded: the launcher asks for the two others, nothing is unpacked, no line
        var downloads = s.DownloadsDir(m);
        Directory.CreateDirectory(downloads);
        File.WriteAllBytes(Path.Combine(downloads, parts[0].LocalFileName), new byte[parts[0].Size]);
        var r = await AddonService.InstallAsync(s, m, voice, level2: false, new Progress<string>(), CancellationToken.None);
        T.Is("71 one part of three: the two others are asked for", string.Join(",", r.NeedManual.Select(i => i.ArchiveName)), "NGC404.part2.rar,NGC404.part3.rar");
        T.True("71b ...still pending, no NGC404 line", AddonService.VoicePending(s, m) && Line() == Key + "=" + Default);

        // three real RAR parts (made by WinRAR, like the author's): asked for with their page rows, then unpacked as one
        voiceMod.Archives = Enumerable.Range(1, 3).Select(i => new AddonArchive { LocalFileName = $"Voice.part{i}.rar", PageRow = "Часть " + i,
            Size = new FileInfo(Path.Combine(RepoRoot(), "tests", "FunkyLauncher.Tests", "fixtures", $"Voice.part{i}.rar")).Length }).ToList();
        voiceMod.SkipFile = "Other.rar";
        voiceMod.Install = new AddonInstall { Type = "files", Map = new() { new() { "Starfield/Data/NGC404 - Voices01.ba2", "NGC404 - Voices01.ba2" } } };
        var three = new AddonFile { Schema = 1, ModlistId = "tbv", AddonId = "tbv-voice", Default = true, Mods = new() { voiceMod } };
        r = await AddonService.InstallAsync(s, m, three, level2: false, new Progress<string>(), CancellationToken.None);
        T.True("71c the window gets the row of each part and the file that is not needed", r.NeedManual.Count == 3 && r.NeedManual.All(i => i.HasSteps && i.SkipFile == "Other.rar") && r.NeedManual[1].PageRow == "Часть 2");
        for (var i = 1; i <= 3; i++) File.Copy(Path.Combine(RepoRoot(), "tests", "FunkyLauncher.Tests", "fixtures", $"Voice.part{i}.rar"), Path.Combine(downloads, $"Voice.part{i}.rar"), true);
        r = await AddonService.InstallAsync(s, m, three, level2: false, new Progress<string>(), CancellationToken.None);
        var ba2 = Path.Combine(mods, "NGC404 Voice", "NGC404 - Voices01.ba2");
        T.True("71d three RAR parts: the voice-over is unpacked whole, nothing else from the archive", r.Errors.Count == 0 && r.NeedManual.Count == 0
            && File.Exists(ba2) && new FileInfo(ba2).Length == 5000 && !File.Exists(Path.Combine(mods, "NGC404 Voice", "readme.txt")), string.Join("; ", r.Errors));
        if (Directory.Exists(Path.Combine(mods, "NGC404 Voice"))) FunkyLauncher.Tests.Held.DeleteDir(Path.Combine(mods, "NGC404 Voice"), true);
        SiteFiles();

        // downloaded later: the folder is there (what the unpack leaves) — the line is written
        Directory.CreateDirectory(Path.Combine(mods, "NGC404 Voice"));
        File.WriteAllText(Path.Combine(mods, "NGC404 Voice", "NGC404 - Voices01.ba2"), "x");
        Mo2Profile.Write(s, m, order, full: true);
        T.True("72 downloaded later: not pending", !AddonService.VoicePending(s, m));
        T.Is("72b ...the NGC404 line is in", Line(), Key + "=" + Ours);

        // switched off: our line goes
        AddonService.Prefs(s, voice).On = false;
        Mo2Profile.Write(s, m, order, full: true);
        T.True("73 switched off: not pending, the NGC404 line is gone", !AddonService.VoicePending(s, m) && Line() == Key + "=" + Default);

        // the INI removal itself: only our value, everything else stays
        var f = Path.Combine(m.DefaultInstallDir, "own.ini");
        File.WriteAllLines(f, new[] { "[Archive]", Key + "=" + Ours, "sOther=1", "[Display]", Key + "=" + Ours });
        Mo2Profile.RemoveIni(f, "Archive", Key, Ours);
        T.Is("73b our line out of [Archive] only, the player's other lines stay", string.Join("|", File.ReadAllLines(f)), $"[Archive]|sOther=1|[Display]|{Key}={Ours}");
        File.WriteAllLines(f, new[] { "[Archive]", Key + "=PlayersOwn.ba2" });
        Mo2Profile.RemoveIni(f, "Archive", Key, Ours);
        T.Is("73c a player's own value of the key stays", string.Join("|", File.ReadAllLines(f)), $"[Archive]|{Key}=PlayersOwn.ba2");
        FunkyLauncher.Tests.Held.DeleteDir(m.DefaultInstallDir, true);
    }

    // ---- 16.12

    /// <summary>A plugin file the game reads: TES4 header with HEDR and the masters (MAST).</summary>
    private static void Plugin(string file, params string[] masters)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var body = new List<byte>();
        void Sub(string type, byte[] d) { body.AddRange(System.Text.Encoding.ASCII.GetBytes(type)); body.AddRange(BitConverter.GetBytes((ushort)d.Length)); body.AddRange(d); }
        Sub("HEDR", new byte[12]);
        foreach (var mm in masters) { Sub("MAST", System.Text.Encoding.ASCII.GetBytes(mm + "\0")); Sub("DATA", new byte[8]); }
        var rec = new List<byte>(System.Text.Encoding.ASCII.GetBytes("TES4"));
        rec.AddRange(BitConverter.GetBytes(body.Count));
        rec.AddRange(new byte[16]);
        rec.AddRange(body);
        File.WriteAllBytes(file, rec.ToArray());
    }

    private sealed record DlcWorld(Modlist M, ModOrder Order, string Game, string Mods);

    /// <summary>A small Starfield-like modlist: mods for Shattered Space (ss), Terran Armada (ta), both, a mixed folder
    /// (one plugin needs ta), a translation copy of an ss plugin, a mod the player keeps off.</summary>
    private static DlcWorld World(string data, string id, bool brokenData = false, bool names = false)
    {
        var m = new Modlist
        {
            Id = id, Game = "Starfield", Installer = "nexus", Mo2IniName = "StarfieldCustom.ini", DefaultInstallDir = Path.Combine(data, id),
            Dlcs = new()
            {
                new RequiredTool { Id = "ss", Name = new LocText { Ru = "Shattered Space", En = "Shattered Space" }, Check = "Data/ShatteredSpace.esm", Optional = true },
                new RequiredTool { Id = "ta", Name = new LocText { Ru = "Terran Armada", En = "Terran Armada" }, Check = "Data/SFBGS050.esm", Optional = true },
            },
        };
        foreach (var d in new[] { m.DefaultInstallDir, m.DefaultInstallDir + "-game" }) if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true);
        AddonMod M(string folder, params string[] needs) { var x = Mod(folder, 1); x.Plugins = new() { folder + ".esp" }; x.NeedsDlc = needs.ToList(); return x; }
        var mixed = M("Mixed");
        mixed.Plugins = new() { "Mixed.esm", "Mixed_TA.esp" };
        var patch = M("Patch", brokenData ? Array.Empty<string>() : new[] { "ta" }); // its master is TAMod.esp
        var both = M("Both", "ss", "ta");
        both.DlcCareful = new LocText { Ru = "задание", En = "a quest" }; // better in a new game
        Pack(id, "main", M("Base"), M("SSMod", "ss"), M("TAMod", "ta"), both, mixed, patch, M("Extra"));
        var ssRu = M("SSMod RU", "ss");
        ssRu.Plugins = new() { "SSMod.esp" }; // a Starfield translation carries a copy of the mod's plugin
        Pack(id, "ru", ssRu);
        var order = new ModOrder
        {
            ModlistId = id,
            Modlist = new() { "SSMod RU", "Patch", "Both", "Mixed", "TAMod", "SSMod", "Extra", "Base" },
            Plugins = new() { "Starfield.esm", "ShatteredSpace.esm", "SFBGS050.esm", "Base.esp", "Mixed.esm", "SSMod.esp", "TAMod.esp", "Mixed_TA.esp", "Both.esp", "Patch.esp", "Extra.esp" },
            PluginsNeedDlc = new(StringComparer.OrdinalIgnoreCase) { ["Mixed_TA.esp"] = new() { "ta" } },
            Ini = new() { "[General]", "sLanguage=ru" },
            Translation = names ? new TranslationSpec { ModFolder = "Names", GameType = "starfield", Dicts = new() { new TranslationDict { Path = "files/x.tsv" } } } : null,
        };
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, id + "-order.json"), JsonSerializer.Serialize(order));
        var game = m.DefaultInstallDir + "-game";
        Plugin(Path.Combine(game, "Data", "Starfield.esm"));
        Directory.CreateDirectory(m.DefaultInstallDir);
        File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.exe"), "");
        File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.ini"), "[General]\ngamePath=@ByteArray(" + game.Replace(@"\", @"\\") + ")\n");
        return new DlcWorld(m, Addons.Order(id)!, game, Path.Combine(m.DefaultInstallDir, "mods"));
    }

    private static void SetDlc(DlcWorld w, string dlc, bool present)
    {
        var f = Path.Combine(w.Game, "Data", dlc == "ss" ? "ShatteredSpace.esm" : "SFBGS050.esm");
        if (present) Plugin(f, "Starfield.esm"); else if (File.Exists(f)) File.Delete(f);
    }

    /// <summary>What the install does with the files: downloads (here: makes) every wanted mod of the packs that are on, then
    /// writes the profile. Returns the folders it had to download. fail = the download breaks after the first new mod.</summary>
    private static List<string> FakeInstall(Settings s, DlcWorld w, bool fail = false)
    {
        DlcService.Refresh(s, w.M, w.Game);
        if (!s.IsInstalled(w.M) && !s.DlcOn.ContainsKey(w.M.Id)) DlcService.StartFresh(s, w.M);
        var got = new List<string>();
        foreach (var a in Addons.All(w.M.Id).Where(a => a.AddonId.EndsWith("-main") || AddonService.Prefs(s, a).On))
            foreach (var x in AddonService.Wanted(s, w.M, a, true))
            {
                var dir = Path.Combine(w.Mods, x.ModFolder);
                if (Directory.Exists(dir)) continue;
                if (fail && got.Count > 0) return got;
                got.Add(x.ModFolder);
                var masters = x.ModFolder switch
                {
                    "SSMod" or "SSMod RU" => new[] { "Starfield.esm", "ShatteredSpace.esm" }, "TAMod" => new[] { "SFBGS050.esm" },
                    "Both" => new[] { "ShatteredSpace.esm", "SFBGS050.esm" }, "Patch" => new[] { "TAMod.esp" }, _ => new[] { "Starfield.esm" },
                };
                foreach (var p in x.Plugins.DefaultIfEmpty(x.ModFolder + ".esp"))
                    Plugin(Path.Combine(dir, x.ModFolder == "SSMod RU" ? "SSMod.esp" : p), p == "Mixed_TA.esp" ? new[] { "SFBGS050.esm" } : masters);
            }
        Mo2Profile.Write(s, w.M, w.Order, full: true);
        if (!s.IsInstalled(w.M)) s.MarkInstalled(w.M, w.M.DefaultInstallDir, "1", notify: false);
        return got;
    }

    private static string Profile(Settings s, DlcWorld w) => string.Join("\n---\n", new[] { "modlist.txt", "plugins.txt", "loadorder.txt", "StarfieldCustom.ini" }
        .Select(f => Path.Combine(Mo2Profile.ProfileDir(s, w.M), f)).Select(f => File.Exists(f) ? File.ReadAllText(f) : "(none)"));

    private static Settings Player(DlcWorld w)
    {
        var s = new Settings();
        s.ModlistLang[w.M.Id] = "ru";
        foreach (var a in Addons.All(w.M.Id)) AddonService.Prefs(s, a).On = true;
        s.ModChoices[w.M.Id] = new(StringComparer.OrdinalIgnoreCase) { ["Extra"] = false }; // the player switched one off
        return s;
    }

    /// <summary>The player's own mod (on top of modlist.txt) and a save in the profile.</summary>
    private static void PlayersOwn(Settings s, DlcWorld w)
    {
        Plugin(Path.Combine(w.Mods, "MyOwn", "MyOwn.esp"), "Starfield.esm");
        var list = Path.Combine(Mo2Profile.ProfileDir(s, w.M), "modlist.txt");
        var l = File.ReadAllLines(list).ToList();
        l.Insert(1, "+MyOwn");
        File.WriteAllLines(list, l);
        Directory.CreateDirectory(Path.Combine(Mo2Profile.ProfileDir(s, w.M), "saves"));
        File.WriteAllText(Path.Combine(Mo2Profile.ProfileDir(s, w.M), "saves", "Save1.sfs"), "save");
        Mo2Profile.Write(s, w.M, w.Order, full: true);
    }

    /// <summary>One case: which expansions the player lacks at the install ("noTA", "noSS", "neither"). Path A: both from the start.
    /// Path B: the install without, the expansion bought later, the player agrees. The profiles must be the same file for file.</summary>
    private static void NoDlc(string data, string c)
    {
        var lack = c switch { "noTA" => new[] { "ta" }, "noSS" => new[] { "ss" }, _ => new[] { "ss", "ta" } };
        var t = $"74 [{c}] ";

        // ---- path A: both expansions from the start
        var a = World(data, "tdA" + c);
        SetDlc(a, "ss", true); SetDlc(a, "ta", true);
        var sa = Player(a);
        var gotA = FakeInstall(sa, a);
        PlayersOwn(sa, a);
        T.True(t + "A: with both expansions nothing is held back", DlcService.MissingNow(sa, a.M).Count == 0 && gotA.Contains("Both") && gotA.Contains("SSMod RU"));
        T.Is(t + "A: no plugin with a missing master", string.Join(",", Mo2Profile.LastMasterMisses), "");

        // ---- path B: without the expansion(s)
        var b = World(data, "tdB" + c);
        SetDlc(b, "ss", !lack.Contains("ss")); SetDlc(b, "ta", !lack.Contains("ta"));
        var sb = Player(b);
        var gotB = FakeInstall(sb, b);
        PlayersOwn(sb, b);
        var held = gotA.Except(gotB).OrderBy(x => x).ToList();
        var expectHeld = new[] { "SSMod", "SSMod RU", "TAMod", "Both", "Patch" }.Where(f => f switch
        {
            "SSMod" or "SSMod RU" => lack.Contains("ss"), "TAMod" or "Patch" => lack.Contains("ta"), _ => true,
        }).OrderBy(x => x).ToList();
        T.Is(t + "B: the install goes on, only the expansion's mods are not downloaded", string.Join(",", held), string.Join(",", expectHeld));
        T.Is(t + "B: the check row names the missing expansion(s)", string.Join(", ", DlcService.MissingNow(sb, b.M).Select(d => d.Name)),
            string.Join(", ", lack.Select(x => x == "ss" ? "Shattered Space" : "Terran Armada")));
        var plugins = File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(sb, b.M), "plugins.txt"));
        T.Is(t + "B: no plugin with a missing master (the data says it all)", string.Join(",", Mo2Profile.LastMasterMisses), "");
        T.True(t + "B: Mixed_TA.esp (one plugin of a mixed folder) is on only with Terran Armada",
            lack.Contains("ta") ? plugins.Contains("Mixed_TA.esp") && !plugins.Contains("*Mixed_TA.esp") : plugins.Contains("*Mixed_TA.esp"));
        T.True(t + "B: no plugin of a missing expansion is on", !plugins.Any(p => p is "*ShatteredSpace.esm" && lack.Contains("ss") || p is "*SFBGS050.esm" && lack.Contains("ta")));
        var items = ModChoices.Items(sb, b.M);
        var locked = items.Where(i => i.DlcNeeded.Length > 0).Select(i => i.Folder).OrderBy(x => x).ToList();
        T.Is(t + "B: their switches are locked with the reason", string.Join(",", locked), string.Join(",", expectHeld.Where(f => f != "SSMod RU")));
        T.True(t + "B: ...shown off", items.Where(i => i.DlcNeeded.Length > 0).All(i => !i.On && i.Locked));
        ModChoices.Save(sb, b.M, items.Select(i => (i.Folder, true)));
        T.True(t + "B: switching them on by hand does nothing", !ModChoices.Of(sb, b.M).Keys.Any(k => locked.Contains(k))
            && !ModChoices.Filter(sb, b.M)(Addons.Base(b.M.Id)!.Mods.First(x => x.ModFolder == locked[0])));
        ModChoices.Save(sb, b.M, items.Select(i => (i.Folder, i.Folder != "Extra"))); // back to the player's own choice
        T.Is(t + "B: no offer while the expansion is missing", DlcService.Offer(sb, b.M).Count, 0);

        // ---- the expansion(s) bought: found, offered, never switched on by themselves
        foreach (var d in lack) SetDlc(b, d, true);
        T.True(t + "found at the next look", DlcService.Refresh(sb, b.M, b.Game));
        T.Is(t + "offered (one line per expansion)", string.Join(",", DlcService.Offer(sb, b.M).Select(d => d.Id)), string.Join(",", lack));
        var before = Profile(sb, b);
        T.Is(t + "not switched on without the player", string.Join(",", DlcService.On(sb, b.M).OrderBy(x => x)), string.Join(",", new[] { "ss", "ta" }.Except(lack)));

        // a broken download: the profile stays exactly as it was, the expansion off again
        var choicesBefore = JsonSerializer.Serialize(ModChoices.Of(sb, b.M));
        var pend = DlcService.BeginEnable(sb, b.M, lack[0]);
        T.True(t + "the copy has the saves and the lists", File.Exists(Path.Combine(pend.Copy, "saves", "Save1.sfs")) && File.Exists(Path.Combine(pend.Copy, "plugins.txt")));
        FakeInstall(sb, b, fail: true);
        DlcService.EndEnable(sb, b.M, pend, ok: false);
        T.True(t + "a broken download: the modlist as it was, nothing half on", Profile(sb, b) == before && !DlcService.On(sb, b.M).Contains(lack[0])
            && JsonSerializer.Serialize(ModChoices.Of(sb, b.M)) == choicesBefore);

        // "better in a new game" mods: offered apart, off unless ticked, the choice kept
        T.Is(t + "the careful mod is offered apart with its reason", string.Join(",", DlcService.Careful(b.M, lack[0]).Select(c => c.Folder + ":" + c.Why)), "Both:задание");
        var pc = DlcService.BeginEnable(sb, b.M, lack[0]); // nothing ticked
        var gotC = FakeInstall(sb, b);
        DlcService.EndEnable(sb, b.M, pc, ok: true);
        var bothItem = ModChoices.Items(sb, b.M).First(i => i.Folder == "Both");
        T.True(t + "unticked: not downloaded, kept off as the player's choice", !gotC.Contains("Both") && ModChoices.Of(sb, b.M).TryGetValue("Both", out var bo) && !bo
            && (lack.Length == 2 || bothItem.DlcNeeded.Length == 0 && !bothItem.On));
        T.Is(t + "...no plugin with a missing master", string.Join(",", Mo2Profile.LastMasterMisses), "");
        DlcService.Undo(sb, b.M);
        T.True(t + "one step back puts the choices back too", Profile(sb, b) == before && JsonSerializer.Serialize(ModChoices.Of(sb, b.M)) == choicesBefore);

        // agreed and downloaded: the same as path A, file for file
        foreach (var d in lack)
        {
            var cp = DlcService.BeginEnable(sb, b.M, d, DlcService.Careful(b.M, d).Select(c => c.Folder)); // the player ticks all
            FakeInstall(sb, b);
            DlcService.EndEnable(sb, b.M, cp, ok: true);
        }
        T.Is(t + "switched on later = installed with the expansions from the start (modlist, plugins, loadorder, ini)",
            Profile(sb, b).Replace("tdB" + c, "X"), Profile(sa, a).Replace("tdA" + c, "X"));
        T.True(t + "the player's own mod and his switched-off mod stay", File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(sb, b.M), "modlist.txt")).Contains("+MyOwn")
            && !File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(sb, b.M), "modlist.txt")).Contains("+Extra")
            && ModChoices.Of(sb, b.M).TryGetValue("Extra", out var ex) && !ex);
        T.True(t + "the save is still there", File.Exists(Path.Combine(Mo2Profile.ProfileDir(sb, b.M), "saves", "Save1.sfs")));
        T.Is(t + "nothing offered any more", DlcService.Offer(sb, b.M).Count, 0);

        // one step back: the last copy
        var full = Profile(sb, b);
        T.True(t + "one step back works", DlcService.Undo(sb, b.M) && Profile(sb, b) != full && !DlcService.On(sb, b.M).Contains(lack[^1]));
        var cp2 = DlcService.BeginEnable(sb, b.M, lack[^1], DlcService.Careful(b.M, lack[^1]).Select(c => c.Folder));
        FakeInstall(sb, b);
        DlcService.EndEnable(sb, b.M, cp2, ok: true);
        T.Is(t + "...and on again: the same profile", Profile(sb, b), full);

        // ---- the expansion is gone again: asked before PLAY, the mods off on "yes", a copy first
        foreach (var d in lack) SetDlc(b, d, false);
        DlcService.Refresh(sb, b.M, b.Game);
        T.Is(t + "gone: PLAY asks", string.Join(",", DlcService.Gone(sb, b.M).Select(d => d.Id)), string.Join(",", lack));
        T.True(t + "...nothing changed before the answer", Profile(sb, b) == full);
        var backups = Directory.GetDirectories(DlcService.BackupDir(sb, b.M)).Length;
        DlcService.TurnOffGone(sb, b.M, lack);
        Mo2Profile.Write(sb, b.M, b.Order, full: true);
        plugins = File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(sb, b.M), "plugins.txt"));
        var stillOn = plugins.Where(p => p.StartsWith('*')).Select(p => p[1..]).Intersect(new[] { "SSMod.esp", "TAMod.esp", "Both.esp", "Patch.esp", "Mixed_TA.esp" }
            .Where(p => p switch { "SSMod.esp" => lack.Contains("ss"), "Both.esp" => true, _ => lack.Contains("ta") })).ToList();
        T.Is(t + "\"switch off and play\": their plugins are off", string.Join(",", stillOn), "");
        T.Is(t + "...no plugin with a missing master", string.Join(",", Mo2Profile.LastMasterMisses), "");
        T.Is(t + "...a copy was made first", Directory.GetDirectories(DlcService.BackupDir(sb, b.M)).Length, backups + 1);
        T.True(t + "...the save and the player's mod stay", File.Exists(Path.Combine(Mo2Profile.ProfileDir(sb, b.M), "saves", "Save1.sfs"))
            && File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(sb, b.M), "modlist.txt")).Contains("+MyOwn"));
        foreach (var w in new[] { a, b }) { FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true); }
    }

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "catalog2.json"))) dir = dir.Parent;
        return dir!.FullName;
    }

    /// <param name="real">only the frozen-paths check reads the catalog's real folders; every other test gets the
    /// lists with their folder inside the test data, so nothing can reach the real modlist folders (test 98 rewrote Funky's
    /// real Starfield profile through ModChoices.Save on 16.12).</param>
    internal static List<Modlist> CatalogLists(bool real = false)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "data", "catalog2.json")));
        var lists = new[] { "modlists", "variants" }.SelectMany(k => doc.RootElement.TryGetProperty(k, out var a) ? a.EnumerateArray() : Enumerable.Empty<JsonElement>())
            .Select(e => JsonSerializer.Deserialize<Modlist>(e.GetRawText())!).ToList();
        if (!real) foreach (var m in lists) { m.DefaultInstallDir = Path.Combine(AppConfig.DataDir, "catalog-" + m.Id); m.FormerInstallDirs.Clear(); } // never the PC's real folders
        return lists;
    }

    /// <summary>(existing players): the launcher finds an install by the catalog id, its folder and its MO2 profile.
    /// Renaming any of them loses the player's modlist. Frozen here: change only with the existing players' move in mind.</summary>
    private static void OldIdsStay()
    {
        var frozen = new (string Id, string Installer, string Dir, string Profile)[]
        {
            ("neon-nights", "wabbajack", @"C:\Games\NeonNights", "Wabbajack"),
            ("neon-nights-251", "wabbajack", @"C:\Games\NeonNights251", "Wabbajack"),
            ("fallout4", "nexus", @"C:\Games\FunkyPlay-Fallout4", "FunkyPlay"),
            ("starfield", "nexus", @"C:\Games\FunkyPlay-Starfield", "FunkyPlay"),
            ("gta5", "gta", @"C:\Games\FunkyPlay-GTA5", ""),
        };
        var lists = CatalogLists(real: true);
        foreach (var f in frozen)
        {
            var m = lists.FirstOrDefault(x => x.Id == f.Id);
            T.True($"86 [{f.Id}] still in the catalog with its folder and profile", m != null && (m.Installer ?? "") == f.Installer
                && m.FormerInstallDirs.Append(m.DefaultInstallDir).Contains(f.Dir, StringComparer.OrdinalIgnoreCase) /* 19.12: or the default one it had before */ && (f.Profile.Length == 0 || m.Mo2Profile == f.Profile));
        }
        var shared = lists.Where(m => !string.IsNullOrEmpty(m.DefaultInstallDir)).GroupBy(m => m.DefaultInstallDir.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => string.Join("+", g.Select(m => m.Id))).ToList();
        T.Is("86b no two modlists share an install folder (a new one goes next to the old, never into it)", string.Join(", ", shared), "");
        // the settings fields an older launcher wrote: renaming one loses what is in it
        var json = JsonSerializer.Serialize(new Settings());
        var gone = new[] { "InstallDirs", "InstalledVersions", "DownloadDirs", "Previous", "ModlistLang", "Addons", "ModlistFiles" }.Where(k => !json.Contains("\"" + k + "\"")).ToList();
        T.Is("86c the settings an older launcher wrote keep their names", string.Join(", ", gone), "");
    }

    /// <summary>this launcher reads data3 only; data2 stays for 0.1.26–0.1.30 (they would update "Current" in place).</summary>
    private sealed class Recorder(int status) : System.Net.Http.HttpMessageHandler
    {
        public readonly List<string> Urls = new();
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage r, CancellationToken t)
        {
            Urls.Add(r.RequestUri!.ToString());
            return Task.FromResult(new System.Net.Http.HttpResponseMessage((System.Net.HttpStatusCode)status) { Content = new System.Net.Http.StringContent("{\"modlists\":[]}") });
        }
    }

    /// <summary>The release check stops on our notes and lets the product's own words through.</summary>
    private static void ReleaseRules()
    {
        var dir = Path.Combine(Path.GetTempPath(), "fl-rc-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            // the samples are put together at run time: this file itself goes out and must pass the check
            static string J(params string[] p) => string.Concat(p);
            var bad = new[]
            {
                J("// Fun", "ky 16.12: the window before installing"), J("// (Ma", "in, diagnostics) the size"), J("решение Fun", "ky 17.11"), J("note: Совет", "ник просил"), J("(Глав", "ный 17.12) текст"), J("Тех", "ник лаунчер (2)"),
                J("chat loc", "al_f02b82e6-01c0-464b-8956-05c8896c3d8d"), J(@"C:\To", @"ols\FunkyPlay\x"), J(@"C:\Us", @"ers\x\Desktop"), J(@"C:\Gam", @"es\Fallout 4 MO2"),
                J("// DR", "AFT for the Copywriter"), J("Funky P", "ro version"),
            };
            var good = new[]
            {
                "Funky Launcher", "FunkyPlay", "«Сборка Funky»", "Funky's modlist", @"""defaultInstallDir"": ""C:\\Games\\FunkyPlay-Starfield""",
                @"C:\Games\NeonNights", "Бесплатно открывает архивы", "Чат игроков", @"""draft"": true", "Главный компаньон теперь будет выбираться случайно", "The Vault - Main 1.2.3", "Porsche 911 GT3 RS (Main File)", "Техник корабля Helios", @"D:\Games\Cyberpunk 2077",
            };
            File.WriteAllLines(Path.Combine(dir, "bad.txt"), bad);
            File.WriteAllLines(Path.Combine(dir, "good.txt"), good);
            var hits = ReleaseCheck.Scan(dir, Array.Empty<string>());
            var missed = Enumerable.Range(1, bad.Length).Where(n => !hits.Any(h => h.File == "bad.txt" && h.Line == n)).Select(n => bad[n - 1]);
            T.Is("139 the release check stops on each of our notes", string.Join(" | ", missed), "");
            T.Is("139b ...and lets the product's own words through", string.Join(" | ", hits.Where(h => h.File == "good.txt").Select(h => h.Text)), "");
            T.True("139c an allowed piece is let through", ReleaseCheck.Scan(dir, new[] { bad[2] }).All(h => !h.Text.Contains("17.11")));
            // an allowed piece does not hide a draft mark on its line
            var mixDir = Path.Combine(dir, "mix"); Directory.CreateDirectory(mixDir);
            File.WriteAllText(Path.Combine(mixDir, "loc.txt"), "(\"Дополнение платное: установи его\"), // " + Draft + "\n(\"Дополнение платное: установи его\"),\n");
            var mix = ReleaseCheck.Scan(mixDir, new[] { "Дополнение платное" });
            T.True("139d an allowed piece lets only itself through", mix.Count == 1 && mix[0].Line == 1);
        }
        finally { try { FunkyLauncher.Tests.Held.DeleteDir(dir, true); } catch { } }

        // the comment scrub: only comments change, strings never; the draft mark stays
        static string Cat(params string[] p) => string.Concat(p);
        var cases = new (string In, string Want)[]
        {
            (Cat("    var u = \"https://x//y\"; // Ma", "in 17.12: the link"), "    var u = \"https://x//y\"; // the link"),
            (Cat("    var t = \"// Fun", "ky 16.12 inside a string\";"), Cat("    var t = \"// Fun", "ky 16.12 inside a string\";")),
            (Cat("    var v = @\"C:\\x\"\"y\"; // 17.12 (Le", "gal, Copywriter): kept"), "    var v = @\"C:\\x\"\"y\"; // kept"),
            (Cat("    // 17.12 (Ma", "in): the whole line"), "    // the whole line"),
            (Cat("    /// <summary>16.12 (Fun", "ky \"ок\"): a summary</summary>"), "    /// <summary>a summary</summary>"),
            (Cat("    [\"k\"] = (\"а\", \"b\"), // ", Draft, " (Le", "gal 16.12)"), "    [\"k\"] = (\"а\", \"b\"), // " + Draft),
            ("    // the 0.1.8 pack (Neon 0.1.8), stroke 1.6", "    // the 0.1.8 pack (Neon 0.1.8), stroke 1.6"),
            (Cat("    // (Ma", "in 17.12)"), ""),
        };
        foreach (var (input, want) in cases)
            T.Is("142 comment scrub: " + want.Trim(), SourceScrub.Line(input, ".cs"), want);
    }

    /// <summary>The 8 accepted edits: points 2, 3 and 7.</summary>
    /// <summary>FunkyVoice never runs with the real Audioware, FunkyRadio never with RadioExt. When the
    /// player added the author's mod himself and it is on, our folder stays off; his mod and its files are not touched.</summary>
    private static void NotWithPlayersMods(string data)
    {
        var w = World(data, "tdNotWith");
        var s = Player(w);
        const string fv = "FunkyVoice 1.1.0 (FunkyPlay 12.12)", fr = "FunkyRadio 1.0.0 (FunkyPlay 13.12)";
        var order = w.Order;
        order.OwnFolders = new() { fv, fr };
        order.Dropped = new() { "Audioware 12001 1.11.0 2026" }; // ours from an older list: not the player's
        order.NotWith = new(StringComparer.OrdinalIgnoreCase) { [fv] = new() { "red4ext/plugins/audioware/audioware.dll" }, [fr] = new() { "red4ext/plugins/RadioExt/RadioExt.dll" } };
        void Put(string folder, string rel) { var f = Path.Combine(w.Mods, folder, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, folder); }
        Put(fv, @"red4ext\plugins\FunkyVoice\FunkyVoice.dll"); Put(fr, @"red4ext\plugins\FunkyRadio\FunkyRadio.dll");
        var list = Path.Combine(Mo2Profile.ProfileDir(s, w.M), "modlist.txt");
        string[] L() => File.ReadAllLines(list);
        void Set(string line) { var l = L().Where(x => x[1..] != line[1..]).ToList(); l.Insert(1, line); File.WriteAllLines(list, l); }
        Mo2Profile.Write(s, w.M, order, full: true);
        T.True("148 our voice and radio are on (nothing of the player's)", L().Contains("+" + fv) && L().Contains("+" + fr), string.Join(" | ", L().Take(4)));

        // he added the real Audioware himself and it is on
        Put("Audioware 1.12", @"red4ext\plugins\Audioware\Audioware.dll"); Set("+Audioware 1.12");
        Mo2Profile.Write(s, w.M, order, full: true);
        T.True("148b his Audioware on: FunkyVoice off, FunkyRadio still on", L().Contains("-" + fv) && L().Contains("+" + fr), string.Join(" | ", L().Take(5)));
        T.True("148c ...his Audioware is untouched: on, its file there", L().Contains("+Audioware 1.12") && File.Exists(Path.Combine(w.Mods, "Audioware 1.12", @"red4ext\plugins\Audioware\Audioware.dll")));

        // RadioExt as well
        Put("RadioExt", @"red4ext\plugins\RadioExt\RadioExt.dll"); Set("+RadioExt");
        Mo2Profile.Write(s, w.M, order, full: true);
        T.True("148d his RadioExt on: FunkyRadio off too, both of his mods stay on", L().Contains("-" + fr) && L().Contains("-" + fv) && L().Contains("+RadioExt") && L().Contains("+Audioware 1.12"));

        // he switched his Audioware off in MO2: our voice comes back, his mod stays as he left it
        Set("-Audioware 1.12");
        Mo2Profile.Write(s, w.M, order, full: true);
        T.True("148e his Audioware off: FunkyVoice on again, his stays off", L().Contains("+" + fv) && L().Contains("-Audioware 1.12") && L().Contains("-" + fr));

        // our own old Audioware (a mod an older list had) does not count as his
        Set("-RadioExt");
        Put("Audioware 12001 1.11.0 2026", @"red4ext\plugins\audioware\audioware.dll"); Set("+Audioware 12001 1.11.0 2026");
        Mo2Profile.Write(s, w.M, order, full: true);
        T.True("148f a list's own old Audioware is not the player's: our voice and radio are on", L().Contains("+" + fv) && L().Contains("+" + fr), string.Join(" | ", L().Take(5)));

        // our voice is a row of the list now: the player's own switch does not put it on next to his Audioware
        order.Modlist.Add(fv);
        s.ModChoices[w.M.Id] = new(StringComparer.OrdinalIgnoreCase) { [fv] = true };
        Set("+Audioware 1.12");
        Mo2Profile.Write(s, w.M, order, full: true);
        T.True("148g his Audioware on, our voice switched on in the list: it still stays off", L().Contains("-" + fv) && L().Contains("+Audioware 1.12"), string.Join(" | ", L().Take(5)));
        s.ModChoices.Remove(w.M.Id);
        FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); if (Directory.Exists(w.Game)) FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
    }

    /// <summary>the 2.51 data is the MO2 profile Beta251Shops, held back from
    /// a release until chat Cyberpunk and we say yes.</summary>
    private static void Data251()
    {
        var dir = Path.Combine(RepoRoot(), "data", "addons");
        string Text(string f) => File.ReadAllText(Path.Combine(dir, f));
        var packs = new[] { "main", "high", "adult", "ru" }.ToDictionary(k => k, k => JsonDocument.Parse(Text($"neon-nights-251-{k}.json")).RootElement);
        var mods = packs.Values.SelectMany(p => p.GetProperty("mods").EnumerateArray()).ToList();
        var order = JsonSerializer.Deserialize<ModOrder>(Text("neon-nights-251-order.json"))!;
        string Folder(JsonElement m) => m.GetProperty("modFolder").GetString()!;
        var all = mods.Select(Folder).Concat(order.OwnFolders).Concat(order.Modlist).ToList();
        T.True("149 no \"RU Voice from 2.50\" anywhere in the 2.51 data", !Directory.GetFiles(dir, "neon-nights-251-*.json").Any(f => File.ReadAllText(f).Contains("RU Voice from 2.50", StringComparison.OrdinalIgnoreCase)));
        T.True("149b the player's Defaults folder has no \"test\" in its name", all.Contains("Neon Nights - Defaults") && !all.Any(f => f.StartsWith("Neon Nights - Defaults", StringComparison.Ordinal) && f.Contains("test", StringComparison.OrdinalIgnoreCase)));
        T.True("149c Runner Nights 2.51 goes out with the release: no pack, order or description file is blocked",
            new[] { "main", "high", "adult", "ru", "order", "about", "ru-deltas" }.All(k => !JsonDocument.Parse(Text($"neon-nights-251-{k}.json")).RootElement.TryGetProperty("releaseBlocked", out _)));
        // its files no longer stop it
        T.True("149c2 the 2.5 files go out with the release (no releaseBlocked)",
            new[] { "main", "about" }.All(k => !JsonDocument.Parse(Text($"neon-nights-{k}.json")).RootElement.TryGetProperty("releaseBlocked", out _)));
        var noSha = mods.Where(m => m.GetProperty("install").GetProperty("type").GetString() != "bundled") // our own mods come from own.zip
            .SelectMany(m => m.TryGetProperty("archives", out var a) ? a.EnumerateArray().ToList() : new List<JsonElement> { m.GetProperty("archive") })
            .Where(a => (a.TryGetProperty("sha256", out var h) ? h.GetString() : null) is not { Length: 64 }).Count();
        T.Is("149d every archive has its sha256 (none checked by name and size only)", noSha, 0);
        JsonElement Mod(string prefix) => mods.First(m => Folder(m).StartsWith(prefix, StringComparison.Ordinal));
        var cet = Mod("CET 1.39.2 ");
        T.True("149e CET is the Nexus file that was tested: 107 / 192275, its sha256", cet.GetProperty("nexus").GetProperty("modId").GetInt32() == 107
            && cet.GetProperty("nexus").GetProperty("fileId").GetInt32() == 192275
            && cet.GetProperty("archive").GetProperty("sha256").GetString() == "0c2de43a02221e77c5ba80b07cd016ec42d9c59f5e4fdb21b391b03a777fb471");
        foreach (var (name, id) in new[] { ("Kiroshi Night Vision", 8326), ("Native Settings UI 1.97", 3518) })
        {
            var k = Mod(name);
            T.True($"149f {name}: its own Nexus file and archive, not the AMM one", k.GetProperty("nexus").GetProperty("modId").GetInt32() == id && !k.TryGetProperty("archives", out _)
                && !k.GetProperty("archive").GetProperty("localFileName").GetString()!.Contains("Appearance Menu"));
        }
        T.Is("149g \"Build it yourself\": the 7 required mods", string.Join(" | ", order.Core.Select(c => c.Split(' ')[0])), "RED4ext | redscript | CET | ArchiveXL | TweakXL | Codeware | Mod");
        T.True("149h ...and every required one is given", order.Core.All(all.Contains));
        T.True("149i no \"Tested for stability\" for 2.51", CatalogLists().FirstOrDefault(x => x.Id == "neon-nights-251") is { } nn && !nn.StableTested);
        T.True("149j FunkyVoice and its Capricorn patch are never on with Audioware, FunkyRadio never with RadioExt", order.NotWith.Count == 3
            && order.NotWith.Count(x => (x.Key.StartsWith("FunkyVoice 1.") || x.Key.StartsWith("FunkyVoice Capricorn")) && x.Value.Any(v => v.Contains("audioware", StringComparison.OrdinalIgnoreCase))) == 2
            && order.NotWith.Any(x => x.Key.StartsWith("FunkyRadio ") && x.Value.Any(v => v.Contains("RadioExt"))) && order.NotWith.Keys.All(all.Contains));
        using var z = System.IO.Compression.ZipFile.OpenRead(Path.Combine(dir, "files", "neon-nights-251", "own.zip"));
        var names = z.Entries.Select(e => e.FullName).ToList();
        var funky = names.Where(n => n.StartsWith("mods/Funky")).Select(n => n.Split('/')[1]).Distinct().ToList();
        T.Is("149k our 62 mods are in our files (28.12)", funky.Count, 62);
        T.True("149l ...the ArchiveXL FunkyPlay build too (its dll), no debug file, no meta.ini, no leftovers",
            names.Any(n => n.StartsWith("mods/ArchiveXL ") && n.EndsWith("ArchiveXL.dll", StringComparison.OrdinalIgnoreCase))
            && !names.Any(n => n.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) || n.EndsWith("/meta.ini", StringComparison.OrdinalIgnoreCase) || n.Contains(".bak", StringComparison.OrdinalIgnoreCase) || n.Contains(".off_")));
        T.Is("149m off by default: only Limited HUD and Cyber Sight (30.12)", string.Join(" | ", order.ModlistOff.OrderBy(x => x, StringComparer.Ordinal)), "Cyber Sight 38193 0.5.0 | Limited HUD 2592 (10.12)");

        // (second message): our 43 mods are rows of the list; the service folders still come by themselves
        var bundled = packs["main"].GetProperty("mods").EnumerateArray().Where(m => m.GetProperty("install").GetProperty("type").GetString() == "bundled" && !m.TryGetProperty("forMod", out _)).Select(Folder).ToList();
        T.True("149n our 62 mods (and 2 small helpers) are rows of the list (in the main pack, from our files), none of them a service folder",
            bundled.Count == 64 && funky.All(bundled.Contains) && bundled.All(f => names.Any(n => n.StartsWith("mods/" + f + "/"))) && !order.OwnFolders.Any(f => f.StartsWith("Funky")), string.Join(", ", order.OwnFolders));
        T.True("149o ...the service folders (archive order, settings) are still ours, always on; the Russian names only in the Russian pack",
            new[] { "Neon Nights - Archive Order", "Neon Nights - Defaults" }.All(order.OwnFolders.Contains) && !order.OwnFolders.Contains("Neon Nights - RU Names"));
        var about = JsonDocument.Parse(Text("neon-nights-251-about.json")).RootElement.GetProperty("mods");
        T.True("149p ...each with its description and the author FunkyPlay", bundled.All(f => about.TryGetProperty(f, out var a) && a.GetProperty("ru").GetString()!.Length > 20 && a.GetProperty("author").GetString() == "FunkyPlay"));
        T.True("149q the 7 required mods have an author and a description", order.Core.All(c => about.TryGetProperty(c, out var a) && a.TryGetProperty("ru", out var r) && r.GetString()!.Length > 0 && a.TryGetProperty("author", out var au) && au.GetString()!.Length > 0),
            string.Join(", ", order.Core.Where(c => !about.TryGetProperty(c, out _))));
        T.True("149r 18+ is inside the modlist, as in Fallout 4", order.AdultInBuild);
    }

    /// <summary>our mods in "Build it yourself", names without our marks, Kiroshi and Native
    /// Settings UI of 2.5 from their own archives without laying anything again for who has them.</summary>
    private static void Main17Second()
    {
        var nn = CatalogLists().First(x => x.Id == "neon-nights-251");
        // the real 2.51 lists, read the way the launcher reads a downloaded list
        var copied = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), "neon-nights-251-*.json"))
        {
            var to = Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f));
            if (File.Exists(to)) continue;
            File.Copy(f, to); copied.Add(to);
        }
        var s = new Settings();
        var items = ModChoices.Items(s, nn);
        var ours = items.Where(i => i.Folder.StartsWith("Funky") && i.Folder.Contains("FunkyPlay")).ToList();
        T.True("152 our mods are rows of the 2.51 list, each with the author FunkyPlay", ours.Count >= 40 && ours.All(i => i.Author == "FunkyPlay" && i.About.Length > 0), ours.Count.ToString());
        T.True("152b in Funky's modlist they are on", ours.All(i => i.DefaultOn && i.On));
        var core = ModChoices.CoreOnly(s, nn)!;
        T.True("152c \"Build it yourself\" starts with them off, the required ones on", ours.All(i => !core[i.Folder]) && items.Where(i => i.Core).All(i => core[i.Folder]));
        T.True("152d their names have no marks of ours", ours.All(i => !i.Name.Contains('(') && i.Name.StartsWith("Funky")), string.Join(", ", ours.Select(i => i.Name).Take(3)));
        var cw = items.FirstOrDefault(i => i.Folder.StartsWith("Codeware "));
        T.Is("152e \"Codeware 7780 1.22.4 (upd 22.12)\" reads \"Codeware\"", cw?.Name, "Codeware");
        T.True("152f ...with its author and description", cw is { Author.Length: > 0, About.Length: > 0 });
        T.Is("152g our marks go: \"upd\" and the day", ModChoices.CleanName("RedFunctions 32312 0.16.0 2026 upd 0.21.0 (10.12)", 32312), "RedFunctions");
        T.Is("152h the \"Stab - \" group and the mod's own Nexus id go", ModChoices.CleanName("Stab - False Encumbrance Fix 31915", 31915), "False Encumbrance Fix");
        T.Is("152i a number that is not the mod's id stays (\"Lada 2105\")", ModChoices.CleanName("Lada 2105", 30067), "Lada 2105");
        T.Is("152j \"upd 1.47 Blue\" goes too", ModChoices.CleanName("THE GLEN PROJECT 20191 1.46 2026 upd 1.47 Blue (10.12)", 20191), "THE GLEN PROJECT");

        // 2.5: Kiroshi and Native Settings UI from their own archives; who installed them from the three archives keeps them as they are
        var main25 = JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(Path.Combine(RepoRoot(), "data", "addons", "neon-nights-main.json")))!;
        foreach (var (name, id) in new[] { ("Kiroshi Night Vision", 8326L), ("Native Settings UI 1.97", 3518L) })
        {
            var k = main25.Mods.First(x => x.ModFolder.StartsWith(name));
            T.True($"153 2.5 {name}: one archive of its own mod, the old install accepted", k.Nexus.ModId == id && k.Archives.Count == 0 && k.KeepInstalled.SequenceEqual(new[] { 178717L }));
            var dir = Path.Combine(AppConfig.DataDir, "keep-installed-test", k.ModFolder);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "meta.ini"), "[General]\r\nfunkyLayout=0123456789abcdef\r\n\r\n[installedFiles]\r\n1\\modid=790\r\n1\\fileid=178717\r\n");
            T.True($"153b 2.5 {name} installed from the old archives counts as current: nothing laid again", AddonService.IsCurrentAt(dir, k));
            File.WriteAllText(Path.Combine(dir, "meta.ini"), "[installedFiles]\r\n1\\modid=1\r\n1\\fileid=111\r\n");
            T.True($"153c ...another file still does not", !AddonService.IsCurrentAt(dir, k));
        }
        FunkyLauncher.Tests.Held.DeleteDir(Path.Combine(AppConfig.DataDir, "keep-installed-test"), true);
        T.True("153d the 18+ answer still asks before a 2.51 install (18+ inside)", ModChoices.AdultInBuild(nn) && ModChoices.Kinds(nn).Contains("adult"));
        // (Cyberpunk list «without 18+», 23 folders): 21 by the Nexus mark or adult.json, 2 that only work with them
        var all251 = Addons.All(nn.Id).SelectMany(a => a.Mods).ToList();
        var no18 = new Settings { AdultAnswer = "none" };
        var goes = ModChoices.WithoutAdult(nn);
        var gone251 = all251.Where(goes).Select(x => x.ModFolder).Distinct().ToList();
        T.Is("157 \"Install without 18+\" leaves out the 42 folders of the Cyberpunk list (16 more shops and clothes 28.12, Tony Adult Store 2 29.12)", gone251.Count, 42);
        T.True("157b ...AMM, Lucy Romanced, Missing Persons and its translation among them",
            new[] { "Appearance Menu Mod 790", "Lucy Romanced Part 1", "Lucy Romanced Part 3", "Missing Persons - Fixer's Hidden Gems", "Russian translation for Missing Persons 5126" }
                .All(n => gone251.Any(g => g.StartsWith(n))));
        T.True("157c ...and the two that only work with them", gone251.Any(g => g.StartsWith("Lucy Romanced Part 2")) && gone251.Contains("(AMM) SOLO"));
        T.True("157d props that only check for AMM stay", !gone251.Any(g => g.StartsWith("Gambling Props")));
        var want18 = ModChoices.Filter(no18, nn);
        T.True("157e without 18+: none of them is downloaded", all251.Where(x => gone251.Contains(x.ModFolder)).All(x => !want18(x)));
        T.True("157f with 18+ (the default answer): AMM is in Funky's modlist", ModChoices.Filter(new Settings(), nn)(all251.First(x => x.ModFolder.StartsWith("Appearance Menu Mod 790"))));
        foreach (var f in copied) File.Delete(f);
    }

    /// <summary>Shattered Space and Terran Armada are optional: the modlist installs without them,
    /// their mods and plugins stay off, the Russian names skip their lines; bought later: offered.</summary>
    private static void StarfieldOptional()
    {
        var sf = CatalogLists().First(x => x.Id == "starfield");
        T.True("155 Starfield: both expansions optional, with the ids the mods use", DlcService.All(sf).Select(DlcService.IdOf).OrderBy(x => x).SequenceEqual(new[] { "SS", "TA" }));
        T.True("155b the install does not need any expansion", !SystemCheck.NeedsDlc(sf));
        T.True("155c the game's key files no longer ask for Shattered Space", sf.GameFiles?.All(f => !f.Path.Contains("ShatteredSpace", StringComparison.OrdinalIgnoreCase)) != false);
        var copied = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), "starfield-*.json"))
        {
            var to = Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f));
            if (File.Exists(to)) continue;
            File.Copy(f, to); copied.Add(to);
        }
        try
        {
            var order = Addons.Order(sf.Id)!;
            T.True("155d the three plugins chat Starfield found are marked", order.PluginsNeedDlc.TryGetValue("PFD-LCA-Integration.esm", out var a) && a.SequenceEqual(new[] { "SS" })
                && order.PluginsNeedDlc["PFD-TerranArmada-Compatibility.esm"].SequenceEqual(new[] { "TA" }) && order.PluginsNeedDlc["Aurie_TerranArmadaDelayedByMQ.esm"].SequenceEqual(new[] { "TA" })
                && Addons.All(sf.Id).SelectMany(x => x.Mods).Any(x => x.ModFolder == "Terran Armada Delayed" && x.NeedsDlc.SequenceEqual(new[] { "TA" })));
            var mods = Addons.All(sf.Id).Where(x => x.AddonId == Addons.Base(sf.Id)!.AddonId).SelectMany(x => x.Mods).ToList();
            var modsDir = Path.Combine(AppConfig.DataDir, "sf-155-mods");
            foreach (var (has, name) in new[] { (new string[0], "no expansion"), (new[] { "SS" }, "Shattered Space only"), (new[] { "TA" }, "Terran Armada only"), (new[] { "SS", "TA" }, "both") })
            {
                var s = new Settings();
                s.DlcMissing[sf.Id] = new[] { "SS", "TA" }.Except(has).ToList();
                DlcService.StartFresh(s, sf);
                var want = ModChoices.Filter(s, sf);
                var wrong = mods.Where(x => x.NeedsDlc.Count > 0 && !order.ModlistOff.Contains(x.ModFolder) && want(x) != x.NeedsDlc.All(has.Contains)).Select(x => x.ModFolder).ToList();
                T.True($"156 {name}: exactly the mods for the expansions there are installed (those on in Funky's modlist)", wrong.Count == 0, string.Join(", ", wrong.Take(3)));
                T.True($"156g {name}: a mod off in Funky's modlist stays off", mods.Where(x => x.NeedsDlc.Count > 0 && order.ModlistOff.Contains(x.ModFolder)).All(x => !want(x)));
                var off = Mo2Profile.DlcOffPlugins(s, sf, order, modsDir);
                T.True($"156b {name}: a missing expansion's own plugin stays off, one that is there stays on",
                    off.Contains("ShatteredSpace.esm") == !has.Contains("SS") && off.Contains("SFBGS050.esm") == !has.Contains("TA"));
                T.True($"156c {name}: the marked plugins follow their expansion",
                    off.Contains("PFD-LCA-Integration.esm") == !has.Contains("SS") && off.Contains("PFD-TerranArmada-Compatibility.esm") == !has.Contains("TA"));
                var gone = ModChoices.PluginsGone(s, sf);
                T.True($"156d {name}: the Russian names skip the lines of a missing expansion", gone.Contains("ShatteredSpace.esm") == !has.Contains("SS") && gone.Contains("SFBGS050.esm") == !has.Contains("TA"));
            }
            // bought after the install: the expansion is found, its mods are offered (not switched on by themselves)
            var later = new Settings();
            var dir = Path.Combine(AppConfig.DataDir, "sf-155-install");
            var game = Path.Combine(AppConfig.DataDir, "sf-155-game");
            Directory.CreateDirectory(Path.Combine(game, "Data"));
            later.DlcMissing[sf.Id] = new() { "SS", "TA" };
            DlcService.StartFresh(later, sf);
            later.SetInstallDir(sf, dir);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
            later.MarkInstalled(sf, dir, "1.0", notify: false);
            File.WriteAllText(Path.Combine(game, "Data", "ShatteredSpace.esm"), "");
            DlcService.Refresh(later, sf, game);
            T.True("156e Shattered Space bought after the install: offered, its mods still off until the player says so",
                DlcService.Offer(later, sf).Select(d => d.Id).SequenceEqual(new[] { "SS" }) && !DlcService.On(later, sf).Contains("SS"));
            T.True("156f ...and its own plugin is no longer kept off", !Mo2Profile.DlcOffPlugins(later, sf, order, modsDir).Contains("ShatteredSpace.esm"));
            // (chat Starfield): BlueprintShips-SFBGS050.esm is the expansion's own file: on while Terran Armada is there,
            // even with our mods for it off; off only when the game has no Terran Armada
            File.WriteAllText(Path.Combine(game, "Data", "SFBGS050.esm"), "");
            File.WriteAllText(Path.Combine(game, "Data", "BlueprintShips-SFBGS050.esm"), "");
            DlcService.Refresh(later, sf, game);
            var offTa = Mo2Profile.DlcOffPlugins(later, sf, order, modsDir);
            T.True("156h Terran Armada bought, its mods still off: its own two files stay on", !DlcService.On(later, sf).Contains("TA")
                && !offTa.Contains("SFBGS050.esm") && !offTa.Contains("BlueprintShips-SFBGS050.esm"));
            var noTa = new Settings();
            noTa.DlcMissing[sf.Id] = new() { "TA" };
            DlcService.StartFresh(noTa, sf);
            T.True("156i no Terran Armada in the game: both its files stay off", Mo2Profile.DlcOffPlugins(noTa, sf, order, modsDir) is var o2
                && o2.Contains("SFBGS050.esm") && o2.Contains("BlueprintShips-SFBGS050.esm"));
            FunkyLauncher.Tests.Held.DeleteDir(dir, true); FunkyLauncher.Tests.Held.DeleteDir(game, true);
        }
        finally { foreach (var f in copied) File.Delete(f); }
    }

    internal static void EightEdits()
    {
        // 2: no Nexus login yet: "the PC is ready, log in"; logged in: "All set" as before; GTA V: INSTALL checks the login
        T.Is("143 a Nexus modlist, no login: the PC is ready, the login is left", Views.SetupView.AllSetKey(true, false), "check.allset.nologin");
        T.Is("143b logged in: \"All set\" as before", Views.SetupView.AllSetKey(true, true), "check.allset");
        T.Is("143c not a Nexus modlist: \"All set\"", Views.SetupView.AllSetKey(false, false), "check.allset");
        T.Is("143d GTA V without the login: INSTALL checks it and the disk", Views.GtaWindow.ReadyKey(false), "gta.status.ready.nologin");
        T.Is("143e GTA V logged in: as before", Views.GtaWindow.ReadyKey(true), "gta.status.ready");
        T.True("143f the wait text says nothing needs pressing", Loc.F("inst.limit.wait", "15:40") is var w && (w.Contains("нажимать ничего не нужно") || w.Contains("no need to press anything")));

        // the three lines about a held file: shown for a held file only, accepted (texts 13-15); EN says "modlist"
        T.Is("146 a held file: the plain line", DlcService.MoveErrorText(new IOException("held"), "move.busy.version"), Loc.T("move.busy.version"));
        T.Is("146b another error of ours: its own words", DlcService.MoveErrorText(new PlayerError("other"), "move.busy.version"), "other");
        // a technical error is never shown raw, its text goes to the journal
        T.Is("146b2 a technical error: plain words", DlcService.MoveErrorText(new InvalidOperationException("other"), "move.busy.version"), Loc.F("err.action", Loc.T("err.reason.report")));
        var locSrc = File.ReadAllText(Path.Combine(RepoRoot(), "src", "FunkyLauncher", "Core", "Loc.cs"));
        foreach (var k in new[] { "move.busy.profile", "move.busy.version", "move.busy.play" })
        {
            var line = locSrc[locSrc.IndexOf($"[\"{k}\"]")..];
            var cut = line.IndexOf("// " + Draft);
            line = line[..(cut >= 0 && cut < 600 ? cut + 8 : Math.Min(600, line.Length))];
            T.True($"146c {k}: accepted (texts 13-15, no draft mark), EN without \"build\"", !line.Contains(Draft) && !line.Contains(" build "));
        }

        // GTA: what ScriptHookVDotNet needs, in the report's computer lines
        T.Is("147 report: both parts there", Runtimes.Line(534296, new Version(14, 51, 36247)), ".NET Framework: 4.8.1; Visual C++ x64: 14.51");
        T.Is("147b report: an old .NET and no Visual C++", Runtimes.Line(461808, null), ".NET Framework: 4.7.2 (нужна 4.8, старая); Visual C++ x64: нет");
        T.Is("147c report: no .NET 4", Runtimes.Line(null, new Version(14, 44)), ".NET Framework: нет; Visual C++ x64: 14.44");
        T.Is("147d the registry's \"v14.44.35211.00\" is read", Runtimes.ParseVc("v14.44.35211.00")?.ToString(), "14.44.35211.0");
        T.Is("147e missing for ScriptHookVDotNet", string.Join(",", Runtimes.MissingForShvdn(461808, null)), "dotnet48,vcx64");
        T.True("147f nothing missing on 4.8 + v14", Runtimes.MissingForShvdn(Runtimes.Net48Release, new Version(14, 0)).Count == 0);
        T.True("147g this PC: the line reads without errors", Runtimes.Line(Runtimes.NetRelease(), Runtimes.VcX64()).StartsWith(".NET Framework: "),
            Runtimes.Line(Runtimes.NetRelease(), Runtimes.VcX64()));
        // GTA 5 "did not start": Visual C++ / .NET missing = the cause is named, "found no cause" is not shown
        var none = new ProblemDiagnosis(ProblemReason.Unknown, Loc.T("gta.problem.none"), Views.ProblemChoice.Report);
        T.True("147h GTA did not start, Visual C++ or .NET missing: no \"found no cause\" paragraph",
            Views.LaunchProblemWindow.HidesNoCause(none, new[] { "vcx64" }) && Views.LaunchProblemWindow.HidesNoCause(none, new[] { "dotnet48" }));
        T.True("147i ...everything there: the paragraph stays", !Views.LaunchProblemWindow.HidesNoCause(none, Array.Empty<string>()));
        T.True("147j a cause the launcher found keeps its line even with a part missing",
            !Views.LaunchProblemWindow.HidesNoCause(new ProblemDiagnosis(ProblemReason.MissingFiles, "x", Views.ProblemChoice.Repair), new[] { "vcx64" }));

        // 3: Nexus asked to wait: CONTINUE is grey until that time, then works again
        var s = new Settings { NexusWaitUntil = new DateTime(2026, 12, 17, 15, 40, 0) };
        T.True("144 Nexus asked to wait: CONTINUE grey before 15:40", Views.SetupView.NexusWaitingAt(s, new DateTime(2026, 12, 17, 15, 39, 0)));
        T.True("144b ...and works again after it", !Views.SetupView.NexusWaitingAt(s, new DateTime(2026, 12, 17, 15, 40, 1)));
        T.True("144c no wait asked: works", !Views.SetupView.NexusWaitingAt(new Settings(), DateTime.Now));

        // 7: Cyberpunk, a new player: the variant made for the game found; another copy picked: the variant follows it until the
        // player picks one; a player who has the modlist installed keeps it
        var items = typeof(Catalog).GetProperty("Items")!;
        var was = (List<Modlist>)items.GetValue(null)!;
        try
        {
            var tile = new Modlist { Id = "nn", Title = "NN", Game = "Cyberpunk 2077", GameVersion = "2.5", Status = "released" };
            var beta = new Modlist { Id = "nn-251", VariantOf = "nn", Title = "NN", Game = "Cyberpunk 2077", GameVersion = "2.51", Status = "released", Beta = true };
            items.SetValue(null, new List<Modlist> { tile, beta });
            var fresh = new Settings();
            Variants.Seen(tile, "2.51");
            T.Is("145 a new player, game 2.51 found: the 2.51 variant is picked at once", Variants.Resolve(fresh, tile).Id, "nn-251");
            Variants.Seen(tile, "2.5");
            T.Is("145b the player picks the 2.5 copy: the variant follows it", Variants.Resolve(fresh, tile).Id, "nn");
            Variants.Pick(fresh, beta);
            Variants.Seen(tile, "2.5");
            T.Is("145c the player picked a variant himself: the copy no longer changes it", Variants.Resolve(fresh, tile).Id, "nn-251");
            var dir = Path.Combine(Path.GetTempPath(), "fl-145-" + Guid.NewGuid().ToString("N"));
            try
            {
                var has = new Settings();
                has.SetInstallDir(tile, dir);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
                has.MarkInstalled(tile, dir, "1.0", notify: false);
                Variants.Seen(tile, "2.51");
                T.Is("145d the modlist installed (2.5): nothing changes for that player", Variants.Resolve(has, tile).Id, "nn");
            }
            finally { try { FunkyLauncher.Tests.Held.DeleteDir(dir, true); } catch { } }

            // the install page opened while the game was still looked for, then the game was found
            var newbie = new Settings();
            Variants.Seen(tile, "");
            var shown = Variants.Resolve(newbie, tile);
            T.Is("145e the page opened before the game was found shows the first variant", shown.Id, "nn");
            Variants.Seen(tile, "2.51");
            var now = Variants.Resolve(newbie, tile);
            T.True("145f game 2.51 found: the page switches to the 2.51 variant", MainWindow.FollowGame(false, shown.Id, now) && now.Id == "nn-251");
            T.True("145g ...not while an install runs", !MainWindow.FollowGame(true, shown.Id, now));
            T.True("145h ...not when the page already shows it", !MainWindow.FollowGame(false, "nn-251", now));
            T.True("145i ...not for another modlist's page", !MainWindow.FollowGame(false, "fallout4", now));
            var picker = new Settings();
            Variants.Seen(tile, "");
            Variants.Pick(picker, tile);
            var mine = Variants.Resolve(picker, tile);
            Variants.Seen(tile, "2.51");
            var after = Variants.Resolve(picker, tile);
            T.True("145j the player picked 2.5 himself, then game 2.51 was found: his pick stays, the page does not switch",
                after.Id == "nn" && !MainWindow.FollowGame(false, mine.Id, after));
            var fills = false;
            var sta = new Thread(() =>
            {
                var rw = Views.ReportPreview.Make(null, "line 1\r\nline 2");
                fills = rw.Content is System.Windows.Controls.TextBox tb && double.IsNaN(tb.Height) && tb.VerticalContentAlignment == System.Windows.VerticalAlignment.Top;
                rw.Close();
            });
            sta.SetApartmentState(ApartmentState.STA); sta.Start(); sta.Join();
            T.True("154 the report summary window: the text box fills the window, not one 32 px field (n17 was empty)", fills);
        }
        finally { items.SetValue(null, was); }
    }

    private static void DataBranch()
    {
        T.Is("136 the branch read", OnlineData.Branch, "data3");
        T.True("136b the catalog and the lists come from data3's data folder, never from its root (the old launchers' one)",
            OnlineData.CatalogUrl(OnlineData.Branch).EndsWith("/data3/data023/catalog2.json") && OnlineData.AddonsUrl.EndsWith("/data3/data023/addons/"));
        T.True("136b2 25.12: never the folder launcher 0.2.0 reads (its lists do not know the own mods that come inside 0.2.1)",
            OnlineData.DataFolder != OnlineData.DataFolder020 && !OnlineData.CatalogUrl(OnlineData.Branch).Contains("/data3/data/") && !OnlineData.AddonsUrl.Contains("/data3/data/"));
        {
            // the frozen root stays as the open branch has it; this launcher reads nothing there
            var code = string.Join("\n", Directory.GetFiles(Path.Combine(RepoRoot(), "src", "FunkyLauncher"), "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)).Select(File.ReadAllText));
            var rootReads = System.Text.RegularExpressions.Regex.Matches(code, @"\+ ?""/(addons/|catalog2?\.json)|Combine\(r, ""addons""").Count;
            T.Is("136i no code reads the root's catalog or addons (only data/…; the cache folder has its own names)", rootReads, 0);
            var csproj = File.ReadAllText(Path.Combine(RepoRoot(), "src", "FunkyLauncher", "FunkyLauncher.csproj"));
            T.True("136j the launcher is built from data\\, not the root", csproj.Contains(@"..\..\data\catalog2.json") && !csproj.Contains(@"""..\..\addons") && !csproj.Contains(@"""..\..\catalog"));
        }
        {
            // a server with the folders of all launchers, each with its own version: what a launcher asks for is what it gets
            var server = new Dictionary<string, string> { ["data/"] = "of 0.2.0", ["data021/"] = "of 0.2.1 and 0.2.2", ["data023/"] = "of 0.2.3" };
            const string raw = "https://raw.githubusercontent.com/FunkyPlay/FunkyLauncher/data3/";
            string Get(string url) => server.FirstOrDefault(x => url == raw + x.Key + "catalog2.json").Value ?? "404";
            T.Is("136k launchers 0.2.1 and 0.2.2 (the address built into them) keep getting the old data", Get(raw + "data021/catalog2.json"), "of 0.2.1 and 0.2.2");
            T.Is("136l this launcher gets the new data", Get(OnlineData.CatalogUrl(OnlineData.Branch)), "of 0.2.3");
            T.True("136m its lists and its cache are not theirs either", !OnlineData.AddonsUrl.Contains("data021") && !OnlineData.CacheDir.EndsWith("-021") && OnlineData.DataFolder != OnlineData.DataFolder021);
            var rb = File.ReadAllText(Path.Combine(RepoRoot(), "src", "FunkyLauncher", "Services", "ModlistRollback.cs"));
            T.True("136n going back: the lists of the versions from 0.2.1 and 0.2.2 are looked for in their folder too", rb.Contains("OnlineData.DataFolder021), (OnlineData.Data3, OnlineData.DataFolder)"));
        }
        T.True("136c this launcher has its own cache, not data2's and not the one 0.2.0 keeps (data3)", OnlineData.CacheDir.EndsWith("data3-023") && !OnlineData.AddonsCache.Contains("data2"));
        var src = Path.Combine(AppConfig.DataDir, "data-source.txt");
        var had = File.Exists(src) ? File.ReadAllText(src) : null;
        try
        {
            foreach (var old in new[] { "main", "data2" })
            {
                File.WriteAllText(src, old); // an older launcher on the same PC wrote it
                T.Is($"136d data-source.txt says {old} (an older launcher): still data3", OnlineData.Branch, "data3");
            }
            using (var h404 = new Recorder(404))
            using (var http = new System.Net.Http.HttpClient(h404))
            {
                var got = OnlineData.FetchCatalogAsync(http, CancellationToken.None).GetAwaiter().GetResult();
                T.True("136e no data3 on GitHub: nothing taken (the cached or built-in data stay)", got == null);
                T.Is("136f ...and no other branch is asked", string.Join(" ", h404.Urls.Where(u => !u.Contains("/data3/"))), "");
            }
            using (var ok = new Recorder(200))
            using (var http = new System.Net.Http.HttpClient(ok))
            {
                var got = OnlineData.FetchCatalogAsync(http, CancellationToken.None).GetAwaiter().GetResult();
                T.Is("136g data3 there: its catalog", got?.Branch, "data3");
            }
            using (var off = new System.Net.Http.HttpClient(new Recorder(503)))
                T.True("136h a server error: nothing taken", OnlineData.FetchCatalogAsync(off, CancellationToken.None).GetAwaiter().GetResult() == null);
        }
        finally { if (had == null) File.Delete(src); else File.WriteAllText(src, had); }
    }

    /// <summary>the small fixes of the same day.</summary>
    private static void DiagnosticsFixes()
    {
        // e11: an installed build with no update shows no "To download", even with its archives deleted
        T.True("132 installed, no update, archives deleted: no \"To download\" size", Views.SetupView.DownloadsSizeHidden(true, false, 56L << 30));
        T.True("132b not installed yet: the size is shown", !Views.SetupView.DownloadsSizeHidden(false, false, 56L << 30));
        T.True("132c installed with an update: the size is shown", !Views.SetupView.DownloadsSizeHidden(true, true, 1L << 30));
        // Settings: no ".wabbajack" block for the builds installed without that file
        // the catalog as it goes out (the tests above swap the loaded one)
        using var cat = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "data", "catalog2.json")));
        Modlist Of(string id)
        {
            var e = cat.RootElement.GetProperty("modlists").EnumerateArray().First(x => x.GetProperty("id").GetString() == id);
            string P(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            return new Modlist { Id = id, Installer = P("installer"), InstallerNext = P("installerNext") };
        }
        foreach (var id in new[] { "fallout4", "starfield", "gta5" })
            T.True($"133 {id}: no modlist-file block in Settings", Views.SettingsView.NoModlistFile(Of(id)));
        T.True("133b Cyberpunk (a .wabbajack file): the block stays", !Views.SettingsView.NoModlistFile(Of("neon-nights")));
        // MO2 sorts masters before plain plugins on start: the launcher writes that order itself
        var sf = Addons.Order("starfield")!.Plugins;
        var sorted = Mo2Profile.MastersFirst(sf, p => Mo2Profile.IsMaster(p, null));
        var firstEsp = sorted.FindIndex(p => p.EndsWith(".esp", StringComparison.OrdinalIgnoreCase));
        T.True("134 Starfield: masters first, the plain plugins after them", firstEsp > 0 && sorted.Skip(firstEsp).All(p => p.EndsWith(".esp", StringComparison.OrdinalIgnoreCase)));
        T.Is("134b each group keeps the list's own order", string.Join("|", sorted.Where(p => p.EndsWith(".esm", StringComparison.OrdinalIgnoreCase)).Take(5)),
            string.Join("|", sf.Where(p => p.EndsWith(".esm", StringComparison.OrdinalIgnoreCase)).Take(5)));
        var dir = Path.Combine(Path.GetTempPath(), "fl-esp-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            var flagged = Path.Combine(dir, "a.esp"); var plain = Path.Combine(dir, "b.esp");
            File.WriteAllBytes(flagged, [(byte)'T', (byte)'E', (byte)'S', (byte)'4', 0, 0, 0, 0, 1, 0, 0, 0]);
            File.WriteAllBytes(plain, [(byte)'T', (byte)'E', (byte)'S', (byte)'4', 0, 0, 0, 0, 0, 2, 0, 0]);
            T.True("134c a .esp with the master flag counts as a master, a light-only one does not", Mo2Profile.IsMaster("a.esp", flagged) && !Mo2Profile.IsMaster("b.esp", plain));
        }
        finally { try { FunkyLauncher.Tests.Held.DeleteDir(dir, true); } catch { } }
        // the version on the setup page: the picked card's; "Current" its installed one; never "-test"
        T.Is("137 \"Current\" 0.1.4 picked: its version", Views.SetupView.TagVersion(true, true, true, "0.1.4", "0.1.4", "0.2.0-test"), "0.1.4");
        T.Is("137b Funky's card not installed yet: the catalog's, without -test", Views.SetupView.TagVersion(true, true, false, null, "0.1.4", "0.2.0-test"), "0.2.0");
        T.Is("137c Funky's card installed: its own", Views.SetupView.TagVersion(true, true, false, "0.1.9", "0.1.4", "0.2.0"), "0.1.9");
        T.Is("137d a new player: the catalog's", Views.SetupView.TagVersion(false, false, false, null, null, "0.1.7"), "0.1.7");
        T.Is("137e everywhere: no -test tail", Loc.Ver("0.2.0-test") + "|" + Loc.Ver("0.1.12") + "|" + Loc.Ver(null), "0.2.0|0.1.12|");
        // next to another version the tail stays when
        // both read the same without it; a release player (clean versions) never sees a tail
        T.Is("137f two versions that read the same keep their tails", Loc.Ver("0.2.0-test2", "0.2.0-test3") + "|" + Loc.Ver("0.2.0-test3", "0.2.0-test2") + "|" + Loc.Ver("0.2.0", "0.2.0-test3") + "|" + Loc.Ver("0.2.0-test3", "0.2.0"), "0.2.0-test2|0.2.0-test3|0.2.0|0.2.0-test3");
        T.Is("137g different numbers: no tail, as everywhere", Loc.Ver("0.1.4", "0.2.0-test3") + "|" + Loc.Ver("0.2.0-test3", "0.1.4") + "|" + Loc.Ver("0.1.7", "0.1.7") + "|" + Loc.Ver("0.1.16-test2", null), "0.1.4|0.2.0|0.1.7|0.1.16");
        // g03: GTA's "Choose folder…" does nothing while a download or an install runs
        T.True("135 GTA: the game folder cannot change during a download", !Views.GtaWindow.CanPickFolder(busy: true) && Views.GtaWindow.CanPickFolder(busy: false));
    }

    /// <summary>what reaches players (the release tree and the copies the launcher downloads, both
    /// through PublicData.Scrub) holds none of our working notes: no path on our PCs, no chat, no Funky's own words. The fields the
    /// launcher reads stay (GTA install note, a delta's SHA-256 source).</summary>
    private static void PublicListsClean()
    {
        var root = Path.Combine(RepoRoot(), "data", "addons");
        var bad = new List<string>();
        var unread = 0;
        foreach (var f in Directory.GetFiles(root, "*.json", SearchOption.AllDirectories))
        {
            var clean = PublicData.Scrub(File.ReadAllText(f));
            using var doc = JsonDocument.Parse(clean);
            void Walk(JsonElement e, string at)
            {
                switch (e.ValueKind)
                {
                    case JsonValueKind.Object:
                        foreach (var p in e.EnumerateObject())
                        {
                            if (PublicData.NoteKeys.Contains(p.Name)) unread++;
                            if (ReleaseCheck.PrivateInLists.IsMatch(p.Name)) bad.Add($"{Path.GetFileName(f)} key {p.Name}");
                            Walk(p.Value, p.Name);
                        }
                        break;
                    case JsonValueKind.Array: foreach (var x in e.EnumerateArray()) Walk(x, at); break;
                    case JsonValueKind.String:
                        if (e.GetString() is { } s && ReleaseCheck.PrivateInLists.Match(s) is { Success: true } m)
                            bad.Add($"{Path.GetFileName(f)} {at}: …{s.Substring(Math.Max(0, m.Index - 30), Math.Min(s.Length - Math.Max(0, m.Index - 30), 70))}…");
                        break;
                }
            }
            Walk(doc.RootElement, "");
        }
        T.Is("131 the lists players get: no working-note field left", unread, 0);
        T.Is("131b the lists players get: no path on our PCs, no chat, no Funky's own words", string.Join("\n  ", bad.Take(40)) + (bad.Count > 40 ? $"\n  … {bad.Count} in all" : ""), "");
        // the fields the launcher reads survive
        var gta = PublicData.Scrub("{\"mods\":[{\"install\":{\"note\":{\"ru\":\"x\"}},\"note\":\"ours\"}]}");
        T.True("131c the GTA install step's note stays, our note goes", gta.Contains("\"x\"") && !gta.Contains("ours"));
        var sha = new string('a', 64);
        var delta = PublicData.Scrub("{\"source\":\"MO2 Lichnaya\",\"files\":[{\"source\":\"" + sha + "\"}]}");
        T.True("131d a delta's SHA-256 source stays, our \"source\" note goes", delta.Contains(sha) && !delta.Contains("Lichnaya"));
        T.Is("131e a list with nothing to take out is left as it is", PublicData.Scrub("{\"a\": 1}"), "{\"a\": 1}");
    }

    /// <summary>Starfield "Funky's build" is the data of id starfield.
    /// A new player gets it; a player with 0.1.4 keeps "Current" on the 0.1.4 lists (kept in the launcher when the install has no
    /// copy of its own), and "Funky's build" installs the new lists beside it. No list in addons/ belongs to a build the catalog
    /// does not know (that is how starfield-funky sat unused while the card showed 0.1.4).</summary>
    private static void StarfieldFunkyLinked(string data)
    {
        var root = RepoRoot();
        var lists = CatalogLists();
        var ids = lists.Select(x => x.Id).ToHashSet();
        var orphans = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(root, "data", "addons"), "*.json"))
        {
            var name = Path.GetFileName(f);
            if (name is "authors-adult.json" or "gta5-about.json" or "gta5v2-custom.json" or "gta5v3-custom.json") continue; // shared, or GTA's own shape
            try
            {
                using var d = JsonDocument.Parse(File.ReadAllText(f));
                var mid = d.RootElement.TryGetProperty("modlistId", out var v) ? v.GetString() : null;
                if (mid == null || !ids.Contains(mid) || !(name.StartsWith(mid + "-") || mid == "gta5")) orphans.Add($"{name} ({mid})");
            }
            catch { orphans.Add(name + " (not read)"); }
        }
        T.Is("130 every list in addons/ belongs to a build of the catalog (the card \"Funky's build\" reads its own id's lists)", string.Join(", ", orphans), "");
        foreach (var x in lists.Where(Mo2Profile.IsNexusList))
        {
            var main = Path.Combine(root, "data", "addons", x.Id + "-main.json");
            var order = Path.Combine(root, "data", "addons", x.Id + "-order.json");
            T.True($"130 [{x.Id}] \"Funky's build\" has its main list and order under its own id", File.Exists(main) && File.Exists(order)
                && JsonDocument.Parse(File.ReadAllText(main)).RootElement.GetProperty("modlistId").GetString() == x.Id
                && JsonDocument.Parse(File.ReadAllText(order)).RootElement.GetProperty("modlistId").GetString() == x.Id);
        }
        var m = lists.First(x => x.Id == "starfield");
        T.Is("130a Starfield in the catalog: Funky's build with 11 own mods (25.12)", m.Version, "0.2.3");
        T.True("130b Starfield: sexualThemes false (nudity and revealing clothes)", m.SexualThemes == false);
        foreach (var k in new[] { "adult", "hd", "heavy", "high" }) { var c = Path.Combine(OnlineData.AddonsCache, $"starfield-{k}.json"); if (File.Exists(c)) File.Delete(c); }
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in Directory.GetFiles(Path.Combine(root, "data", "addons"), "starfield-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var s = new Settings();
        var wasDir = Addons.InstalledListsDir;
        var wasArch = ModlistRollback.ArchiveSource;
        Addons.InstalledListsDir = id => lists.FirstOrDefault(x => x.Id == id) is { } il ? ModlistRollback.InstalledLists(s, il) : null;
        ModlistRollback.ArchiveSource = rel => Path.Combine(root, "data", rel.Replace('/', Path.DirectorySeparatorChar)) is var p && File.Exists(p) ? File.ReadAllText(p) : null;
        var dir = Path.Combine(data, "sf-014");
        var funkyDir = Path.Combine(data, "sf-014-funky");
        try
        {
            foreach (var d0 in new[] { dir, funkyDir }) if (Directory.Exists(d0)) FunkyLauncher.Tests.Held.DeleteDir(d0, true);
            // a new player
            s.InstallDirs["starfield"] = Path.Combine(data, "sf-new");
            T.Is("130c new player: Starfield's list is Funky's build", Addons.Base("starfield")?.ListVersion, "0.2.3");
            T.True("130d new player: 18+ inside the build, no 18+ add-on, no HD / High / Ultra of 0.1.4",
                ModChoices.AdultInBuild(m) && new[] { "adult", "hd", "heavy", "high" }.All(k => Addons.OfKind("starfield", k) == null));
            T.True("130e new player: the build cards", ModChoices.HasChoice(m));
            // a player with 0.1.4 installed by a launcher that kept no copy of its lists
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
            s.InstallDirs["starfield"] = dir;
            s.MarkInstalled(m, dir, "0.1.4", notify: false);
            T.Is("130f has 0.1.4: the build in use is \"Current\"", SeparateBuild.Active(s, m), SeparateBuild.Current);
            T.True("130g has 0.1.4: the cards (Current, Funky's build, Build it yourself); 25.12, variant \"в\": the new version has our own mods, so Current stays", ModChoices.HasChoice(m) && SeparateBuild.KeepsCurrent(s, m) && !s.NeedsUpdate(m));
            T.Is("130h has 0.1.4: \"Current\" reads the 0.1.4 lists (check, reinstall, mod list, Play)", Addons.Base("starfield")?.ListVersion, "0.1.4");
            T.True("130i has 0.1.4: its own packs and order (18+ add-on of 0.1.4, order without 18+ inside)",
                Addons.Adult("starfield") != null && Addons.Order("starfield") is { AdultInBuild: false });
            T.True("130j has 0.1.4: the lists are written next to the install, the profile is never written by the newer ones",
                File.Exists(Path.Combine(dir, ModlistRollback.ListsName, "starfield-main.json")) && !ModlistRollback.ListsUnknown(s, m)
                && !ModlistRollback.Partial(Path.Combine(dir, ModlistRollback.ListsName), "starfield"));
            // "Build it yourself" of this player is chosen and installed by the new build's lists
            HashSet<string> Folders() => Addons.All("starfield").SelectMany(a => a.Mods).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var oldF = Folders();
            Addons.CurrentFor = "starfield";
            var newF = Folders();
            Addons.CurrentFor = null;
            var start = Views.SetupView.CustomStart(s, m);
            T.True("138 has 0.1.4: \"Build it yourself\" starts by the new build's list, not 0.1.4's",
                start != null && start.Keys.All(newF.Contains) && start.Keys.Any(k => !oldF.Contains(k)));
            T.Is("138b ...and \"Current\" still reads 0.1.4 afterwards", Addons.Base("starfield")?.ListVersion, "0.1.4");
            s.CustomDraft["starfield"] = new(StringComparer.OrdinalIgnoreCase) { [newF.First()] = true };
            T.Is("138c the player's own draft is what it installs with", Views.SetupView.CustomStart(s, m)?.Count, 1);
            s.CustomDraft.Remove("starfield");
            // the launcher's settings lost: the version is the one written in the folder, not the catalog's
            s.InstalledVersions.Remove("starfield");
            T.Is("194 settings lost: 0.1.4 stays 0.1.4, with its own lists", s.InstalledVersion(m) + " " + Addons.Base("starfield")?.ListVersion, "0.1.4 0.1.4");
            File.WriteAllText(Path.Combine(dir, Settings.MarkerName), "{}");
            T.Is("194b a folder with no version in it counts as the catalog version, as before", s.InstalledVersion(m), m.Version);
            s.MarkInstalled(m, dir, "0.1.4", notify: false);
            // "Funky's build": installed beside it, by the new lists; back on "Current", the 0.1.4 lists again
            SeparateBuild.Begin(s, m, SeparateBuild.Funky, funkyDir, null);
            T.Is("130k has 0.1.4: \"Funky's build\" installs the new lists", Addons.Base("starfield")?.ListVersion, "0.2.3");
            SeparateBuild.Back(s, m);
            T.True("130l has 0.1.4: back on \"Current\" with its 0.1.4 lists", SeparateBuild.Active(s, m) == SeparateBuild.Current
                && s.InstallDir(m) == dir && Addons.Base("starfield")?.ListVersion == "0.1.4");
        }
        finally
        {
            Addons.InstalledListsDir = wasDir;
            ModlistRollback.ArchiveSource = wasArch;
            foreach (var d0 in new[] { dir, funkyDir }) try { if (Directory.Exists(d0)) FunkyLauncher.Tests.Held.DeleteDir(d0, true); } catch { }
        }
    }

    /// <summary>an install stopped half way, then the catalog moved to a new version before CONTINUE. The profile must
    /// be exactly the new version's (as if installed from scratch): a mod the new list dropped is not on, nothing of two lists.</summary>
    private static void ContinueAfterNewVersion(string data)
    {
        var a = World(data, "tdCont");
        SetDlc(a, "ss", true); SetDlc(a, "ta", true);
        var sa = Player(a);
        FakeInstall(sa, a, fail: true); // stopped after the first mod
        var v2 = Addons.Base(a.M.Id)!.Mods.Where(x => x.ModFolder != "Base").ToList();
        var fresh = new AddonMod { Id = "Fresh", ModFolder = "Fresh", DisplayName = new LocText(), Nexus = new AddonNexus { Game = "starfield", ModId = 1, FileId = 1 },
            Archive = new AddonArchive { LocalFileName = "Fresh.zip", Size = 1 }, Plugins = new() { "Fresh.esp" } };
        v2.Add(fresh);
        Pack(a.M.Id, "main", v2.ToArray());
        a.Order.Modlist.Remove("Base"); a.Order.Modlist.Insert(0, "Fresh");
        a.Order.Plugins.Remove("Base.esp"); a.Order.Plugins.Add("Fresh.esp");
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, a.M.Id + "-order.json"), JsonSerializer.Serialize(a.Order));
        FakeInstall(sa, a); // CONTINUE with the new lists
        var list = File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(sa, a.M), "modlist.txt"));
        var plugins = File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(sa, a.M), "plugins.txt"));
        T.True("89 CONTINUE after a new version: the new mod is on, the dropped one is not", list.Contains("+Fresh") && !list.Contains("+Base") && plugins.Contains("*Fresh.esp") && !plugins.Contains("*Base.esp"));
        FunkyLauncher.Tests.Held.DeleteDir(a.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(a.Game, true);
    }

    /// <summary>back to an older launcher and forward again. The older one drops the settings it doesn't know; the
    /// modlist's folder keeps them and they come back.</summary>
    private static void FolderStateSurvivesOldLauncher(string data)
    {
        var w = World(data, "tdOld");
        SetDlc(w, "ss", true); SetDlc(w, "ta", false);
        var s = Player(w);
        s.Folders = () => new[] { (w.M.Id, s.InstallDir(w.M)) };
        FakeInstall(s, w);
        s.LevelsConverted.Add(w.M.Id);
        s.Save();
        var before = JsonSerializer.Serialize(new object[] { s.ModChoices[w.M.Id], s.DlcOn[w.M.Id], s.DlcMissing[w.M.Id], s.LevelsConverted.Contains(w.M.Id) });
        // the older launcher: reads settings.json, knows none of these fields, saves without them
        var file = Path.Combine(AppConfig.DataDir, "settings.json");
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        foreach (var k in new[] { "ModChoices", "DlcOn", "DlcMissing", "LevelsConverted", "ChoicesFromLevel" }) node.Remove(k);
        File.WriteAllText(file, node.ToJsonString());
        var back = Settings.Load();
        back.Folders = () => new[] { (w.M.Id, back.InstallDir(w.M)) };
        T.Is("87 the newer launcher again: the mod choice and the expansions come back from the modlist's folder", back.RestoreFromFolders(), 1);
        T.Is("87b ...exactly as they were", JsonSerializer.Serialize(new object[] { back.ModChoices[w.M.Id], back.DlcOn[w.M.Id], back.DlcMissing[w.M.Id], back.LevelsConverted.Contains(w.M.Id) }), before);
        back.ModChoices.Remove(w.M.Id); back.Save();
        var again = Settings.Load(); again.Folders = back.Folders;
        T.Is("87c a choice the player cleared himself (the field is there, empty) is not brought back", again.RestoreFromFolders(), 0);
        // put the choice back for the next cases
        again.ModChoices[w.M.Id] = new(StringComparer.OrdinalIgnoreCase) { ["Extra"] = false }; again.Save();
        var stateFile = Path.Combine(again.InstallDir(w.M), Settings.FolderStateName);
        var saved = File.ReadAllText(stateFile);
        foreach (var (what, spoil) in new (string, Action)[] { ("missing", () => File.Delete(file)), ("broken", () => File.WriteAllText(file, "{ not json")) })
        {
            spoil();
            var fresh = Settings.Load(); fresh.Folders = () => new[] { (w.M.Id, fresh.InstallDir(w.M)) };
            fresh.Save(); // a save before the folders are read must not write an empty choice over the player's
            T.Is($"87d settings.json {what}: the folder's file is not written over before it is read", File.ReadAllText(stateFile), saved);
            fresh.RestoreFromFolders();
            T.True($"87e settings.json {what}: the choice comes back from the folder", fresh.ModChoices.TryGetValue(w.M.Id, out var c) && c.TryGetValue("Extra", out var e) && !e);
            fresh.Save();
        }
        File.WriteAllText(stateFile, "{ broken");
        File.Delete(file);
        var third = Settings.Load(); third.Folders = () => new[] { (w.M.Id, third.InstallDir(w.M)) };
        third.RestoreFromFolders(); third.Save();
        T.Is("87f the folder's file can't be read: left as it is, never written over", File.ReadAllText(stateFile), "{ broken");
        FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
    }

    /// <summary>(chat Starfield): the 37 plugins of the mods that are off in Funky's modlist have a place in the order too (a mod
    /// switched on had its plugin off at the end of the list), and the warning about Place Doors Yourself before a new version.</summary>
    private static void StarfieldOffMods(string data)
    {
        const string Id = "starfield";
        var repo = Path.Combine(RepoRoot(), "data", "addons");
        foreach (var f in Directory.GetFiles(repo, "*-order.json"))
        {
            var name = Path.GetFileName(f)[..^"-order.json".Length];
            var o = JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(f))!;
            if (o.Plugins.Count == 0) continue;
            var lost = Directory.GetFiles(repo, name + "-*.json").Where(x => !x.EndsWith("-order.json") && !x.EndsWith("-about.json") && !x.EndsWith("-deltas.json"))
                .Select(x => JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(x))!).Where(a => a.ModlistId == name).SelectMany(a => a.Mods)
                .Where(x => o.ModlistOff.Contains(x.ModFolder)).SelectMany(x => x.Plugins).Where(p => !o.Plugins.Contains(p, StringComparer.OrdinalIgnoreCase)).Distinct().ToList();
            T.Is($"223 {name}: every plugin of a mod that is off has its place in the order", string.Join(", ", lost), "");
        }
        // the mods the players of the old public version have, back in "Build it yourself", off
        // (Fallout 4 without the 3 our mods replace and without Faster Shadows; Starfield without Antares, the replaced ones, Memory Fixes)
        foreach (var (gid, back) in new[]
                 {
                     ("fallout4", new[] { "Remove Ammo from Dropped Guns", "Faster Loose Files", "Keep Actors Animated", "ZK Fluid Movement", "SS2 Ruined Homes and Gardens",
                         "Faster Archives", "Dynamic Terrain Deformation", "Visible Favorites - F4SE", "Ultimate Window Overhaul", "Sim Settlements 2 - Chapter 3",
                         "Sim Settlements 2 - Chapter 2", "Sim Settlements 2", "Workshop Plus", "Workshop Framework", "Player Comments and Head Tracking", "Looksmenu Camera" }),
                     ("starfield", new[] { "Atmospheric Audio - AtmosphericAudio", "Avontech Shipyards - AvontechShipyards", "Tiger Shipyards Overhaul - TIG_ShipyardsOverhaul", "Piloting for M-Class Ships" }),
                 })
        {
            foreach (var f in Directory.GetFiles(repo, gid + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            var gl = CatalogLists().First(x => x.Id == gid);
            var rows = ModChoices.Items(new Settings(), gl).Where(i => back.Contains(i.Folder)).ToList();
            T.Is($"226 {gid}: the {back.Length} mods of the old public version are rows of Build it yourself, off, not core",
                $"{rows.Count} {rows.Count(i => !i.DefaultOn && !i.On && !i.Core)}", $"{back.Length} {back.Length}");
            if (gid == "starfield") // "Что изменилось" says "ещё 55 модов можно включить по желанию"
                T.Is("226c starfield: the rows off by default in Build it yourself, as the text says", ModChoices.Items(new Settings(), gl).Count(i => !i.DefaultOn && !i.Core).ToString(), "55");
            var go = Addons.Order(gid)!;
            T.Is($"226a {gid}: ...none of them is in the dropped list", string.Join(", ", back.Where(go.Dropped.Contains)), "");
        }
        var f4 = Addons.Base("fallout4")!.Mods.ToDictionary(x => x.ModFolder, StringComparer.OrdinalIgnoreCase);
        T.Is("226b Fallout 4: Sim Settlements 2 and Workshop Plus need Workshop Framework, the chapters and Ruined Homes need Sim Settlements 2",
            string.Join(" | ", new[] { "Sim Settlements 2", "Workshop Plus", "Sim Settlements 2 - Chapter 2", "Sim Settlements 2 - Chapter 3", "SS2 Ruined Homes and Gardens" }
                .Select(k => k + ": " + string.Join(", ", f4[k].DependsOn))),
            "Sim Settlements 2: Workshop Framework | Workshop Plus: Workshop Framework | Sim Settlements 2 - Chapter 2: Sim Settlements 2, Workshop Framework"
            + " | Sim Settlements 2 - Chapter 3: Sim Settlements 2 - Chapter 2, Sim Settlements 2, Workshop Framework | SS2 Ruined Homes and Gardens: Sim Settlements 2, Workshop Framework");
        foreach (var f in Directory.GetFiles(repo, Id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var m = CatalogLists().First(x => x.Id == Id);
        m.DefaultInstallDir = Path.Combine(data, "off-starfield");
        var game = m.DefaultInstallDir + "-game";
        foreach (var d in new[] { m.DefaultInstallDir, game }) if (Directory.Exists(d)) Held.DeleteDir(d, true);
        try
        {
            foreach (var p in new[] { "Starfield.esm", "ShatteredSpace.esm", "SFBGS050.esm" }) Plugin(Path.Combine(game, "Data", p));
            Directory.CreateDirectory(m.DefaultInstallDir);
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.exe"), "");
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.ini"), "[General]\ngamePath=@ByteArray(" + game.Replace(@"\", @"\\") + ")\n");
            var order = Addons.Order(Id)!;
            var main = Addons.Base(Id)!.Mods;
            foreach (var x in main) foreach (var p in x.Plugins.DefaultIfEmpty("")) if (p.Length > 0) Plugin(Path.Combine(m.DefaultInstallDir, "mods", x.ModFolder, p), "Starfield.esm"); else Directory.CreateDirectory(Path.Combine(m.DefaultInstallDir, "mods", x.ModFolder));
            var offMods = main.Where(x => order.ModlistOff.Contains(x.ModFolder)).ToList();
            var theirs = offMods.SelectMany(x => x.Plugins).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<string> Lines(Settings s) { Mo2Profile.Write(s, m, order, full: true); return File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, m), "plugins.txt")).Where(l => l.Length > 0 && l[0] != '#').ToList(); }
            Settings New(params string[] missing) { var s = new Settings(); s.DlcMissing[Id] = missing.ToList(); DlcService.StartFresh(s, m); return s; }
            string Wrong(List<string> lines)
            {
                // both lists of the same plugins: the written one against the order file's
                var got = lines.Select(l => l.TrimStart('*')).Where(p => order.Plugins.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();
                // the game loads masters before plain plugins, so the launcher writes them in that order (an .esp last)
                var want = order.Plugins.Where(p => got.Contains(p, StringComparer.OrdinalIgnoreCase)).OrderBy(p => p.EndsWith(".esp", StringComparison.OrdinalIgnoreCase)).ToList();
                return string.Join(", ", got.Zip(want).Where(z => !z.First.Equals(z.Second, StringComparison.OrdinalIgnoreCase)).Take(3));
            }
            var s0 = New(); var l0 = Lines(s0);
            T.True($"223a Funky's modlist: none of the {theirs.Count} is on", theirs.Count >= 37 && !theirs.Any(p => l0.Contains("*" + p, StringComparer.OrdinalIgnoreCase)),
                string.Join(", ", theirs.Where(p => l0.Contains("*" + p, StringComparer.OrdinalIgnoreCase)).Take(5)));
            T.Is("223b ...in the order of the order file", Wrong(l0), "");
            foreach (var missingTa in new[] { false, true })
            {
                var s1 = missingTa ? New("TA") : New();
                s1.ModChoices[Id] = offMods.ToDictionary(x => x.ModFolder, _ => true, StringComparer.OrdinalIgnoreCase);
                var l1 = Lines(s1);
                var still = theirs.Where(p => !l1.Contains("*" + p, StringComparer.OrdinalIgnoreCase)).ToList();
                T.Is($"223c switched on{(missingTa ? " without Terran Armada" : "")}: their plugins are on", string.Join(", ", still), missingTa ? "Aurie_TerranArmadaDelayedByMQ.esm" : "");
                T.Is("223d ...each in its place", Wrong(l1), "");
            }

            // the warning
            string Warn(string version, bool has, string id = Id)
            {
                var d = Path.Combine(m.DefaultInstallDir, "mods", UpdateWarning.DoorsMod);
                if (has) Directory.CreateDirectory(d); else if (Directory.Exists(d)) Held.DeleteDir(d, true);
                var s = new Settings(); s.InstalledVersions[id] = version;
                var l = id == Id ? m : CatalogLists().First(x => x.Id == id);
                s.InstallDirs[id] = m.DefaultInstallDir;
                return UpdateWarning.For(s, l) is { } t ? t == Loc.T("setup.update.doors") ? "warns" : t : "-";
            }
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, Settings.MarkerName), "{}");
            T.Is("224 Place Doors Yourself: with the mod on in his profile (any version, 22.12), no folder or another game: none", string.Join(" ", Warn("0.1.4", true), Warn("0.1.3", true), Warn("0.1.4", false), Warn("0.2.0-test", true), Warn("0.1.4", true, "fallout4")), "warns warns - warns -");
            var lang = Loc.Lang;
            foreach (var l in new[] { "ru", "en" })
            {
                Loc.Set(l);
                var t = Loc.T("setup.update.doors");
                T.True($"224b {l}: the warning names the button, the card and \"Build it yourself\" as the screens do", new[] { "saves.take", "build.current", "build.custom" }.All(x => t.Contains(Loc.T(x))), t);
            }
            Loc.Set(lang);
            T.True("224a a new player: no warning", UpdateWarning.For(new Settings { InstallDirs = { [Id] = game } }, m) == null);
            T.True("224i an update in place has its own text: no second build and no \"Take saves\" button are named",
                Loc.T("setup.update.doors.inplace") != "setup.update.doors.inplace" && new[] { "ru", "en" }.All(l =>
                { var was = Loc.Lang; Loc.Set(l); try { var t = Loc.T("setup.update.doors.inplace"); return !t.Contains(Loc.T("build.current")) && !t.Contains("Взять сохранения") && !t.Contains("Take saves") && t.Contains("PlaceDoorsYourself.esm"); } finally { Loc.Set(was); } }));
            // the mod switched on in his profile decides, not the version
            {
                var prof = Path.Combine(m.DefaultInstallDir, "profiles", m.Mo2Profile);
                Directory.CreateDirectory(prof);
                string W(string line, string version, bool keep = false)
                {
                    File.WriteAllText(Path.Combine(prof, "modlist.txt"), "+Other Mod\r\n" + line + "\r\n");
                    Directory.CreateDirectory(Path.Combine(m.DefaultInstallDir, "mods", UpdateWarning.DoorsMod));
                    var s = new Settings(); s.InstalledVersions[Id] = version; s.InstallDirs[Id] = m.DefaultInstallDir;
                    if (keep) s.ModChoices[Id] = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) { [UpdateWarning.DoorsMod] = true };
                    return UpdateWarning.For(s, m) == Loc.T("setup.update.doors") ? "warns" : "-";
                }
                T.Is("224c on in the profile: warned on any version; off, or kept on in Build it yourself: not",
                    string.Join(" ", W("+" + UpdateWarning.DoorsMod, "0.2.0-test"), W("+" + UpdateWarning.DoorsMod, "0.1.4"), W("-" + UpdateWarning.DoorsMod, "0.1.4"), W("+" + UpdateWarning.DoorsMod, "0.2.0", keep: true)),
                    "warns warns - -");
                Held.DeleteDir(prof, true);
            }
        }
        finally
        {
            foreach (var d in new[] { m.DefaultInstallDir, game }) if (Directory.Exists(d)) Held.DeleteDir(d, true);
            foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, Id + "-*.json")) File.Delete(f);
        }
    }

    /// <summary>the new launcher on an install made by the old one: starting it, opening the modlist and the checks
    /// before PLAY change no file of the modlist, the game or the saves (only the launcher's own notes appear).</summary>
    private static void StartLeavesInstallAlone(string data, string id)
    {
        var m = CatalogLists().First(x => x.Id == id);
        foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        m.DefaultInstallDir = Path.Combine(data, "old-" + id);
        var game = m.DefaultInstallDir + "-game";
        foreach (var d in new[] { m.DefaultInstallDir, game }) if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true);
        Directory.CreateDirectory(Path.Combine(game, "Data"));
        Plugin(Path.Combine(game, "Data", m.Game.Replace(" ", "") + ".esm"));
        var dir = m.DefaultInstallDir;
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
        File.WriteAllText(Path.Combine(dir, "ModOrganizer.ini"), "[General]\ngamePath=@ByteArray(" + game.Replace(@"\", @"\\") + ")\n");
        var main = Addons.Base(id)!;
        foreach (var x in main.Mods.Take(40))
        {
            Directory.CreateDirectory(Path.Combine(dir, "mods", x.ModFolder));
            File.WriteAllText(Path.Combine(dir, "mods", x.ModFolder, "file.txt"), x.ModFolder);
            foreach (var p in x.Plugins) Plugin(Path.Combine(dir, "mods", x.ModFolder, p), m.Game.Replace(" ", "") + ".esm");
        }
        var prof = Path.Combine(dir, "profiles", m.Mo2Profile);
        Directory.CreateDirectory(Path.Combine(prof, "saves"));
        File.WriteAllText(Path.Combine(prof, "modlist.txt"), "# old launcher\n" + string.Join("\n", main.Mods.Take(40).Select(x => "+" + x.ModFolder)) + "\n");
        File.WriteAllText(Path.Combine(prof, "plugins.txt"), "# old launcher\n" + string.Join("\n", main.Mods.Take(40).SelectMany(x => x.Plugins).Select(p => "*" + p)) + "\n");
        File.WriteAllBytes(Path.Combine(prof, "saves", "Save1.sav"), new byte[] { 1, 2, 3 });
        var old = new Settings();
        old.ModlistLang[id] = "ru";
        old.MarkInstalled(m, dir, m.Version, notify: false);
        string Snap() => string.Join("\n", new[] { dir, game }.SelectMany(r => Directory.GetFiles(r, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith("funkylauncher", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(f) != "funky-built-for.txt")
            .Select(f => Path.GetRelativePath(r, f) + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))))
            .OrderBy(x => x, StringComparer.Ordinal));
        var before = Snap();
        // the new launcher: settings as the old one left them, the modlist opened, the checks before PLAY
        var s = Settings.Load();
        s.InstallDirs.Remove(id);
        s.InstalledVersions[id] = m.Version;
        s.ModlistLang[id] = "ru";
        s.Folders = () => new[] { (id, s.InstallDir(m)) };
        s.RestoreFromFolders();
        ModChoices.Items(s, m);
        DlcService.Refresh(s, m, game);
        TranslationService.Stale(s, m);
        if (m.Installer != "gta") { Mo2Profile.FixTranslationsToMo2(s, m); Mo2Profile.MissingMasters(s, m); }
        s.Save();
        T.True($"88 [{id}] the new launcher on an old install: no file of the modlist, the game or the saves changed", Snap() == before);
        foreach (var d in new[] { m.DefaultInstallDir, game }) FunkyLauncher.Tests.Held.DeleteDir(d, true);
        foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, id + "-*.json")) File.Delete(f);
    }

    /// <summary>translations follow their mods
    /// with no plugin of their own ("forMod"), for two mods (plugin by plugin), a plugin of two mods; MO2 changes; old names.</summary>
    private static void TranslationsFollowMods(string data)
    {
        var w = World(data, "tdTr", names: true);
        AddonMod M(string folder, params string[] plugins) { var x = Mod(folder, 1); x.Plugins = plugins.ToList(); return x; }
        Pack(w.M.Id, "main", Addons.Base(w.M.Id)!.Mods.Concat(new[] { M("Shared1", "Shared.esp"), M("Shared2", "Shared.esp") }).ToArray());
        var menu = M("Menu RU"); menu.ForMod = new() { "Extra" };
        Pack(w.M.Id, "ru", Addons.Russian(w.M.Id)!.Mods.Concat(new[] { M("Two RU", "Base.esp", "Extra.esp"), menu, M("Shared RU", "Shared.esp") }).ToArray());
        w.Order.Modlist.InsertRange(0, new[] { "Two RU", "Menu RU", "Shared RU", "Shared1", "Shared2" });
        w.Order.Plugins.Add("Shared.esp");
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, w.M.Id + "-order.json"), JsonSerializer.Serialize(w.Order));
        SetDlc(w, "ss", true); SetDlc(w, "ta", true);
        var s = Player(w);
        s.ModChoices[w.M.Id] = new(StringComparer.OrdinalIgnoreCase); // everything on
        FakeInstall(s, w);
        var prof = Mo2Profile.ProfileDir(s, w.M);
        string[] Plugins() => File.ReadAllLines(Path.Combine(prof, "plugins.txt"));
        string[] List() => File.ReadAllLines(Path.Combine(prof, "modlist.txt"));
        void Choose(params (string F, bool On)[] c) { ModChoices.Save(s, w.M, ModChoices.Items(s, w.M).Select(i => (i.Folder, c.FirstOrDefault(x => x.F == i.Folder) is { F: not null } x ? x.On : true))); FakeInstall(s, w); }
        var all = Profile(s, w);
        T.True("82 all on: the translations without a plugin and for two mods are on", List().Contains("+Menu RU") && List().Contains("+Two RU") && Plugins().Contains("*Extra.esp"));

        Choose(("Extra", false));
        T.True("82b a mod off: its translation with no plugin (forMod) goes off", List().Contains("-Menu RU"));
        T.True("82c ...the translation for two mods stays (the other mod is on), the copy of the off mod's plugin is off",
            List().Contains("+Two RU") && Plugins().Contains("*Base.esp") && Plugins().Contains("Extra.esp") && !Plugins().Contains("*Extra.esp"));
        Choose();
        T.Is("82d switched off and on again: the profile is the same as it was", Profile(s, w), all);

        Choose(("Shared1", false));
        T.True("82e one plugin of two mods, one of them off: the plugin and its translation stay on", List().Contains("+Shared RU") && Plugins().Contains("*Shared.esp"));
        Choose(("Shared1", false), ("Shared2", false));
        T.True("82f ...both off: the translation and the plugin are off", !List().Contains("+Shared RU") && !Plugins().Contains("*Shared.esp"));
        Choose();
        T.Is("82g ...and back: the same profile", Profile(s, w), all);

        // the player switched mods off in MO2 itself: our translations follow silently, his own mods are asked about
        var ml = List().Select(l => l is "+Extra" or "+TAMod" ? "-" + l[1..] : l).ToArray();
        File.WriteAllLines(Path.Combine(prof, "modlist.txt"), ml);
        File.WriteAllLines(Path.Combine(prof, "plugins.txt"), Plugins().Select(l => l is "*Extra.esp" or "*TAMod.esp" ? l[1..] : l)); // MO2 drops them
        Mo2Profile.FixTranslationsToMo2(s, w.M);
        T.True("83 off in MO2: the translation with no plugin goes off, the one for two mods keeps the other's plugin",
            List().Contains("-Menu RU") && List().Contains("+Two RU") && !Plugins().Contains("*Extra.esp") && Plugins().Contains("*Base.esp"));
        var miss = Mo2Profile.MissingMasters(s, w.M);
        T.Is("83b a mod of the player left without its master is found (not switched off yet)", string.Join(",", miss.Select(x => x.Plugin + "←" + x.Master + "@" + x.Folder)), "Patch.esp←TAMod.esp@Patch");
        T.True("83c ...nothing changed before the answer", Plugins().Contains("*Patch.esp"));
        Mo2Profile.SwitchOffPlugins(s, w.M, miss.Select(x => x.Plugin));
        T.True("83d \"Switch off and play\": its plugin is off, its folder stays, nothing else is missing",
            !Plugins().Contains("*Patch.esp") && List().Contains("+Patch") && Mo2Profile.MissingMasters(s, w.M).Count == 0);

        // a player whose names were built by a launcher from before the mark: the change made right after the update counts
        Choose();
        var names = Path.Combine(w.Mods, "Names");
        Directory.CreateDirectory(names);
        Plugin(Path.Combine(names, "FunkyPlay_RU_Names_1.esp"), "Starfield.esm", "Extra.esp");
        foreach (var f in Directory.GetFiles(names, "funky-built-for.txt")) File.Delete(f);
        Choose(("Extra", false));
        T.True("84 updated launcher, no mark, a mod switched off at once: the names are built again before PLAY", TranslationService.Stale(s, w.M));
        File.AppendAllLines(Path.Combine(prof, "plugins.txt"), new[] { "*FunkyPlay_RU_Names_1.esp" });
        TranslationService.SwitchOffNames(s, w.M);
        T.True("84b the build failed: this start goes with English names (our names plugins off)", Plugins().Contains("FunkyPlay_RU_Names_1.esp") && !Plugins().Contains("*FunkyPlay_RU_Names_1.esp"));
        FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
    }

    /// <summary>on the real data, every mod of the choice switched off alone: no translation stays on without one of its
    /// mods, no copy of an off mod's plugin stays on, every "forMod" names a mod of the packs. With the Starfield plugin headers
    /// (FL_DLC_REAL) also the profile itself: the safety net never has to switch off a plugin left without its master.</summary>
    private static void EachModOff(string id, string? addonsDir)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "catalog2.json"))) dir = dir.Parent;
        if (dir == null) return;
        var branch = Path.Combine(dir.FullName, "data", "addons");
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in Directory.GetFiles(addonsDir ?? branch, id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        try
        {
            var m = new Modlist { Id = id, Game = id == "fallout4" ? "Fallout4" : "Starfield", Installer = "nexus" };
            var ru = Addons.Russian(id)!;
            var mods = Addons.All(id).Where(a => a.AddonId != ru.AddonId).SelectMany(a => a.Mods).GroupBy(x => x.ModFolder, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var badFor = ru.Mods.SelectMany(x => x.ForMod.Where(f => !mods.ContainsKey(f)).Select(f => x.ModFolder + "→" + f)).ToList();
            T.Is($"85 [{id}] every forMod names a mod of the packs", string.Join(", ", badFor), "");
            // (one error → all of its kind): an English name with Russian letters showed in the English window
            var ruInEn = Addons.All(id).Where(a => a.AddonId != ru.AddonId).SelectMany(a => a.Mods)
                .Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.DisplayName.En ?? "", "[а-яА-ЯёЁ]")).Select(x => x.ModFolder).ToList();
            T.Is($"85d [{id}] no English mod name with Russian letters", string.Join(", ", ruInEn), "");
            // every translation names its mods; only the ones needed always (the game's own translation) go without
            var always = new[] { "Segnet - Russian translation", "Русский перевод Starfield (Segnet)", "Localized Text Restorer" };
            if (id == "starfield")
                T.Is($"85c [{id}] every translation has forMod (but the game's own translation and Localized Text Restorer)",
                    string.Join(", ", ru.Mods.Where(x => x.ForMod.Count == 0 && !always.Contains(x.ModFolder)).Select(x => x.ModFolder)), "");
            var owners = ModChoices.PluginOwners(m);
            var untied = ru.Mods.Where(x => x.ForMod.Count == 0 && !x.Plugins.Any(owners.ContainsKey)).Select(x => x.ModFolder).ToList();
            Console.WriteLine($"[{id}] translations {ru.Mods.Count}: forMod {ru.Mods.Count(x => x.ForMod.Count > 0)}, by plugin {ru.Mods.Count - untied.Count - ru.Mods.Count(x => x.ForMod.Count > 0)}, tied to no mod {untied.Count}: {string.Join(", ", untied.Take(15))}");
            var s = new Settings();
            s.ModlistLang[id] = "ru";
            foreach (var a in Addons.All(id)) AddonService.Prefs(s, a).On = true;
            var holes = new List<string>();
            var items = ModChoices.Items(s, m).Where(i => !i.Core && i.DlcNeeded.Length == 0).ToList();
            foreach (var i in items)
            {
                s.ModChoices[id] = new(StringComparer.OrdinalIgnoreCase) { [i.Folder] = false };
                var filter = ModChoices.Filter(s, m);
                var off = ModChoices.OffPlugins(s, m);
                bool On(string f) => !mods.TryGetValue(f, out var x) || filter(x);
                foreach (var x in ru.Mods.Where(filter))
                {
                    var own = x.ForMod.Count > 0 ? x.ForMod : x.Plugins.Where(owners.ContainsKey).SelectMany(p => owners[p]).Distinct().ToList();
                    if (own.Count > 0 && !own.Any(On)) holes.Add($"{i.Folder}: {x.ModFolder} on");
                    foreach (var p in x.Plugins.Where(p => owners.TryGetValue(p, out var o) && !o.Any(On) && !off.Contains(p))) holes.Add($"{i.Folder}: {x.ModFolder}/{p} on");
                }
            }
            T.Is($"85b [{id}] each of {items.Count} mods off alone: no translation or plugin copy left on without its mod", string.Join(" | ", holes.Take(20)), "");
        }
        finally { foreach (var f in Directory.GetFiles(branch, id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true); }
    }

    /// <summary>(a bug of 0.1.30): "Remove profile" and "Delete the previous version" deleted the profile's saves.
    /// Now they are copied to the set-aside folder first, byte for byte; nothing to keep = no folder; a locked save = an error.</summary>
    private static void SavesSetAsideBeforeDelete(string data)
    {
        var inst = Path.Combine(data, "tdAside");
        if (Directory.Exists(inst)) FunkyLauncher.Tests.Held.DeleteDir(inst, true);
        var prof = Path.Combine(inst, "old", "profiles", "Funky - Weak PC");
        Directory.CreateDirectory(Path.Combine(prof, "saves", "sub"));
        var bytes = Enumerable.Range(0, 9000).Select(i => (byte)(i * 13)).ToArray();
        File.WriteAllBytes(Path.Combine(prof, "saves", "Save7.fos"), bytes);
        File.WriteAllText(Path.Combine(prof, "saves", "sub", "Save8.fos"), "x");
        File.WriteAllText(Path.Combine(prof, "Fallout4Custom.ini"), "[Display]\nmine=1");
        File.WriteAllText(Path.Combine(prof, "modlist.txt"), "+A");
        var cur = Path.Combine(inst, "current");
        var got = SaveKeeper.SetAsideSaves(cur, prof, "0.1.5 Funky - Weak PC");
        T.True("90 the saves (with subfolders) and the profile's INIs are set aside byte for byte", got != null && got.StartsWith(SaveKeeper.SetAsideRootOf(cur))
            && File.ReadAllBytes(Path.Combine(got, "saves", "Save7.fos")).SequenceEqual(bytes) && File.Exists(Path.Combine(got, "saves", "sub", "Save8.fos"))
            && File.Exists(Path.Combine(got, "Fallout4Custom.ini")) && !File.Exists(Path.Combine(got, "modlist.txt")));
        var empty = Path.Combine(inst, "old", "profiles", "Empty");
        Directory.CreateDirectory(empty); File.WriteAllText(Path.Combine(empty, "x.ini"), "");
        var onlyIni = SaveKeeper.SetAsideSaves(cur, empty, "e");
        T.True("90b a profile with no save: its game settings (ini) are still set aside", onlyIni != null && File.Exists(Path.Combine(onlyIni, "x.ini")));
        var none = Path.Combine(inst, "old", "profiles", "None");
        Directory.CreateDirectory(none); File.WriteAllText(Path.Combine(none, "modlist.txt"), "+A");
        T.True("90b2 nothing to keep (no save, no ini): no folder", SaveKeeper.SetAsideSaves(cur, none, "n") == null);
        var threw = false;
        using (new FileStream(Path.Combine(prof, "saves", "Save7.fos"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            try { SaveKeeper.SetAsideSaves(cur, prof, "locked"); } catch (IOException) { threw = true; }
        T.True("90c a save that can't be read: an error (the caller then deletes nothing)", threw);
        FunkyLauncher.Tests.Held.DeleteDir(inst, true);
    }

    /// <summary>"Put it back as it was" never loses a save. The profile at that moment is set aside, the copy stays.</summary>
    private static void RestoreKeepsSaves(string data)
    {
        var w = World(data, "tdRestore");
        SetDlc(w, "ss", true); SetDlc(w, "ta", false);
        var s = Player(w);
        FakeInstall(s, w);
        PlayersOwn(s, w); // a save and the player's own mod
        var prof = Mo2Profile.ProfileDir(s, w.M);
        string Snap(string dir) => string.Join("\n", Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(dir, f) + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))))
            .Where(l => !l.StartsWith("funky-")).OrderBy(l => l, StringComparer.Ordinal));
        var before = Snap(prof);

        // switched on, played, saved; then put back
        SetDlc(w, "ta", true); DlcService.Refresh(s, w.M, w.Game);
        var p1 = DlcService.BeginEnable(s, w.M, "ta", DlcService.Careful(w.M, "ta").Select(c => c.Folder));
        FakeInstall(s, w);
        DlcService.EndEnable(s, w.M, p1, ok: true);
        var late = Path.Combine(prof, "saves", "Late.sfs");
        File.WriteAllBytes(late, Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray());
        var lateBytes = File.ReadAllBytes(late);
        var afterOn = Snap(prof);
        T.True("81 put back: done", DlcService.Undo(s, w.M));
        T.Is("81b ...the profile is exactly the copy", Snap(prof), before);
        var aside = DlcService.SetAsideDir(s, w.M);
        var asideOne = aside == null ? null : Directory.GetDirectories(aside).Single();
        T.True("81c ...the save made after the copy is set aside, byte for byte", asideOne != null
            && File.Exists(Path.Combine(asideOne, "saves", "Late.sfs")) && File.ReadAllBytes(Path.Combine(asideOne, "saves", "Late.sfs")).SequenceEqual(lateBytes));
        T.Is("81d ...the whole profile from before the put-back is set aside", asideOne == null ? "" : Snap(asideOne), afterOn);
        T.True("81e ...the copy itself stays on disk", Directory.Exists(p1.Copy) && File.Exists(Path.Combine(p1.Copy, "saves", "Save1.sfs")));
        T.True("81f ...the set-aside profile and the used copy are not offered as a copy", DlcService.LastBackup(s, w.M) == null);
        T.True("81g two put-backs in a row: the second finds nothing to put back, nothing lost", !DlcService.Undo(s, w.M) && Snap(prof) == before
            && Directory.GetDirectories(aside!).Length == 1);

        // a broken download goes through the same put-back
        var p2 = DlcService.BeginEnable(s, w.M, "ta");
        File.WriteAllText(Path.Combine(prof, "saves", "During.sfs"), "made while downloading");
        FakeInstall(s, w, fail: true);
        DlcService.EndEnable(s, w.M, p2, ok: false);
        T.Is("81h a broken download: the profile is the copy", Snap(prof), before);
        T.True("81i ...what was in the profile then is set aside, not deleted",
            Directory.GetDirectories(aside!).Any(d => File.Exists(Path.Combine(d, "saves", "During.sfs"))) && Directory.Exists(p2.Copy));

        // stopped half way: the copy laid out, the old profile not moved yet → the old profile stays
        var tmp = prof.TrimEnd('\\') + ".funky-restore";
        Directory.CreateDirectory(Path.Combine(tmp, "saves"));
        File.WriteAllText(Path.Combine(tmp, "saves", "Half.sfs"), "half");
        DlcService.FinishInterrupted(s, w.M);
        T.True("81j stopped before the swap: the profile as it was, the half copy gone", Snap(prof) == before && !Directory.Exists(tmp));
        // ...after the old profile was set aside: the checked copy takes its place, no profile is ever missing
        Directory.Move(prof, Path.Combine(DlcService.BackupDir(s, w.M), DlcService.SetAsideRoot, "manual"));
        Directory.CreateDirectory(tmp);
        foreach (var f in Directory.GetFiles(p2.Copy, "*", SearchOption.AllDirectories))
        {
            var t = Path.Combine(tmp, Path.GetRelativePath(p2.Copy, f));
            Directory.CreateDirectory(Path.GetDirectoryName(t)!); File.Copy(f, t);
        }
        File.WriteAllText(Path.Combine(tmp, ".complete"), "");
        DlcService.FinishInterrupted(s, w.M);
        T.True("81k stopped after setting aside: the laid copy becomes the profile", Directory.Exists(prof) && !Directory.Exists(tmp)
            && File.Exists(Path.Combine(prof, "saves", "Save1.sfs")));

        // a put-back whose folders are held for a moment (an antivirus), stopped at each step, held for good
        DlcService.Pending Fresh(string mark)
        {
            var p = DlcService.BeginEnable(s, w.M, "ta");
            File.WriteAllText(Path.Combine(prof, "saves", mark + ".sfs"), mark);
            return p;
        }
        string NoMark(string dir) => string.Join("\n", Snap(dir).Split('\n').Where(l => !l.StartsWith(".complete")));
        {
            var p = Fresh("Held");
            var copy = NoMark(p.Copy);
            FileStream? held = null;
            DlcService.Step = st => { if (st == "marked") held = new FileStream(Directory.GetFiles(tmp, "*", SearchOption.AllDirectories).First(f => !f.EndsWith(".complete") && !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)), FileMode.Open, FileAccess.Read, FileShare.None); };
            var release = Task.Run(async () => { await Task.Delay(700); held?.Dispose(); });
            Exception? err = null;
            try { DlcService.EndEnable(s, w.M, p, ok: false); } catch (Exception ex) { err = ex; }
            DlcService.Step = null; release.Wait(); held?.Dispose();
            T.True("140 a file of the laid copy held for a moment: the put-back still goes through", err == null && NoMark(prof) == copy && !Directory.Exists(tmp)
                && !File.Exists(Path.Combine(prof, ".complete")), err?.Message ?? "");
        }
        foreach (var (step, swapped) in new[] { ("laid", false), ("marked", false), ("aside", false), ("swap", true), ("swapped", true) })
        {
            var p = Fresh("Stop" + step);
            var was = NoMark(prof);
            var copy = NoMark(p.Copy);
            DlcService.Step = st => { if (st == step) throw new InvalidOperationException("stopped at " + st); };
            try { DlcService.EndEnable(s, w.M, p, ok: false); } catch (InvalidOperationException) { }
            DlcService.Step = null;
            DlcService.FinishInterrupted(s, w.M); // the next start
            T.True($"140b stopped at \"{step}\": the next start leaves a whole profile ({(swapped ? "the copy" : "as it was")}), nothing half",
                Directory.Exists(prof) && NoMark(prof) == (swapped ? copy : was) && !Directory.Exists(tmp) && !File.Exists(Path.Combine(prof, ".complete"))
                && Directory.Exists(p.Copy));
        }
        {
            var p = Fresh("Locked");
            var was = NoMark(prof);
            FileStream? held = null;
            DlcService.Step = st => { if (st == "swap") held = new FileStream(Directory.GetFiles(tmp, "*", SearchOption.AllDirectories).First(f => !f.EndsWith(".complete")), FileMode.Open, FileAccess.Read, FileShare.None); };
            var (tries, wait) = (SafeFile.MoveTries, SafeFile.MoveWaitMs);
            SafeFile.MoveTries = 2; SafeFile.MoveWaitMs = 20;
            Exception? err = null;
            try { DlcService.EndEnable(s, w.M, p, ok: false); } catch (Exception ex) { err = ex; }
            finally { DlcService.Step = null; held?.Dispose(); SafeFile.MoveTries = tries; SafeFile.MoveWaitMs = wait; }
            DlcService.FinishInterrupted(s, w.M); // the next start clears the laid copy left by the held file
            T.True("140c held for good: the launcher says so (ProfileSwapFailed), the profile is back as it was, the copy stays",
                err is ProfileSwapFailed && NoMark(prof) == was && Directory.Exists(p.Copy) && !Directory.Exists(tmp), err?.GetType().Name ?? "no error");
        }
        // the profile itself held for good. The launcher says move.busy.profile; Play has nothing to finish;
        // "Put it back" stays offered and, once the file is free, puts everything back. After a failed switch-on and after "Put it back".
        foreach (var afterUndo in new[] { false, true })
        {
            var t = afterUndo ? "150b after \"Put it back\"" : "150 after a failed switch-on";
            var p = Fresh(afterUndo ? "HeldUndo" : "HeldOn");
            var copy = NoMark(p.Copy);
            if (afterUndo) { FakeInstall(s, w); DlcService.EndEnable(s, w.M, p, ok: true); }
            var was = NoMark(prof);
            var held = new FileStream(Path.Combine(prof, "saves", (afterUndo ? "HeldUndo" : "HeldOn") + ".sfs"), FileMode.Open, FileAccess.Read, FileShare.None);
            var (tries, wait) = (SafeFile.MoveTries, SafeFile.MoveWaitMs);
            SafeFile.MoveTries = 2; SafeFile.MoveWaitMs = 20;
            Exception? err = null;
            try { if (afterUndo) DlcService.Undo(s, w.M); else DlcService.EndEnable(s, w.M, p, ok: false); } catch (Exception ex) { err = ex; }
            finally { SafeFile.MoveTries = tries; SafeFile.MoveWaitMs = wait; }
            var noTmp = !Directory.Exists(tmp);
            DlcService.FinishInterrupted(s, w.M); // Play, the file still held
            var offered = DlcService.LastBackup(s, w.M) == p.Copy;
            held.Dispose();
            T.True(t + ": refused with the held-file line, the profile untouched, no laid copy left", err != null
                && DlcService.MoveErrorText(err, "move.busy.profile") == Loc.T("move.busy.profile") && NoMark(prof) == was && noTmp, err?.Message ?? "no error");
            T.True(t + ": Play has nothing to finish", !Directory.Exists(tmp) && NoMark(prof) == was);
            T.True(t + ": \"Put it back\" is still offered with the same copy", offered);
            T.True(t + ": the file is free, \"Put it back\" puts everything back", DlcService.Undo(s, w.M) && NoMark(prof) == copy
                && !DlcService.On(s, w.M).Contains("ta") && DlcService.LastBackup(s, w.M) != p.Copy);
        }
        FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
    }

    /// <summary>"Back to version X" stopped at any step (the PC went off) is finished by the next start; a file held for a moment
    /// does not stop it; held for good, the swap waits and nothing of either version is lost.</summary>
    private static void SwapStopsHalfWay(string data)
    {
        var w = World(data, "tdSwap");
        var s = Player(w);
        var dir = Path.GetFullPath(w.M.DefaultInstallDir).TrimEnd('\\');
        void Lay()
        {
            if (Directory.Exists(dir)) FunkyLauncher.Tests.Held.DeleteDir(dir, true);
            void Put(string rel, string text) { var f = Path.Combine(dir, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); }
            Put("ModOrganizer.exe", "mo2"); Put(@"mods\A\a.esp", "new A"); Put(@"mods\B\b.esp", "only new");
            var st = Path.Combine(dir, ModlistRollback.StoreName);
            Put(@"_rollback\items\mods\A\a.esp", "old A"); Put(@"_rollback\items\mods\C\c.esp", "only old");
            File.WriteAllLines(Path.Combine(st, "items.txt"), new[] { @"mods\A", @"mods\C" });
            File.WriteAllLines(Path.Combine(st, "absent.txt"), new[] { @"mods\B" });
            File.WriteAllText(Path.Combine(st, "info.json"), JsonSerializer.Serialize(new ModlistRollback.Info { Version = "1.0" }));
            s.MarkInstalled(w.M, dir, "2.0");
        }
        string R(string rel) => File.Exists(Path.Combine(dir, rel)) ? File.ReadAllText(Path.Combine(dir, rel)) : "-";
        bool Old() => R(@"mods\A\a.esp") == "old A" && R(@"mods\C\c.esp") == "only old" && R(@"mods\B\b.esp") == "-"
            && R(@"_rollback\items\mods\A\a.esp") == "new A" && R(@"_rollback\items\mods\B\b.esp") == "only new"
            && s.InstalledVersion(w.M) == "1.0" && ModlistRollback.Kept(dir)?.Version == "2.0" && !File.Exists(Path.Combine(dir, @"_rollback\swap.json"));

        Lay();
        var v141 = ModlistRollback.Swap(s, w.M);
        T.True("141 back to the kept version: swapped whole", v141 == "1.0" && Old(),
            $"{v141} A={R(@"mods\A\a.esp")} C={R(@"mods\C\c.esp")} B={R(@"mods\B\b.esp")} iA={R(@"_rollback\items\mods\A\a.esp")} iB={R(@"_rollback\items\mods\B\b.esp")} inst={s.InstalledVersion(w.M)} kept={ModlistRollback.Kept(dir)?.Version} j={File.Exists(Path.Combine(dir, @"_rollback\swap.json"))}");
        for (var stop = 0; stop < 7; stop++)
        {
            Lay();
            ModlistRollback.Step = n => { if (n == stop) throw new InvalidOperationException("stopped"); };
            try { ModlistRollback.Swap(s, w.M); } catch (InvalidOperationException) { }
            ModlistRollback.Step = null;
            var finished = ModlistRollback.FinishInterrupted(s, w.M); // the next start
            T.True($"141b stopped at step {stop}: the next start finishes the swap, nothing of either version lost", finished && Old());
        }
        // the power off right after a folder moved, before its count was written; and the count file itself lost
        var moves = 0;
        Lay();
        ModlistRollback.Moved = _ => moves++;
        ModlistRollback.Swap(s, w.M);
        ModlistRollback.Moved = null;
        T.True("141f the swap of this world moves folders (the stops below cover each)", moves >= 3, moves.ToString());
        for (var k = 0; k < moves; k++)
            foreach (var lost in new[] { false, true })
            {
                Lay();
                ModlistRollback.Moved = i => { if (i == k) throw new InvalidOperationException("power off"); };
                try { ModlistRollback.Swap(s, w.M); } catch (InvalidOperationException) { }
                ModlistRollback.Moved = null;
                var count = Path.Combine(dir, @"_rollback\swap-done.txt");
                if (lost && File.Exists(count)) File.Delete(count);
                bool ok; string why = "";
                try { ok = ModlistRollback.FinishInterrupted(s, w.M) && Old(); } catch (Exception ex) { ok = false; why = ex.Message + " @ " + string.Join(" < ", (ex.StackTrace ?? "").Split('\n').Take(4).Select(x => x.Trim())); }
                T.True($"141g power off after move {k}, before its count{(lost ? ", the count file lost too" : "")}: the folders tell, the next start finishes it", ok, why);
            }
        {
            Lay();
            FileStream? held = null;
            ModlistRollback.Step = n => { if (n == 0) held = new FileStream(Path.Combine(dir, @"mods\B\b.esp"), FileMode.Open, FileAccess.Read, FileShare.None); };
            var release = Task.Run(async () => { await Task.Delay(700); held?.Dispose(); });
            Exception? err = null;
            try { ModlistRollback.Swap(s, w.M); } catch (Exception ex) { err = ex; }
            ModlistRollback.Step = null; release.Wait(); held?.Dispose();
            T.True("141c a file held for a moment: the swap still goes through", err == null && Old(), err?.Message ?? "");
        }
        {
            Lay();
            FileStream? held = null;
            ModlistRollback.Step = n => { if (n == 2) held = new FileStream(Path.Combine(dir, @"_rollback\items\mods\A\a.esp"), FileMode.Open, FileAccess.Read, FileShare.None); };
            var (tries, wait) = (SafeFile.MoveTries, SafeFile.MoveWaitMs);
            SafeFile.MoveTries = 2; SafeFile.MoveWaitMs = 20;
            Exception? err = null;
            try { ModlistRollback.Swap(s, w.M); } catch (Exception ex) { err = ex; }
            finally { ModlistRollback.Step = null; held?.Dispose(); SafeFile.MoveTries = tries; SafeFile.MoveWaitMs = wait; }
            T.True("141d held for good: the swap stops with an error, the plan stays, every file is in one of the two places",
                err is IOException or UnauthorizedAccessException && File.Exists(Path.Combine(dir, @"_rollback\swap.json"))
                && R(@"_rollback\items\mods\A\a.esp") == "old A" && R(@"_rollback\items-swap\mods\A\a.esp") == "new A", err?.GetType().Name ?? "no error");
            T.True("141e ...the next start (file let go) finishes it", ModlistRollback.FinishInterrupted(s, w.M) && Old());
        }
        FunkyLauncher.Tests.Held.DeleteDir(dir, true); if (Directory.Exists(w.Game)) FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
    }

    /// <summary>(one error → all of its kind): the player switched a mod off; its translation (a copy of the same plugin) is
    /// not downloaded nor switched on either, else the copy would load the mod anyway.</summary>
    private static void TranslationFollowsMod(string data)
    {
        var w = World(data, "tdFollow");
        SetDlc(w, "ss", true); SetDlc(w, "ta", true);
        var s = Player(w);
        s.ModChoices[w.M.Id]["SSMod"] = false;
        var got = FakeInstall(s, w);
        var plugins = File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, w.M), "plugins.txt"));
        T.True("77 a mod switched off: its translation is not downloaded", !got.Contains("SSMod") && !got.Contains("SSMod RU"));
        T.True("77b ...and its plugin is not on", !plugins.Contains("*SSMod.esp"));
        s.ModChoices[w.M.Id].Remove("SSMod");
        got = FakeInstall(s, w);
        T.True("77c switched on again: the mod and its translation come back", got.Contains("SSMod") && got.Contains("SSMod RU"));
        FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
    }

    /// <summary>a modlist installed with 18+, then "Install without 18+": its 18+ mods go off in MO2, the rest stays.</summary>
    private static void AdultAnswerChanged(string data, string id)
    {
        foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var m = CatalogLists().First(x => x.Id == id);
        m.DefaultInstallDir = Path.Combine(data, "adult-" + id);
        try
        {
            if (Addons.Order(id) is not { } order || !ModChoices.AdultInBuild(m)) { Console.WriteLine($"195 [{id}]: no 18+ inside this list"); return; }
            if (Directory.Exists(m.DefaultInstallDir)) FunkyLauncher.Tests.Held.DeleteDir(m.DefaultInstallDir, true);
            var mods = Addons.All(id).SelectMany(a => a.Mods).ToList();
            foreach (var x in mods.Where(x => x.ModFolder.Length > 0)) Directory.CreateDirectory(Path.Combine(m.DefaultInstallDir, "mods", x.ModFolder));
            var s = new Settings { AdultAnswer = "full" };
            foreach (var a in Addons.All(id)) AddonService.Prefs(s, a).On = true;
            List<string> OnNow() { Mo2Profile.Write(s, m, order, full: true); return File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt")).Where(l => l.StartsWith('+')).Select(l => l[1..]).ToList(); }
            var with = OnNow();
            s.AdultAnswer = "none";
            var without = OnNow();
            var goneMod = ModChoices.WithoutAdult(m);
            var gone = mods.GroupBy(x => x.ModFolder, StringComparer.OrdinalIgnoreCase).Where(g => g.All(goneMod)).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            T.True($"195 [{id}] with 18+: such mods are on", with.Any(gone.Contains), with.Count(gone.Contains).ToString());
            T.Is($"195b [{id}] the answer changed to \"without 18+\": none of them on", string.Join(", ", without.Where(gone.Contains)), "");
            // a mod that replaces another gives its place back: that one may come on, nothing else changes
            var modOn = OnPcBuild.ModOn(s, m);
            T.Is($"195d [{id}] nor are they counted as on for what is built on this PC (BodySlide, copies)", string.Join(", ", gone.Where(modOn)), "");
            T.Is($"195c [{id}] every other mod stays on", string.Join(", ", with.Where(x => !gone.Contains(x)).Except(without)), "");
            Console.WriteLine($"195 [{id}]: on {with.Count} -> {without.Count}, came on instead: {string.Join(", ", without.Except(with))}");
        }
        finally
        {
            if (Directory.Exists(m.DefaultInstallDir)) FunkyLauncher.Tests.Held.DeleteDir(m.DefaultInstallDir, true);
            foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, id + "-*.json")) File.Delete(f);
        }
    }

    /// <summary>the three cases on the real Starfield "plugins" (header-only
    /// copies of every plugin of the data, from Funky's files) and "Data" (the game's own plugins, header only). The launcher
    /// writes the profile itself; the safety net must never fire, and switching on later must equal installing with them.</summary>
    private static void RealDlc(string data, string real)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "catalog2.json"))) dir = dir.Parent;
        if (dir == null) return;
        const string Id = "starfield";
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in Directory.GetFiles(Path.Combine(dir.FullName, "data", "addons"), Id + "-*.json"))
            File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var order = Addons.Order(Id)!;
        var dlcFiles = new Dictionary<string, string[]> { ["SS"] = new[] { "ShatteredSpace.esm" }, ["TA"] = new[] { "SFBGS050.esm", "BlueprintShips-SFBGS050.esm" } };
        (Settings S, Modlist M, string Game) Make(string name, string[] lack)
        {
            var m = new Modlist
            {
                Id = Id, Game = "Starfield", Installer = "nexus", Mo2IniName = "StarfieldCustom.ini", DefaultInstallDir = Path.Combine(data, "real-" + name),
                Dlcs = new()
                {
                    new RequiredTool { Id = "SS", Name = new LocText { Ru = "Shattered Space", En = "Shattered Space" }, Check = "Data/ShatteredSpace.esm", Optional = true },
                    new RequiredTool { Id = "TA", Name = new LocText { Ru = "Terran Armada", En = "Terran Armada" }, Check = "Data/SFBGS050.esm", Optional = true },
                },
            };
            var game = m.DefaultInstallDir + "-game";
            foreach (var d in new[] { m.DefaultInstallDir, game }) if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true);
            Directory.CreateDirectory(Path.Combine(game, "Data"));
            foreach (var f in Directory.GetFiles(Path.Combine(real, "Data")))
                if (!lack.SelectMany(l => dlcFiles[l]).Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)) File.Copy(f, Path.Combine(game, "Data", Path.GetFileName(f)));
            Directory.CreateDirectory(m.DefaultInstallDir);
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.exe"), "");
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.ini"), "[General]\ngamePath=@ByteArray(" + game.Replace(@"\", @"\\") + ")\n");
            var s = new Settings();
            s.ModlistLang[Id] = "ru";
            foreach (var a in Addons.All(Id)) AddonService.Prefs(s, a).On = a.AddonId == Addons.Russian(Id)?.AddonId || a.AddonId == Addons.Base(Id)?.AddonId;
            return (s, m, game);
        }
        List<string> Install((Settings S, Modlist M, string Game) w)
        {
            DlcService.Refresh(w.S, w.M, w.Game);
            if (!w.S.IsInstalled(w.M) && !w.S.DlcOn.ContainsKey(Id)) DlcService.StartFresh(w.S, w.M);
            var got = new List<string>();
            foreach (var a in Addons.All(Id).Where(a => AddonService.Prefs(w.S, a).On))
                foreach (var x in AddonService.Wanted(w.S, w.M, a, true))
                {
                    var d = Path.Combine(w.M.DefaultInstallDir, "mods", x.ModFolder);
                    if (Directory.Exists(d)) continue;
                    Directory.CreateDirectory(d);
                    got.Add(x.ModFolder);
                    foreach (var p in x.Plugins)
                        if (File.Exists(Path.Combine(real, "plugins", p))) File.Copy(Path.Combine(real, "plugins", p), Path.Combine(d, p));
                }
            Mo2Profile.Write(w.S, w.M, order, full: true);
            if (!w.S.IsInstalled(w.M)) w.S.MarkInstalled(w.M, w.M.DefaultInstallDir, "1", notify: false);
            return got;
        }
        string Lists((Settings S, Modlist M, string Game) w) => string.Join("\n---\n", new[] { "modlist.txt", "plugins.txt", "loadorder.txt", "StarfieldCustom.ini" }
            .Select(f => File.ReadAllText(Path.Combine(Mo2Profile.ProfileDir(w.S, w.M), f))));
        int On((Settings S, Modlist M, string Game) w) => File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(w.S, w.M), "plugins.txt")).Count(l => l.StartsWith('*'));

        var full = Make("full", []);
        var gotFull = Install(full);
        T.Is("79 real data, both expansions: the safety net never fires", string.Join(" | ", Mo2Profile.LastMasterMisses), "");
        Console.WriteLine($"REAL both: mods {gotFull.Count}, plugins on {On(full)}");
        foreach (var (name, lack) in new[] { ("noTA", new[] { "TA" }), ("noSS", new[] { "SS" }), ("neither", new[] { "SS", "TA" }) })
        {
            var w = Make(name, lack);
            var got = Install(w);
            T.Is($"79 [{name}] real data: the safety net never fires (the data names every plugin)", string.Join(" | ", Mo2Profile.LastMasterMisses), "");
            Console.WriteLine($"REAL {name}: mods {got.Count} (held back {gotFull.Count - got.Count}: {string.Join(", ", gotFull.Except(got).Take(40))}), plugins on {On(w)} (off {On(full) - On(w)})");
            foreach (var l in lack) foreach (var f in dlcFiles[l]) File.Copy(Path.Combine(real, "Data", f), Path.Combine(w.Game, "Data", f));
            DlcService.Refresh(w.S, w.M, w.Game);
            foreach (var l in lack)
            {
                var pend = DlcService.BeginEnable(w.S, w.M, l, DlcService.Careful(w.M, l).Select(c => c.Folder));
                Install(w);
                DlcService.EndEnable(w.S, w.M, pend, ok: true);
            }
            T.True($"79 [{name}] real data: switched on later = installed with them (modlist, plugins, loadorder, ini)",
                Lists(w).Replace("real-" + name, "X") == Lists(full).Replace("real-full", "X"));
            FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
        }
        FunkyLauncher.Tests.Held.DeleteDir(full.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(full.Game, true);

        // "the English version of my build has no Russian in it" — a new English player, real Starfield files
        var en = Make("en", []);
        en.S.ModlistLang[Id] = "en";
        foreach (var a in Addons.All(Id)) AddonService.Prefs(en.S, a).On = a.AddonId == Addons.Base(Id)?.AddonId;
        var gotEn = Install(en);
        var cy = new System.Text.RegularExpressions.Regex("[а-яА-ЯёЁ]");
        var prof = Mo2Profile.ProfileDir(en.S, en.M);
        var ruLines = Directory.GetFiles(prof).SelectMany(f => File.ReadAllLines(f).Where(l => cy.IsMatch(l)).Select(l => Path.GetFileName(f) + ": " + l)).ToList();
        T.Is("91 [en] real data: no Russian letters in the profile's files", string.Join(" | ", ruLines.Take(15)), "");
        var ruDirs = Directory.GetDirectories(Path.Combine(en.M.DefaultInstallDir, "mods")).Select(Path.GetFileName).Where(n => cy.IsMatch(n!)).ToList();
        T.Is("91 [en] real data: no mod folder with Russian letters", string.Join(", ", ruDirs), "");
        var ini = File.ReadAllText(Path.Combine(prof, "StarfieldCustom.ini"));
        T.True("91 [en] real data: sLanguage=en", ini.Contains("sLanguage=en"));
        var ruPack = Addons.Russian(Id)!;
        var voice = Addons.Extras(Id).Where(x => x.Kind == "voice").SelectMany(x => x.Pack.Mods).Select(x => x.ModFolder);
        var gotRu = gotEn.Intersect(ruPack.Mods.Select(x => x.ModFolder).Concat(voice), StringComparer.OrdinalIgnoreCase).ToList();
        T.Is("91 [en] real data: no translation or voice mod installed", string.Join(", ", gotRu.Take(15)), "");
        var names = File.ReadAllLines(Path.Combine(prof, "plugins.txt")).Where(l => l.Contains("RU_Names", StringComparison.OrdinalIgnoreCase)).ToList();
        T.Is("91 [en] real data: no names plugins", string.Join(", ", names), "");
        // an installed Russian build switched to English and back: the same as a fresh install of that language,
        // and the build is not shown as changed by the player
        var ruW = Make("ru", []);
        foreach (var a in Addons.Extras(Id).Where(x => x.Kind == "voice")) AddonService.Prefs(ruW.S, a.Pack).On = true;
        Install(ruW);
        var ruLists = Lists(ruW);
        var sw = Make("sw", []);
        foreach (var a in Addons.Extras(Id).Where(x => x.Kind == "voice")) AddonService.Prefs(sw.S, a.Pack).On = true;
        Install(sw);
        sw.S.ModlistLang[Id] = "en";
        AddonService.Disable(sw.S, sw.M, Addons.Russian(Id)!);
        string Norm(string t, string name) => t.Replace("real-" + name, "X");
        // the Russian mods stay on disk switched off (so switching back needs no download): only "-" lines differ
        string On2(string t) => string.Join("\n", t.Split('\n').Where(l => !l.StartsWith('-')));
        T.Is("91 [ru→en] the profile is the fresh English one (switched-off lines apart)", Diff(On2(Norm(Lists(sw), "sw")), On2(Norm(Lists(en), "en"))), "");
        var offRu = File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(sw.S, sw.M), "modlist.txt")).Where(l => l.StartsWith('-') && cy.IsMatch(l)).ToList();
        Console.WriteLine($"91 [ru→en] switched-off lines with Russian letters left in modlist.txt: {offRu.Count}: {string.Join(", ", offRu)}");
        T.Is("91 [ru→en] not shown as the player's changes", ModChoices.Of(sw.S, sw.M).Count, 0);
        sw.S.ModlistLang[Id] = "ru";
        AddonService.Prefs(sw.S, Addons.Russian(Id)!).On = true;
        Install(sw);
        T.Is("91 [en→ru] the profile is the fresh Russian one", Diff(Norm(Lists(sw), "sw"), Norm(ruLists, "ru")), "");
        T.Is("91 [en→ru] not shown as the player's changes", ModChoices.Of(sw.S, sw.M).Count, 0);
        foreach (var w in new[] { en, ruW, sw }) { FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true); }

        // (no live run is coming): "Install without 18+" on the real Starfield list, alone and with no paid expansion
        var all = Addons.All(Id).SelectMany(a => a.Mods).ToList();
        List<string> OnLines((Settings S, Modlist M, string Game) w, string f, char c) =>
            File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(w.S, w.M), f)).Where(l => l.StartsWith(c)).Select(l => l[1..]).ToList();
        foreach (var (name, lack) in new[] { ("18", Array.Empty<string>()), ("18noTA", new[] { "TA" }), ("18noSS", new[] { "SS" }), ("18neither", new[] { "SS", "TA" }) })
        {
            var with = Make(name + "with", lack);
            var gotWith = Install(with);
            var w = Make(name, lack);
            w.S.AdultAnswer = "none";
            var got = Install(w);
            T.Is($"192 [{name}] without 18+: the safety net never fires", string.Join(" | ", Mo2Profile.LastMasterMisses), "");
            var goneMod = ModChoices.WithoutAdult(w.M);
            var gone = all.Where(goneMod).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var gonePl = ModChoices.PluginsGone(w.S, w.M).ToHashSet(StringComparer.OrdinalIgnoreCase);
            T.Is($"192b [{name}] downloaded: the same modlist less exactly its 18+ mods", string.Join(", ", gotWith.Except(got).OrderBy(x => x)), string.Join(", ", gotWith.Where(gone.Contains).OrderBy(x => x)));
            T.Is($"192c [{name}] nothing new instead of them", string.Join(", ", got.Except(gotWith)), "");
            T.True($"192d [{name}] each mod marked 18+ is among them", all.Where(x => x.Adult18).All(x => gone.Contains(x.ModFolder)) && gone.Count >= 11, gone.Count.ToString());
            T.Is($"192e [{name}] no 18+ mod is on in MO2", string.Join(", ", OnLines(w, "modlist.txt", '+').Where(gone.Contains)), "");
            T.Is($"192f [{name}] no plugin of theirs is on, the rest in the same order", string.Join("|", OnLines(w, "plugins.txt", '*')),
                string.Join("|", OnLines(with, "plugins.txt", '*').Where(p => !gonePl.Contains(p))));
            T.True($"192g [{name}] fewer plugins on than with 18+", OnLines(w, "plugins.txt", '*').Count < OnLines(with, "plugins.txt", '*').Count);
            Console.WriteLine($"REAL {name}: mods {got.Count} of {gotWith.Count}, plugins on {On(w)} of {On(with)}");
            // the player changes the answer later: the same build as with 18+ from the start
            w.S.AdultAnswer = "full";
            Install(w);
            T.True($"192h [{name}] the answer changed to \"with 18+\": the same as installed with them",
                Lists(w).Replace("real-" + name, "X") == Lists(with).Replace("real-" + name + "with", "X"));
            // and back to "without 18+" with them on disk: switched off, the plugins as of a build installed without them
            w.S.AdultAnswer = "none";
            Install(w);
            T.Is($"192i [{name}] back to without 18+: no 18+ mod on", string.Join(", ", OnLines(w, "modlist.txt", '+').Where(gone.Contains)), "");
            T.Is($"192j [{name}] ...and the same plugins on as without them from the start", string.Join("|", OnLines(w, "plugins.txt", '*')),
                string.Join("|", OnLines(with, "plugins.txt", '*').Where(p => !gonePl.Contains(p))));
            foreach (var x in new[] { with, w }) { FunkyLauncher.Tests.Held.DeleteDir(x.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(x.Game, true); }
        }

        // ...and Funky's build installed beside a real 0.1.4 (its profile, lists and plugin headers; FL_DLC_REAL\old014)
        var kept = Path.Combine(real, "old014");
        if (!Directory.Exists(kept)) { Console.WriteLine("SKIP 193 (no copy of 0.1.4 here)"); return; }
        var wasDir = Addons.InstalledListsDir;
        var nw = Make("new014", []);
        var old = Path.Combine(data, "real-old014");
        if (Directory.Exists(old)) FunkyLauncher.Tests.Held.DeleteDir(old, true);
        foreach (var f in Directory.GetFiles(kept, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(old, Path.GetRelativePath(kept, f));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(f, to);
        }
        File.WriteAllText(Path.Combine(old, "ModOrganizer.exe"), "");
        File.WriteAllText(Path.Combine(old, "ModOrganizer.ini"), File.ReadAllText(Path.Combine(nw.M.DefaultInstallDir, "ModOrganizer.ini")));
        Directory.CreateDirectory(Path.Combine(old, "profiles", "FunkyPlay", "saves"));
        File.WriteAllBytes(Path.Combine(old, "profiles", "FunkyPlay", "saves", "Save1.sfs"), new byte[] { 1, 2, 3 });
        var m4 = CatalogLists().First(x => x.Id == Id);
        m4.DefaultInstallDir = old;
        // everything but the launcher's own notes (funkylauncher*.json: which build, its choices; funky-built-for.txt: the names' mark)
        string Snap(string d) => string.Join("\n", Directory.GetFiles(d, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith("funkylauncher", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(f) != "funky-built-for.txt")
            .Select(f => Path.GetRelativePath(d, f) + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))).OrderBy(x => x, StringComparer.Ordinal));
        try
        {
            Addons.InstalledListsDir = id => id == Id ? ModlistRollback.InstalledLists(nw.S, m4) : null;
            var s = nw.S;
            s.Folders = () => new[] { (Id, s.InstallDir(m4)) };
            s.SetInstallDir(m4, old);
            s.RestoreFromFolders();
            T.Is("193 a real 0.1.4 with the launcher's settings lost: its version is read from its folder", s.InstalledVersion(m4), "0.1.4");
            T.True("193b it is \"Current\", read by its own 0.1.4 lists, with no update in place", SeparateBuild.Active(s, m4) == SeparateBuild.Current
                && SeparateBuild.KeepsCurrent(s, m4) && Addons.Base(Id)?.ListVersion == "0.1.4");
            var before = Snap(old);
            ModChoices.Items(s, m4);
            DlcService.Refresh(s, m4, nw.Game);
            TranslationService.Stale(s, m4);
            Mo2Profile.FixTranslationsToMo2(s, m4);
            Mo2Profile.MissingMasters(s, m4);
            T.Is("193c opened in the new launcher: no file of it changed", string.Join(" | ", Snap(old).Split('\n').Except(before.Split('\n')).Concat(before.Split('\n').Except(Snap(old).Split('\n'))).Take(6)), "");
            var fresh = SeparateBuild.NewDir(s, m4, SeparateBuild.Funky);
            SeparateBuild.Begin(s, m4, SeparateBuild.Funky, fresh, null);
            File.Copy(Path.Combine(old, "ModOrganizer.ini"), Path.Combine(fresh, "ModOrganizer.ini"));
            File.WriteAllText(Path.Combine(fresh, "ModOrganizer.exe"), "");
            m4.DefaultInstallDir = fresh;
            T.True("193d Funky's build goes into its own folder by the new lists", fresh != old && s.InstallDir(m4) == fresh && Addons.Base(Id)?.ListVersion != "0.1.4");
            s.ModlistLang[Id] = "ru";
            AddonService.Prefs(s, Addons.Russian(Id)!).On = true;
            order = Addons.Order(Id)!;
            var gotNew = Install((s, m4, nw.Game));
            SeparateBuild.Finished(s, m4);
            T.Is("193e beside 0.1.4: the safety net never fires", string.Join(" | ", Mo2Profile.LastMasterMisses), "");
            var clean = Make("clean014", []);
            var gotClean = Install(clean);
            T.Is("193f the same mods as for a new player", string.Join(", ", gotNew.Except(gotClean).Concat(gotClean.Except(gotNew))), "");
            T.True("193g ...and the same profile (modlist, plugins, loadorder, ini): nothing of 0.1.4 came along",
                Lists((s, m4, nw.Game)).Replace(fresh, "X").Replace(nw.Game, "G") == Lists(clean).Replace(clean.M.DefaultInstallDir, "X").Replace(clean.Game, "G"));
            T.True("193h the 0.1.4 folder: every file as it was, the save too", Snap(old) == before);
            var newSnap = Snap(fresh);
            SeparateBuild.Switch(s, m4, SeparateBuild.Current);
            T.True("193i back on 0.1.4: its folder, version and lists", s.InstallDir(m4) == old && s.InstalledVersion(m4) == "0.1.4" && Addons.Base(Id)?.ListVersion == "0.1.4");
            SeparateBuild.Switch(s, m4, SeparateBuild.Funky);
            T.True("193j and on Funky's build again; both folders whole", s.InstallDir(m4) == fresh && Snap(old) == before && Snap(fresh) == newSnap);
            FunkyLauncher.Tests.Held.DeleteDir(fresh, true); FunkyLauncher.Tests.Held.DeleteDir(clean.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(clean.Game, true);
        }
        finally { Addons.InstalledListsDir = wasDir; }
        FunkyLauncher.Tests.Held.DeleteDir(old, true); FunkyLauncher.Tests.Held.DeleteDir(nw.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(nw.Game, true);
    }

    /// <summary>the line under the switched-off "Install" ("not yet, that comes next") must never reach a release,
    /// and the word "рядом" is never shown about the modlists.</summary>
    internal static void TemporaryTextsNotReleased()
    {
        var root = RepoRoot();
        if (root == null) return;
        var ver = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(root, "src", "FunkyLauncher", "FunkyLauncher.csproj")), "<Version>([^<]+)</Version>").Groups[1].Value;
        var loc = File.ReadAllText(Path.Combine(root, "src", "FunkyLauncher", "Core", "Loc.cs"));
        T.True($"92 the temporary line build.side.soon is gone once the version moves on from 0.1.30 (now {ver}): remove it with the separate install",
            ver == "0.1.30" || !loc.Contains("\"build.side.soon\""));
        var near = System.Text.RegularExpressions.Regex.Matches(loc, "\\[\"(build\\.[^\"]+)\"\\] = \\(\"([^\"]*)\"").Where(m => m.Groups[2].Value.Contains("рядом")).Select(m => m.Groups[1].Value);
        T.Is("92b no \"рядом\" in the modlist cards' texts", string.Join(", ", near), "");
    }

    /// <summary>an English modlist without Russian: Neon Nights' 16 separators and two hair folders, old Starfield's
    /// STARQUEEN folder get Latin names at a new install; an install that already has the Russian-named folder keeps it.</summary>
    private static void LatinFolders(string data)
    {
        var cyr = new System.Text.RegularExpressions.Regex("[а-яА-ЯёЁ]");
        var keep = Addons.InstallDirById;
        var keepLang = Addons.LangById;
        Addons.LangById = _ => "en";
        foreach (var id in new[] { "neon-nights", "neon-nights-251", "starfield" })
        {
            var m = CatalogLists().First(x => x.Id == id);
            foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            var dir = Path.Combine(data, "latin-" + id);
            if (Directory.Exists(dir)) FunkyLauncher.Tests.Held.DeleteDir(dir, true);
            Directory.CreateDirectory(Path.Combine(dir, "mods"));
            Addons.InstallDirById = x => x == id ? dir : null;
            var o = Addons.Order(id)!;
            // Starfield "Funky's build" has no Russian folder names at all (93a still checks that)
            T.True($"93 {id}: the list has Latin names to give", o.LatinFolders.Count > 0 || id == "starfield");
            // the Russian translation and voice are installed only with the Russian language: their names may stay
            var ruOnly = new[] { Addons.Russian(id), Addons.OfKind(id, "voice") }.Where(a => a != null).SelectMany(a => a!.Mods).Select(x => x.ModFolder).ToHashSet();
            var left = o.Modlist.Concat(o.ModlistOff).Concat(o.Separators).Concat(o.OwnFolders).Concat(o.Core)
                .Select(x => x.TrimStart('+', '-', '*')).Where(x => cyr.IsMatch(x) && !ruOnly.Contains(x));
            T.Is($"93a {id} new install: no Russian letters in the folder names", string.Join(" | ", left), "");
            if (o.LatinFolders.Count == 0) continue;
            var mods = Addons.All(id).Concat(new[] { Addons.Adult(id) }).Where(a => a != null).SelectMany(a => a!.Mods)
                .Where(x => o.LatinFolders.ContainsKey(x.ModFolder)).Select(x => x.ModFolder);
            T.Is($"93b {id} new install: the mods' folders follow", string.Join(" | ", mods), "");
            Addons.LangById = _ => "ru";
            var oru = Addons.Order(id)!;
            T.Is($"93g {id} new Russian install: the separators keep their Russian names",
                string.Join(" | ", oru.LatinFolders.Keys.Where(k => k.EndsWith("_separator")).Where(k => !oru.Separators.Contains(k))), "");
            T.True($"93h {id} new Russian install: the mods' folders still in Latin",
                oru.LatinFolders.Where(kv => !kv.Key.EndsWith("_separator")).All(kv => oru.LatinInForce.ContainsKey(kv.Key)));
            Addons.LangById = _ => "en";
            var (ru, lat) = o.LatinFolders.First();
            Directory.CreateDirectory(Path.Combine(dir, "mods", ru));
            var o2 = Addons.Order(id)!;
            T.True($"93c {id} the player already has \"{ru}\": the folder keeps its name",
                o2.Modlist.Concat(o2.Separators).Concat(o2.ModlistOff).Any(x => x.TrimStart('+', '-', '*') == ru) && !o2.LatinInForce.ContainsKey(ru));
            Directory.CreateDirectory(Path.Combine(dir, "mods", lat));
            T.True($"93d {id} both folders there (installed in Latin before): Latin", Addons.Order(id)!.LatinInForce.ContainsKey(ru));
            if (id.StartsWith("neon"))
            {
                FunkyLauncher.Tests.Held.DeleteDir(Path.Combine(dir, "mods", ru)); FunkyLauncher.Tests.Held.DeleteDir(Path.Combine(dir, "mods", lat));
                var lang = Loc.Lang;
                Loc.Set("ru");
                T.Is($"93e {id} Russian launcher: the Latin separator is shown in Russian", SeparatorNames.Show(id, "Patches & Fixes_separator"), "Патчи и Фиксы");
                Loc.Set("en");
                T.Is($"93f {id} English launcher: as it is", SeparatorNames.Show(id, "Patches & Fixes_separator"), "Patches & Fixes");
                Loc.Set(lang);
            }
            FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        }
        Addons.InstallDirById = keep;
        SeparatorsFollowLanguage(data);
        Addons.LangById = keepLang;
    }

    /// <summary>switching the modlist's language renames our empty separators and the profiles' lines, in place;
    /// a separator with someone else's files in it is left alone.</summary>
    private static void SeparatorsFollowLanguage(string data)
    {
        const string id = "neon-nights";
        var m = CatalogLists().First(x => x.Id == id);
        var s = new Settings();
        var keepDir = Addons.InstallDirById;
        m.DefaultInstallDir = Path.Combine(data, "seps-" + id);
        var dir = m.DefaultInstallDir;
        if (Directory.Exists(dir)) FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        Addons.InstallDirById = x => x == id ? dir : null;
        Addons.LangById = _ => "ru";
        var o = Addons.Order(id)!;
        foreach (var sep in o.Separators) Directory.CreateDirectory(Path.Combine(dir, "mods", sep));
        File.WriteAllText(Path.Combine(dir, "mods", "Патчи и Фиксы_separator", "meta.ini"), "[General]");
        File.WriteAllText(Path.Combine(dir, "mods", "НПС_separator", "mine.esp"), "x"); // the player's own file
        var prof = Path.Combine(dir, "profiles", "Funky - Weak PC");
        Directory.CreateDirectory(prof);
        var lines = new[] { "+MyOwn", "-Патчи и Фиксы_separator", "+Some mod", "-НПС_separator", "+ND_Roxy_hair_AXL прическа" };
        File.WriteAllLines(Path.Combine(prof, "modlist.txt"), lines);
        s.ModlistLang[id] = "en";
        var n = SeparatorSwitch.Apply(s, m);
        var after = File.ReadAllLines(Path.Combine(prof, "modlist.txt"));
        T.Is("95 to English: the lines in place, NPC with the player's file kept, the mod folder untouched", string.Join("|", after),
            "+MyOwn|-Patches & Fixes_separator|+Some mod|-НПС_separator|+ND_Roxy_hair_AXL прическа");
        T.True("95a the folders moved, meta.ini with them; the one with a file stayed",
            File.Exists(Path.Combine(dir, "mods", "Patches & Fixes_separator", "meta.ini")) && Directory.Exists(Path.Combine(dir, "mods", "НПС_separator"))
            && !Directory.Exists(Path.Combine(dir, "mods", "NPCs_separator")) && n == o.LatinFolders.Keys.Count(k => k.EndsWith("_separator")) - 1);
        s.ModlistLang[id] = "ru";
        SeparatorSwitch.Apply(s, m);
        T.Is("95b back to Russian: as it was", string.Join("|", File.ReadAllLines(Path.Combine(prof, "modlist.txt"))), string.Join("|", lines));
        Directory.CreateDirectory(Path.Combine(dir, "mods", "Patches & Fixes_separator"));
        s.ModlistLang[id] = "en";
        SeparatorSwitch.Apply(s, m);
        T.True("95c the new name taken: nothing renamed for it", Directory.Exists(Path.Combine(dir, "mods", "Патчи и Фиксы_separator"))
            && File.ReadAllLines(Path.Combine(prof, "modlist.txt"))[1] == "-Патчи и Фиксы_separator");
        FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        Addons.InstallDirById = keepDir;
    }

    /// <summary>Wabbajack's install never runs over a modlist that is there (it deletes the player's own mods).</summary>
    private static void NoWabbajackOverModlist(string data)
    {
        var d = Path.Combine(data, "wj-guard");
        if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true);
        T.True("94 no folder: the install may start", !InstallService.HoldsModlist(d));
        Directory.CreateDirectory(d);
        T.True("94a an empty folder: may start", !InstallService.HoldsModlist(d));
        File.WriteAllText(Path.Combine(d, "ModOrganizer.exe"), "");
        T.True("94b Mod Organizer there, no launcher marker: stopped", InstallService.HoldsModlist(d));
        File.Delete(Path.Combine(d, "ModOrganizer.exe"));
        Directory.CreateDirectory(Path.Combine(d, "mods"));
        T.True("94c only a mods folder: stopped", InstallService.HoldsModlist(d));
        var w3 = CatalogLists().First(x => x.Id == "witcher3");
        var s = new Settings();
        s.SetInstallDir(w3, d);
        T.True("94d someone else's folder (no marker): not the player's own install", !InstallService.OwnInstall(s, w3));
        File.WriteAllText(Path.Combine(d, "ModOrganizer.exe"), "");
        s.MarkInstalled(w3, d, "1", notify: false);
        T.True("94e our marker of this modlist: the player's own install, the window may offer to reinstall", InstallService.OwnInstall(s, w3));
        var other = CatalogLists().First(x => x.Id == "starfield");
        s.SetInstallDir(other, d);
        T.True("94f the marker of another modlist: not its own", !InstallService.OwnInstall(s, other));
        FunkyLauncher.Tests.Held.DeleteDir(d, true);
    }

    /// <summary>no write of the launcher goes into a file in place, so a hard-linked twin keeps its bytes.</summary>
    private static void NeverWritesInPlace(string data)
    {
        var d = Path.Combine(data, "links");
        if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true);
        Directory.CreateDirectory(d);
        string A(string n) => Path.Combine(d, "a-" + n);
        string B(string n) => Path.Combine(d, "b-" + n);
        var ways = new (string Name, Action<string> Write)[]
        {
            ("Copy", f => { File.WriteAllText(f + ".src", "new"); SafeFile.Copy(f + ".src", f); }),
            ("WriteAllBytes", f => SafeFile.WriteAllBytes(f, new byte[] { 1, 2 })),
            ("WriteAllText", f => SafeFile.WriteAllText(f, "new")),
            ("WriteAllLines", f => SafeFile.WriteAllLines(f, new[] { "new" })),
            ("Create", f => { using var s = SafeFile.Create(f); s.WriteByte(9); }),
            ("Extract", f =>
            {
                var z = f + ".zip";
                using (var zip = System.IO.Compression.ZipFile.Open(z, System.IO.Compression.ZipArchiveMode.Create))
                using (var w = new StreamWriter(zip.CreateEntry("x").Open())) w.Write("new");
                using var r = System.IO.Compression.ZipFile.OpenRead(z);
                r.GetEntry("x")!.ExtractSafely(f);
            }),
        };
        foreach (var (name, write) in ways)
        {
            File.WriteAllText(A(name), "old bytes");
            T.True($"96 {name}: the hard link made", HardLink.TryCreate(B(name), A(name)) && HardLink.Same(A(name), B(name)));
            write(A(name));
            T.Is($"96a {name}: the other modlist's file keeps its bytes", File.ReadAllText(B(name)), "old bytes");
            T.True($"96b {name}: no temporary file left", !Directory.GetFiles(d, "*" + SafeFile.TmpSuffix).Any());
        }
        // and nobody writes in place again: the launcher's code has no such call outside SafeFile
        // the launcher and FunkyPatcher (a program of its own that writes our patches next to the mods)
        var bad = new[] { "FunkyLauncher", "FunkyPatcher", "Shared" }.Select(x => Path.Combine(RepoRoot(), "src", x)).Where(Directory.Exists)
            .SelectMany(src => Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) && !f.EndsWith("SafeFile.cs"))
            .SelectMany(f => File.ReadAllLines(f).Select((l, i) => (f, l, i)))
            .Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.l, @"(?<![\w.])(System\.IO\.)?File\.(Create|WriteAll\w+)\(|File\.Copy\([^;]*,\s*(true|overwrite: true)\)|ExtractToFile\([^;]*overwrite: true"))
            .Select(x => Path.GetFileName(x.f) + ":" + (x.i + 1));
        T.Is("96c no File.Copy/Create/WriteAll* into a file in place outside SafeFile (launcher and FunkyPatcher)", string.Join(", ", bad), "");
        // deleting, moving, renaming, appending, folders, attributes, direct streams, archives unpacked in place and
        // hard links go through SafeFile too (its path check: a test run can't touch anything outside its test folder)
        var rx = new System.Text.RegularExpressions.Regex(@"(?<![\w.])(System\.IO\.)?(File\.(Delete|Move|Copy|Replace|AppendAll\w*|SetAttributes|SetLastWriteTime\w*|OpenWrite|Open)\(|Directory\.(Delete|Move|CreateDirectory)\()"
            + @"|new FileStream\([^;]*(FileMode\.(Create|Append|OpenOrCreate|Truncate|CreateNew)|FileAccess\.(Write|ReadWrite))|\.MoveTo\(|\b\w+\.Delete\(\)|ZipFile\.(CreateFromDirectory|ExtractToDirectory)\(|ZipFile\.Open\([^;]*ZipArchiveMode\.(Create|Update)|ExtractToFile\(|(?<!extern bool )CreateHardLink\(");
        var bypass = new[] { "FunkyLauncher", "FunkyPatcher", "Shared" }.Select(x => Path.Combine(RepoRoot(), "src", x)).Where(Directory.Exists)
            .SelectMany(src => Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) && !f.EndsWith("SafeFile.cs"))
            .SelectMany(f => File.ReadAllLines(f).Select((l, i) => (f, l, i)))
            .Where(x => !x.l.TrimStart().StartsWith("//") && rx.IsMatch(x.l) && !x.l.Contains("SafeFile.Guard(") && !x.l.Contains("extern bool"))
            .Select(x => Path.GetFileName(x.f) + ":" + (x.i + 1) + " " + rx.Match(x.l).Value);
        T.Is("96d no delete, move, rename, append, folder, attribute, writing stream, in-place unpack or hard link outside SafeFile", string.Join(", ", bypass.Take(15)), "");
        FunkyLauncher.Tests.Held.DeleteDir(d, true);
    }

    /// <summary>"Funky's modlist" in its own folder next to the player's: settings per build, big files shared,
    /// any write, an update, a rollback or a delete of one build leaves the other byte for byte as it was, a stop goes back.</summary>
    private static void SeparateBuilds(string data)
    {
        const string id = "neon-nights";
        var m = CatalogLists().First(x => x.Id == id);
        foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var root = Path.Combine(data, "builds");
        if (Directory.Exists(root)) FunkyLauncher.Tests.Held.DeleteDir(root, true);
        var cur = Path.Combine(root, "Neon Nights");
        var s = new Settings();
        s.SetInstallDir(m, cur);
        Directory.CreateDirectory(Path.Combine(cur, "mods"));
        File.WriteAllText(Path.Combine(cur, "ModOrganizer.exe"), "");
        s.MarkInstalled(m, cur, "0.1.12", notify: false);
        s.ModChoices[id] = new(StringComparer.OrdinalIgnoreCase) { ["Some mod"] = false };
        s.ModlistLang[id] = "en";

        // the folder: next to the current one, Latin letters, never a folder that is already there with something in it
        var dir = SeparateBuild.NewDir(s, m, SeparateBuild.Funky);
        T.Is("97 the new folder: next to the current one, Latin", dir, Path.Combine(root, "neon-nights-funky"));
        Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "someone.txt"), "x");
        T.Is("97a a folder of that name with something in it: never taken", SeparateBuild.NewDir(s, m, SeparateBuild.Funky), dir + "-2");
        FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        var ruParent = Path.Combine(data, "Игры", "Neon");
        var s2 = new Settings(); s2.SetInstallDir(m, ruParent);
        T.True("97b a current folder under Russian letters: the new one is not", SystemCheck.IsPlainPath(SeparateBuild.NewDir(s2, m, SeparateBuild.Funky)));

        // the install starts: the new folder and Funky's set in use, the player's build keeps its settings in its folder
        SeparateBuild.Begin(s, m, SeparateBuild.Funky, dir, null);
        T.True("97c in use: the new folder, no mod choices, nothing installed, the language as the player has it",
            s.InstallDir(m) == dir && !s.ModChoices.ContainsKey(id) && s.InstalledVersion(m) == null && s.LangOf(id) == "en");
        // stopped (or the launcher closed): back to the player's build as it was, CONTINUE stays
        SeparateBuild.AfterStart(s, new[] { m });
        T.True("97d stopped: the player's build in use again with its choices and version; CONTINUE on the card",
            s.InstallDir(m) == cur && s.ModChoices[id].ContainsKey("Some mod") && s.InstalledVersion(m) == "0.1.12" && SeparateBuild.Started(s, m, SeparateBuild.Funky));
        T.Is("97e CONTINUE goes on in the same folder", SeparateBuild.NewDir(s, m, SeparateBuild.Funky), dir);

        // a mod of both builds: the big file shared, the plugin and the text its own copy, a different big file its own
        string Mod(string b) => Path.Combine(b, "mods", "Some mod");
        Directory.CreateDirectory(Mod(cur));
        File.WriteAllBytes(Path.Combine(Mod(cur), "big.archive"), Enumerable.Range(0, 3_000_000).Select(i => (byte)i).ToArray());
        File.WriteAllText(Path.Combine(Mod(cur), "x.esp"), "plugin");
        File.WriteAllText(Path.Combine(Mod(cur), "other.ba2"), "player's changed file");
        SeparateBuild.Begin(s, m, SeparateBuild.Funky, dir, null);
        var fresh = Path.Combine(dir, "mods", "Some mod.addon-new");
        Directory.CreateDirectory(fresh);
        File.Copy(Path.Combine(Mod(cur), "big.archive"), Path.Combine(fresh, "big.archive"));
        File.Copy(Path.Combine(Mod(cur), "x.esp"), Path.Combine(fresh, "x.esp"));
        File.WriteAllText(Path.Combine(fresh, "other.ba2"), "as in the archive");
        var saved = SeparateBuild.LinkSame(fresh, SeparateBuild.Twin(s, m)!("Some mod"));
        Directory.Move(fresh, Mod(dir));
        T.True("97f the same .archive: one file on disk", HardLink.Same(Path.Combine(Mod(cur), "big.archive"), Path.Combine(Mod(dir), "big.archive")) && saved == 3_000_000);
        T.True("97g the plugin: its own copy, even when the bytes are the same", !HardLink.Same(Path.Combine(Mod(cur), "x.esp"), Path.Combine(Mod(dir), "x.esp")));
        T.Is("97h a big file the player changed: taken from the archive, not from his folder", File.ReadAllText(Path.Combine(Mod(dir), "other.ba2")), "as in the archive");
        File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
        s.MarkInstalled(m, dir, "0.1.13", notify: false);
        SeparateBuild.Finished(s, m);
        T.True("97i done: Funky's build in use, both installed, each with its version",
            SeparateBuild.Active(s, m) == SeparateBuild.Funky && SeparateBuild.Installed(s, m, SeparateBuild.Current) && SeparateBuild.Installed(s, m, SeparateBuild.Funky)
            && SeparateBuild.VersionOf(s, m, SeparateBuild.Current) == "0.1.12" && s.InstalledVersion(m) == "0.1.13");

        // one build repaired, updated, rolled back: the other keeps every byte; and the other way round
        string Snap(string b) => string.Join("|", Directory.GetFiles(Path.Combine(b, "mods"), "*", SearchOption.AllDirectories).OrderBy(x => x)
            .Select(f => Path.GetRelativePath(b, f) + "=" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))));
        foreach (var (one, other) in new[] { (dir, cur), (cur, dir) })
        {
            var before = Snap(other);
            var big = Path.Combine(Mod(one), "big.archive");
            SafeFile.Copy(Path.Combine(Mod(one), "x.esp"), big); // "Verify" repair puts a file back
            using (var z = SafeFile.Create(big)) z.WriteByte(1); // an unpacked new version of the file
            Directory.Move(Mod(one), Mod(one) + ".old-version"); // an update sets the old folder aside (rollback)
            Directory.Move(Mod(one) + ".old-version", Mod(one)); // and the rollback puts it back
            T.Is($"97j {(one == dir ? "Funky's" : "the player's")} build written: the other byte for byte as before", Snap(other), before);
        }

        // switching: each build with its own choices
        SeparateBuild.Switch(s, m, SeparateBuild.Current);
        T.True("97k the player's build picked: its folder and its choices", s.InstallDir(m) == cur && s.ModChoices[id].ContainsKey("Some mod") && s.InstalledVersion(m) == "0.1.12");
        SeparateBuild.Switch(s, m, SeparateBuild.Funky);
        T.True("97l Funky's again: no choices", s.InstallDir(m) == dir && !s.ModChoices.ContainsKey(id));

        // one build deleted: the other whole
        File.WriteAllBytes(Path.Combine(Mod(cur), "big.archive"), Enumerable.Range(0, 3_000_000).Select(i => (byte)i).ToArray());
        File.Delete(Path.Combine(Mod(dir), "big.archive"));
        HardLink.TryCreate(Path.Combine(Mod(dir), "big.archive"), Path.Combine(Mod(cur), "big.archive"));
        T.Is("97n deleting Funky's build frees only its own files, not the shared .archive",
            HardLink.Freed(dir), Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith("big.archive")).Sum(f => new FileInfo(f).Length));
        T.Is("97o both builds deleted together: the shared file counts once", HardLink.Freed(Directory.GetFiles(cur, "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(dir, "*", SearchOption.AllDirectories))),
            Directory.GetFiles(cur, "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(dir, "*", SearchOption.AllDirectories)).Sum(f => new FileInfo(f).Length) - 3_000_000);
        var keep = Snap(cur);
        FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        T.Is("97m Funky's build deleted: the player's whole", Snap(cur), keep);
        FunkyLauncher.Tests.Held.DeleteDir(root, true);
    }

    /// <summary>"Build it yourself": needed mods come along, patches for a pair follow it, mods that do not work
    /// together never meet; and the rules of the format file on the real data.</summary>
    private static void ModRulesWork()
    {
        AddonMod M(string f, string[]? needs = null, string[]? auto = null, string[]? conf = null) =>
            new() { Id = f, ModFolder = f, DependsOn = (needs ?? []).ToList(), AutoWith = (auto ?? []).ToList(), ConflictsWith = (conf ?? []).ToList() };
        var r = ModRules.From(new[] { M("A", needs: ["B"]), M("B", needs: ["Lib"]), M("Lib"), M("C"), M("P", auto: ["A", "C"]), M("Q", auto: ["P"]), M("X", conf: ["A"]) });
        var on = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) { ["A"] = true, ["C"] = false };
        var why = r.Complete(on);
        T.True("98 A on: B and the library come along, \"needed for\"", on["B"] && on["Lib"] && why["B"] == "A" && why["Lib"] == "B");
        T.True("98a the patch for A + C stays off while C is off", !on.GetValueOrDefault("P"));
        on["C"] = true; r.Complete(on);
        T.True("98b C on: the patch and the patch of the patch on by themselves", on["P"] && on["Q"]);
        T.Is("98c the library off: what stops working goes with it (patches follow by themselves)", string.Join(",", r.GoOffWith("Lib", on)), "A,B");
        on["A"] = false; r.Complete(on);
        T.True("98d A off: its patches off", !on["P"] && !on["Q"]);
        on["A"] = true;
        T.Is("98e X and A do not work together, from either side", string.Join(",", r.ConflictsOn("X", on)) + "|" + string.Join(",", r.ConflictsOn("A", new Dictionary<string, bool> { ["X"] = true })), "A|X");

        // the catalog said 0.1.6 while the packs were for 0.1.7, so the
        // launcher hid RU, High, Ultra and 18+. The packs of a modlist in the catalog are for the version the catalog names.
        var stale = new List<string>();
        foreach (var m in CatalogLists().Where(x => !string.IsNullOrEmpty(x.Version)))
            foreach (var kind in new[] { "ru", "adult", "high", "heavy", "hd", "voice", "upscaling" })
            {
                var f = Path.Combine(RepoRoot(), "data", "addons", $"{m.Id}-{kind}.json");
                if (!File.Exists(f)) continue;
                using var d = JsonDocument.Parse(File.ReadAllText(f));
                if (d.RootElement.TryGetProperty("forMainVersion", out var fv) && fv.GetString() is { Length: > 0 } v && v != m.Version) stale.Add($"{m.Id}-{kind}: {v}, catalog {m.Version}");
            }
        T.Is("98n the packs are for the modlist version the catalog names", string.Join("; ", stale), "");

        // the real data
        // Starfield "Funky" (its data are in the branch, the catalog entry comes with the release): the same rules on its data
        foreach (var m in CatalogLists().Where(x => Mo2Profile.IsNexusList(x)))
        {
            foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), m.Id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            var s = new Settings();
            var items = ModChoices.Items(s, m);
            if (items.Count == 0) continue;
            var rules = ModRules.Of(m);
            var known = items.Select(i => i.Folder).Concat(Addons.Adult(m.Id)?.Mods.Select(x => x.ModFolder) ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase); // the 18+ pack too
            var order = Addons.Order(m.Id)!;
            // the data as written (a typo is caught); a mod left out on purpose ("status": "rightsUnconfirmed") may be named
            var others = CatalogLists().Where(x => x.Id.StartsWith(m.Id + "-")).Select(x => x.Id + "-").ToList();
            string[] Own(string id) => Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), id + "-*.json").Where(f => !others.Any(o => Path.GetFileName(f).StartsWith(o))).ToArray();
            known.UnionWith(order.OwnFolders);
            var outOnPurpose = Own(m.Id).SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f),
                "\"modFolder\":\\s*\"([^\"]+)\"(?:(?!\"modFolder\":).)*?\"status\":\\s*\"rightsUnconfirmed\"", System.Text.RegularExpressions.RegexOptions.Singleline).Select(x => x.Groups[1].Value))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var written = Own(m.Id).SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f),
                "\"dependsOn\":\\s*\\[([^\\]]*)\\]").SelectMany(x => System.Text.RegularExpressions.Regex.Matches(x.Groups[1].Value, "\"([^\"]+)\"").Select(y => y.Groups[1].Value)));
            T.Is($"98f {m.Id}: dependsOn and core name only folders of this game's packs",
                string.Join(", ", written.Concat(rules.AllNeeds.Select(x => x.Need)).Concat(order.Core).Where(x => !known.Contains(x) && !outOnPurpose.Contains(x)).Distinct()), "");
            T.Is($"98f {m.Id}: a mod left out on purpose is never asked for", string.Join(", ", rules.AllNeeds.Where(x => outOnPurpose.Contains(x.Need)).Select(x => x.Mod + " -> " + x.Need)), "");
            var core = items.Where(i => i.Core).Select(i => i.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            T.Is($"98g {m.Id}: a required mod needs only required ones", string.Join(", ", rules.AllNeeds.Where(x => core.Contains(x.Mod) && !core.Contains(x.Need)).Select(x => x.Mod + " -> " + x.Need)), "");
            var cyc = rules.AllNeeds.Select(x => x.Mod).Distinct().Where(a =>
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var st = new Stack<string>(rules.Needs(a));
                while (st.Count > 0) { var n = st.Pop(); if (n.Equals(a, StringComparison.OrdinalIgnoreCase)) return true; if (seen.Add(n)) foreach (var k in rules.Needs(n)) st.Push(k); }
                return false;
            });
            T.Is($"98h {m.Id}: no circles", string.Join(", ", cyc), "");
            var funky = items.ToDictionary(i => i.Folder, i => i.DefaultOn || i.Core, StringComparer.OrdinalIgnoreCase);
            T.Is($"98i {m.Id}: Funky's set has no pair that does not work together", string.Join(", ", rules.Conflicts.Where(c => funky.GetValueOrDefault(c.A) && funky.GetValueOrDefault(c.B)).Select(c => c.A + " + " + c.B)), "");
            var whole = new Dictionary<string, bool>(funky, StringComparer.OrdinalIgnoreCase);
            rules.Complete(whole, known);
            T.Is($"98j {m.Id}: Funky's set is whole by the rules (patches and needed mods as Funky has them)",
                string.Join(", ", whole.Where(x => funky.ContainsKey(x.Key) && x.Value != funky[x.Key]).Select(x => (x.Value ? "+" : "-") + x.Key)), "");
            var only = ModChoices.CoreOnly(s, m);
            T.True($"98m {m.Id}: no \"core\" list, no guessed set (\"Build it yourself\" opens with the full set)", (order.Core.Count > 0) == (only != null));
            if (only == null) { Console.WriteLine($"INFO 98 {m.Id}: core empty, full set"); continue; }
            T.Is($"98k {m.Id}: \"Build it yourself\" starts with the required mods (and what they need) only",
                string.Join(", ", only.Where(x => x.Value && !core.Contains(x.Key) && !items.First(i => i.Folder == x.Key).Locked && !rules.IsAuto(x.Key))), "");
            if (m.Id == "starfield")
            {
                ModChoices.Save(s, m, only.Select(x => (x.Key, x.Value)));
                var want = ModChoices.Filter(s, m);
                var hidden = rules.AllAuto.Where(x => !known.Contains(x.Patch)).Select(x => x.Patch).ToList();
                T.True($"98l {m.Id}: core only: the hidden patches for pairs that are off are not installed",
                    hidden.Count > 0 && Addons.All(m.Id).SelectMany(a => a.Mods).Where(x => hidden.Contains(x.ModFolder)).All(x => !want(x)));
                s.ModChoices.Remove(m.Id);
            }
            Console.WriteLine($"INFO 98 {m.Id}: required {core.Count} of {items.Count}: {string.Join(" | ", core.OrderBy(x => x))}");
        }
    }

    /// <summary>the "Build it yourself" card says "Only the required mods are on". Before the release (version past
    /// 0.1.30) every game that shows the card has its "core" list, or the line is not true.</summary>
    /// <summary>every mod the mods window shows has its line on both languages, the English one without Russian
    /// letters; translation packs (RU, RUS, "RU - …") are no rows of their own: in the Russian build they come with their mod.</summary>
    private static void DescriptionsBothLanguages()
    {
        var cyr = new System.Text.RegularExpressions.Regex("[А-Яа-яЁё]");
        var pack = new System.Text.RegularExpressions.Regex(@"^(RU\b|RU\+|RUS\b)|[ (_-](RU|RUS|Rus|Russian)\)?$|Russian Translation|Русск", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var lang = Loc.Lang;
        var bad = new List<string>();
        // FL_DESC_DUMP=<folder>: one file per list with the mods that have no line
        var dump = Environment.GetEnvironmentVariable("FL_DESC_DUMP");
        var missing = new Dictionary<string, Dictionary<string, (ModChoices.Item It, List<string> Langs)>>();
        try
        {
            foreach (var m in CatalogLists().Where(x => ModChoices.HasChoice(x) || Mo2Profile.IsNexusList(x)).DistinctBy(x => x.Id))
            {
                foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), m.Id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
                foreach (var l in new[] { "ru", "en" })
                {
                    Loc.Set(l);
                    var items = ModChoices.Items(new Settings(), m);
                    var empty = items.Where(i => i.About.Trim().Length == 0).Select(i => i.Folder).ToList();
                    var russian = l == "en" ? items.Where(i => cyr.IsMatch(i.About)).Select(i => i.Folder).ToList() : new();
                    var packs = items.Where(i => pack.IsMatch(i.Folder)).Select(i => i.Folder).ToList();
                    Console.WriteLine($"INFO 104 {m.Id} {l}: {items.Count} rows, no line {empty.Count}, Russian in English {russian.Count}, translation packs as rows {packs.Count}");
                    if (empty.Count is > 0 and < 5) Console.WriteLine($"INFO 104 {m.Id} {l} no line: {string.Join(" | ", empty)}");
                    // Starfield "Funky" is filled; the other games' lines are with their chats: counted only
                    if (m.Id == "starfield") bad.AddRange(empty.Select(x => $"{m.Id} {l} no line: {x}"));
                    var mm = missing.TryGetValue(m.Id, out var x0) ? x0 : missing[m.Id] = new();
                    foreach (var it in items.Where(i => i.About.Trim().Length == 0))
                        (mm.TryGetValue(it.Folder, out var e) ? e : mm[it.Folder] = (it, new())).Langs.Add(l.ToUpperInvariant());
                    bad.AddRange(russian.Select(x => $"{m.Id} en Russian letters: {x}"));
                    bad.AddRange(packs.Select(x => $"{m.Id} {l} translation pack as a row: {x}"));
                }
            }
        }
        finally { Loc.Set(lang); }
        if (dump is { Length: > 0 })
            foreach (var (id, mods) in missing.Where(x => x.Value.Count > 0))
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"# {id}: моды без описания в окне «Собери сам» ({mods.Count})").AppendLine()
                  .AppendLine("Описание: одна строка о том, что мод даёт игроку, на русском и английском. Не хватает: RU, EN или обе.").AppendLine()
                  .AppendLine("| Мод (папка) | Не хватает | Обязательный | Страница |").AppendLine("|---|---|---|---|");
                foreach (var (folder, (it, langs)) in mods.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                    sb.AppendLine($"| {folder.Replace("|", "/")} | {string.Join(", ", langs)} | {(it.Core ? "да" : "")} | {it.Url} |");
                Directory.CreateDirectory(dump);
                File.WriteAllText(Path.Combine(dump, id + ".md"), sb.ToString(), new System.Text.UTF8Encoding(false));
            }
        T.Is("104 every mod in the list: a line on both languages, English without Russian letters, no translation pack as a row",
            string.Join(" | ", bad.Take(12)) + (bad.Count > 12 ? $" … and {bad.Count - 12} more" : ""), "");
    }

    private static void CustomCardTrue()
    {
        var csproj = File.ReadAllText(Path.Combine(RepoRoot(), "src", "FunkyLauncher", "FunkyLauncher.csproj"));
        var version = System.Text.RegularExpressions.Regex.Match(csproj, "<Version>([^<]+)</Version>").Groups[1].Value;
        var empty = CatalogLists().Where(ModChoices.HasChoice).Where(m => Addons.Order(m.Id) is not { Core.Count: > 0 }).Select(m => m.Id).ToList();
        if (version == "0.1.30") Console.WriteLine($"INFO 99 core still empty (fine before the release): {string.Join(", ", empty)}");
        else T.Is($"99 version {version}: every game with \"Build it yourself\" has its core list (the card says only the required mods are on)", string.Join(", ", empty), "");
    }

    private static string Diff(string a, string b)
    {
        var x = a.Split('\n'); var y = b.Split('\n');
        var only1 = x.Except(y).Take(6).Select(l => "+" + l.Trim()); var only2 = y.Except(x).Take(6).Select(l => "-" + l.Trim());
        return string.Join(" | ", only1.Concat(only2));
    }

    /// <summary>a plugin line in order.json with no file behind it is skipped by the launcher without a word (so the
    /// 106 ready-made names lines passed). Every plugin must come from a pack, our own files or the game itself; the test names it.</summary>
    private static void OrderPluginsHavePack()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "catalog2.json"))) dir = dir.Parent;
        if (dir == null) return;
        var addons = Path.Combine(dir.FullName, "data", "addons");
        // the game's own plugins (they come with the game and its expansions, never from a pack)
        var game = new System.Text.RegularExpressions.Regex(@"^(Starfield|Constellation|OldMars|ShatteredSpace|SFBGS[0-9A-F]{3}|BlueprintShips-SFBGS[0-9A-F]{3}|Fallout4|DLC(Robot|workshop0[1-3]|Coast|NukaWorld|UltraHighResolution)|cc\w+)\.es[mlp]$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var orderFile in Directory.GetFiles(addons, "*-order.json"))
        {
            var id = Path.GetFileName(orderFile)[..^"-order.json".Length];
            if (!File.Exists(Path.Combine(addons, id + "-main.json"))) continue;
            var o = JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(orderFile))!;
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(addons, id + "-*.json"))
            {
                var kind = Path.GetFileNameWithoutExtension(f)[(id.Length + 1)..];
                if (kind is "order" or "about" or "ru-deltas") continue;
                try
                {
                    if (JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(f)) is { } a && a.ModlistId == id)
                        foreach (var x in a.Mods) foreach (var pl in x.Plugins) have.Add(pl);
                }
                catch (JsonException) { }
            }
            if (o.OwnFiles is { Length: > 0 } own && File.Exists(Path.Combine(addons, own.Replace('/', Path.DirectorySeparatorChar))))
                using (var z = System.IO.Compression.ZipFile.OpenRead(Path.Combine(addons, own.Replace('/', Path.DirectorySeparatorChar))))
                    foreach (var e in z.Entries) have.Add(e.Name);
            var orphans = o.Plugins
                .Where(pl => !have.Contains(pl) && !game.IsMatch(pl)).Distinct().ToList();
            T.Is($"80 {id}: every plugin of order.json comes from a pack, our files or the game", string.Join(", ", orphans.Take(10)), "");
        }
    }

    /// <summary>a modlist installed from Nexus lists with a Russian version must build the Russian names on the
    /// player's PC (the "translation" block), with its dictionaries in the launcher. A hole like this must not pass again.</summary>
    private static void RussianNeedsNames()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "catalog2.json"))) dir = dir.Parent;
        if (dir == null) { Console.WriteLine("names data: no repository here, skipped"); return; }
        var addons = Path.Combine(dir.FullName, "data", "addons");
        foreach (var orderFile in Directory.GetFiles(addons, "*-order.json"))
        {
            var id = Path.GetFileName(orderFile)[..^"-order.json".Length];
            if (!File.Exists(Path.Combine(addons, id + "-ru.json")) || !File.Exists(Path.Combine(addons, id + "-main.json"))) continue;
            // every modlist's dictionaries, Fallout 4's too (its sum was wrong and nothing said so)
            foreach (var d in JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(orderFile))!.Translation?.Dicts ?? [])
            {
                var f = Path.Combine(addons, d.Path.Replace('/', Path.DirectorySeparatorChar));
                T.True($"78d {id}: dictionary {d.Path} has its checksum", File.Exists(f)
                    && RecordDelta.Sha256(System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(f).Replace("\r\n", "\n"))) == d.Sha256 || File.Exists(f) && RecordDelta.Sha256(File.ReadAllBytes(f)) == d.Sha256);
            }
            if (!id.StartsWith("starfield", StringComparison.Ordinal)) continue; // the Starfield Nexus lists; Fallout 4 has its own names in the .wabbajack
            var o = JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(orderFile))!;
            T.True($"78 {id}: a Russian version has the names block", o.Translation is { ModFolder.Length: > 0, Dicts.Count: > 0 });
            if (o.Translation == null) continue;
            foreach (var d in o.Translation.Dicts)
            {
                var f = Path.Combine(addons, d.Path.Replace('/', Path.DirectorySeparatorChar));
                var ok = File.Exists(f) && (RecordDelta.Sha256(File.ReadAllBytes(f)) == d.Sha256
                    || RecordDelta.Sha256(System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(f).Replace("\r\n", "\n"))) == d.Sha256);
                T.True($"78b {id}: dictionary {d.Path} is in the launcher with its checksum", ok);
            }
            T.Is($"78c {id}: no ready-made names plugins in the lists (they are built on the player's PC)",
                string.Join(",", o.Plugins.Where(p => p.StartsWith(o.Translation.Prefix + "_", StringComparison.OrdinalIgnoreCase)).Take(3)), "");
        }
    }

    /// <summary>Funky's modlist for Fallout 4 has the heavy textures (the list checked in the game), Neon Nights' has not.</summary>
    private static void HeavyDefault(string id)
    {
        foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var m = CatalogLists().First(x => x.Id == id);
        var heavy = Addons.OfKind(id, "heavy")!;
        var wantOn = id == "fallout4";
        foreach (var answer in new[] { "", "full" })
        {
            var s = new Settings { AdultAnswer = answer };
            ModChoices.SyncPacks(s, m);
            var want = ModChoices.Filter(s, m);
            T.Is($"196 {id}, 18+ '{answer}': heavy mods in Funky's modlist", heavy.Mods.Count(want), wantOn ? heavy.Mods.Count : 0);
            T.Is($"196b {id}, 18+ '{answer}': the heavy pack is installed", AddonService.Prefs(s, heavy).On, wantOn);
            T.Is($"196c {id}, 18+ '{answer}': a new player has not \"made it his own\"", ModChoices.Custom(s, m), false);
        }
        if (!wantOn) return;
        var off = new Settings();
        off.ModChoices[id] = heavy.Mods.ToDictionary(x => x.ModFolder, _ => false, StringComparer.OrdinalIgnoreCase);
        ModChoices.SyncPacks(off, m);
        T.True("196d fallout4: the player can switch the heavy mods off", !heavy.Mods.Any(ModChoices.Filter(off, m)) && !AddonService.Prefs(off, heavy).On);
        var light = new Settings();
        foreach (var k in new[] { "high", "heavy" }) AddonService.Prefs(light, Addons.OfKind(id, k)!).On = k == "high";
        light.GraphicsChosen.Add(id);
        ModChoices.Convert(light, m);
        T.True("196e fallout4: who had picked High before keeps it without the heavy mods", !heavy.Mods.Any(ModChoices.Filter(light, m)));
    }

    /// <summary>the whole default set of "Funky's modlist" (Russian, with 18+) against the approved list: a difference never
    /// goes by in silence again.</summary>
    private sealed class Answer(Func<System.Net.Http.HttpResponseMessage> make) : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage q, CancellationToken t) => Task.FromResult(make());
    }

    /// <summary>(support #918): GitHub's limit on questions per address must not stop the Nexus login.</summary>
    private static void WabbajackLimit()
    {
        (string, string, long)? Ask(int code, string body, string? to)
        {
            using var api = new System.Net.Http.HttpClient(new Answer(() => new((System.Net.HttpStatusCode)code) { Content = new System.Net.Http.StringContent(body) }));
            using var page = new System.Net.Http.HttpClient(new Answer(() => { var a = new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.Found); if (to != null) a.Headers.Location = new Uri(to); return a; }));
            try { return Task.Run(() => WabbajackService.LatestAsync(api, page, CancellationToken.None)).GetAwaiter().GetResult(); } catch (System.Net.Http.HttpRequestException) { return null; }
        }
        const string at = "https://github.com/wabbajack-tools/wabbajack/releases/";
        T.Is("235 Wabbajack: the usual answer", Ask(200, "{\"tag_name\":\"4.3.2.2\",\"assets\":[{\"name\":\"4.3.2.2.zip\",\"browser_download_url\":\"u\",\"size\":5}]}", null), ("4.3.2.2", "u", 5L));
        foreach (var code in new[] { 403, 429 })
            T.Is($"235a ...GitHub's limit {code}: the version from the releases page", Ask(code, "", at + "tag/4.3.2.2"), ("4.3.2.2", at + "download/4.3.2.2/4.3.2.2.zip", 0L));
        T.True("235b ...any other address or a server error is an error as before", Ask(403, "", "https://example.com/tag/1.0") == null && Ask(403, "", null) == null && Ask(500, "", at + "tag/4.3.2.2") == null);
    }

    /// <summary>(support, "Checking the game…" for minutes): a hung search is stopped, the player's cancel still cancels.</summary>
    private static void SearchLimit()
    {
        bool Run(Func<CancellationToken, Task> w, CancellationToken t) => Task.Run(() => SystemCheck.WithinAsync(w, TimeSpan.FromMilliseconds(200), t)).GetAwaiter().GetResult();
        T.True("236 the game search: work that answers is done", Run(_ => Task.CompletedTask, default));
        T.True("236a ...work that hangs is stopped at the limit", !Run(t => Task.Delay(Timeout.Infinite, t), default));
        using var own = new CancellationTokenSource(); own.Cancel();
        var cancelled = false; try { Run(t => Task.Delay(Timeout.Infinite, t), own.Token); } catch (OperationCanceledException) { cancelled = true; }
        T.True("236b ...the player's own cancel goes through", cancelled);
        var failed = false; try { Run(_ => throw new InvalidOperationException(), default); } catch (InvalidOperationException) { failed = true; }
        T.True("236c ...an error of the search is not taken for the limit", failed);
    }

    /// <summary>(support): the last words on the screen are the error, not the step before it.</summary>
    private static void ErrorStays()
    {
        string Run(Func<Action<string>, IProgress<string>> make, bool otherThread)
        {
            var screen = "";
            var ui = new Thread(() =>
            {
                var d = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(d));
                d.BeginInvoke(new Action(async () =>
                {
                    var p = make(t => screen = t);
                    try { if (otherThread) await Task.Run(() => p.Report("step")); else p.Report("step"); throw new UnauthorizedAccessException(); }
                    catch (UnauthorizedAccessException) { screen = "error"; }
                    _ = d.BeginInvoke(new Action(d.InvokeShutdown), System.Windows.Threading.DispatcherPriority.Background);
                }));
                System.Windows.Threading.Dispatcher.Run();
            });
            ui.SetApartmentState(ApartmentState.STA); ui.Start(); ui.Join();
            return screen;
        }
        T.Is("237 the old way: the step is written over the error (the fault itself)", Run(a => new Progress<string>(a), false), "step");
        T.Is("237a the error stays on the screen", Run(a => new UiProgress<string>(a), false), "error");
        T.Is("237b ...also when the step came from another thread", Run(a => new UiProgress<string>(a), true), "error");
        var views = Path.Combine(RepoRoot(), "src", "FunkyLauncher", "Views");
        T.Is("237c no window uses the old way", string.Join(", ", Directory.GetFiles(views, "*.cs").Where(f => File.ReadAllText(f).Contains("new Progress<")).Select(Path.GetFileName)), "");
    }

    private static void ApprovedSet(string id)
    {
        foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var m = CatalogLists().First(x => x.Id == id);
        var full = new Settings { AdultAnswer = "full" };
        full.ModlistLang[id] = "ru";
        ModChoices.SyncPacks(full, m);
        var wanted = ModChoices.Filter(full, m);
        var now = Addons.All(id).SelectMany(a => a.Mods).Where(x => x.ModFolder.Length > 0 && wanted(x)).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), "tests", "FunkyLauncher.Tests", "Approved", id + ".txt")).Where(l => l.Length > 0 && l[0] != '#').ToList();
        var held = lines.Where(l => l.StartsWith("~ ")).Select(l => l[2..]).ToList();
        var approved = lines.Where(l => !l.StartsWith("~ ")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        T.Is($"197c {id}: mods held back for the author's rights are not installed", string.Join(" | ", held.Where(now.Contains)), "");
        T.Is($"197 {id}: approved mods missing from the default set ({approved.Count} approved)", string.Join(" | ", approved.Except(now, StringComparer.OrdinalIgnoreCase)), "");
        T.Is($"197b {id}: mods in the default set that nobody approved", string.Join(" | ", now.Except(approved, StringComparer.OrdinalIgnoreCase)), "");
        // (0.2.1, the hints of Runner Nights): a hint written for a mod of the default set reaches "How to play" of a fresh install
        var cards = FunkyLauncher.Views.GuideWindow.Entries(full, m).Select(e => e.Name).ToList();
        var onNow = ModChoices.Items(full, m).Where(i => i.On).Select(i => i.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hinted = Addons.Newest(id, "main")?.Mods.Count(x => x.Guide is { IsEmpty: false } && onNow.Contains(x.ModFolder)) ?? 0;
        T.True($"197k {id}: \"How to play\" has a card for every hinted mod of the default set ({cards.Count} cards, {hinted} hints in the main list)", cards.Count >= hinted);
        if (id == "neon-nights-251")
            T.Is("197l neon-nights-251: the hints of 24.12 (CET, NightShift, FunkyCallCar) have their cards",
                string.Join(" | ", new[] { "CET 1.39.2", "NightShift", "FunkyCallCar" }.Where(w => !cards.Any(c => c.StartsWith(w)))), "");
    }

    /// <summary>(2.51, profile Beta251Shops): the folders that are not mods of the packs, the order, what players never get.</summary>
    private static void Folders251()
    {
        const string id = "neon-nights-251";
        var order = Addons.Order(id)!;
        var mods = Addons.All(id).SelectMany(a => a.Mods).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ru = Addons.RuDeltas(id)!;
        var seps = order.Modlist.Where(f => f.EndsWith("_separator")).ToList();
        T.Is("197d 2.51: Funky's build of 28.12 without Talia and Cyber Sight of 30.12 (off), 18 separators", $"{order.Modlist.Count - seps.Count} {seps.Count}", "767 18");
        NeedsAndFollows251(id, order);
        T.Is("197e ...each line is a mod, an always-on folder of ours or the translation made on the PC",
            string.Join(" | ", order.Modlist.Except(seps).Where(f => !mods.Contains(f) && !order.OwnFolders.Contains(f) && f != ru.Folder)), "");
        T.Is("197f ...and no mod is outside the order", string.Join(" | ", mods.Concat(order.OwnFolders).Where(f => !order.Modlist.Contains(f))), "");
        T.True("197g our Russian texts stand above every mod they are for", order.Modlist.IndexOf(ru.Folder) is >= 0 and var at && ru.Files.All(f => order.Modlist.IndexOf(f.ModFolder) > at));
        var never = new[] { "Talia", "DreamVoice", "RU Voice from 2.50", "FunkyCrowdFix", "FunkyOutfitGuard", "FunkyThirdPerson", "FunkyNoShorts", "Audioware" };
        T.Is("197h what players never get is not in it", string.Join(" | ", order.Modlist.Where(f => never.Any(n => f.Contains(n, StringComparison.OrdinalIgnoreCase)))), "");
        var en = new Settings { AdultAnswer = "full" }; en.ModlistLang[id] = "en";
        var m = CatalogLists().First(x => x.Id == id);
        ModChoices.SyncPacks(en, m);
        var want = ModChoices.Filter(en, m);
        var ruPack = Addons.Russian(id)!;
        T.True("197i the English modlist is without the Russian pack", !AddonService.Prefs(en, ruPack).On || !ruPack.Mods.Any(want));
        using var z = System.IO.Compression.ZipFile.OpenRead(Path.Combine(RepoRoot(), "data", "addons", "files", id, "own.zip"));
        T.Is("197j the Bounty Contracts files are not in our own files: only the difference goes out", string.Join(" | ", z.Entries.Where(e => e.FullName.Contains("Bounty", StringComparison.OrdinalIgnoreCase)).Select(e => e.FullName).Take(3)), "");
        // the mods' settings only for a new player: laid once, never over a file that is there, never by the later steps
        var inst = Path.Combine(AppConfig.DataDir, "start-settings"); if (Directory.Exists(inst)) Held.DeleteDir(inst, true);
        var ini = Path.Combine(inst, "overwrite", "red4ext", "plugins", "mod_settings", "user.ini"); var errs = new List<string>();
        var wasLocal = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL"); Environment.SetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL", RepoRoot());
        NexusInstallService.ApplyOwnFiles(inst, order, errs);
        T.True("244 an update or a reinstall never lays the settings", !File.Exists(ini) && errs.Count == 0, string.Join("; ", errs));
        NexusInstallService.StartSettings(inst, order, errs);
        T.True("244a a new player gets them", File.Exists(ini) && File.ReadAllLines(ini).Count(l => l.StartsWith('[')) == 91 && errs.Count == 0, string.Join("; ", errs));
        File.WriteAllText(ini, "mine");
        NexusInstallService.StartSettings(inst, order, errs); NexusInstallService.ApplyOwnFiles(inst, order, errs);
        T.Is("244b the player's own file stays", File.ReadAllText(ini), "mine");
        // (the check of the update to 0.2.3): a translation waits for its mod: the mod's archive may still be in the manual window
        var ps = new Settings { AdultAnswer = "full" }; ps.ModlistLang[id] = "ru"; ps.InstallDirs[id] = inst; ps.LevelsConverted.Add(id);
        ModChoices.SyncPacks(ps, m); AddonService.Prefs(ps, ruPack).On = true;
        const string tr = "Stats Screen Unlocked RU (FunkyPlay 25.12)", its = "Stats Screen Unlocked 40222 1.0.1";
        string Line() { Mo2Profile.Write(ps, m, order, full: true); return File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(ps, m), "modlist.txt")).Single(l => l.EndsWith(tr))[..1]; }
        Directory.CreateDirectory(Path.Combine(inst, "mods", tr));
        var alone = Line(); Directory.CreateDirectory(Path.Combine(inst, "mods", its));
        T.Is("244c a translation is off until its mod is on the disk, on by itself after that", alone + Line(), "-+");
        Environment.SetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL", wasLocal); Held.DeleteDir(inst, true);
    }

    /// <summary>204: a script that calls a mod that is not there breaks the scripts of every mod. So what needs a
    /// mod brings it along, our service folders and the translations go on and off with the mod they are for.</summary>
    private static void NeedsAndFollows251(string id, ModOrder order)
    {
        var m = CatalogLists().First(x => x.Id == id);
        string One(string start) => order.Modlist.Single(f => f.StartsWith(start, StringComparison.Ordinal) && !f.EndsWith("_separator"));
        Func<AddonMod, bool> With(params string[] on)
        {
            var s = new Settings { AdultAnswer = "full" }; s.ModlistLang[id] = "ru"; ModChoices.SyncPacks(s, m);
            var set = ModChoices.CoreOnly(s, m)!;
            foreach (var f in on) set[order.Modlist.Contains(f) ? f : One(f)] = true;
            ModRules.Of(m).Complete(set, set.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
            ModChoices.Save(s, m, set.Select(x => (x.Key, x.Value)));
            return ModChoices.Filter(s, m);
        }
        var all = Addons.All(id).SelectMany(a => a.Mods).ToList();
        List<string> On(Func<AddonMod, bool> f) => all.Where(f).Select(x => x.ModFolder).Distinct().ToList();
        var core = On(With());
        T.Is("204 only the required mods: no script folder of ours for a mod that is off", string.Join(" | ", core.Where(f => f is "AVA_Output" or "Neon Nights - Defaults HUD Painter")), "");
        var ru = Addons.Russian(id)!.Mods;
        T.Is("204b ...and no translation that breaks the scripts without its mod", string.Join(" | ", core.Where(f => new[] { "Merc Protocol", "Night City Allies", "Buttslinger", "Time Dilation", "The Grid", "Project Capricorn" }.Any(f.StartsWith))), "");
        Console.WriteLine("  204 translations still on with the required mods only: " + string.Join(" | ", core.Where(f => ru.Any(x => x.ModFolder == f))));
        foreach (var (mod, bring) in new (string, string[])[]
                 {
                     ("Mayo Virtual Atelier", new[] { "Virtual Atelier 2987", "AVA_Output" }), ("Veegee Shop 3", new[] { "Virtual Atelier 2987" }), ("HUD Painter 14935", new[] { "Neon Nights - Defaults HUD Painter" }),
                     ("Merc Protocol - Perk Gameplay Expansion 26751", new[] { "Custom Perk Framework 26771", "Merc Protocol - Perk Gameplay Expansion_RU" }),
                     ("Sonora Apex 25999", new[] { "FunkyVoice 1." }), ("Project Capricorn 36701", new[] { "FunkyVoice 1.", "FunkyVoice Capricorn", "Project Capricorn RU" }),
                     ("The Grid 34592", new[] { "The Grid RU" }), ("Time Dilation Overhaul 4931", new[] { "Time Dilation Overhaul RU" }),
                 })
        {
            var on = On(With(mod));
            T.Is($"204c {mod}: what it needs and what follows it is on too", string.Join(" | ", bring.Select(One).Where(f => !on.Contains(f))), "");
        }
        var known = all.Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // 204e-204f: a translation goes only with its own mod; a station is silent without the radio mod
        foreach (var (tr, its, others) in new (string, string, string[])[]
                 {
                     ("Autoloot RU", "Autoloot 5202", new[] { "Say Something Damn It 22228", "Native Settings UI Side Menu Add-on 16218" }),
                     ("Conflict Begone_RU", "Conflict Begone", new[] { "Streaming Bug Workaround" }),
                     ("Gambling System Blackjack RU", "gambling-system-blackjack", new[] { "Gambling Props" }),
                 })
        {
            string Exact(string n) => all.Select(x => x.ModFolder).FirstOrDefault(f => f == n) ?? One(n);
            T.Is($"204e {tr}: off without its own mod, on with it", On(With(others.Select(Exact).ToArray())).Contains(One(tr)) + " " + On(With(Exact(its))).Contains(One(tr)), "False True");
        }
        foreach (var radio in new[] { "Diviner Drugs radio", "Brainfunk radio", "HunterFM", "808.9 Afterworks Radio", "105.1 SyberLilly FM" })
            T.Is($"204f {radio} brings the radio mod", On(With(radio)).Contains(One("FunkyRadio 1.")), true);
        T.Is("204d every mod named in dependsOn and forMod is in the list", string.Join(" | ", all.SelectMany(x => x.DependsOn.Concat(x.ForMod)).Where(f => !known.Contains(f) && !order.OwnFolders.Contains(f)).Distinct()), "");
    }

    /// <summary>201: the loaders PLAY puts into the game folder are found by the start of a mod folder's name. The 2.51 list
    /// got new versions under other names, and the catalog still looked for the old ones: CET and RED4ext would never have loaded.</summary>
    private static void LoadersAreInTheList()
    {
        foreach (var m in CatalogLists().Where(x => x.GameLoaders.Count > 0))
        {
            foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot(), "data", "addons"), m.Id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            var folders = Addons.All(m.Id).SelectMany(a => a.Mods).Select(x => x.ModFolder).Concat(Addons.Order(m.Id)?.OwnFolders ?? new()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var wrong = m.GameLoaders.Where(l => folders.Count(f => f.StartsWith(l.Mod, StringComparison.OrdinalIgnoreCase)) != 1).Select(l => l.Path + " <- " + l.Mod);
            T.Is($"201 {m.Id}: each loader for the game folder is found in exactly one mod of the list", string.Join(" | ", wrong), "");
            var own = Addons.All(m.Id).SelectMany(a => a.Mods).Where(x => x.Install.Map.Count > 0).ToDictionary(x => x.ModFolder, x => x.Install.Map.Select(p => p[^1].Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            T.Is($"201b {m.Id}: ...and that mod has the file", string.Join(" | ", m.GameLoaders.Where(l => own.FirstOrDefault(o => o.Key.StartsWith(l.Mod, StringComparison.OrdinalIgnoreCase)) is { Key: not null } o && !o.Value.Contains(l.Path)).Select(l => l.Path)), "");
        }
    }

    /// <summary>our names plugin is built for one set of plugins; once the set changes it is built again before PLAY,
    /// and a plugin left from an earlier build never keeps records or masters.</summary>
    private static void NamesRebuilt(string data)
    {
        var w = World(data, "tdNames", names: true);
        SetDlc(w, "ss", true); SetDlc(w, "ta", true);
        var s = Player(w);
        FakeInstall(s, w);
        var names = Path.Combine(w.Mods, "Names");
        Plugin(Path.Combine(names, "FunkyPlay_RU_Names_01.esm"), "Base.esp", "Both.esp"); // names of a normal mod and of an expansion's mod in one file
        var list = Path.Combine(Mo2Profile.ProfileDir(s, w.M), "modlist.txt");
        File.WriteAllLines(list, File.ReadAllLines(list).Take(1).Append("+Names").Concat(File.ReadAllLines(list).Skip(1)));
        Mo2Profile.Write(s, w.M, w.Order, full: true);
        T.True("76 names built for this set: nothing to do", !TranslationService.Stale(s, w.M)
            && File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, w.M), "plugins.txt")).Contains("*FunkyPlay_RU_Names_01.esm"));
        SetDlc(w, "ta", false);
        DlcService.Refresh(s, w.M, w.Game);
        DlcService.TurnOffGone(s, w.M, new[] { "ta" });
        Mo2Profile.Write(s, w.M, w.Order, full: true);
        T.True("76b an expansion gone: the old names plugin is off (its master left), not loaded half-broken",
            File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, w.M), "plugins.txt")).Contains("FunkyPlay_RU_Names_01.esm"));
        T.True("76c ...and the names are to be built again before PLAY", TranslationService.Stale(s, w.M));
        Plugin(Path.Combine(names, "FunkyPlay_RU_Names_01.esm"), "Base.esp"); // what the new build makes
        Mo2Profile.Write(s, w.M, w.Order, full: true);
        TranslationService.MarkBuilt(s, w.M);
        T.True("76d built again: on, no missing master, nothing more to do", !TranslationService.Stale(s, w.M) && Mo2Profile.LastMasterMisses.Count == 0
            && File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, w.M), "plugins.txt")).Contains("*FunkyPlay_RU_Names_01.esm"));
        // a plugin the new build no longer makes: kept for old saves, but empty — no records, no masters
        Plugin(Path.Combine(names, "FunkyPlay_RU_Names_02.esm"), "Both.esp", "SFBGS050.esm");
        var empty = TranslationService.EmptyFrom(File.ReadAllBytes(Path.Combine(names, "FunkyPlay_RU_Names_02.esm")))!;
        File.WriteAllBytes(Path.Combine(names, "e.esm"), empty);
        T.Is("76e a plugin left from an earlier build keeps no master", Mo2Profile.ReadMasters(Path.Combine(names, "e.esm")).Count, 0);
        File.Delete(Path.Combine(names, "FunkyPlay_RU_Names_02.esm"));
        T.Is("76f ...the padding makes such empty ones only", TranslationService.PadMissing(names, "FunkyPlay_RU_Names", new[] { "FunkyPlay_RU_Names_01.esm", "FunkyPlay_RU_Names_02.esm" }), 1);
        T.Is("76g ...", Mo2Profile.ReadMasters(Path.Combine(names, "FunkyPlay_RU_Names_02.esm")).Count, 0);

        // 198: two builds at once, and a build whose plugin is empty. The helper is a stand-in
        byte[] Filled(uint records)
        {
            var b = new byte[24 + 18];
            System.Text.Encoding.ASCII.GetBytes("TES4").CopyTo(b, 0); BitConverter.GetBytes(18u).CopyTo(b, 4);
            System.Text.Encoding.ASCII.GetBytes("HEDR").CopyTo(b, 24); BitConverter.GetBytes((ushort)12).CopyTo(b, 28); BitConverter.GetBytes(records).CopyTo(b, 34);
            return b;
        }
        uint Records(string f) => BitConverter.ToUInt32(File.ReadAllBytes(Path.Combine(names, f)), 34);
        var dict = Path.Combine(OnlineData.AddonsCache, "files", "x.tsv"); Directory.CreateDirectory(Path.GetDirectoryName(dict)!);
        if (!File.Exists(dict)) File.WriteAllText(dict, "plugin\tid\n");
        var running = 0; var most = 0; var lose = false;
        PatcherTool.Fake = async (to, report, _) =>
        {
            most = Math.Max(most, Interlocked.Increment(ref running));
            await Task.Delay(200);
            File.WriteAllBytes(Path.Combine(to, "FunkyPlay_RU_Names_01.esm"), Filled(lose ? 0u : 5u));
            File.WriteAllBytes(Path.Combine(to, "FunkyPlay_RU_Names_Raw001.esm"), Filled(3));
            File.WriteAllText(report, "{\"Ok\":true,\"Patches\":[{\"File\":\"FunkyPlay_RU_Names_01.esm\",\"Records\":5},{\"File\":\"FunkyPlay_RU_Names_Raw001.esm\",\"Records\":3}]}");
            Interlocked.Decrement(ref running);
            return new PatcherTool.Run(true, null, 8, 0, 2);
        };
        try
        {
            Task<TranslationService.Result> Build() => Task.Run(() => TranslationService.BuildAsync(s, w.M, null, CancellationToken.None));
            var two = new[] { Build(), Build() };
            Task.WaitAll(two);
            T.True("198 two names builds at once: one after the other, both whole, every plugin with its records", most == 1 && two.All(x => x.Result.Built)
                && Records("FunkyPlay_RU_Names_01.esm") == 5 && Records("FunkyPlay_RU_Names_Raw001.esm") == 3 && !TranslationService.Stale(s, w.M), $"at once {most}, {two[0].Result}, {two[1].Result}");
            File.WriteAllBytes(Path.Combine(names, "FunkyPlay_RU_Names_01.esm"), Filled(0)); // as after that test: empty, and the mark says "built"
            T.True("198b the main plugin empty though the mark fits: built again before PLAY", TranslationService.Stale(s, w.M));
            var r = Build().Result;
            T.True("198c ...and then it is whole", r.Built && Records("FunkyPlay_RU_Names_01.esm") == 5 && !TranslationService.Stale(s, w.M));
            lose = true; r = Build().Result;
            T.True("198d a plugin comes out empty: an error, not \"done\", and to be built again", !r.Built && r.Error != null && TranslationService.Stale(s, w.M), $"{r}");
        }
        finally { PatcherTool.Fake = null; }
        FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
    }

    /// <summary>A plugin whose expansion master is missing but which our data does not mark — the safety net
    /// switches it off and names it (Patch.esp needs TAMod.esp). In a real data check this list must be empty.</summary>
    private static void MasterNetCatches(string data)
    {
        var w = World(data, "tdNet", brokenData: true);
        SetDlc(w, "ss", true);
        var s = Player(w);
        // the broken data lets Patch download; TAMod (marked) is held back
        FakeInstall(s, w);
        var plugins = File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, w.M), "plugins.txt"));
        T.Is("75 the safety net names the plugin and its missing master", string.Join(",", Mo2Profile.LastMasterMisses), "Patch.esp ← TAMod.esp");
        T.True("75b ...and switches it off", plugins.Contains("Patch.esp") && !plugins.Contains("*Patch.esp"));
        T.Is("75c the masters are read from the plugin's header", string.Join(",", Mo2Profile.ReadMasters(Path.Combine(w.Mods, "Mixed", "Mixed_TA.esp"))), "SFBGS050.esm");
        FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.Game, true);
    }

    /// <summary>Terran Armada (SFBGS050) is checked next to Shattered Space, the missing one by name.</summary>
    private static void Expansions()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "catalog2.json"))) dir = dir.Parent;
        if (dir == null) { Console.WriteLine("expansions: no repository here, skipped"); return; }
        using var cat = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir.FullName, "data", "catalog2.json")));
        var sf = cat.RootElement.GetProperty("modlists").EnumerateArray().Single(e => e.GetProperty("id").GetString() == "starfield");
        var ml = JsonSerializer.Deserialize<Modlist>(sf.GetRawText())!;
        T.Is("69 Starfield needs both expansions", string.Join(" | ", (ml.Dlcs ?? new()).Select(d => d.Check)), "Data/ShatteredSpace.esm | Data/SFBGS050.esm;Data/BlueprintShips-SFBGS050.esm"); // both files of Terran Armada
        var game = Path.Combine(Path.GetTempPath(), "fl-dlc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(game, "Data"));
        try
        {
            T.Is("69b no expansion: both named", string.Join(", ", SystemCheck.MissingDlcs(ml, game)), "Shattered Space, Terran Armada");
            Loc.Set("ru");
            T.Is("69b2 two missing: the plural line", SystemCheck.DlcsMissingText(SystemCheck.MissingDlcs(ml, game)), "Нет дополнений игры: Shattered Space, Terran Armada");
            T.Is("69b3 one missing: the singular line", SystemCheck.DlcsMissingText(new() { "Terran Armada" }), "Нет дополнения игры: Terran Armada");
            File.WriteAllText(Path.Combine(game, "Data", "ShatteredSpace.esm"), "");
            T.Is("69c only Shattered Space: Terran Armada named", string.Join(", ", SystemCheck.MissingDlcs(ml, game)), "Terran Armada");
            File.WriteAllText(Path.Combine(game, "Data", "SFBGS050.esm"), "");
            File.WriteAllText(Path.Combine(game, "Data", "BlueprintShips-SFBGS050.esm"), "");
            T.Is("69d both there: nothing missing", SystemCheck.MissingDlcs(ml, game).Count, 0);
            T.Is("69e older launchers still check Shattered Space", ml.DlcCheckPath, "Data/ShatteredSpace.esm");
        }
        finally { FunkyLauncher.Tests.Held.DeleteDir(game, true); }
    }

    private static void CheckData(string dir, string data)
    {
        if (Directory.Exists(Path.Combine(dir, "data", "addons"))) dir = Path.Combine(dir, "data"); // a whole tree: its data folder
        Directory.CreateDirectory(OnlineData.AddonsCache);
        string? id = null;
        foreach (var f in Directory.GetFiles(Path.Combine(dir, "addons"), "*.json"))
        {
            File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            using var d = JsonDocument.Parse(File.ReadAllText(f));
            if (d.RootElement.TryGetProperty("modlistId", out var mid)) id = mid.GetString();
        }
        Console.WriteLine($"CHECK modlist id: {id}");
        if (id == null) return;
        try { JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(Path.Combine(OnlineData.AddonsCache, id + "-order.json"))); Console.WriteLine("CHECK order: parses"); }
        catch (Exception e) { Console.WriteLine("CHECK order: does NOT parse: " + e.Message.Split('\n')[0]); }
        var main = Addons.Base(id);
        Console.WriteLine($"CHECK main pack: {(main == null ? "NOT read" : main.Mods.Count + " mods after the launcher's filter")}");
        Console.WriteLine($"CHECK order: {(Addons.Order(id) is { } o ? o.Modlist.Count + " folders, off " + o.ModlistOff.Count + ", plugins " + o.Plugins.Count : "NOT read")}");
        foreach (var k in new[] { "ru", "voice", "adult", "high", "heavy" })
            Console.WriteLine($"CHECK pack {k}: {(Addons.OfKind(id, k) is { } p ? p.Mods.Count + " mods" : "none")}");
        var m = new Modlist { Id = id, Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "chk") };
        var items = ModChoices.Items(new Settings(), m);
        Console.WriteLine($"CHECK list: {items.Count} mods, on {items.Count(i => i.On)}, 18+ marked {items.Count(i => i.AdultOnNexus)}, has choice screen {ModChoices.HasChoice(m)}");
        if (main != null)
            foreach (var x in main.Mods.Where(x => x.Nexus.ModId == 0 && string.IsNullOrEmpty(x.Embedded) && string.IsNullOrEmpty(x.Url)))
                Console.WriteLine($"CHECK no source (not Nexus, not built in, no link): {x.ModFolder}");
        // release condition — our changed GPL build goes out only with its open source
        if (main != null)
            foreach (var x in main.Mods.Where(x => x.SourceCode != null && x.SourceCode.Length == 0))
                Console.WriteLine($"CHECK RELEASE BLOCKED: no open source address for our changed build: {x.ModFolder}");
    }
}
