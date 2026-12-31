// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// the Russian text of a few in-game notifications that live inside the authors' scripts.
/// On the player's PC only: the script is read out of the BA2 of the mod the player downloaded himself, must be exactly the known
/// file (SHA-256), one line of its text table is replaced (everything else byte for byte), the result must be exactly the known
/// file too, and goes into our own folder. The authors' files are never written to. We hold only the number of the line and our
/// own short phrase: no piece of the script, no text of the author. Off in Settings = the copies are gone, English is back.
/// </summary>
public static class ScriptLines
{
    /// <summary>The compiled script with line <paramref name="line"/> of its text table replaced.</summary>
    public static byte[] Replace(byte[] pex, int line, string text)
    {
        if (pex.Length < 24 || BitConverter.ToUInt32(pex, 0) != 0xFA57C0DE) throw new InvalidDataException("not a Fallout 4 script");
        var o = 16; // magic, version, game, time
        int Skip(int at)
        {
            var next = at + 2 + (at + 2 <= pex.Length ? BitConverter.ToUInt16(pex, at) : 0);
            return next <= pex.Length ? next : throw new InvalidDataException("a broken script");
        }
        for (var i = 0; i < 3; i++) o = Skip(o); // the source's name, the user, the computer
        int count = o + 2 <= pex.Length ? BitConverter.ToUInt16(pex, o) : 0;
        if (line < 0 || line >= count) throw new InvalidDataException("no such line");
        o += 2;
        for (var i = 0; i < line; i++) o = Skip(o);
        var end = Skip(o);
        var ru = System.Text.Encoding.UTF8.GetBytes(text); // as the game's other Russian texts
        return [.. pex.AsSpan(0, o), .. BitConverter.GetBytes((ushort)ru.Length), .. ru, .. pex.AsSpan(end)];
    }

    /// <summary>Makes the copies wanted now. <paramref name="kept"/> = their paths in our folder; the rest of them is for the caller to
    /// take out. Returns how many stayed English though their mod is on (another version of the mod, a broken archive).</summary>
    internal static int Make(Settings s, string installDir, TranslationDeltas td, HashSet<string> on, ICollection<string> kept, CancellationToken token)
    {
        if (!s.TranslateNotices) return 0;
        var failed = 0;
        // one script may come with several of the mods (the same file): the first one that fits is enough
        foreach (var same in td.Scripts.Where(x => on.Contains(x.ModFolder)).GroupBy(x => x.Script, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            var made = false; var why = "";
            foreach (var x in same)
            {
                try
                {
                    var dst = Path.Combine(installDir, "mods", td.Folder, x.Script);
                    var ba2 = Path.Combine(installDir, "mods", x.ModFolder, x.Ba2);
                    if (!File.Exists(ba2)) { why = "the mod's archive is not there"; continue; }
                    if (File.Exists(dst) && RecordDelta.Sha256(File.ReadAllBytes(dst)) == x.Result) { made = true; break; }
                    if (NifFixer.ReadFromBa2(ba2, x.Script) is not { } src || RecordDelta.Sha256(src) != x.Source) { why = "the mod's script is another version"; continue; }
                    var res = Replace(src, x.Line, x.Text);
                    if (RecordDelta.Sha256(res) != x.Result) { why = "the result is not the checked file"; continue; }
                    SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
                    var tmp = dst + ".funkytmp";
                    SafeFile.WriteAllBytes(tmp, res);
                    SafeFile.Move(tmp, dst, true);
                    made = true; break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { why = ex.Message; }
            }
            if (made) kept.Add(same.Key);
            else { failed++; AppLog.Write($"script line {same.Key}: stays English ({why})"); }
        }
        return failed;
    }

    /// <summary>Installed modlists in Russian that have such lines: the switch in Settings is shown for them.</summary>
    public static List<Modlist> Modlists(Settings s) =>
        Catalog.Items.Where(m => s.IsInstalled(m) && s.LangOf(m.Id) == "ru" && Addons.RuDeltas(m.Id) is { Scripts.Count: > 0 }).ToList();

    /// <summary>The switch was moved: the copies are made or taken out at once, nothing is downloaded.</summary>
    public static void Apply(Settings s, Modlist m, string installDir)
    {
        if (Addons.RuDeltas(m.Id) is not { Scripts.Count: > 0 } td) return;
        var outDir = Path.Combine(installDir, "mods", td.Folder);
        var had = Directory.Exists(outDir);
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (s.LangOf(m.Id) == "ru") Make(s, installDir, td, TranslationDeltaService.ModsOn(s, m), kept, CancellationToken.None);
        foreach (var path in td.Scripts.Select(x => x.Script).Distinct(StringComparer.OrdinalIgnoreCase).Where(x => !kept.Contains(x)))
            if (Path.Combine(outDir, path) is var f && File.Exists(f)) SafeFile.Delete(f);
        AppLog.Write($"script lines {m.Id}: {(s.TranslateNotices ? "on" : "off")}, {kept.Count} in our folder");
        if (had || !Directory.Exists(outDir)) return; // the profile already knows our folder
        Mo2Profile.RememberOurs(s, m, td.Folder);
        if (Addons.Order(m.Id) is { } order) Mo2Profile.Write(s, m, order, rebuilt: td.Folder);
    }
}
