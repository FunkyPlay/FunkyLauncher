using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>what each modlist downloads and takes on the disk, counted by the launcher's own DiskSpace.Needs
/// (the same numbers the space check uses): per version, with and without 18+, with and without the Russian voice.
/// FL_ONLY=sizes, prints a table, checks nothing.</summary>
internal static class SizesReport
{
    public static void Run(string data)
    {
        var copied = new List<string>();
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), "*.json"))
        {
            var to = Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f));
            if (File.Exists(to)) continue;
            File.Copy(f, to); copied.Add(to);
        }
        try
        {
            const double Gb = 1L << 30;
            foreach (var m in BuildChoiceTests.CatalogLists().Where(x => Addons.Base(x.Id) != null))
            {
                // each pack alone, through the launcher's own filter (switched-off mods, 18+ answer, expansions all there)
                var packs = new List<(string Name, AddonFile Pack)> { ("main", Addons.Base(m.Id)!) };
                if (Addons.Russian(m.Id) is { } ru) packs.Add(("ru", ru));
                packs.AddRange(Addons.Extras(m.Id).Select(x => (x.Kind, x.Pack)));
                if (Addons.Adult(m.Id) is { } ad) packs.Add(("adult", ad));
                foreach (var with18 in new[] { true, false })
                {
                    var s = new Settings { AdultAnswer = with18 ? "all" : "none" };
                    s.ModlistLang[m.Id] = "ru";
                    s.SetInstallDir(m, @"X:\fl-sizes\" + m.Id);
                    s.DownloadDirs[m.Id] = @"Y:\fl-sizes\" + m.Id;
                    foreach (var (name, pack) in packs)
                    {
                        s.Addons[pack.AddonId] = new AddonPrefs { On = true };
                        var need = DiskSpace.Needs(s, m, new[] { pack });
                        var dl = need.GetValueOrDefault(@"Y:\") / Gb;
                        var unp = need.GetValueOrDefault(@"X:\") / Gb;
                        var all = pack.Mods.Sum(x => (x.Archives.Count > 0 ? x.Archives : new List<AddonArchive> { x.Archive }).Sum(a => Math.Max(0, a.Size))) / Gb;
                        var unknown = pack.Mods.Count(x => (x.Archives.Count > 0 ? x.Archives : new List<AddonArchive> { x.Archive }).All(a => a.Size <= 0));
                        Console.WriteLine($"SIZE|{m.Id}|{name}|18+={(with18 ? "yes" : "no")}|download={dl:0.00}|unpacked~={unp:0.00}|mods={pack.Mods.Count}|allArchives={all:0.00}|noSize={unknown}");
                    }
                }
                // the whole "Funky's modlist" of a new player, in Russian and in English
                foreach (var l in new[] { "ru", "en" })
                {
                    var s2 = new Settings { AdultAnswer = "full" }; s2.ModlistLang[m.Id] = l;
                    s2.SetInstallDir(m, @"X:\fl-sizes\" + m.Id); s2.DownloadDirs[m.Id] = @"Y:\fl-sizes\" + m.Id;
                    ModChoices.SyncPacks(s2, m);
                    var need = DiskSpace.Needs(s2, m);
                    Console.WriteLine($"ALL|{m.Id}|{l}|download={need.GetValueOrDefault(@"Y:\") / Gb:0.0}|unpacked~={need.GetValueOrDefault(@"X:\") / Gb:0.0}");
                }
                Console.WriteLine($"CAT|{m.Id}|sizeGb={m.SizeGb}|sizesGb={string.Join("/", m.SizesGb)}");
            }
        }
        finally { foreach (var f in copied) File.Delete(f); }
    }
}
