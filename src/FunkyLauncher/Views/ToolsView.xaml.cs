// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>Free tools: save backup now, more later (recording mode…).</summary>
public partial class ToolsView : UserControl
{
    private readonly MainWindow _main;
    private string? _modlistId;
    private bool _busy;

    public ToolsView(MainWindow main)
    {
        InitializeComponent();
        _main = main;
        Services.Build.BuildTools.Init(main.Settings, () => main.Selected, () => { if (_tool == "build" || _tool.StartsWith("build:")) Refresh(); }); // 27.11: modlist tools, free
        Loc.Changed += Refresh;
        ToolCards.SizeChanged += (_, e) => { if (e.WidthChanged) UpdateColumns(); };
        Refresh();
    }

    private Settings S => _main.Settings;

    private static List<Modlist> Supported => Catalog.Items.Where(m => m.IsReleased && BackupService.Supported(m)).ToList();

    private Modlist? Current
    {
        get
        {
            var all = Supported;
            return all.FirstOrDefault(m => m.Id == _modlistId) ?? all.FirstOrDefault(m => m.Id == _main.Selected.Id) ?? all.FirstOrDefault();
        }
    }

    public void Refresh()
    {
        PageTitle.Text = Loc.T("tools.title");
        Subtitle.Text = Loc.T("tools.subtitle");
        ToolCards.Children.Clear();
        ToolCards.Children.Add(ToolCard("⟲", Loc.T("tools.backup"), Loc.T("tools.backup.text"), "#FF3FD2", "backup", null));
        ToolCards.Children.Add(ToolCard("●", Loc.T("tools.shoot"), Loc.T("tools.shoot.text"), "#DC71E2", "shoot",
            RecordingMode.IsActive ? Loc.T("tools.on") : null));
        ToolCards.Children.Add(ToolCard("▶", Loc.T("tools.game"), Loc.T("tools.game.text"), "#B9A2F2", "game",
            GameMode.IsActive ? Loc.T("tools.on") : null));
        ToolCards.Children.Add(ToolCard("✓", Loc.T("tools.pc"), Loc.T("tools.pc.text"), "#9AC5F8", "pc", null));
        ToolCards.Children.Add(ToolCard("▷", Loc.T("tools.player"), Loc.T("tools.player.text"), "#7AE8FF", "player", null));
        ToolCards.Children.Add(ToolCard("◳", Loc.T("tools.screen"), Loc.T("tools.screen.text"), "#FF8FE3", "screen",
            FunkyScreen.Recording ? Loc.T("screen.rec.badge") : null));
        ToolCards.Children.Add(ToolCard("☰", BuildCardTitle, BuildCardText, "#5FF0D0", "build", null)); // 27.11: from Funky Pro, free
        if (S.DesktopsBeta || ProModules.Active) // a test for everyone else; a full tool in Funky Pro
            ToolCards.Children.Add(ToolCard("▦", ProModules.Active ? "Funky Desktops" : Loc.T("tools.desktops"), Loc.T("tools.desktops.text"), "#FFFFFF", "desktops",
                S.DesktopsOn ? Loc.T("tools.on") : ProModules.Active ? "PRO" : null));
        if (_tool == "pro" || _tool.StartsWith("pro:")) _tool = "backup"; // Funky Pro has its own page now (menu item under Library)
        UpdateColumns();
        var isPro = _tool == "pro" || _tool.StartsWith("pro:");
        ProPanel.Visibility = isPro ? Visibility.Visible : Visibility.Collapsed;
        if (isPro) RefreshPro();
        var isBuild = _tool == "build" || _tool.StartsWith("build:");
        BuildPanel.Visibility = isBuild ? Visibility.Visible : Visibility.Collapsed;
        if (isBuild) RefreshBuild();
        DeskPanel.Visibility = _tool == "desktops" ? Visibility.Visible : Visibility.Collapsed;
        if (_tool == "desktops") RefreshDesk();
        GamePanel.Visibility = _tool == "game" ? Visibility.Visible : Visibility.Collapsed;
        RefreshGame();
        BackupPanel.Visibility = _tool == "backup" ? Visibility.Visible : Visibility.Collapsed;
        ShootPanel.Visibility = _tool == "shoot" ? Visibility.Visible : Visibility.Collapsed;
        PcPanel.Visibility = _tool == "pc" ? Visibility.Visible : Visibility.Collapsed;
        ScreenPanel.Visibility = _tool == "screen" ? Visibility.Visible : Visibility.Collapsed;
        RefreshScreen();
        RefreshShoot();
        RefreshPc();

        BackupTitle.Text = Loc.T("tools.backup");
        AutoCheck.Content = Loc.F("backup.auto", BackupService.KeepAuto);
        AutoCheck.IsChecked = S.AutoBackup;
        NowButton.Content = Loc.T("backup.now");
        SavesButton.Content = Loc.T("backup.opensaves");
        DirButton.Content = Loc.T("backup.changedir");
        ListTitle.Text = Loc.T("backup.list");
        RefreshBackup();
    }

    private void RefreshBackup()
    {
        var m = Current;
        ModlistRow.Children.Clear();
        ListPanel.Children.Clear();
        var has = m != null;
        NowButton.IsEnabled = SavesButton.IsEnabled = DirButton.IsEnabled = AutoCheck.IsEnabled = has && !_busy;
        if (m == null) { SourceText.Text = Loc.T("backup.none"); StoreText.Text = ""; return; }

        ModlistRow.Children.Add(new TextBlock { Text = Loc.T("backup.for"), FontSize = 13, Foreground = (Brush)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        foreach (var x in Supported)
        {
            var on = x.Id == m.Id;
            var chip = new Button
            {
                Content = x.Title, Style = (Style)FindResource("SecondaryButton"), Height = 32, Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(0, 0, 8, 0), BorderBrush = on ? (Brush)FindResource("Pink") : (Brush)FindResource("Line"),
            };
            chip.Click += (_, _) => { _modlistId = x.Id; Message.Text = ""; RefreshBackup(); };
            ModlistRow.Children.Add(chip);
        }

        var source = m.ResolveSaveFolder()!;
        SourceText.Text = Directory.Exists(source) ? Loc.F("backup.source", source) : Loc.F("backup.source.missing", source);
        var list = BackupService.List(S, m);
        StoreText.Text = Loc.F("backup.store", BackupService.Root(S), Size(list.Sum(x => x.NewBytes)));
        if (BackupService.GameRunning(m)) Message.Text = Loc.T("backup.running");

        if (list.Count == 0)
        {
            ListPanel.Children.Add(new TextBlock { Text = Loc.T("backup.empty"), FontSize = 13, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var b in list) ListPanel.Children.Add(Row(m, b));
    }

    private Border ToolCard(string icon, string title, string text, string color, string id, string? badge)
    {
        var active = _tool == id || _tool.StartsWith(id + ":");
        var bc = new BrushConverter();
        var head = new DockPanel();
        var tile = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Background = color == "gradient"
                ? new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#FF3FD2"), (Color)ColorConverter.ConvertFromString("#7AE8FF"), new Point(0, 0), new Point(1, 1)) // brand gradient, 135°
                : (Brush)bc.ConvertFrom(color)!,
            Child = new TextBlock { Text = icon, FontSize = 20, Foreground = (Brush)bc.ConvertFrom("#07070D")!, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        DockPanel.SetDock(tile, Dock.Left);
        head.Children.Add(tile);
        var names = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold });
        if (badge != null) names.Children.Add(new TextBlock { Text = "● " + badge, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Pink") });
        head.Children.Add(names);
        var body = new StackPanel();
        body.Children.Add(head);
        body.Children.Add(new TextBlock { Text = text, FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xC9, 0xD6)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        var card = new Border
        {
            Style = (Style)FindResource("CardBorder"), Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(0, 0, 16, 8),
            BorderThickness = new Thickness(2), BorderBrush = active ? (Brush)FindResource("Pink") : Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand, Child = body,
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            if (id == "player") { OpenPlayer(); return; } // the player is its own window
            _tool = id; Refresh();
        };
        return card;
    }

    /// <summary>Tool cards are at least ~250 px wide: a narrow window gets 3 per row (+ a second row), a wide one all in a row.</summary>
    private const double MinCardWidth = 250;

    private void UpdateColumns()
    {
        var count = Math.Max(1, ToolCards.Children.Count);
        var width = ToolCards.ActualWidth > 0 ? ToolCards.ActualWidth : ActualWidth - 56;
        var fit = width > 0 ? (int)(width / MinCardWidth) : 3;
        var cols = Math.Clamp(fit, 1, count);
        // balance the rows: 5 cards in a 4-wide window → 3 + 2 instead of 4 + 1
        var rows = (int)Math.Ceiling(count / (double)cols);
        cols = (int)Math.Ceiling(count / (double)rows);
        if (ToolCards.Columns != cols) ToolCards.Columns = cols;
    }

    // ---------- Funky Pro ----------

    private FrameworkElement? _proPanel;

    public void ShowPro() => _main.ShowProPage();
    public void ShowProTool(string id) => _main.ShowProPage(id);

    /// <summary>Scrolls the Pro panel to the top of the page (screenshots of Pro tools).</summary>
    public void ScrollToProPanel() =>
        Dispatcher.BeginInvoke(() =>
        {
            DependencyObject? d = ProPanel;
            while (d != null && d is not ScrollViewer) d = System.Windows.Media.VisualTreeHelper.GetParent(d);
            if (d is ScrollViewer sv)
                sv.ScrollToVerticalOffset(sv.VerticalOffset + ProPanel.TransformToAncestor(sv).Transform(new Point(0, 0)).Y - 24);
        }, System.Windows.Threading.DispatcherPriority.Loaded);

    private readonly Dictionary<string, FrameworkElement> _proTools = new();

    /// <summary>Funky Pro: one card in the grid; its tools are tabs inside the Pro panel (many cards would push the panel off the page).</summary>
    private void RefreshPro()
    {
        ProTitle.Text = "Funky Pro";
        var (_, info) = ProLicense.Check(S.ProKey, DateTime.UtcNow);
        var until = info?.Until.ToString("dd.MM.yyyy") ?? "";
        if (ProModules.Use is { } m)
        {
            ProInfo.Text = Loc.F("tools.pro.active", until, m.Version);
            var tools = ProModules.Panels(ProPlace.Tools).ToList();
            var panel = tools.FirstOrDefault(p => "pro:" + p.Id == _tool);
            var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            Button Tab(string text, bool on, string id)
            {
                var b = new Button { Content = text, Height = 34, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 8), FontSize = 13,
                    Style = (Style)FindResource(on ? "PrimaryButton" : "SecondaryButton") };
                b.Click += (_, _) => { _tool = id; Refresh(); };
                return b;
            }
            tabs.Children.Add(Tab("☁ " + Loc.T("tools.pro.main"), panel == null, "pro"));
            foreach (var p in tools) tabs.Children.Add(Tab(p.Icon + " " + p.Title, panel == p, "pro:" + p.Id));
            FrameworkElement? content;
            if (panel != null)
            {
                if (!_proTools.TryGetValue(panel.Id, out var el)) _proTools[panel.Id] = el = ProPanels.Build(panel);
                if (el.Parent is Panel old) old.Children.Remove(el); // the panel is kept between visits
                var box = new StackPanel();
                box.Children.Add(new TextBlock { Text = panel.Text, FontSize = 13, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
                box.Children.Add(el);
                content = box;
            }
            else
            {
                try { _proPanel ??= m.CreatePanel(); } catch (Exception ex) { ProInfo.Text += "\n" + ex.Message; }
                if (_proPanel?.Parent is Panel old) old.Children.Remove(_proPanel);
                content = _proPanel;
            }
            var all = new StackPanel();
            all.Children.Add(tabs);
            if (content != null) all.Children.Add(content);
            ProHost.Content = all;
        }
        else
        {
            ProInfo.Text = Loc.F(ProModules.Installed ? "tools.pro.loaderror" : "tools.pro.nomodule", until, ProModules.LoadError ?? "");
            ProHost.Content = null;
        }
    }

    // ---------- Funky Desktops (test) ----------

    public void ShowDesktops() { _tool = "desktops"; Refresh(); }

    private void RefreshDesk()
    {
        DeskTitle.Text = Loc.T("tools.desktops");
        DeskStatus.Text = Loc.T(S.DesktopsOn ? "desk.status.on" : "desk.status.off");
        DeskStatus.Foreground = S.DesktopsOn ? (Brush)FindResource("Pink") : (Brush)FindResource("Muted");
        DeskIntro.Text = Loc.T("desk.intro");
        DeskButton.Content = Loc.T(S.DesktopsOn ? "desk.off" : "desk.on");
        DeskWallpaper.Text = Loc.T("desk.wallpaper");
        var common = 0;
        try { common = Directory.EnumerateFileSystemEntries(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)).Count(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)); } catch { }
        DeskPublic.Text = common > 0 ? Loc.F("desk.public", common) : "";

        DeskGrid.Children.Clear(); DeskGrid.RowDefinitions.Clear(); DeskGrid.ColumnDefinitions.Clear();
        List<VDesktop> desks; List<string> items; Guid? cur;
        try { desks = Desktops.List(); items = Desktops.Items(); cur = Desktops.Current(); }
        catch (Exception ex) { DeskGrid.Children.Add(new TextBlock { Text = ex.Message }); return; }
        if (desks.Count < 2)
        {
            DeskGrid.Children.Add(new TextBlock { Text = Loc.T("desk.one"), FontSize = 13, Foreground = (Brush)FindResource("Cyan"), TextWrapping = TextWrapping.Wrap });
            return;
        }
        DeskGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var _ in desks) DeskGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        void Cell(UIElement el, int row, int col) { Grid.SetRow(el, row); Grid.SetColumn(el, col); DeskGrid.Children.Add(el); }

        DeskGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Cell(new TextBlock { Text = Loc.T("desk.item"), FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 0, 0, 6) }, 0, 0);
        foreach (var d in desks)
        {
            var name = (d.Name.Length > 0 ? d.Name : Loc.F("desk.name", d.Index + 1)) + (d.Id == cur ? Loc.T("desk.current") : "");
            Cell(new TextBlock { Text = name, FontWeight = FontWeights.Bold, Foreground = d.Id == cur ? (Brush)FindResource("Pink") : (Brush)FindResource("Muted"), HorizontalAlignment = HorizontalAlignment.Center }, 0, d.Index + 1);
        }
        var row = 1;
        foreach (var item in items)
        {
            DeskGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Cell(new TextBlock { Text = item, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3) }, row, 0);
            foreach (var d in desks)
            {
                var key = d.Id.ToString();
                var hidden = S.DesktopHide.TryGetValue(key, out var list) && list.Contains(item, StringComparer.OrdinalIgnoreCase);
                var cb = new CheckBox { IsChecked = !hidden, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ToolTip = item };
                cb.Click += (_, _) =>
                {
                    if (!S.DesktopHide.TryGetValue(key, out var l)) S.DesktopHide[key] = l = new List<string>();
                    l.RemoveAll(x => string.Equals(x, item, StringComparison.OrdinalIgnoreCase));
                    if (cb.IsChecked != true) l.Add(item);
                    S.Save();
                    if (S.DesktopsOn) _main.ApplyDesktopNow();
                };
                Cell(cb, row, d.Index + 1);
            }
            row++;
        }
    }

    private void Desk_Click(object sender, RoutedEventArgs e)
    {
        _main.SetDesktops(!S.DesktopsOn);
        Refresh();
    }

    // ---------- player ----------

    private PlayerWindow? _player;

    public void OpenPlayer(string? file = null)
    {
        if (_player is { IsLoaded: true }) { _player.Activate(); return; }
        _player = new PlayerWindow(file) { Owner = _main };
        _player.Show();
    }

    // ---------- game mode ----------

    private List<RunningApp>? _apps;

    public void ShowGame() { _tool = "game"; Refresh(); }

    private void RefreshGame()
    {
        var st = GameMode.Load();
        var on = st?.Active == true;
        GameTitle.Text = Loc.T("tools.game");
        GameStatus.Text = on ? Loc.F("shoot.status.on", When(st!.Started)) : Loc.T("shoot.status.off");
        GameStatus.Foreground = on ? (Brush)FindResource("Pink") : (Brush)FindResource("Muted");
        GameIntro.Text = Loc.T("game.intro");
        GameAppsTitle.Text = Loc.T("game.apps");
        GameRefresh.Content = Loc.T("game.refresh");
        GameTorrents.Content = Loc.T("game.torrents"); GameTorrents.IsChecked = S.GameTorrents;
        var power = false;
        try { power = GameMode.PowerModeAvailable(); } catch { }
        GamePower.Content = Loc.T("game.power"); GamePower.IsChecked = S.GamePower;
        GamePower.Visibility = power ? Visibility.Visible : Visibility.Collapsed;
        GamePowerNa.Text = Loc.T("game.power.na");
        GamePowerNa.Visibility = power ? Visibility.Collapsed : Visibility.Visible;
        GameOneDrive.Content = Loc.T("game.onedrive"); GameOneDrive.IsChecked = S.GameOneDrive;
        GameRelaunch.Content = Loc.T("game.relaunch"); GameRelaunch.IsChecked = S.GameRelaunch;
        GameOnPlay.Content = Loc.T("game.onplay"); GameOnPlay.IsChecked = S.GameOnPlay;
        var wgm = true;
        try { wgm = GameMode.WindowsGameModeOn(); } catch { }
        GameWinRow.Visibility = wgm ? Visibility.Collapsed : Visibility.Visible;
        GameWinText.Text = Loc.T("game.wingm.off");
        GameWinButton.Content = Loc.T("game.wingm.open");
        GameButton.Content = on ? Loc.T("game.off") : Loc.T("game.on");
        foreach (var c in new Control[] { GameTorrents, GamePower, GameOneDrive, GameRelaunch, GameRefresh }) c.IsEnabled = !on;
        if (_tool == "game" && _apps == null && !on) LoadApps();
        ShowApps(on);
    }

    private void LoadApps()
    {
        try { _apps = GameMode.RunningApps(); } catch { _apps = new(); }
    }

    private void ShowApps(bool on)
    {
        GameApps.Children.Clear();
        if (on)
        {
            var closed = GameMode.Load()?.Closed ?? new();
            foreach (var a in closed) GameApps.Children.Add(new TextBlock { Text = "✓ " + a.Name, FontSize = 13, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 0, 18, 6) });
            return;
        }
        var list = (_apps ?? new()).Where(a => !a.Torrent).ToList();
        if (list.Count == 0) { GameApps.Children.Add(new TextBlock { Text = Loc.T("game.apps.empty"), FontSize = 13, Foreground = (Brush)FindResource("Muted") }); return; }
        foreach (var a in list)
        {
            var cb = new CheckBox
            {
                Content = Loc.F("game.app", a.Title, Size(a.Bytes)), Margin = new Thickness(0, 0, 18, 8),
                IsChecked = S.GameApps.Contains(a.Name, StringComparer.OrdinalIgnoreCase), Tag = a.Name,
            };
            cb.Click += (_, _) =>
            {
                S.GameApps.RemoveAll(x => string.Equals(x, a.Name, StringComparison.OrdinalIgnoreCase));
                if (cb.IsChecked == true) S.GameApps.Add(a.Name);
                S.Save();
            };
            GameApps.Children.Add(cb);
        }
    }

    private void GameRefresh_Click(object sender, RoutedEventArgs e) { LoadApps(); RefreshGame(); }

    private void GameOption_Click(object sender, RoutedEventArgs e)
    {
        S.GameTorrents = GameTorrents.IsChecked == true;
        S.GamePower = GamePower.IsChecked == true;
        S.GameOneDrive = GameOneDrive.IsChecked == true;
        S.GameRelaunch = GameRelaunch.IsChecked == true;
        S.GameOnPlay = GameOnPlay.IsChecked == true;
        S.Save();
    }

    private void GameWin_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl("ms-settings:gaming-gamemode");

    public void TurnOffGame() { if (GameMode.IsActive) Game_Click(this, new RoutedEventArgs()); }

    private async void Game_Click(object sender, RoutedEventArgs e)
    {
        GameButton.IsEnabled = false;
        var turnOn = !GameMode.IsActive;
        string msg;
        try
        {
            if (turnOn)
            {
                GameMessage.Text = Loc.T("game.working");
                var (freed, errors) = await Task.Run(() => GameMode.Enable(GameOptions(S, byPlay: false)));
                msg = Loc.F("game.done.on", Size(freed)) + (errors.Count > 0 ? "\n" + Loc.F("game.notclosed", string.Join(", ", errors)) : "");
            }
            else
            {
                var errors = await Task.Run(GameMode.Disable);
                msg = errors.Count > 0 ? Loc.F("game.error", string.Join("; ", errors)) : Loc.T("game.done.off");
                _apps = null;
            }
        }
        catch (Exception ex) { msg = ex.Message; }
        GameButton.IsEnabled = true;
        Refresh();
        _main.RefreshToolsDot();
        GameMessage.Text = msg;
    }

    public static GameMode.Options GameOptions(Settings s, bool byPlay) =>
        new(s.GameApps.ToList(), s.GameTorrents, s.GamePower, s.GameOneDrive, s.GameRelaunch, byPlay);

    // ---------- can my PC run it ----------

    private string? _pcModlistId;
    private PcResult? _pcResult;
    private string? _pcResultFor;

    private static List<Modlist> PcModlists => Catalog.Items.Where(m => m.IsReleased && m.PcCheck != null).ToList();

    private Modlist? PcCurrent => PcModlists.FirstOrDefault(m => m.Id == _pcModlistId) ?? PcModlists.FirstOrDefault(m => m.Id == _main.Selected.Id) ?? PcModlists.FirstOrDefault();

    /// <summary>Opens the PC check panel (e.g. from the developer test argument).</summary>
    public void ShowPc() { _tool = "pc"; Refresh(); }

    private void RefreshPc()
    {
        var m = PcCurrent;
        PcTitle.Text = Loc.T("tools.pc");
        PcButton.Content = Loc.T("pc.run");
        PcModlistRow.Children.Clear();
        PcButton.IsEnabled = m != null;
        if (m == null) { PcIntro.Text = Loc.T("pc.none"); return; }
        PcIntro.Text = Loc.T("pc.intro");
        PcModlistRow.Children.Add(new TextBlock { Text = Loc.T("backup.for"), FontSize = 13, Foreground = (Brush)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        foreach (var x in PcModlists)
        {
            var chip = new Button
            {
                Content = x.Title, Style = (Style)FindResource("SecondaryButton"), Height = 32, Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(0, 0, 8, 0), BorderBrush = x.Id == m.Id ? (Brush)FindResource("Pink") : (Brush)FindResource("Line"),
            };
            chip.Click += (_, _) => { _pcModlistId = x.Id; RefreshPc(); };
            PcModlistRow.Children.Add(chip);
        }
        ShowPcResult(_pcResultFor == m.Id ? _pcResult : null);
    }

    public void RunPcCheck() => Pc_Click(this, new RoutedEventArgs());

    private async void Pc_Click(object sender, RoutedEventArgs e)
    {
        var m = PcCurrent;
        if (m?.PcCheck == null) return;
        PcButton.IsEnabled = false;
        PcVerdict.Text = "";
        PcVerdictText.Text = Loc.T("pc.running");
        PcRows.Children.Clear();
        var installed = S.IsInstalled(m);
        var dir = S.InstallDir(m);
        try
        {
            var hw = await Task.Run(() => PcCheck.Read(dir));
            _pcResult = PcCheck.Evaluate(hw, m.PcCheck, m, installed, DateTime.Now);
            _pcResultFor = m.Id;
            ShowPcResult(_pcResult);
        }
        catch (Exception ex) { PcVerdictText.Text = ex.Message; }
        PcButton.IsEnabled = true;
    }

    private void ShowPcResult(PcResult? r)
    {
        PcRows.Children.Clear();
        if (r == null) { PcVerdict.Text = ""; PcVerdictText.Text = ""; return; }
        PcVerdict.Text = Loc.T(r.Verdict switch { CheckState.Ok => "pc.verdict.ok", CheckState.Warning => "pc.verdict.warn", _ => "pc.verdict.err" });
        PcVerdict.Foreground = r.Verdict switch
        {
            CheckState.Ok => (Brush)FindResource("Cyan"),
            CheckState.Warning => new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x3C)),
            _ => (Brush)FindResource("Pink"),
        };
        PcVerdictText.Text = Loc.T(r.Verdict switch { CheckState.Ok => "pc.verdict.ok.text", CheckState.Warning => "pc.verdict.warn.text", _ => "pc.verdict.err.text" });
        foreach (var row in r.Rows) PcRows.Children.Add(PcRowView(row));
    }

    private Border PcRowView(PcRow row)
    {
        var (mark, color) = row.State switch
        {
            CheckState.Ok => ("✓", (Brush)FindResource("Cyan")),
            CheckState.Warning => ("!", (Brush)new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x3C))),
            _ => ("✖", (Brush)FindResource("Pink")),
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = mark, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = color, VerticalAlignment = VerticalAlignment.Top });
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = row.Title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock { Text = row.Detail, FontSize = 12.5, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        if (!string.IsNullOrEmpty(row.AdviceText) && row.SoftId == null)
            text.Children.Add(new TextBlock { Text = row.AdviceText, FontSize = 12.5, Foreground = (Brush)FindResource("Cyan"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        var soft = row.SoftId == null ? null : Catalog.Software.FirstOrDefault(s => s.Id == row.SoftId);
        if (soft != null)
        {
            var b = new Button { Content = Loc.F("pc.open", soft.Name), ToolTip = row.AdviceText, Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Click += (_, _) => PlayService.OpenUrl(soft.Url);
            Grid.SetColumn(b, 2);
            grid.Children.Add(b);
        }
        return new Border { Background = (Brush)FindResource("CardActive"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8), Child = grid };
    }

    // ---------- recording mode ----------

    private string _tool = "backup";

    /// <summary>Opens the recording mode panel (e.g. from the start-up reminder).</summary>
    // ---------- Funky Screen ----------

    public void ShowScreen() { _tool = "screen"; Refresh(); }

    private void RefreshScreen()
    {
        ScreenTitle.Text = Loc.T("tools.screen");
        ScreenIntro.Text = Loc.T("screen.intro");
        ScreenAreaButton.Content = Loc.T("screen.area");
        ScreenFullButton.Content = Loc.T("screen.full");
        ScreenRecButton.Content = Loc.T(FunkyScreen.Recording ? "screen.rec.stop" : "screen.rec");
        ScreenHotkeys.Content = Loc.T("screen.hotkeys");
        ScreenHotkeys.IsChecked = S.ScreenHotkeys;
        ScreenKeys.Text = Loc.T("screen.keys");
        ScreenShotsDir.Content = Loc.T("screen.dir.shots");
        ScreenVideosDir.Content = Loc.T("screen.dir.videos");
        ScreenTip.Text = Loc.T("screen.tip");
    }

    private bool _screenBusy;

    /// <summary>Picture of the whole screen under the mouse (Ctrl+Shift+F).</summary>
    public void ScreenFull()
    {
        if (_screenBusy) return;
        try
        {
            using var bmp = FunkyScreen.InRealPixels(() => FunkyScreen.Grab(FunkyScreen.MonitorUnderMouse()));
            ScreenSaved(FunkyScreen.SavePng(bmp));
        }
        catch (Exception e) { ScreenError(e); }
    }

    /// <summary>Picture of a picked area (Ctrl+Shift+S).</summary>
    public async void ScreenArea()
    {
        if (_screenBusy) return;
        _screenBusy = true;
        try
        {
            using var bmp = await ScreenAreaPicker.PickAsync();
            if (bmp != null) ScreenSaved(FunkyScreen.SavePng(bmp));
        }
        catch (Exception e) { ScreenError(e); }
        finally { _screenBusy = false; }
    }

    /// <summary>Starts / stops the video of the screen under the mouse (Ctrl+Shift+R). FFmpeg comes with the player engine.</summary>
    public async void ScreenRecord()
    {
        if (_screenBusy) return;
        _screenBusy = true;
        try
        {
            if (FunkyScreen.Recording)
            {
                ScreenToast.RecordingBadge(null);
                var file = await FunkyScreen.StopRecordingAsync();
                if (file != null)
                {
                    try { Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { file }); } catch { }
                    ScreenToast.Saved(file, true, f => OpenPlayer(f));
                    ScreenMessage.Text = Loc.F("screen.saved.where", file);
                }
            }
            else
            {
                if (!PlayerEngine.Ready)
                {
                    ScreenMessage.Text = Loc.T("screen.engine");
                    await PlayerEngine.EnsureAsync(new Progress<(string Step, int Percent)>(p => ScreenMessage.Text = $"{p.Step} {p.Percent}%"), CancellationToken.None);
                    ScreenMessage.Text = "";
                }
                FunkyScreen.InRealPixels(() => { FunkyScreen.StartRecording(FunkyScreen.MonitorUnderMouse()); return 0; });
                ScreenToast.RecordingBadge(() => ScreenRecord());
            }
        }
        catch (Exception e) { ScreenToast.RecordingBadge(null); ScreenError(e); }
        finally { _screenBusy = false; Refresh(); }
    }

    private void ScreenSaved(string file)
    {
        try
        {
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.UriSource = new Uri(file); bi.EndInit();
            Clipboard.SetImage(bi);
        }
        catch { /* the clipboard may be busy, the file is saved anyway */ }
        var flaw = FlawWindow.Target(S, _main.Selected);
        ScreenToast.Saved(file, false, null, flaw == null ? null : f => FlawWindow.Open(_main, S, flaw, f));
        ScreenMessage.Text = Loc.F("screen.saved.where", file);
    }

    private void ScreenError(Exception e) => ScreenMessage.Text = Loc.F("screen.err", e.Message);

    private void ScreenArea_Click(object sender, RoutedEventArgs e) => ScreenArea();
    private void ScreenFull_Click(object sender, RoutedEventArgs e) => ScreenFull();
    private void ScreenRec_Click(object sender, RoutedEventArgs e) => ScreenRecord();
    private void ScreenShotsDir_Click(object sender, RoutedEventArgs e) => FunkyScreen.OpenFolder(FunkyScreen.ShotsDir);
    private void ScreenVideosDir_Click(object sender, RoutedEventArgs e) => FunkyScreen.OpenFolder(FunkyScreen.VideosDir);

    private void ScreenHotkeys_Click(object sender, RoutedEventArgs e)
    {
        S.ScreenHotkeys = ScreenHotkeys.IsChecked == true;
        S.Save();
        var ok = _main.ApplyScreenHotkeys();
        ScreenMessage.Text = ok ? "" : Loc.T("screen.keys.busy");
    }

    public void ShowShoot() { _tool = "shoot"; Refresh(); }
    public void ShowBackup() { _tool = "backup"; Refresh(); }

    private void RefreshShoot()
    {
        var state = RecordingMode.Load();
        var on = state?.Active == true;
        ShootTitle.Text = Loc.T("tools.shoot");
        ShootStatus.Text = on ? Loc.F("shoot.status.on", When(state!.Started)) : Loc.T("shoot.status.off");
        ShootStatus.Foreground = on ? (Brush)FindResource("Pink") : (Brush)FindResource("Muted");
        ShootIntro.Text = Loc.T("shoot.intro");
        ShootIcons.Content = Loc.T("shoot.icons"); ShootIcons.IsChecked = S.ShootIcons;
        ShootWallpaper.Content = Loc.T("shoot.wallpaper"); ShootWallpaper.IsChecked = S.ShootWallpaper;
        ShootWindows.Content = Loc.T("shoot.windows"); ShootWindows.IsChecked = S.ShootWindows;
        ShootTaskbar.Content = Loc.T("shoot.taskbar"); ShootTaskbar.IsChecked = S.ShootTaskbar;
        WallpaperText.Text = S.ShootWallpaperFile.Length > 0 ? Loc.F("shoot.wallpaper.own", Path.GetFileName(S.ShootWallpaperFile)) : Loc.T("shoot.wallpaper.brand");
        WallpaperPick.Content = Loc.T("shoot.wallpaper.pick");
        WallpaperBrand.Content = Loc.T("shoot.wallpaper.usebrand");
        WallpaperBrand.Visibility = S.ShootWallpaperFile.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var c in new Control[] { ShootIcons, ShootWallpaper, ShootWindows, ShootTaskbar, WallpaperPick, WallpaperBrand }) c.IsEnabled = !on;
        string warn = "";
        try { warn = !on && S.ShootWallpaper && RecordingMode.SpotlightWallpaper ? Loc.T("shoot.warn.spotlight") : ""; } catch { }
        ShootWarn.Text = warn;
        ShootWarn.Visibility = warn.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShootButton.Content = on ? Loc.T("shoot.off") : Loc.T("shoot.on");
        DndButton.Content = Loc.T("shoot.dnd");
        DndHint.Text = Loc.T("shoot.dnd.hint");
    }

    private void ShootOption_Click(object sender, RoutedEventArgs e)
    {
        S.ShootIcons = ShootIcons.IsChecked == true;
        S.ShootWallpaper = ShootWallpaper.IsChecked == true;
        S.ShootWindows = ShootWindows.IsChecked == true;
        S.ShootTaskbar = ShootTaskbar.IsChecked == true;
        S.Save();
        RefreshShoot();
    }

    private void WallpaperPick_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp" };
        if (dlg.ShowDialog(_main) != true) return;
        S.ShootWallpaperFile = dlg.FileName;
        S.Save();
        RefreshShoot();
    }

    private void WallpaperBrand_Click(object sender, RoutedEventArgs e)
    {
        S.ShootWallpaperFile = "";
        S.Save();
        RefreshShoot();
    }

    private void Dnd_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl("ms-settings:notifications");

    public void TurnOffShoot() { if (RecordingMode.IsActive) Shoot_Click(this, new RoutedEventArgs()); }

    /// <summary>Ctrl+Alt+F12 from anywhere.</summary>
    public void ToggleShoot() { if (ShootButton.IsEnabled) Shoot_Click(this, new RoutedEventArgs()); }

    private async void Shoot_Click(object sender, RoutedEventArgs e)
    {
        ShootButton.IsEnabled = false;
        var turnOn = !RecordingMode.IsActive;
        List<string> errors;
        try
        {
            if (turnOn)
            {
                var file = S.ShootWallpaperFile.Length > 0 && File.Exists(S.ShootWallpaperFile) ? S.ShootWallpaperFile : RecordingMode.BrandWallpaper();
                var o = new RecordingMode.Options(S.ShootIcons, S.ShootWallpaper, file, S.ShootWindows, S.ShootTaskbar);
                errors = await RunSta(() => RecordingMode.Enable(o));
                if (RecordingMode.IsActive) ModeGuard.Start(); // a crash or close of the launcher puts the desktop back
            }
            else errors = await RunSta(RecordingMode.Disable);
        }
        catch (Exception ex) { errors = new() { ex.Message }; }
        ShootButton.IsEnabled = true;
        Refresh();
        _main.RefreshToolsDot();
        ShootMessage.Text = errors.Count > 0 ? Loc.F("shoot.error", string.Join("; ", errors))
            : Loc.T(turnOn ? "shoot.done.on" : "shoot.done.off");
    }

    /// <summary>Shell COM objects want a single-threaded apartment; run off the UI thread so the window stays responsive.</summary>
    private static Task<T> RunSta<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>();
        var t = new Thread(() => { try { tcs.SetResult(f()); } catch (Exception ex) { tcs.SetException(ex); } });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        return tcs.Task;
    }

    private Border Row(Modlist m, BackupInfo b)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var pic = new Border { Width = 128, Height = 72, CornerRadius = new CornerRadius(8), Background = (Brush)FindResource("Panel"), Margin = new Thickness(0, 0, 14, 0) };
        var img = Preview(b.PreviewPath);
        if (img != null) pic.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        grid.Children.Add(pic);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = When(b.Date), FontSize = 15, FontWeight = FontWeights.Bold });
        text.Children.Add(new TextBlock { Text = Kind(b.Kind), FontSize = 12, Foreground = b.Kind == BackupKind.Auto ? (Brush)FindResource("Muted") : (Brush)FindResource("Cyan"), Margin = new Thickness(0, 2, 0, 0) });
        text.Children.Add(new TextBlock { Text = Loc.F("backup.line", b.Saves, Size(b.TotalBytes), Size(b.NewBytes)), FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(Small(Loc.T("backup.restore"), () => _ = Restore(m, b), pink: true));
        buttons.Children.Add(Small(Loc.T("backup.open"), () => PlayService.OpenFolder(Path.Combine(b.Dir, "files"))));
        // automatic backups are rotated by the launcher; manual and "before restore" ones only by the player
        if (b.Kind != BackupKind.Auto) buttons.Children.Add(Small(Loc.T("backup.delete"), () => Delete(m, b)));
        Grid.SetColumn(buttons, 2);
        grid.Children.Add(buttons);

        return new Border { Background = (Brush)FindResource("CardActive"), CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8), Child = grid };
    }

    private Button Small(string text, Action click, bool pink = false)
    {
        var b = new Button { Content = text, Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0), IsEnabled = !_busy };
        if (pink) b.BorderBrush = (Brush)FindResource("Pink");
        b.Click += (_, _) => click();
        return b;
    }

    private static BitmapImage? Preview(string? path)
    {
        if (path == null || !File.Exists(path)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad; // don't keep the file open (it may be deleted later)
            bmp.DecodePixelWidth = 256;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private void SetBusy(bool busy, string message)
    {
        _busy = busy;
        Message.Text = message;
        RefreshBackupKeepMessage();
    }

    private void RefreshBackupKeepMessage()
    {
        var msg = Message.Text;
        RefreshBackup();
        Message.Text = msg;
    }

    private async void Now_Click(object sender, RoutedEventArgs e)
    {
        var m = Current;
        if (m == null || _busy) return;
        if (BackupService.GameRunning(m)) { Message.Text = Loc.T("backup.running"); return; }
        SetBusy(true, Loc.T("backup.working"));
        string msg;
        try
        {
            var b = await BackupService.CreateAsync(S, m, BackupKind.Manual, CancellationToken.None);
            msg = b == null ? Loc.T("backup.nosaves") : Loc.F("backup.done", b.Saves);
        }
        catch (Exception ex) { msg = Loc.F("backup.error", ex.Message); }
        SetBusy(false, msg);
    }

    private async Task Restore(Modlist m, BackupInfo b)
    {
        if (_busy) return;
        if (BackupService.GameRunning(m)) { Message.Text = Loc.T("backup.running"); return; }
        if (Views.Dialog.Show(_main, Loc.F("backup.restore.confirm", When(b.Date)), Loc.T("backup.restore"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        SetBusy(true, Loc.T("backup.restoring"));
        string msg;
        try
        {
            await BackupService.RestoreAsync(S, m, b, CancellationToken.None);
            msg = Loc.F("backup.restored", When(b.Date));
        }
        catch (Exception ex) { msg = Loc.F("backup.restore.error", ex.Message); }
        SetBusy(false, msg);
    }

    private void Delete(Modlist m, BackupInfo b)
    {
        if (_busy) return;
        if (Views.Dialog.Show(_main, Loc.F("backup.delete.confirm", When(b.Date)), Loc.T("backup.delete"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try { BackupService.Delete(S, m, b); Message.Text = ""; }
        catch (Exception ex) { Message.Text = ex.Message; }
        RefreshBackupKeepMessage();
    }

    private void Auto_Click(object sender, RoutedEventArgs e)
    {
        S.AutoBackup = AutoCheck.IsChecked == true;
        S.Save();
    }

    private void Saves_Click(object sender, RoutedEventArgs e)
    {
        var dir = Current?.ResolveSaveFolder();
        if (dir != null) PlayService.OpenFolder(dir);
    }

    private void Dir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("backup.changedir") };
        if (dlg.ShowDialog(_main) != true) return;
        S.BackupDir = dlg.FolderName;
        S.Save();
        Message.Text = "";
        RefreshBackup();
    }

    private static string Kind(BackupKind k) => k switch
    {
        BackupKind.Manual => Loc.T("backup.kind.manual"),
        BackupKind.BeforeRestore => Loc.T("backup.kind.beforerestore"),
        _ => Loc.T("backup.kind.auto"),
    };

    public static string When(DateTime d)
    {
        var time = d.ToString("HH:mm");
        if (d.Date == DateTime.Today) return Loc.F("date.today", time);
        if (d.Date == DateTime.Today.AddDays(-1)) return Loc.F("date.yesterday", time);
        return d.ToString("dd.MM.yyyy HH:mm");
    }

    public static string Size(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} {(Loc.Lang == "en" ? "GB" : "ГБ")}"
        : $"{Math.Max(0, bytes) / (double)(1L << 20):0.#} {(Loc.Lang == "en" ? "MB" : "МБ")}";
}
