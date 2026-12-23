// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// a game that keeps its saves in a fixed folder (Cyberpunk 2077, Saved Games) with an MO2
/// profile that has its own saves ("LocalSaves=true"). MO2 shows the game both folders as one, and a save the game replaces
/// (it deletes AutoSave-4 and writes it again) is written where the deleted one was: in the usual folder, over the player's own
/// save. Only a name that is already in the profile stays in the profile. So before every start each file of the usual folder
/// that the profile lacks is copied into it: only added, nothing is overwritten or deleted on either side.
/// </summary>
public static class ProfileSaves
{
    public static string Dir(string installDir, string profile) => Path.Combine(installDir, "profiles", profile, "saves");

    /// <summary>The profile keeps its own saves (MO2's "Use profile-specific save games").</summary>
    public static bool On(string installDir, string profile)
    {
        try
        {
            var ini = Path.Combine(installDir, "profiles", profile, "settings.ini");
            return File.Exists(ini) && File.ReadLines(ini).Any(l => l.Replace(" ", "").Equals("LocalSaves=true", StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    /// <summary>The game writes to a folder of its own outside the modlist (Starfield and Fallout 4 are sent into the profile by an INI).</summary>
    private static bool Fixed(Modlist m) => m.SaveFolder is { Length: > 0 } f && !f.Contains("{InstallDir}", StringComparison.OrdinalIgnoreCase) && m.Installer != "gta";

    /// <summary>The files of the usual folder the profile does not have yet (relative paths); empty when the profile has no saves of its own.</summary>
    public static List<string> Missing(Settings s, Modlist m, string? profile = null)
    {
        var dir = s.InstallDir(m);
        var p = string.IsNullOrWhiteSpace(profile) ? m.Mo2Profile : profile;
        if (!Fixed(m) || m.UsualSaveFolder() is not { } usual || !Directory.Exists(usual) || !On(dir, p)) return new();
        var own = Dir(dir, p);
        return Directory.EnumerateFiles(usual, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(usual, f))
            .Where(r => !File.Exists(Path.Combine(own, r))).ToList();
    }

    /// <summary>Copies them in. Throws when not everything could be copied: the caller must not start the game then.</summary>
    public static int Fill(Settings s, Modlist m, string? profile = null)
    {
        var miss = Missing(s, m, profile);
        if (miss.Count == 0) return 0;
        var usual = m.UsualSaveFolder()!;
        var own = Dir(s.InstallDir(m), string.IsNullOrWhiteSpace(profile) ? m.Mo2Profile : profile);
        var bytes = miss.Sum(r => new FileInfo(Path.Combine(usual, r)).Length);
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(own))!).AvailableFreeSpace < bytes + 500_000_000)
            throw new PlayerError(Loc.F("saves.own.space", Math.Max(1, Math.Ceiling((bytes + 500_000_000) / 1e9))));
        foreach (var r in miss)
        {
            var to = Path.Combine(own, r);
            SafeFile.CreateDir(Path.GetDirectoryName(to)!);
            SafeFile.Copy(Path.Combine(usual, r), to); // a copy, never a link: the game must not reach the usual file through it
            if (new FileInfo(to).Length != new FileInfo(Path.Combine(usual, r)).Length) throw new IOException("not copied whole: " + r);
        }
        AppLog.Write($"own saves of the profile: {miss.Count} files ({bytes / 1_000_000} MB) copied from the usual folder into {own}");
        return miss.Count;
    }
}
