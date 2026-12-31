// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;
using FunkyLauncher.Views;

namespace FunkyLauncher;

public partial class MainWindow : Window
{
    public Settings Settings { get; } = Settings.Load();

    /// <summary>The modlist shown on Home / Install / Settings.</summary>
    /// <summary>The selected modlist; for a tile with variants (Neon Nights 2.5 / 2.51 beta) the variant the tile stands for now.</summary>
    public Modlist Selected => Services.Variants.Resolve(Settings, Catalog.Find(Settings.SelectedId) ?? Catalog.Tiles.First());

    private readonly HomeView _home;
    private readonly LibraryView _library;
    private readonly SetupView _setup;
    /// <summary>Stage 1: a modlist install, update or file check is running; the launcher must not restart for its update.</summary>
    public bool InstallRunning => _setup.IsBusy || GtaWindow.Installing || _resuming || Services.GtaBackground.Running
        // an install that goes on by itself counts as running (no launcher update offered meanwhile); until the start
        // has looked at them, the unfinished ones count too
        || !_startLooked && Settings.InstallRuns.Any(r => r.Value.State == Services.InstallState.Run && Catalog.Find(r.Key) != null);
    private bool _resuming, _startLooked;
    private readonly SoftView _soft;
    private readonly ToolsView _tools;
    private readonly SettingsView _settingsView;

    private double _uiScale = 1;

    /// <summary>How much larger the launcher draws itself on a big window (1 = as on a laptop); the other windows follow it.</summary>
    public static double UiScale { get; private set; } = 1;

    private void ScaleToWindow()
    {
        if (Content is not FrameworkElement root || ActualWidth <= 0) return;
        // sizes are in Windows' own units, so the system scale (150%, 200%) is already in them: never larger twice.
        // A laptop or 1920×1080 (up to 1600×1080 of room) stays as it was; 2.2 at most (ultra-wide screens).
        // shots at a 4K layout: Windows keeps the off-screen window within the screen height, the scale follows the asked height
        var h = ShotsMode ? Math.Max(ActualHeight, _shotBaseHeight) : ActualHeight;
        var s = Math.Clamp(Math.Min(ActualWidth / 1600.0, h / 1080.0), 1.0, 2.2);
        if (s < 1.05) s = 1; // 1920×1080 maximized: no change
        if (Math.Abs(s - _uiScale) < 0.02) return;
        _uiScale = UiScale = s;
        root.LayoutTransform = s > 1.0001 ? new System.Windows.Media.ScaleTransform(s, s) : null;
    }

    /// <summary>every other window (the Mods window, dialogs, manual download, the update window) is drawn
    /// as much larger as the main one, otherwise a big launcher opens tiny windows on a 4K screen.</summary>
    private static void ScaleOtherWindow(object sender, RoutedEventArgs e)
    {
        if (sender is MainWindow || sender is not Window w || UiScale <= 1.0001) return;
        if (w.Content is not FrameworkElement c || c.LayoutTransform is System.Windows.Media.ScaleTransform) return;
        var s = UiScale;
        c.LayoutTransform = new System.Windows.Media.ScaleTransform(s, s);
        var area = SystemParameters.WorkArea;
        if (w.SizeToContent is SizeToContent.Manual or SizeToContent.Height && !double.IsNaN(w.Width)) w.Width = Math.Min(w.Width * s, area.Width);
        if (w.SizeToContent is SizeToContent.Manual or SizeToContent.Width && !double.IsNaN(w.Height)) w.Height = Math.Min(w.Height * s, area.Height);
        if (w.MinWidth > 0) w.MinWidth = Math.Min(w.MinWidth * s, area.Width);
        if (w.MinHeight > 0) w.MinHeight = Math.Min(w.MinHeight * s, area.Height);
        if (!double.IsInfinity(w.MaxWidth)) w.MaxWidth = Math.Min(w.MaxWidth * s, area.Width);
        w.MaxHeight = double.IsInfinity(w.MaxHeight) ? area.Height : Math.Min(w.MaxHeight * s, area.Height);
        // keep it centred on its owner (or the screen) at the new size
        w.Dispatcher.BeginInvoke(() =>
        {
            var o = w.Owner;
            double cx = o != null ? o.Left + o.ActualWidth / 2 : area.Left + area.Width / 2, cy = o != null ? o.Top + o.ActualHeight / 2 : area.Top + area.Height / 2;
            if (o is { WindowState: WindowState.Maximized }) { cx = area.Left + area.Width / 2; cy = area.Top + area.Height / 2; }
            w.Left = Math.Max(area.Left, cx - w.ActualWidth / 2);
            w.Top = Math.Max(area.Top, cy - w.ActualHeight / 2);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public MainWindow()
    {
        InitializeComponent();
        // (4K monitor at 100%: tiny text, the news ate the screen): a big window draws the whole layout larger,
        // as on a laptop screen, instead of stretching it thin; the layout keeps at least 1600×1000 of its own room
        SizeChanged += (_, _) => ScaleToWindow();
        EventManager.RegisterClassHandler(typeof(Window), LoadedEvent, new RoutedEventHandler(ScaleOtherWindow));
        if (string.IsNullOrEmpty(Settings.Language)) Settings.Language = Loc.DefaultLang();
        Loc.Set(Settings.Language);
        Catalog.LoadBuiltIn();
        Services.Variants.AfterSplit(Settings);
        // 0.1.19: a player back on the previous version keeps using that version's own lists
        Addons.InstalledListsDir = id => Catalog.Find(id) is { } ml ? Services.ModlistRollback.InstalledLists(Settings, ml) : null;
        Modlist.InstallDirOf = m => Settings.InstallDir(m);
        Addons.LangById = id => Settings.LangOf(id); // separators in Latin only for an English modlist
        Services.SeparateBuild.AfterStart(Settings, Catalog.Items); // a launcher closed during a separate install: the build the player had
        Services.SeparateBuild.KeepOld(Settings, Catalog.Items); // variant "в": "Funky's modlist" from before our own mods stays as "Current"
        // (existing players): each installed modlist keeps its choices in its own folder too (an older launcher drops them)
        Settings.Folders = () => Catalog.Items.Select(m => (m.Id, Settings.InstallDir(m))).ToList();
        try { Settings.RestoreFromFolders(); } catch (Exception ex) { Services.AppLog.Write("settings from folders: " + ex.Message); }

        _home = new HomeView(this);
        _library = new LibraryView(this);
        _setup = new SetupView(this);
        _soft = new SoftView();
        _tools = new ToolsView(this);
        _settingsView = new SettingsView(this);

        (Loc.Lang == "en" ? LangEn : LangRu).IsChecked = true;
        if (AppConfig.NexusEdition) LangSwitch.Visibility = Visibility.Collapsed; // English only, no RU/EN switch
        Loc.Changed += ApplyTexts;
        ApplyTexts();
        Page.Content = _home;
        _catalogRefresh = RefreshCatalogAsync(); // kept only so the shots mode can wait for it (links report)
        _variantsFound = DetectVariantsAsync();
        Activated += (_, _) => RefreshNexus(); // e.g. after logging in through Wabbajack
        Services.NexusPremiumCheck.Changed += () => Dispatcher.BeginInvoke(new Action(RefreshNexus));
        // 0.1.19: the Nexus login (Wabbajack writes its file) is noticed by itself, whatever button started it and
        // even while the launcher window stays in the background — a File.Exists every 2 s costs nothing
        _nexusWatch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _nexusWatch.Tick += (_, _) => WatchNexus();
        _nexusWatch.Start();
        RestoreWindow();
        Closing += (_, e) =>
        {
            if (!_shotsMode) SaveWindow();
            // the launcher closes for good (not to the tray): recording mode must not outlive it
            if ((!TrayOn || _exiting) && RecordingMode.IsActive)
            {
                try
                {
                    var t = new Thread(() => RecordingMode.Disable());
                    t.SetApartmentState(ApartmentState.STA);
                    t.Start();
                    t.Join(5000);
                }
                catch { }
            }
            // Funky Desktops and "Play …" keep working in the tray when the window is closed
            if (TrayOn && !_exiting) { e.Cancel = true; Hide(); ShowTrayHintOnce(); }
        };
        // the main window really closed (not hidden to the tray) ends
        // the launcher, whatever other window is still made somewhere (one never shown kept it running with no tray icon)
        Closed += (_, _) =>
        {
            if (_shotsMode) return;
            AppLog.Write("launcher closed by its window: exiting");
            _tray?.Dispose(); _tray = null;
            Application.Current?.Shutdown();
        };
        ContentRendered += (_, _) =>
        {
            if (_shotsMode) return;
            // started by a modlist's small installer: open that modlist's install page right away
            var startArgs = Environment.GetCommandLineArgs();
            if (startArgs.Contains("--from-setup")) EnsureDesktopShortcut();
            if (OpenId(startArgs) is { } open) OpenModlist(open);
            ShowPrivacyNoticeOnce();
            Views.StatsConsentWindow.AskIfNeeded(this, Settings); // nothing is sent before "Allow"
            Services.Stats.Opened(Settings);
            Application.Current.Exit += (_, _) => Services.Stats.Closed();
            RemindRecordingMode(); RemindGameMode();
            _ = ResumeUnfinishedAsync().ContinueWith(_ => Dispatcher.InvokeAsync(SubscribeLaterAsync), TaskScheduler.Default);
        };
        SourceInitialized += (_, _) => RegisterShootHotkey();

        // developer test: FunkyLauncher.exe --test-manual N → manual download of the N smallest Nexus files into %TEMP%
        var args = Environment.GetCommandLineArgs();
        // developer tool: FunkyLauncher.exe --shots [folder] → PNG of the main pages (RU + EN) for the design team, then closes
        SetupShots(args);
        // Funky Desktops is a test only for Funky: turned on once with --enable-desktops
        // Funky Desktops is out of the launcher until it is redone — off for everyone, every icon we hid comes back
        if (Settings.DesktopsOn) { Settings.DesktopsOn = false; Settings.Save(); }
        StartDesktops(); // with DesktopsOn false this only puts back icons left hidden
        RebuildTray(); // "Play …" in the tray
        if (!AppConfig.NexusEdition && Settings.HomeBg.Length > 0) try { _home.SetHeroBackground(Settings.HomeBg); } catch { } // the player's own home wallpaper
        Settings.Installed += (_, _, _, _) => Dispatcher.BeginInvoke(RebuildTray);
        TrayItems.Changed += () => Dispatcher.BeginInvoke(RebuildTray); // e.g. "Cancel the shutdown" after the game
        var i = Array.IndexOf(args, "--test-manual");
        // "--test-manual N big" → N-1 smallest files + one file of about 500 MB (slow download test)
        // developer test: FunkyLauncher.exe --test-problem → shows the "game crashed" window
        // developer test: FunkyLauncher.exe --test-pccheck → opens Tools → "Can my PC run it?" and runs the check
        // developer test: FunkyLauncher.exe --test-gamemode → opens Tools → Game mode (nothing is closed)
        if (args.Contains("--test-gamemode"))
            ContentRendered += (_, _) => { NavTools.IsChecked = true; _tools.ShowGame(); };
        // developer test: FunkyLauncher.exe --test-player [file] → opens Funky Player (with the file)
        var pi = Array.IndexOf(args, "--test-player");
        if (pi >= 0)
            ContentRendered += (_, _) => { NavTools.IsChecked = true; _tools.OpenPlayer(pi + 1 < args.Length ? args[pi + 1] : null); };
        // developer test: FunkyLauncher.exe --test-voice <modlistId> <file> [on|off] → the "I already have it" voice-over check and
        // install without the file window (or only the switch), the result into launcher.log, then closes. For a test copy of the data only.
        var vi = Array.IndexOf(args, "--test-voice");
        if (vi >= 0 && vi + 2 < args.Length)
            ContentRendered += async (_, _) =>
            {
                try
                {
                    var vm = Catalog.Items.First(x => x.Id == args[vi + 1]);
                    if (args[vi + 2] is "on" or "off") { VoiceImport.SetOn(Settings, vm, args[vi + 2] == "on"); AppLog.Write("test-voice: switched " + args[vi + 2]); }
                    else AppLog.Write("test-voice: " + await VoiceImport.ImportAsync(Settings, vm, args[vi + 2], CancellationToken.None));
                    AppLog.Write("test-voice: ours=" + (VoiceImport.Ours(vm) is { } e ? (e.On ? "on" : "off") : "none") + " foreign=" + (VoiceImport.Foreign(Settings, vm) ?? "none"));
                }
                catch (Exception ex) { AppLog.Write("test-voice failed: " + ex); }
                Application.Current.Shutdown();
            };
        // developer test: FunkyLauncher.exe --test-desktops → opens Tools → Funky Desktops (changes nothing)
        if (args.Contains("--test-desktops"))
            ContentRendered += (_, _) => { NavTools.IsChecked = true; _tools.ShowDesktops(); };
        // developer test: FunkyLauncher.exe --test-addon → opens the 18+ add-on window for the selected modlist (changes nothing by itself)
        if (args.Contains("--test-addon"))
            ContentRendered += (_, _) =>
            {
                NavLibrary.IsChecked = true;
                if (Addons.Adult(Selected.Id) is { } a) new AddonWindow(Settings, Selected, a) { Owner = this }.Show();
            };
        if (args.Contains("--test-pccheck"))
            ContentRendered += (_, _) => { NavTools.IsChecked = true; _tools.ShowPc(); _tools.RunPcCheck(); };
        // developer test: FunkyLauncher.exe --test-web → the built-in browser opens Nexus for 15 s, then says whether it worked
        // (0.1.17: run "as administrator" to check WebView2 with administrator rights)
        if (args.Contains("--test-web"))
            ContentRendered += async (_, _) =>
            {
                var bw = new BrowserWindow("https://www.nexusmods.com/") { Owner = this };
                bw.Show();
                await Task.Delay(15000);
                var result = $"admin token: {LowRights.IsAdminToken()}, WebView2 {WebProfile.RuntimeVersion() ?? "none"}, failed: {bw.WebFailed}, page: {bw.WebSource ?? "-"}";
                AppLog.Write("test-web: " + result);
                Dialog.Show(this, result, "--test-web", MessageBoxButton.OK, MessageBoxImage.Information);
            };
        if (args.Contains("--test-problem"))
            Loaded += (_, _) => new LaunchProblemWindow(new LaunchReport(LaunchResult.Crashed, TimeSpan.FromMinutes(7), @"C:\Games\NeonNights\overwrite\red4ext\...\crash-test.txt"), Settings.PreviousOf(Selected)) { Owner = this }.ShowDialog();
        if (i >= 0) Loaded += (_, _) => TestManual(i + 1 < args.Length && int.TryParse(args[i + 1], out var n) ? n : 2,
                                                   args.Contains("big"));
    }

    /// <summary>
    /// an install or update the launcher was closed in the middle of (or the PC
    /// restarted) goes on by itself when the launcher opens. Not after "Pause", not while the game runs, not before Nexus' limit
    /// is over; nothing is added to the Windows start-up.
    /// </summary>
    private System.Windows.Threading.DispatcherTimer? _limitTimer;

    /// <summary>Nexus asked to wait (its limit) and the player did not pause: once its time is over the install goes on
    /// by itself while the launcher is open (closed: at its next start, as any unfinished install).</summary>
    internal void ResumeAfterLimit()
    {
        if (_shotsMode || Settings.NexusWaitUntil is not { } until) return;
        _limitTimer?.Stop();
        var wait = until - DateTime.Now;
        if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
        _limitTimer = new System.Windows.Threading.DispatcherTimer { Interval = wait + TimeSpan.FromSeconds(5) };
        _limitTimer.Tick += async (_, _) =>
        {
            _limitTimer?.Stop();
            _limitTimer = null;
            if (_setup.IsBusy || Views.GtaWindow.Installing) return;
            AppLog.Write("Nexus limit is over: the unfinished install goes on by itself");
            await ResumeUnfinishedAsync();
        };
        _limitTimer.Start();
    }

    private async Task ResumeUnfinishedAsync()
    {
        if (_shotsMode) { _startLooked = true; return; } // the shots never install nor download
        // GTA V: only its archives' download goes on by itself; the game folder is written only by the player's button
        if (Catalog.Items.FirstOrDefault(x => x.Installer == "gta") is { } gta)
            Services.GtaBackground.Start(Settings, gta, text => Dispatcher.BeginInvoke(() => Views.ScreenToast.Message("Funky Launcher", text)));
        if (Settings.NexusWaitUntil is { } lim && lim > DateTime.Now && Settings.InstallRuns.Values.Any(r => r.State == Services.InstallState.Run)) ResumeAfterLimit();
        var next = Services.InstallState.ToResume(Settings, Catalog.Items, Services.BackupService.GameRunning, DateTime.Now);
        _resuming = next != null;
        _startLooked = true;
        if (next is not { } m) return;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1.5)); // the window is on screen first
            Select(m);
            ShowSetup();
            if (Page.Content == _setup && Selected.Id == m.Id) await _setup.ResumeAsync();
        }
        catch (Exception ex) { AppLog.Write("unfinished install: " + ex.Message); }
        finally { _resuming = false; }
    }

    /// <summary>
    /// after a first install the window waits for the next start of
    /// the launcher, comes once, never over a running install and never before the first PLAY of that modlist. RU once per modlist,
    /// EN once ever, as before.
    /// </summary>
    private async Task SubscribeLaterAsync()
    {
        if (Settings.SubscribePending.Count == 0 || _shotsMode) return;
        await Task.Delay(TimeSpan.FromSeconds(3)); // after the start's own notes
        if (InstallRunning || OwnedWindows.Count > 0 || !IsVisible) return;
        var id = Settings.SubscribePending.FirstOrDefault(Settings.PlayedOnce.Contains);
        if (id == null) return;
        Settings.SubscribePending.Remove(id);
        Settings.Save();
        Views.SubscribeWindow.ShowOnce(this, id);
    }

    /// <summary>Opens where it was closed last time, if that place is still on a screen.</summary>
    private void RestoreWindow()
    {
        var s = Settings;
        if (s.WindowWidth is double w && s.WindowHeight is double h && s.WindowLeft is double l && s.WindowTop is double t)
        {
            var visible = l + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
                          && t + 50 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight
                          && l + w - 100 > SystemParameters.VirtualScreenLeft && t >= SystemParameters.VirtualScreenTop - 10;
            if (visible)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l; Top = t;
                Width = Math.Max(MinWidth, w); Height = Math.Max(MinHeight, h);
            }
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    private void SaveWindow()
    {
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        Settings.WindowLeft = r.Left; Settings.WindowTop = r.Top;
        Settings.WindowWidth = r.Width; Settings.WindowHeight = r.Height;
        Settings.WindowMaximized = WindowState == WindowState.Maximized;
        Settings.Save();
    }

    private void TestManual(int count, bool big)
    {
        var file = Settings.ResolveWabbajack(Selected);
        if (file == null) return;
        var dir = Path.Combine(Path.GetTempPath(), "FunkyManualTest");
        var all = ManualQueue.Build(file, dir).OrderBy(x => x.Size).ToList();
        var items = all.Take(big ? count - 1 : count).ToList();
        if (big && all.Count > 0) items.Add(all.OrderBy(x => Math.Abs(x.Size - 500L * 1024 * 1024)).First());
        new ManualDownloadWindow(items, dir) { Owner = this }.ShowDialog();
    }

    /// <summary>Settings → privacy switches changed.</summary>
    public void OnPrivacyChanged()
    {
        _home.ReloadNews();
        if (Settings.UpdateCatalog) _ = RefreshCatalogAsync();
    }

    /// <summary>First start: tell what the launcher connects to and where to turn it off.</summary>
    private void ShowPrivacyNoticeOnce()
    {
        if (Settings.PrivacyNoticeShown) return;
        Views.Dialog.Show(this, Loc.T(AppConfig.NexusEdition ? "privacy.notice.nexus" : "privacy.notice"), Loc.T("settings.privacy"), MessageBoxButton.OK, MessageBoxImage.Information);
        Settings.PrivacyNoticeShown = true;
        Settings.Save();
    }

    /// <summary>the install page switches to the variant for the game found only when it shows another variant of
    /// that tile, no install runs, and the tile now stands for another one (a variant the player picked himself stays: Resolve keeps it).</summary>
    internal static bool FollowGame(bool busy, string shownId, Modlist now) =>
        !busy && Services.Variants.Has(now) && shownId.Length > 0 && shownId != now.Id
        && Core.Catalog.VariantsOf(now).Any(v => v.Id == shownId);

    /// <summary>Neon in one tile: the game version decides which variant the tile shows; looked up once per start.</summary>
    private Task _variantsFound = Task.CompletedTask;
    private async Task DetectVariantsAsync()
    {
        try
        {
            if (_catalogRefresh is { } c) await c;
            if (!await Services.Variants.DetectAsync(CancellationToken.None)) return;
            _home.Refresh();
            if (Page.Content != _setup) _library.Refresh();
            // the install page opened before the game was found showed the tile's first variant while
            // Selected now resolves to the one for the game found: the page follows (an install running keeps its page)
            else if (FollowGame(_setup.IsBusy, _setup.ShownId, Selected)) { Services.AppLog.Write($"variants: the page now shows {Selected.Id} (game found)"); _setup.ResetForModlist(); _setup.OnShown(); }
        }
        catch (Exception ex) { Services.AppLog.Write("variants: " + ex.Message); }
    }

    private async Task RefreshCatalogAsync()
    {
        if (!Settings.UpdateCatalog) return; // privacy: use the cached / built-in catalog only
        if (AppConfig.NexusEdition) return; // Nexus version: modlists update only with a new launcher file on Nexus
        if (await Catalog.RefreshAsync(CancellationToken.None))
        {
            Services.Variants.AfterSplit(Settings);
            Services.SeparateBuild.KeepOld(Settings, Catalog.Items);
            _home.Refresh();
            _library.Refresh();
            _soft.Refresh();
            _tools.Refresh();
        }
        // the repair of DreamVoice switched off in the data: the author's original goes back without a new launcher
        await Task.Run(() => { try { Services.VoiceRepair.AfterCatalog(Settings); } catch (Exception ex) { Services.AppLog.Write("voice-over, after the list: " + ex.Message); } });
        // language packs and 18+ lists: fixes arrive without a new launcher
        await Addons.RefreshOnlineAsync(Catalog.Items.Select(m => m.Id), CancellationToken.None);
        // (existing players): an older installed version with no copy of its lists gets them now
        foreach (var m in Catalog.Items.ToList())
            try { await Services.ModlistRollback.FillMissingListsAsync(Settings, m, CancellationToken.None); } catch { }
    }

    public void ApplyTexts()
    {
        NavHome.Content = Loc.T("nav.home");
        NavLibrary.Content = Loc.T("nav.library");
        NavSoft.Content = Loc.T("nav.soft");
        Views.Glass.SetSub(NavSoft, Loc.T("nav.soft.sub")); // iOS style 11.12: a small second line under the menu row
        Views.Glass.SetSub(NavTools, Loc.T("nav.tools.sub"));
        RefreshToolsDot();
        NavSettings.Content = Loc.T("nav.settings");
        RefreshNexus();
    }

    // iOS style 11.12: the "Site" button left the side panel (the site is a small icon in the home header); the handler stays
    private void SiteSide_Click(object sender, RoutedEventArgs e)
    {
        try { Services.PlayService.OpenUrl(SiteLinks.Home); } catch { }
    }

    private Views.AuthorsView? _authors;

    /// <summary>Stage 4: the "Mod authors" page (not one of the menu pages).</summary>
    public void ShowAuthors(bool focusSearch = false)
    {
        _authors ??= new Views.AuthorsView(this);
        foreach (var n in new[] { NavHome, NavLibrary, NavSoft, NavTools, NavSettings }) n.IsChecked = false;
        _authors.Refresh();
        Page.Content = _authors;
        if (focusSearch) _authors.FocusSearch();
    }

    private void AuthorsSide_Click(object sender, RoutedEventArgs e) => ShowAuthors();

    private readonly Dictionary<string, Views.ToolPage> _toolPages = new();

    /// <summary>Style v5: a free tool on a page of its own (the wishlist, voting) — opened from the side column.</summary>
    public void ShowToolPage(string id)
    {
        if (!_toolPages.TryGetValue(id, out var p)) _toolPages[id] = p = new Views.ToolPage(id);
        foreach (var n in new[] { NavHome, NavLibrary, NavSoft, NavTools, NavSettings }) n.IsChecked = false;
        p.Refresh();
        Page.Content = p;
    }

    private void WishSide_Click(object sender, RoutedEventArgs e) => ShowToolPage("wish");
    private void VoteSide_Click(object sender, RoutedEventArgs e) => ShowToolPage("vote");

    private Views.AboutView? _about;

    /// <summary>Funky (17): "About" is a page inside the launcher (the site's text), not a link to the site.</summary>
    public void ShowAbout()
    {
        _about ??= new Views.AboutView(this);
        foreach (var n in new[] { NavHome, NavLibrary, NavSoft, NavTools, NavSettings }) n.IsChecked = false;
        _about.Refresh();
        Page.Content = _about;
    }

    private void AboutSide_Click(object sender, RoutedEventArgs e) => ShowAbout();

    private void PlayersChat_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.Social.PlayersChat);

    private void SupportSide_Click(object sender, RoutedEventArgs e) =>
        PlayService.OpenSupportChat("", Settings, Selected);

    private readonly System.Windows.Threading.DispatcherTimer _nexusWatch;
    private bool? _nexusSeen;
    private bool _nexusAsked; // the three-step window was shown: a toast when the login arrives

    internal void NexusAsked() => _nexusAsked = true;

    /// <summary>The login file appeared or disappeared: the side panel, the library and the install checks follow.</summary>
    private void WatchNexus()
    {
        var ok = WabbajackService.IsNexusLoggedIn;
        if (_nexusSeen == ok) return;
        var first = _nexusSeen == null;
        _nexusSeen = ok;
        if (first) return; // the state at start is drawn by ApplyTexts
        RefreshNexus();
        if (ok) Services.AddonService.NewRun("Nexus login"); // a new login (maybe with Premium) tries every file by itself again
        if (Page.Content == _library) _library.Refresh();
        _setup.NexusChanged(ok);
        // the player is probably still in Wabbajack or the browser: tell them there, on top of everything
        if (ok && _nexusAsked) { _nexusAsked = false; Views.ScreenToast.Message(Loc.T("nexus.toast.done"), Loc.T("nexus.toast.done.text")); }
    }

    public void RefreshNexus()
    {
        SupportSideButton.Content = Loc.Lang == "en" ? "Support" : "Поддержка"; // Design r3
        PlayersChatButton.Content = Loc.Lang == "en" ? "Players' chat" : "Чат игроков";
        PlayersChatButton.ToolTip = Loc.Lang == "en" ? null : Loc.T("players.chat.tip"); // the Russian chat is the FunkyPlayTV channel's chat
        PlayersChatButton.Visibility = !AppConfig.NexusEdition && Catalog.Social.PlayersChat.StartsWith("https://") ? Visibility.Visible : Visibility.Collapsed; // EN: Discord since 11.12
        AboutSideButton.Content = Loc.T("about.side");
        AboutSideButton.ToolTip = Loc.T("about.side.tip");
        AboutSideButton.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // never in the Nexus version
        AuthorsSideButton.Content = Loc.Lang == "en" ? "Mod authors" : "Авторы модов"; // // stage 4
        AuthorsSideButton.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // never in the Nexus version
        WishSideButton.Content = Loc.Lang == "en" ? "Game deals" : "Скидки на игры"; // (15 → A)
        VoteSideButton.Content = Loc.Lang == "en" ? "Voting" : "Голосование";
        WishSideButton.Visibility = Services.Build.BuildTools.List.Any(t => t.Id == "wish") ? Visibility.Visible : Visibility.Collapsed; // off in the Nexus version
        VoteSideButton.Visibility = Services.Build.BuildTools.List.Any(t => t.Id == "vote") ? Visibility.Visible : Visibility.Collapsed;
        // Nexus version: no Software page (winget), no built-in browser
        NavSoft.Visibility = BrowserButton.Visibility = SupportSideButton.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        var ok = WabbajackService.IsNexusLoggedIn;
        NexusStatus.Text = "● " + Loc.T(ok ? "nexus.side.ok" : "nexus.side.no"); // iOS style 11.12: the status in words, green when logged in
        // (variant "в"): what the login check found, once it ran (one file after the player's click)
        // (the side column is narrow: "Nexus: Premium" / "Nexus: no Premium" instead of "logged in", which the tooltip still says)
        if (ok && Services.NexusPremiumCheck.Current is var pc && pc != Services.NexusPremium.Unknown)
            NexusStatus.Text = "● Nexus: " + Loc.T(pc == Services.NexusPremium.Yes ? "nexus.side.premium" : "nexus.side.free");
        NexusCard.ToolTip = Loc.T(ok ? "check.nexus.ok" : "check.nexus.no") + " · " + Loc.T(ok ? "nexus.logout" : "nexus.login");
        NexusStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, ok ? "Ok" : "Pink");
        NexusAction.Text = Loc.T(ok ? "nexus.logout" : "nexus.login");
    }

    private BrowserWindow? _browser;

    private void Browser_Click(object sender, RoutedEventArgs e)
    {
        if (_browser is { IsLoaded: true }) { _browser.Activate(); return; }
        _browser = new BrowserWindow(AppConfig.BrowserHome) { Owner = this };
        _browser.Show();
    }

    private void Nexus_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (WabbajackService.IsNexusLoggedIn)
        {
            if (Views.Dialog.Show(this, Loc.T("nexus.logout.confirm"), Loc.T("nexus.logout.title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try { WebProfile.LogOutNexus(); }
            catch (Exception ex) { Views.Dialog.Show(this, Loc.F("nexus.logout.error", ex.Message), "Funky Launcher"); }
        }
        else
        {
            if (!Views.NexusLoginWindow.Ask(this)) return;
            _nexusAsked = true;
            if (WabbajackService.FindGui() == null)
            {
                // a new player: Wabbajack is downloaded first, with progress on the install page
                ShowSetup();
                _setup.StartNexusLogin();
                return;
            }
            PlayService.OpenWabbajackGui();
            _setup.WaitForNexusLogin(); // once the login arrives, the install page checks it (one file)
        }
        RefreshNexus();
        _library.Refresh();
    }

    // ---- "--open <modlistId>": a modlist's small installer (PlayGround file) starts the launcher on that modlist
    private static string OpenRequestFile => Path.Combine(AppConfig.DataDir, "open-request.txt");

    private static string? OpenId(string[] args)
    {
        var i = Array.IndexOf(args, "--open");
        if (i < 0) i = Array.IndexOf(args, "--play"); // a shortcut "straight into the game" (Tools → Modlist)
        if (i < 0 || i + 1 >= args.Length) return null;
        var id = args[i + 1].Trim();
        if (!args.Contains("--play") || AppConfig.NexusEdition) return id; // the Nexus version: a shortcut only opens the modlist
        var p = Array.IndexOf(args, "--profile");
        return "play:" + id + (p >= 0 && p + 1 < args.Length ? "|" + args[p + 1].Trim() : "");
    }

    /// <summary>A second start while the launcher runs: leave the modlist id for the running window.</summary>
    public static void WriteOpenRequest(string[] args)
    {
        try { if (OpenId(args) is { Length: > 0 } id) { SafeFile.CreateDir(AppConfig.DataDir); SafeFile.WriteAllText(OpenRequestFile, id); } }
        catch { }
    }

    /// <summary>The running window was brought to the front: open the modlist a second start asked for.</summary>
    public void TakeOpenRequest()
    {
        try
        {
            if (!File.Exists(OpenRequestFile)) return;
            var id = File.ReadAllText(OpenRequestFile).Trim();
            SafeFile.Delete(OpenRequestFile);
            OpenModlist(id);
        }
        catch { }
    }

    /// <summary>Started by a modlist's small installer: the launcher lives in a data folder, so the player gets a desktop shortcut once.</summary>
    private static void EnsureDesktopShortcut()
    {
        try
        {
            var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Funky Launcher.lnk");
            if (File.Exists(lnk)) return;
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic sc = shell.CreateShortcut(lnk);
            sc.TargetPath = exe;
            sc.WorkingDirectory = Path.GetDirectoryName(exe);
            sc.IconLocation = exe + ",0";
            sc.Description = "Funky Launcher";
            sc.Save();
        }
        catch { }
    }

    private void OpenModlist(string id)
    {
        // "--play <id> [--profile <own profile>]": PLAY like the button (same checks and backup)
        if (id.StartsWith("play:"))
        {
            var parts = id[5..].Split('|', 2);
            if (Catalog.Find(parts[0]) is not { } pm) return;
            if (Settings.IsInstalled(pm) && pm.Installer != "gta") { PlayNow(pm, parts.Length > 1 ? parts[1] : null); return; }
            id = parts[0];
        }
        if (Catalog.Find(id) is not { } m) return;
        Select(m);
        if (Settings.IsInstalled(m)) return; // installed: the library with PLAY is the right page
        ShowSetup();
    }

    /// <summary>PLAY of an installed modlist from outside the library (a shortcut, the tray).</summary>
    public void PlayNow(Modlist m, string? profile = null)
    {
        Select(m);
        _library.Play(profile);
    }

    /// <summary>Selects a modlist in the library.</summary>
    public void Select(Modlist m)
    {
        Settings.SelectedId = m.TileId; // a variant opens its tile; the tile resolves to the variant again
        Settings.Save();
        _setup.ResetForModlist();
        ShowLibrary();
        _library.ShowPage(); // style v5: a selected modlist opens its own page
    }

    public void ShowSoft()
    {
        if (NavSoft.IsChecked == true) { _soft.Refresh(); Page.Content = _soft; }
        else NavSoft.IsChecked = true;
    }

    // ---------- Funky Desktops: per virtual desktop icons + tray ----------

    // Recording mode hotkey: Ctrl+Alt+F12 turns it on/off from anywhere (the launcher may be minimized or hidden).
    private const int ShootHotkeyId = 0xF00D;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);

    // Funky Screen: Ctrl+Shift+S area, Ctrl+Shift+F screen, Ctrl+Shift+R record.
    private const int ScreenAreaId = 0xF00E, ScreenFullId = 0xF00F, ScreenRecId = 0xF010;
    private IntPtr _hwnd;

    /// <summary>Registers or removes the Funky Screen keys by the setting; returns false if another program already owns one.</summary>
    public bool ApplyScreenHotkeys()
    {
        if (_hwnd == IntPtr.Zero) return true;
        foreach (var id in new[] { ScreenAreaId, ScreenFullId, ScreenRecId }) UnregisterHotKey(_hwnd, id);
        if (!Settings.ScreenHotkeys || AppConfig.NexusEdition) return true; // no Funky Screen in the Nexus version
        const uint mods = 0x2 | 0x4 | 0x4000; // CONTROL | SHIFT | NOREPEAT
        var ok = RegisterHotKey(_hwnd, ScreenAreaId, mods, 0x53);
        ok &= RegisterHotKey(_hwnd, ScreenFullId, mods, 0x46);
        ok &= RegisterHotKey(_hwnd, ScreenRecId, mods, 0x52);
        return ok;
    }

    private void RegisterShootHotkey()
    {
        var src = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        if (src == null) return;
        // MOD_ALT | MOD_CONTROL | MOD_NOREPEAT, VK_F12. If another program owns it, the button still works.
        if (!AppConfig.NexusEdition) RegisterHotKey(src.Handle, ShootHotkeyId, 0x1 | 0x2 | 0x4000, 0x7B); // no recording mode in the Nexus version
        _hwnd = src.Handle;
        ApplyScreenHotkeys();
        Services.Hotkeys.Attach(_hwnd); // the player's own keys (Tools → My saves → Hotkeys)
        src.AddHook((IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
        {
            if (msg == 0x0312 && Services.Hotkeys.Pressed(wp.ToInt32())) { handled = true; return IntPtr.Zero; }
            if (msg == 0x0312 && wp.ToInt32() is >= ScreenAreaId and <= ScreenRecId) // Funky Screen
            {
                switch (wp.ToInt32())
                {
                    case ScreenAreaId: _tools.ScreenArea(); break;
                    case ScreenFullId: _tools.ScreenFull(); break;
                    default: _tools.ScreenRecord(); break;
                }
                handled = true;
            }
            else if (msg == 0x0312 && wp.ToInt32() == ShootHotkeyId) // WM_HOTKEY
            {
                var wasOn = RecordingMode.IsActive;
                _tools.ToggleShoot();
                if (wasOn)
                {
                    Show();
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                }
                handled = true;
            }
            return IntPtr.Zero;
        });
    }

    private System.Windows.Forms.NotifyIcon? _tray;
    private System.Windows.Threading.DispatcherTimer? _deskTimer;
    private Guid? _lastDesk;
    private bool _exiting;
    /// <summary>The catalog refresh started at launch; the variants check (and the shots mode's links report) wait for it.</summary>
    private Task? _catalogRefresh;

    /// <summary>The new version is in place and started: close this one for good (not to the tray).</summary>
    public void ExitForUpdate()
    {
        _exiting = true;
        Application.Current.Shutdown();
    }

    /// <summary>Turns Funky Desktops on/off. Off always puts every icon back.</summary>
    public void SetDesktops(bool on)
    {
        Settings.DesktopsOn = on;
        Settings.Save();
        if (on) StartDesktops();
        else
        {
            _deskTimer?.Stop();
            _lastDesk = null;
            try { Services.Desktops.ShowAll(); } catch { }
            RebuildTray();
        }
        RefreshToolsDot();
    }

    /// <summary>Applies the icon set of the current desktop right away (after the player changed a checkbox).</summary>
    public void ApplyDesktopNow() { _lastDesk = null; DeskTick(); }

    private void StartDesktops()
    {
        if (!Settings.DesktopsOn)
        {
            // icons left hidden after a crash: put them back silently
            try { if (Services.Desktops.HasHidden) Services.Desktops.ShowAll(); } catch { }
            return;
        }
        RebuildTray();
        _deskTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _deskTimer.Tick -= DeskTimer_Tick;
        _deskTimer.Tick += DeskTimer_Tick;
        _deskTimer.Start();
        DeskTick();
    }

    private void DeskTimer_Tick(object? sender, EventArgs e) => DeskTick();

    private void DeskTick()
    {
        try
        {
            var cur = Services.Desktops.Current();
            if (cur == null || cur == _lastDesk) return;
            _lastDesk = cur;
            Settings.DesktopHide.TryGetValue(cur.Value.ToString(), out var hide);
            Services.Desktops.Apply(hide ?? new List<string>());
        }
        catch { /* never break the launcher because of the desktop */ }
    }

    /// <summary>"Play …" in the tray menu.</summary>
    private bool TrayPlayOn => Settings.TrayPlay && !AppConfig.NexusEdition;
    private bool TrayOn => Settings.DesktopsOn || TrayPlayOn || TrayItems.List.Count > 0;

    /// <summary>The tray icon: shown while Funky Desktops or "Play …" is on; the menu is built again each time.</summary>
    private bool _trayExitHooked;
    public void RebuildTray()
    {
        if (!TrayOn) { _tray?.Dispose(); _tray = null; return; }
        if (_tray == null)
        {
            System.Drawing.Icon? icon = null;
            try { using var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/launcher.ico"))!.Stream; icon = new System.Drawing.Icon(s); } catch { }
            _tray = new System.Windows.Forms.NotifyIcon { Icon = icon ?? System.Drawing.SystemIcons.Application, Visible = true };
            _tray.DoubleClick += (_, _) => ShowFromTray();
            if (!_trayExitHooked) { _trayExitHooked = true; Application.Current.Exit += (_, _) => { _tray?.Dispose(); _tray = null; }; } // no ghost icon
        }
        _tray.Text = Settings.DesktopsOn ? "Funky Launcher · Desktops" : "Funky Launcher";
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add(Loc.T("tray.open"), null, (_, _) => ShowFromTray());
        if (TrayPlayOn)
            foreach (var m in Catalog.Items.Where(x => x.Installer != "gta" && Settings.IsInstalled(x)).Take(6))
            {
                var own = Services.Build.BuildData.Current.ActiveProfile.TryGetValue(m.Id, out var p) && p.Length > 0 ? $" ({p})" : "";
                var ml = m; // the window comes up too: the checks before PLAY may ask something
                menu.Items.Add(Loc.F("tray.play", m.Name + own), null, (_, _) => Dispatcher.Invoke(() => { try { ShowFromTray(); PlayNow(ml); } catch (Exception ex) { AppLog.Write("tray play: " + ex.Message); } }));
            }
        foreach (var (_, text, click) in TrayItems.List)
            menu.Items.Add(text, null, (_, _) => Dispatcher.Invoke(() => { try { click(); } catch (Exception ex) { AppLog.Write("tray item: " + ex.Message); } }));
        if (Settings.DesktopsOn)
            menu.Items.Add(Loc.T("tray.showall"), null, (_, _) => Dispatcher.Invoke(() => { SetDesktops(false); _tools.Refresh(); }));
        menu.Items.Add(Loc.T("tray.exit"), null, (_, _) => Dispatcher.Invoke(ExitApp));
        var old = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = menu;
        old?.Dispose();
    }

    /// <summary>The player's own picture or video behind the home header (null = ours).</summary>
    public void SetHomeBackground(string? file) => _home.SetHeroBackground(file);

    /// <summary>Rebuilds the pages after a modlist tool changed what they show.</summary>
    public void RefreshPages()
    {
        RebuildTray(); // an own profile picked: the tray item shows it
        _library.Refresh();
        _tools.Refresh();
        _settingsView.Refresh();
    }

    private void ShowFromTray() => Dispatcher.Invoke(() => { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); });

    private bool _trayHintShown;
    private void ShowTrayHintOnce()
    {
        if (_trayHintShown || _tray == null) return;
        _trayHintShown = true;
        _tray.ShowBalloonTip(4000, Settings.DesktopsOn ? "Funky Desktops" : "Funky Launcher", Loc.T(Settings.DesktopsOn ? "tray.hint" : "tray.hint.play"), System.Windows.Forms.ToolTipIcon.Info);
    }

    /// <summary>Closes the launcher for good ("After the game" → close the launcher).</summary>
    public void ExitForGood() => Dispatcher.Invoke(ExitApp);

    /// <summary>Real exit (from the tray): icons back, tray gone.</summary>
    private void ExitApp()
    {
        _exiting = true;
        try { Services.Desktops.ShowAll(); } catch { }
        _tray?.Dispose(); _tray = null;
        Application.Current.Shutdown();
    }

    /// <summary>"Tools ●" while recording mode is on — something on the PC is changed.</summary>
    public void RefreshToolsDot() =>
        NavTools.Content = Loc.T("nav.tools") + (RecordingMode.IsActive || GameMode.IsActive || Settings.DesktopsOn ? "  ●" : "");

    /// <summary>Game mode was left on (launcher closed or crashed during the game): offer to start the programs again.</summary>
    private void RemindGameMode()
    {
        var st = GameMode.Load();
        if (st?.Active != true) return;
        if (Views.Dialog.Show(this, Loc.F("game.reminder", ToolsView.When(st.Started)), Loc.T("tools.game"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        NavTools.IsChecked = true;
        _tools.ShowGame();
        _tools.TurnOffGame();
    }

    /// <summary>Recording mode was left on (launcher closed, PC restarted): offer to put everything back.</summary>
    private void RemindRecordingMode()
    {
        var st = RecordingMode.Load();
        if (st?.Active != true) return;
        if (Views.Dialog.Show(this, Loc.F("shoot.reminder", ToolsView.When(st.Started)), Loc.T("tools.shoot"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { ModeGuard.Start(); return; } // kept on: still put back if the launcher closes
        NavTools.IsChecked = true;
        _tools.ShowShoot();
        _tools.TurnOffShoot();
    }

    /// <summary>Tools page (save backup) — e.g. from the backup line in the library.</summary>
    public void ShowTools()
    {
        if (NavTools.IsChecked == true) { _tools.Refresh(); Page.Content = _tools; }
        else NavTools.IsChecked = true;
    }

    /// <summary>A free tool from the home page: player is its own window, the rest are pages in Tools.</summary>
    public void ShowTool(string id)
    {
        ShowTools();
        if (id == "player") _tools.OpenPlayer(); else _tools.ShowById(id);
    }


    /// <summary>"Can my PC run it?" from a modlist's page: the PC check in Tools for that modlist.</summary>
    public void ShowPcCheck(Modlist m)
    {
        ShowTools();
        _tools.ShowPcFor(m.Id);
    }

    /// <summary>The Library's list of modlists (not the selected modlist's page).</summary>
    public void ShowLibraryGrid() { ShowLibrary(); _library.ShowGrid(); }

    public void ShowLibrary()
    {
        if (NavLibrary.IsChecked == true) { _library.Refresh(); Page.Content = _library; }
        else NavLibrary.IsChecked = true;
    }

    /// <summary>Install / verify page of the selected modlist (opened from the library).</summary>
    /// <summary>from PLAY — the player chose to switch on the mods of an expansion found in the game.</summary>
    public void ShowSetupEnableDlc(string dlcId)
    {
        ShowSetup();
        if (Page.Content == _setup) _ = _setup.EnableDlcAsync(dlcId);
    }

    public void ShowSetup(bool startVerify = false)
    {
        if (Selected.Installer == "gta") { Views.GtaWindow.Show(this, Settings, Selected); _library.Refresh(); return; }
        if (NavLibrary.IsChecked != true) NavLibrary.IsChecked = true;
        Page.Content = _setup;
        if (startVerify) _setup.StartRepair(); else _setup.OnShown();
    }

    /// <summary>
    /// A click on the already selected menu item (e.g. "Library" while the install page is open inside it)
    /// does not raise Checked — show that page anyway.
    /// </summary>
    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender == NavLibrary) _library.ShowGrid(); // style v5: the menu item always shows the grid of modlists
        var target = sender == NavHome ? (object)_home : sender == NavLibrary ? _library : sender == NavSoft ? _soft : sender == NavTools ? _tools : _settingsView;
        if (!ReferenceEquals(Page.Content, target)) Nav_Checked(sender, e);
    }

    /// <summary>PLAY from the install page: go to the library and start the game the usual way (with all checks).</summary>
    public void PlaySelected()
    {
        ShowLibrary();
        _library.Play();
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (Page == null) return;
        if (sender == NavHome) { _home.Refresh(); Page.Content = _home; }
        else if (sender == NavLibrary) { _library.Refresh(); Page.Content = _library; }
        else if (sender == NavSoft) { _soft.Refresh(); Page.Content = _soft; }
        else if (sender == NavTools) { _tools.Refresh(); Page.Content = _tools; }
        else if (sender == NavSettings) { _settingsView.Refresh(); Page.Content = _settingsView; }
        FeelGap();
    }

    private void Lang_Checked(object sender, RoutedEventArgs e)
    {
        var lang = sender == LangEn ? "en" : "ru";
        if (_shotsMode) return; // pictures for the design team: the language is switched by the shots code, nothing is saved
        if (Loc.Lang == lang && Settings.Language == lang) return;
        Settings.Language = lang;
        Settings.Save();
        Loc.Set(lang);
    }
}
