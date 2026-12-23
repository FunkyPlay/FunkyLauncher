using System.IO;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// when the player switches the modlist's language, our separators (empty folders) take the names of that language
/// ("Патчи и Фиксы_separator" / "Patches & Fixes_separator"), with the lines of every profile's modlist.txt, in place, so the
/// order stays. A separator holding anything but MO2's meta.ini, or whose new name is taken, is left as it is.
/// </summary>
public static class SeparatorSwitch
{
    public static int Apply(Settings s, Modlist m)
    {
        var dir = s.InstallDir(m);
        var mods = Path.Combine(dir, "mods");
        if (!Directory.Exists(mods) || Addons.Order(m.Id) is not { } o) return 0;
        var en = s.LangOf(m.Id) == "en";
        var moved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (ru, lat) in o.LatinFolders)
        {
            if (!ru.EndsWith("_separator", StringComparison.OrdinalIgnoreCase)) continue;
            var (from, to) = en ? (ru, lat) : (lat, ru);
            var src = Path.Combine(mods, from);
            var dst = Path.Combine(mods, to);
            if (!Directory.Exists(src) || Directory.Exists(dst)) continue;
            try
            {
                if (Directory.EnumerateDirectories(src).Any()
                    || Directory.EnumerateFiles(src).Any(f => !Path.GetFileName(f).Equals("meta.ini", StringComparison.OrdinalIgnoreCase))) continue;
                SafeFile.MoveDir(src, dst);
                moved[from] = to;
            }
            catch (Exception ex) { AppLog.Write($"separator {from}: not renamed ({ex.Message})"); }
        }
        if (moved.Count == 0) return 0;
        var profiles = Path.Combine(dir, "profiles");
        if (Directory.Exists(profiles))
            foreach (var list in Directory.GetDirectories(profiles).Select(p => Path.Combine(p, "modlist.txt")).Where(File.Exists))
                try
                {
                    var lines = File.ReadAllLines(list);
                    var changed = false;
                    for (var i = 0; i < lines.Length; i++)
                        if (lines[i].Length > 1 && lines[i][0] is '+' or '-' && moved.TryGetValue(lines[i][1..], out var to))
                        { lines[i] = lines[i][0] + to; changed = true; }
                    if (changed) SafeFile.WriteAllLines(list, lines);
                }
                catch (Exception ex) { AppLog.Write($"separators in {list}: {ex.Message}"); }
        AppLog.Write($"separators renamed for {(en ? "English" : "Russian")}: {moved.Count}");
        return moved.Count;
    }
}
