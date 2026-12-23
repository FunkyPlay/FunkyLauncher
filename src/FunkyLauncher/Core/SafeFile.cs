using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace FunkyLauncher.Core;

/// <summary>
/// (installing a second modlist next to the current one with hard links): the launcher never writes into a file
/// in place. Writing in place (File.Copy with overwrite, File.Create, WriteAllText...) goes through every hard link of the file
/// and would change the other modlist too. Here every write makes a new file next to it and then puts it in place: a hard
/// link is simply broken, the other modlist keeps its bytes.
/// </summary>
public static class SafeFile
{
    public const string TmpSuffix = ".fl-new";

    /// <summary>A new name per write: two writes of one file at the same time never share the new file.</summary>
    private static string Tmp(string path) { Guard(path); return $"{path}.{Guid.NewGuid():N}"[..(path.Length + 9)] + TmpSuffix; }

    /// <summary>the tests and the shots mode set
    /// FUNKYLAUNCHER_SANDBOX=1; then the launcher writes only inside its test data folder and the temp folder, anything else
    /// (the real modlist folders, the game folders, the real settings) is refused before a byte is written.</summary>
    public static void Guard(string path)
    {
        var sandbox = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX") == "1";
        var data = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_DATA");
        if (!sandbox && string.IsNullOrEmpty(data)) return; // a player's launcher
        var full = Path.GetFullPath(path);
        static bool Under(string p, string root) =>
            root.Length > 3 && p.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        if (data is { Length: > 0 } && Under(full, data)) return;
        if (Under(full, Path.GetTempPath())) return;
        // any launcher with test data, not only the tests and the shots: never into the folders of the modlists
        // this PC really has (a test launcher whose settings name no folder falls back to the default one, which is the real one)
        // FUNKYLAUNCHER_KEEP_OUT: more folders a test must leave alone (other games), separated by ";"
        var keepOut = (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_KEEP_OUT") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!sandbox && RealDirs().Concat(keepOut).FirstOrDefault(d => Under(full, d)) is null) return;
        throw new UnauthorizedAccessException("test run: no writing outside the test folder: " + full);
    }

    /// <summary>a folder a test launcher was told to leave alone (FUNKYLAUNCHER_KEEP_OUT). Never true for a player.</summary>
    public static bool KeptOut(string dir)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FUNKYLAUNCHER_DATA"))) return false;
        static string Full(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)) + Path.DirectorySeparatorChar;
        return (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_KEEP_OUT") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(k => Full(dir).StartsWith(Full(k), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Tests only: these folders instead of the ones of this PC.</summary>
    internal static List<string>? RealDirsForTests;
    private static readonly Lazy<List<string>> OwnDirs = new(() => ReadOwnDirs(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FunkyLauncher", "settings.json")));

    /// <summary>The modlist folders of this PC: the catalog's default ones and the ones in the launcher's real settings (read only).</summary>
    internal static IEnumerable<string> RealDirs() =>
#if FUNKYPATCHER // the helper is a program of its own and has no catalog: the folders named in the launcher's real settings
        RealDirsForTests ?? OwnDirs.Value.Where(d => !string.IsNullOrWhiteSpace(d));
#else
        RealDirsForTests ?? Catalog.Items.SelectMany(m => m.FormerInstallDirs.Prepend(m.DefaultInstallDir)).Concat(OwnDirs.Value).Where(d => !string.IsNullOrWhiteSpace(d));
#endif

    /// <summary>Install and archive folders named in a settings file; the game folders ("…-game") are not modlists.</summary>
    internal static List<string> ReadOwnDirs(string settings)
    {
        var dirs = new List<string>();
        try
        {
            if (!File.Exists(settings)) return dirs;
            using var doc = JsonDocument.Parse(File.ReadAllText(settings));
            foreach (var field in new[] { "InstallDirs", "DownloadDirs" })
                if (doc.RootElement.TryGetProperty(field, out var map) && map.ValueKind == JsonValueKind.Object)
                    foreach (var x in map.EnumerateObject())
                        if (!x.Name.EndsWith("-game", StringComparison.Ordinal) && x.Value.GetString() is { Length: > 3 } d) dirs.Add(d);
        }
        catch { }
        return dirs;
    }

    /// <summary>The new file replaces the old one (its directory entry only, never its bytes).</summary>
    public static void Replace(string tmp, string path) { Guard(path); File.Move(tmp, path, overwrite: true); }

    public static void Copy(string src, string dst, bool overwrite = true)
    {
        if (!overwrite) { Guard(dst); File.Copy(src, dst, false); return; }
        Do(dst, t => File.Copy(src, t, true));
    }

    /// <summary>Writes the new file, puts it in place; a failed write leaves no half file behind.</summary>
    private static void Do(string path, Action<string> write)
    {
        var t = Tmp(path);
        try { write(t); Replace(t, path); }
        catch { try { File.Delete(t); } catch { } throw; }
    }

    private static async Task DoAsync(string path, Func<string, Task> write)
    {
        var t = Tmp(path);
        try { await write(t); Replace(t, path); }
        catch { try { File.Delete(t); } catch { } throw; }
    }

    public static FileStream Create(string path) => new Replacing(path, Tmp(path));

    // deleting, moving, renaming, appending, folders and attributes go the same one way, with the same check of
    // the path (Guard): a test run or the shots mode can't touch anything outside its test folder. Test 96d: no other calls.
    public static void Delete(string path) { Guard(path); File.Delete(path); }
    public static void DeleteDir(string path, bool recursive = false)
    {
        Guard(Path.Combine(path, "x"));
        // (the "flaky" tests 81j, 118d: '.COMPLETE.tmp' held by another process): an antivirus scanning the files just written
        // holds one for a moment, or drops its own copy beside it; the delete is tried again for about two seconds before it fails
        for (var i = 0; ; i++)
        {
            try
            {
                Directory.Delete(path, recursive);
                // a folder whose file another program still holds is only "pending delete": it goes when that program lets go
                for (var k = 0; k < 20 && Directory.Exists(path); k++) Thread.Sleep(100);
                // still there: a file in it was held and left behind (only the rest went), so it is deleted again
                if (!Directory.Exists(path) || i >= 3) return; // at most about 7 s in all
                Thread.Sleep(MoveWaitMs);
            }
            catch (DirectoryNotFoundException) when (i > 0) { return; } // gone meanwhile (the other program let go)
            catch (Exception ex) when (i < MoveTries && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(MoveWaitMs); }
        }
    }
    public static void Move(string src, string dst, bool overwrite = false) { Guard(src); Guard(dst); File.Move(src, dst, overwrite); }
    /// <summary>Moving a folder: a file in it held for a moment (an antivirus scanning what was just written, the indexer) makes
    /// the move fail with "access denied"; it is tried again for about three seconds. A folder already at the target or another
    /// disk is no hold: that fails at once. Hold = how long the tries go on (tests make it short).</summary>
    public static void MoveDir(string src, string dst)
    {
        Guard(Path.Combine(src, "x")); Guard(Path.Combine(dst, "x"));
        for (var i = 0; ; i++)
        {
            try { Directory.Move(src, dst); return; }
            catch (Exception ex) when (i < MoveTries && ex is IOException or UnauthorizedAccessException && ex is not DirectoryNotFoundException
                && !Directory.Exists(dst) && Directory.Exists(src)
                && string.Equals(Path.GetPathRoot(Path.GetFullPath(src)), Path.GetPathRoot(Path.GetFullPath(dst)), StringComparison.OrdinalIgnoreCase))
            { Thread.Sleep(MoveWaitMs); }
        }
    }
    internal static int MoveTries = 15;
    internal static int MoveWaitMs = 200;
    public static DirectoryInfo CreateDir(string path) { Guard(Path.Combine(path, "x")); return Directory.CreateDirectory(path); }
    public static void AppendAllText(string path, string? text) { Guard(path); File.AppendAllText(path, text); }
    public static void AppendAllText(string path, string? text, Encoding enc) { Guard(path); File.AppendAllText(path, text, enc); }
    public static void AppendAllLines(string path, IEnumerable<string> lines) { Guard(path); File.AppendAllLines(path, lines); }
    public static void AppendAllLines(string path, IEnumerable<string> lines, Encoding enc) { Guard(path); File.AppendAllLines(path, lines, enc); }
    public static void SetAttributes(string path, FileAttributes a) { Guard(path); File.SetAttributes(path, a); }
    public static void SetLastWriteTime(string path, DateTime t) { Guard(path); File.SetLastWriteTime(path, t); }
    public static void SetLastWriteTimeUtc(string path, DateTime t) { Guard(path); File.SetLastWriteTimeUtc(path, t); }
    /// <summary>A stream that writes into a file directly (logs, appends, a file being downloaded): checked like the rest.</summary>
    public static FileStream Open(string path, FileMode mode, FileAccess access = FileAccess.ReadWrite, FileShare share = FileShare.None, int buffer = 4096, FileOptions options = FileOptions.None)
    {
        if (access != FileAccess.Read) Guard(path);
        return new FileStream(path, mode, access, share, buffer, options);
    }

    public static void WriteAllText(string path, string? text) => Do(path, t => File.WriteAllText(t, text));
    public static void WriteAllText(string path, string? text, Encoding enc) => Do(path, t => File.WriteAllText(t, text, enc));
    public static void WriteAllBytes(string path, byte[] bytes) => Do(path, t => File.WriteAllBytes(t, bytes));
    public static void WriteAllLines(string path, IEnumerable<string> lines) => Do(path, t => File.WriteAllLines(t, lines));
    public static void WriteAllLines(string path, IEnumerable<string> lines, Encoding enc) => Do(path, t => File.WriteAllLines(t, lines, enc));

    public static Task WriteAllTextAsync(string path, string? text, CancellationToken token = default)
    => DoAsync(path, t => File.WriteAllTextAsync(t, text, token));
    public static Task WriteAllTextAsync(string path, string? text, Encoding enc, CancellationToken token = default)
    => DoAsync(path, t => File.WriteAllTextAsync(t, text, enc, token));
    public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken token = default)
    => DoAsync(path, t => File.WriteAllBytesAsync(t, bytes, token));
    public static Task WriteAllLinesAsync(string path, IEnumerable<string> lines, CancellationToken token = default)
    => DoAsync(path, t => File.WriteAllLinesAsync(t, lines, token));

    /// <summary>ZipArchiveEntry.ExtractToFile(path, overwrite: true) without writing into the old file.</summary>
    public static void ExtractSafely(this ZipArchiveEntry e, string path)
    {
        using (var src = e.Open())
        using (var dst = Create(path)) src.CopyTo(dst);
        try { File.SetLastWriteTime(path, e.LastWriteTime.DateTime); } catch { }
    }

    /// <summary>A stream into "file.fl-new" that takes the file's place when it is closed.</summary>
    private sealed class Replacing(string path, string tmp) : FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous)
    {
        private bool _done;

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Finish();
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            Finish();
        }

        private void Finish()
        {
            if (_done) return;
            _done = true;
            if (File.Exists(tmp)) Replace(tmp, path);
        }
    }
}
