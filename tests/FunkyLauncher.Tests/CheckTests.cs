// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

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
        T.True("172d an installed modlist keeps its archives folder", !s.FreeDownloads(m) && s.DownloadsDir(m) == da, s.DownloadsDir(m));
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
