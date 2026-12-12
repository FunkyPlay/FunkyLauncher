// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// 0.1.22 (Funky 24.11): "Mods of the modlist" — every mod of the base with a switch, a search, "As in the modlist".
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
    private readonly TextBox _search = new() { Height = 36, FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0) }; // 12.12 live test: the typed text was cut at the bottom
    private bool _saved;
    private readonly Border _cleanup = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 12) };
    private List<ModCleanup.Item> _unused = new();

    public static bool Show(Window owner, Settings s, Modlist m)
    {
        var w = new ModsWindow(s, m) { Owner = owner };
        // iOS style (Design 11.12): a glass sheet over the dimmed, blurred launcher, as high as the launcher allows
        if (owner is { IsLoaded: true, ActualHeight: > 200 }) w.Height = Math.Min(w.Height, owner.ActualHeight - 20);
        var undim = Dialog.Dim(owner);
        try { w.ShowDialog(); }
        finally { undim?.Invoke(); }
        return w._saved;
    }

    /// <summary>For --shots: the content without showing the window.</summary>
    internal static (FrameworkElement Body, Brush Bg, double Width, double Height) ForShots(Settings s, Modlist m)
    {
        var w = new ModsWindow(s, m);
        w._unused = ModCleanup.Find(s, m); // 0.1.31: the cleanup line, when there is something to clean
        w.RenderCleanup();
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, R("Bg"), w.Width, w.Height);
    }

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);

    private ModsWindow(Settings s, Modlist m)
    {
        _s = s; _m = m;
        _items = ModChoices.Items(s, m);
        _on = _items.ToDictionary(i => i.Folder, i => i.On, StringComparer.OrdinalIgnoreCase);
        Title = Loc.F("mods.title", NiceTitle(m.Title));
        // iOS style (Design 11.12): a glass sheet 720 wide (+ room for its shadow), no Windows frame
        Width = 720 + 48; Height = 760 + 48; ResizeMode = ResizeMode.NoResize;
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
        titleBox.Children.Add(new TextBlock { Text = Loc.F("mods.title", NiceTitle(m.Title)), FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        var tags = HomeView.VariantTags(m, 11); // Main 12.12: the same plates as on the modlist page
        if (tags.Children.Count > 0) { tags.HorizontalAlignment = HorizontalAlignment.Left; tags.Margin = new Thickness(0, 6, 0, 0); titleBox.Children.Add(tags); }
        top.Children.Add(titleBox);
        head.Children.Add(top);
        head.Children.Add(new TextBlock { Text = Loc.T(Bethesda ? "mods.hint.saves" : "mods.hint"), FontSize = 13, FontWeight = FontWeights.Light, LineHeight = 19, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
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
        // 0.1.31 (Main 12.12): mods the launcher installed that are off and no list wants: they only take disk space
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
        Make(Loc.T("mods.reset"), false).Click += (_, _) => { foreach (var i in _items) _on[i.Folder] = i.DefaultOn || i.Core; Render(); };
        Make(Loc.T("mods.cancel"), false).Click += (_, _) => Close();
        Make(Loc.T("mods.save"), true).Click += (_, _) => SaveClicked();
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);

        root.Children.Add(new Border
        {
            // the list in a soft inner glass panel (white 6 %, white 10 % edge)
            Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(6, 4, 6, 4),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list },
        });
        Content = Dialog.Card(root, dense: true);
        Loaded += async (_, _) => { _unused = await Task.Run(() => ModCleanup.Find(_s, _m)); RenderCleanup(); };
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed && e.OriginalSource is not TextBox) DragMove(); } catch { } };
        Render();
    }

    private bool Bethesda => !_m.Game.Contains("cyberpunk", StringComparison.OrdinalIgnoreCase);

    private static string NiceTitle(string t) =>
        t.Length > 0 && t == t.ToUpperInvariant() ? string.Join(' ', t.ToLowerInvariant().Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w)) : t;

    private void Render()
    {
        _list.Children.Clear();
        var q = _search.Text.Trim();
        foreach (var i in _items)
        {
            if (q.Length > 0 && !i.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) && !i.Folder.Contains(q, StringComparison.OrdinalIgnoreCase)
                && !i.About.Contains(q, StringComparison.CurrentCultureIgnoreCase) && !i.Author.Contains(q, StringComparison.CurrentCultureIgnoreCase)) continue;
            var on = _on[i.Folder];
            var changed = !i.Core && on != i.DefaultOn;
            // iOS style: the mod's name and lines on the left, the switch on the right (as in Settings); a locked framework is dimmed
            var row = new CheckBox { IsChecked = on, IsEnabled = !i.Core, Margin = new Thickness(10, 7, 10, 7), Style = (Style)Application.Current.FindResource("SwitchRowApp"), Opacity = i.Core ? 0.55 : 1 };
            var folder = i.Folder;
            row.Click += (_, _) => { _on[folder] = row.IsChecked == true; Render(); };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = i.Name, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = changed ? R("Link") : on ? ThemeColors.Res("ModsItemText") : ThemeColors.Res("Secondary") });
            if (i.About.Length > 0)
                text.Children.Add(new TextBlock { Text = i.About, FontSize = 12.5, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
            var note = i.Core ? "🔒 " + Loc.T("mods.core") : !i.DefaultOn ? Loc.T("mods.offbydefault") : changed ? Loc.T("mods.changed") : "";
            var line = new WrapPanel { Margin = new Thickness(0, 1, 0, 0) };
            // 0.1.24 (Legal 26.11): every mod belongs to its author — the name from Nexus next to the page link
            if (i.Author.Length > 0) note = Loc.F("mods.author", i.Author) + (note.Length > 0 ? "  ·  " + note : "");
            if (note.Length > 0) line.Children.Add(new TextBlock { Text = note + (i.Url.Length > 0 ? "  ·  " : ""), FontSize = 11.5, Foreground = ThemeColors.Res("Secondary") });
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
        // Advisor 12.12: an empty search said nothing
        if (q.Length > 0 && _list.Children.Count == 0)
            _list.Children.Add(new TextBlock { Text = Loc.T("mods.nothing"), FontSize = 13, Foreground = ThemeColors.Res("Secondary"), Margin = new Thickness(14, 14, 14, 14), TextWrapping = TextWrapping.Wrap });
        var total = _items.Count;
        var onCount = _on.Count(x => x.Value);
        var diff = _items.Count(i => !i.Core && _on[i.Folder] != i.DefaultOn);
        _count.Text = Loc.F("mods.count", onCount, total) + (diff > 0 ? " · " + Loc.F("mods.diff", diff) : "");
        _count.Foreground = diff > 0 ? R("Link") : ThemeColors.Res("Secondary");
    }

    /// <summary>"17 МБ" / "10,6 ГБ" (EN "10.6 GB"): megabytes below 1 GB, so a small folder is not "0,0 GB".</summary>
    private static string Gb(long bytes)
    {
        var c = Loc.Lang == "en" ? System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
        return bytes < 1073741824
            ? Math.Max(1, (long)Math.Round(bytes / 1048576.0)).ToString(c) + " " + Loc.T("mods.unused.mb")
            : (bytes / 1073741824.0).ToString(bytes < 10L * 1073741824 ? "0.0" : "0", c) + " " + Loc.T("mods.unused.gb");
    }

    private void RenderCleanup()
    {
        if (_unused.Count == 0) { _cleanup.Visibility = Visibility.Collapsed; return; }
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
        catch (Exception ex) { Dialog.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void SaveClicked()
    {
        var turnedOff = _items.Where(i => i.HasPlugin && i.On && !_on[i.Folder]).Select(i => i.Name).ToList();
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
            Dialog.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
