using System.IO;
using System.Runtime.InteropServices;

namespace FunkyLauncher.Core;

/// <summary>NTFS hard links (one file's bytes under two names, no extra space). Same volume only.</summary>
public static class HardLink
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr security);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(IntPtr h, out Info info);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);

    [StructLayout(LayoutKind.Sequential, Pack = 4)] // BY_HANDLE_FILE_INFORMATION: the FILETIMEs are not 8-aligned
    private struct Info
    {
        public uint Attributes;
        public long Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    /// <summary>Makes newFile a second name of existing. False when it cannot (another disk, FAT, no rights).</summary>
    public static bool TryCreate(string newFile, string existing) { SafeFile.Guard(newFile); return CreateHardLink(newFile, existing, IntPtr.Zero); }

    /// <summary>How many names the file has (1 = no other modlist shares it); 0 when unknown.</summary>
    public static int Count(string file) => Read(file) is { } i ? (int)i.Links : 0;

    /// <summary>Both paths are the same bytes on disk.</summary>
    public static bool Same(string a, string b) =>
        Read(a) is { } x && Read(b) is { } y && x.Volume == y.Volume && x.IndexHigh == y.IndexHigh && x.IndexLow == y.IndexLow;

    /// <summary>the bytes deleting these files really frees. A file another modlist shares by a hard link frees
    /// nothing, unless all its names are among them.</summary>
    public static long Freed(IEnumerable<string> files)
    {
        long n = 0;
        var seen = new Dictionary<(uint, uint, uint), (int Names, int Links, long Len)>();
        foreach (var f in files)
            try
            {
                var len = new FileInfo(f).Length;
                if (Read(f) is not { } i || i.Links <= 1) { n += len; continue; }
                var k = (i.Volume, i.IndexHigh, i.IndexLow);
                var v = seen.TryGetValue(k, out var x) ? x : (Names: 0, Links: (int)i.Links, Len: len);
                seen[k] = (v.Names + 1, v.Links, v.Len);
            }
            catch { }
        return n + seen.Values.Where(v => v.Names >= v.Links).Sum(v => v.Len);
    }

    /// <summary>What deleting this folder (or file) really frees.</summary>
    public static long Freed(string path)
    {
        try
        {
            return File.Exists(path) ? Freed(new[] { path })
                : Directory.Exists(path) ? Freed(Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)) : 0;
        }
        catch { return 0; }
    }

    private static Info? Read(string file)
    {
        var h = CreateFile(file, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero); // any access, share all, open existing, backup semantics
        if (h == new IntPtr(-1)) return null;
        try { return GetFileInformationByHandle(h, out var i) ? i : null; }
        finally { CloseHandle(h); }
    }
}
