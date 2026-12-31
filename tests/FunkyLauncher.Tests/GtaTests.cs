// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// Combat Tweaks NG in place of 1.2 (never both in the game) and "-nobattleye" put back
// before PLAY. Everything happens in a made-up game folder inside the test data folder.
using System.IO.Compression;
using System.Text.Json;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

public static class GtaTests
{
    public static void Run(string data)
    {
        Directory.CreateDirectory(Core.OnlineData.AddonsCache); // the group run alone
        GtaInstallService.DownloadsForTests = Path.Combine(data, "gta", "player-downloads"); // the real one may hold a Script Hook V
        if (Environment.GetEnvironmentVariable("FL_GTA_LEAVES") == "1") { LeavesWithBuild(data); return; } // only this part (the group takes long)
        PackEntry();
        Install(data);
        BattlEye(data);
        Switch(data);
        Interrupted(data);
        GameUpdate(data);
        Checks(data);
        Clean(data);
        KeepOld(data);
        Saves(data);
        Custom();
        NveKeep(data);
        ModLogs(data);
        MergeOwn(data);
        OwnMods(data);
        OwnUpdate(data);
        FirstRunRetry(data);
        LeavesWithBuild(data);
    }

    // ---------------------------------------------------------------- 247: Script Hook V goes aside with its build

    /// <summary>
    /// Script Hook V in the game came with "Current" and its archive is gone from the downloads: Funky's build was put in
    /// without it and the launcher said "Done". The real lists (only our own mods are really laid down, the rest is downloaded).
    /// </summary>
    private static void LeavesWithBuild(string data)
    {
        var root = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons");
        var cached = new[] { "main", "high", "heavy", "custom" }.Select(k => "gta5v3-" + k + ".json").ToList();
        foreach (var n in cached) File.Copy(Path.Combine(root, n), Path.Combine(Core.OnlineData.AddonsCache, n), true);
        var dl = Path.Combine(data, "gta", "dl-leaves");
        Directory.CreateDirectory(dl);
        File.Copy(Path.Combine(root, "files", "gta5v2", "FunkyGtaMods-3.zip"), Path.Combine(dl, "FunkyGtaMods-3.zip"), true);
        const string shvId = "Script Hook V";
        var shvFiles = new[] { "ScriptHookV.dll", "xinput1_4.dll", "args.txt" };
        var s = new Core.Settings();
        string Setup(string name, bool journal = true)
        {
            var g = Game(data, "leaves-" + name);
            Directory.CreateDirectory(Path.Combine(g, "_FunkyPlay"));
            foreach (var f in shvFiles.Append("a.asi")) File.WriteAllText(Path.Combine(g, f), "cur");
            File.WriteAllLines(Path.Combine(g, "_FunkyPlay", "installed.txt"), (journal ? shvFiles : Array.Empty<string>()).Append("a.asi").Select(f => "+ " + f));
            GtaInstallService.SetActive(g, GtaInstallService.BuildCurrent, 0);
            return g;
        }
        GtaInstallService.Plan PlanTo(string g, string id)
        {
            var p = GtaInstallService.PlanFor(s, g, dl, id, 0)!;
            p.Install.RemoveAll(x => x.Archive.LocalFileName != "FunkyGtaMods-3.zip" && x.Id != shvId);
            p.Merges.Clear();
            return p;
        }
        static GtaInstallService.ManualStep? Shv(GtaInstallService.Plan p) => p.Manual.FirstOrDefault(m => m.Mod.Id == shvId);

        foreach (var to in new[] { GtaInstallService.BuildFunky, GtaInstallService.BuildCustom })
        {
            var g = Setup(to);
            var plan = PlanTo(g, to);
            T.True($"247 {to}: Script Hook V of the build in the game is asked for again", Shv(plan) is { Done: false, Leaves: true, Required: true } && plan.Blocking.Any());
            T.True($"247a {to}: for the build in the game itself it is done", Shv(PlanTo(g, GtaInstallService.BuildCurrent)) is { Done: true, Leaves: false });
            var r = Sw(g, to, () => PlanTo(g, to), dl);
            T.True($"247b {to}: not begun without it, nothing moved, no switch left open", !r.Done && r.Errors.Count == 1 && Txt(g, "ScriptHookV.dll") == "cur" && Txt(g, "a.asi") == "cur"
                && GtaInstallService.ActiveBuild(g) == GtaInstallService.BuildCurrent && GtaInstallService.PendingSwitch(g) == null && !GtaInstallService.IsShelved(g, GtaInstallService.BuildCurrent));
        }

        // the switch began while the archive was there and it went away in the middle: never "Done", going on works once it is back
        var m = Setup("middle");
        var calls = 0;
        GtaInstallService.Plan Mid(string g)
        {
            var p = PlanTo(g, GtaInstallService.BuildFunky);
            if (calls++ == 0) p.Manual.Clear();
            return p;
        }
        var mr = Sw(m, GtaInstallService.BuildFunky, () => Mid(m), dl);
        T.True("247c the archive gone in the middle: not \"Done\", the switch stays open", !mr.Done && mr.Install == null && GtaInstallService.PendingSwitch(m) is { Step: "install" } && GtaInstallService.IsShelved(m, GtaInstallService.BuildCurrent));
        foreach (var f in shvFiles) File.WriteAllText(Path.Combine(m, f), "by hand");
        var mr2 = Sw(m, GtaInstallService.BuildFunky, () => PlanTo(m, GtaInstallService.BuildFunky), dl);
        T.True("247d put in by hand, then on: done, Script Hook V in the game", mr2.Done && Txt(m, "ScriptHookV.dll") == "by hand" && File.Exists(Path.Combine(m, "scripts", "FunkyTaxi.dll")), string.Join("; ", mr2.Errors));

        // back to "Current" and to Funky's again: each brings its own, nothing is asked
        var back = Sw(m, GtaInstallService.BuildCurrent, () => null, dl);
        T.True("247e back to Current: its own Script Hook V", back.Done && Txt(m, "ScriptHookV.dll") == "cur", string.Join("; ", back.Errors));
        T.True("247f Funky's waits: his own by-hand file comes back, so nothing is asked", Shv(PlanTo(m, GtaInstallService.BuildFunky)) is { Done: true });
        var again = Sw(m, GtaInstallService.BuildFunky, () => null, dl);
        T.True("247f Funky's again with Script Hook V", again.Done && Txt(m, "ScriptHookV.dll") == "by hand", string.Join("; ", again.Errors));

        // the player's own (not from the launcher) stays in the game: not asked for
        var own = Setup("own", journal: false);
        T.True("247g the player's own Script Hook V stays: done", Shv(PlanTo(own, GtaInstallService.BuildFunky)) is { Done: true, Leaves: false });

        // "Restore clean game" first: asked for by the usual note, and in by hand it is enough
        var c = Setup("clean");
        GtaInstallService.CleanGame(c, () => GtaInstallService.ExeVersion(c));
        T.True("247h clean game: asked for", Shv(PlanTo(c, GtaInstallService.BuildFunky)) is { Done: false, Leaves: false } && !Sw(c, GtaInstallService.BuildFunky, () => PlanTo(c, GtaInstallService.BuildFunky), dl).Done);
        T.True("247i Current set aside whole is not asked for anything", Shv(PlanTo(c, GtaInstallService.BuildCurrent)) is { Done: true });

        // a build set aside half-installed with Script Hook V in it: it comes back with it
        var h = Setup("half");
        var hb = Path.Combine(h, "_FunkyPlay", "builds", "funky");
        Directory.CreateDirectory(Path.Combine(hb, "files"));
        foreach (var f in shvFiles) File.WriteAllText(Path.Combine(hb, "files", f), "half");
        File.WriteAllLines(Path.Combine(hb, "installed.txt"), shvFiles.Select(f => "+ " + f));
        File.WriteAllText(Path.Combine(hb, "incomplete"), "");
        T.True("247j half-installed build with its own Script Hook V: not asked for", Shv(PlanTo(h, GtaInstallService.BuildFunky)) is { Done: true, Leaves: false });
        var hr = Sw(h, GtaInstallService.BuildFunky, () => PlanTo(h, GtaInstallService.BuildFunky), dl);
        T.True("247j and goes on to the end with it", hr.Done && Txt(h, "ScriptHookV.dll") == "half", $"{hr.Done} {Txt(h, "ScriptHookV.dll")} {string.Join("; ", hr.Errors)} skipped {string.Join(",", hr.Install?.Skipped ?? new())} manual {hr.Install?.NeedManual.Count}");

        // "Verify files" / "Update" of the build in the game with the player's archives deleted: Script Hook V and Dispatch V stay,
        // a file of a mod no longer on the list still goes
        var v = Setup("verify");
        GtaInstallService.SetActive(v, GtaInstallService.BuildFunky, 0);
        var dispatch = PlanTo(v, GtaInstallService.BuildFunky).Manual.First(x => x.Mod.Id.StartsWith("Dispatch")).Mod;
        var mainPack = GtaInstallService.LoadPack("main")!;
        string To(string rel) { foreach (var (k, val) in mainPack.Tokens["std"]) rel = rel.Replace(k, val); return Path.GetRelativePath(v, Path.GetFullPath(Path.Combine(v, rel.Replace("{gameRoot}", v)))); }
        var laid = dispatch.MapAfterPick.Where(x => x.Count > 1 && !x[1].StartsWith("{merge}") && !x[1].StartsWith("{nested}")).Select(x => To(x[1]))
            .Concat(mainPack.Merge.Where(x => x.Copy?.StartsWith("Dispatch ") == true && x.When != "nve").Select(x => To(x.Copy!.Split("->")[1].Trim()))).Distinct().ToList();
        var folder = laid.Where(x => !Path.HasExtension(x)).ToList();
        laid = laid.Select(x => Path.HasExtension(x) ? x : Path.Combine(x, "inside.meta")).ToList();
        foreach (var f in laid) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(v, f))!); File.WriteAllText(Path.Combine(v, f), "dispatch"); }
        File.AppendAllLines(Path.Combine(v, "_FunkyPlay", "installed.txt"), laid.Select(f => "+ " + f));
        var vr = Sw(v, GtaInstallService.BuildFunky, () => PlanTo(v, GtaInstallService.BuildFunky), dl);
        T.True("247l verify without the archives: Script Hook V stays", vr.Done && shvFiles.All(f => File.Exists(Path.Combine(v, f))), string.Join("; ", vr.Errors));
        T.Is($"247l ...and every file of Dispatch V ({laid.Count}, folders {folder.Count})", string.Join(", ", laid.Where(f => !File.Exists(Path.Combine(v, f)))), "");
        T.True("247l ...both stay on our list, a mod no longer on the lists is taken away", laid.Concat(shvFiles).All(f => Journal(v).Contains("+ " + f, StringComparer.OrdinalIgnoreCase)) && Txt(v, "a.asi") == "<none>" && laid.Count > 5);

        // every step of the lists the player does himself, for each version: nothing that leaves counts as done
        foreach (var x in PlanTo(Setup("all"), GtaInstallService.BuildFunky).Manual)
            T.True("247k no hand-made step counts as done by a file that leaves: " + x.Mod.Id, !x.Done);
        foreach (var n in cached) File.Delete(Path.Combine(Core.OnlineData.AddonsCache, n));
    }

    // ---------------------------------------------------------------- 115: GTA V Funky with our own mods (0.2.1)

    /// <summary>The build of 0.2.0 in the game (made-up files of the authors' mods and the sound mod), then the real list and the real
    /// archive of our own mods laid over it: the old plugins leave, the sound files leave, the menus take the window's language
    /// and the player's settings stay on the next update.</summary>
    private static void OwnMods(string data)
    {
        var downloads = Path.Combine(data, "gta", "dl-own");
        Directory.CreateDirectory(downloads);
        var real = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "files", "gta5v2", "FunkyGtaMods-3.zip");
        T.True("115 the archive of our own mods lies next to the lists", File.Exists(real));
        if (!File.Exists(real)) return;
        File.Copy(real, Path.Combine(downloads, Path.GetFileName(real)), true);
        var main = GtaInstallService.ParsePack(MainPackText())!;
        var own = main.Mods.Where(m => m.Id.StartsWith("Funky", StringComparison.Ordinal)).ToList();
        T.True("115 the list's size and sum are the archive's", own[0].Archive.Size == new FileInfo(real).Length
            && own[0].Archive.Sha256 == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(real))).ToLowerInvariant());
        using (var z = ZipFile.OpenRead(real))
        {
            var names = z.Entries.Select(e => e.FullName).ToList();
            T.True("115a inside: our licence and the readme, no shop, nobody else's files", names.Contains("LICENSE.txt") && names.Contains("README.txt")
                && !names.Any(n => n.Contains("CarShop", StringComparison.OrdinalIgnoreCase))
                && names.Where(n => n.Contains('/')).All(n => n.StartsWith("scripts/Funky", StringComparison.Ordinal) || n.StartsWith("en/Funky", StringComparison.Ordinal)));
            T.Is("115a every file of the archive is laid down by one mod of the list", string.Join(", ", names.Where(n => n.Contains('/'))
                .Where(n => own.Count(x => x.Install.Map.Any(p => p[0] == n || p[0].Replace("{ru?scripts:en}", "scripts") == n || p[0].Replace("{ru?scripts:en}", "en") == n)) != 1)), "");
            T.Is("115a every settings file comes in both languages", string.Join(", ", own.Where(x => !names.Contains($"en/{x.Id}.ini") || !names.Contains($"scripts/{x.Id}.ini")).Select(x => x.Id)), "");
        }
        var oldZip = Path.Combine(downloads, "authors-old.zip");
        Zip(oldZip, ("SimpleTaxiMissions.asi", "taxi"), ("Rampage.asi", "rampage"), ("RampageFiles/Hotkeys.json", "{}"), ("scripts/Fumes.dll", "fumes"),
            ("scripts/Fumes.ini", "[General]\nLanguage = Russian\n"), ("audio/RESIDENT.rpf", "sound"));
        var oldJson = $$"""
        { "mods": [ { "id": "Authors", "modFolder": "Authors", "archive": { "localFileName": "authors-old.zip", "size": {{new FileInfo(oldZip).Length}} },
          "install": { "type": "files", "map": [ ["SimpleTaxiMissions.asi", "{gameRoot}/SimpleTaxiMissions.asi"], ["Rampage.asi", "{gameRoot}/Rampage.asi"],
            ["RampageFiles/Hotkeys.json", "{gameRoot}/RampageFiles/Hotkeys.json"], ["scripts/Fumes.dll", "{gameRoot}/scripts/Fumes.dll"],
            ["scripts/Fumes.ini", "{gameRoot}/scripts/Fumes.ini"], ["audio/RESIDENT.rpf", "{gameRoot}/mods/x64/audio/RESIDENT.rpf"] ] } } ] }
        """;
        var g = Game(data, "own-update");
        var oldPlan = new GtaInstallService.Plan { Main = new GtaInstallService.Pack() };
        oldPlan.Install.Add(GtaInstallService.ParsePack(oldJson)!.Mods[0]);
        var r0 = GtaInstallService.InstallAsync(g, downloads, oldPlan, None, CancellationToken.None).GetAwaiter().GetResult();
        T.True("115b the build of 0.2.0 in the game (made-up)", r0.Errors.Count == 0 && File.Exists(Path.Combine(g, "Rampage.asi")) && File.Exists(Path.Combine(g, "mods", "x64", "audio", "RESIDENT.rpf")));
        File.WriteAllText(Path.Combine(g, "players-own.asi"), "his");

        GtaInstallService.Plan NewPlan() { var p = new GtaInstallService.Plan { Main = main }; p.Install.AddRange(own); return p; }
        Core.Loc.Set("en");
        try
        {
            var r = GtaInstallService.InstallAsync(g, downloads, NewPlan(), None, CancellationToken.None).GetAwaiter().GetResult();
            T.Is("115c the update installs without errors", string.Join("; ", r.Errors), "");
            T.Is("115c all 28 mods are in scripts with their settings", own.Count(x => File.Exists(Path.Combine(g, "scripts", x.Id + ".dll")) && File.Exists(Path.Combine(g, "scripts", x.Id + ".ini"))), 28);
            T.True("115c the pictures of the lock ring and the speedometer too", Directory.GetFiles(Path.Combine(g, "scripts", "FunkyCarjack")).Length > 0 && Directory.GetFiles(Path.Combine(g, "scripts", "FunkySpeedo")).Length > 0);
            T.True("115d the authors' plugins left the game", !File.Exists(Path.Combine(g, "SimpleTaxiMissions.asi")) && !File.Exists(Path.Combine(g, "Rampage.asi")) && !File.Exists(Path.Combine(g, "scripts", "Fumes.dll")));
            T.True("115d their other files and the sound mod's left too", !File.Exists(Path.Combine(g, "RampageFiles", "Hotkeys.json")) && !File.Exists(Path.Combine(g, "scripts", "Fumes.ini"))
                && !File.Exists(Path.Combine(g, "mods", "x64", "audio", "RESIDENT.rpf")));
            T.True("115d the player's own file and the game stay", File.Exists(Path.Combine(g, "players-own.asi")) && File.Exists(Path.Combine(g, GtaInstallService.GameExe)));
            T.True("115d the licence and the readme of the archive do not go into the game", !File.Exists(Path.Combine(g, "LICENSE.txt")) && !File.Exists(Path.Combine(g, "README.txt")));
            T.True("115d journal: only what is in the game now", Journal(g).Where(l => l.StartsWith("+ ")).All(l => File.Exists(Path.Combine(g, l[2..].Split('\t')[0]))) && Journal(g).Contains("+ scripts\\FunkyTaxi.dll"));
            string Lang(string id) => GtaInstallService.GetIni(File.ReadAllLines(Path.Combine(g, "scripts", id + ".ini")).ToList(), "Main", "Language") ?? "";
            var menus = own.Where(x => x.IniSet.Values.Any(v => v.ContainsKey("Main"))).Select(x => x.Id).ToList();
            T.Is("115e installed from the English window: every menu is English", string.Join(", ", menus.Where(id => Lang(id) != "en")), "");
            bool Cyr(string f) => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), "[А-Яа-яЁё]");
            T.Is("115e installed from the English window: no Russian letter in any file of our own mods",
                string.Join(", ", Directory.GetFiles(Path.Combine(g, "scripts"), "Funky*.ini").Where(Cyr).Select(Path.GetFileName)), "");
            T.True("115e ...and no folder of the archive's own in the game", !Directory.Exists(Path.Combine(g, "en")) && !Directory.Exists(Path.Combine(g, "scripts", "en")));
            T.True("115e the rest of a settings file is as it came", File.ReadAllText(Path.Combine(g, "scripts", "FunkyTaxi.ini")).Contains("ShiftKey = O"));

            // the player changes a key and a language; the next update (or a repair) keeps both
            var taxi = Path.Combine(g, "scripts", "FunkyTaxi.ini");
            File.WriteAllText(taxi, File.ReadAllText(taxi).Replace("ShiftKey = O", "ShiftKey = P"));
            var brake = Path.Combine(g, "scripts", "FunkyBrakeHold.ini");
            File.AppendAllText(brake, "\r\n; mine\r\n");
            Core.Loc.Set("ru");
            var r2 = GtaInstallService.InstallAsync(g, downloads, NewPlan(), None, CancellationToken.None).GetAwaiter().GetResult();
            T.True("115f a second install keeps the player's settings (a mod with a menu and one without)", r2.Errors.Count == 0
                && File.ReadAllText(taxi).Contains("ShiftKey = P") && File.ReadAllText(brake).Contains("; mine"));
            T.Is("115f ...and his language, until he starts the game from the Russian window", Lang("FunkyTaxi"), "en");

            // a clean game from the Russian window
            var c = Game(data, "own-clean");
            var rc = GtaInstallService.InstallAsync(c, downloads, NewPlan(), None, CancellationToken.None).GetAwaiter().GetResult();
            T.True("115g a clean game from the Russian window: no errors, Russian menus", rc.Errors.Count == 0
                && GtaInstallService.GetIni(File.ReadAllLines(Path.Combine(c, "scripts", "FunkyTrainer.ini")).ToList(), "Main", "Language") == "ru");
            T.True("115g our Russian comments in the settings survive the rewrite", File.ReadAllText(Path.Combine(c, "scripts", "FunkyTaxi.ini")).Contains("Подработка таксистом"));
            var (removed, _, errs) = GtaInstallService.Restore(c);
            T.True("115h \"Restore the clean game\" takes all of them away", errs.Count == 0 && removed > 0 && !Directory.Exists(Path.Combine(c, "scripts")) && File.Exists(Path.Combine(c, GtaInstallService.GameExe)), $"removed {removed}, scripts there: {Directory.Exists(Path.Combine(c, "scripts"))}; " + string.Join("; ", errs));
        }
        finally { Core.Loc.Set("ru"); }
    }

    // ---------------------------------------------------------------- 248: our GTA build, 0.2.0 -> 0.2.1: three plugins, the player's files stay

    /// <summary>The archive of an earlier version really laid down, a player's garage, homes and settings in scripts, then "Update" with
    /// the list of now (0.2.2): only the fixed plugins change, every file of the player stays byte for byte; the HUD key moves from
    /// F12 to F10 only while it is still F12.</summary>
    private static void OwnUpdate(string data)
    {
        const string fixed022 = "FunkyBusiness.dll, FunkyCop.dll, FunkyDispatch.dll, FunkyHomes.dll, FunkyHud.dll, FunkyTaxi.dll, FunkyTurf.dll, FunkyWounds.dll";
        OwnUpdateFrom(data, "0.2.0", "FunkyGtaMods-1.zip", null, "FunkyBusiness.dll, FunkyCop.dll, FunkyDispatch.dll, FunkyGarage.dll, FunkyHomes.dll, FunkyHud.dll, FunkyHud.ini, FunkyMyRide.dll, FunkyTaxi.dll, FunkyTurf.dll, FunkyWounds.dll");
        OwnUpdateFrom(data, "0.2.1", "FunkyGtaMods-2.zip", null, fixed022.Replace("FunkyHud.dll", "FunkyHud.dll, FunkyHud.ini"));
        OwnUpdateFrom(data, "0.2.1", "FunkyGtaMods-2.zip", "H", fixed022);
    }

    private static void OwnUpdateFrom(string data, string version, string archive, string? hudKey, string changed)
    {
        var files = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "files", "gta5v2");
        var dl = Path.Combine(data, "gta", "dl-own2");
        Directory.CreateDirectory(dl);
        foreach (var n in new[] { "FunkyGtaMods-1.zip", "FunkyGtaMods-2.zip", "FunkyGtaMods-3.zip" }) File.Copy(Path.Combine(files, n), Path.Combine(dl, n), true);
        static string Sha(string f) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))).ToLowerInvariant();
        GtaInstallService.Plan Plan(bool old)
        {
            var main = GtaInstallService.ParsePack(MainPackText())!;
            var p = new GtaInstallService.Plan { Main = main };
            p.Install.AddRange(main.Mods.Where(m => m.Id.StartsWith("Funky", StringComparison.Ordinal)));
            if (!old) return p;
            var one = Path.Combine(dl, archive);
            foreach (var m in p.Install) { m.IniIf.Clear(); m.Archive.LocalFileName = archive; m.Archive.Size = new FileInfo(one).Length; m.Archive.Sha256 = Sha(one); }
            return p;
        }
        var g = Game(data, "own-022-" + version + hudKey);
        var r0 = GtaInstallService.InstallAsync(g, dl, Plan(true), None, CancellationToken.None).GetAwaiter().GetResult();
        GtaInstallService.SetActive(g, GtaInstallService.BuildFunky, 0);
        T.True($"248 our GTA build {version} in the game", r0.Errors.Count == 0 && File.Exists(Path.Combine(g, "scripts", "FunkyHomes.dll")), string.Join("; ", r0.Errors));
        var sc = Path.Combine(g, "scripts");
        foreach (var n in new[] { "FunkyHomes.data.ini", "FunkyGarage.data.ini", "FunkyMyRide.data.ini", "FunkyMyRide.cars.ini" })
            File.WriteAllText(Path.Combine(sc, n), "[Player]\r\nOwned = 1, 2 ; моё\r\n");
        foreach (var n in new[] { "FunkyHomes.ini", "FunkyMyRide.ini" }) File.AppendAllText(Path.Combine(sc, n), "\r\n; mine\r\n");
        string HudKey() => File.ReadAllLines(Path.Combine(sc, "FunkyHud.ini")).First(l => l.StartsWith("ToggleKey")).Split('=')[1].Trim();
        T.Is("248 the HUD key before", HudKey(), "F12");
        if (hudKey != null) File.WriteAllText(Path.Combine(sc, "FunkyHud.ini"), File.ReadAllText(Path.Combine(sc, "FunkyHud.ini")).Replace("ToggleKey = F12", "ToggleKey = " + hudKey));
        Dictionary<string, string> Snap() => Directory.GetFiles(g, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(g, f))
            .Where(f => !f.StartsWith("_FunkyPlay", StringComparison.OrdinalIgnoreCase)).ToDictionary(f => f, f => Sha(Path.Combine(g, f)));
        var s = new Core.Settings();
        s.InstalledVersions[GtaInstallService.VersionKey(GtaInstallService.BuildFunky)] = version;
        var cache = Path.Combine(Core.OnlineData.AddonsCache, "gta5v3-main.json");
        var had = File.Exists(cache);
        if (!had) File.WriteAllText(cache, MainPackText());
        var m5 = new Core.Modlist { Id = "gta5", Installer = "gta", OwnModsFrom = "0.2.0" };
        T.True($"248a \"Update\" is offered to {version}, without the question about another set of mods", GtaInstallService.HasUpdate(s, GtaInstallService.BuildFunky)
            && !GtaInstallService.CrossesOwnMods(s, m5, g, GtaInstallService.BuildFunky) && !GtaInstallService.KeepOldAsCurrent(s, m5, g));
        s.InstalledVersions[GtaInstallService.VersionKey(GtaInstallService.BuildFunky)] = "0.2.2";
        T.True("248a ...and not to 0.2.2", !GtaInstallService.HasUpdate(s, GtaInstallService.BuildFunky));
        if (!had) File.Delete(cache);
        var before = Snap();
        var r = Sw(g, GtaInstallService.BuildFunky, () => Plan(false), dl);
        var after = Snap();
        T.True("248b the update goes in", r.Done, string.Join("; ", r.Errors));
        T.Is("248c exactly the fixed plugins change; garage, homes, cars and settings stay byte for byte",
            string.Join(", ", before.Keys.Union(after.Keys).Where(k => before.GetValueOrDefault(k) != after.GetValueOrDefault(k)).Select(k => Path.GetFileName(k)!).OrderBy(x => x, StringComparer.Ordinal)),
            changed);
        T.Is("248d the HUD key: F12 moves to F10, the player's own key stays", HudKey(), hudKey ?? "F10");
    }

    // ---------------------------------------------------------------- 113: a merge reads its own mod's archive

    private static void MergeOwn(string data)
    {
        var downloads = Path.Combine(data, "gta", "dl-merge");
        Directory.CreateDirectory(downloads);
        var shv = Path.Combine(downloads, "SHV-test.zip");
        Zip(shv, ("bin/ScriptHookV.dll", "shv"), ("bin/args.txt", "-nobattleye"));
        var disp = Path.Combine(downloads, "Dispatch Test.zip");
        Zip(disp, ("0.Main/dispatch.meta", "d"), ("3.gameconfigs/High/gameconfig.xml", "<gc/>"));
        string Sha(string f) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))).ToLowerInvariant();
        GtaInstallService.Mod Mod(string json) => GtaInstallService.ParsePack("{ \"mods\": [ " + json + " ] }")!.Mods[0];
        var shvMod = Mod($$"""{ "id": "Script Hook V", "modFolder": "Script Hook V", "required": true, "install": { "type": "manual", "check": ["ScriptHookV.dll"] }, "userArchive": { "expect": "SHV-test.zip", "sha256": "{{Sha(shv)}}" }, "mapAfterPick": [ ["bin/ScriptHookV.dll", "{gameRoot}/ScriptHookV.dll"], ["bin/args.txt", "{gameRoot}/args.txt"] ] }""");
        var dispMod = Mod($$"""{ "id": "Dispatch Test", "modFolder": "Dispatch Test", "install": { "type": "manual", "check": ["{downloads}/*Dispatch Test*.zip"] }, "userArchive": { "expect": "Dispatch Test.zip", "sha256": "{{Sha(disp)}}" }, "mapAfterPick": [ ["0.Main/dispatch.meta", "{gameRoot}/dispatch.meta"] ] }""");
        var gc = new GtaInstallService.Merge { Id = "gameconfig-std", When = "std", Copy = "Dispatch 3.gameconfigs/High/gameconfig.xml -> {gameRoot}/gameconfig.xml" };
        GtaInstallService.Result Run(string name, params GtaInstallService.Mod[] mods)
        {
            var plan = new GtaInstallService.Plan { Main = new GtaInstallService.Pack() };
            plan.Install.AddRange(mods);
            if (GtaInstallService.MergeSource(gc, plan.Install) != null) plan.Merges.Add(gc);
            return GtaInstallService.InstallAsync(Game(data, name), downloads, plan, None, CancellationToken.None).GetAwaiter().GetResult();
        }
        T.True("113a the merge belongs to Dispatch, not to Script Hook V", GtaInstallService.MergeSource(gc, new[] { shvMod }) == null
            && GtaInstallService.MergeSource(gc, new[] { shvMod, dispMod }) == dispMod);
        var r1 = Run("merge-shv-only", shvMod);
        T.Is("113b required mods only (Script Hook V): no error", string.Join("; ", r1.Errors), "");
        var r2 = Run("merge-shv-last", dispMod, shvMod);
        T.Is("113c Dispatch then Script Hook V: no error", string.Join("; ", r2.Errors), "");
        T.Is("113c gameconfig from Dispatch's archive", Txt(Path.Combine(data, "gta", "merge-shv-last"), "gameconfig.xml"), "<gc/>");
        var r3 = Run("merge-disp-last", shvMod, dispMod);
        T.True("113d Script Hook V then Dispatch: gameconfig laid", r3.Errors.Count == 0 && Txt(Path.Combine(data, "gta", "merge-disp-last"), "gameconfig.xml") == "<gc/>");
        var broken = Path.Combine(downloads, "Dispatch Broken.zip");
        Zip(broken, ("0.Main/dispatch.meta", "d"));
        var brokenMod = Mod($$"""{ "id": "Dispatch Broken", "modFolder": "Dispatch Broken", "install": { "type": "manual", "check": [] }, "userArchive": { "expect": "Dispatch Broken.zip", "sha256": "{{Sha(broken)}}" }, "mapAfterPick": [ ["0.Main/dispatch.meta", "{gameRoot}/dispatch.meta"] ] }""");
        var r4 = Run("merge-broken", shvMod, brokenMod);
        T.True("113e a Dispatch archive without the file: the player's text, no raw 'merge … missing'", r4.Errors.Count == 1
            && r4.Errors[0].Contains("gameconfig.xml") && !r4.Errors[0].StartsWith("merge ") && !r4.Errors[0].Contains("missing"));
        // a file of the map not in the archive, an inner archive not in it: the player's words, not "missing …" / "nested …"
        var thin = Path.Combine(downloads, "thin.zip");
        Zip(thin, ("a.asi", "a"));
        var thinPlan = new GtaInstallService.Plan { Main = new GtaInstallService.Pack() };
        thinPlan.Install.Add(GtaInstallService.ParsePack($$"""{ "mods": [ { "id": "Thin", "modFolder": "Thin", "archive": { "localFileName": "thin.zip", "size": {{new FileInfo(thin).Length}} }, "install": { "type": "files", "map": [ ["a.asi", "{gameRoot}/a.asi"], ["b/b.asi", "{gameRoot}/b.asi"], ["in/x.oiv", "{nested}/x.oiv"] ] }, "nested": { "x.oiv": [] } } ] }""")!.Mods[0]);
        var r5 = GtaInstallService.InstallAsync(Game(data, "merge-thin"), downloads, thinPlan, None, CancellationToken.None).GetAwaiter().GetResult();
        T.True("113f missing files in the player's words", r5.Errors.Count == 2 && r5.Errors.All(e => !e.Contains("missing") && !e.Contains("nested")) && r5.Errors[0].Contains("b.asi") && r5.Errors[1].Contains("x.oiv"));
    }

    /// <summary>the launcher's second start after the first one crashed, with a stand-in program
    /// called like the game in an empty test folder. The real game and its crash note are not touched.</summary>
    private static void FirstRunRetry(string data)
    {
        var game = Path.Combine(data, "gta-first"); Directory.CreateDirectory(game);
        var exe = Path.Combine(game, GtaInstallService.GameExe);
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe, true);
        var note = Path.Combine(game, "crashcontext.log"); var cache = Path.Combine(game, GtaFirstRun.Cache);
        GtaFirstRun.CrashContextForTests = note;
        var (rockstarWait, comeUp) = (GtaFirstRun.RockstarWait, GtaFirstRun.ComeUp);
        var told = new System.Collections.Concurrent.ConcurrentQueue<string>();
        GtaFirstRun.ToldForTests = told.Enqueue;
        GtaFirstRun.RockstarForTests = () => false;
        GtaFirstRun.ComeUp = TimeSpan.FromSeconds(4); // several looks: a program started this very moment does not tell its path yet
        try
        {
            int Play(string? state, bool makeCache)
            {
                told.Clear();
                foreach (var f in new[] { note, cache }) if (File.Exists(f)) File.Delete(f);
                var starts = 0;
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-n 5 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
                GtaFirstRun.Watch(game, () => Interlocked.Increment(ref starts));
                Thread.Sleep(1500);
                if (state != null) File.WriteAllText(note, "Version : 1\nGame State : " + state + "\n");
                if (makeCache) File.WriteAllText(cache, "x");
                p.WaitForExit(30000);
                Thread.Sleep(2500); // the watcher sees the end and decides
                return starts;
            }
            T.Is("234 GTA: the first start crashed while loading and the loader's files are ready: the launcher starts the game once more", Play("System Init", true), 1);
            T.Is("234a ...the player simply closed the game: not started again", Play(null, true), 0);
            T.Is("234b ...a crash later, in the game: not started again", Play("In Game", true), 0);
            T.Is("234c ...a crash while loading with nothing prepared: not started again (it would crash in a circle)", Play("System Init", false), 0);
            T.Is("234d ...and no word to the player about a second start", told.Count, 0);

            // Rockstar's launcher was still closing and threw the second start away
            (int Starts, bool TooEarly, string Told) Retry(double closesAfter, bool comesUp, bool playerFirst = false)
            {
                foreach (var f in new[] { note, cache }) if (File.Exists(f)) File.Delete(f);
                told.Clear();
                var (starts, early) = (0, false);
                System.Diagnostics.Process? second = null; System.Diagnostics.Stopwatch? closing = null;
                GtaFirstRun.RockstarForTests = () => { closing ??= System.Diagnostics.Stopwatch.StartNew(); return closing.Elapsed.TotalSeconds < closesAfter; };
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-n 3 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
                GtaFirstRun.Watch(game, () =>
                {
                    early |= closing!.Elapsed.TotalSeconds < Math.Min(closesAfter, GtaFirstRun.RockstarWait.TotalSeconds);
                    if (comesUp) second = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-n 4 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false });
                    Interlocked.Increment(ref starts);
                });
                Thread.Sleep(1200);
                File.WriteAllText(note, "Version : 1\nGame State : System Init\n"); File.WriteAllText(cache, "x");
                p.WaitForExit(30000);
                if (playerFirst) { Thread.Sleep(500); GtaFirstRun.NewPlay(); }
                Thread.Sleep(8000);
                second?.WaitForExit(30000); second?.Dispose();
                return (starts, early, string.Join(",", told));
            }
            GtaFirstRun.RockstarWait = TimeSpan.FromSeconds(10);
            T.Is("234e Rockstar's launcher still closing: the second start waits for it, the game is there, no window", Retry(2, true), (1, false, "gta.firstrun.text"));
            T.Is("234f the second start brought no game: the player is told to press Play", Retry(0, false), (1, false, "gta.firstrun.text,gta.firstrun.failed"));
            T.Is("234g the player pressed Play while waiting: not started a second time, no window", Retry(2, true, playerFirst: true), (0, false, "gta.firstrun.text"));
            GtaFirstRun.RockstarWait = TimeSpan.FromSeconds(1);
            T.Is("234h Rockstar's launcher the player keeps open: started anyway after the wait", Retry(60, true), (1, false, "gta.firstrun.text"));
        }
        finally
        {
            (GtaFirstRun.RockstarWait, GtaFirstRun.ComeUp) = (rockstarWait, comeUp);
            GtaFirstRun.ToldForTests = null; GtaFirstRun.RockstarForTests = null; GtaFirstRun.CrashContextForTests = null; Held.DeleteDir(game, true);
        }
    }

    private static string MainPackText() => File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "gta5v3-main.json"));

    private static void PackEntry()
    {
        // 0.2.1: our own mods come as one archive of ours, each as its own entry
        var main = GtaInstallService.ParsePack(MainPackText())!;
        var own = main.Mods.Where(m => m.Id.StartsWith("Funky", StringComparison.Ordinal)).ToList();
        T.Is("109 our own mods in the main pack", own.Count, 28);
        T.True("109a one archive for all of them, with its size and sum", own.Select(x => x.Archive.LocalFileName + "|" + x.Archive.Size + "|" + x.Archive.Sha256 + "|" + x.Download?.Url).Distinct().Count() == 1
            && own[0].Archive.Size > 0 && own[0].Archive.Sha256.Length == 64 && own[0].Download!.Url.StartsWith("https://raw.githubusercontent.com/FunkyPlay/FunkyLauncher/", StringComparison.Ordinal));
        T.Is("109a each lays down its own dll and ini into scripts, nothing of another mod", string.Join(", ", own.Where(x =>
            !x.Install.Map.Any(p => p[1] == $"{{gameRoot}}/scripts/{x.Id}.dll") || !x.Install.Map.Any(p => p[1] == $"{{gameRoot}}/scripts/{x.Id}.ini")
            || x.Install.Map.Any(p => !p[1].StartsWith($"{{gameRoot}}/scripts/{x.Id}.", StringComparison.Ordinal) && !p[1].StartsWith($"{{gameRoot}}/scripts/{x.Id}/", StringComparison.Ordinal))).Select(x => x.Id)), "");
        T.Is("109a the player's settings file is never laid over again", string.Join(", ", own.Where(x => !x.IniOnce).Select(x => x.Id)), "");
        T.Is("109a the menu language follows the launcher (20 mods have a menu)", own.Count(x => x.IniSet.TryGetValue($"scripts/{x.Id}.ini", out var i) && i.TryGetValue("Main", out var mn) && mn["Language"] == "{ru?ru:en}"), 20);
        T.Is("109a every settings file is named, so an update keeps the player's", string.Join(", ", own.Where(x => !x.IniSet.ContainsKey($"scripts/{x.Id}.ini")).Select(x => x.Id)), "");
        T.True("109a not in the archive: the car shop still in the works", !own.Any(x => x.Id == "FunkyCarShop"));
        T.Is("109a in the game without NVE no mod lays down a file another one retires", string.Join(", ", own.SelectMany(x => x.Retire).Where(r => main.Mods.Any(m => m.When != "nve" && m.Install.Map.Any(p => p.Count > 1 && p[1] == r)))), "");
        T.True("109a our own mods are for the game without NVE only; with NVE the build stays as in 0.2.0", own.All(x => x.When == "std")
            && new[] { "Rampage Trainer", "Fumes", "Bare Minimum", "Sound Pack for GTA V Enhanced", "Realistic Guns Sounds", "LSPatrol" }.All(n => main.Mods.Single(m => m.Id == n).When == "nve"));
        var old = GtaInstallService.ParsePack(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "gta5v2-main.json")))!;
        T.True("109a launcher 0.2.0 reads its own list, and that one has none of this", old.ListVersion == "0.1.0" && !old.Mods.Any(m => m.Id.StartsWith("Funky", StringComparison.Ordinal)) && GtaInstallService.PackFile("main") == "gta5v3-main.json");
        T.Is("109a with NVE the list is the one of 0.2.0, mod for mod", string.Join(",", main.Mods.Where(m => m.When != "std").Select(m => m.Id)), string.Join(",", old.Mods.Where(m => m.When != "std").Select(m => m.Id)));
        T.True("109a no two entries write the same file", main.Mods.Where(m => m.When == null).SelectMany(m => m.Install.Map.Where(p => p.Count > 1).Select(p => p[1])).GroupBy(f => f, StringComparer.OrdinalIgnoreCase).All(g => g.Count() == 1));
    }

    /// <summary>A made-up entry with every kind of setting.</summary>
    private const string NgEntry = """
        { "mods": [ {"id": "Combat Tweaks Evolved", "displayName": "Combat Tweaks Evolved NG", "nexus": {},
          "archive": {"localFileName": "", "size": 0, "sha256": ""},
          "install": {"type": "files", "map": [["CombatTweaksNG/CombatTweaksNG.asi", "{gameRoot}/CombatTweaksNG.asi"], ["CombatTweaksNG/CombatTweaksNG.ini", "{gameRoot}/CombatTweaksNG.ini"]]},
          "iniSet": {"CombatTweaksNG.ini": {"Menu": {"Key": "0xDE"}}}, "iniIf": {"CombatTweaksNG.ini": {"Menu": {"Key": "F7>0xDE"}}}, "iniOnce": true,
          "order": 8, "modFolder": "Combat Tweaks Evolved", "retire": ["{gameRoot}/combat_tweaks.asi", "{gameRoot}/combat_tweaks.ini"]} ] }
        """;

    /// <summary>A made-up archive: the given entries with their text.</summary>
    private static void Zip(string file, params (string Name, string Text)[] entries)
    {
        if (File.Exists(file)) File.Delete(file);
        using var z = ZipFile.Open(file, ZipArchiveMode.Create);
        foreach (var (n, t) in entries)
        {
            using var w = new StreamWriter(z.CreateEntry(n).Open());
            w.Write(t);
        }
    }

    /// <summary>The pack's NG entry, pointed at a made-up archive (no hash: the archive is ours).</summary>
    private static GtaInstallService.Plan NgPlan(string downloads, string archive)
    {
        var ng = GtaInstallService.ParsePack(NgEntry)!.Mods[0];
        ng.Archive.LocalFileName = Path.GetFileName(archive);
        ng.Archive.Size = new FileInfo(archive).Length;
        ng.Archive.Sha256 = "";
        ng.Nexus.ModId = 0;
        var plan = new GtaInstallService.Plan { Main = new GtaInstallService.Pack() };
        plan.Install.Add(ng);
        return plan;
    }

    private static GtaInstallService.Plan OldPlan(string downloads, string archive)
    {
        var json = $$"""
        { "mods": [ { "id": "Combat Tweaks Evolved", "modFolder": "Combat Tweaks Evolved",
          "archive": { "localFileName": "{{Path.GetFileName(archive)}}", "size": {{new FileInfo(archive).Length}} },
          "install": { "type": "files", "map": [ ["Release/combat_tweaks.asi", "{gameRoot}/combat_tweaks.asi"], ["Release/combat_tweaks.ini", "{gameRoot}/combat_tweaks.ini"] ] } } ] }
        """;
        var plan = new GtaInstallService.Plan { Main = new GtaInstallService.Pack() };
        plan.Install.Add(GtaInstallService.ParsePack(json)!.Mods[0]);
        return plan;
    }

    private static string Game(string data, string name)
    {
        var g = Path.Combine(data, "gta", name);
        if (Directory.Exists(g)) FunkyLauncher.Tests.Held.DeleteDir(g, true);
        Directory.CreateDirectory(g);
        File.WriteAllText(Path.Combine(g, GtaInstallService.GameExe), "exe");
        return g;
    }

    private static string[] Journal(string game) => File.ReadAllLines(Path.Combine(game, "_FunkyPlay", "installed.txt"));

    private static void Install(string data)
    {
        var downloads = Path.Combine(data, "gta", "downloads");
        Directory.CreateDirectory(downloads);
        var oldZip = Path.Combine(downloads, "ct-old.zip");
        Zip(oldZip, ("Release/combat_tweaks.asi", "old asi"), ("Release/combat_tweaks.ini", "[Menu]\nKey = F7\n"));
        var ngZip = Path.Combine(downloads, "ct-ng.zip");
        Zip(ngZip, ("CombatTweaksNG/CombatTweaksNG.asi", "ng asi"), ("CombatTweaksNG/CombatTweaksNG.ini", "[Menu]\nKey = F7\nOther = 1\n"));
        var none = new Progress<string>(_ => { });

        // a player of 0.1.30: 1.2 laid down by the launcher, then the update brings NG
        var g = Game(data, "ours");
        var r0 = GtaInstallService.InstallAsync(g, downloads, OldPlan(downloads, oldZip), none, CancellationToken.None).GetAwaiter().GetResult();
        T.True("109b 1.2 laid down first (made-up)", r0.Errors.Count == 0 && File.Exists(Path.Combine(g, "combat_tweaks.asi")));
        var r = GtaInstallService.InstallAsync(g, downloads, NgPlan(downloads, ngZip), none, CancellationToken.None).GetAwaiter().GetResult();
        T.Is("109b NG installed without errors", string.Join("; ", r.Errors), "");
        T.True("109b old asi and ini gone from the game", !File.Exists(Path.Combine(g, "combat_tweaks.asi")) && !File.Exists(Path.Combine(g, "combat_tweaks.ini")));
        T.True("109b NG in the game", File.Exists(Path.Combine(g, "CombatTweaksNG.asi")) && File.Exists(Path.Combine(g, "CombatTweaksNG.ini")));
        T.True("109b old files kept in _FunkyPlay\\retired, not deleted",
            File.Exists(Path.Combine(g, "_FunkyPlay", "retired", "combat_tweaks.asi")) && File.Exists(Path.Combine(g, "_FunkyPlay", "retired", "combat_tweaks.ini")));
        T.True("109b journal: no 1.2 lines, NG lines", !Journal(g).Any(l => l.Contains("combat_tweaks", StringComparison.OrdinalIgnoreCase))
            && Journal(g).Contains("+ CombatTweaksNG.asi"));
        var ini = File.ReadAllLines(Path.Combine(g, "CombatTweaksNG.ini"));
        T.True("109b menu key F7 -> 0xDE, the rest as the author wrote it", ini.Any(l => l.Replace(" ", "") == "Key=0xDE") && ini.Any(l => l.Replace(" ", "") == "Other=1"));

        // the player set his own key in NG's menu: the next install keeps it (iniOnce, iniIf only from F7)
        var path = Path.Combine(g, "CombatTweaksNG.ini");
        File.WriteAllText(path, "[Menu]\nKey = 0x75\nOther = 1\n");
        GtaInstallService.InstallAsync(g, downloads, NgPlan(downloads, ngZip), none, CancellationToken.None).GetAwaiter().GetResult();
        T.True("109c the player's own key stays", File.ReadAllLines(path).Any(l => l.Replace(" ", "") == "Key=0x75"));

        // 1.2 put in by the player himself (not on our journal): NG does not go in, his files stay
        var f = Game(data, "foreign");
        File.WriteAllText(Path.Combine(f, "combat_tweaks.asi"), "his asi");
        var rf = GtaInstallService.InstallAsync(f, downloads, NgPlan(downloads, ngZip), none, CancellationToken.None).GetAwaiter().GetResult();
        T.True("109d foreign 1.2: an error names the file", rf.Errors.Any(e => e.Contains("combat_tweaks.asi")), string.Join("; ", rf.Errors));
        T.True("109d foreign 1.2: his file untouched, NG not laid down",
            File.ReadAllText(Path.Combine(f, "combat_tweaks.asi")) == "his asi" && !File.Exists(Path.Combine(f, "CombatTweaksNG.asi")));

        // NG fails halfway (a folder sits where its asi goes): 1.2 comes back, never neither of them
        var h = Game(data, "half");
        GtaInstallService.InstallAsync(h, downloads, OldPlan(downloads, oldZip), none, CancellationToken.None).GetAwaiter().GetResult();
        Directory.CreateDirectory(Path.Combine(h, "CombatTweaksNG.asi"));
        var rh = GtaInstallService.InstallAsync(h, downloads, NgPlan(downloads, ngZip), none, CancellationToken.None).GetAwaiter().GetResult();
        T.True("109e NG failed: an error", rh.Errors.Count > 0);
        T.True("109e NG failed: 1.2 back in the game and on the journal",
            File.ReadAllText(Path.Combine(h, "combat_tweaks.asi")) == "old asi" && Journal(h).Contains("+ combat_tweaks.asi"));
    }

    private static void BattlEye(string data)
    {
        var g = Game(data, "be");
        T.True("109f no mods of ours: args.txt not written", !GtaInstallService.EnsureNoBattlEye(g) && !File.Exists(Path.Combine(g, "args.txt")));
        Directory.CreateDirectory(Path.Combine(g, "_FunkyPlay"));
        File.WriteAllText(Path.Combine(g, "_FunkyPlay", "installed.txt"), "+ mod.asi\na args.txt\t-nobattleye\n");
        File.WriteAllText(Path.Combine(g, "mod.asi"), "mod");
        File.WriteAllText(Path.Combine(g, "args.txt"), "-someflag\n");                // the Rockstar launcher wrote it anew
        T.True("109f line missing: put back", GtaInstallService.EnsureNoBattlEye(g));
        var lines = File.ReadAllLines(Path.Combine(g, "args.txt"));
        T.True("109f the player's line stays, ours is back", lines.Contains("-someflag") && lines.Contains("-nobattleye"));
        T.True("109f second time nothing to do", !GtaInstallService.EnsureNoBattlEye(g));
        T.Is("109f journal line not doubled", Journal(g).Count(l => l == "a args.txt\t-nobattleye"), 1);
        var (_, _, errs) = GtaInstallService.Restore(g);
        T.True("109f Restore takes the line away again", errs.Count == 0 && File.ReadAllLines(Path.Combine(g, "args.txt")).SequenceEqual(new[] { "-someflag" }));
        T.True("109f BattlEye names known", GtaInstallService.BattlEyeProcesses.Contains("GTA5_Enhanced_BE"));
    }

    // ---------------------------------------------------------------- 110: builds and switching

    private static readonly Progress<string> None = new(_ => { });

    /// <summary>A made-up "current" build of a 0.1.30 player: a mod, its ini, a file that replaces a game file.</summary>
    private static GtaInstallService.Plan CurPlan(string archive) =>
        PlanOf($$"""
        { "mods": [ { "id": "Cur", "modFolder": "Cur", "archive": { "localFileName": "{{Path.GetFileName(archive)}}", "size": {{new FileInfo(archive).Length}} },
          "install": { "type": "files", "map": [ ["a.asi", "{gameRoot}/a.asi"], ["a.ini", "{gameRoot}/a.ini"], ["s.dll", "{gameRoot}/scripts/s.dll"], ["game.txt", "{gameRoot}/game.txt"] ] } } ] }
        """);

    private static GtaInstallService.Plan PlanOf(string json)
    {
        var plan = new GtaInstallService.Plan { Main = new GtaInstallService.Pack() };
        plan.Install.Add(GtaInstallService.ParsePack(json)!.Mods[0]);
        return plan;
    }

    private static string Txt(string game, string rel) => File.Exists(Path.Combine(game, rel)) ? File.ReadAllText(Path.Combine(game, rel)) : "<none>";

    /// <summary>A game with the "current" build of a player from before builds (no active.txt, stamps, game version, list of the clean game).</summary>
    private static (string Game, string Downloads, string Ng) Legacy(string data, string name)
    {
        var downloads = Path.Combine(data, "gta", "dl-" + name);
        Directory.CreateDirectory(downloads);
        var cur = Path.Combine(downloads, "cur.zip");
        Zip(cur, ("a.asi", "a"), ("a.ini", "key=1"), ("s.dll", "s"), ("game.txt", "ours"));
        var ng = Path.Combine(downloads, "ng.zip");
        Zip(ng, ("CombatTweaksNG/CombatTweaksNG.asi", "ng asi"), ("CombatTweaksNG/CombatTweaksNG.ini", "[Menu]\nKey = F7\n"));
        var g = Game(data, name);
        File.WriteAllText(Path.Combine(g, "game.txt"), "orig");
        Directory.CreateDirectory(Path.Combine(g, "x64"));
        File.WriteAllText(Path.Combine(g, "x64", "big.rpf"), "game data");
        var r = GtaInstallService.InstallAsync(g, downloads, CurPlan(cur), None, CancellationToken.None).GetAwaiter().GetResult();
        if (r.Errors.Count > 0) T.Fail("110 legacy setup " + name, string.Join("; ", r.Errors));
        foreach (var n in new[] { "stamps.txt", "gamever.txt", "active.txt" }) File.Delete(Path.Combine(g, "_FunkyPlay", n));
        return (g, downloads, ng);
    }

    private static GtaInstallService.SwitchResult Sw(string g, string to, Func<GtaInstallService.Plan?> plan, string downloads, CancellationToken? t = null) =>
        GtaInstallService.SwitchAsync(g, to, 0, plan, downloads, None, t ?? CancellationToken.None, () => GtaInstallService.ExeVersion(g)).GetAwaiter().GetResult();

    private static void Switch(string data)
    {
        var (g, dl, ng) = Legacy(data, "sw");
        T.Is("110 a 0.1.30 game counts as the current build", GtaInstallService.ActiveBuild(g), GtaInstallService.BuildCurrent);
        File.WriteAllText(Path.Combine(g, "a.ini"), "key=2");                 // the player's own setting
        File.WriteAllText(Path.Combine(g, "scripts", "garage.xml"), "my cars");  // made by a mod while the game ran
        var r = Sw(g, GtaInstallService.BuildFunky, () => NgPlan(dl, ng), dl);
        T.True("110a switch to Funky done", r.Done && r.Errors.Count == 0, string.Join("; ", r.Errors));
        T.True("110a current build's files out of the game", Txt(g, "a.asi") == "<none>" && Txt(g, "scripts/s.dll") == "<none>");
        T.True("110a moved, not deleted", Txt(g, "_FunkyPlay/builds/current/files/a.ini") == "key=2");
        T.Is("110a the game's own file is back", Txt(g, "game.txt"), "orig");
        T.Is("110a garage goes with its build", Txt(g, "_FunkyPlay/builds/current/data/scripts/garage.xml"), "my cars");
        T.True("110a Funky's mod in the game", Txt(g, "CombatTweaksNG.asi") == "ng asi" && GtaInstallService.ActiveBuild(g) == GtaInstallService.BuildFunky);
        T.True("110a no switch left open", GtaInstallService.PendingSwitch(g) == null);
        T.Is("110a game data untouched", Txt(g, "x64/big.rpf"), "game data");
        T.True("110a args.txt line kept", File.ReadAllLines(Path.Combine(g, "args.txt")).Contains("-nobattleye"));

        File.Delete(ng);                                                       // the archives are gone: switching still works
        var back = Sw(g, GtaInstallService.BuildCurrent, () => null, dl);
        T.True("110b back to current without archives", back.Done, string.Join("; ", back.Errors));
        T.Is("110b the player's own setting is back", Txt(g, "a.ini"), "key=2");
        T.True("110b garage back, Funky aside", Txt(g, "scripts/garage.xml") == "my cars" && Txt(g, "CombatTweaksNG.asi") == "<none>"
            && Txt(g, "_FunkyPlay/builds/funky/files/CombatTweaksNG.asi") == "ng asi");
        T.True("110b our file over the game's again, the original saved", Txt(g, "game.txt") == "ours" && Txt(g, "_FunkyPlay/backup/game.txt") == "orig");
        T.Is("110b active is current", GtaInstallService.ActiveBuild(g), GtaInstallService.BuildCurrent);
        T.True("110b current's waiting folder is gone", !Directory.Exists(Path.Combine(g, "_FunkyPlay", "builds", "current")));

        var again = Sw(g, GtaInstallService.BuildFunky, () => null, dl);
        T.True("110c Funky again, from its waiting folder", again.Done && Txt(g, "CombatTweaksNG.asi") == "ng asi" && Txt(g, "game.txt") == "orig");
        var sizes = GtaInstallService.BuildSize(g, GtaInstallService.BuildCurrent);
        T.True("110c size of the waiting build known", sizes.Files >= 4 && sizes.Bytes > 0, sizes.ToString());

        // a mod file the player deleted himself: listed, the rest is moved, it does not come back
        Sw(g, GtaInstallService.BuildCurrent, () => null, dl);
        File.Delete(Path.Combine(g, "a.asi"));
        var j = GtaInstallService.CheckJournal(g);
        T.True("110d deleted file listed, switch still allowed", j.Ok && j.Missing.SequenceEqual(new[] { "a.asi" }), string.Join(",", j.Missing));
        Sw(g, GtaInstallService.BuildFunky, () => null, dl);
        var b2 = Sw(g, GtaInstallService.BuildCurrent, () => null, dl);
        T.True("110d current comes back as the player left it", b2.Done && Txt(g, "a.asi") == "<none>" && Txt(g, "a.ini") == "key=2");
    }

    private static void Interrupted(string data)
    {
        // the install of the new build stops halfway (a mod that cannot be had): "Put back as it was"
        var (g, dl, ng) = Legacy(data, "int");
        var cancelled = new CancellationToken(true);
        GtaInstallService.Plan Half()
        {
            var p = NgPlan(dl, ng);
            p.Install.Add(PlanOf("""{ "mods": [ { "id": "Gone", "modFolder": "Gone", "archive": { "localFileName": "gone.zip", "size": 5 }, "install": { "type": "files", "map": [ ["x", "{gameRoot}/x"] ] } } ] }""").Install[0]);
            return p;
        }
        var half = Sw(g, GtaInstallService.BuildFunky, Half, dl);
        T.True("110e half install: not done, NG laid", !half.Done && Txt(g, "CombatTweaksNG.asi") == "ng asi");
        var p = GtaInstallService.PendingSwitch(g);
        T.True("110e a broken switch is noted", p != null && p.Step == "install" && p.To == GtaInstallService.BuildFunky, p?.ToString() ?? "null");
        var rv = GtaInstallService.RevertSwitch(g, () => GtaInstallService.ExeVersion(g));
        T.True("110e put back: current in the game again", rv.Errors.Count == 0 && Txt(g, "a.asi") == "a" && Txt(g, "game.txt") == "ours"
            && GtaInstallService.ActiveBuild(g) == GtaInstallService.BuildCurrent && GtaInstallService.PendingSwitch(g) == null);
        T.True("110e the half build waits marked incomplete", GtaInstallService.IsIncomplete(g, GtaInstallService.BuildFunky));

        // the same break, then "Continue"
        try { Sw(g, GtaInstallService.BuildFunky, () => NgPlan(dl, ng), dl, cancelled); } catch (OperationCanceledException) { }
        var go = Sw(g, GtaInstallService.BuildFunky, () => NgPlan(dl, ng), dl);
        T.True("110f continue: Funky complete", go.Done && Txt(g, "CombatTweaksNG.asi") == "ng asi" && Txt(g, "a.asi") == "<none>"
            && GtaInstallService.PendingSwitch(g) == null, string.Join("; ", go.Errors));
        T.True("110f no incomplete mark left", !GtaInstallService.IsIncomplete(g, GtaInstallService.BuildFunky) && !File.Exists(Path.Combine(g, "_FunkyPlay", "incomplete")));

        // a break while the current build is being moved aside: both ways give a whole build
        var (h, dl2, ng2) = Legacy(data, "int2");
        GtaInstallService.Shelve(h, GtaInstallService.BuildCurrent, packVersion: () => GtaInstallService.ExeVersion(h));
        File.WriteAllText(Path.Combine(h, "_FunkyPlay", "switch.txt"), "current\tfunky\tshelve\t0");
        var rv2 = GtaInstallService.RevertSwitch(h, () => GtaInstallService.ExeVersion(h));
        T.True("110g put back while moving aside", rv2.Errors.Count == 0 && Txt(h, "a.asi") == "a" && Txt(h, "game.txt") == "ours");
    }

    private static void GameUpdate(string data)
    {
        // a journal with sizes: the update put a new game.txt over ours -> the old original must not come back
        var (g, dl, ng) = Legacy(data, "upd");
        GtaInstallService.CleanGame(g, () => GtaInstallService.ExeVersion(g));   // aside...
        Sw(g, GtaInstallService.BuildCurrent, () => null, dl);                     // ...and back: now with sizes and game version
        File.Delete(Path.Combine(g, "game.txt"));
        File.WriteAllText(Path.Combine(g, "game.txt"), "new game");                // Steam's update
        File.WriteAllText(Path.Combine(g, GtaInstallService.GameExe), "exe v2");
        var r = Sw(g, GtaInstallService.BuildFunky, () => NgPlan(dl, ng), dl);
        T.True("110h updated game file stays, old original kept aside", r.Done && Txt(g, "game.txt") == "new game" && r.NotRestored.Contains("game.txt") && r.GameUpdated,
            $"{Txt(g, "game.txt")} {string.Join(",", r.NotRestored)}");

        // 110h2: the same, when the build's folder in builds\ could not be removed after it came back (a file held by an
        // antivirus for a moment): its old journal and state are left there. Made here on purpose, every time, not by chance
        {
            var (k, dlk, ngk) = Legacy(data, "upd-stale");
            GtaInstallService.CleanGame(k, () => GtaInstallService.ExeVersion(k));
            Sw(k, GtaInstallService.BuildCurrent, () => null, dlk);
            var bk = Path.Combine(k, "_FunkyPlay", "builds", "current");
            T.True("110h2 after coming back: no state of the build left in builds\\current (it is in the game, not aside)",
                !File.Exists(Path.Combine(bk, "installed.txt")) && !File.Exists(Path.Combine(bk, "stamps.txt")) && !GtaInstallService.IsShelved(k, GtaInstallService.BuildCurrent));
            Directory.CreateDirectory(bk);
            File.WriteAllText(Path.Combine(bk, "installed.txt"), "+ a.asi\n+ game.txt\n");   // the leftover: an old journal, no sizes
            File.Delete(Path.Combine(k, "game.txt"));
            File.WriteAllText(Path.Combine(k, "game.txt"), "new game");
            File.WriteAllText(Path.Combine(k, GtaInstallService.GameExe), "exe v2");
            var rk = Sw(k, GtaInstallService.BuildFunky, () => NgPlan(dlk, ngk), dlk);
            T.True("110h2 a leftover in builds\\current is not trusted: the game's updated file stays, the old original kept aside",
                rk.Done && Txt(k, "game.txt") == "new game" && rk.NotRestored.Contains("game.txt") && Txt(k, "_FunkyPlay/builds/current/files/a.asi") == "a",
                $"{Txt(k, "game.txt")} {string.Join(",", rk.NotRestored)}");
        }

        // 110h3: a state file of the build stays held the whole time: the switch stops with "Continue" and "Put back",
        // never a dead end; both ways end in a whole build
        foreach (var way in new[] { "continue", "revert" })
        {
            var (k, dlk, ngk) = Legacy(data, "upd-held-" + way);
            GtaInstallService.CleanGame(k, () => GtaInstallService.ExeVersion(k));
            var bk = Path.Combine(k, "_FunkyPlay", "builds", "current");
            GtaInstallService.SwitchResult rk;
            using (new FileStream(Path.Combine(bk, "installed.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
                rk = Sw(k, GtaInstallService.BuildCurrent, () => null, dlk);
            var pend = GtaInstallService.PendingSwitch(k);
            T.True($"110h3 {way}: a held state file stops the switch with an error and leaves it to finish (Continue / Put back)",
                !rk.Done && rk.Errors.Count > 0 && pend != null && pend.To == GtaInstallService.BuildCurrent, (pend?.ToString() ?? "no pending switch") + $" done={rk.Done} err={string.Join(";", rk.Errors)}");
            if (way == "continue")
            {
                var go = Sw(k, GtaInstallService.BuildCurrent, () => null, dlk);
                T.True("110h3 Continue: current in the game, nothing left in builds\\current, no pending switch",
                    go.Done && Txt(k, "a.asi") == "a" && Txt(k, "game.txt") == "ours" && !GtaInstallService.IsShelved(k, GtaInstallService.BuildCurrent)
                    && GtaInstallService.PendingSwitch(k) == null && GtaInstallService.ActiveBuild(k) == GtaInstallService.BuildCurrent, string.Join("; ", go.Errors));
            }
            else
            {
                var rv = GtaInstallService.RevertSwitch(k, () => GtaInstallService.ExeVersion(k));
                T.True("110h3 Put back: a whole state, no pending switch, the game starts", rv.Errors.Count == 0 && GtaInstallService.PendingSwitch(k) == null
                    && (Txt(k, "a.asi") == "a" && GtaInstallService.ActiveBuild(k) == GtaInstallService.BuildCurrent
                        || Txt(k, "a.asi") == "<none>" && Txt(k, "game.txt") == "orig"), $"{string.Join("; ", rv.Errors)} a={Txt(k, "a.asi")} game={Txt(k, "game.txt")} active={GtaInstallService.ActiveBuild(k)}");
            }
        }

        // an old journal (no sizes) and another game version: originals of game files do not come back
        var (h, dl2, ng2) = Legacy(data, "upd2");
        File.WriteAllText(Path.Combine(h, GtaInstallService.GameExe), "exe v2");
        var r2 = GtaInstallService.SwitchAsync(h, GtaInstallService.BuildFunky, 0, () => NgPlan(dl2, ng2), dl2, None, CancellationToken.None, () => "1.0.1158.16").GetAwaiter().GetResult();
        T.True("110i old journal + new game: original not put back", r2.Done && r2.NotRestored.Contains("game.txt") && Txt(h, "game.txt") == "<none>"
            && Txt(h, "_FunkyPlay/builds/current/old-backup/game.txt") == "orig");
        // coming back takes the game file as it is now
        File.WriteAllText(Path.Combine(h, "game.txt"), "verified by steam");
        Sw(h, GtaInstallService.BuildCurrent, () => null, dl2);
        T.True("110i back: the new game file saved, not the old one", Txt(h, "_FunkyPlay/backup/game.txt") == "verified by steam" && Txt(h, "game.txt") == "ours");
    }

    private static void Checks(string data)
    {
        var (g, dl, ng) = Legacy(data, "chk");
        var before = Directory.EnumerateFiles(g, "*", SearchOption.AllDirectories).Select(f => f + "|" + File.ReadAllText(f)).OrderBy(x => x).ToList();
        var c1 = GtaInstallService.CheckSwitch(g, GtaInstallService.BuildFunky, NgPlan(dl, ng), dl, () => true);
        T.True("110j game running: no start", !c1.CanStart);
        var plan = NgPlan(dl, ng);
        File.Delete(ng);
        var c2 = GtaInstallService.CheckSwitch(g, GtaInstallService.BuildFunky, plan, dl, () => false);
        T.True("110j archive missing: no start, named", !c2.CanStart && c2.MissingArchives.Count == 1);
        File.AppendAllText(Path.Combine(g, "_FunkyPlay", "installed.txt"), "+ ..\\outside.txt\n");
        var c3 = GtaInstallService.CheckSwitch(g, GtaInstallService.BuildFunky, null, dl, () => false);
        T.True("110j journal with a path outside: no start", !c3.CanStart && c3.Reason.Length > 0);
        var after = Directory.EnumerateFiles(g, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith("installed.txt"))
            .Select(f => f + "|" + File.ReadAllText(f)).OrderBy(x => x).ToList();
        T.True("110j nothing in the game changed by the checks", before.Where(x => !x.Contains("installed.txt")).SequenceEqual(after));
        T.True("110j size in GB/MB", GtaInstallService.Gb(3L << 30).StartsWith("3") && GtaInstallService.Gb(5L << 20).StartsWith("5"));
    }

    /// <summary>Funky's build installed before our own mods stays as "Current".</summary>
    private static void KeepOld(string data)
    {
        var fb = GtaInstallService.BuildFunky; var cb = GtaInstallService.BuildCurrent;
        (string G, string Dl, string Cur) Make(string name)
        {
            var dl = Path.Combine(data, "gta", "dl-" + name);
            Directory.CreateDirectory(dl);
            var cur = Path.Combine(dl, "cur.zip");
            Zip(cur, ("a.asi", "a"), ("a.ini", "key=1"), ("s.dll", "s"), ("game.txt", "ours"));
            var g = Game(data, name);
            File.WriteAllText(Path.Combine(g, "game.txt"), "orig");
            GtaInstallService.InstallAsync(g, dl, CurPlan(cur), None, CancellationToken.None).GetAwaiter().GetResult();
            GtaInstallService.SetActive(g, fb, 0);
            return (g, dl, cur);
        }
        string Snap(string g) => string.Join("\n", Directory.GetFiles(g, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) is not ("active.txt" or "current-lists.txt"))
            .Select(f => Path.GetRelativePath(g, f) + ":" + File.ReadAllText(f)).OrderBy(x => x, StringComparer.Ordinal));
        var m = new Core.Modlist { Id = "gta5", Installer = "gta", OwnModsFrom = "0.2.0" };
        var plain = new Core.Modlist { Id = "gta5", Installer = "gta" };
        var (g, dl, cur) = Make("keepold");
        var s = new Core.Settings();
        T.True("116a older than: 0.1.7 < 0.1.8, 0.1.10 > 0.1.8, equal is not older", SeparateBuild.Older("0.1.7", "0.1.8") && !SeparateBuild.Older("0.1.10", "0.1.8") && !SeparateBuild.Older("0.2.0", "0.2.0") && SeparateBuild.Older("0.1", "0.1.1"));
        T.True("116b the version of the build is not known (settings lost): nothing is renamed", !GtaInstallService.KeepOldAsCurrent(s, m, g) && GtaInstallService.ActiveBuild(g) == fb);
        s.InstalledVersions[GtaInstallService.VersionKey(fb)] = "0.2.0";
        T.True("116c installed with our own mods already: nothing is renamed", !GtaInstallService.KeepOldAsCurrent(s, m, g) && GtaInstallService.ActiveBuild(g) == fb);
        T.True("116c ...and its updates ask nothing", !GtaInstallService.CrossesOwnMods(s, m, g, fb));
        s.InstalledVersions[GtaInstallService.VersionKey(fb)] = "0.1.0";
        T.True("116d no step to our own mods in the catalog: an ordinary update", !GtaInstallService.KeepOldAsCurrent(s, plain, g) && GtaInstallService.ActiveBuild(g) == fb);
        var before = Snap(g);
        T.True("116e Funky's build of 0.2.0 becomes \"Current\"", GtaInstallService.KeepOldAsCurrent(s, m, g) && GtaInstallService.ActiveBuild(g) == cb && GtaInstallService.ActiveLevel(g) == 0);
        T.True("116e ...no file of the game or of the build is touched", Snap(g) == before && Txt(g, "a.asi") == "a" && Txt(g, "game.txt") == "ours");
        T.True("116e ...no \"Update\" on it or on Funky's card, and it is read by the lists it was installed from",
            !GtaInstallService.HasUpdate(s, cb) && !GtaInstallService.HasUpdate(s, fb) && GtaInstallService.CurrentByOldLists(g));
        T.True("116e ...once", !GtaInstallService.KeepOldAsCurrent(s, m, g));
        foreach (var n in new[] { "gta5v2-main.json", "gta5v2-high.json", "gta5v2-heavy.json", "gta5v3-main.json", "gta5v3-high.json", "gta5v3-heavy.json", "gta5v3-custom.json" })
            if (!File.Exists(Path.Combine(Core.OnlineData.AddonsCache, n))) File.Copy(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", n), Path.Combine(Core.OnlineData.AddonsCache, n));
        var pc = GtaInstallService.PlanFor(s, g, dl, cb, 0); var pf = GtaInstallService.PlanFor(s, g, dl, fb, 0);
        T.True("116f \"Current\" shows the mods of the old list, Funky's card the new one with our own mods",
            pc?.Main.ListVersion == "0.1.0" && !pc.Install.Any(x => x.Id.StartsWith("Funky", StringComparison.Ordinal))
            && pf?.Main.ListVersion == "0.2.2" && pf.Install.Any(x => x.Id.StartsWith("Funky", StringComparison.Ordinal)), $"{pc?.Main.ListVersion} / {pf?.Main.ListVersion}");
        // the new build goes in by switching: the old one waits whole
        var ng = Path.Combine(dl, "ng.zip");
        Zip(ng, ("CombatTweaksNG/CombatTweaksNG.asi", "ng asi"), ("CombatTweaksNG/CombatTweaksNG.ini", "[Menu]\nKey = F7\n"));
        var sw = Sw(g, fb, () => NgPlan(dl, ng), dl);
        T.True("116g the new Funky's build installed beside: the old one waits as \"Current\"", sw.Done && GtaInstallService.ActiveBuild(g) == fb
            && GtaInstallService.IsShelved(g, cb) && Txt(g, "a.asi") == "<none>" && Txt(g, "CombatTweaksNG.asi") == "ng asi", string.Join("; ", sw.Errors));
        var back = Sw(g, cb, () => null, dl);
        T.True("116g ...and comes back as it was", back.Done && GtaInstallService.ActiveBuild(g) == cb && Txt(g, "a.asi") == "a" && Txt(g, "game.txt") == "ours", string.Join("; ", back.Errors));
        // the old build waits on the disk (clean game restored)
        var (g2, _, _) = Make("keepold2");
        GtaInstallService.CleanGame(g2);
        var s2 = new Core.Settings(); s2.InstalledVersions[GtaInstallService.VersionKey(fb)] = "0.1.0";
        T.True("116h the old build set aside: it waits as \"Current\" now", GtaInstallService.IsShelved(g2, fb) && GtaInstallService.KeepOldAsCurrent(s2, m, g2)
            && GtaInstallService.IsShelved(g2, cb) && !GtaInstallService.IsShelved(g2, fb) && GtaInstallService.CurrentByOldLists(g2));
        // the player already has a "Current": one slot, nothing is renamed, the update stays an ordinary one
        var (g3, _, _) = Make("keepold3");
        Directory.CreateDirectory(Path.Combine(g3, "_FunkyPlay", "builds", cb));
        var s3 = new Core.Settings(); s3.InstalledVersions[GtaInstallService.VersionKey(fb)] = "0.1.0";
        T.True("116i a \"Current\" is there already: nothing renamed, \"Update\" as before", !GtaInstallService.KeepOldAsCurrent(s3, m, g3) && GtaInstallService.ActiveBuild(g3) == fb && GtaInstallService.HasUpdate(s3, fb));
        T.True("116i ...and that \"Update\" changes the set of mods, so the window asks first (25.12, Main)", GtaInstallService.CrossesOwnMods(s3, m, g3, fb) && !GtaInstallService.CrossesOwnMods(s3, m, g3, cb));
        // with NaturalVision Enhanced the set of mods is the old one: an ordinary update
        var (g4, _, _) = Make("keepold4");
        File.WriteAllText(Path.Combine(g4, "NVE.asi"), ""); File.WriteAllText(Path.Combine(g4, "onigiri.asi"), "");
        Directory.CreateDirectory(Path.Combine(g4, "onigiri", "dlcpacks", "NVE_update"));
        var s4 = new Core.Settings(); s4.InstalledVersions[GtaInstallService.VersionKey(fb)] = "0.1.0";
        T.True("116j with NVE: nothing renamed, \"Update\" as before", !GtaInstallService.KeepOldAsCurrent(s4, m, g4) && GtaInstallService.ActiveBuild(g4) == fb && GtaInstallService.HasUpdate(s4, fb));
        T.True("116j ...and no question: with NVE the set of mods is the old one", !GtaInstallService.CrossesOwnMods(s4, m, g4, fb));
        var cat = BuildChoiceTests.CatalogLists();
        T.Is("116k the catalog: the step to our own mods is marked for GTA V, Atomic Nights and Nova Nights", string.Join(" ", cat.Where(x => x.OwnModsFrom.Length > 0).Select(x => x.Id + "=" + x.OwnModsFrom)), "fallout4=0.1.8 starfield=0.2.1 gta5=0.2.0");
        T.True("116k ...and the builds' versions now (GTA: of its main list); 28.12 Nova Nights 0.2.3, the step stays at 0.2.1", cat.First(x => x.Id == "fallout4").Version == "0.1.9" && cat.First(x => x.Id == "starfield").Version == "0.2.3" && pf?.Main.ListVersion == "0.2.2");
    }

    private static void Clean(string data)
    {
        var downloads = Path.Combine(data, "gta", "dl-clean");
        Directory.CreateDirectory(downloads);
        var cur = Path.Combine(downloads, "cur.zip");
        Zip(cur, ("a.asi", "a"), ("a.ini", "key=1"), ("s.dll", "s"), ("game.txt", "ours"));
        var g = Game(data, "clean");
        File.WriteAllText(Path.Combine(g, "game.txt"), "orig");
        GtaInstallService.InstallAsync(g, downloads, CurPlan(cur), None, CancellationToken.None).GetAwaiter().GetResult();
        GtaInstallService.SetActive(g, GtaInstallService.BuildFunky, 0);
        File.WriteAllText(Path.Combine(g, "players-own.asi"), "his");
        var c = GtaInstallService.CleanGame(g);
        T.True("110k clean: our files aside, game file back", c.Moved.Errors.Count == 0 && Txt(g, "a.asi") == "<none>" && Txt(g, "game.txt") == "orig");
        T.True("110k clean: the player's file named, not touched", c.Known && c.Foreign.SequenceEqual(new[] { "players-own.asi" }) && Txt(g, "players-own.asi") == "his",
            string.Join(",", c.Foreign));
        T.True("110k clean: args.txt line gone, nothing missing", !File.Exists(Path.Combine(g, "args.txt")) && c.MissingGameFiles.Count == 0);
        T.True("110k clean: no build in the game, Funky waits", GtaInstallService.ActiveBuild(g) == null && GtaInstallService.IsShelved(g, GtaInstallService.BuildFunky));
        {
            // the tile said "Install" for a build that only waits on the disk
            var gm = BuildChoiceTests.CatalogLists().First(x => x.Id == "gta5"); gm.Status = "released";
            var gs = new Core.Settings(); gs.InstallDirs[GtaInstallService.GameKey] = g;
            T.True("110k1 the tile knows the build is set aside", GtaInstallService.IsSetAside(gs, gm));
            gs.InstallDirs[GtaInstallService.GameKey] = Path.Combine(g, "none");
            T.True("110k2 a game with nothing of ours: not set aside", !GtaInstallService.IsSetAside(gs, gm) && !GtaInstallService.IsSetAside(new Core.Settings(), gm));
            T.True("110k3 GTA V is no beta, in no text of its own", !gm.Beta && !new[] { gm.Tag?.Ru, gm.Tag?.En, gm.Description?.Ru, gm.Description?.En, gm.Details?.Ru, gm.Details?.En }
                .OfType<string>().Any(t => t.Contains("бета", StringComparison.OrdinalIgnoreCase) || t.Contains("beta", StringComparison.OrdinalIgnoreCase)));
            T.True("110k4 the GTA window keeps \"Report a flaw\"", File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher", "Views", "GtaWindow.cs")) is var src
                && src.Contains("FlawWindow.Open(") && !src.Contains("gta.beta"));
        }
        {
            // (chat GTA 5): the set-aside build has Script Hook V, the window still sent the player to download it
            string Hook(string id)
            {
                var st = GtaInstallService.PlanFor(new Core.Settings(), g, downloads, id, 0)?.Manual.FirstOrDefault(x => x.Mod.Id == "Script Hook V");
                return st == null ? "no step" : st.Done ? "done" : "to do";
            }
            var packs = new[] { "gta5v3-main.json", "gta5v3-high.json", "gta5v3-heavy.json", "gta5v3-custom.json" }
                .Where(n => !File.Exists(Path.Combine(Core.OnlineData.AddonsCache, n))).ToList(); // the real lists, as the player has them
            foreach (var n in packs) File.Copy(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", n), Path.Combine(Core.OnlineData.AddonsCache, n));
            var kept = Path.Combine(g, "_FunkyPlay", "builds", GtaInstallService.BuildFunky, "files");
            T.Is("222 a set-aside build without Script Hook V: the step stays", Hook(GtaInstallService.BuildFunky), "to do");
            foreach (var f in new[] { "ScriptHookV.dll", "xinput1_4.dll", "args.txt" }) if (!File.Exists(Path.Combine(kept, f))) File.WriteAllText(Path.Combine(kept, f), "x");
            T.Is("222a with it: done, nothing to download", Hook(GtaInstallService.BuildFunky), "done");
            T.Is("222b another build, not on the disk: still to do", Hook(GtaInstallService.BuildCustom), "to do");
            foreach (var n in packs) File.Delete(Path.Combine(Core.OnlineData.AddonsCache, n));
            foreach (var f in new[] { "ScriptHookV.dll", "xinput1_4.dll" }) File.Delete(Path.Combine(kept, f));
            if (File.Exists(Path.Combine(kept, "args.txt")) && File.ReadAllText(Path.Combine(kept, "args.txt")) == "x") File.Delete(Path.Combine(kept, "args.txt"));
        }
        var back = Sw(g, GtaInstallService.BuildFunky, () => null, downloads);
        T.True("110k after clean the build comes back with its args line", back.Done && Txt(g, "a.asi") == "a"
            && File.ReadAllLines(Path.Combine(g, "args.txt")).Contains("-nobattleye"));
    }

    private static void Saves(string data)
    {
        var profiles = Path.Combine(data, "gta", "Profiles");
        Directory.CreateDirectory(Path.Combine(profiles, "ABC"));
        File.WriteAllText(Path.Combine(profiles, "ABC", "SGTA50000"), "save");
        string? last = null;
        for (var i = 0; i < 7; i++) last = GtaInstallService.CopySaves(profiles);
        T.True("110l saves copied", last != null && File.ReadAllText(Path.Combine(last, "ABC", "SGTA50000")) == "save");
        T.Is("110l the 5 newest copies kept", Directory.GetDirectories(GtaInstallService.SavesCopies).Length, 5);
        T.Is("110l saves themselves untouched", File.ReadAllText(Path.Combine(profiles, "ABC", "SGTA50000")), "save");
    }

    // ---------------------------------------------------------------- 111: "Build it yourself"

    private static void Custom()
    {
        var root = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons");
        var d = GtaInstallService.ParseCustom(File.ReadAllText(Path.Combine(root, "gta5v3-custom.json")))!;
        var packs = new[] { "main", "high", "heavy" }.Select(k => GtaInstallService.ParsePack(File.ReadAllText(Path.Combine(root, $"gta5v3-{k}.json")))!).ToList();
        var all = packs.SelectMany(p => p.Mods).ToList();
        var refs = d.Core.Concat(d.Off).Concat(d.ManualOnly).Concat(d.Mods.Keys).Concat(d.Mods.Values.SelectMany(r => r.DependsOn.Concat(r.AutoWith))).Distinct().ToList();
        T.Is("111 every name of the custom list is a mod of the packs", string.Join(", ", refs.Where(n => !all.Any(x => GtaInstallService.Named(x, n)))), "");
        var about = GtaInstallService.ParseAbout(File.ReadAllText(Path.Combine(root, "gta5-about.json")));
        var none = new Dictionary<string, bool>();
        GtaInstallService.CustomState S(string name, IReadOnlyDictionary<string, bool> c, bool nve) =>
            GtaInstallService.CustomRows(d, c, nve, packs, about).First(r => GtaInstallService.Named(r.Mod, name)).State;
        bool In(string name, IReadOnlyDictionary<string, bool> c, bool nve) =>
            GtaInstallService.CustomFilter(d, c, nve, packs, about)(all.First(x => GtaInstallService.Named(x, name)));
        T.True("111a required mods locked on", d.Core.All(n => S(n, none, false) == GtaInstallService.CustomState.Core && In(n, none, false)));
        T.Is("111b without NVE: Benny's locked", S("Benny's Motor Works Revamped", none, false), GtaInstallService.CustomState.NeedsNve);
        T.True("111b without NVE: switched on still not installed", !In("Benny's Motor Works Revamped", new Dictionary<string, bool> { ["Benny's Motor Works Revamped"] = true }, false));
        T.True("111c with NVE: off by default", !In("GTA SPA II", none, true) && S("GTA SPA II", none, true) == GtaInstallService.CustomState.Off);
        var bennysOnly = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in all.Where(x => GtaInstallService.Named(x, "Benny's Motor Works Revamped"))) bennysOnly[x.Id] = true;
        T.True("111c Benny's without SPA II does not go in", !In("Benny's Motor Works Revamped", bennysOnly, true));
        foreach (var x in all.Where(x => GtaInstallService.Named(x, "GTA SPA II"))) bennysOnly[x.Id] = true;
        T.True("111c Benny's with SPA II goes in", In("Benny's Motor Works Revamped", bennysOnly, true) && In("GTA SPA II", bennysOnly, true));
        // 0.2.1: our own mods are plain rows: off at first, each switched on by itself, never hidden, no "needs NVE"
        var ownRows = GtaInstallService.CustomRows(d, none, false, packs, about).Where(r => r.Mod.Id.StartsWith("Funky", StringComparison.Ordinal)).ToList();
        var nveRows = GtaInstallService.CustomRows(d, none, true, packs, about);
        T.True("111d with NVE our own mods are no rows, the authors' ones are", nveRows.Where(r => r.Mod.Id.StartsWith("Funky", StringComparison.Ordinal)).All(r => r.Hidden)
            && nveRows.First(r => r.Mod.Id == "Rampage Trainer") is { Hidden: false } && nveRows.First(r => r.Mod.Id == "Fumes") is { Hidden: false });
        var stdRows = GtaInstallService.CustomRows(d, none, false, packs, about);
        T.Is("111d without NVE the authors' mods of the game with NVE are no rows (only those that need NVE show their lock)",
            string.Join(", ", stdRows.Where(r => !r.Hidden && r.Mod.When == "nve").Select(r => r.Mod.Id).OrderBy(n => n)), "Benny's Motor Works Revamped, GTA SPA II");
        T.True("111d our own mods: 28 rows, shown, off at first", ownRows.Count == 28 && ownRows.All(r => !r.Hidden && !r.Manual && r.State == GtaInstallService.CustomState.Off));
        T.Is("111d each goes in when switched on", string.Join(", ", ownRows.Where(r =>
            !In(r.Mod.Id, new Dictionary<string, bool> { [r.Mod.Id] = true }, false)).Select(r => r.Mod.Id)), "");
        T.True("111e NVE off by default, marked manual", S(GtaInstallService.NveName, none, false) == GtaInstallService.CustomState.Off
            && GtaInstallService.CustomRows(d, none, false, packs, about).First(r => GtaInstallService.Named(r.Mod, GtaInstallService.NveName)).Manual);
        T.True("111e with NVE in the game NVE counts as there", S(GtaInstallService.NveName, none, true) == GtaInstallService.CustomState.Core);
        var lsp = all.FirstOrDefault(x => GtaInstallService.Named(x, "GTA VI Inspired HUD"));
        T.True("111f a manual mod is marked", lsp != null && GtaInstallService.CustomRows(d, none, false, packs, about).First(r => r.Mod.Id == lsp.Id).Manual);
        T.True("111g each mod listed once", GtaInstallService.CustomRows(d, none, true, packs, about).GroupBy(r => r.Mod.Id).All(g => g.Count() == 1));

        // a copy merge goes only with its mod: the required mods alone, and each mod added on its own
        var mainPack = packs[0];
        IEnumerable<string> MergesOf(IReadOnlyDictionary<string, bool> c, bool nve)
        {
            var chosen = all.Where(GtaInstallService.CustomFilter(d, c, nve, packs, about)).ToList();
            return mainPack.Merge.Where(mg => !string.IsNullOrEmpty(mg.Copy) && (mg.When == null || (mg.When == "nve") == nve)
                && GtaInstallService.MergeSource(mg, chosen) != null).Select(mg => mg.Id);
        }
        T.Is("111m required mods only: no merge", string.Join(",", MergesOf(none, false)), "");
        var dispatch = all.First(x => x.Id.StartsWith("Dispatch ", StringComparison.Ordinal));
        T.Is("111m with Dispatch V: its gameconfig", string.Join(",", MergesOf(new Dictionary<string, bool> { [dispatch.Id] = true }, false)), "gameconfig-std");
        T.Is("111m every merge of the pack has its mod", string.Join(",", mainPack.Merge.Where(mg => !string.IsNullOrEmpty(mg.Copy) && GtaInstallService.MergeSource(mg, all) == null).Select(mg => mg.Id)), "");
        var lone = all.Where(x => !d.Core.Any(n => GtaInstallService.Named(x, n)))
            .Where(x => MergesOf(new Dictionary<string, bool> { [x.Id] = true }, false).Any() != (x == dispatch)).Select(x => x.Id);
        T.Is("111m one mod added: a merge only with Dispatch V", string.Join(", ", lone), "");

        // opens with the required mods only (every game), Drive V and Deformation nowhere, one row per mod
        foreach (var nve in new[] { false, true })
        {
            var rows = GtaInstallService.CustomRows(d, none, nve, packs, about);
            var on = GtaInstallService.CustomFilter(d, none, nve, packs, about);
            var shownOn = rows.Where(r => !r.Hidden && on(r.Mod)).ToList();
            T.True($"111h nve={nve}: at first only the required mods are on", shownOn.All(r => r.State == GtaInstallService.CustomState.Core),
                string.Join(", ", shownOn.Where(r => r.State != GtaInstallService.CustomState.Core).Select(r => r.Mod.Id)));
            T.True($"111i nve={nve}: Drive V and Deformation not shown", rows.Where(r => r.Mod.Id.Contains("Drive V") || r.Mod.Id.Contains("Deformation")).All(r => r.Hidden));
            var all2 = all.ToDictionary(x => x.Id, _ => true);
            var f = GtaInstallService.CustomFilter(d, all2, nve, packs, about);
            T.True($"111i nve={nve}: switched on before, still never installed", !all.Where(x => x.Id.Contains("Drive V") || x.Id.Contains("Deformation")).Any(f));
            T.Is($"111j nve={nve}: one Simple Mods Loader row", rows.Count(r => !r.Hidden && r.Mod.Id.StartsWith("Simple Mods Loader")), 1);
            T.Is($"111j nve={nve}: one E.R.O row", rows.Count(r => !r.Hidden && r.Mod.Id.StartsWith("E.R.O")), 1);
        }
        // a mod for NVE only is no variant: without NVE it shows with the lock, with NVE it can be switched on
        var bennys = GtaInstallService.CustomRows(d, none, false, packs, about).First(r => r.Mod.Id.StartsWith("Benny"));
        T.True("111m without NVE Benny's shows with the lock \"needs NVE\"", !bennys.Hidden && bennys.State == GtaInstallService.CustomState.NeedsNve);
        T.True("111m with NVE Benny's shows and can be switched on", GtaInstallService.CustomRows(d, none, true, packs, about).First(r => r.Mod.Id.StartsWith("Benny")) is { Hidden: false, State: GtaInstallService.CustomState.Off });
        // a variant's mark is never shown; every key says where to change it back
        T.Is("111n E.R.O without its variant mark", string.Join("|", all.Where(x => x.Id.StartsWith("E.R.O") || x.Id.StartsWith("Simple Mods Loader")).Select(x => x.Shown).Distinct()), "Simple Mods Loader|E.R.O");
        T.Is("111n every key of ours says where it is", string.Join(", ", about.Where(a => a.Value.OurKeys.Any(k => string.IsNullOrWhiteSpace(k.Where?.Ru) || string.IsNullOrWhiteSpace(k.Where?.En))).Select(a => a.Key)), "");

        // our descriptions: every mod has one, the English ones have no Russian letters (as Starfield)
        T.Is("111l every mod of the packs has a description", string.Join(", ", all.Select(x => x.Id).Distinct().Where(id => GtaInstallService.AboutOf(about, all.First(x => x.Id == id)) == null)), "");
        T.Is("111l English descriptions without Russian letters", string.Join(", ", about.Where(a => System.Text.RegularExpressions.Regex.IsMatch(a.Value.En + string.Concat(a.Value.OurKeys.Select(k => k.En + k.Where?.En)) + a.Value.OurNote?.En, "[А-Яа-яЁё]")).Select(a => a.Key)), "");
        T.True("111l load columns known for the shown mods", about.Where(a => !a.Value.Hidden).All(a => a.Value.Load is { } l && new[] { l.Cpu, l.Gpu, l.Ram }.All(v => GtaInstallService.LoadLevel(v) >= 0)));
    }

    // ---------------------------------------------------------------- 112: packs NVE's list still names

    /// <summary>the mods' own logs go with the mods; CombatTweaksNG.log was called a stranger's.</summary>
    private static void ModLogs(string data)
    {
        var downloads = Path.Combine(data, "gta", "dl-logs");
        Directory.CreateDirectory(downloads);
        var ng = Path.Combine(downloads, "ng.zip");
        Zip(ng, ("CombatTweaksNG/CombatTweaksNG.asi", "ng asi"), ("CombatTweaksNG/CombatTweaksNG.ini", "[Menu]\nKey = F7\n"),
            ("CombatTweaksNG/NewPlugin.asi", "new asi"), ("CombatTweaksNG/Had.asi", "had asi"));
        var plan = PlanOf($$"""
        { "mods": [ { "id": "NgLogs", "modFolder": "NgLogs", "archive": { "localFileName": "ng.zip", "size": {{new FileInfo(ng).Length}} },
          "install": { "type": "files", "map": [ ["CombatTweaksNG/CombatTweaksNG.asi", "{gameRoot}/CombatTweaksNG.asi"], ["CombatTweaksNG/NewPlugin.asi", "{gameRoot}/NewPlugin.asi"], ["CombatTweaksNG/Had.asi", "{gameRoot}/Had.asi"] ] } } ] }
        """);
        var g = Game(data, "modlogs");
        File.WriteAllText(Path.Combine(g, "Had.log"), "the player's own, there before us");
        var r = GtaInstallService.InstallAsync(g, downloads, plan, None, CancellationToken.None).GetAwaiter().GetResult();
        if (r.Errors.Count > 0) T.Fail("114 setup", string.Join("; ", r.Errors));
        GtaInstallService.SetActive(g, GtaInstallService.BuildFunky, 0);
        // the game ran
        foreach (var n in new[] { "CombatTweaksNG.log", "NewPlugin.log", "asiloader.log", "HeapAdjuster.log" }) File.WriteAllText(Path.Combine(g, n), n);
        File.WriteAllText(Path.Combine(g, "notes.log"), "put in by the player later");
        var c = GtaInstallService.CleanGame(g);
        T.Is("114 clean game: only the player's own file is a stranger's", string.Join(", ", c.Foreign), "notes.log");
        T.True("114 the mods' logs went with the build (a known one and one of a plugin nobody listed)",
            Txt(g, "CombatTweaksNG.log") == "<none>" && Txt(g, "NewPlugin.log") == "<none>" && Txt(g, "_FunkyPlay/builds/funky/data/CombatTweaksNG.log") == "CombatTweaksNG.log");
        T.Is("114 a log that was there before us stays, though a plugin has its name", Txt(g, "Had.log"), "the player's own, there before us");
    }

    private static void NveKeep(string data)
    {
        var downloads = Path.Combine(data, "gta", "dl-nve");
        Directory.CreateDirectory(downloads);
        var cur = Path.Combine(downloads, "cur-nve.zip");
        Zip(cur, ("a.asi", "a"), ("car/dlc.rpf", "car pack"), ("ped/dlc.rpf", "ped pack"));
        var ng = Path.Combine(downloads, "ng.zip");
        Zip(ng, ("CombatTweaksNG/CombatTweaksNG.asi", "ng asi"), ("CombatTweaksNG/CombatTweaksNG.ini", "[Menu]\nKey = F7\n"));
        var plan = PlanOf($$"""
        { "mods": [ { "id": "CurNve", "modFolder": "CurNve", "archive": { "localFileName": "{{Path.GetFileName(cur)}}", "size": {{new FileInfo(cur).Length}} },
          "install": { "type": "files", "map": [ ["a.asi", "{gameRoot}/a.asi"], ["car/dlc.rpf", "{gameRoot}/mods/update/x64/dlcpacks/xcar/dlc.rpf"], ["ped/dlc.rpf", "{gameRoot}/mods/update/x64/dlcpacks/xped/dlc.rpf"] ] } } ] }
        """);
        var g = Game(data, "nvekeep");
        var dlclist = Path.Combine(g, "onigiri", "common", "data", "dlclist.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(dlclist)!);
        var nveText = "<SMandatoryPacksData>\n<Paths>\n\t\t<Item>dlcpacks:/NVE_update/</Item>\n\t\t<Item>dlcpacks:/xcar/</Item>\n</Paths>\n</SMandatoryPacksData>\n";
        File.WriteAllText(dlclist, nveText);
        var r0 = GtaInstallService.InstallAsync(g, downloads, plan, None, CancellationToken.None).GetAwaiter().GetResult();
        if (r0.Errors.Count > 0) T.Fail("112 setup", string.Join("; ", r0.Errors));
        var car = "mods/update/x64/dlcpacks/xcar/dlc.rpf";
        var ped = "mods/update/x64/dlcpacks/xped/dlc.rpf";

        var r = Sw(g, GtaInstallService.BuildFunky, () => NgPlan(downloads, ng), downloads);
        T.True("112 switch done", r.Done, string.Join("; ", r.Errors));
        T.Is("112 a pack NVE's list names stays in the game", Txt(g, car), "car pack");
        T.True("112 a pack it does not name goes with the build", Txt(g, ped) == "<none>" && Txt(g, "_FunkyPlay/builds/current/files/" + ped) == "ped pack");
        T.True("112 NVE's list untouched", File.ReadAllText(dlclist) == nveText);
        var kept = GtaInstallService.NveKept(g);
        T.True("112 journal: kept for NVE, whose build", kept.Count == 1 && kept[0].Build == GtaInstallService.BuildCurrent && kept[0].Rel == car.Replace('/', '\\'),
            string.Join(", ", kept));
        T.True("112 the build in the game is Funky's, not the kept pack's", GtaInstallService.ActiveBuild(g) == GtaInstallService.BuildFunky
            && GtaInstallService.BuildSize(g, GtaInstallService.BuildCurrent).Files >= 2);

        var back = Sw(g, GtaInstallService.BuildCurrent, () => null, downloads);
        T.True("112a back to current: both packs there, once", back.Done && Txt(g, car) == "car pack" && Txt(g, ped) == "ped pack"
            && !File.Exists(Path.Combine(g, "_FunkyPlay", "builds", "current", "files", car)), string.Join("; ", back.Errors));
        T.True("112a journal: no kept line left, the pack is the build's again", GtaInstallService.NveKept(g).Count == 0
            && Journal(g).Count(l => l.Equals("+ " + car.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase)) == 1);
        T.True("112a no backup of our own pack taken", !File.Exists(Path.Combine(g, "_FunkyPlay", "backup", car)));

        // the player took NVE away: at the next "Play" / switch the kept pack goes to its build (Simple Mods Loader loads
        // every pack in mods\update\x64\dlcpacks by itself, notes 24.11 -> it would turn up in Funky's modlist)
        Sw(g, GtaInstallService.BuildFunky, () => null, downloads);
        T.Is("112b kept again on the second switch", Txt(g, car), "car pack");
        File.Delete(dlclist);
        var moved = GtaInstallService.ReleaseNveKept(g);
        T.True("112b NVE gone: the pack went to its build", moved.Count == 1 && Txt(g, car) == "<none>"
            && Txt(g, "_FunkyPlay/builds/current/files/" + car) == "car pack" && GtaInstallService.NveKept(g).Count == 0);
        var b3 = Sw(g, GtaInstallService.BuildCurrent, () => null, downloads);
        T.True("112b and comes back with it", b3.Done && Txt(g, car) == "car pack");

        // NVE back but the line taken out by the player: nothing is kept
        File.WriteAllText(dlclist, nveText.Replace("\t\t<Item>dlcpacks:/xcar/</Item>\n", ""));
        Sw(g, GtaInstallService.BuildFunky, () => null, downloads);
        T.True("112c line taken out: the pack goes with its build", Txt(g, car) == "<none>" && GtaInstallService.NveKept(g).Count == 0);
        Sw(g, GtaInstallService.BuildCurrent, () => null, downloads);

        // "Restore clean game": the lines are named first; kept with NVE only when the player says so
        File.WriteAllText(dlclist, nveText);
        T.True("112d the line of our pack is named before the restore", GtaInstallService.NveLinesOfOurPacks(g).SequenceEqual(new[] { "<Item>dlcpacks:/xcar/</Item>" }),
            string.Join(", ", GtaInstallService.NveLinesOfOurPacks(g)));
        var keep = GtaInstallService.CleanGame(g, () => GtaInstallService.ExeVersion(g), keepNve: true);
        T.True("112d kept with NVE: the pack stays and is reported, not counted as foreign", Txt(g, car) == "car pack"
            && keep.KeptForNve!.SequenceEqual(new[] { "xcar" }) && !keep.Foreign.Any(f => f.Contains("xcar")), string.Join(", ", keep.Foreign));
        var b4 = Sw(g, GtaInstallService.BuildCurrent, () => null, downloads);
        T.True("112d the build comes back whole after that", b4.Done && Txt(g, car) == "car pack" && Txt(g, ped) == "ped pack" && GtaInstallService.NveKept(g).Count == 0);
        var all = GtaInstallService.CleanGame(g, () => GtaInstallService.ExeVersion(g));
        T.True("112e without keeping: the pack goes too, the game as before", Txt(g, car) == "<none>" && all.KeptForNve!.Count == 0
            && all.Foreign.Count == 0, string.Join(", ", all.Foreign));

        // a new build that has the same pack, installed while it is kept for the other one: laid once, no "game's original" of it
        var g2 = Game(data, "nvekeep2");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(g2, "onigiri", "common", "data", "dlclist.xml"))!);
        File.WriteAllText(Path.Combine(g2, "onigiri", "common", "data", "dlclist.xml"), nveText);
        GtaInstallService.InstallAsync(g2, downloads, plan, None, CancellationToken.None).GetAwaiter().GetResult();
        var sh = Sw(g2, GtaInstallService.BuildCustom, () => plan, downloads);
        T.True("112g same pack in the new build: laid once, no backup, not kept twice", sh.Done && Txt(g2, car) == "car pack"
            && !File.Exists(Path.Combine(g2, "_FunkyPlay", "backup", car)) && GtaInstallService.NveKept(g2).Count == 0
            && Journal(g2).Count(l => l.Equals("+ " + car.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase)) == 1, string.Join("; ", sh.Errors));

        // a game from before 0.1.27 (no note on commandline.txt): -forcewin32 next to the player's own line stays, and he is told
        var g3 = Game(data, "fw32");
        Directory.CreateDirectory(Path.Combine(g3, "_FunkyPlay"));
        File.WriteAllText(Path.Combine(g3, "DSOUND.dll"), "sml");
        File.WriteAllText(Path.Combine(g3, "_FunkyPlay", "installed.txt"), "+ DSOUND.dll\n");
        File.WriteAllText(Path.Combine(g3, "commandline.txt"), "-forcewin32\n-mine\n");
        var fw = GtaInstallService.CleanGame(g3, () => GtaInstallService.ExeVersion(g3));
        T.True("112h old -forcewin32 beside the player's line: left, and said", fw.ForceWin32Left
            && File.ReadAllText(Path.Combine(g3, "commandline.txt")).Contains("-forcewin32"));
        File.WriteAllText(Path.Combine(g, "commandline.txt"), "-mine\n");
        T.True("112h other games: not said", !GtaInstallService.CleanGame(g, () => GtaInstallService.ExeVersion(g)).ForceWin32Left);

        var line = GtaInstallService.PackOf(@"mods\update\x64\dlcpacks\xcar\dlc.rpf");
        T.True("112f pack names: only inside dlcpacks", line == "xcar" && GtaInstallService.PackOf(@"mods\update\x64\xcar.rpf") == null
            && GtaInstallService.PackOf(@"scripts\a.dll") == null);
    }
}
