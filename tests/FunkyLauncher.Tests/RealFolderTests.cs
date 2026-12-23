using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>the shots mode and any launcher with test data never write into the real modlist folders.</summary>
internal static class RealFolderTests
{
    public static void Run(string data)
    {
        var box = Path.Combine(data, "real-folders");
        var testData = Path.Combine(box, "data");
        // outside the test data and the temp folder, never created: the guard refuses before a byte is written
        var real = Path.Combine(Path.GetPathRoot(Path.GetFullPath(data))!, "FL-no-such-real-folder", "Starfield");
        Directory.CreateDirectory(testData);
        var (wasBox, wasData, wasDirs) = (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX"), Environment.GetEnvironmentVariable("FUNKYLAUNCHER_DATA"), SafeFile.RealDirsForTests);
        bool Refused(string p) { try { SafeFile.Guard(p); return false; } catch (UnauthorizedAccessException) { return true; } }
        try
        {
            SafeFile.RealDirsForTests = [real];
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX", null);
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_DATA", testData);
            T.True("R1 test data, a real modlist folder: refused", Refused(Path.Combine(real, Settings.FolderStateName)));
            T.True("R1b deeper in it: refused", Refused(Path.Combine(real, "profiles", "FunkyPlay", "modlist.txt")));
            T.True("R1c written with other slashes and case: refused", Refused(real.ToUpperInvariant().Replace('\\', '/') + "/mods/x.esm"));
            T.True("R2 the test's own data: allowed", !Refused(Path.Combine(testData, "settings.json")));
            T.True("R2b a test install folder beside it: allowed", !Refused(real + "-test" + Path.DirectorySeparatorChar + "x"));
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_KEEP_OUT", real + "-game1; " + real + "-game2");
            T.True("R2c the other games named for a test: refused", Refused(real + "-game1/x.dll") && Refused(real + "-game2/a/x.dll") && !Refused(real + "-game3/x.dll"));
            T.True("R2d a closed folder is known, its neighbour and parent are not", SafeFile.KeptOut(real + "-game1") && SafeFile.KeptOut(real + "-game2/a") && !SafeFile.KeptOut(real + "-game12") && !SafeFile.KeptOut(real));
            var closed = Path.Combine(testData, "closed-game");
            Directory.CreateDirectory(closed);
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_KEEP_OUT", closed);
            T.True("R2e the check before an install passes a closed folder and writes nothing there", FunkyLauncher.Services.PreInstall.CannotWrite(closed) == null && Directory.GetFileSystemEntries(closed).Length == 0);
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_KEEP_OUT", null);
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX", "1");
            T.True("R3 tests and shots: anything outside is refused", Refused(real + "-test" + Path.DirectorySeparatorChar + "x"));
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX", null);
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_DATA", null);
            T.True("R4 a player's launcher: not limited", !Refused(Path.Combine(real, "x")));
        }
        finally
        {
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX", wasBox);
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_DATA", wasData);
            SafeFile.RealDirsForTests = wasDirs;
        }

        var file = Path.Combine(box, "own.json");
        File.WriteAllText(file, """{"InstallDirs":{"starfield":"D:\\Mods\\SF","gta5-game":"D:\\Steam\\GTA"},"DownloadDirs":{"starfield":"E:\\Arch"}}""");
        T.Is("R5 the real settings name the modlist and archive folders, not the game", string.Join("|", SafeFile.ReadOwnDirs(file)), @"D:\Mods\SF|E:\Arch");
        T.Is("R5b no settings: nothing", SafeFile.ReadOwnDirs(Path.Combine(box, "none.json")).Count, 0);
        T.True("R6 a test install needs test data", TestInstall.NeedsTestData(["--test-install", "starfield", @"C:\x"]) && TestInstall.NeedsTestData(["--test-install", "--profile", "starfield", @"C:\x"]));
        T.True("R6b unpacking one archive does not", !TestInstall.NeedsTestData(["--test-install", "--extract", "a", "b"]));

        var root = BuildChoiceTests.RepoRoot();
        var app = File.ReadAllText(Path.Combine(root, "src", "FunkyLauncher", "App.xaml.cs"));
        T.True("R7 shots without test data: the program ends at once, no window on the real settings", app.Contains("{ Environment.Exit(2); return; }") && !app.Contains("Shutdown(2)"));
        T.True("R8 shots of an old build are refused too", File.ReadAllText(Path.Combine(root, "tools", "run-shots.ps1")).Contains("FUNKYLAUNCHER_SANDBOX"));
    }
}
