// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №21 + №56 (free since 27.11, Funky): a desktop shortcut "straight into the game" — the launcher starts PLAY of the modlist
/// (with one of the player's own profiles, if picked) by itself: the same checks and backup as the button.
/// Also "Play …" in the tray icon menu (MainWindow.RebuildTray). Not in the Nexus version.
/// </summary>
public static class Shortcut
{
    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        // 28.11 layout (Design, Funky): the shortcut is in the "···" menu next to PLAY, "Play …" in the tray is in Settings
        BuildTools.Add("shortcut", "↗", () => Ui.T("Ярлык «сразу в игру»", "\"Straight into the game\" shortcut"),
            () => Ui.T("Запуск игры ярлыком на рабочем столе, с нужным профилем.", "Start the game from a desktop shortcut, with the profile you want."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "menu");
        BuildTools.Add("tray", "▶", () => Ui.T("Значок у часов", "Tray icon"),
            () => Ui.T("Запуск игры из меню значка лаунчера у часов.", "Start a game from the launcher's tray icon menu."),
            () => { var r = new StackPanel(); FillTray(r); return r; }, "settings");
    }

    /// <summary>The MO2 profile folder a shortcut may ask for: the modlist's own or one of the player's own profiles.</summary>
    public static string? Checked(Settings s, Modlist m, string? profile)
    {
        if (string.IsNullOrWhiteSpace(profile) || profile == m.Mo2Profile) return null;
        if (!profile.StartsWith(Profiles.Prefix)) return null;
        // 11.12: a shortcut made before 0.1.30 asks for the Russian folder ("Funky - Слабый ПК"), now renamed to Latin
        Profiles.MoveOld(s.InstallDir(m), m.Id);
        var folder = Profiles.Folder(profile[Profiles.Prefix.Length..]);
        return Directory.Exists(Path.Combine(s.InstallDir(m), "profiles", folder)) ? folder : null;
    }

    /// <summary>Creates (or replaces) the desktop shortcut; own = an own profile's name (null = the modlist's own).</summary>
    public static string Create(ModlistInfo m, string? own)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("launcher path");
        var name = Ui.T("Играть: ", "Play: ") + m.Name + (own == null ? "" : $" ({own})");
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk");
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic sc = shell.CreateShortcut(lnk);
        sc.TargetPath = exe;
        sc.Arguments = $"--play {m.Id}" + (own == null ? "" : $" --profile \"{Profiles.Folder(own)}\"");
        sc.WorkingDirectory = Path.GetDirectoryName(exe);
        sc.IconLocation = (File.Exists(m.GameExe) ? m.GameExe : exe) + ",0"; // the game's own icon when we know where the exe is
        sc.Description = "Funky Launcher: " + name;
        sc.Save();
        BuildTools.Log("shortcut " + lnk);
        return lnk;
    }

    private static void FillTray(StackPanel root)
    {
        root.Children.Clear();
        // iOS style (Design 11.12, mockup 5; Advisor: "к часам", not "в трей"): the name and its small line on the left, the switch right
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = Ui.T("Пункты «Играть в …» в меню значка", "\"Play …\" items in the icon menu"), FontSize = 13, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock
        {
            Text = Ui.T("Крестик сворачивает лаунчер к часам. Выйти совсем: правый клик по значку → «Выход».",
                "The close button hides the launcher next to the clock. To quit: right-click the icon → Exit."),
            FontSize = 10.7, FontWeight = FontWeights.Light, LineHeight = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
            Foreground = Ui.Brush("Secondary", 0xA6, 0xA6, 0xAD),
        });
        var tray = new CheckBox { Content = text, IsChecked = BuildTools.Settings.TrayPlay, Style = Application.Current?.TryFindResource("SwitchRowApp") as Style };
        tray.Click += (_, _) => { BuildTools.Settings.TrayPlay = tray.IsChecked == true; BuildTools.Settings.Save(); BuildTools.Log("tray play: " + BuildTools.Settings.TrayPlay); BuildTools.RefreshUi(); };
        root.Children.Add(tray);
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var list = BuildTools.Modlists();
        if (list.Count == 0) { root.Children.Add(Ui.Text(Ui.T("Нет установленных сборок.", "No installed modlists."))); return; }
        root.Children.Add(Ui.Text(Ui.T("Ярлык открывает лаунчер, тот проверяет игру, делает бэкап сохранений и запускает её, как кнопка «Играть». Профиль: твой набор модов (Мои профили сборки).",
            "The shortcut opens the launcher, which checks the game, backs up saves and starts it, like \"Play\". A profile is your own mod set (My modlist profiles)."), bottom: 8));
        foreach (var m in list) root.Children.Add(Row(m));
    }

    private static UIElement Row(ModlistInfo m)
    {
        var box = new StackPanel();
        box.Children.Add(new TextBlock { Text = m.Name, FontSize = 14, FontWeight = FontWeights.SemiBold });
        var status = Ui.Text("", 12.5, Ui.Cyan, top: 6);
        var choices = new List<string?> { null };
        choices.AddRange(Profiles.Own(m.Id).Select(p => (string?)p.Name)
            .Where(n => Directory.Exists(Path.Combine(m.InstallDir, "profiles", Profiles.Folder(n)))));
        string? picked = null;
        var pick = Ui.Row();
        void Draw()
        {
            pick.Children.Clear();
            if (choices.Count < 2) return;
            foreach (var p in choices.Take(8))
                pick.Children.Add(Ui.Button((p == picked ? "✓ " : "") + (p == null ? Ui.T("Основной", "Main") : Profiles.Shown(p)), () => { picked = p; Draw(); }, primary: p == picked, height: 30));
        }
        Draw();
        box.Children.Add(pick);
        box.Children.Add(Ui.Row(Ui.Button(Ui.T("Создать ярлык на рабочем столе", "Create a desktop shortcut"), () =>
        {
            try { status.Text = Ui.T("Готово: ", "Done: ") + Path.GetFileName(Create(m, picked)); }
            catch (Exception ex) { status.Text = Ui.T("Не получилось: ", "Failed: ") + ex.Message; }
        })));
        box.Children.Add(status);
        return Ui.Card(box);
    }
}
