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
/// Stage 4 (Funky 28.11 via Design, variant B; Legal 27.11 "«Я автор» и «О проекте»"): "Mod authors" — authors who sent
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
        Loc.Changed += () => { _authors = null; _listError = null; Refresh(); }; // Legal 01.12: no Russian line left on the English screen
    }

    private Brush Res(string key) => (Brush)FindResource(key);
    private Style Style(string key) => (Style)FindResource(key);

    public void Refresh()
    {
        var root = new Grid { Margin = new Thickness(6, 22, 26, 26) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var filters = new DockPanel { Margin = new Thickness(0, 14, 0, 0) }; // style v5: the game segment and the search under the title
        var search = new TextBox { Width = 220, Height = 34, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, Text = _query, ToolTip = T("Поиск автора или мода", "Search an author or a mod"), Margin = new Thickness(12, 0, 0, 0) };
        search.KeyUp += (_, _) => { _query = search.Text.Trim(); FillList(); };
        DockPanel.SetDock(search, Dock.Right);
        filters.Children.Add(search);
        var games = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        foreach (var g in new[] { "" }.Concat(Games))
        {
            var on = _game == g;
            var b = new Button { Content = g.Length == 0 ? T("Все игры", "All games") : g, Height = 34, Padding = new Thickness(16, 0, 16, 0), FontSize = 13, Style = Style(on ? "SegmentActive" : "SegmentButton") }; // style v5: a segment
            var game = g;
            b.Click += (_, _) => { _game = game; Refresh(); };
            games.Children.Add(b);
        }
        var seg = new Border { Style = Style("SegmentHost"), Child = games, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        filters.Children.Add(seg);
        var title = new StackPanel();
        title.Children.Add(new TextBlock { Text = T("Авторы модов", "Mod authors"), FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.Bold, FontSize = 44 });
        title.Children.Add(new TextBlock { Text = T("Моды делают их авторы — им спасибо. Здесь авторы, которые сами оставили заявку.", "Mods are made by their authors — thank you. Here are the authors who applied themselves."), FontSize = 14, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        title.Children.Add(filters);
        head.Children.Add(title);
        Grid.SetColumnSpan(head, 3);
        root.Children.Add(head);

        var listScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list };
        Grid.SetRow(listScroll, 1);
        root.Children.Add(listScroll);
        var formCard = new Border { Style = Style("SpecialCardBorder"), Padding = new Thickness(24, 20, 24, 20), VerticalAlignment = VerticalAlignment.Top,
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _form } };
        Grid.SetRow(formCard, 1); Grid.SetColumn(formCard, 2);
        root.Children.Add(formCard);
        Content = root;
        FillList();
        FillForm();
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

    private async Task LoadAsync()
    {
        try { _authors = (await PostAsync("/authors/list", new JsonObject()))["authors"] as JsonArray ?? new JsonArray(); _listError = null; }
        catch (Exception ex) { _listError = ex.Message; Services.AppLog.Write("authors list: " + ex.Message); }
        FillList();
    }

    /// <summary>Only the known donation services, https, no short links (Legal 27.11).</summary>
    public static bool SupportLinkOk(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && SupportHosts.Any(h => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));

    private void FillList()
    {
        _list.Children.Clear();
        if (_authors == null)
        {
            _list.Children.Add(new TextBlock { Text = _listError ?? T("Загружаю…", "Loading…"), FontSize = 13.5, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
            _list.Children.Add(Note());
            return;
        }
        var shown = 0;
        foreach (var a in _authors.OfType<JsonObject>())
        {
            var nick = a["nick"]?.GetValue<string>() ?? "";
            var mods = (a["mods"] as JsonArray)?.OfType<JsonObject>()
                .Where(x => (x["game"]?.GetValue<string>() ?? "") is var g && (g.Contains("Sims", StringComparison.OrdinalIgnoreCase) || Games.Contains(g))) // never GTA
                .Where(x => _game.Length == 0 || x["game"]?.GetValue<string>() == _game).ToList() ?? new();
            if (nick.Length == 0 || mods.Count == 0) continue;
            if (_query.Length > 0 && !nick.Contains(_query, StringComparison.OrdinalIgnoreCase) && !mods.Any(x => (x["title"]?.GetValue<string>() ?? "").Contains(_query, StringComparison.OrdinalIgnoreCase))) continue;
            _list.Children.Add(Card(nick, a["support"]?.GetValue<string>(), a["page"]?.GetValue<string>(), mods));
            shown++;
        }
        if (shown == 0) _list.Children.Add(new TextBlock { Text = T("Пока здесь пусто.", "Nothing here yet."), FontSize = 13.5, Foreground = Res("Muted"), Margin = new Thickness(0, 0, 0, 12) });
        _list.Children.Add(Note());
    }

    private Border Note() => new()
    {
        BorderBrush = Res("Muted"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 14, 20, 14), Opacity = 0.8,
        Child = new TextBlock { Text = T("Вашего ника здесь нет? Список пополняется по заявкам авторов — форма справа.", "Your name isn't here? The list grows by authors' applications — the form on the right."), FontSize = 13, TextWrapping = TextWrapping.Wrap },
    };

    private Border Card(string nick, string? support, string? page, List<JsonObject> mods)
    {
        var grid = new DockPanel();
        var avatar = new Border { Width = 52, Height = 52, CornerRadius = new CornerRadius(26), Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top,
            Background = new LinearGradientBrush(Color.FromRgb(0xFF, 0x3F, 0xD2), Color.FromRgb(0x7A, 0xE8, 0xFF), 45),
            Child = new TextBlock { Text = nick[..1].ToUpperInvariant(), FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        DockPanel.SetDock(avatar, Dock.Left);
        grid.Children.Add(avatar);
        var sims = mods.All(x => (x["game"]?.GetValue<string>() ?? "").Contains("Sims", StringComparison.OrdinalIgnoreCase));
        // Sims: only the author's own page (EA: no donation buttons); otherwise their donation page
        var link = sims ? page : SupportLinkOk(support) ? support : null;
        if (link != null)
        {
            var b = new Button { Content = sims ? T("Страница автора", "Author's page") : "♥ " + T("Поддержать автора", "Support the author"), Height = 38, Padding = new Thickness(18, 0, 18, 0), VerticalAlignment = VerticalAlignment.Top, Style = Style(sims ? "SecondaryButton" : "OutlinePinkButton"), ToolTip = link }; // style v5: the one outlined button
            b.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); } catch { } };
            DockPanel.SetDock(b, Dock.Right);
            grid.Children.Add(b);
        }
        var info = new StackPanel();
        var gamesText = string.Join(", ", mods.Select(x => x["game"]?.GetValue<string>()).Distinct());
        var count = mods.Count;
        info.Children.Add(new TextBlock
        {
            Inlines =
            {
                new System.Windows.Documents.Run(nick) { FontSize = 17, FontWeight = FontWeights.Bold },
                new System.Windows.Documents.Run("   " + T($"{count} {(count == 1 ? "мод" : count < 5 ? "мода" : "модов")}", $"{count} mod{(count == 1 ? "" : "s")}") + " · " + gamesText) { FontSize = 12.5, Foreground = Res("Muted") },
            },
        });
        foreach (var m in mods.Take(8))
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            line.Children.Add(new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 0, 8, 0), Background = new SolidColorBrush(Color.FromArgb(0x30, 0x7A, 0xE8, 0xFF)),
                Child = new TextBlock { Text = m["game"]?.GetValue<string>() ?? "", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Res("Cyan") } });
            line.Children.Add(new TextBlock { Text = (m["title"]?.GetValue<string>() ?? "") + (m["about"]?.GetValue<string>() is { Length: > 0 } ab ? " — " + ab : ""), FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            info.Children.Add(line);
        }
        grid.Children.Add(info);
        return new Border { Style = Style("CardBorder"), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 12), Child = grid };
    }

    private string? _code;

    private void FillForm()
    {
        _form.Children.Clear();
        _code ??= "FP-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(2)) + "-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(1));
        TextBlock Text(string t, double size = 13, Brush? color = null, double top = 0) => new() { Text = t, FontSize = size, Foreground = color ?? Res("Text"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
        TextBox Box(string hint) => new() { Height = 40, FontSize = 13, Margin = new Thickness(0, 8, 0, 0), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = hint, Tag = hint };
        UIElement Step(int n, string t)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            p.Children.Add(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Res("BrandGradient"), Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock { Text = n.ToString(), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            p.Children.Add(new TextBlock { Text = t, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            return p;
        }
        _form.Children.Add(new TextBlock { Text = T("Я автор", "I'm the author"), FontSize = 22, FontWeight = FontWeights.Bold });
        _form.Children.Add(Text(T("Ваш мод есть в сборке? Добавим ваш ник и ссылку для поддержки. Подтверждение — в два шага.", "Is your mod in a modlist? We add your name and a support link. Confirmation takes two steps."), 13, Res("Muted"), 6));
        _form.Children.Add(Step(1, T("Заполните заявку", "Fill in the application")));
        var profile = Box(T("Ссылка на ваш профиль с модами", "Link to your profile with mods"));
        var support = Box(T("Ссылка для поддержки (Boosty, Ko-Fi, Patreon, PayPal)", "Support link (Boosty, Ko-Fi, Patreon, PayPal)"));
        var mail = Box(T("Почта для связи", "Contact e-mail"));
        foreach (var b in new[] { profile, support, mail })
        {
            _form.Children.Add(new TextBlock { Text = (string)b.Tag, FontSize = 12, Foreground = Res("Muted"), Margin = new Thickness(0, 10, 0, -4) });
            _form.Children.Add(b);
        }
        _form.Children.Add(Step(2, T("Впишите код на своей странице поддержки", "Put the code on your support page")));
        var codeRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var copy = new Button { Content = T("скопировать", "copy"), Height = 30, Padding = new Thickness(10, 0, 10, 0), Style = Style("SecondaryButton") };
        copy.Click += (_, _) => { try { Clipboard.SetText(_code); copy.Content = T("скопировано", "copied"); } catch { } };
        DockPanel.SetDock(copy, Dock.Right);
        codeRow.Children.Add(copy);
        codeRow.Children.Add(new TextBlock { Text = _code, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Res("Cyan"), FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center });
        _form.Children.Add(new Border { BorderBrush = Res("Cyan"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 8, 10, 8), Margin = new Thickness(0, 8, 0, 0), Child = codeRow });
        _form.Children.Add(Text(T("Временно, в описание вашей страницы доната (не на Nexus). Человек сверит: ссылка на донат есть в вашем профиле с модами, а код — на странице доната.", "Temporarily, in the description of your donation page (not on Nexus). A person checks that the donation link is in your mods profile and the code is on the donation page."), 11.5, Res("Muted"), 6));
        // Legal 01.12: PayPal has no page description for a code — then the check is by a letter
        var paypal = Text(T("У PayPal нет описания страницы для кода. Мы проверим письмом: напишите нам с почты или аккаунта, указанных в вашем профиле с модами, и укажите этот код.", "PayPal has no page description for a code. We check by a letter: write to us from the e-mail or account shown in your mods profile and include this code."), 11.5, Res("Cyan"), 6);
        paypal.Visibility = Visibility.Collapsed;
        support.TextChanged += (_, _) => paypal.Visibility = support.Text.Contains("paypal", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        _form.Children.Add(paypal);
        // Legal 01.12: the consent text is visible in full (the switch and the text side by side, the text wraps in the card)
        var agree = new CheckBox { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0) };
        var agreeText = new TextBlock { Text = T("Я автор этих модов и разрешаю показать мой ник, ссылку и список моих модов; почту не показывают. Могу отозвать в любой момент. Налоги и правила моих площадок — на мне; FunkyPlay может убрать запись.",
            "I'm the author of these mods and allow showing my name, link and the list of my mods; my e-mail is not shown. I can withdraw any time. Taxes and my platforms' rules are on me; FunkyPlay may remove the entry."), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Cursor = Cursors.Hand };
        agreeText.MouseLeftButtonUp += (_, _) => agree.IsChecked = agree.IsChecked != true;
        var agreeRow = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(agree, Dock.Left);
        agreeRow.Children.Add(agree);
        agreeRow.Children.Add(agreeText);
        _form.Children.Add(agreeRow);
        var policy = new TextBlock { Text = T("Политика конфиденциальности ›", "Privacy policy ›"), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Res("Cyan"), Cursor = Cursors.Hand, Margin = new Thickness(58, 6, 0, 0) };
        policy.MouseLeftButtonUp += (_, _) => { try { Services.PlayService.OpenUrl(SiteLinks.AuthorsPrivacy); } catch { } };
        _form.Children.Add(policy);
        var status = Text("", 12.5, Res("Cyan"), 8);
        var send = new Button { Content = T("Отправить на проверку", "Send for review"), Height = 46, Margin = new Thickness(0, 14, 0, 0), FontSize = 15, Style = Style("MainButton") };
        send.Click += async (_, _) =>
        {
            if (!Uri.TryCreate(profile.Text.Trim(), UriKind.Absolute, out _)) { status.Text = T("Вставьте ссылку на профиль с модами.", "Paste the link to your mods profile."); return; }
            if (!SupportLinkOk(support.Text.Trim())) { status.Text = T("Ссылка для поддержки — только Boosty, Ko-Fi, Patreon или PayPal, полным адресом https://…", "The support link must be Boosty, Ko-Fi, Patreon or PayPal, a full https://… address."); return; }
            if (!mail.Text.Contains('@')) { status.Text = T("Укажите почту для связи.", "Enter a contact e-mail."); return; }
            if (agree.IsChecked != true) { status.Text = T("Поставьте галочку согласия.", "Tick the consent box."); return; }
            status.Text = T("Отправляю…", "Sending…");
            try
            {
                await PostAsync("/authors/apply", new JsonObject { ["profile"] = profile.Text.Trim(), ["support"] = support.Text.Trim(), ["email"] = mail.Text.Trim(), ["code"] = _code, ["agree"] = true });
                status.Text = T("Заявка отправлена. После проверки ваш ник появится в списке.", "Sent. Your name appears in the list after the check.");
                Services.AppLog.Write("authors: application sent");
            }
            catch (Exception ex) { status.Text = ex.Message; }
        };
        _form.Children.Add(send);
        _form.Children.Add(status);
        _form.Children.Add(Text(T("Код сверяет человек, после проверки его можно убрать. Добровольная поддержка автора. Деньги получает автор, FunkyPlay в этом не участвует и ничего не получает. Участие автора не означает одобрения сборок.",
            "A person checks the code; you can remove it after the check. Voluntary support of the author. The author gets the money; FunkyPlay takes no part and gets nothing. An author's entry doesn't mean they endorse the modlists."), 11.5, Res("Muted"), 12));
    }
}
