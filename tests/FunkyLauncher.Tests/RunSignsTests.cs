// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text.Json;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>release 0.2.3, "errors of the launcher": what is left after a run, the player's own switches in Mod Organizer,
/// Cyberpunk's plugin, an older build kept as it is, the archive picked by hand.</summary>
public static class RunSignsTests
{
    public static void Run(string data)
    {
        var root = Path.Combine(data, "runsigns");
        if (Directory.Exists(root)) Held.DeleteDir(root, true);
        Directory.CreateDirectory(root);
        var lang = Loc.Lang;
        try { After(root); Why(); Plugin(root); InMo2(root); Older(root); Copies(root); Picked(root); Texts(); }
        finally { Loc.Set(lang); RunSigns.MyGamesForTests = null; }
    }

    private static string Put(string text, params string[] path)
    {
        var f = Path.Combine(path);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
        return f;
    }

    private static void After(string root)
    {
        var docs = RunSigns.MyGamesForTests = Path.Combine(root, "My Games");
        var build = Path.Combine(root, "build");
        Directory.CreateDirectory(build);
        var fo4 = new Modlist { Id = "rs-fo4", Game = "Fallout 4", MyGamesFolder = "Fallout4" };
        var sf = new Modlist { Id = "rs-sf", Game = "Starfield", MyGamesFolder = "Starfield" };
        var cp = new Modlist { Id = "rs-cp", Game = "Cyberpunk 2077" };
        var since = DateTime.Now.AddMinutes(-1);
        T.Is("rs1 nothing on the disk: no crash", RunSigns.Crash(build, fo4, since), null);
        var a = Put("x", docs, "Fallout4", "F4SE", "crash-2026.log");
        T.Is("rs1b Fallout 4: the crash log of the script extender", RunSigns.Crash(build, fo4, since), a);
        T.Is("rs1c ...written before the launch does not count", RunSigns.Crash(build, fo4, DateTime.Now.AddMinutes(1)), null);
        var b = Put("x", docs, "Starfield", "SFSE", "Crashlogs", "one.log");
        T.Is("rs1d Starfield: its own folder", RunSigns.Crash(build, sf, since), b);
        var c = Put("x", build, "overwrite", "a", "crash-1.txt");
        T.Is("rs1e Cyberpunk: a mod's crash file in overwrite", RunSigns.Crash(build, cp, since) == c, true);

        T.True("rs2 access violation, stack overflow, fail fast are crashes", new[] { unchecked((int)0xC0000005), unchecked((int)0xC00000FD), unchecked((int)0xC0000409) }.All(x => RunSigns.IsCrashCode(x)));
        T.True("rs2b 0, 1, -1 and an unknown code are not", !RunSigns.IsCrashCode(0) && !RunSigns.IsCrashCode(1) && !RunSigns.IsCrashCode(-1) && !RunSigns.IsCrashCode(null));
        T.Is("rs2c the code as Windows writes it", RunSigns.CodeText(unchecked((int)0xC0000005)), "0xC0000005");

        var game = Path.Combine(root, "cp");
        Directory.CreateDirectory(game);
        T.Is("rs3 no RED4ext in the game: not known", RunSigns.ModsLoaded(build, game, cp, since), null);
        Put("x", game, "red4ext", "RED4ext.dll");
        T.Is("rs3b RED4ext there and no fresh log: the mods did not load", RunSigns.ModsLoaded(build, game, cp, since), false);
        Put("[info] 12 plugin(s) loaded", game, "red4ext", "logs", "red4ext-1.log");
        T.Is("rs3c plugins loaded", RunSigns.ModsLoaded(build, game, cp, since), true);
        Put("[info] 0 plugin(s) loaded", game, "red4ext", "logs", "red4ext-1.log");
        T.Is("rs3d none loaded", RunSigns.ModsLoaded(build, game, cp, since), false);
        Put("[info] starting", game, "red4ext", "logs", "red4ext-1.log");
        T.Is("rs3e the log says nothing about it: not known", RunSigns.ModsLoaded(build, game, cp, since), null);
        T.Is("rs3f Fallout 4: the script extender never wrote here: not known", RunSigns.ModsLoaded(build, game, fo4, since), null);
        var log = Put("x", docs, "Fallout4", "F4SE", "f4se.log");
        T.Is("rs3g ...a fresh log: loaded", RunSigns.ModsLoaded(build, game, fo4, since), true);
        File.SetLastWriteTime(log, since.AddHours(-1));
        T.Is("rs3h ...an old one: not loaded", RunSigns.ModsLoaded(build, game, fo4, since), false);
    }

    private static void Why()
    {
        LaunchReport R(LaunchResult r, double min, string? crash = null, bool? mods = null) => new(r, TimeSpan.FromMinutes(min), crash, null, mods);
        var none = Array.Empty<string>();
        var mine = new[] { "One", "Two", "Three", "Four" };
        T.Is("rs4 the mod loader did nothing: said first of all the guesses", LaunchProblem.Diagnose(R(LaunchResult.Crashed, 1, "x", false), none, mine).Reason, ProblemReason.ModsNotLoaded);
        var f = LaunchProblem.Diagnose(R(LaunchResult.Crashed, 1, "x"), none, mine);
        T.True("rs4b a quick end with the player's own mods in the game: three names and more", f.Reason == ProblemReason.ForeignMods && f.Text.Contains("One, Two, Three…") && !f.Text.Contains("Four"), f.Text);
        T.Is("rs4c after 10 minutes his mods are not named", LaunchProblem.Diagnose(R(LaunchResult.Crashed, 10, "x"), none, mine).Reason, ProblemReason.CrashReport);
        T.Is("rs4d missing files stay the first cause", LaunchProblem.Diagnose(R(LaunchResult.Crashed, 1, "x", false), new[] { "Body" }, mine).Reason, ProblemReason.MissingFiles);

        var n = 0; var told = 0;
        for (var i = 0; i < 200; i++) if (Services.Build.Hang.NeverShown(false, false, ref n)) told++;
        T.Is("rs5 no window for five minutes: told once", told, 1);
        n = 0; told = 0;
        for (var i = 0; i < 200; i++) if (Services.Build.Hang.NeverShown(i % 50 == 49 ? null : false, false, ref n)) told++;
        T.Is("rs5b not known now and then: not told", told, 0);
        n = 0; told = 0;
        for (var i = 0; i < 200; i++) if (Services.Build.Hang.NeverShown(false, true, ref n)) told++;
        T.Is("rs5c it had a window before: another check's work", told, 0);
    }

    private static void Plugin(string root)
    {
        var cp = new Modlist { Id = "rs-cp", Game = "Cyberpunk 2077", Mo2GameName = "Cyberpunk 2077" };
        const string Py = "class G:\n    def _onAboutToRun(self):\n        new_cache_files = [\n            file.relative_to(data_path) for file in data_path.glob(\"r6/cache/*\")\n        ]\n        for file in new_cache_files:\n            qInfo(f'Copying \"{file}\" to overwrite')\n            copy(file)\n";
        foreach (var nl in new[] { "\n", "\r\n" })
        {
            var dir = Path.Combine(root, "py" + nl.Length);
            var f = Put(Py.Replace("\n", nl), dir, "plugins", "basic_games", "games", "game_cyberpunk2077.py");
            var changed = Mo2Profile.FixCachePlugin(dir);
            var now = File.ReadAllText(f);
            T.True($"rs6 the plugin passes folders by (line ends {nl.Length})", changed && now.Contains("if file.is_file()") && now.Contains("if not (data_path / file).is_file()") && now.Replace("\r\n", "").Contains('\n') == (nl == "\n"), now);
            T.True($"rs6b a second time nothing changes ({nl.Length})", !Mo2Profile.FixCachePlugin(dir) && File.ReadAllText(f) == now);
        }
        var other = Path.Combine(root, "pyother");
        var o = Put("print(1)\n", other, "plugins", "basic_games", "games", "game_cyberpunk2077.py");
        T.True("rs6c another version of the plugin is left as it is", !Mo2Profile.FixCachePlugin(other) && File.ReadAllText(o) == "print(1)\n");
        Mo2Profile.EnsureCyberpunkCache(Path.Combine(root, "pynone"), cp);
        T.True("rs6d no build folder: nothing is made", !Directory.Exists(Path.Combine(root, "pynone")));
    }

    /// <summary>Support #1323: a mod switched off in Mod Organizer itself came back after a change made in the launcher.</summary>
    private static void InMo2(string root)
    {
        var (s, m, order) = Build(root, "rsm", "Core", "One", "Two");
        order.Core = new() { "Core" };
        var list = Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt");
        bool On(string f) => File.ReadAllLines(list).Contains("+" + f);
        void Flip(string f, bool on) => File.WriteAllText(list, File.ReadAllText(list).Replace((on ? "-" : "+") + f + "\r\n", (on ? "+" : "-") + f + "\r\n"));
        Mo2Profile.Write(s, m, order, full: true);
        T.True("rs7 installed: all on", On("Core") && On("One") && On("Two"), File.ReadAllText(list));
        Flip("One", false);
        Mo2Profile.Write(s, m, order);
        T.True("rs7b switched off in Mod Organizer: stays off after a change in the launcher", !On("One") && On("Two"));
        Mo2Profile.Write(s, m, order);
        T.True("rs7c ...and after the next one", !On("One"));
        Mo2Profile.Write(s, m, order, full: true);
        T.True("rs7d ...and after an update or a check of files", !On("One") && On("Two"));
        Flip("One", true);
        Mo2Profile.Write(s, m, order);
        T.True("rs7e switched on there again: on", On("One"));
        Flip("Core", false);
        Mo2Profile.Write(s, m, order);
        T.True("rs7f the mod the build needs, off by him: a plain change leaves it", !On("Core"));
        Mo2Profile.Write(s, m, order, full: true);
        T.True("rs7g ...an install or a check of files switches it on", On("Core"));
        var note = Path.Combine(Path.GetDirectoryName(list)!, Mo2Profile.StateName);
        T.True("rs7h the note lies next to the list", File.Exists(note));
        File.Delete(note);
        Flip("Two", false);
        Mo2Profile.Write(s, m, order);
        T.True("rs7i no note yet (0.2.2 and older): the launcher's own state, as it was", On("Two"));
        File.Delete(note);
        Flip("Two", false);
        Mo2Profile.Write(s, m, order, rebuilt: "One");
        T.True("rs7j no note, only our own folder made again: his switch stays", !On("Two") && On("One"));
    }

    private static (Settings S, Modlist M, ModOrder Order) Build(string root, string id, params string[] folders)
    {
        var m = new Modlist { Id = id, Game = "Cyberpunk 2077", Installer = "nexus", Version = "2.0", DefaultInstallDir = Path.Combine(root, id) };
        Directory.CreateDirectory(OnlineData.AddonsCache);
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, id + "-main.json"), JsonSerializer.Serialize(new AddonFile
        {
            Schema = 1, ModlistId = id, AddonId = id + "-main",
            Mods = folders.Select(f => new AddonMod { Id = f, ModFolder = f, DisplayName = new LocText(), Archive = new AddonArchive { LocalFileName = f + ".zip", Size = 1 } }).ToList(),
        }));
        var order = new ModOrder { ModlistId = id, Modlist = folders.ToList() };
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, id + "-order.json"), JsonSerializer.Serialize(order));
        foreach (var f in folders) Put("x", m.DefaultInstallDir, "mods", f, "file.txt");
        File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.exe"), "");
        var s = new Settings();
        s.SetInstallDir(m, m.DefaultInstallDir);
        return (s, m, order);
    }

    /// <summary>Support #1323: a build that stays at an older version is not asked for the new version's folders.</summary>
    private static void Older(string root)
    {
        var (s, m, order) = Build(root, "rso", "Old");
        T.True("rs8 not installed yet: every folder of ours", NexusInstallService.OwnOf(s, m, order) == null);
        s.MarkInstalled(m, m.DefaultInstallDir, "2.0", notify: false);
        T.True("rs8b the newest version: every folder", NexusInstallService.OwnOf(s, m, order) == null);
        s.MarkInstalled(m, m.DefaultInstallDir, "1.0", notify: false);
        var own = Path.Combine(m.DefaultInstallDir, ModlistRollback.ListsName);
        Directory.CreateDirectory(own);
        foreach (var k in new[] { "main", "order" }) File.Copy(Path.Combine(OnlineData.AddonsCache, $"rso-{k}.json"), Path.Combine(own, $"rso-{k}.json"), true);
        Put("x", m.DefaultInstallDir, "mods", "Laid before", "a.txt");
        var mine = NexusInstallService.OwnOf(s, m, order);
        T.True("rs8c an older one: its own mods and what is on the disk, not the new ones", mine != null && mine("Old") && mine("Laid before") && !mine("New of 2.0"));
    }

    private static void Copies(string root)
    {
        // the store
        var ms = Path.Combine(root, "ms"); Put("x", ms, "MicrosoftGame.config");
        var steam = Path.Combine(root, "steam"); Put("x", steam, "steam_api64.dll");
        var sf = new Modlist { Id = "s", Game = "Starfield", Mo2IniName = "StarfieldCustom.ini" };
        T.True("rs9 Starfield from the Microsoft Store is known", SystemCheck.StoreCopy(sf, ms) && !SystemCheck.StoreCopy(sf, steam));
        T.True("rs9b other games are not asked about it", !SystemCheck.StoreCopy(new Modlist { Id = "c", Game = "Cyberpunk 2077" }, ms));

        // mods installed in the game's own menu
        var was = GameLoaders.ModIoFolder;
        try
        {
            GameLoaders.ModIoFolder = Path.Combine(root, "modio");
            var rn = new Modlist { Id = "neon-nights-251" };
            T.Is("rs10 no folder of mod.io: none", GameLoaders.ModIoMods(rn), 0);
            Put("x", GameLoaders.ModIoFolder, "111", "a.archive");
            Directory.CreateDirectory(Path.Combine(GameLoaders.ModIoFolder, "222"));
            T.Is("rs10b one with files, an empty folder is not counted", GameLoaders.ModIoMods(rn), 1);
            T.Is("rs10c Neon Nights is not asked", GameLoaders.ModIoMods(new Modlist { Id = "neon-nights" }), 0);
        }
        finally { GameLoaders.ModIoFolder = was; }

        // both copies of Cyberpunk: each modlist has its own version of the game
        var cat = Catalog.Items;
        try
        {
            var neon = new Modlist { Id = "vn", Game = "Cyberpunk 2077", GameVersion = "2.5", Status = "released" };
            var runner = new Modlist { Id = "vr", VariantOf = "vn", Game = "Cyberpunk 2077", GameVersion = "2.51", Status = "released" };
            Catalog.SetForTests(new List<Modlist> { neon, runner });
            Variants.Seen(neon, "2.5");
            Variants.Seen(runner, "2.51");
            Variants.Seen(neon, "2.5");
            T.Is("rs11 each modlist keeps its own copy of the game", Variants.FoundVersion(neon) + "|" + Variants.FoundVersion(runner), "2.5|2.51");
            Variants.Seen(neon, ""); Variants.Seen(runner, "");
        }
        finally { Catalog.SetForTests(cat); }
    }

    private static void Picked(string root)
    {
        var f = Put("the right one", root, "pick", "ScriptHookV.zip");
        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)));
        GtaInstallService.Mod M(string hash) => new() { Id = "Script Hook V", UserArchive = new() { Expect = "ScriptHookV.zip", Sha256 = hash } };
        T.True("rs12 the archive of the list is taken", GtaInstallService.IsUserArchive(M(sha.ToLowerInvariant()), f));
        T.True("rs12b another version is told at once", !GtaInstallService.IsUserArchive(M(new string('0', 64)), f));
        T.True("rs12c no checksum in the list: any, as before", GtaInstallService.IsUserArchive(M(""), f));
        var s = new Settings();
        T.Is("rs13 GTA V, no build in the game: Funky's name", Views.GtaWindow.NameInGame(s), Loc.T("build.funky"));
        var game = Path.Combine(root, "gta");
        Put("gta5-current\t1", game, "_FunkyPlay", "active.txt");
        s.InstallDirs[GtaInstallService.GameKey] = game;
        File.WriteAllText(Path.Combine(game, "_FunkyPlay", "active.txt"), GtaInstallService.BuildCurrent + "\t1");
        T.Is("rs13b 'Current' in the game: its own name", Views.GtaWindow.NameInGame(s), Loc.T("build.current"));
    }

    private static void Texts()
    {
        foreach (var l in new[] { "ru", "en" })
        {
            Loc.Set(l);
            foreach (var k in new[] { "hang.nowindow.title", "hang.nowindow.text", "problem.why.notloaded", "problem.why.foreign", "gta.firstrun.again", "modio.text", "check.msstore", "check.msstore.hint",
                "update.begin.failed", "gta.pick.otherver", "gta.build.pressplay", "mods.draft.hint" })
                T.True($"rs14 text {l} {k}", Loc.T(k) != k && !Loc.T(k).Contains('—') && (l == "ru" || !Loc.T(k).Any(c => c is >= 'А' and <= 'я')), Loc.T(k));
        }
    }
}
