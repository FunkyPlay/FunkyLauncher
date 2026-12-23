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
        PackEntry();
        Install(data);
        BattlEye(data);
        Switch(data);
        Interrupted(data);
        GameUpdate(data);
        Checks(data);
        Clean(data);
        Saves(data);
        Custom();
        NveKeep(data);
        ModLogs(data);
        MergeOwn(data);
        FirstRunRetry(data);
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
        try
        {
            int Play(string? state, bool makeCache)
            {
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
        }
        finally { GtaFirstRun.CrashContextForTests = null; Held.DeleteDir(game, true); }
    }

    private static string MainPackText() => File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "gta5v2-main.json"));

    private static void PackEntry()
    {
        var main = GtaInstallService.ParsePack(MainPackText())!;
        var ct = main.Mods.Where(m => m.Id == "Combat Tweaks Evolved").ToList();
        T.Is("109 one Combat Tweaks entry in the main pack", ct.Count, 1);
        var x = ct[0];
        T.Is("109a NG file from Nexus", x.Nexus.FileId, 3819);
        T.Is("109a sha of the NG archive", x.Archive.Sha256, "fd9459599112197322274b4d3a90a7b596761830a5d22c2ad74770bef27b5f6e");
        T.True("109a only the NG files are laid down", x.Install.Map.All(p => p[1].Contains("CombatTweaksNG")) && x.Install.Map.Count == 2);
        T.True("109a 1.2 files are retired", x.Retire.Contains("{gameRoot}/combat_tweaks.asi") && x.Retire.Contains("{gameRoot}/combat_tweaks.ini"));
        T.True("109a menu key moved only from the author's F7", x.IniOnce && x.IniIf["CombatTweaksNG.ini"]["Menu"]["Key"] == "F7>0xDE");
        T.True("109a English note without Russian", !x.SettingsNote.En.Any(c => c is >= 'А' and <= 'я'));
        T.True("109a no other mod lays down combat_tweaks", !main.Mods.Any(m => m.Install.Map.Any(p => p.Count > 1 && p[1].Contains("combat_tweaks", StringComparison.OrdinalIgnoreCase))));
    }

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
        var text = MainPackText();
        var main = GtaInstallService.ParsePack(text)!;
        var ng = main.Mods.First(m => m.Id == "Combat Tweaks Evolved");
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
            var packs = new[] { "gta5v2-main.json", "gta5v2-high.json", "gta5v2-heavy.json", "gta5v2-custom.json" }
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
        var d = GtaInstallService.ParseCustom(File.ReadAllText(Path.Combine(root, "gta5v2-custom.json")))!;
        var packs = new[] { "main", "high", "heavy" }.Select(k => GtaInstallService.ParsePack(File.ReadAllText(Path.Combine(root, $"gta5v2-{k}.json")))!).ToList();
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
        T.Is("111d Swap Main Ride .ini follows Swap Main Ride", S("Swap Main Ride .ini", none, false), GtaInstallService.CustomState.Auto);
        var swap = all.First(x => GtaInstallService.Named(x, "Swap Main Ride"));
        T.True("111d on with it, off with it", In("Swap Main Ride .ini", none, false) == In("Swap Main Ride", none, false)
            && !In("Swap Main Ride .ini", new Dictionary<string, bool> { [swap.Id] = false }, false));
        T.True("111e NVE off by default, marked manual", S(GtaInstallService.NveName, none, false) == GtaInstallService.CustomState.Off
            && GtaInstallService.CustomRows(d, none, false, packs, about).First(r => GtaInstallService.Named(r.Mod, GtaInstallService.NveName)).Manual);
        T.True("111e with NVE in the game NVE counts as there", S(GtaInstallService.NveName, none, true) == GtaInstallService.CustomState.Core);
        var lsp = all.FirstOrDefault(x => GtaInstallService.Named(x, "LSPatrol"));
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
            T.Is($"111j nve={nve}: Swap Main Ride is one row", rows.Count(r => !r.Hidden && r.Mod.Id.StartsWith("Swap Main Ride")), 1);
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
        var swapOn = new Dictionary<string, bool> { [swap.Id] = true };
        T.True("111j Swap Main Ride on: its .ini goes with it", In("Swap Main Ride .ini", swapOn, false) && In("Swap Main Ride", swapOn, false));
        T.True("111j Swap Main Ride off: its .ini stays out", !In("Swap Main Ride .ini", none, false));
        var fumes = all.FirstOrDefault(x => GtaInstallService.Named(x, "Fumes"));
        T.True("111k Fumes without Bare Minimum does not go in", fumes != null && !In("Fumes", new Dictionary<string, bool> { [fumes.Id] = true }, false));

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
