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
            // 02.12: a modlist with a size per version (GTA V): the chosen version's size already counts its packs.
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
            if (Addons.Adult(m.Id) is { } adult18 && AddonService.Prefs(s, adult18).On) list.Add(adult18); // 12.12: the 18+ pack the player has on comes right after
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
            foreach (var x in list.SelectMany(p => p.Mods))
            {
                var parts = x.Archives.Count > 0 ? x.Archives : new List<AddonArchive> { x.Archive };
                var size = parts.Sum(a => Math.Max(0, a.Size));
                if (parts.Any(a => a.LocalFileName.Length == 0 || !ManualQueue.IsPresent(downloads, a.LocalFileName, a.Size)))
                    Add(downloads, size);
                if (x.ModFolder.Length > 0 && !Directory.Exists(Path.Combine(modsDir, x.ModFolder)))
                    Add(installDir, (long)(size * Unpack));
            }
        }

        return need;
    }

    /// <summary>Funky 12.12: archives of the whole modlist (base, ticked packs) already in the archives folder, and still to
    /// download, in bytes. A Nexus list only; (0, 0) otherwise.</summary>
    public static (long Have, long Get, int HaveCount) Archives(Settings s, Modlist m)
    {
        if (!Mo2Profile.IsNexusList(m)) return (0, 0, 0);
        var list = new List<AddonFile>();
        if (Addons.Base(m.Id) is { } main) list.Add(main);
        if (s.LangOf(m.Id) == "ru" && Addons.Russian(m.Id) is { } ru) list.Add(ru);
        list.AddRange(Addons.Extras(m.Id).Where(x => AddonService.Prefs(s, x.Pack).On && (x.Kind != "voice" || s.LangOf(m.Id) == "ru")).Select(x => x.Pack));
        // 12.12 (Atomic update at Funky's: "nothing to download", then 6.6 GB of 18+ archives came): the 18+ pack the player
        // has on is fetched right after the install, so it is counted too
        if (Addons.Adult(m.Id) is { } adult && AddonService.Prefs(s, adult).On) list.Add(adult);
        var downloads = s.DownloadsDir(m);
        var mods = Path.Combine(s.InstallDir(m), "mods");
        long have = 0, get = 0; var n = 0;
        // a mod already installed in its current file is not downloaded again (the install skips it the same way)
        foreach (var a in list.SelectMany(p => p.Mods).Where(x => x.Install.Type != "bundled" && !AddonService.IsCurrent(mods, x))
                     .SelectMany(x => x.Archives.Count > 0 ? x.Archives : new List<AddonArchive> { x.Archive }))
        {
            if (a.Size <= 0 && a.LocalFileName.Length == 0) continue;
            if (a.LocalFileName.Length > 0 && ManualQueue.IsPresent(downloads, a.LocalFileName, a.Size)) { have += Math.Max(0, a.Size); n++; }
            else get += Math.Max(0, a.Size);
        }
        return (have, get, n);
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
