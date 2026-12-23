// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>the Runner Nights test wrote over AutoSave-4, 5 and 6 in the usual save folder. A profile with saves of
/// its own gets a copy of every usual save before the start, then MO2 keeps all the writing in the profile.</summary>
internal static class ProfileSavesTests
{
    public static void Run(string data)
    {
        var root = Path.Combine(data, "ownsaves");
        if (Directory.Exists(root)) FunkyLauncher.Tests.Held.DeleteDir(root, true);
        var usual = Path.Combine(root, "usual"); var inst = Path.Combine(root, "inst"); var prof = Path.Combine(inst, "profiles", "P");
        void Put(string dir, string rel, string text) { var f = Path.Combine(dir, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); }
        string All(string dir) => Directory.Exists(dir) ? string.Join(", ", Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/') + "=" + File.ReadAllText(f))) : "";
        void Local(bool on) => Put(prof, "settings.ini", $"[General]\r\nLocalSaves={(on ? "true" : "false")}\r\n");
        var wasDir = Modlist.InstallDirOf;
        try
        {
            var m = new Modlist { Id = "own-saves", Mo2Profile = "P", Mo2LocalSaves = false, SaveFolder = usual, GameExe = "x.exe" };
            var s = new Settings(); s.SetInstallDir(m, inst);
            Modlist.InstallDirOf = x => s.InstallDir(x);
            Put(usual, @"AutoSave-4\sav.dat", "his4"); Put(usual, @"ManualSave-7\sav.dat", "his7"); Put(usual, "user.gls", "his");
            var stamp = new DateTime(2026, 12, 19, 2, 27, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(Path.Combine(usual, @"AutoSave-4\sav.dat"), stamp);
            var before = All(usual);

            Local(false);
            T.Is("218 the profile has no saves of its own: nothing is copied", ProfileSaves.Fill(s, m), 0);
            T.Is("218a ... and the saves are in the usual folder", m.ResolveSaveFolder(), usual);

            Local(true);
            var own = ProfileSaves.Dir(inst, "P");
            Directory.CreateDirectory(own);
            T.Is("218b own saves, none yet: the usual folder is still shown", m.ResolveSaveFolder(), usual);
            Put(own, @"AutoSave-4\sav.dat", "test4"); // the modlist has its own AutoSave-4 already
            T.Is("218c only what is missing is copied", ProfileSaves.Fill(s, m), 2);
            T.Is("218d the profile's own save is not overwritten", All(own), "AutoSave-4/sav.dat=test4, ManualSave-7/sav.dat=his7, user.gls=his");
            T.Is("218e the usual folder is not changed", All(usual) + File.GetLastWriteTimeUtc(Path.Combine(usual, @"AutoSave-4\sav.dat")).Ticks, before + stamp.Ticks);
            T.Is("218f a second start copies nothing", ProfileSaves.Fill(s, m), 0);
            T.Is("218g backups and \"My saves\" now work with the profile's saves", m.ResolveSaveFolder(), own);
            Put(own, "user.gls", "changed");
            T.Is("218h a copy, not a link: writing in the profile does not reach the usual file", File.ReadAllText(Path.Combine(usual, "user.gls")), "his");
            Put(usual, @"AutoSave-9\sav.dat", "new9");
            T.Is("218i a new usual save is added at the next start", ProfileSaves.Fill(s, m) + "|" + File.ReadAllText(Path.Combine(own, @"AutoSave-9\sav.dat")), "1|new9");

            Put(Path.Combine(inst, "profiles", "Q"), "settings.ini", "[General]\r\nLocalSaves=true\r\n");
            T.Is("218j another profile started: its own folder is filled", ProfileSaves.Fill(s, m, "Q") + "|" + Directory.Exists(ProfileSaves.Dir(inst, "Q")), "4|True");

            // Runner Nights keeps its own saves. The real catalog entry and our real files, the player has saves of 2.50
            var root251 = BuildChoiceTests.RepoRoot(); var inst251 = Path.Combine(root, "runner"); var usual251 = Path.Combine(root, "usual251");
            var rn = BuildChoiceTests.CatalogLists().First(x => x.Id == "neon-nights-251"); var nn = BuildChoiceTests.CatalogLists().First(x => x.Id == "neon-nights");
            rn.SaveFolder = nn.SaveFolder = usual251; s.SetInstallDir(rn, inst251); s.SetInstallDir(nn, Path.Combine(root, "neon"));
            Put(usual251, @"AutoSave-4\sav.dat", "250"); Put(usual251, @"ManualSave-1\sav.dat", "250");
            var usualBefore = All(usual251);
            var errs = new List<string>();
            var wasLocal = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL");
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL", root251);
            try { NexusInstallService.ApplyOwnFiles(inst251, System.Text.Json.JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(Path.Combine(root251, "data", "addons", "neon-nights-251-order.json")))!, errs); }
            finally { Environment.SetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL", wasLocal); }
            T.True("220 Runner Nights: our files give the profile saves of its own", ProfileSaves.On(inst251, rn.Mo2Profile), string.Join("; ", errs));
            T.Is("220a the first start: every save of 2.50 is in Runner Nights too", ProfileSaves.Fill(s, rn) + "|" + All(ProfileSaves.Dir(inst251, rn.Mo2Profile)), "2|" + usualBefore);
            Put(ProfileSaves.Dir(inst251, rn.Mo2Profile), @"AutoSave-4\sav.dat", "251");
            T.Is("220b an autosave of 2.51 leaves the one of 2.50 alone", ProfileSaves.Fill(s, rn) + "|" + All(usual251), "0|" + usualBefore);
            T.Is("220c Neon Nights still has its saves in the usual folder", nn.ResolveSaveFolder(), usual251);
            T.Is("220d backups of Runner Nights take its own saves", rn.ResolveSaveFolder(), ProfileSaves.Dir(inst251, rn.Mo2Profile));

            T.Is("221 a file that is here to the last byte waits ten minutes, a silent half one a minute",
                Views.ManualDownloadWindow.QuietSeconds(100, 100) + "|" + Views.ManualDownloadWindow.QuietSeconds(50, 100) + "|" + Views.ManualDownloadWindow.QuietSeconds(50, 0), "600|60|60");

            File.Delete(Path.Combine(own, "user.gls"));
            using (new FileStream(Path.Combine(usual, "user.gls"), FileMode.Open, FileAccess.Read, FileShare.None))
                T.True("218k a file that cannot be copied: an error, so the game is not started", Throws(() => ProfileSaves.Fill(s, m)));

            var bethesda = new Modlist { Id = "own-saves-b", Mo2Profile = "P", SaveFolder = @"{InstallDir}\profiles\P\saves", GameExe = "x.exe" };
            s.SetInstallDir(bethesda, inst);
            T.Is("218l Starfield and Fallout 4 (an INI sends the saves into the profile): nothing is copied", ProfileSaves.Missing(s, bethesda).Count, 0);

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "FunkyLauncher"))) dir = dir.Parent;
            var view = File.ReadAllText(Path.Combine(dir!.FullName, "src", "FunkyLauncher", "Views", "LibraryView.xaml.cs"));
            int At(string t) => view.IndexOf(t, StringComparison.Ordinal);
            T.True("218m PLAY: the copy comes before the backup and the start", At("OwnSavesAsync(s, m, profile)) return") is > 0 and var a && a < At("BackupService.CreateAsync(") && a < At("PlayService.Play("));
            T.True("218n \"Open Mod Organizer\": the copy comes first too", At("OwnSavesAsync(s, m, null)) return") is > 0 and var b && b < At("PlayService.OpenMo2("));
        }
        finally { Modlist.InstallDirOf = wasDir; }
    }

    private static bool Throws(Action a) { try { a(); return false; } catch { return true; } }
}
