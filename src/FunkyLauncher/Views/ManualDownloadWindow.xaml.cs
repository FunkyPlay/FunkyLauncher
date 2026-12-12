// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;
using Microsoft.Web.WebView2.Core;

namespace FunkyLauncher.Views;

/// <summary>
/// Free Nexus accounts: opens each mod's file page in a built-in browser. The player clicks
/// "Slow download"; the launcher catches the file and saves it into the modlist downloads folder.
/// </summary>
public partial class ManualDownloadWindow : Window
{
    private readonly List<ManualItem> _items;
    private readonly string _downloadsDir;
    private ManualItem? _current;
    private readonly HashSet<ManualItem> _skipped = new();
    // Nexus sometimes answers "Something went wrong… the download link could not be retrieved" instead of the file:
    // its own (temporary) refusal. The player then sees an English error and thinks the modlist is broken — we say what it is.
    private readonly System.Windows.Threading.DispatcherTimer _nexusWatch = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly HashSet<ManualItem> _refused = new();
    private bool _refusalShown;
    // the built-in browser did not work: the player downloads in the normal browser, the launcher takes the files from Downloads
    private readonly WebGuard _guard;
    private readonly System.Windows.Threading.DispatcherTimer _downloadsWatch = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _outside, _copying;
    private Microsoft.Web.WebView2.Wpf.WebView2 Web => _guard.Web;
    // 0.1.28 (players 04.12: "after ~40 mods the Nexus site stops opening"): pages opened back to back with no pause
    // look like a robot to the site's protection. A short pause after each file, a long one after every LongEvery files.
    private readonly System.Windows.Threading.DispatcherTimer _pauseTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _pauseLeft, _inARow;
    private bool _longPause;
    // 0.1.28 (players 04.12: "stuck at 42%"): a download that broke off or stopped moving was only written to the journal,
    // the window kept showing the old percent. Now: the page opens again once by itself, then the player is told and can retry.
    private CoreWebView2DownloadOperation? _op;
    private ManualItem? _opItem;
    private DateTime _lastBytes;
    private readonly DateTime _openedAt = DateTime.Now;
    private bool _cancelledByUs;
    private readonly HashSet<ManualItem> _autoRetried = new();
    internal static int StallSeconds = 60;
    internal static int ShortPause = 6, LongPause = 120, LongEvery = 25;

    public bool AllDone => _items.All(i => i.Done);

    public ManualDownloadWindow(List<ManualItem> items, string downloadsDir)
    {
        InitializeComponent();
        _items = items;
        _downloadsDir = downloadsDir;
        TitleText.Text = Loc.T("manual.title");
        HintText.Text = Loc.T(AddonService.PremiumRefused ? "manual.hint.premium" : "manual.hint") + " " + Loc.T("manual.hint.cookies");
        QueueTitle.Text = Loc.T("manual.queue");
        TiredText.Text = Loc.T("manual.tired");
        SkipButton.Content = Loc.T("manual.skip");
        CloseButton.Content = Loc.T("manual.close");
        RetryButton.Content = Loc.Lang == "en" ? "Try again" : "Повторить";
        _nexusWatch.Tick += async (_, _) => { CheckStall(); await CheckNexusRefusalAsync(); };
        _downloadsWatch.Tick += async (_, _) => await TakeFromDownloadsAsync();
        _pauseTimer.Tick += (_, _) => PauseTick();
        // 0.1.28: the journal (and so the error report) tells Support how far the player got and why it stopped
        AppLog.Write($"manual window: {_items.Count(i => !i.Done)} of {_items.Count} files to download");
        Closed += (_, _) =>
        {
            _nexusWatch.Stop(); _downloadsWatch.Stop(); _pauseTimer.Stop();
            AppLog.Write($"manual window closed: {_items.Count(i => i.Done)} of {_items.Count} downloaded, broke off {_autoRetried.Count}, Nexus refused {_refused.Count}"
                         + (_current is { Done: false } c ? $", stopped at {c.ModName}" : ""));
        };
        // the launcher's own browser profile, so the Nexus login is remembered between runs
        _guard = new WebGuard(WebHost, SetupAsync, () => _current?.PageUrl, Loc.T("manual.outside.note"))
        {
            OpenedOutside = () => { _outside = true; _downloadsWatch.Start(); StatusText.Text = Loc.T("manual.outside.status"); },
        };
        Loaded += async (_, _) =>
        {
            UpdateProgress();
            RenderQueueSafe();
            await _guard.StartAsync();
        };
    }

    /// <summary>Hooks a freshly started browser (also after "Try again") and opens the current mod.</summary>
    private Task SetupAsync(Microsoft.Web.WebView2.Wpf.WebView2 web)
    {
        var core = web.CoreWebView2;
        core.DownloadStarting += OnDownloadStarting;
        core.NewWindowRequested += (_, e) => { e.Handled = true; core.Navigate(e.Uri); };
        core.SourceChanged += (_, _) => AddressText.Text = core.Source;
        // after logging in Nexus lands on its home page — go back to the current mod's file page
        core.NavigationCompleted += async (_, e) =>
        {
            await PageFailedAsync(core, e);
            if (_current == null || !Uri.TryCreate(core.Source, UriKind.Absolute, out var u)) return;
            if (u.Host == "www.nexusmods.com" && u.AbsolutePath.Trim('/') is "" or "cyberpunk2077")
                core.Navigate(_current.PageUrl);
        };
        _nexusWatch.Start();
        if (_current == null) Next(); else Open(_current);
        return Task.CompletedTask;
    }

    /// <summary>Opens a mod's page: in the built-in browser, or in the normal one after "Open in the normal browser".</summary>
    private void Open(ManualItem item)
    {
        if (!_guard.Failed && Web.CoreWebView2 != null) { Web.CoreWebView2.Navigate(item.PageUrl); return; }
        if (!_outside) return;
        PlayService.OpenUrlOrCopy(item.PageUrl); // 06.12 (#456–#458): never silent on a Windows without a default browser
    }

    /// <summary>
    /// After "Open in the normal browser": a file with the expected name and size in the player's Downloads folder is copied
    /// into the modlist's downloads (the player's own file stays where it is) and the next mod opens.
    /// </summary>
    private async Task TakeFromDownloadsAsync()
    {
        if (_copying) return;
        var downloads = DownloadsForTests ?? KnownFolders.Downloads;
        var found = _items.Where(i => !i.Done && i.ArchiveName.Length > 0)
            .Select(i => (Item: i, File: Path.Combine(downloads, i.ArchiveName)))
            .Where(x => File.Exists(x.File) && (x.Item.Size <= 0 || new FileInfo(x.File).Length == x.Item.Size))
            .ToList();
        // 12.12 (Neon 0.1.12: some archives are known by size and hash, but not by the name Nexus gives them): a file that
        // came into Downloads after this window opened, with the same extension and the exact size of exactly one
        // waiting mod, is that mod's archive; the hash is checked at the install as for every archive
        try
        {
            var taken = found.Select(x => x.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var waiting = _items.Where(i => !i.Done && i.ArchiveName.Length > 0 && i.Size > 0 && !found.Any(f => f.Item == i)).ToList();
            foreach (var f in new DirectoryInfo(downloads).EnumerateFiles().Where(f => f.LastWriteTime >= _openedAt && !taken.Contains(f.FullName)))
            {
                var same = waiting.Where(i => i.Size == f.Length && Path.GetExtension(i.ArchiveName).Equals(f.Extension, StringComparison.OrdinalIgnoreCase)).ToList();
                if (same.Count == 1) { found.Add((same[0], f.FullName)); waiting.Remove(same[0]); }
            }
        }
        catch (Exception ex) { AppLog.Write("manual download by size: " + ex.Message); }
        if (found.Count == 0) return;
        _copying = true;
        try
        {
            foreach (var (item, file) in found)
            {
                StatusText.Text = Loc.F("manual.saving", item.ArchiveName, 100);
                var target = Path.GetFullPath(Path.Combine(_downloadsDir, item.ArchiveName.Replace('/', Path.DirectorySeparatorChar)));
                try
                {
                    await Task.Run(() => { Directory.CreateDirectory(Path.GetDirectoryName(target)!); if (!ManualQueue.IsPresent(_downloadsDir, item.ArchiveName, item.Size)) File.Copy(file, target, true); });
                    item.Done = true;
                    AppLog.Write("manual download taken from Downloads: " + item.ArchiveName);
                }
                catch (Exception ex) { AppLog.Write("manual download copy failed: " + ex.Message); }
            }
            var wasCurrent = _current is { Done: true };
            if (wasCurrent) NextAfterPause(); else { UpdateProgress(); RenderQueueSafe(); }
            if (_current != null && !_pauseTimer.IsEnabled) StatusText.Text = Loc.T("manual.outside.status");
        }
        finally { _copying = false; }
    }

    /// <summary>--shots test only: another "Downloads" folder, and the "normal browser" mode without opening a browser.</summary>
    internal static string? DownloadsForTests;
    internal void OutsideForTests() { _outside = true; _downloadsWatch.Start(); }
    internal bool WebFailed => _guard.Failed;

    private void RenderQueueSafe() { if (_current != null) RenderQueue(); }

    /// <summary>Looks at the page text for Nexus's "could not give the download link" error and explains it in the status line.</summary>
    private async Task CheckNexusRefusalAsync()
    {
        if (_current == null || Web.CoreWebView2 == null || _refusalShown) return;
        string found;
        try
        {
            found = await Web.CoreWebView2.ExecuteScriptAsync(
                "(function(){var t=((document.body&&document.body.innerText)||'').toLowerCase();" +
                "return /something went wrong[\\s\\S]{0,200}download link/.test(t);})()"); // the two phrases together: a mod description alone must not trigger it
        }
        catch { return; }
        if (found != "true") return;
        _refusalShown = true;
        _refused.Add(_current);
        var en = Loc.Lang == "en";
        // the same answer for several mods in a row: Nexus is not giving links right now, a pause helps more than retries
        StatusText.Text = _refused.Count >= 3
            ? (en ? "Nexus is not giving download links right now. The modlist is fine. Press \"Continue later\" and come back in 30–60 minutes: we continue from this place."
                  : "Nexus сейчас не выдаёт ссылки на файлы. Со сборкой всё в порядке. Нажми «Продолжить позже» и вернись через 30–60 минут: продолжим с этого места.")
            : (en ? "Nexus did not give the download link for this file: this is on its side, the modlist is fine. Press \"Try again\" or \"Skip\"; what is downloaded stays."
                  : "Nexus не выдал ссылку на этот файл: это на его стороне, со сборкой всё в порядке. Нажми «Повторить» или «Пропустить»: скачанное сохранено.");
        RetryButton.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// 0.1.28 (players 04.12: "after ~40 mods the site stops opening", "it does not open without VPN"): the page of the
    /// current mod did not open. Before, the window showed an empty or an error page with no word from us.
    /// 429, or an error page saying "too many requests" / "blocked" — Nexus limits visits: come back later. A server error (5xx)
    /// — the site, try again later. No connection at all is WebGuard's own "The page didn't open" panel. A Cloudflare check
    /// ("Just a moment…", also 403) is left alone: the player passes it in the page. Text is looked at on error pages only
    /// (a mod description may say "rate limit").
    /// </summary>
    private async Task PageFailedAsync(CoreWebView2 core, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_current == null || _refusalShown) return;
        // the file page turned into the download itself — WebGuard has logged it, nothing to tell the player
        if (e.WebErrorStatus is CoreWebView2WebErrorStatus.ConnectionAborted && e.HttpStatusCode == 0) return;
        var code = e.HttpStatusCode;
        var text = "";
        try
        {
            text = await core.ExecuteScriptAsync("((document.body&&document.body.innerText)||'').slice(0,3000).toLowerCase()");
        }
        catch { }
        if (text.Contains("just a moment") || text.Contains("verify you are human") || text.Contains("checking your browser")) return;
        // Legal 04.12: "Nexus limited visits" only on a real 429 or an error page that says "too many requests"
        var limited = code == 429 || (code >= 400 && text.Contains("too many requests"));
        string? msg = null;
        if (limited) msg = Loc.F("manual.limit", code, Kept(" "));
        else if (code >= 500) msg = Loc.F("manual.nonet", code, Kept(" "));
        AppLog.Write($"manual page {(_items.IndexOf(_current) + 1)}/{_items.Count} {_current.ModName}: http {code}, {(e.IsSuccess ? "ok" : e.WebErrorStatus.ToString())}{(msg != null ? " — told the player" : "")}");
        if (msg == null) return;
        _refusalShown = true;
        StatusText.Text = msg;
        RetryButton.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Legal 04.12: "downloaded files are kept" only while it is true — every file this window downloaded is still in the
    /// folder with its size. Otherwise the sentence is left out.
    /// </summary>
    private string Kept(string form)
    {
        var ok = _items.Where(i => i.Done && i.ArchiveName.Length > 0).All(i => ManualQueue.IsPresent(_downloadsDir, i.ArchiveName, i.Size));
        return !ok ? "" : Loc.T(form switch { "again" => "manual.kept.again", "already" => "manual.kept", _ => "manual.kept.short" });
    }

    /// <summary>11.12: how many times one file is continued in place before the player is asked (see TryResume).</summary>
    private const int ResumeTries = 5;
    private readonly Dictionary<ManualItem, int> _resumed = new();

    /// <summary>Continues an interrupted download from the byte it reached (WebView2 Resume sends a Range request).
    /// False when the download cannot be continued or the tries are used up: then the old way (the page again).</summary>
    private bool TryResume(CoreWebView2DownloadOperation op, ManualItem item, string why)
    {
        try
        {
            if (!op.CanResume) return false;
            var n = _resumed.TryGetValue(item, out var k) ? k + 1 : 1;
            if (n > ResumeTries) return false;
            _resumed[item] = n;
            AppLog.Write($"manual download: {item.ArchiveName} continued in place ({why}), try {n} of {ResumeTries} at {op.BytesReceived} bytes");
            StatusText.Text = Loc.F("manual.resuming", why, n, ResumeTries);
            _op = op; _opItem = item; _lastBytes = DateTime.Now;
            op.Resume();
            return true;
        }
        catch (Exception ex) { AppLog.Write("manual download resume failed: " + ex.Message); return false; }
    }

    /// <summary>A download that has received nothing for StallSeconds: first paused and continued in place (a fresh
    /// connection from the same byte), after that cancelled and handled like a broken one.</summary>
    private void CheckStall()
    {
        if (_op is not { } op || _opItem is not { } item || StallSeconds <= 0) return;
        try
        {
            if (op.State != CoreWebView2DownloadState.InProgress || (DateTime.Now - _lastBytes).TotalSeconds < StallSeconds) return;
            AppLog.Write($"manual download stalled: {item.ArchiveName}, no data for {StallSeconds} s at {op.BytesReceived} of {item.Size} bytes");
            var tries = _resumed.TryGetValue(item, out var t) ? t : 0;
            if (tries < ResumeTries)
            {
                op.Pause(); // reported as Interrupted/UserPaused, which the state handler leaves alone
                if (TryResume(op, item, Loc.F("manual.stalled.why.idle", StallSeconds))) return;
            }
            _op = null;
            _cancelledByUs = true;
            op.Cancel();
        }
        catch { return; }
        Stalled(item, Loc.F("manual.stalled.why.idle", StallSeconds));
    }

    /// <summary>The file did not come: the first time the page opens again by itself, then the player decides (Try again).</summary>
    private void Stalled(ManualItem item, string why)
    {
        if (item != _current || item.Done) return;
        if (_autoRetried.Add(item))
        {
            AppLog.Write($"manual download: {item.ArchiveName} — the page opens again ({why})");
            StatusText.Text = Loc.F(string.IsNullOrEmpty(item.Url) ? "manual.stalled" : "manual.stalled.site", why, Kept("already"));
            Open(item);
            return;
        }
        AppLog.Write($"manual download: {item.ArchiveName} broke off again ({why}) — waiting for the player");
        _refusalShown = true; // the refusal watch must not replace this text
        StatusText.Text = Loc.F(string.IsNullOrEmpty(item.Url) ? "manual.stalled.again" : "manual.stalled.again.site", why, Kept("again"));
        RetryButton.Visibility = Visibility.Visible;
    }

    private void ClearRefusal()
    {
        _refusalShown = false;
        RetryButton.Visibility = Visibility.Collapsed;
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        ClearRefusal();
        StatusText.Text = "";
        Open(_current);
    }

    /// <summary>A file came in: wait a little before the next page opens (Skip or the last file — no wait).</summary>
    private void NextAfterPause()
    {
        _inARow++;
        if (_items.All(i => i.Done) || ShortPause <= 0) { Next(); return; }
        var longOne = LongEvery > 0 && _inARow % LongEvery == 0;
        _pauseLeft = longOne ? LongPause : ShortPause;
        _longPause = longOne;
        AppLog.Write($"manual download: {_items.Count(i => i.Done)}/{_items.Count} done, pause {_pauseLeft} s");
        UpdateProgress();
        RenderQueueSafe();
        PauseText();
        _pauseTimer.Start();
    }

    private void PauseTick()
    {
        if (--_pauseLeft > 0) { PauseText(); return; }
        _pauseTimer.Stop();
        Next();
    }

    private void PauseText() =>
        StatusText.Text = _longPause
            ? Loc.F("manual.pause.long", _inARow, _pauseLeft >= 60 ? $"{_pauseLeft / 60}:{_pauseLeft % 60:00}" : $"{_pauseLeft} {(Loc.Lang == "en" ? "s" : "с")}")
            : Loc.F("manual.pause", _pauseLeft);

    private void Next()
    {
        _pauseTimer.Stop();
        ClearRefusal();
        _current = _items.FirstOrDefault(i => !i.Done && !_skipped.Contains(i))
                   ?? _items.FirstOrDefault(i => !i.Done);
        if (_current == null)
        {
            StatusText.Text = Loc.T("manual.done");
            UpdateProgress();
            try { DialogResult = true; } catch (InvalidOperationException) { Close(); } // shown without ShowDialog (the --shots test)
            return;
        }
        _skipped.Remove(_current);
        StatusText.Text = "";
        // a file on its author's site (not Nexus): a different hint — "press the download button on the page"
        // Legal 04.12: "Nexus asks for Premium" only after Nexus really refused (Wabbajack: "Premium is required")
        HintText.Text = !string.IsNullOrEmpty(_current.Url) ? Loc.T("manual.hint.site")
            : Loc.T(AddonService.PremiumRefused ? "manual.hint.premium" : "manual.hint") + " " + Loc.T("manual.hint.cookies"); // Legal 12.12
        Open(_current);
        UpdateProgress();
        RenderQueue();
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        var item = _current;
        if (item == null) return;
        // a site with several files for one mod (parts of a RAR, a DLC archive): the file the player clicked decides
        // which item it is — by its name, else the first part whose name is not known yet
        var suggested = Path.GetFileName(e.ResultFilePath);
        if (!string.IsNullOrEmpty(item.Url))
        {
            var pending = _items.Where(i => !i.Done && i.Url == item.Url).ToList();
            item = pending.FirstOrDefault(i => i.ArchiveName.Equals(suggested, StringComparison.OrdinalIgnoreCase))
                   ?? pending.FirstOrDefault(i => i.ArchiveName.Length == 0) ?? item;
            if (item.ArchiveName.Length == 0)
            {
                item.ArchiveName = suggested;
                if (item.Key != null) NameMap.Set(_downloadsDir, item.Key, suggested);
            }
        }
        // a full Windows path with backslashes only: WebView2 never writes to a ResultFilePath with "/" in it (0%, #336)
        var target = Path.GetFullPath(Path.Combine(_downloadsDir, item.ArchiveName.Replace('/', Path.DirectorySeparatorChar)));
        // newer Nexus files are kept under their site path ("06/67/0a/<id>"): the sub-folders must exist, or WebView2
        // never starts writing and the window sits at 0% (free Nexus, Fallout 4 #336, 27.11)
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        e.ResultFilePath = target;
        AppLog.Write("manual download to " + target);
        e.Handled = true; // hide the browser's own download bubble
        var op = e.DownloadOperation;
        _op = op; _opItem = item; _lastBytes = DateTime.Now; _cancelledByUs = false;
        op.BytesReceivedChanged += (_, _) =>
        {
            if (op != _op) return; // a download we cancelled (stalled) still reports: its old percent must not cover the message
            _lastBytes = DateTime.Now;
            var pct = item.Size > 0 ? (int)(op.BytesReceived * 100 / item.Size) : 0;
            StatusText.Text = Loc.F("manual.saving", item.ArchiveName, Math.Min(100, pct));
        };
        op.StateChanged += (_, _) =>
        {
            if (op.State != CoreWebView2DownloadState.InProgress && _op == op) _op = null;
            if (op.State == CoreWebView2DownloadState.Interrupted)
            {
                AppLog.Write($"manual download interrupted: {item.ArchiveName} ({op.InterruptReason}, {op.BytesReceived} of {item.Size} bytes) → {op.ResultFilePath}");
                if (_cancelledByUs) { _cancelledByUs = false; return; } // our own cancel after a stall: Stalled() already ran
                if (op.InterruptReason == CoreWebView2DownloadInterruptReason.UserPaused) return; // our pause before a resume
                var reason = op.InterruptReason.ToString();
                var why = reason.StartsWith("Network") ? Loc.T("manual.stalled.why.net")
                    : reason.StartsWith("Server") ? Loc.T("manual.stalled.why.server") : reason;
                // 11.12: a 3.6 GB voice-over broke off and the player had to start from zero: WebView2 can continue the
                // same file from the byte it stopped at (Range), so the launcher does that itself a few times first
                if ((reason.StartsWith("Network") || reason.StartsWith("Server")) && TryResume(op, item, why)) return;
                if (op.InterruptReason != CoreWebView2DownloadInterruptReason.UserCanceled) Stalled(item, why);
                return;
            }
            if (op.State != CoreWebView2DownloadState.Completed) return;
            if (ManualQueue.IsPresent(_downloadsDir, item.ArchiveName, item.Size))
            {
                item.Done = true;
                _refused.Clear(); // a file came through: Nexus gives links again
                NextAfterPause();
            }
            else
            {
                StatusText.Text = Loc.F("manual.wrongsize", Path.GetFileName(op.ResultFilePath));
                try { File.Delete(op.ResultFilePath); } catch { }
            }
        };
    }

    private void UpdateProgress()
    {
        var done = _items.Count(i => i.Done);
        ProgressText.Text = Loc.F("manual.progress", done, _items.Count);
        var pct = _items.Count == 0 ? 100 : done * 100 / _items.Count;
        Percent.Text = pct + "%";
        Fill.Width = ((FrameworkElement)Fill.Parent).ActualWidth * pct / 100.0;
        if (Fill.Background is not LinearGradientBrush { IsFrozen: true }) { var g = new LinearGradientBrush(ThemeColors.Pink, ThemeColors.Cyan, 0); g.Freeze(); Fill.Background = g; }
    }

    private void RenderQueue()
    {
        QueueList.Children.Clear();
        var start = Math.Max(0, _items.IndexOf(_current!) - 2);
        foreach (var i in _items.Skip(start).Take(40))
        {
            var isCurrent = i == _current;
            QueueList.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6),
                // iOS style (Design 11.12): the current file is a glass row, not pink (the one pink thing is the main button)
                Background = isCurrent ? (Brush)FindResource("SecondaryBg") : Brushes.Transparent,
                BorderBrush = (Brush)FindResource("GlassBorder"), BorderThickness = new Thickness(isCurrent ? 1 : 0),
                Child = new TextBlock
                {
                    Text = (i.Done ? "✓  " : isCurrent ? "●  " : "○  ") + i.ModName,
                    FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
                    Foreground = i.Done ? (Brush)FindResource("Link") : isCurrent ? (Brush)FindResource("Text") : (Brush)FindResource("Secondary"),
                },
            });
        }
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        _skipped.Add(_current);
        var next = _items.FirstOrDefault(i => !i.Done && !_skipped.Contains(i));
        if (next == null) { _skipped.Clear(); next = _items.FirstOrDefault(i => !i.Done); }
        if (next == null) return;
        _pauseTimer.Stop(); // Skip during a pause: the player does not want to wait
        _current = next;
        ClearRefusal();
        StatusText.Text = "";
        Open(_current);
        RenderQueue();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
