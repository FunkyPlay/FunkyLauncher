// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>Home: about Funky Launcher, FunkyPlay news, what's new, support.</summary>
public partial class HomeView : UserControl
{
    private readonly MainWindow _main;
    private List<NewsPost>? _news;
    private bool _newsFailed;

    private System.Windows.Media.Brush? _heroDefault;
    private MediaElement? _heroVideo;

    /// <summary>The player's own picture or video (mp4/wmv, muted, looped) behind the home header; null = ours.</summary>
    public void SetHeroBackground(string? file)
    {
        _heroDefault ??= Hero.Background;
        if (_heroVideo != null) { _heroVideo.Stop(); HeroGrid.Children.Remove(_heroVideo); _heroVideo = null; }
        Hero.Background = _heroDefault;
        _heroTinted = false;
        if (file == null || !File.Exists(file)) { ApplyThemeColors(); return; }
        var ext = Path.GetExtension(file).ToLowerInvariant();
        if (ext is ".mp4" or ".wmv" or ".mov" or ".avi")
        {
            _heroVideo = new MediaElement { Source = new Uri(file), IsMuted = true, Stretch = System.Windows.Media.Stretch.UniformToFill, LoadedBehavior = MediaState.Manual };
            _heroVideo.MediaEnded += (_, _) => { _heroVideo!.Position = TimeSpan.Zero; _heroVideo.Play(); };
            HeroGrid.Children.Insert(0, _heroVideo);
            _heroVideo.Play();
        }
        else
        {
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 1920; bi.UriSource = new Uri(file); bi.EndInit();
            Hero.Background = new System.Windows.Media.ImageBrush(bi) { Stretch = System.Windows.Media.Stretch.UniformToFill, AlignmentY = System.Windows.Media.AlignmentY.Center };
        }
    }

    public HomeView(MainWindow main)
    {
        InitializeComponent();
        _main = main;
        Loc.Changed += Refresh;
        Refresh();
        _ = LoadNewsAsync();
        _ = CheckUpdateAsync();
    }

    private string? _newVersion;
    private LauncherUpdate.Release? _release;
    private bool _offered;

    private async Task CheckUpdateAsync()
    {
        _release = await LauncherUpdate.NewerAsync(CancellationToken.None);
        _newVersion = _release?.Version;
        RenderUpdate();
        // once per start: the window with what changed and Update / Later
        if (_release != null && !_offered && !_main.ShotsMode)
        {
            _offered = true;
            await Dispatcher.InvokeAsync(ShowUpdateWindow, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    private void ShowUpdateWindow()
    {
        if (_release == null || !_main.IsLoaded || !_main.IsVisible) return;
        new UpdateWindow(_main, _release).ShowDialog();
    }

    private void RenderUpdate()
    {
        UpdateBar.Visibility = _newVersion != null ? Visibility.Visible : Visibility.Collapsed;
        if (_newVersion == null) return;
        UpdateText.Text = Loc.F("update.bar", _newVersion, AppConfig.Version);
        UpdateButton.Content = Loc.T("update.button");
    }

    private void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_release != null) ShowUpdateWindow();
        else PlayService.OpenUrl(LauncherUpdate.DownloadUrl);
    }


    public void Refresh()
    {
        ApplyThemeColors();
        BrandTag.Text = Loc.T(AppConfig.NexusEdition ? "start.brand.nexus" : "start.brand");
        SiteText.Text = Loc.T("home.site");
        StartTitle.Text = Loc.T("home.v5.line1");
        StartTitle2.Text = Loc.T("home.v5.line2");
        HeroCaption.Text = Loc.T("home.v5.caption");
        RenderTiles();
        StartText.Text = Loc.T(AppConfig.NexusEdition ? "start.text" : "home.r2.lead"); // Funky 01.12 (Legal: can); the old Nexus Mods paragraph is off the home
        PremiumText.Text = Loc.T("start.premium");
        FreeText.Text = Loc.T("start.free");
        LibraryButton.Content = Loc.T("start.library");
        PremiumLine.Text = Loc.T("home.r2.need");
        RenderSections();
        NewsTitle.Text = Loc.T("home.news");
        AllNews.Text = Loc.T("home.news.all");
        AllNews.FontWeight = FontWeights.SemiBold;
        WhatsNewTitle.Text = Loc.F("start.whatsnew", AppConfig.Version);
        RenderWhatsNew();
        SupportTitle.Text = Loc.T("home.r2.support.title");
        SupportText.Text = Loc.T(AppConfig.NexusEdition ? "start.support.text.nexus" : "home.r2.support.text");
        SupportButton.Content = Loc.T("start.support.write");
        ReportButton.Content = Loc.T("start.support.report");
        SupportButton.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Nexus version: no support chat
        WhatsNewCard.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Nexus version: its changes are on the Nexus page
#if !NEXUS
        HelpButton.Content = Loc.T(_helpOn ? "help.stop" : "help.button");
        HelpButton.Visibility = RemoteHelp.Available ? Visibility.Visible : Visibility.Collapsed;
#endif
        GitHubButton.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Nexus version: no link to the regular version
#if !NEXUS
        HelpSendButton.Content = Loc.T("help.send");
        HelpSendButton.Visibility = _helpOn ? Visibility.Visible : Visibility.Collapsed;
#endif
        RenderNews();
        RenderUpdate();
        ApplyAudience();
    }

    /// <summary>
    /// EN: Instagram/TikTok instead of the Russian Telegram channels, no Russian news feed (decision of Funky and the design team, 13.11).
    /// RU: as before. The support bot stays in both.
    /// </summary>
    private void ApplyAudience()
    {
        var en = Loc.Lang == "en";
        TelegramButton.Visibility = Visibility.Visible; // 01.12 (Funky: the news feed + more readers): EN → @FunkyLauncher, RU → @FunkyPlayTV
        InstagramButton.Visibility = en && Catalog.Social.Instagram.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        TikTokButton.Visibility = en && Catalog.Social.TikTok.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NewsPanel.Visibility = en || AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        SocialButtons.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Nexus version: no links to our channels
        Grid.SetColumn(SidePanel, en ? 0 : 2);
        Grid.SetColumnSpan(SidePanel, en ? 3 : 1);
    }

#if !NEXUS
    private bool _helpOn;

    /// <summary>
    /// "Send to support": copies "Funky Help — ID …" to the clipboard and opens @FunkyLauncherBot, so the player only
    /// pastes it and adds the one-time password from the RustDesk window (RustDesk never gives that password out).
    /// </summary>
    private async void HelpSend_Click(object sender, RoutedEventArgs e)
    {
        HelpSendButton.IsEnabled = false;
        try
        {
            var id = await RemoteHelp.GetIdAsync();
            var text = id != null ? Loc.F("help.send.text", RemoteHelp.FormatId(id)) : Loc.T("help.send.noid");
            PlayService.OpenSupportChat(text, _main.Settings, _main.Selected);
            ReportText.Text = id != null ? Loc.T("help.send.done") : Loc.T("help.send.done.noid");
        }
        catch (Exception ex) { ReportText.Text = Loc.F("help.error", ex.Message); }
        HelpSendButton.IsEnabled = true;
    }

    /// <summary>Funky Help: lets support connect to this PC with RustDesk — only while its window is open.</summary>
    private async void Help_Click(object sender, RoutedEventArgs e)
    {
        if (_helpOn)
        {
            RemoteHelp.Stop();
            _helpOn = false;
            HelpButton.Content = Loc.T("help.button");
            HelpSendButton.Visibility = Visibility.Collapsed;
            ReportText.Text = Loc.T("help.stopped");
            return;
        }
        if (Views.Dialog.Show(Window.GetWindow(this), Loc.T("help.confirm"), Loc.T("help.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        HelpButton.IsEnabled = false;
        try
        {
            await RemoteHelp.StartAsync(new Progress<int>(p => ReportText.Text = Loc.F("help.downloading", p)), CancellationToken.None);
            _helpOn = true;
            HelpButton.Content = Loc.T("help.stop");
            HelpSendButton.Visibility = Visibility.Visible;
            ReportText.Text = Loc.T("help.started");
        }
        catch (Exception ex) { ReportText.Text = Loc.F("help.error", ex.Message); }
        HelpButton.IsEnabled = true;
    }
#else
    // the Nexus version: these keep the regular page markup compiling (its own source drops those buttons)
    private void HelpSend_Click(object sender, RoutedEventArgs e) { }
    private void Help_Click(object sender, RoutedEventArgs e) { }
#endif

    /// <summary>Style v5 (Design launcher.png, Funky 01.12): the four games as cards — the game big, the modlist small in cyan, the plate.</summary>
    private void RenderTiles()
    {
        Tiles.Children.Clear();
        var s = _main.Settings;
        string[] order = { "starfield", "fallout4", "neon-nights", "gta5" }; // Funky 01.12: not Cyberpunk first
        foreach (var m in Catalog.Items.OrderBy(x => Array.IndexOf(order, x.Id) is var i && i < 0 ? 99 : i).Take(4))
        {
            var installed = m.IsReleased && s.IsInstalled(m);
            var banner = string.IsNullOrEmpty(m.Banner) && m.Installer == "gta" ? "res:/Assets/banner-gta.jpg" : m.Banner;
            var img = Images.Load(banner);
            var tag = m.Tag.ToString();
            var game = tag.IndexOf(" · ", StringComparison.Ordinal) is var gi && gi > 0 ? tag[..gi] : m.Game;
            if (game.StartsWith("Grand Theft Auto V", StringComparison.Ordinal)) game = "GTA V Enhanced"; // Copywriter 01.12
            var title = m.Title.StartsWith("Grand Theft Auto", StringComparison.OrdinalIgnoreCase) ? Loc.T("home.r2.gta.sub") : m.Title == m.Title.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(m.Title.ToLowerInvariant()) : m.Title;
            var (chip, fg) = !m.IsReleased ? (Loc.T("lib.soon"), "Text2") : installed ? (Loc.T("lib.installed"), "Cyan") : (m.Beta ? Loc.T("lib.beta") : Loc.T("lib.available.nosize"), "Pink");
            var grid = new Grid();
            grid.Children.Add(new Border { CornerRadius = new CornerRadius(26), Background = new LinearGradientBrush(Color.FromArgb(0, 6, 6, 9), Color.FromArgb(0xF2, 6, 6, 9), 90) { StartPoint = new Point(0, 0.35), EndPoint = new Point(0, 1) } });
            grid.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(18, 18, 0, 0), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 3, 10, 3),
                Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x0A, 0x0A, 0x10)), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = chip, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource(fg) } });
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(20, 0, 20, 18) };
            info.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = game, FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.Bold, FontSize = 24, TextWrapping = TextWrapping.NoWrap } });
            info.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Cyan"), Margin = new Thickness(0, 2, 0, 0) });
            grid.Children.Add(info);
            var card = new Border
            {
                Height = 210, Margin = new Thickness(0, 0, 16, 0), CornerRadius = new CornerRadius(26), ClipToBounds = true, BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
                Background = img != null ? new ImageBrush(img) { Stretch = Stretch.UniformToFill } : new LinearGradientBrush(Color.FromRgb(0x24, 0x18, 0x2C), Color.FromRgb(0x12, 0x12, 0x1A), 60),
                Cursor = System.Windows.Input.Cursors.Hand, Child = grid,
            };
            var ml = m;
            card.MouseLeftButtonUp += (_, _) => _main.Select(ml);
            Tiles.Children.Add(card);
        }
        return;
        // 0.1.22: the icon frames follow the theme (accent, second colour, a mix of both); Neon keeps its own three
        var own = ThemeColors.IsDefault;
        string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        Tiles.Children.Add(Tile("🎮", "tile.mods", Hex(ThemeColors.Pink), () => _main.ShowLibrary()));
        if (!AppConfig.NexusEdition) // Nexus version: no Software page
        Tiles.Children.Add(Tile("🧰", "tile.soft", Hex(ThemeColors.Cyan), () => _main.ShowSoft()));
        if (!AppConfig.NexusEdition) Tiles.Children.Add(Tile("▶", "tile.video", own ? "#B9A2F2" : Hex(ThemeColors.Mix(ThemeColors.Pink, ThemeColors.Cyan, 0.5)), () => PlayService.OpenUrl(Catalog.YouTube)));
    }

    /// <summary>
    /// 0.1.22 (Design 24.11): the tag line, the Premium box, the update bar and the stripes of the header picture follow
    /// another accent colour. With the launcher's own look nothing changes.
    /// </summary>
    private void ApplyThemeColors()
    {
        var pink = ThemeColors.Pink;
        var own = ThemeColors.IsDefault;
        BrandTag.Foreground = ThemeColors.Brush(own ? Color.FromRgb(0xFF, 0x7A, 0xD9) : ThemeColors.Mix(pink, Colors.White, 0.25));
        PremiumBox.BorderBrush = ThemeColors.Brush(ThemeColors.WithAlpha(pink, 0x66));
        PremiumBox.Background = ThemeColors.Brush(own ? Color.FromArgb(0xC0, 0x2A, 0x14, 0x26) : ThemeColors.WithAlpha(ThemeColors.Mix(pink, Color.FromRgb(0x0F, 0x0F, 0x14), 0.85), 0xC0));
        PremiumText.Foreground = ThemeColors.Brush(own ? Color.FromRgb(0xFF, 0xC6, 0xEE) : ThemeColors.Mix(pink, Colors.White, 0.75));
        UpdateBar.BorderBrush = ThemeColors.Brush(pink);
        // "Without Premium" box: the theme's second colour (Design 25.11)
        var cyan = ThemeColors.Cyan;
        FreeBox.BorderBrush = ThemeColors.Brush(ThemeColors.WithAlpha(cyan, 0x66));
        FreeBox.Background = ThemeColors.Brush(own ? Color.FromArgb(0xC0, 0x0F, 0x2A, 0x33) : ThemeColors.WithAlpha(ThemeColors.Mix(cyan, Color.FromRgb(0x0F, 0x0F, 0x14), 0.85), 0xC0));
        FreeText.Foreground = ThemeColors.Brush(own ? Color.FromRgb(0xC6, 0xF7, 0xFF) : ThemeColors.Mix(cyan, Colors.White, 0.75));
        if (_heroVideo == null && Hero.Background is ImageBrush ib && (_heroDefault == null || ReferenceEquals(Hero.Background, _heroDefault) || _heroTinted))
        {
            _heroDefault ??= Hero.Background;
            if (true) { Hero.Background = _heroDefault; _heroTinted = false; } // style v5: a theme changes only the accents, never the picture
            else if (((ImageBrush)_heroDefault).ImageSource is System.Windows.Media.Imaging.BitmapSource src)
                try
                {
                    Hero.Background = new ImageBrush(ThemeColors.Tint(src, pink)) { Stretch = ib.Stretch, AlignmentY = ib.AlignmentY };
                    _heroTinted = true;
                }
                catch (Exception ex) { AppLog.Write("hero tint: " + ex.Message); }
        }
    }

    private bool _heroTinted;

    private Border Tile(string icon, string key, string color, Action open)
    {
        var accent = (Brush)new BrushConverter().ConvertFrom(color)!;
        var iconBox = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 14, 0),
            Background = new SolidColorBrush(((SolidColorBrush)accent).Color) { Opacity = 0.16 }, // style v5: no outline
            Child = new TextBlock { Text = icon, FontSize = 20, Foreground = accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = Loc.T(key), FontSize = 17, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("TitleFont") });
        texts.Children.Add(new TextBlock { Text = Loc.T(key + ".text"), FontSize = 12.5, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        var row = new DockPanel();
        DockPanel.SetDock(iconBox, Dock.Left);
        row.Children.Add(iconBox);
        row.Children.Add(texts);
        var tile = new Border
        {
            Style = (Style)FindResource("CardBorder"), Padding = new Thickness(20, 18, 20, 18), Margin = new Thickness(0, 0, 16, 0),
            Cursor = System.Windows.Input.Cursors.Hand, Child = row,
        };
        var line = (Brush)FindResource("Line");
        tile.MouseEnter += (_, _) => tile.BorderBrush = new SolidColorBrush(((SolidColorBrush)accent).Color) { Opacity = 0.5 }; // style v5: a soft accent edge
        tile.MouseLeave += (_, _) => tile.BorderBrush = line;
        tile.MouseLeftButtonUp += (_, _) => open();
        return tile;
    }

    /// <summary>Called when "Load news" is switched in Settings.</summary>
    public void ReloadNews()
    {
        _news = null;
        _newsFailed = false;
        _ = LoadNewsAsync();
    }

    private async Task LoadNewsAsync()
    {
        if (!_main.Settings.LoadNews) { RenderNews(); return; } // privacy: news turned off
        try { _news = await NewsService.LoadAsync(3, CancellationToken.None); }
        catch { _newsFailed = true; }
        RenderNews();
    }

    private void RenderNews()
    {
        NewsGrid.Children.Clear();
        if (!_main.Settings.LoadNews) { NewsGrid.Children.Add(NewsCard(null, Loc.T("home.news.off"), null)); return; }
        if (_news == null && !_newsFailed) { NewsGrid.Children.Add(NewsCard(null, Loc.T("home.news.loading"), null)); return; }
        if (_news == null || _news.Count == 0) { NewsGrid.Children.Add(NewsCard(null, Loc.T("home.news.empty"), null)); return; }
        foreach (var p in _news.Take(NewsGrid.Columns == 2 && _news.Count > 1 ? _news.Count / 2 * 2 : _news.Count)) NewsGrid.Children.Add(NewsCard(p.Date, p.Text, p.Url, p.Image)); // two in a row: whole rows only
    }

    private Border NewsCard(DateTimeOffset? date, string text, string? url, string image = "")
    {
        var panel = new StackPanel();
        // Design 01.12: the post's picture on top (16:9, radius 16), then the date, the title line and 3 lines of text
        if (image.Length > 0 && FullHome)
        {
            var pic = new Border { CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 12), Background = (Brush)FindResource("CardActive"), ClipToBounds = true };
            try
            {
                var bi = new System.Windows.Media.Imaging.BitmapImage();
                bi.BeginInit(); bi.UriSource = new Uri(image); bi.DecodePixelWidth = 640; bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.EndInit();
                pic.Background = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
            }
            catch { }
            pic.SizeChanged += (_, e) => { if (e.WidthChanged) pic.Height = e.NewSize.Width * 9 / 16; };
            panel.Children.Add(pic);
        }
        if (FullHome && date != null)
        {
            panel.Children.Add(new TextBlock { Text = date.Value.ToLocalTime().ToString("dd.MM.yyyy"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Pink"), Margin = new Thickness(0, 0, 0, 6) });
            var lines = text.Split('\n', 2, StringSplitOptions.TrimEntries);
            panel.Children.Add(new TextBlock { Text = lines[0], FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 44, TextTrimming = TextTrimming.WordEllipsis });
            if (lines.Length > 1 && lines[1].Trim().Length > 0)
                panel.Children.Add(new TextBlock { Text = lines[1].Trim(), FontSize = 13, LineHeight = 19, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, MaxHeight = 57, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.WordEllipsis, Foreground = (Brush)FindResource("Text2"), Margin = new Thickness(0, 6, 0, 0) });
            var c = new Border { Style = (Style)FindResource("CardBorder"), Margin = new Thickness(0, 0, 14, 14), Child = panel };
            if (url != null) { c.Cursor = System.Windows.Input.Cursors.Hand; c.MouseLeftButtonUp += (_, _) => PlayService.OpenUrl(url); }
            return c;
        }
        if (date != null)
            panel.Children.Add(new TextBlock { Text = date.Value.ToLocalTime().ToString("dd.MM.yyyy"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = ThemeColors.Brush(ThemeColors.IsDefault ? Color.FromRgb(0xFF, 0x7A, 0xD9) : ThemeColors.Mix(ThemeColors.Pink, Colors.White, 0.25)), Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(new TextBlock { Text = text, FontSize = 13, LineHeight = 19, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.WordEllipsis, Foreground = new SolidColorBrush(Color.FromRgb(0xE2, 0xE2, 0xEA)) });
        var card = new Border { Style = (Style)FindResource("CardBorder"), Margin = new Thickness(0, 0, 14, 0), Child = panel };
        if (url != null)
        {
            card.Cursor = System.Windows.Input.Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) => PlayService.OpenUrl(url);
        }
        return card;
    }

    private async void Report_Click(object sender, RoutedEventArgs e)
    {
        ReportButton.IsEnabled = false;
        ReportText.Text = Loc.T("start.report.working");
        try
        {
            var file = await ReportService.CreateAsync(_main.Settings, _main.Selected, CancellationToken.None);
            ReportText.Text = Loc.F(AppConfig.NexusEdition ? "start.report.done.nexus" : "start.report.done", Path.GetFileName(file));
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
            PlayService.OpenSupportChat(Loc.F("report.send.text", Path.GetFileName(file)), _main.Settings, _main.Selected, file);
        }
        catch (Exception ex)
        {
            ReportText.Text = Loc.F("start.report.error", ex.Message);
        }
        ReportButton.IsEnabled = true;
    }

    private void Library_Click(object sender, RoutedEventArgs e) => _main.ShowLibrary();

    /// <summary>The modlist the big button plays: the one played last, else the selected installed one, else none.</summary>
    private Modlist? HeroModlist()
    {
        var s = _main.Settings;
        var inst = Catalog.Items.Where(m => m.IsReleased && s.IsInstalled(m)).ToList();
        if (inst.Count == 0) return null;
        try
        {
            var last = inst.Select(m => (m, Services.Build.PlayTime.Summary(m.Id).Last)).Where(x => x.Last != null).OrderByDescending(x => x.Last).FirstOrDefault();
            if (last.m != null) return last.m;
        }
        catch { }
        return _main.Selected is { } sel && inst.Contains(sel) ? sel : inst[0];
    }

    private void AllTools_Click(object sender, RoutedEventArgs e) => _main.ShowTools();
    private void About_Click(object sender, RoutedEventArgs e) => _main.ShowAbout();
    private void Authors_Click(object sender, RoutedEventArgs e) => _main.ShowAuthors();
    private void FindMod_Click(object sender, RoutedEventArgs e) => _main.ShowAuthors(focusSearch: true);

    private static string GameName(Modlist m)
    {
        var tag = m.Tag.ToString();
        var game = tag.IndexOf(" · ", StringComparison.Ordinal) is var gi && gi > 0 ? tag[..gi] : m.Game;
        return game.StartsWith("Grand Theft Auto V", StringComparison.Ordinal) ? "GTA V" : game;
    }

    private static string TitleOf(Modlist m) =>
        m.Title.StartsWith("Grand Theft Auto", StringComparison.OrdinalIgnoreCase) ? "Enhanced"
        : m.Title == m.Title.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(m.Title.ToLowerInvariant()) : m.Title;

    private Border SmallCard(string title, string text, string? lead = null, bool special = false, Action? click = null)
    {
        var dock = new DockPanel();
        if (lead != null)
            dock.Children.Add(new TextBlock { Text = lead, FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 44, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("BrandGradient"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) });
        var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        st.Children.Add(new TextBlock { Text = title, FontSize = 15.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        st.Children.Add(new TextBlock { Text = text, FontSize = 13, LineHeight = 19, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) });
        dock.Children.Add(st);
        var b = new Border { Style = (Style)FindResource(special ? "SpecialCardBorder" : "CardBorder"), Padding = new Thickness(20, 18, 20, 18), Margin = new Thickness(0, 0, 16, 16), Child = dock };
        if (click != null) { b.Cursor = System.Windows.Input.Cursors.Hand; b.MouseLeftButtonUp += (_, _) => click(); }
        return b;
    }

    /// <summary>Design r2_home (Funky 01.12): How it works, What the launcher does, Free tools, We are close, We keep in touch, the bottom line.</summary>
    /// <summary>false until Funky says "yes" to the full home (Design 01.12).</summary>
    private const bool FullHome = true; // Funky 01.12 via Design: «Ну, включай, я все вместе буду смотреть»

    private void RenderSections()
    {
        HowTitle.Text = Loc.T("home.r2.how");
        HowGrid.Children.Clear();
        for (var i = 1; i <= 3; i++) HowGrid.Children.Add(SmallCard(Loc.T($"home.r2.how{i}"), Loc.T($"home.r2.how{i}.text"), i.ToString()));

        GamesTitle.Text = Loc.T("home.r2.games");
        GamesLink.Text = Loc.T("home.r2.games.link");

        DoesTitle.Text = Loc.T("home.r2.does");
        DoesGrid.Children.Clear();
        for (var i = 1; i <= 6; i++) DoesGrid.Children.Add(SmallCard(Loc.T($"home.r2.does{i}"), Loc.T($"home.r2.does{i}.text"), special: i == 6));

        // Design 01.12: the full home (r2_home_full: what it does, tools, we're here, stay in touch) waits for Funky's "yes";
        // until then the short r2_home — the support card stays next to "What's new"
        // the full home (Design 01.12): the support card is in "We're here"; the news — two in a row on the left, "What's new" on the right
        if (FullHome) NewsGrid.Columns = 2;
        foreach (var el in new UIElement[] { DoesTitle, DoesGrid, ToolsHead, ToolsGrid, NearTitle, NearGrid, TouchCard, Disclaimer })
            el.Visibility = FullHome ? Visibility.Visible : Visibility.Collapsed;
        if (!FullHome && SupportCard.Parent is Grid g0 && g0 != SidePanel)
        {
            g0.Children.Remove(SupportCard);
            Grid.SetColumn(SupportCard, 0); Grid.SetRow(SupportCard, 1);
            SupportCard.Margin = new Thickness(0, 16, 0, 0);
            SidePanel.Children.Add(SupportCard);
        }
        if (!FullHome) return;

        // the free tools: not in the Nexus version (it has only a few of them)
        var nx = AppConfig.NexusEdition;
        ToolsHead.Visibility = ToolsGrid.Visibility = nx ? Visibility.Collapsed : Visibility.Visible;
        ToolsTitle.Text = Loc.T("home.r2.tools");
        ToolsLink.Text = Loc.T("home.r2.tools.link");
        ToolsGrid.Children.Clear();
        if (!nx)
        {
            ToolsGrid.Children.Add(SmallCard(Loc.T("tools.backup"), Loc.T("home.r2.t.backup"), click: () => _main.ShowTool("backup")));
            ToolsGrid.Children.Add(SmallCard(Loc.T("tools.game"), Loc.T("home.r2.t.game"), click: () => _main.ShowTool("game")));
            ToolsGrid.Children.Add(SmallCard(Loc.T("tools.shoot"), Loc.T("home.r2.t.shoot"), click: () => _main.ShowTool("shoot")));
            ToolsGrid.Children.Add(SmallCard(Loc.T("tools.screen"), Loc.T("home.r2.t.screen"), click: () => _main.ShowTool("screen")));
            ToolsGrid.Children.Add(SmallCard(Loc.T("tools.player"), Loc.T("home.r2.t.player"), click: () => _main.ShowTool("player")));
            ToolsGrid.Children.Add(SmallCard(Loc.T("nav.soft"), Loc.T("home.r2.t.soft"), click: () => _main.ShowSoft()));
        }

        NearTitle.Text = Loc.T("home.r2.near");
        SupportRows.Children.Clear();
        foreach (var k in nx ? new[] { "home.r2.sup2" } : new[] { "home.r2.sup1", "home.r2.sup4", "home.r2.sup2", "home.r2.sup3" })
        {
            var t = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text2") };
            var parts = Loc.T(k).Split('|');
            t.Inlines.Add(new System.Windows.Documents.Run(parts[0]) { FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text") });
            if (parts.Length > 1) t.Inlines.Add(new System.Windows.Documents.Run(" — " + parts[1]));
            SupportRows.Children.Add(new Border { BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 9, 0, 9), Child = t });
        }
        ModdersCard.Visibility = nx ? Visibility.Collapsed : Visibility.Visible; // the authors page is not in the Nexus version
        ModdersTitle.Text = Loc.T("home.r2.modders");
        ModdersText.Text = Loc.T("home.r2.modders.text");
        ModdersButton.Content = Loc.T("home.r2.modders.button");
        ModdersLike.Text = Loc.T("home.r2.modders.like");
        FindModButton.Content = Loc.T("home.r2.modders.find");
        ModdersLink.Content = Loc.T("home.r2.modders.link");

        TouchCard.Visibility = nx ? Visibility.Collapsed : Visibility.Visible;
        TouchTitle.Text = Loc.T("home.r2.touch");
        TouchText.Text = Loc.T("home.r2.touch.text");
        AboutLink.Content = Loc.T("home.r2.about.link");
        TouchButtons.Children.Clear();
        // Funky 01.12 (19+26): one "Follow" block — round marks of our channels by language, then "Site · GitHub ⭐"
        TouchButtons.Children.Add(BrandIcons.Follow(() => _main.ShowAbout()));
        // the video part (Copywriter's third edition; on since the bot takes clips, Funky's yes 01.12)
        if (AboutView.ClipUrl.Length > 0)
        {
            var send = new Button { Content = Loc.T("home.r2.clip"), Style = (Style)FindResource("SecondaryButton"), Height = 40, FontSize = 13.5, Padding = new Thickness(18, 0, 18, 0), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
            send.Click += (_, _) => PlayService.OpenUrl(AboutView.ClipUrl);
            TouchButtons.Children.Add(send);
            var small = new TextBlock { FontSize = 11.5, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            small.Inlines.Add(new System.Windows.Documents.Run(Loc.T("home.r2.clip.small1")));
            var terms = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("home.r2.clip.terms"))) { Foreground = (Brush)FindResource("Cyan"), TextDecorations = null };
            terms.Click += (_, _) => _main.ShowAbout();
            small.Inlines.Add(terms);
            small.Inlines.Add(new System.Windows.Documents.Run(". "));
            var policy = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("home.r2.clip.policy"))) { Foreground = (Brush)FindResource("Cyan"), TextDecorations = null };
            policy.Click += (_, _) => PlayService.OpenUrl(Loc.Lang == "en" ? "https://funkylauncher.com/legal.html#clips-en" : "https://funkylauncher.com/legal.html#clips");
            small.Inlines.Add(policy);
            TouchButtons.Children.Add(small);
            TouchText.Text = Loc.T("home.r2.touch.video");
        }
        AboutLink.Visibility = Visibility.Collapsed; // inside the block now (Design r3)
        foreach (var b in FullHome ? Enumerable.Empty<Button>() : SocialButtons.Children.OfType<Button>())
        {
            if (b.Visibility != Visibility.Visible && b.Name is "InstagramButton" or "TikTokButton" && Loc.Lang != "en") continue;
            var copy = new Button { Style = (Style)FindResource("SecondaryButton"), Height = b.Height, FontSize = b.FontSize, Padding = b.Padding, Margin = new Thickness(8, 4, 0, 4),
                Content = b.Content is UIElement ce ? System.Windows.Markup.XamlReader.Parse(System.Windows.Markup.XamlWriter.Save(ce)) : b.Content }; // Design 01.12: pills like in the header
            var src = b;
            copy.Click += (_, _) => src.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            copy.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = src });
            TouchButtons.Children.Add(copy);
        }
        Disclaimer.Text = Loc.T("home.r2.disclaimer");
    }
    // "Contact support": the support bot with a ready message (was the news channel)
    private void Support_Click(object sender, RoutedEventArgs e) =>
        PlayService.OpenSupportChat(Loc.T("support.write.text"), _main.Settings, _main.Selected);
    private void Telegram_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(AppConfig.Telegram);
    private void YouTube_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.YouTube);
    private void Instagram_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.Social.Instagram);
    private void TikTok_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.Social.TikTok);
    private void Site_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(SiteLinks.Home); // funkylauncher.com, EN → /en/

    private void GitHub_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(AppConfig.GitHubUrl + "/tree/" + AppConfig.SourceBranch);
    private void AllNews_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => PlayService.OpenUrl(AppConfig.Telegram);

    private static bool? _whatsNewFresh;

    /// <summary>Funky 24.11: "What's new" stands out — a pink frame and a "NEW" badge the first time this launcher version
    /// is opened; each line's lead-in up to the colon in bold; the modlist line (Neon Nights 0.1.x…) apart with its own mark.</summary>
    private void RenderWhatsNew()
    {
        var s = _main.Settings;
        if (_whatsNewFresh == null)
        {
            _whatsNewFresh = _main.ShotsMode || s.WhatsNewSeen != AppConfig.Version;
            if (!_main.ShotsMode && s.WhatsNewSeen != AppConfig.Version) { s.WhatsNewSeen = AppConfig.Version; s.Save(); }
        }
        var fresh = _whatsNewFresh == true;
        WhatsNewBadge.Visibility = fresh ? Visibility.Visible : Visibility.Collapsed;
        WhatsNewBadgeText.Text = Loc.T("start.whatsnew.badge");
        // Design 01.12 (v5): no bright pink edge any more — the "NEW" badge alone marks a fresh version

        WhatsNewText.Inlines.Clear();
        var lines = Loc.T("start.whatsnew.items").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var first = true;
        foreach (var raw in lines)
        {
            var line = raw.TrimStart('•', ' ');
            var modlist = line.Contains(" Nights ", StringComparison.Ordinal) && line.IndexOf(" Nights ", StringComparison.Ordinal) < 8;
            if (!first) WhatsNewText.Inlines.Add(new System.Windows.Documents.LineBreak());
            if (modlist && !first) WhatsNewText.Inlines.Add(new System.Windows.Documents.LineBreak());
            first = false;
            WhatsNewText.Inlines.Add(new System.Windows.Documents.Run(modlist ? "🎮 " : "• ") { Foreground = (Brush)FindResource(modlist ? "Cyan" : "Pink") });
            var colon = line.IndexOf(':');
            if (colon > 0 && colon < 40)
            {
                WhatsNewText.Inlines.Add(new System.Windows.Documents.Run(line[..(colon + 1)]) { FontWeight = FontWeights.Bold, Foreground = Brushes.White });
                WhatsNewText.Inlines.Add(new System.Windows.Documents.Run(line[(colon + 1)..]));
            }
            else WhatsNewText.Inlines.Add(new System.Windows.Documents.Run(line));
        }
    }
}
