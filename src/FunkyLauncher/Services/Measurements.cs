// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
///
/// how a modlist loads the player's PC, to tune "Match to my PC". Only with statistics allowed AND its own separate tick.
/// While the game runs Windows' own counters are read every 10 s, in memory only; after it one short summary goes.
/// What goes: groups and steps worked out here (never the card's or the processor's name), our modlist, its version and set,
/// which of our heavy mods are off, "has own mods" yes or no, the load numbers rounded, the length as a group, closed with an
/// error or not, the answer to "How did it run?". Never: names, paths, other programs, other mods, a minute-by-minute record, the time.
/// A game shorter than 10 minutes is not sent; nothing unsent is kept. A new field: we first.
/// </summary>
public static class Measurements
{
    public static bool On(Settings? s) => s is { MeasureConsent: "yes" } && Stats.On(s);

    /// <summary>The window of its own: once, only for those who allowed statistics before there were measurements.</summary>
    public static bool ShouldAsk(Settings s) => Stats.On(s) && s.MeasureConsent.Length == 0;

    public static void SetOn(Settings s, bool on)
    {
        s.MeasureConsent = on && Stats.On(s) ? "yes" : "no";
        s.Save();
    }

    /// <summary>"How did it run?" at most once a day for a modlist, counted from when it was shown.</summary>
    public static bool MayAskFeel(Settings s, string build, DateTime now) => s.FeelAsked.GetValueOrDefault(build) != now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public static void FeelAsked(Settings s, string build, DateTime now)
    {
        s.FeelAsked[build] = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        s.Save();
    }

    // ---------------------------------------------------------------- one game

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    internal static readonly TimeSpan Shortest = TimeSpan.FromMinutes(10);

    /// <summary>One reading; null: Windows gave no number.</summary>
    public readonly record struct Sample(double? VramGb, double? SharedGb, double? RamGb, double? Gpu, double? Cpu, double? Thread);

    public sealed class Session
    {
        internal readonly List<Sample> Samples = new();
        internal readonly CancellationTokenSource Stop = new();
        internal readonly Stopwatch Ran = Stopwatch.StartNew();
        internal Task Reading = Task.CompletedTask;
        public required string Build { get; init; }
    }

    /// <summary>The game of a modlist has started; null: not allowed, nothing is read.</summary>
    public static Session? Begin(Settings s, string build, string gameExe)
    {
        if (!On(s)) return null;
        var one = new Session { Build = build };
        one.Reading = Task.Run(() => ReadAsync(one, Path.GetFileNameWithoutExtension(gameExe)));
        return one;
    }

    private static async Task ReadAsync(Session one, string game)
    {
        try
        {
            using var c = new Counters();
            c.Read(game); // the first reading only starts the counters of load
            while (true)
            {
                await Task.Delay(Every, one.Stop.Token).ConfigureAwait(false);
                if (c.Read(game) is { } x) lock (one.Samples) one.Samples.Add(x);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { AppLog.Write("measure: " + e.GetType().Name); } // never bothers the player
    }

    /// <summary>The game has closed. True: long enough to be sent, so "How did it run?" may be asked.</summary>
    public static bool End(Session? one)
    {
        if (one == null) return false;
        one.Ran.Stop();
        one.Stop.Cancel();
        lock (one.Samples) return one.Ran.Elapsed >= Shortest && one.Samples.Count > 0;
    }

    /// <summary>Sends the summary, if it is still allowed. Whatever fails here fails quietly.</summary>
    public static async Task SendAsync(Settings s, Session one, bool? error, string? feel)
    {
        try
        {
            if (!On(s)) return;
            var body = await Task.Run(() => Body(s, one.Build, About(s, one.Build), one, error, feel)).ConfigureAwait(false);
            if (body != null && On(s)) await Stats.PostAsync(body).ConfigureAwait(false);
        }
        catch (Exception e) { AppLog.Write("measure: " + e.GetType().Name); }
    }

    // ---------------------------------------------------------------- the summary

    /// <summary>What is said about the PC and the modlist, already in groups.</summary>
    internal sealed record Facts(JsonObject Pc, string Version, int Level, bool Own, List<string> Off);

    internal static string? Body(Settings s, string build, Facts f, Session one, bool? error, string? feel)
    {
        List<Sample> all;
        lock (one.Samples) all = one.Samples.ToList();
        if (one.Ran.Elapsed < Shortest || all.Count == 0 || !Stats.SafeId(build) || s.StatsInstall.Length == 0) return null;
        var run = new JsonObject { ["time"] = Length(one.Ran.Elapsed.TotalMinutes) };
        void Put(string key, Func<Sample, double?> of, double step, bool most = false, bool two = false, double cap = double.MaxValue)
        {
            var v = all.Select(of).Where(x => x is >= 0).Select(x => x!.Value).OrderBy(x => x).ToList();
            if (v.Count == 0) return;
            double At(double q) => Math.Min(cap, Math.Round(v[(int)(q * (v.Count - 1))] / step) * step);
            run[key] = most ? At(1) : two ? new JsonArray(At(.5), At(.95)) : new JsonArray(At(.5), At(.95), At(1));
        }
        Put("vram", x => x.VramGb, .5);
        Put("shared", x => x.SharedGb, .5, most: true);
        Put("ram", x => x.RamGb, 1);
        Put("gpu", x => x.Gpu, 10, two: true, cap: 100);
        Put("cpu", x => x.Cpu, 10, two: true, cap: 100);
        Put("thread", x => x.Thread, 10, two: true, cap: 100);
        if (error is { } bad) run["error"] = bad;
        var o = new JsonObject
        {
            ["event"] = "measure", ["install"] = s.StatsInstall, ["launcher"] = AppConfig.Version, ["lang"] = Loc.Lang == "en" ? "en" : "ru", ["build"] = build,
        };
        if (Stats.SafeId(f.Version)) o["version"] = f.Version;
        o["pc"] = f.Pc.DeepClone();
        o["set"] = new JsonObject { ["level"] = f.Level, ["own"] = f.Own, ["off"] = new JsonArray(f.Off.Where(Stats.SafeId).Distinct().Take(60).Select(x => (JsonNode)x).ToArray()) };
        o["run"] = run;
        if (feel is "smooth" or "stutter" or "heavy") o["feel"] = feel;
        return o.ToJsonString();
    }

    private static string Length(double min) => min < 30 ? "10-30" : min < 60 ? "30-60" : min < 120 ? "60-120" : "120+";

    /// <summary>The PC as groups. A name that is not recognised is "other"; no name ever goes.</summary>
    internal static JsonObject Pc(HardwareInfo h, PcMatch.Levels? levels, PcRequirements? game)
    {
        var o = new JsonObject();
        if (h.Gpu.Length > 0)
        {
            o["gpu"] = GpuGroup(h.Gpu);
            o["vram"] = Down(h.VramGb + .5, 0, 4, 6, 8, 10, 12, 16, 20, 24);
            o["laptop"] = PcCheck.IsLaptop(h.Gpu);
        }
        if (h.Cpu.Length > 0)
        {
            o["cpu"] = h.Cpu.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "intel" : h.Cpu.Contains("AMD", StringComparison.OrdinalIgnoreCase) ? "amd" : "other";
            if (levels?.Cpu.FirstOrDefault(r => r.IntelGen > 0) is { } rule) o["old"] = !PcMatch.NewEnough(h.Cpu, rule);
        }
        if (h.Threads > 0) o["threads"] = h.Threads <= 5 ? "1-5" : h.Threads <= 7 ? "6-7" : h.Threads <= 11 ? "8-11" : h.Threads <= 15 ? "12-15" : "16+";
        if (h.RamGb > 0) o["ram"] = Down(PcMatch.Ram(h.RamGb), 8, 16, 24, 32, 64);
        if (h.ScreenHeight > 0) o["screen"] = Math.Min(h.ScreenWidth, h.ScreenHeight) switch { 1080 or 1200 => "1080", 1440 or 1600 => "1440", 2160 => "2160", _ => "other" };
        if (levels != null && PcMatch.Of(h, levels, game) is { Known: true } fit) { o["g"] = fit.G; o["p"] = fit.P; }
        return o;
    }

    private static int Down(double v, params int[] steps) => steps.LastOrDefault(x => x <= v, steps[0]);

    internal static string GpuGroup(string name)
    {
        if (PcCheck.IsIntegrated(name)) return "integrated";
        if (Regex.Match(name, @"\bGTX (10|16)\d{2}", RegexOptions.IgnoreCase) is { Success: true } x) return "nvidia-gtx" + x.Groups[1].Value;
        if (Regex.Match(name, @"\bRTX ([2-5]0)\d{2}(?!\d)", RegexOptions.IgnoreCase) is { Success: true } n) return "nvidia-rtx" + n.Groups[1].Value;
        if (Regex.Match(name, @"\bRX ([5679])\d{3}", RegexOptions.IgnoreCase) is { Success: true } a) return $"amd-rx{a.Groups[1].Value}000";
        if (Regex.Match(name, @"\bRX ([45])\d{2}(?!\d)", RegexOptions.IgnoreCase) is { Success: true } r) return $"amd-rx{r.Groups[1].Value}00";
        if (Regex.Match(name, @"\bArc\W.*?\b([AB])\d{3}", RegexOptions.IgnoreCase) is { Success: true } i) return "intel-arc-" + i.Groups[1].Value.ToLowerInvariant();
        return "other";
    }

    /// <summary>Reads the PC and the choice of mods. Any part that fails is left out.</summary>
    private static Facts About(Settings s, string build)
    {
        T Try<T>(Func<T> get, T other) { try { return get(); } catch { return other; } }
        var gta = build == GtaInstallService.ModlistId;
        var m = Catalog.Items.FirstOrDefault(x => x.Id == build);
        var levels = Try(() => PcMatch.Load(build), null);
        var pc = Try(() => Pc(PcCheck.Read(""), levels, m?.PcCheck), new JsonObject());
        var game = gta && s.InstallDirs.TryGetValue(GtaInstallService.GameKey, out var d) ? d : "";
        var model = Try(() => gta ? PcMatch.ForGta(s, game) : m == null ? null : PcMatch.For(s, m), null);
        // the choice belongs to "Build it yourself"; GTA's other builds are as they are
        var custom = !gta || Try(() => GtaInstallService.ActiveBuild(game) == GtaInstallService.BuildCustom, false);
        var level = custom ? PcMatch.Get(s, gta ? GtaInstallService.CustomKey : build)?.Level ?? 0 : 0;
        var off = model == null || !custom ? new List<string>() : model.Rows.Where(r => r.DefaultOn && !r.On && model.LevelOf(r.Folder) is var l && (l.G > 1 || l.P > 1)).Select(ModId).ToList();
        var own = !gta && m != null && Try(() => ReportSummary.HasOwnMods(s, m), false);
        var version = Try(() => gta ? s.InstalledVersions.GetValueOrDefault(GtaInstallService.VersionKey(GtaInstallService.ActiveBuild(game) ?? "")) : s.InstalledVersions.GetValueOrDefault(build), null) ?? "";
        return new Facts(pc, version, level, own, off);
    }

    /// <summary>The number on Nexus Mods, else our own folder name without spaces.</summary>
    private static string ModId(PcMatch.Row r) =>
        Regex.Match(r.Url, @"/mods/(\d+)") is { Success: true } n ? n.Groups[1].Value : Regex.Replace(r.Folder, @"[^A-Za-z0-9_.-]+", "");

    // ---------------------------------------------------------------- Windows' counters

    /// <summary>Works without administrator rights and for any maker of the card.</summary>
    internal sealed class Counters : IDisposable
    {
        private IntPtr _query;
        private readonly IntPtr _vram, _load, _shared;
        private (long Idle, long All)? _cpu;
        private Dictionary<int, TimeSpan> _threads = new();
        private long _at;

        public Counters()
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out _query) != 0) { _query = IntPtr.Zero; return; }
            _vram = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
            _shared = Add(@"\GPU Process Memory(*)\Shared Usage");
            _load = Add(@"\GPU Engine(*)\Utilization Percentage");
        }

        private IntPtr Add(string path) => PdhAddEnglishCounterW(_query, path, IntPtr.Zero, out var c) == 0 ? c : IntPtr.Zero;

        /// <summary>Null: the game is not there (it may be starting itself again).</summary>
        public Sample? Read(string game)
        {
            var found = Process.GetProcessesByName(game);
            try
            {
                if (found.Length == 0) { _threads.Clear(); return null; }
                var p = found.OrderByDescending(x => { try { return x.WorkingSet64; } catch { return 0; } }).First();
                double? vram = null, shared = null, load = null;
                if (_query != IntPtr.Zero && PdhCollectQueryData(_query) == 0)
                {
                    if (Values(_vram, Large) is { Count: > 0 } v) vram = v.Max(x => x.Value) / (1L << 30);
                    var pid = $"pid_{p.Id}_";
                    if (Values(_shared, Large) is { } sh && sh.Where(x => x.Name.StartsWith(pid, StringComparison.Ordinal)).ToList() is { Count: > 0 } mine) shared = mine.Max(x => x.Value) / (1L << 30);
                    // an engine's load is the sum over the programs that use it; the card's load is its busiest engine
                    if (Values(_load, Double) is { Count: > 0 } e)
                        load = Math.Min(100, e.GroupBy(x => Regex.Replace(x.Name, @"^pid_\d+_", "")).Max(g => g.Sum(x => x.Value)));
                }
                return new Sample(vram, shared, Ram(), load, Cpu(), BusiestThread(p));
            }
            finally { foreach (var x in found) x.Dispose(); }
        }

        private static double? Ram()
        {
            var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            return GlobalMemoryStatusEx(ref m) ? (m.Total - m.Free) / (double)(1L << 30) : null;
        }

        private double? Cpu()
        {
            if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
            var now = (Idle: idle, All: kernel + user);
            var was = _cpu;
            _cpu = now;
            return was is { } w && now.All > w.All ? 100.0 * (1 - (double)(now.Idle - w.Idle) / (now.All - w.All)) : null;
        }

        private double? BusiestThread(Process p)
        {
            var now = new Dictionary<int, TimeSpan>();
            try
            {
                foreach (ProcessThread t in p.Threads)
                    using (t) try { now[t.Id] = t.TotalProcessorTime; } catch { /* the thread has ended */ }
            }
            catch { return null; }
            var at = Stopwatch.GetTimestamp();
            var passed = _at == 0 ? 0 : Stopwatch.GetElapsedTime(_at, at).TotalMilliseconds;
            var was = _threads;
            (_threads, _at) = (now, at);
            var used = now.Where(x => was.ContainsKey(x.Key)).Select(x => (x.Value - was[x.Key]).TotalMilliseconds).ToList();
            return used.Count == 0 || passed < 1 ? null : Math.Clamp(100 * used.Max() / passed, 0, 100);
        }

        private const uint Large = 0x400, Double = 0x200, MoreData = 0x800007D2;

        private static List<(string Name, double Value)>? Values(IntPtr counter, uint format)
        {
            if (counter == IntPtr.Zero) return null;
            uint size = 0;
            if (PdhGetFormattedCounterArrayW(counter, format, ref size, out _, IntPtr.Zero) != MoreData || size == 0) return null;
            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(counter, format, ref size, out var count, buffer) != 0) return null;
                var res = new List<(string, double)>();
                for (var i = 0; i < count; i++)
                {
                    var x = Marshal.PtrToStructure<Item>(buffer + i * Marshal.SizeOf<Item>());
                    if (x.Status is 0 or 1) res.Add((Marshal.PtrToStringUni(x.Name) ?? "", format == Large ? x.Value : BitConverter.Int64BitsToDouble(x.Value)));
                }
                return res;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        public void Dispose() { if (_query != IntPtr.Zero) PdhCloseQuery(_query); _query = IntPtr.Zero; }

        /// <summary>PDH_FMT_COUNTERVALUE_ITEM_W, 64-bit.</summary>
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct Item { [FieldOffset(0)] public IntPtr Name; [FieldOffset(8)] public uint Status; [FieldOffset(16)] public long Value; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus { public uint Length, Load; public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, Extended; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
        [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus m);
    }
}
