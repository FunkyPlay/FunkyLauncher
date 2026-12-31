// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// nothing before "Allow", no number before "Allow", the switch
// really switches off, no personal data in a signal, no network breaks nothing.
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

internal static class StatsTests
{
    public static void Run(string data)
    {
        var lang = Loc.Lang;
        var cap = new List<string>();
        Stats.Captured = cap;
        try
        {
            // 1) not answered: nothing is sent and no number is made
            var s = new Settings();
            T.True("st1 the window is asked on the first start", Stats.ShouldAsk(s));
            Stats.Opened(s); Stats.Send("alive"); Stats.Send("install_start", "starfield");
            T.Is("st1a not answered: nothing sent", cap.Count, 0);
            T.Is("st1b not answered: no number", s.StatsInstall, "");

            // 2) "Not now": nothing, no number, not asked again in this version, asked again after an update
            Stats.Answer(s, false);
            Stats.Send("open"); Stats.Send("play", "neon-nights-251");
            T.Is("st2 Not now: nothing sent", cap.Count, 0);
            T.Is("st2a Not now: no number", s.StatsInstall, "");
            T.True("st2b Not now: not asked again in this version", !Stats.ShouldAsk(s));
            s.StatsAsked = "0.1.30|" + Stats.ConsentVersion;
            T.True("st2c Not now: asked again after an update", Stats.ShouldAsk(s));

            // 3) "Allow": a random number of its own, "open" goes
            Stats.Answer(s, true);
            T.True("st3 Allow: a 32-character random number", Regex.IsMatch(s.StatsInstall, "^[0-9a-f]{32}$"));
            T.True("st3a Allow: not asked again", !Stats.ShouldAsk(s));
            T.True("st3b Allow: open sent", cap.Count == 1 && cap[0].Contains("\"event\":\"open\""));
            var s2 = new Settings(); Stats.Answer(s2, true);
            T.True("st3c two installs get two numbers", s2.StatsInstall != s.StatsInstall);
            Stats.Captured = cap = new List<string>();
            Stats.Start(s);

            // 4) the body: only the agreed fields; a path, a name or Cyrillic in the ids never goes
            s.InstalledVersions["starfield"] = "0.2.0-test2";
            s.InstalledVersions[@"C:\Users\Player\Games"] = "1";
            s.InstalledVersions["моя сборка"] = "1";
            s.InstalledVersions["fallout4"] = @"C:\Games\My Modlist";
            Loc.Set("ru");
            var body = Stats.Body(s, "install_error", "starfield", "download");
            using (var d = JsonDocument.Parse(body))
            {
                var keys = d.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(x => x).ToList();
                T.Is("st4 only the agreed fields", string.Join(",", keys), "build,event,install,installed,lang,launcher,step,versions");
                T.Is("st4a installed: only modlist ids", string.Join(",", d.RootElement.GetProperty("installed").EnumerateArray().Select(x => x.GetString())), "fallout4,starfield");
                T.True("st4b a path as a version is left out", !d.RootElement.GetProperty("versions").TryGetProperty("fallout4", out _));
            }
            var user = Environment.UserName; var pc = Environment.MachineName;
            foreach (var ev in new[] { "open", "alive", "close", "install_start", "install_done", "install_error", "update_done", "play", "play_result" })
            {
                var b = Stats.Body(s, ev, "starfield", "disk", ev == "play_result" ? true : null);
                var bad = new List<string>();
                if (b.Contains(@":\") || b.Contains(@"\\") || b.Contains("/Users/")) bad.Add("path");
                if (user.Length > 2 && b.Contains(user, StringComparison.OrdinalIgnoreCase)) bad.Add("user");
                if (pc.Length > 2 && b.Contains(pc, StringComparison.OrdinalIgnoreCase)) bad.Add("pc");
                if (Regex.IsMatch(b, "[а-яА-ЯёЁ@]")) bad.Add("text");
                if (Regex.IsMatch(b, "nexus|apikey|token|mail|save|chat", RegexOptions.IgnoreCase)) bad.Add("account");
                T.Is($"st4c {ev}: nothing personal", string.Join(",", bad), "");
            }
            T.Is("st4d an error's text never goes, only its kind", Stats.StepOf(new IOException(@"C:\Users\Player\file.txt is in use")), "install");
            T.Is("st4e disk full", Stats.StepOf(new IOException("x", unchecked((int)0x80070070))), "disk");
            T.Is("st4f a check", Stats.StepOf(new GameCheckException("Cyberpunk 2.5 найден")), "check");
            T.Is("st4j an update that failed has codes of its own", Stats.Step(true, "download") + "|" + Stats.Step(false, "manual"), "upd_download|manual");
            T.True("st4k ...and they pass the filter", Stats.Body(s, "install_error", "starfield", "upd_manual").Contains("upd_manual"));
            T.True("st4g a step that is text is left out", !Stats.Body(s, "install_error", "starfield", @"C:\temp").Contains("step"));
            Stats.Playing = "neon-nights-251";
            T.True("st4h alive says which modlist is running", Stats.Body(s, "alive").Contains("\"build\":\"neon-nights-251\"") && Stats.Body(s, "alive").Contains("\"playing\":true"));
            Stats.Playing = null;
            T.True("st4i alive without a game", Stats.Body(s, "alive").Contains("\"playing\":false") && !Stats.Body(s, "alive").Contains("build"));

            // 9) 29.12 GTA V Funky: the same signals as the other modlists
            cap.Clear();
            string Ev() => string.Join(" ", cap.Select(x => { using var d = JsonDocument.Parse(x); var e = d.RootElement; string G(string k) => e.TryGetProperty(k, out var v) ? ":" + v : ""; return e.GetProperty("event").GetString() + G("build") + G("step") + G("ok"); }));
            var gi = new GtaStats.Install(false); gi.Done(); gi.Start(); gi.Start(); gi.Done(); gi.Failed("install");
            T.Is("st9 GTA: one start, one end", Ev(), "install_start:gta5 install_done:gta5"); cap.Clear();
            var gu = new GtaStats.Install(true); gu.Start(); gu.Failed("manual"); gu = new GtaStats.Install(true); gu.Start(); gu.Done();
            T.Is("st9a GTA: an update has names of its own", Ev(), "update_start:gta5 install_error:gta5:upd_manual update_start:gta5 update_done:gta5");
            GtaInstallService.SwitchCheck Chk(bool space, params string[] miss) => new(false, @"C:\Games", new(), miss.ToList(), 0, 0, space);
            T.Is("st9b GTA: the check's step", string.Join(",", GtaStats.StepOf(Chk(true, "a"), null), GtaStats.StepOf(Chk(false, "a"), null), GtaStats.StepOf(Chk(false, "a"), "manual"), GtaStats.StepOf(Chk(false), "manual")), "disk,download,manual,check");
            GtaInstallService.SwitchResult Res(GtaInstallService.Result? i) => new(false, new() { @"D:\My Games\x is in use" }, new(), false, i);
            T.Is("st9c GTA: the switch's step", string.Join(",", GtaStats.StepOf(Res(null), "download"), GtaStats.StepOf(Res(new(1, new(), new() { "x" }, new())), null), GtaStats.StepOf(Res(new(1, new(), new() { "x" }, new())), "download")), "install,install,download");
            var ms = TimeSpan.FromMilliseconds(5); var tick = 0; var seen = new List<string?>();
            cap.Clear();
            // comes up at the 3rd look, closes, comes back (the launcher's second start), closes for good
            GtaStats.PlayAsync(() => { seen.Add(Stats.Playing); return ++tick is 3 or 4 or 7 or 8; }, ms, TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(400)).GetAwaiter().GetResult();
            T.Is("st9d GTA: play and one result", Ev(), "play:gta5 play_result:gta5:True");
            T.True("st9e GTA: \"playing\" only while it runs, a second start too", seen[3] == "gta5" && seen[5] == null && seen[7] == "gta5" && Stats.Playing == null);
            cap.Clear();
            GtaStats.PlayAsync(() => false, ms, TimeSpan.FromMilliseconds(40), ms).GetAwaiter().GetResult();
            T.Is("st9f GTA: did not come up", Ev(), "play:gta5 play_result:gta5:False");
            T.True("st9g GTA: nothing personal", !cap.Any(x => x.Contains(@":\\") || x.Contains("Games")) && !Stats.Body(s, "install_error", "gta5", "manual").Contains(user, StringComparison.OrdinalIgnoreCase));
            cap.Clear();
            var off = new Settings(); Stats.Start(off);
            new GtaStats.Install(false).Start(); var on = 0; GtaStats.PlayAsync(() => ++on < 4, ms, ms, ms).GetAwaiter().GetResult();
            T.Is("st9h GTA: without \"Allow\" nothing is sent", cap.Count, 0);
            Stats.Start(s);

            // 5) the switch switches off at once: "close" once, then nothing
            Stats.SetOn(s, false);
            T.True("st5 switched off: close sent once", cap.Count == 1 && cap[0].Contains("\"event\":\"close\""));
            Stats.Send("alive"); Stats.Send("play", "starfield"); Stats.Closed();
            T.Is("st5a switched off: nothing more", cap.Count, 1);

            // 6) "Delete my data": forget goes with the number, then the number is gone
            Stats.SetOn(s, true); var id = s.StatsInstall;
            cap.Clear();
            Stats.ForgetAsync(s).GetAwaiter().GetResult();
            T.True("st6 forget goes with the number", cap.Count == 1 && cap[0].Contains("\"event\":\"forget\"") && cap[0].Contains(id));
            T.Is("st6a the number is gone here", s.StatsInstall, "");
            T.True("st6b and nothing is sent after it", !Stats.On(s));

            // 7) no network: quiet and quick (a closed port)
            Stats.Captured = null;
            Stats.Target = "http://127.0.0.1:9/stats";
            Stats.SetOn(s, true);
            var sw = Stopwatch.StartNew();
            Exception? thrown = null;
            try { Stats.Send("install_start", "starfield"); Stats.Send("alive"); Stats.Closed(); Stats.ForgetAsync(s).GetAwaiter().GetResult(); }
            catch (Exception e) { thrown = e; }
            T.True("st7 no network: no error", thrown == null);
            T.True($"st7a no network: exit waits at most a few seconds ({sw.ElapsedMilliseconds} ms)", sw.ElapsedMilliseconds < 6000);
            T.Is("st7b no network: the number is gone anyway", s.StatsInstall, "");

            // 8) the Nexus build has no statistics at all; the English launcher has no translation notes
            T.True("st8 the address is our server", Stats.Url.StartsWith("https://api.funkylauncher.com/", StringComparison.Ordinal));
            Directory.CreateDirectory(OnlineData.AddonsCache);
            foreach (var gid in new[] { "starfield", "neon-nights-251" })
                foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), gid + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            Loc.Set("en");
            var enAbout = Addons.About("starfield");
            T.True("st8a English: no note about our Russian translation", !enAbout.Values.Any(v => v.Contains("FunkyPlay, неофициальный") || v.Contains(Addons.OurTranslationLine)));
            Loc.Set("ru");
            var ruAbout = Addons.About("starfield");
            var marked = Addons.RuDeltas("starfield")?.Files.Where(f => !f.Transfer).Select(f => f.ModFolder).Distinct().ToList() ?? new();
            T.True("st8g every description ends its sentence before the translation line (test of 22.12: no \"машин Русский перевод\")",
                ruAbout.Values.Where(v => v.EndsWith(Addons.OurTranslationLine) && v.Length > Addons.OurTranslationLine.Length).All(v => ".!?…»\"".Contains(v[..^Addons.OurTranslationLine.Length].TrimEnd()[^1])));
            T.Is("st8h ...a full stop is added only where there is none", Addons.Sentence("Багажник у всех машин") + "|" + Addons.Sentence("Готово.") + "|" + Addons.Sentence(""), "Багажник у всех машин.|Готово.|");
            var unmarked = marked.Where(f => !(ruAbout.TryGetValue(f, out var t) && (t == Addons.HiddenMark || t.EndsWith(Addons.OurTranslationLine)))).ToList(); // a hidden mod is not shown at all
            T.Is($"st8b Russian: every Starfield mod with our delta says so ({marked.Count})", string.Join(" | ", unmarked.Take(5).Select(f => f + " = " + (ruAbout.TryGetValue(f, out var t) ? t[..Math.Min(60, t.Length)] : "none"))), "");
            var bc = Addons.RuDeltas("neon-nights-251")?.Files.Select(f => f.ModFolder).Distinct().ToList() ?? new();
            var ruNn = Addons.About("neon-nights-251");
            T.Is($"st8c Russian: every Runner Nights mod with our delta says so ({bc.Count})", string.Join(" | ", bc.Where(f => !(ruNn.TryGetValue(f, out var bt) && (bt == Addons.HiddenMark || bt.Contains("FunkyPlay, неофициальный")))).Take(5)), "");
        }
        finally
        {
            Stats.Captured = null; Stats.Target = Stats.Url; Stats.Playing = null;
            Loc.Set(lang);
        }
    }
}
