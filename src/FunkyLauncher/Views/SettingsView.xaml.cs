// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;
using Microsoft.Win32;

namespace FunkyLauncher.Views;

public partial class SettingsView : UserControl
{
    private readonly MainWindow _main;

    public SettingsView(MainWindow main)
    {
        InitializeComponent();
        _main = main;
        Loc.Changed += Refresh;
        Refresh();
    }

    public void Refresh()
    {
        var m = _main.Selected;
        PageTitle.Text = Loc.T("settings.title");
        PageSub.Text = Loc.Lang == "en" ? "Everything general for the launcher. A modlist's own settings are on its page." : "Всё общее для лаунчера. Настройки одной сборки: на её странице.";
        // iOS style (Design 11.12, mockup 5): group heads in capitals; the modlist file last, "will appear after installation"
        // while there is none, and a line on when to change it
        ModlistLabel.Text = Loc.F("settings.modlist.for", Title(m.Title)).ToUpperInvariant();
        ModlistBrowse.Content = Loc.T("setup.browse");
        var file = _main.Settings.ResolveWabbajack(m);
        ModlistBox.Text = file ?? Loc.T("settings.modlist.later");
        ModlistBox.Foreground = (System.Windows.Media.Brush)FindResource(file == null ? "Secondary" : "Text");
        ModlistHint.Text = Loc.T("settings.modlist.hint");
        // Advisor 13.12: GTA V has no modlist file (its own installer), the card said "will appear after installation" on an installed GTA
        ModlistCard.Visibility = m.Installer == "gta" ? Visibility.Collapsed : Visibility.Visible;
        PrivacyLabel.Text = Loc.T("settings.privacy").ToUpperInvariant();
        UpdatesLabel.Text = Loc.T("settings.updates").ToUpperInvariant();
        // 27.11 (free, Funky): themes and the home wallpaper; not in the Nexus version
        LooksLabel.Text = (Loc.Lang == "en" ? "Look" : "Оформление").ToUpperInvariant();
        LooksLabel.Visibility = LooksCard.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        FillTools();
        if (!AppConfig.NexusEdition)
            Services.Looks.Fill(LooksHost, _main.Settings, f => { try { _main.SetHomeBackground(f); } catch { } }, () => _main.RefreshPages());
        NewsCheck.Content = Loc.T("settings.news");
        CatalogTitle.Text = Loc.T("settings.catalog");
        CatalogText.Text = Loc.T("settings.catalog.hint"); // Advisor 11.12: what turning it off means
        NewsCheck.IsChecked = _main.Settings.LoadNews;
        NewsCheck.Visibility = CatalogCheck.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        if (Loc.Lang == "en") NewsCheck.Visibility = Visibility.Collapsed; // 11.12: the English launcher loads nothing from Telegram (the feed is Russian only) // Nexus version: no Telegram news, no online catalog
        CatalogCheck.IsChecked = _main.Settings.UpdateCatalog;
        PrivacyText.Text = Loc.T(AppConfig.NexusEdition ? "settings.privacy.text.nexus" : "settings.privacy.text");
        PrivacyLink.Content = Loc.T("settings.privacy.link");
        // 27.11 (Funky, Nexus rules): launcher betas are free — the launcher only, never modlists
        BetaTitle.Text = Loc.Lang == "en" ? "Get launcher beta versions" : "Получать бета-версии лаунчера";
        BetaCheck.IsChecked = _main.Settings.LauncherBeta;
        BetaCheck.Visibility = BetaText.Visibility = BetaLine.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Nexus version: no self-update
        // Nexus version: the modlist list and the betas are both hidden, so no Updates card
        UpdatesCard.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        BetaText.Text = Loc.Lang == "en"
            ? "A beta comes earlier through the same \"New version\" window on Home and may have bugs. Found one, write to support. Only the launcher itself: modlists and fixes come to everyone at once. Turn it off: the next regular version comes as usual."
            : "Бета приходит раньше в том же окне «Новая версия» на Главной и может быть с ошибками. Нашёл, напиши в поддержку. Только сам лаунчер: сборки и исправления приходят всем сразу. Выключишь: следующая обычная версия придёт как всегда.";
        AboutLabel.Text = Loc.T("settings.about").ToUpperInvariant();
        var ver = Assembly.GetExecutingAssembly().GetName().Version is { } av ? av.ToString(av.Revision > 0 ? 4 : 3) : "0.1.0";
        AboutText.Text = Loc.F("settings.about.text", ver, Catalog.Source);
        AboutNotice.Text = Loc.T("settings.about.notice");
        AboutThirdParty.Text = Loc.T("settings.about.thirdparty");
        AboutLinks.Inlines.Clear();
        foreach (var (text, url) in AppConfig.NexusEdition ? Array.Empty<(string, string)>() : new[] { ("🌐 " + Loc.T("site.name"), SiteLinks.Home), (Loc.Lang == "en" && Catalog.DiscordOn ? "💬 Discord" : "✈ Telegram", Loc.Lang == "en" && Catalog.DiscordOn ? Catalog.Social.DiscordEn : SiteLinks.Telegram), ("▶ YouTube", SiteLinks.YouTube) })
        {
            if (Loc.Lang == "en" && text.Contains("Telegram")) continue; // Funky 11.12: no Telegram in the English launcher
            if (AboutLinks.Inlines.Count > 0) AboutLinks.Inlines.Add(new System.Windows.Documents.Run("     "));
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text)) { Foreground = (System.Windows.Media.Brush)FindResource("Link"), TextDecorations = null };
            link.Click += (_, _) => { try { Services.PlayService.OpenUrl(url); } catch { } };
            AboutLinks.Inlines.Add(link);
        }
        // 0.1.23: full license texts and the source of this version (Legal 25.11)
        AboutLinks.Inlines.Add(new System.Windows.Documents.Run("     "));
        var lic = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("📄 " + Loc.T("lic.title"))) { Foreground = (System.Windows.Media.Brush)FindResource("Link"), TextDecorations = null };
        lic.Click += (_, _) => LicensesWindow.Open(Window.GetWindow(this));
        AboutLinks.Inlines.Add(lic);
    }

    /// <summary>28.11 layout: the free tools that belong to Settings — each as a heading and a card like the others.</summary>
    private void FillTools()
    {
        ToolsHost.Children.Clear();
        foreach (var t in Services.Build.BuildTools.Group("settings"))
        {
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = t.Title.ToUpperInvariant(), Style = (Style)FindResource("GroupHead") }); // iOS style: the group head in capitals
            // the tray icon (mockup 5): its switch row says it all, no extra line under the head
            if (t.Id != "tray")
                // Design 11.12: one small grey block with the tool's own explanation under it (Ui.Text: 12, light, grey)
                box.Children.Add(new TextBlock { Text = t.Text, Style = (Style)FindResource("SecondaryText"), FontSize = 12, LineHeight = 17, Margin = new Thickness(0, 0, 0, 4) });
            FrameworkElement el;
            try { el = t.Create(); } catch (Exception ex) { el = new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap }; }
            box.Children.Add(el);
            var card = new Border { Style = (Style)FindResource("GlassCard"), Padding = new Thickness(21, 18, 21, 18), Child = box, Tag = t.Id, Margin = new Thickness(0, 0, 0, 14) };
            ToolsHost.Children.Add(card);
        }
    }

    /// <summary>Scrolls to a tool card in Settings (for --shots).</summary>
    public void ShowTool(string id)
    {
        foreach (var c in ToolsHost.Children.OfType<Border>()) if (c.Tag as string == id) { c.BringIntoView(); return; }
    }

    /// <summary>Scrolls to Look (for --shots).</summary>
    public void ShowLooks() => LooksCard.BringIntoView();
    /// <summary>For the shots: the page from the top (the second language pass kept the last scroll).</summary>
    public void ScrollTop() => Scroller.ScrollToTop();

    private void Beta_Changed(object sender, RoutedEventArgs e)
    {
        _main.Settings.LauncherBeta = BetaCheck.IsChecked == true;
        _main.Settings.Save();
        Services.AppLog.Write("launcher beta: " + _main.Settings.LauncherBeta);
    }

    private void Privacy_Changed(object sender, RoutedEventArgs e)
    {
        _main.Settings.LoadNews = NewsCheck.IsChecked == true;
        _main.Settings.UpdateCatalog = CatalogCheck.IsChecked == true;
        _main.Settings.Save();
        _main.OnPrivacyChanged();
    }

    private void PrivacyLink_Click(object sender, RoutedEventArgs e) =>
        Services.PlayService.OpenUrl(AppConfig.PrivacyUrl);

    /// <summary>"NOVA NIGHTS" in the catalog → "Nova Nights" (as on the modlist page).</summary>
    private static string Title(string t) =>
        t.Length > 0 && t == t.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.ToLowerInvariant()) : t;

    private void ModlistBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Wabbajack (*.wabbajack)|*.wabbajack" };
        if (dlg.ShowDialog() != true) return;
        _main.Settings.ModlistFiles[_main.Selected.Id] = dlg.FileName;
        _main.Settings.Save();
        Refresh();
    }
}
