// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>
/// Downloading Nexus files through Wabbajack (AddonService) against the fake wabbajack-cli. Cases 1-18: the fixes of
/// (support #571-#585, the Nexus login check); 19 on: stage 1 item 2 (404, 401, 429, 500).
/// </summary>
public static class DownloadTests
{
    private static string _cliDir = "", _tmp = "";
    private static int _n;
    private static readonly List<string> Reports = new();

    public static void Run(string data)
    {
        _cliDir = Path.Combine(data, "Wabbajack");
        _tmp = Path.Combine(data, "dl");
        Directory.CreateDirectory(_cliDir);
        Directory.CreateDirectory(_tmp);
        var fake = Path.Combine(AppContext.BaseDirectory, "fakecli");
        foreach (var f in Directory.GetFiles(fake)) File.Copy(f, Path.Combine(_cliDir, Path.GetFileName(f)), true);
        if (WabbajackService.FindCli() is not { } cli || !cli.StartsWith(_cliDir, StringComparison.OrdinalIgnoreCase))
        {
            T.Fail("setup", "the fake wabbajack-cli is not the one found: " + WabbajackService.FindCli());
            return;
        }
        AddonService.NetRetryPauses = new[] { TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1) };
        AddonService.NetWaitPauses = new[] { TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1) };
        AddonService.NetForeverPause = TimeSpan.FromMilliseconds(1);
        // never the real Wabbajack login of this PC: a throwaway login file from the start; 1-12 run with no login at all
        WabbajackService.TestLoginFile = Path.Combine(_tmp, "no-login");
        NexusPremiumCheck.Forget();
        try { Cases(); }
        finally { WabbajackService.TestLoginFile = null; }
    }

    private static AddonMod Mod() => new()
    {
        Nexus = new AddonNexus { Game = "cyberpunk2077", ModId = 1, FileId = 2 },
        Archive = new AddonArchive { LocalFileName = $"f{++_n}.zip", Size = 10 },
    };

    private static void Script(string script)
    {
        File.WriteAllText(Path.Combine(_cliDir, "script.txt"), script.Replace(' ', '\n'));
        File.WriteAllText(Path.Combine(_cliDir, "calls.txt"), "");
    }

    private static int Calls() => File.ReadAllLines(Path.Combine(_cliDir, "calls.txt")).Count(l => l.Length > 0);

    /// <summary>One file through DownloadAsync: "outcome calls=N".</summary>
    private static string Dl(string script)
    {
        Script(script);
        var m = Mod();
        var got = AddonService.DownloadAsync(m, Path.Combine(_tmp, m.Archive.LocalFileName), new SyncProgress(Reports.Add), CancellationToken.None)
            .GetAwaiter().GetResult();
        return $"{got} calls={Calls()}";
    }

    /// <summary>One try (the Nexus login check): "result calls=N".</summary>
    private static string Once(string script)
    {
        Script(script);
        var m = Mod();
        var got = AddonService.TryOnceAsync(m, Path.Combine(_tmp, m.Archive.LocalFileName), CancellationToken.None).GetAwaiter().GetResult();
        return $"{got} calls={Calls()}";
    }

    private static string State => $"reason={AddonService.ManualReason} netDown={AddonService.NetworkDown} premium={AddonService.PremiumRefused}";

    private static void Cases()
    {
        AddonService.NewRun("test 1");
        // a broken connection longer than five tries is waited out, the install does not stop
        T.Is("1 network longer than five tries: waited out, then Ok, not manual", Dl("net net net net net net net net net ok:10"), "Ok calls=10",
            !AddonService.NetworkDown && AddonService.NetworkDownFiles == 0 && AddonService.ManualReason == AddonService.ManualWhy.None && Reports.Any(r => r.Contains('1')), State);
        T.True("1b ...the page said why it waits (no connection, goes on by itself)", Reports.Any(r => r.Contains("Nexus")));
        var log = File.Exists(AppLog.File) ? File.ReadAllText(AppLog.File) : "";
        T.True("1c ...after the growing pauses a try every 5 minutes, said once in the journal", log.Contains("waiting for it, a try every"));
        // "Pause" stops the waiting at once (the token); nothing is left as "no connection"
        Script("");
        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300)))
        {
            var was = AddonService.NetForeverPause;
            AddonService.NetForeverPause = TimeSpan.FromSeconds(30);
            var m = Mod();
            var stopped = false;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { AddonService.DownloadAsync(m, Path.Combine(_tmp, m.Archive.LocalFileName), null, cts.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { stopped = true; }
            AddonService.NetForeverPause = was;
            T.True("2 'Pause' while waiting for the connection: stops at once", stopped && sw.Elapsed < TimeSpan.FromSeconds(20), $"{sw.Elapsed.TotalSeconds:0.0} s");
        }
        AddonService.NewRun("test 3");
        T.Is("3 connection back -> Ok, down cleared", Dl("ok:10"), "Ok calls=1", !AddonService.NetworkDown, State);
        T.Is("4 network then ok within quick retries", Dl("net ok:10"), "Ok calls=2");

        AddonService.NewRun("test premium");
        T.Is("5 premium -> Manual, reason Premium", Dl("premium"), "Manual calls=1",
            AddonService.ManualReason == AddonService.ManualWhy.Premium && AddonService.PremiumRefused, State);
        T.Is("6 after premium: no CLI call", Dl("ok:10"), "Manual calls=0");
        AddonService.NewRun("Nexus login");
        T.Is("7 after NewRun (login/new install): tried again", Dl("ok:10"), "Ok calls=1",
            !AddonService.PremiumRefused && AddonService.ManualReason == AddonService.ManualWhy.None, State);

        AddonService.NewRun("test other");
        T.Is("8 other failure 1 -> Manual, reason Failed", Dl("other"), "Manual calls=1",
            AddonService.ManualReason == AddonService.ManualWhy.Failed && !AddonService.PremiumRefused, State);
        Dl("other"); Dl("other");
        T.Is("9 after 3 other failures: no CLI call", Dl("ok:10"), "Manual calls=0");
        AddonService.NewRun("new install");
        T.Is("10 new install resets the count", Dl("ok:10"), "Ok calls=1");

        AddonService.NewRun("test wrong");
        T.Is("11 wrong file -> Manual, reason WrongFile, not counted", Dl("wrong"), "Manual calls=1",
            AddonService.ManualReason == AddonService.ManualWhy.WrongFile, State);
        T.Is("12 next file still tried", Dl("ok:10"), "Ok calls=1");

        // variant "в": the result is remembered for the current login (a throwaway login file)
        var login = Path.Combine(_tmp, "nexus-oauth-info");
        File.WriteAllText(login, "x");
        WabbajackService.TestLoginFile = login;
        NexusPremiumCheck.Forget();
        AddonService.NewRun("test check");
        T.Is("13 premium with a login -> remembered No", Dl("premium"), "Manual calls=1", NexusPremiumCheck.Current == NexusPremium.No);
        AddonService.NewRun("new install");
        T.Is("14 remembered No: no CLI call even in a new install", Dl("ok:10"), "Manual calls=0",
            AddonService.ManualReason == AddonService.ManualWhy.Premium, State);
        File.SetLastWriteTimeUtc(login, DateTime.UtcNow.AddMinutes(5));
        AddonService.NewRun("Nexus login");
        T.Is("15 new login -> Unknown, tried, Ok -> remembered Yes", Dl("ok:10"), "Ok calls=1", NexusPremiumCheck.Current == NexusPremium.Yes);
        T.Is("16 check try: net -> one call, no pauses", Once("net"), "Network calls=1");
        T.Is("17 check try: premium -> NeedsPremium, one call", Once("premium"), "NeedsPremium calls=1");
        NexusPremiumCheck.Forget();
        T.Is("18 Forget -> Unknown", NexusPremiumCheck.Current, NexusPremium.Unknown);

        // stage 1 item 2: a removed file, an outdated login, the Nexus limit — own reasons, not the manual window
        AddonService.NewRun("test gone");
        T.Is("19 404 -> Gone, one call, not manual", Dl("gone"), "Gone calls=1",
            AddonService.GoneFiles == 1 && AddonService.ManualReason == AddonService.ManualWhy.None && !AddonService.NetworkDown, State);
        T.Is("20 404 in HttpClient's words -> Gone", Dl("gone2"), "Gone calls=1", AddonService.GoneFiles == 2);
        Dl("gone"); Dl("gone");
        T.Is("21 after 4 removed files the next one is still tried (not counted)", Dl("ok:10"), "Ok calls=1",
            AddonService.ManualReason == AddonService.ManualWhy.None, State);

        AddonService.NewRun("test expired");
        T.Is("22 401 -> LoginExpired, one call, not manual", Dl("expired"), "LoginExpired calls=1",
            AddonService.LoginExpired && AddonService.ManualReason == AddonService.ManualWhy.None && !AddonService.PremiumRefused, State);
        T.Is("23 after 401: no CLI call for the next file", Dl("ok:10"), "LoginExpired calls=0", AddonService.LoginExpiredFiles == 2);
        AddonService.NewRun("Nexus login");
        T.Is("24 new login -> tried again", Dl("ok:10"), "Ok calls=1", !AddonService.LoginExpired && AddonService.LoginExpiredFiles == 0);

        AddonService.NewRun("test limit");
        T.Is("25 429 -> RateLimited at once, no network pauses", Dl("limit"), "RateLimited calls=1",
            AddonService.RateLimited && !AddonService.NetworkDown && AddonService.ManualReason == AddonService.ManualWhy.None, State);
        T.Is("26 after 429: no CLI call for the next file", Dl("ok:10"), "RateLimited calls=0", AddonService.RateLimitedFiles == 2);
        AddonService.NewRun("new install");
        T.Is("27 new install -> tried again", Dl("ok:10"), "Ok calls=1");

        AddonService.NewRun("test 500");
        T.Is("28 Nexus 500 is the server, not 'other': retried", Dl("server ok:10"), "Ok calls=2",
            AddonService.ManualReason == AddonService.ManualWhy.None, State);
        T.Is("29 Nexus 500 longer than the pauses: waited out, not manual", Dl("server server server server server server server ok:10"), "Ok calls=8",
            AddonService.ManualReason == AddonService.ManualWhy.None, State);

        T.Is("30 check try: 401 -> LoginExpired", Once("expired"), "LoginExpired calls=1");
        T.Is("31 check try: 429 -> RateLimited", Once("limit"), "RateLimited calls=1");

        // Wabbajack's own words (from its logs) -> the reason
        foreach (var (line, want) in new[]
        {
            ("Http Error NotFound - Not Found", AddonService.CliResult.FileGone),
            ("Response status code does not indicate success: 404 (Not Found).", AddonService.CliResult.FileGone),
            ("Http Error Unauthorized - Unauthorized", AddonService.CliResult.LoginExpired),
            ("Http Error TooManyRequests - Too Many Requests", AddonService.CliResult.RateLimited),
            ("Http Error InternalServerError - Internal Server Error", AddonService.CliResult.Network),
            ("Nexus Premium is required for automatic downloads", AddonService.CliResult.NeedsPremium),
            ("The connection was reset", AddonService.CliResult.Network),
        })
            T.Is("32 words: " + line, AddonService.ClassifyCli(new[] { "Downloading Nexus File: Cyberpunk2077|1|2", line }), want);
    }

    private sealed class SyncProgress(Action<string> a) : IProgress<string> { public void Report(string v) => a(v); }
}
