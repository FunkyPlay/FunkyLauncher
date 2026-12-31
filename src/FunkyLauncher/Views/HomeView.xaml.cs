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

    private MediaElement? _heroVideo;

    /// <summary>The player's own picture or video (mp4/wmv, muted, looped) behind the home header; null = the glass card.</summary>
    public void SetHeroBackground(string? file)
    {
        if (_heroVideo != null) { _heroVideo.Stop(); HeroGrid.Children.Remove(_heroVideo); _heroVideo = null; }
        HeroPicture.Background = null;
        HeroShade.Visibility = Visibility.Collapsed;
        if (file == null || !File.Exists(file)) return;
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
            HeroPicture.Background = new System.Windows.Media.ImageBrush(bi) { Stretch = System.Windows.Media.Stretch.UniformToFill, AlignmentY = System.Windows.Media.AlignmentY.Center };
        }
        HeroShade.Visibility = Visibility.Visible; // the text stays readable over a bright picture
    }

    /// <summary>The header's content (the theme spot, a player's video) is cut to the card's rounded corners.</summary>
    private void HeroGrid_SizeChanged(object sender, SizeChangedEventArgs e) =>
        HeroGrid.Clip = new RectangleGeometry(new Rect(e.NewSize), 19, 19);

    public HomeView(MainWindow main)
    {
        InitializeComponent();
        SidePanel.SizeChanged += (_, _) => Dispatcher.BeginInvoke(CheckNewsRoom, System.Windows.Threading.DispatcherPriority.Loaded);
        NewsPanel.SizeChanged += (_, _) => Dispatcher.BeginInvoke(CheckNewsRoom, System.Windows.Threading.DispatcherPriority.Loaded);
        _main = main;
        Loc.Changed += Refresh;
        Refresh();
        Loc.Changed += ReloadNews; // the site's feed of that language (the same news in both)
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
            // stage 1: not in the middle of an install — the window comes once it is over
            while (_main.InstallRunning) await Task.Delay(TimeSpan.FromSeconds(5));
            await Dispatcher.InvokeAsync(ShowUpdateWindow, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    private void ShowUpdateWindow()
    {
        if (_release == null || !_main.IsLoaded || !_main.IsVisible) return;
        var undim = Dialog.Dim(_main); // iOS style: the launcher behind the glass sheet is dimmed and blurred
        try { new UpdateWindow(_main, _release).ShowDialog(); }
        finally { undim?.Invoke(); }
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
        SetSocialIcons();
        RenderTiles();
        StartText.Text = Loc.T(AppConfig.NexusEdition ? "start.text" : "home.r2.lead"); // the old Nexus Mods paragraph is off the home
        LibraryButton.Content = Loc.T("start.choose"); // (accepted): "Choose a game", it opens the library
        PremiumLine.Text = Loc.T("home.r2.need");
        RenderSections();
        NewsTitle.Text = Loc.T("home.news");
        AllNews.Text = Loc.T("home.news.all");
        AllNews.FontWeight = FontWeights.SemiBold;
        NewsSubscribe.Content = Loc.T("home.news.subscribe");
        NewsSubscribe.ToolTip = Loc.T("home.news.subscribe.tip"); // the news block is Russian only, so is the button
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
    /// EN: Instagram/TikTok instead of the Russian Telegram channels, no Russian news feed.
    /// RU: as before. The support bot stays in both.
    /// </summary>
    private void ApplyAudience()
    {
        var en = Loc.Lang == "en";
        TelegramButton.Visibility = en && Catalog.DiscordOn ? Visibility.Collapsed : Visibility.Visible; // RU → @FunkyPlayTV; EN → @FunkyLauncher until Discord is on
        // EN → Discord, a square with the official mark like its neighbours
        DiscordButton.Visibility = en && Catalog.DiscordOn && !AppConfig.NexusEdition && BrandIcons.Has("discord") ? Visibility.Visible : Visibility.Collapsed;
        InstagramButton.Visibility = en && Catalog.Social.Instagram.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        TikTokButton.Visibility = en && Catalog.Social.TikTok.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // the news from our site in both languages, the same block; "Subscribe" leads to the Russian Telegram, RU only
        NewsPanel.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        NewsSubscribe.Visibility = en ? Visibility.Collapsed : Visibility.Visible;
        SocialButtons.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Nexus version: no links to our channels
        Grid.SetColumn(SidePanel, AppConfig.NexusEdition ? 0 : 2);
        Grid.SetColumnSpan(SidePanel, AppConfig.NexusEdition ? 3 : 1);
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
        catch (Exception ex) { ReportText.Text = Loc.F("help.error", PlayerError.Reason(ex)); }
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
            await RemoteHelp.StartAsync(new UiProgress<int>(p => ReportText.Text = Loc.F("help.downloading", p)), CancellationToken.None);
            _helpOn = true;
            HelpButton.Content = Loc.T("help.stop");
            HelpSendButton.Visibility = Visibility.Visible;
            ReportText.Text = Loc.T("help.started");
        }
        catch (Exception ex) { ReportText.Text = Loc.F("help.error", PlayerError.Reason(ex)); }
        HelpButton.IsEnabled = true;
    }
#else
    // the Nexus version: these keep the regular page markup compiling (its own source drops those buttons)
    private void HelpSend_Click(object sender, RoutedEventArgs e) { }
    private void Help_Click(object sender, RoutedEventArgs e) { }
#endif

    /// <summary>iOS style: the channels as small square icons, the name in the tooltip.</summary>
    private void SetSocialIcons()
    {
        if (SiteButton.Content == null)
        {
            SiteButton.Content = new Border { Width = 15, Height = 15, CornerRadius = new CornerRadius(4),
                Background = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/icon.png"))) { Stretch = Stretch.UniformToFill } };
            foreach (var (b, id) in new[] { (DiscordButton, "discord"), (TelegramButton, "telegram"), (YouTubeButton, "youtube"), (InstagramButton, "instagram"), (TikTokButton, "tiktok"), (GitHubButton, "github") })
                b.Content = BrandIcons.Icon(id, 14);
        }
        SiteButton.ToolTip = Loc.T("home.site");
    }

    /// <summary>("I did not see it at once either, make it more visible"): a beta modlist gets a pink "Beta" label
    /// next to the status badge, on the Home and Library tiles alike (GTA too)</summary>
    /// <summary>the same plates everywhere a modlist is named, "For game 2.51"
    /// when the tile has variants (Neon 2.5 / 2.51) and the pink "Beta"; empty for a modlist with neither.</summary>
    internal static StackPanel VariantTags(Modlist m, double size)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        // a variant is named the same everywhere, "Для игры 2.5" / "Для игры 2.51 · бета" (pink), one plate
        if (Services.Variants.Has(m) && m.GameVersion.Length > 0)
        {
            p.Children.Add(VariantPill(m, Services.Variants.Label(m), true, size, new Thickness(0)));
            return p;
        }
        if (m.Beta && m.IsReleased)
        {
            var b = BetaTag(size);
            if (p.Children.Count == 0) b.Margin = new Thickness(0);
            p.Children.Add(b);
        }
        return p;
    }

    /// <summary>a variant plate; the beta is pink, the lit one (the variant shown) filled, the other one outlined.</summary>
    internal static Border VariantPill(Modlist v, string text, bool on, double size, Thickness margin)
    {
        var pink = (Brush)Application.Current.FindResource("Pink");
        return new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 3), Margin = margin, VerticalAlignment = VerticalAlignment.Center,
            Background = on ? (v.Beta ? pink : new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF))) : new SolidColorBrush(Color.FromArgb(0x8C, 0x14, 0x14, 0x1E)),
            BorderBrush = v.Beta ? pink : new SolidColorBrush(Color.FromArgb(on ? (byte)0xCC : (byte)0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = text, FontSize = size, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = on ? Brushes.White : v.Beta ? pink : new SolidColorBrush(Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF)) },
        };
    }

    /// <summary>we/ («есть 2,50 и есть 2,51 бета»): every variant of the tile as a short plate, the one shown lit.</summary>
    internal static void AddVariantPills(Panel to, Modlist current, double size)
    {
        foreach (var v in Services.Variants.All(current))
            to.Children.Add(VariantPill(v, Services.Variants.Short(v), v.Id == current.Id, size, new Thickness(6, 0, 0, 0)));
    }

    /// <summary>The tile chip: the shown variant's state; when another variant is the installed one, that one with its version.</summary>
    internal static (string Text, string Brush) InstalledChip(Settings s, Modlist m)
    {
        if (!m.IsReleased || !Services.Variants.Has(m) || s.IsInstalled(m) || Services.Variants.InstalledOf(s, m) is not { } other) return ("", "");
        var t = Loc.T("lib.installed") + (s.InstalledVersion(other) is { Length: > 0 } v ? " · " + Loc.Ver(v) : "") + " · " + Services.Variants.Short(other);
        return (t, "BadgeInstalled");
    }

    internal static Border BetaTag(double size) => new()
    {
        Background = (Brush)Application.Current.FindResource("Pink"), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 3),
        Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = Loc.T("lib.beta"), FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
    };

    /// <summary>iOS style: the four games as cover tiles, a badge (Installed / Not installed / Beta),
    /// the game name and the modlist name under it; a click opens the modlist's page.</summary>
    private void RenderTiles()
    {
        Tiles.Children.Clear();
        var s = _main.Settings;
        string[] order = { "starfield", "fallout4", "neon-nights", "neon-nights-251", "gta5" }; // not Cyberpunk first
        var tiles = Catalog.Tiles.Where(x => order.Contains(x.Id)).OrderBy(x => Array.IndexOf(order, x.Id)).Select(x => Services.Variants.Resolve(s, x)).ToList();
        Tiles.Columns = Math.Max(4, tiles.Count); // Neon Nights and Runner Nights side by side
        foreach (var m in tiles)
        {
            var installed = m.IsReleased && s.IsInstalled(m);
            var banner = string.IsNullOrEmpty(m.Banner) && m.Installer == "gta" ? "res:/Assets/banner-gta.jpg" : m.Banner;
            var img = Images.Load(Covers.Home(m, banner));
            var game = GameName(m);
            var title = m.Title.StartsWith("Grand Theft Auto", StringComparison.OrdinalIgnoreCase) ? GtaWindow.NameInGame(s) : TitleOf(m);
            // (accepted): "Installed", "Not installed" (was "Available"), "Beta"
            var (chip, fg) = !m.IsReleased ? (Loc.T("lib.soon"), "BadgeNotInstalled") : installed ? (Loc.T("lib.installed"), "BadgeInstalled")
                : (Loc.T("lib.notinstalled"), "BadgeNotInstalled");
            // the same as in the Library, every installed modlist shows its version ("Installed · 0.1.4");
            // an installed beta says "beta" once, in the line under the game
            if (installed && s.InstalledVersion(m) is { Length: > 0 } iv) chip += " · " + Loc.Ver(iv); // no "-test" tail, as everywhere
            if (InstalledChip(s, m) is { Text.Length: > 0 } oc) (chip, fg) = oc;
            if (Services.GtaInstallService.IsSetAside(s, m)) chip = Loc.T("gta.build.waiting"); // after "Restore clean game"
            var grid = new Grid();
            grid.Children.Add(new Border { CornerRadius = new CornerRadius(16),
                Background = new LinearGradientBrush(Color.FromArgb(0, 7, 7, 13), Color.FromArgb(0xBF, 7, 7, 13), 90) { StartPoint = new Point(0, 0.45), EndPoint = new Point(0, 1) } });
            var badges = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 12, 0, 0) };
            badges.Children.Add(new Border { Style = (Style)FindResource("TileBadge"),
                Child = new TextBlock { Text = chip, FontSize = 10, Foreground = (Brush)FindResource(fg) } });
            if (Services.Variants.Has(m)) AddVariantPills(badges, m, 10); // both variants, always
            else if (m.Beta && m.IsReleased) badges.Children.Add(BetaTag(10));
            grid.Children.Add(badges);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(15, 0, 15, 12) };
            info.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = game, FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 17, TextWrapping = TextWrapping.NoWrap } });
            // the game version changed and another variant fits it: said on the tile, in pink
            var switchTo = Services.Variants.SwitchTo(s, m);
            if (Services.Variants.HasFamily(m)) title = Services.Variants.TileSub(m);
            info.Children.Add(new TextBlock { Text = switchTo != null ? Services.Variants.TileLine(switchTo) : title, FontSize = 11,
                FontWeight = switchTo != null ? FontWeights.SemiBold : FontWeights.Light,
                Foreground = switchTo != null ? (Brush)FindResource("Pink") : new SolidColorBrush(Color.FromArgb(0xBF, 0xEB, 0xEB, 0xF5)), Margin = new Thickness(0, 1, 0, 0) });
            grid.Children.Add(info);
            if (img == null && !m.IsReleased) grid.Children.Insert(0, NoPicture.SoonLabel());
            var card = new Border
            {
                Height = 267, Margin = new Thickness(0, 0, 15, 0), CornerRadius = new CornerRadius(17), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand, Child = grid,
            };
            Covers.Paint(card, m, banner, img, header: false);
            var line = card.BorderBrush;
            card.MouseEnter += (_, _) => card.BorderBrush = ThemeColors.Brush(ThemeColors.WithAlpha(ThemeColors.Pink, 0x80));
            card.MouseLeave += (_, _) => card.BorderBrush = line;
            var ml = m;
            card.MouseLeftButtonUp += (_, _) => _main.Select(ml);
            Tiles.Children.Add(card);
        }
    }

    /// <summary>The update bar's edge, the header's spot and the logo's glow follow the theme's accent.</summary>
    private void ApplyThemeColors()
    {
        var pink = ThemeColors.Pink;
        UpdateBar.BorderBrush = ThemeColors.Brush(pink);
        HeroSpot0.Color = ThemeColors.WithAlpha(pink, 0x59);
        HeroSpot1.Color = ThemeColors.WithAlpha(pink, 0);
        HeroLogoGlow.Color = pink;
    }

    /// <summary>Called when "Load news" is switched in Settings.</summary>
    public void ReloadNews()
    {
        _news = null;
        _newsFailed = false;
        _ = LoadNewsAsync();
    }

    private int _newsRun;

    private async Task LoadNewsAsync()
    {
        if (!_main.Settings.LoadNews) { RenderNews(); return; } // privacy: news turned off, nothing is asked
        var run = ++_newsRun; // a language switch starts a new load: an older one does not draw over it
        // the news kept from the last time at once (no wait at start, nothing when the site does not answer), then the site's
        try { var kept = await NewsService.CachedAsync(4, CancellationToken.None); if (run == _newsRun && kept.Count > 0) { _news = kept; RenderNews(); } }
        catch { }
        try { var fresh = await NewsService.LoadAsync(4, CancellationToken.None); if (run != _newsRun) return; _news = fresh; }
        catch { if (run != _newsRun) return; if (_news == null) _newsFailed = true; }
        RenderNews();
    }

    private void RenderNews()
    {
        NewsGrid.Children.Clear();
        if (!_main.Settings.LoadNews) { NewsGrid.Children.Add(NewsCard(null, Loc.T("home.news.off"), null)); return; }
        if (_news == null && !_newsFailed) { NewsGrid.Children.Add(NewsCard(null, Loc.T("home.news.loading"), null)); return; }
        if (_news == null || _news.Count == 0) { NewsGrid.Children.Add(NewsCard(null, Loc.T("home.news.empty"), null)); return; }
        // two in a row: whole rows only; a second row only when «Что нового» beside them is taller by a row
        var take = NewsGrid.Columns == 2 ? Math.Min(_news.Count / 2 * 2, _newsRows * 2) : Math.Min(_news.Count, 3);
        foreach (var p in _news.Take(Math.Max(take, 1))) NewsGrid.Children.Add(NewsCard(p.Date, p.Text, p.Url, p.Picture));
    }

    private int _newsRows = 1;

    private void CheckNewsRoom()
    {
        if (_newsRows > 1 || NewsGrid.Columns != 2 || _news == null || _news.Count < 4 || NewsGrid.Children.Count == 0) return;
        var row = ((FrameworkElement)NewsGrid.Children[0]).ActualHeight;
        if (row > 0 && SidePanel.ActualHeight - NewsPanel.ActualHeight > row * 0.6) { _newsRows = 2; RenderNews(); }
    }

    private Border NewsCard(DateTimeOffset? date, string text, string? url, ImageSource? image = null)
    {
        var panel = new StackPanel();
        // the post's picture on top (16:9, radius 16), then the date, the title line and 3 lines of text
        if (image != null && FullHome)
        {
            // the whole picture fits the card, nothing cut at the edges (post banners are wider than 16:9);
            // the frame takes the picture's own proportions, never taller than 16:9
            var ratio = image.Width > 0 && image.Height > 0 ? Math.Min(image.Height / image.Width, 9.0 / 16) : 9.0 / 16;
            var pic = new Border { CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 12), ClipToBounds = true, Background = new ImageBrush(image) { Stretch = Stretch.Uniform } };
            pic.SizeChanged += (_, e) => { if (e.WidthChanged) pic.Height = e.NewSize.Width * ratio; };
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
            panel.Children.Add(new TextBlock { Text = date.Value.ToLocalTime().ToString("dd.MM.yyyy"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = ThemeColors.Brush(ThemeColors.IsDefault ? ThemeColors.ResColor("HomeNewsDate") : ThemeColors.Mix(ThemeColors.Pink, ThemeColors.ResColor("HomeMixLight"), 0.25)), Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(new TextBlock { Text = text, FontSize = 13, LineHeight = 19, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.WordEllipsis, Foreground = ThemeColors.Res("NewsText") });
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
            var file = await ReportService.CreateAsync(_main.Settings, _main.Selected, CancellationToken.None, context: Services.Build.Ui.T("карточка «Поддержка», кнопка отчёта", "the “Support” card, report button"));
            ReportText.Text = Loc.F(AppConfig.NexusEdition ? "start.report.done.nexus" : "start.report.done", Path.GetFileName(file));
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
            PlayService.OpenSupportChat(Loc.F("report.send.text", Path.GetFileName(file)), _main.Settings, _main.Selected, file);
        }
        catch (Exception ex)
        {
            ReportText.Text = Loc.F("start.report.error", PlayerError.Reason(ex));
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

    /// <summary>iOS style (mockup 3): a thin glass step, a light number in the brand gradient, the title and one line.</summary>
    private Border StepCard(int n, string title, string text)
    {
        var dock = new DockPanel();
        dock.Children.Add(new TextBlock { Text = n.ToString(), FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 27, FontWeight = FontWeights.ExtraLight,
            Foreground = (Brush)FindResource("BrandGradient"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 11, 0) });
        var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        st.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        st.Children.Add(new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.Light, Foreground = new SolidColorBrush(Color.FromArgb(0xB3, 0xEB, 0xEB, 0xF5)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        dock.Children.Add(st);
        return new Border { Style = (Style)FindResource("GlassCardSmall"), Margin = new Thickness(0, 0, 11, 0), Child = dock };
    }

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

    /// <summary>Design r2_home: How it works, What the launcher does, Free tools, We are close, We keep in touch, the bottom line.</summary>
    /// <summary>false until Funky says "yes" to the full home.</summary>
    private const bool FullHome = true; // the full home page with all its parts

    private void RenderSections()
    {
        HowTitle.Text = Loc.T("home.r2.how");
        HowGrid.Children.Clear();
        for (var i = 1; i <= 3; i++) HowGrid.Children.Add(StepCard(i, Loc.T($"home.r2.how{i}"), Loc.T($"home.r2.how{i}.text")));

        GamesTitle.Text = Loc.T("home.r2.games");
        GamesLink.Text = Loc.T("home.r2.games.link");

        DoesTitle.Text = Loc.T("home.r2.does");
        DoesGrid.Children.Clear();
        for (var i = 1; i <= 6; i++) DoesGrid.Children.Add(SmallCard(Loc.T($"home.r2.does{i}"), Loc.T($"home.r2.does{i}.text"), special: i == 6));

        // the full home (r2_home_full: what it does, tools, we're here, stay in touch) waits for Funky's "yes";
        // until then the short r2_home — the support card stays next to "What's new"
        // the full home: the support card is in "We're here"; the news — two in a row on the left, "What's new" on the right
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
            if (parts.Length > 1) t.Inlines.Add(new System.Windows.Documents.Run((parts[0].EndsWith("?") || parts[0].EndsWith("!") ? " " : ": ") + parts[1])); // "Chat not working? Email…", not "?:"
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
        // (19+26): one "Follow" block — round marks of our channels by language, then "Site · GitHub ⭐"
        TouchButtons.Children.Add(BrandIcons.Follow(() => _main.ShowAbout()));
        // the video part
        if (AboutView.ClipsOn) // English: no clip intake (it goes through the Telegram bot)
        {
            var send = new Button { Content = Loc.T("home.r2.clip"), Style = (Style)FindResource("SecondaryButton"), Height = 40, FontSize = 13.5, Padding = new Thickness(18, 0, 18, 0), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
            send.Click += (_, _) => ClipConsentWindow.Open(_main);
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
        AboutLink.Visibility = Visibility.Collapsed; // inside the block now
        foreach (var b in FullHome ? Enumerable.Empty<Button>() : SocialButtons.Children.OfType<Button>())
        {
            if (b.Visibility != Visibility.Visible && b.Name is "InstagramButton" or "TikTokButton" && Loc.Lang != "en") continue;
            var copy = new Button { Style = (Style)FindResource("SecondaryButton"), Height = b.Height, FontSize = b.FontSize, Padding = b.Padding, Margin = new Thickness(8, 4, 0, 4),
                Content = b.Content is UIElement ce ? System.Windows.Markup.XamlReader.Parse(System.Windows.Markup.XamlWriter.Save(ce)) : b.Content }; // pills like in the header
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
    private void Telegram_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Loc.Lang == "en" ? AppConfig.TelegramEnUrl : AppConfig.TelegramUrl);
    private void Discord_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.Social.DiscordEn);
    private void YouTube_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.YouTube);
    private void Instagram_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.Social.Instagram);
    private void TikTok_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.Social.TikTok);
    private void Site_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(SiteLinks.Home); // funkylauncher.com, EN → /en/

    private void GitHub_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(AppConfig.GitHubUrl + "/tree/" + AppConfig.SourceBranch);
    private void AllNews_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => PlayService.OpenUrl(NewsService.ListUrl(NewsService.Lang));
    private void NewsSubscribe_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.TelegramRu);

    private static bool? _whatsNewFresh;

    /// <summary>"What's new" stands out — a pink frame and a "NEW" badge the first time this launcher version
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
        // (v5): no bright pink edge any more — the "NEW" badge alone marks a fresh version

        WhatsNewText.Inlines.Clear();
        var lines = Loc.T("start.whatsnew.items").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var first = true;
        var prevModlist = false;
        foreach (var raw in lines)
        {
            var line = raw.TrimStart('•', ' ');
            var modlist = line.Contains(" Nights ", StringComparison.Ordinal) && line.IndexOf(" Nights ", StringComparison.Ordinal) < 8 || line.StartsWith("GTA V Funky", StringComparison.Ordinal);
            if (!first) WhatsNewText.Inlines.Add(new System.Windows.Documents.LineBreak());
            // the modlist lines stand apart: a gap before each and after the last one (0.1.30: the next line was glued to it)
            if ((modlist || prevModlist) && !first) WhatsNewText.Inlines.Add(new System.Windows.Documents.LineBreak());
            first = false;
            prevModlist = modlist;
            WhatsNewText.Inlines.Add(new System.Windows.Documents.Run(modlist ? "🎮 " : "• ") { Foreground = (Brush)FindResource(modlist ? "Cyan" : "Pink") });
            var colon = line.IndexOf(':');
            if (colon > 0 && colon < 40)
            {
                WhatsNewText.Inlines.Add(new System.Windows.Documents.Run(line[..(colon + 1)]) { FontWeight = FontWeights.Bold, Foreground = ThemeColors.Res("WhatsNewBoldText") });
                WhatsNewText.Inlines.Add(new System.Windows.Documents.Run(line[(colon + 1)..]));
            }
            else WhatsNewText.Inlines.Add(new System.Windows.Documents.Run(line));
        }
    }
}
