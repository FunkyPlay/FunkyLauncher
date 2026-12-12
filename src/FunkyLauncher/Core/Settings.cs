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
    /// <summary>27.11 (free, Funky): "Play …" items in the tray icon menu; the window closes to the tray.</summary>
    public bool TrayPlay { get; set; }
    /// <summary>27.11 (free, Funky): launcher theme — accent ("neon" = ours) and background ("dark" = the theme's own), home wallpaper ("" = ours).</summary>
    public string ThemeAccent { get; set; } = "neon";
    public string ThemeBase { get; set; } = "dark";
    public string HomeBg { get; set; } = "";
    /// <summary>The voting server (https://…, the bots team, 01.12); empty = voting off.</summary>
    public string VoteServer { get; set; } = "https://api.funkylauncher.com/support";
    public Dictionary<string, List<string>> DesktopHide { get; set; } = new();

    /// <summary>Privacy: load Telegram news on start / refresh the modlist catalog from GitHub on start.</summary>
    public bool LoadNews { get; set; } = true;
    public bool UpdateCatalog { get; set; } = true;
    /// <summary>The privacy notice was shown on the first start.</summary>
    public bool PrivacyNoticeShown { get; set; }
    /// <summary>0.1.21: the list of the player's own mods in the game folder last shown (per modlist id); shown again only when it changes.</summary>
    public Dictionary<string, string> ForeignModsSeen { get; set; } = new();
    /// <summary>0.1.22: the player's own on/off for single mods of a modlist (modlist id → mod folder → on), over the modlist's defaults.</summary>
    public Dictionary<string, Dictionary<string, bool>> ModChoices { get; set; } = new();
    /// <summary>The one-time "follow us" window after the first modlist install was shown.</summary>
    public bool SubscribeShown { get; set; }
    /// <summary>11.12: the Russian "subscribe" window is shown once per modlist: the ids it was shown for.</summary>
    public List<string> SubscribeShownFor { get; set; } = new();
    /// <summary>11.12 (Legal): pressed "Subscribe" in the Russian window once = the window never shows again, for any modlist.</summary>
    public bool SubscribedRu { get; set; }
    /// <summary>08.12 (Legal, item 11): the last "Send a video" consent (date, nick, text version); null = never agreed.</summary>
    public Views.ClipConsentRecord? ClipConsent { get; set; }

    /// <summary>Last window position and size (null = centered default).</summary>
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    /// <summary>Install folder per modlist id.</summary>
    public Dictionary<string, string> InstallDirs { get; set; } = new();
    /// <summary>0.1.30 (Neon in one tile): the variant the player picked for a tile (tile id → modlist id).</summary>
    public Dictionary<string, string> VariantChoice { get; set; } = new();

    /// <summary>A .wabbajack file the user picked by hand, per modlist id.</summary>
    public Dictionary<string, string> ModlistFiles { get; set; } = new();

    /// <summary>Add-ons (e.g. the 18+ add-on) per add-on id: on/off, level 2, when the age was confirmed. Stays on this PC.</summary>
    public Dictionary<string, AddonPrefs> Addons { get; set; } = new();
    /// <summary>0.1.23 (the author's PC): also keep MO2 profiles "Public - Standard / High / Ultra" next to the main one.</summary>
    public bool TierProfiles { get; set; }

    /// <summary>Language of each modlist ("ru" / "en") the player chose on the install page. Default: the launcher language.</summary>
    public Dictionary<string, string> ModlistLang { get; set; } = new();

    public string LangOf(string modlistId) => AppConfig.NexusEdition ? "en" : // the Nexus version: English only
        ModlistLang.TryGetValue(modlistId, out var l) && l is "ru" or "en" ? l : (Loc.Lang == "en" ? "en" : "ru");

    /// <summary>The player ticked "18+ add-on" before installing: offer it right after the install.</summary>
    public HashSet<string> AdultWanted { get; set; } = new();

    /// <summary>0.1.19: "Install anyway" pressed for missing game files — "modlist|game folder|version", not asked again.</summary>
    public HashSet<string> GameFilesAccepted { get; set; } = new();

    /// <summary>0.1.19: modlists whose graphics version the player picked himself (Lightweight is no longer picked in advance).</summary>
    public HashSet<string> GraphicsChosen { get; set; } = new();

    private static string FilePath => Path.Combine(AppConfig.DataDir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch
        {
            // a broken file falls back to defaults
        }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(AppConfig.DataDir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public string InstallDir(Modlist m) =>
        InstallDirs.TryGetValue(m.Id, out var d) && !string.IsNullOrWhiteSpace(d) ? d : m.DefaultInstallDir;

    /// <summary>10.12: the folder shown to the player and opened by "Folder": GTA V mods go into the game folder, not InstallDir.</summary>
    public string ShownDir(Modlist m) =>
        m.Installer == "gta" && InstallDirs.TryGetValue(Services.GtaInstallService.GameKey, out var g) && !string.IsNullOrWhiteSpace(g) ? g : InstallDir(m);

    public void SetInstallDir(Modlist m, string dir) { InstallDirs[m.Id] = dir.Trim(); Save(); }

    /// <summary>Modlist version installed in the current folder, per modlist id.</summary>
    public Dictionary<string, string> InstalledVersions { get; set; } = new();

    /// <summary>Mod archives folder, fixed at the first install so updates reuse the same archives.</summary>
    public Dictionary<string, string> DownloadDirs { get; set; } = new();

    /// <summary>The previous working version kept after an update (for rollback), per modlist id.</summary>
    public Dictionary<string, PreviousInstall> Previous { get; set; } = new();

    public string DownloadsDir(Modlist m)
    {
        if (DownloadDirs.TryGetValue(m.Id, out var d) && !string.IsNullOrWhiteSpace(d)) return d;
        // Funky 12.12 ("Для чего мы все это качаем, если у меня все это на компьютере есть?"): the variants of one tile
        // (Neon 2.5 and the 2.51 beta) share most mods, so a variant starts with the archives folder of the other one
        // and downloads only what is not there yet. The installed variant's folder first.
        foreach (var v in Catalog.VariantsOf(m).Where(v => v.Id != m.Id).OrderByDescending(IsInstalled))
            if (DownloadDirs.TryGetValue(v.Id, out var o) && !string.IsNullOrWhiteSpace(o) && Directory.Exists(o)) return o;
        return Path.Combine(InstallDir(m), "downloads");
    }

    /// <summary>The archives folder is the one of another variant of this tile (shared, see <see cref="DownloadsDir"/>).</summary>
    public bool SharedDownloads(Modlist m) =>
        Catalog.VariantsOf(m).Any(v => v.Id != m.Id && DownloadDirs.TryGetValue(v.Id, out var o) && SameDir(o, DownloadsDir(m)));

    /// <summary>File the launcher writes into a folder after it installed (or checked) the modlist there.</summary>
    public const string MarkerName = "funkylauncher.json";

    private static bool HasMo2(string dir) =>
        !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, "ModOrganizer.exe"));

    /// <summary>Installed = Mod Organizer is there AND the launcher put it there (marker file).</summary>
    public static bool IsInstalledIn(string dir) => HasMo2(dir) && File.Exists(Path.Combine(dir, MarkerName));

    /// <summary>The chosen version of a modlist with High / Ultra packs: 0 Standard, 1 High, 2 Ultra (the packs' switches).</summary>
    public int VersionLevel(Modlist m) =>
        Addons.TryGetValue(m.Id + "-heavy", out var u) && u.On ? 2 : Addons.TryGetValue(m.Id + "-high", out var h) && h.On ? 1 : 0;

    public bool IsInstalled(Modlist m) =>
        m.Installer == "gta" ? Services.GtaInstallService.IsInstalled(this) : IsInstalledIn(InstallDir(m));

    /// <summary>
    /// A modlist folder the launcher did not install (left from an old launcher version or copied by hand):
    /// no PLAY button for it — the player either verifies it ("check and use") or installs again.
    /// </summary>
    public bool FoundUnknown(Modlist m) => HasMo2(InstallDir(m)) && !IsInstalled(m) && !Interrupted(m);

    /// <summary>0.1.27: a first install the launcher started, per modlist id (folder). Cleared when the install finishes.</summary>
    public Dictionary<string, string> InstallStarted { get; set; } = new();

    public void MarkStarted(Modlist m) { InstallStarted[m.Id] = InstallDir(m); Save(); }

    /// <summary>
    /// 0.1.27 (PlayGround 01.12): the launcher started installing this modlist into its folder and the install stopped
    /// (Stop, closed launcher, error). Not "someone else's modlist": one CONTINUE button, already downloaded mods are reused.
    /// Installs started by 0.1.26 and older left no note: then the mod archives folder the launcher fixed at that first
    /// install inside this folder, with no version ever installed, says the same.
    /// </summary>
    public bool Interrupted(Modlist m)
    {
        if (m.Installer == "gta" || IsInstalled(m)) return false;
        var dir = InstallDir(m);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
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
        File.WriteAllText(Path.Combine(dir, MarkerName), JsonSerializer.Serialize(
            new { modlist = m.Id, version, date = DateTime.Now.ToString("yyyy-MM-dd HH:mm") },
            new JsonSerializerOptions { WriteIndented = true }));
        InstalledVersions[m.Id] = version;
        InstallStarted.Remove(m.Id);
        Save();
        if (notify) try { Installed?.Invoke(this, m, old, version); } catch { /* a listener never breaks an install */ }
    }

    /// <summary>A modlist was installed or updated: (settings, modlist, old version or null, new version).</summary>
    public static event Action<Settings, Modlist, string?, string>? Installed;

    /// <summary>Installed version; installs made before version tracking count as the catalog version.</summary>
    public string? InstalledVersion(Modlist m) =>
        !IsInstalled(m) ? null : InstalledVersions.TryGetValue(m.Id, out var v) && v.Length > 0 ? v : m.Version;

    public bool NeedsUpdate(Modlist m) => m.IsReleased && IsInstalled(m) && m.Version.Length > 0 && InstalledVersion(m) != m.Version;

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
