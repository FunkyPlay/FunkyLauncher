// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>Useful software from the catalog. Each button opens the program's official website.</summary>
public partial class SoftView : UserControl
{
    public SoftView()
    {
        InitializeComponent();
        Loc.Changed += Refresh;
        Refresh();
    }

    public void Refresh()
    {
        PageTitle.Text = Loc.T("soft.title");
        Subtitle.Text = Loc.T("soft.subtitle");
        WeeklyText.Text = Loc.T("soft.weekly");
        WeeklyLine.Visibility = Loc.Lang == "en" || AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Russian channel: RU only
        Items.Children.Clear();
        // 01.12 Funky (7): the FunkyDiscount bot moved to Tools
        var list = Catalog.Software.Where(x => x.Id != "funkydiscount" && x.Url != Services.Build.Wishlist.Bot && !(Loc.Lang == "en" && x.Url.StartsWith("https://t.me/"))).Where(x => (x.Langs.Count == 0 || x.Langs.Contains(Loc.Lang)) && !(AppConfig.NexusEdition && PlayService.IsOwnLink(x.Url))).ToList();
        // Advisor 11.12 (Design mockup 6): the two the modlists can't run without come first, with "Needed for modlists"
        foreach (var s in list.Where(Needed).Concat(list.Where(x => !Needed(x)))) Items.Children.Add(Card(s));
    }

    private static readonly string[] NeededIds = { "vcredist", "dotnet" };
    private static bool Needed(SoftwareItem s) => NeededIds.Contains(s.Id);

    private Border Card(SoftwareItem s)
    {
        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(s.Color); } catch { color = ThemeColors.Cyan; }

        // iOS style (Design 11.12, mockup 6): the program's letter on its colour, a square 40 with radius 11 (a soft 145° shade)
        var tile = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(11), VerticalAlignment = VerticalAlignment.Top,
            Background = new LinearGradientBrush(ThemeColors.Mix(color, Colors.White, 0.12), ThemeColors.Mix(color, Colors.Black, 0.22), 55),
            Child = new TextBlock
            {
                Text = s.Name.TrimStart('.').Substring(0, 1).ToUpperInvariant(),
                FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 18.5, Foreground = ThemeColors.Res("SoftTitleText"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var head = new DockPanel();
        DockPanel.SetDock(tile, Dock.Left);
        head.Children.Add(tile);
        var names = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        // a long name goes to a second line instead of being cut (Advisor 11.12: "Display Driver Uninstaller (D…")
        names.Children.Add(new TextBlock { Text = s.Shown, FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 16, FontWeight = FontWeights.SemiBold, LineHeight = 18.5, TextWrapping = TextWrapping.Wrap });
        names.Children.Add(new TextBlock { Text = s.Category.ToString(), FontSize = 10.7, FontWeight = FontWeights.Light, Foreground = (Brush)FindResource("Secondary") });
        head.Children.Add(names);

        var row = new DockPanel { Margin = new Thickness(0, 11, 0, 0), LastChildFill = false };
        if (Needed(s))
        {
            var need = new Border
            {
                CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 3, 8, 4), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
                Background = ThemeColors.Res("NeededBadgeBg"), BorderBrush = ThemeColors.Res("NeededBadgeEdge"), BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = Loc.T("soft.needed"), FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("PcCheckText"), TextWrapping = TextWrapping.NoWrap },
            };
            DockPanel.SetDock(need, Dock.Right);
            row.Children.Add(need);
        }
        // "Install" a second button (30 high, radius 9), "Site ›" a link; installed: green text with a tick, no button
        Button Second(string text)
        {
            var b = new Button
            {
                Content = text, Style = (Style)FindResource("SecondaryButton"), Height = 30, FontSize = 11.5, Padding = new Thickness(13, 0, 13, 0),
                Background = ThemeColors.Res("SoftButtonBg"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            };
            Glass.SetRadius(b, 9);
            return b;
        }
        if (s.Winget.Length > 0)
        {
            // One-click install via winget + a small Website button; falls back to the website if winget is missing.
            var install = Second(Loc.T("soft.install"));
            var site = new Button { Content = Loc.T("soft.site").TrimEnd('…', '.', ' ') + " ›", Style = (Style)FindResource("LinkButton"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            site.Click += (_, _) => PlayService.OpenUrl(s.Url);
            install.Click += async (_, _) => await InstallAsync(s, install);
            row.Children.Add(install);
            row.Children.Add(site);
            _ = CheckInstalledAsync(s, install);
        }
        else
        {
            var button = Second(Loc.T(s.Url.StartsWith("https://t.me/") ? "soft.open.tg" : "soft.open"));
            button.Click += (_, _) => PlayService.OpenUrl(s.Url);
            row.Children.Add(button);
        }

        var body = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(row, Dock.Bottom);
        body.Children.Add(head);
        body.Children.Add(row);
        body.Children.Add(new TextBlock { Text = s.Description.ToString(), FontSize = 12, FontWeight = FontWeights.Light, LineHeight = 18, Foreground = (Brush)FindResource("Text2"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 11, 0, 0) });

        return new Border { Style = (Style)FindResource("GlassCard"), CornerRadius = new CornerRadius(17), Padding = new Thickness(19, 15, 19, 15), Margin = new Thickness(0, 0, 13, 13), MinHeight = 160, Child = body };
    }

    private static readonly SemaphoreSlim WingetLock = new(1, 1); // one winget at a time

    /// <summary>Style v5: "Installed" — green text with a check instead of the button.</summary>
    private static void Installed(Button install)
    {
        install.IsEnabled = false;
        install.Style = (Style)Application.Current.FindResource("LinkButton");
        install.Foreground = (Brush)Application.Current.FindResource("Ok");
        install.Content = "✓ " + Loc.T("soft.installed");
        install.Opacity = 1;
    }

    private static async Task CheckInstalledAsync(SoftwareItem s, Button install)
    {
        if (!await WingetService.AvailableAsync()) { install.Content = Loc.T("soft.open"); return; }
        await WingetLock.WaitAsync();
        try
        {
            if (await WingetService.IsInstalledAsync(s.Winget, s.WingetSource)) Installed(install);
        }
        finally { WingetLock.Release(); }
    }

    private async Task InstallAsync(SoftwareItem s, Button install)
    {
        if (!await WingetService.AvailableAsync()) { PlayService.OpenUrl(s.Url); return; }
        var owner = Window.GetWindow(this);
        var settings = ((MainWindow)Application.Current.MainWindow).Settings;
        var offered = Catalog.Software.Where(x => x.Winget.Length > 0).ToList();
        if (!settings.WingetConsent || offered.Any(x => !settings.WingetConsented.Contains(x.Winget)))
        {
            var names = string.Join(", ", offered.Select(x => x.Shown));
            if (Views.Dialog.Show(owner, Loc.F("soft.consent", names), Loc.T("soft.title"), MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            settings.WingetConsent = true;
            settings.WingetConsented = offered.Select(x => x.Winget).ToList();
            settings.Save();
        }
        var warning = s.Warning.ToString();
        if (warning.Length > 0) warning = "\n\n⚠ " + warning;
        if (Views.Dialog.Show(owner, Loc.F("soft.install.confirm", s.Shown, warning), s.Shown, MessageBoxButton.YesNo, warning.Length > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        install.IsEnabled = false;
        install.Content = Loc.T("soft.installing");
        await WingetLock.WaitAsync();
        string? error;
        try { error = await WingetService.InstallAsync(s.Winget, s.WingetSource); }
        catch (Exception e) { error = e.Message; }
        finally { WingetLock.Release(); }
        if (error == null) { Installed(install); return; }
        install.Content = Loc.T("soft.install");
        install.IsEnabled = true;
        Views.Dialog.Show(Window.GetWindow(this), Loc.F("soft.install.fail", s.Shown, error), s.Shown, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Weekly_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(AppConfig.TelegramUrl);
}
