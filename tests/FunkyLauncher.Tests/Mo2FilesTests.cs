// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO.Compression;
using System.Security.Cryptography;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>Mod Organizer unpacked only in part: seen and completed,
/// not "all good". The same for Wabbajack's own folder.</summary>
internal static class Mo2FilesTests
{
    private static readonly string[] Files =
    {
        "ModOrganizer.exe", "uibase.dll", "usvfs_x64.dll", "usvfs_x86.dll", "usvfs_proxy_x64.exe", "usvfs_proxy_x86.exe",
        @"dlls\7z.dll", @"dlls\archive.dll", @"dlls\libbsarch.dll", @"dlls\liblz4.dll", @"dlls\Qt6Core.dll", @"dlls\Qt6Gui.dll", @"dlls\Qt6Network.dll",
        @"dlls\Qt6Widgets.dll", @"dlls\Qt6WebChannel.dll", @"dlls\Qt6WebSockets.dll", @"dlls\Qt6WebEngineCore.dll", @"dlls\Qt6WebEngineWidgets.dll",
        @"platforms\qwindows.dll", @"plugins\game_a.dll", @"dlls\dxcompiler.dll",
    };

    private static string Src(params string[] p) => File.ReadAllText(Path.Combine(new[] { BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher" }.Concat(p).ToArray()));

    public static void Run(string data)
    {
        var was = Catalog.Mo2;
        try { Mo2(Path.Combine(data, "mo2")); Real(Path.Combine(data, "mo2real")); }
        finally { Catalog.Mo2 = was; }
        Wabbajack(AppConfig.DataDir); // the launcher looks in its own data folder (FL_REPEAT gives each round a folder of its own)
    }

    private static bool _offlineDone;

    private static void Mo2(string root)
    {
        var pe = typeof(Mo2Files).Assembly.Location; // a real program file with a version of its own
        var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(pe);
        var src = Path.Combine(root, "src"); var downloads = Path.Combine(root, "downloads");
        Directory.CreateDirectory(downloads);
        void Put(string dir, string f) { var p = Path.Combine(dir, f); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.Copy(pe, p, true); }
        foreach (var f in Files) Put(src, f);
        Directory.CreateDirectory(Path.Combine(src, "translations")); File.WriteAllText(Path.Combine(src, "translations", "ru.qm"), "ru");
        File.WriteAllText(Path.Combine(src, "run.bat"), "theirs");
        var zip = Path.Combine(downloads, "MO2.zip");
        ZipFile.CreateFromDirectory(src, zip);
        Catalog.Mo2 = new Mo2Source { Version = $"{v.FileMajorPart}.{v.FileMinorPart}.{v.FileBuildPart}", Url = "https://127.0.0.1:1/MO2.zip",
            Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(zip))), Size = new FileInfo(zip).Length };
        bool Ensure(string dir) => Mo2Files.EnsureAsync(dir, downloads, _ => { }, CancellationToken.None).GetAwaiter().GetResult();
        void Del(string dir, params string[] fs) { foreach (var f in fs) File.Delete(Path.Combine(dir, f)); }

        var off = Path.Combine(root, "offline");
        foreach (var f in Files.Where(f => f != "uibase.dll")) Put(off, f);
        var offline = _offlineDone ? null : Task.Run(() => Mo2Files.EnsureAsync(off, Path.Combine(root, "none"), _ => { }, CancellationToken.None));
        _offlineDone = true;

        var d = Path.Combine(root, "build"); Directory.CreateDirectory(d);
        T.True("241 an empty folder: just \"not installed\"", Mo2Files.Missing(d).SequenceEqual(new[] { "ModOrganizer.exe" }));
        T.True("241a a first install: laid down whole, nothing left of the unpacking", Ensure(d) && Mo2Files.Missing(d).Count == 0
            && File.Exists(Path.Combine(d, "translations", "ru.qm")) && !Directory.Exists(Path.Combine(d, ".mo2-unpack")));
        T.True("241b whole: not touched again", !Ensure(d));

        // the player's case: broken off after the exe, at "translations"
        File.WriteAllText(Path.Combine(d, "ModOrganizer.ini"), "mine"); File.WriteAllText(Path.Combine(d, "run.bat"), "mine");
        Directory.CreateDirectory(Path.Combine(d, "mods", "A")); File.WriteAllText(Path.Combine(d, "mods", "A", "a.txt"), "mine");
        File.WriteAllText(Path.Combine(d, "plugins", "own.py"), "mine");
        Directory.Delete(Path.Combine(d, "translations"), true);
        Del(d, "uibase.dll", "usvfs_x64.dll", "usvfs_x86.dll", "usvfs_proxy_x64.exe", "usvfs_proxy_x86.exe");
        var gone = Mo2Files.Missing(d);
        T.True("241c the player's case is seen: uibase.dll and usvfs_x64.dll named", gone.Contains("uibase.dll") && gone.Contains("usvfs_x64.dll") && !gone.Contains("ModOrganizer.exe"), string.Join(", ", gone));
        T.Is("241d the line for \"Verify files\" and the report", Mo2Files.Say(gone), "Mod Organizer 2 (uibase.dll, usvfs_x64.dll, usvfs_x86.dll, …)");
        T.True("241e completed from the archive in the downloads folder (no internet), the folder before it too", Ensure(d) && Mo2Files.Missing(d).Count == 0
            && File.Exists(Path.Combine(d, "translations", "ru.qm")));
        T.True("241f nothing of the player's changed: settings, mods, his plugin, a text file of the program",
            new[] { "ModOrganizer.ini", "run.bat", @"mods\A\a.txt", @"plugins\own.py" }.All(f => File.ReadAllText(Path.Combine(d, f)) == "mine"));

        File.WriteAllBytes(Path.Combine(d, "uibase.dll"), File.ReadAllBytes(pe)[..2000]); File.WriteAllText(Path.Combine(d, "dlls", "Qt6Core.dll"), "");
        T.True("241g a file cut short or empty is \"missing\" too, and put back", Mo2Files.Missing(d) is { Count: 2 } && Ensure(d) && Mo2Files.Missing(d).Count == 0);
        Directory.Delete(Path.Combine(d, "plugins"), true);
        T.True("241h no plugins folder: seen and put back", Mo2Files.Missing(d).SequenceEqual(new[] { "plugins" }) && Ensure(d) && File.Exists(Path.Combine(d, "plugins", "game_a.dll")));
        Del(d, @"dlls\dxcompiler.dll"); Directory.Delete(Path.Combine(d, "translations"), true);
        T.True("241i what working installs do without (dxcompiler.dll, translations): no false alarm", Mo2Files.Missing(d).Count == 0 && !Ensure(d));

        // the player's own Mod Organizer of another version
        var ver = Catalog.Mo2.Version; Catalog.Mo2.Version = "9.9.9";
        Del(d, "usvfs_x86.dll", @"dlls\Qt6Core.dll");
        T.True("241j another version: only what every version has is asked of it", Mo2Files.Missing(d).Count == 0);
        Del(d, "uibase.dll");
        T.True("241k ...and without that it is replaced as a whole", Mo2Files.Missing(d).SequenceEqual(new[] { "uibase.dll" }) && Ensure(d)
            && File.ReadAllText(Path.Combine(d, "run.bat")) == "theirs" && File.Exists(Path.Combine(d, "dlls", "Qt6Core.dll")) && File.ReadAllText(Path.Combine(d, "ModOrganizer.ini")) == "mine");
        Catalog.Mo2.Version = ver;

        // broken off in the middle: the exe goes last
        var half = Path.Combine(root, "half"); Directory.CreateDirectory(half);
        var wasTries = SafeFile.MoveTries; SafeFile.MoveTries = 1;
        var broke = false;
        Directory.CreateDirectory(Path.Combine(half, "usvfs_x64.dll")); // stands in the way: this file cannot be moved in
        try { Ensure(half); } catch { broke = true; }
        SafeFile.MoveTries = wasTries;
        T.True("241l broken off in the middle: no ModOrganizer.exe, so not taken for installed", broke && !File.Exists(Path.Combine(half, "ModOrganizer.exe")));
        Directory.Delete(Path.Combine(half, "usvfs_x64.dll"));
        T.True("241m ...and the next try makes it whole", Ensure(half) && Mo2Files.Missing(half).Count == 0);

        // an antivirus beside: its short-lived copies are not moved in; a file it took away is left to the check at the end
        var av = Path.Combine(root, "av"); var avTo = Path.Combine(root, "avto"); Directory.CreateDirectory(avTo);
        Put(av, "ModOrganizer.exe"); Put(av, @"plugins\GAME_A.DLL.A39154E3.FL-NEW.tmp"); Put(av, @"plugins\game_a.dll"); Directory.CreateDirectory(Path.Combine(avTo, "plugins"));
        Mo2Files.Lay(av, avTo, all: true);
        Mo2Files.MoveIn(Path.Combine(av, "taken.dll"), Path.Combine(avTo, "taken.dll"), all: true);
        T.True("241v an antivirus' short-lived copy is not moved in, a file it took away is no crash", File.Exists(Path.Combine(avTo, "plugins", "game_a.dll"))
            && Directory.GetFiles(Path.Combine(avTo, "plugins")).Length == 1 && !File.Exists(Path.Combine(avTo, "taken.dll")));

        // the sentence with one file, with three and with more
        var wasLang = Loc.Lang;
        var say = new[] { "ru", "en" }.SelectMany(l => { Loc.Set(l); return new[] { 1, 3, 5 }.Select(k => Loc.F("mo2.gone", Mo2Files.Names(Files.Skip(1).Take(k).ToList())).Split('.' + " ")[0]); }).ToList();
        Loc.Set(wasLang);
        T.Is("241u the names in the sentence", string.Join(" | ", say), "Mod Organizer 2: после распаковки нет uibase.dll | Mod Organizer 2: после распаковки нет uibase.dll, usvfs_x64.dll, usvfs_x86.dll"
            + " | Mod Organizer 2: после распаковки нет uibase.dll, usvfs_x64.dll, usvfs_x86.dll и ещё 2 | Mod Organizer 2: uibase.dll missing after unpacking"
            + " | Mod Organizer 2: uibase.dll, usvfs_x64.dll, usvfs_x86.dll missing after unpacking | Mod Organizer 2: uibase.dll, usvfs_x64.dll, usvfs_x86.dll and 2 more missing after unpacking");

        // no archive, no internet (all six tries with their pauses, about a minute and a half, beside the rest; once with FL_REPEAT)
        if (offline != null)
        {
            Exception? net = null; try { offline.GetAwaiter().GetResult(); } catch (Exception ex) { net = ex; }
            T.True("241n no archive and no internet: an error, the rest left as it was", net?.Data.Contains(Mo2Files.NoDownload) == true && Mo2Files.Missing(off).SequenceEqual(new[] { "uibase.dll" }), net?.Message ?? "");
        }
        Del(d, "uibase.dll");

        // all modlists on Mod Organizer: "Verify files" says it
        var wasItems = Catalog.Items.ToList();
        Catalog.SetForTests(BuildChoiceTests.CatalogLists());
        var said = Catalog.Items.Where(m => m.Installer != "gta" && Mo2Profile.IsNexusList(m)).Select(m =>
        {
            var s = new Settings(); s.InstallDirs[m.Id] = d; s.InstalledVersions[m.Id] = m.Version;
            var bad = NexusInstallService.Verify(s, m).Missing.Contains("Mod Organizer 2 (uibase.dll)");
            Ensure(d);
            var good = !NexusInstallService.Verify(s, m).Missing.Any(x => x.StartsWith("Mod Organizer 2", StringComparison.Ordinal));
            Del(d, "uibase.dll");
            return (m.Id, Ok: bad && good);
        }).ToList();
        Catalog.SetForTests(wasItems);
        T.True("241o \"Verify files\" names it for every modlist on Mod Organizer, and not once it is whole", said.Count >= 4 && said.All(x => x.Ok), string.Join(", ", said));
        var lib = Src("Views", "LibraryView.xaml.cs");
        T.True("241p looked at before PLAY and before Mod Organizer's window", System.Text.RegularExpressions.Regex.Matches(lib, @"if \(!await Mo2WholeAsync\(s, m\)\) return;").Count == 2
            && lib.IndexOf("Mo2WholeAsync(s, m)", StringComparison.Ordinal) < lib.IndexOf("PlayService.Play(s, m, profile)", StringComparison.Ordinal));
    }

    /// <summary>The official archive and copies of real folders' file lists (read only), only where this PC has them.</summary>
    private static void Real(string root)
    {
        // FL_MO2_DIRS: folders of working modlists, "a;b"
        foreach (var b in (Environment.GetEnvironmentVariable("FL_MO2_DIRS") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Where(Directory.Exists))
            T.True($"241q {Path.GetFileName(b)}: a working Mod Organizer, no false alarm", Mo2Files.Missing(b).Count == 0, string.Join(", ", Mo2Files.Missing(b)));
        var archive = Environment.GetEnvironmentVariable("FL_MO2_ARCHIVE") ?? "";
        if (!File.Exists(archive)) return;
        Catalog.Mo2 = new Mo2Source { Version = "2.5.2", Url = "https://127.0.0.1:1/" + Path.GetFileName(archive), Sha256 = "e6376efd87fd5ddd95aee959405e8f067afa526ea6c2c0c5aa03c5108bf4a815" };
        var d = Path.Combine(root, "b"); var dl = Path.Combine(root, "dl"); Directory.CreateDirectory(d); Directory.CreateDirectory(dl);
        File.Copy(archive, Path.Combine(dl, Path.GetFileName(archive)));
        void Ensure() => Mo2Files.EnsureAsync(d, dl, _ => { }, CancellationToken.None).GetAwaiter().GetResult();
        int Count() => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Count();
        Ensure();
        T.Is("241r the real 2.5.2 laid down: all its files", Count(), 1626);
        foreach (var f in new[] { "uibase.dll", "usvfs_x64.dll", "usvfs_x86.dll", "usvfs_proxy_x64.exe", "usvfs_proxy_x86.exe" }) File.Delete(Path.Combine(d, f));
        foreach (var f in new[] { "translations", "tutorials" }) Directory.Delete(Path.Combine(d, f), true);
        T.True("241s the player's state made on it: seen", Mo2Files.Missing(d).Count == 5, string.Join(", ", Mo2Files.Missing(d)));
        Ensure();
        T.Is("241t ...and all files are back", Count(), 1626);
    }

    private static void Wabbajack(string data)
    {
        var root = Path.Combine(data, "Wabbajack");
        var aside = root + ".tests-aside";
        if (Directory.Exists(root)) Directory.Move(root, aside);
        try
        {
            var dir = Path.Combine(root, "4.3.2.2");
            Directory.CreateDirectory(Path.Combine(dir, "cli")); File.WriteAllText(Path.Combine(dir, "cli", "wabbajack-cli.exe"), "x"); File.WriteAllText(Path.Combine(dir, "Wabbajack.exe"), "x");
            bool Found() => WabbajackService.FindCli()?.StartsWith(root, StringComparison.OrdinalIgnoreCase) == true;
            T.True("242 Wabbajack put in by an older launcher (no mark, no zip): used as before", Found());
            var zip = Path.Combine(root, "4.3.2.2.zip");
            var src = Path.Combine(data, "wj-src"); Directory.CreateDirectory(Path.Combine(src, "cli"));
            File.WriteAllText(Path.Combine(src, "cli", "wabbajack-cli.exe"), "new"); File.WriteAllText(Path.Combine(src, "Wabbajack.exe"), "new");
            ZipFile.CreateFromDirectory(src, zip);
            T.True("242a its zip still beside it: the unpacking was broken off, not taken as ready", !Found());
            File.Delete(Path.Combine(dir, "Wabbajack.exe"));
            WabbajackService.PutIn(zip, dir);
            T.True("242b put in again: whole, the zip gone, nothing left of the unpacking", Found() && File.ReadAllText(Path.Combine(dir, "Wabbajack.exe")) == "new" && !File.Exists(zip)
                && !Directory.Exists(Path.Combine(data, "Wabbajack-unpack")));
            File.WriteAllText(zip, "left");
            T.True("242c whole, and only the zip could not be deleted: ready", Found());
            File.Delete(zip); File.WriteAllText(zip, "not a zip");
            var broke = false; try { WabbajackService.PutIn(zip, dir); } catch { broke = true; }
            T.True("242d a broken zip: an error, the working folder stays", broke && Found() && File.Exists(Path.Combine(dir, "Wabbajack.exe")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (Directory.Exists(aside)) Directory.Move(aside, root);
        }
    }
}
