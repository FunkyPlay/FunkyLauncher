// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO.Compression;
using System.Text;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// "Make an error report": collects launcher, Wabbajack, MO2 and game mod logs into one zip on the
/// Desktop. Nothing is sent anywhere — the player sends the file to support themselves.
/// 0.1.27: every file goes in through <see cref="ReportMask"/> — no Windows user name or computer name inside.
/// </summary>
public static class ReportService
{
    private const long MaxFile = 5L * 1024 * 1024;

    public static async Task<string> CreateAsync(Settings settings, Modlist ml, CancellationToken token)
    {
        var name = $"FunkyLauncher-report-{DateTime.Now:yyyyMMdd-HHmm}.zip";
        var target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name);
        var game = await SystemCheck.FindGameAsync(ml, token);

        var info = new StringBuilder()
            .AppendLine($"Funky Launcher {AppConfig.Version}")
            .AppendLine($"Windows: {Environment.OSVersion.VersionString}")
            .AppendLine($"Date: {DateTime.Now:yyyy-MM-dd HH:mm}")
            .AppendLine($"Modlist: {ml.Title} {ml.Version} (needs game {ml.GameVersion})")
            .AppendLine($"Install dir: {settings.InstallDir(ml)} (installed: {settings.IsInstalled(ml)})")
            .AppendLine($"Game: {game?.Version ?? "not found"} {game?.Path}")
            .AppendLine($"Wabbajack: {WabbajackService.CliVersion() ?? "not found"}")
            .AppendLine($"Nexus login: {WabbajackService.IsNexusLoggedIn}")
            .AppendLine($"Admin rights: {LowRights.IsAdminToken()}")
            .AppendLine($"WebView2: {WebProfile.RuntimeVersion() ?? "not installed"}");

        await Task.Run(() =>
        {
            using var zip = ZipFile.Open(target, ZipArchiveMode.Create);
            var e = zip.CreateEntry("info.txt");
            using (var w = new StreamWriter(e.Open())) w.Write(ReportMask.Text(info.ToString()));

            AddSettings(zip, Path.Combine(AppConfig.DataDir, "settings.json"));
            AddLogTail(zip, AppLog.File, "launcher/launcher.log"); // the launcher's own reasons of failures
            var cli = WabbajackService.FindCli();
            if (cli != null) AddNewest(zip, "wabbajack", Path.Combine(Path.GetDirectoryName(cli)!, "logs"), "*.log", 3, false);

            var dir = settings.InstallDir(ml);
            AddNewest(zip, "mo2", Path.Combine(dir, "logs"), "*.log", 5, false);
            AddNewest(zip, "mods-logs", Path.Combine(dir, "overwrite"), "*.log", 30, true);
            AddNewest(zip, "crashes", Path.Combine(dir, "overwrite"), "crash-*.txt", 3, true);
            // 0.1.20: REDscope crash files (which script ran at the moment of the crash) and its own log
            var redscope = Path.Combine(dir, "overwrite", "red4ext", "plugins", "REDscope");
            AddRedscopeCrashes(zip, "redscope/crashes", Path.Combine(redscope, "crashes"));
            AddNewest(zip, "redscope", redscope, "REDscope-internal.log", 1, false);
            // 0.1.23 (Neon 0.1.8, chat Cyberpunk): Advanced Crash Reporter — its newest reports (MO2 writes them into overwrite)
            AddNewest(zip, "acr", Path.Combine(dir, "overwrite", "bin", "x64", "plugins", "AdvancedCrashReporter", "reports"), "*", 3, true);
            // the Russian names helper: its log (why a build failed) and its report
            foreach (var f in new[] { "funkypatcher-log.txt", "funkypatcher-report.json" })
                try { if (File.Exists(Path.Combine(dir, f))) Add(zip, "translation", Path.Combine(dir, f)); } catch { }

            if (game != null)
            {
                AddNewest(zip, "game-cet", Path.Combine(game.Path, "bin", "x64", "plugins", "cyber_engine_tweaks"), "*.log", 10, false);
                AddNewest(zip, "game-red4ext", Path.Combine(game.Path, "red4ext", "logs"), "*.log", 5, false);
                AddNewest(zip, "game-acr", Path.Combine(game.Path, "bin", "x64", "plugins", "AdvancedCrashReporter", "reports"), "*", 3, true);
            }
        }, token);
        return target;
    }

    /// <summary>The last 256 KB of a log (the launcher's log grows over months).</summary>
    private static void AddLogTail(ZipArchive zip, string file, string entryName)
    {
        try
        {
            if (!File.Exists(file)) return;
            using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (src.Length > 256 * 1024) src.Seek(-256 * 1024, SeekOrigin.End);
            using var tail = new MemoryStream();
            src.CopyTo(tail);
            var data = ReportMask.Bytes(tail.ToArray());
            using var dst = zip.CreateEntry(entryName).Open();
            dst.Write(data, 0, data.Length);
        }
        catch { }
    }

    /// <summary>settings.json without secrets: a saved key (an old settings file may still have one) never goes into a report.</summary>
    private static void AddSettings(ZipArchive zip, string file)
    {
        try
        {
            if (!File.Exists(file)) return;
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file)) as System.Text.Json.Nodes.JsonObject;
            if (node == null) return; // unreadable settings are left out rather than copied raw
            foreach (var key in node.Select(p => p.Key).Where(k => k.EndsWith("Key", StringComparison.OrdinalIgnoreCase)).ToList())
                node[key] = string.IsNullOrEmpty(node[key]?.ToString()) ? "" : "(hidden)";
            var entry = zip.CreateEntry("launcher/settings.json");
            using var w = new StreamWriter(entry.Open());
            w.Write(ReportMask.Text(node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true })));
        }
        catch { /* settings are optional in a report */ }
    }

    private static void AddNewest(ZipArchive zip, string folder, string dir, string pattern, int count, bool recursive)
    {
        if (!Directory.Exists(dir)) return;
        var files = new DirectoryInfo(dir)
            .EnumerateFiles(pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .OrderByDescending(f => f.LastWriteTime).Take(count);
        foreach (var f in files)
            Add(zip, folder + "/" + Path.GetRelativePath(dir, f.DirectoryName!).Replace('\\', '/').Replace("./", "").TrimEnd('.'), f.FullName);
    }

    /// <summary>The 3 newest crashes of REDscope: each crash is a few files with one name and different endings
    /// (.crash + .crash.json in 3.0, .txt + .txt.json before); big dumps (.zip, .dmp) are left out.</summary>
    private static void AddRedscopeCrashes(ZipArchive zip, string folder, string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var files = new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.TopDirectoryOnly)
                .Where(f => !f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
                         && !f.Extension.Equals(".dmp", StringComparison.OrdinalIgnoreCase)
                         && !f.Name.StartsWith("session", StringComparison.OrdinalIgnoreCase))
                .ToList();
            static string Stem(FileInfo f) => f.Name.Split('.')[0];
            var newest = files.GroupBy(Stem).OrderByDescending(g => g.Max(f => f.LastWriteTime)).Take(3);
            foreach (var g in newest)
                foreach (var f in g) Add(zip, folder, f.FullName);
        }
        catch { /* crash files are optional in a report */ }
    }

    private static void Add(ZipArchive zip, string folder, string file)
    {
        try
        {
            var fi = new FileInfo(file);
            if (!fi.Exists || fi.Length > MaxFile) return;
            // FileShare.ReadWrite: logs may still be open by the game or MO2
            using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var buf = new MemoryStream();
            src.CopyTo(buf);
            var data = ReportMask.Bytes(buf.ToArray());
            var entry = zip.CreateEntry(ReportMask.Text((folder.TrimEnd('/') + "/" + fi.Name).Replace("//", "/")));
            using var dst = entry.Open();
            dst.Write(data, 0, data.Length);
        }
        catch { /* a locked or vanished log is not worth failing the report */ }
    }
}
