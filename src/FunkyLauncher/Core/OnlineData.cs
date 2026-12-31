// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net;
using System.Net.Http;

namespace FunkyLauncher.Core;

/// <summary>
/// 0.1.26: where the catalog and the addons files are read from. this launcher reads "data3" only (see Data3). Launchers up to 0.1.24.2 read the "main" branch, this one
/// reads "data2", so new modlist versions do not reach the old launchers. "main" is used only when the whole data2 branch
/// is gone; a single missing file, a network error or a server error is never replaced with a file from main (the two
/// branches hold different modlist versions) — then the cached copy or the one built into the launcher is used.
/// The two branches also have separate caches.
/// </summary>
public static class OnlineData
{
    public const string Main = "main";
    public const string Data2 = "data2";
    /// <summary>the launcher with the build cards reads "data3". data2 stays as it is for 0.1.26–0.1.30: they would
    /// update "Current" in place and put 18+ in without asking.</summary>
    public const string Data3 = "data3";
    /// <summary>The branch this launcher reads; never another one instead (its versions are for other launchers).</summary>
    public const string Current = Data3;
    private const string Raw = "https://raw.githubusercontent.com/FunkyPlay/FunkyLauncher/";

    /// <summary>FUNKYLAUNCHER_ADDONS_BRANCH (developer tests only): exactly this branch, no other one instead.</summary>
    public static readonly string? TestBranch =
        Environment.GetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_BRANCH") is { Length: > 0 } b && b.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') ? b : null;

    private static string SourceFile => Path.Combine(AppConfig.DataDir, "data-source.txt");
    private static string? _branch;

    /// <summary>The branch in use: data3. The branch an older launcher wrote to data-source.txt (main, data2) is not
    /// taken: its versions are not this launcher's.</summary>
    public static string Branch => _branch ??= TestBranch ?? Current;

    /// <summary>The folder of this launcher's data in its branch. The root (catalog2.json, addons) stays as 0.1.30 left it for
    /// launchers 0.1.24.2 and older (they read main) and is never read here.
    /// 0.2.1 has a folder of its own. Our own mods of a build come inside the launcher (own.zip), so lists that
    /// switch them on must never reach 0.2.0; "data/" stays byte for byte as 0.2.0 reads it.
    /// the same for 0.2.3: its lists switch on own mods that are not inside 0.2.1 and 0.2.2, so "data021/" stays as they read it.</summary>
    public const string DataFolder = "data023/";
    /// <summary>The folder launchers 0.2.1 and 0.2.2 read (the older versions of the builds are in its history).</summary>
    public const string DataFolder021 = "data021/";
    /// <summary>The folder launcher 0.2.0 reads (the older versions of the builds are in its history).</summary>
    public const string DataFolder020 = "data/";
    public static string CatalogUrl(string branch) => Raw + branch + "/" + DataFolder + "catalog2.json";
    public static string AddonsUrl => Raw + Branch + "/" + DataFolder + "addons/";

    /// <summary>The cache of the branch in use. data2 has its own folder: the old one holds the files of main
    /// (an older launcher on the same PC keeps writing there).</summary>
    /// data3 has its own folder too: the data2 one stays for 0.1.26–0.1.30 on the same PC, never read here.</summary>
    /// and the folder of 0.2.1 has its own cache: a 0.2.0 on the same PC keeps "data3" for itself.</summary>
    /// and the folder of 0.2.3: what 0.2.1 and 0.2.2 have cached is never taken for this launcher's data.</summary>
    public static string CacheDir => Branch == Main ? AppConfig.DataDir : Path.Combine(AppConfig.DataDir, Branch == Data3 ? Data3 + "-023" : Branch);
    public static string AddonsCache => Path.Combine(CacheDir, "addons");

    /// <summary>The catalog text and its branch; null = nothing reliable came, keep what we have.</summary>
    public static async Task<(string Json, string Branch)?> FetchCatalogAsync(HttpClient http, CancellationToken token)
    {
        var first = TestBranch ?? Current;
        using var r = await http.GetAsync(CatalogUrl(first), token);
        if (r.IsSuccessStatusCode) return (await r.Content.ReadAsStringAsync(token), first);
        // no data3 yet (or no network): the cache of data3 or the data built into the launcher, never data2 or main
        Services.AppLog.Write($"data: catalog of {first}: HTTP {(int)r.StatusCode}, keeping the cached or built-in data");
        return null;
    }

    /// <summary>A good catalog came from this branch: its cache and its addons are used from now on.</summary>
    public static void Use(string branch)
    {
        _branch = branch;
        if (TestBranch != null) return;
        try
        {
            SafeFile.CreateDir(AppConfig.DataDir);
            SafeFile.WriteAllText(SourceFile, branch);
        }
        catch { }
    }
}
