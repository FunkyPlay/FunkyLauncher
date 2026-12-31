// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net.Http;
using System.Text.Json;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.19 "back to the previous version" for modlists the launcher installs itself (Neon / Atomic / Nova Nights). They
/// update in place, so before an update the old state of everything the update changes is kept in
/// &lt;install&gt;\_rollback: replaced mod folders (moved, not copied — same disk, no extra space), the profile files
/// (modlist / plugins / load order), our own files and the lists the old version was installed from. "Back to version X"
/// swaps the two states — nothing is downloaded; the same button then goes forward again. One previous version is kept:
/// the next update starts a new one. While the player is on the older version, the launcher keeps using that version's
/// lists (toggling Russian / 18+ never writes the newer order into the profile); updating again is only by the button.
/// </summary>
public static class ModlistRollback
{
    public const string StoreName = "_rollback";
    /// <summary>The lists (main, packs, order) the current install was made from: written after every successful install.</summary>
    public const string ListsName = "_funky-lists";

    private static readonly string[] ListKinds = { "main", "order", "ru", "adult", "hd", "upscaling", "voice", "heavy", "high" };
    /// <summary>The kinds a snapshot looked for (one per line). One without this file was made before 02.12: "high" was
    /// forgotten, and a pack could appear later without a new version (Atomic Nights 0.1.2: heavy, high) — so there a missing
    /// optional pack does not mean "that version had no such pack".</summary>
    private const string KindsFile = "kinds.txt";

    /// <summary>Did this snapshot look for the kind (then a missing file = that version had no such pack)?</summary>
    public static bool Covers(string listsDir, string kind)
    {
        var f = Path.Combine(listsDir, KindsFile);
        return File.Exists(f) ? File.ReadAllLines(f).Contains(kind) : kind is "main" or "order";
    }

    /// <summary>Some pack of the installed version is missing from its snapshot without being known to not exist.</summary>
    public static bool Partial(string listsDir, string modlistId) =>
        ListKinds.Any(k => !Covers(listsDir, k) && !File.Exists(Path.Combine(listsDir, $"{modlistId}-{k}.json")));

    /// <summary>The version installed is not the catalog's and its own lists were not kept: the current lists describe
    /// another version, so a profile write must not reorder or switch off what is on (see Mo2Profile.Write).</summary>
    public static bool ListsUnknown(Settings s, Modlist m) =>
        _updating != m.Id && Mo2Profile.IsNexusList(m) && s.IsInstalled(m)
        && s.InstalledVersion(m) is { Length: > 0 } v && v != m.Version && !HasLists(Path.Combine(s.InstallDir(m), ListsName), m.Id);

    /// <summary>Support 24.12: the folder holds this modlist's own base list and order. A folder with the lists of another modlist
    /// only (or a broken one) is not "the lists of the installed version": by it every list of this modlist would be "missing"
    /// and the player was told that the server had not answered.</summary>
    public static bool HasLists(string listsDir, string modlistId) =>
        File.Exists(Path.Combine(listsDir, $"{modlistId}-main.json")) && File.Exists(Path.Combine(listsDir, $"{modlistId}-order.json"));
    private static readonly string[] ProfileFiles = { "modlist.txt", "plugins.txt", "loadorder.txt", "lockedorder.txt", "settings.ini", Mo2Profile.StateName };

    /// <summary>The modlist being updated right now (its old state goes into the store); null when none.</summary>
    private static string? _updating;
    internal static bool IsUpdating(Modlist m) => _updating == m.Id;
    private static string _root = "";

    public sealed class Info
    {
        public string Version { get; set; } = "";
        public DateTime Date { get; set; }
        public bool Lists { get; set; }
    }

    private static string Store(string installDir) => Path.Combine(installDir, StoreName);
    private static string Items(string installDir) => Path.Combine(Store(installDir), "items");
    private static string Index(string installDir) => Path.Combine(Store(installDir), "items.txt");
    private static string Absent(string installDir) => Path.Combine(Store(installDir), "absent.txt");
    private static string InfoFile(string installDir) => Path.Combine(Store(installDir), "info.json");

    /// <summary>The version kept for "back to version X" (null when there is none).</summary>
    public static Info? Kept(string installDir)
    {
        try { return File.Exists(InfoFile(installDir)) ? JsonSerializer.Deserialize<Info>(File.ReadAllText(InfoFile(installDir))) : null; }
        catch { return null; }
    }

    // ---------- the lists of the installed version ----------

    /// <summary>
    /// For <see cref="Addons"/>: the folder with the lists of the version actually installed, when it is not the
    /// catalog's version (the player went back, or has not updated yet). Null = use the current lists.
    /// </summary>
    public static string? InstalledLists(Settings s, Modlist m)
    {
        if (_updating == m.Id || !Mo2Profile.IsNexusList(m) || !s.IsInstalled(m)) return null;
        // the same version too. An installed build keeps the mods it was installed with; a list changed without
        // a new version reaches it only as a fixed link to the same file (Addons merges those), never as a mod added or removed
        if (s.InstalledVersion(m) is not { Length: > 0 } v) return null;
        var dir = Path.Combine(s.InstallDir(m), ListsName);
        if (HasLists(dir, m.Id)) return dir;
        if (Directory.Exists(dir)) return null; // not this modlist's lists: the current ones, never "no list at all"
        // an older version with no copy of its own lists takes the copy kept in the
        // launcher, so "Current" never works by the newer lists (check, reinstall, mod list, Play)
        return v != m.Version && Directory.Exists(s.InstallDir(m)) && FromArchive(m, v, dir) ? dir : null;
    }

    private static readonly object ArchiveLock = new();

    /// <summary>the lists of an older version kept in the launcher itself (addons/archive/&lt;id&gt;-&lt;version&gt;/),
    /// written next to the install as its own lists. False = the launcher keeps no lists of that version.</summary>
    public static bool FromArchive(Modlist m, string version, string into)
    {
        var got = new Dictionary<string, string>();
        foreach (var kind in ListKinds)
            if (ArchiveJson(m.Id, version, kind) is { } json) got[kind] = json;
        if (!got.ContainsKey("main") || !got.ContainsKey("order")) return false;
        lock (ArchiveLock) // the page's checks run on other threads: one writer, the others find it written
        try
        {
            if (Directory.Exists(into)) return true;
            var part = into + ".part";
            if (Directory.Exists(part)) SafeFile.DeleteDir(part, true);
            SafeFile.CreateDir(part);
            foreach (var (kind, json) in got) SafeFile.WriteAllText(Path.Combine(part, $"{m.Id}-{kind}.json"), json);
            SafeFile.WriteAllLines(Path.Combine(part, KindsFile), ListKinds); // the archive is the whole version: a missing pack = it had none
            SafeFile.MoveDir(part, into);
            AppLog.Write($"rollback: lists of {m.Id} {version} taken from the launcher's archive");
            return Directory.Exists(into);
        }
        catch (Exception ex) { AppLog.Write($"rollback: lists of {m.Id} {version} from the archive not written: {ex.Message}"); return false; }
    }

    /// <summary>Test hook: the archive's lists come from here instead of the launcher's resources.</summary>
    internal static Func<string, string?>? ArchiveSource;

    internal static string? ArchiveJson(string id, string version, string kind)
    {
        var rel = $"addons/archive/{id}-{version}/{id}-{kind}.json";
        if (ArchiveSource != null) return ArchiveSource(rel);
        try
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/" + rel));
            if (res == null) return null;
            using var r = new StreamReader(res.Stream);
            return r.ReadToEnd();
        }
        catch { return null; }
    }

    /// <summary>an install of an older version with no copy of its lists (made before 0.1.19, or
    /// the copy was lost): its lists are taken from the repository's history now, not only at the next update, so "Check",
    /// repair and the mod switches compare with ITS version, never with the catalog's newer one. True if they were fetched.</summary>
    public static async Task<bool> FillMissingListsAsync(Settings s, Modlist m, CancellationToken token)
    {
        if (!ListsUnknown(s, m) || s.InstalledVersion(m) is not { Length: > 0 } v) return false;
        var lists = Path.Combine(s.InstallDir(m), ListsName);
        if (FromArchive(m, v, lists)) return true; // kept in the launcher (works offline and in the Nexus version too)
        try { await FetchOldListsAsync(m, v, lists, token); }
        catch (Exception ex) { AppLog.Write($"rollback: lists of {m.Id} {v} not fetched: {ex.Message}"); return false; }
        var ok = Directory.Exists(lists);
        AppLog.Write($"rollback: lists of {m.Id} {v} {(ok ? "taken from the history" : "not found in the history")}");
        return ok;
    }

    /// <summary>After a successful install: the lists it was made from are kept next to it.</summary>
    public static void SnapshotLists(Settings s, Modlist m)
    {
        try
        {
            var dir = Path.Combine(s.InstallDir(m), ListsName);
            if (Directory.Exists(dir)) SafeFile.DeleteDir(dir, true);
            SafeFile.CreateDir(dir);
            foreach (var kind in ListKinds)
                if (Addons.RawJson(m.Id, kind) is { } json) SafeFile.WriteAllText(Path.Combine(dir, $"{m.Id}-{kind}.json"), json);
            SafeFile.WriteAllLines(Path.Combine(dir, KindsFile), ListKinds);
        }
        catch (Exception ex) { AppLog.Write("rollback: lists not kept: " + ex.Message); }
    }

    // ---------- during an update ----------

    /// <summary>Starts an update from <paramref name="fromVersion"/>: a fresh store with the profile files and the old lists.</summary>
    public static async Task BeginAsync(Settings s, Modlist m, string fromVersion, CancellationToken token)
    {
        var dir = s.InstallDir(m);
        _root = Path.GetFullPath(dir).TrimEnd('\\');
        var resumed = false;
        try
        {
            // one previous version is kept. (Atomic at Funky's: the update stopped on a checksum, the second try wiped the
            // store with the old versions of the mods the first try had already replaced and the old lists): a store of the
            // same version is an unfinished update of it, so it is kept and added to (what is in it already wins)
            if (Directory.Exists(Store(dir)))
            {
                Info? was = null;
                try { was = JsonSerializer.Deserialize<Info>(File.ReadAllText(InfoFile(dir))); } catch { }
                resumed = was != null && was.Version == fromVersion && Directory.Exists(Items(dir));
                if (!resumed) SafeFile.DeleteDir(Store(dir), true);
            }
            SafeFile.CreateDir(Items(dir));
            foreach (var p in Directory.Exists(Path.Combine(dir, "profiles")) ? Directory.GetDirectories(Path.Combine(dir, "profiles")) : Array.Empty<string>())
                foreach (var f in ProfileFiles)
                    SaveFile(Path.Combine("profiles", Path.GetFileName(p), f));
            SaveFile("funkylauncher-mods.txt");
            // the lists of the old version: kept since 0.1.19; an older install — taken from the repository's history
            var lists = Path.Combine(dir, ListsName);
            if (!Directory.Exists(lists)) await FetchOldListsAsync(m, fromVersion, lists, token);
            var hasLists = Directory.Exists(lists) || Directory.Exists(Path.Combine(Items(dir), ListsName));
            if (Directory.Exists(lists)) MoveIn(ListsName, lists); else if (!hasLists) MarkAbsent(ListsName);
            SafeFile.WriteAllText(InfoFile(dir), JsonSerializer.Serialize(new Info { Version = fromVersion, Date = DateTime.Now, Lists = hasLists }));
            _updating = m.Id;
            AppLog.Write($"rollback: keeping {m.Id} {fromVersion} in {Store(dir)} (lists: {hasLists}{(resumed ? ", the unfinished update's store goes on" : "")})");
        }
        catch (Exception ex)
        {
            AppLog.Write("rollback: not started: " + ex.Message);
            _updating = null;
            // nothing of the build was changed yet. Its own lists go back to their place (they were lost with the store), a
            // store of an unfinished update stays (it holds the old mods), and the update stops here with the reason: going on
            // would leave no way back to the version that works
            try
            {
                var lists = Path.Combine(dir, ListsName);
                var taken = Path.Combine(Items(dir), ListsName);
                if (!resumed)
                {
                    if (!Directory.Exists(lists) && Directory.Exists(taken)) SafeFile.MoveDir(taken, lists);
                    if (Directory.Exists(Store(dir)) && !Directory.Exists(taken)) SafeFile.DeleteDir(Store(dir), true);
                }
            }
            catch (Exception e) { AppLog.Write("rollback: not cleaned: " + e.Message); }
            if (ex is OperationCanceledException) throw;
            throw new PlayerError(Loc.F("update.begin.failed", PlayerError.Reason(ex)));
        }
    }

    /// <summary>The update finished (any outcome): the store stays; a successful one gets its own lists kept.</summary>
    public static void End(Settings s, Modlist m, bool success)
    {
        // a reinstall or repair of an installed build keeps the lists it was installed from (a first install writes them)
        if (_updating != m.Id) { if (success && !(s.IsInstalled(m) && Directory.Exists(Path.Combine(s.InstallDir(m), ListsName)))) SnapshotLists(s, m); return; }
        _updating = null;
        if (success) SnapshotLists(s, m);
    }

    private static bool Active(string installDir) =>
        _updating != null && string.Equals(Path.GetFullPath(installDir).TrimEnd('\\'), _root, StringComparison.OrdinalIgnoreCase);

    /// <summary>A mod folder the update replaced: the old one goes into the store instead of being deleted.</summary>
    public static void KeepMod(string modsDir, string modFolder, string oldDir)
    {
        var installDir = Path.GetDirectoryName(Path.GetFullPath(modsDir).TrimEnd('\\'))!;
        if (Active(installDir) && Directory.Exists(oldDir))
            try { MoveIn(Path.Combine("mods", modFolder), oldDir); return; }
            catch (Exception ex) { AppLog.Write($"rollback: {modFolder} not kept: {ex.Message}"); }
        if (Directory.Exists(oldDir)) SafeFile.DeleteDir(oldDir, true);
    }

    /// <summary>A mod folder the update added (the old version did not have it).</summary>
    public static void AddedMod(string modsDir, string modFolder)
    {
        var installDir = Path.GetDirectoryName(Path.GetFullPath(modsDir).TrimEnd('\\'))!;
        if (Active(installDir)) MarkAbsent(Path.Combine("mods", modFolder));
    }

    /// <summary>A file of ours the update is about to write or patch (own files, deltas): its old content is kept.</summary>
    public static void BeforeWrite(string installDir, string file)
    {
        if (!Active(installDir)) return;
        var rel = Path.GetRelativePath(_root, Path.GetFullPath(file));
        if (rel.StartsWith("..")) return;
        SaveFile(rel);
    }

    // ---------- the store: first write wins (it is the old version's state) ----------

    private static HashSet<string> ReadSet(string file) =>
        File.Exists(file) ? File.ReadAllLines(file).Where(l => l.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase) : new(StringComparer.OrdinalIgnoreCase);

    private static bool Known(string rel) => ReadSet(Index(_root)).Contains(rel) || ReadSet(Absent(_root)).Contains(rel);

    private static void SaveFile(string rel)
    {
        if (Known(rel)) return;
        var src = Path.Combine(_root, rel);
        if (!File.Exists(src)) { MarkAbsent(rel); return; }
        var dst = Path.Combine(Items(_root), rel);
        SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
        SafeFile.Copy(src, dst);
        SafeFile.AppendAllLines(Index(_root), new[] { rel });
    }

    private static void MoveIn(string rel, string from)
    {
        if (Known(rel)) { if (Directory.Exists(from)) SafeFile.DeleteDir(from, true); return; }
        var dst = Path.Combine(Items(_root), rel);
        SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
        SafeFile.MoveDir(from, dst);
        SafeFile.AppendAllLines(Index(_root), new[] { rel });
    }

    private static void MarkAbsent(string rel)
    {
        if (Known(rel)) return;
        SafeFile.AppendAllLines(Absent(_root), new[] { rel });
    }

    // ---------- back (and forward again) ----------

    /// <summary>
    /// Swaps the installed version with the kept one. Throws with a readable text if the game or MO2 is running.
    /// Returns the version now installed.
    /// </summary>
    public static string Swap(Settings s, Modlist m)
    {
        if (AddonService.Mo2Running(s, m) || BackupService.GameRunning(m)) throw new PlayerError(Loc.T("addon.err.mo2"));
        var dir = Path.GetFullPath(s.InstallDir(m)).TrimEnd('\\');
        if (FinishInterrupted(s, m)) return s.InstalledVersion(m) ?? "";
        var info = Kept(dir) ?? throw new InvalidOperationException("no kept version");
        var current = s.InstalledVersion(m) ?? "";
        var items = Items(dir);
        var tmp = Path.Combine(Store(dir), "items-swap");
        if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
        SafeFile.CreateDir(tmp);
        var index = ReadSet(Index(dir));
        var absent = ReadSet(Absent(dir));
        bool Exists(string p) => Directory.Exists(p) || File.Exists(p);
        // the whole plan first, written down: a swap stopped half way (the PC went off, a file held) is finished by the next
        // start from this plan (FinishInterrupted), never left with half of each version
        var plan = new SwapPlan { Version = info.Version, Previous = current, Date = DateTime.Now };
        // what only the current version has goes into the store
        foreach (var rel in absent)
            if (Exists(Path.Combine(dir, rel))) { plan.Moves.Add(new[] { Path.Combine(dir, rel), Path.Combine(tmp, rel) }); plan.NewIndex.Add(rel); }
        // the kept version's state comes back; its counterpart goes into the store
        foreach (var rel in index)
        {
            var cur = Path.Combine(dir, rel);
            if (Exists(cur)) { plan.Moves.Add(new[] { cur, Path.Combine(tmp, rel) }); plan.NewIndex.Add(rel); }
            else plan.NewAbsent.Add(rel);
            plan.Moves.Add(new[] { Path.Combine(items, rel), cur });
        }
        var stale = Path.Combine(Store(dir), "swap-done.txt");
        if (File.Exists(stale)) SafeFile.Delete(stale);
        SafeFile.WriteAllText(Journal(dir), JsonSerializer.Serialize(plan));
        Run(s, m, dir, plan);
        AppLog.Write($"rollback: {m.Id} {current} → {info.Version} ({index.Count} back, {absent.Count} put aside)");
        return info.Version;
    }

    public sealed class SwapPlan
    {
        public string Version { get; set; } = "";
        public string Previous { get; set; } = "";
        public DateTime Date { get; set; }
        public List<string[]> Moves { get; set; } = new();
        public List<string> NewIndex { get; set; } = new();
        public List<string> NewAbsent { get; set; } = new();
    }

    private static string Journal(string installDir) => Path.Combine(Store(installDir), "swap.json");

    /// <summary>Tests only: called before each step of a swap with its number; a throw there is a stop at that step.</summary>
    /// <summary>Test hook: right after move i, before its count is written (the power going off there).</summary>
    internal static Action<int>? Moved;

    internal static Action<int>? Step;

    /// <summary>A swap that stopped half way: finished from its written plan. True if there was one to finish.
    /// Throws (the plan stays for the next try) if a file is still held.</summary>
    public static bool FinishInterrupted(Settings s, Modlist m)
    {
        if (!s.IsInstalled(m)) return false;
        var dir = Path.GetFullPath(s.InstallDir(m)).TrimEnd('\\');
        var j = Journal(dir);
        if (!File.Exists(j)) return false;
        if (JsonSerializer.Deserialize<SwapPlan>(File.ReadAllText(j)) is not { } plan) { SafeFile.Delete(j); return false; }
        Run(s, m, dir, plan);
        AppLog.Write($"rollback: {m.Id} an unfinished swap to {plan.Version} finished");
        return true;
    }

    /// <summary>Each step looks where its file is now, so running the plan again after a stop goes on from where it stopped.</summary>
    private static void Run(Settings s, Modlist m, string dir, SwapPlan plan)
    {
        var items = Items(dir);
        var tmp = Path.Combine(Store(dir), "items-swap");
        bool Exists(string p) => Directory.Exists(p) || File.Exists(p);
        // how many moves are done is written after each one. The folders decide, the count only helps: a move whose source is
        // gone is done (a stop between the move and its count); a folder that moves twice (the current one out, the kept one in
        // under the same name) has both places full once the second move is done, and that second move's source is gone then
        // (a count lost with the power: the folders still tell)
        var doneFile = Path.Combine(Store(dir), "swap-done.txt");
        var done = File.Exists(doneFile) && int.TryParse(File.ReadAllText(doneFile).Trim(), out var d) ? d : 0;
        var n = 0;
        for (var i = 0; i < plan.Moves.Count; i++)
        {
            Step?.Invoke(n++);
            if (i < done) continue;
            var (from, to) = (plan.Moves[i][0], plan.Moves[i][1]);
            if (Exists(from))
            {
                if (Exists(to))
                {
                    var refilled = plan.Moves.Skip(i + 1).Any(x => string.Equals(x[1], from, StringComparison.OrdinalIgnoreCase) && !Exists(x[0]));
                    if (!refilled) throw new IOException("both places hold it: " + from + " / " + to);
                }
                else
                {
                    SafeFile.CreateDir(Path.GetDirectoryName(to)!);
                    if (Directory.Exists(from)) SafeFile.MoveDir(from, to); else SafeFile.Move(from, to);
                    Moved?.Invoke(i);
                }
            }
            SafeFile.WriteAllText(doneFile, (i + 1).ToString());
        }
        Step?.Invoke(n++);
        if (Directory.Exists(tmp))
        {
            if (Directory.Exists(items)) SafeFile.DeleteDir(items, true);
            Step?.Invoke(n++);
            SafeFile.MoveDir(tmp, items);
        }
        Step?.Invoke(n++);
        SafeFile.WriteAllLines(Index(dir), plan.NewIndex);
        SafeFile.WriteAllLines(Absent(dir), plan.NewAbsent);
        var hasLists = Directory.Exists(Path.Combine(items, ListsName));
        SafeFile.WriteAllText(InfoFile(dir), JsonSerializer.Serialize(new Info { Version = plan.Previous, Date = plan.Date, Lists = hasLists }));
        s.MarkInstalled(m, dir, plan.Version);
        SafeFile.Delete(Journal(dir));
        if (File.Exists(doneFile)) SafeFile.Delete(doneFile);
    }

    /// <summary>"Delete the previous version": the store goes away (the current version is not touched).</summary>
    public static void Forget(Settings s, Modlist m)
    {
        var store = Store(s.InstallDir(m));
        if (Directory.Exists(store)) SafeFile.DeleteDir(store, true);
    }

    // ---------- lists of an install made before 0.1.19 ----------

    /// <summary>Test hook: the repository the lists' history is read from.</summary>
    internal static string Repo = "FunkyPlay/FunkyLauncher";

    /// <summary>
    /// The newest commit of the online catalog that still says <paramref name="version"/> for this modlist; the lists of
    /// that commit are the ones the old version was installed from. Nothing found / offline = no lists (the rollback still
    /// swaps the mod folders and the profile).
    /// </summary>
    private static async Task FetchOldListsAsync(Modlist m, string version, string into, CancellationToken token)
    {
        if (AppConfig.NexusEdition) return; // Nexus version: nothing from the internet but the install itself
        // 0.1.29: a time-out in the middle left a half-filled lists folder, which then passed for the
        // installed version's own lists without "main" -> "mod list not found". Now the lists are read into a side folder
        // and put in place only when complete; a network failure is tried again after a pause.
        var part = into + ".part";
        for (var attempt = 0; ; attempt++)
        {
            try { if (Directory.Exists(part)) SafeFile.DeleteDir(part, true); } catch { }
            try
            {
                await FetchOldListsOnceAsync(m, version, part, token);
                if (Directory.Exists(part)) SafeFile.MoveDir(part, into);
                return;
            }
            catch (Exception ex) when (!token.IsCancellationRequested && NetErrors.IsNetwork(ex) && attempt < ListRetryPauses.Length)
            {
                AppLog.Write($"rollback: old lists: network ({ex.Message}), again in {ListRetryPauses[attempt].TotalSeconds:0} s");
                await Task.Delay(ListRetryPauses[attempt], token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                // the update goes on: the rollback then swaps the mod folders and the profile, without the old lists
                AppLog.Write("rollback: old lists not found: " + ex.Message);
                try { if (Directory.Exists(part)) SafeFile.DeleteDir(part, true); } catch { }
                return;
            }
        }
    }

    /// <summary>Test hook: pauses before the second and third try of the old lists.</summary>
    internal static TimeSpan[] ListRetryPauses = { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15) };

    private static async Task FetchOldListsOnceAsync(Modlist m, string version, string into, CancellationToken token)
    {
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher/" + AppConfig.Version);
            // main first (the versions of the launchers before 0.1.26), then data2, then data3: the versions only they have
            // data3 twice: the folder of 0.2.0 (its history has the versions up to the day 0.2.1 came), then this launcher's own
            // and the folder of 0.2.1 and 0.2.2 between them: the versions the players have before 0.2.3 are only there
            foreach (var (branch, prefix) in new[] { (OnlineData.Main, ""), (OnlineData.Data2, ""), (OnlineData.Data3, OnlineData.DataFolder020), (OnlineData.Data3, OnlineData.DataFolder021), (OnlineData.Data3, OnlineData.DataFolder) })
            {
                string log;
                // data3 keeps its data in data/ (the root there is the old launchers'); main and data2 at the root
                try { log = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/commits?sha={branch}&path={prefix}catalog2.json&per_page=60", token); }
                catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { continue; } // no such branch
                foreach (var c in JsonDocument.Parse(log).RootElement.EnumerateArray().Take(60))
                    if (await TakeListsAsync(http, c.GetProperty("sha").GetString()!, prefix, m, version, into, token)) return;
            }
            AppLog.Write($"rollback: no lists of {m.Id} {version} in the history");
        }
    }

    /// <summary>True = this commit has the version (its lists are in the folder, or it turned out to have no full set).</summary>
    private static async Task<bool> TakeListsAsync(HttpClient http, string sha, string prefix, Modlist m, string version, string into, CancellationToken token)
    {
        var cat = JsonDocument.Parse(await http.GetStringAsync($"https://raw.githubusercontent.com/{Repo}/{sha}/{prefix}catalog2.json", token)).RootElement;
        var lists = cat.ValueKind == JsonValueKind.Array ? cat : cat.GetProperty("modlists");
        var ml = lists.EnumerateArray().FirstOrDefault(x => x.TryGetProperty("id", out var id) && id.GetString() == m.Id);
        if (ml.ValueKind != JsonValueKind.Object || !ml.TryGetProperty("version", out var v) || v.GetString() != version) return false;
        SafeFile.CreateDir(into);
        var covered = new List<string>();
        foreach (var kind in ListKinds)
            try
            {
                var json = await http.GetStringAsync($"https://raw.githubusercontent.com/{Repo}/{sha}/{prefix}addons/{Uri.EscapeDataString($"{m.Id}-{kind}.json")}", token);
                SafeFile.WriteAllText(Path.Combine(into, $"{m.Id}-{kind}.json"), json);
                covered.Add(kind);
            }
            // 404 = no such pack in that version; a network error says nothing about the pack
            catch (HttpRequestException ex) { if (ex.StatusCode == System.Net.HttpStatusCode.NotFound) covered.Add(kind); }
        if (!File.Exists(Path.Combine(into, $"{m.Id}-main.json")) || !covered.Contains("order")) { SafeFile.DeleteDir(into, true); return true; }
        SafeFile.WriteAllLines(Path.Combine(into, KindsFile), covered);
        AppLog.Write($"rollback: lists of {m.Id} {version} taken from {sha[..7]}");
        return true;
    }
}
