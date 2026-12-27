// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace FunkyLauncher.Views;

/// <summary>
/// Keeps the built-in browser (WebView2) of a window alive and honest (0.1.17, support): when it can't start
/// (no WebView2 runtime, Windows refused), a page did not load, or the browser crashed, the player sees a clear message
/// in the middle of the window with "Try again" and "Open in the normal browser" instead of an empty window.
/// The reason goes into launcher.log (it is in the error report).
/// "Try again" makes a new browser control, so it also helps after the browser process died.
/// </summary>
internal sealed class WebGuard
{
    public enum Fail { NoRuntime, Start, Page, Crash }

    private readonly Panel _host;
    private readonly Func<WebView2, Task> _setup;
    private readonly Func<string?> _url;
    private readonly string _outsideNote;
    private Border? _panel, _cover;

    public WebView2 Web { get; private set; }
    public Action? OpenedOutside { get; set; }
    public bool Failed => _panel != null;
    /// <summary>A page did not open: true = the window tries again by itself (it shows its own <see cref="Cover"/>), no panel yet.</summary>
    public Func<CoreWebView2, CoreWebView2NavigationCompletedEventArgs, bool>? TryAgain { get; set; }
    public bool Covered => _cover != null;

    /// <param name="host">An empty Grid where the browser lives.</param>
    /// <param name="setup">Hooks the window's events on a freshly started browser and opens its page.</param>
    /// <param name="url">The page that "Open in the normal browser" opens.</param>
    /// <param name="outsideNote">One more sentence after "open it in the normal browser" (e.g. "the launcher takes the file from Downloads").</param>
    public WebGuard(Panel host, Func<WebView2, Task> setup, Func<string?> url, string outsideNote = "")
    {
        _host = host; _setup = setup; _url = url; _outsideNote = outsideNote;
        Web = NewWeb();
    }

    private WebView2 NewWeb()
    {
        var w = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x10, 0x10, 0x16) };
        _host.Children.Insert(0, w);
        return w;
    }

    public async Task<bool> StartAsync()
    {
        try { await WebProfile.InitAsync(Web); }
        catch (Exception ex)
        {
            Show(WebProfile.IsNoRuntime(ex) ? Fail.NoRuntime : Fail.Start, ex.Message);
            return false;
        }
        var core = Web.CoreWebView2;
        core.ProcessFailed += (_, e) =>
        {
            AppLog.Write($"webview2 process failed: {e.ProcessFailedKind} reason {e.Reason} exit {e.ExitCode} {e.ProcessDescription}");
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited)
                WebProfile.Reset();
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                Show(Fail.Crash, e.ProcessFailedKind.ToString());
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (e.IsSuccess) return;
            // ConnectionAborted with no answer = the page turned into a file download: not a failure, logged as such
            AppLog.Write(e.WebErrorStatus is CoreWebView2WebErrorStatus.ConnectionAborted && e.HttpStatusCode == 0
                ? $"webview2 page turned into a download: {core.Source}"
                : $"webview2 page failed: {e.WebErrorStatus} http {e.HttpStatusCode} {core.Source}");
            // the site answered (e.g. a 403 check page): its own page is shown, that is not ours to cover.
            // OperationCanceled = we opened another page; ConnectionAborted = the page turned into a file download.
            if (e.HttpStatusCode > 0 || e.WebErrorStatus is CoreWebView2WebErrorStatus.OperationCanceled
                    or CoreWebView2WebErrorStatus.ConnectionAborted) return;
            if (TryAgain?.Invoke(core, e) == true) return;
            Show(Fail.Page, e.WebErrorStatus.ToString());
        };
        await _setup(Web);
        return true;
    }

    /// <summary>Shows the message instead of the browser (WebView2 is a separate window: anything drawn over it would stay hidden).</summary>
    public void Show(Fail kind, string detail)
    {
        Hide();
        Uncover();
        Web.Visibility = Visibility.Collapsed;
        _panel = Panel(kind, detail, _outsideNote,
            () => Open(WebProfile.RuntimeUrl),
            async () => await RetryAsync(),
            // (#456–#458): no page yet (the browser did not start at all) — the WebView2 page, never "nothing happens"
            () => { Open(_url() is { Length: > 0 } u ? u : WebProfile.RuntimePage); OpenedOutside?.Invoke(); });
        _host.Children.Add(_panel);
    }

    /// <summary>The message itself (also drawn by --shots).</summary>
    internal static Border Panel(Fail kind, string detail, string outsideNote, Action install, Action retry, Action outside)
    {
        var id = kind switch { Fail.NoRuntime => "runtime", Fail.Start => "start", Fail.Page => "page", _ => "crash" };
        var text = Loc.T($"web.fail.{id}.text");
        if (outsideNote.Length > 0) text += " " + outsideNote;
        var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        box.Children.Add(new TextBlock { Text = "⚠", FontSize = 34, Foreground = R("Pink"), HorizontalAlignment = HorizontalAlignment.Center });
        box.Children.Add(new TextBlock
        {
            Text = Loc.T($"web.fail.{id}.title"), FontSize = 22, FontWeight = FontWeights.Bold, Foreground = R("Text"), TextWrapping = TextWrapping.Wrap, MaxWidth = 600,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 10),
        });
        box.Children.Add(new TextBlock { Text = text, MaxWidth = 600, FontSize = 14, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, LineHeight = 20 });
        box.Children.Add(new TextBlock
        {
            Text = Loc.F("web.fail.reason", detail), FontSize = 11.5, Foreground = R("Muted"), Opacity = 0.7, TextWrapping = TextWrapping.Wrap, MaxWidth = 600,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 10, 0, 0),
        });
        if (kind == Fail.NoRuntime)
        {
            // (#456–#458): the links as text — to copy into any browser when a button opens nothing
            box.Children.Add(new TextBlock { Text = Loc.T("web.fail.links"), FontSize = 12.5, Foreground = R("Muted"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 14, 0, 4) });
            foreach (var link in new[] { WebProfile.RuntimeUrl, WebProfile.RuntimePage })
                box.Children.Add(new TextBox
                {
                    Text = link, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = R("Cyan"),
                    FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, Cursor = System.Windows.Input.Cursors.IBeam,
                });
            Button? copy = null;
            copy = Btn(Loc.T("web.fail.copy"), "SecondaryButton", () =>
            {
                try { Clipboard.SetText(WebProfile.RuntimeUrl); copy!.Content = Loc.T("web.fail.copy.done"); } catch { }
            });
            copy.HorizontalAlignment = HorizontalAlignment.Center;
            box.Children.Add(copy);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) };
        if (kind == Fail.NoRuntime) buttons.Children.Add(Btn(Loc.T("web.fail.install"), "PrimaryButton", install));
        buttons.Children.Add(Btn(Loc.T("web.fail.retry"), kind == Fail.NoRuntime ? "SecondaryButton" : "PrimaryButton", retry));
        buttons.Children.Add(Btn(Loc.T("web.fail.outside"), "SecondaryButton", outside));
        box.Children.Add(buttons);
        return new Border { Background = R("Card"), Padding = new Thickness(28), Child = box };
    }

    private void Hide()
    {
        if (_panel == null) return;
        _host.Children.Remove(_panel);
        _panel = null;
    }

    /// <summary>A calm message in place of the page while the launcher tries again by itself: the browser works on under it
    /// (its own English "connection was reset" page is not shown).</summary>
    public void Cover(string title, string text, string? button = null, Action? click = null, bool working = false)
    {
        if (_cover != null) _host.Children.Remove(_cover);
        // hidden between the tries: a shown error page is loaded again by the browser itself after 1, 5, 30 s, requests we do
        // not count. During a try one point in the corner is "shown": a hidden browser tells of a failed page only later
        Web.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
        Web.HorizontalAlignment = HorizontalAlignment.Left;
        Web.VerticalAlignment = VerticalAlignment.Top;
        Web.Width = Web.Height = 1;
        _cover = CoverPanel(title, text, button, click);
        _host.Children.Add(_cover);
    }

    internal static Border CoverPanel(string title, string text, string? button, Action? click)
    {
        var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        box.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = R("Text"), TextWrapping = TextWrapping.Wrap, MaxWidth = 740, TextAlignment = TextAlignment.Center });
        box.Children.Add(new TextBlock { Text = text, FontSize = 14, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap, MaxWidth = 740, TextAlignment = TextAlignment.Center, LineHeight = 20, Margin = new Thickness(0, 10, 0, 0) });
        if (button != null && click != null)
        {
            var b = Btn(button, "SecondaryButton", click);
            b.HorizontalAlignment = HorizontalAlignment.Center;
            b.Margin = new Thickness(0, 20, 0, 0);
            box.Children.Add(b);
        }
        return new Border { Background = R("Card"), Padding = new Thickness(28), Child = box };
    }

    /// <summary>The page is shown again.</summary>
    public void Uncover()
    {
        if (_cover == null) return;
        _host.Children.Remove(_cover);
        _cover = null;
        Web.Width = Web.Height = double.NaN;
        Web.HorizontalAlignment = HorizontalAlignment.Stretch;
        Web.VerticalAlignment = VerticalAlignment.Stretch;
        if (_panel == null) Web.Visibility = Visibility.Visible;
    }

    /// <summary>A new browser control, started again; the window's events are hooked anew by its setup.</summary>
    public async Task RetryAsync()
    {
        Hide();
        Uncover();
        AppLog.Write("webview2 try again");
        _host.Children.Remove(Web);
        try { Web.Dispose(); } catch { }
        Web = NewWeb();
        await StartAsync();
    }

    private static void Open(string url) => PlayService.OpenUrlOrCopy(url);

    private static Button Btn(string text, string style, Action click)
    {
        var b = new Button { Content = text, Height = 40, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(5), Style = (Style)Application.Current.FindResource(style) };
        b.Click += (_, _) => click();
        return b;
    }

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);
}
