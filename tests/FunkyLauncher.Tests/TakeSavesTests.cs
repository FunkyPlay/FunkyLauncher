// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>the saves of the build the player had, copied into the one installed beside it. With the real
/// catalog entries; folders of the test only.</summary>
internal static class TakeSavesTests
{
    public static void Run(string data)
    {
        var root = Path.Combine(data, "takesaves");
        if (Directory.Exists(root)) Held.DeleteDir(root, true);
        var wasDir = Modlist.InstallDirOf; var wasRunning = TakeSaves.Running;
        TakeSaves.Running = _ => false;
        void Put(string dir, string rel, string text) { var f = Path.Combine(dir, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); }
        string All(string dir, bool dates = false) => !Directory.Exists(dir) ? "" : string.Join(", ", Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/') + "=" + File.ReadAllText(f) + (dates ? File.GetLastWriteTimeUtc(f).Ticks.ToString() : "")));
        try
        {
            foreach (var (id, ext, more) in new[] { ("starfield", ".sfs", ".sfse"), ("fallout4", ".fos", ".f4se"), ("neon-nights-251", "", "") })
            {
                var m = BuildChoiceTests.CatalogLists().First(x => x.Id == id);
                var cyber = id == "neon-nights-251";
                var cur = Path.Combine(root, id, "old"); var side = Path.Combine(root, id, "new");
                foreach (var d in new[] { cur, side })
                {
                    Put(d, "ModOrganizer.exe", ""); Put(d, Settings.MarkerName, "{}");
                    Put(d, Path.Combine("profiles", m.Mo2Profile, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
                }
                var from = Path.Combine(cur, "profiles", m.Mo2Profile, "saves"); var to = Path.Combine(side, "profiles", m.Mo2Profile, "saves");
                void Save(string dir, string name, string text) { if (cyber) { Put(dir, name + "/sav.dat", text); Put(dir, name + "/metadata.9.json", text); } else { Put(dir, name + ext, text); if (more.Length > 0) Put(dir, name + more, text); } }
                string Read(string dir, string name) => File.ReadAllText(Path.Combine(dir, cyber ? name + "/sav.dat" : name + ext));
                var s = new Settings(); Modlist.InstallDirOf = x => s.InstallDir(x);
                s.InstallDirs[id] = cur;
                T.True($"225 {id}: nothing is offered while \"Current\" is in use", TakeSaves.For(s, m) == null);
                s.InstallDirs[id] = side; s.ActiveBuild[id] = SeparateBuild.Funky; s.BuildDirs[id] = new() { [SeparateBuild.Current] = cur };
                T.True($"225a {id}: the old build has no saves: nothing is offered", TakeSaves.For(s, m) == null);

                Save(from, "Save1", "one"); Save(from, "Save2", "two"); Save(from, "Autosave1", "old auto");
                foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(f, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc));
                Save(to, "Autosave1", "new auto");
                var before = All(from, true);
                var o = TakeSaves.For(s, m)!;
                T.Is($"225b {id}: two saves to take, one with the same name", o.Kind + "|" + string.Join(",", o.New.Order()) + "|" + string.Join(",", o.Same), "current|Save1,Save2|Autosave1");
                TakeSaves.Running = _ => true;
                var held = false; var untouched = All(to, true);
                try { TakeSaves.Copy(s, m, o, replace: true); } catch (PlayerError) { held = true; }
                TakeSaves.Running = _ => false;
                T.True($"225o {id}: the game is running: nothing is copied or replaced", held && All(to, true) == untouched);
                var r = TakeSaves.Copy(s, m, o, replace: false);
                T.Is($"225c {id}: copied, the player's own of the same name kept", $"{r.Copied}|{r.Failed.Count}|{Read(to, "Save1")}|{Read(to, "Save2")}|{Read(to, "Autosave1")}", "2|0|one|two|new auto");
                T.Is($"225d {id}: the original saves are not touched (contents and dates)", All(from, true), before);
                T.True($"225e {id}: the date of a save stays, nothing is offered again", File.GetLastWriteTimeUtc(Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).First(f => f.Contains("Save1") && !f.Contains("Auto"))).Year == 2026
                    && File.GetLastWriteTimeUtc(Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).First(f => f.Contains("Save1") && !f.Contains("Auto"))).Day == 1 && TakeSaves.For(s, m) == null);

                // replaced only on his word, and the replaced one is set aside
                Save(from, "Save3", "three");
                var o2 = TakeSaves.For(s, m)!;
                TakeSaves.Copy(s, m, o2, replace: true);
                var aside = SaveKeeper.SetAsideRootOf(side);
                T.Is($"225f {id}: replaced when the player says so, the replaced one set aside", Read(to, "Autosave1") + "|" + (Directory.Exists(aside) && Directory.EnumerateFiles(aside, "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f) == "new auto")), "old auto|True");

                // the old build played again after the copy: the same name, newer there: offered, replaced only when asked; older there: not
                void Date(string dir, string name, int day) { foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Where(f => Path.GetRelativePath(dir, f).StartsWith(name))) File.SetLastWriteTimeUtc(f, new DateTime(2026, 12, day, 10, 0, 0, DateTimeKind.Utc)); }
                Save(from, "Autosave1", "tidied ship"); Date(from, "Autosave1", 10); Date(to, "Autosave1", 5);
                var o3 = TakeSaves.For(s, m);
                T.Is($"225k {id}: played on in the old build: offered again", $"{o3?.New.Count}|{o3?.Newer}|{string.Join(",", o3?.Same ?? [])}", "0|1|Autosave1");
                TakeSaves.Copy(s, m, o3!, replace: false);
                T.Is($"225l {id}: not without his word", Read(to, "Autosave1"), "old auto");
                var half = Path.Combine(Directory.EnumerateDirectories(to).FirstOrDefault() ?? to, "SAV.DAT.FL-PART.tmp"); File.WriteAllText(half, "half");
                TakeSaves.Copy(s, m, o3!, replace: true);
                T.True($"225l2 {id}: our own half-copied file is not set aside as a save", !Directory.EnumerateFiles(aside, "*", SearchOption.AllDirectories).Any(f => f.Contains("fl-part", StringComparison.OrdinalIgnoreCase)));
                File.Delete(half);
                T.Is($"225m {id}: with it the newer one is here", Read(to, "Autosave1"), "tidied ship");
                Save(to, "Autosave1", "played here"); Date(to, "Autosave1", 15);
                T.True($"225n {id}: played on in the new build: nothing is offered over it", TakeSaves.For(s, m) == null);

                // one save cannot be read: named, nothing of it left behind, the others are there
                Save(from, "Save4", "four"); Save(from, "Save5", "five");
                var lockFile = Path.Combine(from, cyber ? "Save4/metadata.9.json" : "Save4" + (more.Length > 0 ? more : ext));
                TakeSaves.Result bad;
                using (new FileStream(lockFile, FileMode.Open, FileAccess.Read, FileShare.None)) bad = TakeSaves.Copy(s, m, TakeSaves.For(s, m)!, replace: false);
                T.Is($"225g {id}: the one that was not copied is named, the other is in place", $"{bad.Copied}|{string.Join(",", bad.Failed)}|{Read(to, "Save5")}", "1|Save4|five");
                T.True($"225h {id}: nothing of the failed one is left", !Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).Any(f => f.Contains("Save4") || f.EndsWith(".fl-part")));
                var (text, isBad) = Views.TakeSavesCard.Outcome(bad);
                T.True($"225i {id}: the player reads which one and why", isBad && text.Contains("Save4") && bad.Reason.Length > 0, text);
                var again = TakeSaves.Copy(s, m, TakeSaves.For(s, m)!, replace: false);
                T.Is($"225j {id}: pressed again: the rest is copied", again.Copied + "|" + Read(to, "Save4"), "1|four");
            }
            // the player's game was kept in another profile of the old build
            {
                var m = BuildChoiceTests.CatalogLists().First(x => x.Id == "fallout4");
                var cur = Path.Combine(root, "other", "old");
                Put(cur, Path.Combine("profiles", "Mine", "saves", "Save1.fos"), "mine");
                T.Is("226 saves only in another profile of the old build: that one", Path.GetRelativePath(cur, TakeSaves.FolderOf(m, cur, true)!), Path.Combine("profiles", "Mine", "saves"));
                Put(cur, Path.Combine("profiles", "FunkyPlay", "saves", "Save9.fos"), "ours"); Put(cur, "ModOrganizer.ini", "[General]\nselected_profile=@ByteArray(Mine)\n");
                T.Is("226d both have saves: the profile the install was last opened with", Path.GetRelativePath(cur, TakeSaves.FolderOf(m, cur, true)!), Path.Combine("profiles", "Mine", "saves"));
                T.Is("226a the new build: always its own profile", Path.GetRelativePath(cur, TakeSaves.FolderOf(m, cur, false)!), Path.Combine("profiles", m.Mo2Profile, "saves"));
                var nn = BuildChoiceTests.CatalogLists().First(x => x.Id == "neon-nights");
                T.True("226b Neon Nights: the saves are common to every build, nothing to copy", TakeSaves.FolderOf(nn, cur, true) == null);
                T.Is("226c names", string.Join("|", new[] { "Save1.fos", "Save1.f4se", "Save1.fos.bak", @"AutoSave-4\sav.dat", "user.gls" }.Select(TakeSaves.NameOf)), "Save1|Save1|Save1|AutoSave-4|user");
            }
        }
        finally { TakeSaves.Running = wasRunning; Modlist.InstallDirOf = wasDir; if (Directory.Exists(root)) Held.DeleteDir(root, true); }
    }
}
