// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

public enum CheckState { Ok, Warning, Error }

/// <summary>A line of the check list. Tool: a missing required tool (REDmod) — its row gets "How to install" / "Check again".</summary>
/// PickGame: the game was not found and the player can show its folder — red row with "Show the game folder" (0.1.19).
/// Copies: several copies of the game were found — "Pick a copy" (0.1.19).
public sealed record CheckItem(CheckState State, string Title, string? Hint = null, RequiredTool? Tool = null, AdminFlag.Found? Admin = null, bool PickGame = false,
    List<FoundGame>? Copies = null, string? Short = null);

public sealed class GameInfo
{
    public string Version { get; init; } = "";
    public string Path { get; init; } = "";
}

/// <summary>Everything the launcher checks before installing.</summary>
public static class SystemCheck
{
    /// <summary>(support, player 117): Starfield and Fallout 4 from the Microsoft Store: the script extender does not work with
    /// that copy, and it says no version of itself ("0.0.0, update the game" sent the player nowhere).</summary>
    public static bool StoreCopy(Modlist ml, string gamePath) =>
        ml.Mo2IniName.Length > 0 && ReportSummary.Store(gamePath) == ReportSummary.MicrosoftStore;

    /// <summary>Support 08.12: a game newer than the modlist gets its own hint ("update the game" was wrong for 2.51).</summary>
    private static string VersionHint(Modlist ml, string have) =>
        OtherForVersion(ml, have) is { } other ? OtherHint(ml, have, other)
        : LaunchWatcher.NewerGameVersion(have, ml.GameVersion) ? Loc.F("check.version.newer.hint", ml.GameVersion) : Loc.T("check.version.hint");

    /// <summary>(Neon in two tiles, 2.5 and the 2.51 beta): another released modlist of the same game made for
    /// the installed game version, so the hint can point to it instead of "update the game" / "wait".</summary>
    public static Modlist? OtherForVersion(Modlist ml, string have) =>
        string.IsNullOrWhiteSpace(have) ? null
        : Catalog.Items.FirstOrDefault(x => x.Id != ml.Id && x.IsReleased && x.Game == ml.Game && x.GameVersion.Length > 0
            && LaunchWatcher.SameGameVersion(have, x.GameVersion));

    /// <summary>The name of a modlist as the player sees it: "Neon Nights 2.51 бета" for a beta.</summary>
    public static string ShownTitle(Modlist m)
    {
        var t = m.Title == m.Title.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(m.Title.ToLowerInvariant()) : m.Title; // as on the tiles
        return m.Beta ? t + " " + Loc.T("lib.beta").ToLower() : t;
    }

    /// <summary>The text of "The game was updated" before Play. One piece of advice: a modlist made for the installed
    /// game version is named instead of "better wait for a new version"; without one the "wait" line stays.</summary>
    public static string UpdatedText(Modlist ml, string have)
    {
        var text = Loc.F("play.version.text", ml.Game, have, ml.Name, ml.GameVersion);
        return OtherForVersion(ml, have) is { } other ? text.Replace(Loc.T("play.version.wait"), Loc.F("play.version.other", ShownTitle(other))) : text;
    }

    /// <summary>"Your game is 2.51, but this modlist is for 2.5. There is "…" for your version: pick it in the Library."</summary>
    public static string OtherHint(Modlist ml, string have, Modlist other) =>
        other.TileId == ml.TileId ? Variants.Say("check.version.variant", other, have, Variants.Label(other)) // Neon in one tile: the switch is on the page
        : Loc.F(ml.Beta ? "check.version.other.beta" : "check.version.other", have, ShownTitle(other), ml.GameVersion);

    /// <summary>A folder that takes no files. The game folder stops nothing when the files the modlist wants there are already right:
    /// a warning; else, and for the other folders, an error with what to do.</summary>
    internal static CheckItem NoWrite(Settings s, Modlist ml, string dir, string name, string why, bool isGame)
    {
        if (isGame && GameLoaders.AllInPlace(s, ml, dir))
        {
            AppLog.Write($"write test: {ml.Id}: the game folder takes no files, but all {ml.GameLoaders.Count} are there and right: not stopped");
            return new CheckItem(CheckState.Warning, Loc.T("check.write.game.warn"), Loc.F("check.write.game.warn.hint", dir));
        }
        return new CheckItem(CheckState.Error, Loc.F("check.write.no", name),
            isGame ? Loc.F("check.write.game.hint", dir) : Loc.F("check.write.hint", dir, why.Trim().TrimEnd('.')), Short: Loc.F("check.short.write", name));
    }

    /// <summary>Asks wabbajack-cli which games are installed (Steam, GOG, Epic).</summary>
    public static async Task<GameInfo?> FindGameAsync(string game, CancellationToken token)
    {
        if (WabbajackService.FindCli() == null) return null;
        // line: "[X] Cyberpunk 2077 2.5 -> Path: C:\..." (X = installed)
        var rx = new Regex(@"\[X\]\s+" + Regex.Escape(game) + @"\s+(?<ver>\S+)\s+->\s+Path:\s+(?<path>.+)$");
        GameInfo? found = null;
        if (!await WithinAsync(t => WabbajackService.RunAsync("list-games", line =>
            {
                var m = rx.Match(line.Trim());
                if (m.Success && found == null)
                    found = new GameInfo { Version = m.Groups["ver"].Value, Path = m.Groups["path"].Value.Trim() };
            }, t), TimeSpan.FromSeconds(60), token))
            AppLog.Write("game search: wabbajack-cli list-games gave no answer in 60 s, stopped; our own search goes on");
        return found;
    }

    /// <summary>(support: "Checking the game…" for minutes): work that may hang gets a time limit. false = it ran out
    /// (the work is stopped); the player's own cancel goes through as before.</summary>
    internal static async Task<bool> WithinAsync(Func<CancellationToken, Task> work, TimeSpan limit, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(limit);
        try { await work(cts.Token); return true; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && cts.IsCancellationRequested) { return false; }
    }

    /// <summary>
    /// The game of a modlist: Wabbajack's store detection first; then (games Wabbajack does not see, e.g. a
    /// Starfield copy outside Steam) the folder the player picked, the Steam libraries and the catalog's folder hints.
    /// The version is the game exe's file version.
    /// </summary>
    /// <summary>Only Latin letters, digits and simple signs, no spaces (the drive part "C:\\" aside).</summary>
    public static bool IsPlainPath(string dir) =>
        dir.All(c => c < 128 && c != ' ');

    /// <summary>The same drive, the modlist's default folder name: "G:\NeonNights".</summary>
    public static string PlainSuggestion(string dir, Modlist ml)
    {
        var root = System.IO.Path.GetPathRoot(dir) is { Length: > 0 } r ? r : "C:\\";
        var name = System.IO.Path.GetFileName(ml.DefaultInstallDir.TrimEnd(System.IO.Path.DirectorySeparatorChar));
        return System.IO.Path.Combine(root, name.Length > 0 ? name : "FunkyPlay");
    }

    public static async Task<GameInfo?> FindGameAsync(Modlist ml, CancellationToken token)
    {
        // shots only: draw the screens as on a PC without the game
#if SHOTS
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_NOGAME") == "1") return null;
#endif
        // the folder the player picked comes first (a second copy elsewhere must not win over the player's choice)
        if (!string.IsNullOrEmpty(ml.GameExe) && GameFolders.Picked(ml) is { } picked && File.Exists(System.IO.Path.Combine(picked, ml.GameExePath)))
            return new GameInfo { Version = GameSearch.VersionOf(ml, System.IO.Path.Combine(picked, ml.GameExePath)), Path = System.IO.Path.GetFullPath(picked).TrimEnd('\\') };
        GameInfo? found = null;
        try { found = await FindGameAsync(ml.Game, token); } catch (OperationCanceledException) { throw; } catch { }
        if (string.IsNullOrEmpty(ml.GameExe)) return found;
        if (found != null && (ml.GameVersion.Length == 0 || LaunchWatcher.SameGameVersion(found.Version, ml.GameVersion))) return found;
        // 0.1.19: the known places and the usual folders on every drive (by the exe and its version, the right version first)
        var copies = await Task.Run(() => GameSearch.All(ml), token);
        // the store's copy is of another version and there is one of the modlist's own: that one (2.5 and 2.51 on one PC)
        if (found != null) return copies.FirstOrDefault(c => LaunchWatcher.SameGameVersion(c.Version, ml.GameVersion)) is { } fit ? new GameInfo { Version = fit.Version, Path = fit.Dir } : found;
        return copies.FirstOrDefault() is { } g ? new GameInfo { Version = g.Version, Path = g.Dir } : null;
    }

    /// <summary>The folder is the other one or inside it.</summary>
    private static bool IsInside(string dir, string parent)
    {
        try { return (System.IO.Path.GetFullPath(dir).TrimEnd('\\') + "\\").StartsWith(System.IO.Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    /// <summary>Folders where installs often break.</summary>
    public static bool IsBadFolder(string dir, string? gamePath)
    {
        if (string.IsNullOrWhiteSpace(dir) || !System.IO.Path.IsPathRooted(dir)) return true;
        var full = System.IO.Path.GetFullPath(dir).TrimEnd('\\') + "\\";
        string[] bad =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetEnvironmentVariable("OneDrive") ?? "",
        };
        if (bad.Any(b => !string.IsNullOrEmpty(b) && full.StartsWith(b.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
            return true;
        if (!string.IsNullOrEmpty(gamePath) && full.StartsWith(System.IO.Path.GetFullPath(gamePath).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            return true;
        return full.Length > 80; // long paths break some mods
    }

    /// <summary>
    /// The folder is the game itself, or the game sits inside it (e.g. "F:\Games" with the game in "F:\Games\Cyberpunk 2077").
    /// Installing there can overwrite or delete the game's files — the launcher never allows it, even if the game was not found.
    /// </summary>
    public static bool IsGameFolder(string dir, Modlist ml, string? gamePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dir) || !System.IO.Path.IsPathRooted(dir)) return false;
            var full = System.IO.Path.GetFullPath(dir).TrimEnd('\\');
            if (!string.IsNullOrEmpty(gamePath))
            {
                var game = System.IO.Path.GetFullPath(gamePath).TrimEnd('\\');
                if ((game + "\\").StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            }
            if (!Directory.Exists(full) || string.IsNullOrEmpty(ml.GameExe)) return false;
            // the game's own files: the exe in the root or in bin\x64 (Cyberpunk), Cyberpunk's archives
            return File.Exists(System.IO.Path.Combine(full, ml.GameExe))
                || File.Exists(System.IO.Path.Combine(full, "bin", "x64", ml.GameExe))
                || Directory.Exists(System.IO.Path.Combine(full, "archive", "pc", "content"));
        }
        catch { return false; }
    }

    /// <summary>
    /// The DLC proof is a folder (Cyberpunk: archive/pc/ep1) or a file (Starfield: Data/ShatteredSpace.esm);
    /// several separated by ";" must all be there (Fallout 4: all six DLC).
    /// </summary>
    private static bool DlcPresent(string gamePath, string rel) =>
        rel.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(r =>
        {
            var p = System.IO.Path.Combine(gamePath, r);
            return Directory.Exists(p) || File.Exists(p);
        });

    /// <summary>"Missing game expansion: X" or, for two and more, "Missing game expansions: X, Y".</summary>
    public static string DlcsMissingText(List<string> missing) =>
        Loc.F(missing.Count > 1 ? "check.dlcs.no.many" : "check.dlcs.no", string.Join(", ", missing));

    /// <summary>names of the modlist's expansions whose proof file is not in the game folder.</summary>
    public static List<string> MissingDlcs(Modlist ml, string gamePath) => MissingDlcs(ml, gamePath, optional: null);

    /// <summary>optional: null = all, true = only the ones the modlist works without, false = only the required ones.</summary>
    public static List<string> MissingDlcs(Modlist ml, string gamePath, bool? optional) =>
        (ml.Dlcs ?? new()).Where(d => d.Check.Length > 0 && (optional == null || d.Optional == optional) && !DlcPresent(gamePath, d.Check))
            .Select(d => d.Name.ToString()).ToList();

    /// <summary>The modlist cannot do without an expansion (a required one in "dlcs", or the old single "dlcCheckPath"); the
    /// paid ones it works without do not count.</summary>
    public static bool NeedsDlc(Modlist ml) =>
        ml.Dlcs is { Count: > 0 } d ? d.Any(x => !x.Optional) : !string.IsNullOrEmpty(ml.DlcCheckPath);

    /// <summary>ids of the optional expansions not in the game folder.</summary>
    public static List<string> MissingDlcIds(Modlist ml, string gamePath) =>
        DlcService.All(ml).Where(d => d.Check.Length > 0 && !DlcPresent(gamePath, d.Check)).Select(DlcService.IdOf).ToList();

    /// <summary>Required game tools (REDmod…) missing from the game folder.</summary>
    public static List<RequiredTool> MissingTools(Modlist ml, string gamePath) =>
        (ml.RequiredTools ?? new()).Where(t => t.Check.Length > 0 && !DlcPresent(gamePath, t.Check)).ToList();

    public static string ToolHint(RequiredTool t) => t.Hint?.ToString() is { Length: > 0 } h ? h : Loc.F("check.tool.hint", t.Name);

    public static (long FreeBytes, string Drive) FreeSpace(string dir)
    {
        try
        {
            var root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(dir)) ?? "C:\\";
            var info = new DriveInfo(root);
            return (info.AvailableFreeSpace, root.TrimEnd('\\'));
        }
        catch
        {
            return (0, "?");
        }
    }

    public static async Task<List<CheckItem>> RunAllAsync(Settings settings, Modlist ml, CancellationToken token)
    {
        var items = new List<CheckItem>();
        var installDir = settings.InstallDir(ml);
        var installed = settings.IsInstalled(ml);

        var nexusList = Mo2Profile.IsNexusList(ml);
        if (nexusList)
        {
            // (support #435): a missing list is downloaded again here (it is not a file the player must find)
            if (Addons.Base(ml.Id) == null) { try { await Addons.EnsureListsAsync(ml.Id, token); } catch (OperationCanceledException) { throw; } catch { } }
            var main = Addons.Base(ml.Id);
            items.Add(main != null
                ? new CheckItem(CheckState.Ok, Loc.F("check.list.ok", main.Mods.Count))
                : new CheckItem(CheckState.Error, Loc.T("check.list.net"), Loc.T("check.list.net.hint"), Short: Loc.T("check.short.list")));
        }
        else
        {
            var file = settings.ResolveWabbajack(ml);
            if (file != null) items.Add(new CheckItem(CheckState.Ok, Loc.T("check.modlist.ok"), file));
            else if (!string.IsNullOrEmpty(ml.WabbajackUrl)) items.Add(new CheckItem(CheckState.Warning, Loc.T("check.modlist.download")));
            else items.Add(new CheckItem(CheckState.Error, Loc.T("check.modlist.no"), Loc.T("check.modlist.hint"), Short: Loc.T("check.short.modlist")));
        }

        var wjVer = WabbajackService.CliVersion();
        items.Add(wjVer != null
            ? new CheckItem(CheckState.Ok, Loc.F("check.wj.ok", wjVer))
            : new CheckItem(CheckState.Warning, Loc.T("check.wj.no")));

        // the built-in browser of the manual downloads (free Nexus accounts) and the Nexus login page (0.1.17)
        var web = WebProfile.RuntimeVersion();
        items.Add(web != null
            ? new CheckItem(CheckState.Ok, Loc.F("check.webview.ok", web))
            : new CheckItem(CheckState.Warning, Loc.T("check.webview.no"), Loc.T("check.webview.hint")));

        GameInfo? game = null;
        if (wjVer != null || nexusList)
        {
            try { game = await FindGameAsync(ml, token); } catch (OperationCanceledException) { throw; } catch { }
            Variants.Seen(ml, game?.Version); // Neon in one tile: the variant follows the game found
        }

        if (game == null && nexusList)
        {
            // the launcher looks for the game itself; if it can't, the player shows the folder. 0.1.19: a red row with its own
            // button, first in the list
            items.Insert(0, new CheckItem(CheckState.Error, Loc.F("check.game.no", ml.Game), Loc.F("check.game.pick", ml.GameExe), PickGame: true, Short: ml.Game));
        }
        else if (game == null && wjVer == null)
        {
            // the game is found through wabbajack-cli; a new player gets it with the first step of INSTALL
            items.Add(new CheckItem(CheckState.Warning, Loc.F("check.game.later", ml.Game), Loc.T("check.game.later.hint")));
        }
        else if (game == null)
        {
            items.Add(new CheckItem(CheckState.Error, Loc.F("check.game.no", ml.Game), Loc.T("check.game.hint.wj"), Short: ml.Game));
        }
        else
        {
            items.Add(new CheckItem(CheckState.Ok, Loc.F("check.game.ok", ml.Game), game.Path));
            // 0.1.19: several copies on this PC and the player has not picked one — say which is used, offer to pick
            if (GameFolders.Picked(ml) == null && await Task.Run(() => GameSearch.All(ml), token) is { Count: > 1 } copies)
                items.Add(new CheckItem(CheckState.Warning, Loc.F("check.game.copies", copies.Count, ml.Game), Loc.F("check.game.copies.hint", game.Path, game.Version),
                    Copies: copies));
            if (StoreCopy(ml, game.Path))
                items.Add(new CheckItem(CheckState.Error, Loc.F("check.msstore", ml.Game), Loc.T("check.msstore.hint"), Short: Loc.T("check.short.version")));
            else if (!string.IsNullOrEmpty(ml.GameVersion))
                items.Add(LaunchWatcher.SameGameVersion(game.Version, ml.GameVersion)
                    ? new CheckItem(CheckState.Ok, Loc.F("check.version.ok", game.Version))
                    : new CheckItem(CheckState.Error, Loc.F("check.version.no", game.Version, ml.GameVersion), VersionHint(ml, game.Version), Short: Loc.T("check.short.version")));
            if (ml.Dlcs is { Count: > 0 })
            {
                // several expansions, the row names the missing ones. the paid ones are not required —
                // a yellow row says which is missing and how many mods stay off; a required one still stops the install
                var noDlc = MissingDlcs(ml, game.Path, optional: false);
                DlcService.Refresh(settings, ml, game.Path);
                var offDlc = DlcService.MissingNow(settings, ml);
                if (noDlc.Count > 0)
                    items.Add(new CheckItem(CheckState.Error, DlcsMissingText(noDlc), Loc.T(noDlc.Count > 1 ? "check.dlcs.hint.many" : "check.dlcs.hint"), Short: string.Join(", ", noDlc)));
                else if (offDlc.Count > 0)
                    items.Add(new CheckItem(CheckState.Warning, DlcsMissingText(offDlc.Select(d => d.Name).ToList()),
                        Loc.F(offDlc.Count > 1 ? "check.dlcs.off.many" : "check.dlcs.off", offDlc.Sum(d => d.Mods))));
                else
                    items.Add(new CheckItem(CheckState.Ok, Loc.F("check.dlc.ok", string.Join(", ", ml.Dlcs.Select(d => d.Name.ToString())))));
            }
            else if (!string.IsNullOrEmpty(ml.DlcCheckPath))
            {
                var dlc = ml.DlcName?.ToString() ?? "DLC";
                items.Add(DlcPresent(game.Path, ml.DlcCheckPath)
                    ? new CheckItem(CheckState.Ok, Loc.F("check.dlc.ok", dlc))
                    : new CheckItem(CheckState.Error, Loc.F("check.dlc.no", dlc), Loc.T("check.dlc.hint"), Short: dlc));
            }
            // 0.1.19: key game files (only on this PC). Missing — a row; all matched — a green row; a differing build — only the log
            if (GameFiles.Has(ml))
            {
                var gf = await Task.Run(() => GameFiles.Check(ml, game.Path), token);
                if (gf.Missing.Count > 0)
                    items.Add(new CheckItem(CheckState.Warning, Loc.F("check.files.missing", GameFiles.Names(gf.Missing)), Loc.F("check.files.missing.hint", GameFiles.Names(gf.Missing))));
                else if (gf.AllVerified)
                    items.Add(new CheckItem(CheckState.Ok, Loc.F("check.files.ok", ml.GameVersion)));
            }
            var missing = MissingTools(ml, game.Path);
            foreach (var t in ml.RequiredTools ?? new())
                items.Add(missing.Contains(t)
                    ? new CheckItem(CheckState.Error, Loc.F("check.tool.no", t.Name), ToolHint(t), t, Short: t.Name.ToString())
                    : new CheckItem(CheckState.Ok, Loc.F("check.tool.ok", t.Name)));
            // 0.1.18: "Run as administrator" on the game exe → MO2 can't start it (error 740). A warning, not an error:
            // installing works, only PLAY doesn't — and PLAY asks again
            if (AdminFlag.Check(ml, game.Path) is { } flag)
                items.Add(new CheckItem(CheckState.Warning, Loc.F("admin.flag.title", ml.GameExe),
                    Loc.T("admin.flag.hint") + "\n" + AdminFlag.Steps(flag), Admin: flag));
        }

        items.Add(IsGameFolder(installDir, ml, game?.Path)
            ? new CheckItem(CheckState.Error, Loc.T("check.folder.game"), Loc.F("check.folder.game.hint", ml.Game, ml.DefaultInstallDir), Short: Loc.T("check.short.folder"))
            : IsBadFolder(installDir, game?.Path)
            ? new CheckItem(CheckState.Error, Loc.T("check.folder.bad"), Loc.T("check.folder.hint"), Short: Loc.T("check.short.folder"))
            // support 24.12: another modlist of the launcher stands in this folder (Neon Nights where Runner Nights was pointed to)
            : Settings.OtherModlistIn(installDir, ml.Id)
            ? new CheckItem(CheckState.Error, Loc.T("check.folder.bad"), Loc.T("inst.wj.overinstall"), Short: Loc.T("check.short.folder"))
            : new CheckItem(CheckState.Ok, Loc.T("check.folder.ok"), installDir));
        // 0.1.23: MO2 and some mod tools trip over non-Latin letters and spaces
        // in the modlist path — a warning with a plain path to use instead (install is not blocked)
        if (!IsGameFolder(installDir, ml, game?.Path) && !IsPlainPath(installDir))
            items.Add(new CheckItem(CheckState.Warning, Loc.T("check.folder.chars"),
                Loc.F("check.folder.chars.hint", PlainSuggestion(installDir, ml))));

        // stage 1: a test file in the modlist folder, the archives folder and (when the launcher puts
        // its small files there) the game folder — no rights, Defender's protected folders or a read-only drive showed only
        // as unpack errors per mod, or on "Play" after the whole install
        var downloads = settings.DownloadsDir(ml);
        var writeDirs = new List<(string Dir, string Name)> { (installDir, Loc.T("check.write.modlist")) };
        if (!IsInside(downloads, installDir)) writeDirs.Add((downloads, Loc.T("check.write.downloads")));
        if (game != null && GameLoaders.Has(ml)) writeDirs.Add((game.Path, Loc.T("check.write.game")));
        foreach (var (dir, name) in writeDirs)
            if (!IsGameFolder(installDir, ml, game?.Path) && await Task.Run(() => PreInstall.CannotWrite(dir), token) is { } why)
                items.Add(await Task.Run(() => NoWrite(settings, ml, dir, name, why, isGame: game != null && dir == game.Path), token));
        // the archives folder gets the same path checks as the modlist folder (it was not checked at all)
        if (!IsInside(downloads, installDir))
        {
            if (IsBadFolder(downloads, game?.Path))
                items.Add(new CheckItem(CheckState.Warning, Loc.T("check.downloads.bad"), Loc.F("check.downloads.bad.hint", downloads)));
            else if (!IsPlainPath(downloads))
                items.Add(new CheckItem(CheckState.Warning, Loc.T("check.downloads.chars"), Loc.F("check.downloads.chars.hint", downloads)));
        }
        foreach (var dir in new[] { installDir, downloads }.Select(d => System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(d))).Distinct(StringComparer.OrdinalIgnoreCase))
            if (dir != null && PreInstall.IsFat32(dir))
                items.Add(new CheckItem(CheckState.Warning, Loc.F("check.fat32", dir.TrimEnd('\\')), Loc.T("check.fat32.hint")));
        // plan item 5: this modlist's Mod Organizer is open — the install stopped with an error only after the preparation
        if (AddonService.Mo2Running(settings, ml))
            items.Add(new CheckItem(CheckState.Error, Loc.T("check.mo2.open"), Loc.T("check.mo2.open.hint"), Short: Loc.T("check.short.mo2")));
        // plan item 5: the launcher runs with administrator rights (the Wabbajack login then runs without them, the downloads with)
        if (LowRights.IsAdminToken())
            items.Add(new CheckItem(CheckState.Warning, Loc.T("check.admin"), Loc.T("check.admin.hint")));

        var (free, drive) = FreeSpace(installDir);
        var gb = free / (1024 * 1024 * 1024);
        var level = settings.VersionLevel(ml); // the size of the chosen version
        // stage 1: an installed modlist is checked too — what its update still needs, with the rollback copy
        long updateNeed = 0;
        if (installed) try { updateNeed = DiskSpace.UpdateNeed(settings, ml); } catch (Exception ex) { AppLog.Write("disk check (update): " + ex.Message); }
        items.Add(installed ? (free >= updateNeed
                ? new CheckItem(CheckState.Ok, Loc.F("check.disk.ok", gb, drive))
                : new CheckItem(CheckState.Error, Loc.F("check.disk.no", gb, drive, (updateNeed + (1L << 30) - 1) >> 30), Loc.T("check.disk.hint"), Short: Loc.T("check.short.disk")))
            : free >= ml.RequiredFreeBytesAt(level)
            ? new CheckItem(CheckState.Ok, Loc.F("check.disk.ok", gb, drive))
            : new CheckItem(CheckState.Error, Loc.F("check.disk.no", gb, drive, ml.SizeGbAt(level) + 5), Loc.T("check.disk.hint"), Short: Loc.T("check.short.disk")));

        items.Add(WabbajackService.IsNexusLoggedIn
            ? new CheckItem(CheckState.Ok, Loc.T("check.nexus.ok"))
            // not a stop any more: INSTALL works before the login, the "Before installing" window asks for it
            : new CheckItem(CheckState.Warning, Loc.T("check.nexus.no"), Loc.T("check.nexus.hint"), Short: Loc.T("check.short.nexus")));

        // honest note on how downloading works (wording checked by the legal chat): both ways, same weight, no sales pitch
        // Funky (4): the Nexus Premium / Slow download note only for the modlists whose mods come from Nexus;
        // a Sims modlist (CurseForge) gets its own note, GTA none
        if (!installed && ml.Installer != "gta")
        {
            // the files this player will really confirm (his choice of mods, 18+, language), as "To download" counts
            var files = nexusList ? DiskSpace.FilesToGet(settings, ml) is > 0 and var f ? f : Addons.Base(ml.Id)?.Mods.Count ?? ml.ModCount : ml.ModCount;
            if (nexusList && Addons.Base(ml.Id) != null && DiskSpace.FilesToGet(settings, ml) == 0)
            { } // every archive or mod is already here: no file to confirm, no note about "~229 files"
            else if (ml.Game.Contains("Sims", StringComparison.OrdinalIgnoreCase))
                items.Add(new CheckItem(CheckState.Warning, Loc.T("check.download.how"), Loc.T("check.download.cf")));
            else
                items.Add(new CheckItem(CheckState.Warning, Loc.T("check.download.how"), Loc.F("check.download.hint", files)));
        }

        return items;
    }

    /// <summary>
    /// Before installing (Wabbajack is on disk by now): the game, its version and the DLC must be there.
    /// Throws GameCheckException with a message for the player.
    /// </summary>
    public static async Task EnsureGameReadyAsync(Modlist ml, CancellationToken token)
    {
        await EnsureGameReadyAndGetAsync(ml, token);
    }

    /// <summary>Same as <see cref="EnsureGameReadyAsync"/>, returns the game found.</summary>
    public static async Task<GameInfo> EnsureGameReadyAndGetAsync(Modlist ml, CancellationToken token)
    {
        var game = await FindGameAsync(ml, token);
        // never install into the game itself (or a folder that holds it): it can overwrite or delete the game's files
        if (Modlist.InstallDirOf?.Invoke(ml) is { Length: > 0 } dir && IsGameFolder(dir, ml, game?.Path))
            throw new GameCheckException(Loc.T("check.folder.game") + ". " + Loc.F("check.folder.game.hint", ml.Game, ml.DefaultInstallDir));
        // support 24.12: nor over another modlist the launcher installed there
        if (Modlist.InstallDirOf?.Invoke(ml) is { Length: > 0 } own && Settings.OtherModlistIn(own, ml.Id))
            throw new GameCheckException(Loc.T("inst.wj.overinstall"));
        if (game == null)
            throw new GameCheckException(Loc.F("check.game.no", ml.Game) + ". " + Loc.T("check.game.hint"));
        if (StoreCopy(ml, game.Path)) throw new GameCheckException(Loc.F("check.msstore", ml.Game) + ". " + Loc.T("check.msstore.hint"));
        if (!string.IsNullOrEmpty(ml.GameVersion) && !LaunchWatcher.SameGameVersion(game.Version, ml.GameVersion))
            throw new GameCheckException(Loc.F("check.version.no", game.Version, ml.GameVersion) + ". " + VersionHint(ml, game.Version));
        if (ml.Dlcs is { Count: > 0 })
        {
            if (MissingDlcs(ml, game.Path, optional: false) is { Count: > 0 } noDlc)
                throw new GameCheckException(DlcsMissingText(noDlc) + ". " + Loc.T(noDlc.Count > 1 ? "check.dlcs.hint.many" : "check.dlcs.hint"));
        }
        else if (!string.IsNullOrEmpty(ml.DlcCheckPath) && !DlcPresent(game.Path, ml.DlcCheckPath))
        {
            var dlc = ml.DlcName?.ToString() ?? "DLC";
            throw new GameCheckException(Loc.F("check.dlc.no", dlc) + ". " + Loc.T("check.dlc.hint"));
        }
        if (MissingTools(ml, game.Path).FirstOrDefault() is { } tool)
            throw new GameCheckException(Loc.F("check.tool.no", tool.Name) + ". " + ToolHint(tool));
        return game;
    }
}

/// <summary>The game is missing / wrong version / no DLC — shown to the player as is.</summary>
public sealed class GameCheckException(string message) : Exception(message);
