// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №2 (free since 28.11, Funky) a save backup during play every N minutes — only when the saves changed (an automatic
/// backup: the launcher skips it when nothing changed and keeps the newest ones). Only for a game started with PLAY.
/// Not in the Nexus version.
/// </summary>
public static class PlayBackup
{
    private static DispatcherTimer? _timer;
    private static ModlistInfo? _playing;
    private static bool _busy;

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.GameStarted += (m, _) => { _playing = m; Restart(); };
        BuildTools.GameExited += (_, _) => { _playing = null; _timer?.Stop(); };
        BuildTools.Add("playbackup", "⟲", () => Ui.T("Бэкап во время игры", "Backup during play"),
            () => Ui.T("Пока игра открыта, сохранения сами копируются каждые N минут.", "While the game runs, your saves are copied every N minutes."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "saves");
    }

    private static void Restart()
    {
        _timer?.Stop();
        var min = BuildData.Current.PlayBackupMinutes;
        if (_playing == null || min <= 0) return;
        _timer ??= new DispatcherTimer();
        _timer.Tick -= Tick;
        _timer.Tick += Tick;
        _timer.Interval = TimeSpan.FromMinutes(min);
        _timer.Start();
    }

    private static async void Tick(object? sender, EventArgs e)
    {
        if (_playing is not { } m || _busy || Catalog.Find(m.Id) is not { } ml) return;
        _busy = true;
        try
        {
            var b = await BackupService.CreateAsync(BuildTools.Settings, ml, BackupKind.Auto, CancellationToken.None);
            if (b != null)
            {
                BuildTools.Log($"play backup {m.Id}: {Path.GetFileName(b.Dir)}");
                if (BuildData.Current.PlayBackupNotify)
                    BuildTools.Notify(Ui.T("Бэкап сохранений сделан", "Saves backed up"), $"{m.Title} · {b.Date:HH:mm}");
            }
        }
        catch (Exception ex) { BuildTools.Log("play backup: " + ex.Message); } // a save being written right now — next time
        finally { _busy = false; }
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var d = BuildData.Current;
        root.Children.Add(Ui.Text(Ui.T("Пока игра, запущенная кнопкой ИГРАТЬ, открыта, лаунчер сам копирует сохранения — только если они изменились. Вылет или битое сохранение — не страшно. Это обычные автобэкапы: лаунчер хранит последние " + BackupService.KeepAuto + ", закреплённые не удаляются никогда.",
            "While a game started with PLAY runs, the launcher copies your saves — only when they changed. A crash or a broken save is no longer scary. These are normal automatic backups: the launcher keeps the newest " + BackupService.KeepAuto + ", pinned ones are never removed."), bottom: 8));
        var every = Ui.Row();
        foreach (var o in new[] { 0, 10, 20, 30 })
        {
            var on = d.PlayBackupMinutes == o;
            every.Children.Add(Ui.Button((on ? "✓ " : "") + (o == 0 ? Ui.T("Выключено", "Off") : Ui.T($"Каждые {o} мин", $"Every {o} min")), () =>
            {
                d.PlayBackupMinutes = o; BuildData.Save(); BuildTools.Log("play backup every " + o); Restart(); Fill(root);
            }, primary: on, height: 34));
        }
        root.Children.Add(every);
        var notify = new CheckBox { Content = Ui.T("Показывать уведомление после бэкапа", "Show a pop-up after a backup"), IsChecked = d.PlayBackupNotify, Margin = new Thickness(0, 12, 0, 0) };
        notify.Click += (_, _) => { d.PlayBackupNotify = notify.IsChecked == true; BuildData.Save(); };
        root.Children.Add(notify);
        if (_playing is { } p) root.Children.Add(Ui.Text(Ui.T("Сейчас идёт игра: ", "Playing now: ") + p.Title, 12.5, Ui.Cyan, top: 8));
    }
}
