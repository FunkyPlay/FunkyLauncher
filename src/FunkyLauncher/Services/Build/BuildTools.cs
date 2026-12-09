// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text.Json;
using System.Windows;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>One tool on the free "Modlist" page in Tools (a tab).</summary>
/// <summary>Group (28.11 layout): "build" = Tools → Modlist (and the modlist page → Mods), "saves" = the modlist page → Saves, "gallery" = → Gallery, "settings" = Settings, "menu" = the "···" menu next to PLAY.</summary>
public sealed record BuildTool(string Id, string Icon, Func<string> TitleOf, Func<string> TextOf, Func<FrameworkElement> Create, string Group = "build")
{
    public string Title => TitleOf();
    public string Text => TextOf();
}

/// <summary>
/// 27.11 (Funky, Nexus rules): everything that touches mods and modlists is free — these tools are free for everyone.
/// The launcher gives them the settings, the selected modlist and a few doors (PLAY, install); they keep their own
/// data in build-tools.json next to settings.json.
/// </summary>
public static class BuildTools
{
    private static Func<Modlist>? _selected;
    private static Action? _refresh;
    public static Settings Settings { get; private set; } = null!;
    public static readonly List<BuildTool> List = new();

    /// <summary>The selected modlist when it is installed (MO2 modlists only; GTA V has its own page).</summary>
    public static ModlistInfo? Selected =>
        _selected?.Invoke() is { } m && m.Installer != "gta" && Settings.IsInstalled(m) ? ModlistInfo.Of(Settings, m) : null;

    public static Modlist? SelectedModlist => _selected?.Invoke();

    public static IReadOnlyList<ModlistInfo> Modlists() =>
        Catalog.Items.Where(m => m.Installer != "gta" && Settings.IsInstalled(m)).Select(m => ModlistInfo.Of(Settings, m)).ToList();

    /// <summary>Right before the game starts (after the launcher's checks and backup).</summary>
    public static event Action<ModlistInfo>? GameStarting;

    /// <summary>The game process was found (pid) / the game has exited — PLAY through the launcher only.</summary>
    public static event Action<ModlistInfo, int>? GameStarted;
    public static event Action<ModlistInfo, LaunchReport>? GameExited;

    /// <summary>The next game exit is ours ("Game hung" restarts it): no crash window for it.</summary>
    public static bool ExpectedExit { get; set; }

    /// <summary>The modlist PLAY started and whose game still runs (null = none).</summary>
    public static ModlistInfo? Playing { get; private set; }

    public static void Init(Settings s, Func<Modlist> selected, Action refresh)
    {
        if (Settings != null) return;
        Settings = s; _selected = selected; _refresh = refresh;
        BuildData.Load();
        Space.Start();
        BeforeUpdate.Start();
        GameWatch.Start();
        Profiles.Start();
        OwnMods.Start(); // after Profiles: own mods go into the rebuilt profiles
        Mover.Start();
        Changes.Start();
        Graphics.Start();
        MoveFile.Start();
        GameSettings.Start();
        Shortcut.Start();
        Sync.Start();
        Heroes.Start(); // 28.11: "My saves"
        CloudSaves.Start();
        PlayBackup.Start();
        Pinned.Start();
        ShareSave.Start();
        SaveKeys.Start();
        AfterGame.Start();
        PlayTime.Start();
        GamePlus.Start();
        Hang.Start();
        Gallery.Start();
        Wishlist.Start();
        Vote.Start();
    }

    public static void Add(string id, string icon, Func<string> title, Func<string> text, Func<FrameworkElement> create, string group = "build")
    {
        List.RemoveAll(t => t.Id == id);
        List.Add(new BuildTool(id, icon, title, text, create, group));
    }

    public static IReadOnlyList<BuildTool> Group(string group) => List.Where(t => t.Group == group).ToList();

    public static void RaiseGameStarted(Settings s, Modlist m, int pid)
    {
        if (Settings == null || m.Installer == "gta") return;
        var info = ModlistInfo.Of(s, m);
        Playing = info;
        foreach (var h in GameStarted?.GetInvocationList() ?? Array.Empty<Delegate>())
            try { ((Action<ModlistInfo, int>)h)(info, pid); } catch (Exception ex) { Log("game started: " + ex.Message); }
    }

    public static void RaiseGameExited(Settings s, Modlist m, LaunchReport report)
    {
        if (Settings == null || m.Installer == "gta") return;
        Playing = null;
        var info = ModlistInfo.Of(s, m);
        foreach (var h in GameExited?.GetInvocationList() ?? Array.Empty<Delegate>())
            try { ((Action<ModlistInfo, LaunchReport>)h)(info, report); } catch (Exception ex) { Log("game exited: " + ex.Message); }
    }

    public static void RaiseGameStarting(Settings s, Modlist m)
    {
        if (Settings == null || m.Installer == "gta") return;
        foreach (var h in GameStarting?.GetInvocationList() ?? Array.Empty<Delegate>())
            try { ((Action<ModlistInfo>)h)(ModlistInfo.Of(s, m)); } catch (Exception ex) { Log("game starting: " + ex.Message); }
    }

    public static void Log(string message) => AppLog.Write("build: " + message);
    public static void Notify(string title, string text) => Views.ScreenToast.Message(title, text);
    public static void RefreshUi() { try { _refresh?.Invoke(); } catch { } }
    public static string DataDir => AppConfig.DataDir;
}

/// <summary>The free modlist tools' own settings (build-tools.json).</summary>
public sealed class BuildData
{
    public static BuildData Current { get; private set; } = new();
    private static string FilePath => Path.Combine(AppConfig.DataDir, "build-tools.json");

    // space before play
    public bool DiskCheck { get; set; } = true;
    public int DiskMinGb { get; set; } = 10;

    // backup before update: modlist id → the version it was made for and its folder
    public Dictionary<string, BeforeUpdateMark> BeforeUpdate { get; set; } = new();

    // game version watch: on, backup on a change, modlist id → the game version already told about
    public bool GameWatch { get; set; } = true;
    public bool GameWatchBackup { get; set; } = true;
    public Dictionary<string, string> GameSeen { get; set; } = new();

    // own modlist profiles: modlist id → profiles, and the one PLAY starts ("" = the modlist's own)
    public Dictionary<string, List<OwnProfile>> Profiles { get; set; } = new();
    public Dictionary<string, string> ActiveProfile { get; set; } = new();

    // own mods on top of the modlist: modlist id → mods (files in DataDir\ownmods\<id>)
    public Dictionary<string, List<global::FunkyLauncher.Services.Build.OwnMods.Entry>> OwnMods { get; set; } = new();

    // what changed in the modlist: modlist id → one entry per update
    public Dictionary<string, List<ChangeEntry>> Changes { get; set; } = new();

    // graphics presets: modlist id → "quality" / "balance" / "performance"
    public Dictionary<string, string> Preset { get; set; } = new();

    // copy of the game's own settings: at PLAY when changed, extra files the player added, the last copied state
    public bool SettingsAuto { get; set; } = true;
    public Dictionary<string, List<string>> SettingsExtra { get; set; } = new();
    public Dictionary<string, string> SettingsStamp { get; set; } = new();

    // settings sync between PCs: on, the cloud folder, the last written state, the date of the last file taken or written (UTC)
    public bool SyncOn { get; set; }
    public string SyncFolder { get; set; } = "";
    public string SyncHash { get; set; } = "";
    public DateTime? SyncApplied { get; set; }

    // cloud save copy (28.11): on, the cloud folder, archives kept per modlist, the last copy
    public bool CloudOn { get; set; }
    public string CloudFolder { get; set; } = "";
    public int CloudKeep { get; set; } = 10;
    public DateTime? CloudLast { get; set; }
    public string CloudLastFile { get; set; } = "";
    public string CloudError { get; set; } = "";

    // backup during play (28.11): every N minutes (0 = off), a pop-up after it
    public int PlayBackupMinutes { get; set; }
    public bool PlayBackupNotify { get; set; }

    // pinned backups (28.11): modlist id → backup folder names with a note; rotation never removes them
    public Dictionary<string, List<PinnedBackup>> Pinned { get; set; } = new();

    // own hotkeys (28.11): action id → "mods:vk" ("" = none; missing = the default)
    public Dictionary<string, string> Keys { get; set; } = new();

    // after the game (28.11): "none" / "close" / "sleep" / "shutdown", a backup first, only once
    public string AfterGame { get; set; } = "none";
    public bool AfterBackup { get; set; } = true;
    public bool AfterOnce { get; set; }

    // play time (28.11): modlist id → sessions started with PLAY
    public Dictionary<string, PlayStats> Play { get; set; } = new();

    // game mode+ (28.11): modlist id → its own programs to close at PLAY; a high priority for the game
    public Dictionary<string, List<string>> GameLists { get; set; } = new();
    public bool GameHighPriority { get; set; }

    // game hung (28.11): a pop-up after ~30 s without an answer
    public bool HangNotify { get; set; } = true;

    // wishlist (28.11): the player's own games, kept only on this PC
    public List<WishGame> Wish { get; set; } = new();

    // voting (28.11): a random number of this launcher and its key, made at the first press
    public string VoteInstall { get; set; } = "";
    public string VoteKey { get; set; } = "";
    /// <summary>The answer this launcher voted for (kept here: the list is asked without the launcher's number).</summary>
    public string VoteMine { get; set; } = "";

    public static void Load()
    {
        try { if (File.Exists(FilePath)) Current = JsonSerializer.Deserialize<BuildData>(File.ReadAllText(FilePath)) ?? new(); } catch { Current = new(); }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(AppConfig.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { BuildTools.Log("save: " + ex.Message); }
    }
}
