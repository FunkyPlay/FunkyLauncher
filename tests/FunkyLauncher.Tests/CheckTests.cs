// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

using CheckState = FunkyLauncher.Services.CheckState;

namespace FunkyLauncher.Tests;

/// <summary>Stage 1: the checks before "Install" and the texts they need.</summary>
public static class CheckTests
{
    /// <summary>Every text the stage 1 code uses exists in both languages, the English one without Russian letters.</summary>
    private static readonly string[] Keys =
    {
        "addon.err.gone", "addon.err.expired", "addon.err.limit", "inst.login.expired", "inst.limit",
        "nexus.check.expired", "nexus.check.expired.title", "nexus.check.expired.text",
        "nexus.reach.running", "nexus.reach.no", "nexus.reach.title", "nexus.reach.text", "nexus.reach.again", "nexus.reach.go",
        "check.write.modlist", "check.write.downloads", "check.write.game", "check.write.no", "check.write.hint",
        "check.write.game.warn", "check.write.game.warn.hint", "check.write.game.hint",
        "check.downloads.bad", "check.downloads.bad.hint", "check.downloads.chars", "check.downloads.chars.hint",
        "check.fat32", "check.fat32.hint", "check.mo2.open", "check.mo2.open.hint", "check.short.mo2",
        "check.admin", "check.admin.hint", "update.installing",
        "manual.denied", "manual.denied.again", "manual.disk.full",
    };

    public static void Run(string data)
    {
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            foreach (var k in Keys)
            {
                var t = Loc.T(k);
                T.True($"text {lang} {k}", t != k && (lang == "ru" || !t.Any(c => c is >= 'А' and <= 'я' or 'ё' or 'Ё')), t);
            }
        }
        Loc.Set("ru");
        Reach();
        Write(data);
        GameFolder(data);
        Disk(data);
        Follow(data);
    }

    /// <summary>Item 3: any answer of the server counts; no answer is said at once (here: a local port, no network).</summary>
    private static void Reach()
    {
        var old = PreInstall.NexusUrl;
        PreInstall.NexusTimeout = TimeSpan.FromSeconds(3);
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        var serve = Task.Run(async () =>
        {
            for (var i = 0; i < 2; i++)
            {
                using var c = await l.AcceptTcpClientAsync();
                var st = c.GetStream();
                var buf = new byte[4096];
                await st.ReadAsync(buf);
                var answer = "HTTP/1.1 401 Unauthorized\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray();
                await st.WriteAsync(answer);
            }
        });
        try
        {
            PreInstall.NexusUrl = $"http://127.0.0.1:{port}/";
            T.True("33 Nexus answers 401 without a key -> reachable", PreInstall.NexusReachableAsync(CancellationToken.None).GetAwaiter().GetResult());
            l.Stop();
            var t0 = DateTime.UtcNow;
            T.True("34 nothing on the port -> not reachable", !PreInstall.NexusReachableAsync(CancellationToken.None).GetAwaiter().GetResult());
            T.True("35 ... and said within seconds", DateTime.UtcNow - t0 < TimeSpan.FromSeconds(10), $"{(DateTime.UtcNow - t0).TotalSeconds:0.0} s");
        }
        finally { l.Stop(); PreInstall.NexusUrl = old; }
    }

    /// <summary>Item 4: the test file — written and gone, nothing created; a folder without write rights is caught.</summary>
    private static void Write(string data)
    {
        var dir = Path.Combine(data, "write");
        Directory.CreateDirectory(dir);
        T.Is("36 writable folder", PreInstall.CannotWrite(dir), null, Directory.GetFiles(dir).Length == 0);
        var deep = Path.Combine(dir, "not", "yet");
        T.Is("37 folder not there yet: its parent is tested, nothing created", PreInstall.CannotWrite(deep), null, !Directory.Exists(Path.Combine(dir, "not")));
        var locked = Path.Combine(data, "locked");
        Directory.CreateDirectory(locked);
        var me = WindowsIdentity.GetCurrent().User!;
        var rule = new FileSystemAccessRule(me, FileSystemRights.WriteData | FileSystemRights.CreateFiles, AccessControlType.Deny);
        var info = new DirectoryInfo(locked);
        var acl = info.GetAccessControl();
        acl.AddAccessRule(rule);
        info.SetAccessControl(acl);
        try { T.True("38 no write rights -> the reason", PreInstall.CannotWrite(locked) is { Length: > 0 }, PreInstall.CannotWrite(locked) ?? "null"); }
        finally { acl.RemoveAccessRule(rule); info.SetAccessControl(acl); }
        // (a player's report): files may be written, new folders may not: "downloads" could not be made there
        var half = Path.Combine(dir, "no-new-folders"); Directory.CreateDirectory(half);
        var noDirs = new FileSystemAccessRule(me, FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var hi = new DirectoryInfo(half); var ha = hi.GetAccessControl(); ha.AddAccessRule(noDirs); hi.SetAccessControl(ha);
        try { T.True("38a files yes, new folders no -> the reason, nothing left behind", PreInstall.CannotWrite(half) is { Length: > 0 } && Directory.GetFileSystemEntries(half).Length == 0); }
        finally { ha.RemoveAccessRule(noDirs); hi.SetAccessControl(ha); }
    }

    /// <summary>A game folder without write rights: stops the install only when a file the modlist wants there is missing or differs,
    /// or the newest list takes another file of that mod.</summary>
    private static void GameFolder(string data)
    {
        // the lists as the launcher downloads them; taken out again, the other tests bring their own
        Directory.CreateDirectory(OnlineData.AddonsCache);
        var put = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), "*-main.json"))
        {
            var to = Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f));
            if (!File.Exists(to)) { File.Copy(f, to); put.Add(to); }
        }
        try { GameFolderCases(data); }
        finally { foreach (var f in put) File.Delete(f); }
    }

    private static void GameFolderCases(string data)
    {
        var m = BuildChoiceTests.CatalogLists().First(x => x.Id == "fallout4");
        var root = Path.Combine(data, "nowrite"); var dir = Path.Combine(root, "modlist"); var game = Path.Combine(root, "game");
        var mod = Addons.Newest(m.Id, "main")!.Mods.First(x => x.ModFolder == "F4SE Scripts");
        var f4se = Path.Combine(dir, "mods", mod.ModFolder); var meta = Path.Combine(f4se, "meta.ini");
        Directory.CreateDirectory(f4se); Directory.CreateDirectory(game);
        void Meta(long id) => File.WriteAllText(meta, $"[General]\n[installedFiles]\n1\\fileid={id}\n");
        void Both() { foreach (var l in m.GameLoaders) foreach (var d in new[] { f4se, game }) File.WriteAllText(Path.Combine(d, l.Path), "right " + l.Path); }
        var s = new Settings(); s.InstallDirs[m.Id] = dir;
        CheckItem Say(string d, bool isGame) => SystemCheck.NoWrite(s, m, d, Loc.T(isGame ? "check.write.game" : "check.write.downloads"), "why", isGame);
        Both(); Meta(mod.Nexus.FileId);
        T.True("39 all the files are there and right: a warning, the install goes on", Say(game, true) is { State: CheckState.Warning, Short: null } w && w.Title == Loc.T("check.write.game.warn") && w.Hint!.Contains(game));
        T.True("39a the archives folder: an error as before", Say(game, false) is { State: CheckState.Error });
        var last = Path.Combine(game, m.GameLoaders[^1].Path);
        File.WriteAllText(last, "other");
        T.True("39b one file differs by content: stopped, with what to do", Say(game, true) is { State: CheckState.Error, Short: not null } e && e.Hint == Loc.F("check.write.game.hint", game));
        File.Delete(last);
        T.True("39c one file is missing: stopped", Say(game, true).State == CheckState.Error);
        Both(); Meta(mod.Nexus.FileId + 1);
        T.True("39d the new version takes another file of the mod: stopped", Say(game, true).State == CheckState.Error);
        File.Delete(meta);
        T.True("39e it is not known which file is installed: stopped", Say(game, true).State == CheckState.Error);
        Meta(mod.Nexus.FileId);
        // "Funky's build" started beside the player's old one and paused: its folder has no mods yet
        s.InstallDirs[m.Id] = Path.Combine(root, "beside");
        T.True("39f nothing installed there: stopped", Say(game, true).State == CheckState.Error);
        s.BuildDirs[m.Id] = new() { ["current"] = dir };
        T.True("39g a build started beside the old one: compared with the old one", Say(game, true).State == CheckState.Warning);
        foreach (var x in BuildChoiceTests.CatalogLists().Where(x => x.GameLoaders.Count > 0 && x.IsReleased))
        {
            var list = Mo2Profile.IsNexusList(x) ? Addons.Newest(x.Id, "main") : null;
            if (Mo2Profile.IsNexusList(x))
                T.True($"39h {x.Id}: every such file has its mod in the newest list", list != null && x.GameLoaders.All(l => list.Mods.Any(y => y.ModFolder.StartsWith(l.Mod, StringComparison.OrdinalIgnoreCase))));
        }
        // the whole check on a real folder without rights
        var info = new DirectoryInfo(game); var acl = info.GetAccessControl();
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.WriteData | FileSystemRights.CreateFiles, AccessControlType.Deny);
        acl.AddAccessRule(rule); info.SetAccessControl(acl);
        try { T.True("39i Windows refuses the folder: the files in it are still read and compared", PreInstall.CannotWrite(game) != null && GameLoaders.AllInPlace(s, m, game)); }
        finally { acl.RemoveAccessRule(rule); info.SetAccessControl(acl); }
    }

    /// <summary>(support's player): the archives follow a changed modlist folder while nothing is installed.</summary>
    private static void Follow(string data)
    {
        string a = Path.Combine(data, "follow-a"), b = Path.Combine(data, "follow-b"), da = Path.Combine(a, "downloads"), db = Path.Combine(b, "downloads");
        var m = new Modlist { Id = "test-follow", Game = "Fallout 4", DefaultInstallDir = a };
        Settings Started() { var x = new Settings(); x.DownloadDirs[m.Id] = da; return x; }
        Directory.CreateDirectory(da);
        File.WriteAllBytes(Path.Combine(da, "Mod.Organizer-2.5.2.7z"), new byte[] { 1 });
        var s = Started();
        T.True("172a the same folder: nothing changes", !s.FreeDownloads(m) && s.DownloadsDir(m) == da, s.DownloadsDir(m));
        s.SetInstallDir(m, b);
        T.True("172b another folder, only Mod Organizer in the old one: the archives go with it", s.FreeDownloads(m) && s.DownloadsDir(m) == db, s.DownloadsDir(m));
        // 210: Mod Organizer's whole archive is not downloaded a second time
        var mo2 = Catalog.Mo2;
        try
        {
            Catalog.Mo2 = new Mo2Source { Url = "https://example.test/Mod.Organizer-2.5.2.7z", Sha256 = "x", Size = 3 };
            T.True("210 an unfinished Mod Organizer archive is not taken along", !File.Exists(Path.Combine(db, "Mod.Organizer-2.5.2.7z")));
            s = Started(); s.SetInstallDir(m, b); s.FreeDownloads(m);
            T.True("210b of another size: still not taken", !File.Exists(Path.Combine(db, "Mod.Organizer-2.5.2.7z")));
            File.WriteAllBytes(Path.Combine(da, "Mod.Organizer-2.5.2.7z"), new byte[] { 1, 2, 3 });
            s = Started(); s.SetInstallDir(m, b);
            T.True("210c whole: in the new folder too, the old one keeps it", s.FreeDownloads(m) && File.ReadAllBytes(Path.Combine(db, "Mod.Organizer-2.5.2.7z")).Length == 3
                && File.Exists(Path.Combine(da, "Mod.Organizer-2.5.2.7z")) && s.DownloadsDir(m) == db);
        }
        finally { Catalog.Mo2 = mo2; }
        File.WriteAllBytes(Path.Combine(da, "mod.7z"), new byte[] { 1 });
        s = Started(); s.SetInstallDir(m, b);
        T.True("172c archives already downloaded: they stay and are used", !s.FreeDownloads(m) && s.DownloadsDir(m) == da, s.DownloadsDir(m));
        File.Delete(Path.Combine(da, "mod.7z"));
        s = Started(); s.InstalledVersions[m.Id] = "1.0"; s.SetInstallDir(m, b);
        T.True("172d a build whose folder is gone (only the old record left, support #1137): its archives folder is let go", s.FreeDownloads(m) && s.DownloadsDir(m) == db, s.DownloadsDir(m));
        Directory.CreateDirectory(b);
        foreach (var f in new[] { "ModOrganizer.exe", Settings.MarkerName }) File.WriteAllText(Path.Combine(b, f), "{}");
        s = Started(); s.InstalledVersions[m.Id] = "1.0"; s.SetInstallDir(m, b);
        T.True("172i a build installed in the folder keeps its archives folder", !s.FreeDownloads(m) && s.DownloadsDir(m) == da, s.DownloadsDir(m));
        foreach (var f in new[] { "ModOrganizer.exe", Settings.MarkerName }) File.Delete(Path.Combine(b, f));
        // (support #1145): a report whose upload broke goes again with every log cut to its last 32 KB
        {
            var zip = new MemoryStream();
            using (var z = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                var rnd = new Random(7); var big = new byte[200 * 1024]; rnd.NextBytes(big);
                using (var o = z.CreateEntry("launcher.log").Open()) o.Write(big);
                using (var o = z.CreateEntry("summary.txt").Open()) o.Write(new byte[] { 65, 66, 67 });
            }
            var full = zip.ToArray();
            var small = Services.SupportChat.SmallerReport(full, 32 * 1024);
            using var back = new System.IO.Compression.ZipArchive(new MemoryStream(small));
            T.True("172j a 200 KB log in a report is cut to its last 32 KB, the small file stays whole", small.Length < 60 * 1024 && back.GetEntry("summary.txt")!.Length == 3
                && back.GetEntry("launcher.log")!.Length is > 32 * 1024 and < 33 * 1024, small.Length.ToString());
            T.True("172j by default (256 KB) the same report is left as it is", Services.SupportChat.SmallerReport(full).Length == full.Length);
            // only a log is cut to its end: the mod list and the settings are read from their start
            var zip2 = new MemoryStream();
            using (var z = new System.IO.Compression.ZipArchive(zip2, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                var rnd = new Random(8); var big = new byte[200 * 1024]; rnd.NextBytes(big);
                foreach (var n in new[] { "mods.txt", "launcher/settings.json", "mo2/usvfs.log" }) using (var o = z.CreateEntry(n).Open()) o.Write(big);
            }
            using var back2 = new System.IO.Compression.ZipArchive(new MemoryStream(Services.SupportChat.SmallerReport(zip2.ToArray(), 32 * 1024)));
            T.True("172k the mod list and the settings of a report stay whole, its logs are cut", back2.GetEntry("mods.txt")!.Length == 200 * 1024
                && back2.GetEntry("launcher/settings.json")!.Length == 200 * 1024 && back2.GetEntry("mo2/usvfs.log")!.Length < 33 * 1024);
            T.True("172l only the launcher's own report is ever cut, never a zip of the player's", Services.SupportChat.IsReport("FunkyLauncher-report-20261224-2210.zip")
                && !Services.SupportChat.IsReport("my saves.zip") && !Services.SupportChat.IsReport("FunkyLauncher-report.txt"));
            T.True("172m a dropped or pasted file: the same kinds as the file dialog takes", new[] { "a.png", "b.JPG", "c.jpeg", "d.zip" }.All(Views.SupportChatWindow.Accepted)
                && !new[] { "launcher.log", "notes.txt", "x.7z", "clip.mp4", "noext" }.Any(Views.SupportChatWindow.Accepted)
                && Loc.T("chat.err.kind") != "chat.err.kind");
            var noted = Core.PublicData.Scrub("{\"mods\":[{\"id\":\"a\",\"hold\":{\"status\":\"linkOnly\",\"reason\":\"letter sent\"},\"hiddenWhy\":\"x\",\"loadNote\":\"y\",\"reason\":\"stays\"}]}");
            T.True("172n our notes of a held or hidden mod never reach a player's PC, what the launcher reads stays",
                !noted.Contains("letter sent") && !noted.Contains("hiddenWhy") && !noted.Contains("loadNote") && noted.Contains("linkOnly") && noted.Contains("stays"), noted);
        }
        s = Started(); s.SetInstallDir(m, " \"%USERPROFILE%\\follow\" ");
        T.Is("172e a typed path with a variable and quotes", s.InstallDir(m), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "follow"));
        T.Is("172g what is about saving the file and what is the network", string.Join(",", new[] { "FileAccessDenied", "FileFailed", "FileNoSpace", "FileMalicious", "NetworkFailed", "ServerFailed" }
            .Select(r => Views.ManualDownloadWindow.DiskKind(Enum.Parse<Microsoft.Web.WebView2.Core.CoreWebView2DownloadInterruptReason>(r)))), "denied,denied,full,blocked,,");
        foreach (var g in new[] { "ru", "en" }) { Loc.Set(g); T.True($"172h {g}: a refused file is not called a broken connection", new[] { "manual.denied", "manual.denied.again", "manual.disk.full" }.All(k => !Loc.T(k).Contains("Nexus") && !Loc.T(k).Contains("может быть сеть") && !Loc.T(k).Contains("may be your network"))); }
        Loc.Set("ru");
        string own = Path.Combine(data, "follow-own.7z"), to = Path.Combine(db, "06", "x.7z");
        File.WriteAllBytes(own, new byte[] { 1, 2 });
        T.True("172g \"Tired? Close the window\" is not shown while a file is being saved", Views.ManualDownloadWindow.TiredShown(false, false) && !Views.ManualDownloadWindow.TiredShown(true, false) && !Views.ManualDownloadWindow.TiredShown(false, true));
        T.True("172f the launcher moves a file the browser could not save", Views.ManualDownloadWindow.MoveIn(own, to).GetAwaiter().GetResult() == null && File.Exists(to) && !File.Exists(own));
    }

    /// <summary>Item 6: an update counts the changed mods too (their old copy stays for the rollback).</summary>
    private static void Disk(string data)
    {
        const long Gb = 1L << 30;
        var install = Path.Combine(data, "modlist");
        var mods = Path.Combine(install, "mods");
        var m = new Modlist { Id = "test-disk", Game = "Cyberpunk 2077", DefaultInstallDir = install };
        var s = new Settings();
        s.DownloadDirs[m.Id] = Path.Combine(install, "downloads");
        AddonMod Mod(string folder, long fileId) => new()
        {
            ModFolder = folder,
            Nexus = new AddonNexus { Game = "cyberpunk2077", ModId = 1, FileId = fileId },
            Archive = new AddonArchive { LocalFileName = folder + ".zip", Size = Gb },
        };
        void Installed(string folder, long fileId)
        {
            Directory.CreateDirectory(Path.Combine(mods, folder));
            File.WriteAllText(Path.Combine(mods, folder, "meta.ini"), $"[General]\r\n1\\fileid={fileId}\r\n");
        }
        Installed("changed", 5);  // the list now has file 6: an update
        Installed("same", 7);     // current: nothing to do
        var pack = new AddonFile { ModlistId = m.Id, AddonId = "main", Mods = new() { Mod("changed", 6), Mod("same", 7), Mod("new", 8) } };
        var need = DiskSpace.Needs(s, m, new[] { pack }, update: true).Values.Sum();
        // changed + new: 2 archives (2 GB) and 2 unpacked mods (2 x 1.5 GB); the current one not at all
        T.Is("39 update: changed and new mods counted, the current one not (GB x10)", need * 10 / Gb, 50);
    }
}
