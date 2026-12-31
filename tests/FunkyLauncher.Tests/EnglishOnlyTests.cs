// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>nothing Russian for a player of the English launcher.</summary>
internal static class EnglishOnlyTests
{
    private static bool Cyr(string? s) => s != null && Regex.IsMatch(s, "[а-яА-ЯёЁ]");

    public static void Run(string data)
    {
        var lang = Loc.Lang;
        try { Languages(data); TwoNames(data); GtaMenus(data); Data(); Needs(); Sources(); PageTexts(); }
        finally { Loc.Set(lang); }
    }

    /// <summary>the English page of a modlist does not speak of
    /// the Russian version, of translations or of the Russian names program; sizes are the counted ones.</summary>
    private static void PageTexts()
    {
        var bad = new List<string>();
        foreach (var m in BuildChoiceTests.CatalogLists(real: true))
            foreach (var t in new[] { m.Description?.En, m.Details?.En, m.Requirements?.En })
                if (t != null && System.Text.RegularExpressions.Regex.IsMatch(t, @"Russian (or English|translation|version|text)|\btranslations?\b|31, 36")) bad.Add(m.Id);
        // nor do the captions of the mods an English player sees (a translation's own folder is not shown to him)
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), "*-about.json"))
            foreach (var x in System.Text.Json.JsonDocument.Parse(File.ReadAllText(f)).RootElement.GetProperty("mods").EnumerateObject())
                if (!System.Text.RegularExpressions.Regex.IsMatch(x.Name, @"\bRU\b|Russian voice") && x.Value.TryGetProperty("en", out var e) && e.GetString() is { } c
                    && System.Text.RegularExpressions.Regex.IsMatch(c, @"Russian (or English|translation|version|text)|\btranslations?\b")) bad.Add(x.Name);
        T.Is("234f no Russian version, translations or old sizes on English modlist pages", string.Join(", ", bad.Distinct()), "");
        Loc.Set("en");
        T.True("234g the English licence line has no Russian names program", !Loc.T("settings.about.thirdparty").Contains("FunkyPatcher"));
    }

    private static void Languages(string data)
    {
        var m = new Modlist { Id = "enlang", Game = "Starfield", Installer = "nexus", Version = "1.0" };
        var dir = Path.Combine(data, "enlang"); Directory.CreateDirectory(dir);
        Loc.Set("en");
        var s = new Settings(); s.InstallDirs[m.Id] = dir;
        s.MarkInstalled(m, dir, "1.0", notify: false);
        Loc.Set("ru");
        T.Is("228 installed from the English window, the window switched to Russian: the modlist stays English", s.LangOf(m.Id), "en");
        var r = new Settings(); r.InstallDirs[m.Id] = dir;
        r.MarkInstalled(m, dir, "1.0", notify: false);
        Loc.Set("en");
        T.Is("228a ...and a Russian one stays Russian in the English window", r.LangOf(m.Id), "ru");
        var old = new Settings(); old.InstalledVersions[m.Id] = "0.9";
        old.Addons["enlang-ru"] = new AddonPrefs { On = true };
        T.Is("228b an install from before 19.12 (nothing written): its Russian pack is on, so it is Russian", old.LangOf(m.Id), "ru");
        Loc.Set("ru"); old.Addons["enlang-ru"].On = false;
        T.Is("228c ...the pack off: English", old.LangOf(m.Id), "en");
        T.Is("228d nothing installed: the window's language", new Settings().LangOf(m.Id), "ru");
        FunkyLauncher.Tests.Held.DeleteDir(dir, true);
    }

    private static void TwoNames(string data)
    {
        BuildChoiceTests.CatalogLists();
        var pack = JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "fallout4-main.json")))!;
        var x = pack.Mods.First(v => v.ModFolder == "Picturesque Presets - 9 Female");
        var mods = Path.Combine(data, "twonames"); var dir = Path.Combine(mods, x.ModFolder);
        var was = AddonService.RussianNames;
        try
        {
            AddonService.RussianNames = true;
            foreach (var p in x.Install.Map) { var f = Path.Combine(dir, p[2]); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, p[0]); }
            var hash = (string)typeof(AddonService).GetMethod("LayoutHash", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, new object[] { x })!;
            File.WriteAllText(Path.Combine(dir, "meta.ini"), $"[General]\r\nrepository=Nexus\r\nfunkyLayout={hash}\r\n\r\n[installedFiles]\r\n1\\modid={x.Nexus.ModId}\r\n1\\fileid={x.Nexus.FileId}\r\nsize=1\r\n");
            T.True("229 the nine presets as the Russian install lays them", AddonService.IsCurrent(mods, x));
            AddonService.RussianNames = false; AddonService.RenameTwoNamed(mods, new[] { x });
            var names = Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(f => f).ToList();
            T.True("229a the modlist switched to English: all nine get their English names, no Russian one is left", names.Count == 9 && !names.Any(Cyr), string.Join(", ", names));
            T.True("229b ...each with its own content, and the mod counts as installed (no new download)",
                x.Install.Map.All(p => File.ReadAllText(Path.Combine(dir, p[1])) == p[0]) && AddonService.IsCurrent(mods, x));
            AddonService.RussianNames = true; AddonService.RenameTwoNamed(mods, new[] { x });
            T.True("229c ...and back to Russian the same way", x.Install.Map.All(p => File.Exists(Path.Combine(dir, p[2])) && !File.Exists(Path.Combine(dir, p[1]))) && AddonService.IsCurrent(mods, x));
        }
        finally { AddonService.RussianNames = was; FunkyLauncher.Tests.Held.DeleteDir(mods, true); }
    }

    private static void GtaMenus(string data)
    {
        var game = Path.Combine(data, "gta-menus");
        var packs = new[] { "gta5v3-main.json", "gta5v3-high.json", "gta5v3-heavy.json" }.Where(n => !File.Exists(Path.Combine(OnlineData.AddonsCache, n))).ToList();
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in packs) File.Copy(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", f), Path.Combine(OnlineData.AddonsCache, f));
        var main = GtaInstallService.LoadPack("main")!;
        var with = main.Mods.Where(x => x.IniSet.Any(i => i.Value.Any(v => v.Value.Any(k => k.Value.StartsWith("{ru?"))))).ToList();
        T.Is("230 GTA's mods with a menu language set by the launcher (0.2.1: our own 20 and the three authors' ones of the game with NVE)", with.Count, 23);
        var ours = Path.Combine(game, "_FunkyPlay"); Directory.CreateDirectory(ours);
        File.WriteAllText(Path.Combine(ours, "installed.txt"), "+ x\n");
        var files = new List<(string File, string Section, string Key, string Ru, string En)>();
        foreach (var (rel, sections) in with.SelectMany(x => x.IniSet))
            foreach (var (section, keys) in sections)
                foreach (var (key, raw) in keys)
                {
                    var c = Regex.Match(raw, @"^\{ru\?([^:}]*):([^}]*)\}$"); if (!c.Success) continue;
                    var f = Path.Combine(game, rel.Replace('/', '\\')); Directory.CreateDirectory(Path.GetDirectoryName(f)!);
                    File.WriteAllText(f, $"[{section}]\r\nOther=1\r\n{key}={c.Groups[1].Value} ; note\r\n");
                    files.Add((f, section, key, c.Groups[1].Value, c.Groups[2].Value));
                }
        string At(int i) => GtaInstallService.GetIni(File.ReadAllLines(files[i].File).ToList(), files[i].Section, files[i].Key) ?? "";
        Loc.Set("en"); var n = GtaInstallService.MenuLanguage(game);
        T.True("230a installed from the Russian window, played from the English one: the menus turn English", n == files.Count && files.Select((f, i) => At(i) == f.En).All(v => v), n.ToString());
        T.True("230b ...nothing else in the files changes", files.All(f => File.ReadAllText(f.File).Contains("Other=1") && File.ReadAllText(f.File).Contains("; note")));
        T.Is("230c ...a second start changes nothing", GtaInstallService.MenuLanguage(game), 0);
        File.WriteAllText(files[0].File, $"[{files[0].Section}]\r\n{files[0].Key}=German\r\n");
        Loc.Set("ru"); n = GtaInstallService.MenuLanguage(game);
        T.True("230d the player's own language is left alone, the others follow the window", n == files.Count - 1 && At(0) == "German" && files.Select((f, i) => i == 0 || At(i) == f.Ru).All(v => v), n.ToString());
        FunkyLauncher.Tests.Held.DeleteDir(game, true);
        foreach (var f in packs) File.Delete(Path.Combine(OnlineData.AddonsCache, f));
    }

    /// <summary>The data of every modlist: what an English install takes has no Russian in it.</summary>
    private static void Data()
    {
        var dir = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons");
        foreach (var id in new[] { "neon-nights", "neon-nights-251", "fallout4", "starfield" })
        {
            var bad = new List<string>();
            var order = JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(Path.Combine(dir, id + "-order.json")))!;
            var ruOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kind in new[] { "ru", "voice" })
                if (File.Exists(Path.Combine(dir, $"{id}-{kind}.json")))
                    ruOnly.UnionWith(JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(Path.Combine(dir, $"{id}-{kind}.json")))!.Mods.Select(x => x.ModFolder));
            foreach (var kind in new[] { "main", "high", "heavy", "adult", "upscaling" })
            {
                var f = Path.Combine(dir, $"{id}-{kind}.json"); if (!File.Exists(f)) continue;
                foreach (var x in JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(f))!.Mods)
                    if (Regex.IsMatch(x.ModFolder, @"(^|[ _-])RUS?([ _-]|$)") || Cyr(order.LatinFolders.GetValueOrDefault(x.ModFolder, x.ModFolder)) || Cyr(x.DisplayName.En)) bad.Add(kind + ": " + x.ModFolder);
            }
            bad.AddRange(order.OwnFolders.Where(f => ruOnly.Contains(f) || Regex.IsMatch(f, @"\bRU\b")).Select(f => "own folder: " + f));
            T.Is($"231 {id}: the English install takes no Russian mod, folder or name", string.Join(" | ", bad), "");
            if (order.OwnFiles.Length == 0) continue;
            using var zip = ZipFile.OpenRead(Path.Combine(dir, order.OwnFiles.Replace('/', '\\')));
            var texts = new List<string>();
            foreach (var e in zip.Entries.Where(e => e.Name.Length > 0 && Path.GetExtension(e.Name).ToLowerInvariant() is ".json" or ".ini" or ".reds" or ".lua" or ".txt"))
            {
                if (ruOnly.Any(f => e.FullName.StartsWith("mods/" + f + "/", StringComparison.OrdinalIgnoreCase))) continue;
                using var r = new StreamReader(e.Open()); var t = r.ReadToEnd();
                if (e.Name.Equals("UserSettings.json", StringComparison.OrdinalIgnoreCase) && t.Contains("ru-ru")) texts.Add(e.FullName + " (language)");
            }
            T.Is($"231a {id}: our own settings files do not switch the game to Russian", string.Join(" | ", texts), "");
        }
        using var own = ZipFile.OpenRead(Path.Combine(dir, "files", "neon-nights-251", "own.zip"));
        using var shop = new StreamReader(own.GetEntry("mods/AVA_Output/r6/scripts/ava-generated-shops.reds")!.Open());
        T.True("231b the clothes shop has an English name for a game not in Russian", shop.ReadToEnd().Contains("Shops and Clothing (AVA)"));
    }

    /// <summary>"Build it yourself": one mod switched on brings what it needs.</summary>
    private static void Needs()
    {
        var lists = BuildChoiceTests.CatalogLists();
        var dir = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"); Directory.CreateDirectory(OnlineData.AddonsCache);
        var put = new List<string>();
        foreach (var id in new[] { "fallout4", "starfield", "neon-nights-251", "neon-nights" })
            foreach (var f in Directory.GetFiles(dir, id + "-*.json")) { var to = Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)); if (!File.Exists(to)) { File.Copy(f, to); put.Add(to); } }
        try
        {
            foreach (var id in new[] { "fallout4", "starfield", "neon-nights-251", "neon-nights" })
            {
                var all = Addons.All(id).SelectMany(a => a.Mods).ToList(); var known = all.Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
                T.Is($"232 {id}: every mod named as needed is in the modlist", string.Join(" | ", all.SelectMany(x => x.DependsOn.Where(d => !known.Contains(d) && d != "The Eyes Of Beauty - Preset Plugin" /* left out on purpose, see ModRules.Of */).Select(d => x.ModFolder + " -> " + d)).Distinct()), "");
            }
            // the list of mods an English player looks through, before the install and in "Mods of the modlist"
            var lang = Loc.Lang;
            try
            {
                foreach (var id in new[] { "fallout4", "starfield", "neon-nights-251", "neon-nights" })
                {
                    var m = lists.First(x => x.Id == id); var russian = Addons.RussianFolders(id);
                    static bool Bad(string name) => System.Text.RegularExpressions.Regex.IsMatch(name, @"[А-Яа-яЁё]|\bRU\b|Russian translation|Russian voice");
                    Loc.Set("ru"); var ru = Views.LibraryView.PreviewMods(m);
                    Loc.Set("en"); var en = Views.LibraryView.PreviewMods(m);
                    var items = ModChoices.Items(new Settings { ModlistLang = { [id] = "en" } }, m);
                    T.True($"234 {id}: there are Russian folders to hide", russian.Count > 0 && ru.Any(x => russian.Contains(x.Folder)));
                    T.Is($"234a {id}: the English list before the install has nothing Russian", string.Join(" | ", en.Where(x => russian.Contains(x.Folder) || Bad(x.Name) || Bad(x.Text)).Select(x => x.Name)), "");
                    T.Is($"234b {id}: only the Russian mods are left out", ru.Count - en.Count, ru.Count(x => russian.Contains(x.Folder)));
                    var dropped = (Addons.Order(id)?.Dropped ?? new()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    T.Is($"234d {id}: no mod taken out of the modlist is in the list", string.Join(" | ", ru.Concat(en).Where(x => dropped.Contains(x.Folder)).Select(x => x.Name).Distinct()), "");
                    if (id.StartsWith("neon-nights")) T.True($"234e {id}: the two hairstyles keep their line in \"Build it yourself\"", items.Count(x => x.Folder.Contains("hair_AXL") && x.Name.Contains("hairstyle") && x.About.Length > 0 && x.Author.Length > 0) >= 2);
                    Console.WriteLine($"LIST|{id}|ru={ru.Count}|en={en.Count}");
                    T.Is($"234c {id}: the English window \"Mods of the modlist\" has nothing Russian", string.Join(" | ", items.Where(x => russian.Contains(x.Folder) || Bad(x.Name) || Bad(x.About)).Select(x => x.Name)), "");
                }
            }
            finally { Loc.Set(lang); }
            foreach (var (id, mod, need) in new[]
                     {
                         ("fallout4", "Project Valkyrie", "Outcasts and Remnants - Quest Mod Plus"), ("fallout4", "Companion Status HUD", "HUDFramework"), ("fallout4", "Laser RCW - Fallout New Vegas", "Munitions - Ammo Expansion Project"),
                         ("fallout4", "Christmas Encounters", "Random Encounter Framework"), ("fallout4", "Commonwealth Encounter Pack", "Random Encounter Framework"),
                         ("fallout4", "Previsibines Repair Pack Stable Branch - PRP", "Unofficial Fallout 4 Patch - UFO4P"), ("starfield", "Glock 19 - Glock 19 - MEF - Small Master", "Munitions Expansion Framework"),
                     })
            {
                var set = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) { [mod] = true };
                ModRules.Of(lists.First(x => x.Id == id)).Complete(set);
                T.True($"232a {id}: {mod} brings {need}", set.TryGetValue(need, out var on) && on);
            }
        }
        finally { foreach (var f in put) File.Delete(f); }
    }

    private static void Sources()
    {
        string Src(params string[] p) => File.ReadAllText(Path.Combine(new[] { BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher" }.Concat(p).ToArray()));
        var setup = Src("Views", "SetupView.xaml.cs"); var click = setup[setup.IndexOf("void Apply_Click(", StringComparison.Ordinal)..];
        T.True("233 the language is set before the profile is written (our Russian folders go off with the switch)",
            click.IndexOf("ModlistLang[Ml.Id] = lang", StringComparison.Ordinal) < click.IndexOf("await ApplyLanguageAsync(ru, lang)", StringComparison.Ordinal));
        T.True("233a the English window: no Russian / English choice unless the modlist is Russian, no Russian names block, no voice-over",
            setup.Contains("var langRow = ru != null && (Loc.Lang == \"ru\" || showLang == \"ru\"") && setup.Contains("showLang == \"ru\" && Loc.Lang == \"ru\" && Packs(() => TranslationService.Spec(Ml))")
            && setup.Contains("if (kind == \"voice\" && (Loc.Lang != \"ru\" || showLang != \"ru\")) continue;"));
        T.True("233b translators of the Russian texts are named in the Russian window, the dictionaries are not downloaded for an English modlist",
            Src("Views", "AuthorsView.cs").Contains("if (Loc.Lang == \"ru\" && Addons.RuDeltas(m.Id) is { } td)") && Src("Core", "Addon.cs").Contains("LangById?.Invoke(id) != \"en\" && Order(id)?.Translation"));
    }
}
