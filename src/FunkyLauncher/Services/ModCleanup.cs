// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Runtime.InteropServices;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.31 (Main 12.12, Starfield HD planets): mod folders the launcher itself installed that are now off and no list wants
/// (a pack the player turned off, a mod a newer list dropped). They only take disk space; the player can send them to the
/// Recycle Bin with one button. Never the player's own mods, never the base of the modlist, never a folder that is on in
/// any MO2 profile (the player's own profiles included).
/// </summary>
public static class ModCleanup
{
    public sealed record Item(string Folder, string Name, long Bytes);

    /// <summary>The folders that can go, with their size on disk. Empty when there is nothing (or the modlist is not ours).</summary>
    public static List<Item> Find(Settings s, Modlist m)
    {
        var result = new List<Item>();
        try
        {
            var root = s.InstallDir(m);
            var mods = Path.Combine(root, "mods");
            var ours = Mo2Profile.Ours(s, m);
            if (ours.Count == 0 || !Directory.Exists(mods)) return result;

            // on in any profile = kept (the main one, the version profiles and the player's own)
            var onSomewhere = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var profiles = Path.Combine(root, "profiles");
            if (Directory.Exists(profiles))
                foreach (var p in Directory.EnumerateDirectories(profiles))
                {
                    var list = Path.Combine(p, "modlist.txt");
                    if (!File.Exists(list)) continue;
                    foreach (var l in File.ReadAllLines(list))
                        if (l.Length > 1 && l[0] == '+') onSomewhere.Add(l[1..]);
                }

            // what the lists want now, and the folders that are the base of the modlist (never offered)
            var wanted = Mo2Profile.Wanted(s, m);
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Addons.Base(m.Id) is { } main) foreach (var x in main.Mods) keep.Add(x.ModFolder);
            if (Addons.Order(m.Id) is { } order)
            {
                foreach (var f in order.OwnFolders.Concat(order.Separators).Concat(order.ModlistOff)) keep.Add(f);
                foreach (var n in order.NifFixes) keep.Add(n.Into);
                if (order.Translation is { ModFolder.Length: > 0 } tr) keep.Add(tr.ModFolder);
            }

            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in Addons.All(m.Id))
                foreach (var x in a.Mods)
                    if (!names.ContainsKey(x.ModFolder)) names[x.ModFolder] = (Loc.Lang == "en" ? x.DisplayName.En : x.DisplayName.Ru) is { Length: > 0 } dn ? dn : x.ModFolder;

            foreach (var folder in ours)
            {
                if (folder.Length == 0 || folder.Contains("..") || Path.IsPathRooted(folder)) continue;
                if (keep.Contains(folder) || onSomewhere.Contains(folder)) continue;
                if (wanted.TryGetValue(folder, out var w) && w) continue;
                var dir = Path.Combine(mods, folder);
                if (!Directory.Exists(dir)) continue;
                result.Add(new Item(folder, names.TryGetValue(folder, out var nm) ? nm : folder, Size(dir)));
            }
        }
        catch (Exception ex) { AppLog.Write("mod cleanup: " + ex.Message); }
        if (result.Count > 0) AppLog.Write($"mod cleanup ({m.Id}): {result.Count} unused mod folders, {result.Sum(x => x.Bytes) / 1048576} MB: {string.Join(", ", result.Take(10).Select(x => x.Folder))}");
        return result.OrderByDescending(x => x.Bytes).ToList();
    }

    private static long Size(string dir)
    {
        try { return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
        catch { return 0; }
    }

    /// <summary>
    /// Sends the folders to the Recycle Bin (Windows asks itself if one is too big for the bin and would be gone for good).
    /// Returns the folders that are no longer on disk.
    /// </summary>
    public static List<string> ToRecycleBin(Settings s, Modlist m, IEnumerable<string> folders, IntPtr owner)
    {
        var mods = Path.Combine(s.InstallDir(m), "mods");
        var paths = folders.Select(f => Path.Combine(mods, f)).Where(Directory.Exists).ToList();
        if (paths.Count == 0) return new List<string>();
        var op = new SHFILEOPSTRUCT
        {
            hwnd = owner,
            wFunc = FO_DELETE,
            pFrom = string.Join("\0", paths) + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_WANTNUKEWARNING,
        };
        var rc = SHFileOperation(ref op);
        if (rc != 0) AppLog.Write($"mod cleanup: SHFileOperation {rc}");
        var gone = folders.Where(f => !Directory.Exists(Path.Combine(mods, f))).ToList();
        foreach (var f in gone) AppLog.Write("mod cleanup: to Recycle Bin " + f);
        Forget(s, m, gone);
        return gone;
    }

    /// <summary>The folders that are gone leave funkylauncher-mods.txt (a pack turned on again installs and remembers them anew).</summary>
    private static void Forget(Settings s, Modlist m, List<string> gone)
    {
        if (gone.Count == 0) return;
        try
        {
            var file = Path.Combine(s.InstallDir(m), "funkylauncher-mods.txt");
            if (!File.Exists(file)) return;
            var set = new HashSet<string>(gone, StringComparer.OrdinalIgnoreCase);
            File.WriteAllLines(file, File.ReadAllLines(file).Where(l => !set.Contains(l)));
        }
        catch (Exception ex) { AppLog.Write("mod cleanup: " + ex.Message); }
    }

    private const uint FO_DELETE = 3;
    private const ushort FOF_NOCONFIRMATION = 0x0010, FOF_ALLOWUNDO = 0x0040, FOF_WANTNUKEWARNING = 0x4000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
}
