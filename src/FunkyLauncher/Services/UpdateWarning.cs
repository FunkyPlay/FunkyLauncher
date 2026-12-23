// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>what a player has to do in the game before he takes a new version. Starfield
/// 0.1.4 and older with Place Doors Yourself: the mod is off in the new version, and a ship with its doors needs it.</summary>
public static class UpdateWarning
{
    internal const string DoorsMod = "Place Doors Yourself";

    /// <summary>The text for the modlist the player has now, null when there is nothing to warn about (the page shows it only next to
    /// a new version: an update in place, or a new build installed beside the one he has).</summary>
    public static string? For(Settings s, Modlist m)
    {
        try
        {
            if (m.Id != "starfield" || !s.IsInstalled(m)) return null;
            if (!Directory.Exists(Path.Combine(s.InstallDir(m), "mods", DoorsMod))) return null;
            // whoever has the
            // mod switched on now is warned, whatever his version; the version decides only when the profile cannot be read
            var list = Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt");
            if (File.Exists(list))
            {
                if (!File.ReadLines(list).Any(l => l.Trim().Equals("+" + DoorsMod, StringComparison.OrdinalIgnoreCase))) return null;
                if (ModChoices.Of(s, m).TryGetValue(DoorsMod, out var keep) && keep) return null; // he keeps it on in "Build it yourself"
                return Loc.T("setup.update.doors");
            }
            if (!Version.TryParse((s.InstalledVersion(m) ?? "").Split('-')[0], out var v) || v > new Version(0, 1, 4)) return null;
            return Loc.T("setup.update.doors");
        }
        catch { return null; }
    }
}
