// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services.Build;

namespace FunkyLauncher.Views;

/// <summary>
/// Style v5 (Design 01.12): a page of its own for one free tool opened from the side column ("Wishlist", "Voting") —
/// the title, the tool's line and its panel in a card.
/// </summary>
public sealed class ToolPage : UserControl
{
    private readonly string _id;

    public ToolPage(string id)
    {
        _id = id;
        Loc.Changed += Refresh;
        Refresh();
    }

    public void Refresh()
    {
        var t = BuildTools.List.FirstOrDefault(x => x.Id == _id);
        var root = new StackPanel { Margin = new Thickness(6, 22, 26, 26), MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
        if (t == null) { Content = root; return; }
        root.Children.Add(new TextBlock { Text = t.Title, FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.Bold, FontSize = 44 });
        root.Children.Add(new TextBlock { Text = t.Text, FontSize = 14, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 18) });
        FrameworkElement el;
        try { el = t.Create(); } catch (Exception ex) { el = new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap }; }
        root.Children.Add(new Border { Style = (Style)FindResource(_id == "vote" ? "SpecialCardBorder" : "CardBorder"), Padding = new Thickness(24, 22, 24, 22), Child = el }); // style v5: voting is a special card
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }
}
