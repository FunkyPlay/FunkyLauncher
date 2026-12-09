// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>Library: all FunkyPlay modlists on top, the selected one below with PLAY.</summary>
public partial class LibraryView : UserControl
{
    private readonly MainWindow _main;

    public LibraryView(MainWindow main)
    {
        InitializeComponent();
        _main = main;
        Loc.Changed += Refresh;
        Refresh();
    }

    // style v5: the grid of modlists (true) or one modlist's page
    private bool _grid = true;

    /// <summary>The library grid (the menu item).</summary>
    public void ShowGrid() { _grid = true; Refresh(); }

    /// <summary>The selected modlist's own page.</summary>
    public void ShowPage() { _grid = false; Refresh(); }

    private void Back_Click(object sender, RoutedEventArgs e) => ShowGrid();

    public void Refresh()
    {
        PageTitle.Text = Loc.T("lib.title");
        Subtitle.Text = Loc.T(AppConfig.NexusEdition ? "lib.subtitle.nexus" : "lib.subtitle");
        BackLink.Content = "‹ " + Loc.T("lib.title");
        AboutTitle.Text = Loc.Lang == "en" ? "About the modlist" : "О сборке";
        PageTitle.Visibility = Subtitle.Visibility = GridScroll.Visibility = _grid ? Visibility.Visible : Visibility.Collapsed;
        PageArea.Visibility = _grid ? Visibility.Collapsed : Visibility.Visible;
        GridCards.Children.Clear();
        if (_grid) foreach (var m in Catalog.Items) GridCards.Children.Add(BigCard(m));
        RefreshSelected();
    }

    /// <summary>Shots: the bottom of the grid (the Witcher 3 "soon" tile is the fifth).</summary>
    internal void ScrollGridToEnd() => GridScroll.ScrollToEnd();

    /// <summary>The modlist's picture; GTA V has none in the catalog — our own night-city frame (Design 01.12, Funky).
    /// The Witcher 3 "soon" tile (Funky 08.12): the cover is in the launcher, the catalog keeps "" so older launchers show no broken picture.</summary>
    private static string? BannerOf(Modlist m) =>
        !string.IsNullOrEmpty(m.Banner) ? m.Banner
        : m.Installer == "gta" ? "res:/Assets/banner-gta.jpg"
        : m.Id == "witcher3" ? "res:/Assets/banner-witcher3.jpg" : m.Banner;

    /// <summary>A big modlist card (style v5): the game picture, status plate, game title, modlist name, a line, PLAY / Install and Open.</summary>
    private Border BigCard(Modlist m)
    {
        var s = _main.Settings;
        var installed = m.IsReleased && s.IsInstalled(m);
        var stopped = m.IsReleased && !installed && s.Interrupted(m); // 0.1.27: an install that stopped — CONTINUE
        var img = Images.Load(BannerOf(m));
        var (chip, chipFg) = !m.IsReleased ? (Loc.T("lib.soon"), "Text2")
            : stopped ? (Loc.T("lib.stopped"), "Pink")
            : installed ? (Loc.T("lib.installed") + (s.InstalledVersion(m) is { Length: > 0 } v ? " · " + v : ""), "Cyan") : (m.SizeGbAt(2) > 0 ? Loc.F("lib.available", m.SizeText) : Loc.T("lib.available.nosize"), "Pink");
        if (m.Beta && m.IsReleased) chip += " · " + Loc.T("lib.beta");
        var grid = new Grid();
        grid.Children.Add(new Border { CornerRadius = new CornerRadius(30), Background = new LinearGradientBrush(Color.FromArgb(0x00, 6, 6, 9), Color.FromArgb(0xF2, 6, 6, 9), 90) { StartPoint = new Point(0, 0.25), EndPoint = new Point(0, 1) } });
        grid.Children.Add(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(26, 24, 0, 0), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 4, 12, 4),
            Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x0A, 0x0A, 0x10)), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), // Design 01.12: readable over bright lights
            Child = new TextBlock { Text = chip, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource(chipFg) },
        });
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(28, 0, 28, 26) };
        info.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = GameName(m), FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.Bold, FontSize = 40, TextWrapping = TextWrapping.NoWrap } });
        info.Children.Add(new TextBlock { Text = m.Title == m.Title.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(m.Title.ToLowerInvariant()) : m.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Cyan"), Margin = new Thickness(0, 2, 0, 6) });
        info.Children.Add(new TextBlock { Text = m.Description.ToString(), FontSize = 13.5, Foreground = (Brush)FindResource("Text2"), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var main = new Button { Content = installed ? Loc.T("home.play") : stopped ? Loc.T("lib.continue") : Loc.T("home.install"), Height = 44, Padding = new Thickness(22, 0, 22, 0), FontSize = 15, Margin = new Thickness(0, 0, 10, 0), Style = (Style)FindResource("PrimaryButton"), IsEnabled = m.IsReleased };
        main.Click += (_, _) => { if (installed) _main.PlayNow(m); else { _main.Select(m); _main.ShowSetup(); } };
        var open = new Button { Content = installed ? Loc.T("lib.open") : Loc.T("lib.more.short"), Height = 44, Padding = new Thickness(20, 0, 20, 0), FontSize = 14, Style = (Style)FindResource("SecondaryButton") };
        open.Click += (_, _) => _main.Select(m);
        row.Children.Add(main); row.Children.Add(open);
        info.Children.Add(row);
        grid.Children.Add(info);
        var card = new Border
        {
            Height = 390, Margin = new Thickness(0, 0, 18, 18), CornerRadius = new CornerRadius(30), ClipToBounds = true, BorderThickness = new Thickness(1),
            BorderBrush = m.Id == _main.Selected.Id ? new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0x3F, 0xD2)) : (Brush)FindResource("Line"),
            Background = img != null ? new ImageBrush(img) { Stretch = Stretch.UniformToFill } : new LinearGradientBrush(Color.FromRgb(0x24, 0x18, 0x2C), Color.FromRgb(0x12, 0x12, 0x1A), 60),
            Opacity = m.IsReleased ? 1 : 0.8, Cursor = Cursors.Hand, Child = grid,
        };
        card.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is not Button && (e.OriginalSource as FrameworkElement)?.TemplatedParent is not Button) _main.Select(m); };
        return card;
    }

    // 28.11 layout: the modlist page's tab ("overview" / "build" = Mods / "saves") and the tool picked in it
    private string _tab = "overview";
    private string? _tabTool;

    /// <summary>Opens a tab of the modlist page (id = a tool in it, null = the first).</summary>
    public void ShowTab(string tab, string? id = null) { _tab = tab; _tabTool = id; _grid = false; Refresh(); }

    private void RefreshTabs(bool installed, Modlist m)
    {
        var on = installed && m.Installer != "gta" && !AppConfig.NexusEdition;
        if (!on) _tab = "overview";
        LibTabsHost.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        LibTabs.Children.Clear();
        if (on)
            foreach (var (id, ru, en) in new[] { ("overview", "Обзор", "Overview"), ("build", "Моды", "Mods"), ("saves", "Сохранения", "Saves"), ("gallery", "Галерея", "Gallery") })
            {
                if (id != "overview" && Services.Build.BuildTools.Group(id).Count == 0) continue;
                var b = new Button { Content = Loc.Lang == "en" ? en : ru, Height = 36, Padding = new Thickness(20, 0, 20, 0), FontSize = 13.5,
                    Style = (Style)FindResource(_tab == id ? "SegmentActive" : "SegmentButton") }; // style v5: a segment
                var tab = id;
                b.Click += (_, _) => ShowTab(tab);
                LibTabs.Children.Add(b);
            }
        var overview = _tab == "overview";
        OverviewGrid.Visibility = overview ? Visibility.Visible : Visibility.Collapsed;
        LibToolScroll.Visibility = overview ? Visibility.Collapsed : Visibility.Visible;
        if (overview) { LibToolHost.Content = null; return; }
        UIElement? top = null;
        if (_tab == "saves") // "Back up now" right on top (also Ctrl+Alt+F9 by default)
        {
            var key = Services.Build.SaveKeys.Text(Services.Build.SaveKeys.Get("backup"));
            var now = new Button { Content = (Loc.Lang == "en" ? "Back up now" : "Бэкап сейчас") + (Services.Build.SaveKeys.Get("backup").Length > 0 ? "  ·  " + key : ""), Height = 34, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)FindResource("SecondaryButton") };
            now.Click += async (_, _) => await Services.Build.SaveKeys.BackupNowAsync();
            top = now;
        }
        // style v5 (Design 01.12, Funky "да, берём"): Mods — a list in three groups on the left, the picked part on the right
        var listLayout = _tab == "build";
        LibToolCard.Background = listLayout ? Brushes.Transparent : (Brush)FindResource("Card");
        LibToolCard.BorderThickness = new Thickness(listLayout ? 0 : 1);
        LibToolCard.Padding = listLayout ? new Thickness(0) : new Thickness(24, 20, 24, 20);
        if (listLayout) { LibToolHost.Content = ModsLayout(m); return; }
        var content = ToolsView.ToolTabs(this, _tab, _tabTool, id => { _tabTool = id; RefreshSelected(); }, top);
        if (_tab == "saves" && content is Panel p) p.Children.Add(Services.Build.PlayTime.WeekBlock()); // 28.11: the "Play time" block under Saves
        LibToolHost.Content = content;
    }

    // the Mods tab's groups (Design 01.12): "mods-window" opens the modlist's mods window
    private static readonly (string Ru, string En, string[] Ids)[] ModsGroups =
    {
        ("Моды", "Mods", new[] { "mods-window", "profiles", "ownmods", "changes" }),
        ("Место и перенос", "Space and moving", new[] { "space", "disk", "move", "move-pc" }),
        ("Игра", "Game", new[] { "gamewatch", "beforeupdate", "graphics", "gamesettings" }),
    };

    /// <summary>Style v5: the Mods tab — the list of the modlist tools in three groups (left), the picked one in a card (right).</summary>
    private FrameworkElement ModsLayout(Modlist m)
    {
        var tools = Services.Build.BuildTools.Group("build");
        var known = ModsGroups.SelectMany(g => g.Ids).ToHashSet();
        var groups = ModsGroups.Select(g => (g.Ru, g.En, Ids: g.Ids.Where(id => id == "mods-window" || tools.Any(t => t.Id == id)).ToList())).ToList();
        var rest = tools.Where(t => !known.Contains(t.Id)).Select(t => t.Id).ToList(); // a tool added later lands in the last group
        if (rest.Count > 0) groups[^1].Ids.AddRange(rest);
        var current = tools.FirstOrDefault(t => t.Id == _tabTool) ?? tools.FirstOrDefault(t => t.Id == "profiles") ?? tools.FirstOrDefault();

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var list = new StackPanel();
        foreach (var (ru, en, ids) in groups)
        {
            if (ids.Count == 0) continue;
            // 01.12 Funky (10 → A): the group title stands out — bigger, white, bold, more space above, a thin line under it
            list.Children.Add(new Border
            {
                Margin = new Thickness(12, list.Children.Count == 0 ? 0 : 22, 12, 8), Padding = new Thickness(0, 0, 0, 8),
                BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(0, 0, 0, 1),
                Child = new TextBlock { Text = Loc.Lang == "en" ? en : ru, FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 17, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("Text") },
            });
            foreach (var id in ids)
            {
                var t = tools.FirstOrDefault(x => x.Id == id);
                var title = id == "mods-window" ? (Loc.Lang == "en" ? "Modlist mods" : "Моды сборки") : t?.Title ?? id;
                var on = t != null && t == current;
                var row = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 9), Cursor = Cursors.Hand, Background = on ? (Brush)FindResource("VeilActive") : Brushes.Transparent,
                    Child = new TextBlock { Text = title + (id == "mods-window" ? "  ↗" : ""), FontSize = 14.5, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, Foreground = (Brush)FindResource(on ? "Text" : "Text2") } };
                row.MouseEnter += (_, _) => { if (!on) row.Background = (Brush)FindResource("VeilSoft"); };
                row.MouseLeave += (_, _) => { if (!on) row.Background = Brushes.Transparent; };
                var tid = id;
                row.MouseLeftButtonUp += (_, _) =>
                {
                    if (tid == "mods-window") { if (Views.ModsWindow.Show(_main, _main.Settings, m)) RefreshSelected(); return; }
                    _tabTool = tid; RefreshSelected();
                };
                list.Children.Add(row);
            }
        }
        grid.Children.Add(new Border { Style = (Style)FindResource("CardBorder"), Padding = new Thickness(14, 18, 14, 18), VerticalAlignment = VerticalAlignment.Top, Child = list });
        var box = new StackPanel();
        if (current != null)
        {
            box.Children.Add(new TextBlock { Text = current.Title, FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 22 });
            box.Children.Add(new TextBlock { Text = current.Text, FontSize = 13.5, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 14) });
            FrameworkElement el;
            try { el = current.Create(); } catch (Exception ex) { el = new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap }; }
            box.Children.Add(el);
        }
        var right = new Border { Style = (Style)FindResource("CardBorder"), Padding = new Thickness(24, 20, 24, 20), VerticalAlignment = VerticalAlignment.Top, Child = box };
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        return grid;
    }

    private void GuideButton_Click(object sender, RoutedEventArgs e) => GuideWindow.Show(_main, _main.Settings, _main.Selected);

    /// <summary>28.11 layout: the "···" menu next to PLAY — the free tools of the "menu" group.</summary>
    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MoreButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var order = new[] { "shortcut", "gamemode", "after", "hang" }; // as in Design's sample 28.11
        foreach (var t in Services.Build.BuildTools.Group("menu").OrderBy(x => Array.IndexOf(order, x.Id) is var i && i < 0 ? 99 : i))
        {
            var tool = t;
            var head = new TextBlock(); // 01.12 Funky (9): readable — the name white, the hint grey
            head.Inlines.Add(new System.Windows.Documents.Run(t.Icon + "   " + t.Title) { FontWeight = FontWeights.SemiBold });
            head.Inlines.Add(new System.Windows.Documents.Run("   " + MenuHint(t.Id)) { Foreground = (Brush)FindResource("Muted"), FontSize = 13 });
            var item = new MenuItem { Header = head };
            item.Click += (_, _) =>
            {
                if (tool.Id == "shortcut") { MakeShortcut(); return; }
                ShowToolWindow(tool);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private static string MenuHint(string id) => id switch
    {
        "shortcut" => Loc.Lang == "en" ? "to the desktop" : "на рабочий стол",
        "gamemode" => Services.Build.BuildTools.Selected is { } g && Services.Build.BuildData.Current.GameLists.TryGetValue(g.Id, out var gl) && gl.Count > 0
            ? (Loc.Lang == "en" ? $"{gl.Count} program{(gl.Count == 1 ? "" : "s")}" : $"программ: {gl.Count}") : (Loc.Lang == "en" ? "for this modlist" : "для этой сборки"),
        "after" => Services.Build.BuildData.Current.AfterGame switch
        {
            "close" => Loc.Lang == "en" ? "close the launcher" : "закрыть лаунчер",
            "sleep" => Loc.Lang == "en" ? "sleep" : "спящий режим",
            "shutdown" => Loc.Lang == "en" ? "shut down the PC" : "выключить ПК",
            _ => Loc.Lang == "en" ? "nothing" : "ничего",
        },
        "hang" => Services.Build.SaveKeys.Text(Services.Build.SaveKeys.Get("restart")) + (Loc.Lang == "en" ? " twice" : " дважды"),
        _ => "",
    };

    /// <summary>A desktop shortcut for the selected modlist with its picked own profile.</summary>
    private void MakeShortcut()
    {
        if (Services.Build.BuildTools.Selected is not { } info) return;
        var own = Services.Build.BuildData.Current.ActiveProfile.TryGetValue(info.Id, out var p) && p.Length > 0
            && System.IO.Directory.Exists(System.IO.Path.Combine(info.InstallDir, "profiles", Services.Build.Profiles.Prefix + p)) ? p : null;
        try
        {
            var lnk = Services.Build.Shortcut.Create(info, own);
            Views.ScreenToast.Message(Loc.Lang == "en" ? "Shortcut on the desktop" : "Ярлык на рабочем столе", System.IO.Path.GetFileNameWithoutExtension(lnk));
        }
        catch (Exception ex) { Views.Dialog.Show(_main, ex.Message, "Funky Launcher"); }
    }

    /// <summary>A tool's panel in a small window of its own (e.g. "After the game").</summary>
    private void ShowToolWindow(Services.Build.BuildTool t)
    {
        var box = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        box.Children.Add(new TextBlock { Text = t.Title, FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
        box.Children.Add(new TextBlock { Text = t.Text, FontSize = 13, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        try { box.Children.Add(t.Create()); } catch (Exception ex) { box.Children.Add(new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap }); }
        var w = new Window
        {
            Title = t.Title, Owner = _main, Width = 680, SizeToContent = SizeToContent.Height, MaxHeight = 760, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = (Brush)FindResource("Bg"), Foreground = (Brush)FindResource("Text"),
            Content = new ScrollViewer { Content = box, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        };
        w.ShowDialog();
        RefreshSelected();
    }

    private void RefreshSelected()
    {
        var s = _main.Settings;
        var m = _main.Selected;
        var installed = m.IsReleased && s.IsInstalled(m);
        RefreshTabs(installed, m);
        BuildLibraryHost.Children.Clear(); // 27.11: own profiles under PLAY, free
        if (installed && m.Installer != "gta") { BuildLibraryHost.Children.Add(Services.Build.Profiles.LibraryRow()); BuildLibraryHost.Children.Add(Services.Build.Changes.LibraryLine()); }
        RefreshChips(installed, m);
        RefreshGameSwitch(m);
        var img = Images.Load(BannerOf(m));
        Banner.Background = img != null
            ? new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center }
            : new LinearGradientBrush(Color.FromRgb(0x24, 0x18, 0x2C), Color.FromRgb(0x12, 0x12, 0x1A), 60);
        // Funky 24.11: the game name is big, our modlist name small (players look for the game first)
        TitleText.Text = GameName(m); // style v5: capitals only for the logo
        TagText.Text = SmallLine(m);
        Description.Text = m.Description.ToString();
        var details = m.Details?.ToString() ?? "";
        MoreLink.Text = Loc.T("lib.more");
        MoreLink.Visibility = details.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LessLink.Text = Loc.T("lib.less");
        DetailsTitle.Text = m.Title;
        DetailsText.Text = details;
        var page = AppConfig.NexusEdition ? null : SiteLinks.Modlist(m.Title);
        DetailsSite.Text = page != null ? "🌐 " + Loc.T("site.modlist") + " ↗" : "";
        DetailsSite.Visibility = page != null ? Visibility.Visible : Visibility.Collapsed;
        DetailsSite.Tag = page;
        DetailsPanel.Visibility = Visibility.Collapsed;
        var req = m.Requirements?.ToString() ?? "";
        ReqPanel.Visibility = req.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReqTitle.Text = Loc.T("lib.requirements");
        ReqText.Text = req;
        var sims = m.Game.Contains("Sims", StringComparison.OrdinalIgnoreCase);
        DownloadHint.Text = sims ? Loc.T("check.download.cf") : Loc.T("home.v5.premium");
        DownloadHint.Visibility = m.IsReleased && !installed && m.Installer != "gta" && !AppConfig.NexusEdition ? Visibility.Visible : Visibility.Collapsed;
        Sub.Text = !m.IsReleased ? Loc.F("home.sub.soon", m.Author)
            : installed ? Loc.F("home.sub.installed", m.Author, m.Version, s.InstallDir(m))
            : Loc.F("home.sub.notinstalled", m.Author, m.Version);
        MainButton.Content = installed ? Loc.T("home.play") : !m.IsReleased ? Loc.T("lib.soon") : s.Interrupted(m) ? Loc.T("lib.continue") : Loc.T("home.install");
        MainButton.IsEnabled = m.IsReleased;
        // 01.12 Funky (12 → A): an icon + a coloured edge — folder yellow, MO2 cyan, report pink
        Tint(FolderButton, "", Loc.T("home.folder"), "#FFD166");
        Tint(Mo2Button, "", Loc.T("home.mo2"), "#7AE8FF");
        FolderButton.IsEnabled = Mo2Button.IsEnabled = installed;
        FolderButton.Visibility = Mo2Button.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.Visibility = installed && m.Installer != "gta" && Services.Build.BuildTools.Group("menu").Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.ToolTip = Loc.Lang == "en" ? "More: a desktop shortcut, game mode+, after the game, game hung" : "Ещё: ярлык, игровой режим+, после игры, зависла игра";
        GuideButton.Content = Loc.Lang == "en" ? "How to play" : "Инструкция";
        GuideButton.ToolTip = Loc.Lang == "en" ? "Keys, menus and settings of the mods" : "Клавиши, меню и настройки модов";
        GuideButton.Visibility = installed && GuideWindow.Entries(s, m).Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusTitle.Text = installed ? Loc.T("home.ready") : Loc.T("home.notready");
        var update = s.NeedsUpdate(m);
        SetupButton.Content = update ? Loc.F("lib.update", m.Version) : Loc.T("lib.setup");
        SetupButton.IsEnabled = m.IsReleased;
        PlaceSetupButton(update);
        if (installed) Sub.Text = Loc.F("home.sub.installed", m.Author, s.InstalledVersion(m) ?? m.Version, s.InstallDir(m));

        CleanGameButton.Content = Loc.T("loaders.clean");
        CleanGameButton.Visibility = GameLoaders.Placed(m) ? Visibility.Visible : Visibility.Collapsed;
        ShaderCacheButton.Content = Loc.T("shader.reset");
        ShaderCacheButton.Visibility = installed && ShaderCache.Has(m) ? Visibility.Visible : Visibility.Collapsed;

        var prev = s.PreviousOf(m);
        // 01.12 Funky (11 → A): no backup copy — no link; the link opens "Back to the previous version" and "Delete the old copy (frees N GB)"
        OtherVersionsLink.Visibility = prev != null ? Visibility.Visible : Visibility.Collapsed;
        OtherVersionsLink.Content = Loc.T(OtherVersionsPanel.Visibility == Visibility.Visible ? "lib.versions.hide" : "lib.versions.other");
        if (prev == null) OtherVersionsPanel.Visibility = Visibility.Collapsed;
        else
        {
            RollbackButton.Content = Loc.F("lib.rollback.prev", prev.Version);
            DeleteOldButton.Content = Loc.T("lib.deleteold.copy");
            DeleteOldButton.Visibility = prev.InPlace ? Visibility.Collapsed : Visibility.Visible;
            var dir = prev.Dir;
            _ = Task.Run(() => { try { return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { return 0L; } })
                .ContinueWith(t => Dispatcher.BeginInvoke(() =>
                {
                    if (t.Result > 0 && s.PreviousOf(m)?.Dir == dir) DeleteOldButton.Content = Loc.F("lib.deleteold.size", Math.Round(t.Result / 1073741824.0, 1));
                }));
        }

        ShowFlawLine(m, installed);
        StatusList.Children.Clear();
        if (m.IsReleased)
        {
            AddStatus(installed, installed ? s.InstallDir(m) : s.FoundUnknown(m) ? Loc.F("lib.found", s.InstallDir(m)) : s.Interrupted(m) ? Loc.T("lib.resume") : Loc.T("home.notready"));
            AddStatus(WabbajackService.IsNexusLoggedIn, WabbajackService.IsNexusLoggedIn ? Loc.T("check.nexus.ok") : Loc.T("check.nexus.no"));
            if (update) AddStatus(false, Loc.F("lib.update.available", m.Version));
            if (prev != null) AddStatus(true, Loc.F("lib.previous", prev.Version));
            if (installed && BackupService.Supported(m)) AddBackupStatus(m);
            if (installed) AddAddonStatus(m);
            if (installed && m.RequiredTools is { Count: > 0 }) _ = AddToolStatusAsync(m);
        }
        if (!_watching) PlayMessage.Text = "";
    }

    private bool _watching;

    private void AddStatus(bool ok, string text) =>
        StatusList.Children.Add(new TextBlock
        {
            Text = (ok ? "✓  " : "•  ") + text,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6),
            Foreground = ok ? new SolidColorBrush(Color.FromRgb(0xC9, 0xC9, 0xD6)) : (Brush)FindResource("Pink"),
        });

    /// <summary>"Save backup: today 21:40 · open" — a click opens Tools.</summary>
    private void AddBackupStatus(Modlist m)
    {
        BackupInfo? last = null;
        try { last = BackupService.Latest(_main.Settings, m); } catch { /* unreadable backup folder */ }
        var line = new TextBlock
        {
            Text = (last != null ? "✓  " : "•  ") + (last != null ? Loc.F("lib.backup.last", ToolsView.When(last.Date)) : Loc.T("lib.backup.none")),
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6),
            Foreground = (Brush)FindResource("Cyan"),
            Cursor = Cursors.Hand,
        };
        line.MouseLeftButtonUp += (_, _) => _main.ShowTools();
        StatusList.Children.Add(line);
    }

    /// <summary>"Report a flaw" (0.1.15, free): a button next to MO2 and one grey line under the row (design 20.11).</summary>
    private void ShowFlawLine(Modlist m, bool installed)
    {
        FlawButton.Visibility = FlawLine.Visibility = installed && !AppConfig.NexusEdition ? Visibility.Visible : Visibility.Collapsed;
        Tint(FlawButton, "", Loc.T("flaw.button"), "#FF3FD2");
        FlawLine.Text = Loc.T("flaw.call") + " " + Loc.T("flaw.call.mod");
    }

    private void FlawButton_Click(object sender, RoutedEventArgs e) =>
        FlawWindow.Open(Window.GetWindow(this), _main.Settings, _main.Selected);

    /// <summary>0.1.16: "REDmod installed" / "REDmod is not installed" in the ready list (the game is looked up first).</summary>
    private async Task AddToolStatusAsync(Modlist m)
    {
        GameInfo? game = null;
        try { game = await SystemCheck.FindGameAsync(m, CancellationToken.None); } catch { }
        if (game == null || _main.Selected.Id != m.Id) return;
        var missing = SystemCheck.MissingTools(m, game.Path);
        foreach (var t in m.RequiredTools!)
            AddStatus(!missing.Contains(t), missing.Contains(t) ? Loc.F("check.tool.no", t.Name) + ": " + SystemCheck.ToolHint(t) : Loc.F("check.tool.ok", t.Name));
    }

    /// <summary>"18+ add-on · off" — one neutral line; a click opens the add-on window (age confirmation first).</summary>
    private void AddAddonStatus(Modlist m)
    {
        var a = Addons.Adult(m.Id);
        if (a == null) return;
        var s = _main.Settings;
        var on = AddonService.Prefs(s, a).On;
        var reapply = AddonService.NeedsReapply(s, m, a);
        var box = new StackPanel { Margin = new Thickness(0, 6, 0, 6), Cursor = Cursors.Hand };
        box.Children.Add(new TextBlock
        {
            Text = (on && !reapply ? "✓  " : "•  ") + Loc.T(reapply ? "addon.line.reapply" : on ? "addon.line.on" : "addon.line.off"),
            FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
            Foreground = reapply ? (Brush)FindResource("Pink") : (Brush)FindResource("Cyan"),
        });
        if (!on)
            box.Children.Add(new TextBlock { Text = Loc.F("addon.about", m.Title), FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        box.MouseLeftButtonUp += (_, _) =>
        {
            new AddonWindow(s, m, a) { Owner = _main }.ShowDialog();
            RefreshSelected();
        };
        StatusList.Children.Add(box);
    }

    /// <summary>Funky 24.11: a new modlist version → "Update to X" is pink and the first of the buttons;
    /// otherwise "Setup and check" stays a plain button at the bottom.</summary>
    private void DetailsSite_Click(object sender, MouseButtonEventArgs e)
    {
        if (DetailsSite.Tag is string url) try { PlayService.OpenUrl(url); } catch { }
    }

    private static void Tint(Button b, string glyph, string text, string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Foreground = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) });
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        b.Content = row;
        b.BorderBrush = new SolidColorBrush(Color.FromArgb(0xB3, c.R, c.G, c.B));
        b.Background = new SolidColorBrush(Color.FromArgb(0x12, c.R, c.G, c.B)); // r2_buttons: a barely visible fill
    }

    /// <summary>For the shots: the "Other versions" list open.</summary>
    public void OpenOtherVersions()
    {
        if (OtherVersionsLink.Visibility != Visibility.Visible) return;
        OtherVersionsPanel.Visibility = Visibility.Visible;
        OtherVersionsLink.Content = Loc.T("lib.versions.hide");
    }

    private void OtherVersions_Click(object sender, RoutedEventArgs e)
    {
        OtherVersionsPanel.Visibility = OtherVersionsPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        OtherVersionsLink.Content = Loc.T(OtherVersionsPanel.Visibility == Visibility.Visible ? "lib.versions.hide" : "lib.versions.other");
    }

    private void PlaceSetupButton(bool update)
    {
        // style v5 + 01.12 Funky (11 → A): "Update to X" is the one bright button; otherwise "Setup / check" stays grey
        SetupButton.Style = (Style)FindResource(update ? "MainButton" : "SecondaryButton");
        SetupButton.Height = update ? 52 : 44;
        if (SetupButton.Parent is not DockPanel dock) return;
        dock.Children.Remove(SetupButton);
        if (update)
        {
            dock.Children.Insert(dock.Children.IndexOf(RollbackButton) + 1, SetupButton);
            SetupButton.Style = (Style)FindResource("PrimaryButton");
            SetupButton.FontSize = 15;
            SetupButton.Margin = new Thickness(0, 0, 0, 8);
        }
        else
        {
            dock.Children.Insert(0, SetupButton);
            SetupButton.Style = (Style)FindResource("SecondaryButton");
            SetupButton.ClearValue(Control.FontSizeProperty);
            SetupButton.Margin = new Thickness(0);
        }
        SetupButton.Height = 42;
    }

    /// <summary>Game name as players know it: the part of the tag before " · " ("Cyberpunk 2077"), else the catalog game.</summary>
    private static string GameName(Modlist m)
    {
        var t = m.Tag.ToString();
        var i = t.IndexOf(" · ", StringComparison.Ordinal);
        return i > 0 ? t[..i] : m.Game;
    }

    /// <summary>Small line under the game: our modlist name + the rest of the tag ("Neon Nights · 2.5 + Phantom Liberty").</summary>
    private static string SmallLine(Modlist m)
    {
        var title = m.Title.Length > 0 && m.Title == m.Title.ToUpperInvariant()
            ? string.Join(' ', m.Title.ToLowerInvariant().Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w))
            : m.Title;
        var t = m.Tag.ToString();
        var i = t.IndexOf(" · ", StringComparison.Ordinal);
        return i > 0 ? title + " · " + t[(i + 3)..] : title;
    }

    /// <summary>Style v5: the game switch on the page header — a plate per modlist, the open one highlighted.</summary>
    private void RefreshGameSwitch(Modlist current)
    {
        GameSwitch.Children.Clear();
        foreach (var m in Catalog.Items)
        {
            var on = m.Id == current.Id;
            var name = GameName(m);
            if (name.StartsWith("Grand Theft Auto V", StringComparison.OrdinalIgnoreCase)) name = "GTA V";
            var b = new Button { Content = name, Height = 34, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0), FontSize = 13,
                // 08.12 (main): the open game's plate dark too, a lighter plum than the others; a white veil was unreadable over a bright cover (The Witcher 3)
                Style = (Style)FindResource(on ? "SegmentActive" : "SegmentButton"), Background = on ? new SolidColorBrush(Color.FromArgb(0xE6, 0x3A, 0x2C, 0x46)) : new SolidColorBrush(Color.FromArgb(0x99, 0x0A, 0x0A, 0x10)) };
            var ml = m;
            b.Click += (_, _) => _main.Select(ml);
            GameSwitch.Children.Add(b);
        }
    }

    /// <summary>Style v5 plates under the title: played, version, last start (an installed MO2 modlist).</summary>
    private void RefreshChips(bool installed, Modlist m)
    {
        Chips.Children.Clear();
        if (!installed || m.Installer == "gta") { Chips.Visibility = Visibility.Collapsed; return; }
        Chips.Visibility = Visibility.Visible;
        void Chip(string label, string value)
        {
            var t = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold };
            t.Inlines.Add(new System.Windows.Documents.Run(label + " "));
            t.Inlines.Add(new System.Windows.Documents.Run(value) { Foreground = (Brush)FindResource("Cyan") });
            Chips.Children.Add(new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 6),
                Background = new SolidColorBrush(Color.FromArgb(0x99, 0x0A, 0x0A, 0x10)), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), Child = t });
        }
        var (played, last) = Services.Build.PlayTime.Summary(m.Id);
        if (!AppConfig.NexusEdition && played > TimeSpan.Zero) Chip(Loc.T("lib.chip.played"), Services.Build.PlayTime.Short(played));
        Chip(Loc.T("lib.chip.version"), _main.Settings.InstalledVersion(m) ?? m.Version);
        if (!AppConfig.NexusEdition && last is DateTime l) Chip(Loc.T("lib.chip.last"), Services.Build.PlayTime.Ago(l));
    }

    /// <summary>PLAY from outside the page (a desktop shortcut, the tray); profile = an own profile folder the shortcut asked for.</summary>
    public void Play(string? profile = null)
    {
        _askedProfile = profile;
        MainButton_Click(this, new RoutedEventArgs());
    }

    private string? _askedProfile;

    /// <summary>The game started from this page is still running.</summary>
    public bool Playing => _watching;


    private async void MainButton_Click(object sender, RoutedEventArgs e)
    {
        var m = _main.Selected;
        var s = _main.Settings;
        var asked = Services.Build.Shortcut.Checked(s, m, _askedProfile); // a shortcut "straight into the game" with its own profile
        _askedProfile = null;
        var profile = asked ?? Services.Build.Profiles.PlayProfile(s, m); // the player's own profile (Tools → Modlist)
        // 0.1.23: GTA V has no MO2 — its own page installs, plays and restores
        if (m.Installer == "gta") { Views.GtaWindow.Show(_main, s, m); Refresh(); return; }
        if (!s.IsInstalled(m)) { _main.ShowSetup(); return; }
        if (_watching) return;
        MainButton.IsEnabled = false;
        try
        {
            // 1) the game was updated by Steam / Epic / GOG → mods may break
            PlayMessage.Text = Loc.T("play.checking");
            var game = await SystemCheck.FindGameAsync(m, CancellationToken.None);
            if (game != null && !LaunchWatcher.SameGameVersion(game.Version, m.GameVersion))
            {
                var answer = Views.Dialog.Show(_main, Loc.F("play.version.text", m.Game, game.Version, m.Title, m.GameVersion),
                    Loc.T("play.version.title"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                if (answer != MessageBoxResult.Yes) { PlayMessage.Text = ""; return; }
            }

            // 1-) 0.1.16: a required game tool (REDmod) is missing → the modlist won't start
            if (game != null && SystemCheck.MissingTools(m, game.Path).FirstOrDefault() is { } tool
                && Views.Dialog.Show(_main, Loc.F("play.tool.text", tool.Name, m.Title) + "\n\n" + SystemCheck.ToolHint(tool),
                    Loc.F("check.tool.no", tool.Name), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            { PlayMessage.Text = ""; return; }

            // 1-) 0.1.18: "Run as administrator" on the game exe → MO2 error 740, the game never starts (support #142)
            if (game != null && !AdminFlagOk(m, game.Path)) { PlayMessage.Text = ""; return; }

            // 1-) 06.12 (support #452): the game moved to another drive → MO2 must start it from the new folder
            if (game != null)
            {
                var dir = s.InstallDir(m);
                await Task.Run(() => Mo2Profile.FixMovedGame(dir, m, game.Path));
            }

            // 1a) our fixes made on this PC (broken meshes): also for modlists installed by an older launcher
            await Task.Run(() => { try { Mo2Profile.EnsureFixes(s, m); } catch { } });

            // 1b) loaders (CET, RED4ext, redscript…) must be in the game folder itself: MO2 can't provide them
            if (GameLoaders.Has(m))
            {
                if (game == null) { PlayMessage.Text = Loc.T("loaders.nogame"); return; }
                PlayMessage.Text = Loc.T("loaders.working");
                var conflicts = await Task.Run(() => GameLoaders.Conflicts(s, m, game.Path));
                var replace = conflicts.Count > 0 && Views.Dialog.Show(_main,
                    Loc.F("loaders.conflict", game.Path, string.Join("\n", conflicts.Select(c => "• " + c.Path))),
                    m.Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) == MessageBoxResult.Yes;
                try
                {
                    List<string> restored = new();
                    var missing = await Task.Run(() => GameLoaders.Ensure(s, m, game.Path, replace, out restored));
                    if (restored.Count > 0) // 01.12: an antivirus probably took them — they are back from the archives
                        Views.ScreenToast.Message(Loc.T("loaders.restored.title"), Loc.F("loaders.restored", string.Join(", ", restored.Select(System.IO.Path.GetFileName))));
                    if (missing.Count > 0)
                        Views.Dialog.Show(_main, Loc.F("loaders.missing", string.Join("\n", missing.Select(x => "• " + x))),
                            m.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                catch (UnauthorizedAccessException) { PlayMessage.Text = Loc.F("loaders.denied", game.Path); return; }
                catch (IOException ex) { PlayMessage.Text = Loc.F("loaders.error", ex.Message); return; }
                CleanGameButton.Visibility = GameLoaders.Placed(m) ? Visibility.Visible : Visibility.Collapsed;
            }

            // 1c) 0.1.21: mods put into the game folder by hand load together with the modlist (support #176).
            // Only a warning, shown again only when the list changes; the launcher touches nothing there.
            if (game != null)
            {
                var foreign = await Task.Run(() => GameLoaders.ForeignMods(m, game.Path));
                var seen = string.Join("|", foreign);
                s.ForeignModsSeen.TryGetValue(m.Id, out var last);
                // 0.1.23: always in the log (support could not tell whether the player had seen the warning)
                if (foreign.Count > 0)
                    AppLog.Write($"foreign mods in the game folder ({foreign.Count}, warning {(seen != last ? "shown" : "already seen")}): "
                                 + string.Join("; ", foreign.Take(30)));
                if (foreign.Count > 0 && seen != last)
                {
                    var shown = string.Join("\n", foreign.Take(12).Select(x => "• " + x)) + (foreign.Count > 12 ? "\n• …" : "");
                    var go = Views.Dialog.Show(_main, Loc.F("foreign.text", game.Path, shown), m.Title,
                        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.Yes) == MessageBoxResult.Yes;
                    s.ForeignModsSeen[m.Id] = seen;
                    s.Save();
                    if (!go) { PlayMessage.Text = ""; return; }
                }
                else if (foreign.Count == 0 && last != null) { s.ForeignModsSeen.Remove(m.Id); s.Save(); }
            }

            // 2) save backup (never blocks the game: a failed backup is only reported)
            string? backupNote = null;
            if (s.AutoBackup && BackupService.Supported(m) && !BackupService.GameRunning(m))
            {
                PlayMessage.Text = Loc.T("backup.working");
                try { await BackupService.CreateAsync(s, m, BackupKind.Auto, CancellationToken.None); }
                catch (Exception ex) { backupNote = Loc.F("backup.play.skip", ex.Message); }
            }

            Services.Build.BuildTools.RaiseGameStarting(s, m); // 27.11: free modlist tools (space check, own mods…)

            // 3) game mode (if the player turned it on for PLAY): close the picked programs before the game
            var gameModeByUs = false;
            if (s.GameOnPlay && !GameMode.IsActive && !AppConfig.NexusEdition) // no game mode in the Nexus version
            {
                PlayMessage.Text = Loc.T("game.play.on");
                try { await Task.Run(() => GameMode.Enable(ToolsView.GameOptions(s, byPlay: true))); gameModeByUs = true; }
                catch { /* never blocks the game */ }
                _main.RefreshToolsDot();
            }

            // 4) start and watch
            Services.LaunchLog.Pressed(s, m, profile); // 01.12: the launch log
            var mo2Process = PlayService.Play(s, m, profile);
            PlayMessage.Text = backupNote == null ? Loc.T("play.watch") : backupNote + "\n" + Loc.T("play.watch");
            _watching = true;
            LaunchReport report;
            try
            {
                report = await LaunchWatcher.WatchAsync(s, m, CancellationToken.None,
                    pid => Dispatcher.Invoke(() => Services.Build.BuildTools.RaiseGameStarted(s, m, pid)), mo2Process); // 28.11: free save tools; 01.12: MO2's answer in the log
            }
            finally
            {
                // the game has exited (or the watch failed): give the programs back
                if (gameModeByUs) { try { await Task.Run(GameMode.Disable); } catch { } _main.RefreshToolsDot(); }
            }
            _watching = false;
            PlayMessage.Text = "";
            var ours = Services.Build.BuildTools.ExpectedExit; // "Game hung" ended it: no crash window
            Services.Build.BuildTools.ExpectedExit = false;
            Services.Build.BuildTools.RaiseGameExited(s, m, report); // 28.11: free save tools (after the game)
            if (report.Result != LaunchResult.Ok && !ours) await HandleProblemAsync(m, report);
        }
        catch (Exception ex)
        {
            _watching = false;
            PlayMessage.Text = Loc.F("home.play.error", ex.Message);
        }
        finally
        {
            MainButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// The game exe has "Run as administrator": offer to remove the flag. True = go on (no flag, or it was removed);
    /// false = stop (the player said no, or it is still there — then the manual steps are shown).
    /// </summary>
    private bool AdminFlagOk(Modlist m, string gamePath)
    {
        if (AdminFlag.Check(m, gamePath) is not { } flag) return true;
        if (Views.Dialog.Show(_main, Loc.F("admin.flag.text", m.GameExe), Loc.F("admin.flag.title", m.GameExe),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.Yes) != MessageBoxResult.Yes)
            return false;
        if (AdminFlag.Remove(flag) is not { } err) return true;
        Views.Dialog.Show(_main, err + "\n\n" + AdminFlag.Steps(flag), Loc.F("admin.flag.title", m.GameExe), MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private async Task HandleProblemAsync(Modlist m, LaunchReport report)
    {
        // the game never started: the flag may have been set after PLAY's check (or the game was not found then)
        if (report.Result == LaunchResult.NotStarted)
        {
            try
            {
                var game = await SystemCheck.FindGameAsync(m, CancellationToken.None);
                if (game != null && AdminFlag.Check(m, game.Path) != null) { if (AdminFlagOk(m, game.Path)) PlayMessage.Text = Loc.T("admin.flag.done"); return; }
            }
            catch { /* fall back to the usual window */ }
        }
        var win = new LaunchProblemWindow(report, _main.Settings.PreviousOf(m)) { Owner = _main };
        win.ShowDialog();
        switch (win.Choice)
        {
            case ProblemChoice.Repair:
                _main.ShowSetup(startVerify: true);
                break;
            case ProblemChoice.Rollback:
                Rollback(m, ask: false);
                break;
            case ProblemChoice.Report:
                try
                {
                    var file = await ReportService.CreateAsync(_main.Settings, m, CancellationToken.None);
                    PlayMessage.Text = Loc.F(AppConfig.NexusEdition ? "start.report.done.nexus" : "start.report.done", Path.GetFileName(file));
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
                    PlayService.OpenSupportChat(Loc.F("report.send.text", Path.GetFileName(file)), _main.Settings, m, file);
                }
                catch (Exception ex) { PlayMessage.Text = Loc.F("start.report.error", ex.Message); }
                break;
        }
    }

    private void Rollback(Modlist m, bool ask)
    {
        var s = _main.Settings;
        var prev = s.PreviousOf(m);
        if (prev == null) return;
        if (prev.InPlace)
        {
            // 0.1.19: the modlist updated in place — the kept mods and profile come back, nothing is downloaded
            if (ask && Views.Dialog.Show(_main, Loc.F("lib.rollback.inplace", prev.Version, s.InstalledVersion(m) ?? ""),
                    Loc.T("lib.rollback.title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { ModlistRollback.Swap(s, m); }
            catch (Exception ex) { PlayMessage.Text = ex.Message; return; }
            Refresh();
            PlayMessage.Text = Loc.F("lib.rollback.done", s.InstalledVersion(m) ?? "");
            return;
        }
        if (ask && Views.Dialog.Show(_main, Loc.F("lib.rollback.confirm", prev.Version, prev.Dir, s.InstalledVersion(m) ?? ""),
                Loc.T("lib.rollback.title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        s.SwapWithPrevious(m);
        Refresh();
        PlayMessage.Text = Loc.F("lib.rollback.done", s.InstalledVersion(m) ?? "");
    }

    private void Rollback_Click(object sender, RoutedEventArgs e) => Rollback(_main.Selected, ask: true);

    /// <summary>Takes the loaders the launcher put into the game folder back out.</summary>
    private void CleanGame_Click(object sender, RoutedEventArgs e)
    {
        var m = _main.Selected;
        if (_watching) { PlayMessage.Text = Loc.T("loaders.clean.running"); return; }
        if (Views.Dialog.Show(_main, Loc.T("loaders.clean.confirm"), Loc.T("loaders.clean"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            var kept = GameLoaders.Clean(m);
            RefreshSelected();
            PlayMessage.Text = kept.Count == 0 ? Loc.T("loaders.clean.done")
                : Loc.F("loaders.clean.kept", string.Join(", ", kept));
        }
        catch (Exception ex) { RefreshSelected(); PlayMessage.Text = Loc.F("loaders.error", ex.Message); }
    }

    private async void ShaderCache_Click(object sender, RoutedEventArgs e)
    {
        var m = _main.Selected;
        if (_watching || ShaderCache.GameRunning(m)) { PlayMessage.Text = Loc.T("shader.running"); return; }
        if (Views.Dialog.Show(_main, Loc.T("shader.confirm"), Loc.T("shader.reset"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        ShaderCacheButton.IsEnabled = false;
        try
        {
            var game = await SystemCheck.FindGameAsync(m, CancellationToken.None);
            var (files, bytes, skipped) = await Task.Run(() => ShaderCache.Reset(m, game?.Path));
            PlayMessage.Text = files == 0 && skipped == 0 ? Loc.T("shader.empty")
                : Loc.F("shader.done", files, Math.Round(bytes / 1048576.0)) + (skipped > 0 ? " " + Loc.F("shader.skipped", skipped) : "");
        }
        catch (Exception ex) { PlayMessage.Text = ex.Message; }
        finally { ShaderCacheButton.IsEnabled = true; }
    }

    private async void DeleteOld_Click(object sender, RoutedEventArgs e)
    {
        var m = _main.Selected;
        var s = _main.Settings;
        var prev = s.PreviousOf(m);
        if (prev == null) return;
        // never delete the current install or something like "C:\"
        var target = Path.GetFullPath(prev.Dir).TrimEnd('\\');
        if (string.Equals(target, Path.GetFullPath(s.InstallDir(m)).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
            || Path.GetPathRoot(target)?.TrimEnd('\\') == target) return;
        if (Views.Dialog.Show(_main, Loc.F("lib.deleteold.confirm", prev.Version, prev.Dir), Loc.T("lib.deleteold"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (prev.InPlace)
        {
            try { await Task.Run(() => ModlistRollback.Forget(s, m)); PlayMessage.Text = Loc.T("lib.deleted"); }
            catch (Exception ex) { PlayMessage.Text = Loc.F("lib.delete.error", ex.Message); }
            Refresh();
            return;
        }
        DeleteOldButton.IsEnabled = RollbackButton.IsEnabled = false;
        PlayMessage.Text = Loc.T("lib.deleting");
        var keep = Path.GetFullPath(s.DownloadsDir(m)).TrimEnd('\\');
        try
        {
            await Task.Run(() => DeleteExcept(prev.Dir, keep));
            s.Previous.Remove(m.Id);
            s.Save();
            PlayMessage.Text = Loc.T("lib.deleted");
        }
        catch (Exception ex)
        {
            PlayMessage.Text = Loc.F("lib.delete.error", ex.Message);
        }
        DeleteOldButton.IsEnabled = RollbackButton.IsEnabled = true;
        var msg = PlayMessage.Text;
        Refresh();
        PlayMessage.Text = msg;
    }

    /// <summary>Deletes an old install folder but never the mod archives folder (it may live inside it).</summary>
    private static void DeleteExcept(string dir, string keep)
    {
        foreach (var f in Directory.EnumerateFiles(dir)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
        foreach (var d in Directory.EnumerateDirectories(dir))
        {
            var full = Path.GetFullPath(d).TrimEnd('\\');
            if (string.Equals(full, keep, StringComparison.OrdinalIgnoreCase)) continue;
            if (keep.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)) { DeleteExcept(d, keep); continue; }
            foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(d, true);
        }
        if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
    }

    /// <summary>Opens the "More" panel (used by --shots).</summary>
    public void ShowDetails() { if (MoreLink.Visibility == Visibility.Visible) DetailsPanel.Visibility = Visibility.Visible; }

    private void Details_Toggle(object sender, MouseButtonEventArgs e) =>
        DetailsPanel.Visibility = DetailsPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void Setup_Click(object sender, RoutedEventArgs e) => _main.ShowSetup();
    private void FolderButton_Click(object sender, RoutedEventArgs e) => PlayService.OpenFolder(_main.Settings.InstallDir(_main.Selected));
    private void Mo2Button_Click(object sender, RoutedEventArgs e)
    {
        try { PlayService.OpenMo2(_main.Settings, _main.Selected); } catch (Exception ex) { PlayMessage.Text = Loc.F("home.play.error", ex.Message); }
    }
}
