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
        try { Choices(data); EngineFixesIni(data); }
        finally { foreach (var f in copied) File.Delete(f); }
    }

    /// <summary>bFixStarmapMenuDatabaseLocationCrash=0 in Starfield Engine Fixes' INI for
    /// everyone (with 1 game 1.16.244 crashes loading after death). Set at every profile write, the author's other lines stay;
    /// the mod reinstalled or updated (its INI back to 1) gets 0 again at the next write.</summary>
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
