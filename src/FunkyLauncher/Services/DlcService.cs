// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// .
/// The paid expansions of a modlist (catalog "dlcs", Starfield: Shattered Space, Terran Armada) are not required: without one
/// the modlist installs, the mods and plugins that need it ("needsDlc") are not downloaded and stay off. When the expansion
/// shows up the launcher offers to switch them on; it never does it on its own. Before that it keeps a copy of the profile
/// (lists, INIs, saves) and only a finished download makes the new profile; a broken one puts the copy back.
/// When an expansion whose mods are on is gone, the player is asked before PLAY (the same copy first).
/// </summary>
public static class DlcService
{
    public sealed record Dlc(string Id, string Name, int Mods);

    private const string BackupRoot = "_dlc-backup";
    private const string Marker = "funky-dlc.txt";
    /// <summary>Written into a copy once it was put back: kept on disk, no longer offered.</summary>
    private const string UsedMarker = "funky-dlc-used.txt";
    /// <summary>the profile as it was right before a copy was put back (saves made after the copy) — never deleted.</summary>
    public const string SetAsideRoot = "_set-aside";
    private static readonly string[] OurFiles = [Marker, UsedMarker, "funky-choices.json"];

    public static List<RequiredTool> All(Modlist m) => (m.Dlcs ?? new()).Where(d => d.Optional).ToList();

    public static string IdOf(RequiredTool d) => d.Id.Length > 0 ? d.Id : d.Check;

    /// <summary>the expansion's own plugins: the plugin files of its "check" ("Data/ShatteredSpace.esm" → ShatteredSpace.esm).</summary>
    public static IEnumerable<string> PluginsOf(RequiredTool d) =>
        d.Check.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".esp", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".esl", StringComparison.OrdinalIgnoreCase))
            .Select(p => Path.GetFileName(p.Replace('/', '\\')));

    public static string NameOf(Modlist m, string id) => All(m).FirstOrDefault(d => IdOf(d) == id)?.Name.ToString() ?? id;

    /// <summary>Looks at the game folder: which optional expansions are missing. True if that changed since the last look.</summary>
    public static bool Refresh(Settings s, Modlist m, string gamePath)
    {
        if (All(m).Count == 0) return false;
        try { FinishInterrupted(s, m); } catch (Exception e) { AppLog.Write("dlc: unfinished put-back: " + e.Message); }
        var missing = SystemCheck.MissingDlcIds(m, gamePath);
        var was = s.DlcMissing.TryGetValue(m.Id, out var w) ? w : null;
        if (was != null && was.OrderBy(x => x).SequenceEqual(missing.OrderBy(x => x))) return false;
        s.DlcMissing[m.Id] = missing;
        s.Save();
        return true;
    }

    public static HashSet<string> Missing(Settings s, Modlist m) =>
        s.DlcMissing.TryGetValue(m.Id, out var l) ? l.ToHashSet() : new HashSet<string>();

    /// <summary>Expansions whose mods are on. An install made before this list existed: all of them (as it was installed).</summary>
    public static HashSet<string> On(Settings s, Modlist m) =>
        s.DlcOn.TryGetValue(m.Id, out var l) ? l.ToHashSet() : All(m).Select(IdOf).ToHashSet();

    /// <summary>A first install: the expansions found now are the ones whose mods are installed.</summary>
    public static void StartFresh(Settings s, Modlist m)
    {
        if (All(m).Count == 0) return;
        var missing = Missing(s, m);
        s.DlcOn[m.Id] = All(m).Select(IdOf).Where(id => !missing.Contains(id)).ToList();
        s.Save();
    }

    /// <summary>The single gate (ModChoices.Filter, the profile's plugins): every expansion needed is on.</summary>
    public static bool Allowed(Settings s, Modlist m, IReadOnlyCollection<string> needs)
    {
        if (needs.Count == 0 || All(m).Count == 0) return true;
        var on = On(s, m);
        return needs.All(on.Contains);
    }

    private static IEnumerable<AddonMod> Mods(Modlist m) => Addons.All(m.Id).SelectMany(a => a.Mods);

    /// <summary>Mods that need this expansion (all packs).</summary>
    public static int ModsNeeding(Modlist m, string id) => Mods(m).Where(x => x.NeedsDlc.Contains(id)).Select(x => x.ModFolder).Distinct().Count();

    /// <summary>The check row: expansions missing and how many mods stay off because of them.</summary>
    public static List<Dlc> MissingNow(Settings s, Modlist m)
    {
        var missing = Missing(s, m);
        return All(m).Where(d => missing.Contains(IdOf(d))).Select(d => new Dlc(IdOf(d), d.Name.ToString(), ModsNeeding(m, IdOf(d)))).ToList();
    }

    /// <summary>An expansion is here now but its mods are off: offer to switch them on (installed modlists only).</summary>
    public static List<Dlc> Offer(Settings s, Modlist m)
    {
        if (!s.IsInstalled(m)) return new();
        var missing = Missing(s, m);
        var on = On(s, m);
        return All(m).Select(IdOf).Where(id => !missing.Contains(id) && !on.Contains(id))
            .Select(id => new Dlc(id, NameOf(m, id), ModsNeeding(m, id))).Where(d => d.Mods > 0).ToList();
    }

    /// <summary>An expansion whose mods are on is gone from the game folder: ask before PLAY.</summary>
    public static List<Dlc> Gone(Settings s, Modlist m)
    {
        if (!s.IsInstalled(m)) return new();
        var missing = Missing(s, m);
        return On(s, m).Where(missing.Contains).Select(id => new Dlc(id, NameOf(m, id), ModsNeeding(m, id))).Where(d => d.Mods > 0).ToList();
    }

    // ---- the copy of the profile (its lists, INIs and saves: MO2 keeps the saves in the profile)

    public static string BackupDir(Settings s, Modlist m) => Path.Combine(s.InstallDir(m), BackupRoot);

    /// <summary>Copies the profile folder whole; returns the copy's folder.</summary>
    public static string Backup(Settings s, Modlist m, string why)
    {
        var profile = Mo2Profile.ProfileDir(s, m);
        var dst = Path.Combine(BackupDir(s, m), DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        CopyDir(profile, dst);
        SafeFile.WriteAllText(Path.Combine(dst, Marker), why);
        AppLog.Write($"dlc: profile copied to {dst} ({why})");
        return dst;
    }

    /// <summary>The newest copy not put back yet, or null. The set-aside profiles and half-made copies are never offered.</summary>
    public static string? LastBackup(Settings s, Modlist m)
    {
        var root = BackupDir(s, m);
        return Directory.Exists(root) ? Directory.EnumerateDirectories(root)
            .Where(d => !Path.GetFileName(d).StartsWith('_') && File.Exists(Path.Combine(d, Marker)) && !File.Exists(Path.Combine(d, UsedMarker)))
            .OrderByDescending(d => d, StringComparer.Ordinal).FirstOrDefault() : null;
    }

    /// <summary>The folder with the profiles set aside by "put back" (saves made later are there), or null when there is none.</summary>
    public static string? SetAsideDir(Settings s, Modlist m)
    {
        var d = Path.Combine(BackupDir(s, m), SetAsideRoot);
        return Directory.Exists(d) && Directory.EnumerateDirectories(d).Any() ? d : null;
    }

    private static string Temp(string profile) => profile.TrimEnd('\\', '/') + ".funky-restore";

    /// <summary>Finishes a put-back that stopped half way (the launcher closed, the PC went off, a move failed): the profile
    /// folder is never left missing. Before the swap: the half-laid copy goes. After the old profile was set aside: the laid
    /// copy takes its place. The mark ".complete" goes only after that move, so a stop between the two is finished next time.</summary>
    /// <summary>What the player reads when a folder move failed: a held file (retries did not help) gets the plain line of
    /// <paramref name="key"/>; anything else its own message. The details go to the log either way.</summary>
    public static string MoveErrorText(Exception ex, string key) =>
        ex is IOException or UnauthorizedAccessException ? Loc.T(key) : PlayerError.Say(ex);

    public static void FinishInterrupted(Settings s, Modlist m)
    {
        var profile = Mo2Profile.ProfileDir(s, m);
        var tmp = Temp(profile);
        var mark = Path.Combine(profile, Complete);
        if (Directory.Exists(tmp))
        {
            if (Directory.Exists(profile)) { SafeFile.DeleteDir(tmp, true); AppLog.Write($"dlc: an unfinished put-back dropped, the profile stays ({tmp})"); }
            else if (File.Exists(Path.Combine(tmp, Complete))) { SafeFile.MoveDir(tmp, profile); AppLog.Write("dlc: an unfinished put-back finished"); }
        }
        if (File.Exists(mark)) SafeFile.Delete(mark);
    }

    private const string Complete = ".complete";

    /// <summary>Tests only: called at each step of a put-back with the step's name; a throw there is a stop at that step.</summary>
    internal static Action<string>? Step;

    /// <summary>puts a copy back without losing anything. The copy is laid next to the profile and checked first;
    /// then the current profile (with the saves made after the copy) moves to _set-aside\&lt;time&gt; and the laid copy takes its
    /// place. The copy itself stays, marked as used. A move that fails even after its tries: the profile set aside comes back;
    /// if even that fails, the next start finishes it (see FinishInterrupted). Then ProfileSwapFailed is thrown.</summary>
    public static string? Restore(Settings s, Modlist m, string backup)
    {
        FinishInterrupted(s, m);
        try { TranslationService.MarkIfUnmarked(s, m); } catch { } // the names were built for the profile as it is now
        var profile = Mo2Profile.ProfileDir(s, m);
        var tmp = Temp(profile);
        if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
        CopyDir(backup, tmp);
        foreach (var f in OurFiles) SafeFile.Delete(Path.Combine(tmp, f));
        if (!SameFiles(backup, tmp)) { SafeFile.DeleteDir(tmp, true); throw new IOException("the copy could not be laid out whole: " + backup); }
        Step?.Invoke("laid");
        SafeFile.WriteAllText(Path.Combine(tmp, Complete), "");
        Step?.Invoke("marked");
        string? aside = null;
        if (Directory.Exists(profile))
        {
            aside = Path.Combine(BackupDir(s, m), SetAsideRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            SafeFile.CreateDir(Path.GetDirectoryName(aside)!);
            try { Step?.Invoke("aside"); SafeFile.MoveDir(profile, aside); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the profile is still where it was: the laid copy goes, nothing changed
                try { SafeFile.DeleteDir(tmp, true); } catch { }
                throw new ProfileSwapFailed(profile, ex);
            }
        }
        try { Step?.Invoke("swap"); SafeFile.MoveDir(tmp, profile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the profile is set aside and the copy could not take its place: the profile comes back as it was
            if (aside != null && !Directory.Exists(profile))
                try { SafeFile.MoveDir(aside, profile); try { SafeFile.DeleteDir(tmp, true); } catch { } aside = null; }
                catch (Exception back) { AppLog.Write("dlc: the profile set aside could not come back now, the next start finishes the put-back: " + back.Message); }
            throw new ProfileSwapFailed(profile, ex);
        }
        Step?.Invoke("swapped");
        SafeFile.Delete(Path.Combine(profile, Complete));
        SafeFile.WriteAllText(Path.Combine(backup, UsedMarker), DateTime.Now.ToString("s"));
        AppLog.Write($"dlc: profile restored from {backup}; the one before set aside in {aside ?? "(none)"}");
        return aside;
    }

    /// <summary>Every file of the copy (ours aside) is in the laid folder with the same size.</summary>
    private static bool SameFiles(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            if (OurFiles.Contains(Path.GetFileName(f)) && Path.GetDirectoryName(f) == from.TrimEnd('\\', '/')) continue;
            var t = Path.Combine(to, Path.GetRelativePath(from, f));
            if (!File.Exists(t) || new FileInfo(t).Length != new FileInfo(f).Length) return false;
        }
        return true;
    }

    /// <summary>The expansion's mods better switched on in a new game: folder → reason, in the launcher's language.</summary>
    public static List<(string Folder, string Name, string Why)> Careful(Modlist m, string id) =>
        Addons.All(m.Id).Where(a => a.AddonId != Addons.Russian(m.Id)?.AddonId).SelectMany(a => a.Mods) // a translation follows its mod
            .Where(x => x.NeedsDlc.Contains(id) && x.DlcCareful != null).GroupBy(x => x.ModFolder, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, ModChoices.CleanName(Addons.ShownName(m.Id, g.First()), g.First().Nexus.ModId) is { Length: > 0 } n ? n : g.Key, g.First().DlcCareful!.ToString())).ToList();

    public sealed record Pending(string Id, string Copy, Dictionary<string, bool>? Choices);

    /// <summary>The player agreed: copy first, then the expansion counts as on (the install that follows downloads its mods).
    /// carefulOn: the "better in a new game" mods the player ticked; the others are kept off as his own choice.</summary>
    public static Pending BeginEnable(Settings s, Modlist m, string id, IEnumerable<string>? carefulOn = null)
    {
        var copy = Backup(s, m, "enable " + id);
        var before = s.ModChoices.TryGetValue(m.Id, out var c) ? new Dictionary<string, bool>(c, StringComparer.OrdinalIgnoreCase) : null;
        var ticked = new HashSet<string>(carefulOn ?? [], StringComparer.OrdinalIgnoreCase);
        var careful = Careful(m, id);
        if (careful.Count > 0)
        {
            var map = before != null ? new Dictionary<string, bool>(before, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var (folder, _, _) in careful)
                if (ticked.Contains(folder)) map.Remove(folder); else map[folder] = false;
            if (map.Count == 0) s.ModChoices.Remove(m.Id); else s.ModChoices[m.Id] = map;
        }
        var on = On(s, m);
        on.Add(id);
        s.DlcOn[m.Id] = on.ToList();
        s.Save();
        SafeFile.WriteAllText(Path.Combine(copy, "funky-choices.json"), System.Text.Json.JsonSerializer.Serialize(before));
        return new Pending(id, copy, before);
    }

    /// <summary>After the install: all downloaded = keep; otherwise the modlist goes back to how it was, nothing half on.</summary>
    public static void EndEnable(Settings s, Modlist m, Pending p, bool ok)
    {
        if (ok) return;
        var on = On(s, m);
        on.Remove(p.Id);
        s.DlcOn[m.Id] = on.ToList();
        if (p.Choices == null) s.ModChoices.Remove(m.Id); else s.ModChoices[m.Id] = p.Choices;
        s.Save();
        Restore(s, m, p.Copy);
    }

    /// <summary>"Back as it was" in one step: the newest copy made before switching mods on, the expansion off again.</summary>
    public static bool Undo(Settings s, Modlist m)
    {
        if (LastBackup(s, m) is not { } copy) return false;
        var why = File.Exists(Path.Combine(copy, Marker)) ? File.ReadAllText(Path.Combine(copy, Marker)) : "";
        if (why.StartsWith("enable ", StringComparison.Ordinal))
        {
            var on = On(s, m);
            on.Remove(why[7..]);
            s.DlcOn[m.Id] = on.ToList();
            var cf = Path.Combine(copy, "funky-choices.json");
            if (File.Exists(cf))
            {
                var before = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(cf));
                if (before == null) s.ModChoices.Remove(m.Id); else s.ModChoices[m.Id] = new(before, StringComparer.OrdinalIgnoreCase);
            }
        }
        else if (why.StartsWith("off ", StringComparison.Ordinal))
        {
            var on = On(s, m);
            foreach (var id in why[4..].Split(',', StringSplitOptions.RemoveEmptyEntries)) on.Add(id);
            s.DlcOn[m.Id] = on.ToList();
        }
        s.Save();
        Restore(s, m, copy); // the copy stays, marked used; the profile before goes to _set-aside
        return true;
    }

    /// <summary>The player chose "Switch the mods off and play": copy first, then those expansions count as off.</summary>
    public static void TurnOffGone(Settings s, Modlist m, IEnumerable<string> ids)
    {
        var list = ids.ToList();
        Backup(s, m, "off " + string.Join(",", list));
        var on = On(s, m);
        foreach (var id in list) on.Remove(id);
        s.DlcOn[m.Id] = on.ToList();
        s.Save();
    }

    private static void CopyDir(string from, string to)
    {
        SafeFile.CreateDir(to);
        if (!Directory.Exists(from)) return;
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var dst = Path.Combine(to, Path.GetRelativePath(from, f));
            SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
            SafeFile.Copy(f, dst);
        }
    }
}

/// <summary>A put-back of a profile copy stopped because a folder could not be moved (a program holds a file in it).
/// The profile is as it was, or the next start of the launcher finishes the put-back; the copy itself stays.</summary>
public sealed class ProfileSwapFailed(string profile, Exception inner)
    : IOException("the profile copy could not be put back, a file is held: " + profile + " (" + inner.Message + ")", inner);
