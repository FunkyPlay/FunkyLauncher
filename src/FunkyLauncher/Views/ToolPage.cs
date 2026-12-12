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
        // Design 11.12: the same as Settings and Tools (SettingsView.xaml): the page margins, the title 37 SemiBold, the line 13 Light,
        // and the card over the whole width of the page (before, it was as wide as its text, so it changed with the screen and the language)
        var root = new StackPanel { Margin = new Thickness(4, 14, 22, 22), HorizontalAlignment = HorizontalAlignment.Stretch };
        if (t == null) { Content = root; return; }
        var head = new StackPanel { Margin = new Thickness(8, 4, 0, 16) };
        head.Children.Add(new TextBlock { Text = t.Title, FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 37 });
        head.Children.Add(new TextBlock { Text = t.Text, FontSize = 13, FontWeight = FontWeights.Light, Foreground = (Brush)FindResource("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        root.Children.Add(head);
        FrameworkElement el;
        try { el = t.Create(); } catch (Exception ex) { el = new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap }; }
        root.Children.Add(new Border { Style = (Style)FindResource(_id == "vote" ? "SpecialCardBorder" : "CardBorder"), Padding = new Thickness(24, 22, 24, 22), HorizontalAlignment = HorizontalAlignment.Stretch, Child = el }); // style v5: voting is a special card
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }
}
