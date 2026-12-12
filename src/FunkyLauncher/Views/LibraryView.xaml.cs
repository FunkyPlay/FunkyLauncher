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
    public void ShowPage() { _grid = false; Refresh(); PageArea.ScrollToTop(); } // Advisor 13.12: a page opens at its top, not where the last one was left

    private void Back_Click(object sender, RoutedEventArgs e) => ShowGrid();

    public void Refresh()
    {
        PageTitle.Text = Loc.T("lib.title");
        Subtitle.Text = Loc.T(AppConfig.NexusEdition ? "lib.subtitle.nexus" : "lib.subtitle");
        BackLink.Content = "‹ " + Loc.T("lib.title");
        AboutTitle.Text = Loc.T("lib.about").ToUpperInvariant();
        PageTitle.Visibility = Subtitle.Visibility = GridScroll.Visibility = _grid ? Visibility.Visible : Visibility.Collapsed;
        PageArea.Visibility = _grid ? Visibility.Collapsed : Visibility.Visible;
        GridCards.Children.Clear();
        if (_grid) foreach (var m in Catalog.Tiles) GridCards.Children.Add(BigCard(Variants.Resolve(_main.Settings, m))); // one tile per modlist, its variant inside
        RefreshSelected();
    }

    /// <summary>Shots: the bottom of the grid (the Witcher 3 "soon" tile is the fifth).</summary>
    internal void ScrollGridToEnd() => GridScroll.ScrollToEnd();

    /// <summary>The modlist's picture; GTA V has none in the catalog — our own night-city frame (Design 01.12, Funky).
    /// The Witcher 3 "soon" tile (Funky 08.12): the cover is in the launcher, the catalog keeps "" so older launchers show no broken picture.</summary>
    private static string? BannerOf(Modlist m) =>
        !string.IsNullOrEmpty(m.Banner) ? m.Banner
        : m.Installer == "gta" ? "res:/Assets/banner-gta.jpg"
        : m.Banner /* Design 11.12: no official Witcher 3 art (own frames only); no own frame yet, so the no-picture gradient */;

    /// <summary>A big modlist card (style v5, iOS look 11.12): the game picture, the badge, game title, modlist name, a line,
    /// Play / Install and More.</summary>
    private Border BigCard(Modlist m)
    {
        var s = _main.Settings;
        var installed = m.IsReleased && s.IsInstalled(m);
        var stopped = m.IsReleased && !installed && s.Interrupted(m); // 0.1.27: an install that stopped — CONTINUE
        var img = Images.Load(BannerOf(m) == "res:/Assets/banner.jpg" ? "res:/Assets/tile-cyberpunk.jpg" : BannerOf(m)); // Advisor 12.12: the same Cyberpunk frame as the Home tile
        // Advisor 11.12 (accepted): "Not installed" instead of "Available"
        var (chip, chipFg) = !m.IsReleased ? (Loc.T("lib.soon"), "BadgeNotInstalled")
            : stopped ? (Loc.T("lib.stopped"), "BadgeBeta")
            : installed ? (Loc.T("lib.installed") + (s.InstalledVersion(m) is { Length: > 0 } v ? " · " + v : ""), "BadgeInstalled")
            : (m.SizeGbAt(2) > 0 ? Loc.F("lib.notinstalled.size", m.SizeText) : Loc.T("lib.notinstalled"), "BadgeNotInstalled");
        if (!stopped && HomeView.InstalledChip(s, m) is { Text.Length: > 0 } oc) (chip, chipFg) = oc;
        var grid = new Grid();
        grid.Children.Add(new Border { CornerRadius = new CornerRadius(19),
            Background = new LinearGradientBrush(Color.FromArgb(0, 7, 7, 13), Color.FromArgb(0xD9, 7, 7, 13), 90) { StartPoint = new Point(0, 0.3), EndPoint = new Point(0, 1) } });
        var badges = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16, 16, 0, 0) };
        badges.Children.Add(new Border { Style = (Style)FindResource("TileBadge"), Padding = new Thickness(10, 4, 10, 4),
            Child = new TextBlock { Text = chip, FontSize = 11, Foreground = (Brush)FindResource(chipFg) } });
        if (Variants.Has(m)) HomeView.AddVariantPills(badges, m, 11); // Main 13.12: both variants, always
        else if (m.Beta && m.IsReleased) badges.Children.Add(HomeView.BetaTag(11)); // Funky 12.12: the beta stands out
        grid.Children.Add(badges);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(22, 0, 22, 20) };
        info.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = GameName(m), FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 32, TextWrapping = TextWrapping.NoWrap } });
        // Funky 12.12: the game version changed and another variant fits it: said on the tile, in pink
        var switchTo = Variants.SwitchTo(_main.Settings, m);
        info.Children.Add(new TextBlock { Text = switchTo != null ? Variants.TileLine(switchTo) : Variants.Has(m) ? Variants.TileSub(m) : m.Installer == "gta" ? Loc.T("lib.gta.sub") : m.Title == m.Title.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(m.Title.ToLowerInvariant()) : m.Title, FontSize = 13,
            FontWeight = switchTo != null ? FontWeights.SemiBold : FontWeights.Normal, Foreground = (Brush)FindResource(switchTo != null ? "Pink" : "Link"), Margin = new Thickness(0, 1, 0, 5) });
        info.Children.Add(new TextBlock { Text = m.Description.ToString(), FontSize = 12, FontWeight = FontWeights.Light, Foreground = (Brush)FindResource("Text2"), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 13, 0, 0) };
        var main = new Button { Content = installed ? Loc.T("home.play") : stopped ? Loc.T("lib.continue") : Loc.T("home.install"), Margin = new Thickness(0, 0, 8, 0), Style = (Style)FindResource("PrimaryButton"), IsEnabled = m.IsReleased };
        main.Click += (_, _) => { if (installed) _main.PlayNow(m); else { _main.Select(m); _main.ShowSetup(); } };
        var open = new Button { Content = installed ? Loc.T("lib.open") : Loc.T("lib.more.short"), Style = (Style)FindResource("SecondaryButton") };
        open.Click += (_, _) => _main.Select(m);
        row.Children.Add(main); row.Children.Add(open);
        info.Children.Add(row);
        grid.Children.Add(info);
        if (img == null && !m.IsReleased) grid.Children.Insert(0, NoPicture.SoonLabel());
        var card = new Border
        {
            Height = 330, Margin = new Thickness(0, 0, 16, 16), CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(1),
            BorderBrush = m.Id == _main.Selected.Id ? ThemeColors.Res("SelectedBorder") : (Brush)FindResource("Line"),
            Background = img != null ? new ImageBrush(img) { Stretch = Stretch.UniformToFill } : NoPicture.Fill(),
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
        var full = installed && m.Installer != "gta" && !AppConfig.NexusEdition;
        // Advisor 11.12 (accepted): before the install the Mods tab is a read-only list of the modlist's mods (not GTA V)
        var preview = !installed && m.IsReleased && m.Installer != "gta" && !AppConfig.NexusEdition && PreviewMods(m).Count > 0;
        if (!full && !(preview && _tab == "mods")) _tab = "overview";
        if (full && _tab == "mods") _tab = "build";
        var tabs = full ? new[] { ("overview", "lib.tab.overview"), ("build", "lib.tab.mods"), ("saves", ""), ("gallery", "") }
            : preview ? new[] { ("overview", "lib.tab.overview"), ("mods", "lib.tab.mods") } : Array.Empty<(string, string)>();
        LibTabs.Children.Clear();
        foreach (var (id, key) in tabs)
        {
            if (full && id != "overview" && Services.Build.BuildTools.Group(id).Count == 0) continue;
            var name = key.Length > 0 ? Loc.T(key) : id == "saves" ? (Loc.Lang == "en" ? "Saves" : "Сохранения") : (Loc.Lang == "en" ? "Gallery" : "Галерея");
            var on = _tab == id;
            var b = new Button { Content = name, Height = 29, Padding = new Thickness(15, 0, 15, 0), FontSize = 11.5, Margin = new Thickness(0, 0, 3, 0),
                Style = (Style)FindResource(on ? "SegmentActive" : "SegmentButton"), FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = on ? (Brush)FindResource("Text") : new SolidColorBrush(Color.FromArgb(0xBF, 0xEB, 0xEB, 0xF5)) };
            var tab = id;
            b.Click += (_, _) => ShowTab(tab);
            LibTabs.Children.Add(b);
        }
        LibTabsHost.Visibility = LibTabs.Children.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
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
        var listLayout = _tab is "build" or "mods";
        LibToolCard.Background = listLayout ? Brushes.Transparent : (Brush)FindResource("Card");
        LibToolCard.BorderThickness = new Thickness(listLayout ? 0 : 1);
        LibToolCard.Padding = listLayout ? new Thickness(0) : new Thickness(24, 20, 24, 20);
        if (_tab == "mods") { LibToolHost.Content = ModsPreview(m); return; }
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
                    Child = new TextBlock { Text = title + (id == "mods-window" ? "  ›" : ""), FontSize = 14.5, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, Foreground = (Brush)FindResource(on ? "Text" : "Text2") } };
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

    /// <summary>The modlist's mods from addons/&lt;id&gt;-about.json (name, short line, author), hidden ones left out, A to Z.
    /// Name = the name as shown (the Nexus tail "30777 2.0.1 2026" cut, 11.12), Folder = the mod folder as in the data.</summary>
    private static List<(string Name, string Folder, string Text, string Author)> PreviewMods(Modlist m)
    {
        var about = Addons.About(m.Id, out _, out _, out var authors);
        var titles = Addons.Titles(m.Id); // "title" in the about file wins over the cut (11.12)
        var names = about.Keys.Concat(authors.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => !(about.TryGetValue(n, out var t) && t == Addons.HiddenMark));
        return names.Select(n => (titles.TryGetValue(n, out var tt) ? tt : Services.ModChoices.CleanName(n), n, about.TryGetValue(n, out var t) ? t : "", authors.TryGetValue(n, out var a) ? a : ""))
            .OrderBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Advisor 11.12 (accepted): the Mods tab before the install — the list to look through, with a search; nothing to switch.</summary>
    private FrameworkElement ModsPreview(Modlist m)
    {
        var mods = PreviewMods(m);
        var root = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var search = new TextBox { Width = 230, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        var hint = new TextBlock { Text = Loc.T("lib.modlist.search"), FontSize = 12, Foreground = (Brush)FindResource("Muted"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(13, 0, 0, 0) };
        var box = new Grid { VerticalAlignment = VerticalAlignment.Center };
        box.Children.Add(search); box.Children.Add(hint);
        DockPanel.SetDock(box, Dock.Right);
        head.Children.Add(box);
        head.Children.Add(new TextBlock { Text = (Loc.T("lib.modlist.mods") + " · " + mods.Count).ToUpperInvariant(), Style = (Style)FindResource("GroupHead"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(head);
        var list = new StackPanel();
        var rows = new List<(Border Row, string Key)>();
        var line = new SolidColorBrush(Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF));
        foreach (var (name, folder, text, author) in mods)
        {
            var st = new StackPanel();
            var title = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
            title.Inlines.Add(new System.Windows.Documents.Run(name) { FontWeight = FontWeights.SemiBold });
            if (author.Length > 0) title.Inlines.Add(new System.Windows.Documents.Run("  ·  " + author) { FontWeight = FontWeights.Light, FontSize = 11, Foreground = (Brush)FindResource("Secondary") });
            st.Children.Add(title);
            if (text.Length > 0) st.Children.Add(new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.Light, Foreground = (Brush)FindResource("Text2"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var row = new Border { BorderBrush = line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8, 0, 8), Child = st };
            rows.Add((row, (name + " " + folder + " " + text + " " + author).ToLowerInvariant())); // found by the shown name and by the full one
            list.Children.Add(row);
        }
        var none = new TextBlock { Text = Loc.T("lib.modlist.none"), Style = (Style)FindResource("SecondaryText"), Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        root.Children.Add(list);
        root.Children.Add(none);
        search.TextChanged += (_, _) =>
        {
            var q = search.Text.Trim().ToLowerInvariant();
            hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var shown = 0;
            foreach (var (row, key) in rows)
            {
                var on = q.Length == 0 || key.Contains(q, StringComparison.Ordinal);
                row.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                if (on) shown++;
            }
            none.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        return new Border { Style = (Style)FindResource("GlassCard"), Padding = new Thickness(25, 20, 25, 14), Child = root };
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
            && System.IO.Directory.Exists(System.IO.Path.Combine(info.InstallDir, "profiles", Services.Build.Profiles.Folder(p))) ? p : null;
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

    /// <summary>--shots only (11.12): draw this modlist's page as not installed, the test data may have every modlist installed.</summary>
    internal string? ShotNotInstalledId { get; set; }

    /// <summary>--shots: the modlist has mods to list on the read-only Mods tab.</summary>
    internal static bool HasPreviewMods(Modlist m) => PreviewMods(m).Count > 0;

    private void RefreshSelected()
    {
        var s = _main.Settings;
        var m = _main.Selected;
        var installed = m.IsReleased && s.IsInstalled(m) && !(_main.ShotsMode && ShotNotInstalledId == m.Id);
        RefreshTabs(installed, m);
        BuildLibraryHost.Children.Clear(); // 27.11: own profiles under PLAY, free
        if (installed && m.Installer != "gta") BuildLibraryHost.Children.Add(Services.Build.Profiles.LibraryRow());
        RefreshUpdatePlate(installed, m);
        RefreshShotsStrip(installed && m.Installer != "gta" && !AppConfig.NexusEdition, m);
        RefreshGameSwitch(m);
        // Funky 12.12 (Advisor): Neon Nights (2.5 and the beta) has its own wide header frame (Design, the retro roadster), 2560x640
        var img = Images.Load(BannerOf(m) == "res:/Assets/banner.jpg" ? "res:/Assets/header-cyberpunk.jpg" : BannerOf(m));
        // Advisor 12.12: the dark Neon header (a black car at night) vanished under the shade made for the light Fallout 4 /
        // Starfield frames: for it the shade stays only on the left, under the text, and the bottom one is lighter
        var darkHeader = BannerOf(m) == "res:/Assets/banner.jpg";
        BannerShadeSide.Opacity = 1;
        BannerShadeSide.Background = darkHeader
            ? new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0xC0, 7, 7, 13), 0), new(Color.FromArgb(0x40, 7, 7, 13), 0.38), new(Color.FromArgb(0, 7, 7, 13), 0.55) }, new Point(0, 0), new Point(1, 0))
            : new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0xD1, 7, 7, 13), 0), new(Color.FromArgb(0x59, 7, 7, 13), 0.55), new(Color.FromArgb(0x1A, 7, 7, 13), 1) }, new Point(0, 0), new Point(1, 0));
        BannerShadeBottom.Opacity = darkHeader ? 0.45 : 1;
        Banner.Background = img != null
            ? new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center }
            : NoPicture.Fill();
        // Funky 24.11: the game name is big, our modlist name small (players look for the game first)
        TitleText.Text = GameName(m); // style v5: capitals only for the logo
        TagText.Text = SmallLine(m);
        // iOS style: the version plate in the header, installed only (Advisor 11.12: the version once, up here)
        var ver = installed && m.Installer != "gta" ? s.InstalledVersion(m) ?? m.Version : "";
        VersionPill.Visibility = ver.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Funky 12.12 (Advisor): "Version 0.1.7 · 0.1.12 available" when a new version is out
        // not when the game moved to another variant's version: that update would not start on it either
        VersionText.Text = Loc.T("lib.chip.version") + " " + ver + (s.NeedsUpdate(m) && Variants.SwitchTo(s, m) == null ? " · " + Loc.F("lib.chip.available", m.Version) : "");
        HeaderTags.Content = Variants.Has(m) ? VariantSwitch(m) : HomeView.VariantTags(m, 12);
        Description.Text = m.Description.ToString();
        var details = m.Details?.ToString() ?? "";
        MoreLink.Text = Loc.T("lib.more");
        MoreLink.Visibility = details.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LessLink.Text = Loc.T("lib.less");
        DetailsTitle.Text = m.Title;
        DetailsText.Text = details;
        var page = AppConfig.NexusEdition ? null : SiteLinks.Modlist(m.Title);
        DetailsSite.Text = page != null ? Loc.T("site.modlist") + " ↗" : "";
        DetailsSite.Visibility = page != null ? Visibility.Visible : Visibility.Collapsed;
        DetailsSite.Tag = page;
        DetailsPanel.Visibility = Visibility.Collapsed;
        RefreshRequirements(installed, m);
        Sub.Text = !m.IsReleased ? Loc.F("home.sub.soon", m.Author)
            : installed ? SubLine(true, m.Author, null, s.ShownDir(m)) + PlayedTail(m.Id) // the version is in the header plate
            : SubLine(false, m.Author, m.Version, "");
        MainButton.Content = installed ? Loc.T("home.play") : !m.IsReleased ? Loc.T("lib.soon") : s.Interrupted(m) ? Loc.T("lib.continue") : Loc.T("home.install");
        MainButton.IsEnabled = m.IsReleased;
        // Advisor 11.12 (accepted): "How to install" next to "Install" — the modlist's page on the site (none for GTA V yet)
        HowToButton.Content = Loc.T("lib.howto");
        HowToButton.Tag = page;
        HowToButton.Visibility = !installed && m.IsReleased && page != null ? Visibility.Visible : Visibility.Collapsed;
        // Design 11.12: three equal quiet buttons, no coloured edges
        FolderButton.Content = QuietContent("\uE8B7", Loc.T("home.folder"));
        Mo2Button.Content = QuietContent("\uE8FD", Loc.T("home.mo2"));
        FolderButton.IsEnabled = Mo2Button.IsEnabled = installed;
        FolderButton.Visibility = Mo2Button.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.Visibility = installed && m.Installer != "gta" && Services.Build.BuildTools.Group("menu").Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.ToolTip = Loc.Lang == "en" ? "More: a desktop shortcut, game mode+, after the game, game hung" : "Ещё: ярлык, игровой режим+, после игры, зависла игра";
        GuideButton.Content = Loc.Lang == "en" ? "How to play" : "Инструкция";
        GuideButton.ToolTip = Loc.Lang == "en" ? "Keys, menus and settings of the mods" : "Клавиши, меню и настройки модов";
        GuideButton.Visibility = installed && GuideWindow.Entries(s, m).Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusTitle.Text = Loc.T("home.ready").ToUpperInvariant();
        var update = s.NeedsUpdate(m);
        // Funky 12.12 (Advisor): "Update to X" in the header row next to "Play"; the card keeps the quiet "Install and verify"
        HeaderUpdateButton.Content = Loc.F("lib.update", m.Version);
        HeaderUpdateButton.Visibility = update && installed && m.IsReleased ? Visibility.Visible : Visibility.Collapsed;
        RefreshVariantPlate(m);
        SetupButton.Content = update && !installed ? Loc.F("lib.update", m.Version) : Loc.T("lib.setup");
        SetupButton.IsEnabled = m.IsReleased;
        PlaceSetupButton(update && !installed);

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
        var statusGen = ++_statusGen;
        // mockups 2 and 4: "Ready to play" with its checks only for an installed modlist (before the install "Install" leads to the checks);
        // the maintenance buttons stay wherever they showed before
        StatusTitle.Visibility = StatusList.Visibility = SetupButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        if (installed)
        {
            AddStatus(true, s.ShownDir(m));
            AddStatus(WabbajackService.IsNexusLoggedIn, WabbajackService.IsNexusLoggedIn ? Loc.T("check.nexus.ok") : Loc.T("check.nexus.no"));
            if (update) AddStatus(false, Loc.F("lib.update.available", m.Version));
            if (prev != null) AddStatus(true, Loc.F("lib.previous", prev.Version));
            if (BackupService.Supported(m)) AddBackupStatus(m);
            AddAddonStatus(m);
            if (m.RequiredTools is { Count: > 0 } || Variants.Has(m)) _ = AddToolStatusAsync(m, statusGen);
        }
        else if (prev != null) StatusTitle.Visibility = Visibility.Collapsed;
        var anyReady = installed || prev != null || CleanGameButton.Visibility == Visibility.Visible;
        ReadyPanel.Visibility = anyReady ? Visibility.Visible : Visibility.Collapsed;
        ReadyLine.Visibility = anyReady && ReqPanel.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        // a page with nothing for the right card (GTA V before the install): the left card takes the whole row
        var right = ReqPanel.Visibility == Visibility.Visible || anyReady;
        RightCard.Visibility = right ? Visibility.Visible : Visibility.Collapsed;
        RightColumn.MinWidth = right ? 280 : 0;
        RightColumn.Width = right ? new GridLength(3, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumnSpan(LeftCard, right ? 1 : 3);
        if (!_watching) PlayMessage.Text = "";
    }

    /// <summary>A quiet button's content: a grey Segoe Fluent icon and the text.</summary>
    private FrameworkElement QuietContent(string glyph, string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12.5, Foreground = (Brush)FindResource("QuietIcon"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    /// <summary>"Requirements" (mockup 2): the game line, a thin line, the PC list without bullets, the notes small;
    /// "Can my PC run it?" when the modlist has PC check data.</summary>
    private void RefreshRequirements(bool installed, Modlist m)
    {
        var req = (m.Requirements?.ToString() ?? "").Replace("\r", "");
        ReqPanel.Visibility = req.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReqTitle.Text = Loc.T("lib.requirements").ToUpperInvariant();
        ReqBody.Children.Clear();
        var body = new SolidColorBrush(Color.FromArgb(0xE0, 0xF5, 0xF5, 0xFA));
        var small = new SolidColorBrush(Color.FromArgb(0x8C, 0xEB, 0xEB, 0xF5));
        var parts = req.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            if (i == 0)
            {
                ReqBody.Children.Add(new TextBlock { Text = parts[0], FontSize = 12.7, FontWeight = FontWeights.Light, LineHeight = 19.5, Foreground = body, TextWrapping = TextWrapping.Wrap });
                if (parts.Length > 1) ReqBody.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 15, 0, 13) });
                continue;
            }
            var lines = parts[i].Split('\n', StringSplitOptions.TrimEntries);
            if (lines.Any(l => l.StartsWith('•')))
                foreach (var l in lines)
                    ReqBody.Children.Add(l.StartsWith('•')
                        ? new TextBlock { Text = l.TrimStart('•', ' '), FontSize = 12.7, FontWeight = FontWeights.Light, LineHeight = 19.5, Foreground = body, TextWrapping = TextWrapping.Wrap }
                        : new TextBlock { Text = l, FontSize = 10.5, FontWeight = FontWeights.Light, Foreground = small, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) });
            else
                ReqBody.Children.Add(new TextBlock { Text = parts[i], FontSize = 10.5, FontWeight = FontWeights.Light, LineHeight = 15.5, Foreground = small, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 9, 0, 0) });
        }
        var sims = m.Game.Contains("Sims", StringComparison.OrdinalIgnoreCase);
        DownloadHint.Text = sims ? Loc.T("check.download.cf") : Loc.T("home.v5.premium");
        DownloadHint.Visibility = m.IsReleased && !installed && m.Installer != "gta" && !AppConfig.NexusEdition ? Visibility.Visible : Visibility.Collapsed;
        // Advisor 11.12 (accepted): the PC check right where the player reads the hardware list
        PcCheck.Content = Loc.T("lib.pccheck");
        PcCheck.Visibility = m.IsReleased && m.PcCheck != null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The update plate (Design 11.12): "Update 0.1.3 → 0.1.5" and the counts in words ("Added 9 mods, removed 2"; zeros left out).</summary>
    /// <summary>Funky 12.12 ("Да, делаем"): the plate on top of the page and the header button go to the variant that fits the
    /// game now (instead of "Update to X", which would not start on that game either).</summary>
    private void RefreshVariantPlate(Modlist m)
    {
        var to = Variants.SwitchTo(_main.Settings, m);
        VariantPlate.Visibility = to != null ? Visibility.Visible : Visibility.Collapsed;
        VariantPlate.Tag = to;
        if (to == null) { HeaderUpdateButton.Click -= VariantGo_Click; HeaderUpdateButton.Click -= Setup_Click; HeaderUpdateButton.Click += Setup_Click; return; }
        var game = Variants.FoundVersion(m) ?? "";
        VariantPlateTitle.Text = Loc.F("variant.plate.title", game);
        VariantPlateText.Text = Variants.Say("variant.plate.text", to, game, m.GameVersion, Variants.Label(to));
        VariantPlateButton.Content = Variants.GoText(to);
        HeaderUpdateButton.Content = Variants.GoText(to);
        HeaderUpdateButton.Visibility = Visibility.Visible;
        HeaderUpdateButton.Click -= Setup_Click; HeaderUpdateButton.Click -= VariantGo_Click; HeaderUpdateButton.Click += VariantGo_Click;
    }

    private void VariantGo_Click(object sender, RoutedEventArgs e)
    {
        if (VariantPlate.Tag is not Modlist to) return;
        var have = _main.Settings.IsInstalled(to);
        var from = _main.Selected.Id; // before the pick: Selected follows the picked variant
        Variants.Pick(_main.Settings, to);
        AppLog.Write($"variant: {from} → {to.Id} (plate, game {Variants.FoundVersion(to)})");
        Refresh();
        if (!have) _main.ShowSetup();
    }

    private int _stripGen;

    /// <summary>Funky 12.12 (Advisor): under "About" — up to 4 of the player's newest screenshots of this game (the Gallery tab's
    /// pictures), a click opens the Gallery tab. No screenshots: nothing (the update plate above already tells what is new).</summary>
    private void RefreshShotsStrip(bool full, Modlist m)
    {
        var gen = ++_stripGen;
        ShotsStrip.Children.Clear();
        ShotsStrip.Visibility = Visibility.Collapsed;
        if (!full || Services.Build.BuildTools.Group("gallery").Count == 0) return;
        var game = m.Game;
        System.Threading.Tasks.Task.Run(() => Services.Build.Gallery.Scan().Where(x => Services.Build.Gallery.OfGame(x, game)).Take(4)
                .Select(x => Services.Build.Gallery.Thumb(x.File)).OfType<System.Windows.Media.Imaging.BitmapSource>().ToList())
            .ContinueWith(t =>
            {
                if (gen != _stripGen || t.IsFaulted || t.Result.Count == 0) return;
                var head = new DockPanel { Margin = new Thickness(0, 6, 0, 9) };
                var all = new TextBlock { Text = (Loc.Lang == "en" ? "Open the gallery" : "Открыть галерею") + " ›", FontSize = 11.5, Foreground = (Brush)FindResource("Link"), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
                all.MouseLeftButtonUp += (_, _) => ShowTab("gallery");
                DockPanel.SetDock(all, Dock.Right);
                head.Children.Add(all);
                head.Children.Add(new TextBlock { Text = (Loc.Lang == "en" ? "Gallery" : "Галерея").ToUpperInvariant(), Style = (Style)FindResource("GroupHead"), Margin = new Thickness(0) });
                ShotsStrip.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 7, 0, 13) });
                ShotsStrip.Children.Add(head);
                var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Rows = 1 };
                foreach (var bmp in t.Result)
                {
                    var pic = new Border { Height = 74, Margin = new Thickness(0, 0, 8, 0), CornerRadius = new CornerRadius(10), ClipToBounds = true, Cursor = Cursors.Hand,
                        Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill } };
                    pic.MouseLeftButtonUp += (_, _) => ShowTab("gallery");
                    row.Children.Add(pic);
                }
                ShotsStrip.Children.Add(row);
                ShotsStrip.Visibility = Visibility.Visible;
            }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void RefreshUpdatePlate(bool installed, Modlist m)
    {
        var e = installed && m.Installer != "gta" ? Services.Build.Changes.LatestOfSelected() : null;
        UpdatePlate.Visibility = e != null ? Visibility.Visible : Visibility.Collapsed;
        if (e == null) return;
        UpdatePlateTitle.Text = Loc.F("lib.update.plate", e.From, e.To);
        // Main 13.12: the number as the passport counts it ("What's new"), only for exactly that step; a jump over versions
        // shows no number (the folder count of the profile is not the number of mods: translations and parts count apart)
        var words = new List<string>();
        if (m.LastUpdate is { Added: > 0 } lu && string.Equals(e.From?.Trim(), lu.From, StringComparison.OrdinalIgnoreCase) && string.Equals(e.To?.Trim(), m.Version, StringComparison.OrdinalIgnoreCase))
            words.Add(Loc.F("lib.update.added", Loc.Mods(lu.Added)));
        var text = string.Join(", ", words);
        UpdatePlateText.Text = text.Length > 0 ? char.ToUpper(text[0]) + text[1..] : "";
        UpdatePlateText.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdatePlateLink.Text = Loc.T("lib.update.changes");
    }

    /// <summary>"What changed ›": the journal on the Mods tab (the Nexus version: Tools → Modlist).</summary>
    private void UpdatePlate_Click(object sender, MouseButtonEventArgs e)
    {
        if (AppConfig.NexusEdition) _main.ShowTool("build");
        else ShowTab("build", "changes");
    }

    private void HowTo_Click(object sender, RoutedEventArgs e)
    {
        if (HowToButton.Tag is string url) try { PlayService.OpenUrl(url); } catch { }
    }

    /// <summary>"Can my PC run it?": the PC check in Tools with this modlist picked.</summary>
    private void PcCheck_Click(object sender, RoutedEventArgs e) => _main.ShowPcCheck(_main.Selected);

    private bool _watching;

    /// <summary>A line of "Ready to play" (mockup 4): a green tick, or a pink dot for what needs a look.</summary>
    private void AddStatus(bool ok, string text, bool first = false)
    {
        var t = new TextBlock { FontSize = 12.7, FontWeight = FontWeights.Light, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5), Foreground = new SolidColorBrush(Color.FromArgb(0xE0, 0xF5, 0xF5, 0xFA)) };
        t.Inlines.Add(new System.Windows.Documents.Run(ok ? "✓  " : "•  ") { FontWeight = FontWeights.SemiBold, Foreground = ok ? (Brush)FindResource("Ok") : (Brush)FindResource("Pink") });
        t.Inlines.Add(new System.Windows.Documents.Run(text));
        if (first) StatusList.Children.Insert(0, t); else StatusList.Children.Add(t);
    }

    /// <summary>"Save backup: today 21:40 · open" — a click opens Tools.</summary>
    private void AddBackupStatus(Modlist m)
    {
        BackupInfo? last = null;
        try { last = BackupService.Latest(_main.Settings, m); } catch { /* unreadable backup folder */ }
        var line = new TextBlock
        {
            Text = (last != null ? "✓  " : "•  ") + (last != null ? Loc.F("lib.backup.last", ToolsView.When(last.Date)) : Loc.T("lib.backup.none")),
            FontSize = 12.7,
            FontWeight = FontWeights.Light,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 5),
            Foreground = (Brush)FindResource("Link"),
            Cursor = Cursors.Hand,
        };
        line.MouseLeftButtonUp += (_, _) => _main.ShowTools();
        StatusList.Children.Add(line);
    }

    /// <summary>"Report a flaw" (0.1.15, free): a button next to MO2 and one grey line under the row (design 20.11).</summary>
    private void ShowFlawLine(Modlist m, bool installed)
    {
        FlawButton.Visibility = installed && !AppConfig.NexusEdition ? Visibility.Visible : Visibility.Collapsed;
        FlawButton.Content = QuietContent("\uE7BA", Loc.T("flaw.button"));
        FlawButton.ToolTip = Loc.T("flaw.call") + " " + Loc.T("flaw.call.mod"); // the grey line under the row is a tooltip now (Design 11.12)
    }

    private void FlawButton_Click(object sender, RoutedEventArgs e) =>
        FlawWindow.Open(Window.GetWindow(this), _main.Settings, _main.Selected);

    /// <summary>0.1.16: "REDmod installed" / "REDmod is not installed" in the ready list (the game is looked up first).</summary>
    /// <summary>12.12 (live test): two page renders in a row (the variants look-up refreshes the page) both added the
    /// late lines after the second clear, so "REDmod installed" showed twice; only the latest render adds them.</summary>
    private int _statusGen;

    private async Task AddToolStatusAsync(Modlist m, int gen)
    {
        GameInfo? game = null;
        try { game = await SystemCheck.FindGameAsync(m, CancellationToken.None); } catch { }
        if (game == null || _main.Selected.Id != m.Id || gen != _statusGen) return;
        Variants.Seen(m, game.Version);
        RefreshVariantPlate(m);
        // Neon in one tile: the game was updated (2.5 → 2.51) and the other variant fits it — "Play" offers it;
        // Funky 12.12: the first line of the list, not the seventh under the fold
        if (Variants.Better(_main.Settings, m, game.Version) is { } better)
            AddStatus(false, Variants.Say("variant.line", better, game.Version, Variants.Label(better)), first: true);
        var missing = SystemCheck.MissingTools(m, game.Path);
        foreach (var t in m.RequiredTools ?? new())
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
            FontSize = 12.7, TextWrapping = TextWrapping.Wrap,
            Foreground = reapply ? (Brush)FindResource("Pink") : (Brush)FindResource("Link"),
        });
        if (!on)
            box.Children.Add(new TextBlock { Text = Loc.F("addon.about", m.Name), FontSize = 11, FontWeight = FontWeights.Light, Foreground = (Brush)FindResource("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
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

    /// <summary>10.12: the "by … · version … · …" line; a modlist with no version in the catalog (GTA V) shows no empty "version".</summary>
    private static string SubLine(bool installed, string author, string? version, string dir) =>
        string.IsNullOrWhiteSpace(version)
            ? (installed ? Loc.F("home.sub.installed.nover", author, dir) : Loc.F("home.sub.notinstalled.nover", author))
            : (installed ? Loc.F("home.sub.installed", author, version, dir) : Loc.F("home.sub.notinstalled", author, version));

    /// <summary>Advisor 11.12: "played" and "last start" as a small grey tail of the line, not plates in the header.</summary>
    private static string PlayedTail(string id)
    {
        if (AppConfig.NexusEdition) return "";
        var (played, last) = Services.Build.PlayTime.Summary(id);
        var t = "";
        if (played > TimeSpan.Zero) t += (Loc.Lang == "en" ? " · played " : " · наиграно ") + Services.Build.PlayTime.Short(played);
        if (last is DateTime l) t += (Loc.Lang == "en" ? " · last start " : " · последний запуск ") + Services.Build.PlayTime.Ago(l);
        return t;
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
        // 01.12 Funky (11 → A): "Update to X" is the one bright button of the card; otherwise "Install and verify" is a quiet one
        SetupButton.Style = (Style)FindResource(update ? "PrimaryButton" : "QuietButton");
        SetupButton.Height = update ? 34 : 32;
        SetupButton.FontSize = update ? 13 : 12;
    }

    /// <summary>Game name as players know it: the part of the tag before " · " ("Cyberpunk 2077"), else the catalog game.</summary>
    private static string GameName(Modlist m)
    {
        var t = m.Tag.ToString();
        var i = t.IndexOf(" · ", StringComparison.Ordinal);
        return i > 0 ? t[..i] : m.Game;
    }

    /// <summary>Small line under the game: our modlist name + the rest of the tag ("Neon Nights · 2.5 + Phantom Liberty").</summary>
    /// <summary>Main/Funky 13.12 («есть 2,50 и есть 2,51 бета»): the page header switch, "Для игры 2.5" | "Для игры 2.51 · бета".
    /// The shown variant lit; a click on the other shows its page (description, requirements, install / Play). The one made
    /// for the game found on this PC says «твоя версия игры».</summary>
    private StackPanel VariantSwitch(Modlist m)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var fits = Variants.Fits(m);
        foreach (var v in Variants.All(m))
        {
            var on = v.Id == m.Id;
            var pill = HomeView.VariantPill(v, Variants.Label(v), on, 13, new Thickness(p.Children.Count == 0 ? 0 : 6, 0, 0, 0));
            pill.Padding = new Thickness(13, 5, 13, 5);
            if (fits?.Id == v.Id && pill.Child is TextBlock tb)
                tb.Inlines.Add(new System.Windows.Documents.Run("  ·  " + Loc.T("variant.yours")) { FontWeight = FontWeights.Normal, FontSize = 12 });
            if (!on)
            {
                pill.Cursor = System.Windows.Input.Cursors.Hand;
                var to = v;
                pill.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    Variants.Pick(_main.Settings, to);
                    AppLog.Write($"variant: {m.Id} → {to.Id} (page switch)");
                    _main.Select(to);
                };
            }
            p.Children.Add(pill);
        }
        return p;
    }

    private static string SmallLine(Modlist m)
    {
        if (m.Installer == "gta") return Loc.T("lib.gta.sub"); // Advisor 12.12: no modlist name for GTA V, the game name was repeated

        var title = m.Title.Length > 0 && m.Title == m.Title.ToUpperInvariant()
            ? string.Join(' ', m.Title.ToLowerInvariant().Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w))
            : m.Title;
        var t = m.Tag.ToString();
        var i = t.IndexOf(" · ", StringComparison.Ordinal);
        if (i <= 0) return title;
        var rest = t[(i + 3)..];
        // "Neon Nights 2.51" + "2.51 + Phantom Liberty": the version once (the 2.51 beta said "2.51 · 2.51")
        var last = title.LastIndexOf(' ');
        if (last > 0 && rest.StartsWith(title[(last + 1)..] + " ", StringComparison.Ordinal)) title = title[..last];
        // the "Beta" plate under the title says it now: no " · beta" tail in this line (Main 12.12)
        if (m.Beta) foreach (var tail in new[] { " · бета", " · beta" }) if (rest.EndsWith(tail, StringComparison.Ordinal)) rest = rest[..^tail.Length];
        return title + " · " + rest;
    }

    /// <summary>The game switch (iOS style): a glass segment, the open game picked; games without a modlist yet
    /// ("soon" in the catalog, The Witcher 3) are not in it (Advisor 11.12).</summary>
    private void RefreshGameSwitch(Modlist current)
    {
        GameSwitch.Children.Clear();
        foreach (var m in Catalog.Tiles.Where(x => x.IsReleased).Select(x => Variants.Resolve(_main.Settings, x)))
        {
            var on = m.TileId == current.TileId;
            var name = GameName(m);
            if (name.StartsWith("Grand Theft Auto V", StringComparison.OrdinalIgnoreCase)) name = "GTA V";
            var b = new Button { Content = name, Height = 27, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 2, 0), FontSize = 11.5,
                Style = (Style)FindResource(on ? "SegmentActive" : "SegmentButton"), FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
                Background = on ? new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent,
                Foreground = on ? (Brush)FindResource("Text") : new SolidColorBrush(Color.FromArgb(0xE6, 0xEB, 0xEB, 0xF5)) };
            var ml = m;
            b.Click += (_, _) => _main.Select(ml);
            GameSwitch.Children.Add(b);
        }
        GameSwitchHost.Visibility = GameSwitch.Children.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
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
            // Neon in one tile (Funky 12.12): the game was updated and the other variant fits it → offer it (its own folder,
            // this variant and the saves stay; back again when the game is the old version)
            if (game != null && Variants.Better(s, m, game.Version) is { } better)
            {
                var have = s.IsInstalled(better);
                // texts work both ways (Advisor 12.12): 2.5 installed and the game is 2.51, or the beta installed and the game is 2.5
                var go = Views.Dialog.Show(_main, Variants.Say(have ? "variant.switch.installed" : "variant.switch.text", better, game.Version, Variants.Label(better), m.GameVersion),
                    Loc.F("variant.switch.title", game.Version), MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.Yes,
                    Loc.T(have ? "variant.switch.play" : "variant.switch.go"), Loc.T("variant.switch.later"));
                if (go == MessageBoxResult.Yes)
                {
                    Variants.Pick(s, better);
                    AppLog.Write($"variant: {m.Id} → {better.Id} (game {game.Version})");
                    PlayMessage.Text = "";
                    Refresh();
                    if (!have) _main.ShowSetup();
                    else _ = Dispatcher.BeginInvoke(() => MainButton_Click(sender, e)); // after this click's finally: play the other variant
                    return;
                }
            }
            if (game != null && !LaunchWatcher.SameGameVersion(game.Version, m.GameVersion))
            {
                var text = Loc.F("play.version.text", m.Game, game.Version, m.Name, m.GameVersion);
                // Funky 12.12: when another tile of this game is made for the installed version, say so above the question
                if (SystemCheck.OtherForVersion(m, game.Version) is { } other && text.LastIndexOf("\n\n", StringComparison.Ordinal) is var cut and > 0)
                    text = text[..cut] + "\n\n" + SystemCheck.OtherHint(m, game.Version, other) + text[cut..];
                var answer = Views.Dialog.Show(_main, text,
                    Loc.T("play.version.title"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Loc.T("play.anyway"), Loc.T("play.dont")); // Advisor 12.12: not "Yes / No"
                if (answer != MessageBoxResult.Yes) { PlayMessage.Text = ""; return; }
            }

            // 1-) 0.1.16: a required game tool (REDmod) is missing → the modlist won't start
            if (game != null && SystemCheck.MissingTools(m, game.Path).FirstOrDefault() is { } tool
                && Views.Dialog.Show(_main, Loc.F("play.tool.text", tool.Name, m.Name) + "\n\n" + SystemCheck.ToolHint(tool),
                    Loc.F("check.tool.no", tool.Name), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Loc.T("play.anyway"), Loc.T("play.dont")) != MessageBoxResult.Yes)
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
                    m.Name, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) == MessageBoxResult.Yes;
                try
                {
                    List<string> restored = new();
                    var missing = await Task.Run(() => GameLoaders.Ensure(s, m, game.Path, replace, out restored));
                    if (restored.Count > 0) // 01.12: an antivirus probably took them — they are back from the archives
                        Views.ScreenToast.Message(Loc.T("loaders.restored.title"), Loc.F("loaders.restored", string.Join(", ", restored.Select(System.IO.Path.GetFileName))));
                    if (missing.Count > 0)
                        Views.Dialog.Show(_main, Loc.F("loaders.missing", string.Join("\n", missing.Select(x => "• " + x))),
                            m.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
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
                    var go = Views.Dialog.Show(_main, Loc.F("foreign.text", game.Path, shown), m.Name,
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
    private void FolderButton_Click(object sender, RoutedEventArgs e) => PlayService.OpenFolder(_main.Settings.ShownDir(_main.Selected));
    private void Mo2Button_Click(object sender, RoutedEventArgs e)
    {
        try { PlayService.OpenMo2(_main.Settings, _main.Selected); } catch (Exception ex) { PlayMessage.Text = Loc.F("home.play.error", ex.Message); }
    }
}
