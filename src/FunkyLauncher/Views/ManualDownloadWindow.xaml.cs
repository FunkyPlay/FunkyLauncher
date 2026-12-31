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
    // 0.1.28: pages opened back to back with no pause
    // look like a robot to the site's protection. A short pause after each file, a long one after every LongEvery files.
    private readonly System.Windows.Threading.DispatcherTimer _pauseTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _pauseLeft, _inARow;
    private bool _longPause;
    // 0.1.28: a download that broke off or stopped moving was only written to the journal,
    // the window kept showing the old percent. Now: the page opens again once by itself, then the player is told and can retry.
    private CoreWebView2DownloadOperation? _op;
    private ManualItem? _opItem;
    private DateTime _lastBytes;
    private readonly DateTime _openedAt = DateTime.Now;
    private bool _cancelledByUs;
    private readonly HashSet<ManualItem> _autoRetried = new();
    internal static int StallSeconds = 60;
    /// <summary>(Support, two players: "no data for 60 s at N of N bytes", up to 30 times on one file): every byte is here and
    /// only the browser's "completed" is missing. Cancelling throws the whole file away, so it gets ten minutes to finish.</summary>
    internal static int FullWaitSeconds = 600;
    /// <summary>How long a download may be silent before it counts as stalled.</summary>
    internal static int QuietSeconds(long received, long size) => size > 0 && received >= size ? Math.Max(StallSeconds, FullWaitSeconds) : StallSeconds;
    // (support #572/#573: "every file breaks off"): files that broke off one after another with none coming through
    // in between. From ServerStallFiles of them on the window says it is the connection to Nexus' file server, not this file.
    private readonly HashSet<ManualItem> _stalledRow = new();
    private readonly HashSet<ManualItem> _fullSaid = new();
    internal static int ServerStallFiles = 3;
    // when Wabbajack said "Premium is required", the
    // window always offers "Log in again" (where the caller can start a new login: the install page), with the line
    // "Already have Premium? Log out and log in again with that account". Nothing is read from the page for it.
    /// <summary>The caller can start a new Nexus login after this window closes (the install page).</summary>
    public bool CanRelogin { get; init; }
    /// <summary>The player pressed "Log in again": the caller forgets Wabbajack's login and starts a new one.</summary>
    public bool ReloginAsked { get; private set; }
    internal static int ShortPause = 6, LongPause = 120, LongEvery = 25;

    // the steps of an author's page (PlayGround): which one the page is at, what went wrong, how far the file is
    private readonly System.Windows.Threading.DispatcherTimer _markTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string _mark = "", _alert = "", _stepsShown = "";
    private int _percent = -1;

    /// <summary>no "Tired? Close the window" while a file is being saved: closing then loses it.
    /// Hidden, not collapsed: the page must not jump.</summary>
    /// <summary>"Why mods are downloaded from Nexus", folded under the queue.</summary>
    private void Why_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var open = WhyText.Visibility != Visibility.Visible;
        WhyText.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        WhyHead.Text = Loc.T("manual.why") + (open ? " ▴" : " ▾");
    }

    private void Tired() => TiredText.Visibility = TiredShown(_op != null, _copying) ? Visibility.Visible : Visibility.Hidden;
    internal static bool TiredShown(bool saving, bool copying) => !saving && !copying;
    internal bool TiredOnScreen => TiredText.Visibility == Visibility.Visible;
    internal void CopyingForTests(bool on) { _copying = on; Tired(); }

    public bool AllDone => _items.Where(i => !i.Optional).All(i => i.Done);
    /// <summary>a translator's archive came in (the install runs again to put the translation in).</summary>
    public bool AnyOptionalDone => _items.Any(i => i.Optional && i.Done);

    public ManualDownloadWindow(List<ManualItem> items, string downloadsDir)
    {
        InitializeComponent();
        _items = items;
        _downloadsDir = downloadsDir;
        TitleText.Text = Loc.T("manual.title");
        HintText.Text = NexusHint();
        QueueTitle.Text = Loc.T("manual.queue");
        TiredText.Text = Loc.T("manual.tired");
        WhyText.Text = Loc.T("manual.why.text");
        WhyHead.Text = Loc.T("manual.why") + " ▾";
        SkipButton.Content = Loc.T("manual.skip");
        HelpHost.Content = HelpButtons.Make(this, report: true);
        CloseButton.Content = Loc.T("manual.close");
        RetryButton.Content = Loc.Lang == "en" ? "Try again" : "Повторить";
        _nexusWatch.Tick += async (_, _) => { CheckStall(); await CheckNexusRefusalAsync(); };
        ReloginButton.Content = Loc.T("manual.relogin");
        _downloadsWatch.Tick += async (_, _) => await TakeFromDownloadsAsync();
        _pauseTimer.Tick += (_, _) => PauseTick();
        _markTimer.Tick += async (_, _) => await MarkAsync();
        _netTimer.Tick += (_, _) => NetTick();
        // 0.1.28: the journal (and so the error report) tells Support how far the player got and why it stopped
        AppLog.Write($"manual window: {_items.Count(i => !i.Done)} of {_items.Count} files to download");
        Closed += (_, _) =>
        {
            _nexusWatch.Stop(); _downloadsWatch.Stop(); _pauseTimer.Stop(); _markTimer.Stop(); _netTimer.Stop();
            AppLog.Write($"manual window closed: {_items.Count(i => i.Done)} of {_items.Count} downloaded, broke off {_autoRetried.Count}, Nexus refused {_refused.Count}"
                         + (_current is { Done: false } c ? $", stopped at {c.ModName}" : ""));
        };
        // the launcher's own browser profile, so the Nexus login is remembered between runs
        _guard = new WebGuard(WebHost, SetupAsync, () => _current?.PageUrl, Loc.T("manual.outside.note"))
        {
            TryAgain = NetFailed,
            OpenedOutside = () => { _outside = true; _downloadsWatch.Start(); StatusText.Text = OutsideStatus(); },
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
        core.NavigationStarting += (_, e) => { _navId = e.NavigationId; _navUrl = e.Uri; };
        core.NewWindowRequested += (_, e) => { e.Handled = true; core.Navigate(e.Uri); };
        // the browser holds the second file of a page ("download multiple files?") until somebody answers: the window looked dead.
        // The three parts are what this window is for, and a file not asked for is refused here anyway. Only the current file's own page
        core.PermissionRequested += (_, e) =>
        {
            AppLog.Write($"manual window: the page asks for {e.PermissionKind}");
            if (e.PermissionKind != CoreWebView2PermissionKind.MultipleAutomaticDownloads || string.IsNullOrEmpty(_current?.Url)) return;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var from) || !Uri.TryCreate(_current.Url, UriKind.Absolute, out var page) || from.Host != page.Host) return;
            e.State = CoreWebView2PermissionState.Allow;
            e.SavesInProfile = false;
            e.Handled = true;
        };
        core.SourceChanged += (_, _) => AddressText.Text = core.Source;
        // after logging in Nexus lands on its home page — go back to the current mod's file page
        core.NavigationCompleted += async (_, e) =>
        {
            if (NetAnswered(core, e)) return;
            await PageFailedAsync(core, e);
            if (_current == null || !Uri.TryCreate(core.Source, UriKind.Absolute, out var u)) return;
            if (u.Host == "www.nexusmods.com" && u.AbsolutePath.Trim('/') is "" or "cyberpunk2077")
                core.Navigate(_current.PageUrl);
        };
        _nexusWatch.Start();
        _markTimer.Start();
        if (_current == null) Next(); else Open(_current);
        return Task.CompletedTask;
    }

    /// <summary>Opens a mod's page: in the built-in browser, or in the normal one after "Open in the normal browser".</summary>
    private void Open(ManualItem item)
    {
        NetStop();
        if (!_guard.Failed && Web.CoreWebView2 != null) { Web.CoreWebView2.Navigate(item.PageUrl); return; }
        if (!_outside)
        {
            // "Skip" over "The page didn't open" only moved the mark in the queue, the message stayed: the browser starts
            // again and SetupAsync opens the current mod
            if (_guard.Failed) _ = _guard.RetryAsync();
            return;
        }
        PlayService.OpenUrlOrCopy(item.PageUrl); // (#456–#458): never silent on a Windows without a default browser
    }

    // Support, four players in a week: files.nexus-cdn.com resets the connection before the first byte, the player got
    // "The page didn't open" at once and had to press "Slow download" again. The launcher now asks for the same address
    // again by itself: one request after each growing pause, the site's own page is not opened again. A file whose
    // server does not answer for hours exists too (seen in the journals), so the tries are few and "Skip" works meanwhile.
    internal static int[] NetPauses = { 5, 15, 30, 60 };
    internal static int NetAnswerSeconds = 90;
    private enum Net { None, Wait, Try, Saving }
    private readonly System.Windows.Threading.DispatcherTimer _netTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Net _net;
    private int _netTries, _netLeft;
    private string _netUrl = "", _navUrl = "";
    private ulong _navId;
    private ManualItem? _netItem;
    internal bool NetWaiting => _net is Net.Wait or Net.Try;
    internal int NetTries => _netTries;
    internal bool NetCovered => _guard.Covered;

    /// <summary>The connection broke or never came up; an answer of the site, a wrong certificate or a login are not that.</summary>
    internal static bool IsNet(CoreWebView2WebErrorStatus s) => s is CoreWebView2WebErrorStatus.ConnectionReset or CoreWebView2WebErrorStatus.Disconnected
        or CoreWebView2WebErrorStatus.CannotConnect or CoreWebView2WebErrorStatus.Timeout or CoreWebView2WebErrorStatus.ServerUnreachable
        or CoreWebView2WebErrorStatus.HostNameNotResolved or CoreWebView2WebErrorStatus.ErrorHttpInvalidServerResponse;

    /// <summary>WebGuard asks before it shows "The page didn't open". True = tried again after a pause.</summary>
    private bool NetFailed(CoreWebView2 core, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!IsNet(e.WebErrorStatus) || _current is not { Done: false }) return false;
        if (e.NavigationId != _navId) return true; // a late word about a page we have left: not the current mod's
        if (_op != null) return false;
        return NetNext(_navUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? _navUrl : _current.PageUrl, e.WebErrorStatus.ToString());
    }

    private bool NetNext(string url, string why)
    {
        if (_current == null) return false;
        if (_netItem != _current) { _netItem = _current; _netTries = 0; }
        if (_netTries >= NetPauses.Length)
        {
            AppLog.Write($"manual net: {_current.ModName}, {why}, all {NetPauses.Length} tries used, told the player");
            NetStop();
            _netTries = 0; // "Try again" of the player starts anew
            return false;
        }
        _netLeft = NetPauses[_netTries++];
        _netUrl = url;
        _net = Net.Wait;
        AppLog.Write($"manual net: {_current.ModName}, {why}, try {_netTries} of {NetPauses.Length} in {_netLeft} s, {(Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "?")}");
        ClearRefusal();
        StatusText.Text = "";
        NetCover();
        _netTimer.Start();
        return true;
    }

    private void NetCover()
    {
        var file = Uri.TryCreate(_netUrl, UriKind.Absolute, out var u) && u.Host.EndsWith("nexus-cdn.com", StringComparison.OrdinalIgnoreCase);
        // the page can be another site too (an author's own page): then its address is named
        var nexus = u == null || u.Host.EndsWith("nexusmods.com", StringComparison.OrdinalIgnoreCase);
        var title = file ? Loc.T("manual.net.title.file") : Loc.F("manual.net.title.page", nexus ? "Nexus" : u!.Host.Replace("www.", ""));
        if (_net == Net.Wait) _guard.Cover(title, Loc.F("manual.net.wait", Loc.InSeconds(_netLeft), _netTries, NetPauses.Length), Loc.T("manual.net.now"), NetTry);
        else if (_net == Net.Try) _guard.Cover(title, Loc.F("manual.net.try", _netTries, NetPauses.Length), working: true);
    }

    private void NetTick()
    {
        if (_guard.Failed || _current == null || _netItem != _current) { NetStop(); return; }
        if (_net == Net.Saving)
        {
            // the file broke off after it had started: the line under the page says what to do, the message must not say "downloading"
            if (_pauseTimer.IsEnabled) return; // PauseText keeps the message
            if (_op == null && RetryButton.Visibility == Visibility.Visible) { _netTimer.Stop(); _guard.Cover(Loc.T("manual.net.broke"), StatusText.Text); }
            return;
        }
        if (--_netLeft > 0) { if (_net == Net.Wait) NetCover(); return; }
        if (_net == Net.Wait) { NetTry(); return; }
        // the try got no answer at all
        if (NetNext(_netUrl, "no answer")) return;
        _guard.Show(WebGuard.Fail.Page, CoreWebView2WebErrorStatus.Timeout.ToString());
    }

    private void NetTry()
    {
        if (_net != Net.Wait || Web.CoreWebView2 == null) return;
        _net = Net.Try;
        _netLeft = NetAnswerSeconds;
        NetCover();
        Web.CoreWebView2.Navigate(_netUrl);
    }

    /// <summary>What came of a try. True = nothing more to do with this answer.</summary>
    private bool NetAnswered(CoreWebView2 core, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.NavigationId != _navId) return false;
        if (e.IsSuccess && _net == Net.None) _netTries = 0;
        if (_net != Net.Try) return _net is Net.Wait;
        // the answer became a download (OnDownloadStarting has it), or it was called off: a short wait, then the next try
        if (e.WebErrorStatus is CoreWebView2WebErrorStatus.ConnectionAborted or CoreWebView2WebErrorStatus.OperationCanceled && e.HttpStatusCode == 0)
        { _netLeft = Math.Min(_netLeft, 10); return false; }
        if (!e.IsSuccess && e.HttpStatusCode == 0) return false; // WebGuard has taken it
        var page = _netUrl == _current?.PageUrl;
        AppLog.Write($"manual net: try {_netTries} answered, http {e.HttpStatusCode}");
        NetStop();
        if (e.IsSuccess) _netTries = 0;
        if (page || e.IsSuccess || _current == null) return false;
        Open(_current); // the file's link is no longer good: a new one from the mod's page
        return true;
    }

    /// <summary>The download began after a try: the page under the message is the browser's error page, so the message stays till the next mod.</summary>
    private void NetSaving()
    {
        if (_net == Net.None) return;
        AppLog.Write($"manual net: try {_netTries} gave the file");
        _net = Net.Saving;
        _netTimer.Start();
        _guard.Cover(Loc.T("manual.net.saving"), Loc.T("manual.net.saving.text"));
    }

    private void NetStop()
    {
        _netTimer.Stop();
        _net = Net.None;
        _guard.Uncover();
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
        // (Neon 0.1.12: some archives are known by size and hash, but not by the name Nexus gives them): a file that
        // came into Downloads after this window opened, with the same extension and the exact size of exactly one
        // waiting mod, is that mod's archive; the hash is checked at the install as for every archive
        try
        {
            var taken = found.Select(x => x.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var waiting = _items.Where(i => !i.Done && i.ArchiveName.Length > 0 && i.Size > 0 && !found.Any(f => f.Item == i)).ToList();
            foreach (var f in new DirectoryInfo(downloads).EnumerateFiles().Where(f => f.LastWriteTime >= _openedAt && !taken.Contains(f.FullName)))
            {
                // a second copy, "Starfield.part1 (1).rar" (parts 1 and 2 have one size, the size alone cannot tell them apart)
                if (waiting.FirstOrDefault(i => i.Size == f.Length && i.ArchiveName.Equals(SiteFile.Clean(f.Name), StringComparison.OrdinalIgnoreCase)) is { } named)
                { found.Add((named, f.FullName)); waiting.Remove(named); continue; }
                var same = waiting.Where(i => i.Size == f.Length && Path.GetExtension(i.ArchiveName).Equals(f.Extension, StringComparison.OrdinalIgnoreCase)).ToList();
                if (same.Count == 1) { found.Add((same[0], f.FullName)); waiting.Remove(same[0]); }
            }
        }
        catch (Exception ex) { AppLog.Write("manual download by size: " + ex.Message); }
        if (found.Count == 0) return;
        _copying = true; Tired();
        try
        {
            foreach (var (item, file) in found)
            {
                StatusText.Text = Loc.F("manual.saving", item.ArchiveName, 100);
                var target = Path.GetFullPath(Path.Combine(_downloadsDir, item.ArchiveName.Replace('/', Path.DirectorySeparatorChar)));
                try
                {
                    await Task.Run(() => { SafeFile.CreateDir(Path.GetDirectoryName(target)!); if (!ManualQueue.IsPresent(_downloadsDir, item.ArchiveName, item.Size)) SafeFile.Copy(file, target); });
                    item.Done = true;
                    AppLog.Write("manual download taken from Downloads: " + item.ArchiveName);
                }
                catch (Exception ex) { AppLog.Write("manual download copy failed: " + ex.Message); }
            }
            var wasCurrent = _current is { Done: true };
            if (wasCurrent) NextAfterPause(); else { UpdateProgress(); RenderQueueSafe(); }
            if (_current != null && !_pauseTimer.IsEnabled) StatusText.Text = OutsideStatus();
        }
        finally { _copying = false; Tired(); }
    }

    /// <summary>--shots test only: another "Downloads" folder, and the "normal browser" mode without opening a browser.</summary>
    internal static string? DownloadsForTests;
    internal void OutsideForTests() { _outside = true; _downloadsWatch.Start(); }
    internal bool WebFailed => _guard.Failed;

    private void RenderQueueSafe() { if (_current != null) RenderQueue(); }

    /// <summary>Looks at the page text for Nexus's "could not give the download link" error and explains it in the status line.</summary>
    private async Task CheckNexusRefusalAsync()
    {
        if (_current == null || Web.CoreWebView2 == null || _refusalShown || !string.IsNullOrEmpty(_current.Url)) return; // Nexus pages only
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
            ? (en ? "Nexus is not giving download links right now. The modlist is fine. Press \"Continue later\" and come back in 30–60 minutes: the download continues from this place."
                  : "Nexus сейчас не выдаёт ссылки на файлы. Со сборкой всё в порядке. Нажми «Продолжить позже» и вернись через 30–60 минут: продолжим с этого места.")
            : (en ? "Nexus did not give the download link for this file: this is on its side, the modlist is fine. Press \"Try again\" or \"Skip\"; what is downloaded stays."
                  : "Nexus не выдал ссылку на этот файл: это на его стороне, со сборкой всё в порядке. Нажми «Повторить» или «Пропустить»: скачанное сохранено.");
        RetryButton.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// 0.1.28: the page of the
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
            if (string.IsNullOrEmpty(_current.Url)) // the text of an author's page is not read, its answer code is enough
                text = await core.ExecuteScriptAsync("((document.body&&document.body.innerText)||'').slice(0,3000).toLowerCase()");
        }
        catch { }
        if (text.Contains("just a moment") || text.Contains("verify you are human") || text.Contains("checking your browser")) return;
        // "Nexus limited visits" only on a real 429 or an error page that says "too many requests"
        var limited = code == 429 || (code >= 400 && text.Contains("too many requests"));
        string? msg = null;
        if (limited) msg = Loc.F("manual.limit", code, Kept(" "));
        else if (code >= 500) msg = Loc.F("manual.nonet", code, Kept(" "));
        AppLog.Write($"manual page {(_items.IndexOf(_current) + 1)}/{_items.Count} {_current.ModName}: http {code}, {(e.IsSuccess ? "ok" : e.WebErrorStatus.ToString())}{(msg != null ? " — told the player" : "")}");
        if (msg == null) return;
        if (!string.IsNullOrEmpty(_current.Url)) msg = Loc.F("manual.site.error", code, RetryButton.Content); // not Nexus: its name must not be there
        _refusalShown = true;
        StatusText.Text = msg;
        RetryButton.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// "downloaded files are kept" only while it is true — every file this window downloaded is still in the
    /// folder with its size. Otherwise the sentence is left out.
    /// </summary>
    private string Kept(string form)
    {
        // "downloaded files are kept" only when at least one file is downloaded
        var done = _items.Where(i => i.Done && i.ArchiveName.Length > 0).ToList();
        var ok = done.Count > 0 && done.All(i => ManualQueue.IsPresent(_downloadsDir, i.ArchiveName, i.Size));
        return !ok ? "" : Loc.T(form switch { "again" => "manual.kept.again", "already" => "manual.kept", _ => "manual.kept.short" });
    }

    /// <summary>how many times one file is continued in place before the player is asked (see TryResume).</summary>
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
            _op = op; _opItem = item; _lastBytes = DateTime.Now; Tired();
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
            var full = item.Size > 0 && op.BytesReceived >= item.Size;
            if ((DateTime.Now - _lastBytes).TotalSeconds < QuietSeconds(op.BytesReceived, item.Size))
            {
                if (_fullSaid.Add(item)) AppLog.Write($"manual download: {item.ArchiveName}, all {item.Size} bytes are here, waiting for the browser to finish (up to {FullWaitSeconds} s)");
                StatusText.Text = Loc.F("manual.full.wait", item.ArchiveName);
                return;
            }
            AppLog.Write($"manual download stalled: {item.ArchiveName}, no data for {QuietSeconds(op.BytesReceived, item.Size)} s at {op.BytesReceived} of {item.Size} bytes");
            var tries = _resumed.TryGetValue(item, out var t) ? t : 0;
            if (tries < ResumeTries && !full) // nothing is left to continue when every byte is here
            {
                op.Pause(); // reported as Interrupted/UserPaused, which the state handler leaves alone
                if (TryResume(op, item, Loc.F("manual.stalled.why.idle", StallSeconds))) return;
            }
            _op = null; Tired();
            _cancelledByUs = true;
            op.Cancel();
        }
        catch { return; }
        Stalled(item, Loc.F("manual.stalled.why.idle", StallSeconds));
    }

    /// <summary>The file did not come: the first time the page opens again by itself, then the player decides (Try again).</summary>
    private void Stalled(ManualItem item, string why, CoreWebView2DownloadInterruptReason reason = CoreWebView2DownloadInterruptReason.None)
    {
        if (item != _current || item.Done) return;
        // (support): the file could not be written: neither the network nor Nexus, and the player must hear that
        if (DiskText(reason, item) is { } text)
        {
            AppLog.Write($"manual download: {item.ArchiveName} not saved ({why}), {(_viaOwn ? "next through the launcher's own folder" : "waiting for the player")}");
            _refusalShown = true;
            StatusText.Text = text;
            RetryButton.Visibility = Visibility.Visible;
            return;
        }
        _stalledRow.Add(item);
        if (string.IsNullOrEmpty(item.Url) && _stalledRow.Count >= ServerStallFiles)
        {
            // several files in a row got nothing: say it is the connection to Nexus' file server; the player retries
            // or continues later (opening the page again by itself would only break off once more)
            _autoRetried.Add(item);
            AppLog.Write($"manual download: {item.ArchiveName} broke off ({why}), {_stalledRow.Count} files in a row without data — the connection to Nexus' file server, waiting for the player");
            _refusalShown = true;
            StatusText.Text = Loc.F("manual.stalled.server", _stalledRow.Count, why, Kept("short"));
            RetryButton.Visibility = Visibility.Visible;
            return;
        }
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

    /// <summary>Windows or an antivirus does not let the browser write into the archives folder (the launcher itself
    /// could: it had put Mod Organizer there). From then on files are saved into the launcher's own folder and the launcher moves them.</summary>
    private bool _viaOwn;
    private static string OwnFolder => Path.Combine(AppConfig.DataDir, "manual-downloads");

    private string? DiskText(CoreWebView2DownloadInterruptReason reason, ManualItem item)
    {
        var kind = DiskKind(reason);
        if (kind == "full") return Loc.F("manual.disk.full", Path.GetPathRoot(_viaOwn ? OwnFolder : _downloadsDir)?.TrimEnd('\\') ?? "");
        if (kind.Length == 0) return null;
        if (kind == "blocked" || _viaOwn || !RoomInOwn(item.Size)) return Loc.F("manual.denied.again", _downloadsDir);
        _viaOwn = true;
        return Loc.F("manual.denied", _downloadsDir);
    }

    /// <summary>Which reasons are about saving the file, not about the network. "denied": could not be written there, the launcher
    /// tries through its own folder; "blocked": an antivirus or a policy stopped the file itself, that is never gone around.</summary>
    internal static string DiskKind(CoreWebView2DownloadInterruptReason reason) => reason switch
    {
        CoreWebView2DownloadInterruptReason.FileNoSpace => "full",
        CoreWebView2DownloadInterruptReason.FileAccessDenied or CoreWebView2DownloadInterruptReason.FileFailed
            or CoreWebView2DownloadInterruptReason.FileTransientError => "denied",
        CoreWebView2DownloadInterruptReason.FileMalicious or CoreWebView2DownloadInterruptReason.FileBlockedByPolicy
            or CoreWebView2DownloadInterruptReason.FileSecurityCheckFailed => "blocked",
        _ => "",
    };

    private static bool RoomInOwn(long size)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(OwnFolder))!).AvailableFreeSpace > size + (1L << 30); }
        catch { return false; }
    }

    /// <summary>The finished file goes from the launcher's own folder to the archives folder. Null = done, else the reason.</summary>
    internal static async Task<string?> MoveIn(string from, string to)
    {
        for (var i = 0; ; i++)
            try
            {
                await Task.Run(() => { SafeFile.CreateDir(Path.GetDirectoryName(to)!); SafeFile.Move(from, to, overwrite: true); });
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i < 4) { await Task.Delay(400); continue; } // an antivirus may still be reading the new file
                AppLog.Write($"manual download: {from} not moved to {to}: {ex.GetType().Name}: {ex.Message}");
                return ex.Message;
            }
    }

    private void ClearRefusal()
    {
        _refusalShown = false;
        RetryButton.Visibility = Visibility.Collapsed;
    }

    private string OutsideStatus() => Loc.T(string.IsNullOrEmpty(_current?.Url) ? "manual.outside.status" : "manual.outside.status.site");

    /// <summary>Outlines the next button on the page and makes its step bold (see <see cref="SiteFile.MarkScript"/>).</summary>
    private async Task MarkAsync()
    {
        if (_current is not { HasSteps: true, PageMark: true, Done: false } c || _guard.Failed || Web.CoreWebView2 == null || _percent >= 0 || _pauseTimer.IsEnabled) return;
        if (!Uri.TryCreate(Web.CoreWebView2.Source, UriKind.Absolute, out var at) || !Uri.TryCreate(c.Url, UriKind.Absolute, out var page) || at.Host != page.Host) return;
        string got;
        try { got = (await Web.CoreWebView2.ExecuteScriptAsync(SiteFile.MarkScript(c.ArchiveName))).Trim('"'); }
        catch { return; }
        if (c != _current || got == _mark) return;
        _mark = got;
        RenderSteps();
    }

    /// <summary>what to press for the current file, beside the page, always in view.</summary>
    private void RenderSteps()
    {
        var on = _current is { HasSteps: true };
        StepsCard.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        LeftColumn.Width = new GridLength(on ? 388 : 300);
        RetryButton.Style = (Style)FindResource(on ? "SecondaryButton" : "MainButton"); // the steps are the main thing here, not this button
        RetryButton.Content = on ? Loc.T("manual.pg.again") : Loc.Lang == "en" ? "Try again" : "Повторить";
        if (_current is not { HasSteps: true } c) { _stepsShown = ""; return; }
        var saving = _percent >= 0 || _pauseTimer.IsEnabled;
        RetryButton.Visibility = saving ? Visibility.Collapsed : Visibility.Visible;
        var key = $"{c.ArchiveName}|{_mark}|{_alert}|{_percent}|{_pauseTimer.IsEnabled}";
        if (key == _stepsShown) return;
        _stepsShown = key;
        TodoCard.Frame(StepsCard);
        StepsList.Children.Clear();
        TextBlock Add(string text, double size, bool bold = false, double top = 0, string color = "Text")
        {
            var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = (Brush)FindResource(color) };
            StepsList.Children.Add(t);
            return t;
        }
        if (saving)
        {
            Add(_percent >= 0 ? Loc.F("manual.pg.saving", c.ArchiveName, _percent) : Loc.F("manual.pg.saved", c.ArchiveName), 18, bold: true);
            Add(Loc.T(_percent >= 0 ? "manual.pg.saving.hint" : "manual.pg.saved.hint"), 14.5, top: 8);
            return;
        }
        Add(Loc.F("manual.pg.title", c.ArchiveName, SiteFile.Size(c.Size, Loc.Lang)), 18, bold: true);
        if (_alert.Length > 0) Add(_alert, 14.5, bold: true, top: 8, color: "PcWarning");
        else Add(Loc.T("manual.pg.ad"), 14.5, top: 8); // a full-page advert opens over the files
        var step = _mark switch { "row" => 1, "noauth" or "wait" => 2, "arrow" or "file" => 3, _ => 0 };
        var texts = new[] { Loc.F("manual.pg.s1", c.PageRow!), Loc.T("manual.pg.s2"), Loc.T("manual.pg.s3"), Loc.T("manual.pg.s4") };
        for (var n = 1; n <= texts.Length; n++)
        {
            var row = new DockPanel { Margin = new Thickness(0, n == 1 ? 12 : 9, 0, 0) };
            var num = new TextBlock { Text = n + ".", Width = 22, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("PcWarning") };
            DockPanel.SetDock(num, Dock.Left);
            row.Children.Add(num);
            row.Children.Add(new TextBlock { Text = texts[n - 1], FontSize = 14.5, TextWrapping = TextWrapping.Wrap, FontWeight = n == step ? FontWeights.SemiBold : FontWeights.Normal });
            StepsList.Children.Add(row);
        }
        if (step > 0 && _mark != "wait") Add(Loc.T("manual.pg.mark"), 13, top: 10, color: "PcWarning");
        Add(c.SkipFile is { Length: > 0 } skip ? Loc.F("manual.pg.not", skip) : Loc.T("manual.pg.not.login"), 13, top: 10, color: "Secondary");
        Add(Loc.F("manual.pg.nothing", Loc.T("manual.pg.again")), 13, top: 6, color: "Secondary");
    }

    /// <summary>A file that is not the one asked for: said in the steps (or in the line under the page), nothing is saved.</summary>
    private void Tell(string text)
    {
        if (_current is { HasSteps: true }) { _alert = text; StatusText.Text = ""; RenderSteps(); }
        else StatusText.Text = text;
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        ClearRefusal();
        StatusText.Text = "";
        _alert = ""; _mark = "";
        Open(_current);
        RenderSteps();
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
        RenderSteps();
    }

    private void PauseTick()
    {
        if (--_pauseLeft > 0) { PauseText(); return; }
        _pauseTimer.Stop();
        Next();
    }

    private void PauseText()
    {
        StatusText.Text = _longPause
            ? Loc.F("manual.pause.long", _inARow, _pauseLeft >= 60 ? $"{_pauseLeft / 60}:{_pauseLeft % 60:00}" : $"{_pauseLeft} {(Loc.Lang == "en" ? "s" : "с")}")
            : Loc.F("manual.pause", _pauseLeft);
        if (_net == Net.Saving) _guard.Cover(StatusText.Text, ""); // not "downloading" any more, and the same seconds as the line below
    }

    /// <summary>The hint over the Nexus page. "Nexus asks for Premium" only after Nexus really refused (Wabbajack:
    /// "Premium is required"). (support #581, "I have Premium but files do not download by themselves"): when it was
    /// not the account (tries failed, another file, a game Wabbajack does not know), the window no longer says "free account".
    /// the cookies line after it.</summary>
    private static bool PremiumAsked => AddonService.ManualReason == AddonService.ManualWhy.Premium || AddonService.PremiumRefused;

    private static string NexusHint() =>
        (PremiumAsked
            ? Loc.T("manual.hint.premium") + " " + Loc.T("manual.hint.haspremium")
            : Loc.T("manual.hint.failed"))
        + " " + Loc.T("manual.hint.cookies");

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
        // "Nexus asks for Premium" only after Nexus really refused (Wabbajack: "Premium is required")
        HintText.Text = _current.HasSteps ? "" : !string.IsNullOrEmpty(_current.Url) ? Loc.T("manual.hint.site") : NexusHint();
        _alert = ""; _mark = "";
        ReloginButton.Visibility = CanRelogin && PremiumAsked && string.IsNullOrEmpty(_current.Url) ? Visibility.Visible : Visibility.Collapsed;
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
        var total = (long)(e.DownloadOperation.TotalBytesToReceive ?? 0);
        if (!string.IsNullOrEmpty(item.Url))
        {
            var (what, match) = SiteFile.Match(_items, item, suggested, total);
            AppLog.Write($"manual site file: {suggested}, {total} bytes: {what}{(match != null ? " " + match.ArchiveName : "")}, asked for {item.ArchiveName}");
            // pressed twice: the first one goes on
            var busy = what == SiteFile.Verdict.Take && match == _opItem && _op is { State: CoreWebView2DownloadState.InProgress };
            if (what != SiteFile.Verdict.Take || busy)
            {
                e.Cancel = true;
                e.Handled = true;
                if (busy) StatusText.Text = Loc.F("manual.site.busy", match!.ArchiveName);
                else Tell(what switch
                {
                    SiteFile.Verdict.Torrent => Loc.T("manual.site.torrent"),
                    SiteFile.Verdict.Already => Loc.F("manual.site.already", match!.ArchiveName, item.ArchiveName),
                    _ => Loc.F("manual.site.wrong", SiteFile.Clean(suggested), item.ArchiveName),
                });
                return;
            }
            item = match!;
            if (item.ArchiveName.Length == 0)
            {
                item.ArchiveName = suggested;
                if (item.Key != null) NameMap.Set(_downloadsDir, item.Key, suggested);
            }
        }
        // a full Windows path with backslashes only: WebView2 never writes to a ResultFilePath with "/" in it (0%, #336)
        var target = Path.GetFullPath(Path.Combine(_downloadsDir, item.ArchiveName.Replace('/', Path.DirectorySeparatorChar)));
        // newer Nexus files are kept under their site path ("06/67/0a/<id>"): the sub-folders must exist, or WebView2
        // never starts writing and the window sits at 0%
        var own = _viaOwn && RoomInOwn(item.Size) ? Path.Combine(OwnFolder, Path.GetFileName(target)) : null;
        SafeFile.CreateDir(Path.GetDirectoryName(own ?? target)!);
        e.ResultFilePath = own ?? target;
        AppLog.Write("manual download to " + (own ?? target));
        e.Handled = true; // hide the browser's own download bubble
        var op = e.DownloadOperation;
        _op = op; _opItem = item; _lastBytes = DateTime.Now; _cancelledByUs = false; Tired();
        NetSaving();
        if (item.HasSteps) { _alert = ""; _percent = 0; RenderSteps(); }
        op.BytesReceivedChanged += (_, _) =>
        {
            if (op != _op) return; // a download we cancelled (stalled) still reports: its old percent must not cover the message
            _lastBytes = DateTime.Now;
            var pct = item.Size > 0 ? (int)(op.BytesReceived * 100 / item.Size) : 0;
            StatusText.Text = item.HasSteps ? "" : Loc.F("manual.saving", item.ArchiveName, Math.Min(100, pct)); // the card says it
            if (item.HasSteps && pct != _percent) { _percent = Math.Min(100, pct); RenderSteps(); }
        };
        op.StateChanged += async (_, _) =>
        {
            if (op.State != CoreWebView2DownloadState.InProgress && _op == op) { _op = null; Tired(); }
            if (op.State != CoreWebView2DownloadState.InProgress && _op == null) { _percent = -1; _mark = ""; RenderSteps(); }
            if (op.State == CoreWebView2DownloadState.Interrupted)
            {
                AppLog.Write($"manual download interrupted: {item.ArchiveName} ({op.InterruptReason}, {op.BytesReceived} of {item.Size} bytes) → {op.ResultFilePath}");
                if (_cancelledByUs) { _cancelledByUs = false; return; } // our own cancel after a stall: Stalled already ran
                if (op.InterruptReason == CoreWebView2DownloadInterruptReason.UserPaused) return; // our pause before a resume
                var reason = op.InterruptReason.ToString();
                var why = reason.StartsWith("Network") ? Loc.T("manual.stalled.why.net")
                    : reason.StartsWith("Server") ? Loc.T("manual.stalled.why.server") : reason;
                // a 3.6 GB voice-over broke off and the player had to start from zero: WebView2 can continue the
                // same file from the byte it stopped at (Range), so the launcher does that itself a few times first
                if ((reason.StartsWith("Network") || reason.StartsWith("Server")) && TryResume(op, item, why)) return;
                if (op.InterruptReason != CoreWebView2DownloadInterruptReason.UserCanceled) Stalled(item, why, op.InterruptReason);
                return;
            }
            if (op.State != CoreWebView2DownloadState.Completed) return;
            if (own != null && await MoveIn(own, target) != null)
            {
                _refusalShown = true;
                StatusText.Text = Loc.F("manual.denied.again", _downloadsDir);
                RetryButton.Visibility = Visibility.Visible;
                try { SafeFile.Delete(own); } catch { }
                return;
            }
            if (ManualQueue.IsPresent(_downloadsDir, item.ArchiveName, item.Size))
            {
                item.Done = true;
                _refused.Clear(); // a file came through: Nexus gives links again
                _stalledRow.Clear(); // and the file server answers
                NextAfterPause();
            }
            else
            {
                // the file's own name, not the one we saved it under; "Slow download" is a Nexus button
                long got = 0;
                try { got = new FileInfo(target).Length; } catch { }
                AppLog.Write($"manual download refused: {suggested} saved as {item.ArchiveName}, {got} bytes, must be {item.Size}");
                if (string.IsNullOrEmpty(item.Url)) StatusText.Text = Loc.F("manual.wrongsize", suggested);
                else Tell(Loc.F("manual.site.size", suggested, SiteFile.Size(got, Loc.Lang), SiteFile.Size(item.Size, Loc.Lang), RetryButton.Content));
                RetryButton.Visibility = Visibility.Visible;
                try { SafeFile.Delete(target); } catch { }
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
        RenderSteps();
        foreach (var i in _items.Skip(start).Take(40))
        {
            var isCurrent = i == _current;
            QueueList.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6),
                // iOS style: the current file is a glass row, not pink (the one pink thing is the main button)
                Background = isCurrent ? (Brush)FindResource("SecondaryBg") : Brushes.Transparent,
                BorderBrush = (Brush)FindResource("GlassBorder"), BorderThickness = new Thickness(isCurrent ? 1 : 0),
                Child = new TextBlock
                {
                    Text = (i.Done ? "✓  " : isCurrent ? "●  " : "○  ") + (i.HasSteps ? $"{i.ArchiveName}, {SiteFile.Size(i.Size, Loc.Lang)}" : i.ModName),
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
        _alert = ""; _mark = "";
        Open(_current);
        RenderQueue();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Shots: the window in one of the new states, whatever the page shows.</summary>
    internal void ShotState(string state)
    {
        _refusalShown = true;
        ReloginButton.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
        StatusText.Text = "";
        switch (state)
        {
            case "failed": HintText.Text = Loc.T("manual.hint.failed") + " " + Loc.T("manual.hint.cookies"); break;
            case "premium": HintText.Text = Loc.T("manual.hint.premium") + " " + Loc.T("manual.hint.haspremium") + " " + Loc.T("manual.hint.cookies"); ReloginButton.Visibility = Visibility.Visible; break;
            case "server":
                HintText.Text = Loc.T("manual.hint.failed") + " " + Loc.T("manual.hint.cookies");
                StatusText.Text = Loc.F("manual.stalled.server", 3, Loc.F("manual.stalled.why.idle", StallSeconds), Kept("short"));
                RetryButton.Visibility = Visibility.Visible;
                break;
        }
    }

    private void Relogin_Click(object sender, RoutedEventArgs e)
    {
        AppLog.Write("manual window: the player asked to log in to Nexus again");
        ReloginAsked = true;
        Close();
    }
}
