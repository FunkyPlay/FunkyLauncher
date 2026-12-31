// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.Json;

namespace FunkyLauncher.Core;

public sealed class PreviousInstall
{
    public string Dir { get; set; } = "";
    public string Version { get; set; } = "";
    /// <summary>0.1.19: a modlist updated in place keeps its previous version in &lt;install&gt;\_rollback (not a folder of its own).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool InPlace { get; set; }
}

/// <summary>User settings stored in %LOCALAPPDATA%\FunkyLauncher\settings.json.</summary>
public sealed class Settings
{
    public string Language { get; set; } = "";
    public string SelectedId { get; set; } = "neon-nights";
    /// <summary>The launcher version whose "What's new" the player has already seen (its card is highlighted until then).</summary>
    public string WhatsNewSeen { get; set; } = "";

    /// <summary>Save backups: one before every PLAY; where backups live ("" = %LOCALAPPDATA%\FunkyLauncher\Backups).</summary>
    public bool AutoBackup { get; set; } = true;
    public string BackupDir { get; set; } = "";

    /// <summary>Recording mode options; ShootWallpaperFile "" = the FunkyPlay wallpaper.</summary>
    public bool ShootIcons { get; set; } = true;
    public bool ShootWallpaper { get; set; } = true;
    public bool ShootWindows { get; set; } = true;
    public bool ShootTaskbar { get; set; }
    public string ShootWallpaperFile { get; set; } = "";

    /// <summary>Funky Screen: the Ctrl+Shift+S / F / R keys work from anywhere.</summary>
    public bool ScreenHotkeys { get; set; } = true;

    /// <summary>Software: the player accepted the licenses of programs installed via winget (asked once, before the first install).</summary>
    public bool WingetConsent { get; set; }
    /// <summary>winget ids the consent covered; a program added to the catalog later asks again.</summary>
    public List<string> WingetConsented { get; set; } = new();

    /// <summary>Game mode: programs to close (process names), torrents, power mode, OneDrive, start them again, on PLAY.</summary>
    public List<string> GameApps { get; set; } = new();
    public bool GameTorrents { get; set; } = true;
    public bool GamePower { get; set; } = true;
    public bool GameOneDrive { get; set; }
    public bool GameRelaunch { get; set; } = true;
    public bool GameOnPlay { get; set; }

    /// <summary>Funky Desktops (test, hidden unless enabled with --enable-desktops): on/off and, per virtual desktop id, the icons hidden there.</summary>
    public bool DesktopsBeta { get; set; }
    /// <summary>Also offer beta versions of the launcher (prereleases on GitHub) — the player's choice in Settings.</summary>
    public bool LauncherBeta { get; set; }
    public bool DesktopsOn { get; set; }
    /// <summary>"Play …" items in the tray icon menu; the window closes to the tray.</summary>
    public bool TrayPlay { get; set; }
    /// <summary>launcher theme — accent ("neon" = ours) and background ("dark" = the theme's own), home wallpaper ("" = ours).</summary>
    public string ThemeAccent { get; set; } = "neon";
    public string ThemeBase { get; set; } = "dark";
    public string HomeBg { get; set; } = "";
    /// <summary>The voting server; empty = voting off.</summary>
    public string VoteServer { get; set; } = "https://api.funkylauncher.com/support";
    /// <summary>statistics (Services.Stats): "" not answered, "yes" allowed, "no" not now / switched off.</summary>
    public string StatsConsent { get; set; } = "";
    /// <summary>Launcher version and consent text when the window was last answered.</summary>
    public string StatsAsked { get; set; } = "";
    /// <summary>The statistics number: made only on "Allow", gone after "Delete my data". Not the support chat's or the vote's number.</summary>
    public string StatsInstall { get; set; } = "";
    /// <summary>measurements (Services.Measurements), apart from the statistics' answer: "" not asked, "yes" allowed, "no".</summary>
    public string MeasureConsent { get; set; } = "";
    /// <summary>The day "How did it run?" was last shown for a modlist (yyyy-MM-dd): once a day.</summary>
    public Dictionary<string, string> FeelAsked { get; set; } = new();
    public Dictionary<string, List<string>> DesktopHide { get; set; } = new();

    /// <summary>Privacy: load Telegram news on start / refresh the modlist catalog from GitHub on start.</summary>
    public bool LoadNews { get; set; } = true;
    /// <summary>the Russian text of mods' notifications (Services/ScriptLines); off = English.</summary>
    public bool TranslateNotices { get; set; } = true;
    public bool UpdateCatalog { get; set; } = true;
    /// <summary>The privacy notice was shown on the first start.</summary>
    public bool PrivacyNoticeShown { get; set; }
    /// <summary>0.1.21: the list of the player's own mods in the game folder last shown (per modlist id); shown again only when it changes.</summary>
    public Dictionary<string, string> ForeignModsSeen { get; set; } = new();
    /// <summary>0.1.22: the player's own on/off for single mods of a modlist (modlist id → mod folder → on), over the modlist's defaults.</summary>
    public Dictionary<string, Dictionary<string, bool>> ModChoices { get; set; } = new();
    /// <summary>"Build it yourself" chosen by a player who has another build installed: every mod's on/off by the
    /// catalog's lists, kept for that build's install (the build in use keeps its own ModChoices).</summary>
    public Dictionary<string, Dictionary<string, bool>> CustomDraft { get; set; } = new();
    /// <summary>("Match to my PC"): the last match per modlist (see Services.PcMatch.Record).</summary>
    public Dictionary<string, Services.PcMatch.Record> PcMatch { get; set; } = new();
    /// <summary>The one-time "follow us" window after the first modlist install was shown.</summary>
    public bool SubscribeShown { get; set; }
    /// <summary>the Russian "subscribe" window is shown once per modlist: the ids it was shown for.</summary>
    public List<string> SubscribeShownFor { get; set; } = new();
    /// <summary>pressed "Subscribe" in the Russian window once = the window never shows again, for any modlist.</summary>
    public bool SubscribedRu { get; set; }
    /// <summary>the last "Send a video" consent (date, nick, text version); null = never agreed.</summary>
    public Views.ClipConsentRecord? ClipConsent { get; set; }

    /// <summary>Last window position and size (null = centered default).</summary>
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    /// <summary>Install folder per modlist id.</summary>
    public Dictionary<string, string> InstallDirs { get; set; } = new();
    /// <summary>a modlist installed a second time in its own folder ("funky" / "custom" next to "current"):
    /// id -> kind -> folder. InstallDirs keeps the folder of the build in use, so everything else works as before.</summary>
    public Dictionary<string, Dictionary<string, string>> BuildDirs { get; set; } = new();
    /// <summary>the build in use per modlist ("current" when absent).</summary>
    public Dictionary<string, string> ActiveBuild { get; set; } = new();
    /// <summary>a separate install started and not finished: id -> "kind|kind it was started from".</summary>
    public Dictionary<string, string> BuildStarted { get; set; } = new();
    /// <summary>0.1.30 (Neon in one tile): the variant the player picked for a tile (tile id → modlist id).</summary>
    public Dictionary<string, string> VariantChoice { get; set; } = new();
    /// <summary>the modlists that left a shared tile for their own one and were already looked at (Variants.AfterSplit).</summary>
    public HashSet<string> TilesSplit { get; set; } = new();

    /// <summary>A .wabbajack file the user picked by hand, per modlist id.</summary>
    public Dictionary<string, string> ModlistFiles { get; set; } = new();

    /// <summary>Add-ons (e.g. the 18+ add-on) per add-on id: on/off, level 2, when the age was confirmed. Stays on this PC.</summary>
    public Dictionary<string, AddonPrefs> Addons { get; set; } = new();
    /// <summary>0.1.23 (the author's PC): also keep MO2 profiles "Public - Standard / High / Ultra" next to the main one.</summary>
    public bool TierProfiles { get; set; }

    /// <summary>Language of each modlist ("ru" / "en") the player chose on the install page. Default: the launcher language.</summary>
    public Dictionary<string, string> ModlistLang { get; set; } = new();

    public string LangOf(string modlistId) => AppConfig.NexusEdition ? "en" : // the Nexus version: English only
        ModlistLang.TryGetValue(modlistId, out var l) && l is "ru" or "en" ? l
        // an installed modlist keeps its own language when the launcher's
        // window changes; installs from before 19.12 did not write it down, their Russian pack says it
        : InstalledVersions.ContainsKey(modlistId) && Addons.TryGetValue(modlistId + "-ru", out var ru) ? (ru.On ? "ru" : "en")
        : (Loc.Lang == "en" ? "en" : "ru");

    /// <summary>expansions (catalog "dlcs" ids) not found in the game folder at the last look, per modlist.</summary>
    public Dictionary<string, List<string>> DlcMissing { get; set; } = new();
    /// <summary>expansions whose mods are on in this install, per modlist (set at the first install, grown when the player
    /// agrees to switch an expansion's mods on). Not set = an install from before: every expansion found counts as on.</summary>
    public Dictionary<string, List<string>> DlcOn { get; set; } = new();

    /// <summary>The player ticked "18+ add-on" before installing: offer it right after the install.</summary>
    public HashSet<string> AdultWanted { get; set; } = new();

    /// <summary>the answer of the "Before installing" window to "the modlist has 18+ mods":
    /// "full" (I am 18, install it all), "none" (install without 18+) or "" (not asked yet). Kept on this PC only, with the date;
    /// the player changes it in Settings, a change to "full" shows the window again.</summary>
    public string AdultAnswer { get; set; } = "";
    public DateTime? AdultAnsweredAt { get; set; }
    /// <summary>the player pressed "Done" for "Show 18+ on Nexus" (the launcher cannot see that setting on Nexus).</summary>
    public bool NexusAdultShown { get; set; }
    public bool NoAdult => AdultAnswer == "none";
    /// <summary>the "Logged in without Premium" window (what "Slow download" is) was shown once; not again.</summary>
    public bool NoPremiumExplained { get; set; }
    /// <summary>installs and updates that have not ended, per modlist (see Services.InstallState).</summary>
    public Dictionary<string, Services.InstallRun> InstallRuns { get; set; } = new();
    /// <summary>Nexus asked to wait (its limit): no install starts before this time.</summary>
    public DateTime? NexusWaitUntil { get; set; }

    /// <summary>the last problem the launcher saw and how the last game run ended, for summary.txt.</summary>
    public Services.ReportEvent? LastProblem { get; set; }
    public Services.ReportEvent? LastRun { get; set; }
    /// <summary>modlists installed for the first time whose subscribe window waits for the next start of the launcher.</summary>
    public HashSet<string> SubscribePending { get; set; } = new();
    /// <summary>modlists the player pressed PLAY for at least once (the subscribe window comes only after that).</summary>
    public HashSet<string> PlayedOnce { get; set; } = new();
    /// <summary>take the old game tables out of the installed copy of DreamVoice; off = the author's original
    /// (the switch in Settings and "Restore the original" on the modlist's page are the same thing).</summary>
    public bool VoiceFix { get; set; } = true;
    /// <summary>"the game has no Russian voices" was said before PLAY for these modlists (said once).</summary>
    public HashSet<string> NoVoiceSaid { get; set; } = new();

    /// <summary>0.1.19: "Install anyway" pressed for missing game files — "modlist|game folder|version", not asked again.</summary>
    public HashSet<string> GameFilesAccepted { get; set; } = new();

    /// <summary>0.1.19: modlists whose graphics version the player picked himself. that choice is gone from the page; the saved
    /// value is still read once, by ModChoices.Convert, so a player of 0.1.30 or older keeps the mods he had.</summary>
    public HashSet<string> GraphicsChosen { get; set; } = new();
    /// <summary>modlists whose Standard / High / Ultra pick was turned into single-mod choices (once).</summary>
    public HashSet<string> LevelsConverted { get; set; } = new();
    /// <summary>modlists whose choices came from the old level (the player has not changed the list himself since).</summary>
    public HashSet<string> ChoicesFromLevel { get; set; } = new();

    private static string FilePath => Path.Combine(AppConfig.DataDir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var text = File.ReadAllText(FilePath);
                var s = JsonSerializer.Deserialize<Settings>(text) ?? new Settings();
                // (existing players): which per-modlist fields the file has no line for at all (an older launcher saved it
                // and dropped the fields it doesn't know); only those are taken back from the modlists' own folders
                using var doc = JsonDocument.Parse(text);
                s._dropped = FolderFields.Where(f => !doc.RootElement.TryGetProperty(f, out _)).ToHashSet();
                return s;
            }
        }
        catch
        {
            // a broken file falls back to defaults
        }
        // no settings file, or a broken one: everything the folders keep counts as lost and comes back from them;
        // until then no folder file is written over (an empty choice would replace the player's)
        return new Settings { _dropped = FolderFields.ToHashSet() };
    }

    public void Save()
    {
        SafeFile.CreateDir(AppConfig.DataDir);
        SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        try { WriteFolderStates(); } catch (Exception e) { Services.AppLog.Write("folder state: " + e.Message); }
    }

    // ---- 16.12: the player goes back to an older launcher and then forward again. The older one
    // drops the settings it doesn't know (the mod choice, the expansions…), so each installed modlist keeps them in its own
    // folder too, next to funkylauncher.json, and the newer launcher takes them back from there.

    public const string FolderStateName = "funkylauncher-choices.json";
    private static readonly string[] FolderFields = [nameof(ModChoices), nameof(DlcOn), nameof(DlcMissing), nameof(LevelsConverted), nameof(ChoicesFromLevel)];
    private HashSet<string> _dropped = new();
    /// <summary>Folders whose file could not be read: never written over (the player's choice may still be in it).</summary>
    private readonly HashSet<string> _unreadable = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The modlists and their folders (set at start from the catalog); null = no folder states (tests, tools).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Func<IEnumerable<(string Id, string Dir)>>? Folders { get; set; }

    private sealed class FolderState
    {
        public string Modlist { get; set; } = "";
        public Dictionary<string, bool>? ModChoices { get; set; }
        public List<string>? DlcOn { get; set; }
        public List<string>? DlcMissing { get; set; }
        public bool LevelsConverted { get; set; }
        public bool ChoicesFromLevel { get; set; }
    }

    private void WriteFolderStates()
    {
        if (Folders == null || _dropped.Count > 0) return; // not taken back yet: nothing is written over
        foreach (var (id, dir) in Folders())
        {
            if (string.IsNullOrWhiteSpace(dir) || !File.Exists(Path.Combine(dir, MarkerName))) continue; // installed ones only
            if (_unreadable.Contains(dir) || OtherModlistIn(dir, id)) continue; // never this modlist's choices into another modlist's folder
            var st = new FolderState
            {
                Modlist = id,
                ModChoices = ModChoices.TryGetValue(id, out var c) ? c : null,
                DlcOn = DlcOn.TryGetValue(id, out var on) ? on : null,
                DlcMissing = DlcMissing.TryGetValue(id, out var miss) ? miss : null,
                LevelsConverted = LevelsConverted.Contains(id),
                ChoicesFromLevel = ChoicesFromLevel.Contains(id),
            };
            var f = Path.Combine(dir, FolderStateName);
            var json = JsonSerializer.Serialize(st, new JsonSerializerOptions { WriteIndented = true });
            // one folder that can't be written does not stop the others
            try { if (!File.Exists(f) || File.ReadAllText(f) != json) SafeFile.WriteAllText(f, json); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Services.AppLog.Write("folder state: " + e.Message); }
        }
    }

    /// <summary>Takes back what an older launcher dropped, from the modlists' folders. Returns how many modlists got something back.</summary>
    public int RestoreFromFolders()
    {
        if (Folders == null || _dropped.Count == 0) return 0;
        var n = 0;
        foreach (var (id, dir) in Folders())
        {
            var f = string.IsNullOrWhiteSpace(dir) ? "" : Path.Combine(dir, FolderStateName);
            if (f.Length == 0 || !File.Exists(f)) continue;
            FolderState? st;
            try { st = JsonSerializer.Deserialize<FolderState>(File.ReadAllText(f)); }
            catch (Exception e) { _unreadable.Add(dir); Services.AppLog.Write($"settings: {f} not read, left as it is: {e.Message}"); continue; }
            if (st == null || st.Modlist != id) continue;
            var got = false;
            if (_dropped.Contains(nameof(ModChoices)) && st.ModChoices != null) { ModChoices[id] = new(st.ModChoices, StringComparer.OrdinalIgnoreCase); got = true; }
            if (_dropped.Contains(nameof(DlcOn)) && st.DlcOn != null) { DlcOn[id] = st.DlcOn; got = true; }
            if (_dropped.Contains(nameof(DlcMissing)) && st.DlcMissing != null) { DlcMissing[id] = st.DlcMissing; got = true; }
            if (_dropped.Contains(nameof(LevelsConverted)) && st.LevelsConverted) { LevelsConverted.Add(id); got = true; }
            if (_dropped.Contains(nameof(ChoicesFromLevel)) && st.ChoicesFromLevel) { ChoicesFromLevel.Add(id); got = true; }
            if (got) { n++; Services.AppLog.Write($"settings: {id} taken back from its folder (an older launcher had dropped it)"); }
        }
        _dropped.Clear();
        if (n > 0) Save();
        return n;
    }

    public string InstallDir(Modlist m) =>
        InstallDirs.TryGetValue(m.Id, out var d) && !string.IsNullOrWhiteSpace(d) ? d : m.FormerInstallDirs.FirstOrDefault(Directory.Exists) ?? m.DefaultInstallDir;

    /// <summary>the folder shown to the player and opened by "Folder": GTA V mods go into the game folder, not InstallDir.</summary>
    public string ShownDir(Modlist m) =>
        m.Installer == "gta" && InstallDirs.TryGetValue(Services.GtaInstallService.GameKey, out var g) && !string.IsNullOrWhiteSpace(g) ? g : InstallDir(m);

    /// <summary>a path typed by hand may hold %USERPROFILE% or quotes (Explorer's "Copy as path").</summary>
    public void SetInstallDir(Modlist m, string dir) { InstallDirs[m.Id] = Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"').Trim()); Save(); }

    /// <summary>
    /// (support, Atomic Nights on 0.1.30): the archives folder is fixed at the first install, so a player whose folder
    /// could not be written to chose another one and the archives still went to the old place. While nothing is installed,
    /// an archives folder left behind by another modlist folder is let go when it holds no archives or can't be written to;
    /// with archives in it, it stays (they are not downloaded twice). Called when the player changes the folder and when he
    /// presses INSTALL. True = the archives now go with the modlist folder.
    /// </summary>
    /// (support #1137): not by the old InstalledVersions record. A player whose build folder was deleted kept that record
    /// (0.1.30, the 2.51 beta), so a folder that no longer exists stayed his archives folder for good. What counts is a build in
    /// the folder; archives already downloaded still stay (HoldsArchives).
    public bool FreeDownloads(Modlist m)
    {
        if (m.Installer == "gta" || IsInstalled(m)) return false;
        if (!DownloadDirs.TryGetValue(m.Id, out var old) || string.IsNullOrWhiteSpace(old)) return false;
        if (SameDir(old, Path.Combine(InstallDir(m), "downloads"))) return false;
        if (HoldsArchives(old) && Services.PreInstall.CannotWrite(old) == null) return false;
        DownloadDirs.Remove(m.Id);
        Save();
        Services.AppLog.Write($"archives {m.Id}: {old} let go (no archives there or no writing), now {DownloadsDir(m)}");
        TakeMo2(old, DownloadsDir(m));
        return true;
    }

    /// <summary>(Cyberpunk 2.51 test: "nothing to download", then 143 MB came): Mod Organizer's whole archive goes to the
    /// new folder too, as a second name of the file or a copy; the old folder keeps its own. The install checks its SHA-256.</summary>
    private static void TakeMo2(string from, string to)
    {
        if (Catalog.Mo2 is not { Size: > 0 } mo2) return;
        string src = Path.Combine(from, mo2.FileName), dst = Path.Combine(to, mo2.FileName);
        var copying = false;
        try
        {
            if (!File.Exists(src) || new FileInfo(src).Length != mo2.Size || File.Exists(dst)) return;
            SafeFile.CreateDir(to);
            if (!HardLink.TryCreate(dst, src)) { copying = true; SafeFile.Copy(src, dst); }
            Services.AppLog.Write($"archives: {mo2.FileName} taken from {from}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Services.AppLog.Write($"archives: {mo2.FileName} not taken from {from}: {e.Message}");
            if (copying) try { SafeFile.Delete(dst); } catch { } // a half copy, made right here
        }
    }

    /// <summary>Mod Organizer's own archive and unfinished parts do not count: they come again by themselves.</summary>
    private static bool HoldsArchives(string dir)
    {
        try
        {
            return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(f =>
                !Path.GetFileName(f).StartsWith("Mod.Organizer", StringComparison.OrdinalIgnoreCase)
                && Path.GetExtension(f).ToLowerInvariant() is not (".addon-part" or ".crdownload" or ".tmp" or ".meta" or ".json")
                && new FileInfo(f).Length > 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Modlist version installed in the current folder, per modlist id.</summary>
    public Dictionary<string, string> InstalledVersions { get; set; } = new();

    /// <summary>Mod archives folder, fixed at the first install so updates reuse the same archives.</summary>
    public Dictionary<string, string> DownloadDirs { get; set; } = new();

    /// <summary>The previous working version kept after an update (for rollback), per modlist id.</summary>
    public Dictionary<string, PreviousInstall> Previous { get; set; } = new();

    public string DownloadsDir(Modlist m)
    {
        if (DownloadDirs.TryGetValue(m.Id, out var d) && !string.IsNullOrWhiteSpace(d)) return d;
        // ("Для чего мы все это качаем, если у меня все это на компьютере есть?"): the variants of one tile
        // (Neon 2.5 and the 2.51 beta) share most mods, so a variant starts with the archives folder of the other one
        // and downloads only what is not there yet. The installed variant's folder first.
        foreach (var v in Catalog.FamilyOf(m).Where(v => v.Id != m.Id).OrderByDescending(IsInstalled))
            if (DownloadDirs.TryGetValue(v.Id, out var o) && !string.IsNullOrWhiteSpace(o) && Directory.Exists(o)) return o;
        return Path.Combine(InstallDir(m), "downloads");
    }

    /// <summary>The archives folder is the one of another variant of this tile (shared, see <see cref="DownloadsDir"/>).</summary>
    public bool SharedDownloads(Modlist m) =>
        Catalog.FamilyOf(m).Any(v => v.Id != m.Id && DownloadDirs.TryGetValue(v.Id, out var o) && SameDir(o, DownloadsDir(m)));

    /// <summary>File the launcher writes into a folder after it installed (or checked) the modlist there.</summary>
    public const string MarkerName = "funkylauncher.json";

    private static bool HasMo2(string dir) =>
        !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, "ModOrganizer.exe"));

    /// <summary>Installed = Mod Organizer is there AND the launcher put it there (marker file).</summary>
    public static bool IsInstalledIn(string dir) => HasMo2(dir) && File.Exists(Path.Combine(dir, MarkerName));

    private static readonly Dictionary<string, (DateTime At, string Owner)> _owners = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The modlist id written in the folder's marker; "" = no marker, an old one without the id, or unreadable.</summary>
    public static string MarkerOwner(string dir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dir)) return "";
            var f = Path.Combine(dir, MarkerName);
            if (!File.Exists(f)) return "";
            var at = File.GetLastWriteTimeUtc(f);
            lock (_owners) if (_owners.TryGetValue(f, out var c) && c.At == at) return c.Owner;
            string owner;
            using (var d = JsonDocument.Parse(File.ReadAllText(f)))
                owner = d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("modlist", out var x)
                    && x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "";
            lock (_owners) _owners[f] = (at, owner);
            return owner;
        }
        catch { return ""; }
    }

    /// <summary>
    /// Support 24.12 (Neon Nights 0.1.12 in a folder that Runner Nights pointed to as well): the launcher installed ANOTHER
    /// modlist of the catalog into this folder. Such a folder is never "this modlist, installed": no PLAY, no check by this
    /// modlist's lists, no install over it. A marker without an id (old launchers) or with an unknown id does not count.
    /// </summary>
    public static bool OtherModlistIn(string dir, string modlistId) =>
        IsInstalledIn(dir) && MarkerOwner(dir) is { Length: > 0 } o && o != modlistId && Catalog.Find(o) != null;

    /// <summary>The chosen version of a modlist with High / Ultra packs: 0 Standard, 1 High, 2 Ultra (the packs' switches).</summary>
    public int VersionLevel(Modlist m) =>
        Addons.TryGetValue(m.Id + "-heavy", out var u) && u.On ? 2 : Addons.TryGetValue(m.Id + "-high", out var h) && h.On ? 1 : 0;

    public bool IsInstalled(Modlist m) =>
        m.Installer == "gta" ? Services.GtaInstallService.IsInstalled(this) : IsInstalledIn(InstallDir(m)) && !OtherModlistIn(InstallDir(m), m.Id);

    /// <summary>
    /// A modlist folder the launcher did not install (left from an old launcher version or copied by hand):
    /// no PLAY button for it — the player either verifies it ("check and use") or installs again.
    /// </summary>
    public bool FoundUnknown(Modlist m) => HasMo2(InstallDir(m)) && !IsInstalled(m) && !Interrupted(m) && !OtherModlistIn(InstallDir(m), m.Id);

    /// <summary>0.1.27: a first install the launcher started, per modlist id (folder). Cleared when the install finishes.</summary>
    public Dictionary<string, string> InstallStarted { get; set; } = new();

    public void MarkStarted(Modlist m) { InstallStarted[m.Id] = InstallDir(m); Save(); }

    /// <summary>
    /// 0.1.27: the launcher started installing this modlist into its folder and the install stopped
    /// (Stop, closed launcher, error). Not "someone else's modlist": one CONTINUE button, already downloaded mods are reused.
    /// Installs started by 0.1.26 and older left no note: then the mod archives folder the launcher fixed at that first
    /// install inside this folder, with no version ever installed, says the same.
    /// </summary>
    public bool Interrupted(Modlist m)
    {
        if (m.Installer == "gta" || IsInstalled(m)) return false;
        var dir = InstallDir(m);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
        if (OtherModlistIn(dir, m.Id)) return false; // another modlist stands there: nothing of this one to continue
        if (InstallStarted.TryGetValue(m.Id, out var d) && SameDir(d, dir)) return true;
        return !InstalledVersions.ContainsKey(m.Id) && DownloadDirs.TryGetValue(m.Id, out var dl)
            && SameDir(Path.GetDirectoryName(dl.TrimEnd('\\', '/')) ?? "", dir);
    }

    private static bool SameDir(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    /// <summary>Remembers that this folder holds a working modlist of this version.</summary>
    public void MarkInstalled(Modlist m, string dir, string version, bool notify = true)
    {
        var old = InstalledVersions.TryGetValue(m.Id, out var ov) && ov.Length > 0 ? ov : null;
        if (m.Installer != "gta" && !ModlistLang.ContainsKey(m.Id)) ModlistLang[m.Id] = LangOf(m.Id); // before the version is written (see LangOf)
        SafeFile.WriteAllText(Path.Combine(dir, MarkerName), JsonSerializer.Serialize(
            new { modlist = m.Id, version, date = DateTime.Now.ToString("yyyy-MM-dd HH:mm") },
            new JsonSerializerOptions { WriteIndented = true }));
        InstalledVersions[m.Id] = version;
        InstallStarted.Remove(m.Id);
        Save();
        if (notify) try { Installed?.Invoke(this, m, old, version); } catch { /* a listener never breaks an install */ }
    }

    /// <summary>A modlist was installed or updated: (settings, modlist, old version or null, new version).</summary>
    public static event Action<Settings, Modlist, string?, string>? Installed;

    /// <summary>Installed version; installs made before version tracking count as the catalog version. settings lost
    /// (Windows reinstalled, the folder picked again): the version written in the folder itself, else an old build would count as
    /// the newest one and be checked and repaired by the newest lists.</summary>
    public string? InstalledVersion(Modlist m) =>
        !IsInstalled(m) ? null : InstalledVersions.TryGetValue(m.Id, out var v) && v.Length > 0 ? v : FolderVersion(m) ?? m.Version;

    private string? FolderVersion(Modlist m)
    {
        try
        {
            var f = Path.Combine(InstallDir(m), MarkerName);
            if (m.Installer == "gta" || !File.Exists(f)) return null;
            using var d = JsonDocument.Parse(File.ReadAllText(f));
            string? Of(string k) => d.RootElement.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
            return Of("modlist") == m.Id && Of("version") is { Length: > 0 } v ? v : null;
        }
        catch { return null; }
    }

    /// <summary>The catalog has another version than the one installed (shown in the library as "X available").</summary>
    public bool NewerVersion(Modlist m) => m.IsReleased && IsInstalled(m) && m.Version.Length > 0 && InstalledVersion(m) != m.Version;

    /// <summary>The installed build is updated in place. never "Current" of a game with the build cards: it
    /// stays as the player has it, the new version goes in only as "Funky's modlist", in its own folder.</summary>
    public bool NeedsUpdate(Modlist m) => NewerVersion(m) && !Services.SeparateBuild.KeepsCurrent(this, m);

    /// <summary>Folder for a new version: "C:\Games\NeonNights" → "C:\Games\NeonNights-0.2.0".</summary>
    public string UpdateDir(Modlist m)
    {
        var dir = InstallDir(m).TrimEnd('\\', '/');
        var old = InstalledVersion(m);
        if (!string.IsNullOrEmpty(old) && dir.EndsWith("-" + old)) dir = dir[..^(old.Length + 1)];
        return dir + "-" + m.Version;
    }

    public PreviousInstall? PreviousOf(Modlist m) =>
        Previous.TryGetValue(m.Id, out var p) && IsInstalledIn(p.Dir) ? p
        // 0.1.19: a modlist the launcher installs itself updates in place — its previous version is kept inside the install
        : Services.Mo2Profile.IsNexusList(m) && IsInstalled(m) && Services.ModlistRollback.Kept(InstallDir(m)) is { } k
            ? new PreviousInstall { Dir = Path.Combine(InstallDir(m), Services.ModlistRollback.StoreName), Version = k.Version, InPlace = true }
        : null;

    /// <summary>Swaps the current and the previous version (rollback, or back to the newer one).</summary>
    public void SwapWithPrevious(Modlist m)
    {
        var prev = PreviousOf(m) ?? throw new InvalidOperationException("no previous version");
        Previous[m.Id] = new PreviousInstall { Dir = InstallDir(m), Version = InstalledVersion(m) ?? "" };
        InstallDirs[m.Id] = prev.Dir;
        InstalledVersions[m.Id] = prev.Version;
        Save();
    }

    /// <summary>Where a downloaded .wabbajack file for this modlist version is kept.</summary>
    public static string CachedWabbajack(Modlist m) =>
        Path.Combine(AppConfig.DataDir, "modlists", m.Id, $"{m.Version}.wabbajack");

    /// <summary>Finds the .wabbajack file: picked by hand, downloaded for this version, next to the exe.</summary>
    public string? ResolveWabbajack(Modlist m)
    {
        ModlistFiles.TryGetValue(m.Id, out var picked);
        var candidates = new[]
        {
            picked,
            CachedWabbajack(m),
            string.IsNullOrEmpty(m.WabbajackFile) ? null : Path.Combine(AppContext.BaseDirectory, m.WabbajackFile),
        };
        return candidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
    }
}
