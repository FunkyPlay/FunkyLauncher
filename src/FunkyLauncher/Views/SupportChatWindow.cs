// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FunkyLauncher.Core;
using FunkyLauncher.Services;
using Microsoft.Win32;

namespace FunkyLauncher.Views;

/// <summary>
/// "Chat with support" inside the launcher: the conversation, a text box, "Attach" (screenshot or error report),
/// "Send". New answers are fetched every 20 s while the window is open. One window at a time.
/// </summary>
public sealed class SupportChatWindow : Window
{
    private static SupportChatWindow? _open;
    private readonly StackPanel _list = new();
    // the conversation is not a field; while empty, one grey line in the middle (the only input is below)
    private readonly TextBlock _empty = new() { FontSize = 13, FontWeight = FontWeights.Light, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30, 0, 30, 0), IsHitTestVisible = false };
    private readonly ScrollViewer _scroll;
    private readonly TextBox _box;
    private readonly TextBlock _status;
    /// <summary>For the shots: put a text into the status line under the chat (the send errors: orange).</summary>
    internal void ShowStatusForShots(string text) => Say(text, Tone.Bad);
    private Action? _openData;
    /// <summary>Shots: the folded "What data we receive" block opened.</summary>
    internal void OpenDataForShots() => _openData?.Invoke();

    /// <summary>iOS style: the line under the chat is green when done, orange for a problem, grey while working.</summary>
    private enum Tone { Info, Ok, Bad }
    private void Say(string text, Tone tone)
    {
        _status.Text = text;
        _status.Foreground = R(tone switch { Tone.Ok => "Ok", Tone.Bad => "CheckSummaryBadText", _ => "Secondary" });
    }
    private readonly TextBlock _attachText;
    private readonly TextBlock _reportNotice;

    private void ShowReportNotice()
    {
        _reportNotice.Visibility = _attach.Any(ReportPreview.IsReport) ? Visibility.Visible : Visibility.Collapsed;
        _textNotice.Visibility = _attach.Any(IsText) ? Visibility.Visible : Visibility.Collapsed;
    }
    /// <summary>a .txt or .log is attached: what may be in it, before "Send".</summary>
    private readonly TextBlock _textNotice = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button _send;
    private readonly string _label;
    // (support #473): several files — a log added by the player no longer replaces the error report
    private readonly List<string> _attach = new();
    private const int MaxFiles = 5;
    // 0.1.18: every 90 s, not 20: the server counts these checks in the same per-IP limit as sending
    // (60 an hour) — with the chat open every 20 s (180 an hour) any message got 429. Support answers within 2 hours.
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(90) };

    /// <summary>Opens (or brings forward) the chat; <paramref name="draft"/> and <paramref name="attach"/> prefill a new message.</summary>
    public static void Open(Window? owner, Settings s, Modlist m, string draft = "", string? attach = null)
    {
        if (_open == null) { _open = new SupportChatWindow(SupportChat.Label(s, m)); LiveWindow.Attach(_open, owner); _open.Show(); } // over the whole launcher (LiveWindow)
        else { _open.Activate(); if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal; }
        if (draft.Length > 0 && _open._box.Text.Length == 0) _open._box.Text = draft;
        if (attach != null) _open.SetAttach(attach);
    }

    /// <summary>the chat is open and an error report is attached to the message, not sent yet.</summary>
    internal static bool HasReport => _open != null && _open._attach.Any(ReportPreview.IsReport);

    /// <summary>--shots: the open chat window.</summary>
    internal static Window? Current => _open;

    private Brush R(string key) => (Brush)Application.Current.FindResource(key);

    private SupportChatWindow(string label)
    {
        _label = label;
        Title = Loc.T("chat.title");
        Width = 560; Height = 680; MinWidth = 420; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "WindowBackdrop"); Foreground = R("Text"); // iOS style: the window gradient (Looks: the theme's)
        if (Application.Current.TryFindResource("UiFont") is FontFamily f) FontFamily = f;

        var root = new DockPanel { Margin = new Thickness(18) };
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        head.Children.Add(new TextBlock { Text = Loc.T("chat.title"), FontSize = 20, FontWeight = FontWeights.SemiBold });
        // («много воды… убрать вниз и галочкой развернуть»), we + we: one short grey line on top with the
        // privacy link; the full paragraph, the installation ID and "Delete my data" below, folded
        var shortLine = new TextBlock { FontSize = 12, FontWeight = FontWeights.Light, LineHeight = 17, Foreground = R("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        shortLine.Inlines.Add(new System.Windows.Documents.Run(Loc.T("chat.notice.short") + " "));
        var privacy = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("chat.privacy") + " ›")) { TextDecorations = null };
        privacy.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Link");
        privacy.Click += (_, _) => PlayService.OpenUrl(AppConfig.PrivacyUrl);
        shortLine.Inlines.Add(privacy);
        head.Children.Add(shortLine);
        var dataPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        dataPanel.Children.Add(new TextBlock { Text = Loc.T("chat.notice"), FontSize = 12, FontWeight = FontWeights.Light, LineHeight = 17, Foreground = R("Secondary"), TextWrapping = TextWrapping.Wrap });
        var idRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var del = new Button { Content = Loc.T("chat.delete"), Height = 28, Padding = new Thickness(11, 0, 11, 0), Style = (Style)Application.Current.FindResource("QuietButton") };
        del.Click += async (_, _) =>
        {
            if (LiveWindow.OwnDialog(this, () => Dialog.Show(this, Loc.T("chat.delete.confirm"), Loc.T("chat.delete"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)) != MessageBoxResult.Yes) return;
            try { await SupportChat.DeleteAsync(CancellationToken.None); _list.Children.Clear(); _empty.Visibility = Visibility.Visible; Say(Loc.T("chat.delete.done"), Tone.Ok); }
            catch (Exception ex) { Say(ex.Message, Tone.Bad); }
        };
        DockPanel.SetDock(del, Dock.Right);
        idRow.Children.Add(del);
        idRow.Children.Add(new TextBlock { Text = Loc.F("chat.id", SupportChat.InstallId), FontSize = 12, FontWeight = FontWeights.Light, Foreground = R("Secondary"), VerticalAlignment = VerticalAlignment.Center });
        dataPanel.Children.Add(idRow);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        _box = new TextBox
        {
            // iOS style: the app's field (black 25 %, white 10 % edge, radius 9), several lines from the top
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, MinHeight = 70, MaxHeight = 160, MaxLength = 4000,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10, 8, 10, 8), FontSize = 13.5,
        };
        // we +: under the feed the field looked like a second empty black box. A glass field (as the cards)
        // and a grey hint inside that goes away once the player types, as the searches in Authors and Game deals
        _box.SetResourceReference(BackgroundProperty, "GlassFill");
        _box.SetResourceReference(BorderBrushProperty, "GlassBorder");
        var boxHint = new TextBlock { Text = Services.Build.Ui.T("Напиши вопрос или что не работает…", "Ask a question or tell me what's not working…"), FontSize = 13.5, Foreground = R("Secondary"),
            IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(13, 9, 0, 0) };
        _box.TextChanged += (_, _) => boxHint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var boxHost = new Grid();
        boxHost.Children.Add(_box);
        boxHost.Children.Add(boxHint);
        bottom.Children.Add(boxHost);
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        _send = new Button { Content = Loc.T("chat.send"), MinWidth = 120, Style = (Style)Application.Current.FindResource("MainButton") }; // the one theme pill
        _send.Click += async (_, _) => await SendAsync();
        DockPanel.SetDock(_send, Dock.Right);
        row.Children.Add(_send);
        var attach = new Button { Content = Loc.T("chat.attach"), FontSize = 13, Margin = new Thickness(0, 0, 10, 0), Style = (Style)Application.Current.FindResource("SecondaryButton") };
        attach.Click += (_, _) =>
        {
            try
            {
                var dlg = new OpenFileDialog { Filter = Loc.T("chat.attach.filter") };
                if (LiveWindow.OwnDialog(this, () => dlg.ShowDialog(this)) == true) SetAttach(dlg.FileName);
            }
            catch (Exception ex) { AppLog.Write("support chat: file dialog failed: " + ex.Message); Say(Loc.F("chat.err.file", FunkyLauncher.Core.PlayerError.Reason(ex)), Tone.Bad); }
        };
        DockPanel.SetDock(attach, Dock.Left);
        row.Children.Add(attach);
        _attachText = new TextBlock { FontSize = 12, FontWeight = FontWeights.Light, Foreground = R("Text2"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        _attachText.Cursor = System.Windows.Input.Cursors.Hand;
        _attachText.ToolTip = Loc.T("chat.attach.clear");
        _attachText.MouseLeftButtonUp += (_, _) => { _attach.Clear(); _attachText.Text = ""; ShowReportNotice(); };
        row.Children.Add(_attachText);
        bottom.Children.Add(row);
        // an error report is attached: one line of what goes with it, "View" opens its summary
        _reportNotice = ReportPreview.Notice(() => _attach.Where(ReportPreview.IsReport).Select(ReportPreview.SummaryOf).FirstOrDefault(x => x != null), this,
            () => _attach.FirstOrDefault(ReportPreview.IsReport)); // the logs too can be read before "Send"
        _reportNotice.Visibility = Visibility.Collapsed;
        bottom.Children.Add(_reportNotice);
        _textNotice.Text = Loc.T("chat.text.notice");
        _textNotice.SetResourceReference(TextBlock.ForegroundProperty, "PcWarning");
        bottom.Children.Add(_textNotice);
        // 0.1.17: a screenshot without a file (Win+Shift+S) is pasted, a file can be dropped
        bottom.Children.Add(new TextBlock { Text = Loc.T("chat.paste") + ". " + Loc.T("chat.drop"), FontSize = 11.5, FontWeight = FontWeights.Light, Foreground = R("Secondary"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
        _status = new TextBlock { FontSize = 12, Foreground = R("Secondary"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        bottom.Children.Add(_status);
        var tg = new TextBlock { FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("chat.telegram"))) { TextDecorations = null };
        link.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Link"); // links #9FE9FF
        link.Click += (_, _) => PlayService.OpenUrl(AppConfig.SupportBotUrl);
        tg.Inlines.Add(link);
        if (!AppConfig.NexusEdition && Loc.Lang != "en") bottom.Children.Add(tg); // Nexus version: the chat only; English: no Telegram
        var dataToggle = new TextBlock { Text = Loc.T("chat.data") + " ▾", FontSize = 12, Margin = new Thickness(0, 10, 0, 0), Cursor = System.Windows.Input.Cursors.Hand };
        dataToggle.SetResourceReference(TextBlock.ForegroundProperty, "Link");
        void Fold(bool open)
        {
            dataPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            dataToggle.Text = Loc.T("chat.data") + (open ? " ▴" : " ▾");
        }
        dataToggle.MouseLeftButtonUp += (_, _) => Fold(dataPanel.Visibility != Visibility.Visible);
        _openData = () => Fold(true);
        bottom.Children.Add(dataToggle);
        bottom.Children.Add(dataPanel);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        // iOS style: the conversation in a glass panel
        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list, Background = Brushes.Transparent };
        _empty.Text = Loc.T("chat.empty");
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
        var feed = new Grid { Margin = new Thickness(0, 4, 0, 6) };
        feed.Children.Add(_scroll);
        feed.Children.Add(_empty);
        root.Children.Add(feed);
        Content = root;

        PreviewKeyDown += OnPreviewKeyDown;
        AllowDrop = true;
        Drop += OnDrop;
        Loaded += async (_, _) => { App.DarkTitleBar(this); await RefreshAsync(); _timer.Start(); };
        _timer.Tick += async (_, _) => await RefreshAsync();
        Closed += (_, _) => { _timer.Stop(); _open = null; };
    }

    /// <summary>
    /// Ctrl+V with a picture in the clipboard (Win+Shift+S, Print Screen: there is no file then): the picture is saved as a PNG
    /// and attached (0.1.17, support: "can't send screenshots"). Also works when the launcher runs as administrator.
    /// </summary>
    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.V || (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == 0) return;
        try
        {
            if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is { Count: > 0 } files && File.Exists(files[0]))
            {
                SetAttach(files[0]!);
                e.Handled = true;
                return;
            }
            if (!Clipboard.ContainsImage() || Clipboard.GetImage() is not { } img) return;
            var dir = Path.Combine(AppConfig.DataDir, "chat-pictures");
            SafeFile.CreateDir(dir);
            var file = Path.Combine(dir, $"screenshot-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
            using (var fs = SafeFile.Create(file)) enc.Save(fs);
            SetAttach(file);
            e.Handled = true;
        }
        catch (Exception ex) { AppLog.Write("support chat: paste failed: " + ex.Message); Say(Loc.F("chat.err.file", FunkyLauncher.Core.PlayerError.Reason(ex)), Tone.Bad); }
    }

    /// <summary>A file dropped onto the window.</summary>
    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f && File.Exists(f[0])) SetAttach(f[0]);
    }

    /// <summary>What the support server takes (the file dialog's filter): a screenshot or a report.</summary>
    internal static bool Accepted(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".zip" || IsText(path);

    private static bool IsText(string path) => Path.GetExtension(path).ToLowerInvariant() is ".txt" or ".log";

    private void SetAttach(string path)
    {
        if (_attach.Any(x => x.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
        // a dropped or pasted file passes no file dialog: the same kinds as its filter, said at once and not as "check your internet"
        if (!Accepted(path)) { Say(Loc.T("chat.err.kind"), Tone.Bad); return; }
        if (_attach.Count >= MaxFiles) { Say(Loc.F("chat.err.many", MaxFiles), Tone.Bad); return; }
        _attach.Add(path);
        _attachText.Text = "📎 " + string.Join(", ", _attach.Select(Path.GetFileName)) + "  ✕";
        ShowReportNotice();
    }

    private async Task RefreshAsync()
    {
        var all = await SupportChat.LoadAsync(CancellationToken.None);
        _list.Children.Clear();
        _empty.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var m in all) _list.Children.Add(Bubble(m));
        _scroll.ScrollToEnd();
        SupportChat.MarkSeen(all);
    }

    private Border Bubble(ChatMessage m)
    {
        var mine = m.From != "support";
        var body = new StackPanel();
        // iOS style: the player's bubble white 16 %, support's white 7 % with a thin edge; names and times grey
        body.Children.Add(new TextBlock { Text = mine ? Loc.T("chat.you") : Loc.T("chat.support"), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = mine ? R("Secondary") : R("Text") });
        body.Children.Add(new TextBlock { Text = m.Text, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        if (!string.IsNullOrEmpty(m.File)) body.Children.Add(new TextBlock { Text = "📎 " + m.File, FontSize = 12, FontWeight = FontWeights.Light, Foreground = R("Secondary") });
        if (m.Time.Length > 0) body.Children.Add(new TextBlock { Text = m.Time, FontSize = 10.5, FontWeight = FontWeights.Light, Foreground = R("Secondary"), Margin = new Thickness(0, 3, 0, 0) });
        return new Border
        {
            Background = mine ? R("VeilActive") : R("VeilSoft"), BorderBrush = mine ? Brushes.Transparent : R("LineSoft"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(13, 8, 13, 9),
            Margin = mine ? new Thickness(60, 4, 4, 4) : new Thickness(4, 4, 60, 4), Child = body,
            HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        };
    }

    /// <summary>
    /// False when the player says nothing about the problem: the prefilled template ends with an empty
    /// "Что случилось:" / "What happened:", or an error report (.zip) is attached with no text at all.
    /// A screenshot alone is fine: it usually shows the problem itself.
    /// </summary>
    internal static bool SaysWhatHappened(string text, string? attach)
    {
        foreach (var lang in new[] { "Что случилось:", "What happened:" })
        {
            var i = text.LastIndexOf(lang, StringComparison.OrdinalIgnoreCase);
            if (i >= 0) return text[(i + lang.Length)..].Trim().Length > 0;
        }
        var isReport = attach != null && Path.GetExtension(attach).Equals(".zip", StringComparison.OrdinalIgnoreCase);
        return !isReport || text.Length > 0;
    }

    private async Task SendAsync()
    {
        var text = _box.Text.Trim();
        if (text.Length == 0 && _attach.Count == 0) return;
        // 0.1.18: a report or a "Что случилось:" template with nothing written about the problem is not sent
        if (!SaysWhatHappened(text, _attach.FirstOrDefault(x => Path.GetExtension(x).Equals(".zip", StringComparison.OrdinalIgnoreCase)) ?? _attach.FirstOrDefault()))
        {
            Say(Loc.T("chat.err.what"), Tone.Bad);
            _box.Focus();
            _box.CaretIndex = _box.Text.Length;
            return;
        }
        _send.IsEnabled = false;
        _timer.Stop(); // no checks while sending (and while waiting out a 429)
        Say(Loc.T("chat.sending"), Tone.Info);
        try
        {
            var progress = new UiProgress<string>(t => Say(t, Tone.Info));
            if (_attach.Count == 0) await SupportChat.SendAsync(text, _label, null, CancellationToken.None, progress);
            // one message per file (the server takes one file a message): the text goes with the first one;
            // a file is taken off the list once sent, so "Send" again after a failure does not send it twice
            for (var first = true; _attach.Count > 0; first = false)
            {
                await SupportChat.SendAsync(first ? text : Loc.T("chat.more.file"), _label, _attach[0], CancellationToken.None, progress);
                _attach.RemoveAt(0);
                _attachText.Text = _attach.Count == 0 ? "" : "📎 " + string.Join(", ", _attach.Select(Path.GetFileName)) + "  ✕";
                if (first) _box.Text = "";
            }
            _box.Text = ""; _attachText.Text = ""; ShowReportNotice();
            Say(Loc.T("chat.sent"), Tone.Ok);
            await RefreshAsync();
        }
        catch (Exception ex) { Say(ex is InvalidOperationException ? ex.Message : Loc.F("chat.err.send", ex.Message), Tone.Bad); }
        finally { _send.IsEnabled = true; if (IsVisible) _timer.Start(); } // closed while sending: no more checks
    }
}
