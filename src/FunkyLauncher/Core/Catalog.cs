// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FunkyLauncher.Core;

/// <summary>Text in two languages.</summary>
public sealed class LocText
{
    [JsonPropertyName("ru")] public string Ru { get; set; } = "";
    [JsonPropertyName("en")] public string En { get; set; } = "";
    public override string ToString() => Loc.Lang == "en" && En.Length > 0 ? En : Ru;
}

/// <summary>A free add-on or tool of the game the modlist needs: its name, files that prove it is there (";"), an own hint.</summary>
public sealed class RequiredTool
{
    [JsonPropertyName("name")] public LocText Name { get; set; } = new();
    /// <summary>Paths inside the game folder, ";"-separated; all must exist.</summary>
    [JsonPropertyName("check")] public string Check { get; set; } = "";
    [JsonPropertyName("hint")] public LocText? Hint { get; set; }
    /// <summary>"dlcs" only: the expansion's id used by the mods' "needsDlc".</summary>
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// <summary>"dlcs" only: without it the modlist still installs, its mods stay off (a warning, not a stop).</summary>
    [JsonPropertyName("optional")] public bool Optional { get; set; }
}

/// <summary>0.1.19: a key file of the game checked before installing — must be there; size / checksums of known copies are optional.</summary>
public sealed class GameFileRef
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("size")] public long? Size { get; set; }
    [JsonPropertyName("sha256")] public List<string>? Sha256 { get; set; }
}

/// <summary>One modlist (project) in the catalog.</summary>
public sealed class Modlist
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// <summary>the 18+ part of this modlist has sexual themes (the age window and the in-build 18+ window say so).
    /// Every modlist with 18+ mods states it explicitly (a test fails if not); unset reads as true, the fuller warning.</summary>
    [JsonPropertyName("sexualThemes")] public bool? SexualThemes { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("author")] public string Author { get; set; } = "Funky";
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "released"; // released | soon

    /// <summary>Game name exactly as wabbajack-cli list-games prints it.</summary>
    [JsonPropertyName("game")] public string Game { get; set; } = "";
    [JsonPropertyName("gameVersion")] public string GameVersion { get; set; } = "";
    [JsonPropertyName("dlcName")] public LocText? DlcName { get; set; }
    /// <summary>Folder inside the game that proves the DLC is installed (relative path).</summary>
    [JsonPropertyName("dlcCheckPath")] public string? DlcCheckPath { get; set; }
    /// <summary>(Starfield: Shattered Space and Terran Armada): every expansion the modlist needs, each with its own proof file,
    /// so the check names the one that is missing. Older launchers skip the field and check only <see cref="DlcCheckPath"/>.</summary>
    [JsonPropertyName("dlcs")] public List<RequiredTool>? Dlcs { get; set; }
    /// <summary>0.1.16: free game add-ons / tools the modlist needs in the game folder (e.g. REDmod). Older launchers skip the field.</summary>
    [JsonPropertyName("requiredTools")] public List<RequiredTool>? RequiredTools { get; set; }
    /// <summary>0.1.19: key game files checked on this PC before installing (missing = a warning and a question). Older launchers skip it.</summary>
    [JsonPropertyName("gameFiles")] public List<GameFileRef>? GameFiles { get; set; }

    [JsonPropertyName("tag")] public LocText Tag { get; set; } = new();
    [JsonPropertyName("description")] public LocText Description { get; set; } = new();
    /// <summary>Full description shown under "More ▾" in the library.</summary>
    [JsonPropertyName("details")] public LocText? Details { get; set; }
    /// <summary>Requirements block (game version, recommended PC, disk space).</summary>
    [JsonPropertyName("requirements")] public LocText? Requirements { get; set; }

    /// <summary>Banner: "res:/Assets/x.jpg" for a bundled image or an https URL.</summary>
    [JsonPropertyName("banner")] public string Banner { get; set; } = "";

    [JsonPropertyName("wabbajackFile")] public string WabbajackFile { get; set; } = "";
    [JsonPropertyName("wabbajackUrl")] public string? WabbajackUrl { get; set; }
    [JsonPropertyName("sizeGb")] public int SizeGb { get; set; } = 40;
    [JsonPropertyName("modCount")] public int ModCount { get; set; }
    /// <summary>"Tested for stability" (with the PC it was tested on) only for a modlist that has test results.</summary>
    [JsonPropertyName("stableTested")] public bool StableTested { get; set; }

    [JsonPropertyName("mo2Profile")] public string Mo2Profile { get; set; } = "Wabbajack";
    [JsonPropertyName("mo2Executable")] public string Mo2Executable { get; set; } = "";

    /// <summary>
    /// "wabbajack" (default): installed from a .wabbajack file. "nexus": installed by the launcher itself from the Nexus
    /// lists in addons/ (&lt;id&gt;-main.json + packs + &lt;id&gt;-order.json) into a fresh portable MO2 — for games whose
    /// files Wabbajack would reject (a game version it does not know).
    /// </summary>
    [JsonPropertyName("installer")] public string Installer { get; set; } = "wabbajack";
    /// <summary>
    /// The installer for launchers from 0.1.12 on (older ones keep using "installer"): lets a modlist move from
    /// Wabbajack to the launcher's own installer without breaking older launchers that read the same online catalog.
    /// </summary>
    [JsonPropertyName("ownInstaller")] public string InstallerNext { get; set; } = "";
    /// <summary>Folder of the game exe inside the game folder (Cyberpunk: "bin\\x64"); empty = the game folder itself.</summary>
    [JsonPropertyName("gameExeDir")] public string GameExeDir { get; set; } = "";
    /// <summary>MO2 profile-local saves / INIs for a fresh instance (Starfield: yes; Cyberpunk keeps saves in Saved Games).</summary>
    [JsonPropertyName("mo2LocalSaves")] public bool Mo2LocalSaves { get; set; } = true;
    [JsonPropertyName("mo2LocalInis")] public bool Mo2LocalInis { get; set; } = true;
    /// <summary>The game exe relative to the game folder (with <see cref="GameExeDir"/>).</summary>
    public string GameExePath => GameExeDir.Length > 0 ? Path.Combine(GameExeDir, GameExe) : GameExe;
    /// <summary>MO2's game name for ModOrganizer.ini (e.g. "Starfield").</summary>
    [JsonPropertyName("mo2GameName")] public string Mo2GameName { get; set; } = "";
    /// <summary>The profile's game INI the launcher writes (e.g. "StarfieldCustom.ini").</summary>
    [JsonPropertyName("mo2IniName")] public string Mo2IniName { get; set; } = "";
    /// <summary>
    /// Every game INI MO2 keeps per profile (e.g. "StarfieldPrefs.ini"). Missing ones are copied from
    /// Documents\My Games\&lt;myGamesFolder&gt; (or created empty) so MO2 shows no "missing INI files" warning.
    /// </summary>
    [JsonPropertyName("mo2ProfileInis")] public List<string> Mo2ProfileInis { get; set; } = new();
    [JsonPropertyName("myGamesFolder")] public string MyGamesFolder { get; set; } = "";
    /// <summary>A Russian voice-over we may only link to (its authors did not allow installing it): shown as a button for the Russian version.</summary>
    [JsonPropertyName("voiceLink")] public string VoiceLink { get; set; } = "";
    /// <summary>(0.1.30): the voice-over file the player downloads on the authors' page in their own browser and
    /// gives the launcher ("I already have it"); the launcher checks it and puts it into the modlist as the player's own mod.</summary>
    [JsonPropertyName("voiceFile")] public VoiceFile? VoiceFile { get; set; }
    /// <summary>the last update as the passport counts it ("What's new"), for the "Last update" plate:
    /// the number is shown only for exactly this step, never a folder count.</summary>
    [JsonPropertyName("lastUpdate")] public LastUpdateInfo? LastUpdate { get; set; }
    /// <summary>from this version on the build has our own mods in place of authors' mods.
    /// A build installed before it stays as "Current" with its own mods; the new one goes in beside it as "Funky's modlist"
    /// (GTA: by switching builds). Empty = every new version updates in place. For GTA it is the version of the main list.</summary>
    [JsonPropertyName("ownModsFrom")] public string OwnModsFrom { get; set; } = "";
    /// <summary>(27): the sites where this modlist lies (PlayGround, VGTimes, ModDB, later Nexus) — "Rate the modlist
    /// where you got it" in About lists them; a new site needs no new launcher. lang: "ru" / "en" / "" (both).</summary>
    [JsonPropertyName("sites")] public List<ModlistSite> Sites { get; set; } = new();
    /// <summary>MO2 executables for a fresh instance; binary is relative to the game folder. The first one is PLAY.</summary>
    [JsonPropertyName("mo2Executables")] public List<Mo2Exe> Mo2Executables { get; set; } = new();
    /// <summary>Folders the game may be in when no store reports it (relative to drive roots, e.g. "Games\\Starfield").</summary>
    [JsonPropertyName("gameFolderHints")] public List<string> GameFolderHints { get; set; } = new();
    /// <summary>Steam app id — finds the game in any Steam library.</summary>
    [JsonPropertyName("steamAppId")] public string SteamAppId { get; set; } = "";
    /// <summary>The game's shader cache files/folders for "Reset shader cache" ({LocalAppData}, {Documents}, {Game} tokens).</summary>
    [JsonPropertyName("shaderCache")] public List<string> ShaderCache { get; set; } = new();
    /// <summary>Game process file name, e.g. "Cyberpunk2077.exe" — the launcher watches it after PLAY.</summary>
    [JsonPropertyName("gameExe")] public string GameExe { get; set; } = "";
    [JsonPropertyName("defaultInstallDir")] public string DefaultInstallDir { get; set; } = "";

    /// <summary>
    /// Where the game keeps its saves, for save backups. Tokens: {SavedGames}, {Documents}, {LocalAppData}, {AppData}.
    /// Example: "{SavedGames}\\CD Projekt Red\\Cyberpunk 2077".
    /// </summary>
    [JsonPropertyName("saveFolder")] public string? SaveFolder { get; set; }

    /// <summary>"Can my PC run it?" requirements for this modlist (null = no check).</summary>
    [JsonPropertyName("pcCheck")] public PcRequirements? PcCheck { get; set; }

    /// <summary>Loader files the launcher copies from the modlist into the game folder before PLAY (MO2 can't provide them).</summary>
    [JsonPropertyName("gameLoaders")] public List<GameLoader> GameLoaders { get; set; } = new();
    /// <summary>What those mods create in the game folder by themselves — removed by "Restore clean game".</summary>
    [JsonPropertyName("gameCleanup")] public List<GameLoader> GameCleanup { get; set; } = new();

    /// <summary>Where this modlist's saves are: the game's usual folder, or the MO2 profile when the profile keeps its
    /// own ones (LocalSaves) and has some: backups, "My saves" and restoring then work with what the game really loads.</summary>
    public string? ResolveSaveFolder()
    {
        var usual = UsualSaveFolder();
        if (Mo2LocalSaves || usual == null || SaveFolder!.Contains("{InstallDir}", StringComparison.OrdinalIgnoreCase)) return usual;
        try
        {
            if (InstallDirOf?.Invoke(this) is { Length: > 0 } dir && Services.ProfileSaves.On(dir, Mo2Profile)
                && Services.ProfileSaves.Dir(dir, Mo2Profile) is var own && Directory.Exists(own) && Directory.EnumerateFileSystemEntries(own).Any()) return own;
        }
        catch { }
        return usual;
    }

    /// <summary>The game's own save folder on this PC (Documents may live in OneDrive), or null if unknown.</summary>
    public string? UsualSaveFolder()
    {
        if (string.IsNullOrWhiteSpace(SaveFolder)) return null;
        try
        {
            var p = SaveFolder
                .Replace("{SavedGames}", KnownFolders.SavedGames, StringComparison.OrdinalIgnoreCase)
                .Replace("{Documents}", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), StringComparison.OrdinalIgnoreCase)
                .Replace("{LocalAppData}", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), StringComparison.OrdinalIgnoreCase)
                .Replace("{AppData}", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), StringComparison.OrdinalIgnoreCase);
            // MO2 with profile-local saves (Starfield): the saves live inside the modlist folder
            if (p.Contains("{InstallDir}", StringComparison.OrdinalIgnoreCase) && InstallDirOf?.Invoke(this) is { Length: > 0 } dir)
                p = p.Replace("{InstallDir}", dir, StringComparison.OrdinalIgnoreCase);
            return p.Contains('{') || !Path.IsPathFullyQualified(p) ? null : Path.GetFullPath(p);
        }
        catch { return null; }
    }

    /// <summary>The install folder of a modlist on this PC (set once by the main window from the settings).</summary>
    public static Func<Modlist, string?>? InstallDirOf { get; set; }

    public bool IsReleased => Status == "released" || (ReadyFrom.Length > 0 && System.Version.TryParse(ReadyFrom, out var v)
        && System.Version.TryParse(AppConfig.Version.Split('+')[0], out var me) && me >= v);

    /// <summary>0.1.23: a modlist still "soon" for older launchers, released from this launcher version on (GTA V: its own installer).</summary>
    [JsonPropertyName("readyFrom")] public string ReadyFrom { get; set; } = "";
    /// <summary>0.1.24: a modlist out as a beta (GTA V) — "Beta" next to its chip in the Library.</summary>
    [JsonPropertyName("beta")] public bool Beta { get; set; }
    /// <summary>(Neon in one tile): a variant of another modlist for another game version (the 2.51 beta of
    /// Neon Nights). Variants live in the catalog's "variants" list, which launchers before 0.1.30 never read; the player
    /// sees one tile and the launcher picks the variant (<see cref="Services.Variants"/>).</summary>
    [JsonPropertyName("variantOf")] public string VariantOf { get; set; } = "";
    /// <summary>The tile this modlist shows under: its own id, or the modlist it is a variant of.</summary>
    /// <summary>(live test): the title as players see it: "NEON NIGHTS" in the catalog → "Neon Nights" in dialogs and headings.</summary>
    [JsonIgnore] public string Name => Title.Length > 0 && Title == Title.ToUpperInvariant()
        ? string.Join(' ', Title.ToLowerInvariant().Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w)) : Title;
    [JsonIgnore] public string TileId => OwnTile ? Id : FamilyId;
    /// <summary>made for another game version of the same game, but a modlist of its own: its own tile,
    /// name and page. With <see cref="VariantOf"/> it still shares the game copy and the downloaded archives with the other one,
    /// and the launcher still offers it when the game's version changes.</summary>
    [JsonPropertyName("ownTile")] public bool OwnTile { get; set; }
    /// <summary>The modlists of one game in different game versions: the id of the first one.</summary>
    [JsonIgnore] public string FamilyId => VariantOf.Length > 0 ? VariantOf : Id;
    /// <summary>the names it had before (the folder of the saves' cloud copies is named after the modlist).</summary>
    /// <summary>the default install folders it had before; one that is on disk is still this modlist's folder.</summary>
    [JsonPropertyName("formerInstallDirs")] public List<string> FormerInstallDirs { get; set; } = new();
    [JsonPropertyName("formerTitles")] public List<string> FormerTitles { get; set; } = new();
    /// <summary>the size per version — [Standard, High, Ultra] (GTA V: 4 / 36 / 39 GB). Empty = one size, SizeGb.
    /// Launchers before this field skip it and keep reading sizeGb.</summary>
    [JsonPropertyName("sizesGb")] public List<int> SizesGb { get; set; } = new();
    /// <summary>the English modlist has no Russian voices and translations and takes less. 0 = the same size.</summary>
    [JsonPropertyName("sizeGbEn")] public int SizeGbEn { get; set; }
    public int SizeGbAt(int level) => SizesGb.Count > 0 ? SizesGb[Math.Clamp(level, 0, SizesGb.Count - 1)] : Loc.Lang == "en" && SizeGbEn > 0 ? SizeGbEn : SizeGb;
    /// <summary>For the Library plate: "40", or "4–39" when the versions differ (nothing is chosen there yet).</summary>
    public string SizeText => SizeGbAt(0).ToString(); // no versions to choose any more, one size: that of "Funky's modlist"
    public long RequiredFreeBytesAt(int level) => (SizeGbAt(level) + 5L) * 1024 * 1024 * 1024;
}

public sealed class Mo2Exe
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("binary")] public string Binary { get; set; } = "";
    [JsonPropertyName("arguments")] public string Arguments { get; set; } = "";
    /// <summary>Working folder relative to the game folder ("" = the game folder).</summary>
    [JsonPropertyName("workingDirectory")] public string WorkingDirectory { get; set; } = "";
}

/// <summary>Official Mod Organizer 2 release for modlists the launcher installs itself (never rehosted).</summary>
public sealed class Mo2Source
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    /// <summary>bytes of the archive, for "To download" (0 = not known, not counted).</summary>
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonIgnore] public string FileName => Url.Length > 0 ? System.IO.Path.GetFileName(new Uri(Url).LocalPath) : "";
}

/// <summary>A file in the game folder: path relative to the game folder (and to the mod folder), and the mod folder name prefix.</summary>
public sealed class GameLoader
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("mod")] public string Mod { get; set; } = "";
}

/// <summary>A useful program on the Software page. The button opens the official site — we never rehost installers.</summary>
public sealed class SoftwareItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>the English name when the name has Russian words in it; older launchers ignore it.</summary>
    [JsonPropertyName("nameEn")] public string NameEn { get; set; } = "";
    /// <summary>The name as shown: English launcher — nameEn, or the name without a Russian tail after " — ".</summary>
    [JsonIgnore] public string Shown => Loc.Lang != "en" ? Name
        : NameEn.Length > 0 ? NameEn
        : System.Text.RegularExpressions.Regex.IsMatch(Name, "[А-Яа-яЁё]") && Name.Contains(" — ") ? Name[..Name.IndexOf(" — ")] : Name;
    [JsonPropertyName("category")] public LocText Category { get; set; } = new();
    [JsonPropertyName("description")] public LocText Description { get; set; } = new();
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    /// <summary>Tile color, e.g. "#FF3FD2".</summary>
    [JsonPropertyName("color")] public string Color { get; set; } = "#7AE8FF";
    /// <summary>winget package id for a one-click install (empty = only the website button).</summary>
    [JsonPropertyName("winget")] public string Winget { get; set; } = "";
    /// <summary>winget source: "winget" (community repo) or "msstore" (Microsoft Store).</summary>
    [JsonPropertyName("wingetSource")] public string WingetSource { get; set; } = "winget";
    /// <summary>Shown in the install confirmation (risks, personal-use-only license).</summary>
    [JsonPropertyName("warning")] public LocText Warning { get; set; } = new();
    /// <summary>Launcher languages the card is shown in, e.g. ["ru"] (empty = all).</summary>
    [JsonPropertyName("langs")] public List<string> Langs { get; set; } = new();
}

public sealed class CatalogFile
{
    [JsonPropertyName("version")] public int Version { get; set; } = 1;
    [JsonPropertyName("modlists")] public List<Modlist> Modlists { get; set; } = new();
    /// <summary>0.1.30: variants of a tile for another game version (Neon Nights 2.51 beta); older launchers skip this list.</summary>
    [JsonPropertyName("variants")] public List<Modlist> Variants { get; set; } = new();
    [JsonPropertyName("software")] public List<SoftwareItem> Software { get; set; } = new();
    /// <summary>Where the player engine is downloaded from (can be updated on GitHub without a new launcher).</summary>
    [JsonPropertyName("playerEngine")] public PlayerEngineSources? PlayerEngine { get; set; }
#if !NEXUS
    /// <summary>"Funky Help": the official RustDesk client and our own RustDesk server (address + public key).</summary>
    [JsonPropertyName("remoteHelp")] public RemoteHelpSource? RemoteHelp { get; set; }
#endif
    /// <summary>Social links for the English audience (Instagram, TikTok) — can change without a new launcher (e.g. a new nickname).</summary>
    [JsonPropertyName("social")] public SocialLinks? Social { get; set; }
    [JsonPropertyName("mo2")] public Mo2Source? Mo2 { get; set; }
    [JsonPropertyName("supportApi")] public string? SupportApi { get; set; }
}

/// <summary>A voice-over file from its authors' site (not ours, not part of the modlist): what the checked file is and where it goes.</summary>
public sealed class LastUpdateInfo
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("added")] public int Added { get; set; }
    /// <summary>what changed, in words; shown instead of the number.</summary>
    [JsonPropertyName("text")] public LocText? Text { get; set; }
}

public sealed class VoiceFile
{
    /// <summary>The file inside the authors' archive, e.g. "Rus_Dub_by_DreamVoice_v5.3.1.archive".</summary>
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    /// <summary>The archive as the authors' page gives it, e.g. "Rus_Dub_by_DreamVoice_v5.3.1.zip" (named in "that's not the file").</summary>
    [JsonPropertyName("archiveName")] public string ArchiveName { get; set; } = "";
    /// <summary>Where the file goes inside the mod folder, e.g. "archive/pc/mod".</summary>
    [JsonPropertyName("folder")] public string Folder { get; set; } = "";
    /// <summary>The start of the file name that every version of it has ("Rus_Dub_by_DreamVoice_v"): another version = the authors updated it.</summary>
    [JsonPropertyName("namePrefix")] public string NamePrefix { get; set; } = "";
    /// <summary>The player's own mod it becomes ("[Мой] name" in Mod Organizer).</summary>
    [JsonPropertyName("modName")] public string ModName { get; set; } = "";
    /// <summary>A file of the game itself the voice-over needs (Cyberpunk: "archive/pc/content/lang_ru_voice.archive", the game's own
    /// Russian voice pack): without it the game drops the voice-over language back to English.</summary>
    [JsonPropertyName("needsGameFile")] public string NeedsGameFile { get; set; } = "";
    /// <summary>THE switch of the repair of the copy on the player's PC (VoiceRepair) and of its place in the order. On since 19.12.</summary>
    [JsonPropertyName("repair")] public bool Repair { get; set; }
    /// <summary>The mod it stands right under in the order, as in Funky's profile; empty = on top, like any own mod.</summary>
    [JsonPropertyName("under")] public string Under { get; set; } = "";
}

public sealed class ModlistSite
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("lang")] public string Lang { get; set; } = "";
}

public sealed class SocialLinks
{
    [JsonPropertyName("instagram")] public string Instagram { get; set; } = "";
    [JsonPropertyName("tiktok")] public string TikTok { get; set; } = "";
    /// <summary>The English YouTube channel (the Russian one stays AppConfig.YouTubeUrl).</summary>
    [JsonPropertyName("youtubeEn")] public string YouTubeEn { get; set; } = "";
    /// <summary>the players' chat groups in Telegram (the bots' chat gives the links); empty = no button.</summary>
    [JsonPropertyName("playersChatRu")] public string PlayersChatRu { get; set; } = "";
    [JsonPropertyName("playersChatEn")] public string PlayersChatEn { get; set; } = "";
    /// <summary>the Russian Telegram channel the "Subscribe" buttons open; empty = AppConfig.TelegramUrl.</summary>
    [JsonPropertyName("telegramRu")] public string TelegramRu { get; set; } = "";
    /// <summary>the English community link (our Discord,
    /// funkylauncher.com/discord). Set = every English Telegram link of the launcher opens it instead; empty = Telegram as before.</summary>
    [JsonPropertyName("discordEn")] public string DiscordEn { get; set; } = "";
    public string PlayersChat => Core.Loc.Lang == "en" ? PlayersChatEn : PlayersChatRu;
}

#if !NEXUS
public sealed class RemoteHelpSource
{
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("host")] public string Host { get; set; } = "";
    /// <summary>The server's PUBLIC key (safe to publish): clients refuse servers without it.</summary>
    [JsonPropertyName("key")] public string Key { get; set; } = "";
}
#endif

/// <summary>One downloadable part of the player engine: URL, SHA-256 and what to take out of the archive.</summary>
public sealed class EngineFile
{
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    /// <summary>Path inside the .7z archive (wildcards allowed), extracted flat into the engine folder.</summary>
    [JsonPropertyName("extract")] public string Extract { get; set; } = "";
}

public sealed class PlayerEngineSources
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("sevenZip")] public EngineFile SevenZip { get; set; } = new();
    [JsonPropertyName("mpv")] public EngineFile Mpv { get; set; } = new();
    [JsonPropertyName("ffmpeg")] public EngineFile Ffmpeg { get; set; } = new();
}

/// <summary>
/// The list of all FunkyPlay modlists. Loaded from GitHub (so new projects appear without updating
/// the launcher); falls back to the last downloaded copy, then to the copy built into the launcher.
/// </summary>
public static class Catalog
{
    public static List<Modlist> Items { get; private set; } = new();
    public static List<SoftwareItem> Software { get; private set; } = new();
    /// <summary>Player engine sources: online/cached catalog first, else the ones built into this launcher.</summary>
    public static PlayerEngineSources? PlayerEngine { get; private set; }
    private static PlayerEngineSources? BuiltInPlayerEngine;
#if !NEXUS
    public static RemoteHelpSource? RemoteHelp { get; private set; }
    private static RemoteHelpSource? BuiltInRemoteHelp;
#endif
    /// <summary>Instagram / TikTok: online/cached catalog first, each link falls back to the built-in one.</summary>
    public static SocialLinks Social { get; private set; } = new();
    private static SocialLinks BuiltInSocial = new();
    public static string Source { get; private set; } = "";

    private static string CachePath => Path.Combine(OnlineData.CacheDir, "catalog.json");

    public static void LoadBuiltIn()
    {
        var uri = new Uri("pack://application:,,,/catalog.json");
        using var s = System.Windows.Application.GetResourceStream(uri)!.Stream;
        var builtIn = Parse(s);
        BuiltInSaveFolders = builtIn.Modlists.Where(m => !string.IsNullOrWhiteSpace(m.SaveFolder)).ToDictionary(m => m.Id, m => m.SaveFolder!);
        BuiltInPcChecks = builtIn.Modlists.Where(m => m.PcCheck != null).ToDictionary(m => m.Id, m => m.PcCheck!);
        BuiltInLoaders = builtIn.Modlists.Where(m => m.GameLoaders.Count > 0).ToDictionary(m => m.Id, m => (m.GameLoaders, m.GameCleanup));
        BuiltInPlayerEngine = builtIn.PlayerEngine;
#if !NEXUS
        BuiltInRemoteHelp = builtIn.RemoteHelp;
#endif
        BuiltInMo2 = builtIn.Mo2;
        BuiltInSocial = builtIn.Social ?? new();
        BuiltInSoftware = builtIn.Software.Where(x => x.Winget.Length > 0 || x.Langs.Count > 0).GroupBy(SoftKey).ToDictionary(g => g.Key, g => g.First());
        Apply(builtIn);
        Source = "built-in";
        if (!AppConfig.NexusEdition && File.Exists(CachePath)) // the Nexus version uses only its own built-in catalog
        {
            try
            {
                using var f = File.OpenRead(CachePath);
                var cached = Parse(f);
                if (cached.Modlists.Count > 0) { Apply(cached); Source = "cache"; }
            }
            catch { }
        }
    }

    /// <summary>Save folders known to this launcher version — used when an online/cached catalog has none.</summary>
    private static Dictionary<string, string> BuiltInSaveFolders = new();
    private static Dictionary<string, PcRequirements> BuiltInPcChecks = new();
    /// <summary>One-click install data known to this launcher — used when an online/cached catalog (older) has none.</summary>
    private static Dictionary<string, SoftwareItem> BuiltInSoftware = new();
    private static string SoftKey(SoftwareItem x) => x.Id.Length > 0 ? x.Id : x.Name;
    private static Dictionary<string, (List<GameLoader> Loaders, List<GameLoader> Cleanup)> BuiltInLoaders = new();

    private static void Apply(CatalogFile c)
    {
        var all = c.Modlists.Concat(c.Variants.Where(v => v.VariantOf.Length > 0 && v.Id.Length > 0
            && c.Modlists.Any(t => t.Id == v.VariantOf) && c.Modlists.All(t => t.Id != v.Id))).ToList();
        foreach (var m in all)
        {
            if (string.IsNullOrWhiteSpace(m.SaveFolder) && BuiltInSaveFolders.TryGetValue(m.Id, out var f)) m.SaveFolder = f;
            if (m.PcCheck == null && BuiltInPcChecks.TryGetValue(m.Id, out var pc)) m.PcCheck = pc;
            if (m.GameLoaders.Count == 0 && BuiltInLoaders.TryGetValue(m.Id, out var gl)) { m.GameLoaders = gl.Loaders; m.GameCleanup = gl.Cleanup; }
        }
        Items = AppConfig.NexusEdition ? all.Where(m => m.Installer != "gta" && m.Id != "gta5").ToList() : all;
        Software = c.Software.Where(x => x.Name.Length > 0 && x.Url.StartsWith("https://")).ToList();
        foreach (var s in Software)
        {
            if (!BuiltInSoftware.TryGetValue(SoftKey(s), out var b)) continue;
            if (s.Langs.Count == 0) s.Langs = b.Langs;
            if (s.Winget.Length > 0) continue;
            s.Winget = b.Winget;
            s.WingetSource = b.WingetSource;
            if (s.Warning.ToString().Length == 0) s.Warning = b.Warning;
        }
        PlayerEngine = c.PlayerEngine is { Mpv.Url.Length: > 0 } ? c.PlayerEngine : BuiltInPlayerEngine;
        Social = new SocialLinks
        {
            Instagram = c.Social?.Instagram is { } ig && ig.StartsWith("https://") ? ig : BuiltInSocial.Instagram,
            TikTok = c.Social?.TikTok is { } tt && tt.StartsWith("https://") ? tt : BuiltInSocial.TikTok,
            YouTubeEn = c.Social?.YouTubeEn is { } ye && ye.StartsWith("https://") ? ye : BuiltInSocial.YouTubeEn.StartsWith("https://") ? BuiltInSocial.YouTubeEn : AppConfig.YouTubeEnUrl,
            // these were dropped here, so "Players' chat" never showed and "telegramRu" was never read
            PlayersChatRu = c.Social?.PlayersChatRu is { } pr && pr.StartsWith("https://t.me/") ? pr : BuiltInSocial.PlayersChatRu,
            PlayersChatEn = c.Social?.PlayersChatEn is { } pe && pe.StartsWith("https://") && !pe.StartsWith("https://t.me/") ? pe : BuiltInSocial.PlayersChatEn, // EN: Discord since 11.12
            TelegramRu = c.Social?.TelegramRu is { } tr && tr.StartsWith("https://t.me/") ? tr : BuiltInSocial.TelegramRu,
            DiscordEn = c.Social?.DiscordEn is { } de && de.StartsWith("https://") ? de : BuiltInSocial.DiscordEn,
        };
#if !NEXUS
        RemoteHelp = c.RemoteHelp is { Url.Length: > 0, Host.Length: > 0 } ? c.RemoteHelp : BuiltInRemoteHelp;
#endif
        Mo2 = c.Mo2 is { Url.Length: > 0, Sha256.Length: > 0 } ? c.Mo2 : BuiltInMo2;
        if (Mo2 is { Size: 0 } mo2 && BuiltInMo2 is { } own && own.Sha256.Equals(mo2.Sha256, StringComparison.OrdinalIgnoreCase)) mo2.Size = own.Size; // an older online list
        SupportApi = c.SupportApi is { } api && api.StartsWith("https://") ? api : null;
    }

    public static string? SupportApi { get; private set; }

    public static Mo2Source? Mo2 { get; internal set; }
    private static Mo2Source? BuiltInMo2;

    /// <summary>Tries to refresh from the internet. Returns true if the list changed source.</summary>
    public static async Task<bool> RefreshAsync(CancellationToken token)
    {
        try
        {
            using var http = new HttpClient(DevLocal.Handler()) { Timeout = TimeSpan.FromSeconds(10) }; // DevLocal: tests from a local folder
            http.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher");
            if (await OnlineData.FetchCatalogAsync(http, token) is not { } got) return false;
            var json = got.Json;
            using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
            var items = Parse(ms);
            if (items.Modlists.Count == 0) return false;
            OnlineData.Use(got.Branch); // before Apply: the packs must come from the same branch as the catalog
            Apply(items);
            Source = "online";
            SafeFile.CreateDir(OnlineData.CacheDir);
            SafeFile.WriteAllText(CachePath, json);
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static void SetForTests(List<Modlist> items) => Items = items;
    public static Modlist? Find(string? id) => Items.FirstOrDefault(m => m.Id == id);

    /// <summary>The modlists shown as tiles (Home, Library, the game switch): variants are behind their tile.</summary>
    public static IEnumerable<Modlist> Tiles => Items.Where(m => m.VariantOf.Length == 0)
        .SelectMany(m => Items.Where(x => x.OwnTile && x.VariantOf == m.Id).Prepend(m)); // Runner Nights right after Neon Nights

    /// <summary>A tile and its variants, the tile first (one item for a modlist without variants).</summary>
    public static List<Modlist> VariantsOf(Modlist m) =>
        Items.Where(x => x.TileId == m.TileId).OrderBy(x => x.VariantOf.Length).ToList();

    /// <summary>the modlists of the same game for its different versions, in one tile or each in its own (Neon Nights, Runner Nights).</summary>
    public static List<Modlist> FamilyOf(Modlist m) =>
        Items.Where(x => x.FamilyId == m.FamilyId).OrderBy(x => x.VariantOf.Length).ToList();

    /// <summary>The YouTube channel for the launcher's language: English → "youtubeEn", Russian → the Russian channel.</summary>
    /// <summary>the Russian channel for "Subscribe", from the catalog so it can change without a new launcher.</summary>
    /// <summary>English players go to Discord when the catalog has "discordEn"; until then, the English Telegram.</summary>
    public static bool DiscordOn => Social.DiscordEn.StartsWith("https://");
    /// <summary>Our community link in the launcher's language: RU — the Telegram channel; EN — Discord (or Telegram while it is off).</summary>
    public static string Community => Loc.Lang == "en" ? (DiscordOn ? Social.DiscordEn : AppConfig.TelegramEnUrl) : AppConfig.TelegramUrl;
    public static string TelegramRu => Social.TelegramRu.StartsWith("https://t.me/") ? Social.TelegramRu : AppConfig.TelegramUrl;
    public static string YouTube => Loc.Lang == "en" ? (Social.YouTubeEn.StartsWith("https://") ? Social.YouTubeEn : AppConfig.YouTubeEnUrl) : AppConfig.YouTubeUrl;

    private static CatalogFile Parse(Stream s)
    {
        var c = JsonSerializer.Deserialize<CatalogFile>(s) ?? new CatalogFile();
        c.Modlists = c.Modlists.Where(m => m.Id.Length > 0).ToList();
        return c;
    }
}

/// <summary>Windows folders that have no Environment.SpecialFolder value.</summary>
internal static class KnownFolders
{
    private static readonly Guid SavedGamesId = new("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4");
    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");

    public static string SavedGames => Get(SavedGamesId, "Saved Games");

    /// <summary>The player's Downloads folder (where the normal browser saves files; it can be moved to another drive).</summary>
    public static string Downloads => Get(DownloadsId, "Downloads");

    private static string Get(Guid id, string fallback)
    {
        if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var ptr) == 0)
        {
            try { return System.Runtime.InteropServices.Marshal.PtrToStringUni(ptr) ?? Fallback(fallback); }
            finally { System.Runtime.InteropServices.Marshal.FreeCoTaskMem(ptr); }
        }
        return Fallback(fallback);
    }

    private static string Fallback(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name);

    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);
}
