using FunkyLauncher.Core;
// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
namespace FunkyLauncher.Services;

/// <summary>saves are never deleted with a profile. Before a profile folder goes, its saves are
/// set aside in the modlist's "_dlc-backup\_set-aside" folder (the "Set-aside saves" row on the Install page opens it).</summary>
public static class SaveKeeper
{
    /// <summary>The set-aside folder of a modlist installed in this folder (the "Set-aside saves" row opens it).</summary>
    public static string SetAsideRootOf(string installDir) => Path.Combine(installDir, "_dlc-backup", "_set-aside");

    /// <summary>before a profile folder is deleted ("Remove profile", "Delete the previous version")
    /// its saves and its own INIs are copied to the set-aside folder of <paramref name="installDir"/> and checked file by file.
    /// Returns the folder they went to, null when the profile had nothing to keep. Throws when the copy is not whole: the
    /// caller must then NOT delete the profile.</summary>
    public static string? SetAsideSaves(string installDir, string profileDir, string label)
    {
        var files = new List<string>();
        var saves = Path.Combine(profileDir, "saves");
        if (Directory.Exists(saves)) files.AddRange(Directory.EnumerateFiles(saves, "*", SearchOption.AllDirectories)
            // our own half-copied file (TakeSaves) is not a save: just renamed, it could still be listed for a moment and be gone when copied
            .Where(f => !Path.GetFileName(f).Contains(TakeSaves.Part, StringComparison.OrdinalIgnoreCase)));
        if (Directory.Exists(profileDir)) files.AddRange(Directory.EnumerateFiles(profileDir, "*.ini"));
        // the windows promise saves AND game settings, so the ini go aside even with no save
        if (files.Count == 0) return null; // nothing to keep
        var safe = string.Concat(label.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var dst = Path.Combine(SetAsideRootOf(installDir), DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + " " + safe);
        foreach (var f in files)
        {
            var t = Path.Combine(dst, Path.GetRelativePath(profileDir, f));
            SafeFile.CreateDir(Path.GetDirectoryName(t)!);
            SafeFile.Copy(f, t);
            if (new FileInfo(t).Length != new FileInfo(f).Length) throw new IOException("not copied whole: " + f);
        }
        AppLog.Write($"saves: {files.Count} files of {profileDir} set aside in {dst}");
        return dst;
    }

}
