// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// "How to play" (task 16, Main's yes 08.12; the GTA modlist is the sample): the keys, the menu and the setup of every
/// mod that has a "guide", with a search over names, keys and texts, the author and the mod's page, and one table of
/// all keys of the version (a key used by two mods is marked). Only what the data has; empty parts are not shown.
/// </summary>
public sealed class GuideWindow : Window
{
    private readonly List<GuideEntry> _all;
    private readonly TextBox _search;
    private readonly StackPanel _list = new();
    private readonly StackPanel _card = new();
    private readonly Button _keysButton;
    private GuideEntry? _current;
    private bool _allKeys;

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);
    private static string T(string ru, string en) => Loc.Lang == "en" ? en : ru;

    /// <summary>The mods with a guide in the installed version of this modlist: GTA V from its packs, the MO2 modlists
    /// (Nova Nights, Atomic, Neon; 08.12) from the base pack (the mods the player left on) and the add-on packs switched on.</summary>
    public static List<GuideEntry> Entries(Settings s, Modlist m)
    {
        if (m.Installer == "gta")
        {
            var level = s.Addons.TryGetValue("gta5-heavy", out var h) && h.On ? 2 : s.Addons.TryGetValue("gta5-high", out var hi) && hi.On ? 1 : 0;
            return GtaInstallService.Guides(s, level).Select(e => WithAbout(e, "", null)).ToList();
        }
        var about = Addons.AboutTexts(m.Id);
        var list = new List<GuideEntry>();
        try
        {
            // the texts come from the newest lists (an install pinned before 08.12 has none), the mods from the installed version
            var guides = new Dictionary<string, ModGuide>(StringComparer.OrdinalIgnoreCase);
            foreach (var kind in new[] { "main", "adult" }.Concat(Addons.ExtraKinds))
                if (Addons.Newest(m.Id, kind) is { } fresh)
                    foreach (var x in fresh.Mods)
                        if (!x.Blocked && x.ModFolder.Length > 0 && x.Guide is { IsEmpty: false } fg) guides.TryAdd(x.ModFolder, fg);
            if (guides.Count == 0) return list;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in Services.ModChoices.Items(s, m))
                if (i.On && guides.TryGetValue(i.Folder, out var mg) && seen.Add(i.Folder))
                    list.Add(WithAbout(new GuideEntry(i.Name, i.Author.Length > 0 ? i.Author : AuthorOf(m.Id, i.Folder), i.Url, mg), i.Folder, about));
            // the add-on packs the player has switched on (Atomic: high, adult, upscaling); the 18+ pack is on only after the age check
            var packs = Addons.Extras(m.Id).Select(e => e.Pack).ToList();
            if (Addons.Adult(m.Id) is { } adult) packs.Add(adult);
            // the page and the author like in "Mods of the modlist": the about file first (a pack's modId may be the archive's mod, Neon 08.12)
            Addons.About(m.Id, out var nexusIds, out _, out var authors);
            var titles = Addons.Titles(m.Id);
            var hidden = Addons.HiddenFolders(m.Id); // Funky 12.12: hidden mods (and their translations) nowhere
            foreach (var a in packs)
            {
                if (!s.Addons.TryGetValue(a.AddonId, out var pref) || !pref.On) continue;
                foreach (var x in AddonService.Wanted(a, pref.Level2))
                    if (!x.Blocked && !hidden.Contains(x.ModFolder) && (guides.TryGetValue(x.ModFolder, out var pg) ? pg : x.Guide) is { IsEmpty: false } g && seen.Add(x.ModFolder.Length > 0 ? x.ModFolder : x.Id))
                        list.Add(WithAbout(new GuideEntry((titles.TryGetValue(x.ModFolder, out var tl) ? tl : Services.ModChoices.CleanName(Addons.ShownName(m.Id, x))) is { Length: > 0 } n ? n : x.Id,
                            authors.TryGetValue(x.ModFolder, out var who) && who.Length > 0 ? who : x.Author ?? AuthorOf(m.Id, x.ModFolder),
                            x.Nexus is { ModId: > 0, Game.Length: > 0 } nx
                                ? $"https://www.nexusmods.com/{nx.Game}/mods/{(nexusIds.TryGetValue(x.ModFolder, out var fixedId) ? fixedId : nx.ModId)}" : x.Url ?? "", g), x.ModFolder, about));
            }
        }
        catch { }
        return list;
    }

    /// <summary>Funky 08.12: one line "what this mod is" under the name. The guide's own "about" first (GTA has no about
    /// file; a game chat may write a shorter line), else the about file's line. English: none when the name says it.</summary>
    internal static GuideEntry WithAbout(GuideEntry e, string folder, Dictionary<string, (string Ru, string En, bool NameSaysItEn)>? about)
    {
        (string Ru, string En, bool NameSaysItEn) file = about != null && folder.Length > 0 && about.TryGetValue(folder, out var a) ? a : ("", "", false);
        var own = e.Guide.About;
        var ru = own?.Ru is { Length: > 0 } r ? r : file.Ru;
        var en = e.Guide.NameSaysItEn || file.NameSaysItEn ? "" : own?.En is { Length: > 0 } n ? n : file.En;
        return e with { AboutRu = ru.Trim(), AboutEn = en.Trim() };
    }

    /// <summary>The "author" of a mod in the newest lists (the about file has no authors for some packs).</summary>
    private static string AuthorOf(string modlistId, string folder)
    {
        foreach (var kind in new[] { "main", "adult" }.Concat(Addons.ExtraKinds))
            if (Addons.Newest(modlistId, kind)?.Mods.FirstOrDefault(x => string.Equals(x.ModFolder, folder, StringComparison.OrdinalIgnoreCase)) is { Author.Length: > 0 } x)
                return x.Author!;
        return "";
    }

    public static void Show(Window owner, Settings s, Modlist m)
    {
        var e = Entries(s, m);
        if (e.Count == 0) return;
        new GuideWindow(owner, m, e).ShowDialog();
    }

    internal static (FrameworkElement Body, Brush Bg, double Width, double Height) ForShots(Modlist m, List<GuideEntry> entries, bool allKeys, string? search = null)
    {
        var w = new GuideWindow(null, m, entries);
        if (search != null) w._search.Text = search;
        // a sample card by name (FUNKYLAUNCHER_SHOTS_GUIDE_MODS): open the mod the word names, not the first one found
        if (search is { Length: > 2 } && w.Shown().FirstOrDefault(x => x.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)) is { } named)
        { w._current = named; w.Render(); }
        if (allKeys) w.ShowAllKeys();
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, w.Background, w.Width, w.Height);
    }

    private GuideWindow(Window? owner, Modlist m, List<GuideEntry> entries)
    {
        _all = entries;
        if (owner != null) Owner = owner;
        var game = m.Installer == "gta" ? "GTA V" : m.Game.Length > 0 ? m.Game : m.Title;
        Title = T($"Инструкция: {game}", $"How to play: {game}");
        Width = 980; Height = 720; MinWidth = 720; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        Background = R("Bg");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var root = new DockPanel { Margin = new Thickness(26, 22, 26, 22) };
        var head = new StackPanel();
        head.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        head.Children.Add(new TextBlock
        {
            Text = T("Клавиши, меню и настройки модов этой версии сборки. Найди мод или клавишу в поиске.",
                     "Keys, menus and settings of the mods in this modlist version. Search for a mod or a key."),
            FontSize = 13, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12),
        });
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        _keysButton = new Button { Content = T("Все клавиши сразу", "All keys at once"), Style = (Style)Application.Current.FindResource("SecondaryButton"), Height = 40, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(12, 0, 0, 0) };
        _keysButton.Click += (_, _) => { if (_allKeys) { _allKeys = false; Render(); } else ShowAllKeys(); };
        DockPanel.SetDock(_keysButton, Dock.Right);
        bar.Children.Add(_keysButton);
        var searchBox = new Grid();
        _search = new TextBox { Height = 40, FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(12, 0, 12, 0) };
        var hint = new TextBlock { Text = T("Найти мод или клавишу", "Find a mod or a key"), Foreground = R("Muted"), FontSize = 14, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        _search.TextChanged += (_, _) => { hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; _allKeys = false; Render(); };
        searchBox.Children.Add(_search);
        searchBox.Children.Add(hint);
        bar.Children.Add(searchBox);
        head.Children.Add(bar);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new Border { Background = R("Card"), CornerRadius = new CornerRadius(14), Padding = new Thickness(8), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list } };
        Grid.SetIsSharedSizeScope(_card, true); // the keys column as wide as the widest key
        var right = new Border { Background = R("Card"), CornerRadius = new CornerRadius(14), Padding = new Thickness(22, 18, 22, 18), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _card } };
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(right);
        root.Children.Add(grid);
        Content = root;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Render();
    }

    private IEnumerable<GuideEntry> Shown()
    {
        var q = _search.Text.Trim();
        var list = _all.OrderByDescending(x => x.Guide.Keys.Count > 0).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase);
        if (q.Length == 0) return list;
        // a key: "F" finds "F", "Ctrl + F" and "F ×2", not every word with an F in it
        bool IsKey(GuideKey k) => string.Equals(k.Key.Trim(), q, StringComparison.OrdinalIgnoreCase)
            || k.Key.Split(new[] { '+', ' ', '×' }, StringSplitOptions.RemoveEmptyEntries).Any(t => string.Equals(t, q, StringComparison.OrdinalIgnoreCase));
        if (q.Length <= 2) return list.Where(x => x.Guide.Keys.Any(IsKey) || x.Name.StartsWith(q, StringComparison.CurrentCultureIgnoreCase));
        bool Has(string? t) => t != null && t.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        return list.Where(x => Has(x.Name) || Has(x.About) || Has(x.Author) || Has(x.Guide.Menu?.ToString()) || Has(x.Guide.Setup?.ToString())
            || x.Guide.Keys.Any(k => IsKey(k) || Has(k.What) || Has(k.Was)));
    }

    private void ShowAllKeys() { _allKeys = true; Render(); }

    private void Render()
    {
        var shown = Shown().ToList();
        if (_current == null || !shown.Contains(_current)) _current = shown.FirstOrDefault();
        _keysButton.Content = _allKeys ? T("Назад к модам", "Back to the mods") : T("Все клавиши сразу", "All keys at once");
        _list.Children.Clear();
        foreach (var e in shown)
        {
            var sel = !_allKeys && e == _current;
            var row = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 2), Cursor = Cursors.Hand,
                Background = sel ? ThemeColors.Res("GuideTabSelectedBg") : Brushes.Transparent,
            };
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = e.Name, FontSize = 14, FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap });
            if (e.About.Length > 0)
                st.Children.Add(new TextBlock { Text = e.About, FontSize = 12, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
            if (e.Guide.Keys.Count > 0)
                st.Children.Add(new TextBlock { Text = string.Join("  ·  ", e.Guide.Keys.Select(k => k.Key)), FontSize = 12, Foreground = R("Cyan"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            row.Child = st;
            var entry = e;
            row.MouseLeftButtonUp += (_, _) => { _current = entry; _allKeys = false; Render(); };
            _list.Children.Add(row);
        }
        if (shown.Count == 0)
            _list.Children.Add(new TextBlock { Text = T("Ничего не нашлось.", "Nothing found."), Foreground = R("Muted"), Margin = new Thickness(12, 10, 12, 10) });

        _card.Children.Clear();
        if (_allKeys) RenderAllKeys();
        else if (_current != null) RenderCard(_current);
    }

    private static Border KeyCap(string key) => new()
    {
        BorderBrush = ThemeColors.Res("GuideKeyBorder"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
        Background = ThemeColors.Res("GuideKeyBg"), Padding = new Thickness(10, 4, 10, 4), MinWidth = 38, Margin = new Thickness(0, 0, 18, 0),
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        Child = new TextBlock { Text = key, FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.NoWrap },
    };

    private Grid KeyRow(GuideKey k, string? mod)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "key" });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(KeyCap(k.Key));
        var t = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        t.Inlines.Add(new System.Windows.Documents.Run(k.What));
        if (!string.IsNullOrEmpty(k.Was))
            t.Inlines.Add(new System.Windows.Documents.Run(T($"  (у автора было {k.Was})", $"  (the author's key was {k.Was})")) { Foreground = R("Muted"), FontSize = 12.5 });
        if (mod != null)
            t.Inlines.Add(new System.Windows.Documents.Run("\n" + mod) { Foreground = R("Muted"), FontSize = 12.5 });
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        return g;
    }

    private void Section(string title)
    {
        _card.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = R("Muted"), Margin = new Thickness(0, 16, 0, 8) });
    }

    private void RenderCard(GuideEntry e)
    {
        _card.Children.Add(new TextBlock { Text = e.Name, FontSize = 20, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        if (e.About.Length > 0)
            _card.Children.Add(new TextBlock { Text = e.About, FontSize = 14.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        var by = new TextBlock { FontSize = 13, Foreground = R("Muted"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
        if (e.Author.Length > 0) by.Inlines.Add(new System.Windows.Documents.Run(T($"Автор: {e.Author}", $"Author: {e.Author}")));
        if (e.Page.Length > 0)
        {
            if (e.Author.Length > 0) by.Inlines.Add(new System.Windows.Documents.Run("  ·  "));
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(T("Страница мода", "Mod page"))) { Foreground = R("Cyan") };
            var url = e.Page;
            link.Click += (_, _) => PlayService.OpenUrlOrCopy(url);
            by.Inlines.Add(link);
        }
        if (by.Inlines.Count > 0) _card.Children.Add(by);

        if (e.Guide.Keys.Count > 0)
        {
            Section(T("КЛАВИШИ", "KEYS"));
            foreach (var k in e.Guide.Keys) _card.Children.Add(KeyRow(k, null));
        }
        if (e.Guide.Menu?.ToString() is { Length: > 0 } menu)
        {
            Section(T("ГДЕ В МЕНЮ", "WHERE IN THE MENU"));
            _card.Children.Add(new TextBlock { Text = menu, FontSize = 14, LineHeight = 21, TextWrapping = TextWrapping.Wrap });
        }
        if (e.Guide.Setup?.ToString() is { Length: > 0 } setup)
        {
            Section(T("КАК НАСТРОИТЬ", "HOW TO SET IT UP"));
            _card.Children.Add(new TextBlock { Text = setup, FontSize = 14, LineHeight = 21, TextWrapping = TextWrapping.Wrap });
        }
    }

    private void RenderAllKeys()
    {
        _card.Children.Add(new TextBlock { Text = T("Все клавиши", "All keys"), FontSize = 20, FontWeight = FontWeights.Bold });
        var rows = Shown().SelectMany(e => e.Guide.Keys.Select(k => (k, e.Name)))
            .OrderBy(r => r.k.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var twice = rows.GroupBy(r => r.k.Key.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Select(r => r.Name).Distinct().Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (twice.Count > 0)
            _card.Children.Add(new TextBlock
            {
                Text = T($"Есть у нескольких модов: {string.Join(", ", twice)}. Если два мода мешают друг другу, клавишу можно сменить в настройках мода.",
                         $"Used by several mods: {string.Join(", ", twice)}. If two mods get in each other's way, change the key in the mod's settings."),
                FontSize = 13, Foreground = R("Cyan"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
            });
        Section(T("КЛАВИША И ЧТО ДЕЛАЕТ", "KEY AND WHAT IT DOES"));
        foreach (var (k, name) in rows) _card.Children.Add(KeyRow(k, name));
    }
}
