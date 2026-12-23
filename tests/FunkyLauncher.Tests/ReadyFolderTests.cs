using System.IO;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>on Funky's PC only. FL_READY251=&lt;the made test folder&gt;: the launcher's whole "Install" of Neon Nights 2.51 run on a
/// second copy of that folder inside the test folder (big files as hard links), compared file by file with the sums of the profile
/// Funky checked (FL_READY251_SUMS). Nothing is downloaded and the game is only read.</summary>
internal static class ReadyFolderTests
{
    public static void Run(string data)
    {
        if (Environment.GetEnvironmentVariable("FL_READY251") is not { Length: > 0 } made || Environment.GetEnvironmentVariable("FL_READY251_SUMS") is not { Length: > 0 } sums)
        { Console.WriteLine("  203: no ready test folder here, skipped"); return; }
        RunAsync(data, made, sums).GetAwaiter().GetResult();
    }

    private static async Task RunAsync(string data, string made, string sums)
    {
        const string id = "neon-nights-251";
        var dir = Path.Combine(data, "ready251"); var mods = Path.Combine(dir, "mods");
        foreach (var f in Directory.EnumerateFiles(Path.Combine(made, "build", "mods"), "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(mods, Path.GetRelativePath(Path.Combine(made, "build", "mods"), f)); Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            if (new FileInfo(f).Length < 1_000_000 || Path.GetExtension(f).ToLowerInvariant() is not (".archive" or ".mp3") || !HardLink.TryCreate(to, f)) File.Copy(f, to);
        }
        var dl = Path.Combine(data, "ready251-dl"); Directory.CreateDirectory(dl);
        foreach (var f in Directory.GetFiles(Path.Combine(made, "downloads"))) File.Copy(f, Path.Combine(dl, Path.GetFileName(f)));
        var m = BuildChoiceTests.CatalogLists().First(x => x.Id == id);
        var s = new Settings(); s.InstallDirs[id] = dir; s.DownloadDirs[id] = dl; s.ModlistLang[id] = "ru";
        T.True("203m the lists of the test data are read", await Addons.EnsureListsAsync(id, CancellationToken.None));
        BeforeInstall.Answer(s, m, full: true); // as the page does: the lists are there, then the player answers about 18+
        // the test has a copy of the game of its own: Mod Organizer must start that one, not Funky's game
        var game = Path.Combine(made, "game"); if (Directory.Exists(game)) T.True("203n the game copy of the test is picked", GameFolders.Pick(m, game));
        Modlist.InstallDirOf = x => s.InstallDir(x);
        Catalog.Mo2 ??= System.Text.Json.JsonSerializer.Deserialize<CatalogFile>(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "catalog2.json")))!.Mo2;
        var r = await NexusInstallService.RunAsync(s, m, new Progress<InstallProgress>(), CancellationToken.None);
        // as the page does after the modlist itself: the Russian pack
        var ru = await AddonService.InstallAsync(s, m, Addons.Russian(id)!, level2: false, new Progress<string>(), CancellationToken.None);
        T.Is("203l the Russian mods: all ready", $"{ru.NeedManual.Count} {string.Join(" | ", ru.Errors)}", "0 ");
        T.Is("203 2.51 from ready folders: the install ends well", $"{r.Outcome} manual={r.Manual} errors={string.Join(" | ", NexusInstallService.LastErrors)}", "Success manual=0 errors=");
        T.Is("203b ...nothing was downloaded", string.Join(" | ", Directory.GetFiles(dl).Select(Path.GetFileName)), string.Join(" | ", Directory.GetFiles(Path.Combine(made, "downloads")).Select(Path.GetFileName)));

        // one script of our settings stands apart for the players: it is on only together with HUD Painter
        static string Key(string rel) => rel.Replace("Neon Nights - Defaults HUD Painter\\", "Neon Nights - Defaults\\");
        // every file of the profile he checked, under the names the launcher gives
        var order = Addons.Order(id)!;
        string Folder(string f) => f == "Neon Nights - Defaults (2.51 19.12)" ? "Neon Nights - Defaults" : order.LatinFolders.TryGetValue(f, out var l) ? l : f;
        var want = File.ReadAllLines(sums).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(';')).Where(c => !c[1].Equals("meta.ini", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(c => Folder(c[0]) + "\\" + c[1], c => c[^1].Trim().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase);
        var have = Directory.EnumerateFiles(mods, "*", SearchOption.AllDirectories).Where(f => !Path.GetFileName(f).Equals("meta.ini", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(f => Key(Path.GetRelativePath(mods, f)), f => f, StringComparer.OrdinalIgnoreCase);
        T.True("203c the profile's files are read from the list", want.Count > 7000);
        // ours on purpose: no backups and debug files, licences and notes of our own added, notes in the code cleaned
        bool Doc(string f) => Path.GetExtension(f).ToLowerInvariant() is ".txt" or ".md";
        bool Left(string f) => f.Contains(".bak_") || f.EndsWith(".pdb") || f == Addons.RuDeltas(id)!.Folder + "\\README.txt";
        T.Is("203d files of the checked profile that are missing", Show(want.Keys.Except(have.Keys, StringComparer.OrdinalIgnoreCase).Where(f => !Left(f))), "");
        T.Is("203e files that the checked profile does not have", Show(have.Keys.Except(want.Keys, StringComparer.OrdinalIgnoreCase).Where(f => !Doc(f))), "");
        var other = want.Where(w => have.TryGetValue(w.Key, out var f) && Sha(f) != w.Value).Select(w => w.Key).ToList();
        var ours = order.OwnFolders.Concat(Addons.All(id).SelectMany(a => a.Mods).Where(x => x.Install.Type == "bundled").Select(x => x.ModFolder)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        T.Is("203f authors' files with other contents", Show(other.Where(f => !ours.Contains(f.Split('\\')[0]))), "");
        // the code itself, without comments: an older copy of our mod had gone to the players
        var checkedMods = Environment.GetEnvironmentVariable("FL_READY251_MODS")!;
        var back = order.LatinFolders.ToDictionary(x => x.Value, x => x.Key, StringComparer.OrdinalIgnoreCase); back["Neon Nights - Defaults"] = "Neon Nights - Defaults (2.51 19.12)";
        string Checked(string f) { var top = f.Split('\\')[0]; return Path.Combine(checkedMods, back.TryGetValue(top, out var was) ? was : top, f[(top.Length + 1)..]); }
        // renamed handlers, the version written in a line, the menu hint of Second Heart
        bool Known(string f) => f.EndsWith("FunkyCrowdLooks.reds") || f.EndsWith("FunkyVoice\\Audioware.reds") || f.EndsWith("FunkySecondHeartText.reds");
        T.Is("203k our mods: the code is the one he checked", Show(other.Where(f => ours.Contains(f.Split('\\')[0]) && !Doc(f) && !Known(f) && Code(have[f]) != Code(Checked(f)))), "");

        // what is on in Mod Organizer, in which order
        var prof = Path.Combine(dir, "profiles", m.Mo2Profile);
        var on = File.ReadAllLines(Path.Combine(prof, "modlist.txt")).Where(l => l.StartsWith('+') || l.StartsWith('-')).ToList();
        T.Is("203g switched off in the profile", Show(on.Where(l => l[0] == '-' && !l.EndsWith("_separator"))), "");
        T.Is("203h the order in the profile is the approved one", string.Join("\n", on.Where(l => !l.EndsWith("_separator")).Select(l => l[1..])) == string.Join("\n", order.Modlist.Where(f => !f.EndsWith("_separator")).Select(Folder)), true);
        T.Is("203i every mod folder is in the order", Show(Directory.GetDirectories(mods).Select(Path.GetFileName).Where(f => !on.Any(l => l[1..].Equals(f, StringComparison.OrdinalIgnoreCase)))!), "");
        if (Directory.Exists(game)) T.Is("203o ...and Mod Organizer starts the game from it", Mo2Profile.GamePath(dir) ?? "", game);
        Console.WriteLine("  203 settings.ini: " + File.ReadAllText(Path.Combine(prof, "settings.ini")).Replace("\r\n", " | "));
        Console.WriteLine("  203 ModOrganizer.ini: " + string.Join(" | ", File.ReadAllLines(Path.Combine(dir, "ModOrganizer.ini")).Where(l => l.Contains("profile", StringComparison.OrdinalIgnoreCase) || l.StartsWith("game"))));
        // the installed folder stays for another look
        if (Environment.GetEnvironmentVariable("FL_READY251_KEEP") is { Length: > 0 } keep && !Directory.Exists(keep)) { Directory.Move(dir, keep); Console.WriteLine("  203 kept: " + keep); }
    }

    private static string Code(string f)
    {
        var t = File.ReadAllText(f).Replace("\r\n", "\n");
        if (Path.GetExtension(f).ToLowerInvariant() is not (".reds" or ".lua")) return t;
        t = System.Text.RegularExpressions.Regex.Replace(t, f.EndsWith(".lua") ? @"(?m)(^|\s)--.*$" : @"(?m)(^|\s)//.*$", "");
        return System.Text.RegularExpressions.Regex.Replace(t, @"\s+", " ").Trim();
    }

    private static string Sha(string f) { using var s = File.OpenRead(f); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)).ToLowerInvariant(); }
    private static string Show(IEnumerable<string> x) { var l = x.ToList(); return l.Count == 0 ? "" : $"{l.Count}: " + string.Join(" | ", l.Take(12)); }
}
