// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;

namespace FunkyLauncher.Views;

/// <summary>one look for everything
/// still to download or to do by the player, in every game: the warning colour in the frame, the mark, a button that stands out
/// (yellow, so the pink main button stays the only pink one).</summary>
public static class TodoCard
{
    /// <summary>The title may be empty: one line then, in the title's weight.</summary>
    public static Border Make(string title, string text, string? button, Action? click)
    {
        var p = new DockPanel();
        if (button != null)
        {
            var b = Button(button);
            b.Margin = new Thickness(16, 0, 0, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Click += (_, _) => click?.Invoke();
            DockPanel.SetDock(b, Dock.Right);
            p.Children.Add(b);
        }
        var mark = new TextBlock { Text = "!", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = ThemeColors.Res("PcWarning"),
            Margin = new Thickness(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(mark, Dock.Left);
        p.Children.Add(mark);
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (title.Length > 0)
            left.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        left.Children.Add(title.Length > 0
            ? new TextBlock { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) }
            : new TextBlock { Text = text, FontSize = 13.5, FontWeight = FontWeights.SemiBold, LineHeight = 19, TextWrapping = TextWrapping.Wrap });
        p.Children.Add(left);
        return Frame(new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 12, 14, 12), Child = p });
    }

    /// <summary>The warning frame on a card that is there already (GTA V: "What you install yourself").</summary>
    public static Border Frame(Border b)
    {
        b.Background = ThemeColors.Res("TodoBg");
        b.BorderBrush = ThemeColors.Res("TodoEdge");
        b.BorderThickness = new Thickness(1.5);
        return b;
    }

    public static Button Button(string text) => new()
    {
        Content = text, Style = (Style)Application.Current.FindResource("TodoButton"), Height = 36, FontSize = 13.5, Padding = new Thickness(20, 0, 20, 0),
    };
}
