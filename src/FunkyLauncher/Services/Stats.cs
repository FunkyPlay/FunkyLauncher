// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// launcher statistics,
/// only with the player's "Allow". Until then (no answer, or "Not now") nothing is sent and no number is made.
/// What goes: a random number of its own (not the support chat's, not the vote's, not the error report's), the launcher
/// version, the language, which of our modlists are installed and their versions, the event, the modlist it is about,
/// whether its game runs, a short step code. Never: names, mail, Nexus, the PC or Windows user, paths, other programs,
/// saves, chat, the text of an error. No third-party analytics. Format agreed with the bots team: POST {server}/stats.
/// Any failure (no network, 404, 429, slow server) is skipped quietly: no retry, no message, no wait for the player.
/// </summary>
public static class Stats
{
    public const string Url = AppConfig.SupportApi + "/stats";
    /// <summary>Tests only: another address (a closed port: "no network").</summary>
    internal static string Target = Url;
    /// <summary>The text of the consent window; asked again when it changes.</summary>
    public const string ConsentVersion = "stats-2026-12-22";

    private static Settings? _s;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private static System.Threading.Timer? _alive;
    /// <summary>The modlist whose game is running now (set by LaunchWatcher), or null.</summary>
    public static string? Playing { get; set; }
    /// <summary>Tests: what would have been sent (the body), instead of sending.</summary>
    internal static List<string>? Captured;

    static Stats() { Http.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher/" + AppConfig.Version); }

    public static bool On(Settings? s) => s is { StatsConsent: "yes" } && !AppConfig.NexusEdition;

    /// <summary>The consent window is shown on the first start and after an update, until the player allows.</summary>
    public static bool ShouldAsk(Settings s) =>
        !AppConfig.NexusEdition && s.StatsConsent != "yes" && s.StatsAsked != AppConfig.Version + "|" + ConsentVersion;

    /// <param name="measure">The separate tick of the measurements in the same window; counts only together with "Allow".</param>
    public static void Answer(Settings s, bool allow, bool? measure = null)
    {
        s.StatsAsked = AppConfig.Version + "|" + ConsentVersion;
        SetOn(s, allow);
        if (measure is { } m) Measurements.SetOn(s, m);
    }

    public static void SetOn(Settings s, bool on)
    {
        var was = On(s);
        s.StatsConsent = on ? "yes" : "no";
        if (!on) s.MeasureConsent = "no"; // no measurements without statistics, and they do not come back by themselves
        if (on && s.StatsInstall.Length == 0) s.StatsInstall = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        s.Save();
        if (on && !was) { Start(s); Send("open"); }
        if (!on) { Send(s, "close", force: was); StopTimer(); }
    }

    /// <summary>"Delete my data": the server forgets this number, then the number is gone here too (even with no network).</summary>
    public static async Task ForgetAsync(Settings s)
    {
        var id = s.StatsInstall;
        StopTimer();
        if (id.Length > 0)
        {
            var body = new JsonObject { ["install"] = id, ["event"] = "forget" }.ToJsonString();
            if (Captured != null) Captured.Add(body);
            else try { using var r = await Http.PostAsync(Target, new StringContent(body, System.Text.Encoding.UTF8, "application/json")); } catch { }
        }
        s.StatsInstall = "";
        s.StatsConsent = "no";
        s.MeasureConsent = "no";
        s.Save();
    }

    /// <summary>At start: remember the settings; with "Allow" given, "open" and the minute signal.</summary>
    public static void Start(Settings s)
    {
        _s = s;
        if (!On(s)) return;
        _alive ??= new System.Threading.Timer(_ => Send("alive"), null, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60));
    }

    public static void Opened(Settings s) { Start(s); Send("open"); }

    /// <summary>At exit: "close", waited for at most 2 s so the exit never hangs.</summary>
    public static void Closed()
    {
        StopTimer();
        if (_s == null || !On(_s)) return;
        try { SendAsync(_s, Body(_s, "close")).Wait(2000); } catch { }
    }

    private static void StopTimer() { _alive?.Dispose(); _alive = null; }

    public static void Send(string ev, string? build = null, string? step = null, bool? ok = null)
    {
        if (_s != null) Send(_s, ev, build, step, ok);
    }

    private static void Send(Settings s, string ev, string? build = null, string? step = null, bool? ok = null, bool force = false)
    {
        if (!force && !On(s)) return;
        if (s.StatsInstall.Length == 0) return;
        _ = SendAsync(s, Body(s, ev, build, step, ok));
    }

    /// <summary>The summary of a game (Services.Measurements has checked its own consent).</summary>
    internal static Task PostAsync(string body) => _s == null ? Task.CompletedTask : SendAsync(_s, body);

    private static async Task SendAsync(Settings s, string body)
    {
        if (Captured != null) { lock (Captured) Captured.Add(body); return; }
        try { using var r = await Http.PostAsync(Target, new StringContent(body, System.Text.Encoding.UTF8, "application/json")).ConfigureAwait(false); }
        catch { /* statistics never bother the player */ }
    }

    /// <summary>The body of one signal. Only these fields, nothing taken from paths or names.</summary>
    internal static string Body(Settings s, string ev, string? build = null, string? step = null, bool? ok = null)
    {
        var installed = new JsonArray();
        var versions = new JsonObject();
        foreach (var (id, v) in s.InstalledVersions.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            if (!SafeId(id)) continue;
            installed.Add(id);
            if (SafeId(v)) versions[id] = v;
        }
        var o = new JsonObject
        {
            ["install"] = s.StatsInstall,
            ["launcher"] = AppConfig.Version,
            ["lang"] = Loc.Lang == "en" ? "en" : "ru",
            ["installed"] = installed,
            ["versions"] = versions,
            ["event"] = ev,
        };
        var b = build ?? (ev == "alive" ? Playing : null);
        if (b != null && SafeId(b)) o["build"] = b;
        if (ev == "alive") o["playing"] = Playing != null;
        if (step != null && SafeId(step)) o["step"] = step;
        if (ok != null) o["ok"] = ok.Value;
        return o.ToJsonString();
    }

    /// <summary>Ids, versions and step codes are short Latin words; anything else (a path, a name) is never sent.</summary>
    internal static bool SafeId(string? x) => x is { Length: > 0 and <= 40 } && x.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '.' or ':');

    /// <summary>a failed update of an installed modlist has codes of its own ("upd_download"); "manual" = files the player
    /// has to download by hand are left, not a break of the network.</summary>
    internal static string Step(bool update, string step) => update ? "upd_" + step : step;

    /// <summary>The step of a failed install, from the kind of the error only (never its text).</summary>
    public static string StepOf(Exception e) => e switch
    {
        OperationCanceledException => "cancel",
        GameCheckException => "check",
        HttpRequestException or TimeoutException => "download",
        IOException io when (io.HResult & 0xFFFF) is 0x70 or 0x27 => "disk",
        UnauthorizedAccessException or IOException => "install",
        _ => "other",
    };
}
