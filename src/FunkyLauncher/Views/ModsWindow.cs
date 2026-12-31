// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// 0.1.22: "Mods of the modlist" — every mod of the base with a switch, a search, "As in the modlist".
/// Frameworks the others stand on are locked. Saving rewrites the MO2 profile (the files stay on disk).
/// </summary>
public sealed class ModsWindow : Window
{
    private readonly Modlist _m;
    private readonly Settings _s;
    private readonly List<ModChoices.Item> _items;
    private readonly Dictionary<string, bool> _on;
    private readonly StackPanel _list = new();
    private readonly TextBlock _count = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _search = new() { Height = 36, FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0) }; // live test: the typed text was cut at the bottom
    private bool _saved;
    private readonly bool _custom;
    // what goes with what — needed mods, patches that switch by themselves, mods that do not work together
    private readonly ModRules _rules = new();
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _why = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>«name» in Russian, “name” in English (the texts quote {0} themselves; a list in {1} is quoted here).</summary>
    internal static string Quoted(string name) => Loc.Lang == "en" ? "\u201C" + name + "\u201D" : "«" + name + "»";

    private string NameOf(string folder) => _items.FirstOrDefault(x => x.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase))?.Name ?? folder;

    /// <summary>A switch flipped by the player: what it needs comes along, what needs it goes with it (asked), a mod that
    /// does not work with it goes off (asked). No answers "yes": nothing changes.</summary>
    private void Flip(string folder, bool on)
    {
        if (!on && !SureInStartedGame(folder)) { Render(); return; }
        if (on && _rules.ConflictsOn(folder, _on) is { Count: > 0 } bad)
        {
            if (Dialog.Show(this, Loc.F("mods.conflict", NameOf(folder), string.Join(", ", bad.Select(b => Quoted(NameOf(b))))), Loc.T("mods.conflict.title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Loc.T("mods.conflict.yes"), Loc.T("inst.wj.reinstall.no")) != MessageBoxResult.Yes) { Render(); return; }
            foreach (var b in bad) { _on[b] = false; foreach (var w in _rules.GoOffWith(b, _on)) _on[w] = false; }
        }
        if (!on && _rules.GoOffWith(folder, _on) is { Count: > 0 } with)
        {
            if (Dialog.Show(this, Loc.F("mods.offwith", NameOf(folder), string.Join("\n", with.Select(w => "• " + NameOf(w)))), Loc.T("mods.offwith.title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Loc.T("mods.offwith.yes"), Loc.T("inst.wj.reinstall.no")) != MessageBoxResult.Yes) { Render(); return; }
            foreach (var w in with) _on[w] = false;
        }
        _on[folder] = on;
        _why = _rules.Complete(_on, _known);
        Render();
    }
    // a mod that is not safe to take out goes off in a started game: asked at the switch
    private PcMatch.Levels? _levels;
    private bool _startedGame;
    private readonly HashSet<string> _sure = new(StringComparer.OrdinalIgnoreCase);

    private bool SureInStartedGame(string folder)
    {
        if (!_startedGame || _levels == null || _sure.Contains(folder) || _items.FirstOrDefault(i => i.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)) is not { On: true }
            || _levels.Mods.TryGetValue(folder, out var l) && l.Safe) return true;
        if (!PcMatchSheets.Ask(this, Loc.T("match.started"), Loc.T("match.started.yes"), Loc.T("mods.cancel"))) return false;
        _sure.Add(folder);
        return true;
    }

    private readonly Border _cleanup = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 12) };
    private List<ModCleanup.Item> _unused = new();

    /// <param name="draft">"Build it yourself" of a player who has another build: the choice is kept for that
    /// build's install (not written into the build in use, nothing deleted from its disk).</param>
    public static bool Show(Window owner, Settings s, Modlist m, bool custom = false, Action<Dictionary<string, bool>>? draft = null)
    {
        var w = new ModsWindow(s, m, custom, draft) { Owner = owner };
        // iOS style: a glass sheet over the dimmed, blurred launcher, as high as the launcher allows
        if (owner is { IsLoaded: true, ActualHeight: > 200 }) w.Height = Math.Min(w.Height, owner.ActualHeight - 20);
        if (owner is { IsLoaded: true, ActualWidth: > 400 }) w.Width = Math.Min(w.Width, owner.ActualWidth - 20);
        var undim = Dialog.Dim(owner);
        try { w.ShowDialog(); }
        finally { undim?.Invoke(); }
        return w._saved;
    }

    /// <summary>For --shots: the content without showing the window.</summary>
    internal static (FrameworkElement Body, Brush Bg, double Width, double Height) ForShots(Settings s, Modlist m, IReadOnlyCollection<string>? only = null, bool custom = false)
    {
        var w = new ModsWindow(s, m, custom);
        if (only != null) { w._only = new HashSet<string>(only, StringComparer.OrdinalIgnoreCase); w.Render(); }
        w._unused = ModCleanup.Find(s, m); // 0.1.31: the cleanup line, when there is something to clean
        w.RenderCleanup();
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, R("Bg"), w.Width, w.Height);
    }

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);

    private readonly Action<Dictionary<string, bool>>? _draft;

    private ModsWindow(Settings s, Modlist m, bool custom = false, Action<Dictionary<string, bool>>? draft = null)
    {
        _s = s; _m = m; _draft = draft;
        _items = ModChoices.Items(s, m);
        // after "without 18+" the 18+ mods' names and descriptions are not shown,
        // one line "18+ mods are hidden" instead; they come back only through "Change" of the answer
        if (s.NoAdult && ModChoices.AdultInBuild(m))
        {
            var gone = ModChoices.WithoutAdult(m);
            var hidden = Addons.All(m.Id).SelectMany(a => a.Mods).Where(gone).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _adultHidden = _items.Count(i => hidden.Contains(i.Folder));
            _items = _items.Where(i => !hidden.Contains(i.Folder)).ToList();
        }
        // "Build it yourself" lists the required mods first, the title and the line say what it is.
        // Only where the game has its "core" list: else the line "only the required mods are on" is not true
        _custom = custom && ModChoices.HasChoice(m) && Addons.Order(m.Id) is { Core.Count: > 0 };
        if (_custom) _items = _items.OrderBy(i => i.Core ? 0 : 1).ToList();
        _on = _items.ToDictionary(i => i.Folder, i => i.On, StringComparer.OrdinalIgnoreCase);
        _rules = ModRules.Of(m);
        _known = _items.Select(i => i.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _why = _rules.Complete(_on, _known);
        if (_draft == null && s.IsInstalled(m) && PcMatch.Ready(m.Id) is { } lv)
        {
            _levels = lv;
            try { _startedGame = m.ResolveSaveFolder() is { } sd && BackupService.CountSaves(sd) > 0; } catch { }
        }
        Title = Loc.F("mods.title", NiceTitle(m.Title));
        // iOS style: a glass sheet 720 wide (+ room for its shadow), no Windows frame
        // wider for the three PC load columns
        Width = (Choice ? 1060 : 720) + 48; Height = 760 + 48; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var root = new DockPanel { Margin = new Thickness(32, 29, 32, 23) };
        var head = new StackPanel();
        // the title and the round × on the right (as the other sheets)
        var top = new DockPanel();
        var close = new Button
        {
            Content = "\u2715", Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Top,
            Style = (Style)Application.Current.FindResource("SecondaryButton"), Background = ThemeColors.Res("SheetClose"), BorderBrush = Brushes.Transparent,
            Foreground = ThemeColors.Res("SheetCloseText"), ToolTip = Loc.T("mods.cancel"), Margin = new Thickness(12, 0, 0, 0),
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        var titleBox = new StackPanel();
        titleBox.Children.Add(new TextBlock { Text = _custom ? Loc.T("mods.custom.title") : Loc.F("mods.title", NiceTitle(m.Title)), FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        var tags = HomeView.VariantTags(m, 11); // the same plates as on the modlist page
        if (tags.Children.Count > 0) { tags.HorizontalAlignment = HorizontalAlignment.Left; tags.Margin = new Thickness(0, 6, 0, 0); titleBox.Children.Add(tags); }
        top.Children.Add(titleBox);
        head.Children.Add(top);
        head.Children.Add(new TextBlock { Text = Loc.T(_custom ? "mods.custom.hint" : Choice ? "mods.hint2" : Bethesda ? "mods.hint.saves" : "mods.hint"), FontSize = 13, FontWeight = FontWeights.Light, LineHeight = 19, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        // (support #1323): a build is installed and this list is for a new one next to it: said in plain words
        if (_draft != null && s.IsInstalled(m))
            head.Children.Add(new TextBlock { Text = Loc.T("mods.draft.hint"), FontSize = 13, LineHeight = 19, Foreground = ThemeColors.Res("CodeWindowText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        head.Children.Add(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider"), Margin = new Thickness(0, 16, 0, 14) });
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(_count, Dock.Right);
        _count.Margin = new Thickness(12, 0, 0, 0);
        bar.Children.Add(_count);
        var searchHost = new Grid();
        var placeholder = new TextBlock { Text = Loc.T("mods.search"), Foreground = ThemeColors.Res("Secondary"), FontSize = 14, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        _search.TextChanged += (_, _) => { placeholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Render(); };
        searchHost.Children.Add(_search);
        searchHost.Children.Add(placeholder);
        bar.Children.Add(searchHost);
        head.Children.Add(bar);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        // 0.1.31: mods the launcher installed that are off and no list wants: they only take disk space
        DockPanel.SetDock(_cleanup, Dock.Top);
        root.Children.Add(_cleanup);

        // the buttons share the width equally (as the other sheets); one pink button: "Save"
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-4.5, 16, -4.5, 0) };
        Button Make(string label, bool primary)
        {
            var b = new Button
            {
                Content = label, Height = 39, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(4.5, 0, 4.5, 0), FontSize = 13.5,
                Style = (Style)Application.Current.FindResource(primary ? "MainButton" : "SecondaryButton"),
            };
            Glass.SetRadius(b, 12);
            buttons.Children.Add(b);
            return b;
        }
        // "Build it yourself": "Turn all off" goes back to the required mods only (sample d); else back to the modlist's set
        Make(Loc.T(_custom ? "mods.alloff" : "mods.reset"), false).Click += (_, _) =>
        {
            foreach (var i in _items) _on[i.Folder] = i.Locked ? i.On : _custom ? i.Core : i.DefaultOn || i.Core;
            _why = _rules.Complete(_on, _known); Render();
        };
        Make(Loc.T("mods.cancel"), false).Click += (_, _) => Close();
        Make(Loc.T("mods.save"), true).Click += (_, _) => SaveClicked();
        // "Support" and "Report a flaw" at the bottom left, the window's own buttons on the right
        var help = HelpButtons.Make(this);
        help.Margin = new Thickness(0, 16, 9, 0);
        DockPanel.SetDock(help, Dock.Left);
        var foot = new DockPanel { Children = { help, buttons } };
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);

        root.Children.Add(new Border
        {
            // the list in a soft inner glass panel (white 6 %, white 10 % edge)
            Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(6, 4, 6, 4),
            Child = Choice ? WithHeader(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list })
                : new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list },
        });
        Content = Dialog.Card(root, dense: true);
        Loaded += async (_, _) => { _unused = await Task.Run(() => ModCleanup.Find(_s, _m)); RenderCleanup(); };
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed && e.OriginalSource is not TextBox) DragMove(); } catch { } };
        Render();
    }

    private bool Bethesda => !_m.Game.Contains("cyberpunk", StringComparison.OrdinalIgnoreCase);

    /// <summary>the base, High and Ultra mods in one list with the PC load columns ("Make it yours").</summary>
    private bool Choice => ModChoices.HasChoice(_m);

    // the columns of the "Make it yours" list: mod | processor | graphics card | memory | switch | delete
    private static readonly double[] Cols = { 104, 104, 104, 70, 96 };

    /// <param name="delete">With the last column, "Delete".</param>
    internal static Grid ColumnsGrid(bool delete = true)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var w in delete ? Cols : Cols[..^1]) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
        return g;
    }

    internal static UIElement Put(Grid g, UIElement e, int col, int row = 0, int span = 1)
    {
        Grid.SetColumn(e, col); Grid.SetRow(e, row); if (span > 1) Grid.SetColumnSpan(e, span);
        g.Children.Add(e);
        return e;
    }

    /// <summary>The list with its column heads: "Mod", "PC load" over "Processor · Graphics card · Memory", "On".</summary>
    internal static FrameworkElement WithHeader(ScrollViewer list, bool delete = true)
    {
        var dock = new DockPanel();
        var h = ColumnsGrid(delete);
        h.Margin = new Thickness(10, 8, 10, 6);
        h.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        h.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        TextBlock Head(string t, bool center = true) => new()
        {
            Text = t, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = ThemeColors.Res("Secondary"),
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
        };
        Put(h, Head(Loc.T("mods.h.mod"), false), 0);
        Put(h, new Border
        {
            BorderBrush = ThemeColors.Res("SheetDivider"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 4), Margin = new Thickness(0, 0, 0, 6),
            Child = Head(Loc.T("mods.h.load")),
        }, 1, 0, 3);
        Put(h, Head(Loc.T("build.cpu")), 1, 1);
        Put(h, Head(Loc.T("build.gpu")), 2, 1);
        Put(h, Head(Loc.T("mods.h.ram")), 3, 1);
        Put(h, Head(Loc.T("mods.h.on")), 4, 1);
        DockPanel.SetDock(h, Dock.Top);
        dock.Children.Add(h);
        dock.Children.Add(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider") });
        DockPanel.SetDock(dock.Children[^1], Dock.Top);
        dock.Children.Add(list);
        return dock;
    }

    /// <summary>Three bars and the word, coloured by the level (low green, medium amber, high pink), as in the mockup.</summary>
    internal static FrameworkElement LoadCell(int level)
    {
        var colors = new[] { Color.FromRgb(0x8F, 0xE0, 0xB0), Color.FromRgb(0xFF, 0xC7, 0x6B), Color.FromRgb(0xFF, 0x6F, 0x9D) };
        var c = new SolidColorBrush(colors[Math.Clamp(level, 0, 2)]);
        var bars = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 14 };
        for (var b = 0; b < 3; b++)
            bars.Children.Add(new Border
            {
                Width = 4, Height = 5 + b * 4.5, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(1.5, 0, 1.5, 0), VerticalAlignment = VerticalAlignment.Bottom,
                Background = b <= level ? c : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            });
        var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        st.Children.Add(bars);
        st.Children.Add(new TextBlock { Text = Loc.T("mods.lvl" + Math.Clamp(level, 0, 2)), FontSize = 11.5, Foreground = c, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
        return st;
    }

    /// <summary>The mod's name; a mod marked 18+ on Nexus (or of the 18+ pack) gets the "18+" mark.</summary>
    private static FrameworkElement NameLine(ModChoices.Item i, bool on, bool changed) =>
        NameLine(i.Name, i.AdultOnNexus, changed ? R("Link") : on ? ThemeColors.Res("ModsItemText") : ThemeColors.Res("Secondary"));

    internal static FrameworkElement NameLine(string text, bool adult, Brush color)
    {
        var name = new TextBlock { Text = text, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = color };
        if (!adult) return name;
        var d = new DockPanel { LastChildFill = true };
        var mark = new Border
        {
            BorderBrush = R("Pink"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "18+", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = R("Pink") },
        };
        DockPanel.SetDock(mark, Dock.Right);
        d.Children.Add(mark);
        d.Children.Add(name);
        d.HorizontalAlignment = HorizontalAlignment.Left;
        return d;
    }

    private void RenderChoiceRow(ModChoices.Item i, bool on)
    {
        var g = ColumnsGrid();
        g.Margin = new Thickness(10, 9, 10, 9);
        g.Opacity = i.Locked ? 0.6 : 1;
        var changed = !i.Locked && on != (_custom ? i.Core : i.DefaultOn); // "Build it yourself" starts from the required ones
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        text.Children.Add(NameLine(i, on, changed));
        if (i.About.Length > 0)
            text.Children.Add(new TextBlock { Text = i.About, FontSize = 12.5, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
        var parts = new List<string>();
        if (i.Core) parts.Add("🔒 " + Loc.T(_required.Contains(i.Folder) ? "mods.required" : _custom ? "mods.core.custom" : "mods.core")); // sample d: "required"
        else if (i.DlcNeeded.Length > 0 || i.OffBy.Length > 0)
        {
            // (n28 cut mid-sentence): why the mod is locked is a sentence; it gets a wrapped line of its own under the name
            var why = "🔒 " + (i.DlcNeeded.Length > 0 ? Loc.F("mods.needsdlc", i.DlcNeeded) : Loc.F("mods.notwith", i.Name, i.OffBy)); // / 17.12 text 28
            text.Children.Add(new TextBlock { Text = why, FontSize = 11.5, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        }
        else
        {
            // one line "Author · in Funky's modlist · not downloaded, 47 MB · Mod page"; "off" is what the
            // switch says, and a mod on disk has no size here
            parts.Add(Loc.T(i.DefaultOn ? "mods.infunky" : "mods.notfunky"));
            if (!on && !i.OnDisk) parts.Add(i.Bytes > 0 ? Loc.F("mods.off.notdl", Gb(i.Bytes)) : Loc.T("mods.off.notdl.nosize"));
        }
        if (!i.Core && _rules.IsAuto(i.Folder)) parts.Add(Loc.T("mods.auto")); // a patch for a pair, no switch of its own
        else if (on && _why.TryGetValue(i.Folder, out var forMod)) parts.Add(Loc.F("mods.neededfor", NameOf(forMod)));
        // one line: a long author is cut with "…", the rest and the link never go to a line of their own
        var line = new Grid { Margin = new Thickness(0, 1, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        // the author keeps its room (a long one is cut at a width),
        // the long "needed for …" after it is what gets the "…"
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock Small(string t) => new() { Text = t, FontSize = 11.5, Foreground = ThemeColors.Res("Secondary"), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        if (i.Author.Length > 0) { var au = Small(Loc.F("mods.author", i.Author)); au.ToolTip = i.Author; au.MaxWidth = 240; Grid.SetColumn(au, 0); line.Children.Add(au); }
        if (parts.Count > 0) { var rest = Small((i.Author.Length > 0 ? "  ·  " : "") + string.Join("  ·  ", parts)); Grid.SetColumn(rest, 1); line.Children.Add(rest); }
        if (i.Url.Length > 0)
        {
            var url = i.Url;
            var link = new TextBlock { Text = Loc.T("mods.page"), FontSize = 11.5, Foreground = R("Link"), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = url };
            link.MouseLeftButtonUp += (_, e) => { e.Handled = true; PlayService.OpenUrl(url); };
            // the "·" goes with the link, so a long line never leaves a lonely "·" on a line of its own
            var tail = new StackPanel { Orientation = Orientation.Horizontal };
            if (parts.Count > 0 || i.Author.Length > 0) tail.Children.Add(new TextBlock { Text = "  ·  ", FontSize = 11.5, Foreground = ThemeColors.Res("Secondary") });
            tail.Children.Add(link);
            Grid.SetColumn(tail, 2);
            line.Children.Add(tail);
        }
        text.Children.Add(line);
        Put(g, text, 0);
        Put(g, LoadCell(i.Load.Cpu), 1);
        Put(g, LoadCell(i.Load.Gpu), 2);
        Put(g, LoadCell(i.Load.Ram), 3);
        var sw = new CheckBox { IsChecked = on, IsEnabled = !i.Locked && !_rules.IsAuto(i.Folder), Style = (Style)Application.Current.FindResource("SwitchRowApp"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-16, 0, 0, 0) };
        var folder = i.Folder;
        sw.Click += (_, _) => Flip(folder, sw.IsChecked == true);
        Put(g, sw, 4);
        // "Delete" for a switched-off mod on disk, so an unneeded mod is not kept (with a question, to the Recycle Bin)
        if (!i.Core && !on && i.OnDisk && _draft == null)
        {
            var del = new Button
            {
                Content = Loc.T("mods.delete"), Height = 28, Padding = new Thickness(12, 0, 12, 0), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center,
                Style = (Style)Application.Current.FindResource("SecondaryButton"), Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x8A)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xE0, 0x55, 0x6A)), BorderThickness = new Thickness(1),
            };
            Glass.SetRadius(del, 8);
            var item = i;
            del.Click += (_, _) => DeleteClicked(item);
            Put(g, del, 5);
        }
        if (_list.Children.Count > 0) _list.Children.Add(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider"), Margin = new Thickness(10, 0, 10, 0) });
        _list.Children.Add(g);
    }

    private long DiskBytes(ModChoices.Item i)
    {
        try
        {
            var dir = Path.Combine(_s.InstallDir(_m), "mods", i.Folder);
            return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;
        }
        catch { return i.Bytes; }
    }

    private readonly HashSet<string> _deleted = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string>? _only; // --shots: a few chosen rows
    private HashSet<string> _required => _requiredCache ??= Addons.Required(_m.Id);
    private HashSet<string>? _requiredCache;

    private void DeleteClicked(ModChoices.Item i)
    {
        var bytes = DiskBytes(i);
        if (Dialog.Show(this, Loc.F("mods.delete.text", Gb(bytes)), Loc.F("mods.delete.ask", i.Name), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No, Loc.T("mods.delete"), Loc.T("mods.cancel"), danger: true) != MessageBoxResult.Yes) return;
        if (AddonService.Mo2Running(_s, _m)) { Dialog.Show(this, Loc.T("addon.err.mo2"), Title, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var gone = ModCleanup.ToRecycleBin(_s, _m, new[] { i.Folder }, hwnd);
            if (gone.Count > 0)
            {
                _deleted.Add(i.Folder);
                var k = _items.FindIndex(x => x.Folder.Equals(i.Folder, StringComparison.OrdinalIgnoreCase));
                if (k >= 0) _items[k] = _items[k] with { OnDisk = false };
                Render();
            }
        }
        catch (Exception ex) { Dialog.Show(this, PlayerError.Say(ex), Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private static string NiceTitle(string t) =>
        t.Length > 0 && t == t.ToUpperInvariant() ? string.Join(' ', t.ToLowerInvariant().Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w)) : t;

    /// <summary>how many 18+ mods this list hides after the answer "without 18+".</summary>
    private readonly int _adultHidden;

    private void Render()
    {
        _list.Children.Clear();
        var q = _search.Text.Trim();
        if (_adultHidden > 0 && q.Length == 0 && _only == null)
            _list.Children.Add(new TextBlock { Text = Loc.T("mods.adult.hidden"), FontSize = 12.5, Foreground = ThemeColors.Res("Secondary"), Margin = new Thickness(14, 10, 14, 10), TextWrapping = TextWrapping.Wrap });
        foreach (var i in _items)
        {
            if (q.Length > 0 && !i.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) && !i.Folder.Contains(q, StringComparison.OrdinalIgnoreCase)
                && !i.About.Contains(q, StringComparison.CurrentCultureIgnoreCase) && !i.Author.Contains(q, StringComparison.CurrentCultureIgnoreCase)) continue;
            if (_only != null && !_only.Contains(i.Folder)) continue;
            var on = _on[i.Folder];
            if (Choice) { RenderChoiceRow(i, on); continue; }
            var changed = !i.Locked && on != i.DefaultOn;
            // iOS style: the mod's name and lines on the left, the switch on the right (as in Settings); a locked framework is dimmed
            var row = new CheckBox { IsChecked = on, IsEnabled = !i.Locked && !_rules.IsAuto(i.Folder), Margin = new Thickness(10, 7, 10, 7), Style = (Style)Application.Current.FindResource("SwitchRowApp"), Opacity = i.Locked ? 0.55 : 1 };
            var folder = i.Folder;
            row.Click += (_, _) => Flip(folder, row.IsChecked == true);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(NameLine(i, on, changed));
            if (i.About.Length > 0)
                text.Children.Add(new TextBlock { Text = i.About, FontSize = 12.5, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
            var note = i.Core ? "🔒 " + Loc.T(_required.Contains(i.Folder) ? "mods.required" : "mods.core")
                : i.DlcNeeded.Length > 0 ? "🔒 " + Loc.F("mods.needsdlc", i.DlcNeeded) : i.OffBy.Length > 0 ? "🔒 " + Loc.F("mods.notwith", i.Name, i.OffBy) : !i.DefaultOn ? Loc.T("mods.offbydefault") : changed ? Loc.T("mods.changed") : "";
            var line = new WrapPanel { Margin = new Thickness(0, 1, 0, 0) };
            // 0.1.24: every mod belongs to its author — the name from Nexus next to the page link
            if (i.Author.Length > 0) note = Loc.F("mods.author", i.Author) + (note.Length > 0 ? "  ·  " + note : "");
            if (note.Length > 0) line.Children.Add(new TextBlock { Text = note + (i.Url.Length > 0 ? "  ·  " : ""), FontSize = 11.5, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap }); // a long lock note wraps
            if (i.Url.Length > 0)
            {
                var url = i.Url;
                var link = new TextBlock { Text = Loc.T("mods.page"), FontSize = 11.5, Foreground = R("Link"), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = url };
                link.MouseLeftButtonUp += (_, e) => { e.Handled = true; PlayService.OpenUrl(url); }; // the link only, not the switch
                line.Children.Add(link);
            }
            if (line.Children.Count > 0) text.Children.Add(line);
            row.Content = text;
            if (_list.Children.Count > 0) _list.Children.Add(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider"), Margin = new Thickness(10, 0, 10, 0) });
            _list.Children.Add(row);
        }
        // an empty search said nothing
        if (q.Length > 0 && _list.Children.Count == 0)
            _list.Children.Add(new TextBlock { Text = Loc.T("mods.nothing"), FontSize = 13, Foreground = ThemeColors.Res("Secondary"), Margin = new Thickness(14, 14, 14, 14), TextWrapping = TextWrapping.Wrap });
        var total = _items.Count;
        var onCount = _on.Count(x => x.Value);
        var diff = _items.Count(i => !i.Locked && _on[i.Folder] != i.DefaultOn);
        _count.Text = _custom ? Loc.F("mods.count", onCount, total) : Choice ? Loc.F("mods.count2", onCount, total, _items.Count(i => !i.OnDisk))
            : Loc.F("mods.count", onCount, total) + (diff > 0 ? " · " + Loc.F("mods.diff", diff) : "");
        _count.Foreground = diff > 0 ? R("Link") : ThemeColors.Res("Secondary");
    }

    /// <summary>"17 МБ" / "10,6 ГБ" (EN "10.6 GB"): megabytes below 1 GB, so a small folder is not "0,0 GB".</summary>
    internal static string Gb(long bytes)
    {
        var c = Loc.Lang == "en" ? System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
        return bytes < 1073741824
            ? Math.Max(1, (long)Math.Round(bytes / 1048576.0)).ToString(c) + " " + Loc.T("mods.unused.mb")
            : (bytes / 1073741824.0).ToString(bytes < 10L * 1073741824 ? "0.0" : "0", c) + " " + Loc.T("mods.unused.gb");
    }

    private void RenderCleanup()
    {
        if (_unused.Count == 0 || _draft != null) { _cleanup.Visibility = Visibility.Collapsed; return; }
        var row = new DockPanel();
        var go = new Button
        {
            Content = Loc.T("mods.unused.button"), Height = 32, Padding = new Thickness(14, 0, 14, 0), FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.FindResource("SecondaryButton"), Margin = new Thickness(12, 0, 0, 0),
        };
        Glass.SetRadius(go, 10);
        go.Click += (_, _) => CleanupClicked();
        DockPanel.SetDock(go, Dock.Right);
        row.Children.Add(go);
        row.Children.Add(new TextBlock
        {
            Text = Loc.F("mods.unused.line", Gb(_unused.Sum(x => x.Bytes)), _unused.Count), FontSize = 13, LineHeight = 18, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center, Foreground = ThemeColors.Res("ModsItemText"),
        });
        // the same soft inner glass as the list (white 6 %, white 10 % edge)
        _cleanup.Child = row;
        _cleanup.Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
        _cleanup.BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
        _cleanup.BorderThickness = new Thickness(1);
        _cleanup.CornerRadius = new CornerRadius(14);
        _cleanup.Padding = new Thickness(14, 10, 10, 10);
        _cleanup.Visibility = Visibility.Visible;
    }

    private void CleanupClicked()
    {
        var list = string.Join("\n", _unused.Take(10).Select(x => $"• {x.Name} ({Gb(x.Bytes)})"))
            + (_unused.Count > 10 ? "\n" + Loc.F("mods.unused.more", _unused.Count - 10) : "");
        if (Dialog.Show(this, Loc.F("mods.unused.ask", list, Gb(_unused.Sum(x => x.Bytes))), Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (AddonService.Mo2Running(_s, _m)) { Dialog.Show(this, Loc.T("addon.err.mo2"), Title, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var gone = ModCleanup.ToRecycleBin(_s, _m, _unused.Select(x => x.Folder).ToList(), hwnd);
            var freed = _unused.Where(x => gone.Contains(x.Folder, StringComparer.OrdinalIgnoreCase)).Sum(x => x.Bytes);
            _unused = _unused.Where(x => !gone.Contains(x.Folder, StringComparer.OrdinalIgnoreCase)).ToList();
            RenderCleanup();
            if (gone.Count > 0) Dialog.Show(this, Loc.F("mods.unused.done", Gb(freed)), Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Dialog.Show(this, PlayerError.Say(ex), Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void SaveClicked()
    {
        if (_draft != null)
        {
            _draft(new Dictionary<string, bool>(_on, StringComparer.OrdinalIgnoreCase));
            _saved = true;
            Close();
            return;
        }
        var turnedOff = _items.Where(i => i.HasPlugin && i.On && !_on[i.Folder] && !_sure.Contains(i.Folder)).Select(i => i.Name).ToList();
        if (Bethesda && turnedOff.Count > 0
            && Dialog.Show(this, Loc.F("mods.saves.warn", string.Join("\n", turnedOff.Take(8).Select(n => "• " + n))), Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            ModChoices.Save(_s, _m, _on.Select(x => (x.Key, x.Value)));
            _saved = true;
            Close();
        }
        catch (Exception ex)
        {
            Dialog.Show(this, PlayerError.Say(ex), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
