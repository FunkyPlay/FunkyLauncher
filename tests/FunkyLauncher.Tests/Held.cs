// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;

namespace FunkyLauncher.Tests;

/// <summary>an antivirus holds a file the tests have just written for a moment (or puts its own copy beside it, "SWAP-DONE.TXT.tmp"):
/// the tests' own cleaning up is tried again for about five seconds, then it fails as before. The launcher's own code is not softened.</summary>
internal static class Held
{
    public static void DeleteDir(string dir, bool recursive = false)
    {
        for (var i = 0; ; i++)
            try { Directory.Delete(dir, recursive); return; }
            catch (DirectoryNotFoundException) when (i > 0) { return; } // the try before this one removed it
            catch (Exception ex) when (i < 50 && ex is IOException and not DirectoryNotFoundException or UnauthorizedAccessException) { Thread.Sleep(100); }
    }
}
