// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// our folders made on the player's PC — the 18+ clothes built by BodySlide, the old body textures and the
// LooksMenu setting copied from the player's own files. A stand-in runs instead of BodySlide.exe: no real BodySlide is started.
// The check against a real BodySlide sample (FL_BODYSLIDE_SAMPLE) only reads it (never written), skipped without it.
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

public static class OnPcTests
{
    // the BodySlide sample of a real install: FL_BODYSLIDE_SAMPLE=<its Data\Tools\BodySlide> (read only); the check is skipped without it
    private static readonly string Sample = Environment.GetEnvironmentVariable("FL_BODYSLIDE_SAMPLE") ?? "";
    private const string Body = @"Meshes\Actors\Character\CharacterAssets\FemaleBody";

    private static string Sorted(string? list) => string.Join(",", (list ?? "").Split(',').Order(StringComparer.Ordinal));

    private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    public static void Run(string data)
    {
        var m = new Modlist { Id = "obs", Game = "Fallout 4", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "obs") };
        var st = new Settings();
        st.InstallDirs["obs"] = m.DefaultInstallDir; st.DownloadDirs["obs"] = Path.Combine(data, "obs-downloads");
        var install = m.DefaultInstallDir;
        if (Directory.Exists(install)) FunkyLauncher.Tests.Held.DeleteDir(install, true);
        var mods = Path.Combine(install, "mods");
        string Dir(params string[] p) { var d = Path.Combine(new[] { mods }.Concat(p).ToArray()); Directory.CreateDirectory(d); return d; }

        // the player's own files: BodySlide, CBBE with two sets writing the body, Vtaw's sets, LooksMenu's ini
        var tool = Dir("BodySlide and Outfit Studio", "Tools", "BodySlide");
        File.WriteAllBytes(Path.Combine(tool, "BodySlide.exe"), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(tool, "Config.xml"), "<Config><TargetGame>-1</TargetGame><GameDataPaths><Fallout4></Fallout4></GameDataPaths></Config>");
        var toolConfig = File.ReadAllBytes(Path.Combine(tool, "Config.xml"));
        Dir("BodySlide and Outfit Studio", "Tools", "BodySlide", "res");
        File.WriteAllText(Path.Combine(tool, "res", "a.png"), "png");
        string Osp(params (string Name, string Path, string File)[] sets) =>
            "<SliderSetInfo version=\"1\">" + string.Concat(sets.Select(x => $"<SliderSet name=\"{x.Name}\"><OutputPath>{x.Path}</OutputPath><OutputFile>{x.File}</OutputFile></SliderSet>")) + "</SliderSetInfo>";
        var cbbe = Dir("Caliente's Beautiful Bodies Enhancer -CBBE-", "Tools", "BodySlide", "SliderSets");
        File.WriteAllText(Path.Combine(cbbe, "CBBE.osp"), Osp(("CBBE Body", @"Meshes\Actors\Character\CharacterAssets", "FemaleBody"),
            ("CBBE Body Physics", @"Meshes\Actors\Character\CharacterAssets", "FemaleBody")));
        File.WriteAllText(Path.Combine(cbbe, "CBBE Vanilla.osp"), Osp(("CBBE Vanilla - Coat", @"Meshes\Armor\Coat", "OutfitF")));
        var vtaw = Dir("Vtaw Wardrobe 8 - BodySlide", "Tools", "BodySlide", "SliderSets");
        File.WriteAllText(Path.Combine(vtaw, "Vtaw Bra.osp"), Osp(("Vtaw Wardrobe 8 Bra", @"Meshes\Vtaw\Bra", "Bra")));
        var tex = Dir("Caliente's Beautiful Bodies Enhancer -CBBE-", "textures", "actors", "character", "basehumanfemale");
        var dds = new byte[] { 68, 68, 83, 32, 7 };
        File.WriteAllBytes(Path.Combine(tex, "FemaleBody_d.dds"), dds);
        var lm = Dir("LooksMenu", "F4SE", "Plugins");
        var ini = System.Text.Encoding.ASCII.GetBytes("[Overlays]\r\nbEnableOverlays=1\r\n\r\n[Skin]\r\nbEnableSkinOverrides=1");
        File.WriteAllBytes(Path.Combine(lm, "f4ee.ini"), ini);
        var iniOff = System.Text.Encoding.ASCII.GetBytes("[Overlays]\r\nbEnableOverlays=1\r\n\r\n[Skin]\r\nbEnableSkinOverrides=0");

        var spec = new BodySlideSpec
        {
            Folder = "FunkyPlay - 18+ BodySlide", Tool = "BodySlide and Outfit Studio", Preset = "CBBE Curvy",
            Sources = { "Caliente's Beautiful Bodies Enhancer -CBBE-", "Vtaw Wardrobe 8 - BodySlide" },
            Prefer = new(StringComparer.OrdinalIgnoreCase) { [Body] = "CBBE Body" },
        };
        var copies = new List<OnPcCopy>
        {
            new() { Folder = "FunkyPlay - LooksMenu Settings", Mod = "LooksMenu", Files = { new OnPcFile { From = "F4SE/Plugins/f4ee.ini", To = "F4SE/Plugins/f4ee.ini",
                Sha256 = Sha(ini), Section = "Skin", Key = "bEnableSkinOverrides", Value = "0", Result = Sha(iniOff) } } },
            new() { Folder = "FunkyPlay - Old Body for CBBE", Mod = "Caliente's Beautiful Bodies Enhancer -CBBE-", Files = { new OnPcFile {
                From = "textures/actors/character/basehumanfemale/FemaleBody_d.dds", To = "textures/actors/character/oldhumanfemale/oldhumanfemalebody_d.dds", Sha256 = Sha(dds) } } },
        };
        Directory.CreateDirectory(OnlineData.AddonsCache);
        void Data() => File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "obs-onpc.json"),
            JsonSerializer.Serialize(new OnPcData { ModlistId = "obs", BodySlide = spec, Copies = copies }));
        Data();

        var on = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { spec.Tool, spec.Sources[0], spec.Sources[1], "LooksMenu" };
        bool ModOn(string f) => on.Contains(f);
        var outDir = Path.Combine(mods, spec.Folder);
        var authors = Directory.EnumerateFiles(mods, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);

        // the stand-in BodySlide: writes what the group asks for (or fails in the way a test wants)
        string mode = "ok";
        string? seenGroup = null; byte[]? seenConfig = null; bool configLinked = true;
        OnPcBuild.Runner = (r, token) =>
        {
            var gx = XDocument.Load(Path.Combine(r.WorkDir, "SliderGroups", r.Group + ".xml"));
            seenGroup = string.Join(",", gx.Descendants("Member").Select(e => (string?)e.Attribute("name")));
            seenConfig = File.ReadAllBytes(Path.Combine(r.WorkDir, "Config.xml"));
            configLinked = HardLink.Same(Path.Combine(r.WorkDir, "Config.xml"), Path.Combine(tool, "Config.xml"));
            if (mode == "code") return Task.FromResult<(int, string?)>((1, null));
            if (mode == "window") return Task.FromResult<(int, string?)>((-1, "a window: Choose output set"));
            var sets = OnPcBuild.ReadSets(new[] { r.WorkDir });
            var members = gx.Descendants("Member").Select(e => (string)e.Attribute("name")!).ToHashSet();
            var files = OnPcBuild.Expected(sets.Where(x => members.Contains(x.Name)).DistinctBy(x => x.Output));
            foreach (var f in mode == "partial" ? files.Skip(1) : files)
            {
                var p = Path.Combine(r.TargetDir, f);
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                File.WriteAllText(p, mode + " " + f);
            }
            return Task.FromResult<(int, string?)>((0, null));
        };
        // 118d and 119 failed once each, cause unknown: on a failure every part of the check, the folders and the
        // launcher's log go to FL_FLAKY_LOGS (default: fl-flaky-logs in the temp folder), kept after the test folder is deleted
        string Flaky(string name)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {name}");
            sb.AppendLine($"authors' files same: {authors.All(a => File.Exists(a.Key) && File.ReadAllBytes(a.Key).SequenceEqual(a.Value))}");
            sb.AppendLine($"work folder left: {Directory.Exists(Path.Combine(install, "FunkyPlay", "bodyslide"))}; held: {OnPcBuild.Held(install)}");
            sb.AppendLine("files outside our folder:");
            foreach (var f in Directory.EnumerateFiles(mods, "*", SearchOption.AllDirectories).Where(f => !f.StartsWith(outDir))) sb.AppendLine("  " + f);
            sb.AppendLine("under FunkyPlay:");
            var fp = Path.Combine(install, "FunkyPlay");
            if (Directory.Exists(fp)) foreach (var f in Directory.EnumerateFileSystemEntries(fp, "*", SearchOption.AllDirectories)) sb.AppendLine("  " + f);
            sb.AppendLine("launcher.log (end):");
            if (File.Exists(AppLog.File)) foreach (var l in File.ReadLines(AppLog.File).TakeLast(60)) sb.AppendLine("  " + l);
            try
            {
                var dir = Environment.GetEnvironmentVariable("FL_FLAKY_LOGS") is { Length: > 0 } fl ? fl : Path.Combine(Path.GetTempPath(), "fl-flaky-logs");
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{name.Split(' ')[0]}.txt");
                File.WriteAllText(file, sb.ToString());
                return "log: " + file;
            }
            catch (Exception e) { return "log not written: " + e.Message + "\n" + sb; }
        }
        OnPcBuild.BodySlideResult Go() => OnPcBuild.BodySlideAsync(st, m, install, ModOn, CancellationToken.None).GetAwaiter().GetResult();
        bool FolderOn(string f) => OnPcBuild.Folders(st, m, ModOn).FirstOrDefault(x => x.Folder == f).On;
        try
        {
            // 118: a first build
            var r = Go();
            T.True("118 BodySlide's first build: every .nif and .tri of the group in our folder", r.Built && !r.Failed
                && File.Exists(Path.Combine(outDir, Body + ".nif")) && File.Exists(Path.Combine(outDir, Body + ".tri"))
                && File.Exists(Path.Combine(outDir, @"Meshes\Vtaw\Bra\Bra.tri")) && File.Exists(Path.Combine(outDir, @"Meshes\Armor\Coat\OutfitF.nif")));
            T.Is("118b one set per output file: the body by \"CBBE Body\" only (else BodySlide asks in a window)", Sorted(seenGroup),
                "CBBE Body,CBBE Vanilla - Coat,Vtaw Wardrobe 8 Bra");
            var cfg = System.Text.Encoding.UTF8.GetString(seenConfig ?? []);
            T.True("118c Config.xml: a new copy (not a link to the author's file), Fallout 4, no question about the game's folder",
                !configLinked && cfg.Contains("<TargetGame>3</TargetGame>") && cfg.Contains("<WarnMissingGamePath>false</WarnMissingGamePath>"));
            var ok118d = authors.All(a => File.ReadAllBytes(a.Key).SequenceEqual(a.Value))
                && Directory.EnumerateFiles(mods, "*", SearchOption.AllDirectories).Count(f => !f.StartsWith(outDir)) == authors.Count
                && !Directory.Exists(Path.Combine(install, "FunkyPlay", "bodyslide"));
            T.True("118d the authors' files untouched, nothing added to their folders; the work folder gone", ok118d, ok118d ? "" : Flaky("118d"));
            var journal = File.ReadAllText(Path.Combine(AppConfig.DataDir, "launcher.log"));
            T.True("118g the journal has the start (where it writes: our work folder), the end with the time, the result", journal.Contains("bodyslide: start, ") && journal.Contains(Path.Combine(install, "FunkyPlay", "bodyslide", "out")) && journal.Contains("bodyslide: end after ") && journal.Contains("bodyslide: built "));
            T.True("118e our folder is on in the profile while the 18+ mods are on", FolderOn(spec.Folder));
            var stamp = File.GetLastWriteTimeUtc(Path.Combine(outDir, Body + ".nif"));
            mode = "partial"; r = Go();
            T.True("118f nothing changed since the last build: not built again", !r.Built && !r.Failed && File.GetLastWriteTimeUtc(Path.Combine(outDir, Body + ".nif")) == stamp);

            // 119: a rebuild for a player who already plays: a failure leaves the old clothes and the 18+ pack on
            spec.Preset = "CBBE Slim"; Data();
            foreach (var (fail, name) in new[] { ("partial", "one file missing"), ("code", "exit code 1"), ("window", "a window") })
            {
                mode = fail; r = Go();
                var ok119 = r.Failed && !r.HeldAdult && File.ReadAllText(Path.Combine(outDir, Body + ".nif")).StartsWith("ok ") && FolderOn(spec.Folder)
                    && !OnPcBuild.Held(install) && !Directory.Exists(Path.Combine(install, "FunkyPlay", "bodyslide"));
                T.True($"119 rebuild failed ({name}): the old clothes stay, 18+ not switched off, our folder still on", ok119, ok119 ? "" : Flaky("119 " + name));
            }
            // the game runs and holds a file of the old folder: it cannot be moved, the old clothes stay as they are
            mode = "ok3";
            using (new FileStream(Path.Combine(outDir, Body + ".nif"), FileMode.Open, FileAccess.Read, FileShare.None)) r = Go();
            T.True("119c rebuild while a file of the old folder is held (the game runs): failed, the old clothes whole, our folder on",
                r.Failed && !r.HeldAdult && File.ReadAllText(Path.Combine(outDir, Body + ".nif")).StartsWith("ok ") && File.Exists(Path.Combine(outDir, @"Meshes\Vtaw\Bra\Bra.tri"))
                && FolderOn(spec.Folder));
            mode = "ok2"; r = Go();
            T.True("119b a rebuild that works replaces the folder as a whole", r.Built && File.ReadAllText(Path.Combine(outDir, Body + ".nif")).StartsWith("ok2 "));

            // 120: a first build that fails holds the whole 18+ pack back; the next try builds it
            FunkyLauncher.Tests.Held.DeleteDir(outDir, true); File.Delete(Path.Combine(install, "FunkyPlay", "bodyslide.json"));
            mode = "partial"; r = Go();
            T.True("120 first build failed: 18+ held back (the install switches the pack off), no folder of ours, our folder off",
                r.Failed && r.HeldAdult && OnPcBuild.Held(install) && !Directory.Exists(outDir) && !FolderOn(spec.Folder));
            mode = "ok"; r = Go();
            T.True("120b \"Повторить\": built, 18+ no longer held", r.Built && !OnPcBuild.Held(install) && FolderOn(spec.Folder));

            // 120f: "Повторить" pressed twice: the second build waits for the first, one build, nothing deleted under it
            FunkyLauncher.Tests.Held.DeleteDir(outDir, true); File.Delete(Path.Combine(install, "FunkyPlay", "bodyslide.json"));
            {
                var plain = OnPcBuild.Runner!; var runs = 0;
                OnPcBuild.Runner = async (x, t) => { Interlocked.Increment(ref runs); await Task.Delay(300); return await plain(x, t); };
                var two = new[] { 0, 1 }.Select(_ => Task.Run(() => OnPcBuild.BodySlideAsync(st, m, install, ModOn, CancellationToken.None))).ToArray();
                Task.WaitAll(two);
                OnPcBuild.Runner = plain;
                T.True("120f two builds at once: BodySlide runs once, neither fails, 18+ not held", runs == 1 && two.All(x => !x.Result.Failed)
                    && two.Count(x => x.Result.Built) == 1 && !OnPcBuild.Held(install) && FolderOn(spec.Folder), $"runs {runs}");
            }

            // 120c: only CBBE on (Vtaw 8 switched off in Build it yourself): its sets are not built
            on.Remove(spec.Sources[1]); spec.Preset = "CBBE Curvy"; Data(); r = Go();
            T.True("120c Vtaw 8 off: built from CBBE alone, no Vtaw file", r.Built && Sorted(seenGroup) == "CBBE Body,CBBE Vanilla - Coat"
                && !Directory.Exists(Path.Combine(outDir, @"Meshes\Vtaw")));
            on.Remove(spec.Sources[0]);
            T.True("120d 18+ off (CBBE off): nothing built, our folder off with it, its files stay for later", !Go().Built && !FolderOn(spec.Folder) && Directory.Exists(outDir));
            on.Add(spec.Sources[0]);
            spec.On = false; Data();
            T.True("120e switched off in the data: not built and off", !Go().Built && !FolderOn(spec.Folder));
            spec.On = true; Data();
        }
        finally { OnPcBuild.Runner = null; }

        // 120g: the real list of Atomic Nights
        {
            var fo = BuildChoiceTests.CatalogLists().First(x => x.Id == "fallout4");
            var ns = new Settings { AdultAnswer = "full" }; var at = Path.Combine(data, "obs-notloaded"); ns.InstallDirs["fallout4"] = at; ns.LevelsConverted.Add("fallout4");
            var adult = Addons.Adult("fallout4")!; var spec4 = OnPcBuild.Data("fallout4")!.BodySlide!;
            void Lay(string f) { var d = Path.Combine(at, "mods", f); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "a.txt"), "x"); }
            var none = OnPcBuild.NotLoaded(ns, fo);
            foreach (var f in adult.Mods.Where(x => x.Nexus.ModId > 0).Select(x => x.ModFolder).Concat(spec4.Sources).Append(spec4.Tool)) Lay(f);
            var all4 = OnPcBuild.NotLoaded(ns, fo);
            AddonService.Prefs(ns, adult).On = false; // as after a failed first build
            var gone = adult.Mods.Last(x => x.Nexus.ModId > 0 && ModChoices.Filter(ns, fo)(x)).ModFolder; File.Delete(Path.Combine(at, "mods", gone, "a.txt"));
            File.WriteAllText(Path.Combine(at, "mods", gone, "meta.ini"), "[General]");
            var one = OnPcBuild.NotLoaded(ns, fo);
            ns.ModChoices["fallout4"] = new(StringComparer.OrdinalIgnoreCase) { [gone] = false };
            var his = OnPcBuild.NotLoaded(ns, fo);
            T.Is("120g not downloaded: nothing there, all there, one missing, that one switched off by the player", $"{none} {all4} {one} {his}", "True False True False");
            T.True("120h the card's own words, RU and EN", Loc.T("inst.bodyslide.notloaded") is { Length: > 40 } w && w != Loc.T("inst.bodyslide.held"));
            FunkyLauncher.Tests.Held.DeleteDir(at, true);
        }

        // 121: stopped only after no new file for the idle time (counted from the last new file), and on a window
        {
            var n = 0; var polls = 0; var killed = false;
            var started = DateTime.UtcNow;
            var why = OnPcBuild.WatchAsync(() => killed, () => killed = true, () => { polls++; if (polls < 40) n++; return n; }, () => null,
                TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(10), CancellationToken.None).GetAwaiter().GetResult();
            T.True("121 a slow disk: files keep coming for longer than the idle time, not stopped until they stop",
                killed && why != null && why.StartsWith("no new file") && DateTime.UtcNow - started > TimeSpan.FromMilliseconds(400));
            killed = false;
            why = OnPcBuild.WatchAsync(() => killed, () => killed = true, () => 0, () => "Choose output set",
                TimeSpan.FromMinutes(5), TimeSpan.FromMilliseconds(10), CancellationToken.None).GetAwaiter().GetResult();
            T.True("121b a window of BodySlide (a question): stopped at once, a failure", killed && why!.Contains("Choose output set"));
        }

        // 121c-g: the progress window is not a question. A stand-in program (this one, see BodySlideStandIn) with
        // real Windows dialogs outside the screen, started and watched by the launcher's own code
        T.True("121c known by its bar (any language) or its title; a dialog without them is a question",
            OnPcBuild.IsProgress("Обработка", true) && OnPcBuild.IsProgress("Processing Outfits", false) && !OnPcBuild.IsProgress("Failed", false) && !OnPcBuild.IsProgress("Choose output set", false));
        {
            (int Code, string? Problem, int Files, string Args) Stand(string how)
            {
                var work = Path.Combine(install, "stand-in " + how); var to = Path.Combine(work, "out");
                Directory.CreateDirectory(to);
                var (code, problem) = OnPcBuild.RunAsync(new(Environment.ProcessPath!, work, "FunkyPlay Build", to, how, TimeSpan.FromSeconds(20)), CancellationToken.None).GetAwaiter().GetResult();
                var a = Path.Combine(work, "args.txt");
                return (code, problem, Directory.GetFiles(to).Length, File.Exists(a) ? File.ReadAllText(a) : "");
            }
            var x = Stand("progress");
            T.True("121d a progress window shown all the time: not stopped, every file written, exit code 0", x is { Code: 0, Problem: null, Files: 12 }, $"{x}");
            T.True("121e started with --quiet (no dialogs of its own)", x.Args.Contains("--quiet") && x.Args.Contains("--groupbuild"), x.Args);
            T.True("121f the progress window was put out of sight", File.Exists(Path.Combine(install, "stand-in progress", "hidden.txt")));
            x = Stand("failed");
            T.True("121g progress, then the window \"Failed\": stopped, a failure", x.Problem == "a window: Failed", $"{x}");
        }

        // 122: copies of the player's files: the old body textures, LooksMenu's ini with the Skin menu off
        {
            var failed = OnPcBuild.MakeCopies(st, m, install, ModOn);
            var made = Path.Combine(mods, "FunkyPlay - LooksMenu Settings", "F4SE", "Plugins", "f4ee.ini");
            T.True("122 f4ee.ini: a copy with only bEnableSkinOverrides=0, the line endings kept; LooksMenu's own file untouched",
                failed.Count == 0 && File.ReadAllBytes(made).SequenceEqual(iniOff) && File.ReadAllBytes(Path.Combine(lm, "f4ee.ini")).SequenceEqual(ini));
            var old = Path.Combine(mods, "FunkyPlay - Old Body for CBBE", @"textures\actors\character\oldhumanfemale\oldhumanfemalebody_d.dds");
            T.True("122b the old body: CBBE's texture under the old body's name, both folders on", File.ReadAllBytes(old).SequenceEqual(dds)
                && FolderOn("FunkyPlay - Old Body for CBBE") && FolderOn("FunkyPlay - LooksMenu Settings"));
            on.Remove(spec.Sources[0]);
            T.True("122c CBBE off: the old body folder off", !FolderOn("FunkyPlay - Old Body for CBBE") && FolderOn("FunkyPlay - LooksMenu Settings"));
            on.Add(spec.Sources[0]);
            File.WriteAllBytes(Path.Combine(lm, "f4ee.ini"), iniOff); // another LooksMenu version
            failed = OnPcBuild.MakeCopies(st, m, install, ModOn);
            T.True("122d another version of the author's file: not made, our folder off (LooksMenu's own setting works)",
                failed.SequenceEqual(new[] { "FunkyPlay - LooksMenu Settings" }) && !FolderOn("FunkyPlay - LooksMenu Settings"));
            File.WriteAllBytes(Path.Combine(lm, "f4ee.ini"), ini);
            copies[1].On = false; Data();
            T.True("122e the old body switched off in the data: off", !FolderOn("FunkyPlay - Old Body for CBBE"));
            copies[1].On = true; Data();
        }

        // 123: nothing built here leaves the PC: the error report takes no mesh, texture or our folders
        {
            Directory.CreateDirectory(Path.Combine(install, "overwrite")); File.WriteAllText(Path.Combine(install, "overwrite", "a.log"), "log");
            var repDir = Path.Combine(data, "obs-report"); Directory.CreateDirectory(repDir);
            var rep = ReportService.CreateAsync(st, m, CancellationToken.None, repDir).GetAwaiter().GetResult();
            using var z = System.IO.Compression.ZipFile.OpenRead(rep);
            var bad = z.Entries.Where(e => new[] { ".nif", ".tri", ".dds", ".osp" }.Any(x => e.FullName.EndsWith(x, StringComparison.OrdinalIgnoreCase))
                || e.FullName.Contains("BodySlide", StringComparison.OrdinalIgnoreCase) || e.FullName.Contains("f4ee", StringComparison.OrdinalIgnoreCase)
                || e.FullName.Contains("Old Body", StringComparison.OrdinalIgnoreCase)).Select(e => e.FullName);
            T.Is("123 the error report: nothing built by BodySlide, no copied texture or ini", string.Join(", ", bad), "");
        }

        // 124: Funky's own BodySlide build (read only): the launcher's group is the same 583 sets, the same 1166 files
        if (Sample.Length > 0 && Directory.Exists(Path.Combine(Sample, "SliderSets")))
        {
            var group = OnPcBuild.Pick(OnPcBuild.ReadSets(new[] { Sample }), new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [Body] = "CBBE Body" });
            var want = File.ReadAllLines(Path.Combine(Sample, "SliderGroups", "FunkyPlay Build - expected.txt")).Where(l => l.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var got = OnPcBuild.Expected(group).ToHashSet(StringComparer.OrdinalIgnoreCase);
            T.True($"124 Funky's sample: {group.Count} sets, {got.Count} files, the same as his build ({want.Count})", group.Count == 583 && got.SetEquals(want));
        }
        else Console.WriteLine("SKIP 124 (no Funky's BodySlide sample here)");

        // 125: our data has only Latin folder names, no file of anybody's, and the old body is the adult one only
        {
            var root = BuildChoiceTests.RepoRoot();
            var d = OnPcBuild.Parse(File.ReadAllText(Path.Combine(root, "data", "addons", "fallout4-onpc.json")), "fallout4");
            var cyr = new System.Text.RegularExpressions.Regex("[а-яА-ЯёЁ]");
            T.True("125 fallout4-onpc.json: read, Latin folder names, copies only of adult female body textures and f4ee.ini",
                d?.BodySlide != null && d.Copies.Count == 2 && !cyr.IsMatch(string.Join("", d.Copies.Select(c => c.Folder)) + d.BodySlide.Folder)
                && d.Copies.SelectMany(c => c.Files).All(f => f.To.Contains("oldhumanfemale/oldhumanfemalebody_") || f.To.EndsWith("f4ee.ini"))
                && d.Copies.SelectMany(c => c.Files).All(f => f.Sha256.Length == 64));
        }

        // 126: a mod whose rights are not confirmed never reaches a release: the test stops it, not a silent skip
        {
            var root = BuildChoiceTests.RepoRoot();
            var ver = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(root, "src", "FunkyLauncher", "FunkyLauncher.csproj")), "<Version>([^<]+)</Version>").Groups[1].Value;
            var dirs = new[] { Path.Combine(root, "data", "addons"), Environment.GetEnvironmentVariable("FL_FO4_ADDONS") ?? "" }.Where(Directory.Exists);
            var marked = dirs.SelectMany(dd => Directory.GetFiles(dd, "*.json"))
                .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "\"id\":\\s*\"([^\"]+)\"(?:(?!\"id\":).)*?\"status\":\\s*\"rightsUnconfirmed\"",
                    System.Text.RegularExpressions.RegexOptions.Singleline).Select(x => Path.GetFileName(f) + ": " + x.Groups[1].Value)).Distinct().ToList();
            // the mark may stay in the
            // data; the release stops only if such a mod could reach a player (checked for Fallout 4 in 127j)
            Console.WriteLine($"INFO 126 version {ver}: rights not confirmed, kept out of every install: {string.Join("; ", marked)}");
            T.True("126 only Fallout 4 has such mods (127j checks them in every variant)", marked.All(m => m.StartsWith("fallout4-")), string.Join("; ", marked));
        }

        Fo4Data(data);
        KeptBuild(data);
        OwnModsStep(data);
        SidePlan(data);
        SiteNews();
    }

    /// <summary>127n: the news come from funkylauncher.com, the same in both languages; nothing else is asked for.</summary>
    private static void SiteNews()
    {
        T.Is("127n feed addresses", NewsService.FeedUrl("ru") + " " + NewsService.FeedUrl("en"),
            "https://funkylauncher.com/feed/news-ru.json https://funkylauncher.com/feed/news-en.json");
        T.True("127n only our site, https", NewsService.Ours("https://funkylauncher.com/a.jpg") && !NewsService.Ours("http://funkylauncher.com/a.jpg")
            && !NewsService.Ours("https://cdn4.telesco.pe/a.jpg") && !NewsService.Ours("https://funkylauncher.com.evil.net/a.jpg") && !NewsService.Ours(null));
        string Feed(string lang, string items) => $"{{\"format\":1,\"lang\":\"{lang}\",\"items\":[{items}]}}";
        string Item(string id, string? until, string img = "https://funkylauncher.com/assets/news/feed/x.jpg") =>
            $"{{\"id\":\"{id}\",\"date\":\"2026-12-13\",\"until\":{(until == null ? "null" : $"\"{until}\"")},\"title\":\"T {id}\",\"summary\":\"S\",\"url\":\"https://funkylauncher.com/novosti/{id}/\",\"image\":\"{img}\"}}";
        var items = NewsService.Parse(Feed("ru", string.Join(",", Item("a", null), Item("b", "2026-12-16"), Item("c", "2026-12-17"), Item("d", null, "https://example.com/x.jpg"), Item("e", null))), "ru");
        T.Is("127n the feed is read in its order", items == null ? "null" : string.Join(",", items.Select(x => x.Id)), "a,b,c,d,e");
        T.Is("127n shown: still current (until = the last day, the player's date) and with our picture",
            string.Join(",", NewsService.Current(items ?? new(), new DateTime(2026, 12, 17, 23, 0, 0)).Select(x => x.Id)), "a,c,e");
        T.True("127n a broken file, another format or the other language is not a feed",
            NewsService.Parse("<html>", "ru") == null && NewsService.Parse(Feed("en", Item("a", null)), "ru") == null
            && NewsService.Parse(Feed("ru", Item("a", null)).Replace("\"format\":1", "\"format\":2"), "ru") == null);
        // the site's feed files (FL_SITE_FEED=<its feed folder>, when this PC has them): both languages the same news in the same order
        var site = Environment.GetEnvironmentVariable("FL_SITE_FEED") ?? "";
        if (site.Length > 0 && File.Exists(Path.Combine(site, "news-ru.json")) && File.Exists(Path.Combine(site, "news-en.json")))
        {
            var ru = NewsService.Parse(File.ReadAllText(Path.Combine(site, "news-ru.json")), "ru");
            var en = NewsService.Parse(File.ReadAllText(Path.Combine(site, "news-en.json")), "en");
            T.True("127n the site's RU and EN feeds: the same news, the same order", ru != null && en != null && ru.Count > 0
                && ru.Select(x => x.Id).SequenceEqual(en.Select(x => x.Id)));
            T.True("127n the site's feeds: pictures and pages only on our site", ru != null && en != null
                && ru.Concat(en).All(x => NewsService.Ours(x.Image) && NewsService.Ours(x.Url)));
        }
    }

    /// <summary>127m for every game with the build cards: "Funky's modlist" picked but not installed yet, its language,
    /// packs and 18+ picked under the cards change nothing of "Current"; they become the new build's when its install starts, and
    /// switching back to "Current" gives its own as before.</summary>
    private static void SidePlan(string data)
    {
        var root = BuildChoiceTests.RepoRoot();
        var lists = BuildChoiceTests.CatalogLists().Where(Mo2Profile.IsNexusList).ToList();
        // Starfield "Funky" has its own card, the same rule
        var sf = lists.FirstOrDefault(x => x.Id == "starfield");
        var checkedIds = new List<string>();
        foreach (var m in lists)
        {
            foreach (var f in Directory.GetFiles(Path.Combine(root, "data", "addons"), m.Id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            if (!ModChoices.HasChoice(m)) continue;
            checkedIds.Add(m.Id);
            m.DefaultInstallDir = Path.Combine(data, "127m-" + m.Id);
            var side = m.DefaultInstallDir + "-funky";
            foreach (var d in new[] { m.DefaultInstallDir, side }) if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true);
            Directory.CreateDirectory(m.DefaultInstallDir);
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.exe"), "");
            var s = new Settings();
            s.MarkInstalled(m, m.DefaultInstallDir, m.Version.Length > 0 ? m.Version : "0.1.0", notify: false);
            s.ModlistLang[m.Id] = "en";
            var packId = m.Id + "-voice";
            s.Addons[packId] = new AddonPrefs { On = false };
            string Snap() => $"{s.LangOf(m.Id)}|{s.Addons[packId].On}|{s.AdultWanted.Contains(m.Id)}|{s.InstallDir(m)}|{SeparateBuild.Active(s, m)}";
            var before = Snap();
            var plan = SeparateBuild.Plan(m, SeparateBuild.Funky);
            plan.Lang = "ru"; plan.Packs[packId] = true; plan.Adult = true;
            T.Is($"127m {m.Id}: picks under the not installed \"Funky's modlist\" change nothing of \"Current\"", Snap(), before);
            T.True($"127m {m.Id}: ...and the page shows them for the new build",
                SeparateBuild.LangFor(s, m, SeparateBuild.Funky) == "ru" && SeparateBuild.AdultFor(s, m, SeparateBuild.Funky));
            SeparateBuild.Begin(s, m, SeparateBuild.Funky, side, null);
            T.Is($"127m {m.Id}: the new build starts with them", $"{s.LangOf(m.Id)}|{s.Addons[packId].On}|{s.AdultWanted.Contains(m.Id)}", "ru|True|True");
            SeparateBuild.Switch(s, m, SeparateBuild.Current);
            T.Is($"127m {m.Id}: back on \"Current\": its own language, packs and 18+", Snap(), before);
            T.True($"127m {m.Id}: the picks went with the new build", SeparateBuild.Plan(m, SeparateBuild.Funky).Lang == null);
            s.BuildStarted.Remove(m.Id);
        }
        T.Is("127m the games with the build cards checked", string.Join(", ", checkedIds), "neon-nights, fallout4, starfield, neon-nights-251");
    }

    /// <summary>127p: players of 0.2.0 keep the build they play, and an update never breaks an installed build. A build installed by the card "Funky's modlist" before our own mods came becomes "Current" by a record
    /// only: no file of the build changes. Where it cannot (the place is taken, "Build it yourself"), the update in place asks first.</summary>
    private static void OwnModsStep(string data)
    {
        var lists = BuildChoiceTests.CatalogLists().Where(x => Mo2Profile.IsNexusList(x) && x.OwnModsFrom.Length > 0).ToList();
        T.Is("127p the MO2 modlists with the step to our own mods", string.Join(", ", lists.Select(x => $"{x.Id} {x.OwnModsFrom}={x.Version}")), "fallout4 0.1.8=0.1.9, starfield 0.2.1=0.2.3");
        static string Tree(string dir) => string.Join("\n", Directory.GetFiles(dir, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => $"{Path.GetRelativePath(dir, f)}|{new FileInfo(f).Length}|{File.GetLastWriteTimeUtc(f).Ticks}|{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))}"));
        foreach (var m in lists)
        {
            // a version from before our own mods (Nova Nights 0.2.2 comes after the step)
            var old = m.LastUpdate?.From is { Length: > 0 } f0 && SeparateBuild.Older(f0, m.OwnModsFrom) ? f0 : "0.0.1";
            m.Status = "released";
            string Fresh(string name)
            {
                var d = Path.Combine(data, "127p-" + m.Id + "-" + name);
                if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true);
                // a build as a player has it: MO2, an authors' mod that is not in the new set, the profile, a save, its own lists
                foreach (var (rel, text) in new[] { ("ModOrganizer.exe", ""), ("mods/Authors Mod Gone In The New Set/gone.esp", "TES4 authors"), ("profiles/Default/modlist.txt", "+Authors Mod Gone In The New Set\n"),
                    ("profiles/Default/plugins.txt", "*gone.esp\n"), ("profiles/Default/saves/Save1.sfs", "save"), (ModlistRollback.ListsName + "/" + m.Id + "-main.json", "{\"mods\":[]}") })
                {
                    var file = Path.Combine(d, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllText(file, text);
                }
                return d;
            }
            Settings With(string dir, string version, string? kind)
            {
                m.DefaultInstallDir = dir;
                var st = new Settings();
                st.MarkInstalled(m, dir, version, notify: false);
                if (kind != null) st.ActiveBuild[m.Id] = kind;
                return st;
            }
            // 1. the usual player of 0.2.0: installed by the card "Funky's modlist"
            var dir = Fresh("funky");
            var s = With(dir, old, SeparateBuild.Funky);
            var before = Tree(dir);
            T.True($"127p {m.Id}: before: \"Funky's modlist\" {old} in use would update in place", s.NeedsUpdate(m) && !SeparateBuild.KeepsCurrent(s, m) && SeparateBuild.CrossesOwnMods(s, m));
            T.True($"127p {m.Id}: it becomes \"Current\"", SeparateBuild.KeepOldAsCurrent(s, m) && SeparateBuild.Active(s, m) == SeparateBuild.Current);
            T.True($"127p {m.Id}: ...which stays: no \"Update\", the new one is offered beside", SeparateBuild.KeepsCurrent(s, m) && !s.NeedsUpdate(m) && s.NewerVersion(m));
            T.True($"127p {m.Id}: ...in the same folder, at its version", string.Equals(s.InstallDir(m).TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && s.InstalledVersion(m) == old && s.IsInstalled(m));
            T.Is($"127p {m.Id}: no file of the build changed (names, sizes, times, bytes)", Tree(dir), before);
            T.True($"127p {m.Id}: \"Funky's modlist\" is free for the new build, in another folder", !SeparateBuild.Installed(s, m, SeparateBuild.Funky)
                && !string.Equals(SeparateBuild.NewDir(s, m, SeparateBuild.Funky).TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            T.True($"127p {m.Id}: a second call changes nothing", !SeparateBuild.KeepOldAsCurrent(s, m) && SeparateBuild.KeepsCurrent(s, m));
            T.True($"127p {m.Id}: what changed is on the page before the new build is installed", UpdateWarning.Changes(s, m) is { } ch && ch.Contains(m.LastUpdate!.Text!.ToString()!) && ch.StartsWith(Loc.F("setup.changes.title", m.Version)));
            // 2. the place of "Current" is taken (an older build kept beside): nothing is renamed, the update in place asks first
            var dir2 = Fresh("funky-with-current"); var other = Fresh("older-current");
            s = With(dir2, old, SeparateBuild.Funky);
            s.BuildDirs[m.Id] = new() { [SeparateBuild.Current] = other };
            before = Tree(dir2) + Tree(other);
            T.True($"127p {m.Id}: the place of \"Current\" is taken: not renamed", !SeparateBuild.KeepOldAsCurrent(s, m) && SeparateBuild.Active(s, m) == SeparateBuild.Funky && s.BuildDirs[m.Id][SeparateBuild.Current] == other);
            T.True($"127p {m.Id}: ...\"Update\" in place stays, and it asks first (the set of mods changes)", s.NeedsUpdate(m) && SeparateBuild.CrossesOwnMods(s, m));
            T.Is($"127p {m.Id}: ...both builds untouched", Tree(dir2) + Tree(other), before);
            // 3. "Build it yourself" stays as it is
            s = With(Fresh("custom"), old, SeparateBuild.Custom);
            T.True($"127p {m.Id}: \"Build it yourself\" is not renamed; its update in place asks first", !SeparateBuild.KeepOldAsCurrent(s, m) && SeparateBuild.Active(s, m) == SeparateBuild.Custom && s.NeedsUpdate(m) && SeparateBuild.CrossesOwnMods(s, m));
            // 4. a build that already has our mods: an ordinary update, no question, no "what changed" card
            s = With(Fresh("new"), m.OwnModsFrom, SeparateBuild.Funky);
            T.True($"127p {m.Id}: a build with our mods already: nothing renamed, no question", !SeparateBuild.KeepOldAsCurrent(s, m) && SeparateBuild.Active(s, m) == SeparateBuild.Funky && !SeparateBuild.CrossesOwnMods(s, m) && UpdateWarning.Changes(s, m) == null);
            // 5. in the middle of a separate install nothing is renamed
            s = With(Fresh("busy"), old, SeparateBuild.Funky);
            s.BuildStarted[m.Id] = SeparateBuild.Funky + "|" + SeparateBuild.Current;
            T.True($"127p {m.Id}: not in the middle of a separate install", !SeparateBuild.KeepOldAsCurrent(s, m) && SeparateBuild.Active(s, m) == SeparateBuild.Funky);
            // 6. an old "Current" (a player from before the build cards): as before, it stays
            var dir6 = Fresh("current");
            s = With(dir6, old, null);
            before = Tree(dir6);
            SeparateBuild.KeepOld(s, new[] { m });
            T.True($"127p {m.Id}: an old \"Current\" stays \"Current\", no update in place", SeparateBuild.KeepsCurrent(s, m) && !s.NeedsUpdate(m) && Tree(dir6) == before);
        }
        T.True("127p the question before an update that changes the set of mods, in both languages, with Cancel", new[] { "ru", "en" }.All(l =>
        {
            var was = Loc.Lang; Loc.Set(l);
            try { return Loc.T("update.ownmods.ask").Contains("FunkyPlay") && Loc.T("update.ownmods.title").Length > 0 && Loc.T("inst.wj.reinstall.no").Length > 0 && Loc.T("setup.changes.title").Contains("{0}"); }
            finally { Loc.Set(was); }
        }));
    }

    /// <summary>127l for every game with the build cards: "Current" keeps its version and its mods. Its own lists
    /// win even at the same version (a mod added or removed without a new version never reaches it), a fixed link to the very same
    /// file does, a reinstall keeps those lists, there is no update in place of "Current"; "Funky's modlist" in use updates.</summary>
    private static void KeptBuild(string data)
    {
        var root = BuildChoiceTests.RepoRoot();
        var lists = BuildChoiceTests.CatalogLists().Where(Mo2Profile.IsNexusList).ToList();
        var sf = lists.FirstOrDefault(x => x.Id == "starfield");
        var checkedIds = new List<string>();
        var wasDir = Addons.InstalledListsDir;
        foreach (var m in lists)
        {
            foreach (var f in Directory.GetFiles(Path.Combine(root, "data", "addons"), m.Id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            Addons.InstalledListsDir = null;
            if (!ModChoices.HasChoice(m) || Addons.Base(m.Id) is not { Mods.Count: > 3 } bs) continue;
            checkedIds.Add(m.Id);
            if (m.Version.Length == 0) m.Version = "0.1.0";
            m.Status = "released";
            m.DefaultInstallDir = Path.Combine(data, "127l-" + m.Id);
            if (Directory.Exists(m.DefaultInstallDir)) FunkyLauncher.Tests.Held.DeleteDir(m.DefaultInstallDir, true);
            Directory.CreateDirectory(m.DefaultInstallDir);
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.exe"), "");
            var s = new Settings();
            s.MarkInstalled(m, m.DefaultInstallDir, m.Version, notify: false);
            var kept = Path.Combine(m.DefaultInstallDir, ModlistRollback.ListsName);
            Directory.CreateDirectory(kept);
            foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, m.Id + "-*.json")) File.Copy(f, Path.Combine(kept, Path.GetFileName(f)), true);
            var cacheMain = Path.Combine(OnlineData.AddonsCache, m.Id + "-main.json");
            var newText = File.ReadAllText(cacheMain);
            // the installed list: one mod fewer, one more than the newest list
            var installed = System.Text.Json.Nodes.JsonNode.Parse(newText)!;
            var im = installed["mods"]!.AsArray();
            var live = Addons.All(m.Id).SelectMany(a => a.Mods).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase); // not the ones left out with a mod they need
            var ready = im.Select((x, i) => (x, i)).Where(p => p.x?["modFolder"] is not null && live.Contains(p.x["modFolder"]!.GetValue<string>()) && (p.x["status"] is null || p.x["status"]!.GetValue<string>() == "ready")
                && p.x["archive"]?["localFileName"]?.GetValue<string>() is { Length: > 0 } && p.x["install"]?["type"]?.GetValue<string>() != "bundled").Select(p => p.i).Take(3).ToList();
            var added = im[ready[0]]!["modFolder"]!.GetValue<string>();
            var linkMod = im[ready[1]]!["modFolder"]!.GetValue<string>();
            var fileMod = im[ready[2]]!["modFolder"]!.GetValue<string>();
            im.RemoveAt(ready[0]);
            im.Add(System.Text.Json.Nodes.JsonNode.Parse("{\"id\":\"Only Installed\",\"modFolder\":\"Only Installed\",\"archive\":{\"localFileName\":\"x.7z\"},\"install\":{\"type\":\"copyAll\"}}"));
            File.WriteAllText(Path.Combine(kept, m.Id + "-main.json"), installed.ToJsonString());
            var keptText = File.ReadAllText(Path.Combine(kept, m.Id + "-main.json"));
            // the newest list, same version: a fixed link (same file, another Nexus file id) and another file of a mod
            var newest = System.Text.Json.Nodes.JsonNode.Parse(newText)!;
            var nm = newest["mods"]!.AsArray();
            System.Text.Json.Nodes.JsonNode Mod(string folder) => nm.First(x => x?["modFolder"]?.GetValue<string>() == folder)!;
            Mod(linkMod)["nexus"] = System.Text.Json.Nodes.JsonNode.Parse("{\"game\":\"x\",\"modId\":777,\"fileId\":424242}");
            Mod(fileMod)["archive"]!["localFileName"] = "another-version.7z";
            Mod(fileMod)["nexus"] = System.Text.Json.Nodes.JsonNode.Parse("{\"game\":\"x\",\"modId\":777,\"fileId\":535353}");
            File.WriteAllText(cacheMain, newest.ToJsonString());
            Addons.InstalledListsDir = id => id == m.Id ? ModlistRollback.InstalledLists(s, m) : null;
            try
            {
                var b = Addons.Base(m.Id)!.Mods.ToDictionary(x => x.ModFolder, StringComparer.OrdinalIgnoreCase);
                T.True($"127l {m.Id}: same version, the installed list wins (added mod not there, own mod there)",
                    !b.ContainsKey(added) && b.ContainsKey("Only Installed"), $"added {b.ContainsKey(added)}, own {b.ContainsKey("Only Installed")}");
                T.True($"127l {m.Id}: a fixed link to the same file reaches it", b.TryGetValue(linkMod, out var lm) && lm.Nexus.FileId == 424242);
                T.True($"127l {m.Id}: another file of a mod does not", b.TryGetValue(fileMod, out var fm) && fm.Nexus.FileId != 535353 && fm.Archive.LocalFileName != "another-version.7z");
                ModlistRollback.End(s, m, true); // a reinstall or repair finished
                T.True($"127l {m.Id}: a reinstall keeps the lists the build was installed from", File.ReadAllText(Path.Combine(kept, m.Id + "-main.json")) == keptText);
                s.MarkInstalled(m, m.DefaultInstallDir, "0.0.1", notify: false);
                // "Current" stays only across the step to our own mods (catalog "ownModsFrom")
                var mark = m.OwnModsFrom;
                m.OwnModsFrom = "";
                T.True($"127l {m.Id}: no step to our own mods: an older \"Current\" updates in place", s.NeedsUpdate(m) && !SeparateBuild.KeepsCurrent(s, m));
                m.OwnModsFrom = m.Version;
                T.True($"127l {m.Id}: the new version brings our own mods: an older \"Current\" stays, the new one is shown beside",
                    !s.NeedsUpdate(m) && s.NewerVersion(m) && SeparateBuild.KeepsCurrent(s, m));
                var wasVer = m.Version;
                s.MarkInstalled(m, m.DefaultInstallDir, wasVer, notify: false);
                m.Version = "99.0.0";
                T.True($"127l {m.Id}: installed with our own mods already: the next version updates in place", s.NeedsUpdate(m) && !SeparateBuild.KeepsCurrent(s, m));
                s.MarkInstalled(m, m.DefaultInstallDir, "0.0.1", notify: false);
                T.True($"127l {m.Id}: ...and a \"Current\" from before them still stays, two versions later", !s.NeedsUpdate(m) && SeparateBuild.KeepsCurrent(s, m));
                s.ActiveBuild[m.Id] = SeparateBuild.Funky;
                T.True($"127l {m.Id}: \"Funky's modlist\" in use updates", s.NeedsUpdate(m));
                m.Version = wasVer; m.OwnModsFrom = mark;
            }
            finally { File.WriteAllText(cacheMain, newText); Addons.InstalledListsDir = wasDir; }
        }
        T.Is("127l the games with the build cards checked", string.Join(", ", checkedIds), "neon-nights, fallout4, starfield, neon-nights-251");
    }

    /// <summary>127: the English version has nothing Russian, the hidden Diamond City Expansion
    /// is named nowhere (window, counter, authors, error report), mods with rights not confirmed are never installed, the preset
    /// names follow the language, the game chat's load marks win over the estimate.</summary>
    private static void Fo4Data(string data)
    {
        const string Id = "fallout4";
        var root = BuildChoiceTests.RepoRoot();
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in Directory.GetFiles(Path.Combine(root, "data", "addons"), Id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var order = Addons.Order(Id)!;
        var cy = new System.Text.RegularExpressions.Regex("[а-яА-ЯёЁ]");
        var ruPack = Addons.Russian(Id)!;
        var voice = Addons.Extras(Id).Where(x => x.Kind == "voice").Select(x => x.Pack).ToList();
        var ruOnly = new HashSet<string>(ruPack.Mods.Concat(voice.SelectMany(v => v.Mods)).Select(x => x.ModFolder), StringComparer.OrdinalIgnoreCase);
        var deltas = Addons.RuDeltas(Id);
        var names = order.Translation?.ModFolder ?? "";
        (Settings S, Modlist M) Install(string lang)
        {
            var m = new Modlist { Id = Id, Game = "Fallout4", Installer = "nexus", Mo2IniName = "Fallout4Custom.ini", DefaultInstallDir = Path.Combine(data, "fo4-127-" + lang) };
            var game = m.DefaultInstallDir + "-game";
            foreach (var d in new[] { m.DefaultInstallDir, game }) if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true);
            Directory.CreateDirectory(Path.Combine(game, "Data"));
            Directory.CreateDirectory(m.DefaultInstallDir);
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.exe"), "");
            File.WriteAllText(Path.Combine(m.DefaultInstallDir, "ModOrganizer.ini"), "[General]\ngamePath=@ByteArray(" + game.Replace(@"\", @"\\") + ")\n");
            var s = new Settings();
            s.ModlistLang[Id] = lang;
            foreach (var a in Addons.All(Id)) AddonService.Prefs(s, a).On = lang == "ru" || (a.AddonId != ruPack.AddonId && !voice.Any(v => v.AddonId == a.AddonId));
            // every folder on disk, the Russian ones too (left from a Russian install, or a language switch): the profile decides
            foreach (var x in Addons.All(Id).SelectMany(a => a.Mods))
            {
                var d = Path.Combine(m.DefaultInstallDir, "mods", x.ModFolder);
                Directory.CreateDirectory(d);
                foreach (var pl in x.Plugins) File.WriteAllText(Path.Combine(d, pl), "");
            }
            foreach (var (f, pl) in new[] { (deltas?.Folder ?? "", "INE_MiseryIsland.esp"), (names, "FunkyPlay_RU_Names_1.esp") }.Where(z => z.Item1.Length > 0))
            {
                Directory.CreateDirectory(Path.Combine(m.DefaultInstallDir, "mods", f));
                File.WriteAllText(Path.Combine(m.DefaultInstallDir, "mods", f, pl), "");
            }
            Mo2Profile.Write(s, m, order, full: true);
            s.MarkInstalled(m, m.DefaultInstallDir, "1", notify: false);
            return (s, m);
        }
        List<string> Lines((Settings S, Modlist M) w, string file) => File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(w.S, w.M), file)).ToList();

        var en = Install("en");
        var onEn = Lines(en, "modlist.txt").Where(l => l.StartsWith('+')).Select(l => l[1..]).ToList();
        T.Is("127a [en] no switched-on mod folder with Russian letters", string.Join(", ", onEn.Where(l => cy.IsMatch(l)).Take(10)), "");
        T.Is("127a [en] no translation or voice mod switched on", string.Join(", ", onEn.Where(ruOnly.Contains).Take(10)), "");
        T.True("127a [en] our transferred translations and the Russian names: off", !onEn.Contains(deltas?.Folder ?? "?") && !onEn.Contains(names));
        T.Is("127a [en] no Russian names plugin in plugins.txt", string.Join(", ", Lines(en, "plugins.txt").Where(l => l.Contains("RU_Names", StringComparison.OrdinalIgnoreCase))), "");
        T.True("127a [en] sLanguage=en", File.ReadAllText(Path.Combine(Mo2Profile.ProfileDir(en.S, en.M), "Fallout4Custom.ini")).Contains("sLanguage=en"));
        var ru = Install("ru");
        var onRu = Lines(ru, "modlist.txt").Where(l => l.StartsWith('+')).Select(l => l[1..]).ToList();
        T.True("127b [ru] the transferred translations and the Russian names are on", (deltas == null || onRu.Contains(deltas.Folder)) && (names.Length == 0 || onRu.Contains(names)),
            $"{deltas?.Folder} / {names}");
        T.True("127b [ru] translation mods on", onRu.Count(ruOnly.Contains) > 50, onRu.Count(ruOnly.Contains).ToString());

        // Diamond City Expansion: hidden in the about file, so nowhere for the player
        var hidden = Addons.HiddenFolders(Id);
        T.True("127c Diamond City Expansion and its translation are hidden", hidden.Contains("Diamond City Expansion") && hidden.Any(h => h.Contains("Diamond City Expansion") && h != "Diamond City Expansion"));
        var items = ModChoices.Items(ru.S, ru.M);
        T.Is("127c not in the mods window, so not in its counter or the authors list", string.Join(", ", items.Where(i => i.Folder.Contains("Diamond City", StringComparison.OrdinalIgnoreCase) || i.Name.Contains("Diamond City", StringComparison.OrdinalIgnoreCase))), "");
        ReportMask.Hidden = ReportMask.HiddenNames(Id);
        var log = "loaded Stm_DiamondCityExpansion.esp from mods\\Diamond City Expansion; RU - Diamond City Expansion (RU) on; crash in STM_DIAMONDCITYEXPANSION.ESP";
        var masked = ReportMask.Text(log);
        T.True("127d the error report names it nowhere (folder, translation, plugin, any case)", !masked.Contains("Diamond", StringComparison.OrdinalIgnoreCase), masked);
        var bin = ReportMask.Bytes(System.Text.Encoding.UTF8.GetBytes(log));
        T.True("127d the same through a report file's bytes", !System.Text.Encoding.UTF8.GetString(bin).Contains("Diamond", StringComparison.OrdinalIgnoreCase));
        ReportMask.Hidden = Array.Empty<string>();

        // rights not confirmed: never installed (the packs leave them out)
        var raw = Directory.GetFiles(Path.Combine(root, "data", "addons"), Id + "-*.json").Select(File.ReadAllText).ToList();
        var unconfirmed = raw.SelectMany(j => System.Text.RegularExpressions.Regex.Matches(j, "\"modFolder\":\\s*\"([^\"]+)\"(?:(?!\"modFolder\":).)*?\"status\":\\s*\"rightsUnconfirmed\"",
            System.Text.RegularExpressions.RegexOptions.Singleline).Select(x => x.Groups[1].Value)).Distinct().ToList();
        Console.WriteLine($"127e rights not confirmed in the data: {unconfirmed.Count}: {string.Join(", ", unconfirmed)}");
        var all = Addons.All(Id).SelectMany(a => a.Mods).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        T.Is("127e none of them in any pack the launcher installs", string.Join(", ", unconfirmed.Where(all.Contains)), "");
        T.Is("127e none of them in the profile", string.Join(", ", unconfirmed.Where(u => onRu.Contains(u) || onEn.Contains(u))), "");
        // the presets go in without The Eyes Of Beauty only in a test build. The need is in the data all along: the
        // launcher drops it only while the mod is left out, so it comes back by itself when the mark goes
        var fo4 = new Modlist { Id = Id, Game = "Fallout4", Installer = "nexus" };
        var waiting = raw.SelectMany(j => System.Text.RegularExpressions.Regex.Matches(j, "\"modFolder\":\\s*\"([^\"]+)\"(?:(?!\"modFolder\":).)*?\"dependsOn\":\\s*\\[([^\\]]*)\\]",
                System.Text.RegularExpressions.RegexOptions.Singleline)
            .Where(x => unconfirmed.Any(u => x.Groups[2].Value.Contains("\"" + u + "\""))).Select(x => x.Groups[1].Value)).Distinct().ToList();
        Console.WriteLine($"127i mods that need a mod left out (only a test build installs them so): {string.Join(", ", waiting)}");
        var mainFile = Path.Combine(OnlineData.AddonsCache, Id + "-main.json");
        var keep = File.ReadAllText(mainFile);
        File.WriteAllText(mainFile, keep.Replace("\"status\": \"rightsUnconfirmed\"", "\"status\": \"ready\""));
        var back = ModRules.Of(fo4);
        File.WriteAllText(mainFile, keep);
        var stillDropped = ModRules.Of(fo4);
        T.True("127i rights confirmed (the mark taken off): the presets need The Eyes Of Beauty again, by themselves",
            waiting.Count > 0 && waiting.All(w => back.Needs(w).Any(n => unconfirmed.Contains(n))) && waiting.All(w => !stillDropped.Needs(w).Any(n => unconfirmed.Contains(n))), string.Join(", ", waiting));
        var verNow = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(root, "src", "FunkyLauncher", "FunkyLauncher.csproj")), "<Version>([^<]+)</Version>").Groups[1].Value;
        // the marked mods and every mod that needs them never reach a player, in any variant
        var five = unconfirmed.Concat(waiting).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        T.Is($"127j version {verNow}: the marked mods and the ones that need them ({five.Count})", five.Count, 5);
        T.Is("127j none of them in any pack (builds: Funky's, Current, Build it yourself; without 18+ all come from the packs)", string.Join(", ", five.Where(all.Contains)), "");
        T.Is("127j none of them on in the RU or the EN profile", string.Join(", ", five.Where(f => onRu.Contains(f) || onEn.Contains(f))), "");
        var shown = ModChoices.Items(ru.S, ru.M).Concat(ModChoices.Items(en.S, en.M)).Select(i => i.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        T.Is("127j none of them in the mods window, RU or EN", string.Join(", ", five.Where(shown.Contains)), "");
        var withoutAdult = Addons.All(Id).SelectMany(a => a.Mods).Where(ModChoices.WithoutAdult(fo4)).Select(x => x.ModFolder);
        T.Is("127j none of them without 18+", string.Join(", ", five.Where(withoutAdult.Contains)), "");
        var src = Directory.GetFiles(Path.Combine(root, "src", "FunkyLauncher"), "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".cs") || f.EndsWith(".xaml"))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));
        T.Is("127j the mark itself is shown nowhere: no screen or text names it (Addon.cs only leaves the mod out)", string.Join(", ", src.Where(f => !f.EndsWith("Addon.cs") && File.ReadAllText(f).Contains("rightsUnconfirmed", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName)), "");

        // our service folders (CBBE captions, names, translations) are no row of "Build it yourself", not counted,
        // and go on and off with their mod
        const string Cbbe = "Caliente's Beautiful Bodies Enhancer -CBBE-";
        var foj = new Modlist { Id = Id, Game = "Fallout4", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "fo4-127j") };
        var sj = new Settings();
        var rows = ModChoices.Items(sj, foj);
        T.Is("127j no row for our service folders", string.Join(", ", rows.Where(i => i.Folder.StartsWith("FunkyPlay - 18+", StringComparison.OrdinalIgnoreCase)).Select(i => i.Folder)), "");
        var service = Addons.All(Id).SelectMany(a => a.Mods).Where(x => x.Install.Type == "bundled").ToList();
        // our own mods in place of authors' mods (FunkyTerminals and the others) are bundled too, but they are mods of the
        // modlist in their own right (in the approved list), not service folders
        var approvedFo4 = File.ReadAllLines(Path.Combine(BuildChoiceTests.RepoRoot(), "tests", "FunkyLauncher.Tests", "Approved", "fallout4.txt")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        T.Is("127j every bundled folder of ours names the mod it serves", string.Join(", ", service.Where(x => x.ForMod.Count == 0 && !approvedFo4.Contains(x.ModFolder)).Select(x => x.ModFolder)), "");
        var cbbeRow = rows.FirstOrDefault(i => i.Folder == Cbbe);
        var fixes = service.First(x => x.ModFolder == "FunkyPlay - 18+ Fixes");
        ModChoices.Save(sj, foj, new[] { (Cbbe, false) });
        var offWith = !ModChoices.Filter(sj, foj)(fixes);
        ModChoices.Save(sj, foj, new[] { (Cbbe, true) });
        var onWith = ModChoices.Filter(sj, foj)(fixes);
        T.True("127j the CBBE captions go off and on with CBBE", cbbeRow != null && (cbbeRow.Core ? onWith : offWith && onWith), $"row {cbbeRow != null}, core {cbbeRow?.Core}, off {offWith}, on {onWith}");

        // "Current" (0.1.6 with the player's choice) while 0.1.7 is in the catalog: "Verify files", "Reinstall" and the
        // mod list use the lists the installed version was made from (kept next to it); only "Update" takes the new ones
        var fok = new Modlist { Id = Id, Game = "Fallout4", Installer = "nexus", Version = "0.1.7", Status = "released", DefaultInstallDir = Path.Combine(data, "fo4-127k") };
        if (Directory.Exists(fok.DefaultInstallDir)) FunkyLauncher.Tests.Held.DeleteDir(fok.DefaultInstallDir, true);
        Directory.CreateDirectory(fok.DefaultInstallDir);
        File.WriteAllText(Path.Combine(fok.DefaultInstallDir, "ModOrganizer.exe"), "");
        var sk = new Settings();
        sk.MarkInstalled(fok, fok.DefaultInstallDir, "0.1.6", notify: false);
        var keptLists = Path.Combine(fok.DefaultInstallDir, ModlistRollback.ListsName);
        Directory.CreateDirectory(keptLists);
        // a kept copy as an install makes it (every list of that version), the base list then differs from 0.1.7's
        foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, Id + "-*.json")) File.Copy(f, Path.Combine(keptLists, Path.GetFileName(f)), true);
        var newMain = File.ReadAllText(Path.Combine(OnlineData.AddonsCache, Id + "-main.json"));
        var oldMain = System.Text.Json.Nodes.JsonNode.Parse(newMain)!;
        var oldMods = oldMain["mods"]!.AsArray();
        var dropped = oldMods[0]!["modFolder"]!.GetValue<string>();
        oldMods.RemoveAt(0);
        oldMods.Add(System.Text.Json.Nodes.JsonNode.Parse("{\"id\":\"Only In 0.1.6\",\"modFolder\":\"Only In 0.1.6\",\"archive\":{\"localFileName\":\"x.7z\"},\"install\":{\"type\":\"copyAll\"}}"));
        File.WriteAllText(Path.Combine(keptLists, Id + "-main.json"), oldMain.ToJsonString());
        var wasDir = Addons.InstalledListsDir;
        Addons.InstalledListsDir = id => id == Id ? ModlistRollback.InstalledLists(sk, fok) : null;
        try
        {
            var curMain = Addons.Base(Id)!.Mods.Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            T.True("127k \"Current\" 0.1.6 with 0.1.7 in the catalog: verify and reinstall use 0.1.6's own lists",
                sk.NewerVersion(fok) && curMain.Contains("Only In 0.1.6") && !curMain.Contains(dropped), $"newer {sk.NewerVersion(fok)}, old mod {curMain.Contains("Only In 0.1.6")}, new mod {curMain.Contains(dropped)}");
            var kItems = ModChoices.Items(sk, fok);
            T.True("127k ...and the mod list of \"Current\" too", kItems.Any(i => i.Folder == "Only In 0.1.6") && !kItems.Any(i => i.Folder == dropped),
                $"{kItems.Count} rows, old {kItems.Any(i => i.Folder == "Only In 0.1.6")}, new {kItems.Any(i => i.Folder == dropped)}, hidden {Addons.HiddenFolders(Id).Contains(dropped)}");
            Addons.CurrentFor = Id; // the install page while "Update to 0.1.7" is offered
            var upd = Addons.Base(Id)!.Mods.Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Addons.CurrentFor = null;
            T.True("127k only \"Update\" takes the 0.1.7 lists", !upd.Contains("Only In 0.1.6") && upd.Contains(dropped));
        }
        finally { Addons.InstalledListsDir = wasDir; Addons.CurrentFor = null; }

        // preset names: [archive path, Latin, Russian]
        var maps = Addons.All(Id).SelectMany(a => a.Mods).SelectMany(x => x.Install.Map).Where(p => p.Count > 2).ToList();
        var was = AddonService.RussianNames;
        AddonService.RussianNames = true;
        var ruNames = maps.Select(AddonService.MapTarget).ToList();
        AddonService.RussianNames = false;
        var enNames = maps.Select(AddonService.MapTarget).ToList();
        AddonService.RussianNames = was;
        T.True("127f three-string map entries: the Russian names for Russian on 1251, the Latin ones otherwise",
            (maps.Count >= 9 || maps.Count == 0 && !Addons.All(Id).SelectMany(a => a.Mods).Any(x => x.ModFolder.Contains("Presets"))) && ruNames.All(n => cy.IsMatch(n)) && enNames.All(n => !cy.IsMatch(n)), $"{maps.Count}: {string.Join(", ", enNames.Take(3))} / {string.Join(", ", ruNames.Take(3))}");
        var twoOnly = Addons.All(Id).SelectMany(a => a.Mods).SelectMany(x => x.Install.Map).Where(p => p.Count == 2).ToList();
        AddonService.RussianNames = true;
        T.True("127f a two-string entry keeps its one name in the Russian version too", twoOnly.All(p => AddonService.MapTarget(p) == p[1]));
        AddonService.RussianNames = was;
        var tenMale = Addons.All(Id).SelectMany(a => a.Mods).FirstOrDefault(x => x.Nexus?.ModId == 54364);
        T.True("127f 10 Male Presets keep the author's names", tenMale == null || tenMale.Install.Map.All(p => p.Count < 3 && !cy.IsMatch(string.Join("", p))),
            tenMale == null ? "not in the data" : string.Join(", ", tenMale.Install.Map.Select(p => p.Last()).Take(3)));

        // load: the game chat's marks win
        var loads = Addons.Loads(Id);
        var aboutLoads = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "data", "addons", Id + "-about.json"))).RootElement.GetProperty("mods")
            .EnumerateObject().Count(p => p.Value.ValueKind == System.Text.Json.JsonValueKind.Object && p.Value.TryGetProperty("load", out _));
        T.Is("127g every load mark of the about file is read", loads.Count, aboutLoads);
        // where the game chat's table of "Match to my PC" has the mod, its numbers win over the older marks
        var table = PcMatch.Load(Id);
        var wrong = items.Where(i => loads.TryGetValue(i.Folder, out var l) && i.Load != (PcMatch.Shown(table, i.Folder) ?? l)).Select(i => i.Folder).ToList();
        T.Is("127g the window shows the table or the marks, not the estimate", string.Join(", ", wrong.Take(5)), "");
        T.True("127g marks of all three levels are there", loads.Values.Any(l => l.Gpu == 2) && loads.Values.Any(l => l.Gpu == 1) && loads.Values.Any(l => l.Gpu == 0));

        // 127h: our CBBE slider captions. "18+ Fixes" (English) with 18+ in both versions, "18+ RU" only in
        // the Russian one and only with CBBE; the own files never lay them down on their own
        var fix = Addons.All(Id).FirstOrDefault(a => a.Mods.Any(x => x.ModFolder == "FunkyPlay - 18+ Fixes"));
        var ruCap = ruPack.Mods.FirstOrDefault(x => x.ModFolder == "FunkyPlay - 18+ RU");
        T.True("127h 18+ Fixes is a bundled mod of the 18+ pack, 18+ RU a bundled translation for CBBE",
            fix?.AddonId == Addons.Adult(Id)?.AddonId && ruCap is { Install.Type: "bundled" } && ruCap.ForMod.SequenceEqual(new[] { "Caliente's Beautiful Bodies Enhancer -CBBE-" }), fix?.AddonId ?? "no pack");
        T.True("127h [en] 18+ RU off, 18+ Fixes on; [ru] both on", !onEn.Contains("FunkyPlay - 18+ RU") && onEn.Contains("FunkyPlay - 18+ Fixes")
            && onRu.Contains("FunkyPlay - 18+ RU") && onRu.Contains("FunkyPlay - 18+ Fixes"));
        var ml = order.Modlist;
        T.True("127h both above the 18+ mods", ml.IndexOf("FunkyPlay - 18+ RU") >= 0 && ml.IndexOf("FunkyPlay - 18+ Fixes") >= 0
            && Math.Max(ml.IndexOf("FunkyPlay - 18+ RU"), ml.IndexOf("FunkyPlay - 18+ Fixes")) < ml.IndexOf("Caliente's Beautiful Bodies Enhancer -CBBE-"));
        var own = Path.Combine(data, "fo4-127-own");
        if (Directory.Exists(own)) FunkyLauncher.Tests.Held.DeleteDir(own, true);
        Directory.CreateDirectory(own);
        var errs = new List<string>();
        var wasLocal = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL");
        Environment.SetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL", root); // the own.zip of the branch, as the launcher reads it
        NexusInstallService.ApplyOwnFiles(own, order, errs);
        T.True("127h the own files lay down Fallout 4 Fixes but neither caption folder", errs.Count == 0 && Directory.Exists(Path.Combine(own, "mods", "FunkyPlay - Fallout 4 Fixes"))
            && !Directory.Exists(Path.Combine(own, "mods", "FunkyPlay - 18+ RU")) && !Directory.Exists(Path.Combine(own, "mods", "FunkyPlay - 18+ Fixes")), string.Join("; ", errs));
        foreach (var (folder, file, sha) in new[] { ("FunkyPlay - 18+ Fixes", "CBBE_en.txt", "338b68b5a2b956e3f0d32d243afa06fef4b566e42d3c2096f930aa410154199c"),
                                                    ("FunkyPlay - 18+ RU", "CBBE_ru.txt", "277a6331287c4f7c25ff8bcaa40c549d6839451bbcfe1c86c1cd79bf0fa4db9f") })
        {
            NexusInstallService.ExtractOwnFolder(own, order, folder, errs);
            var f = Path.Combine(own, "mods", folder, "Interface", "Translations", file);
            T.True($"127h {folder}: laid down when wanted, the file byte for byte", File.Exists(f) && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))).ToLowerInvariant() == sha);
        }
        // 12 own mods of Atomic Nights,
        // laid out as in the profile he tested (OwnModsTest)
        {
            const string Tag = " (FunkyPlay 25.12)";
            var folders = new[] { "FunkyPuddles", "FunkyBrutality", "FunkyDarkNights", "FunkyStillWires", "FunkyVertibirds", "FunkyAffinity", "FunkyFOV", "FunkyLocksmith", "FunkyLegendary", "FunkyRaidAlert", "FunkyQuietSettlements", "FunkyRagdoll" };
            var plugins = new[] { "FunkyRagdoll", "FunkyQuietSettlements", "FunkyRaidAlert", "FunkyLegendary", "FunkyLocksmith", "FunkyFOV", "FunkyAffinity", "FunkyVertibirds", "FunkyStillWires", "FunkyDarkNights", "FunkyBrutality", "FunkyPuddles" }.Select(x => x + ".esp").ToList();
            var ruText = new[] { "FunkyPuddles", "FunkyVertibirds", "FunkyAffinity", "FunkyFOV", "FunkyLocksmith", "FunkyLegendary", "FunkyRaidAlert" };
            var gone = new[] { "Simple FOV Slider", "RU - Simple FOV Slider - RU MCM", "Visible Companion Affinity", "RU - Visible Companion Affinity RUS", "Darker Nights", "RU - Darker Nights RU - 1.12p1",
                "Quieter Settlements", "Legendary Modification", "RU - Legendary Modification RUS", "Locksmith - Lock Your Doors 'n' Containers", "RU - Locksmith - Russian Translate",
                "Shaikujin's Better warning for settlements being attacked", "RU - Shaikujin's Better warning for settlements being attacked - RU", "Puddle Reflection Flicker Fix",
                "Realistic Ragdoll Force", "Live Dismemberment", "This Made My Spline Stiff" };
            var allMods = Addons.All(Id).SelectMany(a => a.Mods).ToList();
            T.Is("127m the 17 folders the own mods stand for are in no list and no order any more", string.Join(", ", gone.Where(g => allMods.Any(x => x.ModFolder == g) || order.Modlist.Contains(g))), "");
            T.Is("127m ...and an update switches each of them off (dropped)", string.Join(", ", gone.Where(g => !order.Dropped.Contains(g))), "");
            T.True("127m Durable Vertibirds stays, as in the tested profile", allMods.Any(x => x.ModFolder == "Durable Vertibirds") && order.Plugins.Contains("DV-Durable Vertibirds.esp"));
            string PackOf(string f) => Addons.All(Id).First(a => a.Mods.Any(x => x.ModFolder == f)).AddonId;
            T.Is("127m each own mod is in the pack its authors' mod was in (the Fallout 4 chat: one for one, no new mod in a version that had none)",
                string.Join(" ", new[] { "FunkyRagdoll", "FunkyBrutality", "FunkyStillWires", "FunkyFOV", "FunkyPuddles", "FunkyVertibirds" }.Select(f => PackOf(f + Tag))),
                "fallout4-high fallout4-adult fallout4-upscaling fallout4-main fallout4-main fallout4-main");
            T.Is("127m the folders are the top of the order, the Russian text above its mod", string.Join("|", order.Modlist.Take(19)),
                string.Join("|", folders.Where(ruText.Contains).Select(f => f + " RU" + Tag).Concat(folders.Select(f => f + Tag))));
            T.True("127m the 12 plugins are not in the plain order: they load after everything", order.PluginsLast.SequenceEqual(plugins) && !order.Plugins.Any(p => plugins.Contains(p, StringComparer.OrdinalIgnoreCase)));
            List<string> On((Settings S, Modlist M) w) => Lines(w, "plugins.txt").Where(l => l.StartsWith('*')).Select(l => l[1..]).ToList();
            var pEn = On(en); var pRu = On(ru);
            T.Is("127n [en] the 12 own plugins are on and the last ones, in the tested order", string.Join(" ", pEn.TakeLast(12)), string.Join(" ", plugins));
            T.Is("127n [ru] the same, and after the Russian names plugin", string.Join(" ", pRu.TakeLast(13)), "FunkyPlay_RU_Names_1.esp " + string.Join(" ", plugins));
            T.Is("127n [en] no Russian text folder of an own mod is on", string.Join(", ", onEn.Where(f => f.Contains(" RU" + Tag))), "");
            T.Is("127n [ru] all seven are on", onRu.Count(f => f.Contains(" RU" + Tag)), 7);
            T.Is("127n none of the 17 gone plugins is listed", string.Join(", ", new[] { "Simple FOV Slider.esp", "VisibleCompanionAffinity.esp", "DarkerNights.esp", "LegendaryModification.esp", "Locksmith.esp", "SkjAlert_All_DLC.esp",
                "PuddleReflectionFix.esp", "dD-Realistic Ragdoll Force.esp", "Stiff Splines.esp", "Live Dismemberment - RegularNoHeadshots.esp", "Quieter Settlements - Vanilla.esp" }
                .Where(p => order.Plugins.Contains(p, StringComparer.OrdinalIgnoreCase) || allMods.Any(x => x.Plugins.Contains(p, StringComparer.OrdinalIgnoreCase)))), "");
            // the files themselves, from the launcher's own archive
            T.True("127o the licence and the readme of the own mods lie in the build's folder (25.12)",
                File.Exists(Path.Combine(own, "FunkyPlay-Fallout4-mods-LICENSE.txt")) && File.Exists(Path.Combine(own, "FunkyPlay-Fallout4-mods-README.txt"))
                && File.ReadAllText(Path.Combine(own, "FunkyPlay-Fallout4-mods-LICENSE.txt")).Contains("not covered by the GPL"));
            T.True("127o ...and no own mod is laid down by itself: the lists switch them on", !folders.Any(f => Directory.Exists(Path.Combine(own, "mods", f + Tag))));
            var cyr = new System.Text.RegularExpressions.Regex("[А-Яа-яЁё]{3,}");
            var bad = new List<string>();
            foreach (var x in allMods.Where(x => x.ModFolder.EndsWith(Tag)))
            {
                var ok = NexusInstallService.ExtractOwnFolder(own, order, x.ModFolder, errs);
                var dir = Path.Combine(own, "mods", x.ModFolder);
                if (!ok || x.Plugins.Any(pl => !File.Exists(Path.Combine(dir, pl)))) { bad.Add(x.ModFolder + ": not laid down"); continue; }
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    var bytes = File.ReadAllBytes(f);
                    var text = f.EndsWith(".json") || f.EndsWith(".ini") ? File.ReadAllText(f) : System.Text.Encoding.UTF8.GetString(bytes);
                    // nothing Russian for an English player: the English folders hold no Russian letter (plugins and scripts keep text as UTF-8 too)
                    if (!x.ModFolder.Contains(" RU" + Tag) && cyr.IsMatch(text))  // three in a row: a lone pair of bytes in a binary record is not a word bad.Add(Path.GetRelativePath(own, f) + ": Russian letters");
                    // no PC name, user or disk path in a compiled script
                    if (f.EndsWith(".pex") && new[] { "DESKTOP-", @"C:\", @"Users\" }.Any(t => System.Text.Encoding.Latin1.GetString(bytes).Contains(t.Replace(@"\\", @"\")))) bad.Add(Path.GetRelativePath(own, f) + ": a path or a PC name");
                }
            }
            T.Is("127o every own mod comes out of the launcher's archive whole; the English ones without a Russian letter, the scripts without our PC's name", string.Join("; ", bad), "");
            T.Is("127o 12 mods and 7 Russian text folders", allMods.Count(x => x.ModFolder.EndsWith(Tag)), 19);
            T.True("127o a Russian text folder holds only what differs (the plugin or the menu), never a second copy of the whole mod",
                !File.Exists(Path.Combine(own, "mods", "FunkyFOV RU" + Tag, "FunkyFOV.esp")) && File.Exists(Path.Combine(own, "mods", "FunkyFOV RU" + Tag, "MCM", "Config", "FunkyFOV", "config.json"))
                && File.Exists(Path.Combine(own, "mods", "FunkyLegendary RU" + Tag, "FunkyLegendary.esp")));
        }
        // 209: "Check files" looks at our own folders too, the bundled ones stay with the lists
        string Own(ModOrder o) => string.Join("|", NexusInstallService.OwnFolders(own, o).Where(x => x.Gone.Count > 0).Select(x => x.Folder + ": " + string.Join(",", x.Gone)));
        T.Is("209 Fallout 4: one own folder is checked, the caption folders are not", string.Join("|", NexusInstallService.OwnFolders(own, order).Select(x => x.Folder)), "FunkyPlay - Fallout 4 Fixes");
        T.Is("209b all its files are there", Own(order), "");
        var o251 = System.Text.Json.JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(Path.Combine(root, "data", "addons", "neon-nights-251-order.json")))!;
        NexusInstallService.ApplyOwnFiles(own, o251, errs);
        var ownNames = NexusInstallService.OwnFolders(own, o251).Select(x => x.Folder).ToList();
        T.Is("209c Cyberpunk 2.51: every own folder of the order is checked", string.Join(", ", o251.OwnFolders.Where(f => !ownNames.Contains(f))), "");
        T.Is("209d laid down whole: nothing is missing", Own(o251), "");
        var axl = Directory.EnumerateFiles(Path.Combine(own, "mods", "ArchiveXL 1.29.1 + FunkyFix (16.12)"), "ArchiveXL.dll", SearchOption.AllDirectories).First();
        File.Delete(axl);
        T.Is("209e ArchiveXL's program file gone (an antivirus): said by name", Own(o251), "ArchiveXL 1.29.1 + FunkyFix (16.12): ArchiveXL.dll");
        NexusInstallService.ApplyOwnFiles(own, o251, errs);
        T.True("209f the install lays it down again", File.Exists(axl) && Own(o251) == "" && errs.Count == 0, string.Join("; ", errs));
        var lua = Directory.EnumerateFiles(Path.Combine(own, "mods", "Neon Nights - Defaults"), "*", SearchOption.AllDirectories).First(f => !f.EndsWith("meta.ini"));
        File.AppendAllText(lua, " ");
        T.Is("209g a settings file changed by playing is no error", Own(o251), "");
        Environment.SetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL", wasLocal);
        FunkyLauncher.Tests.Held.DeleteDir(own, true);

        foreach (var w in new[] { en, ru }) { FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir, true); FunkyLauncher.Tests.Held.DeleteDir(w.M.DefaultInstallDir + "-game", true); }
    }
}
