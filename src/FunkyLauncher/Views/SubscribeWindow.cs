// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// "Modlist installed ✓ — follow us" after a successful modlist install. Russian (11.12, Funky): once per modlist, one button
/// to the Telegram channel from the catalog ("telegramRu") and a × to close; English: once ever, YouTube and Instagram.
/// Any button (also "Not now" or ×) closes it for good.
/// It sends nothing anywhere — the buttons only open a link in the browser.
/// </summary>
public sealed class SubscribeWindow : Window
{
    public SubscribeWindow(Window owner)
    {
        Owner = owner;
        Title = "Funky Launcher";
        // iOS style (Design 11.12, mockup 1): a glass sheet 480 wide (+ room for its shadow) over the dimmed, blurred launcher
        Width = 480 + 48;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var en = Loc.Lang == "en";
        var root = new StackPanel { Margin = new Thickness(32, 29, 32, 23) };
        // the head: the F mark 43, (Russian) the small capitals line and the title, the round × on the right
        var head = new DockPanel();
        var close = new Button
        {
            Content = "\u2715", Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.FindResource("SecondaryButton"), Background = ThemeColors.Res("SheetClose"), BorderBrush = Brushes.Transparent,
            Foreground = ThemeColors.Res("SheetCloseText"), ToolTip = Loc.T("subscribe.close"), Margin = new Thickness(12, 0, 0, 0),
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        var mark = new Border
        {
            Width = 43, Height = 43, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/FunkyLauncher;component/Assets/icon.png"))),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = ThemeColors.Pink, BlurRadius = 9, ShadowDepth = 3, Direction = 270, Opacity = 0.35 },
        };
        DockPanel.SetDock(mark, Dock.Left);
        head.Children.Add(mark);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (!en) titles.Children.Add(new TextBlock { Text = Loc.T("subscribe.caption"), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.NoWrap });
        titles.Children.Add(new TextBlock { Text = Loc.T("subscribe.title"), FontSize = 23, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        head.Children.Add(titles);
        root.Children.Add(head);
        root.Children.Add(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider"), Margin = new Thickness(0, 19, 0, 16) });
        root.Children.Add(new TextBlock { Text = Loc.T("subscribe.text"), FontSize = 14, FontWeight = FontWeights.Light, LineHeight = 21, Foreground = ThemeColors.Res("SubscribeText"), TextWrapping = TextWrapping.Wrap });

        // the buttons share the width equally (mockup 1)
        var buttons = new UniformGrid { Rows = 1, Margin = new Thickness(-4.5, 20, -4.5, 0) };
        Button Make(string label, bool primary, string? url)
        {
            var b = new Button
            {
                Content = label, Height = 39, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(4.5, 0, 4.5, 0), FontSize = 13.5,
                Style = (Style)Application.Current.FindResource(primary ? "MainButton" : "SecondaryButton"),
            };
            Glass.SetRadius(b, 12);
            b.Click += (_, _) => { if (url != null) PlayService.OpenUrl(url); Close(); };
            buttons.Children.Add(b);
            return b;
        }
        // Funky 11.12 (mockup 1): "Not now" is the second (grey) button of the same size next to "Subscribe"; no timer, no reward
        Make(Loc.T("subscribe.later"), false, null);
        if (en)
        {
            Make("YouTube", true, Catalog.YouTube);
            if (Catalog.Social.Instagram.Length > 0) Make("Instagram", true, Catalog.Social.Instagram);
        }
        else
        {
            var sub = Make(Loc.T("subscribe.telegram"), true, Catalog.TelegramRu);
            sub.IsDefault = true;
            // Legal 11.12: whoever pressed "Subscribe" never sees the window again, for any modlist
            sub.Click += (_, _) => { if (owner is MainWindow m) { m.Settings.SubscribedRu = true; m.Settings.Save(); } };
        }
        root.Children.Add(buttons);
        root.Children.Add(new TextBlock { Text = en ? Loc.T("subscribe.once") : Loc.T("subscribe.support"), FontSize = 10, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("NavSubText"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) });
        Content = Dialog.Card(root, owner is { IsLoaded: true });
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove(); } catch { } };
    }

    /// <summary>After a successful first install of a modlist (not an update). Russian: once per modlist, never again after "Subscribe"; English: once ever,
    /// as before 0.1.30. Then never again, whatever the player pressed.</summary>
    public static void ShowOnce(MainWindow main, string modlistId)
    {
        var s = main.Settings;
        if (AppConfig.NexusEdition || main.ShotsMode || !main.IsLoaded || !main.IsVisible) return;
        if (Loc.Lang == "en")
        {
            if (s.SubscribeShown) return;
            s.SubscribeShown = true;
        }
        else
        {
            if (s.SubscribedRu || s.SubscribeShownFor.Contains(modlistId)) return;
            s.SubscribeShownFor.Add(modlistId);
        }
        s.Save();
        var undim = Dialog.Dim(main);
        try { new SubscribeWindow(main).ShowDialog(); }
        finally { undim?.Invoke(); }
    }
}
