// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// what the PC has, the set for it, the mods that are off and why. The
/// player's own switches go on top. Nothing changes until "Apply"; the page that opened the window saves the answer.
/// </summary>
public sealed class PcMatchWindow : Window
{
    /// <summary>The player's answer: the level as shown, the set as it was offered, and what is on after his own switches.</summary>
    public sealed record Answer(int Level, Dictionary<string, bool> Set, Dictionary<string, bool> On)
    {
        /// <summary>Everything of Funky's modlist, nothing else: this is "Funky's modlist", not "Build it yourself".</summary>
        public bool IsFull(PcMatch.Model m) => m.Rows.All(r => r.Auto || r.Locked || On[r.Folder] == r.DefaultOn);
    }

    /// <summary>The set for this hardware as it is, without the window (see <see cref="PcMatch.AtOnce"/>).</summary>
    public static Answer Straight(PcMatch.Model m, PcMatch.Fit fit) { var set = m.Set(fit.G, fit.P); return new(m.Shown(fit.G, fit.P), set, set); }

    /// <summary>The drive to show and what the set needs on it.</summary>
    public sealed record Space(string Drive, long Free, long Need) { public bool Short => Free < Need; }

    private readonly PcMatch.Model _model;
    private readonly PcMatch.Fit _fit;
    private readonly Func<Dictionary<string, bool>, Space?> _space;
    private readonly Dictionary<string, bool> _mine;
    private Dictionary<string, bool> _set = new(), _on = new();
    private bool _all;
    private string[]? _only; // --shots: just these rows
    private Answer? _answer;

    private readonly StackPanel _list = new();
    private readonly TextBox _search = new() { Height = 36, FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0) };
    private readonly ContentControl _disk = new() { Focusable = false }, _plate = new() { Focusable = false }, _tabs = new() { Focusable = false }, _amber = new() { Focusable = false };
    private readonly StackPanel _foot = new() { VerticalAlignment = VerticalAlignment.Bottom };

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);
    private static Style St(string key) => (Style)Application.Current.FindResource(key);
    private static SolidColorBrush Rgb(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));

    public static Answer? Show(Window owner, PcMatch.Model model, HardwareInfo hw, PcMatch.Fit fit, IReadOnlyDictionary<string, bool>? mine, Func<Dictionary<string, bool>, Space?> space)
    {
        var w = new PcMatchWindow(model, hw, fit, mine, space) { Owner = owner };
        if (owner is { IsLoaded: true, ActualHeight: > 200 }) w.Height = Math.Min(w.Height, owner.ActualHeight - 20);
        if (owner is { IsLoaded: true, ActualWidth: > 400 }) w.Width = Math.Min(w.Width, owner.ActualWidth - 20);
        var undim = Dialog.Dim(owner);
        try { w.ShowDialog(); }
        finally { undim?.Invoke(); }
        return w._answer;
    }

    /// <summary>For --shots: the content without showing the window.</summary>
    internal static (FrameworkElement Body, Brush Bg, double Width, double Height) ForShots(PcMatch.Model model, HardwareInfo hw, PcMatch.Fit fit,
        IReadOnlyDictionary<string, bool>? mine, Space? space, bool all = false, double? width = null, string[]? only = null)
    {
        var w = new PcMatchWindow(model, hw, fit, mine, _ => space) { _all = all, _only = only };
        w.Render();
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, R("Bg"), width ?? w.Width, w.Height);
    }

    private PcMatchWindow(PcMatch.Model model, HardwareInfo hw, PcMatch.Fit fit, IReadOnlyDictionary<string, bool>? mine, Func<Dictionary<string, bool>, Space?> space)
    {
        _model = model; _fit = fit; _space = space;
        _mine = mine == null ? new(StringComparer.OrdinalIgnoreCase) : new(mine, StringComparer.OrdinalIgnoreCase);
        Title = Loc.T("match.title");
        Width = 1060 + 48; Height = 760 + 48; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var root = new DockPanel { Margin = new Thickness(32, 27, 32, 22) };
        void Top(FrameworkElement e) { DockPanel.SetDock(e, Dock.Top); root.Children.Add(e); }
        Top(PcMatchSheets.Head(Title, Loc.T("match.sub"), Close));
        Top(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider"), Margin = new Thickness(0, 14, 0, 12) });

        // the three tiles: the graphics card, the processor with the memory, the drive
        var tiles = new Grid();
        for (var i = 0; i < 3; i++) tiles.ColumnDefinitions.Add(new ColumnDefinition());
        void Tile(FrameworkElement e, int col) { e.Margin = new Thickness(col == 0 ? 0 : 5, 0, col == 2 ? 0 : 5, 0); Grid.SetColumn(e, col); tiles.Children.Add(e); }
        Tile(HwTile(Loc.T("match.gpu"), CardName(hw.Gpu), HasVram(hw) ? Loc.F("match.vram", Math.Round(hw.VramGb)) : ""), 0);
        Tile(HwTile(Loc.T("match.cpu"), ProcessorName(hw.Cpu), hw.Cpu.Length > 0 && hw.RamGb > 0 ? Loc.F("match.ram", PcMatch.Ram(hw.RamGb)) : ""), 1);
        Tile(_disk, 2);
        Top(tiles);
        Top(_plate);
        Top(_amber);

        var bar = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };
        DockPanel.SetDock(_tabs, Dock.Left);
        bar.Children.Add(_tabs);
        var host = new Grid { Margin = new Thickness(10, 0, 0, 0) };
        var hint = new TextBlock { Text = Loc.T("mods.search"), Foreground = ThemeColors.Res("Secondary"), FontSize = 14, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
        _search.TextChanged += (_, _) => { hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; RenderList(); };
        host.Children.Add(_search); host.Children.Add(hint);
        bar.Children.Add(host);
        Top(bar);

        // the notes on the left, the two buttons on the right
        var foot = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition());
        foot.Children.Add(_foot);
        var buttons = PcMatchSheets.Buttons(Loc.T("mods.cancel"), Close, Loc.T("match.apply"), Apply);
        buttons.Margin = new Thickness(18, 0, 0, 0); buttons.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(buttons, 1);
        foot.Children.Add(buttons);
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);

        root.Children.Add(new Border
        {
            Background = Rgb(0x0F, 0xFF, 0xFF, 0xFF), BorderBrush = Rgb(0x1A, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(6, 4, 6, 4),
            Child = ModsWindow.WithHeader(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list }, delete: false),
        });
        Content = Dialog.Card(root, dense: true);
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed && e.OriginalSource is not TextBox) DragMove(); } catch { } };
        Recount();
        Render();
    }

    private (int G, int P) Steps => (_fit.G, _fit.P);

    /// <summary>The set for this hardware with the player's own switches on top.</summary>
    private void Recount()
    {
        _set = _model.Set(Steps.G, Steps.P);
        _on = _model.With(_set, _mine);
    }

    private bool IsMine(PcMatch.Row r) => !r.Locked && !r.Auto && _on[r.Folder] != _set[r.Folder];

    private void Apply()
    {
        _answer = new Answer(_model.Shown(_fit.G, _fit.P), _set, _on);
        Close();
    }

    // ---------------------------------------------------------------- the hardware in a player's words

    internal static string CardName(string gpu) => Regex.Replace(Regex.Replace(gpu, @"\((R|TM)\)|®|™|\bNVIDIA\b|\bAMD\b(?= Radeon)|\bGPU\b|\bSeries\b|\bwith Max-Q Design\b", "", RegexOptions.IgnoreCase), @"\s+", " ").Trim();
    internal static string ProcessorName(string cpu) => Regex.Replace(Regex.Replace(cpu, @"\((R|TM)\)|®|™|^\d+th Gen |\bIntel\b|\bAMD\b|\bCPU\b|@.*$|\d+-Core Processor.*$| with Radeon.*$|\bProcessor\b", "", RegexOptions.IgnoreCase), @"\s+", " ").Trim();

    private static bool HasVram(HardwareInfo h) => h.Gpu.Length > 0 && !PcCheck.IsIntegrated(h.Gpu) && h.VramGb >= 0.5;
    internal static string GpuLine(HardwareInfo h) => h.Gpu.Length == 0 ? "" : !HasVram(h) ? CardName(h.Gpu) : CardName(h.Gpu) + ", " + Loc.F("match.vram", Math.Round(h.VramGb));
    internal static string CpuLine(HardwareInfo h) => h.Cpu.Length == 0 ? "" : h.RamGb <= 0 ? ProcessorName(h.Cpu) : ProcessorName(h.Cpu) + ", " + Loc.F("match.ram", PcMatch.Ram(h.RamGb));

    private static StackPanel TileBody(string head, string value)
    {
        var p = new StackPanel();
        p.Children.Add(new TextBlock { Text = head.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = ThemeColors.Res("Secondary"), TextTrimming = TextTrimming.CharacterEllipsis });
        p.Children.Add(new TextBlock { Text = value, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 3), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value });
        return p;
    }

    private static Border TileFrame(UIElement child) => new()
    {
        Background = Rgb(0x0F, 0xFF, 0xFF, 0xFF), BorderBrush = Rgb(0x1A, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(13), Padding = new Thickness(13, 9, 13, 9), Child = child,
    };

    /// <summary>The head, the name, the memory on a line of its own, as the drive's tile.</summary>
    private static FrameworkElement HwTile(string head, string value, string memory)
    {
        var p = TileBody(head, value.Length > 0 ? value : Loc.T("match.unknown"));
        if (memory.Length > 0) p.Children.Add(new TextBlock { Text = memory, FontSize = 12.5, Foreground = ThemeColors.Res("Text2"), TextTrimming = TextTrimming.CharacterEllipsis });
        return TileFrame(p);
    }

    // ---------------------------------------------------------------- the parts that change with the level and the switches

    private static long GbUp(long bytes) => (bytes + (1L << 30) - 1) >> 30;

    private void Render()
    {
        var sp = _space(_on);
        var isShort = sp != null && sp.Free < sp.Need;
        if (sp == null) _disk.Content = null;
        else
        {
            var p = TileBody(Loc.F("match.disk", sp.Drive), Loc.F("match.free", sp.Free >> 30));
            p.Children.Add(new TextBlock { Text = isShort ? Loc.F("match.short", GbUp(sp.Need)) : "✓ " + Loc.F("match.enough", GbUp(sp.Need)), FontSize = 12.5, Foreground = isShort ? R("PcWarning") : Rgb(0xFF, 0x8F, 0xE0, 0xB0), TextTrimming = TextTrimming.CharacterEllipsis });
            _disk.Content = TileFrame(p);
        }

        // the plate: the set and its numbers
        var counted = _model.Counted(_on);
        var on = counted.Count(r => _on[r.Folder]);
        var mine = _model.Rows.Count(IsMine);
        var full = _model.Rows.All(r => r.Auto || r.Locked || _on[r.Folder] == r.DefaultOn);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = Loc.T("match.recommended"), FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        texts.Children.Add(new TextBlock
        {
            Text = Loc.F("match.count", on, counted.Count, counted.Count - on) + (mine > 0 ? ". " + Loc.F("match.mine", mine) : ""),
            FontSize = 12.5, Foreground = ThemeColors.Res("Text2"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap,
        });
        void Small(string key) => texts.Children.Add(new TextBlock { Text = Loc.T(key), FontSize = 11.5, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("Text2"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
        if (full) Small("match.done.full");
        else if (_model.ShownG(_fit.G) != _model.ShownP(_fit.P)) Small("match.differ");
        if (_fit.Guessed) Small("match.guessed");
        _plate.Content = new Border
        {
            Background = ThemeColors.Res("IssueNoticeBg"), BorderBrush = ThemeColors.Res("IssueNoticeEdge"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 11, 12, 11), Margin = new Thickness(0, 10, 0, 0), Child = texts,
        };

        var notes = new StackPanel();
        if (_fit.BelowGame) notes.Children.Add(PcMatchSheets.Amber(Loc.T("match.belowgame")));
        if (isShort) notes.Children.Add(PcMatchSheets.Amber(Loc.F("match.nospace", sp!.Drive.TrimEnd('\\', ':'), sp.Free >> 30, GbUp(sp.Need))));
        _amber.Content = notes;

        var off = _model.Counted(_on).Count(r => !_on[r.Folder]);
        if (off == 0) _all = true; // nothing is off: never an empty table
        _tabs.Content = Segment(new[]
        {
            (Loc.F("match.tab.off", off), !_all, (Action)(() => { _all = false; Render(); })),
            (Loc.F("match.tab.all", counted.Count), _all, () => { _all = true; Render(); }),
        }, 30);

        _foot.Children.Clear();
        void Note(string key, bool strong = false) => _foot.Children.Add(new TextBlock { Text = Loc.T(key), FontSize = 11.5, FontWeight = strong ? FontWeights.Normal : FontWeights.Light, Foreground = strong ? ThemeColors.Res("Text2") : ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });
        Note("match.foot1", true);
        Note("match.foot2");
        if (_model.Rows.Any(r => r.DefaultOn && !_on[r.Folder] && _model.LevelOf(r.Folder).Look)) Note("match.foot3");
        Note("match.foot4");
        RenderList();
    }

    private static Border Segment(IEnumerable<(string Text, bool Active, Action Click)> parts, double height)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (text, active, click) in parts)
        {
            var b = new Button { Content = text, Style = St(active ? "SegmentActive" : "SegmentButton"), Height = height, Padding = new Thickness(14, 0, 14, 0), FontSize = 12.5, FontWeight = FontWeights.SemiBold };
            if (!active) b.Click += (_, _) => click();
            p.Children.Add(b);
        }
        return new Border { Style = St("SegmentHost"), Child = p, HorizontalAlignment = HorizontalAlignment.Left };
    }

    private void RenderList()
    {
        _list.Children.Clear();
        var q = _search.Text.Trim();
        // "All mods": everything that can be switched, the mods outside Funky's modlist last
        var rows = _all ? _model.Rows.OrderBy(r => r.Locked ? 0 : r.DefaultOn || _on[r.Folder] ? 1 : 2).ToList() : _model.Counted(_on).Where(r => !_on[r.Folder]).ToList();
        foreach (var r in rows.Where(r => _only == null || _only.Contains(r.Folder)))
            if (q.Length == 0 || new[] { r.Name, r.Folder, r.About, r.Author }.Any(t => t.Contains(q, StringComparison.CurrentCultureIgnoreCase))) Row(r);
        if (q.Length > 0 && _list.Children.Count == 0)
            _list.Children.Add(new TextBlock { Text = Loc.T("mods.nothing"), FontSize = 13, Foreground = ThemeColors.Res("Secondary"), Margin = new Thickness(14), TextWrapping = TextWrapping.Wrap });
    }

    private void Row(PcMatch.Row r)
    {
        var on = _on[r.Folder];
        var mine = IsMine(r);
        var g = ModsWindow.ColumnsGrid(delete: false);
        g.Margin = new Thickness(10, 9, 10, 9);
        g.Opacity = r.Locked ? 0.6 : 1;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        text.Children.Add(ModsWindow.NameLine(r.Name, r.Adult, mine ? R("Link") : ThemeColors.Res("ModsItemText")));
        var about = !on && !mine && r.DefaultOn ? Loc.F("match.off", Loc.T(_model.Reason(r.Folder, Steps.G, Steps.P, _on))) : r.About;
        if (about.Length > 0)
            text.Children.Add(new TextBlock { Text = about, FontSize = 12.5, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
        var line = new TextBlock { FontSize = 11.5, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
        void Bit(string t, Brush? color = null, string? url = null)
        {
            if (line.Inlines.Count > 0) line.Inlines.Add(new System.Windows.Documents.Run("  ·  "));
            var run = new System.Windows.Documents.Run(t);
            if (color != null) run.Foreground = color;
            if (url != null) { run.Cursor = System.Windows.Input.Cursors.Hand; run.MouseLeftButtonUp += (_, e) => { e.Handled = true; PlayService.OpenUrl(url); }; line.ToolTip = url; }
            line.Inlines.Add(run);
        }
        if (r.Author.Length > 0) Bit(Loc.F("mods.author", r.Author));
        if (r.Locked) Bit("🔒 " + Loc.T("mods.core.custom"));
        else if (r.Auto) Bit(Loc.T("mods.auto"));
        if (mine) Bit(Loc.T(on ? "match.on.mine" : "match.off.mine"), R("Pink"));
        if (r.Url.Length > 0) Bit(Loc.T("mods.page"), R("Link"), r.Url);
        if (line.Inlines.Count > 0) text.Children.Add(line);
        ModsWindow.Put(g, text, 0);
        var i = 1;
        foreach (var lv in new[] { r.Load.Cpu, r.Load.Gpu, r.Load.Ram })
        {
            if (lv >= 0) ModsWindow.Put(g, ModsWindow.LoadCell(lv), i);
            i++;
        }
        var sw = new CheckBox { IsChecked = on, IsEnabled = !r.Locked && !r.Auto, Style = St("SwitchRowApp"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-16, 0, 0, 0) };
        sw.Click += (_, _) => Flip(r.Folder, sw.IsChecked == true);
        ModsWindow.Put(g, sw, 4);
        if (_list.Children.Count > 0) _list.Children.Add(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider"), Margin = new Thickness(10, 0, 10, 0) });
        _list.Children.Add(g);
    }

    /// <summary>As in the mod list: what it needs comes along, what needs it goes with it (asked), a mod that does not work with it goes off (asked).</summary>
    private void Flip(string folder, bool on)
    {
        var rules = _model.Rules;
        var next = new Dictionary<string, bool>(_on, StringComparer.OrdinalIgnoreCase);
        if (on && rules.ConflictsOn(folder, _on) is { Count: > 0 } bad)
        {
            if (Dialog.Show(this, Loc.F("mods.conflict", _model.NameOf(folder), string.Join(", ", bad.Select(b => ModsWindow.Quoted(_model.NameOf(b))))), Loc.T("mods.conflict.title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Loc.T("mods.conflict.yes"), Loc.T("inst.wj.reinstall.no")) != MessageBoxResult.Yes) { Render(); return; }
            foreach (var b in bad) { next[b] = false; foreach (var w in rules.GoOffWith(b, next)) next[w] = false; }
        }
        if (!on && rules.GoOffWith(folder, _on) is { Count: > 0 } with)
        {
            if (Dialog.Show(this, Loc.F("mods.offwith", _model.NameOf(folder), string.Join("\n", with.Select(w => "• " + _model.NameOf(w)))), Loc.T("mods.offwith.title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Loc.T("mods.offwith.yes"), Loc.T("inst.wj.reinstall.no")) != MessageBoxResult.Yes) { Render(); return; }
            foreach (var w in with) next[w] = false;
        }
        next[folder] = on;
        rules.Complete(next, _model.Known);
        foreach (var r in _model.Rows.Where(r => !r.Locked && !r.Auto && next[r.Folder] != _on[r.Folder]))
            if (next[r.Folder] == _set[r.Folder]) _mine.Remove(r.Folder); else _mine[r.Folder] = next[r.Folder];
        _on = next;
        Render();
    }
}

/// <summary>The small windows of "Match to my PC" and the row on the modlist's page.</summary>
public static class PcMatchSheets
{
    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);
    private static Style St(string key) => (Style)Application.Current.FindResource(key);
    private static SolidColorBrush Rgb(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));

    /// <summary>The title, the text under it, the round × on the right.</summary>
    internal static FrameworkElement Head(string title, string text, Action close)
    {
        var top = new DockPanel();
        var x = new Button
        {
            Content = "\u2715", Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 0, 0, 0),
            Style = St("SecondaryButton"), Background = ThemeColors.Res("SheetClose"), BorderBrush = Brushes.Transparent, Foreground = ThemeColors.Res("SheetCloseText"), ToolTip = Loc.T("mods.cancel"),
        };
        x.Click += (_, _) => close();
        DockPanel.SetDock(x, Dock.Right);
        top.Children.Add(x);
        var p = new StackPanel();
        if (title.Length > 0) p.Children.Add(new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        // a question has no title: its text is the big one (mockup 6)
        if (text.Length > 0) p.Children.Add(new TextBlock { Text = text, FontSize = title.Length > 0 ? 13 : 14.5, FontWeight = title.Length > 0 ? FontWeights.Light : FontWeights.Normal, LineHeight = title.Length > 0 ? 19 : 21, TextWrapping = TextWrapping.Wrap,
            Foreground = title.Length > 0 ? ThemeColors.Res("Secondary") : R("Text"), Margin = new Thickness(0, title.Length > 0 ? 7 : 0, 0, 0) });
        top.Children.Add(p);
        return top;
    }

    /// <param name="onPink">Inside the picked pink card: a solid dark fill, the pink does not show through.</param>
    internal static Border Amber(string text, bool onPink = false) => new()
    {
        Background = onPink ? Rgb(0xFF, 0x2B, 0x24, 0x20) : Rgb(0x2E, 0xFF, 0xC7, 0x6B), BorderBrush = onPink ? Rgb(0xFF, 0xFF, 0xC3, 0x5A) : Rgb(0xC0, 0xE0, 0xA8, 0x3C), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 10, 0, 0),
        Child = new TextBlock { Text = text, FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Foreground = onPink ? Brushes.White : R("Text") },
    };

    /// <summary>Two equal buttons, the pink one on the right; no "yes" text: one grey button.</summary>
    internal static FrameworkElement Buttons(string no, Action onNo, string? yes, Action? onYes)
    {
        var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        void Add(string text, bool main, Action click, Thickness margin)
        {
            var b = new Button { Content = text, Style = St(main ? "MainButton" : "SecondaryButton"), Height = 39, FontSize = 13.5, Padding = new Thickness(8, 0, 8, 0), Margin = margin, IsDefault = main };
            Glass.SetRadius(b, 12);
            b.Click += (_, _) => click();
            g.Children.Add(b);
        }
        Add(no, false, onNo, new Thickness(0, 0, yes == null ? 0 : 5, 0));
        if (yes != null) Add(yes, true, onYes!, new Thickness(5, 0, 0, 0));
        return g;
    }

    /// <summary>A glass sheet of 560 with a body made by <paramref name="make"/>; the answer given to its callback closes it.</summary>
    private static T Open<T>(Window? owner, string title, T none, Func<Action<T>, UIElement> make)
    {
        var res = none;
        var w = new Window
        {
            Title = title, Owner = owner is { IsLoaded: true } ? owner : null, WindowStartupLocation = owner is { IsLoaded: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            SizeToContent = SizeToContent.Height, Width = 560, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont"), Foreground = R("Text"),
        };
        if (owner is { IsLoaded: true, ActualHeight: > 300 }) w.MaxHeight = owner.ActualHeight - 20;
        w.Content = Dialog.Card(make(r => { res = r; w.Close(); }), dense: true);
        w.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) w.Close(); };
        w.MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) w.DragMove(); } catch { } };
        var undim = Dialog.Dim(w.Owner);
        try { w.ShowDialog(); }
        finally { undim?.Invoke(); }
        return res;
    }

    private static StackPanel Body() => new() { Margin = new Thickness(29, 27, 29, 27) };

    private static Border Tile(string title, string? under, bool selected, UIElement? right = null, UIElement? tag = null)
    {
        var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var head = new WrapPanel();
        head.Children.Add(new TextBlock { Text = title, FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        if (tag != null) head.Children.Add(tag);
        p.Children.Add(head);
        if (under is { Length: > 0 }) p.Children.Add(new TextBlock { Text = under, FontSize = 12, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("Secondary"), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
        var row = new DockPanel();
        if (right != null) { DockPanel.SetDock(right, Dock.Right); row.Children.Add(right); }
        row.Children.Add(p);
        return new Border
        {
            Child = row, CornerRadius = new CornerRadius(14), Padding = selected ? new Thickness(15, 13, 15, 13) : new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 10, 0, 0),
            Background = selected ? Rgb(0x33, 0xF0, 0x4F, 0xD6) : Rgb(0x12, 0xFF, 0xFF, 0xFF), BorderBrush = selected ? Rgb(0xFF, 0xFF, 0x45, 0xD0) : Rgb(0x21, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(selected ? 2 : 1),
        };
    }

    // ---------------------------------------------------------------- the windows

    /// <summary>A question without a title (mockup 6): the text, two equal buttons.</summary>
    public static bool Ask(Window? owner, string text, string yes, string no) => Open(owner, Loc.T("match.title"), false, done => AskBody(text, yes, no, done));

    internal static UIElement AskBody(string text, string yes, string no, Action<bool> done)
    {
        var b = Body();
        b.Children.Add(Head("", text, () => done(false)));
        var f = Buttons(no, () => done(false), yes, () => done(true)); f.Margin = new Thickness(0, 18, 0, 0);
        b.Children.Add(f);
        return b;
    }

    /// <summary>One card, or two dedicated ones: which one runs the game. Null: cancelled.</summary>
    internal static UIElement CardsBody(IReadOnlyList<GpuCard> cards, Action<GpuCard?> done)
    {
        var b = Body();
        var picked = cards.Where(c => !c.Integrated).MaxBy(c => c.VramGb) ?? cards[0]; // the one with the most memory is marked first
        var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        void Fill()
        {
            list.Children.Clear();
            foreach (var c in cards)
            {
                var tag = c != picked ? null : new Border { Background = Rgb(0xFF, 0xFF, 0x45, 0xD0), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "✓ " + Loc.T("build.selected"), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White } };
                var t = Tile(PcMatchWindow.CardName(c.Name), c.Integrated ? Loc.T("match.cards.inner") : Loc.T("match.cards.own") + ", " + Loc.F("match.vram", Math.Round(c.VramGb)), c == picked, tag: tag);
                t.Cursor = System.Windows.Input.Cursors.Hand;
                t.MouseLeftButtonDown += (_, e) => e.Handled = true; // the sheet is not dragged by its tiles
                t.MouseLeftButtonUp += (_, _) => { picked = c; Fill(); };
                list.Children.Add(t);
            }
        }
        Fill();
        b.Children.Add(Head(Loc.T("match.cards.title"), Loc.T("match.cards.text"), () => done(null)));
        b.Children.Add(list);
        var f = Buttons(Loc.T("mods.cancel"), () => done(null), Loc.T("match.cards.next"), () => done(picked)); f.Margin = new Thickness(0, 18, 0, 0);
        b.Children.Add(f);
        return b;
    }

    /// <summary>The hardware was not read: nothing to recommend, the other two cards are named.</summary>
    internal static UIElement UnknownBody(Action<bool> done)
    {
        var b = Body();
        b.Children.Add(Head(Loc.T("match.unknown.title"), Loc.T("match.unknown.text"), () => done(false)));
        b.Children.Add(Ok(() => done(false)));
        return b;
    }

    /// <summary>"Got it": the one button of a window that only tells something.</summary>
    private static Button Ok(Action click)
    {
        var ok = new Button { Content = Loc.T("tool.help.ok"), Style = St("SecondaryButton"), Height = 39, MinWidth = 150, FontSize = 13.5, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true };
        Glass.SetRadius(ok, 12);
        ok.Click += (_, _) => click();
        return ok;
    }

    internal static UIElement BelowBody(HardwareInfo hw, Action<bool> done)
    {
        var b = Body();
        b.Children.Add(Head(Loc.T("match.title"), Loc.T("match.below"), () => done(false)));
        var t = Tile(PcMatchWindow.GpuLine(hw), PcMatchWindow.CpuLine(hw), false); t.Margin = new Thickness(0, 16, 0, 0);
        b.Children.Add(t);
        var f = Buttons(Loc.T("mods.cancel"), () => done(false), Loc.T("match.below.yes"), () => done(true)); f.Margin = new Thickness(0, 18, 0, 0);
        b.Children.Add(f);
        return b;
    }

    /// <summary>An installed modlist: only what may go in the middle of a playthrough.</summary>
    internal static UIElement LightenBody(IReadOnlyList<string> off, int stay, Action<bool> done, bool open = false)
    {
        var b = Body();
        var texts = new List<string>();
        if (off.Count == 0 && stay == 0) texts.Add(Loc.T("match.nothing"));
        if (off.Count > 0) texts.Add(Loc.F("match.light.text", off.Count));
        if (stay > 0) texts.Add(off.Count > 0 ? Loc.F("match.light.stay", Loc.Mods(stay), stay, stay == 1 ? "mod" : "mods") : Loc.F("match.light.only", stay));
        b.Children.Add(Head(Loc.T("match.light.title"), string.Join("\n\n", texts), () => done(false)));
        if (off.Count > 0)
        {
            b.Children.Add(Amber(Loc.T("match.light.copy")));
            var names = new ScrollViewer { MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0), Visibility = open ? Visibility.Visible : Visibility.Collapsed,
                Content = new TextBlock { Text = string.Join("\n", off.Select(n => "• " + n)), FontSize = 12.5, LineHeight = 19, TextWrapping = TextWrapping.Wrap, Foreground = R("Text2") } };
            var link = new TextBlock { Text = Loc.F("match.light.show", off.Count) + " ›", FontSize = 12.5, Foreground = R("Link"), Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Visibility = open ? Visibility.Collapsed : Visibility.Visible };
            link.MouseLeftButtonDown += (_, e) => e.Handled = true;
            link.MouseLeftButtonUp += (_, _) => { link.Visibility = Visibility.Collapsed; names.Visibility = Visibility.Visible; };
            b.Children.Add(link);
            b.Children.Add(names);
        }
        if (off.Count == 0) { b.Children.Add(Ok(() => done(false))); return b; } // nothing to turn off: the text and "Got it"
        var f = Buttons(Loc.T("mods.cancel"), () => done(false), Loc.F("match.light.yes", Loc.Mods(off.Count)), () => done(true));
        f.Margin = new Thickness(0, 18, 0, 0);
        b.Children.Add(f);
        return b;
    }

    public static bool Lighten(Window owner, IReadOnlyList<string> off, int stay) => Open(owner, Loc.T("match.light.title"), false, done => LightenBody(off, stay, done));

    /// <summary>For --shots: a body in the sheet's frame.</summary>
    internal static Border Frame(UIElement body)
    {
        var b = new Border { Width = 608, Background = R("Bg"), Child = Dialog.Card(body, dense: true) };
        System.Windows.Documents.TextElement.SetFontFamily(b, (FontFamily)Application.Current.FindResource("UiFont"));
        System.Windows.Documents.TextElement.SetForeground(b, R("Text"));
        return b;
    }

    // ---------------------------------------------------------------- the way to the set

    /// <summary>What the PC fits, with the questions on the way. Null: the player closed one of them, or the hardware was not read.</summary>
    public static async Task<(HardwareInfo Hw, PcMatch.Fit Fit)?> FitAsync(Window owner, PcMatch.Model model, PcRequirements? game, string dir)
    {
        var hw = await Task.Run(() => PcCheck.Read(dir));
        if (PcMatch.AskCard(hw))
        {
            var cards = hw.Cards.Where(c => !c.Integrated).Concat(hw.Cards.Where(c => c.Integrated)).ToList();
            if (Open<GpuCard?>(owner, Loc.T("match.cards.title"), null, done => CardsBody(cards, done)) is not { } card) return null;
            hw.Gpu = card.Name; hw.VramGb = card.VramGb;
        }
        var fit = PcMatch.Of(hw, model.Data, game);
        AppLog.Write($"match: {hw.Gpu}, {hw.VramGb:0.#} GB; {hw.Cpu}, {hw.Threads} threads, {hw.RamGb:0.#} GB: steps {fit.G}/{fit.P}{(fit.Known ? "" : " unknown")}{(fit.Guessed ? " guessed" : "")}{(fit.BelowGame ? " below the game" : fit.Below ? " below the sets" : "")}");
        if (!fit.Known)
        {
            Open(owner, Loc.T("match.unknown.title"), false, UnknownBody);
            return null;
        }
        if (fit.Below && !Open(owner, Loc.T("match.title"), false, done => BelowBody(hw, done))) return null;
        return (hw, fit);
    }

    // ---------------------------------------------------------------- the row above the cards

    /// <summary>What the row says once a set is on: it is where the player pressed.</summary>
    public sealed record Result(int Level, int On, int Of, bool Full, bool BelowGame)
    {
        public string Text => Say(0);

        /// <summary>"Changed by you" stands right after the number of the mods that are off.</summary>
        public string Say(int mine)
        {
            var changed = mine > 0 ? " " + Loc.F("match.mine", mine) + (Full ? "" : ".") : "";
            return Full ? Loc.T("match.done.full") + changed : Loc.F("match.done", Loc.Mods(Of - On).Replace(' ', '\u00A0') /* the number stays with its word */, changed);
        }

        public static Result For(PcMatch.Model m, PcMatch.Record r, IReadOnlyDictionary<string, bool> now)
        {
            var on = m.Rows.ToDictionary(x => x.Folder, x => x.Locked ? x.On : now.TryGetValue(x.Folder, out var v) && v, StringComparer.OrdinalIgnoreCase);
            var counted = m.Counted(on);
            return new(r.Level, counted.Count(x => on[x.Folder]), counted.Count, m.Rows.All(x => x.Auto || x.Locked || on[x.Folder] == x.DefaultOn), r.BelowGame);
        }
    }

    /// <summary>The card "Recommended", the first of the choice: its head, what the launcher did, the button on the right.</summary>
    /// <param name="result">The text is the result of a match: normal weight, it is the main line of the card.</param>
    /// <param name="undo">"Restore as before", in one row with "What is off and why"; null: nothing to restore.</param>
    public static FrameworkElement Recommend(FrameworkElement head, string text, bool result, bool why, bool again, bool enabled, Action click, Action? undo)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(head);
        texts.Children.Add(new TextBlock { Text = text, FontSize = result ? 11.5 : 11, FontWeight = result ? FontWeights.Normal : FontWeights.Light, Foreground = result ? ThemeColors.Res("Text2") : Rgb(0xFF, 0xB3, 0xAF, 0xC2), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        var links = new WrapPanel();
        if (why && enabled)
        {
            var link = new TextBlock { Text = Loc.T("match.see") + " ›", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = R("Link"), Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 4, 18, 0) };
            link.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); }; // the window opens on "Off"
            System.Windows.Automation.AutomationProperties.SetAutomationId(link, "MatchSeeOff");
            links.Children.Add(link);
        }
        if (undo != null && enabled) links.Children.Add(UndoLink(undo));
        if (links.Children.Count > 0) texts.Children.Add(links);
        var go = new Button
        {
            Content = Loc.T(again ? "match.again" : "match.button") + " ›", Style = St("SecondaryButton"), Height = 28, FontSize = 10, FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = enabled,
        };
        Glass.SetRadius(go, 14);
        go.Click += (_, e) => { e.Handled = true; click(); };
        System.Windows.Automation.AutomationProperties.SetAutomationId(go, "MatchToMyPc");
        var row = new DockPanel();
        DockPanel.SetDock(go, Dock.Right);
        row.Children.Add(go); row.Children.Add(texts);
        return row;
    }

    /// <summary>What the card says: the result while the set waits for its install, else that it is matched, or what the button does.</summary>
    internal static string RecommendText(PcMatch.Record? r, Result? said, int mine)
    {
        return said != null ? said.Say(mine) : r != null ? Caption(mine) : Loc.T("match.hint");
    }

    /// <summary>"Matched to your PC. Changed by you: 2".</summary>
    public static string Caption(int mine) => Loc.T("match.card") + (mine > 0 ? ". " + Loc.F("match.mine", mine) : "");

    /// <summary>The link "Restore as before".</summary>
    private static TextBlock UndoLink(Action click)
    {
        var t = new TextBlock { Text = Loc.T("match.undo"), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = R("Link"), Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 4, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetAutomationId(t, "MatchUndo");
        t.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        return t;
    }
}
