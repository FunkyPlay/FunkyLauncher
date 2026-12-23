// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>"Support" and "Report a flaw" inside the windows that hold the launcher while they are
/// open (manual download, the mods window). They open next to that window and close nothing: the queue goes on.</summary>
public static class HelpButtons
{
    /// <summary>The two buttons, the same texts and actions as in the main window; none in the Nexus version.</summary>
    public static StackPanel Make(Window owner, double height = 39)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        if (AppConfig.NexusEdition) { p.Visibility = Visibility.Collapsed; return p; }
        Button B(string text, RoutedEventHandler click)
        {
            var b = new Button { Content = text, Style = (Style)Application.Current.FindResource("SecondaryButton"), Height = height, Padding = new Thickness(18, 0, 18, 0), FontSize = 13.5, Margin = new Thickness(0, 0, 9, 0) };
            b.Click += click;
            p.Children.Add(b);
            return b;
        }
        B(Loc.T("start.support"), (_, _) => { if (Context() is { } c) SupportChatWindow.Open(owner, c.Item1, c.Item2); });
        B(Loc.T("flaw.button"), (_, _) => { if (Context() is { } c) FlawWindow.Open(owner, c.Item1, c.Item2); });
        return p;
    }

    /// <summary>The settings and the modlist in use, from the main window.</summary>
    private static (Settings, Modlist)? Context() =>
        Application.Current?.MainWindow is MainWindow w ? (w.Settings, w.Selected) : null;
}
