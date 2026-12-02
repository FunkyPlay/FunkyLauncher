// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net;
using System.Net.Http;

namespace FunkyLauncher.Core;

/// <summary>
/// 0.1.26: where the catalog and the addons files are read from. Launchers up to 0.1.24.2 read the "main" branch, this one
/// reads "data2", so new modlist versions do not reach the old launchers. "main" is used only when the whole data2 branch
/// is gone; a single missing file, a network error or a server error is never replaced with a file from main (the two
/// branches hold different modlist versions) — then the cached copy or the one built into the launcher is used.
/// The two branches also have separate caches.
/// </summary>
public static class OnlineData
{
    public const string Main = "main";
    public const string Data2 = "data2";
    private const string Raw = "https://raw.githubusercontent.com/FunkyPlay/FunkyLauncher/";
    private const string BranchApi = "https://api.github.com/repos/FunkyPlay/FunkyLauncher/branches/";

    /// <summary>FUNKYLAUNCHER_ADDONS_BRANCH (developer tests only): exactly this branch, no other one instead.</summary>
    public static readonly string? TestBranch =
        Environment.GetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_BRANCH") is { Length: > 0 } b && b.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') ? b : null;

    private static string SourceFile => Path.Combine(AppConfig.DataDir, "data-source.txt");
    private static string? _branch;

    /// <summary>The branch in use: the one the catalog last came from (kept between starts), data2 at first.</summary>
    public static string Branch => _branch ??= TestBranch ?? (AppConfig.NexusEdition || SavedMain() ? Main : Data2);

    private static bool SavedMain()
    {
        try { return File.Exists(SourceFile) && File.ReadAllText(SourceFile).Trim() == Main; } catch { return false; }
    }

    public static string CatalogUrl(string branch) => Raw + branch + "/catalog2.json";
    public static string AddonsUrl => Raw + Branch + "/addons/";

    /// <summary>The cache of the branch in use. data2 has its own folder: the old one holds the files of main
    /// (an older launcher on the same PC keeps writing there).</summary>
    public static string CacheDir => Branch == Data2 ? Path.Combine(AppConfig.DataDir, Data2) : AppConfig.DataDir;
    public static string AddonsCache => Path.Combine(CacheDir, "addons");

    /// <summary>The catalog text and its branch; null = nothing reliable came, keep what we have.</summary>
    public static async Task<(string Json, string Branch)?> FetchCatalogAsync(HttpClient http, CancellationToken token)
    {
        var first = TestBranch ?? Data2;
        using (var r = await http.GetAsync(CatalogUrl(first), token))
        {
            if (r.IsSuccessStatusCode) return (await r.Content.ReadAsStringAsync(token), first);
            Services.AppLog.Write($"data: catalog of {first}: HTTP {(int)r.StatusCode}");
            if (r.StatusCode != HttpStatusCode.NotFound || TestBranch != null || DevLocal.Root != null) return null;
        }
        // raw answers 404 both for a missing file and for a missing branch: ask GitHub about the branch itself
        using (var r = await http.GetAsync(BranchApi + Data2, token))
            if (r.StatusCode != HttpStatusCode.NotFound)
            {
                Services.AppLog.Write($"data: no catalog in {Data2}, branch check HTTP {(int)r.StatusCode} — not taking {Main}");
                return null;
            }
        Services.AppLog.Write($"data: no branch {Data2}, using {Main}");
        using (var r = await http.GetAsync(CatalogUrl(Main), token))
            return r.IsSuccessStatusCode ? (await r.Content.ReadAsStringAsync(token), Main) : null;
    }

    /// <summary>A good catalog came from this branch: its cache and its addons are used from now on.</summary>
    public static void Use(string branch)
    {
        _branch = branch;
        if (TestBranch != null) return;
        try
        {
            Directory.CreateDirectory(AppConfig.DataDir);
            File.WriteAllText(SourceFile, branch);
        }
        catch { }
    }
}
