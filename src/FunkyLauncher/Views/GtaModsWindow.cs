// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// "Build it yourself" for GTA V. The look of the approved Starfield list
/// the required mods first and locked, one line "Author · in Funky's modlist · ... · Mod page", the
/// switch on the right. A mod that needs NaturalVision Enhanced is locked off without it; a mod installed by hand says so.
/// </summary>
public sealed class GtaModsWindow : Window
{
    private readonly Settings _s;
    private readonly string _game;
    private readonly string _downloads;
    private readonly GtaInstallService.CustomData _data;
    private readonly PcMatch.Levels? _table = PcMatch.Load(GtaInstallService.ModlistId); // the load columns
    private readonly Dictionary<string, GtaInstallService.AboutEntry> _about;
    private readonly List<GtaInstallService.Pack> _packs;
    private readonly HashSet<string> _inFunky;
    private readonly Dictionary<string, bool> _choices;
    private readonly StackPanel _list = new();
    private readonly TextBlock _count = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _search = new() { Height = 36, FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0) };
    private bool _saved;
    /// <summary>For --shots (6b): the list as scrolled down to the rows with a lock "needs NVE" and "installed by hand".</summary>
    private bool _shotLower;
    private readonly bool _nve;

    public static bool Show(Window owner, Settings s, string game, string downloads)
    {
        if (GtaInstallService.LoadCustom() is not { } data) return false;
        var w = new GtaModsWindow(s, game, downloads, data) { Owner = owner };
        if (owner is { IsLoaded: true, ActualHeight: > 200 }) w.Height = Math.Min(w.Height, owner.ActualHeight - 20);
        var undim = Dialog.Dim(owner);
        try { w.ShowDialog(); }
        finally { undim?.Invoke(); }
        return w._saved;
    }

    /// <summary>For --shots: the content without showing the window.</summary>
    internal static (FrameworkElement Body, Brush Bg, double Width, double Height)? ForShots(Settings s, string game, string downloads, string? search = null, bool lower = false)
    {
        if (GtaInstallService.LoadCustom() is not { } data) return null;
        var w = new GtaModsWindow(s, game, downloads, data);
        if (lower) { w._shotLower = true; w.Render(); }
        if (search != null) w._search.Text = search;
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, R("Bg"), w.Width, w.Height);
    }

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);

    private GtaModsWindow(Settings s, string game, string downloads, GtaInstallService.CustomData data)
    {
        _s = s; _game = game; _downloads = downloads; _data = data;
        _about = GtaInstallService.LoadAbout();
        _nve = GtaInstallService.HasNve(game);
        _packs = new[] { "main", "high", "heavy" }.Select(GtaInstallService.LoadPack).Where(p => p != null).Cast<GtaInstallService.Pack>().ToList();
        _inFunky = (_packs.FirstOrDefault()?.Mods ?? new()).Where(x => !x.OnHold && x.Default != false).Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _choices = new(GtaInstallService.CustomChoices(s), StringComparer.OrdinalIgnoreCase);
        Title = Loc.T("mods.custom.title");
        // the approved Starfield sheet (ru-c1-custom-opened): wide for the three PC load columns
        Width = 1060 + 48; Height = 760 + 48; ResizeMode = ResizeMode.NoResize;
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
            Style = (Style)Application.Current.FindResource("SecondaryButton"), Background = ThemeColors.Res("SheetClose"), BorderBrush = Brushes.Transparent,
            Foreground = ThemeColors.Res("SheetCloseText"), ToolTip = Loc.T("mods.cancel"), Margin = new Thickness(12, 0, 0, 0),
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        top.Children.Add(new TextBlock { Text = Loc.T("mods.custom.title"), FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        head.Children.Add(top);
        head.Children.Add(new TextBlock { Text = Loc.T("mods.custom.hint"), FontSize = 13, FontWeight = FontWeights.Light, LineHeight = 19, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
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
        Make(Loc.T("mods.alloff"), false).Click += (_, _) => { _choices.Clear(); Render(); };
        Make(Loc.T("mods.cancel"), false).Click += (_, _) => Close();
        Make(Loc.T("mods.save"), true).Click += (_, _) =>
        {
            var c = GtaInstallService.CustomChoices(_s);
            c.Clear();
            foreach (var (k, v) in _choices) c[k] = v;
            _s.Save();
            _saved = true;
            Close();
        };
        // "Support" and "Report a flaw" at the bottom left, the window's own buttons on the right
        var help = HelpButtons.Make(this);
        help.Margin = new Thickness(0, 16, 9, 0);
        DockPanel.SetDock(help, Dock.Left);
        var foot = new DockPanel { Children = { help, buttons } };
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);
        root.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(6, 4, 6, 4),
            Child = ModsWindow.WithHeader(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list }),
        });
        Content = Dialog.Card(root, dense: true);
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed && e.OriginalSource is not TextBox) DragMove(); } catch { } };
        Render();
    }

    private List<GtaInstallService.CustomRow> Rows() => GtaInstallService.CustomRows(_data, _choices, _nve, _packs, _about);

    private static string Name(GtaInstallService.Mod x) => x.Shown;

    /// <summary>On: what it needs goes on too (the Starfield rule). Off: what needs it goes off too.</summary>
    private void Flip(List<GtaInstallService.CustomRow> rows, GtaInstallService.CustomRow r, bool on)
    {
        _choices[r.Mod.Id] = on;
        if (on)
        {
            var todo = new Queue<GtaInstallService.CustomRow>(new[] { r });
            while (todo.Count > 0)
                foreach (var n in todo.Dequeue().Needs)
                    if (rows.FirstOrDefault(o => GtaInstallService.Named(o.Mod, n)) is { State: GtaInstallService.CustomState.Off } dep && !(_choices.TryGetValue(dep.Mod.Id, out var v) && v))
                    { _choices[dep.Mod.Id] = true; todo.Enqueue(dep); }
            foreach (var (a, list) in _data.ConflictsWith)
                if (GtaInstallService.Named(r.Mod, a))
                    foreach (var b in list)
                        if (rows.FirstOrDefault(o => GtaInstallService.Named(o.Mod, b)) is { } other) _choices[other.Mod.Id] = false;
        }
        else
        {
            var todo = new Queue<GtaInstallService.CustomRow>(new[] { r });
            while (todo.Count > 0)
            {
                var cur = todo.Dequeue();
                foreach (var o in rows.Where(o => o.Needs.Any(n => GtaInstallService.Named(cur.Mod, n)) && _choices.TryGetValue(o.Mod.Id, out var v) && v))
                { _choices[o.Mod.Id] = false; todo.Enqueue(o); }
            }
        }
        Render();
    }

    private void Render()
    {
        _list.Children.Clear();
        var rows = Rows();
        var on = GtaInstallService.CustomFilter(_data, _choices, _nve, _packs, _about);
        var shown = rows.Where(r => !r.Hidden).ToList();
        var q = _search.Text.Trim();
        // the required ones first (the Starfield sample), then the packs' order
        var ordered = shown.OrderBy(r => r.State == GtaInstallService.CustomState.Core ? 0 : 1).ToList();
        if (_shotLower && ordered.FindIndex(r => r.State == GtaInstallService.CustomState.NeedsNve) is var at and > 2) ordered = ordered.Skip(at - 2).ToList();
        foreach (var r in ordered)
        {
            var a = GtaInstallService.AboutOf(_about, r.Mod);
            if (q.Length > 0 && !Name(r.Mod).Contains(q, StringComparison.CurrentCultureIgnoreCase) && !(a?.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase) ?? false)
                && !(a?.Author ?? r.Mod.Author).Contains(q, StringComparison.CurrentCultureIgnoreCase)) continue;
            Row(rows, r, on(r.Mod), on, a);
        }
        if (q.Length > 0 && _list.Children.Count == 0)
            _list.Children.Add(new TextBlock { Text = Loc.T("mods.nothing"), FontSize = 13, Foreground = ThemeColors.Res("Secondary"), Margin = new Thickness(14, 14, 14, 14), TextWrapping = TextWrapping.Wrap });
        _count.Text = Loc.F("mods.count", shown.Count(r => on(r.Mod)), shown.Count);
        _count.Foreground = ThemeColors.Res("Secondary");
    }

    private bool Downloaded(GtaInstallService.Mod x) =>
        x.Archive.LocalFileName.Length > 0 && File.Exists(Path.Combine(_downloads, x.Archive.LocalFileName));

    private void Row(List<GtaInstallService.CustomRow> rows, GtaInstallService.CustomRow r, bool on, Func<GtaInstallService.Mod, bool> isOn, GtaInstallService.AboutEntry? a)
    {
        var x = r.Mod;
        var core = r.State == GtaInstallService.CustomState.Core;
        var locked = core || r.State == GtaInstallService.CustomState.NeedsNve;
        var g = ModsWindow.ColumnsGrid();
        g.Margin = new Thickness(10, 9, 10, 9);
        g.Opacity = locked ? 0.6 : 1;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        text.Children.Add(new TextBlock { Text = Name(x), FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = !locked && on ? R("Link") : on ? ThemeColors.Res("ModsItemText") : ThemeColors.Res("Secondary") });
        if (a is { } ab && ab.Text.Length > 0)
            text.Children.Add(new TextBlock { Text = ab.Text, FontSize = 12.5, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
        var parts = new List<string>();
        if (core) parts.Add("🔒 " + Loc.T("mods.core.custom"));   // required by the build ("mods.required" is the author's terms, Starfield)
        else if (r.State == GtaInstallService.CustomState.NeedsNve) parts.Add("🔒 " + Loc.T("gta.mods.needsnve"));
        else
        {
            parts.Add(Loc.T(_inFunky.Contains(x.Id) ? "mods.infunky" : "mods.notfunky"));
            if (!on && !r.Manual && !Downloaded(x)) parts.Add(x.Archive.Size > 0 ? Loc.F("mods.off.notdl", ModsWindow.Gb(x.Archive.Size)) : Loc.T("mods.off.notdl.nosize"));
        }
        if (GtaInstallService.Named(x, GtaInstallService.NveName)) parts.Add(Loc.T("gta.mods.nve"));
        else if (r.Manual) parts.Add(Loc.T("gta.mods.manual"));
        if (on && !core && rows.FirstOrDefault(o => !o.Hidden && isOn(o.Mod) && o.Needs.Any(n => GtaInstallService.Named(x, n))) is { } forMod)
            parts.Add(Loc.F("mods.neededfor", Name(forMod.Mod)));
        // one line: the author (cut with "…" when long), the rest, the page link (as the Starfield list)
        var author = a?.Author is { Length: > 0 } au ? au : x.Author;
        // one line that wraps: the author, the rest, the page link at the end (as the Starfield list)
        var line = new TextBlock { FontSize = 11.5, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
        var bits = new List<string>();
        if (author.Length > 0) bits.Add(Loc.F("mods.author", author));
        bits.AddRange(parts);
        line.Inlines.Add(new System.Windows.Documents.Run(string.Join("  ·  ", bits)));
        var url = a?.Page is { Length: > 0 } pg ? pg : x.Nexus.ModId > 0 && x.Nexus.Game.Length > 0 ? $"https://www.nexusmods.com/{x.Nexus.Game}/mods/{x.Nexus.ModId}" : x.Install.Page;
        if (url.Length > 0)
        {
            if (bits.Count > 0) line.Inlines.Add(new System.Windows.Documents.Run("  ·  "));
            var link = new System.Windows.Documents.Run(Loc.T("mods.page")) { Foreground = R("Link"), Cursor = System.Windows.Input.Cursors.Hand };
            link.MouseLeftButtonUp += (_, e) => { e.Handled = true; PlayService.OpenUrl(url); };
            line.Inlines.Add(link);
            line.ToolTip = url;
        }
        text.Children.Add(line);
        ModsWindow.Put(g, text, 0);
        // the load columns only from our data: nothing known, the cell stays empty
        var load = PcMatch.Shown(_table, x.Id) ?? (a?.Load is { } ld ? (GtaInstallService.LoadLevel(ld.Cpu), GtaInstallService.LoadLevel(ld.Gpu), GtaInstallService.LoadLevel(ld.Ram)) : null);
        if (load is { } known)
        {
            var i = 1;
            foreach (var lv in new[] { known.Cpu, known.Gpu, known.Ram })
            {
                if (lv >= 0) ModsWindow.Put(g, ModsWindow.LoadCell(lv), i);
                i++;
            }
        }
        var sw = new CheckBox { IsChecked = on, IsEnabled = !locked, Style = (Style)Application.Current.FindResource("SwitchRowApp"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-16, 0, 0, 0) };
        sw.Click += (_, _) => Flip(rows, r, sw.IsChecked == true);
        ModsWindow.Put(g, sw, 4);
        if (_list.Children.Count > 0) _list.Children.Add(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider"), Margin = new Thickness(10, 0, 10, 0) });
        _list.Children.Add(g);
    }
}
