// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FunkyShared;

/// <summary>
/// 0.1.27 (main chat 04.12: 48 folders %TEMP%\FunkyPatcher-* left on the author's PC). FunkyPatcher lays the plugins out
/// in a temporary folder as hard links to the game's files (or as copies when the game is on another drive). Game files
/// are read-only, a link shares that flag, and Directory.Delete stops on read-only files — the folder stayed every run.
/// Clearing the flag is not an option: on a hard link it would clear it on the game's own file too. So a read-only file
/// is deleted with "ignore read-only" (Windows 10 1809+, NTFS), the game's file keeps its flag.
/// Shared by FunkyPatcher (its own folder, in finally) and the launcher (old folders before a run).
/// </summary>
public static class PatcherTemp
{
    public const string Prefix = "FunkyPatcher-";

    /// <summary>Deletes the folder with everything in it. True = gone.</summary>
    public static bool DeleteTree(string dir)
    {
        if (!Directory.Exists(dir)) return true;
        try { foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) DeleteFile(f); } catch { }
        try { Directory.Delete(dir, true); } catch { }
        return !Directory.Exists(dir);
    }

    /// <summary>Old FunkyPatcher-* folders in %TEMP% (older than <paramref name="age"/>: never one a running patcher uses).</summary>
    public static int CleanOld(TimeSpan age)
    {
        var n = 0;
        try
        {
            foreach (var d in Directory.EnumerateDirectories(Path.GetTempPath(), Prefix + "*"))
                if (Path.GetFileName(d).Length == Prefix.Length + 8 && Directory.GetCreationTime(d) < DateTime.Now - age && DeleteTree(d)) n++;
        }
        catch { }
        return n;
    }

    private static void DeleteFile(string f)
    {
        try { File.Delete(f); return; }
        catch (UnauthorizedAccessException) { } // read-only (or no rights): below
        catch { return; }
        if (IgnoreReadOnlyDelete(f)) return;
        // old Windows without "ignore read-only": only a file that is not a hard link may have its flag cleared
        try
        {
            if (LinkCount(f) == 1) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
        }
        catch { }
    }

    private static bool IgnoreReadOnlyDelete(string f)
    {
        using var h = CreateFileW(f, DELETE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        if (h.IsInvalid) return false;
        var flags = FILE_DISPOSITION_FLAG_DELETE | FILE_DISPOSITION_FLAG_POSIX_SEMANTICS | FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE;
        return SetFileInformationByHandle(h, FileDispositionInfoEx, ref flags, sizeof(uint));
    }

    private static uint LinkCount(string f)
    {
        using var h = CreateFileW(f, 0, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        return !h.IsInvalid && GetFileInformationByHandle(h, out var info) ? info.NumberOfLinks : uint.MaxValue;
    }

    private const uint DELETE = 0x00010000;
    private const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, FILE_SHARE_DELETE = 4;
    private const uint OPEN_EXISTING = 3, FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
    private const int FileDispositionInfoEx = 21;
    private const uint FILE_DISPOSITION_FLAG_DELETE = 0x1, FILE_DISPOSITION_FLAG_POSIX_SEMANTICS = 0x2, FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle h, int infoClass, ref uint info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle h, out ByHandleFileInformation info);
}
