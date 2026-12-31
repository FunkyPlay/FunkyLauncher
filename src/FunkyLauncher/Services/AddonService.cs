// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

public sealed record AddonModState(AddonMod Mod, bool Installed, bool Enabled);

public sealed record AddonResult(int Installed, List<ManualItem> NeedManual, List<string> Errors);

/// <summary>
/// Installs an add-on into an installed modlist: downloads each Nexus file with the official wabbajack-cli
/// ("download-url", the player's own Nexus login — Premium downloads by itself), checks SHA-256, unpacks it with
/// wabbajack-cli into mods\&lt;folder&gt; and switches the mod on in MO2's modlist.txt. Files Wabbajack can't fetch
/// (free account, or adult content turned off on Nexus) are returned for the manual download window.
/// Nothing outside the modlist folder and its downloads folder is touched.
/// </summary>
public static class AddonService
{
    public static string ModsDir(Settings s, Modlist m) => Path.Combine(s.InstallDir(m), "mods");
    public static string ModlistTxt(Settings s, Modlist m) => Path.Combine(s.InstallDir(m), "profiles", m.Mo2Profile, "modlist.txt");

    public static AddonPrefs Prefs(Settings s, AddonFile a) =>
        s.Addons.TryGetValue(a.AddonId, out var p) ? p : s.Addons[a.AddonId] = new AddonPrefs
        {
            // an optional pack marked "default" starts ticked (one-click install); 18+ and language never do
            On = a.AddonId.EndsWith("-heavy", StringComparison.OrdinalIgnoreCase)
                // 0.1.19: the heavy mods are on unless the player picked the light version — an install made before the
                // pack existed (its mods came with the base) must not lose them by itself
                ? a.Default != false
                : a.Default == true && Addons.ExtraKinds.Any(k => a.AddonId.EndsWith("-" + k, StringComparison.OrdinalIgnoreCase)),
        };

    /// <summary>Mods of the levels the player chose.</summary>
    public static List<AddonMod> Wanted(AddonFile a, bool level2) => a.Mods.Where(x => x.Level == 1 || (level2 && x.Level == 2)).ToList();

    /// <summary>and only the mods the player has on.</summary>
    public static List<AddonMod> Wanted(Settings s, Modlist m, AddonFile a, bool level2)
    {
        var want = ModChoices.Filter(s, m);
        return Wanted(a, level2).Where(want).ToList();
    }

    /// <summary>the modlist's Russian voice-over pack, or null (none, or the Nexus edition).</summary>
    public static AddonFile? VoicePack(Modlist m) => Addons.Extras(m.Id).Where(e => e.Kind == "voice").Select(e => e.Pack).FirstOrDefault();

    public static bool IsVoice(Modlist m, AddonFile a) => VoicePack(m)?.AddonId == a.AddonId;

    /// <summary>Every wanted mod of the pack is unpacked in the mods folder (a voice-over of three RAR parts: all three were there).</summary>
    public static bool OnDisk(Settings s, Modlist m, AddonFile a) => Wanted(s, m, a, true).All(x => IsCurrent(ModsDir(s, m), x));

    /// <summary>the voice-over is on for the Russian version but not downloaded yet. The modlist counts as installed and
    /// plays in English voices; the setup screen offers to download it later.</summary>
    public static bool VoicePending(Settings s, Modlist m) =>
        VoicePack(m) is { } v && Prefs(s, v).On && s.LangOf(m.Id) == "ru" && !OnDisk(s, m, v);

    /// <summary>writes the pack's mods into modlist.txt again by the player's choices (Wabbajack modlists).</summary>
    public static void Reapply(Settings s, Modlist m, AddonFile a) => SetEnabled(s, m, a, level2: true, on: Prefs(s, a).On);

    public static List<AddonModState> State(Settings s, Modlist m, AddonFile a)
    {
        var lines = File.Exists(ModlistTxt(s, m)) ? File.ReadAllLines(ModlistTxt(s, m)) : Array.Empty<string>();
        return a.Mods.Select(x => new AddonModState(x,
            Directory.Exists(Path.Combine(ModsDir(s, m), x.ModFolder)),
            lines.Contains("+" + x.ModFolder))).ToList();
    }

    /// <summary>The add-on is on, but some of its mods are gone or switched off (e.g. after the modlist was updated).</summary>
    public static bool NeedsReapply(Settings s, Modlist m, AddonFile a)
    {
        var p = Prefs(s, a);
        if (!p.On || !s.IsInstalled(m)) return false;
        var wanted = Wanted(s, m, a, p.Level2).Select(x => x.Id).ToHashSet();
        return State(s, m, a).Any(x => wanted.Contains(x.Mod.Id) && !(x.Installed && x.Enabled));
    }

    /// <summary>MO2 rewrites modlist.txt when it closes, so it must not be running while we change it.</summary>
    public static bool Mo2Running() => Process.GetProcessesByName("ModOrganizer").Length > 0;

    /// <summary>The MO2 of this modlist is open (another game's MO2 does not matter). Unknown path → counted as open.</summary>
    public static bool Mo2Running(Settings s, Modlist m)
    {
        var dir = Path.GetFullPath(s.InstallDir(m)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var p in Process.GetProcessesByName("ModOrganizer"))
        {
            try { if (p.MainModule?.FileName is { } f && !f.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) continue; }
            catch { }
            return true;
        }
        return false;
    }

    /// <summary>The Nexus file id written into an installed mod's meta.ini (0 = unknown).</summary>
    internal static long InstalledFileId(string modDir)
    {
        try
        {
            var meta = Path.Combine(modDir, "meta.ini");
            if (!File.Exists(meta)) return 0;
            foreach (var l in File.ReadLines(meta))
                if (l.StartsWith("1\\fileid=") && long.TryParse(l[9..], out var id)) return id;
        }
        catch { }
        return 0;
    }

    /// <summary>
    /// 0.1.24: the next INSTALL unpacks this mod again (a damaged file was found in it): its layout mark in meta.ini no
    /// longer matches, so <see cref="IsCurrent"/> says no. Nothing is removed here; INSTALL sets the old folder aside.
    /// </summary>
    public static void MarkForReinstall(string modDir)
    {
        try
        {
            var meta = Path.Combine(modDir, "meta.ini");
            var lines = File.Exists(meta) ? File.ReadAllLines(meta).ToList() : new List<string> { "[General]" };
            var i = lines.FindIndex(l => l.StartsWith("funkyLayout="));
            if (i >= 0) lines[i] = "funkyLayout=damaged";
            else
            {
                var g = lines.FindIndex(l => l.Trim().Equals("[General]", StringComparison.OrdinalIgnoreCase));
                if (g < 0) { lines.Insert(0, "[General]"); g = 0; }
                lines.Insert(g + 1, "funkyLayout=damaged");
            }
            SafeFile.WriteAllLines(meta, lines);
        }
        catch (Exception ex) { AppLog.Write($"mark for reinstall {modDir}: {ex.Message}"); }
    }

    /// <summary>Installed and of the same Nexus file (a new modlist version may switch a mod to a newer file).</summary>
    internal static bool IsCurrent(string mods, AddonMod x) => IsCurrentAt(Path.Combine(mods, x.ModFolder), x);

    /// <summary>the same check for the mod in a given folder (the other build may name it differently).</summary>
    internal static bool IsCurrentAt(string dir, AddonMod x)
    {
        if (!Directory.Exists(dir)) return false;
        var id = InstalledFileId(dir);
        if (id != 0 && x.KeepInstalled.Contains(id)) return true; // installed by an older list from other archives, same files
        if (!(id == 0 || x.Nexus.FileId == 0 || id == x.Nexus.FileId)) return false;
        // same file, but the list now lays it out differently (a file added or taken out): install it again
        var meta = Path.Combine(dir, "meta.ini");
        try
        {
            var line = File.Exists(meta) ? File.ReadLines(meta).FirstOrDefault(l => l.StartsWith("funkyLayout=")) : null;
            return line == null || line[12..] == LayoutHash(x);
        }
        catch { return true; }
    }

    /// <summary>Short hash of how the mod is laid out (type, folder, map) — written into meta.ini.</summary>
    private static string LayoutHash(AddonMod x) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("2|" + System.Text.Json.JsonSerializer.Serialize(x.Install)
            + (x.Install.Map.Any(p => p.Count > 2) ? "|names:" + (RussianNames ? "ru" : "latin") : ""))))[..16].ToLowerInvariant();

    /// <summary>a map entry [archive path, Latin name, Russian name] takes the Russian name only
    /// in the Russian version on a Windows whose ANSI code page is 1251 (LooksMenu reads the names in that code page); else
    /// the Latin one. Set at each install; a change of language lays such a mod again (its layout hash changes).</summary>
    internal static bool RussianNames { get; set; }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetACP();
    internal static bool Cyrillic1251() { try { return GetACP() == 1251; } catch { return false; } }

    /// <summary>the modlist's language was switched: the files with two names (the nine female presets) take the
    /// name of the new language; nothing is downloaded or unpacked again.</summary>
    internal static void RenameForLanguage(Settings s, Modlist m)
    {
        RussianNames = s.LangOf(m.Id) == "ru" && Cyrillic1251();
        RenameTwoNamed(ModsDir(s, m), Addons.All(m.Id).SelectMany(a => a.Mods));
    }

    internal static void RenameTwoNamed(string mods, IEnumerable<AddonMod> list)
    {
        foreach (var x in list.Where(x => x.ModFolder.Length > 0 && x.Install.Map.Any(p => p.Count > 2 && p[2].Length > 0)))
        {
            var dir = Path.Combine(mods, x.ModFolder);
            if (!Directory.Exists(dir) || IsCurrentAt(dir, x)) continue;
            RussianNames = !RussianNames;
            bool other;
            try { other = IsCurrentAt(dir, x); } finally { RussianNames = !RussianNames; }
            if (!other) continue; // another version of the mod: the next install lays it out anew
            try
            {
                foreach (var p in x.Install.Map.Where(p => p.Count > 2 && p[2].Length > 0))
                {
                    var to = Path.Combine(dir, MapTarget(p).Replace('/', '\\'));
                    var from = Path.Combine(dir, (RussianNames ? p[1] : p[2]).Replace('/', '\\'));
                    if (File.Exists(from) && !File.Exists(to)) SafeFile.Move(from, to);
                }
                var meta = Path.Combine(dir, "meta.ini");
                SafeFile.WriteAllLines(meta, File.ReadAllLines(meta).Select(l => l.StartsWith("funkyLayout=") ? "funkyLayout=" + LayoutHash(x) : l).ToList());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write($"rename for the language {x.ModFolder}: {ex.Message}"); }
        }
    }

    internal static string MapTarget(IReadOnlyList<string> pair) => pair.Count > 2 && RussianNames && pair[2].Length > 0 ? pair[2] : pair[1];

    /// <param name="counter">Optional: (mods done, mods wanted) for a progress bar.</param>
    public static async Task<AddonResult> InstallAsync(Settings s, Modlist m, AddonFile a, bool level2, IProgress<string> progress, CancellationToken token,
        Action<int, int>? counter = null)
    {
        if (Mo2Running(s, m)) throw new PlayerError(Loc.T("addon.err.mo2"));
        RussianNames = s.LangOf(m.Id) == "ru" && Cyrillic1251();
        var mods = ModsDir(s, m);
        var wanted = Wanted(s, m, a, level2);
        // everything is already unpacked (e.g. switching Russian back on): only switch the mods on — seconds, not minutes
        if (wanted.All(x => IsCurrent(mods, x)))
        {
            progress.Report(Loc.T("addon.enabling"));
            await Task.Run(() => SetEnabled(s, m, a, level2, on: true), token);
            await AfterRussianAsync(s, m, a, progress, token);
            return new AddonResult(wanted.Count, new List<ManualItem>(), new List<string>());
        }
        var downloads = s.DownloadsDir(m);
        SafeFile.CreateDir(downloads);
        var manual = new List<ManualItem>();
        var errors = new List<string>();
        var done = 0;

        for (var i = 0; i < wanted.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            counter?.Invoke(i, wanted.Count);
            var x = wanted[i];
            var name = ModChoices.CleanName(x.DisplayName.ToString(), x.Nexus.ModId); // shown in progress and errors: without the Nexus tail
            var target = Path.Combine(mods, x.ModFolder);
            if (x.Install.Type == "bundled")
            {
                // nothing to download: the folder is laid down with the modlist's own files; the profile switches it on.
                // 0.1.22: a Wabbajack modlist never got it from the modlist itself — take it from the launcher's own files
                if (Addons.Order(m.Id) is { } ord)
                    NexusInstallService.ExtractOwnFolder(s.InstallDir(m), ord, x.ModFolder, errors);
                done++;
                if (Directory.Exists(target)) Mo2Profile.RememberOurs(s, m, x.ModFolder);
                continue;
            }
            if (!string.IsNullOrEmpty(x.Build)) { done++; continue; } // made after all mods are in (NexusInstallService.BuildOwnMods)
            if (IsCurrent(mods, x)) { done++; Mo2Profile.RememberOurs(s, m, x.ModFolder); continue; }
            var oldDir = target + ".old-version";

            // a mod made of several files (a multi-part RAR plus a DLC archive, from its author's site)
            if (x.Archives.Count > 0)
            {
                var parts = x.Archives;
                var names = parts.Select((p, k) => string.IsNullOrEmpty(p.LocalFileName) ? NameMap.Get(downloads, x.ModFolder, k) : p.LocalFileName).ToList();
                var absent = Enumerable.Range(0, parts.Count).Where(k => names[k] == null || !ManualQueue.IsPresent(downloads, names[k]!, parts[k].Size)).ToList();
                // parts that are Nexus files of their own (Neon Nights: one mod folder made from two Nexus files): try them
                // through the player's login first, like single-archive mods
                if (absent.Count > 0 && string.IsNullOrEmpty(x.Url))
                {
                    progress.Report(Loc.F("addon.downloading", i + 1, wanted.Count, name));
                    foreach (var k in absent.ToList())
                    {
                        var part = parts[k];
                        if (names[k] == null || part.Nexus is not { ModId: > 0, FileId: > 0 } pn) continue;
                        var one = new AddonMod
                        {
                            Nexus = new AddonNexus { Game = x.Nexus.Game, ModId = pn.ModId, FileId = pn.FileId },
                            Archive = new AddonArchive { LocalFileName = names[k]!, Size = part.Size },
                        };
                        if (await DownloadAsync(one, Path.Combine(downloads, names[k]!), token)) absent.Remove(k);
                    }
                }
                if (absent.Count > 0)
                {
                    foreach (var k in absent)
                        manual.Add(new ManualItem
                        {
                            ArchiveName = names[k] ?? "", Size = parts[k].Size, Url = x.Url, Key = NameMap.Key(x.ModFolder, k),
                            PageRow = parts[k].PageRow, SkipFile = x.SkipFile, PageMark = x.PageMark,
                            ModName = $"{name} ({k + 1}/{parts.Count})",
                            GameDomain = x.Nexus.Game,
                            ModId = parts[k].Nexus?.ModId > 0 ? parts[k].Nexus!.ModId : x.Nexus.ModId,
                            FileId = parts[k].Nexus?.FileId > 0 ? parts[k].Nexus!.FileId : x.Nexus.FileId,
                        });
                    continue;
                }
                progress.Report(Loc.F("addon.checking", i + 1, wanted.Count, name));
                var bad = false;
                for (var k = 0; k < parts.Count; k++)
                {
                    var file = Path.Combine(downloads, names[k]!);
                    if (string.IsNullOrEmpty(parts[k].Sha256))
                    {
                        if (RecordFile != null) Record(a, x, file, await Sha256Async(file, token));
                        continue; // a site file whose hash nobody could know yet: the layout check below still has to pass
                    }
                    if (!string.Equals(await Sha256Async(file, token), parts[k].Sha256, StringComparison.OrdinalIgnoreCase)) bad = true;
                }
                if (bad) { errors.Add(Loc.F("addon.err.hash", name)); continue; }
                progress.Report(Loc.F("addon.unpacking", i + 1, wanted.Count, name));
                // RAR volumes: only the first part is opened, it reads the rest itself
                var firsts = names.Select(n => Path.Combine(downloads, n!))
                    .Where(f => !System.Text.RegularExpressions.Regex.IsMatch(f, @"\.part(0*[2-9]|0*\d{2,})\.rar$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
                var hadMulti = Directory.Exists(target);
                if (hadMulti)
                {
                    if (Directory.Exists(oldDir)) SafeFile.DeleteDir(oldDir, true);
                    SafeFile.MoveDir(target, oldDir);
                }
                try
                {
                    await UnpackAsync(x, firsts, target, token);
                    done++;
                    Mo2Profile.RememberOurs(s, m, x.ModFolder);
                    // 0.1.19: during a modlist update the old folder is kept for "back to the previous version"
                    if (hadMulti) ModlistRollback.KeepMod(mods, x.ModFolder, oldDir); else ModlistRollback.AddedMod(mods, x.ModFolder);
                }
                catch (OperationCanceledException) { RestoreOld(target, oldDir); throw; }
                catch (Exception ex) { RestoreOld(target, oldDir); errors.Add(PlayerError.Mod(name, ex)); }
                continue;
            }

            var archive = Path.Combine(downloads, x.Archive.LocalFileName);
            // our own patch inside the launcher: no download, just written out from the exe
            if (!string.IsNullOrEmpty(x.Embedded) && !ManualQueue.IsPresent(downloads, x.Archive.LocalFileName, x.Archive.Size))
            {
                var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/" + x.Embedded.Replace('\\', '/')));
                if (res == null) { errors.Add(PlayerError.Mod(name, new FileNotFoundException("embedded file missing: " + x.Embedded))); continue; }
                using (var src = res.Stream)
                using (var dst = SafeFile.Create(archive)) await src.CopyToAsync(dst, token);
            }
            if (!ManualQueue.IsPresent(downloads, x.Archive.LocalFileName, x.Archive.Size))
            {
                progress.Report(Loc.F("addon.downloading", i + 1, wanted.Count, name));
                // a file outside Nexus (e.g. a Russian voice-over on its author's site): the player presses the site's own
                // download button in the launcher's browser — the launcher catches the file and installs it
                var got = string.IsNullOrEmpty(x.Url) ? await DownloadAsync(x, archive, progress, token) : DownloadOutcome.Manual;
                if (got == DownloadOutcome.NoNetwork)
                {
                    // no connection to Nexus' file server — not a manual download (that is the same server)
                    errors.Add(Loc.F("addon.err.net", name));
                    continue;
                }
                // stage 1: each with its own line, none of them is a manual download
                if (got is DownloadOutcome.Gone or DownloadOutcome.LoginExpired or DownloadOutcome.RateLimited)
                {
                    errors.Add(Loc.F(got switch
                    {
                        DownloadOutcome.Gone => "addon.err.gone",
                        DownloadOutcome.LoginExpired => "addon.err.expired",
                        _ => "addon.err.limit",
                    }, name));
                    continue;
                }
                if (got != DownloadOutcome.Ok)
                {
                    manual.Add(new ManualItem
                    {
                        ArchiveName = x.Archive.LocalFileName, Size = x.Archive.Size, ModName = name,
                        GameDomain = x.Nexus.Game, ModId = x.Nexus.ModId, FileId = x.Nexus.FileId, Url = x.Url,
                    });
                    continue;
                }
            }

            progress.Report(Loc.F("addon.checking", i + 1, wanted.Count, name));
            var hash = await Sha256Async(archive, token);
            if (string.IsNullOrEmpty(x.Archive.Sha256) && RecordFile != null)
                Record(a, x, archive, hash); // developer run that fills in the hashes of a new list
            else if (!string.Equals(hash, x.Archive.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(Loc.F("addon.err.hash", name));
                continue;
            }

            progress.Report(Loc.F("addon.unpacking", i + 1, wanted.Count, name));
            // an older file of this mod (modlist update): set it aside, it is removed once the new one is in place
            var had = Directory.Exists(target);
            if (had)
            {
                if (Directory.Exists(oldDir)) SafeFile.DeleteDir(oldDir, true);
                SafeFile.MoveDir(target, oldDir);
            }
            try
            {
                try { await UnpackAsync(x, archive, target, token); }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    // a rare one-off unpack failure (seen with two installs at once): one more try before giving up
                    if (Directory.Exists(target + ".addon-new")) SafeFile.DeleteDir(target + ".addon-new", true);
                    await UnpackAsync(x, archive, target, token);
                }
                done++;
                Mo2Profile.RememberOurs(s, m, x.ModFolder);
                if (had && !string.IsNullOrEmpty(x.Embedded)) KeepIniValues(oldDir, target); // before the old folder goes away
                if (had) ModlistRollback.KeepMod(mods, x.ModFolder, oldDir); else ModlistRollback.AddedMod(mods, x.ModFolder);
            }
            catch (OperationCanceledException) { RestoreOld(target, oldDir); throw; }
            catch (Exception ex) { RestoreOld(target, oldDir); errors.Add(PlayerError.Mod(name, ex)); }
        }
        counter?.Invoke(wanted.Count, wanted.Count);

        progress.Report(Loc.T("addon.enabling"));
        SetEnabled(s, m, a, level2, on: true);
        await AfterRussianAsync(s, m, a, progress, token);
        return new AddonResult(done, manual, errors);
    }

    /// <summary>The Russian pack is on: the Russian names of items from the mods are built on this PC (a failure only leaves them in English).</summary>
    private static async Task AfterRussianAsync(Settings s, Modlist m, AddonFile a, IProgress<string> progress, CancellationToken token)
    {
        if (Addons.Russian(m.Id) is not { } ru || ru.AddonId != a.AddonId) return;
        await OurTranslationsAsync(s, m, progress, token);
        if (TranslationService.Spec(m) != null) await TranslationService.BuildAsync(s, m, progress, token);
    }

    /// <summary>most of our translations need files of the Russian pack, and the install puts them in before that
    /// pack is there: a new folder got 47 of 204. A switch from English to Russian got none. So once more, when the pack is on disk,
    /// and before the names are built. What is made already stays as it is. The list is the catalog's version: an older installed
    /// version that has our folder keeps it untouched. A failure leaves English, the names are still built.</summary>
    private static async Task OurTranslationsAsync(Settings s, Modlist m, IProgress<string> progress, CancellationToken token)
    {
        if (!Mo2Profile.IsNexusList(m) || s.LangOf(m.Id) != "ru" || Addons.RuDeltas(m.Id) is not { } td || Addons.Order(m.Id) is not { } order) return;
        var dir = s.InstallDir(m);
        if (s.InstalledVersion(m) is { Length: > 0 } v && v != m.Version && Directory.Exists(Path.Combine(dir, "mods", td.Folder)))
        {
            AppLog.Write($"translation delta {m.Id}: version {v} is installed, the list is for {m.Version}: our folder stays as it is");
            return;
        }
        try
        {
            progress.Report(Loc.T("inst.tr.deltas"));
            await Task.Run(async () =>
            {
                await TranslationDeltaService.ApplyAsync(s, m, dir, true, token);
                Mo2Profile.Write(s, m, order, changed: new[] { td.Folder }, rebuilt: td.Folder);
            }, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { AppLog.Write($"translation delta {m.Id}: after the Russian pack: {ex.Message}"); }
    }

    /// <summary>Switches the add-on's mods off in modlist.txt. The files stay in the mods folder.</summary>
    public static void Disable(Settings s, Modlist m, AddonFile a)
    {
        if (Mo2Running(s, m)) throw new PlayerError(Loc.T("addon.err.mo2"));
        SetEnabled(s, m, a, level2: false, on: false);
    }

    /// <summary>
    /// Writes modlist.txt (a backup is kept next to it). Wanted mods that are on disk get "+name" right above their
    /// anchor (top of the file = highest priority); every other add-on mod becomes "-name".
    /// </summary>
    private static void SetEnabled(Settings s, Modlist m, AddonFile a, bool level2, bool on)
    {
        // Nexus-list modlists (Starfield): the whole profile, plugins included, is written from the order file
        if (Mo2Profile.IsNexusList(m) && Addons.Order(m.Id) is { } order)
        {
            var pr = Prefs(s, a);
            pr.On = on;
            pr.Level2 = on && level2;
            s.Save();
            // the pack's own mods, what they replace and what goes only with / without this pack
            var kind = a.AddonId.StartsWith(m.Id + "-", StringComparison.OrdinalIgnoreCase) ? a.AddonId[(m.Id.Length + 1)..] : "";
            bool Tied(string? k) => !string.IsNullOrEmpty(k) && k.Equals(kind, StringComparison.OrdinalIgnoreCase);
            Mo2Profile.Write(s, m, order, changed: a.Mods.Select(x => x.ModFolder).Concat(a.Mods.SelectMany(x => x.Replaces))
                .Concat(Addons.All(m.Id).SelectMany(p => p.Mods).Where(x => Tied(x.OnlyWith) || Tied(x.OnlyWithout)).Select(x => x.ModFolder)));
            return;
        }
        var path = ModlistTxt(s, m);
        if (!File.Exists(path)) throw new PlayerError(Loc.F("addon.err.nomodlist", path));
        var original = File.ReadAllLines(path).ToList();
        var lines = new List<string>(original);
        var wanted = on ? Wanted(s, m, a, level2).Select(x => x.Id).ToHashSet() : new HashSet<string>();

        foreach (var x in a.Mods) lines.RemoveAll(l => l.Length > 1 && (l[0] == '+' || l[0] == '-') && l[1..] == x.ModFolder);
        foreach (var x in a.Mods)
        {
            var onDisk = Directory.Exists(Path.Combine(ModsDir(s, m), x.ModFolder));
            if (!onDisk) continue;
            var line = (wanted.Contains(x.Id) ? "+" : "-") + x.ModFolder;
            var above = Find(lines, x.Modlist.InsertAbove);
            if (above >= 0) { lines.Insert(above, line); continue; }
            var below = Find(lines, x.Modlist.FallbackInsertBelow);
            if (below >= 0) { lines.Insert(below + 1, line); continue; }
            lines.Insert(FirstModLine(lines), line);
        }

        if (!lines.SequenceEqual(original))
        {
            SafeFile.Copy(path, path + ".before-addon");
            SafeFile.WriteAllLines(path, lines, new UTF8Encoding(false));
        }

        var p = Prefs(s, a);
        p.On = on;
        p.Level2 = on && level2;
        s.Save();
    }

    private static int Find(List<string> lines, string? name) =>
        string.IsNullOrEmpty(name) ? -1 : lines.FindIndex(l => l.Length > 1 && "+-*".Contains(l[0]) && l[1..] == name);

    /// <summary>After MO2's leading "# This file was automatically generated…" comment lines.</summary>
    private static int FirstModLine(List<string> lines)
    {
        var i = 0;
        while (i < lines.Count && lines[i].StartsWith('#')) i++;
        return i;
    }

    // (#336): with a free Nexus account every "download-url" fails after a few seconds; trying all ~200 files first
    // kept the manual window away for half an hour. After 3 failures in a row the rest goes straight to the manual window.
    // the count was kept for the whole launcher run and only a success reset it,
    // so after 3 failures (or one "Premium is required") nothing was tried by itself again until a restart, even after the
    // player logged in to Nexus with Premium. Now every install starts a new count (NewRun), and so does a Nexus login.
    private static int _cliFailsInARow;
    private const int CliGiveUp = 3;

    /// <summary>why files of this run went to the manual window; the window says the real reason (not "free account"
    /// when it was not the account). The strongest reason wins: Premium, then failed tries, then another file, then the game.</summary>
    public enum ManualWhy { None, UnknownGame, WrongFile, Failed, Premium }
    public static ManualWhy ManualReason { get; private set; }
    private static void Because(ManualWhy why) { if (why > ManualReason) ManualReason = why; }

    /// <summary>Nexus' file server gave no answer to one file even after the long pauses: the rest of this run tries
    /// each file once (the connection may be back) and does not wait again; such files are errors, not manual downloads.</summary>
    public static bool NetworkDown { get; private set; }
    private static int _netDownFiles;
    /// <summary>Files of this run that did not come because there is no connection to Nexus' file server.</summary>
    public static int NetworkDownFiles => _netDownFiles;

    /// <summary>A new install (or a new Nexus login): every file is tried by itself again, the reasons start from nothing.</summary>
    public static void NewRun(string why)
    {
        if (_cliFailsInARow > 0 || PremiumRefused || NetworkDown) AppLog.Write($"download-url: new count ({why})");
        _cliFailsInARow = 0;
        PremiumRefused = false;
        ManualReason = ManualWhy.None;
        NetworkDown = false;
        _netDownFiles = 0;
        LoginExpired = RateLimited = false;
        _goneFiles = _expiredFiles = _limitFiles = 0;
    }

    // Stage 1 of the stable launcher plan: a file removed or hidden by its author (404), an
    // outdated Wabbajack login (401) and the Nexus limit (429) are their own reasons. They are not a broken connection
    // (no long pauses), not counted towards "free account" and never send the files to the manual window: the window
    // does not help with any of them (a removed file is gone there too; an outdated login and the limit need waiting or
    // a new login, not clicking "Slow download").
    /// <summary>Wabbajack's Nexus login answered 401 in this run: the rest of the run makes no more tries.</summary>
    public static bool LoginExpired { get; private set; }
    /// <summary>Nexus answered 429 (the hourly or daily limit) in this run: the rest of the run makes no more tries.</summary>
    public static bool RateLimited { get; private set; }
    private static int _goneFiles, _expiredFiles, _limitFiles;
    /// <summary>Files of this run that Nexus no longer has (removed or hidden by the author).</summary>
    public static int GoneFiles => _goneFiles;
    /// <summary>Files of this run left because the Nexus login is outdated.</summary>
    public static int LoginExpiredFiles => _expiredFiles;
    /// <summary>Files of this run left because of the Nexus limit.</summary>
    public static int RateLimitedFiles => _limitFiles;

    internal enum DownloadOutcome { Ok, Manual, NoNetwork, Gone, LoginExpired, RateLimited }

    /// <summary>The old shape for callers that only know "downloaded or not" (GTA V: Wabbajack does not know the game anyway).</summary>
    internal static async Task<bool> DownloadAsync(AddonMod x, string archive, CancellationToken token) =>
        await DownloadAsync(x, archive, null, token) == DownloadOutcome.Ok;

    /// <summary>
    /// wabbajack-cli download-url: the Nexus file through the player's Wabbajack login (works for Premium).
    /// 0.1.28: Wabbajack's own answer decides what a failure is.
    /// "Premium is required" — a free account: the manual window takes this file and the rest at once (no more wasted tries).
    /// a network failure (connection reset, timeout, a cut file) never sends a file to the manual window any more —
    /// the manual window downloads from the same Nexus file server, so it did not help and told a Premium player to click
    /// "Slow download". The file is tried again after 10 s and 30 s, then after long pauses (1, 2, 5 minutes) with the reason
    /// and a countdown on the install page; if it still does not come, the file is an error ("no connection") and the
    /// next "Install" continues from there.
    /// </summary>
    internal static async Task<DownloadOutcome> DownloadAsync(AddonMod x, string archive, IProgress<string>? progress, CancellationToken token)
    {
        if (LoginExpired) { _expiredFiles++; return DownloadOutcome.LoginExpired; } // no tries until a new login
        if (RateLimited) { _limitFiles++; return DownloadOutcome.RateLimited; }   // no tries until the limit is over
        if (_cliFailsInARow >= CliGiveUp) return DownloadOutcome.Manual; // free account: the manual window takes it
        if (NexusPremiumCheck.Current == NexusPremium.No)
        {
            // (variant "в"): this login was already found without Premium (the check or an earlier run): no tries
            PremiumRefused = true;
            Because(ManualWhy.Premium);
            return DownloadOutcome.Manual;
        }
        bool unknown; lock (UnknownGames) unknown = UnknownGames.Contains(x.Nexus.Game);
        if (unknown)
        {
            AppLog.Write($"download-url skipped: Wabbajack does not know the game \"{x.Nexus.Game}\", {Path.GetFileName(archive)} goes to the manual window");
            Because(ManualWhy.UnknownGame);
            return DownloadOutcome.Manual;
        }
        if (ForceManual) { AppLog.Write($"download-url skipped (FUNKYLAUNCHER_FORCE_MANUAL test): {Path.GetFileName(archive)}"); Because(ManualWhy.Failed); return DownloadOutcome.Manual; }
        var name = $"{x.Nexus.ModId}/{x.Nexus.FileId} {Path.GetFileName(archive)}";
        // after the connection was found down in this run: one try per file, no pauses (it may be back)
        var pauses = NetworkDown && !WaitForever ? Array.Empty<TimeSpan>() : NetRetryPauses.Concat(NetWaitPauses).ToArray();
        for (var attempt = 1; ; attempt++)
        {
            var (kind, why) = await DownloadOnceAsync(x, archive, token);
            if (kind == CliResult.Ok)
            {
                NexusPremiumCheck.Remember(NexusPremium.Yes); // a file came by itself, so this login downloads
                _cliFailsInARow = 0;
                if (NetworkDown) AppLog.Write("download-url: the connection to Nexus is back");
                NetworkDown = false;
                if (attempt > 1) AppLog.Write($"download-url {name}: done on try {attempt}");
                return DownloadOutcome.Ok;
            }
            AppLog.Write($"download-url {name}: {kind}, try {attempt}: {why}");
            if (kind == CliResult.UnknownGame)
            {
                // not the player's account and not the network: no tries, no counting; only this game goes to the manual window
                lock (UnknownGames) UnknownGames.Add(x.Nexus.Game);
                AppLog.Write($"download-url: Wabbajack does not know the game \"{x.Nexus.Game}\": its files go to the manual download window");
                Because(ManualWhy.UnknownGame);
                return DownloadOutcome.Manual;
            }
            if (kind == CliResult.NeedsPremium)
            {
                _cliFailsInARow = CliGiveUp;
                PremiumRefused = true;
                NexusPremiumCheck.Remember(NexusPremium.No); // remembered for this login, until a new one
                Because(ManualWhy.Premium);
                AppLog.Write("download-url: Nexus Premium is required — this file and the rest go to the manual download window");
                return DownloadOutcome.Manual;
            }
            if (kind == CliResult.FileGone)
            {
                AppLog.Write($"download-url {name}: Nexus no longer has this file (removed or hidden by the author): not counted, not the manual window");
                _goneFiles++;
                return DownloadOutcome.Gone;
            }
            if (kind == CliResult.LoginExpired)
            {
                AppLog.Write("download-url: the Nexus login of Wabbajack is outdated (401): no more tries in this run, a new login is needed");
                LoginExpired = true;
                _expiredFiles++;
                return DownloadOutcome.LoginExpired;
            }
            if (kind == CliResult.RateLimited)
            {
                AppLog.Write("download-url: the Nexus limit (429): no more tries in this run, the rest is left for later");
                RateLimited = true;
                _limitFiles++;
                return DownloadOutcome.RateLimited;
            }
            if (kind == CliResult.WrongFile)
            {
                // Nexus gave a whole file, but not the one
                // the list expects (the list points at an older file of the mod). Not the account and not the network: no
                // tries, not counted towards "free account"; only this file goes to the manual window.
                AppLog.Write($"download-url {name}: Nexus gave another file than the list expects (size), this file goes to the manual window");
                Because(ManualWhy.WrongFile);
                return DownloadOutcome.Manual;
            }
            if (kind == CliResult.Network)
            {
                // a broken connection is waited out, the install never stops for it: after the
                // growing pauses (10 s, 30 s, 1, 2, 5 min) a try every 5 minutes, no more often, until the connection is back.
                // "Pause" (the token) stops it. Only for the connection: a removed file, an old login, the limit stop at once.
                if (WaitForever || attempt <= pauses.Length)
                {
                    var pause = attempt <= pauses.Length ? pauses[attempt - 1] : NetForeverPause;
                    if (attempt == pauses.Length + 1) AppLog.Write($"download-url {name}: still no connection after {attempt} tries: waiting for it, a try every {NetForeverPause.TotalMinutes:0} min");
                    if (attempt <= pauses.Length + 1) AppLog.Write($"download-url {name}: network, next try in {pause.TotalSeconds:0} s");
                    NetworkDown = attempt > NetRetryPauses.Length; // said on the install page: "No connection to Nexus"
                    await WaitAsync(pause, attempt > NetRetryPauses.Length, x, progress, token);
                    continue;
                }
                // not the account: not counted towards "free account", not the manual window
                if (!NetworkDown) AppLog.Write($"download-url {name}: no connection to Nexus' file server after {attempt} tries: this file and the ones that fail the same way are left for the next Install");
                NetworkDown = true;
                _netDownFiles++;
                return DownloadOutcome.NoNetwork;
            }
            if (++_cliFailsInARow == CliGiveUp) AppLog.Write($"download-url failed {CliGiveUp} times in a row: the rest goes to the manual download window");
            Because(ManualWhy.Failed);
            return DownloadOutcome.Manual;
        }
    }

    /// <summary>A pause before the next try; the long ones say why on the install page and count down.</summary>
    private static async Task WaitAsync(TimeSpan pause, bool tell, AddonMod x, IProgress<string>? progress, CancellationToken token)
    {
        if (!tell || progress == null) { await Task.Delay(pause, token); return; }
        var name = x.Archive.LocalFileName;
        for (var left = (int)pause.TotalSeconds; left > 0; left--)
        {
            progress.Report(Loc.F("addon.net.wait", left >= 60 ? $"{left / 60}:{left % 60:00}" : Loc.F("addon.net.sec", left), name));
            await Task.Delay(TimeSpan.FromSeconds(1), token);
        }
    }

    internal enum CliResult { Ok, NeedsPremium, Network, UnknownGame, WrongFile, Other, FileGone, LoginExpired, RateLimited }

    /// <summary>
    /// (GTA chat): Wabbajack downloads a Nexus file through the login only for games it knows. For any other game
    /// "download-url" fetches the web page instead and the site answers 403, so every try was wasted (with the network
    /// pauses, about two minutes before the manual window). Wabbajack 4.3.2.2 knows no GTA at all. Games found unknown
    /// during a run are added here as well.
    /// </summary>
    internal static readonly HashSet<string> UnknownGames = new(StringComparer.OrdinalIgnoreCase) { "gta5enhanced", "gta5" };

    /// <summary>
    /// FUNKYLAUNCHER_FORCE_MANUAL=1 (developer tests only, never in the Nexus version): every Nexus file goes to the manual
    /// window even with Premium — to check the window (pauses, broken downloads) on the project's Premium account.
    /// </summary>
    private static bool ForceManual => !AppConfig.NexusEdition && Environment.GetEnvironmentVariable("FUNKYLAUNCHER_FORCE_MANUAL") == "1";

    /// <summary>Nexus really said "Premium is required" in this run: the manual window may say so.</summary>
    public static bool PremiumRefused { get; internal set; }

    /// <summary>Pauses before the 2nd and the 3rd try of a file after a network failure.</summary>
    internal static TimeSpan[] NetRetryPauses = { TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30) };

    /// <summary>the long pauses after those (said on the install page with a countdown), before the file is left as "no connection".</summary>
    internal static TimeSpan[] NetWaitPauses = { TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5) };
    /// <summary>after those, a try every 5 minutes until the connection is back.</summary>
    internal static TimeSpan NetForeverPause = TimeSpan.FromMinutes(5);
    /// <summary>a broken connection is waited out (the old way, giving up after the pauses, only for the tests that need it).</summary>
    internal static bool WaitForever = true;

    /// <summary>(the Nexus login check): one try of one file, no pauses, no counters; Wabbajack's answer only.</summary>
    internal static async Task<CliResult> TryOnceAsync(AddonMod x, string archive, CancellationToken token)
    {
        var (kind, why) = await DownloadOnceAsync(x, archive, token);
        if (kind != CliResult.Ok) AppLog.Write($"download-url (login check) {x.Nexus.ModId}/{x.Nexus.FileId}: {kind}: {why}");
        return kind;
    }

    private static async Task<(CliResult Kind, string Why)> DownloadOnceAsync(AddonMod x, string archive, CancellationToken token)
    {
        var tmp = archive + ".addon-part";
        var lines = new List<string>();
        try
        {
            if (File.Exists(tmp)) SafeFile.Delete(tmp);
            // some lists keep Nexus' own path as the archive name ("7c/85/a7/…"): its folders may not exist yet
            SafeFile.CreateDir(Path.GetDirectoryName(Path.GetFullPath(archive))!);
            // a list without "filePage" (Starfield Russian pack): the page is built from game / mod id / file id
            var page = !string.IsNullOrEmpty(x.Nexus.FilePage) ? x.Nexus.FilePage
                : $"https://www.nexusmods.com/{x.Nexus.Game}/mods/{x.Nexus.ModId}?tab=files&file_id={x.Nexus.FileId}";
            var code = await WabbajackService.RunAsync($"download-url -u \"{page}\" -o \"{tmp}\"", l => { lock (lines) lines.Add(l); }, token);
            var size = File.Exists(tmp) ? new FileInfo(tmp).Length : -1;
            if (code == 0 && size > 0 && (x.Archive.Size <= 0 || size == x.Archive.Size))
            {
                SafeFile.Move(tmp, archive, overwrite: true);
                return (CliResult.Ok, "");
            }
            TryDelete(tmp);
            string[] output;
            lock (lines) output = lines.ToArray();
            var kind = ClassifyCli(output);
            // the program said nothing wrong, but the file is missing or cut short: the connection broke off;
            // Wabbajack says the download is complete and the size differs: another file (a stale file id in the list)
            if (kind == CliResult.Other && code == 0)
                kind = size > 0 && output.Any(l => l.StartsWith("Download complete", StringComparison.OrdinalIgnoreCase)) ? CliResult.WrongFile : CliResult.Network;
            var why = code == 0 ? $"file {(size < 0 ? "missing" : $"{size} of {x.Archive.Size} bytes")}" : $"exit {code}";
            return (kind, why + (WhyLine(output) is { } w ? ": " + w : ""));
        }
        catch (OperationCanceledException) { TryDelete(tmp); throw; }
        catch (Exception ex) { TryDelete(tmp); return (CliResult.Other, ex.GetType().Name + ": " + ReportMask.Text(ex.Message)); }
    }

    /// <summary>What Wabbajack's output says about a failed download (its own words: NexusDownloader, HttpClient).</summary>
    internal static CliResult ClassifyCli(IReadOnlyList<string> output)
    {
        var text = string.Join("\n", output);
        bool Has(string s) => text.Contains(s, StringComparison.OrdinalIgnoreCase);
        if (Has("Premium is required") || Has("ManualDownloadRequired")) return CliResult.NeedsPremium;
        // the login path always logs "Downloading Nexus File: <Game>|<mod>|<file>"; without it a 403 is the web page refused
        if (Has("403") && Has("Forbidden") && !Has("Downloading Nexus File")) return CliResult.UnknownGame;
        // stage 1: Wabbajack writes "Http Error <status> - <reason>" (its HttpException) or HttpClient's
        // "status code does not indicate success: 404 (Not Found)"; before anything that looks like the network
        if (Has("Http Error Unauthorized") || Has("401 (Unauthorized)")) return CliResult.LoginExpired;
        if (Has("Http Error TooManyRequests") || Has("Too Many Requests") || Has("429 (")) return CliResult.RateLimited;
        if (Has("Http Error NotFound") || Has("404 (Not Found)") || Has("Http Error Gone") || Has("410 (Gone)")) return CliResult.FileGone;
        if (Has("HttpRequestException") || Has("SocketException") || Has("IOException") || Has("timed out") || Has("TaskCanceledException")
            || Has("connection was reset") || Has("forcibly closed") || Has("response ended prematurely") || Has("SSL connection")
            || Has("No such host") || Has("Bad Gateway") || Has("Service Unavailable") || Has("Gateway Timeout")
            || Has("InternalServerError") || Has("Internal Server Error"))
            return CliResult.Network;
        return CliResult.Other;
    }

    /// <summary>The line of the output that names the error, for the journal: no web addresses (signed links), no user name.</summary>
    private static string? WhyLine(IReadOnlyList<string> output)
    {
        // not Wabbajack's own debug noise (its game search logs an EA Desktop decryption error on every run)
        var line = output.Where(l => !l.Contains("[DEBUG]", StringComparison.Ordinal) && !l.TrimStart().StartsWith("at ", StringComparison.Ordinal)
                                     && !l.Contains("Padding is invalid", StringComparison.Ordinal))
            .LastOrDefault(l => l.Contains("Exception", StringComparison.Ordinal) || l.Contains("rror", StringComparison.Ordinal)
                                             || l.Contains("Premium", StringComparison.Ordinal) || l.Contains("refused", StringComparison.Ordinal));
        if (line == null) return null;
        line = System.Text.RegularExpressions.Regex.Replace(line.Trim(), @"https?://\S+", "<url>");
        return ReportMask.Text(line.Length > 300 ? line[..300] : line);
    }

    /// <summary>during a separate install, where the same mod folder is in the other build (null = no sharing).</summary>
    public static Func<string, string?>? LinkTwin { get; set; }
    /// <summary>bytes shared with the other build in this install.</summary>
    public static long LinkedBytes { get; set; }

    private static async Task UnpackAsync(AddonMod x, string archive, string target, CancellationToken token) =>
        await UnpackAsync(x, new List<string> { archive }, target, token);

    /// <summary>Several archives of one mod (e.g. a voice-over and its DLC part) are unpacked into one folder first.</summary>
    private static async Task UnpackAsync(AddonMod x, List<string> archives, string target, CancellationToken token)
    {
        var tmp = target + ".addon-tmp";
        if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
        SafeFile.CreateDir(tmp);
        try
        {
            // a single plugin or other plain file (our own patch): it goes into the mod folder as it is
            if (x.Install.Type == "copyFile")
            {
                SafeFile.Copy(archives[0], Path.Combine(tmp, x.Archive.LocalFileName));
                var plain = target + ".addon-new";
                if (Directory.Exists(plain)) SafeFile.DeleteDir(plain, true);
                SafeFile.MoveDir(tmp, plain);
                SafeFile.WriteAllText(Path.Combine(plain, "meta.ini"), $"[General]\r\nrepository=FunkyPlay\r\nfunkyLayout={LayoutHash(x)}\r\n");
                SafeFile.MoveDir(plain, target);
                return;
            }
            if (archives.Count == 1) await Archives.ExtractAsync(archives[0], tmp, token);
            else if (x.Install.PerArchiveFolders)
                for (var k = 0; k < archives.Count; k++)
                    await Archives.ExtractAsync(archives[k], Path.Combine(tmp, k.ToString()), token);
            else
                foreach (var a in archives)
                {
                    // each archive into its own folder first (a failed attempt clears only that one), then merged into
                    // one tree by moving — paths in the map stay as they are inside the archives
                    var sub = tmp + ".part";
                    if (Directory.Exists(sub)) SafeFile.DeleteDir(sub, true);
                    await Archives.ExtractAsync(a, sub, token);
                    MergeMove(sub, tmp);
                    SafeFile.DeleteDir(sub, true);
                }
            var built = Layout(x, tmp, target);
            // a separate build shares the big game files the build the player had holds byte for byte (hard links)
            if (LinkTwin?.Invoke(Path.GetFileName(target)) is { } twin) LinkedBytes += SeparateBuild.LinkSame(built, twin);
            // MO2 shows the mod as coming from Nexus (and can check it for updates)
            SafeFile.WriteAllText(Path.Combine(built, "meta.ini"),
                $"[General]\r\ngameName={x.Nexus.Game}\r\nmodid={x.Nexus.ModId}\r\ninstallationFile={x.Archive.LocalFileName}\r\n" +
                $"repository=Nexus\r\nfunkyLayout={LayoutHash(x)}\r\n\r\n[installedFiles]\r\n1\\modid={x.Nexus.ModId}\r\n1\\fileid={x.Nexus.FileId}\r\nsize=1\r\n");
            SafeFile.MoveDir(built, target);
        }
        finally
        {
            if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
        }
    }

    /// <summary>
    /// Turns the unpacked archive into the mod folder's content and returns that folder (next to the target).
    /// copyAll: everything, or the folder "from"; fomod / files / gameRoot: exactly the files of the "map"
    /// (a FOMOD installer's choices were turned into this map when the list was prepared — no FOMOD runs here).
    /// </summary>
    private static string Layout(AddonMod x, string unpacked, string target)
    {
        var type = x.Install.Type;
        if (type is "copyAll" or "copyFrom")
        {
            var root = string.IsNullOrEmpty(x.Install.From) ? BethesdaDataRoot(x, unpacked) : Path.Combine(unpacked, Norm(x.Install.From));
            if (!Directory.Exists(root)) throw new NotInArchive(x.Install.From!);
            var missing = x.Install.ExpectedTopFolders.Where(f => !Directory.Exists(Path.Combine(root, f)) && !File.Exists(Path.Combine(root, f))).ToList();
            if (missing.Count > 0) throw new NotInArchive(string.Join(", ", missing));
            var built = target + ".addon-new";
            if (Directory.Exists(built)) SafeFile.DeleteDir(built, true);
            SafeFile.MoveDir(root, built); // a move, not a copy: archives here can be 10 GB
            return built;
        }
        if (type is "fomod" or "files" or "gameRoot" && x.Install.Map.Count > 0)
        {
            var built = target + ".addon-new";
            if (Directory.Exists(built)) SafeFile.DeleteDir(built, true);
            SafeFile.CreateDir(built);
            foreach (var pair in x.Install.Map)
            {
                if (pair.Count < 2) continue;
                // "*/name": the file is somewhere in the archive (a path the list author could not see)
                var src = pair[0].StartsWith("*/")
                    ? Directory.EnumerateFiles(unpacked, pair[0][2..], SearchOption.AllDirectories).FirstOrDefault() ?? Path.Combine(unpacked, Norm(pair[0][2..]))
                    : Path.Combine(unpacked, Norm(pair[0]));
                var dst = Path.GetFullPath(Path.Combine(built, Norm(MapTarget(pair))));
                if (!dst.StartsWith(Path.GetFullPath(built), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("bad path " + MapTarget(pair));
                if (Directory.Exists(src)) CopyDir(src, dst);
                else if (File.Exists(src))
                {
                    SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
                    SafeFile.Copy(src, dst);
                }
                else throw new NotInArchive(pair[0]);
            }
            return built;
        }
        throw new PlayerError(Loc.T("addon.err.layout"));
    }

    private static readonly HashSet<string> BethesdaGames = new(StringComparer.OrdinalIgnoreCase)
        { "starfield", "fallout4", "skyrimspecialedition", "fallout76" };

    private static readonly HashSet<string> DataFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "textures", "meshes", "materials", "scripts", "strings", "sound", "interface", "geometries", "terrain", "video",
        "particles", "sfse", "f4se", "skse", "mcm", "music", "vis", "lodsettings", "shadersfx", "planetdata", "distantlod",
        "tools", "fomod", "source", "fonts", "programs", "seq", "misc", "facegen",
    };

    /// <summary>
    /// What MO2 itself does on install for Bethesda games: if the archive wraps the game files in "Data" or in one
    /// extra folder ("ModName\Data\…"), take the content from there — plugins must sit at the top of the mod folder.
    /// Stops as soon as plugins, .ba2 archives or known data folders are on this level. Other games: archive as is.
    /// </summary>
    private static string BethesdaDataRoot(AddonMod x, string unpacked)
    {
        if (!BethesdaGames.Contains(x.Nexus.Game)) return unpacked;
        var root = unpacked;
        for (var depth = 0; depth < 4; depth++)
        {
            var files = Directory.GetFiles(root);
            var dirs = Directory.GetDirectories(root);
            if (files.Any(f => Path.GetExtension(f).ToLowerInvariant() is ".esm" or ".esp" or ".esl" or ".ba2" or ".bsa")) break;
            if (dirs.Any(d => DataFolders.Contains(Path.GetFileName(d)))) break;
            var data = dirs.FirstOrDefault(d => Path.GetFileName(d).Equals("Data", StringComparison.OrdinalIgnoreCase));
            if (data != null) { root = data; continue; }
            if (dirs.Length == 1 && files.Length == 0) { root = dirs[0]; continue; }
            break;
        }
        return root;
    }

    private static string Norm(string p) => p.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).Trim(Path.DirectorySeparatorChar);

    /// <summary>Moves every file of <paramref name="from"/> into the same place under <paramref name="to"/> (no copying of big files).</summary>
    private static void MergeMove(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).ToList())
        {
            var dst = Path.Combine(to, Path.GetRelativePath(from, f));
            SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
            SafeFile.Move(f, dst, overwrite: true);
        }
    }

    private static void CopyDir(string from, string to)
    {
        SafeFile.CreateDir(to);
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var dst = Path.Combine(to, Path.GetRelativePath(from, f));
            SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
            SafeFile.Copy(f, dst);
        }
        foreach (var d in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            SafeFile.CreateDir(Path.Combine(to, Path.GetRelativePath(from, d)));
    }

    /// <summary>FUNKYLAUNCHER_RECORD=&lt;file&gt; (developer runs only): a list without hashes is accepted and its hashes are written there.</summary>
    private static string? RecordFile => Environment.GetEnvironmentVariable("FUNKYLAUNCHER_RECORD") is { Length: > 0 } f ? f : null;

    private static readonly object RecordLock = new();

    private static void Record(AddonFile a, AddonMod x, string archive, string hash)
    {
        lock (RecordLock)
            SafeFile.AppendAllText(RecordFile!, $"{a.AddonId}\t{x.Id}\t{x.Nexus.ModId}\t{x.Nexus.FileId}\t{new FileInfo(archive).Length}\t{hash}\t{archive}\r\n");
    }

    internal static async Task<string> Sha256Async(string file, CancellationToken token)
    {
        await using var f = File.OpenRead(file);
        return Convert.ToHexString(await SHA256.HashDataAsync(f, token)).ToLowerInvariant();
    }

    private static void TryDelete(string f) { try { if (File.Exists(f)) SafeFile.Delete(f); } catch { } }

    /// <summary>
    /// an update of a mod of our own (built into the launcher) replaces its whole folder, and what the player set in its .ini
    /// went back to our values. The values of the keys both files have come over from the old file; the comments, the new keys and
    /// the order are the new file's. Never throws: the mod works with its own values too.
    /// </summary>
    internal static void KeepIniValues(string oldDir, string target)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(target, "*.ini", SearchOption.AllDirectories).ToList())
            {
                var was = Path.Combine(oldDir, Path.GetRelativePath(target, f));
                if (Path.GetFileName(f).Equals("meta.ini", StringComparison.OrdinalIgnoreCase) || !File.Exists(was)) continue;
                var old = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (key, value, _) in IniValues(File.ReadAllLines(was))) old[key] = value;
                var text = File.ReadAllText(f);
                var lines = text.Split('\n'); // a "\r" stays at the end of its line
                var kept = new List<string>();
                foreach (var (key, value, at) in IniValues(lines))
                {
                    if (!old.TryGetValue(key, out var his) || his.Length == 0 || his == value) continue;
                    lines[at] = lines[at][..(lines[at].IndexOf('=') + 1)] + his + (lines[at].EndsWith('\r') ? "\r" : "");
                    kept.Add(key + "=" + his);
                }
                if (kept.Count == 0) continue;
                SafeFile.WriteAllText(f, string.Join('\n', lines), new System.Text.UTF8Encoding(false));
                AppLog.Write($"the player's settings stay in {Path.GetFileName(f)}: {string.Join(", ", kept)}");
            }
        }
        catch (Exception ex) { AppLog.Write("the player's settings not carried over: " + ex.Message); }
    }

    /// <summary>"section|key", the value and the line's number of every "key=value" line.</summary>
    private static List<(string Key, string Value, int At)> IniValues(string[] lines)
    {
        var res = new List<(string, string, int)>(); var section = "";
        for (var i = 0; i < lines.Length; i++)
        {
            var l = lines[i].Trim().TrimStart('\uFEFF');
            if (l.StartsWith('[') && l.EndsWith(']')) { section = l[1..^1].Trim(); continue; }
            var eq = l.IndexOf('=');
            if (eq > 0 && l[0] is not (';' or '#')) res.Add((section + "|" + l[..eq].Trim(), l[(eq + 1)..].Trim(), i));
        }
        return res;
    }

    /// <summary>The new file did not install: the previous version of the mod goes back.</summary>
    private static void RestoreOld(string target, string oldDir)
    {
        try { if (Directory.Exists(oldDir) && !Directory.Exists(target)) SafeFile.MoveDir(oldDir, target); } catch { }
    }
}
