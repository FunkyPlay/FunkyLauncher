// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FunkyLauncher.Core;

/// <summary>
/// An optional add-on for a modlist (today: the 18+ add-on for Neon Nights). It is a plain list of Nexus files:
/// the launcher downloads them under the player's own Nexus login, unpacks them into the modlist's MO2 "mods"
/// folder and switches them on in modlist.txt. Built into the launcher as addons/&lt;modlistId&gt;-adult.json.
/// </summary>
public sealed class AddonFile
{
    [JsonPropertyName("schema")] public int Schema { get; set; }
    [JsonPropertyName("modlistId")] public string ModlistId { get; set; } = "";
    [JsonPropertyName("addonId")] public string AddonId { get; set; } = "";
    /// <summary>The Russian pack names its id "packId"; it is used as the add-on id.</summary>
    [JsonPropertyName("packId")] public string PackId { set { if (AddonId.Length == 0) AddonId = value; } }
    [JsonPropertyName("listVersion")] public string ListVersion { get; set; } = "";
    [JsonPropertyName("forMainVersion")] public string ForMainVersion { get; set; } = "";
    /// <summary>Optional packs (HD, upscaling): ticked by default for a new install. Never used for 18+.</summary>
    [JsonPropertyName("default")] public bool? Default { get; set; }
    /// <summary>0.1.22 (Neon 0.1.8): part of the pack is translated by AI (with the authors' permission) — the launcher says so.</summary>
    [JsonPropertyName("aiTranslated")] public bool AiTranslated { get; set; }
    /// <summary>INI values set in this pack's mod files while the pack is on (e.g. frame generation off by default).</summary>
    [JsonPropertyName("filePatches")] public List<FilePatch> FilePatches { get; set; } = new();
    [JsonPropertyName("mods")] public List<AddonMod> Mods { get; set; } = new();
}

public sealed class AddonMod
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// <summary>0.1.25: the author and his support page, shown on the setup page.</summary>
    [JsonPropertyName("author")] public string? Author { get; set; }
    [JsonPropertyName("support")] public string? Support { get; set; }
    [JsonPropertyName("level")] public int Level { get; set; } = 1;
    /// <summary>A mod we decided not to ship (kept in the file for the record).</summary>
    [JsonPropertyName("blocked")] public bool Blocked { get; set; }
    /// <summary>Neutral name for the screen — shown only after the age confirmation.</summary>
    [JsonPropertyName("displayName")] public LocText DisplayName { get; set; } = new();
    [JsonPropertyName("nexus")] public AddonNexus Nexus { get; set; } = new();
    [JsonPropertyName("archive")] public AddonArchive Archive { get; set; } = new();
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    /// <summary>The mod's own version as our list has it.</summary>
    [JsonPropertyName("version")] public string? Version { get; set; }
    [JsonPropertyName("install")] public AddonInstall Install { get; set; } = new();
    [JsonPropertyName("modlist")] public AddonAnchor Modlist { get; set; } = new();
    [JsonPropertyName("dependsOn")] public List<string> DependsOn { get; set; } = new();
    /// <summary>a patch for a pair of mods: on by itself when all of these folders are on, off when any is off.</summary>
    [JsonPropertyName("autoWith")] public List<string> AutoWith { get; set; } = new();
    /// <summary>folders this mod does not work together with (one side is enough).</summary>
    [JsonPropertyName("conflictsWith")] public List<string> ConflictsWith { get; set; } = new();
    /// <summary>Plugins (.esm/.esp) of the mod — Bethesda games; their order comes from the modlist's order file.</summary>
    [JsonPropertyName("plugins")] public List<string> Plugins { get; set; } = new();
    /// <summary>a translation's mods by folder.
    /// Set = the translation is on only while at least one of them is on (translations with no plugin: MCM, FallUI…).
    /// Not set = it follows the mods that own its plugins.</summary>
    [JsonPropertyName("forMod")] public List<string> ForMod { get; set; } = new();
    /// <summary>ids of the catalog's "dlcs" this mod needs. Without one
    /// of them the mod is not downloaded and stays off; it comes on when the player has the expansion and agrees.</summary>
    [JsonPropertyName("needsDlc")] public List<string> NeedsDlc { get; set; } = new();
    /// <summary>set = better switched on in a new game or before a certain place (quests,
    /// scripts, a furnished home); the short reason. When the expansion is bought later such a mod is offered apart, off by
    /// default. Not set = fine mid-game (items, skins, recipes, weather, enemies).</summary>
    [JsonPropertyName("dlcCareful")] public LocText? DlcCareful { get; set; }
    /// <summary>Mod folders this mod stands in for: switched off while it is on (e.g. the 18+ variant of an outfit mod).</summary>
    [JsonPropertyName("replaces")] public List<string> Replaces { get; set; } = new();
    /// <summary>Only together with that pack (e.g. "adult": a translation of an 18+ mod); installed with its own pack, switched on only then.</summary>
    [JsonPropertyName("onlyWith")] public string? OnlyWith { get; set; }
    /// <summary>0.1.23: only while that pack is OFF (e.g. "ru": a mod with no Russian translation, English version only).</summary>
    [JsonPropertyName("onlyWithout")] public string? OnlyWithout { get; set; }
    /// <summary>The "adult content" mark of the mod's Nexus page, where the list has it.</summary>
    [JsonPropertyName("adultOnNexus")] public bool? AdultOnNexus { get; set; }
    /// <summary>not adult itself, but needs a mod that is: left out of "without 18+" too.</summary>
    [JsonPropertyName("offWithoutAdult")] public OffWithoutAdult? OffWithoutAdult { get; set; }
    /// <summary>an 18+ mod inside the modlist itself (no separate add-on): the 18+ mark and the age window.</summary>
    [JsonPropertyName("adult18")] public bool Adult18 { get; set; }
    /// <summary>A file not on Nexus: the page where the player presses the site's download button (the launcher installs the file).</summary>
    [JsonPropertyName("url")] public string? Url { get; set; }
    /// <summary>a file of that page the modlist does not need (the steps say not to download it).</summary>
    [JsonPropertyName("skipFile")] public string? SkipFile { get; set; }
    /// <summary>the yellow outline on that page. Only for an author who said yes (NGC404); taken out of the data it is off
    /// for every player without a new launcher, the written steps stay.</summary>
    [JsonPropertyName("pageMark")] public bool PageMark { get; set; }
    /// <summary>Our own small file (a FunkyPlay compatibility patch) built into the launcher: "files/starfield/X.esm".</summary>
    [JsonPropertyName("embedded")] public string? Embedded { get; set; }
    /// <summary>our changed build of a GPL mod (Seamless Planet Takeoffs): the address of its open
    /// source. Empty until the source is published; the modlist is not released while it is empty.</summary>
    [JsonPropertyName("sourceCode")] public string? SourceCode { get; set; }
    /// <summary>our mod made on the player's PC from an author's file ("mkfix7509"), nothing downloaded.
    /// The result is checked against archive.sha256 and written as archive.localFileName into the mod's folder.</summary>
    [JsonPropertyName("build")] public string? Build { get; set; }
    [JsonPropertyName("buildFrom")] public BuildFrom? BuildFrom { get; set; }
    /// <summary>(task 16): "How to play" of the mod: keys, menu, setup (shown by the Instructions button).</summary>
    [JsonPropertyName("guide")] public ModGuide? Guide { get; set; }
    /// <summary>the Nexus files an older list installed this mod from (Kiroshi and Native Settings UI in 2.5
    /// came from three archives, now from their own). A folder installed from one of them counts as current: nothing is laid again.</summary>
    [JsonPropertyName("keepInstalled")] public List<long> KeepInstalled { get; set; } = new();
    /// <summary>Several files make one mod (e.g. a multi-part RAR + a DLC archive); empty = the single <see cref="Archive"/>.</summary>
    [JsonPropertyName("archives")] public List<AddonArchive> Archives { get; set; } = new();
    /// <summary>"" / "ready" = offered; anything else (e.g. "waitingAuthorPermission") keeps the mod out of the launcher.</summary>
    [JsonPropertyName("status")] public string? Status { get; set; }
}

/// <summary>One INI value the launcher sets in a mod's file after installing it (e.g. a setting that breaks another mod).</summary>
public sealed class FilePatch
{
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    [JsonPropertyName("file")] public string File { get; set; } = "";
    [JsonPropertyName("section")] public string Section { get; set; } = "";
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("value")] public string Value { get; set; } = "";
    /// <summary>Only while that pack is on (e.g. "ru": the Russian voice-over's archive list).</summary>
    [JsonPropertyName("onlyWith")] public string? OnlyWith { get; set; }
}

public sealed class AddonNexus
{
    [JsonPropertyName("game")] public string Game { get; set; } = "";
    [JsonPropertyName("modId")] public long ModId { get; set; }
    [JsonPropertyName("fileId")] public long FileId { get; set; }
    [JsonPropertyName("filePage")] public string FilePage { get; set; } = "";
}

public sealed class AddonArchive
{
    [JsonPropertyName("localFileName")] public string LocalFileName { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("sha256")] public string? Sha256 { get; set; } = "";
    /// <summary>A part of a several-archive mod that is a Nexus file of its own (another mod or file id).</summary>
    [JsonPropertyName("nexus")] public AddonNexus? Nexus { get; set; }
    /// <summary>what the file's row is called on its author's page ("Часть 1"): the steps of the manual window name it.</summary>
    [JsonPropertyName("pageRow")] public string? PageRow { get; set; }
}

public sealed class AddonInstall
{
    /// <summary>
    /// "copyAll": the whole archive (or its folder <see cref="From"/>) goes into mods/&lt;modFolder&gt;;
    /// "fomod" / "files": exactly the files in <see cref="Files"/>; "gameRoot": like "files" (the launcher copies them
    /// into the game folder before PLAY, see gameLoaders); "skip": not installed.
    /// </summary>
    [JsonPropertyName("type")] public string Type { get; set; } = "copyAll";
    [JsonPropertyName("expectedTopFolders")] public List<string> ExpectedTopFolders { get; set; } = new();
    /// <summary>Folder inside the archive whose content becomes the mod ("" = the archive root).</summary>
    [JsonPropertyName("from")] public string? From { get; set; }
    /// <summary>Explicit layout: [path in archive, path in the mod folder] — a folder is copied with everything in it.</summary>
    [JsonPropertyName("map")] public List<List<string>> Map { get; set; } = new();
    /// <summary>
    /// Several archives: each one is unpacked into its own folder "0", "1", … and the map's paths start with that number
    /// (two archives may hold the same path in different versions — the map says which one).
    /// </summary>
    [JsonPropertyName("perArchiveFolders")] public bool PerArchiveFolders { get; set; }
}

/// <summary>
/// Load order of a Bethesda modlist (Starfield): every mod folder of the base and all its packs, top = highest
/// priority (MO2 modlist.txt), and every plugin in load order. The launcher writes the profile from it, keeping only
/// what is installed and switched on — so language, 18+ and HD planets need no separate order files.
/// </summary>
/// <summary>our translations as deltas to the authors' files ("&lt;modlist&gt;-ru-deltas.json").
/// "store" is where the delta files are (see TranslationDeltaService.OpenStoreAsync), never this repository. The translated plugins go
/// into our own mod folder "folder", on only in the Russian version. A plugin taken out of "files" (or its mod out of the
/// modlist) loses its translation at the next install or update: no new launcher is needed.</summary>
public sealed class BuildFrom
{
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    [JsonPropertyName("file")] public string File { get; set; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
}

public sealed class TranslationDeltas
{
    [JsonPropertyName("modlistId")] public string ModlistId { get; set; } = "";
    [JsonPropertyName("store")] public string Store { get; set; } = "";
    [JsonPropertyName("folder")] public string Folder { get; set; } = "";
    [JsonPropertyName("files")] public List<TranslationDelta> Files { get; set; } = new();
    /// <summary>single lines of text inside the authors' scripts (see Services/ScriptLines).</summary>
    [JsonPropertyName("scripts")] public List<ScriptLine> Scripts { get; set; } = new();
    /// <summary>the Russian text of mods' settings menus (see Services/MenuTexts).</summary>
    [JsonPropertyName("menus")] public List<MenuText> Menus { get; set; } = new();
}

/// <summary>a settings menu file of a mod and our Russian text for some of its
/// fields, by their path in the file ("content/3/help"). The author's own text is never here.</summary>
public sealed class MenuText
{
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    [JsonPropertyName("mod")] public string Mod { get; set; } = "";
    [JsonPropertyName("author")] public string Author { get; set; } = "";
    [JsonPropertyName("page")] public string Page { get; set; } = "";
    /// <summary>The file inside the mod's folder, also its path in our folder.</summary>
    [JsonPropertyName("file")] public string File { get; set; } = "";
    [JsonPropertyName("source")] public string Source { get; set; } = "";
    [JsonPropertyName("result")] public string Result { get; set; } = "";
    [JsonPropertyName("texts")] public List<MenuTextLine> Texts { get; set; } = new();
}

public sealed class MenuTextLine
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
}

/// <summary>which line of which script is replaced by our phrase. The author's own text is never here.</summary>
public sealed class ScriptLine
{
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    /// <summary>The mod's short name, its author and its page: shown next to the switch.</summary>
    [JsonPropertyName("mod")] public string Mod { get; set; } = "";
    [JsonPropertyName("author")] public string Author { get; set; } = "";
    [JsonPropertyName("page")] public string Page { get; set; } = "";
    [JsonPropertyName("ba2")] public string Ba2 { get; set; } = "";
    /// <summary>The script inside the BA2, also its path in our folder.</summary>
    [JsonPropertyName("script")] public string Script { get; set; } = "";
    [JsonPropertyName("source")] public string Source { get; set; } = "";
    [JsonPropertyName("result")] public string Result { get; set; } = "";
    [JsonPropertyName("line")] public int Line { get; set; } = -1;
    [JsonPropertyName("text")] public string Text { get; set; } = "";
}

public sealed class TranslationDelta
{
    /// <summary>The author's mod folder (from main.json) and its plugin the delta is made to.</summary>
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    [JsonPropertyName("plugin")] public string Plugin { get; set; } = "";
    /// <summary>A second basis (RU+: the translator's file the player downloads), optional.</summary>
    [JsonPropertyName("modFolder2")] public string ModFolder2 { get; set; } = "";
    [JsonPropertyName("plugin2")] public string Plugin2 { get; set; } = "";
    [JsonPropertyName("source")] public string Source { get; set; } = "";
    [JsonPropertyName("source2")] public string Source2 { get; set; } = "";
    /// <summary>SHA-256 of the file the launcher makes (checked after the delta is laid on).</summary>
    [JsonPropertyName("result")] public string Result { get; set; } = "";
    /// <summary>SHA-256 of the content (records unpacked), the same in the tool and the launcher; see RecordDelta.Content.</summary>
    [JsonPropertyName("content")] public string Content { get; set; } = "";
    [JsonPropertyName("delta")] public string Delta { get; set; } = "";
    [JsonPropertyName("deltaSha256")] public string DeltaSha256 { get; set; } = "";
    /// <summary>the translator's Nexus file the player downloads; only the file2 inside it is read (never
    /// put into mods). source2 is that file's SHA-256. "plugin" may be "strings/…" (a strings file, see StringsDelta).</summary>
    [JsonPropertyName("nexus2")] public AddonNexus? Nexus2 { get; set; }
    /// <summary>more files the player already has (e.g. the Segnet
    /// translation's strings, "modFolder" + "file" + "sha256"), added as bases after the others; the op 'Y' takes a string
    /// out of them by place. Any of them missing or another version: this mod stays English.</summary>
    [JsonPropertyName("more")] public List<BuildFrom> More { get; set; } = new();
    [JsonPropertyName("archive2")] public AddonArchive? Archive2 { get; set; }
    [JsonPropertyName("file2")] public string File2 { get; set; } = "";
    /// <summary>no delta; the translator's Russian text is written into our plugin on
    /// the player's PC (<see cref="Services.PluginTextTransfer"/>), checked against <see cref="Result"/>.</summary>
    [JsonPropertyName("transfer")] public bool Transfer { get; set; }
    /// <summary>the translator (Nexus name), shown with the other authors; empty = not shown.</summary>
    [JsonPropertyName("author2")] public string Author2 { get; set; } = "";
    /// <summary>the author's file the delta is made to when it is not "plugin" itself (a strings file: the author's plugin).</summary>
    [JsonPropertyName("basis")] public string Basis { get; set; } = "";
    /// <summary>a third basis, the author's own file inside his BA2 in his mod folder (his English strings), its SHA-256.</summary>
    [JsonPropertyName("ba2")] public string Ba2 { get; set; } = "";
    [JsonPropertyName("file3")] public string File3 { get; set; } = "";
    [JsonPropertyName("source3")] public string Source3 { get; set; } = "";
}

public sealed class ModOrder
{
    [JsonPropertyName("modlistId")] public string ModlistId { get; set; } = "";
    [JsonPropertyName("modlist")] public List<string> Modlist { get; set; } = new();
    [JsonPropertyName("plugins")] public List<string> Plugins { get; set; } = new();
    /// <summary>Plugins that stay listed but switched off (e.g. a duplicate .esp that breaks NPC outfits).</summary>
    [JsonPropertyName("pluginsOff")] public List<string> PluginsOff { get; set; } = new();
    /// <summary>single plugins that need an expansion inside a mod that does not (Ship Vendor Framework): plugin → dlc ids.</summary>
    [JsonPropertyName("pluginsNeedDlc")] public Dictionary<string, List<string>> PluginsNeedDlc { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Lines of the profile's game INI (StarfieldCustom.ini); "{lang}" becomes ru / en.</summary>
    [JsonPropertyName("ini")] public List<string> Ini { get; set; } = new();
    /// <summary>INI values set in mod files after the install (applied every time the profile is written).</summary>
    [JsonPropertyName("filePatches")] public List<FilePatch> FilePatches { get; set; } = new();
    /// <summary>Broken meshes fixed on the player's PC (Fallout 4): see Services/NifFixer.</summary>
    [JsonPropertyName("nifFixes")] public List<NifFix> NifFixes { get; set; } = new();
    /// <summary>Mod folders that stay switched off in the profile (as in the modlist author's profile).</summary>
    [JsonPropertyName("modlistOff")] public List<string> ModlistOff { get; set; } = new();
    /// <summary>the 18+ pack is part of the modlist, no switch;
    /// before the install the age question.</summary>
    [JsonPropertyName("adultInBuild")] public bool AdultInBuild { get; set; }
    /// <summary>0.1.23: mod folders an earlier version of the modlist had and this one dropped — switched off where they are
    /// still on after an update (Neon 0.1.7: Immersive Third Person next to Cyber Sight). Their files stay.</summary>
    [JsonPropertyName("dropped")] public List<string> Dropped { get; set; } = new();
    /// <summary>plugins that load after everything else, also after
    /// the Russian names plugins made on the player's PC, in this order.</summary>
    [JsonPropertyName("pluginsLast")] public List<string> PluginsLast { get; set; } = new();
    /// <summary>0.1.22: mod folders the rest of the modlist stands on — the player cannot switch them off in the launcher.</summary>
    [JsonPropertyName("core")] public List<string> Core { get; set; } = new();
    /// <summary>Our own files (a zip built into the launcher, paths relative to the install folder): profile files, own mods.</summary>
    [JsonPropertyName("ownFiles")] public string OwnFiles { get; set; } = "";
    /// <summary>Mod folders made only of our own files (switched on like the base mods).</summary>
    [JsonPropertyName("ownFolders")] public List<string> OwnFolders { get; set; } = new();
    /// <summary>our folder -> files that mark another author's mod it must not run with
    /// (FunkyVoice and Audioware, FunkyRadio and RadioExt). When the player added that mod to the modlist himself and it is on,
    /// our folder stays off; his mod is never touched.</summary>
    [JsonPropertyName("notWith")] public Dictionary<string, List<string>> NotWith { get; set; } = new();
    /// <summary>MO2 separators: empty folders "…_separator" the launcher creates.</summary>
    [JsonPropertyName("separators")] public List<string> Separators { get; set; } = new();
    /// <summary>English names of the separators for the English launcher (Russian name -> English); the folders
    /// keep their Russian names. Older launchers ignore this field. See Core/SeparatorNames.</summary>
    [JsonPropertyName("separatorsEn")] public Dictionary<string, string> SeparatorsEn { get; set; } = new();
    /// <summary>Russian folder name -> Latin one. The lists keep the Russian
    /// names, so older launchers and players who already have the folder go on as before; this launcher takes the Latin name
    /// only where the install has no folder under the Russian name (see <see cref="Addons.Order"/>).</summary>
    [JsonPropertyName("latinFolders")] public Dictionary<string, string> LatinFolders { get; set; } = new();
    /// <summary>The part of <see cref="LatinFolders"/> in force for this install (filled when the order is read).</summary>
    [JsonIgnore] public Dictionary<string, string> LatinInForce { get; set; } = new();
    /// <summary>Binary deltas applied to a mod's file on the player's PC (Wabbajack's OCTODELTA), only to the expected original.</summary>
    [JsonPropertyName("patches")] public List<FilePatchDelta> Patches { get; set; } = new();
    /// <summary>Russian names of items from the mods, made on the player's PC (Services/TranslationService); older launchers ignore this field.</summary>
    [JsonPropertyName("translation")] public TranslationSpec? Translation { get; set; }
}

/// <summary>
/// The "Russian names" mod: a small set of patch plugins the launcher builds on the player's PC from a dictionary
/// (owner plugin + FormID + field -> Russian text). Our own generated files: replaced at every rebuild.
/// </summary>
public sealed class TranslationSpec
{
    /// <summary>Our own mod folder in MO2's "mods" (switched on only for the Russian version).</summary>
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    /// <summary>Names of the generated plugins start with this (they are put at the end of the load order).</summary>
    [JsonPropertyName("prefix")] public string Prefix { get; set; } = "FunkyPlay_RU_Names";
    /// <summary>"starfield" or "fallout4".</summary>
    [JsonPropertyName("gameType")] public string GameType { get; set; } = "";
    /// <summary>Dictionaries: built into the launcher ("files/…") and refreshed online; the hash tells a good file from a broken one.</summary>
    [JsonPropertyName("dicts")] public List<TranslationDict> Dicts { get; set; } = new();
    /// <summary>Authors of the mods whose names we translated and who asked to be named (name + link to the mod page).</summary>
    [JsonPropertyName("credits")] public List<TranslationCredit> Credits { get; set; } = new();
}

public sealed class TranslationDict
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
}

public sealed class TranslationCredit
{
    [JsonPropertyName("mod")] public string Mod { get; set; } = "";
    [JsonPropertyName("author")] public string Author { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
}

public sealed class FilePatchDelta
{
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    [JsonPropertyName("file")] public string File { get; set; } = "";
    /// <summary>The delta built into the launcher: "files/neon-nights/patches/&lt;id&gt;".</summary>
    [JsonPropertyName("delta")] public string Delta { get; set; } = "";
    /// <summary>Size of the patched file.</summary>
    [JsonPropertyName("size")] public long Size { get; set; }
    /// <summary>SHA-256 of the file the delta is for (as unpacked from the mod's archive) and of the result.</summary>
    [JsonPropertyName("sourceSha256")] public string SourceSha256 { get; set; } = "";
    [JsonPropertyName("resultSha256")] public string ResultSha256 { get; set; } = "";
}

/// <summary>A mesh taken out of a mod's BA2, fixed and saved into our own mod folder <see cref="Into"/>.</summary>
public sealed class NifFix
{
    [JsonPropertyName("into")] public string Into { get; set; } = "";
    [JsonPropertyName("modFolder")] public string ModFolder { get; set; } = "";
    [JsonPropertyName("archive")] public string Archive { get; set; } = "";
    [JsonPropertyName("file")] public string File { get; set; } = "";
}

/// <summary>Where the mod goes in modlist.txt: right above <see cref="InsertAbove"/>, else right below the fallback.</summary>
public sealed class AddonAnchor
{
    [JsonPropertyName("insertAbove")] public string? InsertAbove { get; set; }
    [JsonPropertyName("fallbackInsertBelow")] public string? FallbackInsertBelow { get; set; }
}

/// <summary>What the player chose for an add-on (kept only in settings.json on this PC).</summary>
public sealed class AddonPrefs
{
    public bool On { get; set; }
    public bool Level2 { get; set; }
    /// <summary>When the player last confirmed "I am 18 or older" (local time, nothing is sent anywhere).</summary>
    public DateTime? ConfirmedAt { get; set; }
}

public static class Addons
{
    /// <summary>The 18+ add-on built into this launcher for a modlist, or null.</summary>
    public static AddonFile? Adult(string modlistId) => Load(modlistId, "adult");

    /// <summary>The Russian pack (mod translations on top of the English base), or null if the modlist has none.</summary>
    // the Nexus version is for the English-speaking audience: no Russian pack and no voice-over packs
    public static AddonFile? Russian(string modlistId) => AppConfig.NexusEdition ? null : Load(modlistId, "ru");

    /// <summary>The base of a modlist installed from a plain Nexus list (Starfield) instead of a .wabbajack file.</summary>
    public static AddonFile? Base(string modlistId) => Load(modlistId, "main");

    /// <summary>"HD planets": big optional textures, off by default.</summary>
    public static AddonFile? Hd(string modlistId) => Load(modlistId, "hd");

    /// <summary>Optional packs shown as a checkbox each (off by default): Starfield "hd" planets, Fallout 4 "upscaling" (DLSS / FSR).</summary>
    /// 0.1.19 "heavy": the heavy mods of a modlist (HD textures…) — on by default ("default": true); off = the light version.
    // "high" (0.1.21): mods of the High and Ultra versions, off in Standard; "heavy" = mods of Ultra only
    public static readonly string[] ExtraKinds = { "hd", "upscaling", "voice", "heavy", "high" };

    public static IEnumerable<(string Kind, AddonFile Pack)> Extras(string modlistId) =>
        ExtraKinds.Where(k => !(AppConfig.NexusEdition && k == "voice"))
            .Select(k => (k, Load(modlistId, k))).Where(x => x.Item2 != null).Select(x => (x.k, x.Item2!));

    /// <summary>The pack of a kind ("ru", "adult", "hd", …) — for mods that come "onlyWith" another pack.</summary>
    public static AddonFile? OfKind(string modlistId, string kind) => Load(modlistId, kind);

    /// <summary>(task 16): the newest list of a kind, not the installed version's pinned copy. The "How to play"
    /// texts are help, not content: an install made before they existed gets them without updating the modlist.</summary>
    public static AddonFile? Newest(string modlistId, string kind) => Load(modlistId, kind, current: true);

    /// <summary>The load order of a Nexus-list modlist (mods and plugins of the base and all packs), or null.</summary>
    public static ModOrder? Order(string modlistId) => Latin(modlistId, RawOrder(modlistId));

    /// <summary>the Latin folder names in force for this install: where the Russian-named folder is not on disk yet,
    /// or the Latin one already is. Every folder list of the order is rewritten; the mods' ids stay as they are.</summary>
    /// <summary>a modlist's install folder by its id (tests set their own).</summary>
    public static Func<string, string?> InstallDirById = id => Catalog.Find(id) is { } ml ? Modlist.InstallDirOf?.Invoke(ml) : null;

    /// <summary>the language of a modlist (the app sets Settings.LangOf). Separators get Latin names only in English.</summary>
    public static Func<string, string> LangById = _ => Loc.Lang;

    private static ModOrder? Latin(string modlistId, ModOrder? o)
    {
        if (o == null || o.LatinFolders.Count == 0) return o;
        string? mods = null;
        try { if (InstallDirById(modlistId) is { Length: > 0 } dir) mods = Path.Combine(dir, "mods"); } catch { } // null = taken as a new install
        var en = LangById(modlistId) == "en";
        foreach (var (ru, lat) in o.LatinFolders)
        {
            // mod folders in Latin at every new install; separators (their names are read as text) only in English
            var latin = en || !ru.EndsWith("_separator", StringComparison.OrdinalIgnoreCase);
            bool Has(string f) => mods != null && Directory.Exists(Path.Combine(mods, f));
            if (latin ? mods == null || !Has(ru) || Has(lat) : Has(lat) && !Has(ru)) o.LatinInForce[ru] = lat;
        }
        if (o.LatinInForce.Count == 0) return o;
        string F(string x)
        {
            if (o.LatinInForce.TryGetValue(x, out var v)) return v;
            if (x.Length > 1 && x[0] is '+' or '-' or '*' && o.LatinInForce.TryGetValue(x[1..], out v)) return x[0] + v;
            return x;
        }
        foreach (var l in new[] { o.Modlist, o.ModlistOff, o.Dropped, o.Core, o.OwnFolders, o.Separators })
            for (var i = 0; i < l.Count; i++) l[i] = F(l[i]);
        foreach (var p in o.Patches) p.ModFolder = F(p.ModFolder);
        return o;
    }

    private static ModOrder? RawOrder(string modlistId)
    {
        try
        {
            ModOrder? o = null;
            if (Pinned(modlistId, "order") is (true, var pinned))
                return pinned == null ? null : JsonSerializer.Deserialize<ModOrder>(pinned) is { } po && po.ModlistId == modlistId && po.Modlist.Count > 0 ? po : null;
            var cached = CacheFile(modlistId, "order");
            if (File.Exists(cached))
                try { o = JsonSerializer.Deserialize<ModOrder>(File.ReadAllText(cached)); } catch { o = null; }
            if (o == null || o.ModlistId != modlistId || o.Modlist.Count == 0)
            {
                var res = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-order.json"));
                if (res == null) return null;
                using var s = res.Stream;
                o = JsonSerializer.Deserialize<ModOrder>(s);
            }
            return o != null && o.ModlistId == modlistId && o.Modlist.Count > 0 ? o : null;
        }
        catch { return null; }
    }

    /// <summary>All packs of a modlist that the launcher installs from Nexus: base, HD, Russian, 18+.</summary>
    public static IEnumerable<AddonFile> All(string modlistId) =>
        new[] { Base(modlistId) }.Concat(Extras(modlistId).Select(x => x.Pack)).Concat(new[] { Russian(modlistId), Adult(modlistId) }).Where(a => a != null)!;

    /// <summary>
    /// 0.1.19: the folder with the lists of the version actually installed when it is not the catalog's one (the player
    /// went back to the previous version). Set by the app; null = the current lists.
    /// </summary>
    public static Func<string, string?>? InstalledListsDir;

    /// <summary>The list as the launcher has it now (downloaded copy, else built in) — kept next to an install.</summary>
    public static string? RawJson(string modlistId, string kind)
    {
        try
        {
            var cached = CacheFile(modlistId, kind);
            if (File.Exists(cached))
            {
                var t = File.ReadAllText(cached);
                using var d = JsonDocument.Parse(t);
                if (d.RootElement.TryGetProperty("modlistId", out var id) && id.GetString() == modlistId) return t;
            }
            var res = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-{kind}.json"));
            if (res == null) return null;
            using var r = new StreamReader(res.Stream);
            return r.ReadToEnd();
        }
        catch { return null; }
    }

    /// <summary>The installed version's own copy of a list: (true, text or null if that version had no such pack) or (false, _) = not pinned.</summary>
    /// <summary>(update check): while the install page offers an update of this modlist, its packs are the catalog's
    /// (the new version's), not the installed version's pinned copies.</summary>
    [ThreadStatic] public static string? CurrentFor;

    private static (bool Pinned, string? Json) Pinned(string modlistId, string kind)
    {
        if (CurrentFor == modlistId) return (false, null);
        if (InstalledListsDir?.Invoke(modlistId) is not { } dir) return (false, null);
        var f = Path.Combine(dir, $"{modlistId}-{kind}.json");
        try
        {
            if (File.Exists(f)) return (true, File.ReadAllText(f));
            // no file: "that version had no such pack" only when the snapshot looked for this kind at all
            return (Services.ModlistRollback.Covers(dir, kind), null);
        }
        catch { return (false, null); }
    }

    private static string OnlineBase => OnlineData.AddonsUrl;
    private static readonly JsonSerializerOptions GtaJson = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
    private static string CacheFile(string modlistId, string kind) =>
        Path.Combine(OnlineData.AddonsCache, $"{modlistId}-{kind}.json");

    /// <summary>
    /// Downloads the current packs from GitHub (same files as built in) into the data folder, so a fixed list reaches
    /// players without a new launcher. Only files that parse and belong to the modlist are kept. Off with UpdateCatalog.
    /// </summary>
    public static Task RefreshOnlineAsync(IEnumerable<string> modlistIds, CancellationToken token) =>
        RefreshOnlineAsync(modlistIds, TimeSpan.FromSeconds(15), token);

    /// <summary>
    /// (support #435): before an install or update the base list and the order must be there. If they are not
    /// (the start-up download timed out on a slow line), they are downloaded again — up to 3 times, waiting longer
    /// each time. False = still not there: the player is told the server did not answer, not "the list was not found".
    /// </summary>
    public static async Task<bool> EnsureListsAsync(string modlistId, CancellationToken token)
    {
        if (Base(modlistId) != null && Order(modlistId) != null) return true;
        if (AppConfig.NexusEdition) return false; // the Nexus version uses only the lists built into it
        for (var i = 1; i <= 3; i++)
        {
            Services.AppLog.Write($"lists of {modlistId} missing — download try {i}");
            await RefreshOnlineAsync(new[] { modlistId }, TimeSpan.FromSeconds(30 * i), token);
            if (Base(modlistId) != null && Order(modlistId) != null) return true;
            if (i < 3) await Task.Delay(TimeSpan.FromSeconds(3 * i), token);
        }
        return false;
    }

    public static async Task RefreshOnlineAsync(IEnumerable<string> modlistIds, TimeSpan timeout, CancellationToken token)
    {
        _currentNames = null; // the names are read again from the new files
        using var http = new System.Net.Http.HttpClient(DevLocal.Handler()) { Timeout = timeout }; // DevLocal: tests from a local folder
        foreach (var id in modlistIds)
            foreach (var kind in new[] { "ru", "adult", "main", "order" }.Concat(ExtraKinds))
            {
                try
                {
                    var gta = id == Services.GtaInstallService.ModlistId;
                    var json = await http.GetStringAsync(OnlineBase + Uri.EscapeDataString(gta ? Services.GtaInstallService.PackFile(kind) : $"{id}-{kind}.json"), token);
                    if (id == Services.GtaInstallService.ModlistId)
                    {
                        // 0.1.24: the GTA packs have their own shape (GtaInstallService.Pack) — the AddonFile check threw
                        // on them, so the launcher kept the copy built into it and installed old data
                        if (kind is not ("main" or "high" or "heavy")) continue;
                        using var d = JsonDocument.Parse(json);
                        if (!d.RootElement.TryGetProperty("modlistId", out var mid) || mid.GetString() != id
                            || !d.RootElement.TryGetProperty("mods", out var mods) || mods.ValueKind != JsonValueKind.Array || mods.GetArrayLength() == 0) continue;
                        if (System.Text.Json.JsonSerializer.Deserialize<Services.GtaInstallService.Pack>(json, GtaJson) == null) continue;
                    }
                    else if (kind == "order")
                    {
                        var o = JsonSerializer.Deserialize<ModOrder>(json);
                        if (o == null || o.ModlistId != id || o.Modlist.Count == 0) continue;
                    }
                    else
                    {
                        var a = JsonSerializer.Deserialize<AddonFile>(json);
                        if (a == null || a.ModlistId != id || a.Mods.Count == 0) continue;
                    }
                    var file = gta ? Path.Combine(OnlineData.AddonsCache, Services.GtaInstallService.PackFile(kind)) : CacheFile(id, kind);
                    SafeFile.CreateDir(Path.GetDirectoryName(file)!);
                    await SafeFile.WriteAllTextAsync(file, PublicData.Scrub(json), token); // no working notes on a player's PC
                }
                catch (System.Net.Http.HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound && id != Services.GtaInstallService.ModlistId)
                {
                    // the branch has no such pack (any more): a copy downloaded earlier
                    // belongs to an older version and must not come back into the new one (18+, HD, High / Ultra of 0.1.4)
                    try { if (File.Exists(CacheFile(id, kind))) SafeFile.Delete(CacheFile(id, kind)); } catch { }
                }
                catch { /* offline — keep what we have, never a file of another branch */ }
            }
        // 0.1.22: the descriptions of the mods ("Mods of the modlist" window)
        foreach (var id in modlistIds)
            try
            {
                var json = await http.GetStringAsync(OnlineBase + Uri.EscapeDataString($"{id}-about.json"), token);
                if (!IsAbout(json, id)) continue;
                var file = CacheFile(id, "about");
                SafeFile.CreateDir(Path.GetDirectoryName(file)!);
                await SafeFile.WriteAllTextAsync(file, PublicData.Scrub(json), token);
            }
            catch { }
        // the translation deltas' list (a mod taken out by its author's request loses its translation by data alone)
        foreach (var id in modlistIds)
            try
            {
                var json = await http.GetStringAsync(OnlineBase + Uri.EscapeDataString($"{id}-ru-deltas.json"), token);
                var d = JsonSerializer.Deserialize<TranslationDeltas>(json);
                if (d == null || d.ModlistId != id || d.Folder.Length == 0) continue;
                var file = CacheFile(id, "ru-deltas");
                SafeFile.CreateDir(Path.GetDirectoryName(file)!);
                await SafeFile.WriteAllTextAsync(file, PublicData.Scrub(json), token);
            }
            catch { }
        // our folders made on the player's PC (a switch in the data turns one off without a new launcher)
        foreach (var id in modlistIds)
            try
            {
                var json = await http.GetStringAsync(OnlineBase + Uri.EscapeDataString($"{id}-onpc.json"), token);
                if (Services.OnPcBuild.Parse(json, id) == null) continue;
                var file = CacheFile(id, "onpc");
                SafeFile.CreateDir(Path.GetDirectoryName(file)!);
                await SafeFile.WriteAllTextAsync(file, PublicData.Scrub(json), token);
            }
            catch { }
        // ("Match to my PC"): the steps of the mods
        foreach (var id in modlistIds)
            try
            {
                var json = await http.GetStringAsync(OnlineBase + Uri.EscapeDataString($"{id}-levels.json"), token);
                if (Services.PcMatch.Parse(json, id) == null) continue;
                var file = CacheFile(id, "levels");
                SafeFile.CreateDir(Path.GetDirectoryName(file)!);
                await SafeFile.WriteAllTextAsync(file, PublicData.Scrub(json), token);
            }
            catch { }
        // the dictionaries of the Russian item names (a changed one reaches players without a new launcher)
        foreach (var id in modlistIds)
            try { if (LangById?.Invoke(id) != "en" && Order(id)?.Translation is { } t) await Services.TranslationService.RefreshDictsAsync(http, OnlineBase, t, token); }
            catch { }
    }

    /// <summary>
    /// 0.1.22: our own one-line description of each mod of the base, RU and EN, by mod folder.
    /// File addons/{id}-about.json — downloaded with the packs, so a new description needs no new launcher.
    /// </summary>
    /// <summary>"hidden": true in the about file — the mod is not listed in the window (it still stays in the modlist).</summary>
    public const string HiddenMark = "\u0000hidden";

    /// <summary>Mod folders with "hidden": true in the about file (never shown to the player anywhere, the
    /// update journal included).</summary>
    public static HashSet<string> HiddenFolders(string modlistId) =>
        About(modlistId).Where(p => p.Value == HiddenMark).Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<string, string> About(string modlistId) => About(modlistId, out _, out _);

    public static IReadOnlyDictionary<string, string> About(string modlistId, out Dictionary<string, long> nexusIds) =>
        About(modlistId, out nexusIds, out _);

    /// <summary>"required": true in the about file — the player cannot switch the mod off (an author's condition:
    /// sabbath7991 allowed our translation only while his mods are mandatory).</summary>
    public static HashSet<string> Required(string modlistId)
    {
        // asked once per mod while the window or the profile is built: read the file once per its version
        DateTime stamp;
        try { var f = CacheFile(modlistId, "about"); stamp = File.Exists(f) ? File.GetLastWriteTimeUtc(f) : DateTime.MinValue; } catch { stamp = DateTime.MinValue; }
        lock (_required)
        {
            if (_required.TryGetValue(modlistId, out var c) && c.Stamp == stamp) return c.Set;
            About(modlistId, out _, out var r);
            _required[modlistId] = (stamp, r);
            return r;
        }
    }

    private static readonly Dictionary<string, (DateTime Stamp, HashSet<string> Set)> _required = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="nexusIds">"nexusModId" in the about file: the mod's own Nexus page when the list's top-level id
    /// is wrong.</param>
    public static IReadOnlyDictionary<string, string> About(string modlistId, out Dictionary<string, long> nexusIds, out HashSet<string> required) =>
        About(modlistId, out nexusIds, out required, out _);

    /// <param name="authors">0.1.24: "author" in the about file — the mod's author on Nexus
    /// (src/tools/mod_authors.py), shown in the "Mods of the modlist" window.</param>
    public static IReadOnlyDictionary<string, string> About(string modlistId, out Dictionary<string, long> nexusIds, out HashSet<string> required,
        out Dictionary<string, string> authors)
    {
        var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        nexusIds = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        required = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        authors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string? json = null;
            var cached = CacheFile(modlistId, "about");
            if (File.Exists(cached)) try { json = File.ReadAllText(cached); } catch { }
            if (json == null || !IsAbout(json, modlistId))
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-about.json"));
                if (r == null) return res;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            using var d = JsonDocument.Parse(json);
            if (!d.RootElement.TryGetProperty("mods", out var mods)) return res;
            var lang = Loc.Lang == "ru" ? "ru" : "en";
            foreach (var p in mods.EnumerateObject())
            {
                if (p.Value.TryGetProperty("nexusModId", out var nid) && nid.TryGetInt64(out var id) && id > 0) nexusIds[p.Name] = id;
                if (p.Value.TryGetProperty("required", out var rq) && rq.ValueKind == JsonValueKind.True) required.Add(p.Name);
                if (p.Value.TryGetProperty("author", out var au) && au.ValueKind == JsonValueKind.String && au.GetString() is { Length: > 0 } who) authors[p.Name] = who;
            }
            foreach (var p in mods.EnumerateObject())
                if (p.Value.TryGetProperty("hidden", out var h) && h.ValueKind == JsonValueKind.True) res[p.Name] = HiddenMark;
                else if (p.Value.TryGetProperty(lang, out var t) && t.GetString() is { Length: > 0 } s) res[p.Name] = s;
            if (lang == "ru") MarkOurTranslations(modlistId, res);
        }
        catch { }
        return res;
    }

    /// <summary>every mod our own Russian delta translates says so at the end of its description, Russian
    /// launcher only (the English one has neither these lines nor the deltas). The translation folder's own text (Bounty
    /// Contracts: author, link, "unofficial, made with AI") when it has one, otherwise the our line.</summary>
    public const string OurTranslationLine = "Русский перевод: FunkyPlay, неофициальный, сделан с помощью ИИ.";

    /// <summary>a description without its own full
    /// stop gets one before the translation line.</summary>
    internal static string Sentence(string s) { s = s.TrimEnd(); return s.Length == 0 || ".!?…»\"".Contains(s[^1]) ? s : s + "."; }

    private static void MarkOurTranslations(string modlistId, Dictionary<string, string> res)
    {
        if (RuDeltas(modlistId) is not { Files.Count: > 0 } rd) return;
        var line = rd.Folder.Length > 0 && res.TryGetValue(rd.Folder, out var own) && own != HiddenMark ? own : OurTranslationLine;
        foreach (var folder in rd.Files.Where(f => !f.Transfer && f.ModFolder.Length > 0).Select(f => f.ModFolder).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (res.TryGetValue(folder, out var d) && d == HiddenMark) continue;
            res[folder] = res.TryGetValue(folder, out var cur) && cur.Length > 0 ? (cur.Contains(line) ? cur : Sentence(cur) + " " + line) : line;
        }
    }

    /// <summary>"load": {cpu, gpu, ram} in the about file, low / medium / high (the GTA scale) or
    /// 0..2, written by the game chat per mod. Where it is there it wins over the launcher's own rough estimate (ModChoices.Load).</summary>
    public static Dictionary<string, (int Cpu, int Gpu, int Ram)> Loads(string modlistId)
    {
        var res = new Dictionary<string, (int, int, int)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string? json = null;
            var cached = CacheFile(modlistId, "about");
            if (File.Exists(cached)) try { json = File.ReadAllText(cached); } catch { }
            if (json == null || !IsAbout(json, modlistId))
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-about.json"));
                if (r == null) return res;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            using var d = JsonDocument.Parse(json);
            if (!d.RootElement.TryGetProperty("mods", out var mods)) return res;
            foreach (var p in mods.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("load", out var l) && l.ValueKind == JsonValueKind.Object)
                    res[p.Name] = (LoadLevel(l, "cpu"), LoadLevel(l, "gpu"), LoadLevel(l, "ram"));
        }
        catch { }
        return res;
    }

    internal static int LoadLevel(JsonElement l, string key)
    {
        if (!l.TryGetProperty(key, out var v)) return 0;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return Math.Clamp(n, 0, 2);
        return v.ValueKind == JsonValueKind.String ? v.GetString()?.ToLowerInvariant() switch { "medium" => 1, "high" => 2, _ => 0 } : 0;
    }

    /// <summary>per mod folder the about file's short line in both languages, whatever the
    /// launcher's language is (the window shows Russian always and English only where the name does not say it:
    /// "nameSaysItEn": true in the about file, set by the game chats).</summary>
    public static Dictionary<string, (string Ru, string En, bool NameSaysItEn)> AboutTexts(string modlistId)
    {
        var res = new Dictionary<string, (string, string, bool)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string? json = null;
            var cached = CacheFile(modlistId, "about");
            if (File.Exists(cached)) try { json = File.ReadAllText(cached); } catch { }
            if (json == null || !IsAbout(json, modlistId))
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-about.json"));
                if (r == null) return res;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            using var d = JsonDocument.Parse(json);
            if (!d.RootElement.TryGetProperty("mods", out var mods)) return res;
            static string Get(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            foreach (var p in mods.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Object)
                    res[p.Name] = (Get(p.Value, "ru"), Get(p.Value, "en"), p.Value.TryGetProperty("nameSaysItEn", out var ns) && ns.ValueKind == JsonValueKind.True);
        }
        catch { }
        return res;
    }

    /// <summary>(Cyberpunk chat): "title" in the about file — the mod's name as the player sees it, one string for RU and EN.
    /// Used where the folder name carries Nexus noise that the general cut (ModChoices.CleanName) cannot remove; folders are not renamed.</summary>
    public static Dictionary<string, string> Titles(string modlistId)
    {
        var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string? json = null;
            var cached = CacheFile(modlistId, "about");
            if (File.Exists(cached)) try { json = File.ReadAllText(cached); } catch { }
            if (json == null || !IsAbout(json, modlistId))
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-about.json"));
                if (r == null) return res;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            using var d = JsonDocument.Parse(json);
            if (!d.RootElement.TryGetProperty("mods", out var mods)) return res;
            foreach (var p in mods.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("title", out var t)
                    && t.ValueKind == JsonValueKind.String && t.GetString()?.Trim() is { Length: > 0 } title)
                    res[p.Name] = title;
        }
        catch { }
        return res;
    }

    /// <summary>per mod folder the authors as split by hand ("authors", src/tools/authors_split.json; else the one
    /// "author" string as written on the mod's page) and the uploader's Nexus memberId ("authorId") — only when the single author
    /// is the uploader, so "Author's page" never leads to someone else.</summary>
    public static Dictionary<string, (string[] Names, long AuthorId)> AuthorInfo(string modlistId)
    {
        var res = new Dictionary<string, (string[], long)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string? json = null;
            var cached = CacheFile(modlistId, "about");
            if (File.Exists(cached)) try { json = File.ReadAllText(cached); } catch { }
            if (json == null || !IsAbout(json, modlistId))
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-about.json"));
                if (r == null) return res;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            using var d = JsonDocument.Parse(json);
            if (!d.RootElement.TryGetProperty("mods", out var mods)) return res;
            foreach (var p in mods.EnumerateObject())
            {
                string[]? names = null;
                if (p.Value.TryGetProperty("authors", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    names = arr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).ToArray();
                if ((names == null || names.Length == 0) && p.Value.TryGetProperty("author", out var au) && au.ValueKind == JsonValueKind.String && au.GetString() is { Length: > 0 } who)
                    names = new[] { who.Trim() };
                if (names == null || names.Length == 0) continue;
                var id = p.Value.TryGetProperty("authorId", out var ai) && ai.TryGetInt64(out var v) && v > 0 && names.Length == 1 ? v : 0;
                res[p.Name] = (names, id);
            }
        }
        catch { }
        return res;
    }

    /// <summary>the translation deltas of a modlist (downloaded data, else the copy built into the launcher), null if none.</summary>
    public static TranslationDeltas? RuDeltas(string modlistId)
    {
        if (AppConfig.NexusEdition) return null;
        try
        {
            string? json = null;
            var cached = CacheFile(modlistId, "ru-deltas");
            if (File.Exists(cached)) try { json = File.ReadAllText(cached); } catch { }
            if (json == null)
            {
                var r = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/addons/{modlistId}-ru-deltas.json"));
                if (r == null) return null;
                using var sr = new StreamReader(r.Stream);
                json = sr.ReadToEnd();
            }
            var d = JsonSerializer.Deserialize<TranslationDeltas>(json);
            return d != null && d.ModlistId == modlistId && d.Folder.Length > 0 ? d : null;
        }
        catch { return null; }
    }

    private static bool IsAbout(string json, string modlistId)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            return d.RootElement.TryGetProperty("modlistId", out var id) && id.GetString() == modlistId
                && d.RootElement.TryGetProperty("mods", out var m) && m.ValueKind == JsonValueKind.Object;
        }
        catch { return false; }
    }

    /// <summary>
    /// the name of a mod for the screen. An installed version keeps
    /// its own lists, so a name fixed in the data later ("ND_Nikki_hair_AXL прическа" → "… hairstyle") would reach the
    /// English launcher only after an update; a name with Russian letters is taken from the current lists instead.
    /// </summary>
    public static string ShownName(string modlistId, AddonMod x) => ShownName(modlistId, x.ModFolder, x.DisplayName.ToString());

    /// <summary>the folders that exist only for the Russian version:
    /// translations, the voice-over, our names and our translations made from deltas.</summary>
    public static HashSet<string> RussianFolders(string modlistId)
    {
        var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kind in new[] { "ru", "voice" })
            if (OfKind(modlistId, kind) is { } pack) res.UnionWith(pack.Mods.Select(x => x.ModFolder));
        if (Order(modlistId)?.Translation is { } names) res.Add(names.ModFolder);
        if (RuDeltas(modlistId) is { } rd) res.Add(rd.Folder);
        res.Remove("");
        return res;
    }

    /// <summary>the mods that really are in the modlist (all its packs, our own folders), by folder and by id.</summary>
    public static HashSet<string> InBuild(string modlistId)
    {
        var res = RussianFolders(modlistId);
        foreach (var x in All(modlistId).SelectMany(a => a.Mods)) { res.Add(x.ModFolder); res.Add(x.Id); }
        if (Order(modlistId) is { } o) res.UnionWith(o.OwnFolders);
        res.Remove("");
        return res;
    }

    public static string ShownName(string modlistId, string folder, string name)
    {
        if (Loc.Lang != "en" || !System.Text.RegularExpressions.Regex.IsMatch(name, "[А-Яа-яЁё]")) return name;
        _currentNames ??= new();
        if (!_currentNames.TryGetValue(modlistId, out var map))
        {
            map = new(StringComparer.OrdinalIgnoreCase);
            foreach (var kind in new[] { "main", "adult", "ru", "hd", "high", "heavy" })
                if (Load(modlistId, kind, current: true) is { } a)
                    foreach (var m in a.Mods)
                        if (m.DisplayName.En.Length > 0) { map.TryAdd(m.ModFolder, m.DisplayName.En); map.TryAdd(m.Id, m.DisplayName.En); } // the folder may be the Latin one, the id stays
            _currentNames[modlistId] = map;
        }
        return map.TryGetValue(folder, out var en) && !System.Text.RegularExpressions.Regex.IsMatch(en, "[А-Яа-яЁё]") ? en : name;
    }

    private static Dictionary<string, Dictionary<string, string>>? _currentNames;

    private static AddonFile? Load(string modlistId, string kind) => Load(modlistId, kind, current: false);

    /// <summary>an installed build keeps its own list, but a link fixed in the newest list (where the same file is
    /// downloaded from: Nexus mod, file, page, url) reaches it. Only for a mod with the same folder and the very same files.</summary>
    private static void FixedLinks(AddonFile pinned, string modlistId, string kind)
    {
        AddonFile? cur;
        try { cur = RawJson(modlistId, kind) is { } j ? JsonSerializer.Deserialize<AddonFile>(j) : null; } catch { cur = null; }
        if (cur == null || cur.ModlistId != modlistId) return;
        var byFolder = cur.Mods.Where(x => x.ModFolder.Length > 0).GroupBy(x => x.ModFolder, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var m in pinned.Mods)
        {
            PageSteps(m, cur.Mods);
            if (m.ModFolder.Length == 0 || !byFolder.TryGetValue(m.ModFolder, out var c) || !SameFiles(m, c)) continue;
            m.Nexus = c.Nexus ?? m.Nexus;
            m.Url = c.Url;
            for (var i = 0; i < m.Archives.Count; i++) m.Archives[i].Nexus = c.Archives[i].Nexus;
        }
    }

    /// <summary>how to find the same files on the same page (the steps of the manual window) reaches a modlist installed before,
    /// whatever its mod folder was called then (Starfield 0.1.4: "RU озвучка - NGC404", now a Latin name).</summary>
    internal static void PageSteps(AddonMod m, List<AddonMod> newest)
    {
        if (string.IsNullOrEmpty(m.Url) || m.Archives.Count == 0) return;
        if (newest.FirstOrDefault(x => x.Url == m.Url && SameFiles(m, x)) is not { } c) return;
        m.SkipFile = c.SkipFile; m.PageMark = c.PageMark;
        for (var i = 0; i < m.Archives.Count; i++) m.Archives[i].PageRow = c.Archives[i].PageRow;
    }

    /// <summary>The same files: every archive with the same name and the same checksum (or size, where a list has no checksum).</summary>
    internal static bool SameFiles(AddonMod a, AddonMod b)
    {
        static bool Same(AddonArchive? x, AddonArchive? y)
        {
            x ??= new(); y ??= new();
            if (!string.Equals(x.LocalFileName, y.LocalFileName, StringComparison.OrdinalIgnoreCase)) return false;
            return !string.IsNullOrEmpty(x.Sha256) && !string.IsNullOrEmpty(y.Sha256) ? string.Equals(x.Sha256, y.Sha256, StringComparison.OrdinalIgnoreCase) : x.Size == y.Size;
        }
        return Same(a.Archive, b.Archive) && a.Archives.Count == b.Archives.Count && a.Archives.Zip(b.Archives).All(p => Same(p.First, p.Second));
    }

    /// <summary>current = the newest lists (cache or built in), not the installed version's own copy.</summary>
    private static AddonFile? Load(string modlistId, string kind, bool current)
    {
        try
        {
            AddonFile? a = null;
            var cached = CacheFile(modlistId, kind);
            if (!current && Pinned(modlistId, kind) is (true, var pinned))
            {
                if (pinned == null) return null; // the installed version had no such pack
                a = JsonSerializer.Deserialize<AddonFile>(pinned);
                if (a != null) FixedLinks(a, modlistId, kind);
            }
            else if (!AppConfig.NexusEdition && File.Exists(cached)) // Nexus version: only the lists built into this file
                try { a = JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(cached)); } catch { a = null; }
            if (a == null || a.ModlistId != modlistId)
            {
                var uri = new Uri($"pack://application:,,,/addons/{modlistId}-{kind}.json");
                var res = System.Windows.Application.GetResourceStream(uri);
                if (res == null) return null;
                using var s = res.Stream;
                a = JsonSerializer.Deserialize<AddonFile>(s);
            }
            if (a == null || a.ModlistId != modlistId) return null;
            foreach (var m in a.Mods) { m.Archive ??= new(); m.Nexus ??= new(); } // "archive": null in a list must not break the whole pack
            // "bundled": our own mod whose folder comes with the base install — the pack downloads nothing, it only switches it on
            // a mod whose rights are not confirmed is never installed, and neither is any mod that needs it
            var waiting = a.Mods.Where(m => !string.IsNullOrEmpty(m.Status) && m.Status != "ready").SelectMany(m => new[] { m.ModFolder, m.Id })
                .Where(x => !string.IsNullOrEmpty(x)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (var grew = waiting.Count > 0; grew;)
            {
                grew = false;
                foreach (var m in a.Mods)
                    if (!waiting.Contains(m.ModFolder) && (m.DependsOn ?? new()).Any(waiting.Contains)) { waiting.Add(m.ModFolder); grew = true; }
            }
            a.Mods = a.Mods.Where(m => !waiting.Contains(m.ModFolder) && !m.Blocked && m.Install.Type != "skip" && m.ModFolder.Length > 0
                && (string.IsNullOrEmpty(m.Status) || m.Status == "ready")
                && (!string.IsNullOrEmpty(m.Archive.LocalFileName) || m.Archives.Count > 0 || m.Install.Type == "bundled")).ToList();
            foreach (var m in a.Mods)
                if (m.DisplayName.Ru.Length == 0) { m.DisplayName.Ru = m.Id; m.DisplayName.En = m.Id; }
            if (Order(modlistId)?.LatinInForce is { Count: > 0 } lat) // Latin folder names at a new install
                foreach (var m in a.Mods)
                    if (lat.TryGetValue(m.ModFolder, out var v)) m.ModFolder = v;
            return a.Mods.Count > 0 ? a : null;
        }
        catch { return null; }
    }
}

/// <summary>why a mod that is not adult itself is left out of "without 18+" (the 18+ mods it needs).</summary>
public sealed class OffWithoutAdult
{
    [JsonPropertyName("needs")] public List<string> Needs { get; set; } = new();
    [JsonPropertyName("ru")] public string Ru { get; set; } = "";
    [JsonPropertyName("en")] public string En { get; set; } = "";
}
