// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// The launcher's automatic tests: every fixed case becomes a
// test here, so it does not come back. A throwaway data folder, a fake wabbajack-cli and a throwaway Nexus login file:
// nothing of this PC's real launcher data, Wabbajack login or the network is touched.
using FunkyLauncher.Tests;

// started by the tests in place of BodySlide.exe (see BodySlideStandIn)
if (args.Length > 0 && args[0] == "--groupbuild") return BodySlideStandIn.Run(args);

// the release check of the clean copy (see ReleaseCheck): FL_RELEASE_CHECK=<the copy's root>
if (Environment.GetEnvironmentVariable("FL_RELEASE_CHECK") is { Length: > 0 } checkDir) return FunkyLauncher.Tests.ReleaseCheck.Run(checkDir);
// FL_SCRUB_SOURCES=<the copy's root>: our marks out of the comments (see SourceScrub)
if (Environment.GetEnvironmentVariable("FL_SCRUB_SOURCES") is { Length: > 0 } srcDir) { FunkyLauncher.Tests.SourceScrub.Run(srcDir); return 0; }
// FL_SCRUB_ADDONS=<the release tree's addons folder> takes our working notes out of its lists (release step)
if (Environment.GetEnvironmentVariable("FL_SCRUB_ADDONS") is { Length: > 0 } scrubDir)
{
    var n = 0;
    foreach (var f in Directory.GetFiles(scrubDir, "*.json", SearchOption.AllDirectories))
    {
        var was = File.ReadAllText(f);
        var now = FunkyLauncher.Core.PublicData.Scrub(was);
        if (now != was) { File.WriteAllText(f, now); n++; }
    }
    Console.WriteLine($"scrubbed {n} lists in {scrubDir}");
    return 0;
}
var data = Path.Combine(Path.GetTempPath(), "fl-tests-" + Environment.ProcessId);
Directory.CreateDirectory(data);
Environment.SetEnvironmentVariable("FUNKYLAUNCHER_DATA", data);
Environment.SetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX", "1"); // nothing outside the test folder is written (SafeFile.Guard)
try
{
    // FL_ONLY=gta,onpc runs only those groups; FL_REPEAT=100 runs them again and again (a test that fails now and then)
    var only = (Environment.GetEnvironmentVariable("FL_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var repeat = int.TryParse(Environment.GetEnvironmentVariable("FL_REPEAT"), out var rp) && rp > 1 ? rp : 1;
    var groups = new (string Name, Action<string> Run)[]
    {
        ("download", DownloadTests.Run), ("check", CheckTests.Run), ("buildchoice", BuildChoiceTests.Run), ("match", PcMatchTests.Run), ("neonfollow", NeonFollowersTests.Run),
        ("delta", DeltaTests.Run), ("stats", StatsTests.Run), ("measure", MeasureTests.Run), ("deltamore", DeltaMoreTests.Run), ("help", HelpButtonsTests.Run), ("alive", GameAliveTests.Run), ("signs", RunSignsTests.Run), ("live", LiveWindowTests.Run), ("netretry", NetRetryTests.Run), ("lhud", LimitedHudTests.Run), ("gta", GtaTests.Run), ("onpc", OnPcTests.Run), ("easy", EasyInstallTests.Run), ("sizes", SizesReport.Run), ("starfield", StarfieldTests.Run), ("realfolders", RealFolderTests.Run), ("ready251", ReadyFolderTests.Run), ("voice", VoiceTests.Run), ("runner", RunnerTests.Run), ("english", EnglishOnlyTests.Run), ("saves", d => { ProfileSavesTests.Run(d); TakeSavesTests.Run(d); }),
        // the launcher built as for players has no shots mode (only -p:FunkyShots=true builds it in)
        ("noshots", _ => T.Is("noshots: the player's build has no shots code",
            typeof(FunkyLauncher.MainWindow).GetMethod("ShotGtaBuildsAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) == null, true)),
        // "Update" only when the build has a new version since it was installed
        // the first start with the mod loader crashes in System Init once; the launcher starts it again
        ("gtafirstrun", _ =>
        {
            var dir = Path.Combine(data, "gtafirstrun");
            Directory.CreateDirectory(dir);
            T.Is("gtafirstrun: no mod loader: not a first start", FunkyLauncher.Services.GtaFirstRun.IsFirstStart(dir), false);
            File.WriteAllText(Path.Combine(dir, "DSOUND.dll"), "");
            T.Is("gtafirstrun: the loader without its cache: first start", FunkyLauncher.Services.GtaFirstRun.IsFirstStart(dir), true);
            File.WriteAllText(Path.Combine(dir, FunkyLauncher.Services.GtaFirstRun.Cache), "");
            T.Is("gtafirstrun: the loader with its cache: not a first start", FunkyLauncher.Services.GtaFirstRun.IsFirstStart(dir), false);
            var since = DateTime.Now.AddSeconds(-5);
            var note = Path.Combine(dir, "crashcontext.log");
            File.WriteAllText(note, "###### DEBUG INFO ######\n\n============ SYSTEM INFO ============\nGame State : System Init\nSystem Time (0h 0m 0s)\n");
            T.Is("gtafirstrun: crash note in System Init after Play", FunkyLauncher.Services.GtaFirstRun.CrashedInInit(since, note), true);
            T.Is("gtafirstrun: crash note older than Play does not count", FunkyLauncher.Services.GtaFirstRun.CrashedInInit(DateTime.Now.AddMinutes(1), note), false);
            File.WriteAllText(note, "###### DEBUG INFO ######\n\n============ SYSTEM INFO ============\nGame State : Game Running\n");
            T.Is("gtafirstrun: a crash while playing does not restart", FunkyLauncher.Services.GtaFirstRun.CrashedInInit(since, note), false);
            T.Is("gtafirstrun: no crash note: no restart", FunkyLauncher.Services.GtaFirstRun.CrashedInInit(since, Path.Combine(dir, "none.log")), false);
        }),
        ("startfail", StartFailTests.Run), ("mo2", Mo2FilesTests.Run),
        ("exit", _ =>
        {
            string Src(params string[] p) => File.ReadAllText(Path.Combine(new[] { BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher" }.Concat(p).ToArray()));
            var ask = Src("Views", "BeforeInstallWindow.cs");
            var body = ask[ask.IndexOf("public static bool Ask(", StringComparison.Ordinal)..];
            body = body[..body.IndexOf("w.ShowDialog()", StringComparison.Ordinal)];
            T.Is("exit: every early return of Ask closes the window it made (one never shown kept the launcher running)",
                System.Text.RegularExpressions.Regex.Matches(body, @"return (true|false);").Count == System.Text.RegularExpressions.Regex.Matches(body, @"w\.Close\(\); return (true|false);").Count, true);
            var main = Src("MainWindow.xaml.cs");
            T.True("exit: the main window closed for real ends the launcher", main.Contains("Closed += (_, _) =>") && main.Contains("launcher closed by its window: exiting")
                && System.Text.RegularExpressions.Regex.IsMatch(main, @"launcher closed by its window: exiting""\);\s*_tray\?\.Dispose\(\); _tray = null;\s*Application\.Current\?\.Shutdown\(\);"));
            T.True("exit: hidden to the tray only with a tray icon (it has Exit)", main.Contains("if (TrayOn && !_exiting) { e.Cancel = true; Hide();") && main.Contains("menu.Items.Add(Loc.T(\"tray.exit\")"));
            // every window made in the app is shown (or closed) in the same method: a made-and-dropped window keeps WPF running
            var dropped = new List<string>();
            foreach (var f in Directory.EnumerateFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher"), "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains("\\obj\\") && !f.Contains("\\bin\\") && !f.Contains("Shots")))
            {
                var text = File.ReadAllText(f);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"(?<v>\w+) = new (?<t>\w*Window)\("))
                {
                    var rest = text[m.Index..];
                    var end = rest.IndexOf("\n    }", StringComparison.Ordinal);
                    var method = end > 0 ? rest[..end] : rest;
                    var v = m.Groups["v"].Value;
                    var before = text[..m.Index];
                    var inShots = before.LastIndexOf("ForShots(", StringComparison.Ordinal) > before.LastIndexOf("\n    public ", StringComparison.Ordinal)
                        && before.LastIndexOf("ForShots(", StringComparison.Ordinal) > before.LastIndexOf("\n    private ", StringComparison.Ordinal);
                    if (inShots) continue;
                    if (!System.Text.RegularExpressions.Regex.IsMatch(method, @"\b" + v + @"\.(Show|ShowDialog|Close)\(")) dropped.Add(Path.GetFileName(f) + ": " + v);
                }
            }
            T.Is("exit: no window made and left unshown", string.Join(", ", dropped), "");
        }),
        ("gtabuttons", _ =>
        {
            // every state of the window, worked out as Render does it
            var bad = new List<string>();
            foreach (var inGame in new[] { false, true }) foreach (var current in new[] { false, true }) foreach (var aside in new[] { false, true })
            foreach (var pending in new[] { false, true }) foreach (var blocked in new[] { false, true }) foreach (var busy in new[] { false, true })
            foreach (var fetching in new[] { false, true }) foreach (var unfinished in new[] { false, true }) foreach (var update in new[] { false, true }) foreach (var installed in new[] { false, true })
            {
                if (inGame && (aside || !installed) || fetching && !busy || update && (!inGame || current) || current && !inGame && !aside) continue;
                var r = FunkyLauncher.Views.GtaWindow.RowOf(inGame, current, aside, pending, !pending && !blocked && !aside, !pending && (inGame || aside), busy, fetching, unfinished, update, installed);
                var what = $"inGame={inGame} current={current} aside={aside} pending={pending} blocked={blocked} busy={busy} fetching={fetching} unfinished={unfinished} update={update}";
                var pink = (r.Install && r.InstallMain ? 1 : 0) + (r.Play && r.PlayMain ? 1 : 0);
                // a broken-off switch has its own pink Continue on its card; while files are put in there is nothing to press
                var want = pending && !fetching || busy && !fetching ? 0 : 1;
                if (pink != want) bad.Add($"{pink} pink: {what}");
                var waits = !inGame && !aside && blocked;
                if (r.Install && !r.InstallOn && !waits) bad.Add("dead INSTALL: " + what);
                if (aside && !fetching && r.Install) bad.Add("INSTALL of a build set aside: " + what);
            }
            T.Is("gtabuttons: one pink button in every state, no button that cannot be pressed", string.Join(" | ", bad.Take(5)), "");
            var pack = Path.Combine(FunkyLauncher.Core.OnlineData.AddonsCache, FunkyLauncher.Services.GtaInstallService.PackFile("main"));
            Directory.CreateDirectory(Path.GetDirectoryName(pack)!);
            File.WriteAllText(pack, "{\"addonId\":\"gta5\",\"listVersion\":\"0.2.0\",\"mods\":[]}");
            try
            {
                var s = new FunkyLauncher.Core.Settings();
                const string f = FunkyLauncher.Services.GtaInstallService.BuildFunky, c = FunkyLauncher.Services.GtaInstallService.BuildCustom;
                T.Is("gtabuttons: installed before (no version kept): no Update", FunkyLauncher.Services.GtaInstallService.HasUpdate(s, f), false);
                FunkyLauncher.Services.GtaInstallService.MarkInstalled(s, f);
                T.Is("gtabuttons: just installed: no Update", FunkyLauncher.Services.GtaInstallService.HasUpdate(s, f), false);
                File.WriteAllText(pack, "{\"addonId\":\"gta5\",\"listVersion\":\"0.2.1\",\"mods\":[]}");
                T.Is("gtabuttons: a new version of the pack: Update", FunkyLauncher.Services.GtaInstallService.HasUpdate(s, f), true);
                FunkyLauncher.Services.GtaInstallService.MarkInstalled(s, c);
                FunkyLauncher.Services.GtaInstallService.CustomChoices(s)["LSPatrol"] = true;
                T.Is("gtabuttons: Build it yourself, a mod switched on and not installed: Update", FunkyLauncher.Services.GtaInstallService.HasUpdate(s, c), true);
                T.Is("gtabuttons: Current never says Update", FunkyLauncher.Services.GtaInstallService.HasUpdate(s, FunkyLauncher.Services.GtaInstallService.BuildCurrent), false);
            }
            finally { File.Delete(pack); }
        }),
    };
    for (var i = 0; i < repeat; i++)
    {
        var dir = repeat > 1 ? Path.Combine(data, "run" + i) : data;
        Directory.CreateDirectory(dir);
        foreach (var (name, run) in groups)
            if (only.Count == 0 && name != "sizes" || only.Contains(name)) run(dir); // "sizes" is a report, asked by name only
    }
}
catch (Exception e)
{
    T.Fail("crash", e.ToString());
}
finally
{
    try { FunkyLauncher.Tests.Held.DeleteDir(data, true); } catch { }
}
Console.WriteLine(T.Fails == 0 ? $"ALL PASSED ({T.Count})" : $"FAILED: {T.Fails} of {T.Count}");
return T.Fails == 0 ? 0 : 1;

namespace FunkyLauncher.Tests
{
    /// <summary>The checks' own counter and output.</summary>
    public static class T
    {
        public static int Count, Fails;
        public static void Is(string name, object? got, object? want, bool extra = true, string note = "")
        {
            Count++;
            var ok = Equals(got?.ToString(), want?.ToString()) && extra;
            if (!ok) Fails++;
            Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name}: {got} (want {want}){(note.Length > 0 ? " " + note : "")}");
        }
        public static void True(string name, bool ok, string note = "") => Is(name, ok, true, true, note);
        public static void Fail(string name, string why) { Count++; Fails++; Console.WriteLine($"FAIL {name}: {why}"); }
    }
}
