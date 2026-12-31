// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// 0.1.23: the GTA V Enhanced page — no MO2 here, the mods go into the game folder (see <see cref="GtaInstallService"/>).
/// The game folder, Standard / High / Ultra (High and Ultra need NaturalVision Enhanced), the steps the player does
/// himself (Script Hook V, NVE, Dispatch V), INSTALL, PLAY and "Restore clean game".
/// </summary>
public sealed class GtaWindow : Window
{    /// <summary>The line under the cards when GTA V is ready to install: without the Nexus login INSTALL checks it (and the disk) first.</summary>
    internal static string ReadyKey(bool loggedIn) => loggedIn ? "gta.status.ready" : "gta.status.ready.nologin";


    private readonly Settings _s;
    private readonly Modlist _m;
    private readonly StackPanel _body = new();
    private readonly TextBlock _status = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button _install, _play, _restore;
    private string? _game;
    private bool _busyNow;
    /// <summary>Stage 1: a GTA V install is running (the launcher's own update waits for it).</summary>
    internal static bool Installing { get; private set; }
    private bool _busy { get => _busyNow; set { _busyNow = value; Installing = value; if (_pickFolder != null) _pickFolder.IsEnabled = !value; } }

    public static void Show(Window owner, Settings s, Modlist m)
    {
        var w = new GtaWindow(s, m) { Owner = owner };
        // iOS style: a glass sheet over the dimmed, blurred launcher, as high as the launcher allows
        if (owner is { IsLoaded: true, ActualHeight: > 200 }) w.Height = Math.Min(w.Height, owner.ActualHeight - 20);
        var undim = Dialog.Dim(owner);
        try { w.ShowDialog(); }
        finally { undim?.Invoke(); }
    }

    /// <summary>For --shots: the page for a given game folder, not shown on screen.</summary>
    internal static (FrameworkElement Body, Brush Bg, double Width, double Height) ForShots(Settings s, Modlist m, string game, string? pick = null, List<string>? cleanNve = null, bool details = false,
        bool fetching = false, string? status = null)
    {
        var w = new GtaWindow(s, m) { _game = game, _pickId = pick, _cleanNve = cleanNve, _hwOpen = details, _keysOpen = details, _introOpen = details, _authorsOpen = details };
        w._intro?.Invoke();
        w.Render();
        // the download running ("Pause" in place of INSTALL) or a status line of its own; no static "installing" flag is set
        if (fetching) { w._busyNow = true; w._fetch = new CancellationTokenSource(); w.Buttons(); }
        if (status != null) { w._status.Text = status; w._status.Foreground = R("Secondary"); }
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, R("Bg"), w.Width, w.Height);
    }

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);
    private static Style St(string key) => (Style)Application.Current.FindResource(key);

    private GtaWindow(Settings s, Modlist m)
    {
        _s = s; _m = m;
        Title = "Grand Theft Auto V Enhanced";
        // iOS style: a glass sheet 760 wide (+ room for its shadow), no Windows frame
        Width = 760 + 48; Height = 820 + 48; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var root = new DockPanel { Margin = new Thickness(32, 29, 32, 23) };
        var head = new StackPanel();
        var top = new DockPanel();
        var close = new Button
        {
            Content = "\u2715", Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Top,
            Style = St("SecondaryButton"), Background = ThemeColors.Res("SheetClose"), BorderBrush = Brushes.Transparent,
            Foreground = ThemeColors.Res("SheetCloseText"), Margin = new Thickness(12, 0, 0, 0),
        };
        close.Click += (_, _) => { if (!_busy || _fetch != null) Close(); }; // a download goes on with the window closed
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        top.Children.Add(new TextBlock { Text = "Grand Theft Auto V Enhanced", FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        head.Children.Add(top);
        // two lines on top (where it goes, no GTA Online), the rest under "Details"
        var intro = new TextBlock { FontSize = 13, FontWeight = FontWeights.Light, LineHeight = 19, Foreground = R("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12) };
        void Intro()
        {
            intro.Inlines.Clear();
            intro.Inlines.Add(new System.Windows.Documents.Run(Loc.T("gta.intro.short")));
            if (_introOpen) intro.Inlines.Add(new System.Windows.Documents.Run("\n" + Loc.T("gta.intro")));
            var more = new System.Windows.Documents.Run("  " + Loc.T(_introOpen ? "build.less" : "build.more") + (_introOpen ? " ▴" : " ▾"))
                { Foreground = R("Link"), FontWeight = FontWeights.SemiBold, FontSize = 12, Cursor = System.Windows.Input.Cursors.Hand };
            more.MouseLeftButtonUp += (_, e) => { e.Handled = true; _introOpen = !_introOpen; Intro(); };
            intro.Inlines.Add(more);
        }
        Intro();
        _intro = Intro;
        head.Children.Add(intro);
        // ask the players to report what they find; GTA V is no beta any more
        var flaw = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var report = new Button { Content = Loc.T("flaw.button"), Style = St("SecondaryButton"), Height = 32, FontSize = 12.5, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Glass.SetRadius(report, 10);
        report.Click += (_, _) => FlawWindow.Open(this, _s, _m);
        DockPanel.SetDock(report, Dock.Right);
        flaw.Children.Add(report);
        var flawText = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        flawText.Inlines.Add(new System.Windows.Documents.Run(Loc.T("gta.flaw.text")) { Foreground = R("Secondary") });
        flaw.Children.Add(flawText);
        head.Children.Add(flaw);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        _restore = new Button { Content = Loc.T("gta.restore"), Style = St("SecondaryButton"), Height = 39, FontSize = 13.5, Padding = new Thickness(18, 0, 18, 0) };
        Glass.SetRadius(_restore, 12);
        _restore.Click += async (_, _) => await RestoreAsync();
        DockPanel.SetDock(_restore, Dock.Left);
        buttons.Children.Add(_restore);
        var right = _right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _play = new Button { Content = Loc.T("gta.play"), Style = St("SecondaryButton"), Height = 39, FontSize = 13.5, Padding = new Thickness(22, 0, 22, 0), Margin = new Thickness(0, 0, 9, 0) };
        Glass.SetRadius(_play, 12);
        _play.Click += (_, _) => Play();
        _install = new Button { Content = Loc.T("gta.install"), Style = St("MainButton"), Height = 39, FontSize = 13.5, Padding = new Thickness(26, 0, 26, 0) };
        Glass.SetRadius(_install, 12);
        _install.Click += async (_, _) =>
        {
            if (_fetch != null) { _fetch.Cancel(); return; }
            // "Update" that changes the set of mods to our own: the player is told first and can cancel
            if (_game != null && Pick == GtaInstallService.ActiveBuild(_game) && GtaInstallService.HasUpdate(_s, Pick) && GtaInstallService.CrossesOwnMods(_s, _m, _game, Pick)
                && Dialog.Show(this, Loc.T("update.ownmods.ask.gta"), Loc.T("update.ownmods.title"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No,
                    Loc.T("gta.update"), Loc.T("inst.wj.reinstall.no")) != MessageBoxResult.Yes) return;
            await InstallAsync();
        };
        right.Children.Add(_play);
        right.Children.Add(_install);
        buttons.Children.Add(right);
        var bottom = new StackPanel();
        bottom.Children.Add(_status);
        bottom.Children.Add(buttons);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _body });
        Content = Dialog.Card(root, dense: true);
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape && (!_busy || _fetch != null)) Close(); };
        MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove(); } catch { } };
        Loaded += async (_, _) => await FindGameAsync();
    }

    // ---------------------------------------------------------------- the version

    private const string HighId = "gta5-high", HeavyId = "gta5-heavy";

    private int Level
    {
        get => _s.Addons.TryGetValue(HeavyId, out var h) && h.On ? 2 : _s.Addons.TryGetValue(HighId, out var hi) && hi.On ? 1 : 0;
        set
        {
            _s.Addons[HighId] = new AddonPrefs { On = value >= 1 };
            _s.Addons[HeavyId] = new AddonPrefs { On = value >= 2 };
            _s.Save();
        }
    }

    private async Task FindGameAsync()
    {
        var saved = _s.InstallDirs.TryGetValue(GtaInstallService.GameKey, out var d) && File.Exists(Path.Combine(d, GtaInstallService.GameExe)) ? d : null;
        if (saved == null)
            try { saved = (await SystemCheck.FindGameAsync(_m, CancellationToken.None))?.Path; } catch { }
        _game = saved;
        // without NVE only Standard is possible; a first visit with NVE starts at Ultra (like the other modlists)
        if (_game != null && !GtaInstallService.HasNve(_game) && Level > 0) Level = 0;
        else if (_game != null && GtaInstallService.HasNve(_game) && !_s.Addons.ContainsKey(HighId)) Level = 2;
        Render();
    }

    // ---------------------------------------------------------------- the page

    private void Render()
    {
        _body.Children.Clear();
        var downloads = _s.DownloadsDir(_m);

        // the game folder
        var folder = Card(Loc.T("gta.folder.title"));
        var row = new DockPanel();
        var pick = new Button { Content = Loc.T("gta.folder.pick"), Style = St("SecondaryButton"), Height = 36, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(12, 0, 0, 0) };
        pick.Click += (_, _) => PickFolder();
        // not while a download or an install runs (the rest of it would go into the other folder)
        _pickFolder = pick; pick.IsEnabled = !_busy;
        DockPanel.SetDock(pick, Dock.Right);
        row.Children.Add(pick);
        row.Children.Add(new TextBlock
        {
            Text = ShotPath ?? _game ?? Loc.T("gta.folder.none"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
            Foreground = _game == null ? R("PcWarning") : ThemeColors.Res("GtaText"),
        });
        folder.Children.Add(row);
        _body.Children.Add(Wrap(folder));

        if (_game == null) { Buttons(false, false); return; }
        if (!_busy) GtaInstallService.KeepOldAsCurrent(_s, _m, _game); // variant "в": the build of 0.2.0 stays as "Current"
        var nve = GtaInstallService.HasNve(_game);
        var installed = GtaInstallService.IsInstalled(_game);

        // Funky's modlist, Current (a build from before), Build it yourself
        var pending = GtaInstallService.PendingSwitch(_game);
        if (pending != null) _body.Children.Add(Wrap(PendingCard(pending)));
        _cards = Wrap(BuildCards(nve));
        _body.Children.Add(_cards);
        var level = LevelOf(Pick);
        // 0.1.24: the authors of what this build installs ("author" in the packs), e.g. the ReShade effects
        var picked = GtaInstallService.PlanFor(_s, _game, downloads, Pick, LevelOf(GtaInstallService.BuildCurrent));
        var notes = new StackPanel();
        var about = GtaInstallService.LoadAbout();
        string ModName(GtaInstallService.Mod x) => x.Shown;
        // every author of the picked build, from gta5-about.json (the pack's own "author" when the file has none);
        // a part of another mod and a variant the player doesn't see are one line with it
        var mods = (picked?.Install ?? new()).Concat(picked?.Manual.Select(m => m.Mod) ?? Enumerable.Empty<GtaInstallService.Mod>())
            .GroupBy(x => x.Id).Select(g => g.First()).ToList();
        string AuthorOf(GtaInstallService.Mod x) => GtaInstallService.AboutOf(about, x)?.Author is { Length: > 0 } a ? a : x.Author;
        var credits = mods.Where(x => AuthorOf(x).Length > 0)
            .Where(x => !(GtaInstallService.AboutOf(about, x)?.Hidden == true && mods.Any(o => o != x && AuthorOf(o) == AuthorOf(x) && GtaInstallService.AboutOf(about, o)?.Hidden != true)))
            .Select(x => $"{ModName(x)} ({AuthorOf(x)})").Distinct().ToList();
        // the keys from ourKeys, so the truth lies in one place (the markers' key may change)
        var keys = new List<string>();
        foreach (var x in mods)
            if (GtaInstallService.AboutOf(about, x) is { OurKeys.Count: > 0 } ab)
                foreach (var k in ab.OurKeys)
                {
                    var what = Loc.Lang == "en" ? k.En : k.Ru;
                    var name = ModName(x).EndsWith(" .ini", StringComparison.OrdinalIgnoreCase) ? ModName(x)[..^5] : ModName(x);
                    // where to change it back, short, in the same line (it names the author's key too)
                    var where = k.Where?.ToString() ?? "";
                    keys.Add("• " + (where.Length > 0 ? Loc.F("gta.keys.line.where", name, what, k.Key, where)
                        : k.Was.Length > 0 ? Loc.F("gta.keys.line", name, what, k.Key, k.Was) : Loc.F("gta.keys.line.nowas", name, what, k.Key)));
                }
        // settings that are no keys, under the keys
        foreach (var x in mods)
            if (GtaInstallService.AboutOf(about, x)?.OurNote?.ToString() is { Length: > 0 } note)
                keys.Add("• " + Loc.F("gta.keys.note", ModName(x).EndsWith(" .ini", StringComparison.OrdinalIgnoreCase) ? ModName(x)[..^5] : ModName(x), note));
        // two folded parts side by side: "Mod authors" and "Keys and settings"
        var heads = new WrapPanel();
        TextBlock Head(string text, bool open, Action flip)
        {
            var h = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = ThemeColors.Res("GtaText"), Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(0, 0, 28, 0), Text = text + (open ? "  ▴" : "  ▾") };
            h.MouseLeftButtonUp += (_, e) => { e.Handled = true; flip(); Render(); };
            return h;
        }
        if (credits.Count > 0) heads.Children.Add(Head(Loc.T("gta.authors.title"), _authorsOpen, () => _authorsOpen = !_authorsOpen));
        if (keys.Count > 0) heads.Children.Add(Head(Loc.T("gta.keys.title"), _keysOpen, () => _keysOpen = !_keysOpen));
        if (heads.Children.Count > 0) notes.Children.Add(heads);
        if (_authorsOpen && credits.Count > 0) notes.Children.Add(Pad(Muted(Loc.F("gta.authors.list", string.Join(" · ", credits)))));
        if (_keysOpen && keys.Count > 0) notes.Children.Add(Pad(Muted(Loc.F("gta.version.ours", string.Join("\n", keys)))));
        static FrameworkElement Pad(FrameworkElement e) { e.Margin = new Thickness(0, 10, 0, 0); return e; }
        if (notes.Children.Count > 0) _body.Children.Add(Wrap(notes));

        // the steps the player does himself
        var plan = picked;
        var steps = Card(Loc.T("gta.steps.title"));
        if (plan != null)
        {
            // files the player downloads himself (Script Hook V, Dispatch V): found → installed with everything else
            foreach (var x in plan.Install.Where(x => x.UserArchive != null))
                steps.Children.Add(Step(x.Shown, Loc.T("gta.userarchive.found"),
                    true, x.Required, x.Install.Page, null));
            // "Current" shows only what the player put in himself (and what every build needs)
            foreach (var st in plan.Manual.Where(m => Pick != GtaInstallService.BuildCurrent || m.Done || m.Required))
            {
                // not found yet: the author's page and "Choose file…" (the launcher keeps a copy in the downloads folder)
                var mod = st.Mod;
                Action? pickArchive = !st.Done && mod.UserArchive != null ? () => PickUserArchive(mod, downloads) : null;
                steps.Children.Add(Step(mod.Shown, st.Leaves && mod.UserArchive != null ? Loc.F("gta.step.leaves", mod.Shown) : mod.Install.Note
                        + (!st.Done && mod.UserArchive is { Expect.Length: > 0 } ua ? "\n" + Loc.F("gta.step.ad", ua.Expect) : ""),
                    st.Done, st.Required, mod.Install.Page, pickArchive));
            }
        }
        // High / Ultra with NVE, after the install: our add-on packs must be in NVE's own dlclist.xml, which we may not
        // change -> the player pastes the lines himself; the step turns done when they are all there
        if (nve && installed && GtaInstallService.MissingNveDlcItems(_game) is { } missing && missing.Count > 0)
            // first in the list and marked as needed
            steps.Children.Insert(1, NveDlcStep(missing, GtaInstallService.NveDlclist(_game)));
        // 0.1.25: the line of a pack we no longer install (Benny's, it hangs the game with SPA II) is taken out by the player too
        if (nve && installed && GtaInstallService.StaleNveDlcItems(_game) is { Count: > 0 } stale)
            steps.Children.Insert(1, NveDlcStep(stale, GtaInstallService.NveDlclist(_game), "gta.nvedlc.old"));
        // "Restore clean game" asked first to take our lines out of NVE's list: that step leads the list
        if (_cleanNve is { Count: > 0 })
            steps.Children.Insert(1, NveDlcStep(_cleanNve, GtaInstallService.NveDlclist(_game), "gta.nvedlc.clean"));
        // the player's own steps go right under the build cards: they decide whether INSTALL opens
        // the warning frame while something needed is not done
        var stepsCard = Wrap(steps);
        if (plan?.Manual.Any(x => x.Required && !x.Done) == true || _cleanNve is { Count: > 0 }
            || nve && installed && (GtaInstallService.MissingNveDlcItems(_game) is { Count: > 0 } || GtaInstallService.StaleNveDlcItems(_game) is { Count: > 0 }))
            TodoCard.Frame(stepsCard);
        _body.Children.Insert(_body.Children.IndexOf(_cards) + 1, stepsCard);

        var blocked = plan == null || plan.Blocking.Any();
        var active = GtaInstallService.ActiveBuild(_game);
        var waiting = Pick != active && GtaInstallService.IsShelved(_game, Pick) && !GtaInstallService.IsIncomplete(_game, Pick);
        _status.Text = pending != null ? Loc.T("gta.sw.pending.status")
            : Pick == active ? Loc.T(blocked ? "gta.status.blocked" : "gta.status.installed") // no "Ready to play" without Script Hook V
            // after "Restore clean game" no build is in the game (the line below named "Current", 0 GB, as the one in it)
            : waiting && active == null ? Loc.F("gta.build.back.note", Acc(Pick))
            : waiting ? Cap(Loc.F("gta.build.switch.note", Nom(active!), Acc(Pick), GtaInstallService.Gb(GtaInstallService.BuildSize(_game, active!).Bytes), Cap(Nom(active!))))
            : blocked ? Loc.T("gta.status.blocked")
            : active != null ? Cap(Loc.F("gta.build.install.note", Nom(active), Acc(Pick), GtaInstallService.Gb(GtaInstallService.BuildSize(_game, active).Bytes), Cap(Nom(active))))
            : Loc.T(ReadyKey(WabbajackService.IsNexusLoggedIn));
        _status.Foreground = pending == null && blocked && !waiting ? R("PcWarning") : R("Secondary");
        _canInstall = pending == null && !blocked && !waiting;
        _canPlay = pending == null && (Pick == active || waiting);
        _installed = installed;
        Buttons();
    }

    private bool _canInstall, _canPlay, _installed;
    private StackPanel? _right;
    private Button? _pickFolder;

    /// <summary>Which buttons the bottom row has. one pink main button in every state and
    /// no button that cannot be pressed. A build set aside has only Play (it brings the build back); while files are being put in
    /// there is nothing to press. The one exception is INSTALL of a build that waits for the player's own step (Script Hook V):
    /// it stays, switched off, and the status line says what is missing.</summary>
    internal readonly record struct Row(bool Install, bool InstallOn, bool InstallMain, bool Play, bool PlayMain, bool Restore);

    internal static Row RowOf(bool inGame, bool current, bool aside, bool pending, bool canInstall, bool canPlay, bool busy, bool fetching,
        bool unfinished, bool update, bool installed)
    {
        var on = canInstall && !busy || fetching;
        var waitsForPlayer = !inGame && !aside && !pending && !busy;
        // "Current" is kept as it is: no new set goes into it
        var install = !current && !aside && (on || waitsForPlayer) || fetching;
        var verify = inGame && !update && !fetching && !unfinished;
        var play = canPlay && !busy;
        return new(install, on, install && !(verify && play), play, play && (!install || verify), installed && !busy && !pending);
    }

    private void Buttons()
    {
        var active = _game == null ? null : GtaInstallService.ActiveBuild(_game);
        // a paused or stopped download says "Continue"
        var unfinished = InstallState.Of(_s, _m).State is InstallState.Paused or InstallState.Stopped;
        // the build in the game says "Verify files" (the same
        // action) beside the pink Play; "Update" only when the build has a new version since it was installed
        var update = Pick == active && GtaInstallService.HasUpdate(_s, Pick);
        var aside = _game != null && Pick != active && GtaInstallService.IsShelved(_game, Pick) && !GtaInstallService.IsIncomplete(_game, Pick);
        var r = RowOf(Pick == active, Pick == GtaInstallService.BuildCurrent, aside, _game != null && GtaInstallService.PendingSwitch(_game) != null,
            _canInstall, _canPlay, _busy, _fetch != null, unfinished, update, _installed && _game != null);
        static Visibility Vis(bool v) => v ? Visibility.Visible : Visibility.Collapsed;
        _install.IsEnabled = r.InstallOn;
        _install.Content = _fetch != null ? Loc.T("inst.pause") : unfinished ? Loc.T("setup.resume")
            : Loc.T(Pick != active ? "gta.install" : update ? "gta.update" : "setup.verify");
        _install.Style = St(r.InstallMain ? "MainButton" : "SecondaryButton");
        _install.Visibility = Vis(r.Install);
        _play.IsEnabled = r.Play;
        _play.Style = St(r.PlayMain ? "MainButton" : "SecondaryButton");
        _play.Visibility = Vis(r.Play);
        // the pink button stays on the right
        if (_right != null && (_right.Children.IndexOf(_play) == 1) != r.PlayMain)
        {
            _right.Children.Clear();
            var (first, second) = r.PlayMain ? ((Button)_install, (Button)_play) : (_play, _install);
            first.Margin = new Thickness(0, 0, 9, 0); second.Margin = new Thickness(0);
            _right.Children.Add(first); _right.Children.Add(second);
        }
        _restore.IsEnabled = r.Restore;
        _restore.Visibility = Vis(r.Restore);
        if (_pickFolder != null) _pickFolder.IsEnabled = !_busy;
    }

    private void Buttons(bool canInstall, bool installed) { _canInstall = canInstall; _canPlay = installed; _installed = installed; Buttons(); }

    // ---------------------------------------------------------------- 17.12: the build cards

    private string? _pickId;
    private Border? _cards;
    private bool _hwOpen, _keysOpen, _introOpen, _authorsOpen;
    private Action? _intro;
    /// <summary>For --shots only: a game path like a player's instead of our temp folder.</summary>
    internal static string? ShotPath;
    /// <summary>"Restore clean game" waits: NVE's list still names these packs of ours.</summary>
    private List<string>? _cleanNve;
    private string Pick => _pickId ?? (_game != null ? GtaInstallService.ActiveBuild(_game) : null) ?? GtaInstallService.BuildFunky;

    /// <summary>The version a build installs: Funky's is the Standard pack, Build it yourself takes all three, Current keeps its own.</summary>
    private int LevelOf(string id) => id == GtaInstallService.BuildFunky ? 0 : id == GtaInstallService.BuildCustom ? 2
        : (_game != null && GtaInstallService.ActiveBuild(_game) == id ? GtaInstallService.ActiveLevel(_game) : _game != null ? GtaInstallService.ShelvedLevel(_game, id) : null) ?? Level;

    /// <summary>RU: "сборка «Сборка Funky»" says the word twice; the card's own name is enough there.</summary>
    private static string Named(string s) => System.Text.RegularExpressions.Regex.Replace(s, "сбор(?:ка|ки|ку|кой) («" + Loc.T("build.funky") + "»)", "$1");

    /// <summary>the names inside a sentence are ready strings with their case, no "сборка «…»".</summary>
    internal static string Nom(string id) => Loc.T("gta.name." + Short(id));
    internal static string Acc(string id) => Loc.T("gta.name." + Short(id) + ".acc");
    private static string Short(string id) => id == GtaInstallService.BuildFunky ? "funky" : id == GtaInstallService.BuildCustom ? "custom" : "current";
    /// <summary>A sentence may start with a name ("твоя сборка", "your own modlist").</summary>
    internal static string Cap(string s)
    {
        var i = 0;
        while (i < s.Length && !char.IsLetter(s[i])) i++;
        return i < s.Length ? s[..i] + char.ToUpper(s[i]) + s[(i + 1)..] : s;
    }

    /// <summary>The name of the build that is in the game now, for the Library and Home.</summary>
    internal static string NameInGame(Settings s)
    {
        try
        {
            if (s.InstallDirs.TryGetValue(GtaInstallService.GameKey, out var g) && g.Length > 0 && GtaInstallService.ActiveBuild(g) is { } id) return BuildName(id);
        }
        catch (Exception ex) { AppLog.Write("gta: the build's name: " + ex.Message); }
        return Loc.T("build.funky");
    }

    private static string BuildName(string id) => Loc.T(id switch
    {
        GtaInstallService.BuildFunky => "build.funky", GtaInstallService.BuildCustom => "build.custom", _ => "build.current",
    });

    private static SolidColorBrush Rgb(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));

    /// <summary>The cards of the approved Starfield sample: low, one under another, the picked one pink.</summary>
    private StackPanel BuildCards(bool nve)
    {
        var p = Card(Loc.T("build.title"));
        var active = GtaInstallService.ActiveBuild(_game!);
        bool Present(string id) => active == id || GtaInstallService.IsShelved(_game!, id);
        var match = MatchState(Present(GtaInstallService.BuildCustom));
        var rec = Recommended(match);
        void Add(string id, string? version, UIElement? extra, params string[] lines) => AddWith(id, version, extra, null, lines);
        void AddWith(string id, string? version, UIElement? extra, UIElement? under, params string[] lines)
        {
            var c = new StackPanel();
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel();
            left.Children.Add(CardHead(BuildName(id), version, Pick == id && !rec, active == id, active != id && GtaInstallService.IsShelved(_game!, id)));
            if (under != null) left.Children.Add(under);
            foreach (var l in lines.Where(l => l.Length > 0)) left.Children.Add(CardText(l));
            // (the live check of 0.2.1): the picked card was taken for the build in the game: it says what puts it there
            if (Pick == id && !rec && active != null && active != id && GtaInstallService.IsShelved(_game!, id))
                left.Children.Add(new TextBlock { Text = Loc.T("gta.build.pressplay"), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            head.Children.Add(left);
            if (extra != null) { Grid.SetColumn(extra, 1); head.Children.Add(extra); }
            c.Children.Add(head);
            Shell(c, Pick == id && !rec, () =>
            {
                if (id == GtaInstallService.BuildCustom && match is { Record: not null, Said: not null }) PcMatch.Leave(_s, _m, GtaInstallService.CustomKey); // each card is what its text says
                _matchedFull = null;
                _pickId = id;
                Render();
            });
        }
        void Shell(UIElement content, bool selected, Action pick)
        {
            var b = new Border
            {
                Child = content, CornerRadius = new CornerRadius(14), Padding = selected ? new Thickness(13, 10, 13, 10) : new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 8), Cursor = System.Windows.Input.Cursors.Hand,
                Background = selected ? Rgb(0x33, 0xF0, 0x4F, 0xD6) : Rgb(0x12, 0xFF, 0xFF, 0xFF),
                BorderBrush = selected ? Rgb(0xFF, 0xFF, 0x45, 0xD0) : Rgb(0x21, 0xFF, 0xFF, 0xFF),
                BorderThickness = new Thickness(selected ? 2 : 1),
            };
            b.MouseLeftButtonUp += (_, _) => { if (!_busy) pick(); };
            p.Children.Add(b);
        }
        // "Recommended" is the first card, as on the page of the other games
        if (match.Has)
        {
            var body = new StackPanel();
            body.Children.Add(PcMatchSheets.Recommend(CardHead(Loc.T("match.rec"), null, rec, false, false), PcMatchSheets.RecommendText(rec ? match.Record : null, rec ? match.Said : null, match.Mine),
                rec, rec && match.Said is { Full: false }, match.Record != null || match.Said != null, !_busy, () => _ = MatchAsync(), match.CanUndo ? MatchUndo : null));
            if (rec && match.Said is { BelowGame: true }) body.Children.Add(PcMatchSheets.Amber(Loc.T("match.belowgame"), onPink: true));
            Shell(body, rec, () =>
            {
                if (rec) return;
                if (match is { Record: not null, Said: not null }) { _pickId = GtaInstallService.BuildCustom; Render(); } // the set still waits for its install
                else _ = MatchAsync();
            });
        }
        string Size(string id) => Present(id) && GtaInstallService.BuildSize(_game!, id) is var (bytes, n) && n > 0 ? Loc.F("gta.build.size", n, GtaInstallService.Gb(bytes)) : "";
        // as the other games (SetupView): "✓ Tested for stability" and the PC under "Details"
        var stable = new StackPanel();
        var sline = new Grid { Margin = new Thickness(0, 3, 0, 0), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
        sline.ColumnDefinitions.Add(new ColumnDefinition());
        sline.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (_m.StableTested) // the catalog says so, as for the other games
            sline.Children.Add(new TextBlock { Text = "✓ " + Loc.T("build.stable"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Rgb(0xFF, 0x8F, 0xE0, 0xB0), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        var more = new TextBlock { Text = Loc.T(_hwOpen ? "build.less" : "build.more") + (_hwOpen ? " ▴" : " ▾"), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Rgb(0xFF, 0x7F, 0xD8, 0xFF), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(more, 1);
        sline.Children.Add(more);
        sline.MouseLeftButtonUp += (_, e) => { e.Handled = true; _hwOpen = !_hwOpen; Render(); };
        stable.Children.Add(sline);
        if (_hwOpen)
        {
            var hw = new StackPanel();
            foreach (var key in new[] { "build.cpu", "build.gpu", "build.ram" })
            {
                var tb = new TextBlock { FontSize = 10, MinHeight = 18, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 2, 0, 2) };
                tb.Inlines.Add(new System.Windows.Documents.Run(Loc.T(key) + ": ") { Foreground = Rgb(0xFF, 0xA9, 0xA5, 0xB8) });
                tb.Inlines.Add(new System.Windows.Documents.Run(Loc.T(key + ".v")) { Foreground = Brushes.White });
                hw.Children.Add(tb);
            }
            stable.Children.Add(new Border { BorderBrush = Rgb(0x24, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1.5, 0, 0, 0), Padding = new Thickness(8, 0, 0, 0), Margin = new Thickness(0, 4, 0, 0), Child = hw });
        }
        AddWith(GtaInstallService.BuildFunky, null, null, stable, Size(GtaInstallService.BuildFunky));
        if (Present(GtaInstallService.BuildCurrent))
            Add(GtaInstallService.BuildCurrent, null, null, // no old level name (there are no levels any more)
                Loc.T(GtaInstallService.IsShelved(_game!, GtaInstallService.BuildCurrent) && active != GtaInstallService.BuildCurrent ? "gta.build.aside.text" : "build.current.text"), Size(GtaInstallService.BuildCurrent));
        var open = new Button
        {
            Content = Loc.T("build.custom.open") + " ›", Style = St("SecondaryButton"), Height = 28, FontSize = 10, FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_busy,
        };
        Glass.SetRadius(open, 14);
        open.Click += (_, e) => { e.Handled = true; if (match is { Record: not null, Said: not null }) { PcMatch.Leave(_s, _m, GtaInstallService.CustomKey); _pickId = GtaInstallService.BuildCustom; Render(); } if (GtaModsWindow.Show(this, _s, _game!, _s.DownloadsDir(_m))) { _matchedFull = null; _pickId = GtaInstallService.BuildCustom; Render(); } };
        Add(GtaInstallService.BuildCustom, null, open, match is { Record: not null, Said: null } ? PcMatchSheets.Caption(match.Mine) : Loc.T("build.custom.text"), Size(GtaInstallService.BuildCustom));
        if (Directory.Exists(GtaInstallService.SavesCopies))
        {
            var saves = new Button { Content = Loc.T("gta.saves.open"), Style = St("SecondaryButton"), Height = 28, FontSize = 11, Padding = new Thickness(12, 0, 12, 0), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
            Glass.SetRadius(saves, 14);
            saves.Click += (_, _) => { try { Process.Start("explorer.exe", $"\"{GtaInstallService.SavesCopies}\""); } catch { } };
            p.Children.Add(saves);
        }
        return p;
    }

    // ---------------------------------------------------------------- 28.12: "Match to my PC", as on the page of the other games

    private (bool Has, PcMatch.Record? Record, int Mine, bool CanUndo, PcMatchSheets.Result? Said) MatchState(bool customThere)
    {
        try
        {
            // "Build it yourself" is there and another card is picked: there is no build to match
            if (AppConfig.NexusEdition || customThere && Pick != GtaInstallService.BuildCustom || PcMatch.Load(_m.Id) == null) return default;
            if (!customThere && Pick == GtaInstallService.BuildFunky && _matchedFull != null) return (true, null, 0, false, _matchedFull);
            if (PcMatch.Get(_s, GtaInstallService.CustomKey) is not { } r) return (true, null, 0, false, null);
            var undo = PcMatch.CanUndo(_s, GtaInstallService.CustomKey, customThere);
            if (r.Level == 0) return (true, null, 0, undo, null);
            if (PcMatch.ForGta(_s, _game!) is not { } m) return (true, r, 0, undo, null);
            var now = m.Rows.ToDictionary(x => x.Folder, x => x.On, StringComparer.OrdinalIgnoreCase);
            return (true, r, PcMatch.Mine(r, now, m).Count, undo, customThere ? null : PcMatchSheets.Result.For(m, r, now));
        }
        catch (Exception ex) { AppLog.Write("match: " + ex.Message); return default; }
    }

    /// <summary>The card "Recommended" is the picked one (see SetupView): its set waits for the install.</summary>
    private bool Recommended((bool Has, PcMatch.Record? Record, int Mine, bool CanUndo, PcMatchSheets.Result? Said) match) =>
        match is { Has: true, Said: not null } && (match.Record == null || Pick == GtaInstallService.BuildCustom);

    private bool _matching;

    private async Task MatchAsync()
    {
        if (_busy || _matching || _game is not { } game) return;
        _matching = true;
        try
        {
            if (PcMatch.ForGta(_s, game) is not { } model) return;
            var there = GtaInstallService.ActiveBuild(game) == GtaInstallService.BuildCustom || GtaInstallService.IsShelved(game, GtaInstallService.BuildCustom);
            if (await PcMatchSheets.FitAsync(this, model, _m.PcCheck, game) is not { } hw || _busy || game != _game) return;
            var now = model.Rows.ToDictionary(r => r.Folder, r => r.On, StringComparer.OrdinalIgnoreCase);
            if (there)
            {
                var (off, stay) = model.Lighten(now, hw.Fit.G, hw.Fit.P);
                if (!PcMatchSheets.Lighten(this, off.Select(model.NameOf).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList(), stay.Count)) return;
                PcMatch.LightenGta(_s, off, Pick);
                Render();
                return;
            }
            var rec = PcMatch.Get(_s, GtaInstallService.CustomKey);
            var own = rec == null && GtaInstallService.CustomChoices(_s).Any(x => x.Value);
            var a = PcMatchWindow.Straight(model, hw.Fit);
            // the full set leaves no record here, so the second press is counted by the window itself
            var atOnce = PcMatch.AtOnce(hw.Fit, rec != null || _matchedFull != null, own, false, MatchSpace(game, a.On) is { Short: true });
            if (!atOnce)
            {
                if (PcMatchWindow.Show(this, model, hw.Hw, hw.Fit, rec != null ? PcMatch.Mine(rec, now, model) : null, on => MatchSpace(game, on)) is not { } picked) return;
                a = picked;
            }
            if (a.IsFull(model)) // everything: this is Funky's modlist
            {
                _pickId = GtaInstallService.BuildFunky;
                _matchedFull = PcMatchSheets.Result.For(model, new PcMatch.Record { Level = a.Level, BelowGame = hw.Fit.BelowGame }, a.On);
                Render();
                return;
            }
            if (own && !PcMatchSheets.Ask(this, Loc.T("match.own"), Loc.T("match.own.yes"), Loc.T("match.own.no"))) return;
            PcMatch.ApplyGta(_s, a.Level, a.Set, a.On, Pick, installed: false, hw.Fit.BelowGame);
            _pickId = GtaInstallService.BuildCustom;
            Render();
        }
        catch (Exception ex) { Dialog.Show(this, PlayerError.Say(ex), Loc.T("match.button"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { _matching = false; }
    }

    private PcMatchSheets.Result? _matchedFull; // the full set is Funky's modlist and leaves no record of its own

    private void MatchUndo()
    {
        if (_busy) return;
        var pick = PcMatch.Undo(_s, _m, GtaInstallService.CustomKey);
        _pickId = pick.Length > 0 ? pick : null;
        Render();
    }

    /// <summary>What the set takes: the archives not on the disk yet and the mods in the game.</summary>
    private PcMatchWindow.Space? MatchSpace(string game, Dictionary<string, bool> on)
    {
        const string key = GtaInstallService.CustomKey;
        var had = _s.ModChoices.GetValueOrDefault(key);
        try
        {
            _s.ModChoices[key] = on; // only for the count, put back below, nothing is saved
            var downloads = _s.DownloadsDir(_m);
            if (GtaInstallService.PlanFor(_s, game, downloads, GtaInstallService.BuildCustom, 0) is not { } plan) return null;
            var need = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            void Need(string dir, long bytes) { var d = DiskSpace.Root(dir); need[d] = need.GetValueOrDefault(d) + bytes; }
            foreach (var x in plan.Install)
            {
                Need(game, x.Archive.Size * 3 / 2);
                if (x.Archive.LocalFileName.Length == 0 || !ManualQueue.IsPresent(downloads, x.Archive.LocalFileName, x.Archive.Size)) Need(downloads, x.Archive.Size);
            }
            return SetupView.MatchSpaceOf(need, game);
        }
        catch (Exception ex) { AppLog.Write("match, disk: " + ex.Message); return null; }
        finally { if (had == null) _s.ModChoices.Remove(key); else _s.ModChoices[key] = had; }
    }

    private static FrameworkElement CardHead(string title, string? version, bool selected, bool installedTag, bool waitingTag)
    {
        var w = new WrapPanel();
        w.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        if (version is { Length: > 0 })
            w.Children.Add(new TextBlock { Text = version, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Rgb(0xFF, 0xD9, 0xD5, 0xE6), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        Border Tag(string text, Brush bg, Brush fg, bool tick = true) => new()
        {
            Background = bg, CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = (tick ? "✓ " : "") + text, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = fg },
        };
        if (selected) w.Children.Add(Tag(Loc.T("build.selected"), Rgb(0xFF, 0xFF, 0x45, 0xD0), Brushes.White));
        if (installedTag) w.Children.Add(Tag(Loc.T("gta.build.ingame"), Rgb(0x40, 0x50, 0xC8, 0x8C), Rgb(0xFF, 0x8F, 0xE0, 0xB0)));
        if (waitingTag) w.Children.Add(Tag(Loc.T("gta.build.waiting"), Rgb(0x30, 0xFF, 0xFF, 0xFF), Rgb(0xFF, 0xD9, 0xD5, 0xE6), tick: false));
        return w;
    }

    private static TextBlock CardText(string t) => new()
    {
        Text = t, FontSize = 11, FontWeight = FontWeights.Light, Foreground = Rgb(0xFF, 0xB3, 0xAF, 0xC2), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
    };

    /// <summary>A switch broken off: go on, or put back as it was. Nothing else starts until one is chosen.</summary>
    private StackPanel PendingCard(GtaInstallService.Pending s)
    {
        var p = Card(Loc.T("gta.sw.pending.title"));
        p.Children.Add(Muted(Loc.F("gta.sw.pending.text", s.From != null ? Nom(s.From) : Loc.T("gta.build.clean"), Nom(s.To)), R("PcWarning")));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var go = new Button { Content = Loc.T("gta.sw.continue"), Style = St("MainButton"), Height = 34, Padding = new Thickness(18, 0, 18, 0), IsEnabled = !_busy };
        Glass.SetRadius(go, 12);
        go.Click += async (_, _) => await SwitchAsync(s.To, play: false);
        var back = new Button { Content = Loc.T("gta.sw.revert"), Style = St("SecondaryButton"), Height = 34, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(9, 0, 0, 0), IsEnabled = !_busy };
        Glass.SetRadius(back, 12);
        back.Click += async (_, _) => await RevertAsync();
        row.Children.Add(go);
        row.Children.Add(back);
        p.Children.Add(row);
        return p;
    }

    private static StackPanel Card(string title)
    {
        var p = new StackPanel();
        p.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        return p;
    }

    private static Border Wrap(StackPanel p) => new()
    {
        // iOS style: plain glass cards
        Background = R("GlassFill"), BorderBrush = R("GlassBorder"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(0, 0, 0, 12), Child = p,
    };

    private static TextBlock Muted(string text, Brush? color = null) => new()
    {
        Text = text, FontSize = 12.5, FontWeight = FontWeights.Light, Foreground = color ?? R("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
    };

    private FrameworkElement Step(string name, string note, bool done, bool required, string page, Action? pickFile, string? pickLabel = null)
    {
        var box = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        if (page.Length > 0)
        {
            var open = new Button { Content = Loc.T("gta.step.page"), Style = St(required && !done ? "TodoButton" : "SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0) };
            open.Click += (_, _) => { try { PlayService.OpenUrl(page); } catch { } };
            actions.Children.Add(open);
        }
        if (pickFile != null)
        {
            var pick = new Button { Content = pickLabel ?? Loc.T("gta.step.pick"), Style = St("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0) };
            pick.Click += (_, _) => pickFile();
            actions.Children.Add(pick);
        }
        DockPanel.SetDock(actions, Dock.Right);
        box.Children.Add(actions);
        var left = new StackPanel();
        var mark = done ? "✓  " : required ? "•  " : "○  ";
        left.Children.Add(new TextBlock
        {
            Text = mark + name + (required ? "" : "  " + Loc.T("gta.step.optional")), FontSize = 13.5, FontWeight = FontWeights.SemiBold,
            Foreground = done ? R("Link") : required ? R("PcWarning") : ThemeColors.Res("GtaText"), TextWrapping = TextWrapping.Wrap,
        });
        if (!done && note.Length > 0) left.Children.Add(Muted(note));
        box.Children.Add(left);
        return box;
    }

    private FrameworkElement NveDlcStep(List<string> missing, string file, string text = "gta.nvedlc")
    {
        var done = missing.Count == 0;
        var step = (DockPanel)Step(Loc.T(text + ".title"), Loc.F(text + ".note", text == "gta.nvedlc" ? missing.Count
            : text == "gta.nvedlc.clean" ? string.Join(", ", missing.Select(x => x.Replace("<Item>dlcpacks:/", "").Replace("/</Item>", "").Trim())) : string.Join(" ", missing)), done, true, "", null);
        if (done) return step;
        // three buttons: under the text, not beside it (the note is long)
        var actions = new WrapPanel { Margin = new Thickness(-8, 8, 0, 0) };
        ((StackPanel)step.Children[1]).Children.Add(actions);
        var copy = new Button { Content = Loc.T("gta.nvedlc.copy"), Style = St("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0) };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(string.Join("\r\n", missing) + "\r\n"); copy.Content = Loc.T("gta.nvedlc.copied"); } catch { }
        };
        var open = new Button { Content = Loc.T("gta.nvedlc.open"), Style = St("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0) };
        open.Click += (_, _) => { try { Process.Start("explorer.exe", $"/select,\"{file}\""); } catch { } };
        var check = new Button { Content = Loc.T("gta.nvedlc.check"), Style = St("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0) };
        var clean = text == "gta.nvedlc.clean";
        check.Click += async (_, _) => { if (_busy) return; if (clean) await RestoreAsync(asked: true); else Render(); };
        if (text is "gta.nvedlc" or "gta.nvedlc.clean") actions.Children.Add(copy);     // the old line is taken out, not pasted
        actions.Children.Add(open);
        actions.Children.Add(check);
        if (clean)
        {
            // he may keep them: the packs stay with NVE, and the result says so
            var keep = new Button { Content = Loc.T("gta.nvedlc.keep"), Style = St("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0) };
            keep.Click += async (_, _) => { if (!_busy) await RestoreAsync(asked: true, keepNve: true); };
            actions.Children.Add(keep);
        }
        return step;
    }

    // ---------------------------------------------------------------- actions

    /// <summary>the game folder changes only while nothing runs (tests 135).</summary>
    internal static bool CanPickFolder(bool busy) => !busy;

    private void PickFolder()
    {
        if (!CanPickFolder(_busy)) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Loc.T("gta.folder.pick") };
        if (dlg.ShowDialog(this) != true) return;
        if (!File.Exists(Path.Combine(dlg.FolderName, GtaInstallService.GameExe)))
        {
            Dialog.Show(this, Loc.F("gta.folder.wrong", GtaInstallService.GameExe), Title);
            return;
        }
        _game = dlg.FolderName;
        _s.InstallDirs[GtaInstallService.GameKey] = _game;
        _s.Save();
        Render();
    }

    /// <summary>The player points to his own archive of a mod: a copy goes to the downloads folder under the name the list expects.</summary>
    private async void PickUserArchive(GtaInstallService.Mod x, string downloads)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "*.zip;*.rar;*.7z|*.zip;*.rar;*.7z", Title = Loc.T("gta.step.pick") };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            // another version of the archive is told right here, not at the end of the install
            IsEnabled = false; Mouse.OverrideCursor = Cursors.Wait;
            bool right;
            try { right = await Task.Run(() => GtaInstallService.IsUserArchive(x, dlg.FileName)); }
            finally { Mouse.OverrideCursor = null; IsEnabled = true; }
            if (!right)
            {
                AppLog.Write($"gta: the picked archive is not the one of the list: {x.Id}, {Path.GetFileName(dlg.FileName)}");
                Dialog.Show(this, Loc.F("gta.pick.otherver", Path.GetFileName(dlg.FileName), x.Shown, x.UserArchive!.Expect), Title);
                return;
            }
            SafeFile.CreateDir(downloads);
            var expect = x.UserArchive!.Expect;
            var name = expect.Length > 0 && expect.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Path.HasExtension(expect)
                ? expect : Path.GetFileName(dlg.FileName);
            // Dispatch V's check pattern wants its name in the file
            if (!Path.HasExtension(expect) && !name.Contains(expect.Split(' ')[0], StringComparison.OrdinalIgnoreCase))
                name = expect + Path.GetExtension(dlg.FileName);
            SafeFile.Copy(dlg.FileName, Path.Combine(downloads, name));
        }
        catch (Exception ex) { Dialog.Show(this, PlayerError.Say(ex), Title); }
        Render();
    }

    private void PutScriptHook(string zip)
    {
        if (_game == null) return;
        try { GtaInstallService.InstallScriptHook(_game, zip); }
        catch (Exception ex) { Dialog.Show(this, NetErrors.Friendly(PlayerError.Say(ex), NetErrors.Describe(ex), "gta"), Title); }
        Render();
    }

    private void PickScriptHook()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Script Hook V (ScriptHookV_*.zip)|ScriptHookV_*.zip;*.zip", Title = Loc.T("gta.step.pick") };
        if (dlg.ShowDialog(this) == true) PutScriptHook(dlg.FileName);
    }

    private static string? DispatchFile(GtaInstallService.Plan plan, string downloads)
    {
        var x = plan.Install.First(y => y.UserArchive != null);
        if (x.Install.Check.FirstOrDefault() is not { } c) return null;
        var pattern = c.Replace("{downloads}", downloads).Replace('/', '\\');
        var dir = Path.GetDirectoryName(pattern)!;
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, Path.GetFileName(pattern)).FirstOrDefault() : null;
    }

    /// <summary>The player points to his Dispatch V archive: a copy goes to the downloads folder under a name the list expects.</summary>
    private void PickDispatch(string downloads)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Dispatch V (*.rar;*.zip;*.7z)|*.rar;*.zip;*.7z", Title = Loc.T("gta.step.pick") };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            SafeFile.CreateDir(downloads);
            var name = Path.GetFileName(dlg.FileName);
            if (!name.Contains("Dispatch V FEAR Edition", StringComparison.OrdinalIgnoreCase)) name = "Dispatch V FEAR Edition" + Path.GetExtension(name);
            SafeFile.Copy(dlg.FileName, Path.Combine(downloads, name));
        }
        catch (Exception ex) { Dialog.Show(this, PlayerError.Say(ex), Title); }
        Render();
    }

    private Task InstallAsync() => SwitchAsync(Pick, play: false);

    /// <summary>the archives' download runs now: INSTALL turns into "Pause"; closing the window lets it go on.</summary>
    private CancellationTokenSource? _fetch;
    /// <summary>statistics: the kind of what went wrong in the last download, or null.</summary>
    private string? _fetchStep;

    /// <summary>
    /// the archives are downloaded first, the game untouched. "Pause" stops it (it goes on
    /// only by the button); the window closed (or the launcher) lets it go on: in the background now, at the next start otherwise.
    /// True = everything is here and the window is open: the game folder is written next, by this button press.
    /// </summary>
    private async Task<bool> FetchAsync(GtaInstallService.Plan plan, string downloads, IProgress<string> progress, string key)
    {
        await GtaBackground.StopAsync(); // a download going on by itself since the launcher's start: never two of one file
        InstallState.Set(_s, _m, InstallState.Run, key);
        var cts = _fetch = new CancellationTokenSource();
        _busy = true; Buttons();
        try
        {
            for (var round = 0; round < 3; round++)
            {
                var need = await GtaInstallService.PrefetchAsync(downloads, plan, progress, cts.Token);
                _fetchStep = need.Count > 0 ? "manual" : null;
                if (need.Count == 0 || !IsVisible) break;
                var win = new ManualDownloadWindow(need, downloads) { Owner = this };
                win.ShowDialog();
                if (need.All(i => i.Done)) _fetchStep = null;
                if (!need.Any(i => i.Done)) break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _fetchStep = Stats.StepOf(ex); AppLog.Write("gta prefetch: " + ex); }
        _fetch = null;
        _busy = false;
        if (cts.IsCancellationRequested)
        {
            _fetchStep = null;
            InstallState.Set(_s, _m, InstallState.Paused, key);
            AppLog.Write("gta: download paused by the player");
            Buttons();
            _status.Text = Loc.F("inst.paused", Loc.T("setup.resume"));
            _status.Foreground = R("Secondary");
            return false;
        }
        InstallState.Clear(_s, _m);
        if (!IsVisible) { AppLog.Write("gta: archives downloaded with the window closed; the game folder waits for the button"); return false; }
        Buttons();
        return true;
    }

    /// <summary>
    /// INSTALL / UPDATE of the picked build and PLAY on a build set aside. Everything is checked before a file
    /// moves: the game closed, the archives here (downloaded first), Script Hook V, room on the disk; the
    /// player is asked with the size of the build set aside; the saves are copied first.
    /// </summary>
    private async Task SwitchAsync(string to, bool play)
    {
        if (_busy || _game == null) return;
        var game = _game;
        var downloads = _s.DownloadsDir(_m);
        var active = GtaInstallService.ActiveBuild(game);
        var pending = GtaInstallService.PendingSwitch(game);
        if (pending != null) to = pending.To;
        var level = pending?.Level ?? LevelOf(to);
        var curLevel = LevelOf(GtaInstallService.BuildCurrent);
        GtaInstallService.Plan? PlanOf() => GtaInstallService.PlanFor(_s, game, downloads, to, to == GtaInstallService.BuildCurrent ? level : curLevel);
        var progress = new UiProgress<string>(t => _status.Text = t);
        var other = active != null && active != to;
        // statistics (only with "Allow"): an install or an update; a build only brought back from the shelf is neither
        var stats = !GtaInstallService.IsShelved(game, to) || GtaInstallService.IsIncomplete(game, to)
            ? new GtaStats.Install((pending != null ? pending.From : active) == to && GtaInstallService.HasUpdate(_s, to)) : null;
        _fetchStep = null;
        if (pending == null)
        {
            if (GtaInstallService.GameRunning()) { Dialog.Show(this, Loc.T("gta.err.running"), Title); return; }
            if (to == GtaInstallService.BuildFunky && active != to && GtaInstallService.HasNve(game)
                && Dialog.Show(this, Loc.T("gta.sw.nve"), BuildName(to), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var fresh = !GtaInstallService.IsShelved(game, to) || GtaInstallService.IsIncomplete(game, to);
            var p0 = fresh ? PlanOf() : null;
            var newBuild = p0 != null && (other || active == null);
            var spaceAccepted = false;
            if (p0 != null)
            {
                // INSTALL works before the Nexus login; one "Before
                // installing" window with only what is left (the login, the room on the disk), no 18+ question here
                var space = newBuild ? GtaInstallService.SpaceShort(game, p0) : null;
                if (!BeforeInstallWindow.Ask(this, false, new BeforeInstallWindow.Context
                    {
                        S = _s, M = _m, NexusDownloads = GtaInstallService.NeedsNexus(p0, downloads), DiskShort = () => space,
                    })) return;
                spaceAccepted = space != null;
                stats?.Start();
                // the archives first, with the game untouched (free Nexus account: the download window); "Pause" stops here
                if (!await FetchAsync(p0, downloads, progress, GtaBackground.Key(to, to == GtaInstallService.BuildCurrent ? level : curLevel, game))) { stats?.Failed(_fetchStep ?? "cancel"); return; }
            }
            var check = GtaInstallService.CheckSwitch(game, to, newBuild ? p0 : null, downloads);
            // a new build does not start with archives missing (their download would run with no "Pause" in the game folder's step)
            if (!check.CanStart && !(check.NoSpace && spaceAccepted) && (newBuild || check.MissingArchives.Count == 0 && p0 == null))
            { stats?.Failed(GtaStats.StepOf(check, _fetchStep)); _status.Text = check.Reason; _status.Foreground = R("PcWarning"); return; }
            if (other)
            {
                if (check.MissingFiles.Count > 0 && Dialog.Show(this, Loc.F("gta.sw.missing", check.MissingFiles.Count, string.Join("\n", check.MissingFiles.Take(10)) + (check.MissingFiles.Count > 10 ? "\n…" : "")),
                        Loc.T("gta.sw.missing.title"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Loc.T("gta.sw.missing.yes"), Loc.T("mods.cancel")) != MessageBoxResult.Yes) { stats?.Failed("cancel"); return; }
                if (Dialog.Show(this, Cap(Loc.F("gta.sw.ask", Nom(active!), Acc(to), GtaInstallService.Gb(check.ShelveBytes), Cap(Nom(active!)))), BuildName(to),
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) != MessageBoxResult.Yes) { stats?.Failed("cancel"); return; }
            }
        }
        stats?.Start(); // "Continue" after a break comes here at once
        _busy = true;
        Buttons();
        string text;
        var done = false;
        try
        {
            if (other || pending != null) try { await Task.Run(() => GtaInstallService.CopySaves()); } catch (Exception ex) { AppLog.Write("gta saves copy: " + ex.Message); }
            GtaInstallService.SwitchResult r;
            var round = 0;
            while (true)
            {
                r = await GtaInstallService.SwitchAsync(game, to, level, PlanOf, downloads, progress, CancellationToken.None);
                if (r.Install is { NeedManual.Count: > 0 } inst && round++ < 3)
                {
                    // free Nexus account: "Slow download" for each file, then the install goes on
                    var win = new ManualDownloadWindow(inst.NeedManual, downloads) { Owner = this };
                    win.ShowDialog();
                    if (inst.NeedManual.Any(i => i.Done)) continue;
                }
                break;
            }
            _s.InstallDirs[GtaInstallService.GameKey] = game;
            // what is in the game now for this build (a build only brought back from the shelf keeps its own)
            if (r.Done && r.Install is { Errors.Count: 0 }) GtaInstallService.MarkInstalled(_s, to);
            _s.Save();
            done = r.Done;
            if (r.Done && (r.Install == null || r.Install.Errors.Count == 0)) stats?.Done(); else stats?.Failed(GtaStats.StepOf(r, _fetchStep));
            var lines = new List<string>();
            if (r.Done) lines.Add(r.Install == null || r.Install.Errors.Count == 0 ? Cap(Loc.F("gta.sw.done", Nom(to))) : Loc.T("gta.done"));
            else if (r.Install != null) lines.Add(Loc.F("gta.done.partial", r.Install.Installed, PlanOf()?.Install.Count ?? 0, string.Join("\n", r.Install.Errors.Take(6))));
            else lines.Add(string.Join("\n", r.Errors.Take(6)));
            if (r.NotRestored.Count > 0) lines.Add(Loc.F("gta.sw.notrestored", string.Join(", ", r.NotRestored.Take(6))));
            if (r.GameUpdated && r.NotRestored.Count == 0) lines.Add(Loc.T("gta.sw.updated"));
            text = string.Join("\n\n", lines);
        }
        catch (Exception ex) { stats?.Failed(Stats.StepOf(ex)); AppLog.Write("gta switch failed: " + ex); text = NetErrors.Friendly(PlayerError.Say(ex), NetErrors.Describe(ex), "gta"); }
        _busy = false;
        _pickId = null;
        Render();
        _status.Text = text;
        if (play && done) Play();
    }

    private async Task RevertAsync()
    {
        if (_busy || _game == null) return;
        if (GtaInstallService.GameRunning()) { Dialog.Show(this, Loc.T("gta.err.running"), Title); return; }
        _busy = true;
        Buttons();
        var game = _game;
        var r = await Task.Run(() => GtaInstallService.RevertSwitch(game));
        _busy = false;
        _pickId = null;
        Render();
        _status.Text = r.Errors.Count == 0 ? Loc.T("gta.sw.reverted") : string.Join("\n", r.Errors.Take(6));
    }

    private async Task RestoreAsync(bool asked = false, bool keepNve = false)
    {
        if (_busy || _game == null) return;
        if (GtaInstallService.GameRunning()) { Dialog.Show(this, Loc.T("gta.err.running"), Title); return; }
        var check = GtaInstallService.CheckJournal(_game);
        if (!check.Ok) { _status.Text = check.Reason; _status.Foreground = R("PcWarning"); return; }
        if (!asked && Dialog.Show(this, Loc.T("gta.restore.ask"), Loc.T("gta.restore"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            != MessageBoxResult.Yes) return;
        // point 5: NVE's list still names packs of ours -> first the step "take the lines out" (we never edit
        // NVE's file); "Check" goes on once they are gone, "Keep with NVE" goes on and leaves those packs
        if (!keepNve && GtaInstallService.NveLinesOfOurPacks(_game) is { Count: > 0 } nveLines)
        {
            _cleanNve = nveLines;
            Render();
            _status.Text = Loc.T("gta.nvedlc.clean.status");
            return;
        }
        _cleanNve = null;
        _busy = true;
        Buttons();
        var game = _game;
        var c = await Task.Run(() => GtaInstallService.CleanGame(game, keepNve: keepNve));
        _busy = false;
        _pickId = null;
        Render();
        var lines = new List<string>();
        if (c.Moved.Errors.Count > 0) lines.Add(Loc.F("gta.restore.errors", string.Join("\n", c.Moved.Errors.Take(6))));
        else lines.Add(Loc.T("gta.clean.done"));
        if (c.Moved.NotRestored.Count > 0) lines.Add(Loc.F("gta.sw.notrestored", string.Join(", ", c.Moved.NotRestored.Take(6))));
        if (c.ForceWin32Left) lines.Add(Loc.T("gta.clean.forcewin32"));
        if (c.KeptForNve is { Count: > 0 } kept) lines.Add(Loc.F("gta.clean.keptnve", string.Join(", ", kept)));
        if (!c.Known) lines.Add(Loc.T("gta.clean.unknown"));
        else if (c.Foreign.Count == 0 && c.MissingGameFiles.Count == 0) lines.Add(Loc.T("gta.clean.same"));
        else
        {
            if (c.Foreign.Count > 0) lines.Add(Loc.F("gta.clean.foreign", string.Join("\n", c.Foreign.Take(8)) + (c.Foreign.Count > 8 ? "\n…" : "")));
            if (c.MissingGameFiles.Count > 0) lines.Add(Loc.F("gta.clean.missing", c.MissingGameFiles.Count));
        }
        _status.Text = string.Join("\n\n", lines);
    }

    private static int _beWatch;

    /// <summary>
    /// the first minute and a half after PLAY: BattlEye came up after all (the game started without args.txt)?
    /// One window per start; the game is never closed by us.
    /// </summary>
    private static void WatchBattlEye(Window? owner)
    {
        var run = Interlocked.Increment(ref _beWatch);
        _ = Task.Run(async () =>
        {
            for (var i = 0; i < 30 && run == Volatile.Read(ref _beWatch); i++)
            {
                await Task.Delay(3000);
                if (!GtaInstallService.BattlEyeProcesses.Any(n => { var p = Process.GetProcessesByName(n); var any = p.Length > 0; foreach (var x in p) x.Dispose(); return any; })) continue;
                AppLog.Write("gta play: BattlEye is running, mods are off in this start");
                Application.Current?.Dispatcher.BeginInvoke(() =>
                    Dialog.Show(owner is { IsLoaded: true } ? owner : Application.Current.MainWindow, Loc.T("gta.be.text"), Loc.T("gta.be.title"), MessageBoxButton.OK, MessageBoxImage.Warning));
                return;
            }
        });
    }

    private static int _startWatch;

    /// <summary>
    /// the game never came up after PLAY -> the window says what the launcher knows:
    /// it found no cause, the guess about Rockstar Games Launcher or Steam with "maybe", and one main button: the report to support.
    /// </summary>
    private static void WatchStart(Settings s, Modlist m, bool mods)
    {
        var run = Interlocked.Increment(ref _startWatch);
        _ = Task.Run(async () =>
        {
            for (var i = 0; i < 60 && run == Volatile.Read(ref _startWatch); i++)
            {
                await Task.Delay(5000);
                if (!GtaInstallService.GameRunning()) continue;
                // the measurements, only with the player's own tick and only our modlist, never the clean game
                if (!mods || Measurements.Begin(s, GtaInstallService.ModlistId, GtaInstallService.GameExe) is not { } one) return;
                while (GtaInstallService.GameRunning()) await Task.Delay(2000);
                // how it closed is not known here: nothing is said about an error
                if (Measurements.End(one)) Application.Current?.Dispatcher.BeginInvoke(() => { _ = (Application.Current.MainWindow as MainWindow)?.AfterGameAsync(one, null); });
                return;
            }
            if (run != Volatile.Read(ref _startWatch)) return;
            AppLog.Write("gta play: the game did not come up within 5 minutes");
            Application.Current?.Dispatcher.BeginInvoke(async () =>
            {
                var owner = Application.Current.MainWindow;
                var why = new ProblemDiagnosis(ProblemReason.Unknown, Loc.T("gta.problem.none"), ProblemChoice.Report);
                ReportSummary.Problem(s, m, Services.Build.Ui.T("GTA V не запустилась за 5 минут", "GTA V did not start within 5 minutes"), why.Text);
                IReadOnlyList<string> parts = [];
                try { parts = Runtimes.MissingForShvdn(Runtimes.NetRelease(), Runtimes.VcX64()); } catch { }
                var win = new LaunchProblemWindow(new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, null), null, why, gta: true, runtimes: parts) { Owner = owner };
                win.ShowDialog();
                if (win.Choice == ProblemChoice.Report) await LaunchProblem.SendReportAsync(s, m, Services.Build.Ui.T("окно «Игра не запустилась» (GTA V)", "the “The game did not start” window (GTA V)"));
            });
        });
    }

    private bool _closingGame;

    private async void Play()
    {
        if (_game == null || _closingGame) return; // PLAY is grey while the old game is being closed
        // the game still in memory (often after a crash): the start file did nothing and said nothing
        if (!_busy && GameAlive.Find(GtaInstallService.GameExe) is { Count: > 0 } found)
        {
            AppLog.Write($"gta play: pressed while {GtaInstallService.GameExe} is still there ({string.Join("; ", found)})");
            if (!GameAlive.Ask(this, _m.Game, _m.Game)) return;
            _closingGame = true; _play.IsEnabled = false;
            _status.Text = Loc.T("play.alive.closing");
            var gone = await GameAlive.CloseAsync(GtaInstallService.GameExe);
            if (gone) await GtaFirstRun.RockstarClosedAsync(); // a start while it is closing down is ignored
            _closingGame = false; _play.IsEnabled = true;
            _status.Text = gone ? "" : Loc.T("play.alive.fail");
            if (!gone) { Dialog.Show(this, Loc.T("play.alive.fail"), Loc.T("play.alive.title"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!IsLoaded) return; // the window was closed meanwhile
        }
        // the picked build is set aside: PLAY switches to it first (asked), then starts the game
        if (!_busy && Pick != GtaInstallService.ActiveBuild(_game) && GtaInstallService.IsShelved(_game, Pick)) { _ = SwitchAsync(Pick, play: true); return; }
        try
        {
            // the game's own launcher (Rockstar / Steam) starts it; args.txt carries -nobattleye
            // the Rockstar / Steam start file: GTA5_Enhanced.exe alone says "start GTA V with the Rockstar Games Launcher"
            var exe = File.Exists(Path.Combine(_game, "PlayGTAV.exe")) ? Path.Combine(_game, "PlayGTAV.exe") : Path.Combine(_game, GtaInstallService.GameExe);
            // args.txt may have lost the line (Rockstar Games Launcher update): back before the start; the key on
            // the command line too, in case the start file hands it over to the game
            // NVE gone since the last switch: packs left for it go to their build now (else Simple Mods Loader loads them)
            try { GtaInstallService.ReleaseNveKept(_game); } catch (Exception ex) { AppLog.Write("gta nve kept: " + ex.Message); }
            var mods = GtaInstallService.IsInstalled(_game);
            if (mods) GtaInstallService.EnsureNoBattlEye(_game);
            if (mods) try { GtaInstallService.MenuLanguage(_game); } catch (Exception ex) { AppLog.Write("gta menu language: " + ex.Message); }
            var game = _game;
            // brought over 18.12 after Funky's GTA test: the first start may crash while the mod
            // loader builds its cache: the launcher starts the game once more by itself
            var first = mods && GtaFirstRun.IsFirstStart(game);
            void Start() => Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = game, UseShellExecute = true, Arguments = mods ? GtaInstallService.NoBattlEye : "" });
            GtaFirstRun.NewPlay();
            Start();
            AppLog.Write("gta play: " + exe + (first ? " (first start with the loader: watching it)" : ""));
            if (first) GtaFirstRun.Watch(game, Start);
            if (mods) WatchBattlEye(Owner ?? Application.Current?.MainWindow);
            WatchStart(_s, _m, mods);
            if (mods) _ = Task.Run(() => GtaStats.PlayAsync());
            Close();
        }
        catch (Exception ex) { Dialog.Show(this, NetErrors.Friendly(PlayerError.Say(ex), NetErrors.Describe(ex), "gta"), Title); }
    }
}
