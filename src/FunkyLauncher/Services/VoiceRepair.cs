// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using FunkyLauncher.Core;
using FunkyLauncher.Services.Build;

namespace FunkyLauncher.Services;

/// <summary>
/// DreamVoice 5.3.1 carries whole tables of the
/// game from an older version. The copy of it on the player's PC that the launcher put into the modlist is put right there, so it is
/// the same bytes Funky plays with:
/// 1. the four old on-screen text tables go (new texts showed as "LocKey#…");
/// 2. the three old voice tables of the base game go (calls without a voice); the tables of Phantom Liberty stay;
/// 3. only with Project Capricorn on: the 16 lines of the "Canto" deck are taken out of Phantom Liberty's voice table, that mod
///    speaks them itself. Without it they stay, else the deck would lose its Russian voice.
/// The recordings are not touched. Nothing is sent anywhere and nothing of the voice-over is kept on our side.
///
/// «Чиним без письма». The bounds: the archive the player
/// downloaded is never changed, the changed file is neither kept by us nor given out; the file is checked by SHA-256
/// before anything, what is changed is kept aside, "Restore the original" puts it back.
/// THE REMOTE SWITCH: "repair" of "voiceFile" in catalog2.json, read from the internet at every start, no release
/// needed. Off (or not there): nothing is changed, and a copy put right before goes back to the author's file by itself, at that
/// same start or, when the game or Mod Organizer is open, before the next PLAY. The player's own switch: Settings.VoiceFix.
/// </summary>
public static class VoiceRepair
{
    internal static readonly string[] Drop =
    {
        @"base\localization\ru-ru\onscreens\onscreens.json",
        @"base\localization\ru-ru\onscreens\onscreens_final.json",
        @"ep1\localization\ru-ru\onscreens\onscreens.json",
        @"ep1\localization\ru-ru\onscreens\onscreens_final.json",
        @"base\localization\ru-ru\voiceovermap.json",
        @"base\localization\ru-ru\voiceovermap_1.json",
        @"base\localization\ru-ru\voiceovermap_holocall.json",
    };

    internal const string CantoTable = @"ep1\localization\ru-ru\voiceovermap.json";

    /// <summary>The line numbers of the "Canto" deck (the quest haunted_weapon_q305), as we found them.</summary>
    internal static readonly HashSet<ulong> Canto = new()
    {
        3434703784544964608, 3434803296739397632, 3434803424682446848, 3434803545394515968, 3434803614483091456, 3434803752559579136,
        3434803918922452992, 3434803998748446720, 3434804060471824384, 3434804171251781632, 3434804693845282816, 3434804908459429888,
        3434804970384134144, 3444493058132078592, 3446072066556432384, 3508357703455870976,
    };

    /// <summary>That table without the 16 lines, as Funky played with it.</summary>
    private const string CantoMade = "3debe27c5e8bb30b95b9eb2dcc9521afdc1a0e040f79161a9f4abc3644b37e37";

    /// <summary>Project Capricorn (Nexus 36701) is on in the modlist's profile.</summary>
    internal static bool CapricornOn(ModlistInfo m)
    {
        var list = Path.Combine(m.InstallDir, "profiles", m.Mo2Profile, "modlist.txt");
        try { return File.Exists(list) && File.ReadAllLines(list).Any(l => l.StartsWith("+Project Capricorn 36701", StringComparison.OrdinalIgnoreCase)); }
        catch (IOException) { return false; }
    }

    /// <summary>The small archive with the put-right table, next to the voice-over.</summary>
    internal static string TableArchive(string file) => Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + "_table" + Path.GetExtension(file));

    /// <summary>What the voice-over's file looked like before (only its file table, about 2 MB), by the file's checksum.</summary>
    private static string Aside(VoiceFile v) => Path.Combine(BuildTools.DataDir, "voice-fix", v.Sha256[..Math.Min(16, v.Sha256.Length)] + ".table");

    /// <summary>The remote switch is on and the player did not ask for the author's original.</summary>
    public static bool Wanted(Settings? s, Modlist m) => m.VoiceFile is { Repair: true } && s?.VoiceFix != false;

    /// <summary>The modlists that have the voice-over the launcher put in.</summary>
    public static List<Modlist> With() => Catalog.Items.Where(m => VoiceImport.Ours(m) != null).ToList();

    /// <summary>The player's switch (Settings, "Restore the original"): done at once in every modlist.</summary>
    public static void Choose(Settings s, bool on)
    {
        s.VoiceFix = on;
        s.Save();
        foreach (var m in With()) Run(ModlistInfo.Of(s, m), m, s);
    }

    /// <summary>At the start, with the list from the internet read: switched off for everyone means the author's original is put back
    /// now. Only puts back: the repair itself waits for PLAY.</summary>
    public static void AfterCatalog(Settings s)
    {
        foreach (var m in With().Where(m => !Wanted(s, m)))
            if (!AddonService.Mo2Running(s, m) && !BackupService.GameRunning(m)) Run(ModlistInfo.Of(s, m), m, s);
    }

    /// <summary>Before every PLAY, after the own mods are laid out: the copy in the launcher's store and the one in the modlist.
    /// When all is done already only the file table is read.</summary>
    public static void Start() => BuildTools.GameStarting += m =>
    {
        if (Catalog.Find(m.Id) is { VoiceFile.ModName.Length: > 0 } ml) Run(m, ml, BuildTools.Settings);
    };

    internal static void Run(ModlistInfo m, Modlist ml, Settings? s = null)
    {
        var v = ml.VoiceFile!;
        string? game = null;
        var asked = false;
        foreach (var mod in OwnMods.Folders(m, v.ModName))
        {
            var file = Path.Combine(mod, v.Folder.Replace('/', '\\'), v.Name);
            if (!File.Exists(file)) continue;
            if (!Wanted(s, ml)) { Undo(file, v); continue; }
            if (!asked) { asked = true; game = VoiceImport.GameDir(ml); }
            Apply(file, v, game, CapricornOn(m));
        }
    }

    /// <summary>Puts the voice-over right. Each step is whole by itself: what can't be done now is tried again at the next PLAY.</summary>
    internal static void Apply(string file, VoiceFile v, string? gameDir, bool capricorn)
    {
        try
        {
            Mend(file, v);
            if (!capricorn && File.Exists(TableArchive(file))) Undo(file, v); // the mod was switched off: the deck gets its lines back
            var old = RedArchive.Count(file, Drop);
            var canto = capricorn && RedArchive.Count(file, new[] { CantoTable }) == 1;
            if (old <= 0 && !canto) return;
            if (!KeepAside(file, v)) { AppLog.Write("voice-over: not the file we know, left as it is: " + Path.GetFileName(file)); return; }
            if (HardLink.Count(file) > 1) SafeFile.Copy(file, file); // its own bytes first: another modlist's file is never changed
            if (old > 0) AppLog.Write($"voice-over: {RedArchive.RemoveFiles(file, Drop)} old tables taken out of {Path.GetFileName(file)}");
            if (canto) TakeCanto(file, gameDir);
        }
        catch (Exception ex) { AppLog.Write("voice-over repair: " + ex.Message); }
    }

    private static void TakeCanto(string file, string? gameDir)
    {
        using var lib = GamePacking.Open(gameDir);
        if (lib == null) { AppLog.Write("voice-over: the game's packing library not found, the Canto lines stay for now"); return; }
        if (RedArchive.Piece(file, CantoTable) is not { } piece || lib.Unpack(piece.Packed, piece.Size) is not { } table
            || VoiceTable.Without(table, Canto) is not { } made || made.Removed != Canto.Count
            || !RecordDelta.Sha256(made.Table).Equals(CantoMade, StringComparison.OrdinalIgnoreCase) || lib.Pack(made.Table) is not { } packed)
        {
            AppLog.Write("voice-over: the Canto lines can't be taken out, the table stays as it is");
            return;
        }
        // the new table is in place first, only then the old one goes: the voices of Phantom Liberty are never without a table
        SafeFile.WriteAllBytes(TableArchive(file), RedArchive.One(CantoTable, packed, made.Table.Length));
        RedArchive.RemoveFiles(file, new[] { CantoTable });
        AppLog.Write($"voice-over: {made.Removed} Canto lines taken out");
    }

    /// <summary>The voice-over as its authors made it (the switch is off again).</summary>
    internal static void Undo(string file, VoiceFile v)
    {
        try
        {
            var aside = Aside(v);
            if (!File.Exists(aside)) return; // never put right on this PC
            if (RedArchive.Count(file, Drop) != Drop.Length || RedArchive.Count(file, new[] { CantoTable }) != 1)
            {
                if (HardLink.Count(file) > 1) SafeFile.Copy(file, file);
                if (!RedArchive.PutBack(file, File.ReadAllBytes(aside))) { AppLog.Write("voice-over: the authors' file table can't be put back"); return; }
                AppLog.Write("voice-over: the authors' file is back, " + (Known(file, v) ? "its checksum is right" : "but its checksum is NOT the author's"));
            }
            if (File.Exists(TableArchive(file))) SafeFile.Delete(TableArchive(file)); // made by the launcher
        }
        catch (Exception ex) { AppLog.Write("voice-over repair, back: " + ex.Message); }
    }

    /// <summary>The PC went off in the middle of writing the table: the authors' one goes back, then all is done anew.</summary>
    private static void Mend(string file, VoiceFile v)
    {
        if (RedArchive.Good(file) || !File.Exists(Aside(v))) return;
        if (RedArchive.PutBack(file, File.ReadAllBytes(Aside(v)))) AppLog.Write("voice-over: a half-written file table put back");
    }

    /// <summary>Tests: the stand-in for the real file has only its tables, its checksum can't be right.</summary>
    internal static bool NoChecksumForTests;

    private static bool Known(string file, VoiceFile v)
    {
        if (NoChecksumForTests) return true;
        using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f)).Equals(v.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Kept once, from the untouched file only. True when there is something to go back to.</summary>
    private static bool KeepAside(string file, VoiceFile v)
    {
        if (File.Exists(Aside(v))) return true;
        if (new FileInfo(file).Length != v.Size || RedArchive.Count(file, Drop) != Drop.Length || RedArchive.Count(file, new[] { CantoTable }) != 1
            || !Known(file, v) || RedArchive.Ends(file) is not { } ends) return false;
        SafeFile.CreateDir(Path.GetDirectoryName(Aside(v))!);
        SafeFile.WriteAllBytes(Aside(v), ends);
        return true;
    }
}
