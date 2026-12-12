// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// "Send a video" (Legal 08.12, item 11): one button is not enough. Before the bot opens, the player reads the five
/// conditions, picks how to be credited (a nick or no nick) and ticks the box himself (never pre-ticked). The launcher
/// keeps the date, the nick and the version of the text (Settings.ClipConsent) and copies the caption for the bot
/// ("for the video, nick: …"), so the bot gets the nick the player chose. Nothing is sent from here.
/// </summary>
public sealed class ClipConsentWindow : Window
{
    /// <summary>The version of the consent text; change it together with the texts below.</summary>
    public const string TextVersion = "clip-2026-12-08";

    private readonly Settings? _s;
    private readonly CheckBox _agree;
    private readonly TextBox _nick;
    private readonly CheckBox _noNick;
    private readonly Button _send;
    private readonly TextBlock _done;

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);
    private static string T(string ru, string en) => Loc.Lang == "en" ? en : ru;

    internal static (FrameworkElement Body, Brush Bg, double Width) ForShots(bool ticked)
    {
        var w = new ClipConsentWindow(null, null);
        if (ticked) { w._nick.Text = "Funky"; w._agree.IsChecked = true; }
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, w.Background, w.Width);
    }

    public static void Open(MainWindow main) => new ClipConsentWindow(main, main.Settings).ShowDialog();

    private ClipConsentWindow(Window? owner, Settings? s)
    {
        _s = s;
        if (owner != null) Owner = owner;
        Title = T("Прислать видео", "Send a video");
        Width = 620;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = R("Bg");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var root = new StackPanel { Margin = new Thickness(28, 24, 28, 22) };
        root.Children.Add(new TextBlock { Text = T("Прислать видео", "Send a video"), FontSize = 22, FontWeight = FontWeights.Bold });
        root.Children.Add(new TextBlock
        {
            Text = T("Клип уходит через нашего бота в Telegram: пришли его файлом с подписью «в ролик». Сначала прочитай условия и поставь галочку.",
                     "The clip goes through our Telegram bot: send it as a file captioned \"for the video\". First read the terms and tick the box."),
            FontSize = 13.5, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14),
        });

        var points = new[]
        {
            // 08.12: the words of Legal for 0.1.29, word for word ("Прислать видео и О проекте - тексты согласия для 0.1.29")
            T("Это моя запись. В ней нет чужих голосов и ников, переписок, личных данных и 18+.",
              "I recorded it myself. It has no other people's voices or nicknames, no chats, no personal data and no 18+ content."),
            T("Разрешаю FunkyPlay бесплатно показывать, обрезать и монтировать её в своих роликах и постах (YouTube, Telegram и другие наши страницы), даже если ролик приносит доход.",
              "I allow FunkyPlay, free of charge, to show, trim and edit it in its videos and posts (YouTube, Telegram and our other pages), even if the video earns money."),
            T("Подпишите меня ником, который я укажу ниже, или не подписывайте.",
              "Credit me by the nickname I write below, or do not credit me."),
            T("Неотобранный клип удаляется через 90 дней. Отобранное и согласие храним, пока используем.",
              "A clip that is not selected is deleted after 90 days. Selected clips and the consent are kept while we use them."),
            T("Передумаю: напишу боту «убери мой клип» или на privacy@funkylauncher.com.",
              "If I change my mind, I send the bot \"remove my clip\" or write to privacy@funkylauncher.com."),
            T("Мне есть 18 лет.", "I am 18 or older."),
        };
        var list = new StackPanel();
        for (var i = 0; i < points.Length; i++)
            list.Children.Add(new TextBlock { Text = $"{i + 1}. {points[i]}", FontSize = 14, LineHeight = 21, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        root.Children.Add(new Border { Background = R("Card"), CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 14, 18, 10), Child = list });

        root.Children.Add(new TextBlock
        {
            Text = T("Лучше без чужой музыки: такие ролики площадки блокируют.",
                     "Better without third-party music: platforms block such videos."),
            FontSize = 12.5, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
        });

        root.Children.Add(new TextBlock { Text = T("Ник для подписи", "Nickname for credit"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 6) });
        var nickRow = new StackPanel { Orientation = Orientation.Horizontal };
        _nick = new TextBox { Width = 260, Height = 34, FontSize = 14, MaxLength = 24, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0) };
        _noNick = new CheckBox { Content = T("Без ника", "No nickname"), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = ThemeColors.Res("CodeWindowText") };
        _noNick.Checked += (_, _) => { _nick.IsEnabled = false; Update(); };
        _noNick.Unchecked += (_, _) => { _nick.IsEnabled = true; Update(); };
        _nick.TextChanged += (_, _) => Update();
        nickRow.Children.Add(_nick);
        nickRow.Children.Add(_noNick);
        root.Children.Add(nickRow);

        _agree = new CheckBox
        {
            Content = new TextBlock { Text = T("Я прочитал(а) условия и согласен(на) с ними", "I have read the terms and agree to them"), TextWrapping = TextWrapping.Wrap, FontSize = 14 },
            Margin = new Thickness(0, 18, 0, 0), Foreground = ThemeColors.Res("CodeWindowText"), IsChecked = false,
        };
        _agree.Checked += (_, _) => Update();
        _agree.Unchecked += (_, _) => Update();
        root.Children.Add(_agree);

        var buttons = new WrapPanel { Margin = new Thickness(0, 20, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = T("Отмена", "Cancel"), Style = (Style)Application.Current.FindResource("SecondaryButton"), Height = 42, Padding = new Thickness(20, 0, 20, 0), Margin = new Thickness(10, 0, 0, 0) };
        cancel.Click += (_, _) => Close();
        _send = new Button { Content = T("Открыть бота", "Open the bot"), Style = (Style)Application.Current.FindResource("PrimaryButton"), Height = 42, Padding = new Thickness(24, 0, 24, 0), Margin = new Thickness(10, 0, 0, 0), IsEnabled = false };
        _send.Click += (_, _) => Send();
        buttons.Children.Add(cancel);
        buttons.Children.Add(_send);
        root.Children.Add(buttons);
        _done = new TextBlock { FontSize = 13, Foreground = R("Cyan"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
        root.Children.Add(_done);

        Content = root;
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
    }

    private string Nick => _noNick.IsChecked == true ? "" : _nick.Text.Trim();

    private void Update() =>
        _send.IsEnabled = _agree.IsChecked == true && (_noNick.IsChecked == true || Nick.Length > 0);

    private void Send()
    {
        var nick = Nick;
        if (_s != null)
        {
            _s.ClipConsent = new ClipConsentRecord { At = DateTime.Now, Nick = nick, Version = TextVersion };
            _s.Save();
        }
        var caption = nick.Length > 0 ? T($"в ролик, ник: {nick}", $"for the video, nick: {nick}") : T("в ролик, без ника", "for the video, no nick");
        try { Clipboard.SetText(caption); } catch { /* the clipboard is busy: the text below still says what to write */ }
        _done.Text = T($"Подпись скопирована: «{caption}». Вставь её к клипу в боте.", $"Caption copied: \"{caption}\". Paste it with your clip in the bot.");
        _done.Visibility = Visibility.Visible;
        PlayService.OpenUrlOrCopy(AboutView.ClipUrl);
    }
}

/// <summary>What the player agreed to for "Send a video": when, the nick (empty = no nick) and the text version.</summary>
public sealed class ClipConsentRecord
{
    public DateTime At { get; set; }
    public string Nick { get; set; } = "";
    public string Version { get; set; } = "";
}
