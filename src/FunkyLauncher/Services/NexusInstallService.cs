// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Security.Cryptography;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// Installs a modlist from plain Nexus lists (Starfield) instead of a .wabbajack file: Wabbajack checks the game's own
/// files against a known release and would refuse a game version it does not know, while this only checks the game
/// exe's version. Steps: the game → the official Mod Organizer 2 as a portable instance next to nothing else →
/// every mod of the base list (and HD planets if chosen) downloaded under the player's own Nexus login (wabbajack-cli),
/// checked by SHA-256 and unpacked → the MO2 profile written from the order file. Russian and 18+ come right after,
/// through the same add-on code as for Neon Nights.
/// </summary>
public static class NexusInstallService
{
    /// <summary>Files the last run could not download (free Nexus account): shown in the manual download window.</summary>
    public static List<ManualItem> LastManual { get; private set; } = new();
    /// <summary>files of the voice-over the last run could not download. They do not hold the install: the modlist is
    /// installed without them and the voice-over is downloaded later from the setup screen.</summary>
    public static List<ManualItem> LastVoiceManual { get; private set; } = new();
    /// <summary>Problems of the last run (hash mismatches, unpack errors) for the screen and a report.</summary>
    public static List<string> LastErrors { get; private set; } = new();

    /// <summary>
    /// 0.1.22: one of our own mod folders ("bundled" in a pack) laid down from the launcher's own files, also for modlists
    /// Wabbajack installs (Neon Nights - RU Names stayed an empty switch since 0.1.4: the folder was in no .wabbajack,
    /// chat Cyberpunk 25.11). Always rewritten — small, and a new launcher brings a newer copy. False = not in our files.
    /// </summary>
    /// <summary>A file of our own mod folder on disk is missing or differs from the launcher's copy (byte by byte; the files are small).</summary>
    public static bool OwnFolderDiffers(string installDir, ModOrder order, string folder)
    {
        if (order.OwnFiles.Length == 0 || folder.Length == 0) return false;
        try
        {
            var res = (DevLocal.OpenAddon(order.OwnFiles) is { } dl ? new System.Windows.Resources.StreamResourceInfo(dl, "application/zip") : System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/" + order.OwnFiles.Replace('\\', '/'))));
            if (res == null) return false;
            var prefix = "mods/" + folder + "/";
            using var zip = new System.IO.Compression.ZipArchive(res.Stream);
            foreach (var e in zip.Entries)
            {
                if (e.FullName.EndsWith('/') || !e.FullName.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (e.Name.Equals("meta.ini", StringComparison.OrdinalIgnoreCase)) continue; // MO2 rewrites it
                var f = Path.Combine(installDir, e.FullName.Replace('/', '\\'));
                if (!File.Exists(f) || new FileInfo(f).Length != e.Length) return true;
                using var es = e.Open();
                using var ms = new MemoryStream();
                es.CopyTo(ms);
                if (!ms.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(f))) return true;
            }
            return false;
        }
        catch { return false; }
    }

    public static bool ExtractOwnFolder(string installDir, ModOrder order, string folder, List<string> errors)
    {
        if (order.OwnFiles.Length == 0 || folder.Length == 0) return false;
        try
        {
            var res = (DevLocal.OpenAddon(order.OwnFiles) is { } dl ? new System.Windows.Resources.StreamResourceInfo(dl, "application/zip") : System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/" + order.OwnFiles.Replace('\\', '/'))));
            if (res == null) return false;
            var root = Path.GetFullPath(installDir).TrimEnd('\\') + "\\";
            var prefix = "mods/" + folder + "/";
            var any = false;
            using var zip = new System.IO.Compression.ZipArchive(res.Stream);
            foreach (var e in zip.Entries)
            {
                if (e.FullName.EndsWith('/') || !e.FullName.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var dst = Path.GetFullPath(Path.Combine(installDir, e.FullName));
                if (!dst.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
                using (var es = e.Open())
                using (var fs = SafeFile.Create(dst)) es.CopyTo(fs);
                any = true;
            }
            return any;
        }
        catch (Exception ex) { errors.Add(PlayerError.Mod(folder, ex)); return false; }
    }

    /// <summary>
    /// Our own files (profile files, own mod folders), the MO2 separators and the deltas a modlist applies to a few mod
    /// files (Neon Nights: what Wabbajack used to do). Safe to repeat: a delta changes only the exact original it was made for.
    /// </summary>
    public static void ApplyOwnFiles(string installDir, ModOrder order, List<string> errors)
    {
        var root = Path.GetFullPath(installDir).TrimEnd('\\') + "\\";
        if (order.OwnFiles.Length > 0)
            try
            {
                var res = (DevLocal.OpenAddon(order.OwnFiles) is { } dl ? new System.Windows.Resources.StreamResourceInfo(dl, "application/zip") : System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/" + order.OwnFiles.Replace('\\', '/'))))
                    ?? throw new FileNotFoundException(order.OwnFiles);
                using var zip = new System.IO.Compression.ZipArchive(res.Stream);
                // (Fallout 4 "18+ RU"): a folder a pack brings as "bundled" is laid down by that pack only when it is wanted
                // (the Russian CBBE captions never land in an English install)
                var bundled = Addons.All(order.ModlistId).SelectMany(a => a.Mods).Where(x => x.Install.Type == "bundled" && x.ModFolder.Length > 0)
                    .Select(x => "mods/" + x.ModFolder + "/").ToList();
                foreach (var e in zip.Entries)
                {
                    if (e.FullName.EndsWith('/')) continue;
                    if (bundled.Any(b => e.FullName.Replace('\\', '/').StartsWith(b, StringComparison.OrdinalIgnoreCase))) continue;
                    var dst = Path.GetFullPath(Path.Combine(installDir, e.FullName));
                    if (!dst.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
                    ModlistRollback.BeforeWrite(installDir, dst); // 0.1.19: an update keeps the old file for going back
                    using (var es = e.Open())
                    using (var fs = SafeFile.Create(dst)) es.CopyTo(fs);
                }
            }
            catch (Exception ex) { errors.Add(PlayerError.Mod(Loc.T("err.ourfiles"), ex)); }

        foreach (var sep in order.Separators)
            try { SafeFile.CreateDir(Path.Combine(installDir, "mods", sep)); } catch { }

        foreach (var p in order.Patches)
        {
            var file = Path.Combine(installDir, "mods", p.ModFolder, p.File.Replace('/', '\\'));
            if (!File.Exists(file)) continue; // the mod is not installed yet (e.g. waits for a manual download)
            try
            {
                var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/" + p.Delta.Replace('\\', '/')))
                    ?? throw new FileNotFoundException(p.Delta);
                using var ms = new MemoryStream();
                using (var s = res.Stream) s.CopyTo(ms);
                ms.Position = 0;
                ModlistRollback.BeforeWrite(installDir, file);
                OctoDelta.Apply(file, ms, p.Size, p.SourceSha256, p.ResultSha256);
            }
            catch (Exception ex) { errors.Add(PlayerError.Mod(p.ModFolder, ex)); }
        }
    }

    /// <summary>our mods made on the player's PC from the authors' own files.</summary>
    public static void BuildOwnMods(Settings s, Modlist ml, string installDir, IEnumerable<AddonFile> packs, List<string> errors)
    {
        var want = ModChoices.Filter(s, ml);
        foreach (var x in packs.SelectMany(p => p.Mods).Where(x => !string.IsNullOrEmpty(x.Build) && want(x)))
        {
            var dst = Path.Combine(installDir, "mods", x.ModFolder, x.Archive.LocalFileName);
            try
            {
                if (File.Exists(dst) && RecordDelta.Sha256(File.ReadAllBytes(dst)) == x.Archive.Sha256) { Mo2Profile.RememberOurs(s, ml, x.ModFolder); continue; }
                if (x.Build != Mod7509Fix.Kind || x.BuildFrom is not { } bf) throw new InvalidDataException("unknown build " + x.Build);
                var src = Path.Combine(installDir, "mods", bf.ModFolder, bf.File);
                if (!File.Exists(src)) throw new PlayerError(Loc.F("err.needs.mod", ModChoices.CleanName(bf.ModFolder, 0)));
                var orig = File.ReadAllBytes(src);
                if (RecordDelta.Sha256(orig) != bf.Sha256) throw new InvalidDataException(bf.ModFolder + ": another version of the file");
                var res = Mod7509Fix.Build(orig);
                if (RecordDelta.Sha256(res) != x.Archive.Sha256) throw new InvalidDataException("the result is not our file");
                SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
                SafeFile.WriteAllBytes(dst, res);
                Mo2Profile.RememberOurs(s, ml, x.ModFolder);
            }
            catch (Exception ex) { errors.Add(PlayerError.Mod(ModChoices.CleanName(x.DisplayName.ToString(), x.Nexus.ModId), ex)); }
        }
    }

    public static async Task<(InstallOutcome Outcome, int ExitCode, int Manual)> RunAsync(
        Settings s, Modlist ml, IProgress<InstallProgress> progress, CancellationToken token)
    {
        LastManual = new();
        LastVoiceManual = new();
        LastErrors = new();
        AddonService.NewRun("install " + ml.Id); // every install tries every file by itself again
        var success = false;
        try
        {
            // 0.1.19: an update in place keeps the old version for "back to the previous version" (before the lists are
            // read: while it runs, the new lists are used, not the installed version's own copy)
            // never for "Current" of a game with the build cards (a reinstall of it stays its own version)
            if (s.NeedsUpdate(ml) && s.InstalledVersion(ml) is { Length: > 0 } from && from != ml.Version)
                await ModlistRollback.BeginAsync(s, ml, from, token);
            if (!await Addons.EnsureListsAsync(ml.Id, token)) throw new PlayerError(Loc.T("check.list.net")); // #435
            var main = Addons.Base(ml.Id) ?? throw new PlayerError(Loc.T("check.list.net"));
            var order = Addons.Order(ml.Id) ?? throw new PlayerError(Loc.T("check.list.net"));

            progress.Report(new InstallProgress(Loc.T("inst.preparing"), 0, 0, null));
            if (WabbajackService.FindCli() == null)
            {
                var dl = new UiProgress<int>(p => progress.Report(new InstallProgress(Loc.F("inst.wj.download", p), 0, 0, null)));
                await WabbajackService.DownloadAsync(dl, token);
            }

            progress.Report(new InstallProgress(Loc.T("inst.checkgame"), 0, 0, null));
            var game = await SystemCheck.EnsureGameReadyAndGetAsync(ml, token);
            // the paid expansions found now decide which of their mods a first install brings
            DlcService.Refresh(s, ml, game.Path);
            if (!s.IsInstalled(ml) && !s.DlcOn.ContainsKey(ml.Id)) DlcService.StartFresh(s, ml);

            var installDir = s.InstallDir(ml);
            var downloads = s.DownloadsDir(ml);
            SafeFile.CreateDir(installDir);
            SafeFile.CreateDir(downloads);
            if (!s.DownloadDirs.ContainsKey(ml.Id)) { s.DownloadDirs[ml.Id] = downloads; s.Save(); }
            // the 18+ pack a failed first clothes build held back comes back now and is built again ("Повторить")
            if (Addons.Adult(ml.Id) is { } held && OnPcBuild.Held(installDir)) { AddonService.Prefs(s, held).On = true; s.Save(); }

            await EnsureMo2Async(installDir, downloads, progress, token);
            if (!File.Exists(Path.Combine(installDir, "ModOrganizer.ini")) || Mo2Profile.GamePath(installDir) is not { } gp
                || !gp.Equals(game.Path, StringComparison.OrdinalIgnoreCase))
                Mo2Profile.WriteInstance(installDir, ml, game.Path);

            // base first, then HD planets if the player ticked them (both: every mod of the list)
            var packs = new List<AddonFile> { main };
            // optional packs that are ticked; the Russian voice-over only for the Russian version (it can be 10 GB)
            packs.AddRange(Addons.Extras(ml.Id).Where(x => AddonService.Prefs(s, x.Pack).On && (x.Kind != "voice" || s.LangOf(ml.Id) == "ru"))
                .Select(x => x.Pack));
            // the 18+ pack is part of the modlist (the age question was asked before the install)
            if (ModChoices.AdultInBuild(ml) && !s.NoAdult && Addons.Adult(ml.Id) is { } adult && AddonService.Prefs(s, adult).On) packs.Add(adult);
            var total = packs.Sum(p => p.Mods.Count);
            var before = 0;
            foreach (var pack in packs)
            {
                var start = before;
                var text = new UiProgress<string>(t => progress.Report(new InstallProgress(Loc.T("inst.running"), -1, total, t)));
                var r = await AddonService.InstallAsync(s, ml, pack, level2: true, text, token,
                    (done, _) => progress.Report(new InstallProgress(Loc.T("inst.running"), start + done, total, null)));
                if (pack == main) { AddonService.Prefs(s, main).On = true; s.Save(); }
                if (AddonService.IsVoice(ml, pack)) LastVoiceManual.AddRange(r.NeedManual); // later, not a stop
                else LastManual.AddRange(r.NeedManual);
                LastErrors.AddRange(r.Errors);
                before += pack.Mods.Count;
            }
            ApplyOwnFiles(installDir, order, LastErrors);
            BuildOwnMods(s, ml, installDir, packs, LastErrors);
            // our folders made here from the player's own files: copies, then the clothes built by BodySlide
            var modOn = OnPcBuild.ModOn(s, ml);
            OnPcBuild.MakeCopies(s, ml, installDir, modOn);
            progress.Report(new InstallProgress(Loc.T("inst.bodyslide"), 0, 0, null));
            var bsr = await OnPcBuild.BodySlideAsync(s, ml, installDir, modOn, token);
            // a first build failed: the whole 18+ pack stays off (else the bodies and the clothes do not match); the rest plays
            if (bsr.HeldAdult && Addons.Adult(ml.Id) is { } adultOff) { AddonService.Prefs(s, adultOff).On = false; s.Save(); }
            // our translations as deltas to the authors' files (Russian only; a failed one stays English, the install goes on)
            if (s.LangOf(ml.Id) == "ru") progress.Report(new InstallProgress(Loc.T("inst.tr.deltas"), 0, 0, null));
            await TranslationDeltaService.ApplyAsync(s, ml, installDir, s.LangOf(ml.Id) == "ru", token);
            Mo2Profile.Write(s, ml, order, full: true);

            if (LastManual.Count > 0) return (InstallOutcome.NeedsManualDownloads, 3, LastManual.Count);
            if (LastErrors.Count > 0) return (InstallOutcome.Failed, LastErrors.Count, 0);
            success = true;
            return (InstallOutcome.Success, 0, 0);
        }
        catch (OperationCanceledException)
        {
            return (InstallOutcome.Cancelled, -1, 0);
        }
        finally { ModlistRollback.End(s, ml, success); }
    }

    /// <summary>Official MO2 release (catalog "mo2": url + sha256), unpacked into the install folder once.</summary>
    private static async Task EnsureMo2Async(string installDir, string downloads, IProgress<InstallProgress> progress, CancellationToken token)
    {
        if (File.Exists(Path.Combine(installDir, "ModOrganizer.exe"))) return;
        var src = Catalog.Mo2 ?? throw new InvalidOperationException("Mod Organizer 2: no download source in the catalog");
        var archive = Path.Combine(downloads, Path.GetFileName(new Uri(src.Url).LocalPath));
        if (!File.Exists(archive) || !await HashOk(archive, src.Sha256, token))
        {
            var dl = new UiProgress<int>(p => progress.Report(new InstallProgress(Loc.F("inst.mo2.download", p), 0, 0, null)));
            // said before the first byte, else the screen kept "Checking the game…" while the server was silent
            progress.Report(new InstallProgress(Loc.F("inst.mo2.download", 0), 0, 0, null));
            await WabbajackService.DownloadFileAsync(src.Url, archive, dl, token);
            if (!await HashOk(archive, src.Sha256, token)) throw new PlayerError(Loc.F("addon.err.hash", "Mod Organizer 2"));
        }
        progress.Report(new InstallProgress(Loc.T("inst.mo2.unpack"), 0, 0, null));
        var tmp = Path.Combine(installDir, ".mo2-unpack");
        if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
        var code = 0;
        try { await Archives.ExtractAsync(archive, tmp, token); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { code = 1; AppLog.Write("Mod Organizer 2 unpack: " + ex.Message); }
        var root = tmp;
        // some releases have one top folder
        while (!File.Exists(Path.Combine(root, "ModOrganizer.exe")) && Directory.GetDirectories(root) is { Length: 1 } one && Directory.GetFiles(root).Length == 0)
            root = one[0];
        if (code != 0 || !File.Exists(Path.Combine(root, "ModOrganizer.exe")))
        {
            SafeFile.DeleteDir(tmp, true);
            throw new PlayerError(Loc.F("addon.err.unpack", "Mod Organizer 2", Loc.T("err.reason.report")));
        }
        foreach (var e in Directory.EnumerateFileSystemEntries(root))
        {
            var dst = Path.Combine(installDir, Path.GetFileName(e));
            if (Directory.Exists(e)) { if (!Directory.Exists(dst)) SafeFile.MoveDir(e, dst); }
            else SafeFile.Move(e, dst, overwrite: true);
        }
        SafeFile.DeleteDir(tmp, true);
    }

    private static async Task<bool> HashOk(string file, string sha256, CancellationToken token)
    {
        await using var f = File.OpenRead(file);
        return Convert.ToHexString(await SHA256.HashDataAsync(f, token)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// "Verify files" for a Nexus-list modlist: MO2 is there, every wanted mod of the base and the packs that are on
    /// has its folder with content. Returns the missing ones (they come back with INSTALL — downloaded archives are reused).
    /// </summary>
    public static (bool Ok, List<string> Missing, int Checked) Verify(Settings s, Modlist ml)
    {
        var n = 0;
        var missing = new List<string>();
        var dir = s.InstallDir(ml);
        if (!File.Exists(Path.Combine(dir, "ModOrganizer.exe"))) missing.Add("ModOrganizer.exe");
        var mods = Path.Combine(dir, "mods");
        var mainId = Addons.Base(ml.Id)?.AddonId;
        foreach (var a in Addons.All(ml.Id))
        {
            var p = AddonService.Prefs(s, a);
            if (a.AddonId != mainId && !p.On) continue;
            // a voice-over not downloaded yet is not a broken modlist (the setup screen says it and offers it)
            if (AddonService.IsVoice(ml, a) && !AddonService.OnDisk(s, ml, a)) continue;
            foreach (var x in AddonService.Wanted(s, ml, a, a.AddonId == mainId || p.Level2))
            {
                var d = Path.Combine(mods, x.ModFolder);
                n++;
                if (!Directory.Exists(d) || !Directory.EnumerateFileSystemEntries(d).Any(e => !e.EndsWith("meta.ini", StringComparison.OrdinalIgnoreCase)))
                {
                    missing.Add(x.DisplayName.ToString());
                    continue;
                }
                // 0.1.24: a damaged DLL inside a mod that is there (RED4ext "error 193", Cyber Sight's
                // CyberSnakeHost.dll) — the folder check alone said "all good". The mod is marked to be unpacked again:
                // INSTALL sets the old folder aside and lays it down fresh from the archive already downloaded
                var broken = BrokenNativeFiles(d);
                if (broken.Count == 0) continue;
                AppLog.Write($"broken native file(s) in {x.ModFolder}: {string.Join(", ", broken)}");
                AddonService.MarkForReinstall(d);
                missing.Add($"{x.DisplayName} ({string.Join(", ", broken.Select(Path.GetFileName))})");
            }
        }
        // (Cyberpunk 2.51 test: 542 of 549 folders checked): the folders the launcher lays down from its own files
        // (ArchiveXL and TweakXL of 2.51 among them). Not before an update: the installed version may not have them yet
        if (!s.NeedsUpdate(ml) && Addons.Order(ml.Id) is { } order)
            foreach (var (folder, gone) in OwnFolders(dir, order))
            {
                n++;
                var bad = gone.Concat(BrokenNativeFiles(Path.Combine(mods, folder)).Select(f => Path.GetFileName(f)!)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (bad.Count > 0) missing.Add($"{folder} ({string.Join(", ", bad.Take(5))})");
            }
        // (Cyberpunk 2.51 test: Bounty Contracts RU was the seventh folder): our translations made on this PC
        if (!s.NeedsUpdate(ml) && Addons.RuDeltas(ml.Id) is { } td && s.LangOf(ml.Id) == "ru")
        {
            n++;
            if (TranslationDeltaService.Gone(s, ml, dir) is { Count: > 0 } gone)
                missing.Add($"{td.Folder} ({string.Join(", ", gone.Take(5))})");
        }
        return (missing.Count == 0, missing, n);
    }

    /// <summary>Every mod folder <see cref="ApplyOwnFiles"/> lays down (not the "bundled" ones: the lists have them), with its
    /// files that are not on disk. A changed file is not counted: settings inside change by playing. INSTALL lays them down again.</summary>
    internal static List<(string Folder, List<string> Gone)> OwnFolders(string installDir, ModOrder order)
    {
        var res = new List<(string Folder, List<string> Gone)>();
        if (order.OwnFiles.Length == 0) return res;
        try
        {
            var stream = DevLocal.OpenAddon(order.OwnFiles)
                ?? System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/" + order.OwnFiles.Replace('\\', '/')))?.Stream;
            if (stream == null) return res;
            var bundled = Addons.All(order.ModlistId).SelectMany(a => a.Mods).Where(x => x.Install.Type == "bundled").Select(x => x.ModFolder)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            using var zip = new System.IO.Compression.ZipArchive(stream);
            foreach (var g in zip.Entries.Select(e => (e.Name, Path: e.FullName.Replace('\\', '/').Split('/')))
                         .Where(e => e.Name.Length > 0 && e.Path.Length > 2 && e.Path[0].Equals("mods", StringComparison.OrdinalIgnoreCase) && !bundled.Contains(e.Path[1]))
                         .GroupBy(e => e.Path[1], StringComparer.OrdinalIgnoreCase))
                res.Add((g.Key, g.Where(e => !e.Name.Equals("meta.ini", StringComparison.OrdinalIgnoreCase) && !File.Exists(Path.Combine(installDir, Path.Combine(e.Path))))
                    .Select(e => e.Name).ToList()));
        }
        catch (Exception ex) { AppLog.Write("own folders not checked: " + ex.Message); }
        return res;
    }

    /// <summary>The journal's line: this check looks at mod folders and program files, not at every file of a mod.</summary>
    internal static string VerifyLine(int count, List<string> missing) => missing.Count == 0 ? $"ok, mods checked {count}, missing or damaged 0"
        : $"problems, mods checked {count}, missing or damaged {missing.Count}: {string.Join(", ", missing.Take(20))}{(missing.Count > 20 ? ", ..." : "")}";

    private static readonly string[] NativeExt = { ".dll", ".asi", ".exe" };

    /// <summary>
    /// Program files of a mod folder (.dll / .asi / .exe) that Windows can't load: empty, cut short, or not a Windows
    /// program at all ("MZ" header and a "PE" signature where the header points). Paths relative to the folder.
    /// </summary>
    public static List<string> BrokenNativeFiles(string modDir)
    {
        var bad = new List<string>();
        try
        {
            foreach (var f in Directory.EnumerateFiles(modDir, "*", SearchOption.AllDirectories))
            {
                if (!NativeExt.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) continue;
                if (!LooksLikePe(f)) bad.Add(Path.GetRelativePath(modDir, f));
            }
        }
        catch (Exception ex) { AppLog.Write($"native check {modDir}: {ex.Message}"); }
        return bad;
    }

    private static bool LooksLikePe(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < 0x40) return false;
            var head = new byte[0x40];
            if (fs.Read(head, 0, head.Length) != head.Length || head[0] != (byte)'M' || head[1] != (byte)'Z') return false;
            var peAt = BitConverter.ToInt32(head, 0x3C);
            if (peAt < 0x40 || peAt > fs.Length - 4) return false;
            fs.Position = peAt;
            var pe = new byte[24];   // "PE\0\0" + the COFF header
            if (fs.Read(pe, 0, pe.Length) != pe.Length || pe[0] != (byte)'P' || pe[1] != (byte)'E' || pe[2] != 0 || pe[3] != 0) return false;
            // cut short: every section's data must be inside the file
            int sections = BitConverter.ToUInt16(pe, 6), optional = BitConverter.ToUInt16(pe, 20);
            fs.Position = peAt + 24 + optional;
            var sec = new byte[40];
            for (var i = 0; i < sections; i++)
            {
                if (fs.Read(sec, 0, sec.Length) != sec.Length) return false;
                long size = BitConverter.ToUInt32(sec, 16), at = BitConverter.ToUInt32(sec, 20);
                if (size > 0 && at + size > fs.Length) return false;
            }
            return true;
        }
        catch (IOException) { return true; }   // locked by a running game: not a sign of damage
        catch (UnauthorizedAccessException) { return true; }
    }
}
