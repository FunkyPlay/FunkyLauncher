// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// («Да, делаем»; sketches "Простая установка — наброски"): the one window after
/// INSTALL. First the 18+ question, if the modlist has 18+ mods and the player has not answered (sketch 3), then "Before installing"
/// with only the steps not done yet (sketch 1). Every step done: the window closes by itself and the install starts. Closed by the
/// player: nothing is installed. The steps' logic is <see cref="BeforeInstall"/>.
/// </summary>
public sealed class BeforeInstallWindow : Window
{
    /// <summary>What the setup page found before the window opened (the window does not look for it again).</summary>
    public sealed class Context
    {
        public required Settings S { get; init; }
        public required Modlist M { get; init; }
        /// <summary>A plain folder offered instead of a path with non-Latin letters or spaces; null = the path is fine.</summary>
        public string? PlainPath { get; init; }
        /// <summary>The game files the modlist needs and the game has not got (names); null = all there.</summary>
        public string? FilesMissing { get; init; }
        public string? FilesKey { get; init; }
        /// <summary>Low disk space now ("D: free 12 GB, about 30 GB needed"), counted again after the 18+ answer; null = enough.</summary>
        public Func<string?> DiskShort { get; init; } = () => null;
        /// <summary>Opens the Nexus login (downloads Wabbajack first if needed). The progress gets the download's per cent.</summary>
        public Func<IProgress<int>, Task> StartLogin { get; init; } = OpenLoginAsync;
        public Func<bool> LoggedIn { get; init; } = () => WabbajackService.IsNexusLoggedIn;
        /// <summary>(GTA V): files come from Nexus (the login row); null = as the modlist says.</summary>
        public bool? NexusDownloads { get; init; }
    }

    /// <summary>The Nexus login from a window of its own (GTA V): Wabbajack downloaded first if needed, then opened.</summary>
    internal static async Task OpenLoginAsync(IProgress<int> progress)
    {
        if (WabbajackService.FindGui() == null) await WabbajackService.DownloadAsync(progress, CancellationToken.None);
        (Application.Current?.MainWindow as MainWindow)?.NexusAsked();
        PlayService.OpenWabbajackGui();
    }

    private readonly Context _c;
    private readonly StackPanel _body = new();
    private readonly System.Windows.Threading.DispatcherTimer _watch = new() { Interval = TimeSpan.FromSeconds(1.5) };
    /// <summary>The steps this window shows (once in, a step stays: it turns green when done).</summary>
    private readonly List<string> _steps;
    private bool _ageOpen, _pathDone, _filesDone, _diskDone, _starting;
    private string? _loginNote;
    private bool _loginBusy;

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);
    private static Style St(string key) => (Style)Application.Current.FindResource(key);

    /// <summary>Shows the window if anything is left to do. True = everything is done, the install may start.
    /// Auto (an unfinished install going on at the launcher's start): never a window; false if anything needs the player.</summary>
    public static bool Ask(Window owner, bool auto, Context c)
    {
        var w = new BeforeInstallWindow(c);
        // a window made and never shown still
        // counts as open for WPF, so the launcher did not end after its last window. Closed here when it is not shown.
        if (w._steps.Count == 0) { w.Close(); return true; }
        if (auto) { AppLog.Write($"before installing {c.M.Id}: needs the player ({string.Join(", ", w._steps)}), no window by itself"); w.Close(); return false; }
        AppLog.Write($"before installing {c.M.Id}: {string.Join(", ", w._steps)}");
        w.Owner = owner;
        var undim = Dialog.Dim(owner);
        try { return w.ShowDialog() == true; }
        finally { undim?.Invoke(); }
    }

    /// <summary>For --shots and the tests: the window's body as it is drawn now.</summary>
    internal static (FrameworkElement Body, BeforeInstallWindow Window) ForShots(Context c)
    {
        var w = new BeforeInstallWindow(c);
        w._watch.Stop();
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, w);
    }

    internal List<string> Steps => _steps;

    /// <summary>Shots: the Nexus login line as the login goes (Wabbajack downloading, waiting, failed).</summary>
    internal void ShotLoginNote(string? note) { _loginNote = note; Render(); }

    /// <summary>Shots: the age answered (in the shot's own settings, nothing saved), the list as after the button.</summary>
    internal void ShotAnswer(bool full)
    {
        _c.S.AdultAnswer = full ? "full" : "none";
        _c.S.AdultAnsweredAt = DateTime.Now;
        _ageOpen = false;
        if (!_steps.Contains(BeforeInstall.Age)) Insert(BeforeInstall.Age);
        Render();
    }
    internal bool AgeOpen => _ageOpen;

    private BeforeInstallWindow(Context c)
    {
        _c = c;
        _steps = BeforeInstall.Open(State());
        _ageOpen = _steps.Contains(BeforeInstall.Age);
        Title = Loc.T("before.title");
        Width = 640 + 48; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");
        Content = Dialog.Card(new Border { Padding = new Thickness(32, 28, 32, 26), Child = _body }, dense: true);
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        _watch.Tick += (_, _) => { if (_steps.Contains(BeforeInstall.Login) && _c.LoggedIn()) { _loginNote = null; Render(); } };
        Loaded += (_, _) => _watch.Start();
        Closed += (_, _) => _watch.Stop();
        Render();
    }

    private BeforeInstall.State State()
    {
        var s = _c.S; var m = _c.M;
        var wantedIfFull = ModChoices.AdultInBuild(m) && WantedIfFull(s, m);
        return new BeforeInstall.State(ModChoices.AdultInBuild(m), s.AdultAnswer, _c.NexusDownloads ?? Mo2Profile.IsNexusList(m), _c.LoggedIn(), s.NexusAdultShown,
            wantedIfFull, _c.PlainPath == null, _c.FilesMissing != null, _c.DiskShort() != null);
    }

    /// <summary>The 18+ mods wanted if the answer were "install it all" (the player may have switched them off in "Make it yours").</summary>
    /// <summary>the words depend on the modlist's data, never on mod names.</summary>
    internal static string AgeText(Modlist m) => Loc.T(m.SexualThemes == false ? "before.age.text" : "before.age.text.sexual");

    private static bool WantedIfFull(Settings s, Modlist m)
    {
        var was = s.AdultAnswer;
        try { s.AdultAnswer = "full"; return ModChoices.WantedAdult(s, m) > 0; }
        finally { s.AdultAnswer = was; }
    }

    private bool Done(string step) => step switch
    {
        BeforeInstall.Age => _c.S.AdultAnswer is "full" or "none",
        BeforeInstall.Login => _c.LoggedIn(),
        BeforeInstall.NexusAdult => _c.S.NexusAdultShown,
        BeforeInstall.PathStep => _pathDone,
        BeforeInstall.Files => _filesDone,
        BeforeInstall.Disk => _diskDone,
        _ => true,
    };

    /// <summary>The steps shown now: the ones the window opened with, plus "show 18+ on Nexus" and the disk once the 18+ answer
    /// makes them needed; "show 18+ on Nexus" goes when the answer is "without 18+".</summary>
    private List<string> Shown()
    {
        var st = State();
        if (BeforeInstall.NeedsNexusAdult(st) && !_steps.Contains(BeforeInstall.NexusAdult)) Insert(BeforeInstall.NexusAdult);
        if (!BeforeInstall.NeedsNexusAdult(st) && !_c.S.NexusAdultShown) _steps.Remove(BeforeInstall.NexusAdult);
        if (st.DiskShort && !_steps.Contains(BeforeInstall.Disk)) Insert(BeforeInstall.Disk);
        if (!st.DiskShort && !_diskDone) _steps.Remove(BeforeInstall.Disk);
        return _steps;
    }

    private static readonly string[] Order = { BeforeInstall.Age, BeforeInstall.Login, BeforeInstall.NexusAdult, BeforeInstall.PathStep, BeforeInstall.Files, BeforeInstall.Disk };

    private void Insert(string step)
    {
        _steps.Add(step);
        _steps.Sort((a, b) => Array.IndexOf(Order, a).CompareTo(Array.IndexOf(Order, b)));
    }

    internal void Render()
    {
        _body.Children.Clear();
        if (_ageOpen) { RenderAge(); return; }
        var steps = Shown();
        var head = new DockPanel();
        var close = new Button
        {
            Content = "✕", Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Top,
            Style = St("SecondaryButton"), Background = ThemeColors.Res("SheetClose"), BorderBrush = Brushes.Transparent,
            Foreground = ThemeColors.Res("SheetCloseText"), Margin = new Thickness(12, 0, 0, 0),
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = Loc.T("before.title"), FontSize = 25, FontWeight = FontWeights.SemiBold });
        _body.Children.Add(head);
        // "You only do this once" is true only of the 18+ answer and the Nexus login (and its 18+ switch); the folder,
        // the game files and the disk can come up again
        if (steps.Any(x => x is BeforeInstall.Age or BeforeInstall.Login or BeforeInstall.NexusAdult))
            _body.Children.Add(new TextBlock { Text = Loc.T("before.intro"), FontSize = 13.5, FontWeight = FontWeights.Light, Foreground = R("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 16) });
        else _body.Children.Add(new Border { Height = 16 });
        var n = 0;
        foreach (var step in steps) _body.Children.Add(StepRow(step, ++n));
        var all = steps.All(Done);
        if (all)
        {
            _body.Children.Add(new TextBlock { Text = Loc.T("before.starting"), FontSize = 13.5, Foreground = R("Ok"), Margin = new Thickness(2, 8, 0, 0) });
            StartSoon();
        }
    }

    /// <summary>Everything done: the player sees the last green tick for a moment, then the install starts.</summary>
    private void StartSoon()
    {
        if (_starting) return;
        _starting = true;
        _watch.Stop();
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        t.Tick += (_, _) => { t.Stop(); if (IsLoaded) { DialogResult = true; } };
        t.Start();
    }

    /// <summary>Sketch 3: "This modlist has 18+ mods", two equal buttons, the line we asked for under them.</summary>
    private void RenderAge()
    {
        var head = new DockPanel();
        var close = new Button
        {
            Content = "✕", Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Top,
            Style = St("SecondaryButton"), Background = ThemeColors.Res("SheetClose"), BorderBrush = Brushes.Transparent,
            Foreground = ThemeColors.Res("SheetCloseText"), Margin = new Thickness(12, 0, 0, 0),
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = Loc.T("before.age.title"), FontSize = 25, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        _body.Children.Add(head);
        _body.Children.Add(new TextBlock { Text = AgeText(_c.M), FontSize = 13.5, FontWeight = FontWeights.Light, Foreground = R("Secondary"), Margin = new Thickness(0, 6, 0, 16) });
        Button Big(string text, string style, bool full)
        {
            var b = new Button { Content = text, Style = St(style), Height = 46, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
            Glass.SetRadius(b, 13);
            b.Click += (_, _) =>
            {
                BeforeInstall.Answer(_c.S, _c.M, full);
                _ageOpen = false;
                if (!_steps.Contains(BeforeInstall.Age)) Insert(BeforeInstall.Age);
                Render();
            };
            return b;
        }
        _body.Children.Add(Big(Loc.T("before.age.full"), "MainButton", true));
        _body.Children.Add(Big(Loc.T("before.age.none"), "SecondaryButton", false));
        _body.Children.Add(new TextBlock { Text = Loc.T("before.age.legal"), FontSize = 12, FontWeight = FontWeights.Light, LineHeight = 17, Foreground = R("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 0, 0) });
    }

    private Border StepRow(string step, int n)
    {
        var done = Done(step);
        var s = _c.S;
        string title, hint;
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Button Btn(string text, bool primary, Action click)
        {
            var b = new Button { Content = text, Style = St(primary ? "MainButton" : "SecondaryButton"), Height = 38, FontSize = 14, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(10, 0, 0, 0) };
            Glass.SetRadius(b, 19);
            b.Click += (_, _) => click();
            right.Children.Add(b);
            return b;
        }
        void Ready() => right.Children.Add(new TextBlock { Text = Loc.T("before.ok"), FontSize = 14, Foreground = R("Ok"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
        switch (step)
        {
            case BeforeInstall.Age when s.NoAdult:
                title = Loc.T("before.age.none.title"); hint = Loc.T("before.age.none.hint");
                Btn(Loc.T("before.change"), false, ChangeAge);
                break;
            case BeforeInstall.Age:
                title = Loc.T("before.age.full.title"); hint = AgeText(_c.M);
                if (done) Ready();
                break;
            case BeforeInstall.Login:
                title = Loc.T("before.login.title");
                hint = done ? Loc.T("before.login.done") : _loginNote ?? Loc.T("before.login.hint");
                if (done) Ready();
                else Btn(Loc.T("before.login.go"), true, () => _ = LoginAsync()).IsEnabled = !_loginBusy;
                break;
            case BeforeInstall.NexusAdult:
                title = Loc.T("before.n18.title"); hint = Loc.T("before.n18.hint");
                if (done) Ready();
                else
                {
                    Btn(Loc.T("before.n18.open"), false, () => PlayService.OpenUrl(BeforeInstall.NexusAdultUrl));
                    Btn(Loc.T("before.ok"), false, () => { s.NexusAdultShown = true; s.Save(); AppLog.Write("18+ on Nexus: the player says it is on"); Render(); });
                }
                break;
            case BeforeInstall.PathStep:
                title = Loc.T("before.path.title"); hint = Loc.F("before.path.hint", _c.PlainPath ?? "");
                if (done) Ready();
                else
                {
                    Btn(Loc.T("before.path.use"), true, () => { s.SetInstallDir(_c.M, _c.PlainPath!); _pathDone = true; Render(); });
                    Btn(Loc.T("before.path.keep"), false, () => { _pathDone = true; Render(); });
                }
                break;
            case BeforeInstall.Files:
                title = Loc.T("before.files.title");
                hint = Loc.F("before.files.hint", _c.FilesMissing ?? "", _c.M.GameVersion) + " " + Loc.T(SystemCheck.NeedsDlc(_c.M) ? "before.files.check.dlc" : "before.files.check");
                if (done) Ready();
                else Btn(Loc.T("before.anyway"), false, () =>
                {
                    if (_c.FilesKey != null) { s.GameFilesAccepted.Add(_c.FilesKey); s.Save(); }
                    AppLog.Write($"game files: install anyway ({_c.FilesMissing} missing)");
                    _filesDone = true; Render();
                });
                break;
            default: // disk
                title = Loc.T("before.disk.title"); hint = _c.DiskShort() ?? "";
                if (done) Ready();
                else Btn(Loc.T("before.anyway"), false, () => { AppLog.Write("disk: continue anyway"); _diskDone = true; Render(); });
                break;
        }
        var mark = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(17), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0),
            Background = done ? ThemeColors.Res("BeforeDoneBg") : ThemeColors.Res("BeforeStepBg"),
            Child = new TextBlock
            {
                Text = done ? "✓" : n.ToString(), FontSize = done ? 17 : 15, FontWeight = FontWeights.SemiBold,
                Foreground = done ? Brushes.White : R("Text"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        texts.Children.Add(new TextBlock { Text = hint, FontSize = 13, FontWeight = FontWeights.Light, Foreground = R("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        var row = new DockPanel();
        DockPanel.SetDock(mark, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(mark);
        row.Children.Add(right);
        row.Children.Add(texts);
        return new Border
        {
            Background = ThemeColors.Res("BeforeRowBg"), BorderBrush = ThemeColors.Res("BeforeRowEdge"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 14, 16, 14), Margin = new Thickness(0, 0, 0, 10), Child = row,
        };
    }

    private void ChangeAge()
    {
        BeforeInstall.Forget(_c.S);
        _ageOpen = true;
        Render();
    }

    private async Task LoginAsync()
    {
        _loginBusy = true;
        Render();
        try
        {
            await _c.StartLogin(new UiProgress<int>(p => { _loginNote = Loc.F("before.login.wj", p); Render(); }));
            _loginNote = Loc.T("before.login.wait");
        }
        catch (Exception ex) { _loginNote = Loc.F("before.login.fail", FunkyLauncher.Core.PlayerError.Reason(ex)); AppLog.Write("before installing: login: " + ex.Message); }
        finally { _loginBusy = false; Render(); }
    }
}
