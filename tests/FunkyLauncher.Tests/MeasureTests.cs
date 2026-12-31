// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// the measurements go only with their own tick on top of the statistics, one summary
// a game, groups instead of names, nothing personal, nothing for a short game.
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

internal static class MeasureTests
{
    private static string Keys(JsonElement e) => string.Join(",", e.EnumerateObject().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal));

    /// <summary>A game of so many minutes with made-up readings.</summary>
    private static Measurements.Session Game(double minutes, params Measurements.Sample[] samples)
    {
        var one = new Measurements.Session { Build = "neon-nights-251" };
        one.Samples.AddRange(samples);
        typeof(Measurements.Session).GetField("Ran", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(one, new Watch(minutes));
        return one;
    }

    private sealed class Watch : Stopwatch
    {
        public Watch(double min) => typeof(Stopwatch).GetField("_elapsed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(this, (long)(min * 60 * Frequency));
    }

    public static void Run(string data)
    {
        var lang = Loc.Lang;
        var cap = new List<string>();
        Stats.Captured = cap;
        try
        {
            // 1) the consent
            var s = new Settings();
            T.True("ms1 nobody is asked before the statistics are allowed", !Measurements.ShouldAsk(s) && !Measurements.On(s));
            Stats.Answer(s, false, true);
            T.True("ms1a the tick without Allow: nothing, and no question later", !Measurements.On(s) && !Measurements.ShouldAsk(s));
            Stats.Answer(s, true, false);
            T.True("ms1b Allow without the tick: statistics only", Stats.On(s) && !Measurements.On(s) && !Measurements.ShouldAsk(s));
            Stats.Answer(s, true, true);
            T.True("ms1c Allow with the tick", Measurements.On(s));
            Stats.SetOn(s, false); Stats.SetOn(s, true);
            T.True("ms1d statistics off and on again: the measurements stay off", !Measurements.On(s) && !Measurements.ShouldAsk(s));
            var old = new Settings { StatsConsent = "yes", StatsInstall = new string('a', 32) };
            T.True("ms1e statistics allowed before 0.2.3: asked, off until then", Measurements.ShouldAsk(old) && !Measurements.On(old));
            Measurements.SetOn(old, false);
            T.True("ms1f Not now: not asked again", !Measurements.ShouldAsk(old));
            T.True("ms1g not allowed: the game is not even read", Measurements.Begin(old, "starfield", "x.exe") == null);
            Measurements.SetOn(s, true);
            Stats.ForgetAsync(s).GetAwaiter().GetResult();
            T.True("ms1h Delete my data switches them off", !Measurements.On(s));

            // 2) the PC goes as groups
            foreach (var (name, want) in new[]
                     {
                         ("NVIDIA GeForce RTX 4080 Laptop GPU", "nvidia-rtx40"), ("NVIDIA GeForce GTX 1660 SUPER", "nvidia-gtx16"), ("NVIDIA GeForce GTX 1070", "nvidia-gtx10"), ("NVIDIA GeForce GTX 970", "other"),
                         ("NVIDIA RTX A4000", "other"), ("AMD Radeon RX 6700 XT", "amd-rx6000"), ("Radeon RX 580 Series", "amd-rx500"), ("AMD Radeon RX 5700 XT", "amd-rx5000"), ("AMD Radeon RX 9070 XT", "amd-rx9000"),
                         ("Intel(R) Arc(TM) A770 Graphics", "intel-arc-a"), ("Intel(R) Arc(TM) B580 Graphics", "intel-arc-b"), ("Intel(R) UHD Graphics 770", "integrated"), ("AMD Radeon(TM) Graphics", "integrated"),
                     })
                T.Is("ms2 the card's group: " + name, Measurements.GpuGroup(name), want);
            var h = new HardwareInfo { Gpu = "NVIDIA GeForce RTX 4080 Laptop GPU", VramGb = 11.99, Cpu = "13th Gen Intel(R) Core(TM) i7-13700HX", Threads = 24, RamGb = 31.7, ScreenWidth = 2560, ScreenHeight = 1600 };
            var pc = Measurements.Pc(h, PcMatch.Load("neon-nights-251"), Catalog.Items.FirstOrDefault(m => m.Id == "neon-nights-251")?.PcCheck);
            T.Is("ms2a the whole PC", pc.ToJsonString(), $"{{\"gpu\":\"nvidia-rtx40\",\"vram\":12,\"laptop\":true,\"cpu\":\"intel\",\"old\":false,\"threads\":\"16\\u002B\",\"ram\":32,\"screen\":\"1440\",\"g\":{pc["g"]},\"p\":{pc["p"]}}}");
            T.True("ms2b with its steps 1 to 3", (int)pc["g"]! is >= 1 and <= 3 && (int)pc["p"]! is >= 1 and <= 3);
            T.Is("ms2c an unread PC says nothing", Measurements.Pc(new HardwareInfo(), null, null).ToJsonString(), "{}");

            // 3) the summary: only the agreed fields, rounded
            Stats.Answer(s, true, true);
            var f = new Measurements.Facts(pc, "0.1.18", 2, true, new List<string> { "7160", "FunkyCrowdLooks", @"D:\Player\mods", "Мой мод", "7160" });
            var samples = Enumerable.Range(1, 100).Select(i => new Measurements.Sample(6 + i / 100.0, i / 200.0, 10.4, i, 33, i == 100 ? 104 : 71)).ToArray();
            var body = Measurements.Body(s, "neon-nights-251", f, Game(45, samples), false, "stutter")!;
            using (var d = JsonDocument.Parse(body))
            {
                var r = d.RootElement;
                T.Is("ms3 only the agreed fields", Keys(r), "build,event,feel,install,lang,launcher,pc,run,set,version");
                T.Is("ms3a the PC", Keys(r.GetProperty("pc")), "cpu,g,gpu,laptop,old,p,ram,screen,threads,vram");
                T.Is("ms3b the set", Keys(r.GetProperty("set")) + " " + r.GetProperty("set").GetProperty("off").GetRawText(), "level,off,own [\"7160\",\"FunkyCrowdLooks\"]");
                T.Is("ms3c the load", Keys(r.GetProperty("run")), "cpu,error,gpu,ram,shared,thread,time,vram");
                T.Is("ms3d rounded: usual, nearly always, most", r.GetProperty("run").GetProperty("vram").GetRawText() + r.GetProperty("run").GetProperty("shared").GetRawText() + r.GetProperty("run").GetProperty("ram").GetRawText(), "[6.5,7,7]0.5[10,10,10]");
                T.Is("ms3e per cent by ten, never above 100", r.GetProperty("run").GetProperty("gpu").GetRawText() + r.GetProperty("run").GetProperty("thread").GetRawText(), "[50,100][70,70]");
                T.Is("ms3f the length is a group", r.GetProperty("run").GetProperty("time").GetString(), "30-60");
            }
            var said = body.Replace(s.StatsInstall, "").Replace("FunkyCrowdLooks", ""); // the random number and our own mod aside
            T.True("ms3g no path, no name, no model, no Cyrillic", !Regex.IsMatch(said, @"[А-Яа-яЁё]|:\\|Users|4080|13700|GeForce|Core") && !said.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase));
            var bare = Measurements.Body(s, "gta5", f with { Off = new() }, Game(200, new Measurements.Sample(null, null, null, null, null, null)), null, "something")!;
            using (var d = JsonDocument.Parse(bare))
                T.Is("ms3h no answer, no numbers, the end unknown: these fields are left out", Keys(d.RootElement) + " " + d.RootElement.GetProperty("run").GetRawText(), "build,event,install,lang,launcher,pc,run,set,version {\"time\":\"120\\u002B\"}");
            T.True("ms3i shorter than 10 minutes: nothing", Measurements.Body(s, "starfield", f, Game(9.9, samples), false, null) == null && !Measurements.End(Game(9.9, samples)));

            // 4) switched off while the game ran: nothing goes
            cap.Clear();
            Measurements.SetOn(s, false);
            Measurements.SendAsync(s, Game(45, samples), false, null).GetAwaiter().GetResult();
            T.Is("ms4 switched off during the game: nothing sent", cap.Count, 0);
            Stats.Start(s);
            Measurements.SetOn(s, true);
            Measurements.SendAsync(s, Game(45, samples), true, null).GetAwaiter().GetResult();
            T.True("ms4a allowed: one summary", cap.Count == 1 && cap[0].Contains("\"event\":\"measure\"") && cap[0].Contains("\"error\":true"));

            // 4b) the question once a day for a modlist, from when it was shown
            var day = new DateTime(2026, 12, 28, 23, 50, 0);
            T.True("ms4b not asked yet", Measurements.MayAskFeel(s, "starfield", day));
            Measurements.FeelAsked(s, "starfield", day);
            T.True("ms4c asked today: not again, another modlist may, tomorrow may", !Measurements.MayAskFeel(s, "starfield", day.AddMinutes(5)) && Measurements.MayAskFeel(s, "fallout4", day) && Measurements.MayAskFeel(s, "starfield", day.AddMinutes(15)));

            // 6) "Can my PC run it?": less video memory than the least is weak whatever the name of the card
            var req = new PcRequirements { VramGb = new double[] { 8, 8 }, GpuHigh = new() { "RTX 20" } };
            foreach (var (gb, want) in new[] { (6.0, FunkyLauncher.Services.CheckState.Error), (8.0, FunkyLauncher.Services.CheckState.Ok) })
                T.Is($"ms6 RTX 2060 with {gb:0} GB", PcCheck.Evaluate(new HardwareInfo { Gpu = "NVIDIA GeForce RTX 2060", VramGb = gb, Threads = 16, RamGb = 32, FreeBytes = long.MaxValue }, req, new Modlist { Id = "x" }, true, DateTime.Now).Rows[0].State, want);

            // 7) FL_MEASURE_URL=http://127.0.0.1:8799/stats: the launcher's own requests to the Bots' draft of the server on this PC, never to the real one
            if (Environment.GetEnvironmentVariable("FL_MEASURE_URL") is { Length: > 0 } url && new Uri(url).IsLoopback)
            {
                var real = Stats.Target;
                try
                {
                    Stats.Captured = null; Stats.Target = url;
                    foreach (var (id, feel, bad) in new[] { ("neon-nights-251", "smooth", (bool?)false), ("starfield", null, true), ("fallout4", "heavy", false), ("gta5", "stutter", null) })
                    {
                        var one = new Measurements.Session { Build = id };
                        one.Samples.AddRange(samples);
                        typeof(Measurements.Session).GetField("Ran", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(one, new Watch(45));
                        Measurements.SendAsync(s, one, bad, feel).GetAwaiter().GetResult();
                    }
                }
                finally { Stats.Target = real; Stats.Captured = cap; }
            }
            // 8) no server at all: nothing is thrown
            {
                var real = Stats.Target;
                try { Stats.Captured = null; Stats.Target = "http://127.0.0.1:9/none"; Measurements.SendAsync(s, Game(45, samples), false, null).GetAwaiter().GetResult(); T.True("ms8 no server: the player sees nothing", true); }
                catch (Exception e) { T.True("ms8 no server: the player sees nothing", false, e.ToString()); }
                finally { Stats.Target = real; Stats.Captured = cap; }
            }

            // 5) Windows' counters on this very PC, on our own process (no game)
            using (var c = new Measurements.Counters())
            {
                var me = Process.GetCurrentProcess().ProcessName;
                c.Read(me);
                var until = Stopwatch.StartNew(); while (until.ElapsedMilliseconds < 1500) { } // a busy thread
                var x = c.Read(me);
                T.True($"ms5 the counters answer ({x})", x is { RamGb: > 1, Cpu: >= 0 and <= 100, Thread: > 50 and <= 100 });
                T.True("ms5a no such game: no reading", c.Read("no-such-game-exe") == null);
            }
        }
        finally { Stats.Captured = null; Loc.Set(lang); }
    }
}
