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

    public void Refresh()
    {
        PageTitle.Text = Loc.T("lib.title");
        Subtitle.Text = Loc.T(AppConfig.NexusEdition ? "lib.subtitle.nexus" : "lib.subtitle");
        Cards.Children.Clear();
        foreach (var m in Catalog.Items) Cards.Children.Add(Card(m));
        RefreshSelected();
    }

    // 28.11 layout: the modlist page's tab ("overview" / "build" = Mods / "saves") and the tool picked in it
    private string _tab = "overview";
    private string? _tabTool;

    /// <summary>Opens a tab of the modlist page (id = a tool in it, null = the first).</summary>
    public void ShowTab(string tab, string? id = null) { _tab = tab; _tabTool = id; RefreshSelected(); }

    private void RefreshTabs(bool installed, Modlist m)
    {
        var on = installed && m.Installer != "gta" && !AppConfig.NexusEdition;
        if (!on) _tab = "overview";
        LibTabs.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        LibTabs.Children.Clear();
        if (on)
            foreach (var (id, ru, en) in new[] { ("overview", "Обзор", "Overview"), ("build", "Моды", "Mods"), ("saves", "Сохранения", "Saves"), ("gallery", "Галерея", "Gallery") })
            {
                if (id != "overview" && Services.Build.BuildTools.Group(id).Count == 0) continue;
                var b = new Button { Content = Loc.Lang == "en" ? en : ru, Height = 34, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(0, 0, 8, 0), FontSize = 13.5,
                    Style = (Style)FindResource(_tab == id ? "PrimaryButton" : "SecondaryButton") };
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
        var content = ToolsView.ToolTabs(this, _tab, _tabTool, id => { _tabTool = id; RefreshSelected(); }, top);
        if (_tab == "saves" && content is Panel p) p.Children.Add(Services.Build.PlayTime.WeekBlock()); // 28.11: the "Play time" block under Saves
        LibToolHost.Content = content;
    }

    /// <summary>28.11 layout: the "···" menu next to PLAY — the free tools of the "menu" group.</summary>
    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MoreButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var order = new[] { "shortcut", "gamemode", "after", "hang" }; // as in Design's sample 28.11
        foreach (var t in Services.Build.BuildTools.Group("menu").OrderBy(x => Array.IndexOf(order, x.Id) is var i && i < 0 ? 99 : i))
        {
            var tool = t;
            var item = new MenuItem { Header = t.Icon + "  " + t.Title + "  —  " + MenuHint(t.Id) };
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
            ? (Loc.Lang == "en" ? $"{gl.Count} programs" : $"программ: {gl.Count}") : (Loc.Lang == "en" ? "for this modlist" : "для этой сборки"),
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
        if (installed && m.Installer != "gta") { BuildLibraryHost.Children.Add(Services.Build.Profiles.LibraryRow()); BuildLibraryHost.Children.Add(Services.Build.Changes.LibraryLine()); BuildLibraryHost.Children.Add(Services.Build.PlayTime.LibraryLine()); }
        var img = Images.Load(m.Banner);
        Banner.Background = img != null
            ? new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center }
            : new LinearGradientBrush(Color.FromRgb(0x24, 0x18, 0x2C), Color.FromRgb(0x12, 0x12, 0x1A), 60);
        // Funky 24.11: the game name is big, our modlist name small (players look for the game first)
        TitleText.Text = GameName(m).ToUpperInvariant();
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
        Sub.Text = !m.IsReleased ? Loc.F("home.sub.soon", m.Author)
            : installed ? Loc.F("home.sub.installed", m.Author, m.Version, s.InstallDir(m))
            : Loc.F("home.sub.notinstalled", m.Author, m.Version);
        MainButton.Content = installed ? Loc.T("home.play") : !m.IsReleased ? Loc.T("lib.soon") : Loc.T("home.install");
        MainButton.IsEnabled = m.IsReleased;
        FolderButton.Content = Loc.T("home.folder");
        Mo2Button.Content = Loc.T("home.mo2");
        FolderButton.IsEnabled = Mo2Button.IsEnabled = installed;
        FolderButton.Visibility = Mo2Button.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.Visibility = installed && m.Installer != "gta" && Services.Build.BuildTools.Group("menu").Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.ToolTip = Loc.Lang == "en" ? "More: a desktop shortcut, game mode+, after the game, game hung" : "Ещё: ярлык, игровой режим+, после игры, зависла игра";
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
        RollbackButton.Visibility = DeleteOldButton.Visibility = prev != null ? Visibility.Visible : Visibility.Collapsed;
        if (prev != null)
        {
            RollbackButton.Content = Loc.F("lib.rollback", prev.Version);
            DeleteOldButton.Content = Loc.T("lib.deleteold");
        }

        ShowFlawLine(m, installed);
        StatusList.Children.Clear();
        if (m.IsReleased)
        {
            AddStatus(installed, installed ? s.InstallDir(m) : s.FoundUnknown(m) ? Loc.F("lib.found", s.InstallDir(m)) : Loc.T("home.notready"));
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
        FlawButton.Content = Loc.T("flaw.button");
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
            AddStatus(!missing.Contains(t), missing.Contains(t) ? Loc.F("check.tool.no", t.Name) + " — " + SystemCheck.ToolHint(t) : Loc.F("check.tool.ok", t.Name));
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

    private void PlaceSetupButton(bool update)
    {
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

    private Border Card(Modlist m)
    {
        var installed = m.IsReleased && _main.Settings.IsInstalled(m);
        var selected = m.Id == _main.Selected.Id;
        var img = Images.Load(m.Banner);

        var (chipText, chipFg, chipBg) = !m.IsReleased
            ? (Loc.T("lib.soon"), "#C9C9D6", "#CC33333F")
            : installed ? (Loc.T("lib.installed"), "#9AF2FF", "#CC0F2A33") : (Loc.F("lib.available", m.SizeGb), "#FF7AD9", "#CC2A1426");
        if (m.Beta && m.IsReleased) chipText += " · " + Loc.T("lib.beta");
        var bc = new BrushConverter();

        var grid = new Grid();
        grid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(13),
            Background = new LinearGradientBrush(Color.FromArgb(0x10, 0x0F, 0x0F, 0x14), Color.FromArgb(0xF0, 0x0F, 0x0F, 0x14), 90),
        });
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 0, 14, 12) };
        info.Children.Add(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 8, 2),
            Background = (Brush)bc.ConvertFrom(chipBg)!,
            Child = new TextBlock { Text = chipText, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = (Brush)bc.ConvertFrom(chipFg)! },
        });
        var game = GameName(m).ToUpperInvariant();
        info.Children.Add(new TextBlock { Text = game, FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = game.Length > 16 ? 16 : 19, Margin = new Thickness(0, 6, 0, 1), TextWrapping = TextWrapping.Wrap });
        info.Children.Add(new TextBlock { Text = SmallLine(m), FontSize = 11.5, Foreground = (Brush)FindResource("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
        grid.Children.Add(info);

        var card = new Border
        {
            Width = 226, Height = 124, Margin = new Thickness(0, 0, 16, 0), CornerRadius = new CornerRadius(14),
            Background = img != null
                ? new ImageBrush(img) { Stretch = Stretch.UniformToFill }
                : new LinearGradientBrush(Color.FromRgb(0x24, 0x18, 0x2C), Color.FromRgb(0x12, 0x12, 0x1A), 60),
            BorderThickness = new Thickness(2),
            BorderBrush = selected ? (Brush)FindResource("Pink") : (Brush)bc.ConvertFrom("#2A2A36")!,
            Opacity = m.IsReleased ? 1 : 0.75,
            Cursor = Cursors.Hand,
            Child = grid,
        };
        card.MouseLeftButtonUp += (_, _) => _main.Select(m);
        return card;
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
