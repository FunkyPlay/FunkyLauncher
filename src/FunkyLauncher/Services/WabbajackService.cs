// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>Finds or downloads the official Wabbajack and runs its command-line tool.</summary>
public static class WabbajackService
{
    private static string ManagedRoot => Path.Combine(AppConfig.DataDir, "Wabbajack");

    /// <summary>--shots only: a throwaway login file, to show the side panel noticing a login.</summary>
    internal static string? TestLoginFile;

    public static string NexusLoginFile => TestLoginFile ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wabbajack", "encrypted", "nexus-oauth-info");

    public static bool IsNexusLoggedIn => File.Exists(NexusLoginFile);

    /// <summary>Path to wabbajack-cli.exe if one is present (managed copy first, then FUNKYLAUNCHER_WABBAJACK_DIR for our own tests).</summary>
    public static string? FindCli()
    {
        foreach (var root in new[] { ManagedRoot, Environment.GetEnvironmentVariable("FUNKYLAUNCHER_WABBAJACK_DIR") ?? "" })
        {
            if (root.Length == 0 || !Directory.Exists(root)) continue;
            var found = Directory.EnumerateFiles(root, "wabbajack-cli.exe", SearchOption.AllDirectories)
                .Where(f => root != ManagedRoot || Unpacked(f))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (found != null) return found;
        }
        return null;
    }

    private const string DoneMark = "funkylauncher-unpacked.txt";

    /// <summary>(the same slip as Mod Organizer's, players 097 and #711 "Access to the path 'Wabbajack.exe' is denied"): a version
    /// folder whose unpacking was broken off had wabbajack-cli.exe and was taken as ready. An older launcher deleted the zip only
    /// after all of it was unpacked: a zip still beside the folder means it is not whole. Now a mark is written when it is.</summary>
    private static bool Unpacked(string cli)
    {
        try
        {
            var dir = Directory.GetParent(Path.GetDirectoryName(cli)!)!.FullName;
            return File.Exists(Path.Combine(dir, DoneMark)) || !File.Exists(dir + ".zip");
        }
        catch { return true; }
    }

    /// <summary>The Wabbajack GUI that sits next to the cli folder (used for Nexus login).</summary>
    public static string? FindGui()
    {
        var cli = FindCli();
        if (cli == null) return null;
        var versionDir = Directory.GetParent(Path.GetDirectoryName(cli)!)!.FullName;
        var gui = Path.Combine(versionDir, "Wabbajack.exe");
        return File.Exists(gui) ? gui : null;
    }

    public static string? CliVersion()
    {
        var cli = FindCli();
        if (cli == null) return null;
        return Directory.GetParent(Path.GetDirectoryName(cli)!)!.Name;
    }

    private const string ReleasesPage = "https://github.com/wabbajack-tools/wabbajack/releases/";

    /// <summary>The latest release: its version, archive and size (0 = not known). (support #918, "403 (rate limit exceeded)" at
    /// the Nexus login): GitHub's API answers 60 questions an hour per address, and a VPN or a provider shares one address between many
    /// people. On that refusal the version is taken from where the usual releases page leads (<paramref name="page"/> must not follow it).</summary>
    internal static async Task<(string Tag, string Url, long Size)> LatestAsync(HttpClient api, HttpClient page, CancellationToken token)
    {
        using (var r = await api.GetAsync(AppConfig.WabbajackReleasesApi, token))
        {
            if (r.StatusCode is not (System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests))
            {
                r.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(token));
                var tag = doc.RootElement.GetProperty("tag_name").GetString()!;
                var asset = doc.RootElement.GetProperty("assets").EnumerateArray().First(a => a.GetProperty("name").GetString() == tag + ".zip");
                return (tag, asset.GetProperty("browser_download_url").GetString()!, asset.GetProperty("size").GetInt64());
            }
            AppLog.Write($"wabbajack: GitHub's limit (HTTP {(int)r.StatusCode}), the version from the releases page");
            using var to = await page.GetAsync(ReleasesPage + "latest", HttpCompletionOption.ResponseHeadersRead, token);
            var found = System.Text.RegularExpressions.Regex.Match(to.Headers.Location?.ToString() ?? "", @"^https://github\.com/wabbajack-tools/wabbajack/releases/tag/([0-9]+(?:\.[0-9]+)+)$");
            if (!found.Success) { r.EnsureSuccessStatusCode(); throw new HttpRequestException("GitHub: no release"); }
            var v = found.Groups[1].Value;
            return (v, $"{ReleasesPage}download/{v}/{v}.zip", 0);
        }
    }

    private static readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>Downloads the latest official Wabbajack release zip from GitHub and unpacks it. one at a time (the login and
    /// the install asked for it together and broke each other's file); the second one takes what the first has put in.</summary>
    public static async Task<string> DownloadAsync(IProgress<int> progress, CancellationToken token)
    {
        await _one.WaitAsync(token);
        try { return FindGui() != null && FindCli() is { } there ? there : await DownloadCoreAsync(progress, token); }
        finally { _one.Release(); }
    }

    private static async Task<string> DownloadCoreAsync(IProgress<int> progress, CancellationToken token)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher");
        using var page = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        page.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher");
        var (tag, url, size) = await LatestAsync(http, page, token);

        SafeFile.CreateDir(ManagedRoot);
        var zipPath = Path.Combine(ManagedRoot, tag + ".zip");
        await Downloader.GetFileAsync(url, zipPath, size, (done, all) => { if (all > 0) progress.Report((int)(done * 100 / all)); }, token); // continues after a break

        await Task.Run(() => PutIn(zipPath, Path.Combine(ManagedRoot, tag)), token);
        return FindCli() ?? throw new InvalidOperationException("wabbajack-cli.exe not found after unpacking");
    }

    /// <summary>Unpacked beside first, then moved into place whole: broken off in the middle, nothing looks ready.</summary>
    internal static void PutIn(string zipPath, string target)
    {
        var tmp = Path.Combine(AppConfig.DataDir, "Wabbajack-unpack");
        if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
        SafeFile.Guard(Path.Combine(tmp, "x")); ZipFile.ExtractToDirectory(zipPath, tmp);
        SafeFile.WriteAllText(Path.Combine(tmp, DoneMark), "ok");
        if (Directory.Exists(target)) SafeFile.DeleteDir(target, true);
        SafeFile.MoveDir(tmp, target);
        try { SafeFile.Delete(zipPath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("wabbajack: its zip stays: " + ex.Message); }
    }

    /// <summary>Downloads any file (used for .wabbajack files from GitHub Releases). through <see cref="Downloader"/>,
    /// so a break continues from the same byte and a short file is never taken as done.</summary>
    public static Task DownloadFileAsync(string url, string target, IProgress<int> progress, CancellationToken token) =>
        Downloader.GetFileAsync(url, target, 0, (done, size) => { if (size > 0) progress.Report((int)(done * 100 / size)); }, token);

    /// <summary>Runs wabbajack-cli and streams every output line.</summary>
    public static async Task<int> RunAsync(string args, Action<string> onLine, CancellationToken token)
    {
        var cli = FindCli() ?? throw new InvalidOperationException("wabbajack-cli.exe not found");
        var psi = new ProcessStartInfo(cli, args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(cli)!,
        };
        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        using var reg = token.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } });
        await p.WaitForExitAsync(CancellationToken.None);
        token.ThrowIfCancellationRequested();
        return p.ExitCode;
    }

    /// <summary>Number of archives listed in a .wabbajack file (it is a zip with a "modlist" JSON entry).</summary>
    public static int CountArchives(string wabbajackFile)
    {
        try
        {
            using var zip = ZipFile.OpenRead(wabbajackFile);
            var entry = zip.GetEntry("modlist");
            if (entry == null) return 0;
            using var s = entry.Open();
            using var doc = JsonDocument.Parse(s);
            return doc.RootElement.TryGetProperty("Archives", out var a) ? a.GetArrayLength() : 0;
        }
        catch
        {
            return 0;
        }
    }
}
