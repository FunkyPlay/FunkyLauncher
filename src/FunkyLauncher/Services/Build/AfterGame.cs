// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №48 "after the game": back up the saves and then close the launcher / sleep / shut down the
/// PC once a game started with PLAY is closed. A crash never leads to sleep or shutdown; both can be cancelled from the
/// tray. Not in the Nexus version.
/// </summary>
public static class AfterGame
{
    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    private static bool _sleepCancelled;

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.GameExited += (m, r) => { if (r.Result != LaunchResult.NotStarted) _ = RunAsync(m, r); };
        BuildTools.Add("after", "⏻", () => Ui.T("После игры", "After the game"),
            () => Ui.T("Закрыл игру: лаунчер сам сделает бэкап и, если надо, усыпит или выключит ПК.", "Closed the game: the launcher backs up and, if you want, puts the PC to sleep or shuts it down."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "menu"); // the "···" menu next to PLAY
    }

    private static string ActionText(string a) => a switch
    {
        "close" => Ui.T("Закрыть лаунчер", "Close the launcher"),
        "sleep" => Ui.T("Спящий режим", "Sleep"),
        "shutdown" => Ui.T("Выключить ПК", "Shut down the PC"),
        _ => Ui.T("Ничего", "Nothing"),
    };

    private static async Task RunAsync(ModlistInfo m, LaunchReport report)
    {
        var d = BuildData.Current;
        var action = d.AfterGame;
        if (action == "none") return; // nothing picked: the launcher does nothing extra after a game
        if (BuildTools.ExpectedExit) { BuildTools.Log("after game: skipped, the launcher closed a frozen game to start it again"); return; }
        if (d.AfterBackup && Catalog.Find(m.Id) is { } ml)
            try { await BackupService.CreateAsync(BuildTools.Settings, ml, BackupKind.Auto, CancellationToken.None); } catch (Exception ex) { BuildTools.Log("after backup: " + ex.Message); }
        if (report.Result == LaunchResult.Crashed && action != "close")
        {
            BuildTools.Notify(Ui.T("Игра вылетела", "The game crashed"), Ui.T($"«{ActionText(action)}» не делаю: вдруг ты захочешь зайти снова.", $"Not doing \"{ActionText(action)}\": you may want to play again."));
            return;
        }
        if (d.AfterOnce) { d.AfterGame = "none"; BuildData.Save(); }
        BuildTools.Log("after game: " + action);
        switch (action)
        {
            case "close":
                (Application.Current?.MainWindow as MainWindow)?.ExitForGood();
                break;
            case "shutdown":
                Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 120 /c \"" + Ui.T("Funky Launcher: игра закрыта, ПК выключится через 2 минуты.", "Funky Launcher: the game is closed, the PC shuts down in 2 minutes.") + "\"") { CreateNoWindow = true, UseShellExecute = false });
                TrayItems.Add("after-cancel", Ui.T("✕ Отменить выключение ПК", "✕ Cancel the shutdown"), () =>
                {
                    try { Process.Start(new ProcessStartInfo("shutdown.exe", "/a") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
                    TrayItems.Remove("after-cancel");
                    BuildTools.Notify("Funky Launcher", Ui.T("Выключение отменено.", "Shutdown cancelled."));
                });
                BuildTools.Notify(Ui.T("ПК выключится через 2 минуты", "The PC shuts down in 2 minutes"), Ui.T("Отменить: значок лаунчера у часов → «Отменить выключение».", "To cancel: the launcher's tray icon → \"Cancel the shutdown\"."));
                break;
            case "sleep":
                _sleepCancelled = false;
                TrayItems.Add("after-cancel", Ui.T("✕ Отменить сон", "✕ Cancel sleep"), () => { _sleepCancelled = true; TrayItems.Remove("after-cancel"); BuildTools.Notify("Funky Launcher", Ui.T("Сон отменён.", "Sleep cancelled.")); });
                BuildTools.Notify(Ui.T("ПК уснёт через минуту", "The PC sleeps in a minute"), Ui.T("Отменить: значок лаунчера у часов → «Отменить сон».", "To cancel: the launcher's tray icon → \"Cancel sleep\"."));
                await Task.Delay(TimeSpan.FromMinutes(1));
                TrayItems.Remove("after-cancel");
                if (!_sleepCancelled && BuildTools.Playing == null) SetSuspendState(false, false, false);
                break;
        }
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var d = BuildData.Current;
        root.Children.Add(Ui.Text(Ui.T("Поставил игру на ночь или просто уходишь? Лаунчер сам закончит дела, когда ты закроешь игру, запущенную кнопкой «Играть». Если игра вылетела, сон и выключение не делаются.",
            "Leaving for the night or just done? The launcher finishes up by itself once you close a game started with \"Play\". If the game crashed, no sleep or shutdown."), bottom: 8));
        var backup = new CheckBox { Content = Ui.T("Сначала бэкап сохранений сборки", "First back up the modlist saves"), IsChecked = d.AfterBackup };
        backup.Click += (_, _) => { d.AfterBackup = backup.IsChecked == true; BuildData.Save(); };
        root.Children.Add(backup);
        var row = Ui.Row();
        foreach (var a in new[] { "none", "close", "sleep", "shutdown" })
        {
            var sel = d.AfterGame == a;
            row.Children.Add(Ui.Button((sel ? "✓ " : "") + ActionText(a), () => { d.AfterGame = a; BuildData.Save(); BuildTools.Log("after game set: " + a); Fill(root); }, primary: sel, height: 32));
        }
        root.Children.Add(row);
        var once = new CheckBox { Content = Ui.T("Только после следующей игры (потом снова «Ничего»)", "Only after the next game (then back to \"Nothing\")"), IsChecked = d.AfterOnce, Margin = new Thickness(0, 10, 0, 0) };
        once.Click += (_, _) => { d.AfterOnce = once.IsChecked == true; BuildData.Save(); };
        root.Children.Add(once);
        if (d.AfterGame == "shutdown")
            root.Children.Add(Ui.Text(Ui.T("Перед выключением Windows покажет предупреждение на 2 минуты; отменить можно в меню значка лаунчера у часов.", "Windows shows a 2-minute warning first; cancel it from the launcher's tray icon menu."), 12, top: 6));
    }
}
