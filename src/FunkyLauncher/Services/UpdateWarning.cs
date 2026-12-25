// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>what a player has to do in the game before he takes a new version. Starfield
/// 0.1.4 and older with Place Doors Yourself: the mod is off in the new version, and a ship with its doors needs it.</summary>
public static class UpdateWarning
{
    internal const string DoorsMod = "Place Doors Yourself";

    /// <summary>(variant "в"): "What changed" of the version that brings our own mods, for the player whose build is from
    /// before them. Shown on the modlist's page BEFORE he installs the new build beside his own (or updates in place), so what
    /// has to be done in the old build first is read in time. Null when his build already has our mods.</summary>
    public static string? Changes(Settings s, Modlist m)
    {
        try { return SeparateBuild.CrossesOwnMods(s, m) && m.LastUpdate?.Text?.ToString() is { Length: > 0 } t ? Loc.F("setup.changes.title", m.Version) + "\n" + t : null; }
        catch { return null; }
    }

    /// <summary>The text for the modlist the player has now, null when there is nothing to warn about (the page shows it only next to
    /// a new version: an update in place, or a new build installed beside the one he has).</summary>
    /// <param name="inPlace">The build is updated in its own folder: there is no second build and no "Take saves" button to name.</param>
    public static string? For(Settings s, Modlist m, bool inPlace = false)
    {
        var text = inPlace ? "setup.update.doors.inplace" : "setup.update.doors";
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
                return Loc.T(text);
            }
            if (!Version.TryParse((s.InstalledVersion(m) ?? "").Split('-')[0], out var v) || v > new Version(0, 1, 4)) return null;
            return Loc.T(text);
        }
        catch { return null; }
    }
}
