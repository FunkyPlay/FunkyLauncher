// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №47 "Game hung": a hotkey pressed twice (Ctrl+Alt+F11 by default) or a button ends the game
/// started with PLAY and starts it again like PLAY (with the check and the backup); a pop-up when the game hasn't answered
/// for about 30 s. The 28.11 layout: in the "···" menu next to PLAY. Not in the Nexus version.
/// </summary>
public static class Hang
{
    private static int _pid;
    private static DispatcherTimer? _timer;
    private static int _ticks;
    private static bool _hadWindow;
    private static int _noWindow;
    private static int _never;
    private static DateTime _firstPress;
    private static string? _restartId;

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.GameStarted += (_, pid) => { _pid = pid; _ticks = 0; _hadWindow = false; _noWindow = 0; _never = 0; Watch(); };
        BuildTools.GameExited += Exited;
        BuildTools.Add("hang", "↻", () => Ui.T("Зависла игра", "Game hung"),
            () => Ui.T("Игра не отвечает: двойное нажатие клавиши закроет её и запустит заново.", "The game doesn't respond: press the key twice to close it and start it again."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "menu");
    }

    private static void Exited(ModlistInfo m, LaunchReport r)
    {
        _pid = 0; _timer?.Stop();
        if (_restartId != m.Id) return;
        _restartId = null;
        _ = RestartAsync(m); // it was us: start it again
    }

    private static void Watch()
    {
        _timer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick -= Tick;
        _timer.Tick += Tick;
        _timer.Start();
    }

    private static async void Tick(object? sender, EventArgs e)
    {
        if (!BuildData.Current.HangNotify || _pid == 0 || BuildTools.Playing is not { } m) return;
        var pid = _pid;
        // Responding waits up to 5 s for the window — never on the UI thread
        var (window, responding) = await Task.Run(() =>
        {
            try { using var p = Process.GetProcessById(pid); return p.HasExited ? ((bool?)null, true) : p.MainWindowHandle == IntPtr.Zero ? (false, true) : (true, p.Responding); }
            catch { return ((bool?)null, true); }
        });
        if (WindowGone(window, ref _hadWindow, ref _noWindow))
        {
            BuildTools.Log($"the game's window has been gone for 30 s, its process pid {pid} is still there");
            BuildTools.Notify(Loc.T("hang.window.title"), Loc.F("hang.window.text", m.Game));
        }
        if (NeverShown(window, _hadWindow, ref _never))
        {
            BuildTools.Log($"the game has shown no window for 5 min, its process pid {pid} is there");
            BuildTools.Notify(Loc.T("hang.nowindow.title"), Loc.F("hang.nowindow.text", m.Game));
        }
        _ticks = responding ? 0 : _ticks + 1;
        if (_ticks == 6) // ~30 s without an answer, told once per hang
        {
            BuildTools.Log($"the game has not answered for 30 s, pid {pid}");
            BuildTools.Notify(Ui.T("Игра не отвечает", "The game doesn't respond"),
                Ui.T($"{m.Name}: если она не оживёт, нажми {KeyText} два раза: игра закроется и запустится снова. Несохранённое пропадёт.",
                     $"{m.Name}: if it doesn't come back, press {KeyText} twice: the game closes and starts again. Unsaved progress is lost."));
        }
    }

    /// <summary>The game runs for 5 min (60 looks in a row) and has not opened a window once: told once. A modded start may
    /// take minutes, so not sooner.</summary>
    internal static bool NeverShown(bool? window, bool had, ref int looks)
    {
        looks = window == false && !had ? looks + 1 : 0;
        return looks == 60;
    }

    /// <summary>A game that had a window has none for ~30 s (6 looks in a row) and is still there: told once. A game that has not
    /// opened its window yet (a long start with mods) is never taken for a frozen one.</summary>
    internal static bool WindowGone(bool? window, ref bool had, ref int without)
    {
        if (window == true) had = true;
        without = window == false && had ? without + 1 : 0;
        return without == 6;
    }

    private static string KeyText => SaveKeys.Text(SaveKeys.Get("restart"));

    /// <summary>The hotkey: the first press warns, the second within 5 s restarts.</summary>
    public static void RestartPressed()
    {
        if (BuildTools.Playing is not { } m) { BuildTools.Notify("Funky Launcher", Ui.T("Игра, запущенная через лаунчер, сейчас не идёт.", "No game started from the launcher is running.")); return; }
        if (DateTime.Now - _firstPress > TimeSpan.FromSeconds(5))
        {
            _firstPress = DateTime.Now;
            BuildTools.Notify(Ui.T("Перезапустить игру?", "Restart the game?"),
                Ui.T("Нажми ещё раз в течение 5 секунд: игра закроется и запустится снова. Несохранённое пропадёт.", "Press again within 5 seconds: the game closes and starts again. Unsaved progress is lost."));
            return;
        }
        _firstPress = default;
        Restart(m);
    }

    /// <summary>Ends the game; when its exit is seen, PLAY runs again. The crash window is not shown for this exit.</summary>
    public static void Restart(ModlistInfo m)
    {
        _restartId = m.Id;
        BuildTools.ExpectedExit = true;
        BuildTools.Log("restart hung game " + m.Id);
        var killed = false;
        try { if (_pid != 0) { using var p = Process.GetProcessById(_pid); p.Kill(); killed = true; } } catch { }
        if (!killed)
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(m.GameExe)))
                try { p.Kill(); } catch { } finally { p.Dispose(); }
        BuildTools.Notify(Ui.T("Перезапуск игры", "Restarting the game"), Ui.T("Закрываю зависшую игру и запускаю снова…", "Closing the hung game and starting it again…"));
    }

    private static async Task RestartAsync(ModlistInfo m)
    {
        var name = Path.GetFileNameWithoutExtension(m.GameExe);
        for (var i = 0; i < 20 && name.Length > 0 && Process.GetProcessesByName(name).Length > 0; i++) await Task.Delay(1000);
        await Task.Delay(3000); // Mod Organizer lets go of its files
        if (Catalog.Find(m.Id) is { } ml) Application.Current?.Dispatcher.Invoke(() => (Application.Current.MainWindow as MainWindow)?.PlayNow(ml));
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var d = BuildData.Current;
        root.Children.Add(Ui.Text(Ui.T($"Игра зависла и не закрывается? Нажми {KeyText} два раза подряд: лаунчер снимет процесс игры и запустит её снова, как по кнопке «Играть» (с проверкой и бэкапом). Клавишу можно сменить: Настройки → «Горячие клавиши».",
            $"The game hung and won't close? Press {KeyText} twice: the launcher ends the game's process and starts it again, like \"Play\" (with the check and backup). Change the key in Settings → \"Hotkeys\"."), bottom: 6));
        var on = new CheckBox { Content = Ui.T("Сообщать, если игра не отвечает 30 секунд", "Tell me when the game doesn't respond for 30 seconds"), IsChecked = d.HangNotify };
        on.Click += (_, _) => { d.HangNotify = on.IsChecked == true; BuildData.Save(); };
        root.Children.Add(on);
        if (BuildTools.Playing is { } m)
            root.Children.Add(Ui.Row(Ui.Button(Ui.T("Перезапустить игру сейчас", "Restart the game now"), () =>
            {
                if (Ui.Ask(Ui.T($"Закрыть {m.Name} и запустить снова? Несохранённое пропадёт.", $"Close {m.Name} and start it again? Unsaved progress is lost."))) Restart(m);
            }, primary: true, height: 30)));
        else root.Children.Add(Ui.Text(Ui.T("Сейчас игра не запущена.", "No game is running now."), 12.5, Ui.Cyan, top: 6));
    }
}
