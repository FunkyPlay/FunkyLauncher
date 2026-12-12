// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №16 (free since 28.11, Funky) game mode+: an own list of programs to close for each modlist (the launcher's game mode
/// closes them at PLAY and starts them again after the game) and a high priority for the game process.
/// The 28.11 layout: in the "···" menu next to PLAY. Not in the Nexus version.
/// </summary>
public static class GamePlus
{
    private static (List<string> Apps, bool OnPlay)? _swapped;

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.GameStarting += Starting;
        BuildTools.GameStarted += Started;
        BuildTools.GameExited += (_, _) => PutBack();
        BuildTools.Add("gamemode", "⚡", () => Ui.T("Игровой режим+", "Game mode+"),
            () => Ui.T("Закрывает выбранные тобой программы на время игры этой сборки и даёт игре приоритет; после игры всё как было.", "Closes the programs you picked while this modlist's game runs and gives the game priority; afterwards all is restored."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "menu");
    }

    /// <summary>Never offered or closed (Legal 19.11): Windows itself, security and antivirus software, our launcher.</summary>
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "csrss", "winlogon", "dwm", "lsass", "services", "svchost", "smss", "wininit", "sihost", "taskmgr", "ctfmon", "searchhost", "startmenuexperiencehost",
        "shellexperiencehost", "textinputhost", "securityhealthsystray", "securityhealthservice", "msmpeng", "nissrv", "mpcmdrun", "smartscreen",
        "avp", "avpui", "ksde", "ksdeui", "ekrn", "egui", "avastui", "avastsvc", "avgui", "avgsvc", "bdagent", "vsserv", "mbam", "mbamtray", "norton", "nortonsecurity",
        "mcshield", "mcuicnt", "drweb", "spideragent", "360tray", "funkylauncher",
    };

    public static bool IsProtected(string name) => Protected.Contains(name) || name.StartsWith("Kaspersky", StringComparison.OrdinalIgnoreCase);

    /// <summary>The modlist has its own list: the launcher's game mode (right after this event) takes it instead of the general one.</summary>
    private static void Starting(ModlistInfo m)
    {
        var s = BuildTools.Settings;
        if (!BuildData.Current.GameLists.TryGetValue(m.Id, out var list) || list.Count == 0) return;
        _swapped = (s.GameApps.ToList(), s.GameOnPlay);
        s.GameApps = list.Where(n => !IsProtected(n)).ToList();
        s.GameOnPlay = true;
        BuildTools.Log($"game mode+ {m.Id}: {list.Count} programs");
    }

    /// <summary>The player's general list comes back as soon as the game mode has read the modlist's one.</summary>
    private static void PutBack()
    {
        if (_swapped is not { } o) return;
        BuildTools.Settings.GameApps = o.Apps;
        BuildTools.Settings.GameOnPlay = o.OnPlay;
        _swapped = null;
    }

    private static void Started(ModlistInfo m, int pid)
    {
        PutBack();
        if (BuildData.Current.GameHighPriority)
            try { using var p = Process.GetProcessById(pid); p.PriorityClass = ProcessPriorityClass.High; BuildTools.Log("game priority: high"); }
            catch (Exception ex) { BuildTools.Log("priority: " + ex.Message); }
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var d = BuildData.Current;
        var prio = new CheckBox { Content = Ui.T("Высокий приоритет для игры (Windows отдаёт ей процессор в первую очередь)", "High priority for the game (Windows gives it the processor first)"), IsChecked = d.GameHighPriority };
        prio.Click += (_, _) => { d.GameHighPriority = prio.IsChecked == true; BuildData.Save(); };
        root.Children.Add(prio);
        root.Children.Add(new Border { Height = 12 });
        var m = BuildTools.Selected;
        if (m == null) { root.Children.Add(Ui.Text(Ui.T("Выбери установленную сборку в Библиотеке.", "Pick an installed modlist in Library."))); return; }
        root.Children.Add(Ui.Title(Ui.T("Что закрывать для ", "What to close for ") + m.Name));
        root.Children.Add(Ui.Text(Ui.T("Отметь программы: при нажатии «Играть» лаунчер закроет их (игровой режим), после игры запустит снова. Без своего списка работает общий список из «Игрового режима» в Инструментах.",
            "Tick programs: at \"Play\" the launcher closes them (game mode) and starts them again after the game. Without an own list the general Game mode list in Tools is used."), bottom: 2));
        root.Children.Add(Ui.Text(Ui.T("Закрываются только выбранные тобой программы; несохранённые данные в них могут пропасть. Системные программы Windows и антивирус в списке не появляются и не закрываются.",
            "Only the programs you picked are closed; unsaved data in them may be lost. Windows system programs and antivirus never appear in the list and are never closed."), 12, Ui.Warn, bottom: 6));
        if (!d.GameLists.TryGetValue(m.Id, out var list)) list = new();
        List<RunningApp> running;
        try { running = GameMode.RunningApps(); } catch { running = new(); }
        var names = running.Where(a => !IsProtected(a.Name)).Select(a => (a.Name, a.Title)).Concat(list.Select(n => (n, n)))
            .GroupBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(x => x.Item2).ToList();
        foreach (var (name, title) in names)
        {
            var cb = new CheckBox { Content = title == name ? name : $"{title}  ({name})", IsChecked = list.Contains(name, StringComparer.OrdinalIgnoreCase), Margin = new Thickness(0, 2, 0, 0) };
            cb.Click += (_, _) =>
            {
                var l = d.GameLists.TryGetValue(m.Id, out var x) ? x : d.GameLists[m.Id] = new();
                l.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (cb.IsChecked == true) l.Add(name);
                if (l.Count == 0) d.GameLists.Remove(m.Id);
                BuildData.Save();
            };
            root.Children.Add(cb);
        }
        root.Children.Add(Ui.Row(Ui.Button(Ui.T("Обновить список программ", "Refresh the program list"), () => Fill(root), height: 30)));
    }
}
