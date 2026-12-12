// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №57 (free since 28.11, Funky) the player's own hotkeys — for now "back up saves now". Keys work in the whole of
/// Windows while the launcher runs (also in the tray). Not in the Nexus version.
/// </summary>
public static class SaveKeys
{
    public sealed record KeyAction(string Id, string Ru, string En, string Default, Action Run);
    private static readonly List<KeyAction> Actions = new();

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        Actions.Clear();
        Actions.Add(new("backup", "Бэкап сохранений сейчас", "Back up saves now", "3:120", () => _ = BackupNowAsync())); // Ctrl+Alt+F9
        Actions.Add(new("restart", "Перезапуск зависшей игры (нажать дважды)", "Restart a hung game (press twice)", "3:122", Hang.RestartPressed)); // Ctrl+Alt+F11
        foreach (var a in Actions) Apply(a);
        BuildTools.Add("keys", "⌨", () => Ui.T("Горячие клавиши", "Hotkeys"),
            () => Ui.T("Бэкап сохранений и перезапуск зависшей игры, одной клавишей, прямо из игры.", "Back up your saves and restart a hung game, with one key, right from the game."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "settings"); // 28.11: in Settings
    }

    public static string Get(string id) =>
        BuildData.Current.Keys.TryGetValue(id, out var k) ? k : Actions.FirstOrDefault(a => a.Id == id)?.Default ?? "";

    private static bool Parse(string k, out uint mods, out uint vk)
    {
        mods = vk = 0;
        var p = k.Split(':');
        return p.Length == 2 && uint.TryParse(p[0], out mods) && uint.TryParse(p[1], out vk) && vk != 0;
    }

    /// <summary>"Ctrl+Alt+F9" for the screen.</summary>
    public static string Text(string k)
    {
        if (!Parse(k, out var mods, out var vk)) return Ui.T("не задано", "not set");
        var s = "";
        if ((mods & 2) != 0) s += "Ctrl+";
        if ((mods & 1) != 0) s += "Alt+";
        if ((mods & 4) != 0) s += "Shift+";
        if ((mods & 8) != 0) s += "Win+";
        var key = KeyInterop.KeyFromVirtualKey((int)vk);
        return s + (key >= Key.D0 && key <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString());
    }

    /// <summary>Registers (or removes) the action's key; false = another program owns it.</summary>
    private static bool Apply(KeyAction a)
    {
        Hotkeys.Remove(a.Id);
        if (!Parse(Get(a.Id), out var mods, out var vk)) return true;
        var ok = Hotkeys.Set(a.Id, mods, vk, a.Run);
        if (!ok) BuildTools.Log($"hotkey {a.Id} {Text(Get(a.Id))} is taken by another program");
        return ok;
    }

    /// <summary>A manual backup (never pruned) of the running game's modlist, or of the selected one.</summary>
    public static async Task BackupNowAsync()
    {
        var m = BuildTools.Playing ?? BuildTools.Selected;
        if (m == null || Catalog.Find(m.Id) is not { } ml) { BuildTools.Notify("Funky Launcher", Ui.T("Выбери установленную сборку в Библиотеке.", "Pick an installed modlist in Library.")); return; }
        try
        {
            var b = await BackupService.CreateAsync(BuildTools.Settings, ml, BackupKind.Manual, CancellationToken.None);
            BuildTools.Log("hotkey backup " + m.Id);
            BuildTools.Notify(Ui.T("Бэкап сохранений", "Save backup"),
                b == null ? Ui.T("Сохранений пока нет.", "No saves yet.") : $"{m.Name} · {b.Date:HH:mm} · " + Ui.T($"сохранений: {b.Saves}", $"saves: {b.Saves}"));
        }
        catch (Exception ex) { BuildTools.Notify(Ui.T("Бэкап не сделан", "Backup failed"), ex.Message); }
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        root.Children.Add(Ui.Text(Ui.T("Клавиши работают во всей Windows, пока лаунчер открыт (и свёрнут в трей). Нажми «Задать» и затем нужное сочетание; Esc: отмена, Backspace: убрать клавишу. Лучше с Ctrl или Alt, чтобы не мешать игре. Бэкап по клавише: «вручную»: такие сами не удаляются.",
            "Keys work in all of Windows while the launcher runs (also in the tray). Press \"Set\" and then the keys; Esc cancels, Backspace removes the key. Use Ctrl or Alt so it doesn't clash with the game. A backup by key is a manual one: those are never removed by themselves."), bottom: 8));
        foreach (var a in Actions) root.Children.Add(Row(root, a));
        root.Children.Add(Ui.Text(Ui.T("Скриншот с окном выбора области: Ctrl+Alt+F12 (Funky Скрин).", "A screenshot with an area picker: Ctrl+Alt+F12 (Funky Screen)."), 12, top: 4));
    }

    private static UIElement Row(StackPanel root, KeyAction a)
    {
        var line = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(new TextBlock { Text = Ui.T(a.Ru, a.En), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var btns = Ui.Row();
        btns.Margin = new Thickness(8, 0, 0, 0);
        var shown = Ui.Text(Text(Get(a.Id)), 13, Ui.Text2); // iOS style: the keys in the body colour (cyan is for links)
        shown.VerticalAlignment = VerticalAlignment.Center; shown.MinWidth = 120; shown.Margin = new Thickness(0, 0, 10, 0);
        btns.Children.Add(shown);
        Button? set = null;
        set = Ui.Button(Ui.T("Задать", "Set"), () => { set!.Content = Ui.T("Нажми клавиши…", "Press the keys…"); set.Tag = "wait"; set.Focus(); }, height: 30);
        set.PreviewKeyDown += (_, e) =>
        {
            if (set.Tag as string != "wait") return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) { e.Handled = true; return; }
            e.Handled = true;
            set.Tag = null;
            var d = BuildData.Current;
            if (key == Key.Escape) { Fill(root); return; }
            if (key is Key.Back or Key.Delete) { d.Keys[a.Id] = ""; BuildData.Save(); Apply(a); Fill(root); return; }
            uint mods = 0;
            var km = Keyboard.Modifiers;
            if (km.HasFlag(ModifierKeys.Alt)) mods |= 1;
            if (km.HasFlag(ModifierKeys.Control)) mods |= 2;
            if (km.HasFlag(ModifierKeys.Shift)) mods |= 4;
            if (km.HasFlag(ModifierKeys.Windows)) mods |= 8;
            var isF = key >= Key.F1 && key <= Key.F24;
            if (mods == 0 && !isF) { Ui.Info(Ui.T("Добавь Ctrl или Alt: одна буква будет мешать в игре и при наборе текста.", "Add Ctrl or Alt: a single letter would get in the way in games and typing.")); Fill(root); return; }
            var k = $"{mods}:{KeyInterop.VirtualKeyFromKey(key)}";
            var other = Actions.FirstOrDefault(o => o.Id != a.Id && Get(o.Id) == k);
            if (other != null) { Ui.Info(Ui.T($"Это сочетание уже у «{other.Ru}».", $"These keys already belong to \"{other.En}\".")); Fill(root); return; }
            var old = Get(a.Id);
            d.Keys[a.Id] = k; BuildData.Save();
            if (!Apply(a))
            {
                Ui.Info(Ui.T($"{Text(k)} уже занято другой программой: выбери другое.", $"{Text(k)} is taken by another program: pick other keys."));
                d.Keys[a.Id] = old; BuildData.Save(); Apply(a);
            }
            Fill(root);
        };
        set.LostFocus += (_, _) => { if (set.Tag as string == "wait") { set.Tag = null; set.Content = Ui.T("Задать", "Set"); } };
        btns.Children.Add(set);
        if (Get(a.Id) != a.Default)
            btns.Children.Add(Ui.Button(Ui.T("Как было", "Default"), () => { BuildData.Current.Keys.Remove(a.Id); BuildData.Save(); Apply(a); Fill(root); }, height: 30));
        Grid.SetColumn(btns, 1);
        line.Children.Add(btns);
        return line;
    }
}
