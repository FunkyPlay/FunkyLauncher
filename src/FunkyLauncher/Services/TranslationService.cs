// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Security.Cryptography;
using System.Text;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// Russian names of items from the mods. After the Russian version is installed (or on the "Rebuild" button) the helper
/// (src/FunkyPatcher, built into the launcher) reads the load order of the installed modlist and, from a dictionary,
/// makes a few small patch plugins in our own mod folder. The authors' files are never changed; the patch is made on
/// this PC and is not distributed. A failure never breaks the install: the modlist works, the names stay in English,
/// and the reason goes to the log (funkypatcher-log.txt in the install folder, which the error report includes).
/// </summary>
public static class TranslationService
{
    public sealed record Result(bool Built, bool Skipped, int Made, int Patches, string? Error);

    public static string LogFile(Settings s, Modlist m) => Path.Combine(s.InstallDir(m), "funkypatcher-log.txt");
    public static string ReportFile(Settings s, Modlist m) => Path.Combine(s.InstallDir(m), "funkypatcher-report.json");

    /// <summary>The modlist has Russian names (a dictionary is listed in its order file).</summary>
    public static TranslationSpec? Spec(Modlist m) =>
        Mo2Profile.IsNexusList(m) && Addons.Order(m.Id)?.Translation is { ModFolder.Length: > 0, Dicts.Count: > 0 } t ? t : null;

    /// <summary>Russian version is on for this modlist.</summary>
    public static bool RussianOn(Settings s, Modlist m) => Addons.Russian(m.Id) is { } ru && AddonService.Prefs(s, ru).On;

    private static void Log(Settings s, Modlist m, string text)
    {
        try { SafeFile.AppendAllText(LogFile(s, m), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\r\n"); } catch { }
    }

    /// <summary>
    /// Builds the patch plugins and switches them on in the profile. Safe to call again: the old generated plugins are replaced.
    /// Never throws (except for cancellation): the problem comes back in <see cref="Result.Error"/>.
    /// </summary>
    /// <remarks>one build at a time. Two at once deleted each other's plugins and
    /// the biggest one stayed empty while both said "done".</remarks>
    public static async Task<Result> BuildAsync(Settings s, Modlist m, IProgress<string>? progress, CancellationToken token)
    {
        await One.WaitAsync(token);
        try { return Last = await BuildOnceAsync(s, m, progress, token); }
        finally { One.Release(); }
    }
    private static readonly SemaphoreSlim One = new(1, 1);

    /// <summary>The last build of this run: the install's end says when the names could not be built.</summary>
    public static Result? Last { get; internal set; }

    private static async Task<Result> BuildOnceAsync(Settings s, Modlist m, IProgress<string>? progress, CancellationToken token)
    {
        var spec = Spec(m);
        if (spec == null || !RussianOn(s, m)) return new Result(false, true, 0, 0, null);
        var installDir = s.InstallDir(m);
        var mods = Path.Combine(installDir, "mods");
        var target = Path.Combine(mods, spec.ModFolder);
        var order = Addons.Order(m.Id)!;
        try
        {
            if (AddonService.Mo2Running(s, m)) throw new PlayerError(Loc.T("trans.err.mo2"));
            var game = Mo2Profile.GamePath(installDir) ?? throw new InvalidOperationException("game folder is not set in ModOrganizer.ini");
            if (!File.Exists(Path.Combine(Mo2Profile.ProfileDir(s, m), "plugins.txt"))) throw new InvalidOperationException("the MO2 profile is not written yet");
            progress?.Report(Loc.T("trans.building"));
            Log(s, m, $"start {m.Id} {m.Version} launcher {AppConfig.Version}");

            // the dictionaries: the refreshed online copy if its hash is right, else the one built into the launcher
            var dictFiles = new List<string>();
            var tmpDicts = Path.Combine(AppConfig.DataDir, "addons", "tmp-dicts");
            SafeFile.CreateDir(tmpDicts);
            foreach (var d in spec.Dicts)
                dictFiles.Add(await DictFileAsync(d, tmpDicts, token));
            // "without 18+" — the lines of the plugins left out are skipped (no master the player lacks)
            var gone = ModChoices.PluginsGone(s, m);
            if (gone.Count > 0)
                for (int i = 0; i < dictFiles.Count; i++)
                {
                    var (file, skipped) = WithoutPlugins(dictFiles[i], gone, tmpDicts);
                    dictFiles[i] = file;
                    if (skipped > 0) Log(s, m, $"{skipped} lines of the plugins left out skipped (without 18+ or an expansion missing)");
                }

            // built next to the mod folder and moved in only when it is whole
            var building = target + ".building";
            if (Directory.Exists(building)) SafeFile.DeleteDir(building, true);
            SafeFile.CreateDir(building);
            token.ThrowIfCancellationRequested();
            // a separate process
            var r = await PatcherTool.BuildAsync(installDir, m.Mo2Profile, game, dictFiles, building, spec.GameType, spec.Prefix,
                ReportFile(s, m), t => Log(s, m, "  " + t), token);
            if (!r.Ok) throw new InvalidOperationException(r.Error ?? "the helper failed");

            SafeFile.CreateDir(target);
            var before = Generated(target, spec.Prefix);
            RemoveGenerated(target, spec.Prefix);
            foreach (var f in Directory.EnumerateFiles(building).Where(f => Path.GetFileName(f).StartsWith(spec.Prefix + "_", StringComparison.OrdinalIgnoreCase)))
                SafeFile.Move(f, Path.Combine(target, Path.GetFileName(f)), overwrite: true);
            SafeFile.DeleteDir(building, true);
            // every plugin the helper's report lists is in the folder with its records, else it is a failure, not "done"
            if (NotWhole(s, m) is { Count: > 0 } bad) throw new InvalidOperationException("plugins missing or empty after the build: " + string.Join(", ", bad));
            var padded = PadMissing(target, spec.Prefix, before);
            if (padded > 0) Log(s, m, $"kept {padded} empty patch plugins of the earlier build (old saves list them)");
            var meta = Path.Combine(target, "meta.ini");
            if (!File.Exists(meta)) SafeFile.WriteAllText(meta, "[General]\r\nrepository=FunkyPlay\r\ncomments=Generated by Funky Launcher from the item-name dictionary\r\n");
            Mo2Profile.RememberOurs(s, m, spec.ModFolder);
            Mo2Profile.Write(s, m, order, rebuilt: spec.ModFolder);
            MarkBuilt(s, m);
            Log(s, m, $"done: {r.Made} records in {r.Patches} plugins, {r.Skipped} left in English");
            if (r.Unknown > 0)
            {
                Log(s, m, $"OLD HELPER: {r.Unknown} texts stay English, this FunkyPatcher does not know them (it is older than the data)");
                AppLog.Write($"names {m.Id}: FunkyPatcher is older than the data, {r.Unknown} texts stay English");
            }
            return new Result(true, false, r.Made, r.Patches, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            // (Atomic update test): the plugins of the earlier build are not deleted any more — a save lists them, and
            // their loss gave "missing content". After a failed rebuild each one becomes empty (no records, no masters: safe
            // whatever the update changed) and stays in the load order; the names stay English until "Rebuild" works.
            Log(s, m, "FAILED " + ex);
            try
            {
                if (Directory.Exists(target))
                {
                    var kept = 0;
                    foreach (var n in Generated(target, spec.Prefix))
                    {
                        var f = Path.Combine(target, n);
                        if (EmptyFrom(File.ReadAllBytes(f)) is { } empty) { SafeFile.WriteAllBytes(f, empty); kept++; }
                        else SafeFile.Delete(f);
                    }
                    if (kept > 0) Log(s, m, $"kept {kept} plugins of the earlier build as empty ones (saves list them)");
                }
                Mo2Profile.Write(s, m, order, rebuilt: spec.ModFolder);
            }
            catch { }
            try { if (Directory.Exists(target + ".building")) SafeFile.DeleteDir(target + ".building", true); } catch { }
            return new Result(false, false, 0, 0, PlayerError.Reason(ex));
        }
    }

    // ---- 16.12: the names are built for one set of plugins. A plugin of ours may hold names of mods for an expansion
    // next to everything else; once the set changes (an expansion gone or bought, a mod switched off) it must be built again
    // before PLAY, never left from the earlier set.
    private const string BuiltFor = "funky-built-for.txt";

    /// <summary>The plugins switched on in the profile, without our own generated ones (what the names are built from).</summary>
    public static string Composition(Settings s, Modlist m)
    {
        var spec = Spec(m);
        var f = Path.Combine(Mo2Profile.ProfileDir(s, m), "plugins.txt");
        if (spec == null || !File.Exists(f)) return "";
        return string.Join("\n", File.ReadAllLines(f).Where(l => l.StartsWith('*')).Select(l => l[1..].Trim())
            .Where(p => !p.StartsWith(spec.Prefix + "_", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Remembers the set the names were just built for.</summary>
    internal static void MarkBuilt(Settings s, Modlist m)
    {
        if (Spec(m) is not { } spec) return;
        var dir = Path.Combine(s.InstallDir(m), "mods", spec.ModFolder);
        if (!Directory.Exists(dir)) return;
        SafeFile.WriteAllText(Path.Combine(dir, BuiltFor), Composition(s, m));
    }

    /// <summary>A build from before the mark: remembers the current set as the one the names were built for (call it before the
    /// set changes, point 3).</summary>
    internal static void MarkIfUnmarked(Settings s, Modlist m)
    {
        if (Spec(m) is not { } spec) return;
        var dir = Path.Combine(s.InstallDir(m), "mods", spec.ModFolder);
        if (!Directory.Exists(dir) || File.Exists(Path.Combine(dir, BuiltFor)) || Generated(dir, spec.Prefix).Count == 0) return;
        MarkBuilt(s, m);
    }

    /// <summary>the names could not be built again, so this start goes with English names: our generated plugins
    /// are off in plugins.txt (they may hold masters that are not loaded any more). The next PLAY tries the build again.</summary>
    public static int SwitchOffNames(Settings s, Modlist m)
    {
        if (Spec(m) is not { } spec) return 0;
        var f = Path.Combine(Mo2Profile.ProfileDir(s, m), "plugins.txt");
        if (!File.Exists(f)) return 0;
        var n = 0;
        var lines = File.ReadAllLines(f).Select(l =>
        {
            if (l.StartsWith('*') && l[1..].StartsWith(spec.Prefix + "_", StringComparison.OrdinalIgnoreCase)) { n++; return l[1..]; }
            return l;
        }).ToList();
        if (n > 0) { SafeFile.WriteAllLines(f, lines); AppLog.Write($"names: {n} plugins off for this start (English names)"); }
        return n;
    }

    /// <summary>the plugins of the last helper's report that are not in our folder or hold no records (the report has records
    /// for them). No report, or a report of a failed run: nothing to say.</summary>
    internal static List<string> NotWhole(Settings s, Modlist m)
    {
        var bad = new List<string>();
        if (Spec(m) is not { } spec || !File.Exists(ReportFile(s, m))) return bad;
        try
        {
            var dir = Path.Combine(s.InstallDir(m), "mods", spec.ModFolder);
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(ReportFile(s, m)));
            var r = doc.RootElement;
            if (!r.TryGetProperty("Ok", out var ok) || ok.ValueKind != System.Text.Json.JsonValueKind.True) return bad;
            if (!r.TryGetProperty("Patches", out var patches) || patches.ValueKind != System.Text.Json.JsonValueKind.Array) return bad;
            foreach (var p in patches.EnumerateArray())
                if (p.GetProperty("File").GetString() is { Length: > 0 } file && p.GetProperty("Records").GetInt32() > 0
                    && HeaderRecords(Path.Combine(dir, Path.GetFileName(file))) == 0) bad.Add(Path.GetFileName(file));
        }
        catch (Exception ex) { AppLog.Write($"names {m.Id}: the report could not be read: {ex.Message}"); }
        return bad;
    }

    /// <summary>The record count in a plugin's header (0 = empty, missing or not a plugin).</summary>
    private static uint HeaderRecords(string file)
    {
        if (!File.Exists(file)) return 0;
        using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var b = new byte[38]; // TES4 (24 bytes), HEDR (6), version (4), the record count (4)
        if (f.ReadAtLeast(b, b.Length, throwOnEndOfStream: false) < b.Length) return 0;
        return Encoding.ASCII.GetString(b, 0, 4) == "TES4" && Encoding.ASCII.GetString(b, 24, 4) == "HEDR" ? BitConverter.ToUInt32(b, 34) : 0;
    }

    /// <summary>The names must be built again before PLAY: the Russian version is on and the set of plugins differs from the one
    /// they were built for. A build from before this check (no mark): the set now counts as its set, nothing is rebuilt.</summary>
    public static bool Stale(Settings s, Modlist m)
    {
        if (Spec(m) is not { } spec || !RussianOn(s, m)) return false;
        var dir = Path.Combine(s.InstallDir(m), "mods", spec.ModFolder);
        if (!Directory.Exists(dir) || Generated(dir, spec.Prefix).Count == 0) return false;
        var mark = Path.Combine(dir, BuiltFor);
        // built for this set, but a plugin of that build is empty or gone: built again, not taken for ready
        if (NotWhole(s, m) is { Count: > 0 } bad) { AppLog.Write($"names {m.Id}: to be built again, empty or missing: {string.Join(", ", bad)}"); return true; }
        if (!File.Exists(mark)) { MarkBuilt(s, m); return false; }
        return File.ReadAllText(mark) != Composition(s, m);
    }

    private static List<string> Generated(string folder, string prefix) =>
        Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>()
            .Where(n => n.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase) && Path.GetExtension(n).ToLowerInvariant() is ".esm" or ".esp" or ".esl")
            .ToList();

    /// <summary>
    /// 0.1.24: a new dictionary can make fewer patch plugins than the last build did. A save made
    /// with the old ones then says "missing content: FunkyPlay_RU_Names_Raw021.esp…" on load. Harmless, but it scares the
    /// player — so each plugin of the earlier build that is not made again is written back empty (no records, the same
    /// header and flags as a freshly made one, light when that one is light). They stay in the folder, so the next build
    /// keeps them too: the set of names only grows, and old saves never miss a plugin. Returns how many were written.
    /// </summary>
    internal static int PadMissing(string folder, string prefix, IEnumerable<string> before)
    {
        var now = Generated(folder, prefix);
        var missing = before.Where(n => !now.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count == 0 || now.Count == 0) return 0;
        var template = EmptyFrom(File.ReadAllBytes(Path.Combine(folder, now.OrderBy(n => n, StringComparer.Ordinal).First())));
        if (template == null) return 0;
        foreach (var n in missing) SafeFile.WriteAllBytes(Path.Combine(folder, n), template);
        return missing.Count;
    }

    /// <summary>
    /// The TES4 header of a plugin alone: its record count set to 0 and its masters dropped (no records — nothing to
    /// depend on, so a mod switched off later never makes the empty plugin fail to load). Same flags, so light stays light.
    /// </summary>
    internal static byte[]? EmptyFrom(byte[] plugin)
    {
        if (plugin.Length < 24 || Encoding.ASCII.GetString(plugin, 0, 4) != "TES4") return null;
        var size = (int)BitConverter.ToUInt32(plugin, 4);
        if (24 + size > plugin.Length) return null;
        var subs = new MemoryStream();
        var hedr = false;
        for (var o = 24; o + 6 <= 24 + size;)
        {
            var type = Encoding.ASCII.GetString(plugin, o, 4);
            var len = BitConverter.ToUInt16(plugin, o + 4);
            if (o + 6 + len > 24 + size) return null;
            var sub = plugin.AsSpan(o, 6 + len).ToArray();
            if (type == "HEDR" && len >= 8) { BitConverter.GetBytes(0u).CopyTo(sub, 6 + 4); hedr = true; }
            if (type is not ("MAST" or "DATA")) subs.Write(sub); // DATA in TES4 only follows a MAST
            o += 6 + len;
        }
        if (!hedr) return null;
        var head = plugin.AsSpan(0, 24).ToArray();
        BitConverter.GetBytes((uint)subs.Length).CopyTo(head, 4);
        return head.Concat(subs.ToArray()).ToArray();
    }

    /// <summary>Removes the plugins this service generated (our own files) from the mod folder.</summary>
    private static void RemoveGenerated(string folder, string prefix)
    {
        foreach (var f in Directory.EnumerateFiles(folder).ToList())
        {
            var name = Path.GetFileName(f);
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (name.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase) && ext is ".esm" or ".esp" or ".esl")
                SafeFile.Delete(f);
        }
    }

    private static string CacheFile(TranslationDict d) => Path.Combine(OnlineData.AddonsCache, d.Path.Replace('/', Path.DirectorySeparatorChar));

    private static bool HashIs(byte[] data, string sha) =>
        string.IsNullOrEmpty(sha) || Convert.ToHexString(SHA256.HashData(data)).Equals(sha, StringComparison.OrdinalIgnoreCase);

    /// <summary>A file on disk with the dictionary: the online copy refreshed earlier if it passes the hash, else the built-in one.</summary>
    /// <summary>a copy of the dictionary without the lines whose first column (the plugin that owns the record) is one of
    /// <paramref name="gone"/>. The header line stays. The original is never changed. Returns the file to use and how many lines went.</summary>
    internal static (string File, int Skipped) WithoutPlugins(string dict, HashSet<string> gone, string folder)
    {
        var lines = File.ReadAllLines(dict);
        var keep = new List<string>(lines.Length);
        int skipped = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            var tab = lines[i].IndexOf('\t');
            if (i > 0 && tab > 0 && gone.Contains(lines[i][..tab].Trim())) { skipped++; continue; }
            keep.Add(lines[i]);
        }
        if (skipped == 0) return (dict, 0);
        var copy = Path.Combine(folder, Path.GetFileNameWithoutExtension(dict) + ".no18" + Path.GetExtension(dict));
        SafeFile.WriteAllText(copy, string.Join("\n", keep) + "\n", new System.Text.UTF8Encoding(false));
        return (copy, skipped);
    }

    private static async Task<string> DictFileAsync(TranslationDict d, string folder, CancellationToken token)
    {
        var dst = Path.Combine(folder, Path.GetFileName(d.Path));
        var cached = CacheFile(d);
        if (File.Exists(cached))
        {
            var bytes = await File.ReadAllBytesAsync(cached, token);
            if (HashIs(bytes, d.Sha256)) { await SafeFile.WriteAllBytesAsync(dst, bytes, token); return dst; }
        }
        var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/" + d.Path.Replace('\\', '/')))
            ?? throw new FileNotFoundException("dictionary " + d.Path);
        using (var src = res.Stream)
        using (var o = SafeFile.Create(dst)) await src.CopyToAsync(o, token);
        return dst;
    }

    /// <summary>Downloads the current dictionaries from GitHub into the data folder (kept only if the hash is right).</summary>
    public static async Task RefreshDictsAsync(System.Net.Http.HttpClient http, string onlineBase, TranslationSpec spec, CancellationToken token)
    {
        foreach (var d in spec.Dicts)
        {
            try
            {
                var cached = CacheFile(d);
                if (File.Exists(cached) && HashIs(await File.ReadAllBytesAsync(cached, token), d.Sha256)) continue;
                var bytes = await http.GetByteArrayAsync(onlineBase + d.Path, token);
                if (string.IsNullOrEmpty(d.Sha256) || !HashIs(bytes, d.Sha256)) continue;
                SafeFile.CreateDir(Path.GetDirectoryName(cached)!);
                await SafeFile.WriteAllBytesAsync(cached, bytes, token);
            }
            catch { /* offline: the built-in dictionary is used */ }
        }
    }
}
