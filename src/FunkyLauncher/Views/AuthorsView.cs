// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FunkyLauncher.Core;

namespace FunkyLauncher.Views;

/// <summary>
/// Stage 4: "Mod authors" — authors who sent
/// an application themselves, their mods in our modlists and a "Support the author" link to THEIR own donation page
/// (Boosty, Ko-Fi, Patreon, PayPal only). FunkyPlay takes nothing; Cyberpunk, Starfield and Fallout 4 only (no GTA; Sims —
/// the author's page only, no donation button). The "I'm the author" form: profile link, support link, e-mail, a code to
/// put on their own support page, the consent tick. The server is the bots team's (Settings.VoteServer base,
/// /authors/list and /authors/apply); until it has them the page says so. Not in the Nexus version.
/// </summary>
public sealed class AuthorsView : UserControl
{
    private readonly MainWindow _main;
    private string _game = "";
    private string _query = "";
    private TextBox? _search;

    /// <summary>"Find a mod" on the home page: the cursor in the search box.</summary>
    public void FocusSearch() => Dispatcher.BeginInvoke(() => { _search?.Focus(); System.Windows.Input.Keyboard.Focus(_search); }, System.Windows.Threading.DispatcherPriority.Input);
    private JsonArray? _authors;
    private string? _listError;
    private readonly StackPanel _list = new();
    private readonly StackPanel _form = new();
    private static readonly string[] Games = { "Cyberpunk 2077", "Starfield", "Fallout 4" };
    private static readonly string[] SupportHosts = { "boosty.to", "ko-fi.com", "patreon.com", "paypal.me", "www.paypal.com", "paypal.com" };

    private static string T(string ru, string en) => Loc.Lang == "en" ? en : ru;
    private string Server => (_main.Settings.VoteServer ?? "").Trim().TrimEnd('/');

    public AuthorsView(MainWindow main)
    {
        _main = main;
        Loc.Changed += () => { _authors = null; _all = null; _listError = null; Refresh(); }; // no Russian line left on the English screen
    }

    private Brush Res(string key) => (Brush)FindResource(key);
    private Style Style(string key) => (Style)FindResource(key);

    /// <summary>iOS style: a link is #9FE9FF, the theme's link colour (Looks), normal weight.</summary>
    private static TEl AsLink<TEl>(TEl el) where TEl : FrameworkElement
    {
        el.SetResourceReference(TextBlock.ForegroundProperty, "Link");
        el.Cursor = Cursors.Hand;
        return el;
    }

    /// <summary>One author from the modlists' data: the name as on the mod's page,
    /// their mods (game, name, page) and, from the server, the "verified" mark and the support link.</summary>
    private sealed record Entry(string Nick, List<(string Game, string Title, string Url)> Mods) { public long AuthorId { get; set; } }

    private List<Entry>? _all;
    private bool _adult; // the list was collected with the 18+ mods in it
    private bool _formOpen;
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Funky (18 → all together) +: every author of the mods in our released modlists (base lists only:
    /// the 18+ pack's mods are not listed), from the about files the launcher already has. No photos, no e-mails.</summary>
    /// <summary>author lines that are not one clear name ("CDPR and Me" reads like CD PROJEKT) are not shown — the
    /// same list as on the site's page; names split by hand later come through authors_split.json.</summary>
    private static readonly HashSet<string> Unclear = new(StringComparer.OrdinalIgnoreCase)
    {
        "brandoman neeher and cdante",
        "cdpr and me",
        "crash and many others",
        "dear modding fo4 and doubleyouc",
        "downfallnemesis and the great community",
        "haplessaccreditation ghostfc3s and tenhats",
        "matilija with a special thanks for inspiration from ljtiger69 and derekm17x and jmpz11 and edgiestswing23 without which this wouldnt be possible",
        "nova and friends",
        "nox and mrbill61 - with tpmg",
        "thuggysmurf recluse and formado721",
    };

    /// <param name="adult">with the mods marked 18+ on Nexus.</param>
    private static List<Entry> Collect(Settings st, bool adult)
    {
        var map = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in Catalog.Items.Where(x => x.IsReleased && x.Installer != "gta"))
        {
            var game = Games.FirstOrDefault(g => m.Game.Contains(g, StringComparison.OrdinalIgnoreCase) || m.Tag.ToString().StartsWith(g, StringComparison.OrdinalIgnoreCase));
            if (game == null) continue;
            List<Services.ModChoices.Item> items;
            try { items = Services.ModChoices.Items(st, m); } catch { continue; }
            var info = Addons.AuthorInfo(m.Id);
            foreach (var i in items)
            {
                if (!adult && Services.AdultMods.Is(i)) continue;
                // the names split by hand; one name — maybe the uploader's page
                var (names, authorId) = info.TryGetValue(i.Folder, out var x) ? x : (i.Author.Length > 0 ? new[] { i.Author } : Array.Empty<string>(), 0L);
                foreach (var nick in names)
                {
                    if (Unclear.Contains(nick)) continue;
                    if (!map.TryGetValue(nick, out var e)) map[nick] = e = new Entry(nick, new());
                    if (authorId > 0 && e.AuthorId == 0) e.AuthorId = authorId;
                    if (!e.Mods.Any(y => y.Title == i.Name && y.Game == game)) e.Mods.Add((game, i.Name, i.Url));
                }
            }
            // the translators whose Russian text the launcher writes into our plugins on the player's PC
            if (Loc.Lang == "ru" && Addons.RuDeltas(m.Id) is { } td) // nothing Russian in the English window
                foreach (var f in td.Files.Where(f => f.Author2.Length > 0 && f.Nexus2 is { ModId: > 0 }))
                {
                    if (Unclear.Contains(f.Author2)) continue;
                    var mod = items.FirstOrDefault(i => i.Folder.Equals(f.ModFolder, StringComparison.OrdinalIgnoreCase));
                    if (mod == null || (!adult && Services.AdultMods.Is(mod))) continue;
                    var title = Loc.F("authors.tr", mod.Name);
                    if (!map.TryGetValue(f.Author2, out var e)) map[f.Author2] = e = new Entry(f.Author2, new());
                    if (!e.Mods.Any(y => y.Title == title && y.Game == game))
                        e.Mods.Add((game, title, $"https://www.nexusmods.com/{f.Nexus2!.Game}/mods/{f.Nexus2.ModId}"));
                }
        }
        return map.Values.OrderByDescending(e => e.Mods.Count).ThenBy(e => e.Nick, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string Mods(int n) => Loc.Lang == "en" ? $"{n} mod{(n == 1 ? "" : "s")}"
        : $"{n} {(n % 10 == 1 && n % 100 != 11 ? "мод" : n % 10 is >= 2 and <= 4 && (n % 100 < 12 || n % 100 > 14) ? "мода" : "модов")}";
    private static string AuthorsWord(int n) => Loc.Lang == "en" ? $"author{(n == 1 ? "" : "s")}"
        : n % 10 == 1 && n % 100 != 11 ? "автора" : "авторов";

    public void Refresh()
    {
        // the list and the form live on between redraws: take them out of the old page first (else a language switch crashed)
        if (_list.Parent is Panel lp) lp.Children.Remove(_list);
        if (_form.Parent is Border fb) fb.Child = null;
        var adult = Services.AdultMods.Allowed(_main.Settings); // asked on every open: the tick may have been taken off
        if (_all == null || _adult != adult) (_all, _adult) = (Collect(_main.Settings, adult), adult);
        var outer = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var root = new StackPanel { Margin = new Thickness(6, 18, 26, 26) };
        outer.Content = root;

        // the counter (Д): numbers counted from the data only
        // counted from the data: a mod by two authors is one mod; authors removed on request are not counted
        var shownAuthors = _all.Where(e => !_hidden.Contains(e.Nick)).ToList();
        var modsTotal = shownAuthors.SelectMany(e => e.Mods.Select(x => (x.Game, x.Title))).Distinct().Count();
        var head = new TextBlock { FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 37, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 0, 0, 0) }; // aligned with Settings
        head.Inlines.Add(new System.Windows.Documents.Run(modsTotal.ToString()) { Foreground = Res("BrandGradient") });
        head.Inlines.Add(new System.Windows.Documents.Run(" " + (Loc.Lang == "en" ? $"mod{(modsTotal == 1 ? "" : "s")} by " : Mods(modsTotal)[(modsTotal.ToString().Length + 1)..] + " от ")));
        head.Inlines.Add(new System.Windows.Documents.Run(shownAuthors.Count.ToString()) { Foreground = Res("BrandGradient") });
        head.Inlines.Add(new System.Windows.Documents.Run(" " + AuthorsWord(shownAuthors.Count)));
        root.Children.Add(head);
        root.Children.Add(new TextBlock { Text = T("Авторы модов из наших сборок. Сборки стоят на их работе. Спасибо им.", "Mod authors from our modlists. The modlists stand on their work. Thank you."), FontSize = 13, FontWeight = FontWeights.Light, Foreground = Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 2, 0, 2) });
        // (third edition): the support address on this page; removals stay with privacy@ (the line under the list)
        root.Children.Add(new TextBlock { Text = T("Вопрос об авторах или своём моде: support@funkylauncher.com", "A question about the authors or your mod: support@funkylauncher.com"), FontSize = 12, FontWeight = FontWeights.Light, Foreground = Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) });

        // the search (В), the game segment and "I'm a mod author" (Г) in one row
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var me = new Button { Content = T("Я автор мода: получить отметку", "I'm a mod author: get the badge"), Style = Style("SecondaryButton"), FontSize = 13, Margin = new Thickness(12, 0, 0, 0) }; // iOS style: glass, no pink edge
        me.Click += (_, _) => { _formOpen = !_formOpen; Refresh(); };
        DockPanel.SetDock(me, Dock.Right);
        bar.Children.Add(me);
        var games = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var g in new[] { "" }.Concat(Games))
        {
            var b = new Button { Content = g.Length == 0 ? T("Все игры", "All games") : g, Height = 33, Padding = new Thickness(14, 0, 14, 0), FontSize = 12.5, Style = Style(_game == g ? "SegmentActive" : "SegmentButton") };
            var game = g;
            b.Click += (_, _) => { _game = game; Refresh(); };
            games.Children.Add(b);
        }
        var seg = new Border { Style = Style("SegmentHost"), Child = games, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(seg, Dock.Right);
        bar.Children.Add(seg);
        var searchHost = new Grid();
        var search = new TextBox { Height = 39, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, Text = _query, Padding = new Thickness(14, 0, 14, 0) };
        var hint = new TextBlock { Text = T("Найти автора или мод", "Find an author or a mod"), Foreground = Res("Secondary"), FontSize = 13, FontWeight = FontWeights.Light, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Visibility = _query.Length == 0 ? Visibility.Visible : Visibility.Collapsed };
        search.TextChanged += (_, _) => { _query = search.Text.Trim(); hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FillList(); };
        _search = search;
        searchHost.Children.Add(search);
        searchHost.Children.Add(hint);
        bar.Children.Add(searchHost);
        root.Children.Add(bar);

        if (_formOpen)
        {
            var formCard = new Border { Style = Style("GlassCard"), Margin = new Thickness(0, 0, 0, 18), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Right, Child = _form };
            root.Children.Add(formCard);
            FillForm();
        }
        root.Children.Add(_list);
        Content = outer;
        FillList();
        if (_authors == null && _listError == null) _ = LoadAsync();
    }

    private async Task<JsonNode> PostAsync(string path, JsonObject body)
    {
        if (!Server.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(T("Раздел ещё не включён.", "This section isn't switched on yet."));
        using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher/" + AppConfig.Version);
        body["lang"] = Loc.Lang;
        using var r = await h.PostAsync(Server + path, new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json"));
        if ((int)r.StatusCode is 404 or 405) throw new InvalidOperationException(T("Раздел включится на сервере в ближайшем обновлении.", "This section is switched on at the server in an upcoming update."));
        JsonNode? o = null;
        try { o = JsonNode.Parse(await r.Content.ReadAsStringAsync()); } catch { }
        if (!r.IsSuccessStatusCode || o?["ok"]?.GetValue<bool>() != true) throw new InvalidOperationException(o?["error"]?.GetValue<string>() ?? $"HTTP {(int)r.StatusCode}");
        return o!;
    }

    /// <summary>Authors removed on request — the bots' server keeps the list.</summary>
    private HashSet<string> _hidden = new(StringComparer.OrdinalIgnoreCase);

    private async Task LoadHiddenAsync()
    {
        try
        {
            var o = await PostAsync("/authors/hidden", new JsonObject());
            _hidden = new HashSet<string>((o["hidden"] as JsonArray)?.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            Dispatcher.Invoke(Refresh);
        }
        catch (Exception ex) { Services.AppLog.Write("authors hidden: " + ex.Message); }
    }

    private async Task LoadAsync()
    {
        _ = LoadHiddenAsync();
        try { _authors = (await PostAsync("/authors/list", new JsonObject()))["authors"] as JsonArray ?? new JsonArray(); _listError = null; }
        catch (Exception ex) { _listError = ex.Message; Services.AppLog.Write("authors list: " + ex.Message); }
        FillList();
    }

    /// <summary>Only the known donation services, https, no short links.</summary>
    public static bool SupportLinkOk(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && SupportHosts.Any(h => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));

    private void FillList()
    {
        _list.Children.Clear();
        var verified = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase); // nick → support link (server: authors who passed "I'm the author")
        foreach (var a in _authors?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
            if (a["nick"]?.GetValue<string>() is { Length: > 0 } n) verified[n] = a["support"]?.GetValue<string>();
        var cards = new List<Border>();
        foreach (var e in (_all ?? new()).Where(e => !_hidden.Contains(e.Nick)))
        {
            var mods = e.Mods.Where(x => _game.Length == 0 || x.Game == _game).ToList();
            if (mods.Count == 0) continue;
            if (_query.Length > 0 && !e.Nick.Contains(_query, StringComparison.OrdinalIgnoreCase) && !mods.Any(x => x.Title.Contains(_query, StringComparison.OrdinalIgnoreCase))) continue;
            cards.Add(Card(e.Nick, mods, verified.ContainsKey(e.Nick), verified.TryGetValue(e.Nick, out var sup) ? sup : null, e.AuthorId));
        }
        // rows of three, each row as tall as its own tallest card (one grid made every card as tall as the tallest of all)
        var grid = new StackPanel { Margin = new Thickness(0, 0, -16, 0) };
        for (var i = 0; i < cards.Count; i += 3)
        {
            var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
            foreach (var c in cards.Skip(i).Take(3)) row.Children.Add(c);
            grid.Children.Add(row);
        }
        if (cards.Count == 0) _list.Children.Add(new TextBlock { Text = T("Никого не нашли.", "No one found."), Style = Style("SecondaryText"), Margin = new Thickness(0, 0, 0, 12) });
        else _list.Children.Add(grid);
        // the line under the list, word for word
        _list.Children.Add(new TextBlock { Text = T("Сверху: у кого больше модов в сборках. «Проверенный автор» и «Поддержать» только у тех, кто сам подтвердил свою страницу: деньги получает автор, FunkyPlay в этом не участвует и ничего не получает. Присутствие в списке не означает, что автор сотрудничает с FunkyPlay или одобряет лаунчер и сборки. Исправить или убрать запись: privacy@funkylauncher.com.",
            "Sorted by the number of mods in our modlists. \u201cVerified author\u201d and \u201cSupport\u201d appear only for those who confirmed their own page: the author gets the money; FunkyPlay takes no part and gets nothing. Being listed does not mean the author works with FunkyPlay or endorses the launcher or the modlists. To correct or remove an entry: privacy@funkylauncher.com."),
            FontSize = 11.5, FontWeight = FontWeights.Light, LineHeight = 17, Foreground = Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
    }

    private static readonly Dictionary<string, string> Short = new() { ["Cyberpunk 2077"] = "CP", ["Starfield"] = "SF", ["Fallout 4"] = "FO4" };

    private Border Card(string nick, List<(string Game, string Title, string Url)> mods, bool isVerified, string? support, long authorId)
    {
        var body = new StackPanel();
        var top = new DockPanel();
        var avatar = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Margin = new Thickness(0, 0, 12, 0),
            Background = new LinearGradientBrush(ThemeColors.ResColor("AuthorAvatar0"), ThemeColors.ResColor("AuthorAvatar1"), 45),
            Child = new TextBlock { Text = nick[..1].ToUpperInvariant(), FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = ThemeColors.Res("AuthorAvatarText"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        DockPanel.SetDock(avatar, Dock.Left);
        top.Children.Add(avatar);
        if (isVerified) // Б: only for those who passed "I'm the author"
        {
            // iOS style: the soft green plate (as "Needed for modlists" in Software): green only for a confirmed thing
            var badge = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 8, 3), VerticalAlignment = VerticalAlignment.Top, Background = Res("NeededBadgeBg"), BorderBrush = Res("NeededBadgeEdge"), BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = "✓ " + T("Проверенный автор", "Verified author"), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("Ok") } };
            DockPanel.SetDock(badge, Dock.Right);
            top.Children.Add(badge);
        }
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = nick, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        names.Children.Add(new TextBlock { Text = Mods(mods.Count) + " · " + string.Join(", ", mods.Select(x => x.Game).Distinct()), FontSize = 12, FontWeight = FontWeights.Light, Foreground = Res("Secondary") });
        top.Children.Add(names);
        body.Children.Add(top);

        var open = _expanded.Contains(nick);
        foreach (var m in mods.Take(open ? 200 : 3))
        {
            var line = new TextBlock { FontSize = 13, FontWeight = FontWeights.Light, Foreground = Res("Text2"), Margin = new Thickness(0, 7, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
            line.Inlines.Add(new System.Windows.Documents.Run((Short.TryGetValue(m.Game, out var sh) ? sh : m.Game) + "  ") { FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Res("GroupHeadText") });
            line.Inlines.Add(new System.Windows.Documents.Run(m.Title));
            if (m.Url.Length > 0) // the mod's own page — a link to a person is built only from Nexus data (memberId), not from the name
            {
                line.Cursor = Cursors.Hand; line.ToolTip = T("Страница мода", "Mod page") + " ↗";
                var url = m.Url;
                line.MouseLeftButtonUp += (_, _) => Services.PlayService.OpenUrl(url);
            }
            body.Children.Add(line);
        }
        var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        var sims = mods.All(x => x.Game.Contains("Sims", StringComparison.OrdinalIgnoreCase));
        if (isVerified && !sims && SupportLinkOk(support)) // GTA/Sims: never; others: only verified
        {
            var b = new Button { Content = "♥ " + T("Поддержать", "Support"), Style = Style("QuietButton"), FontWeight = FontWeights.SemiBold, ToolTip = support }; // iOS style: glass, no pink edge
            b.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(support!) { UseShellExecute = true }); } catch { } };
            DockPanel.SetDock(b, Dock.Right);
            foot.Children.Add(b);
        }
        // "Author's page" only from the uploader's memberId when the author is the uploader; otherwise the mod pages
        if (authorId > 0)
        {
            var page = AsLink(new TextBlock { Text = T("Страница автора ↗", "Author's page ↗"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) });
            var url = "https://www.nexusmods.com/users/" + authorId;
            page.MouseLeftButtonUp += (_, _) => Services.PlayService.OpenUrl(url);
            DockPanel.SetDock(page, Dock.Right);
            foot.Children.Add(page);
        }
        if (mods.Count > 3)
        {
            var all = AsLink(new TextBlock { Text = open ? T("Свернуть", "Show less") : T("Все моды автора ›", "All the author's mods ›"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            all.MouseLeftButtonUp += (_, _) => { if (!_expanded.Remove(nick)) _expanded.Add(nick); FillList(); };
            foot.Children.Add(all);
        }
        else foot.Children.Add(new Border());
        body.Children.Add(foot);
        return new Border { Style = Style("GlassCardSmall"), Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(0, 0, 16, 16), Child = body };
    }

    private string? _code;

    private void FillForm()
    {
        _form.Children.Clear();
        _code ??= "FP-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(2)) + "-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(1));
        TextBlock Text(string t, double size = 13, Brush? color = null, double top = 0) => new() { Text = t, FontSize = size, FontWeight = FontWeights.Light, Foreground = color ?? Res("Text2"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
        TextBox Box(string hint) => new() { Height = 36, FontSize = 13, Margin = new Thickness(0, 8, 0, 0), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = hint, Tag = hint };
        UIElement Step(int n, string t)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            p.Children.Add(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Res("BrandGradient"), Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock { Text = n.ToString(), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = ThemeColors.Res("AuthorStepText"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            p.Children.Add(new TextBlock { Text = t, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            return p;
        }
        _form.Children.Add(new TextBlock { Text = T("Я автор", "I'm the author"), FontSize = 20, FontWeight = FontWeights.SemiBold });
        _form.Children.Add(Text(T("Хочешь кнопку «Поддержать» и отметку «Проверенный автор»? Подтверждение: в два шага.", "Want a support button and the \u201cVerified author\u201d badge? Confirmation takes two steps."), 13, Res("Secondary"), 4));
        _form.Children.Add(Step(1, T("Заполни заявку", "Fill in the application")));
        var profile = Box(T("Ссылка на твой профиль с модами", "Link to your profile with mods"));
        var support = Box(T("Ссылка для поддержки (Boosty, Ko-Fi, Patreon, PayPal)", "Support link (Boosty, Ko-Fi, Patreon, PayPal)"));
        var mail = Box(T("Почта для связи", "Contact e-mail"));
        foreach (var b in new[] { profile, support, mail })
        {
            _form.Children.Add(new TextBlock { Text = (string)b.Tag, FontSize = 12, FontWeight = FontWeights.Light, Foreground = Res("Secondary"), Margin = new Thickness(0, 10, 0, -4) });
            _form.Children.Add(b);
        }
        _form.Children.Add(Step(2, T("Впиши код на своей странице поддержки", "Put the code on your support page")));
        var codeRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var copy = new Button { Content = T("скопировать", "copy"), Height = 28, Padding = new Thickness(10, 0, 10, 0), Style = Style("QuietButton") };
        copy.Click += (_, _) => { try { Clipboard.SetText(_code); copy.Content = T("скопировано", "copied"); } catch { } };
        DockPanel.SetDock(copy, Dock.Right);
        codeRow.Children.Add(copy);
        codeRow.Children.Add(new TextBlock { Text = _code, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Res("Text"), FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center });
        // iOS style: the code sits in a field (black 25 %, white 10 % edge, radius 9), no cyan frame
        _form.Children.Add(new Border { Background = Res("FieldBg"), BorderBrush = Res("FieldEdge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 7, 8, 7), Margin = new Thickness(0, 8, 0, 0), Child = codeRow });
        _form.Children.Add(Text(T("Временно, в описание твоей страницы доната (не на Nexus). Человек сверит: ссылка на донат есть в твоём профиле с модами, а код на странице доната.", "Temporarily, in the description of your donation page (not on Nexus). A person checks that the donation link is in your mods profile and the code is on the donation page."), 11.5, Res("Secondary"), 6));
        // PayPal has no page description for a code — then the check is by a letter
        var paypal = Text(T("У PayPal нет описания страницы для кода. Мы проверим письмом: напиши нам с почты или аккаунта, указанных в твоём профиле с модами, и укажи этот код.", "PayPal has no page description for a code. We check by a letter: write to us from the e-mail or account shown in your mods profile and include this code."), 11.5, Res("Link"), 6);
        paypal.Visibility = Visibility.Collapsed;
        support.TextChanged += (_, _) => paypal.Visibility = support.Text.Contains("paypal", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        _form.Children.Add(paypal);
        // the consent text is visible in full (the switch and the text side by side, the text wraps in the card)
        var agree = new CheckBox { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0) };
        var agreeText = new TextBlock { Text = T("Я автор этих модов и разрешаю показать у моей записи ссылку на поддержку и отметку «Проверенный автор»; почту не показывают. Могу отозвать в любой момент. Налоги и правила моих площадок на мне; FunkyPlay может убрать запись.",
            "I'm the author of these mods and allow showing my support link and the \u201cVerified author\u201d badge on my entry; my e-mail is not shown. I can withdraw any time. Taxes and my platforms' rules are on me; FunkyPlay may remove the entry."), FontSize = 12, FontWeight = FontWeights.Light, Foreground = Res("Text2"), LineHeight = 17, TextWrapping = TextWrapping.Wrap, Cursor = Cursors.Hand };
        agreeText.MouseLeftButtonUp += (_, _) => agree.IsChecked = agree.IsChecked != true;
        var agreeRow = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(agree, Dock.Left);
        agreeRow.Children.Add(agree);
        agreeRow.Children.Add(agreeText);
        _form.Children.Add(agreeRow);
        var policy = AsLink(new TextBlock { Text = T("Политика конфиденциальности ›", "Privacy policy ›"), FontSize = 12.5, Margin = new Thickness(58, 6, 0, 0) });
        policy.MouseLeftButtonUp += (_, _) => { try { Services.PlayService.OpenUrl(SiteLinks.AuthorsPrivacy); } catch { } };
        _form.Children.Add(policy);
        var status = Text("", 12.5, Res("CheckSummaryBadText"), 8); // iOS style: orange for a problem, green once sent, grey while sending
        void Done(bool ok) => status.Foreground = Res(ok ? "Ok" : "CheckSummaryBadText");
        var send = new Button { Content = T("Отправить на проверку", "Send for review"), Margin = new Thickness(0, 14, 0, 0), Style = Style("MainButton"), HorizontalAlignment = HorizontalAlignment.Left };
        send.Click += async (_, _) =>
        {
            Done(false);
            if (!Uri.TryCreate(profile.Text.Trim(), UriKind.Absolute, out _)) { status.Text = T("Вставь ссылку на профиль с модами.", "Paste the link to your mods profile."); return; }
            if (!SupportLinkOk(support.Text.Trim())) { status.Text = T("Ссылка для поддержки: только Boosty, Ko-Fi, Patreon или PayPal, полным адресом https://…", "The support link must be Boosty, Ko-Fi, Patreon or PayPal, a full https://… address."); return; }
            if (!mail.Text.Contains('@')) { status.Text = T("Укажи почту для связи.", "Enter a contact e-mail."); return; }
            if (agree.IsChecked != true) { status.Text = T("Поставь галочку согласия.", "Tick the consent box."); return; }
            status.Text = T("Отправляю…", "Sending…");
            status.Foreground = Res("Secondary");
            try
            {
                await PostAsync("/authors/apply", new JsonObject { ["profile"] = profile.Text.Trim(), ["support"] = support.Text.Trim(), ["email"] = mail.Text.Trim(), ["code"] = _code, ["agree"] = true });
                status.Text = T("Заявка отправлена. После проверки твой ник появится в списке.", "Sent. Your name appears in the list after the check.");
                Done(true);
                Services.AppLog.Write("authors: application sent");
            }
            catch (Exception ex) { status.Text = ex.Message; Done(false); }
        };
        _form.Children.Add(send);
        _form.Children.Add(status);
        _form.Children.Add(Text(T("Код сверяет человек, после проверки его можно убрать. Добровольная поддержка автора. Деньги получает автор, FunkyPlay в этом не участвует и ничего не получает. Участие автора не означает одобрения сборок.",
            "A person checks the code; you can remove it after the check. Voluntary support of the author. The author gets the money; FunkyPlay takes no part and gets nothing. An author's entry doesn't mean they endorse the modlists."), 11.5, Res("Secondary"), 12));
    }
}
