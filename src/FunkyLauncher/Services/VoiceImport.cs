// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Security.Cryptography;
using FunkyLauncher.Core;
using FunkyLauncher.Services.Build;

namespace FunkyLauncher.Services;

/// <summary>
/// (0.1.30),: a Russian voice-over its authors did not allow us to include (DreamVoice for Phantom Liberty).
/// The player downloads it on the authors' page in their own browser (no launcher window, nothing downloaded by us) and gives the
/// launcher the file ("I already have it"): an archive, or the voice-over file itself. The launcher finds the file inside, checks its
/// size and SHA-256 against the data, and puts it into the modlist as the player's own mod ("[Мой] …", top priority, kept after an
/// update, switched on and off like any own mod). Nothing of it is stored on our side or sent anywhere.
/// </summary>
public static class VoiceImport
{
    public enum Result { Ok, Updated, Wrong }

    /// <summary>The voice-over put in by the launcher (an own mod of this modlist), or null.</summary>
    public static OwnMods.Entry? Ours(Modlist m) =>
        m.VoiceFile is { ModName.Length: > 0 } v ? OwnMods.List(m.Id).FirstOrDefault(e => e.Name.Equals(v.ModName, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>The voice-over put in some other way (by hand in Mod Organizer, switched on in the modlist's profile): the mod folder, or null.
    /// Then the launcher says it is there and does not put in a second one.</summary>
    public static string? Foreign(Settings s, Modlist m)
    {
        if (m.VoiceFile is not { } v || v.NamePrefix.Length == 0) return null;
        try
        {
            var dir = s.InstallDir(m);
            var mods = Path.Combine(dir, "mods");
            var list = Path.Combine(dir, "profiles", m.Mo2Profile, "modlist.txt");
            if (!Directory.Exists(mods) || !File.Exists(list)) return null;
            var on = File.ReadAllLines(list).Where(l => l.StartsWith('+')).Select(l => l[1..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in Directory.EnumerateDirectories(mods))
            {
                var name = Path.GetFileName(folder);
                if (name.StartsWith(OwnMods.Prefix, StringComparison.Ordinal) || !on.Contains(name)) continue;
                var at = Path.Combine(folder, v.Folder.Replace('/', '\\'));
                if (Directory.Exists(at) && Directory.EnumerateFiles(at, v.NamePrefix + "*").Any()) return name;
            }
        }
        catch (Exception ex) { AppLog.Write("voice-over: " + ex.Message); }
        return null;
    }

    /// <summary>The game's own file the voice-over needs is not in the game folder (the game's Russian voice pack not installed in
    /// the store). False when the game folder is not known: then nothing is said.</summary>
    internal static bool MissingForShots;
    public static bool GameFileMissing(Modlist m)
    {
        if (m.VoiceFile is not { NeedsGameFile.Length: > 0 } v) return false;
        if (MissingForShots) return true;
        try
        {
            var dir = GameDir(m);
            return dir != null && !File.Exists(Path.Combine(dir, v.NeedsGameFile.Replace('/', '\\')));
        }
        catch { return false; }
    }

    internal static string? GameDir(Modlist m) => GameFolders.Picked(m) ?? GameSearch.All(m).FirstOrDefault()?.Dir;

    /// <summary>the Russian version is played and the game has no Russian voice
    /// pack of its own, so the base game speaks English: said before PLAY.</summary>
    public static bool SayNoVoice(Settings s, Modlist m) =>
        m.VoiceFile != null && Addons.Russian(m.Id) is { } ru && AddonService.Prefs(s, ru).On && GameFileMissing(m);

    /// <summary>Checks the file the player picked and puts the voice-over into the modlist.</summary>
    public static async Task<Result> ImportAsync(Settings s, Modlist m, string source, CancellationToken token)
    {
        var v = m.VoiceFile ?? throw new InvalidOperationException("no voice-over in the data");
        var info = ModlistInfo.Of(s, m);
        var work = Path.Combine(BuildTools.DataDir, "ownmods", m.Id + ".voice-work");
        if (Directory.Exists(work)) SafeFile.DeleteDir(work, true);
        SafeFile.CreateDir(work);
        try
        {
            string? found;
            var fromArchive = false;
            if (Directory.Exists(source)) found = Find(source, v);
            else if (Path.GetFileName(source).StartsWith(v.NamePrefix, StringComparison.OrdinalIgnoreCase)
                     && !Path.GetExtension(source).Equals(Path.GetExtension(v.ArchiveName), StringComparison.OrdinalIgnoreCase)
                     && Path.GetExtension(source).Equals(Path.GetExtension(v.Name), StringComparison.OrdinalIgnoreCase))
                found = source; // the voice-over file itself (taken out of the archive by the player)
            else
            {
                var ext = Path.GetExtension(source).ToLowerInvariant();
                if (ext is not (".zip" or ".7z" or ".rar")) return Result.Wrong; // a .torrent and anything else: not the voice-over
                var unpacked = Path.Combine(work, "unpacked");
                SafeFile.CreateDir(unpacked);
                try { await Archives.ExtractAsync(source, unpacked, token); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { AppLog.Write("voice-over unpack: " + ex.Message); return Result.Wrong; }
                found = Find(unpacked, v);
                fromArchive = true;
            }
            if (found == null) return Result.Wrong;

            // the same name start but another size or hash: the authors put out a new version we have not checked yet
            if (new FileInfo(found).Length != v.Size || !string.Equals(await Sha256Async(found, token), v.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                AppLog.Write($"voice-over {m.Id}: {Path.GetFileName(found)} {new FileInfo(found).Length} bytes is not the checked file");
                return Result.Updated;
            }

            var prepared = Path.Combine(work, "mod");
            var place = Path.Combine(prepared, v.Folder.Replace('/', '\\'));
            SafeFile.CreateDir(place);
            var target = Path.Combine(place, v.Name);
            if (fromArchive) SafeFile.Move(found, target);
            else await Task.Run(() => SafeFile.Copy(found, target), token);
            if (VoiceRepair.Wanted(s, m)) await Task.Run(() => VoiceRepair.Apply(target, v, GameDir(m), VoiceRepair.CapricornOn(info)), token);
            OwnMods.AddPrepared(info, v.ModName, prepared);
            AppLog.Write($"voice-over {m.Id}: {v.Name} put in as an own mod");
            return Result.Ok;
        }
        finally
        {
            try { if (Directory.Exists(work)) SafeFile.DeleteDir(work, true); } catch { }
        }
    }

    /// <summary>Switches the voice-over the launcher put in on or off (the files stay on disk).</summary>
    public static void SetOn(Settings s, Modlist m, bool on)
    {
        if (Ours(m) is { } e) OwnMods.SetOn(ModlistInfo.Of(s, m), e, on);
    }

    private static string? Find(string dir, VoiceFile v) =>
        Directory.EnumerateFiles(dir, v.NamePrefix + "*" + Path.GetExtension(v.Name), SearchOption.AllDirectories)
            .OrderByDescending(f => Path.GetFileName(f).Equals(v.Name, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();

    private static async Task<string> Sha256Async(string file, CancellationToken token)
    {
        await using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        return Convert.ToHexString(await SHA256.HashDataAsync(f, token));
    }
}
