// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Management;
using System.Text;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>what the launcher remembers for the report's summary: the last problem it saw and how the last game
/// run ended. Kept in settings, nothing else uses it.</summary>
public sealed class ReportEvent
{
    public string Modlist { get; set; } = "";
    public string What { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime At { get; set; }
    /// <summary>the crash report's first module line and the log's name; null = no crash report.</summary>
    public string? Crash { get; set; }
}

/// <summary>
/// (our
/// task, our list): the first files of the error report. summary.txt reads in a minute: the game, the modlist and its card,
/// the mods on and how they differ from the modlist, the PC, the disks (no names), Nexus, the last problem. mods.txt: every mod
/// and plugin in order. Never collected: the computer and user name (the report's mask hides them), serial numbers, addresses,
/// other programs, personal files. The adult mods the player added are named nowhere: "a player's 18+ mod, name hidden", and
/// their folders, plugins and archives go to <see cref="ReportMask.Hidden"/> for every file of the report.
/// A value that cannot be read says so; the rest still goes.
/// </summary>
public static class ReportSummary
{
    // the summary in the launcher's language, the same lines in the same order
    private static string R(string ru, string en) => Loc.Lang == "en" ? en : ru;
    public static string Unknown => R("не удалось узнать", "could not read");
    public static string HiddenPlayerMod => R("мод игрока 18+, название скрыто", "a player's 18+ mod, name hidden");

    public sealed record Parts(string Summary, string Mods, List<string> HiddenNames);

    /// <summary>One line of MO2's mod list, in the order the MO2 window shows (the lowest priority first).</summary>
    public sealed record ModLine(string Folder, bool On, string Version, bool Ours, bool PlayerAdult, bool OffByPlayer, bool Dropped = false);

    public static void Problem(Settings s, Modlist m, string what, string detail)
    {
        try { s.LastProblem = new ReportEvent { Modlist = m.Id, What = what, Detail = Short(detail), At = DateTime.Now }; s.Save(); } catch { }
    }

    public static void Run(Settings s, Modlist m, LaunchReport r)
    {
        try
        {
            var how = r.Result switch
            {
                LaunchResult.Ok => R("игра закрылась как обычно", "the game closed normally"),
                LaunchResult.NotStarted => R("игра не запустилась", "the game did not start"),
                LaunchResult.ClosedEarly => R("игра закрылась сразу после запуска", "the game closed right after start"),
                _ => R("игра вылетела", "the game crashed"),
            };
            s.LastRun = new ReportEvent { Modlist = m.Id, What = how, Detail = R($"проработала {(int)r.RunTime.TotalSeconds} с", $"ran {(int)r.RunTime.TotalSeconds} s") + (r.CrashFile != null ? R(", есть отчёт о вылете", ", there is a crash report") : "")
                    + (r.ExitCode is { } code && r.Result != LaunchResult.Ok ? R($", код выхода {RunSigns.CodeText(code)}", $", exit code {RunSigns.CodeText(code)}") : "") + (r.ModsLoaded == false ? R(", моды не загрузились", ", the mods did not load") : ""), At = DateTime.Now,
                Crash = r.CrashFile != null ? CrashLine(r.CrashFile) : null };
            s.Save();
        }
        catch { }
    }

    private static string Short(string t)
    {
        t = (t ?? "").Replace("\r", "").Trim();
        var lines = t.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(3);
        t = string.Join(" / ", lines);
        return t.Length > 300 ? t[..300] + "…" : t;
    }

    /// <param name="context">What the player was doing or what the launcher showed (the window the report came from), or null.</param>
    /// <param name="withMods">False for "Report a flaw": only the summary goes, no file list.</param>
    public static Parts Build(Settings s, Modlist m, GameInfo? game, string? context, bool withMods = true)
    {
        // (real-data example): GTA V is the game folder the launcher works with, not the first copy found on the PC
        if (m.Installer == "gta" && Safe(() => GtaGame(s), null) is { } gg) game = gg;
        var mods = Safe(() => ReadMods(s, m), new List<ModLine>());
        var hidden = Safe(() => HiddenPlayerNames(s, m, mods), new List<string>());
        var sb = new StringBuilder();
        sb.AppendLine($"Funky Launcher {AppConfig.Version} · {DateTime.Now:dd.MM.yyyy HH:mm}");
        if (!string.IsNullOrWhiteSpace(context)) sb.AppendLine(R("Откуда отчёт: ", "Report from: ") + Short(context));
        sb.AppendLine();

        sb.AppendLine(R("ИГРА", "GAME"));
        Line(sb, () => game == null ? R($"{m.Game}: не найдена", $"{m.Game}: not found") : R($"{m.Game}, версия {Or(game.Version)} (сборке нужна {Or(m.GameVersion)}), магазин: {Store(game.Path)}", $"{m.Game}, version {Or(game.Version)} (the modlist needs {Or(m.GameVersion)}), store: {Store(game.Path)}"));
        sb.AppendLine();

        sb.AppendLine(R("СБОРКА", "MODLIST"));
        if (m.Installer == "gta")
            Line(sb, () => $"{SystemCheck.ShownTitle(m)}: {GtaBuild(game?.Path)}");
        else
        {
            Line(sb, () => R($"{SystemCheck.ShownTitle(m)}, версия {s.InstalledVersion(m) ?? "не установлена"} (последняя {m.Version})", $"{SystemCheck.ShownTitle(m)}, version {s.InstalledVersion(m) ?? "not installed"} (latest {m.Version})"));
            Line(sb, () => R($"Карточка: {Card(s, m)}; вариант: {Variant(s, m)}", $"Card: {Card(s, m)}; variant: {Variant(s, m)}"));
            Line(sb, () => R($"Язык сборки: {(TranslationService.RussianOn(s, m) ? "русский" : "английский")}", $"Modlist language: {(TranslationService.RussianOn(s, m) ? "Russian" : "English")}"));
        }
        Line(sb, () => Packs(s, m));
        Line(sb, () => ModsLine(m, mods));
        Line(sb, () => Differences(mods));
        sb.AppendLine();

        sb.AppendLine(R("КОМПЬЮТЕР", "PC"));
        HardwareInfo? h = null;
        Line(sb, () => { h = PcCheck.Read(s.InstallDir(m)); var date = h.DriverDate is { } d ? R($" от {d:dd.MM.yyyy}", $" of {d:dd.MM.yyyy}") : "";
            return R($"Видеокарта: {Or(h.Gpu)}, {(h.VramGb > 0 ? $"{h.VramGb:0.#} ГБ" : "память " + Unknown)}, драйвер {Or(h.DriverVersion)}{date}",
                $"Graphics card: {Or(h.Gpu)}, {(h.VramGb > 0 ? $"{h.VramGb:0.#} GB" : "memory " + Unknown)}, driver {Or(h.DriverVersion)}{date}"); });
        Line(sb, () => h == null ? R("Процессор: ", "CPU: ") + Unknown : R($"Процессор: {Or(h.Cpu)}, ядер: {h.Cores}, потоков: {h.Threads}", $"CPU: {Or(h.Cpu)}, cores: {h.Cores}, threads: {h.Threads}"));
        Line(sb, () => h == null || h.RamGb <= 0 ? R("Оперативная память: ", "RAM: ") + Unknown : R($"Оперативная память: {Math.Round(h.RamGb)} ГБ", $"RAM: {Math.Round(h.RamGb)} GB"));
        Line(sb, () => $"Windows {(Environment.OSVersion.Version.Build >= 22000 ? "11" : "10")}, {R("сборка", "build")} {Environment.OSVersion.Version.Build}{Ubr()}, {(Environment.Is64BitOperatingSystem ? "64" : "32")}{R("-бит", "-bit")}");
        Line(sb, () => Runtimes.Line(Runtimes.NetRelease(), Runtimes.VcX64())); // what ScriptHookVDotNet needs
        Line(sb, () => h == null || h.ScreenWidth <= 0 ? R("Экран: ", "Screen: ") + Unknown : R("Экран: ", "Screen: ") + $"{h.ScreenWidth}×{h.ScreenHeight}");
        Line(sb, () => R("Файл подкачки: ", "Page file: ") + PageFile());
        Line(sb, () => R("Диск сборки: ", "Modlist disk: ") + Disk(s.InstallDir(m)));
        Line(sb, () => game == null ? R("Диск игры: игра не найдена", "Game disk: game not found")
            : SameDrive(game.Path, s.InstallDir(m)) ? R("Диск игры: тот же", "Game disk: the same") : R("Диск игры: ", "Game disk: ") + Disk(game.Path));
        sb.AppendLine();

        sb.AppendLine("NEXUS");
        Line(sb, () => R("Вход: ", "Login: ") + (WabbajackService.IsNexusLoggedIn ? R("есть", "yes") : R("нет", "no")) + $"; Premium: {Premium()}");
        sb.AppendLine();

        sb.AppendLine(R("ПОСЛЕДНЕЕ", "LAST"));
        Line(sb, () => s.LastProblem is { } p ? R("Ошибка: ", "Error: ") + $"{p.At:dd.MM HH:mm}, {p.What}{Other(p, m)}: {p.Detail}" : R("Ошибка: лаунчер ошибок не запомнил", "Error: the launcher kept no errors"));
        Line(sb, () => s.LastRun is { } r ? R("Последний запуск игры: ", "Last game run: ") + $"{r.At:dd.MM HH:mm}{Other(r, m)}, {r.What}, {r.Detail}" : R("Последний запуск игры: не было", "Last game run: none"));
        Line(sb, () => s.LastRun is { Crash: { Length: > 0 } c } ? R("Вылет: ", "Crash: ") + c : ""); // only when there is a crash report

        return new Parts(sb.ToString(), withMods ? Safe(() => ModsText(s, m, mods, game, hidden), Unknown) : "", hidden);
    }

    private static readonly System.Text.RegularExpressions.Regex ModuleAt =
        new(@"([\w\-.]{1,60}\.(?:exe|dll|asi))\s*\+\s*(?:0x)?([0-9A-Fa-f]{1,12})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static readonly System.Text.RegularExpressions.Regex Exception =
        new(@"Unhandled (?:native )?exception\s*""?([A-Z_]{6,60})""?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>"Fallout4.exe+1A2B3C (EXCEPTION_ACCESS_VIOLATION), журнал crash-….log" from the first lines of
    /// the crash report (Buffout 4, Crash Logger and the like); the log's name alone when no module line is there; never throws.</summary>
    internal static string CrashLine(string file)
    {
        var name = Path.GetFileName(file);
        try
        {
            var head = File.Exists(file) ? string.Join("\n", File.ReadLines(file).Take(40)) : "";
            var mod = ModuleAt.Match(head);
            var ex = Exception.Match(head);
            var what = mod.Success ? mod.Groups[1].Value.Trim() + "+" + mod.Groups[2].Value.ToUpperInvariant() : "";
            if (ex.Success) what = what.Length > 0 ? $"{what} ({ex.Groups[1].Value})" : ex.Groups[1].Value;
            return what.Length > 0 ? $"{what}, {R("журнал", "log")} {name}" : $"{R("журнал", "log")} {name}";
        }
        catch { return $"{R("журнал", "log")} {name}"; }
    }

    private static string Other(ReportEvent e, Modlist m) => e.Modlist == m.Id ? "" : $" ({Catalog.Find(e.Modlist)?.Title ?? e.Modlist})";

    private static void Line(StringBuilder sb, Func<string> f)
    {
        string t;
        try { t = f(); } catch { t = Unknown; }
        if (t.Length > 0) sb.AppendLine(t);
    }

    private static T Safe<T>(Func<T> f, T fallback) { try { return f(); } catch { return fallback; } }

    private static string Or(string? v) => string.IsNullOrWhiteSpace(v) ? Unknown : v.Trim();

    internal const string MicrosoftStore = "Xbox / Microsoft Store";

    public static string Store(string gamePath)
    {
        // (real-data example: a Steam copy outside "steamapps" said "not known"): the store's own files in the folder first
        try
        {
            bool Has(string f) => File.Exists(Path.Combine(gamePath, f));
            if (Has("steam_api64.dll") || Has("steam_appid.txt")) return "Steam";
            if (Directory.EnumerateFiles(gamePath, "goggame-*.info").Any() || Has("Galaxy64.dll")) return "GOG";
            if (Has("EOSSDK-Win64-Shipping.dll") || Directory.Exists(Path.Combine(gamePath, ".egstore"))) return "Epic Games";
            if (Has("MicrosoftGame.config") || Has("appxmanifest.xml")) return MicrosoftStore;
            if (Has("PlayGTAV.exe") && !Has("steam_api64.dll")) return "Rockstar Games Launcher";
        }
        catch { }
        var p = gamePath.Replace('/', '\\');
        if (p.Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase)) return "Steam";
        if (p.Contains("GOG", StringComparison.OrdinalIgnoreCase)) return "GOG";
        if (p.Contains("Epic Games", StringComparison.OrdinalIgnoreCase)) return "Epic Games";
        if (p.Contains("XboxGames", StringComparison.OrdinalIgnoreCase) || p.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase)) return MicrosoftStore;
        if (p.Contains("Rockstar Games", StringComparison.OrdinalIgnoreCase)) return "Rockstar Games Launcher";
        return R("не определён", "unknown");
    }

    /// <summary>the card the player sees: a build installed before the cards (or without a card picked) is "Текущая".</summary>
    public static string Card(Settings s, Modlist m) =>
        m.Installer == "gta" ? R("сборка GTA V", "GTA V modlist")
        : !ModChoices.HasChoice(m) ? (ModChoices.Custom(s, m) ? CustomName : FunkyName)
        : SeparateBuild.Active(s, m) switch
        {
            SeparateBuild.Funky => FunkyName,
            SeparateBuild.Custom => CustomName,
            _ => s.IsInstalled(m) ? CurrentName : ModChoices.Custom(s, m) ? CustomName : FunkyName,
        };

    private static string FunkyName => R("Сборка Funky", "Funky's modlist");
    private static string CustomName => R("Собери сам", "Build it yourself");
    private static string CurrentName => R("Текущая", "Current");

    /// <summary>judged by what is installed, not by the version: an 18+ mod of the build or of its 18+ pack switched on
    /// in MO2 means "с 18+". Not installed yet: the player's answer.</summary>
    public static string Variant(Settings s, Modlist m)
    {
        var adult = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in Addons.Base(m.Id)?.Mods ?? new()) if (x.Adult18) adult.Add(x.ModFolder);
        foreach (var x in Addons.Adult(m.Id)?.Mods ?? new()) adult.Add(x.ModFolder);
        var answer = s.AdultAnswer == "full" ? R("целиком", "full") : s.NoAdult ? R("без 18+", "without 18+") : R("ещё не спрошено", "not asked yet");
        if (adult.Count == 0 && !ModChoices.AdultInBuild(m)) return R("18+ в сборке нет", "no 18+ in the modlist");
        if (!s.IsInstalled(m)) return answer;
        var on = Safe(() => ReadMods(s, m).Any(x => x.On && adult.Contains(x.Folder)), false);
        return on ? R("с 18+", "with 18+") : R("без 18+", "without 18+");
    }

    /// <summary>The modlist's optional packs (voice-over, DLSS/FSR, high, heavy, 18+…): on or off, as the player set them.</summary>
    private static string Packs(Settings s, Modlist m)
    {
        var parts = Addons.Extras(m.Id).Select(x => $"{PackName(x.Kind)} {(s.Addons.TryGetValue(x.Pack.AddonId, out var p) && p.On ? On : Off)}").ToList();
        return parts.Count == 0 ? "" : R("Дополнения: ", "Extras: ") + string.Join(", ", parts);
    }

    /// <summary>(real-data example): the packs by their names, not the list's inner words.</summary>
    private static string On => R("вкл", "on");
    private static string Off => R("выкл", "off");

    private static string PackName(string kind) => kind switch
    {
        "voice" => R("русская озвучка", "Russian voice-over"),
        "upscaling" => "DLSS / FSR",
        "high" => "High",
        "heavy" => "Ultra",
        "adult" => "18+",
        "planets" => R("HD планеты", "HD planets"),
        _ => kind,
    };

    private static GameInfo? GtaGame(Settings s) =>
        s.InstallDirs.TryGetValue(GtaInstallService.GameKey, out var d) && d.Length > 0 && File.Exists(Path.Combine(d, GtaInstallService.GameExe))
            ? new GameInfo { Path = d.TrimEnd('\\'), Version = GtaInstallService.ExeVersion(d) } : null;

    private static string GtaBuild(string? game)
    {
        if (game == null) return R("папка игры не выбрана", "no game folder picked");
        var b = GtaInstallService.ActiveBuild(game);
        var name = b switch { GtaInstallService.BuildFunky => FunkyName, GtaInstallService.BuildCustom => CustomName, GtaInstallService.BuildCurrent => CurrentName, null => R("моды лаунчера не установлены", "no launcher mods installed"), _ => b };
        var level = b == null ? null : GtaInstallService.ActiveLevel(game) switch { 0 => "Standard", 1 => "High", 2 => "Ultra", _ => null };
        return level == null ? name : $"{name}, {level}";
    }

    private static string ModsLine(Modlist m, List<ModLine> mods)
    {
        if (!Mo2Profile.IsNexusList(m) && mods.Count == 0) return "";
        var real = mods.Where(x => !x.Folder.EndsWith("_separator", StringComparison.OrdinalIgnoreCase)).ToList();
        return real.Count == 0 ? R("Моды: список Mod Organizer не найден", "Mods: no Mod Organizer list found") : R($"Модов включено {real.Count(x => x.On)} из {real.Count}", $"Mods on: {real.Count(x => x.On)} of {real.Count}");
    }

    private static string Differences(List<ModLine> mods)
    {
        if (mods.Count == 0) return "";
        var off = mods.Where(x => x.OffByPlayer).Select(x => x.Folder).ToList();
        var added = mods.Where(x => !x.Ours && !x.Folder.EndsWith("_separator", StringComparison.OrdinalIgnoreCase)).ToList();
        var sb = new StringBuilder();
        sb.Append(R($"Отличия от исходной сборки: выключил {off.Count}, добавил сам {added.Count} (включено {added.Count(x => x.On)})",
            $"Differences from the original modlist: switched off {off.Count}, added {added.Count} (on {added.Count(x => x.On)})"));
        if (off.Count > 0) sb.Append(R("\n  выключил: ", "\n  switched off: ") + string.Join(", ", off.Take(10)) + (off.Count > 10 ? R($" и ещё {off.Count - 10}", $" and {off.Count - 10} more") : ""));
        if (added.Count > 0)
            sb.Append(R("\n  добавил: ", "\n  added: ") + string.Join(", ", added.Take(10).Select(x => x.PlayerAdult ? HiddenPlayerMod : x.Folder)) + (added.Count > 10 ? R($" и ещё {added.Count - 10}", $" and {added.Count - 10} more") : ""));
        if (mods.Count(x => x.Dropped) is > 0 and var gone) sb.Append(R($"\n  убрано обновлением сборки: {gone}", $"\n  removed by a modlist update: {gone}"));
        return sb.ToString();
    }

    private static string Premium() =>
        NexusPremiumCheck.Current switch { NexusPremium.Yes => R("есть", "yes"), NexusPremium.No => R("нет", "no"), _ => R("неизвестно", "unknown") };

    private static string Ubr()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return k?.GetValue("UBR") is int u ? "." + u : "";
        }
        catch { return ""; }
    }

    private static string PageFile()
    {
        bool? auto = null;
        long mb = 0;
        foreach (ManagementObject c in new ManagementObjectSearcher("SELECT AutomaticManagedPagefile FROM Win32_ComputerSystem").Get())
            auto = c["AutomaticManagedPagefile"] as bool?;
        foreach (ManagementObject p in new ManagementObjectSearcher("SELECT AllocatedBaseSize FROM Win32_PageFileUsage").Get())
            mb += Convert.ToInt64(p["AllocatedBaseSize"] ?? 0);
        if (mb == 0 && auto != true) return R("нет", "none");
        var size = mb > 0 ? $"{mb / 1024.0:0.#} " + R("ГБ", "GB") : R("размер ", "size ") + Unknown;
        return auto == true ? size + R(", размер выбирает Windows", ", Windows picks the size") : size + R(", размер задан вручную", ", size set by hand");
    }

    private static bool SameDrive(string a, string b) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    /// <summary>The disk's type and free space, without its letter or name.</summary>
    private static string Disk(string path)
    {
        var (ssd, free) = PcCheck.Disk(path);
        var kind = ssd == true ? "SSD" : ssd == false ? R("жёсткий диск (HDD)", "hard disk (HDD)") : R("тип ", "type ") + Unknown;
        return free > 0 ? R($"{kind}, свободно {free / (double)(1L << 30):0} ГБ", $"{kind}, {free / (double)(1L << 30):0} GB free") : R($"{kind}, свободное место {Unknown}", $"{kind}, free space {Unknown}");
    }

    /// <summary>Has the player switched on mods of his own (yes or no, for the measurements)?</summary>
    public static bool HasOwnMods(Settings s, Modlist m) => ReadMods(s, m).Any(x => x.On && !x.Ours && !x.Folder.EndsWith("_separator", StringComparison.OrdinalIgnoreCase));

    /// <summary>MO2's mod list of the modlist, in the order its window shows; which mods are the modlist's and which the player's.</summary>
    public static List<ModLine> ReadMods(Settings s, Modlist m)
    {
        var file = AddonService.ModlistTxt(s, m);
        if (!File.Exists(file)) return new();
        var order = Addons.Order(m.Id);
        var data = Addons.All(m.Id).SelectMany(a => a.Mods).ToList();
        var ours = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in data.Select(x => x.ModFolder)) ours.Add(f);
        foreach (var f in Mo2Profile.Ours(s, m)) ours.Add(f);
        if (order != null)
        {
            foreach (var f in order.Modlist.Concat(order.OwnFolders).Concat(order.Separators).Concat(order.ModlistOff)) ours.Add(f.TrimStart('+', '-'));
            foreach (var f in NexusInstallService.ArchiveFolders(order)) ours.Add(f); // laid into an older build by an earlier repair
        }
        var known = order != null || data.Count > 0 || Mo2Profile.Ours(s, m).Count > 0;
        var wanted = ModChoices.Filter(s, m);
        var wantedOn = data.Where(wanted).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var dataFolders = data.Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var offInOrder = (order?.ModlistOff ?? new()).Select(f => f.TrimStart('+', '-')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // our folders this version's lists do not have: off is right for them
        var later = order == null ? new HashSet<string>() : NexusInstallService.ArchiveFolders(order)
            .Except(order.Modlist.Concat(order.OwnFolders), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var modsDir = AddonService.ModsDir(s, m);
        // MO2 has no version for the mods Wabbajack or the launcher put in; our list's version then
        var dataVersion = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in data) if (!string.IsNullOrWhiteSpace(x.Version)) dataVersion.TryAdd(x.ModFolder, x.Version.Trim());
        // a mod an update of the modlist took out is neither "off by the player" nor "added by the player"
        Func<string, bool> old = order == null ? _ => false : Mo2Profile.OldVersions(order);
        var list = new List<ModLine>();
        foreach (var raw in File.ReadAllLines(file).Reverse())
        {
            var l = raw.Trim();
            if (l.Length < 2 || l.StartsWith('#')) continue;
            var on = l[0] == '+' || l[0] == '*';
            var folder = l[1..].Trim();
            if (l[0] == '*') continue; // the game's own files (DLC, Creation Club) that MO2 lists without a folder
            var dropped = !dataFolders.Contains(folder) && old(folder);
            var isOurs = !known || dropped || ours.Contains(folder) || folder.EndsWith("_separator", StringComparison.OrdinalIgnoreCase);
            var expectOn = dataFolders.Contains(folder) ? wantedOn.Contains(folder) : !offInOrder.Contains(folder) && (order == null || !later.Contains(folder));
            var ver = Safe(() => MetaVersion(Path.Combine(modsDir, folder)), "");
            if (ver.Length == 0 && isOurs && dataVersion.TryGetValue(folder, out var dv)) ver = dv;
            // our own folders (FunkyPlay - …) come with the modlist: its installed version
            if (ver.Length == 0 && isOurs && (folder.StartsWith("FunkyPlay - ", StringComparison.OrdinalIgnoreCase)
                || order?.OwnFolders.Any(f => f.TrimStart('+', '-').Equals(folder, StringComparison.OrdinalIgnoreCase)) == true))
                ver = (s.InstalledVersion(m) ?? "") is { Length: > 0 } iv ? R("сборки ", "modlist ") + iv : "";
            list.Add(new ModLine(folder, on, ver, isOurs,
                !isOurs && Safe(() => PlayerAdult(Path.Combine(modsDir, folder), folder), false),
                isOurs && known && !on && expectOn && !dropped && !folder.EndsWith("_separator", StringComparison.OrdinalIgnoreCase), dropped));
        }
        return list;
    }

    private static string MetaVersion(string folder)
    {
        var ini = Path.Combine(folder, "meta.ini");
        if (!File.Exists(ini)) return "";
        foreach (var l in File.ReadLines(ini))
            if (l.StartsWith("version=", StringComparison.OrdinalIgnoreCase)) return l[8..].Trim().TrimStart('d'); // MO2 writes "d1.2" for a date version
        return "";
    }

    /// <summary>A mod the player added is adult: a Nexus page marked 18+ (the built-in list from the public Nexus API) or the
    /// words in its folder name or its plugins' names, as <see cref="AdultMods"/> decides for "Mod authors".</summary>
    public static bool PlayerAdult(string dir, string folder)
    {
        string? page = null;
        var ini = Path.Combine(dir, "meta.ini");
        if (File.Exists(ini))
        {
            string game = "", id = "";
            foreach (var l in File.ReadLines(ini))
            {
                if (l.StartsWith("gameName=", StringComparison.OrdinalIgnoreCase)) game = l[9..].Trim();
                else if (l.StartsWith("modid=", StringComparison.OrdinalIgnoreCase)) id = l[6..].Trim();
            }
            if (game.Length > 0 && long.TryParse(id, out var n) && n > 0) page = game.ToLowerInvariant() + "/" + n;
        }
        return AdultMods.IsPlayers(folder, page, Files(dir).Select(Path.GetFileName)!);
    }

    /// <summary>A mod folder's plugins and archives (top level): the names logs and crash reports use.</summary>
    private static IEnumerable<string> Files(string dir)
    {
        if (!Directory.Exists(dir)) return Enumerable.Empty<string>();
        return Directory.EnumerateFiles(dir).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".esp" or ".esm" or ".esl" or ".ba2" or ".bsa" or ".archive" or ".asi" or ".dll");
    }

    /// <summary>The names to hide in every file of the report: the adult mods the player added — the folder, its plugins and
    /// archives with and without the ending.</summary>
    private static List<string> HiddenPlayerNames(Settings s, Modlist m, List<ModLine> mods)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var modsDir = AddonService.ModsDir(s, m);
        foreach (var x in mods.Where(x => x.PlayerAdult))
        {
            names.Add(x.Folder);
            foreach (var f in Files(Path.Combine(modsDir, x.Folder)))
            {
                names.Add(Path.GetFileName(f));
                var stem = Path.GetFileNameWithoutExtension(f);
                // "Name - we.ba2" / "Name - Textures.ba2": the plugin's name is the part before " - "
                names.Add(stem);
                var dash = stem.IndexOf(" - ", StringComparison.Ordinal);
                if (dash > 0) names.Add(stem[..dash]);
            }
        }
        return names.Where(n => n.Length >= 4).OrderByDescending(n => n.Length).ToList();
    }

    private static string ModsText(Settings s, Modlist m, List<ModLine> mods, GameInfo? game, List<string> hidden)
    {
        var sb = new StringBuilder();
        // (real-data example): GTA V has no Mod Organizer: its own heading, its files by name
        if (m.Installer == "gta") sb.AppendLine(SystemCheck.ShownTitle(m) + R(": моды в папке игры", ": mods in the game folder") + (game != null ? $" ({GtaBuild(game.Path)})" : ""));
        else
        {
            sb.AppendLine($"{SystemCheck.ShownTitle(m)} {s.InstalledVersion(m) ?? m.Version}" + R(": моды по порядку, как в окне Mod Organizer (сверху вниз)", ": mods in order, as in the Mod Organizer window (top to bottom)"));
            sb.AppendLine(R("вкл/выкл · название · версия · чей мод", "on/off · name · version · whose mod"));
        }
        sb.AppendLine();
        foreach (var x in mods)
        {
            if (x.Folder.EndsWith("_separator", StringComparison.OrdinalIgnoreCase)) { sb.AppendLine("== " + x.Folder[..^10] + " =="); continue; }
            var name = x.PlayerAdult ? HiddenPlayerMod : x.Folder;
            var whose = x.Dropped ? R("убрано обновлением сборки", "removed by a modlist update") : x.Ours ? (x.OffByPlayer ? R("сборка, выключил игрок", "modlist, off by the player") : R("сборка", "modlist")) : R("игрока", "player's");
            sb.AppendLine($"[{(x.On ? On : Off)}] {name} · {(x.PlayerAdult || x.Version.Length == 0 ? "—" : x.Version)} · {whose}");
        }
        if (mods.Count == 0) sb.AppendLine(Mo2Profile.IsNexusList(m) || m.Installer != "gta" ? R("Список Mod Organizer не найден.", "No Mod Organizer list found.") : "");

        // the plugins (Fallout 4, Starfield): MO2's plugins.txt in its order, "*" = on
        var plugins = Path.Combine(Mo2Profile.ProfileDir(s, m), "plugins.txt");
        if (File.Exists(plugins) && m.Installer != "gta")
        {
            sb.AppendLine();
            sb.AppendLine(R("Плагины по порядку загрузки:", "Plugins in load order:"));
            foreach (var l in File.ReadAllLines(plugins).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')))
            {
                var p = l.TrimStart('*');
                sb.AppendLine($"[{(l.StartsWith('*') ? On : Off)}] {(hidden.Contains(p, StringComparer.OrdinalIgnoreCase) ? R("плагин мода игрока 18+, название скрыто", "a plugin of a player's 18+ mod, name hidden") : p)}");
            }
        }

        // GTA V (no MO2): the modlist's mods from the launcher's data, then the mod files in the game folder by name
        if (m.Installer == "gta")
        {
            var listed = Addons.All(m.Id).SelectMany(a => a.Mods).ToList();
            if (listed.Count > 0)
            {
                sb.AppendLine(R("Моды сборки (из данных лаунчера, с учётом выбора игрока):", "The modlist's mods (from the launcher's data, with the player's choice):"));
                var wanted = ModChoices.Filter(s, m);
                foreach (var x in listed) sb.AppendLine($"[{(wanted(x) ? R("в сборке", "in the modlist") : R("не ставится", "not installed"))}] {x.ModFolder}");
                sb.AppendLine();
            }
            if (game != null)
            {
                sb.AppendLine(R("Файлы модов в папке игры:", "Mod files in the game folder:"));
                foreach (var f in GtaModFiles(game.Path)) sb.AppendLine(AdultMods.IsPlayers(f, null, new[] { f }) ? HiddenPlayerMod : f);
            }
        }
        else if (game != null && GameLoaders.ForeignMods(m, game.Path) is { Count: > 0 } foreign)
        {
            sb.AppendLine();
            sb.AppendLine(R("Посторонние файлы модов в папке игры:", "Other mod files in the game folder:"));
            foreach (var f in foreign) sb.AppendLine(AdultMods.IsPlayers(f, null, new[] { f }) ? HiddenPlayerMod : f);
        }
        return sb.ToString();
    }

    /// <summary>GTA V: the script hooks and scripts next to the game (by name only): *.asi and dinput8.dll, the scripts folder,
    /// the top folders of "mods".</summary>
    private static IEnumerable<string> GtaModFiles(string game)
    {
        var found = new List<string>();
        foreach (var f in Directory.EnumerateFiles(game).Where(f => Path.GetExtension(f).Equals(".asi", StringComparison.OrdinalIgnoreCase)
                     || Path.GetFileName(f).Equals("dinput8.dll", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(f).Equals("ScriptHookV.dll", StringComparison.OrdinalIgnoreCase)))
            found.Add(Path.GetFileName(f));
        var scripts = Path.Combine(game, "scripts");
        if (Directory.Exists(scripts))
            foreach (var f in Directory.EnumerateFiles(scripts).Where(f => !f.EndsWith(".log", StringComparison.OrdinalIgnoreCase)).Take(200)) found.Add("scripts\\" + Path.GetFileName(f));
        var modsDir = Path.Combine(game, "mods");
        if (Directory.Exists(modsDir))
            foreach (var d in Directory.EnumerateFileSystemEntries(modsDir).Take(200)) found.Add("mods\\" + Path.GetFileName(d));
        return found;
    }
}
