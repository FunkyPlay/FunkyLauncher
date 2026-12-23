// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.23: FunkyPatcher (Mutagen, GPL-3.0) is its own program, run as a separate process and talked to only
/// through command-line arguments and its JSON report — no Mutagen code inside the launcher's process.
/// The exe comes with each launcher release on GitHub (FunkyPatcher.exe + .sha256) and is kept in DataDir\tools.
/// </summary>
public static class PatcherTool
{
    public sealed record Run(bool Ok, string? Error, int Made, int Skipped, int Patches)
    {
        /// <summary>Dictionary lines of a kind this helper does not know: the helper is older than the data (18.12: the one of
        /// release 0.1.30 left 3721 descriptions, terminal pages and quest texts of the new Starfield data in English).</summary>
        public int Unknown { get; init; }
    }

    private static string ReleaseBase => $"{AppConfig.GitHubUrl}/releases/download/v{AppConfig.Version.Split('+')[0]}/";

    /// <summary>The exe to run: FUNKYLAUNCHER_PATCHER (tests), the one next to the launcher (a build from source), else the downloaded one.</summary>
    public static async Task<string> EnsureAsync(Action<string> log, CancellationToken token)
    {
        var env = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_PATCHER");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        var near = Path.Combine(AppContext.BaseDirectory, "FunkyPatcher.exe");
        if (File.Exists(near)) return near;
        // a test launcher with the data from a local folder takes the helper built there, never the one of a release:
        // a test version has the number of the last release, so it got that release's helper, older than the data
        if (DevLocal.Root is { } root)
        {
            var built = Path.Combine(root, "src", "FunkyPatcher", "bin", "Release", "net10.0", "FunkyPatcher.exe");
            if (File.Exists(built)) { log("helper built from source: " + built); return built; }
            log("no helper built from source in " + root + ": the one of a release is taken, it may be older than the data");
        }
        var dir = Path.Combine(AppConfig.DataDir, "tools", "FunkyPatcher-" + AppConfig.Version.Split('+')[0]);
        var exe = Path.Combine(dir, "FunkyPatcher.exe");
        if (File.Exists(exe)) return exe;

        SafeFile.CreateDir(dir);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher/" + AppConfig.Version);
        // (Atomic update test): a launcher whose own release is not on GitHub (a test build, or an asset not uploaded
        // yet) got 404 here and the Russian names were lost. Then: the newest helper already on this PC, else the latest release's.
        var bases = new[] { ReleaseBase, $"{AppConfig.GitHubUrl}/releases/latest/download/" };
        string? expected = null, baseUrl = null;
        foreach (var b in bases)
        {
            try
            {
                log("download " + b + "FunkyPatcher.exe");
                expected = (await http.GetStringAsync(b + "FunkyPatcher.exe.sha256", token)).Trim().Split(' ', '\t', '\r', '\n')[0];
                baseUrl = b;
                break;
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                log("  not there (404)");
            }
        }
        if (expected == null || baseUrl == null)
        {
            if (Newest() is { } had) { log("  using the helper already on this PC: " + had); return had; }
            throw new InvalidOperationException("FunkyPatcher: no release with the helper");
        }
        if (expected.Length != 64) throw new InvalidOperationException("FunkyPatcher: bad .sha256");
        var part = exe + ".dl";
        await Downloader.GetFileAsync(baseUrl + "FunkyPatcher.exe", part, 0, null, token, "FunkyPatcher", canContinue: false); // continues after a break
        string got;
        await using (var f = File.OpenRead(part)) got = Convert.ToHexString(await SHA256.HashDataAsync(f, token));
        if (!got.Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            SafeFile.Delete(part);
            throw new InvalidOperationException("FunkyPatcher: sha256 does not match");
        }
        SafeFile.Move(part, exe, true);
        return exe;
    }

    /// <summary>The newest FunkyPatcher an earlier launcher version already downloaded (DataDir\tools\FunkyPatcher-x.y.z).</summary>
    private static string? Newest()
    {
        try
        {
            return Directory.EnumerateDirectories(Path.Combine(AppConfig.DataDir, "tools"), "FunkyPatcher-*")
                .Select(d => (Dir: d, V: Version.TryParse(Path.GetFileName(d)["FunkyPatcher-".Length..], out var v) ? v : null))
                .Where(x => x.V != null && File.Exists(Path.Combine(x.Dir, "FunkyPatcher.exe")))
                .OrderByDescending(x => x.V).Select(x => Path.Combine(x.Dir, "FunkyPatcher.exe")).FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>Tests: runs instead of the helper (the folder to write into, the report file).</summary>
    internal static Func<string, string, CancellationToken, Task<Run>>? Fake;

    /// <summary>Runs FunkyPatcher and reads its report. Its console lines go to <paramref name="log"/>.</summary>
    public static async Task<Run> BuildAsync(string mo2, string profile, string game, IReadOnlyList<string> dicts, string outDir,
        string gameType, string prefix, string report, Action<string> log, CancellationToken token)
    {
        if (Fake != null) return await Fake(outDir, report, token);
        var exe = await EnsureAsync(log, token);
        // 0.1.27: FunkyPatcher up to 0.1.26 left its temporary folder in %TEMP% every run — cleaned here, whatever its version
        var cleaned = await Task.Run(() => FunkyShared.PatcherTemp.CleanOld(TimeSpan.FromHours(6)), token);
        if (cleaned > 0) AppLog.Write($"patcher: old temporary folders removed — {cleaned}");
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        void Add(string k, string v) { psi.ArgumentList.Add(k); psi.ArgumentList.Add(v); }
        Add("--mo2", mo2); Add("--profile", profile); Add("--game", game);
        foreach (var d in dicts) Add("--dict", d);
        Add("--out", outDir); Add("--game-type", gameType); Add("--name", prefix); Add("--report", report);
        if (File.Exists(report)) SafeFile.Delete(report);

        using var p = new Process { StartInfo = psi };
        var err = new StringBuilder();
        p.OutputDataReceived += (_, e) => { if (e.Data != null) log(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try { await p.WaitForExitAsync(token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
        p.WaitForExit();                                               // the last output lines

        if (!File.Exists(report)) return new Run(false, $"FunkyPatcher exit {p.ExitCode}: {err.ToString().Trim()}", 0, 0, 0);
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(report, token));
        var r = doc.RootElement;
        int Num(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        var skipped = r.TryGetProperty("Skipped", out var sk) && sk.ValueKind == JsonValueKind.Object ? sk.EnumerateObject().Sum(x => x.Value.GetInt32()) : 0;
        var patches = r.TryGetProperty("Patches", out var pa) && pa.ValueKind == JsonValueKind.Array ? pa.GetArrayLength() : 0;
        var ok = r.TryGetProperty("Ok", out var o) && o.ValueKind == JsonValueKind.True;
        var error = r.TryGetProperty("Error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        return new Run(ok && p.ExitCode == 0, error ?? (p.ExitCode != 0 ? err.ToString().Trim() : null), Num("Made"), skipped, patches)
        {
            Unknown = sk.ValueKind == JsonValueKind.Object && sk.TryGetProperty("field not supported", out var un) ? un.GetInt32() : 0,
        };
    }
}
