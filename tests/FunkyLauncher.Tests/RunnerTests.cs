// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>the 2.51 modlist in its own tile. Its id, folders, choices, saves and archives stay;
/// Neon Nights 2.50 of a player is not touched.</summary>
internal static class RunnerTests
{
    public static void Run(string data)
    {
        // Support, a player's report: Neon Nights 0.1.12 stood in a folder that Runner Nights pointed to as well. The launcher took
        // it for Runner Nights installed (PLAY on game 2.51 with the 2.50 mods) and found none of its lists there
        {
            var wasCat = Catalog.Items.ToList();
            var wasLists = Addons.InstalledListsDir;
            try
            {
                Catalog.SetForTests(BuildChoiceTests.CatalogLists());
                var neon = Catalog.Find("neon-nights")!; var runner = Catalog.Find("neon-nights-251")!; var fo = Catalog.Find("fallout4")!;
                Directory.CreateDirectory(OnlineData.AddonsCache);
                foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), "neon-nights-251-*.json"))
                    File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
                var dir = Path.Combine(data, "shared-neon");
                Directory.CreateDirectory(Path.Combine(dir, ModlistRollback.ListsName));
                File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
                foreach (var k in new[] { "main", "order" }) File.WriteAllText(Path.Combine(dir, ModlistRollback.ListsName, $"neon-nights-{k}.json"), "{}");
                var s = new Settings();
                s.InstallDirs["neon-nights"] = dir; s.InstallDirs["neon-nights-251"] = dir; s.InstallDirs["fallout4"] = dir;
                s.MarkInstalled(neon, dir, "0.1.12", notify: false);
                Addons.InstalledListsDir = id => Catalog.Find(id) is { } il ? ModlistRollback.InstalledLists(s, il) : null;
                T.True("239 Neon Nights in the folder: Neon Nights is installed there", s.IsInstalled(neon) && s.InstalledVersion(neon) == "0.1.12");
                T.True("239a ...and Runner Nights pointed to the same folder is not (no PLAY, no version, no update)",
                    !s.IsInstalled(runner) && s.InstalledVersion(runner) == null && !s.NewerVersion(runner));
                T.True("239b ...nor a found folder to check and use, nor an install to continue", !s.FoundUnknown(runner) && !s.Interrupted(runner));
                T.True("239c the same for a modlist of another game pointed there", !s.IsInstalled(fo) && !s.FoundUnknown(fo));
                T.True("239d Runner Nights reads its own lists, not \"no list\" by Neon's folder", ModlistRollback.InstalledLists(s, runner) == null
                    && Addons.Base("neon-nights-251") != null && Addons.Order("neon-nights-251") != null);
                T.True("239e the folder is named as another modlist's: for Runner Nights and Fallout 4, not for Neon Nights",
                    Settings.OtherModlistIn(dir, runner.Id) && Settings.OtherModlistIn(dir, fo.Id) && !Settings.OtherModlistIn(dir, neon.Id));
                var rows = SystemCheck.RunAllAsync(s, runner, CancellationToken.None).GetAwaiter().GetResult();
                T.True("239i the install page says the folder does not fit and why (an error row: INSTALL does not start)",
                    rows.Any(r => r.State == FunkyLauncher.Services.CheckState.Error && r.Title == Loc.T("check.folder.bad") && r.Hint == Loc.T("inst.wj.overinstall")));
                var wasOf = Modlist.InstallDirOf;
                Modlist.InstallDirOf = x => s.InstallDir(x);
                try
                {
                    string said;
                    try { SystemCheck.EnsureGameReadyAndGetAsync(runner, CancellationToken.None).GetAwaiter().GetResult(); said = ""; }
                    catch (Exception e) { said = e.Message; }
                    T.Is("239j ...and an install started anyway stops before anything is written", said, Loc.T("inst.wj.overinstall"));
                }
                finally { Modlist.InstallDirOf = wasOf; }
                // a marker of an old launcher (no id in it) and one with an id the catalog does not know stay "installed", as before
                File.WriteAllText(Path.Combine(dir, Settings.MarkerName), "{}");
                T.True("239f a marker without an id counts for the modlist pointed there, as before", s.IsInstalled(runner) && s.IsInstalled(neon));
                File.WriteAllText(Path.Combine(dir, Settings.MarkerName), "{\"modlist\":\"some-old-name\",\"version\":\"1\"}");
                File.SetLastWriteTimeUtc(Path.Combine(dir, Settings.MarkerName), DateTime.UtcNow.AddSeconds(5));
                T.True("239g a marker with an id the catalog does not know too", s.IsInstalled(runner));
                // an install whose own lists folder lost this modlist's lists: the current lists, never "the server did not answer"
                var own = Path.Combine(data, "runner-own");
                Directory.CreateDirectory(Path.Combine(own, ModlistRollback.ListsName));
                File.WriteAllText(Path.Combine(own, "ModOrganizer.exe"), "");
                s.InstallDirs["neon-nights-251"] = own;
                s.MarkInstalled(runner, own, runner.Version, notify: false);
                T.True("239h an installed build whose lists folder has no lists of it reads the current ones",
                    s.IsInstalled(runner) && ModlistRollback.InstalledLists(s, runner) == null && Addons.Base("neon-nights-251") != null);
            }
            finally { Addons.InstalledListsDir = wasLists; Catalog.SetForTests(wasCat); }
        }
        // what a loader mod leaves in the game folder is cleaned only under the very name its loader files are listed by
        T.Is("240 every game-folder cleanup entry names a mod of the same modlist's loaders (else it is never cleaned)",
            string.Join(", ", BuildChoiceTests.CatalogLists().SelectMany(m => m.GameCleanup.Where(c => m.GameLoaders.All(l => l.Mod != c.Mod)).Select(c => m.Id + ": " + c.Mod)).Distinct()), "");
        // MO2's Cyberpunk plugin removes overwrite\r6\cache without checking it is there;
        // the launcher keeps an empty one for both Cyberpunk builds, on install and before every MO2 start; other games get none
        {
            foreach (var id in new[] { "neon-nights", "neon-nights-251", "fallout4" })
            {
                var m = BuildChoiceTests.CatalogLists().First(x => x.Id == id);
                var dir = Path.Combine(data, "r6cache-" + id);
                Directory.CreateDirectory(Path.Combine(dir, "overwrite"));
                Mo2Profile.EnsureCyberpunkCache(dir, m);
                var made = Directory.Exists(Path.Combine(dir, "overwrite", "r6", "cache"));
                T.True($"238 {id}: overwrite\\r6\\cache {(id == "fallout4" ? "is not made" : "is made")} before MO2 starts", made == (id != "fallout4"));
            }
            var nn = BuildChoiceTests.CatalogLists().First(x => x.Id == "neon-nights-251");
            var keep = Path.Combine(data, "r6cache-keep", "overwrite", "r6", "cache");
            Directory.CreateDirectory(keep);
            File.WriteAllText(Path.Combine(keep, "final.redscript"), "x");
            Mo2Profile.EnsureCyberpunkCache(Path.Combine(data, "r6cache-keep"), nn);
            T.True("238a a cache folder with files stays as it is", File.ReadAllText(Path.Combine(keep, "final.redscript")) == "x");
            Mo2Profile.EnsureCyberpunkCache(Path.Combine(data, "r6cache-none"), nn);
            T.True("238b no build folder: nothing is made", !Directory.Exists(Path.Combine(data, "r6cache-none")));
            var fresh = Path.Combine(data, "r6cache-fresh");
            Directory.CreateDirectory(fresh);
            Mo2Profile.WriteInstance(fresh, nn, Path.Combine(data, "game"));
            T.True("238c a fresh MO2 instance of Runner Nights has the empty folder", Directory.Exists(Path.Combine(fresh, "overwrite", "r6", "cache")));
        }
        // no foreign mod doubles our own: Footstep Sounds Fix 39753 left, FunkyFootsteps stays
        {
            var dir = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons");
            var main = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "neon-nights-251-main.json"))).RootElement;
            var order = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "neon-nights-251-order.json"))).RootElement;
            var folders = main.GetProperty("mods").EnumerateArray().Select(m => m.GetProperty("modFolder").GetString()!).ToList();
            T.True("228 Runner Nights: Footstep Sounds Fix (both parts) is not installed or shown, FunkyFootsteps is",
                !folders.Any(f => f.StartsWith("Footstep Sounds Fix")) && folders.Any(f => f.StartsWith("FunkyFootsteps"))
                && !main.GetRawText().Contains("39753"));
            var dropped = order.GetProperty("dropped").EnumerateArray().Select(x => x.GetString()!).ToList();
            T.True("228a ...and an installed build switches it off on Update (both folders are in \"dropped\", none in the order)",
                dropped.Contains("Footstep Sounds Fix (2.51) 1.0.0 (2.51 15.12)") && dropped.Contains("Footstep Sounds Fix - Plugin (2.51) 1.0.1 (2.51 15.12)")
                && !order.GetProperty("modlist").EnumerateArray().Any(x => x.GetString()!.StartsWith("Footstep Sounds Fix")));
            T.True("228b ...nothing depends on it", !main.GetProperty("mods").EnumerateArray().Any(m => m.TryGetProperty("dependsOn", out var d) && d.GetRawText().Contains("Footstep Sounds Fix")));
            T.Is("228c Runner Nights is 0.1.18 (0.1.17: Limited HUD off by default; 0.1.18: no Dodging Fix; 0.1.19: Funky's build without Talia), so an installed build gets Update", BuildChoiceTests.CatalogLists().First(x => x.Id == "neon-nights-251").Version, "0.1.19");
        }
        // the author hid Dodging Fix 17923 on Nexus; NPC Actions Fixes of the same author is in both builds
        foreach (var id in new[] { "neon-nights", "neon-nights-251" })
        {
            string Text(string kind) => File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", $"{id}-{kind}.json"));
            var order = System.Text.Json.JsonDocument.Parse(Text("order")).RootElement;
            bool In(string list) => order.GetProperty(list).EnumerateArray().Any(x => x.GetString() == "Dodging Fix");
            T.True($"228d {id}: Dodging Fix is not downloaded or shown, an installed build switches it off", !Text("main").Contains("Dodging Fix") && !Text("main").Contains("/17923")
                && !Text("about").Contains("\"Dodging Fix\"") && In("dropped") && !In("modlist"));
            T.True($"228e {id}: NPC Actions Fixes is there and on", Text("main").Contains("Stab - NPC Actions Fixes 16720") && !order.GetProperty("modlistOff").GetRawText().Contains("NPC Actions Fixes"));
            T.True($"228f {id}: \"Last update\" tells it in both languages", BuildChoiceTests.CatalogLists().First(x => x.Id == id) is { LastUpdate.Text: { } said } && new[] { "ru", "en" }.All(l => { Loc.Set(l); return said.ToString().Contains("Dodging Fix"); }));
            Loc.Set("ru");
        }
        // FunkyCallCar 1.1.0, our Russian Stock Market, NightShift, WORLD EVENTS;
        // 2.50 gets Stock Market RU only. The translations are ours, bundled, Russian version only, above their mods.
        {
            var dir = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons");
            System.Text.Json.JsonElement J(string f) => System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, f))).RootElement;
            const string car = "FunkyCallCar 1.2.0 (FunkyPlay 22.12)", sm = "Stock Market RU (FunkyPlay 22.12)", ns = "NightShift RU (FunkyPlay 22.12)", we = "WORLD EVENTS RU (FunkyPlay 22.12)";
            var auth = new Dictionary<string, string> { [sm] = "Stock Market and News System 6319 1.4 (11.12)", [ns] = "NightShift - A Merc's Life (Infinite Gigs) 39914 0.97 (upd 22.12b)", [we] = "WORLD EVENTS V0.6.5 40937 5 (upd 22.12)" };
            var files = new Dictionary<string, string[]>
            {
                ["FunkyStability 0.3.0 (FunkyPlay 22.12)"] = new[] { "r6/tweaks/FunkyStability/FunkyStability.yaml", "README.txt" },
                [car] = new[] { "r6/scripts/FunkyCallCar/FunkyCallCar.reds", "r6/scripts/FunkyCallCar/FunkyCallCarText.reds", "README.txt" },
                [sm] = new[] { "bin/x64/plugins/cyber_engine_tweaks/mods/stocks/localization/ru-ru.lua", "bin/x64/plugins/cyber_engine_tweaks/mods/stocks/localization/news/ru-ru.json" },
                [ns] = new[] { "r6/storages/NightShift/lang_ru.json", "r6/storages/NightShift/base_data.ru.json", "r6/storages/NightShift/pack_base.ru.json" },
                [we] = new[] { "r6/tweaks/WorldEvents/lang/ru-ru.yaml" },
            };
            foreach (var (id, mods) in new[] { ("neon-nights-251", new[] { car, sm, ns, we, "FunkyStability 0.3.0 (FunkyPlay 22.12)" }), ("neon-nights", new[] { sm }) })
            {
                var main = J(id + "-main.json").GetRawText(); var ru = J(id + "-ru.json"); var order = J(id + "-order.json"); var about = J(id + "-about.json").GetProperty("mods");
                var ml = order.GetProperty("modlist").EnumerateArray().Select(x => x.GetString()!).ToList();
                using var z = System.IO.Compression.ZipFile.OpenRead(Path.Combine(dir, "files", id, "own.zip"));
                var names = z.Entries.Select(e => e.FullName).ToHashSet();
                foreach (var m in mods)
                {
                    T.True($"229 {id} {m}: its files are in our files, no meta.ini", files[m].All(f => names.Contains($"mods/{m}/{f}")) && !names.Contains($"mods/{m}/meta.ini"));
                    T.True($"229a {id} {m}: its launcher text says what it is and who made it", about.TryGetProperty(m, out var a) && a.GetProperty("author").GetString() == "FunkyPlay"
                        && (m == car || m.StartsWith("FunkyStability") || (a.GetProperty("ru").GetString()!.Contains("с помощью ИИ") && a.GetProperty("en").GetString()!.Contains("help of AI") && a.GetProperty("ru").GetString()!.Contains("nexusmods.com/cyberpunk2077/mods/"))));
                    if (m == car || m.StartsWith("FunkyStability")) continue;
                    var e = ru.GetProperty("mods").EnumerateArray().FirstOrDefault(x => x.GetProperty("modFolder").GetString() == m);
                    T.True($"229b {id} {m}: in the Russian pack only, bundled, follows its mod, above it in the order", e.ValueKind == System.Text.Json.JsonValueKind.Object
                        && e.GetProperty("install").GetProperty("type").GetString() == "bundled" && e.GetProperty("forMod")[0].GetString() == auth[m]
                        && e.GetProperty("modlist").GetProperty("insertAbove").GetString() == auth[m] && !main.Contains(m)
                        && ml.IndexOf(m) >= 0 && ml.IndexOf(m) == ml.IndexOf(auth[m]) - 1);
                }
                T.True($"229c {id}: no 'written from scratch' in what players get", !names.Where(n => n.EndsWith("README.txt")).Any(n =>
                    new StreamReader(z.GetEntry(n)!.Open()).ReadToEnd().Contains("с нуля")));
            }
            var o251 = J("neon-nights-251-order.json");
            T.True("229d Runner: FunkyCallCar 1.0.0 and 1.1.0 are switched off on Update and not laid any more", new[] { "FunkyCallCar 1.0.0 (FunkyPlay 13.12)", "FunkyCallCar 1.1.0 (FunkyPlay 22.12)" }.All(f => o251.GetProperty("dropped").EnumerateArray().Any(x => x.GetString() == f))
                && !o251.GetProperty("modlist").EnumerateArray().Any(x => x.GetString() == "FunkyCallCar 1.0.0 (FunkyPlay 13.12)") && !J("neon-nights-251-main.json").GetRawText().Contains("FunkyCallCar 1.0.0"));
            T.True("229e 2.50: only Stock Market RU is new (no FunkyCallCar, NightShift RU, WORLD EVENTS RU)", !File.ReadAllText(Path.Combine(dir, "neon-nights-ru.json")).Contains(ns)
                && !File.ReadAllText(Path.Combine(dir, "neon-nights-ru.json")).Contains(we) && !File.ReadAllText(Path.Combine(dir, "neon-nights-main.json")).Contains(car));
            T.Is("229f Neon Nights 2.50 is 0.1.15 (0.1.14: Limited HUD off by default; 0.1.15: translations follow their mods, no Dodging Fix), so an installed build gets Update", BuildChoiceTests.CatalogLists().First(x => x.Id == "neon-nights").Version, "0.1.15");
        }
        // (the comparison, items 72 and 159): nothing checked them
        foreach (var id in new[] { "neon-nights", "neon-nights-251" })
        {
            var nn = BuildChoiceTests.CatalogLists().First(x => x.Id == id);
            var game = Path.Combine(data, "voice-in-game-" + id);
            foreach (var f in new[] { "archive/pc/mod/Rus_Dub_by_DreamVoice_v5.3.1.archive", "archive/pc/mod/Rus_Dub_by_DreamVoice_v5.3.1.archive.xl", "bin/x64/version.dll" })
            { var to = Path.Combine(game, f); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.WriteAllText(to, "x"); }
            T.True($"227 {id}: a copy of DreamVoice in the game folder is named as a mod of another source, our own loader is not",
                GameLoaders.ForeignMods(nn, game).Any(x => x.Contains("DreamVoice")) && !GameLoaders.ForeignMods(nn, game).Any(x => x.EndsWith("version.dll")), string.Join(", ", GameLoaders.ForeignMods(nn, game)));
            T.True($"227a {id}: ...only named, the files stay", File.Exists(Path.Combine(game, "archive/pc/mod/Rus_Dub_by_DreamVoice_v5.3.1.archive")));
            T.True($"227b {id}: install, reinstall, update and Verify go through our installer, not Wabbajack's (it would erase the player's mods)", Mo2Profile.IsNexusList(nn));
            T.Is($"227c {id}: one size on the tile", nn.SizeText, id == "neon-nights" ? "37" : "40");
            Held.DeleteDir(game, true);
        }
        Loc.Set("ru");
        var was = Catalog.Items;
        var root = Path.Combine(data, "runner");
        if (Directory.Exists(root)) FunkyLauncher.Tests.Held.DeleteDir(root, true);
        Directory.CreateDirectory(root);
        try
        {
            Catalog.SetForTests(BuildChoiceTests.CatalogLists());
            var neon = Catalog.Find("neon-nights")!; var runner = Catalog.Find("neon-nights-251")!;
            T.Is("217 the names, the ids stay", $"{neon.Id}={neon.Name}, {runner.Id}={runner.Name}", "neon-nights=Neon Nights, neon-nights-251=Runner Nights");
            T.True("217a two tiles, no switch inside", Catalog.Tiles.Contains(neon) && Catalog.Tiles.Contains(runner) && !Variants.Has(neon) && !Variants.Has(runner));
            T.True("217b nothing of the game's names in the title", !new[] { "cyberpunk", "edgerunner", "2077", "cd projekt" }.Any(x => runner.Title.Contains(x, StringComparison.OrdinalIgnoreCase)));
            foreach (var lang in new[] { "ru", "en" })
            {
                Loc.Set(lang);
                T.True($"217c {lang}: the \"unofficial\" line is the last one of the description", runner.Details.ToString().TrimEnd().Split('\n')[^1] == (lang == "ru" ? "Неофициальный фанатский проект." : "Unofficial fan project."));
            }
            Loc.Set("ru");
            T.Is("217d the line under the game's name", Variants.TileSub(neon) + " | " + Variants.TileSub(runner), "Neon Nights · 2.5 | Runner Nights · 2.51");
            T.Is("217v in the Library the two stand next to each other", Catalog.Tiles.SkipWhile(m => m != neon).Skip(1).First().Id, runner.Id);

            var s = new Settings();
            Variants.Seen(neon, "2.51");
            T.Is("217e game 2.51 found: each tile still stands for its own modlist", Variants.Resolve(s, neon).Id + "," + Variants.Resolve(s, runner).Id, "neon-nights,neon-nights-251");
            string Dir(string n) { var d = Path.Combine(root, n); Directory.CreateDirectory(d); return d; }
            void Put(Settings st, Modlist m, string n) { var d = Dir(n); File.WriteAllText(Path.Combine(d, "ModOrganizer.exe"), ""); st.SetInstallDir(m, d); st.MarkInstalled(m, d, "1.0", notify: false); }

            // Neon 2.50 installed, the game became 2.51: Runner Nights is offered by its name, Neon stays as it is
            var has = new Settings { SelectedId = "neon-nights" }; Put(has, neon, "neon"); has.VariantChoice["neon-nights"] = "neon-nights";
            Variants.AfterSplit(has);
            T.Is("217f Neon Nights installed: still opened, installed, in its folder", $"{has.SelectedId} {has.IsInstalled(neon)} {has.InstallDir(neon)}", $"neon-nights True {Path.Combine(root, "neon")}");
            T.Is("217g the game is 2.51 now: the other modlist is offered by name", Variants.SwitchTo(has, neon)?.Id + " | " + Variants.TileLine(runner) + " | " + Variants.GoText(runner), "neon-nights-251 | Игра 2.51: есть Runner Nights | Открыть «Runner Nights»");
            T.True("217h the text of the question names it too", Variants.Say("variant.switch.text", runner, "2.51", Variants.Label(runner), "2.5").Contains("есть сборка «Runner Nights»"));
            Variants.Pick(has, runner);
            T.True("217i \"yes\": Runner Nights is opened, Neon Nights stays installed", has.SelectedId == "neon-nights-251" && has.IsInstalled(neon));
            // "The game was updated" gives one piece of advice: the other modlist when there is one, "wait" when there is none
            foreach (var lg in new[] { "ru", "en" })
            {
                var lgWas = Loc.Lang; Loc.Set(lg);
                try
                {
                    var withOther = SystemCheck.UpdatedText(neon, "2.51"); var none = SystemCheck.UpdatedText(neon, "9.99");
                    T.True($"217j1 {lg}: game updated, a modlist for it exists: it is named, no \"wait\"", withOther.Contains(Loc.F("play.version.other", "Runner Nights")) && !withOther.Contains(Loc.T("play.version.wait")));
                    T.True($"217j2 {lg}: game updated, no modlist for it: only \"wait\"", none.Contains(Loc.T("play.version.wait")) && !none.Contains("Runner Nights"));
                    T.True($"217j3 {lg}: the tip about auto-update and the question stay in both", new[] { withOther, none }.All(x => x.Contains(lg == "ru" ? "выключи автообновление" : "turn off automatic updates") && x.Contains(lg == "ru" ? "Всё равно запустить?" : "Launch anyway?") && x.Contains("2.5")));
                    T.True($"217j4 {lg}: the \"wait\" sentence is inside the text it is cut from", Loc.T("play.version.text").Contains(Loc.T("play.version.wait")));
                }
                finally { Loc.Set(lgWas); }
            }
            T.True("217j the wrong game version: the hint sends to the Library", SystemCheck.OtherHint(neon, "2.51", runner).Contains("Runner Nights") && SystemCheck.OtherHint(neon, "2.51", runner).Contains("Библиотек"));

            // a player of the 2.51 beta: the shared tile stood for it
            var beta = new Settings { SelectedId = "neon-nights" }; Put(beta, runner, "beta");
            Variants.AfterSplit(beta);
            T.True("217k the 2.51 beta installed, the shared tile open: Runner Nights is open now, installed, in its old folder",
                beta.SelectedId == "neon-nights-251" && beta.IsInstalled(runner) && beta.InstallDir(runner) == Path.Combine(root, "beta"));
            beta.SelectedId = "neon-nights"; Variants.AfterSplit(beta);
            T.Is("217l only once: Neon Nights opened by the player himself later stays open", beta.SelectedId, "neon-nights");
            var picked = new Settings { SelectedId = "neon-nights" }; picked.VariantChoice["neon-nights"] = "neon-nights-251";
            Variants.AfterSplit(picked);
            T.True("217m 2.51 picked in the old tile, nothing installed: Runner Nights open, the old pick forgotten", picked.SelectedId == "neon-nights-251" && picked.VariantChoice.Count == 0);

            // the folder: a new default, the old one stays the modlist's when it is on disk
            var f = new Modlist { Id = "x", DefaultInstallDir = Path.Combine(root, "new"), FormerInstallDirs = { Path.Combine(root, "old") } };
            var fresh = new Settings();
            T.Is("217n a new player: the new folder", fresh.InstallDir(f), f.DefaultInstallDir);
            Dir("old");
            T.Is("217o the old default folder is on disk: it stays", fresh.InstallDir(f), Path.Combine(root, "old"));

            has.DownloadDirs["neon-nights"] = Dir("dl"); has.DownloadDirs.Remove("neon-nights-251");
            T.True("217q the downloaded archives are shared as before", has.DownloadsDir(runner) == Path.Combine(root, "dl") && has.SharedDownloads(runner));
            T.Is("217r the game copy picked for one is the copy of the other", neon.FamilyId, runner.FamilyId);

            // saves: the cloud copies made under the old name
            var b = Services.Build.BuildData.Current; var cloud = b.CloudFolder;
            try
            {
                b.CloudFolder = Dir("cloud");
                foreach (var (t, n) in new[] { ("NEON NIGHTS 2.51", "a"), ("RUNNER NIGHTS", "b"), ("NEON NIGHTS", "c") })
                {
                    var d = Path.Combine(b.CloudFolder, Services.Build.CloudSaves.SubFolder, t); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, n + ".zip"), "");
                }
                T.Is("217s the saves' cloud copies under the old name are there, Neon's are not mixed in", string.Join(",", Services.Build.CloudSaves.Copies(runner.Title, runner.FormerTitles).Select(x => x.Name).Order()), "a.zip,b.zip");
            }
            finally { b.CloudFolder = cloud; }

            // the old "Full graphics / Lightweight" and "Standard / High / Ultra" row is gone
            var old = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"GraphicsChosen\":[\"neon-nights\",\"fallout4\"],\"Addons\":{\"neon-nights-heavy\":{\"On\":false},\"neon-nights-high\":{\"On\":true}}}")!;
            T.True("219 a graphics choice saved by an older launcher is read without an error", old.GraphicsChosen.Contains("neon-nights") && !old.Addons["neon-nights-heavy"].On && old.Addons["neon-nights-high"].On);
            T.Is("219a every modlist that had the row has the cards instead", string.Join(",", BuildChoiceTests.CatalogLists().Where(m => m.Installer != "gta" && Addons.Extras(m.Id).Any(x => x.Kind is "high" or "heavy") && !ModChoices.HasChoice(m)).Select(m => m.Id)), "");
            T.True("219b its texts are gone", Loc.T("gfx.title") == "gfx.title" && Loc.T("gfx3.title") == "gfx3.title");

            T.True("217t its own pictures, Neon's stay", Views.Covers.Tile(runner, runner.Banner) == "res:/Assets/tile-runner-nights.jpg" && Views.Covers.Header(runner, runner.Banner) == "res:/Assets/header-runner-nights.jpg"
                && Views.Covers.Tile(neon, neon.Banner) == "res:/Assets/tile-neon-nights.jpg" && Views.Covers.Header(neon, neon.Banner) == "res:/Assets/header-neon-nights.jpg");
            T.True("217u support sees the right name", SupportChat.Label(new Settings(), runner).Contains("RUNNER NIGHTS"), SupportChat.Label(new Settings(), runner));
        }
        finally { Variants.Seen(Catalog.Find("neon-nights")!, ""); Catalog.SetForTests(was); }
    }
}
