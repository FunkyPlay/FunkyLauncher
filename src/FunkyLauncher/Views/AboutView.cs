// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// 01.12 Funky (17): "About" inside the launcher — the same text as the site page (Copywriter 27.11, Legal "can" with edits,
/// «Страница «О проекте» — RU и EN (27.11).md»), Design's r2_about layout. The donation block stays hidden until Funky's
/// command. Not in the Nexus version (Legal 27.11).
/// </summary>
public sealed class AboutView : UserControl
{
    private readonly MainWindow _main;
    private bool _more, _terms;

    public AboutView(MainWindow main)
    {
        _main = main;
        Loc.Changed += Refresh;
    }

    private static bool En => Loc.Lang == "en";
    private static string T(string ru, string en) => En ? en : ru;
    private Brush Res(string key) => (Brush)FindResource(key);
    private Style St(string key) => (Style)FindResource(key);

    private TextBlock Kicker(string text) => new() { Text = text.ToUpperInvariant(), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Res("Pink"), Margin = new Thickness(0, 0, 0, 10) };
    private TextBlock Para(string text, double top = 8) => new() { Text = text, FontSize = 14, LineHeight = 22, Foreground = Res("Text2"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
    private Border Card(UIElement child, bool special = false, Thickness? margin = null) =>
        new() { Style = St(special ? "SpecialCardBorder" : "CardBorder"), Padding = new Thickness(24, 20, 24, 20), Margin = margin ?? new Thickness(0, 0, 0, 16), Child = child };

    private TextBlock Link(string text, Action click)
    {
        var t = new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Res("Cyan"), Cursor = Cursors.Hand, Margin = new Thickness(0, 12, 0, 0) };
        t.MouseLeftButtonUp += (_, _) => click();
        return t;
    }

    public void Refresh()
    {
        var root = new StackPanel { Margin = new Thickness(6, 22, 26, 26) };
        root.Children.Add(new TextBlock { Text = T("Кто за этим стоит", "Who's behind this"), FontFamily = (FontFamily)FindResource("TitleFont"), FontWeight = FontWeights.Bold, FontSize = 44 });
        root.Children.Add(new TextBlock { Text = T("Проект делает один человек. Поэтому честно: стабильность — это долго.", "One person makes this project. So, honestly: stability takes time."), FontSize = 14, Foreground = Res("Muted"), Margin = new Thickness(0, 4, 0, 18) });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Level 1 · Character sheet
        var sheet = new StackPanel();
        sheet.Children.Add(Kicker(T("Уровень 1 · Досье персонажа", "Level 1 · Character sheet")));
        var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        who.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/icon.png")), Width = 72, Height = 72, Margin = new Thickness(0, 0, 16, 0) });
        var whoText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        whoText.Children.Add(new TextBlock { Text = "Funky", FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 28, FontWeight = FontWeights.Bold });
        whoText.Children.Add(new TextBlock { Text = T("сборщик модов", "modlist builder"), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Res("Cyan") });
        who.Children.Add(whoText);
        sheet.Children.Add(who);
        foreach (var (k, v) in new[]
        {
            (T("Отряд", "Party"), T("соло, в помощниках — нейросети и бот поддержки", "solo, with AI tools and a support bot as helpers")),
            (T("Локации", "Locations"), "Cyberpunk 2077 · Starfield · Fallout 4"),
            (T("Главный квест", "Main quest"), T("чтобы моды ставились без мучений и игра не падала", "mods that install without pain and a game that doesn't crash")),
            (T("Цена", "Price"), T("лаунчер и сборки бесплатные", "the launcher and the modlists are free")),
        })
        {
            var row = new DockPanel();
            row.Children.Add(new TextBlock { Text = k, FontSize = 13, Foreground = Res("Muted"), Width = 110 });
            row.Children.Add(new TextBlock { Text = v, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right });
            sheet.Children.Add(new Border { BorderBrush = Res("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 11, 0, 11), Child = row });
        }
        var left = Card(sheet, special: true);
        left.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(left);

        var right = new StackPanel();
        // Level 2 · What this is (+ Level 3 behind "Read more")
        var what = new StackPanel();
        what.Children.Add(Kicker(T("Уровень 2 · Что это такое", "Level 2 · What this is")));
        what.Children.Add(new TextBlock { Text = T("Привет! Я Funky", "Hi! I'm Funky"), FontSize = 19, FontWeight = FontWeights.Bold });
        what.Children.Add(Para(T("FunkyPlay — это бесплатный Funky Launcher и сборки модов. Знакомая история: игра пройдена, хочется нового, а вечер уходит на инструкции и «мод для мода». Чтобы убрать эту волокиту, и нужен лаунчер: скачать, установить, играть.",
            "FunkyPlay is the free Funky Launcher and modlists. You know the story: the game is finished, you want something new, and the whole evening goes into guides and \"a mod for a mod\". The launcher is there to cut that hassle: download, install, play.")));
        what.Children.Add(Para(T("Моды делают их авторы — им спасибо. Моя работа — собрать моды вместе, подружить между собой и проверить в игре.",
            "Mods are made by their authors — thanks to them. My job is to put the mods together, make them get along and test them in the game.")));
        if (_more)
        {
            what.Children.Add(Para(T("Всё это делается в одиночку, поэтому на стабильность уходит много времени: поставить, проверить, найти, что падает, поправить и проверить снова. Нейросети помогают с роликами (голос и музыка), текстами и кодом — так больше времени остаётся на сборки.",
                "I do all of this alone, so stability takes a lot of time: install, test, find what crashes, fix it and test again. AI helps with the videos (voice and music), texts and code, which leaves more time for the modlists.")));
            what.Children.Add(new TextBlock { Text = T("Уровень 3 · Каждый день", "Level 3 · Every day").ToUpperInvariant(), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Res("Pink"), Margin = new Thickness(0, 16, 0, 0) });
            foreach (var line in new[]
            {
                T("Работаю над сборками и лаунчером: чиню вылеты, обновляю моды, добавляю новое.", "I work on the modlists and the launcher: fixing crashes, updating mods, adding new things."),
                T("Каждое обращение разбираем и стараемся исправить. Если причина в сборке или лаунчере, исправление выходит в обновлении.", "We look into every report and try to fix it. If the cause is in a modlist or the launcher, the fix comes in an update."),
                T("На частые вопросы помощник в боте отвечает сразу, остальное разбираем по очереди.", "The bot's assistant answers common questions right away; we get to the rest in turn."),
            }) what.Children.Add(Para("•  " + line, 6));
        }
        what.Children.Add(Link(_more ? T("Свернуть ▴", "Show less ▴") : T("Читать дальше ▾", "Read more ▾"), () => { _more = !_more; Refresh(); }));
        right.Children.Add(Card(what));

        // Level 4 · Side quests (no money needed)
        var quests = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -16, 0) };
        Border Quest(int n, string title, string text, Action? click)
        {
            var q = new StackPanel();
            q.Children.Add(Kicker(T("Квест ", "Quest ") + n));
            q.Children.Add(new TextBlock { Text = title, FontSize = 15.5, FontWeight = FontWeights.Bold });
            q.Children.Add(new TextBlock { Text = text, FontSize = 13, LineHeight = 19, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            var c = Card(q, margin: new Thickness(0, 0, 16, 16));
            c.Padding = new Thickness(20, 18, 20, 18);
            if (click != null) { c.Cursor = Cursors.Hand; c.MouseLeftButtonUp += (_, _) => click(); }
            return c;
        }
        quests.Children.Add(Quest(1, T("Подпишись", "Follow"), T("С каждой подпиской проекту легче расти. А ты не пропустишь обновления.", "Every follower helps the project grow. And you won't miss updates."),
            () => PlayService.OpenUrl(AppConfig.Telegram)));
        quests.Children.Add(Quest(2, T("Оставь отзыв", "Leave feedback"), T("Что нравится, что бесит, чего не хватает — по таким сообщениям сборки и становятся лучше.", "What you like, what annoys you, what's missing — messages like these make the modlists better."),
            () => PlayService.OpenSupportChat("", _main.Settings, _main.Selected)));
        quests.Children.Add(Quest(3, T("Поделись моментом", "Share a moment"), T("Пришли клип или снимок в бота с пометкой «в ролик» — он может попасть в наше видео.", "Send a clip or a screenshot to the bot marked \"for the video\" — it may end up in our video."),
            () => { _terms = !_terms; Refresh(); }));
        right.Children.Add(quests);
        if (_terms) // the conditions of Quest 3, word for word (Legal 27.11)
            right.Children.Add(Card(new StackPanel { Children = {
                Kicker(T("Квест 3 · Условия", "Quest 3 · Terms")),
                Para(T("Есть красивый кадр или смешной случай из игры? Пришли клип или снимок в бота с пометкой «в ролик» и напиши, каким ником тебя назвать. Он может попасть в наше видео на YouTube.",
                    "Got a beautiful shot or a funny moment from the game? Send a clip or a screenshot to the bot, mark it \"for the video\" and tell us what nickname to credit. It may end up in our YouTube video."), 0),
                Para(T("Отправляя клип или снимок с этой пометкой, ты подтверждаешь, что это записано тобой лично и тебе есть 18 лет, и бесплатно разрешаешь FunkyPlay показывать это в своих роликах и постах (можно обрезать и монтировать, даже если ролик приносит доход), с твоим ником, если он указан. Без личных данных, чужих ников и голосов, переписок, чужой музыки и 18+. Хочешь отозвать — напиши боту «убери мой клип»: перестанем использовать и уберём из опубликованного, где это возможно.",
                    "By sending a clip or screenshot with this mark you confirm that you recorded it yourself and are 18 or older, and you allow FunkyPlay, free of charge, to show it in its videos and posts (trimming and editing included, even if a video earns money), with your nickname if you gave one. No personal data, other people's names or voices, chats, third-party music or adult content. Changed your mind? Send the bot \"remove my clip\": we will stop using it and take it down from published material where possible.")),
            } }));

        // Level 5 · Feedback
        var fb = new DockPanel();
        var btn = new Button { Content = T("Отзовик", "Feedback"), Style = St("MainButton"), Padding = new Thickness(34, 0, 34, 0), VerticalAlignment = VerticalAlignment.Center };
        btn.Click += (_, _) => PlayService.OpenSupportChat("", _main.Settings, _main.Selected);
        DockPanel.SetDock(btn, Dock.Right);
        fb.Children.Add(btn);
        var fbText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        fbText.Children.Add(Kicker(T("Уровень 5 · Отзовик", "Level 5 · Feedback")));
        fbText.Children.Add(new TextBlock { Text = T("Сломалось, понравилось или есть идея? Жми кнопку.", "Something broke, you liked something, or you have an idea? Hit the button."), FontSize = 15, TextWrapping = TextWrapping.Wrap });
        fbText.Children.Add(new TextBlock { Text = T("Нет Telegram — пиши на support@funkylauncher.com.", "No Telegram? Email support@funkylauncher.com."), FontSize = 12.5, Foreground = Res("Muted"), Margin = new Thickness(0, 6, 0, 0) });
        fb.Children.Add(fbText);
        right.Children.Add(Card(fb));

        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        root.Children.Add(grid);

        root.Children.Add(new TextBlock { Text = T("Спасибо, что пробуешь, пишешь и ждёшь обновления. Увидимся в игре!", "Thanks for trying, writing and waiting for updates. See you in the game!"), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 10) });
        root.Children.Add(new TextBlock { Text = T("Funky Launcher — независимая неофициальная программа, сборки — фанатские. Они не одобрены и не поддерживаются CD PROJEKT RED, Bethesda Game Studios, Bethesda Softworks, ZeniMax Media, Rockstar Games, Take-Two Interactive, Nexus Mods и Wabbajack. Названия игр и товарные знаки принадлежат их владельцам. Моды принадлежат их авторам.",
            "Funky Launcher is an independent, unofficial app; the modlists are fan-made. They are not approved or endorsed by CD PROJEKT RED, Bethesda Game Studios, Bethesda Softworks, ZeniMax Media, Rockstar Games, Take-Two Interactive, Nexus Mods or Wabbajack. All game names and trademarks belong to their owners. Mods belong to their authors."),
            FontSize = 11.5, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap });
        // the donation block (Level 6) is not shown until Funky's command

        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }
}
