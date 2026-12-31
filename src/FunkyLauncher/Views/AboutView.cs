// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// Funky (17): "About" inside the launcher — the same text as the site page (we "can" with edits,
/// «Страница «О проекте» — RU и EN.md»), our r2_about layout. The donation block stays hidden until Funky's
/// command. Not in the Nexus version.
/// </summary>
public sealed class AboutView : UserControl
{
    private readonly MainWindow _main;
    private bool _more, _terms;

    /// <summary>Quest 2: the sites of each modlist from the catalog ("sites"), in the home order; until the
    /// online catalog has them — the PlayGround pages (Russian only).</summary>
    internal static (string Name, string Url)[] Rates
    {
        get
        {
            string[] order = { "starfield", "fallout4", "neon-nights", "neon-nights-251", "gta5" };
            var list = Catalog.Items.OrderBy(m => Array.IndexOf(order, m.Id) is var i && i < 0 ? 99 : i)
                .SelectMany(m => m.Sites.Where(s => s.Url.StartsWith("https://") && (s.Lang.Length == 0 || s.Lang == Loc.Lang))
                    .Select(s => (GameOf(m) + " · " + s.Name, s.Url))).ToArray();
            return list.Length > 0 ? list : Fallback;
        }
    }

    private static string GameOf(Modlist m)
    {
        var tag = m.Tag.ToString();
        var game = tag.IndexOf(" · ", StringComparison.Ordinal) is var gi && gi > 0 ? tag[..gi] : m.Game;
        return game.StartsWith("Grand Theft Auto V", StringComparison.Ordinal) ? "GTA V" : game;
    }

    private static (string Name, string Url)[] Fallback => new (string Lang, string Name, string Url)[]
    {
        ("ru", "Starfield · PlayGround", "https://www.playground.ru/starfield/file/starfield_nova_nights_sborka_iz_380_modov-1891781"),
        ("ru", "Starfield · VGTimes", "https://vgtimes.ru/games/starfield/files/100738-nova-nights-sborka-modov-dlja-starfield.html"),
        ("", "Starfield · ModDB", "https://www.moddb.com/mods/nova-nights"),
        ("ru", "Fallout 4 · PlayGround", "https://www.playground.ru/fallout_4/file/fallout_4_sborka_modov_atomic_nights_v_stile_vanilla-1891780"),
        ("ru", "Fallout 4 · VGTimes", "https://vgtimes.ru/games/fallout-4/files/100739-atomic-nights-sborka-modov-vanilla-dlja.html"),
        ("", "Fallout 4 · ModDB", "https://www.moddb.com/mods/atomic-nights"),
        ("ru", "Cyberpunk 2077 · PlayGround", "https://www.playground.ru/cyberpunk_2077/file/cyberpunk_2077_bolshaya_sborka_iz_400_modov_neon_nights_0_1_3-1891778"),
        ("ru", "Cyberpunk 2077 · VGTimes", "https://vgtimes.ru/games/cyberpunk-2077/files/100664-neon-nights-sborka-modov-dlja-cyberpunk.html"),
        ("", "Cyberpunk 2077 · ModDB", "https://www.moddb.com/mods/neon-nights"),
    }.Where(x => x.Lang.Length == 0 || x.Lang == Loc.Lang).Select(x => (x.Name, x.Url)).ToArray();

    /// <summary>Quest "Help the project": the QR codes.
    /// Not in the Nexus version.</summary>
    public static bool SupportOn => !AppConfig.NexusEdition;

    /// <summary>Quest 3: the bot in its "for the video" mode — empty until the bots' chat switches the intake on (then the button shows).</summary>
    public const string ClipUrl = "https://t.me/FunkyLauncherBot?start=clip";
    /// <summary>the clip intake goes through the Telegram bot, so the English launcher has none.</summary>
    public static bool ClipsOn => ClipUrl.Length > 0 && Loc.Lang != "en"; // the bots 01.12: the intake is on

    public AboutView(MainWindow main)
    {
        _main = main;
        Loc.Changed += Refresh;
    }

    private static bool En => Loc.Lang == "en";
    private static string T(string ru, string en) => En ? en : ru;
    private Brush Res(string key) => (Brush)FindResource(key);
    private Style St(string key) => (Style)FindResource(key);

    // iOS style: group heads in small capitals (GroupHead), body text 13/300, plain glass cards, links #9FE9FF
    private TextBlock Kicker(string text) => new() { Text = text.ToUpperInvariant(), Style = St("GroupHead"), Margin = new Thickness(0, 0, 0, 10) };
    private TextBlock Para(string text, double top = 8) => new() { Text = text, Style = St("BodyText"), LineHeight = 20, Margin = new Thickness(0, top, 0, 0) };
    private Border Card(UIElement child, Thickness? margin = null) =>
        new() { Style = St("GlassCard"), Margin = margin ?? new Thickness(0, 0, 0, 16), Child = child };

    private TextBlock Link(string text, Action click)
    {
        var t = new TextBlock { Text = text, FontSize = 13, Cursor = Cursors.Hand, Margin = new Thickness(0, 12, 0, 0) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Link"); // the theme's link colour (Looks)
        t.MouseLeftButtonUp += (_, _) => click();
        return t;
    }

    public void Refresh()
    {
        var root = new StackPanel { Margin = new Thickness(6, 18, 26, 26) };
        root.Children.Add(new TextBlock { Text = T("Кто за этим стоит", "Who's behind this"), FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 37, Margin = new Thickness(6, 0, 0, 0) }); // aligned with Settings
        root.Children.Add(new TextBlock { Text = T("Проект делает один человек. Поэтому честно: стабильность это долго.", "One person makes this project. So, honestly: stability takes time."), FontSize = 13, FontWeight = FontWeights.Light, Foreground = Res("Secondary"), Margin = new Thickness(6, 2, 0, 18) });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Level 1 · Character sheet
        var sheet = new StackPanel();
        sheet.Children.Add(Kicker(T("Уровень 1 · Досье персонажа", "Level 1 · Character sheet")));
        var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        who.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/icon.png")), Width = 64, Height = 64, Margin = new Thickness(0, 0, 14, 0) });
        var whoText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        whoText.Children.Add(new TextBlock { Text = "Funky", FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 24, FontWeight = FontWeights.SemiBold });
        whoText.Children.Add(new TextBlock { Text = T("сборщик модов", "modlist builder"), FontSize = 13, FontWeight = FontWeights.Light, Foreground = Res("Secondary") });
        who.Children.Add(whoText);
        sheet.Children.Add(who);
        foreach (var (k, v) in new[]
        {
            (T("Отряд", "Party"), T("соло, в помощниках нейросети и бот поддержки", "solo, with AI tools and a support bot as helpers")),
            (T("Локации", "Locations"), "Starfield · Fallout\u00A04 · Cyberpunk\u00A02077 · GTA\u00A0V"), // the home order
            (T("Главный квест", "Main quest"), T("чтобы моды ставились без мучений и игра не падала", "mods that install without pain and a game that doesn't crash")),
            (T("Цена", "Price"), T("лаунчер и сборки бесплатные", "the launcher and the modlists are free")),
        })
        {
            var row = new DockPanel();
            row.Children.Add(new TextBlock { Text = k, FontSize = 13, FontWeight = FontWeights.Light, Foreground = Res("Secondary"), Width = 110 });
            row.Children.Add(new TextBlock { Text = v, FontSize = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right });
            sheet.Children.Add(new Border { BorderBrush = Res("LineSoft"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 11, 0, 11), Child = row });
            if (k == T("Локации", "Locations")) // (28): what comes next, and a way to have a say
            {
                var soon = new StackPanel { Margin = new Thickness(110, -4, 0, 10), HorizontalAlignment = HorizontalAlignment.Right };
                // "this game is next" — Witcher 3 is the next one, the vote is about the game after it.
                // Only "coming", no dates or details.
                soon.Children.Add(new TextBlock { Text = T("Скоро: The Witcher\u00A03", "Coming: The Witcher\u00A03"), FontSize = 13, Foreground = Res("Text2"), HorizontalAlignment = HorizontalAlignment.Right });
                var vote = Link(T("Голосуй, какую игру делаем следующей\u00A0→", "Vote for the next game\u00A0→"), () => _main.ShowToolPage("vote"));
                vote.Margin = new Thickness(0, 4, 0, 0); vote.HorizontalAlignment = HorizontalAlignment.Right;
                soon.Children.Add(vote);
                sheet.Children.Add(soon);
            }
        }
        var left = Card(sheet);
        left.VerticalAlignment = VerticalAlignment.Stretch; // both top cards the same height
        grid.Children.Add(left);

        var right = new Grid();
        // Level 2 · What this is (+ Level 3 behind "Read more")
        var what = new StackPanel();
        what.Children.Add(Kicker(T("Уровень 2 · Что это такое", "Level 2 · What this is")));
        what.Children.Add(new TextBlock { Text = T("Привет! Я Funky", "Hi! I'm Funky"), FontSize = 17, FontWeight = FontWeights.SemiBold });
        what.Children.Add(Para(T("FunkyPlay это бесплатный Funky Launcher и сборки модов. Знакомая история: игра пройдена, хочется нового, а вечер уходит на инструкции и «мод для мода». Чтобы убрать эту волокиту, и нужен лаунчер: скачать, установить, играть.",
            "FunkyPlay is the free Funky Launcher and modlists. You know the story: the game is finished, you want something new, and the whole evening goes into guides and \"a mod for a mod\". The launcher is there to cut that hassle: download, install, play.")));
        what.Children.Add(Para(T("Моды делают их авторы: им спасибо. Моя работа: собрать моды вместе, подружить между собой и проверить в игре.",
            "Mods are made by their authors. Thanks to them. My job is to put the mods together, make them get along and test them in the game.")));
        if (_more)
        {
            what.Children.Add(Para(T("Всё это делается в одиночку, поэтому на стабильность уходит много времени: поставить, проверить, найти, что падает, поправить и проверить снова. Нейросети помогают с роликами (голос и музыка), текстами и кодом: так больше времени остаётся на сборки.",
                "I do all of this alone, so stability takes a lot of time: install, test, find what crashes, fix it and test again. AI helps with the videos (voice and music), texts and code, which leaves more time for the modlists.")));
            what.Children.Add(new TextBlock { Text = T("Уровень 3 · Каждый день", "Level 3 · Every day").ToUpperInvariant(), Style = St("GroupHead"), Margin = new Thickness(0, 16, 0, 0) });
            foreach (var line in new[]
            {
                T("Работаю над сборками и лаунчером: чиню вылеты, обновляю моды, добавляю новое.", "I work on the modlists and the launcher: fixing crashes, updating mods, adding new things."),
                T("Разбираю каждое обращение и стараюсь помочь. Если причина в сборке или лаунчере, стараюсь исправить это в обновлении.", "I look into every request and try to help. If the cause is in a modlist or the launcher, I try to fix it in an update."),
                T("На частые вопросы в боте может отвечать ИИ-помощник, остальное разбираю по очереди.", "Common questions in the bot may be answered by an AI assistant; I get to the rest in turn."),
            }) what.Children.Add(Para("•  " + line, 6));
        }
        what.Children.Add(Link(_more ? T("Свернуть ▴", "Show less ▴") : T("Читать дальше ▾", "Read more ▾"), () => { _more = !_more; Refresh(); }));
        var whatCard = Card(what);
        whatCard.Margin = new Thickness(0, 0, 0, 16);
        right.Children.Add(whatCard);

        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        root.Children.Add(grid);

        // Side quests: three cards in a row, no "Feedback"
        root.Children.Add(new TextBlock { Text = T("Побочные квесты: как помочь проекту", "Side quests: how to help the project"), FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.SemiBold, FontSize = 22, Margin = new Thickness(0, 14, 0, 14) });
        // no "None of these cost money." line under the heading
        var qs = new System.Windows.Controls.Primitives.UniformGrid { Columns = (ClipsOn ? 3 : 2), Margin = new Thickness(0, 0, -16, 0) };
        Border Quest(int n, string title, string text, UIElement? extra)
        {
            var dock = new DockPanel();
            var head = new StackPanel();
            head.Children.Add(Kicker(T("Квест ", "Quest ") + n));
            head.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            head.Children.Add(new TextBlock { Text = text, Style = St("BodyText"), LineHeight = 20, Margin = new Thickness(0, 8, 0, 14) });
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head);
            if (extra is FrameworkElement fe) { fe.VerticalAlignment = VerticalAlignment.Bottom; dock.Children.Add(fe); }
            var card = Card(dock, new Thickness(0, 0, 16, 16));
            card.Padding = new Thickness(20, 18, 20, 18);
            return card;
        }
        qs.Children.Add(Quest(1, T("Подпишись", "Follow"), T("Лаунчер делает один человек. Каждая подписка: знак, что это кому-то нужно, и повод делать дальше.", "The launcher is made by one person. Every follow shows it matters, and keeps it going."), BrandIcons.Follow()));
        Button? page = null;
        if (Rates.Length > 0)
        {
            page = new Button { Content = T("Страница сборки ↗", "Modlist page ↗"), Style = St("SecondaryButton"), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left };
            var menu = new ContextMenu { PlacementTarget = page, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var (name, url) in Rates)
            {
                var u = url;
                var mi = new MenuItem { Header = name };
                mi.Click += (_, _) => PlayService.OpenUrl(u);
                menu.Items.Add(mi);
            }
            page.Click += (_, _) => menu.IsOpen = true;
        }
        qs.Children.Add(Quest(2, T("Оцени сборку там, где скачал", "Rate the modlist where you got it"),
            T("Оценка и пара слов на странице сборки помогают другим игрокам её найти.", "A rating and a few words on the modlist's page help other players find it."), page));
        if (ClipsOn) // only while the bot takes clips (the bots' switch)
        {
            var clip = new StackPanel();
            var send = new Button { Content = T("Отправить клип", "Send a clip"), Style = St("MainButton"), HorizontalAlignment = HorizontalAlignment.Left }; // the one theme pill of the page
            send.Click += (_, _) => { if (Application.Current.MainWindow is MainWindow mw) ClipConsentWindow.Open(mw); };
            clip.Children.Add(send);
            var small = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.Light, Foreground = Res("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
            small.Inlines.Add(new System.Windows.Documents.Run(T("Только своя запись, и тебе есть 18 лет. Перед отправкой поставишь галочку согласия. Подробно в ", "Your own recording only, and you are 18 or older. Before sending you tick the consent box. Details in the ")));
            var terms = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(T("«Условия»", "Terms"))) { TextDecorations = null };
            terms.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Link");
            terms.Click += (_, _) => { _terms = !_terms; Refresh(); };
            small.Inlines.Add(terms);
            small.Inlines.Add(new System.Windows.Documents.Run("."));
            clip.Children.Add(small);
            qs.Children.Add(Quest(3, T("Поделись моментом", "Share a moment"), T("Красивый кадр или смешной случай из игры? Пришли клип или снимок: он может попасть в мой ролик.", "A beautiful shot or a funny moment from the game? Send a clip or a screenshot: it may end up in my video."), clip));
        }
        root.Children.Add(qs);
        if (SupportOn) // a card of its own under the quests, the codes at once
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // the codes on the left, the words next to them
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var words = new StackPanel { MaxWidth = 440, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(32, 0, 0, 0) };
            words.Children.Add(Kicker(T("Квест ", "Quest ") + (ClipsOn ? 4 : 3)));
            words.Children.Add(SupportCodes.Words());
            var codes = SupportCodes.Row();
            line.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            line.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            void Place() // a small window has no room next to three codes: the words go above them
            {
                var above = line.ActualWidth > 0 && line.ActualWidth - codes.ActualWidth < 32 + 280;
                Grid.SetRow(codes, above ? 1 : 0);
                Grid.SetColumn(words, above ? 0 : 1);
                Grid.SetColumnSpan(words, above ? 2 : 1);
                Grid.SetColumnSpan(codes, above ? 2 : 1);
                words.Margin = above ? new Thickness(0, 0, 0, 19) : new Thickness(32, 0, 0, 0);
            }
            Place();
            line.SizeChanged += (_, _) => Place();
            line.Children.Add(words);
            line.Children.Add(codes);
            var card = Card(line);
            card.Padding = new Thickness(20, 18, 20, 18);
            root.Children.Add(card);
        }
        if (_terms && ClipsOn) // the conditions, word for word
            root.Children.Add(Card(new StackPanel { Children = {
                Kicker(T("Квест 3 · Условия", "Quest 3 · Terms")),
                Para(T("Есть красивый кадр или смешной случай из игры? Пришли клип или снимок в @FunkyLauncherBot с подписью «в ролик». Бот сначала покажет условия: пока ты не нажмёшь «Согласен(на)», файл не сохраняется и не используется. Хочешь, чтобы тебя подписали, добавь в подпись «ник: …». Понравившийся клип может попасть в мой ролик или пост.",
                    "Got a beautiful shot or a funny moment from the game? Send a clip or a screenshot to @FunkyLauncherBot captioned \"for the video\". The bot shows the terms first: until you press \"I agree\", the file is not saved or used. Want to be credited? Add \"nick: …\" to the caption. A clip I like may end up in my video or post."), 0),
                Para(T("Условия коротко: запись твоя и тебе есть 18 лет; ты бесплатно разрешаешь FunkyPlay показывать её в своих роликах и постах (YouTube, Telegram и другие наши страницы), обрезать и монтировать, даже если ролик приносит доход. Без личных данных, чужих ников и голосов, переписок, чужой музыки и 18+. Неотобранный клип удаляется через 90 дней, отобранное и согласие храним, пока используем. Хочешь отозвать: напиши боту «убери мой клип» или на privacy@funkylauncher.com.",
                    "The terms in short: you recorded it yourself and you are 18 or older; you allow FunkyPlay, free of charge, to show it in its videos and posts (YouTube, Telegram and our other pages) and to trim and edit it, even if a video earns money. No personal data, other people's names or voices, chats, third-party music or adult content. A clip we do not select is deleted after 90 days; selected material and your consent are kept while we use them. Want to withdraw? Send the bot \"remove my clip\" or write to privacy@funkylauncher.com.")),
                Link(T("Подробнее: в политике конфиденциальности ›", "Details: privacy policy ›"), () => PlayService.OpenUrl(Loc.Lang == "en" ? "https://funkylauncher.com/legal.html#clips-en" : "https://funkylauncher.com/legal.html#clips")),
            } }));

        root.Children.Add(new TextBlock { Text = T("Спасибо, что пробуешь, пишешь и ждёшь обновления. Увидимся в игре!", "Thanks for trying, writing and waiting for updates. See you in the game!"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 10) });
        root.Children.Add(new TextBlock { Text = T("Неофициальный фанатский проект.", "Unofficial fan project."),
            FontSize = 11.5, FontWeight = FontWeights.Light, Foreground = Res("Secondary"), TextWrapping = TextWrapping.Wrap });

        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }
}
