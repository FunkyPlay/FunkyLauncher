// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.22: free space check right before an install, an update or an add-on pack — per drive (the modlist folder and
/// the mod archives folder can be on different drives). A full disk mid-install leaves a broken modlist, so the
/// player is told before anything is downloaded. Estimates only: the player can still go on.
/// </summary>
public static class DiskSpace
{
    private const long Gb = 1L << 30;
    /// <summary>Unpacked mods take more than the archives (most are compressed).</summary>
    private const double Unpack = 1.5;
    private const long Reserve = 3 * Gb;

    public sealed record Short(string Drive, long FreeBytes, long NeedBytes);

    /// <summary>Stage 1: what an update of an installed modlist still needs on the modlist's drive, with the reserve
    /// (0 = nothing to update). The check row used to skip installed modlists altogether.</summary>
    public static long UpdateNeed(Settings s, Modlist m)
    {
        var nexus = Mo2Profile.IsNexusList(m);
        if (!nexus && s.InstalledVersion(m) == m.Version) return 0; // a .wabbajack modlist that is up to date
        var need = Needs(s, m, update: true).GetValueOrDefault(Root(s.InstallDir(m)));
        return need > 0 ? need + Reserve : 0;
    }

    /// <summary>Drives that have less free space than the job needs (empty = enough everywhere).</summary>
    public static List<Short> Check(Settings s, Modlist m, IEnumerable<AddonFile>? packs = null, bool update = false)
    {
        var res = new List<Short>();
        foreach (var (drive, bytes) in Needs(s, m, packs, update))
        {
            if (bytes <= 0) continue;
            var (free, name) = SystemCheck.FreeSpace(drive);
            var total = bytes + Reserve;
            if (free < total) res.Add(new Short(name, free, total));
        }
        return res;
    }

    /// <summary>Bytes the job writes, per drive root (without the reserve).</summary>
    public static Dictionary<string, long> Needs(Settings s, Modlist m, IEnumerable<AddonFile>? packs = null, bool update = false)
    {
        var need = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var installDir = s.InstallDir(m);
        var downloads = s.DownloadsDir(m);
        void Add(string dir, long bytes) { var d = Root(dir); need[d] = need.GetValueOrDefault(d) + bytes; }

        var list = packs?.ToList();
        if (list == null && m.SizesGb.Count > 0)
        {
            // a modlist with a size per version (GTA V): the chosen version's size already counts its packs.
            // About 2/5 is installed, 3/5 the archives (Ultra measured: ~16 + ~23 GB).
            var size = m.SizeGbAt(s.VersionLevel(m)) * Gb;
            var game = m.Installer == "gta" && s.InstallDirs.TryGetValue(GtaInstallService.GameKey, out var gd) && gd.Length > 0 ? gd : installDir;
            Add(game, size * 2 / 5);
            Add(downloads, size * 3 / 5);
            return need;
        }
        if (list == null)
        {
            // the whole modlist: the base (Nexus list) and the ticked optional packs (the voice-over only in Russian)
            list = new List<AddonFile>();
            if (Mo2Profile.IsNexusList(m) && Addons.Base(m.Id) is { } main) list.Add(main);
            if (s.LangOf(m.Id) == "ru" && Addons.Russian(m.Id) is { } ru) list.Add(ru);
            list.AddRange(Addons.Extras(m.Id).Where(x => AddonService.Prefs(s, x.Pack).On && (x.Kind != "voice" || s.LangOf(m.Id) == "ru")).Select(x => x.Pack));
            if (Addons.Adult(m.Id) is { } adult18 && AddonService.Prefs(s, adult18).On) list.Add(adult18); // the 18+ pack the player has on comes right after
            if (!Mo2Profile.IsNexusList(m))
            {
                // .wabbajack modlist: about half the size is the archives, half the installed modlist (Neon: 17.8 + 18.6 GB).
                // An update installs a whole new copy next to the current one (kept for rollback) and downloads the changed archives.
                var size = Math.Max(1, m.SizeGb) * Gb;
                Add(installDir, size / 2);
                Add(downloads, update ? size / 6 : size / 2);
            }
        }

        {
            // Nexus list / add-on pack: only what is not on the disk yet
            var modsDir = Path.Combine(installDir, "mods");
            var want = ModChoices.Filter(s, m); // a switched-off mod is not downloaded
            foreach (var x in list.SelectMany(p => p.Mods).Where(want))
            {
                // stage 1: a mod already in its current file is not downloaded or unpacked again.
                // A changed mod of an update was not counted at all (its folder exists), yet its new version is unpacked
                // next to the old one, and the old one is then kept for the rollback: the whole unpacked size is new space.
                if (x.ModFolder.Length > 0 && AddonService.IsCurrent(modsDir, x)) continue;
                var parts = x.Archives.Count > 0 ? x.Archives : new List<AddonArchive> { x.Archive };
                var size = parts.Sum(a => Math.Max(0, a.Size));
                if (parts.Any(a => a.LocalFileName.Length == 0 || !ManualQueue.IsPresent(downloads, a.LocalFileName, a.Size)))
                    Add(downloads, size);
                if (x.ModFolder.Length > 0)
                    Add(installDir, (long)(size * Unpack));
            }
            // the first install also takes MO2 and the translators' archives (only the result of a translation goes into mods)
            if (packs == null && !update)
                foreach (var (a, mo2) in Besides(s, m, list.SelectMany(p => p.Mods).Where(want)))
                {
                    if (!ManualQueue.IsPresent(downloads, a.LocalFileName, a.Size)) Add(downloads, a.Size);
                    if (mo2) Add(installDir, (long)(a.Size * Unpack));
                }
            // the clothes BodySlide builds on this PC with the 18+ pack
            if (list.Any(p => p == Addons.Adult(m.Id))) Add(installDir, OnPcBuild.PendingBytes(s, m));
        }

        return need;
    }

    /// <summary>what the install downloads besides the mods themselves: Mod Organizer 2 (not in the folder yet) and the
    /// translators' archives of the wanted mods. It was left out of "To download" (Fallout 4: 8 files, about 230 MB).</summary>
    private static IEnumerable<(AddonArchive Archive, bool Mo2)> Besides(Settings s, Modlist m, IEnumerable<AddonMod> wanted)
    {
        if (!Mo2Profile.IsNexusList(m)) yield break;
        if (Catalog.Mo2 is { Size: > 0 } mo2 && !File.Exists(Path.Combine(s.InstallDir(m), "ModOrganizer.exe")))
            yield return (new AddonArchive { LocalFileName = mo2.FileName, Size = mo2.Size, Sha256 = mo2.Sha256 }, true);
        var folders = wanted.Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var a in TranslationDeltaService.TranslatorArchives(s, m, folders.Contains)) yield return (a, false);
    }

    /// <summary>archives of the whole modlist (base, ticked packs) already in the archives folder, and still to
    /// download, in bytes. A Nexus list only; (0, 0) otherwise.</summary>
    public static (long Have, long Get, int HaveCount) Archives(Settings s, Modlist m)
    {
        var r = ArchivesFull(s, m);
        return (r.Have, r.Get, r.HaveCount);
    }

    /// <summary>how many archive files are left to
    /// download, counted exactly as the size above (the player's choice of mods, 18+, language, packs).</summary>
    public static int FilesToGet(Settings s, Modlist m) => ArchivesFull(s, m).GetCount;

    private static (long Have, long Get, int HaveCount, int GetCount) ArchivesFull(Settings s, Modlist m)
    {
        if (!Mo2Profile.IsNexusList(m)) return (0, 0, 0, 0);
        var list = new List<AddonFile>();
        if (Addons.Base(m.Id) is { } main) list.Add(main);
        if (s.LangOf(m.Id) == "ru" && Addons.Russian(m.Id) is { } ru) list.Add(ru);
        // (Fallout 4 shots: "39 GB" for a 56 GB modlist): the packs listed mod by mod (High, Ultra, 18+ inside the modlist)
        // count by the player's choice of mods (the filter below), not by the pack switch, which is synced only at the install
        var listed = ModChoices.Kinds(m).ToHashSet(StringComparer.OrdinalIgnoreCase);
        list.AddRange(Addons.Extras(m.Id).Where(x => (listed.Contains(x.Kind) || AddonService.Prefs(s, x.Pack).On) && (x.Kind != "voice" || s.LangOf(m.Id) == "ru")).Select(x => x.Pack));
        // the 18+ pack the player
        // has on is fetched right after the install, so it is counted too
        if (Addons.Adult(m.Id) is { } adult && (ModChoices.AdultInBuild(m) || AddonService.Prefs(s, adult).On) && !list.Contains(adult)) list.Add(adult);
        var downloads = s.DownloadsDir(m);
        var mods = Path.Combine(s.InstallDir(m), "mods");
        long have = 0, get = 0; var n = 0; var g = 0;
        // a mod already installed in its current file is not downloaded again (the install skips it the same way)
        var want = ModChoices.Filter(s, m); // a switched-off mod is not downloaded
        foreach (var (a, mo2) in list.SelectMany(p => p.Mods).Where(x => want(x) && x.Install.Type != "bundled" && !AddonService.IsCurrent(mods, x))
                     .SelectMany(x => x.Archives.Count > 0 ? x.Archives : new List<AddonArchive> { x.Archive })
                     .Select(a => (Archive: a, Mo2: false)).Concat(Besides(s, m, list.SelectMany(p => p.Mods).Where(want))))
        {
            if (a.Size <= 0 && a.LocalFileName.Length == 0) continue;
            if (a.LocalFileName.Length > 0 && ManualQueue.IsPresent(downloads, a.LocalFileName, a.Size)) { have += Math.Max(0, a.Size); n++; }
            else { get += Math.Max(0, a.Size); if (!mo2) g++; } // MO2 comes by itself from its own page: not a file to confirm on Nexus
        }
        return (have, get, n, g);
    }

    /// <summary>
    /// Before the job: true = enough space, or the player chose "Continue anyway" (logged). "Cancel" is the default.
    /// </summary>
    public static bool Confirm(System.Windows.Window? owner, Settings s, Modlist m, IEnumerable<AddonFile>? packs = null, bool update = false)
    {
        List<Short> shorts;
        try { shorts = Check(s, m, packs, update); } catch (Exception ex) { AppLog.Write("disk check failed: " + ex.Message); return true; }
        if (shorts.Count == 0) return true;
        AppLog.Write("disk: low space " + string.Join("; ", shorts.Select(x => $"{x.Drive} free {x.FreeBytes / Gb} GB need {x.NeedBytes / Gb} GB")));
        var go = Views.Dialog.Show(owner, Loc.F("disk.short.text", Describe(shorts)), Loc.T("disk.short.title"),
            System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No,
            Loc.T("disk.short.go"), Loc.T("disk.short.cancel")) == System.Windows.MessageBoxResult.Yes;
        if (go) AppLog.Write("disk: continue anyway");
        return go;
    }

    /// <summary>One line per drive: "D: — free 12 GB, about 30 GB needed".</summary>
    public static string Describe(IEnumerable<Short> shorts) =>
        string.Join("\n", shorts.Select(x => Loc.F("disk.short.line", x.Drive, x.FreeBytes / Gb, (x.NeedBytes + Gb - 1) / Gb)));

    private static string Root(string dir)
    {
        try { return Path.GetPathRoot(Path.GetFullPath(dir)) ?? "C:\\"; } catch { return "C:\\"; }
    }
}
