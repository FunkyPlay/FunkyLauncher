// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Net.Http;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// puts our translations made as deltas (see <see cref="RecordDelta"/>) into the modlist on the
/// player's PC. Each plugin by itself: the author's file must be exactly the one the delta was made to (SHA-256), the
/// result must be exactly Funky's file (SHA-256). Anything that does not work out (no store, another version of the mod,
/// a broken delta) leaves that mod in English and the install goes on; the player gets one plain line about it.
/// A translated plugin whose mod is off, gone or no longer listed is taken out of our folder (else the game would load a
/// translation without its mod).
/// </summary>
public static class TranslationDeltaService
{
    /// <summary>How many plugins stayed in English in the last run (0 = all translated or nothing to do).</summary>
    public static int LastSkipped { get; private set; }

    /// <summary>a switch of the language counts from zero, not from an install of another modlist before it.</summary>
    internal static void Forget() { LastSkipped = 0; LastManual = new(); }

    public static async Task ApplyAsync(Settings s, Modlist m, string installDir, bool russian, CancellationToken token)
    {
        LastSkipped = 0;
        LastManual = new();
        if (Addons.RuDeltas(m.Id) is not { } td)
        {
            if (russian) AppLog.Write($"translation delta {m.Id}: no list in the data, none of our translations are put in"); // was silent
            return;
        }
        var outDir = Path.Combine(installDir, "mods", td.Folder);
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (russian)
        {
            var wanted = ModsOn(s, m);
            var off = td.Files.Where(f => !On(f, wanted)).ToList();
            if (off.Count > 0)
                AppLog.Write($"translation delta {m.Id}: {off.Count} of {td.Files.Count} not made, the mod is off: {string.Join(", ", off.Take(10).Select(f => f.Plugin))}{(off.Count > 10 ? ", ..." : "")}");
            using var http = new HttpClient(DevLocal.Handler()) { Timeout = TimeSpan.FromMinutes(3) };
            var store = td.Files.Any(f => !f.Transfer) ? await OpenStoreAsync(http, m.Id, td.Store, token) : null;
            foreach (var f in td.Files)
            {
                token.ThrowIfCancellationRequested();
                if (!On(f, wanted)) continue; // the mod is off (said above)
                var src = Path.Combine(installDir, "mods", f.ModFolder, f.Basis.Length > 0 ? f.Basis : f.Plugin);
                var noDelta = !f.Transfer && store == null;
                if (!File.Exists(src))
                {
                    if (noDelta) continue; // the translator's archive alone is of no use
                    // not installed yet (its own archive waits for the manual window): its translator's archive is asked
                    // for in the same window, so the player downloads both at once
                    if (f.Nexus2 is { ModId: > 0 } && f.Archive2 is { } w2) await EnsureTranslatorArchiveAsync(s, m, f, w2, token);
                    continue;
                }
                var dst = Path.Combine(outDir, f.Plugin);
                try
                {
                    if (File.Exists(dst) && Sha(await File.ReadAllBytesAsync(dst, token)) == f.Result) { keep.Add(Norm(f.Plugin)); continue; }
                    if (noDelta) { LastSkipped++; continue; } // said once, when the store was opened
                    var basis = await File.ReadAllBytesAsync(src, token);
                    if (Sha(basis) != f.Source) { Skip(f, "the mod's file is another version"); continue; }
                    var bases = new List<byte[]> { basis };
                    if (f.Nexus2 is { ModId: > 0 } && f.Archive2 is { } a2)
                    {
                        // RU+: the translator's file from his Nexus archive; the archive stays in downloads, only
                        // the result goes into mods. Not downloaded, another file or no such entry: this translation stays out
                        var bb2 = await TranslatorFileAsync(s, m, f, a2, token);
                        if (bb2 == null) continue;
                        bases.Add(bb2);
                    }
                    else if (f.ModFolder2.Length > 0)
                    {
                        var b2 = Path.Combine(installDir, "mods", f.ModFolder2, f.Plugin2.Length > 0 ? f.Plugin2 : f.Plugin);
                        if (!File.Exists(b2)) { Skip(f, "no translator's file"); continue; }
                        var bb2 = await File.ReadAllBytesAsync(b2, token);
                        if (Sha(bb2) != f.Source2) { Skip(f, "the translator's file is another version"); continue; }
                        bases.Add(bb2);
                    }
                    if (f.File3.Length > 0)
                    {
                        var ba2 = Path.Combine(installDir, "mods", f.ModFolder, f.Ba2);
                        var b3 = File.Exists(ba2) ? await Task.Run(() => NifFixer.ReadFromBa2(ba2, f.File3), token) : null;
                        if (b3 == null || Sha(b3) != f.Source3) { Skip(f, "the author's strings are another version"); continue; }
                        bases.Add(b3);
                    }
                    var moreOk = true;
                    foreach (var x in f.More)
                    {
                        var bx = Path.Combine(installDir, "mods", x.ModFolder, x.File);
                        var bbx = File.Exists(bx) ? await File.ReadAllBytesAsync(bx, token) : null;
                        if (bbx == null || Sha(bbx) != x.Sha256) { Skip(f, "another file it needs is missing or another version"); moreOk = false; break; }
                        bases.Add(bbx);
                    }
                    if (!moreOk) continue;
                    byte[] res;
                    if (f.Transfer)
                    {
                        // (Fallout 4): the translator's text into our plugin; anything but the text changed: thrown away
                        if (bases.Count < 2) { Skip(f, "no translator's file"); continue; }
                        var made = await Task.Run(() => PluginTextTransfer.Transfer(bases[0], bases[1]).Result, token);
                        if (!await Task.Run(() => PluginTextTransfer.Verify(bases[0], made), token)) { Skip(f, "more than the text would change"); continue; }
                        res = made;
                    }
                    else
                    {
                        var delta = await store!(f.Delta);
                        if (delta == null || Sha(delta) != f.DeltaSha256) { Skip(f, "no such delta in the store, or another file"); continue; }
                        res = await Task.Run(() => StringsDelta.Is(delta) ? StringsDelta.Apply(delta, bases) : RecordDelta.Apply(delta, bases), token);
                    }
                    if (Sha(res) != f.Result) { Skip(f, "the result is not Funky's file"); continue; }
                    SafeFile.CreateDir(Path.GetDirectoryName(dst)!); // "strings/…" too
                    var tmp = dst + ".funkytmp";
                    await SafeFile.WriteAllBytesAsync(tmp, res, token);
                    SafeFile.Move(tmp, dst, true);
                    keep.Add(Norm(f.Plugin));
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Skip(f, ex.Message); }
            }
            // a Russian strings file of ours that was not made,
            // and the mod has no Russian one of its own: the game in Russian finds no text at all. The mod's own English file
            // from the player's PC goes in under the Russian name, so the player reads English. Nothing of it is in our data.
            foreach (var f in td.Files)
            {
                if (!On(f, wanted) || keep.Contains(Norm(f.Plugin)) || EnglishName(f.Plugin) is not { } en) continue;
                try
                {
                    var modDir = Path.Combine(installDir, "mods", f.ModFolder);
                    if (!Directory.Exists(modDir) || FromMod(modDir, f.Plugin) != null) continue; // the mod has Russian itself
                    // or another mod that is on brings it loose (a translator's mod): the game reads that one
                    if (wanted.Any(w => !w.Equals(td.Folder, StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(installDir, "mods", w, f.Plugin.Replace('/', Path.DirectorySeparatorChar))))) continue;
                    if (FromMod(modDir, en) is not { } eng) continue;
                    var dst = Path.Combine(outDir, f.Plugin);
                    SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
                    await SafeFile.WriteAllBytesAsync(dst, eng, token);
                    keep.Add(Norm(f.Plugin));
                    AppLog.Write($"translation delta {f.ModFolder}/{f.Plugin}: not made, the mod's English text put in its place (no LOOKUP FAILED)");
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { AppLog.Write($"translation delta {f.ModFolder}/{f.Plugin}: no English text either ({ex.Message})"); }
            }
            // a line that stays English is said in the journal only: the mod itself is translated and works
            await Task.Run(() => ScriptLines.Make(s, installDir, td, wanted, keep, token), token);
            await Task.Run(() => MenuTexts.Make(installDir, td, wanted, keep, token), token);
        }
        // our folder holds only translations that are valid now (the folder is ours: nothing of the player's is there)
        if (Directory.Exists(outDir))
            foreach (var file in Directory.EnumerateFiles(outDir, "*", SearchOption.AllDirectories))
            {
                var rel = Norm(Path.GetRelativePath(outDir, file));
                if (rel.Equals("meta.ini", StringComparison.OrdinalIgnoreCase) || keep.Contains(rel)) continue;
                try { SafeFile.Delete(file); AppLog.Write($"translation delta: removed {rel}"); } catch { }
            }
        if (Directory.Exists(outDir)) Mo2Profile.RememberOurs(s, m, td.Folder);
    }

    /// <summary>The mod folders that are on, from every pack of the modlist. (Fallout 4 chat): it was the base only, so the
    /// translation of a mod of the 18+ pack (Vtaw Wardrobe 9) was never made.</summary>
    internal static HashSet<string> ModsOn(Settings s, Modlist m)
    {
        var want = ModChoices.Filter(s, m);
        var on = OnPcBuild.ModOn(s, m); // the pack is on too, as in the profile
        return Addons.All(m.Id).SelectMany(a => a.Mods).Where(want).Select(x => x.ModFolder).Where(on).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    internal static bool On(TranslationDelta f, HashSet<string> on) => on.Contains(f.ModFolder) && (f.ModFolder2.Length == 0 || on.Contains(f.ModFolder2));

    private static bool HasStore(TranslationDeltas td) =>
        td.Store.Length > 0 || DevLocal.Root != null && Environment.GetEnvironmentVariable("FUNKYLAUNCHER_RU_DELTAS") is { Length: > 0 };

    /// <summary>"Verify files": our translations that are not on disk though they can be made: the mod is on and its file is the one
    /// the delta is for. What cannot be made here (no store, another version, a translator's archive needed) is not a broken modlist.</summary>
    internal static List<string> Gone(Settings s, Modlist m, string installDir)
    {
        var res = new List<string>();
        if (Addons.RuDeltas(m.Id) is not { } td || !HasStore(td)) return res;
        var on = ModsOn(s, m);
        foreach (var f in td.Files.Where(f => !f.Transfer && f.Nexus2 is not { ModId: > 0 } && f.ModFolder2.Length == 0 && f.File3.Length == 0 && On(f, on)))
            try
            {
                if (File.Exists(Path.Combine(installDir, "mods", td.Folder, f.Plugin))) continue;
                var src = Path.Combine(installDir, "mods", f.ModFolder, f.Basis.Length > 0 ? f.Basis : f.Plugin);
                if (File.Exists(src) && Sha(File.ReadAllBytes(src)) == f.Source) res.Add(Path.GetFileName(f.Plugin));
            }
            catch (Exception e) { AppLog.Write($"translation delta not checked: {f.Plugin}: {e.Message}"); }
        return res;
    }

    /// <summary>the translators' archives the install of this modlist takes besides the mods (Russian only), each once: their
    /// mod is wanted and the translation is not made yet. Our own deltas without a store are not made, so nothing is taken for them.</summary>
    public static List<AddonArchive> TranslatorArchives(Settings s, Modlist m, Func<string, bool> wanted)
    {
        var res = new List<AddonArchive>();
        if (s.LangOf(m.Id) != "ru" || Addons.RuDeltas(m.Id) is not { } td) return res;
        var store = HasStore(td);
        var outDir = Path.Combine(s.InstallDir(m), "mods", td.Folder);
        foreach (var f in td.Files)
        {
            if (f.Nexus2 is not { ModId: > 0 } || f.Archive2 is not { LocalFileName.Length: > 0 } a) continue;
            if (!f.Transfer && !store || !wanted(f.ModFolder) || f.ModFolder2.Length > 0 && !wanted(f.ModFolder2)) continue;
            if (res.Any(x => x.LocalFileName.Equals(a.LocalFileName, StringComparison.OrdinalIgnoreCase))) continue;
            try { if (Path.Combine(outDir, f.Plugin) is var made && File.Exists(made) && Sha(made).Equals(f.Result, StringComparison.OrdinalIgnoreCase)) continue; }
            catch (IOException) { continue; } // in use right now: it is there
            res.Add(a);
        }
        return res;
    }

    private static string Norm(string rel) => rel.Replace('\\', '/');

    /// <summary>The translator's file (RU+): his archive in the modlist's downloads (downloaded from Nexus when missing, the
    /// same way as the mods), checked by SHA-256, the one file read out of it. Null (and one line in the log) when any step fails.</summary>
    private static async Task<byte[]?> TranslatorFileAsync(Settings s, Modlist m, TranslationDelta f, AddonArchive a2, CancellationToken token)
    {
        if (await EnsureTranslatorArchiveAsync(s, m, f, a2, token) is not { } arc) return null;
        var tmp = Path.Combine(Path.GetTempPath(), "funkylauncher-ru2-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            SafeFile.CreateDir(tmp);
            var one = Path.Combine(tmp, Path.GetFileName(f.File2));
            if (await Task.Run(() => Archives.ExtractOne(arc, f.File2, one), token) == null || !File.Exists(one)) { Skip(f, "no such file in the translator's archive"); return null; }
            var b = await File.ReadAllBytesAsync(one, token);
            if (Sha(b) != f.Source2) { Skip(f, "the translator's file is another version"); return null; }
            return b;
        }
        finally { try { SafeFile.DeleteDir(tmp, true); } catch { } }
    }

    /// <summary>translators' archives Nexus would not give without Premium, for the manual download window
    /// (after the mods' own files, in the list's order, marked "Russian translation", skippable). Filled by <see cref="ApplyAsync"/>.</summary>
    public static List<ManualItem> LastManual { get; private set; } = new();

    /// <summary>The translator's archive in the modlist's downloads, checked by SHA-256; downloaded when missing. Null when it
    /// is not there (a free account: it goes to <see cref="LastManual"/>; the translation stays out this time).</summary>
    private static async Task<string?> EnsureTranslatorArchiveAsync(Settings s, Modlist m, TranslationDelta f, AddonArchive a2, CancellationToken token)
    {
        var downloads = s.DownloadsDir(m);
        var arc = Path.Combine(downloads, a2.LocalFileName);
        if (File.Exists(arc) && string.Equals(Sha(arc), a2.Sha256, StringComparison.OrdinalIgnoreCase)) return arc;
        if (LastManual.Any(i => i.ArchiveName.Equals(a2.LocalFileName, StringComparison.OrdinalIgnoreCase))) return null; // asked for already
        SafeFile.CreateDir(downloads);
        var x = new AddonMod { Id = f.ModFolder + " RU", ModFolder = f.ModFolder, Nexus = f.Nexus2!, Archive = a2 };
        var got = await DownloadTranslator(x, arc, token);
        if (got == AddonService.DownloadOutcome.Manual)
        {
            LastManual.Add(new ManualItem
            {
                ArchiveName = a2.LocalFileName, Size = a2.Size, ModName = Loc.F("manual.tr", ModName(m, f.ModFolder)), GameDomain = f.Nexus2!.Game,
                ModId = f.Nexus2.ModId, FileId = f.Nexus2.FileId, Optional = true,
            });
            Skip(f, "the translator's archive goes to the manual download window");
            return null;
        }
        if (got != AddonService.DownloadOutcome.Ok) { Skip(f, "the translator's file was not downloaded"); return null; }
        if (!File.Exists(arc) || !string.Equals(Sha(arc), a2.Sha256, StringComparison.OrdinalIgnoreCase)) { Skip(f, "the translator's archive is another version"); return null; }
        return arc;
    }

    /// <summary>The mod's name as the manual window shows its own file (without the Nexus tail).</summary>
    private static string ModName(Modlist m, string folder) =>
        Addons.All(m.Id).SelectMany(a => a.Mods).FirstOrDefault(x => x.ModFolder.Equals(folder, StringComparison.OrdinalIgnoreCase)) is { } x
            ? ModChoices.CleanName(x.DisplayName.ToString(), x.Nexus.ModId) is { Length: > 0 } n ? n : folder : folder;

    /// <summary>Tests replace the download (no network).</summary>
    internal static Func<AddonMod, string, CancellationToken, Task<AddonService.DownloadOutcome>> DownloadTranslator =
        (x, arc, token) => AddonService.DownloadAsync(x, arc, null, token);

    private static string Sha(string file)
    {
        using var fs = File.OpenRead(file);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs)).ToLowerInvariant();
    }

    /// <summary>"strings/x_ru.dlstrings" -> "strings/x_en.dlstrings"; null for anything but a Russian strings file.</summary>
    internal static string? EnglishName(string plugin)
    {
        var n = plugin.Replace('\\', '/');
        if (!n.StartsWith("strings/", StringComparison.OrdinalIgnoreCase)) return null;
        var i = n.LastIndexOf("_ru.", StringComparison.OrdinalIgnoreCase);
        var ext = i < 0 ? "" : n[(i + 4)..].ToLowerInvariant();
        return ext is "strings" or "dlstrings" or "ilstrings" ? n[..i] + "_en." + n[(i + 4)..] : null;
    }

    /// <summary>A file of the mod as the game sees it: loose in its folder, else inside one of its .ba2.</summary>
    internal static byte[]? FromMod(string modDir, string rel)
    {
        var loose = Path.Combine(modDir, rel.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(loose)) return File.ReadAllBytes(loose);
        foreach (var ba2 in Directory.EnumerateFiles(modDir, "*.ba2"))
            try { if (NifFixer.ReadFromBa2(ba2, rel) is { } b) return b; } catch (Exception ex) when (ex is IOException or InvalidDataException or EndOfStreamException) { }
        return null;
    }

    private static void Skip(TranslationDelta f, string why)
    {
        LastSkipped++;
        AppLog.Write($"translation delta {f.ModFolder}/{f.Plugin}: stays English ({why})");
    }

    /// <summary>
    /// where the delta files come from.
    /// "store" in the list: an https address of one zip (a file of a release in a repository of its own, no login; taken once per
    /// install), an https folder, or a folder or zip on this PC (tests). Our own tests without a published store:
    /// FUNKYLAUNCHER_RU_DELTAS=&lt;folder or zip&gt;, works only together with FUNKYLAUNCHER_ADDONS_LOCAL. Null (and one line in the
    /// journal) = no store: the install goes on, the mods stay in English.
    /// </summary>
    internal static async Task<Func<string, Task<byte[]?>>?> OpenStoreAsync(HttpClient http, string modlistId, string store, CancellationToken token)
    {
        if (DevLocal.Root != null && Environment.GetEnvironmentVariable("FUNKYLAUNCHER_RU_DELTAS") is { Length: > 0 } own) store = own;
        string why;
        try
        {
            if (store.Length == 0) why = "no address in the data";
            else if (store.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (store.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return Zip(await http.GetByteArrayAsync(store, token));
                return async name =>
                {
                    try { return await http.GetByteArrayAsync(store.TrimEnd('/') + "/" + Uri.EscapeDataString(name), token); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; } // a timeout
                    catch (HttpRequestException) { return null; }
                };
            }
            else if (File.Exists(store)) return Zip(await File.ReadAllBytesAsync(store, token));
            else if (Directory.Exists(store))
                return async name => File.Exists(Path.Combine(store, name)) ? await File.ReadAllBytesAsync(Path.Combine(store, name), token) : null;
            else why = "not found";
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { why = "no answer in time"; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException) { why = ex.Message; }
        AppLog.Write($"translation delta {modlistId}: the store of our translations is not available ({why}), those mods stay in English");
        return null;
    }

    private static Func<string, Task<byte[]?>> Zip(byte[] bytes)
    {
        var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes), System.IO.Compression.ZipArchiveMode.Read); // a broken one: InvalidDataException
        return async name =>
        {
            if (zip.GetEntry(name) is not { } e) return null;
            using var o = new MemoryStream();
            using (var i = e.Open()) await i.CopyToAsync(o);
            return o.ToArray();
        };
    }

    private static string Sha(byte[] b) => RecordDelta.Sha256(b);
}
