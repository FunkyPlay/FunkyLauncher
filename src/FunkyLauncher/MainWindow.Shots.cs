using FunkyLauncher.Core;
// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FunkyLauncher.Services;

namespace FunkyLauncher;

/// <summary>
/// Developer tool for the design team: FunkyLauncher.exe --shots [folder]
/// Saves a PNG of the main pages (RU and EN), then closes. The window is drawn off-screen, nothing is clicked,
/// window position is not saved. Use a separate data folder (FUNKYLAUNCHER_DATA) to show a prepared state.
/// </summary>
public partial class MainWindow
{
    private bool _shotsMode;

    /// <summary>links-&lt;lang&gt;.txt — every address the launcher opens in this language, with the catalog as loaded.</summary>
    private async Task WriteLinkReportAsync(string dir, string lang)
    {
        try
        {
            var wait = "обновление каталога не запускалось";
            if (_catalogRefresh is { } t)
                wait = await Task.WhenAny(t, Task.Delay(60000)) == t ? "отчёт после обновления каталога" : "обновление каталога не закончилось за 60 с";
            SafeFile.WriteAllText(Path.Combine(dir, $"links-{lang}.txt"), LinkReport.Build(Settings, wait), new System.Text.UTF8Encoding(true));
        }
        catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-links: {e}\n"); }
    }
    // FUNKYLAUNCHER_SHOTS_PX=2560x1440: exact picture size for video. The layout stays 1280 wide (as on a usual screen),
    // the picture is drawn larger; the base pages get the given height, the "full" pages stay taller.
    private double _shotScale, _shotBaseHeight = 800, _shotW = 1280;
    public bool ShotsMode => _shotsMode;

    private void SetupShots(string[] args)
    {
        var k = Array.IndexOf(args, "--shots");
        if (k < 0) return;
        _shotsMode = true;
        var dir = k + 1 < args.Length && !args[k + 1].StartsWith("--")
            ? args[k + 1]
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Funky Launcher shots", DateTime.Now.ToString("yyyy-MM-dd_HH-mm"));
        SafeFile.CreateDir(dir);
        WindowState = WindowState.Normal;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 1280; Height = 800;
        Left = -30000; Top = -30000;
        ShowInTaskbar = false;
        ShowActivated = false;
        var px = (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_PX") ?? "").Split('x');
        if (px.Length == 2 && int.TryParse(px[0], out var pw) && int.TryParse(px[1], out var ph) && pw >= 1280 && ph >= 700)
        {
            _shotScale = pw / 1280.0;
            _shotBaseHeight = Math.Max(700, ph / _shotScale);
        }
        // FUNKYLAUNCHER_SHOTS_LAYOUT=3840x2160 lays the window out at that size itself, 1:1
        var lay = (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_LAYOUT") ?? "").Split('x');
        if (lay.Length == 2 && int.TryParse(lay[0], out var lw) && int.TryParse(lay[1], out var lh) && lw >= 1000 && lh >= 700)
        {
            _shotScale = 1; _shotW = lw; _shotBaseHeight = lh; Width = lw; Height = lh;
        }
        ContentRendered += async (_, _) => await TakeShotsAsync(dir);
    }

    /// <summary>FUNKYLAUNCHER_SHOTS_LANGS=en: only the English pictures.</summary>
    private static string[] ShotLangs() =>
        (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_LANGS") ?? "") is { Length: > 0 } l ? l.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : new[] { "ru", "en" };

    private async Task TakeShotsAsync(string dir)
    {
        var startLang = Core.Loc.Lang;
        // the window frame takes a few pixels: with an exact picture size the content itself must be 1280 wide
        double dw = 0, dh = 0;
        if (_shotScale > 0 && Content is FrameworkElement root0)
        {
            root0.UpdateLayout();
            var ls0 = root0.LayoutTransform?.Value.M11 ?? 1; // the big-window scale draws the content larger
            dw = Width - root0.ActualWidth * ls0; dh = Height - root0.ActualHeight * ls0;
            Width = _shotW + dw;
        }
        // only the "Build it yourself" list of Starfield "Funky" and its windows, RU and EN
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_CUSTOM") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotCustomAsync(dir, lang); } }
            finally
            {
                Core.Loc.Set(startLang);
                _exiting = true;
                Application.Current.Shutdown();
            }
            return;
        }
        // the home RU and EN, then with the site not answering (the kept news)
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_HOME") == "1")
        {
            try
            {
                foreach (var (lang, off) in new[] { ("ru", false), ("en", false), ("ru", true), ("en", true) })
                {
                    if (off) Environment.SetEnvironmentVariable("FUNKYLAUNCHER_NEWS_LOCAL", Path.Combine(dir, "_site-not-answering"));
                    if (off) SafeFile.CreateDir(Path.Combine(dir, "_site-not-answering"));
                    Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true;
                    NavHome.IsChecked = true;
                    Height = 1000 + dh;
                    _home.ReloadNews();
                    await Task.Delay(6000);
                    Save(Path.Combine(dir, $"{lang}-home{(off ? "-site-not-answering" : "")}.png"));
                    if (off || _home.FindName("WhatsNewCard") is not FrameworkElement card) continue;
                    // the whole "What's new" card, its end is below the window
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(card.ActualWidth * 2), (int)(card.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
                    var dv = new System.Windows.Media.DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        var r = new Rect(0, 0, card.ActualWidth, card.ActualHeight);
                        dc.DrawRectangle(System.Windows.Media.Brushes.Black, null, r);
                        dc.DrawRectangle(new System.Windows.Media.VisualBrush(card), null, r);
                    }
                    bmp.Render(dv);
                    var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using (var fs = SafeFile.Create(Path.Combine(dir, $"{lang}-whatsnew.png"))) png.Save(fs);
                }
            }
            catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), "home: " + e + "\n"); }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // "Простая установка": the screens of the new install, Fallout 4 and GTA V
        // the 26 new lines, one frame per place
        // the lines not yet shown to Funky that no other set shows, by the windows of the list
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_SHOW") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotShowAsync(dir, lang, dh); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") is { Length: > 0 })
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotTodoAsync(dir, lang, dh); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // PLAY while the game is still there: the two questions, the refusal, the corner messages
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_ALIVE") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); await ShotAliveAsync(dir, lang); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_NEWTEXTS") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotNewTextsAsync(dir, lang, dh); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // Neon Nights 2.51 from the profile Funky251: the new player's page and "Build it yourself"
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_251") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await Shot251Async(dir, lang, dh); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // the three lines about a held file, apart from the other frames
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_BUSY") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotBusyAsync(dir, lang, dh); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // (support #1242): Mod Organizer unpacked only in part, on test copies made beforehand in the data folder (mo2\<modlist>)
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_MO2") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotMo2Async(dir, lang, dh); } }
            catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), "mo2: " + e + "\n"); }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_EASY") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotEasyAsync(dir, lang, dh); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // a new player's whole path to Play, Fallout 4, numbered frames
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_NEWPLAYER") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotNewPlayerAsync(dir, lang, dh); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // the setup page as this data folder's player sees it: the real checks, nothing pressed
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_PAGE") == "1")
        {
            try
            {
                foreach (var lang in ShotLangs())
                {
                    Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true;
                    Height = 2300 + dh;
                    NavHome.IsChecked = true; ShowSetup();
                    await Task.Delay(9000); // the game search and the checks of this PC
                    Save(Path.Combine(dir, $"{lang}-page.png"));
                }
            }
            catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), "page: " + e + "\n"); }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // the QR codes of "About", at the end of the page
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_SUPPORT") == "1")
        {
            try
            {
                foreach (var lang in ShotLangs())
                {
                    Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true;
                    Height = _shotBaseHeight + dh;
                    NavHome.IsChecked = true; ShowAbout(); _about!.Refresh();
                    await Task.Delay(1500);
                    if (_about.Content is System.Windows.Controls.ScrollViewer sv) { sv.UpdateLayout(); sv.ScrollToEnd(); }
                    await Task.Delay(1200);
                    Save(Path.Combine(dir, $"{lang}-support.png"));
                    var wide = Width; Width = MinWidth; Height = MinHeight; _about.Refresh(); // the smallest window
                    await Task.Delay(1200);
                    if (_about.Content is System.Windows.Controls.ScrollViewer sm) { sm.UpdateLayout(); sm.ScrollToEnd(); }
                    await Task.Delay(800);
                    Save(Path.Combine(dir, $"{lang}-support-small.png"));
                    Width = wide;
                }
            }
            catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), "support: " + e + "\n"); }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // Fallout 4 0.1.7 — the cards, "Build it yourself" with only the required on, the BodySlide failure line
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_FO4") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotFo4Async(dir, lang, dh); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // the buttons of the build in the game, with and without a new version. Writes nothing:
        // it uses the made-up game folder an earlier GTABUILDS run left
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_GTABUTTONS") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotGtaButtonsAsync(dir, lang); } }
            catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"gtabuttons: {e}\n"); }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // measurements: both consent windows, the switches in Settings, the card after a game (wide and narrow)
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_MEASURE") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotMeasureAsync(dir, lang); } }
            catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"measure: {e}\n"); }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // "Match to my PC": the row on the page, the window, the small sheets, GTA V, on made-up hardware and folders
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_MATCH") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotMatchAsync(dir, lang, dh); } }
            catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"match: {e}\n"); }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // (GTA plan): the build cards of the GTA window and its "Build it yourself" list, on made-up game folders
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_GTABUILDS") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotGtaBuildsAsync(dir, lang); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        // the manual download window with translators' archives (RU+, a free account)
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_MANUALTR") == "1")
        {
            try { foreach (var lang in ShotLangs()) { Core.Loc.Set(lang); (lang == "en" ? LangEn : LangRu).IsChecked = true; await ShotManualTrAsync(dir, lang); } }
            finally { Core.Loc.Set(startLang); _exiting = true; Application.Current.Shutdown(); }
            return;
        }
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_GUIDE") == "1")
        {
            try { await GuideShotsAsync(dir, dh); }
            finally
            {
                Core.Loc.Set(startLang);
                _exiting = true;
                Application.Current.Shutdown();
            }
            return;
        }
        try
        {
            foreach (var lang in ShotLangs())
            {
                Core.Loc.Set(lang);
                (lang == "en" ? LangEn : LangRu).IsChecked = true; // the RU/EN switch in the side column
                await WriteLinkReportAsync(dir, lang); // the real addresses of this language (nothing is clicked)
                var pages = new (string Name, Action Show, double Height)[]
                {
                    ("01-home", () => NavHome.IsChecked = true, 800),
                    // the lower part of the home page on a big layout (news, What's new), as the player scrolls to it
                    ("01b-home-middle", () => { NavHome.IsChecked = true; if (_home.Content is System.Windows.Controls.ScrollViewer sv) { sv.UpdateLayout(); sv.ScrollToVerticalOffset(sv.ViewportHeight * 0.85); } }, 800),
                    ("01c-home-bottom", () => { NavHome.IsChecked = true; if (_home.Content is System.Windows.Controls.ScrollViewer sv) { sv.UpdateLayout(); sv.ScrollToEnd(); } }, 800),
                    ("02-home-full", () => NavHome.IsChecked = true, 3400),
                    ("03-library", () => { NavHome.IsChecked = true; NavLibrary.IsChecked = true; _library.ShowGrid(); }, 800), // the grid in both languages, not the page left open
                    ("03b-library-more", () => { NavHome.IsChecked = true; NavLibrary.IsChecked = true; _library.ShowDetails(); }, 800),
                    // the GTA "setup" is a modal window: it would stop the shots (it is shot by itself, g7)
                    ("04-setup", () => { if (Selected.Installer != "gta") ShowSetup(); }, 800),
                    ("05-setup-full", () => { if (Selected.Installer != "gta") ShowSetup(); }, 1240),
                    ("06-soft", () => NavSoft.IsChecked = true, 800),
                    ("07-tools", () => { NavTools.IsChecked = true; _tools.Refresh(); }, 800),
                    ("08-settings", () => { NavSettings.IsChecked = true; _settingsView.ScrollTop(); }, 800),
                    ("08b-settings-looks", () => { NavSettings.IsChecked = true; _settingsView.ShowLooks(); }, 1000), // themes, free
                    ("09-tools-backup", () => { NavTools.IsChecked = true; _tools.ShowBackup(); }, 1000),
                    ("10-tools-shoot", () => { NavTools.IsChecked = true; _tools.ShowShoot(); }, 1000),
                    ("11-tools-game", () => { NavTools.IsChecked = true; _tools.ShowGame(); }, 1000),
                    ("12-tools-pc", () => { NavTools.IsChecked = true; _tools.ShowPc(); _tools.RunPcCheck(); }, 1100),
                }.ToList();
                foreach (var t in Services.Build.BuildTools.List) // the free "Modlist" tools; "My saves", Settings
                    if (t.Group == "saves") pages.Add(("13s-saves-" + t.Id, () => { NavLibrary.IsChecked = true; _library.ShowTab("saves", t.Id); }, 1100));
                    else if (t.Group == "build") pages.Add(("13-build-" + t.Id, () => { if (Core.AppConfig.NexusEdition) { NavTools.IsChecked = true; _tools.ShowBuild(t.Id); } else { NavLibrary.IsChecked = true; _library.ShowTab("build", t.Id); } }, 1100)); // style v5: the Mods tab
                    else if (t.Group == "community") pages.Add(("13c-community-" + t.Id, () => ShowToolPage(t.Id), 1100)); // style v5: side-column pages
                    else if (t.Group == "gallery") pages.Add(("03c-library-gallery", () => { NavLibrary.IsChecked = true; _library.ShowTab("gallery"); }, 1400));
                    else if (t.Group == "settings") pages.Add(("08c-settings-" + t.Id, () => { NavSettings.IsChecked = true; _settingsView.ShowTool(t.Id); }, 1000));
                if (!Core.AppConfig.NexusEdition) pages.Add(("35-authors", () => ShowAuthors(), 1000)); // stage 4
                if (!Core.AppConfig.NexusEdition) pages.Add(("36-about", () => ShowAbout(), 1000)); // Funky (17)
                pages.Add(("03b-library-mods", () => { NavLibrary.IsChecked = true; _library.ShowTab("build"); }, 1000)); // the modlist page's tabs
                // an installed modlist — the coloured buttons, "Update to X" and the open "Other versions"
                pages.Add(("03e-library-installed", () => { if (Core.Catalog.Items.FirstOrDefault(x => x.Id == "fallout4") is { } fo) Select(fo); _library.ShowTab("overview"); _library.OpenOtherVersions(); }, 900));
                // the "by … · version … · …" line of every modlist (GTA V had an empty "version")
                // each Neon variant's own page (a tile opens its variant: the shot shows that one, the choice is put back after)
                var choices = new Dictionary<string, string>(Settings.VariantChoice);
                void Show(Core.Modlist lm) { if (Services.Variants.Has(lm)) Settings.VariantChoice[lm.TileId] = lm.Id; Select(lm); }
                foreach (var lm in Core.Catalog.Items.ToList())
                    pages.Add(("03h-lib-" + lm.Id, () => { NavLibrary.IsChecked = true; Show(lm); _library.ShowTab("overview"); }, 800));
                // the "More" block (full modlist text from the catalog) of every modlist that has one
                foreach (var lm in Core.Catalog.Items.Where(x => (x.Details?.ToString() ?? "").Length > 0).ToList())
                {
                    pages.Add(("03m-more-" + lm.Id, () => { NavLibrary.IsChecked = true; Show(lm); _library.ShowTab("overview"); _library.ShowDetails(); }, 2600));
                    if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_ONLY") is { Length: > 0 }) pages.Add(("03m2-more-end-" + lm.Id, () => { NavLibrary.IsChecked = true; Show(lm); _library.ShowTab("overview"); _library.ShowDetails(); Dispatcher.BeginInvoke(new Action(_library.ScrollPageToEnd), System.Windows.Threading.DispatcherPriority.Loaded); }, 2600));
                }
                pages.Add(("03n-variant-back", () => { Settings.VariantChoice.Clear(); foreach (var kv in choices) Settings.VariantChoice[kv.Key] = kv.Value; Settings.Save(); NavHome.IsChecked = true; _home.Refresh(); }, 900));
                // the read-only Mods tab of a modlist that is not installed yet. A modlist that is
                // really not installed in the test data first; if every one is installed, the first one is drawn as not installed
                // (shots only: the page is told so, nothing on disk or in the settings changes)
                var notInst = Core.Catalog.Items.Where(x => x.IsReleased && x.Installer != "gta" && Views.LibraryView.HasPreviewMods(x)).OrderBy(x => Settings.IsInstalled(x) ? 1 : 0).FirstOrDefault();
                if (notInst != null)
                    pages.Add(("03f-library-mods-notinstalled", () => { NavLibrary.IsChecked = true; _library.ShotNotInstalledId = notInst.Id; Select(notInst); _library.ShowTab("mods"); }, 1000));
                pages.Add(("03d-library-page", () => { NavLibrary.IsChecked = true; _library.ShowTab("overview"); }, 800)); // style v5: the modlist page (Overview); also back to Overview for the pages after
                // FUNKYLAUNCHER_SHOTS_ONLY=<part of a name>,… draws only those pages, nothing after them
                var only = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_ONLY") is { Length: > 0 } on ? on.Split(',') : null;
                if (only != null) pages = pages.Where(pg => only.Any(o => pg.Name.Contains(o, StringComparison.OrdinalIgnoreCase))).ToList();
                foreach (var (name, show, height) in pages)
                {
                    try
                    {
                        Height = (height == 800 ? _shotBaseHeight : height) + dh;
                        show();
                        await Task.Delay(name.EndsWith("-pc") ? 15000 : name.EndsWith("-space") || name.EndsWith("-gamewatch") || name.EndsWith("-move") || name.EndsWith("-graphics") ? 20000 : 3000); // news, checks and images load asynchronously
                        Save(Path.Combine(dir, $"{lang}-{name}.png"));
                    }
                    catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-{name}: {e}\n"); }
                    _library.ShotNotInstalledId = null; // only the one picture draws a modlist as not installed
                }
                if (only != null) continue;
                Height = _shotBaseHeight + dh;
                // the whole home page in one picture (taller than the screen, so its content is drawn by itself)
                try
                {
                    NavHome.IsChecked = true;
                    await Task.Delay(1500);
                    if (_home.Content is System.Windows.Controls.ScrollViewer hsv && hsv.Content is FrameworkElement hc)
                    {
                        var tall = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Width = hc.ActualWidth + 40, Padding = new Thickness(20) };
                        hsv.Content = null;
                        tall.Child = hc;
                        tall.Measure(new Size(tall.Width, double.PositiveInfinity));
                        tall.Arrange(new Rect(tall.DesiredSize));
                        tall.UpdateLayout();
                        await Task.Delay(500);
                        SaveElement(tall, Path.Combine(dir, $"{lang}-02b-home-whole.png"));
                        tall.Child = null;
                        hsv.Content = hc;
                    }
                }
                catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-home-whole: {e}\n"); }
                // 0.1.22: the home page in other accent colours (design checks), then back
                if (lang == "ru")
                {
                    var res = Application.Current.Resources;
                    var keep = new[] { "Pink", "PinkSoft", "Cyan" }.ToDictionary(k => k, k => res[k]);
                    foreach (var (tname, pink, soft, cyan) in new[] { ("sunset", "#FF8A3C", "#40210E", "#FFD166"), ("wasteland", "#E8C547", "#3A300F", "#7CE38B"), ("ocean", "#3C9DFF", "#10294A", "#5FF0D0"), ("ruby", "#FF3B5C", "#3F0F1A", "#FFC857"), ("cosmos", "#8B7BFF", "#221C4A", "#7AE8FF") })
                        try
                        {
                            res["Pink"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pink));
                            res["PinkSoft"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(soft));
                            res["Cyan"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(cyan));
                            NavHome.IsChecked = true;
                            _home.Refresh();
                            await Task.Delay(1500);
                            Save(Path.Combine(dir, $"theme-{tname}-home.png"));
                        }
                        catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"theme {tname}: {e}\n"); }
                    foreach (var (k, v) in keep) res[k] = v;
                    _home.Refresh();
                }
                // the "new version" window, with a sample release (what players will see at the next update)
                try
                {
                    var sample = new Services.LauncherUpdate.Release("0.1.9",
                        lang == "ru" ? "Что нового\n• Starfield: сборка в один клик\n• Funky Скрин: снимки и видео экрана\n• Установка программ в один клик"
                                     : "What's new\n• Starfield: one-click modlist\n• Funky Screen: screenshots and screen video\n• One-click program installs",
                        null, null);
                    // drawn without showing the window: its content is laid out at the window's width and saved
                    var uw = new Views.UpdateWindow(this, sample);
                    if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_UPDATE_BUSY") == "1") uw.ShotSay(Core.Loc.T("update.installing")); // stage 1
                    var body = (FrameworkElement)uw.Content;
                    uw.Content = null;
                    var holder = new System.Windows.Controls.Border { Background = (System.Windows.Media.Brush)FindResource("Bg"), Child = body, Width = uw.Width };
                    holder.Measure(new Size(holder.Width, double.PositiveInfinity));
                    holder.Arrange(new Rect(holder.DesiredSize));
                    holder.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(holder, Path.Combine(dir, $"{lang}-13-update-window.png"));
                }
                catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-update: {e}\n"); }
                // "Report a flaw" (0.1.15): the form and the thank-you screen
                try
                {
                    if (Views.FlawWindow.Target(Settings, Selected) is { } fm)
                    {
                        var (form, thanks, bg, fw) = Views.FlawWindow.ForShots(Settings, fm);
                        var (mform, mthanks, _, _) = Views.FlawWindow.ForShots(Settings, fm, "mod");
                        foreach (var (el, nm) in new[] { (form, "18-flaw-window"), (thanks, "18b-flaw-thanks"), (mform, "18c-mod-window"), (mthanks, "18d-mod-thanks") })
                        {
                            var holder = new System.Windows.Controls.Border { Background = bg, Child = el, Width = fw - 16 };
                            holder.Measure(new Size(holder.Width, double.PositiveInfinity));
                            holder.Arrange(new Rect(holder.DesiredSize));
                            holder.UpdateLayout();
                            await Task.Delay(300);
                            SaveElement(holder, Path.Combine(dir, $"{lang}-{nm}.png"));
                        }
                    }
                }
                catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-flaw: {e}\n"); }
                // 0.1.16: "How to install REDmod"
                try
                {
                    if (Core.Catalog.Find("neon-nights") is { } nn)
                    {
                        var tool = nn.RequiredTools?.FirstOrDefault() ?? new Core.RequiredTool { Name = new Core.LocText { Ru = "REDmod", En = "REDmod" } };
                        var (hb, hbg, hw) = Views.ToolHelpWindow.ForShots(tool, nn);
                        var holder = new System.Windows.Controls.Border { Background = hbg, Child = hb, Width = hw - 16 };
                        holder.Measure(new Size(holder.Width, double.PositiveInfinity));
                        holder.Arrange(new Rect(holder.DesiredSize));
                        holder.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(holder, Path.Combine(dir, $"{lang}-19-tool-help.png"));
                        // 0.1.22: "Mods of the modlist" (Neon Nights, the real base list)
                        var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, nn);
                        var mholder = new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh };
                        mholder.Measure(new Size(mholder.Width, mholder.Height));
                        mholder.Arrange(new Rect(mholder.DesiredSize));
                        mholder.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(mholder, Path.Combine(dir, $"{lang}-30-mods-window.png"));
                        foreach (var other in new[] { "starfield", "fallout4" })
                            if (Core.Catalog.Find(other) is { } om && Services.ModChoices.Items(Settings, om).Count > 0)
                            {
                                var (ob, obg, ow, oh) = Views.ModsWindow.ForShots(Settings, om);
                                var oholder = new System.Windows.Controls.Border { Background = obg, Child = ob, Width = ow, Height = oh };
                                oholder.Measure(new Size(oholder.Width, oholder.Height));
                                oholder.Arrange(new Rect(oholder.DesiredSize));
                                oholder.UpdateLayout();
                                await Task.Delay(300);
                                SaveElement(oholder, Path.Combine(dir, $"{lang}-30-mods-window-{other}.png"));
                            }
                        // 0.1.22: the disk space estimate of every modlist (install / update), for checking the numbers
                        if (lang == "ru")
                        {
                            var lines = new List<string>();
                            foreach (var dm in Core.Catalog.Items)
                                foreach (var upd in new[] { false, true })
                                    lines.Add($"{dm.Id} update={upd}: " + string.Join(", ", Services.DiskSpace.Needs(Settings, dm, update: upd)
                                        .Select(x => $"{x.Key} {x.Value / (1L << 30)} GB")) + $" | short: {Services.DiskSpace.Describe(Services.DiskSpace.Check(Settings, dm, update: upd))}");
                            SafeFile.WriteAllLines(Path.Combine(dir, "disk-space.txt"), lines);
                        }
                        // the red check row as the player without REDmod sees it (test data: this PC may have REDmod)
                        var redRow = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Padding = new Thickness(20), Width = 820, Child = _setup.ShotToolRow(tool) };
                        redRow.Measure(new Size(redRow.Width, double.PositiveInfinity));
                        redRow.Arrange(new Rect(redRow.DesiredSize));
                        redRow.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(redRow, Path.Combine(dir, $"{lang}-19b-tool-missing.png"));
                        // 0.1.18: "Run as administrator" on the game exe (error 740) — the check row and the question before PLAY.
                        // Test data: a neutral game folder, no store name
                        var exe = Path.Combine(@"D:\Games\Cyberpunk 2077", nn.GameExePath);
                        var adminRow = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Padding = new Thickness(20), Width = 820, Child = _setup.ShotAdminRow(exe, nn.GameExe) };
                        adminRow.Measure(new Size(adminRow.Width, double.PositiveInfinity));
                        adminRow.Arrange(new Rect(adminRow.DesiredSize));
                        adminRow.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(adminRow, Path.Combine(dir, $"{lang}-22-admin-row.png"));
                        var ask = Views.Dialog.ForShots(Core.Loc.F("admin.flag.text", nn.GameExe), Core.Loc.F("admin.flag.title", nn.GameExe),
                            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.Yes);
                        ask.Measure(new Size(ask.Width, double.PositiveInfinity));
                        ask.Arrange(new Rect(ask.DesiredSize));
                        ask.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(ask, Path.Combine(dir, $"{lang}-22b-admin-ask.png"));
                    }
                    // 0.1.19: the red "game not found" row with "Show the game folder" (a Nexus-list modlist: Starfield)
                    if (Core.Catalog.Find("starfield") is { } sf)
                    {
                        var gameRow = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Padding = new Thickness(20), Width = 820, Child = _setup.ShotGameMissingRow(sf) };
                        gameRow.Measure(new Size(gameRow.Width, double.PositiveInfinity));
                        gameRow.Arrange(new Rect(gameRow.DesiredSize));
                        gameRow.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(gameRow, Path.Combine(dir, $"{lang}-23-game-missing.png"));
                        var copies = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Padding = new Thickness(20), Width = 820, Child = _setup.ShotCopiesRow(sf) };
                        copies.Measure(new Size(copies.Width, double.PositiveInfinity));
                        copies.Arrange(new Rect(copies.DesiredSize));
                        copies.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(copies, Path.Combine(dir, $"{lang}-23b-game-copies.png"));
                        var warn = Views.Dialog.ForShots(Core.Loc.F("files.warn.text", sf.GameVersion, "ShatteredSpace.esm", sf.Game), Core.Loc.T("files.warn.title"),
                            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Core.Loc.T("files.warn.go"), Core.Loc.T("files.warn.cancel"));
                        warn.Measure(new Size(warn.Width, double.PositiveInfinity));
                        warn.Arrange(new Rect(warn.DesiredSize));
                        warn.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(warn, Path.Combine(dir, $"{lang}-26-game-files-ask.png"));
                    }
                    // 0.1.19: the three-step Nexus login window (before Wabbajack opens)
                    {
                        var nx = Views.NexusLoginWindow.ForShots();
                        nx.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        nx.Arrange(new Rect(nx.DesiredSize));
                        nx.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(nx, Path.Combine(dir, $"{lang}-27-nexus-login-steps.png"));
                    }
                    // 0.1.19: the side panel notices a Nexus login by itself (a throwaway login file, the real one is not touched)
                    {
                        var fake = Path.Combine(dir, "nexus-login-test");
                        SafeFile.Delete(fake);
                        WabbajackService.TestLoginFile = fake;
                        try
                        {
                            await Task.Delay(3000);
                            var before = NexusStatus.Text;
                            SaveInPlace(NexusCard, Path.Combine(dir, $"{lang}-28-nexus-side-before.png"));
                            SafeFile.WriteAllText(fake, "test");
                            await Task.Delay(3000);
                            SaveInPlace(NexusCard, Path.Combine(dir, $"{lang}-28b-nexus-side-after.png"));
                            SafeFile.AppendAllText(Path.Combine(dir, "nexus-watch.txt"), $"{lang}: before '{before}' -> after '{NexusStatus.Text}' (no click, no window activation)\n");
                        }
                        finally { SafeFile.Delete(fake); WabbajackService.TestLoginFile = null; await Task.Delay(2500); }
                    }
                    // 0.1.19: "back to the previous version" of a modlist updated in place (test versions)
                    {
                        var rb = Views.Dialog.ForShots(Core.Loc.F("lib.rollback.inplace", "0.1.4", "0.1.5"), Core.Loc.T("lib.rollback.title"),
                            MessageBoxButton.YesNo, MessageBoxImage.Question);
                        rb.Measure(new Size(rb.Width, double.PositiveInfinity));
                        rb.Arrange(new Rect(rb.DesiredSize));
                        rb.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(rb, Path.Combine(dir, $"{lang}-24-rollback-ask.png"));
                    }
                    // "The game was updated" before PLAY (the game version differs from the modlist's)
                    if (Core.Catalog.Find("neon-nights") is { } gu)
                    {
                        var upText = Services.SystemCheck.UpdatedText(gu, "2.51"); // the same text as at PLAY
                        var up = Views.Dialog.ForShots(upText, Core.Loc.T("play.version.title"),
                            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                        up.Measure(new Size(up.Width, double.PositiveInfinity));
                        up.Arrange(new Rect(up.DesiredSize));
                        up.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(up, Path.Combine(dir, $"{lang}-24b-game-updated.png"));
                    }
                    // the safety checks players meet — low disk space, foreign mods, a path with
                    // Russian letters, the error report. Sample folders only, nothing on this PC is read or changed.
                    {
                        var ru = Core.Loc.Lang == "ru";
                        var shotsDlg = new[]
                        {
                            ("31-disk-short", Views.Dialog.ForShots(Core.Loc.F("disk.short.text", Core.Loc.F("disk.short.line", "C:", 38, 112)), Core.Loc.T("disk.short.title"),
                                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Core.Loc.T("disk.short.go"), Core.Loc.T("disk.short.cancel"))),
                            ("32-foreign-mods", Views.Dialog.ForShots(Core.Loc.F("foreign.text", @"D:\Games\Cyberpunk 2077", "• archive\\pc\\mod\\SuperCarPack.archive\n• r6\\scripts\\OldHudTweak.reds"), "NEON NIGHTS",
                                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.Yes)),
                            ("33-plain-path", Views.Dialog.ForShots(Core.Loc.F("plainpath.text", ru ? @"C:\Игры\Моя сборка" : @"C:\Games\My Modlist", @"C:\Games\FunkyPlay-NeonNights"), Core.Loc.T("check.folder.chars"),
                                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes, Core.Loc.T("plainpath.yes"), Core.Loc.T("plainpath.no"))),
                            ("34-error-report", Views.Dialog.ForShots(Core.Loc.F(Core.AppConfig.NexusEdition ? "start.report.done.nexus" : "start.report.done", "FunkyLauncher-report-2026-11-26_15-40.zip"), Core.Loc.T("report.ready"),
                                MessageBoxButton.OK, MessageBoxImage.Information, mark: "✓")), // the report is made: "Report ready" and a tick
                            // the Funky Help (RustDesk) texts, the question and what shows after it
                            ("38-help-confirm", Views.Dialog.ForShots(Core.Loc.T("help.confirm"), Core.Loc.T("help.title"), MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No)),
                            ("38b-help-started", Views.Dialog.ForShots(Core.Loc.T("help.started"), Core.Loc.T("help.title"), MessageBoxButton.OK, MessageBoxImage.Information)),
                        };
                        foreach (var (nm, dlg) in shotsDlg)
                        {
                            dlg.Measure(new Size(dlg.Width, double.PositiveInfinity));
                            dlg.Arrange(new Rect(dlg.DesiredSize));
                            dlg.UpdateLayout();
                            await Task.Delay(300);
                            SaveElement(dlg, Path.Combine(dir, $"{lang}-{nm}.png"));
                        }
                    }
                    // 0.1.21: the setup pages of Atomic Nights (fallout4) and Nova Nights (starfield) as they are
                    var was = Settings.SelectedId;
                    try
                    {
                        foreach (var id in new[] { "fallout4", "starfield" })
                        {
                            Settings.SelectedId = id;
                            _setup.ResetForModlist(); // the folder box and the checks of this modlist
                            Height = 1240 + dh;
                            ShowSetup();
                            await Task.Delay(3000);
                            Save(Path.Combine(dir, $"{lang}-29-setup-{id}.png"));
                        }
                    }
                    finally { Settings.SelectedId = was; _setup.ResetForModlist(); Height = _shotBaseHeight + dh; }
                }
                catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-toolhelp: {e}\n"); }
                // 0.1.17: the support chat with the "paste a screenshot / drag a file" hint
                try
                {
                    Views.SupportChatWindow.Open(this, Settings, Selected);
                    await Task.Delay(4000);
                    if (Views.SupportChatWindow.Current is { } cw)
                    {
                        var body = (FrameworkElement)cw.Content;
                        double w = ((FrameworkElement)cw.Content).ActualWidth, h = ((FrameworkElement)cw.Content).ActualHeight;
                        cw.Content = null;
                        var holder = new System.Windows.Controls.Border { Background = cw.Background, Child = body, Width = w, Height = h };
                        holder.Measure(new Size(w, h));
                        holder.Arrange(new Rect(0, 0, w, h));
                        holder.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(holder, Path.Combine(dir, $"{lang}-21-support-chat.png"));
                        // the data block opened
                        (cw as Views.SupportChatWindow)?.OpenDataForShots();
                        holder.Measure(new Size(w, h)); holder.Arrange(new Rect(0, 0, w, h)); holder.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(holder, Path.Combine(dir, $"{lang}-21c-support-chat-data.png"));
                        // every send error under the chat, one shot
                        (cw as Views.SupportChatWindow)?.ShowStatusForShots(string.Join("\n\n", new[] { Core.Loc.F("chat.err.send", 502), Core.Loc.F("chat.err.net", "timeout"),
                            Services.SupportChat.Busy(300), Core.Loc.T("chat.err.hour"), Core.Loc.T("chat.err.files"), Core.Loc.T("chat.err.slow") }));
                        holder.Height = double.NaN;
                        holder.Measure(new Size(w, double.PositiveInfinity));
                        holder.Arrange(new Rect(holder.DesiredSize));
                        holder.UpdateLayout();
                        await Task.Delay(300);
                        SaveElement(holder, Path.Combine(dir, $"{lang}-21b-support-chat-errors.png"));
                        holder.Child = null;
                        cw.Close();
                    }
                }
                catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-chat: {e}\n"); }
                // 0.1.17: the built-in browser can't work — the message in the middle of the manual-download window
                try
                {
                    foreach (var (kind, nm, detail) in new[] { (Views.WebGuard.Fail.NoRuntime, "20-web-noruntime", "WebView2RuntimeNotFoundException"),
                        (Views.WebGuard.Fail.Start, "20b-web-start", "COMException 0x80070005"), (Views.WebGuard.Fail.Page, "20c-web-page", "ConnectionReset"),
                        (Views.WebGuard.Fail.Crash, "20d-web-crash", "BrowserProcessExited") })
                    {
                        var panel = Views.WebGuard.Panel(kind, detail, Core.Loc.T("manual.outside.note"), () => { }, () => { }, () => { });
                        var holder = new System.Windows.Controls.Border { Width = 920, Height = 600, Background = (System.Windows.Media.Brush)FindResource("Bg"), Padding = new Thickness(18), Child = panel };
                        holder.Measure(new Size(920, 600));
                        holder.Arrange(new Rect(0, 0, 920, 600));
                        holder.UpdateLayout();
                        await Task.Delay(200);
                        SaveElement(holder, Path.Combine(dir, $"{lang}-{nm}.png"));
                    }
                }
                catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-webfail: {e}\n"); }
                // 0.1.17 live test of the built-in browser (FUNKYLAUNCHER_WEBTEST=1): starts, or shows the message; manual files taken from Downloads
                if (lang == "ru" && Environment.GetEnvironmentVariable("FUNKYLAUNCHER_WEBTEST") == "1")
                {
                    var rep = new System.Text.StringBuilder();
                    try
                    {
                        var bw = new Views.BrowserWindow("https://www.nexusmods.com/") { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowActivated = false };
                        bw.Show();
                        await Task.Delay(12000);
                        rep.AppendLine($"browser: failed={bw.WebFailed} source={bw.WebSource}");
                        bw.Close();

                        var fake = Path.Combine(dir, "webtest-downloads");
                        var target = Path.Combine(dir, "webtest-modlist-downloads");
                        SafeFile.CreateDir(fake);
                        var bytes = new byte[123457];
                        new Random(1).NextBytes(bytes);
                        var item = new Services.ManualItem { ArchiveName = "webtest-mod.7z", Size = bytes.Length, ModName = "Webtest mod", GameDomain = "cyberpunk2077", ModId = 107, FileId = 1 };
                        Views.ManualDownloadWindow.DownloadsForTests = fake;
                        var mw = new Views.ManualDownloadWindow(new List<Services.ManualItem> { item }, target) { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowActivated = false };
                        mw.Show();
                        await Task.Delay(8000);
                        rep.AppendLine($"manual: failed={mw.WebFailed}");
                        mw.OutsideForTests();
                        SafeFile.WriteAllBytes(Path.Combine(fake, item.ArchiveName), bytes);
                        await Task.Delay(5000);
                        rep.AppendLine($"manual outside: done={item.Done} copied={File.Exists(Path.Combine(target, item.ArchiveName)) && new FileInfo(Path.Combine(target, item.ArchiveName)).Length == bytes.Length}");
                        try { mw.Close(); } catch { }
                    }
                    catch (Exception e) { rep.AppendLine("error: " + e); }
                    // the support chat with a big screenshot (a 4K PNG over 10 MB is made a JPEG and sent)
                    try
                    {
                        var big = Path.Combine(dir, "webtest-big-screenshot.png");
                        var px = new byte[3840 * 2160 * 3];
                        var rnd = new Random(2); // like a game screenshot: smooth colours with fine detail
                        for (var k2 = 0; k2 < px.Length; k2++) { var p2 = k2 / 3; px[k2] = (byte)((p2 % 3840) / 15 + (p2 / 3840) / 9 + k2 % 3 * 40 + rnd.Next(8)); }
                        var bmp = System.Windows.Media.Imaging.BitmapSource.Create(3840, 2160, 96, 96, System.Windows.Media.PixelFormats.Rgb24, null, px, 3840 * 3);
                        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                        using (var fs = SafeFile.Create(big)) enc.Save(fs);
                        var t0 = DateTime.Now;
                        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_WEBTEST_CHAT") != "1") { rep.AppendLine("chat: skipped (the live support queue; FUNKYLAUNCHER_WEBTEST_CHAT=1 to send)"); throw new OperationCanceledException(); }
                        await Services.SupportChat.SendAsync("ТЕСТ чата: большой снимок 4K (проверка сжатия, ответа не нужно)", "test", big, CancellationToken.None);
                        rep.AppendLine($"chat big png {new FileInfo(big).Length / 1048576.0:0.0} MB: sent in {(DateTime.Now - t0).TotalSeconds:0.0} s");
                    }
                    catch (Exception e) { rep.AppendLine("chat error: " + e.Message); }
                    SafeFile.WriteAllText(Path.Combine(dir, "web-live.txt"), rep.ToString());
                }
                // the one-time "follow us" window after the first modlist install
                try
                {
                    var sw = new Views.SubscribeWindow(this);
                    var body = (FrameworkElement)sw.Content;
                    sw.Content = null;
                    var holder = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Child = body, Width = sw.Width }; // iOS style: the sheet is see-through, draw it on the launcher fill
                    holder.Measure(new Size(holder.Width, double.PositiveInfinity));
                    holder.Arrange(new Rect(holder.DesiredSize));
                    holder.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(holder, Path.Combine(dir, $"{lang}-14-subscribe-window.png"));
                }
                catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-subscribe: {e}\n"); }
                // "Send a video" consent, empty and ticked
                if (!Core.AppConfig.NexusEdition)
                    foreach (var (ticked, nm) in new[] { (false, "37-clip-consent"), (true, "37b-clip-consent-ticked") })
                        try
                        {
                            var (cb, cbg, cw) = Views.ClipConsentWindow.ForShots(ticked);
                            var holder = new System.Windows.Controls.Border { Background = cbg, Child = cb, Width = cw - 16 };
                            holder.Measure(new Size(holder.Width, double.PositiveInfinity));
                            holder.Arrange(new Rect(holder.DesiredSize));
                            holder.UpdateLayout();
                            await Task.Delay(300);
                            SaveElement(holder, Path.Combine(dir, $"{lang}-{nm}.png"));
                        }
                        catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-{nm}: {e}\n"); }
                // the "Something's wrong" window after a crash, in the main run too
                try
                {
                    var p = new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.Crashed, TimeSpan.FromMinutes(3), null), new Core.PreviousInstall { Version = "0.1.7" })
                    {
                        WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false,
                    };
                    p.Show();
                    await Task.Delay(1500);
                    await SaveWindowBody(p, Path.Combine(dir, $"{lang}-39-problem.png"));
                    p.Close();
                }
                catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-problem: {e}\n"); }
            }
        }
        finally
        {
            Core.Loc.Set(startLang);
            (startLang == "en" ? LangEn : LangRu).IsChecked = true;
            _exiting = true;
            Application.Current.Shutdown();
        }
    }

    /// <summary>
    /// FUNKYLAUNCHER_SHOTS_GUIDE=1 (with an empty FUNKYLAUNCHER_DATA): only the pictures of the install guide video
    /// — what a new player sees: the privacy notice, Neon Nights not installed, the setup page with
    /// Standard / High / Ultra and the PC hint, the download window, the window after a failed start.
    /// </summary>
    private async Task GuideShotsAsync(string dir, double dh)
    {
        void Err(string what, Exception e) => SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{what}: {e}\n");
        var nn = Core.Catalog.Find("neon-nights");
        if (nn != null && Settings.IsInstalled(nn)) Settings.InstallDirs[nn.Id] = @"C:\Games\NeonNights-guide-shots"; // a folder that does not exist
        Settings.SelectedId = "neon-nights";
        // a PC a bit weaker than the test laptop: 8 GB of video memory → "we recommend High"
        foreach (var lang in ShotLangs())
        {
            Core.Loc.Set(lang);
            (lang == "en" ? LangEn : LangRu).IsChecked = true;
            try
            {
                var pv = Views.Dialog.ForShots(Core.Loc.T("privacy.notice"), Core.Loc.T("settings.privacy"), MessageBoxButton.OK, MessageBoxImage.Information);
                pv.Measure(new Size(pv.Width, double.PositiveInfinity)); pv.Arrange(new Rect(pv.DesiredSize)); pv.UpdateLayout();
                await Task.Delay(300);
                SaveElement(pv, Path.Combine(dir, $"{lang}-g1-privacy.png"));
            }
            catch (Exception e) { Err($"{lang}-privacy", e); }
            var shotSel = Selected;
            foreach (var (name, show, height) in new (string, Action, double)[]
            {
                ("g2-home", () => NavHome.IsChecked = true, 800),
                ("g2b-library", () => { NavHome.IsChecked = true; NavLibrary.IsChecked = true; }, 800),
                // the Witcher 3 "soon" tile at the bottom of the grid, and its page
                ("g2c-library-bottom", () => { NavHome.IsChecked = true; NavLibrary.IsChecked = true; _library.ShowGrid();
                    _library.Dispatcher.BeginInvoke(new Action(_library.ScrollGridToEnd), System.Windows.Threading.DispatcherPriority.ApplicationIdle); }, 800),
                ("g2d-library-witcher3", () => { if (Core.Catalog.Items.FirstOrDefault(x => x.Id == "witcher3") is { } w3) { NavLibrary.IsChecked = true; Select(w3); _library.ShowTab("overview"); } }, 800),
                // back to the modlist picked before the Witcher 3 page and to the grid, so the setup and the next language are as before
                ("g3-setup", () => { if (shotSel != null) Select(shotSel); _library.ShowGrid(); _setup.ResetForModlist(); ShowSetup(); }, 800),
                ("g3b-setup-full", () => ShowSetup(), 1240),
                // the setup page after a finished install, "Done!"
                ("g3c-done", () => { ShowSetup(); _setup.ShotDone(); }, 1240),
                // (download failures): the countdown while Nexus' file server does not answer, the end line, the new login
                ("g3d-net-wait", () => { ShowSetup(); _setup.ShotText(Core.Loc.T("inst.running"), Core.Loc.F("addon.net.wait", "1:45", "ArchiveXL-4198-177875.zip")); }, 1240),
                ("g3e-net-down", () => { ShowSetup(); _setup.ShotText(Core.Loc.F("inst.net.down", 12, _setup.ContinueButtonName()), ""); }, 1240),
                ("g3f-relogin", () => { ShowSetup(); _setup.ShotText(Core.Loc.F("inst.relogin", _setup.ContinueButtonName()), ""); }, 1240),
                // (variant "в"): the Nexus login check on the page and its result in the side panel (a throwaway login file)
                ("g3g-check-running", () => { ShotLogin(null); ShowSetup(); _setup.ShotText(Core.Loc.T("nexus.check.running"), ""); }, 1240),
                ("g3h-check-yes", () => { ShotLogin(Services.NexusPremium.Yes); ShowSetup(); _setup.ShotText(Core.Loc.T("nexus.check.yes"), ""); }, 1240),
                ("g3i-check-no", () => { ShotLogin(Services.NexusPremium.No); ShowSetup(); _setup.ShotText(Core.Loc.T("nexus.check.no"), ""); }, 1240),
                ("g3j-check-failed", () => { ShotLogin(null); ShowSetup(); _setup.ShotText(Core.Loc.T("nexus.check.failed"), ""); }, 1240),
                // stage 1: the install page lines of the new reasons (sample numbers and mod names)
                ("g5a-reach-running", () => { ShotLogin(null); ShowSetup(); _setup.ShotText(Core.Loc.T("nexus.reach.running"), ""); }, 1240),
                ("g5b-reach-no", () => { ShowSetup(); _setup.ShotText(Core.Loc.T("nexus.reach.no"), ""); }, 1240),
                ("g5c-check-expired", () => { ShowSetup(); _setup.ShotText(Core.Loc.T("nexus.check.expired"), ""); }, 1240),
                ("g5d-inst-expired", () => { ShowSetup(); _setup.ShotText(Core.Loc.F("inst.login.expired", 214, _setup.ContinueButtonName())
                    + "\n\n" + Core.Loc.F("addon.errors", Core.Loc.F("addon.err.gone", "Cyber Engine Tweaks")), ""); }, 1240),
                ("g5e-inst-limit", () => { ShowSetup(); _setup.ShotText(Core.Loc.F("inst.limit", 87, _setup.ContinueButtonName()), ""); }, 1240),
                ("g5f-inst-errors", () => { ShowSetup(); _setup.ShotText(Core.Loc.F("addon.errors", string.Join(Environment.NewLine,
                    Core.Loc.F("addon.err.gone", "ArchiveXL"), Core.Loc.F("addon.err.expired", "TweakXL"), Core.Loc.F("addon.err.limit", "Codeware"))), ""); }, 1240),
                // "Funky's modlist / Make it yours" on the three games' pages
                ("g6a-build-neon", () => ShotBuildPage("neon-nights", null), 1240),
                ("g6a2-build-neon-251", () => ShotBuildPage("neon-nights-251", null), 1240),
                // the narrowest launcher window (MinWidth): the cards stay side by side
                ("g6a3-build-neon-narrow", () => { _shotW0 ??= Width; Width = MinWidth; ShotBuildPage("neon-nights", null); }, 1240),
                ("g6a4-build-custom-narrow", () => { _shotW0 ??= Width; Width = MinWidth; ShotBuildPage("fallout4", "custom"); }, 1240),
                ("g6a5-width-back", () => { if (_shotW0 is { } w) Width = w; _shotW0 = null; ShotBuildPage("neon-nights", null); }, 1240),
                ("g6b-build-fallout4", () => ShotBuildPage("fallout4", null), 1240),
                ("g6c-build-starfield", () => ShotBuildPage("starfield", null), 1240),
                // Starfield "Funky" (only with a catalog that has it, the pilot's local one)
                ("g6c2-build-starfield-funky", () => ShotBuildPage("starfield", null), 1240),
                ("g6d-build-custom", () => ShotBuildPage("fallout4", "custom"), 1240),
                // the cards one under another, the 4 states of the sample
                ("g9a-cards-current", () => ShotChoicePage("neon-nights-251", true, "current", false, false), 1240),
                ("g9b-cards-current-narrow", () => ShotChoicePage("neon-nights-251", true, "current", false, true), 1240),
                ("g9c-cards-funky-details", () => ShotChoicePage("neon-nights-251", true, "funky", true, false), 1240),
                ("g9d-cards-new-player", () => ShotChoicePage("neon-nights", false, "funky", false, false), 1240),
                ("g9z-cards-back", () => ShotChoicePage(null, false, "", false, false), 1240),
                ("g6z-back", () => { ShotBuildPage(null, null); if (shotSel != null) Select(shotSel); _setup.ResetForModlist(); ShowSetup(); }, 800),
            })
                try
                {
                    Height = (height == 800 ? _shotBaseHeight : height) + dh;
                    show();
                    await Task.Delay(3500);
                    Save(Path.Combine(dir, $"{lang}-{name}.png"));
                }
                catch (Exception e) { Err($"{lang}-{name}", e); }
            ShotLogin(null, done: true);
            Height = _shotBaseHeight + dh;
            // stage 1: the new check rows (sample folders and Windows' answer) and the two new questions
            foreach (var (nm, row) in new (string, CheckItem)[]
            {
                ("g5g-row-write", new(CheckState.Error, Core.Loc.F("check.write.no", Core.Loc.T("check.write.modlist")),
                    Core.Loc.F("check.write.hint", @"D:\Games\NeonNights", lang == "ru" ? "Отказано в доступе по пути \"D:\\Games\\NeonNights\"" : "Access to the path 'D:\\Games\\NeonNights' is denied"))),
                ("g5h-row-downloads-bad", new(CheckState.Warning, Core.Loc.T("check.downloads.bad"), Core.Loc.F("check.downloads.bad.hint", @"C:\Users\Player\OneDrive\downloads"))),
                ("g5i-row-downloads-chars", new(CheckState.Warning, Core.Loc.T("check.downloads.chars"), Core.Loc.F("check.downloads.chars.hint", lang == "ru" ? @"D:\Игры\Загрузки" : @"D:\Games\My Downloads"))),
                ("g5j-row-fat32", new(CheckState.Warning, Core.Loc.F("check.fat32", "E:"), Core.Loc.T("check.fat32.hint"))),
                ("g5k-row-mo2", new(CheckState.Error, Core.Loc.T("check.mo2.open"), Core.Loc.T("check.mo2.open.hint"))),
                ("g5l-row-admin", new(CheckState.Warning, Core.Loc.T("check.admin"), Core.Loc.T("check.admin.hint"))),
            })
                try
                {
                    var b = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Padding = new Thickness(20), Width = 820, Child = _setup.ShotCheckRow(row) };
                    b.Measure(new Size(b.Width, double.PositiveInfinity));
                    b.Arrange(new Rect(b.DesiredSize));
                    b.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(b, Path.Combine(dir, $"{lang}-{nm}.png"));
                }
                catch (Exception e) { Err($"{lang}-{nm}", e); }
            foreach (var (nm, dlg) in new[]
            {
                ("g5m-reach-dialog", Views.Dialog.ForShots(Core.Loc.T("nexus.reach.text"), Core.Loc.T("nexus.reach.title"), MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning, MessageBoxResult.Yes, Core.Loc.T("nexus.reach.again"), Core.Loc.T("nexus.reach.go"))),
                ("g5n-expired-dialog", Views.Dialog.ForShots(Core.Loc.T("nexus.check.expired.text"), Core.Loc.T("nexus.check.expired.title"), MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.Yes, Core.Loc.T("manual.relogin"), Core.Loc.T("addon.cancel"))),
            })
                try
                {
                    dlg.Measure(new Size(dlg.Width, double.PositiveInfinity));
                    dlg.Arrange(new Rect(dlg.DesiredSize));
                    dlg.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(dlg, Path.Combine(dir, $"{lang}-{nm}.png"));
                }
                catch (Exception e) { Err($"{lang}-{nm}", e); }
            // the "Make it yours" list (a few real Neon Nights rows: locked, on, off on disk with "Delete", an Ultra mod off)
            // and its questions; the mod folders "on disk" are empty test folders of the shots' data
            try { await ShotBuildListAsync(dir, lang); } catch (Exception e) { Err($"{lang}-g6e", e); }
            // Starfield "Funky": the list with the 18+ marks
            try { await ShotStarfieldFunkyAsync(dir, lang); } catch (Exception e) { Err($"{lang}-g6j", e); }
            // (variant "в"): the two questions after the check said "no Premium"
            foreach (var (nm, text, yes) in new[] { ("g3k-check-no-login", "nexus.check.no.login.text", "nexus.check.site"), ("g3l-check-no-install", "nexus.check.no.install.text", "nexus.check.go") })
                try
                {
                    var dlg = Views.Dialog.ForShots(Core.Loc.T(text), Core.Loc.T("nexus.check.no.title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Information,
                        MessageBoxResult.Yes, Core.Loc.T(yes), Core.Loc.T("manual.relogin"));
                    dlg.Measure(new Size(dlg.Width, double.PositiveInfinity));
                    dlg.Arrange(new Rect(dlg.DesiredSize));
                    dlg.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(dlg, Path.Combine(dir, $"{lang}-{nm}.png"));
                }
                catch (Exception e) { Err($"{lang}-{nm}", e); }
            // the download window (free Nexus account): the queue and the step text; the Nexus page itself is the player's own
            try
            {
                var items = new List<ManualItem>
                {
                    // the real first files of the Neon Nights list
                    new() { ModName = "Cyber Engine Tweaks", GameDomain = "cyberpunk2077", ModId = 107, FileId = 168615, Size = 34_868_963, ArchiveName = "CET-107.zip" },
                    new() { ModName = "ArchiveXL", GameDomain = "cyberpunk2077", ModId = 4198, FileId = 177875, Size = 1_077_330, ArchiveName = "ArchiveXL-4198-177875.zip" },
                    new() { ModName = "TweakXL", GameDomain = "cyberpunk2077", ModId = 4197, FileId = 177876, Size = 1_069_269, ArchiveName = "TweakXL-4197-177876.zip" },
                    new() { ModName = "Codeware", GameDomain = "cyberpunk2077", ModId = 7780, FileId = 177877, Size = 2_877_016, ArchiveName = "Codeware-7780-177877.zip" },
                };
                var dl = Path.Combine(dir, "_downloads");
                SafeFile.CreateDir(dl);
                var w = new Views.ManualDownloadWindow(items, dl)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false,
                };
                w.Show();
                await Task.Delay(6000);
                await SaveWindowBody(w, Path.Combine(dir, $"{lang}-g4-download.png"), keep: true);
                // (download failures): the new texts of the window
                foreach (var state in new[] { "failed", "premium", "server" })
                {
                    w.ShotState(state);
                    await Task.Delay(700);
                    await SaveWindowBody(w, Path.Combine(dir, $"{lang}-g4-download-{state}.png"), keep: true);
                }
                w.Close();
            }
            catch (Exception e) { Err($"{lang}-download", e); }
            // after a failed start: REPAIR and "Back to version …"
            try
            {
                var p = new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.Crashed, TimeSpan.FromMinutes(3), null), new Core.PreviousInstall { Version = "0.1.7" })
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false,
                };
                p.Show();
                await Task.Delay(1500);
                await SaveWindowBody(p, Path.Combine(dir, $"{lang}-g5-problem.png"));
                p.Close();
                var q = new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, null), new Core.PreviousInstall { Version = "0.1.7" })
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false,
                };
                q.Show();
                await Task.Delay(1500);
                await SaveWindowBody(q, Path.Combine(dir, $"{lang}-g5b-problem-notstarted.png"));
                q.Close();
            }
            catch (Exception e) { Err($"{lang}-problem", e); }
            // 0.1.23: the GTA V page (FUNKYLAUNCHER_SHOTS_GTA = a game folder, e.g. a test copy)
            if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_GTA") is { Length: > 0 } gtaDir && Core.Catalog.Find("gta5") is { } gm)
                try
                {
                    var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, gm, gtaDir);
                    var gholder = new System.Windows.Controls.Border { Background = gbg, Child = gb, Width = gw,
                        // FUNKYLAUNCHER_SHOTS_GTA_H: a taller frame, to see the whole page (versions, authors) in one picture
                        Height = double.TryParse(Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_GTA_H"), out var gtaH) ? gtaH : gh };
                    gholder.Measure(new Size(gholder.Width, gholder.Height));
                    gholder.Arrange(new Rect(gholder.DesiredSize));
                    gholder.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(gholder, Path.Combine(dir, $"{lang}-g7-gta-window.png"));
                    // (task 16): "How to play" on the GTA sample: a mod's card, all keys at once, a search by key
                    var guides = Services.GtaInstallService.Guides(Settings, 2).Select(e => Views.GuideWindow.WithAbout(e, "", null)).ToList();
                    if (guides.Count > 0)
                        foreach (var (suffix, all, search) in new[] { ("g9-guide", false, (string?)null), ("g9b-guide-allkeys", true, null), ("g9c-guide-search", false, "F") })
                        {
                            var (ub, ubg, uw, uh) = Views.GuideWindow.ForShots(gm, guides, all, search);
                            var uholder = new System.Windows.Controls.Border { Background = ubg, Child = ub, Width = uw - 16, Height = uh - 40 };
                            uholder.Measure(new Size(uholder.Width, uholder.Height));
                            uholder.Arrange(new Rect(uholder.DesiredSize));
                            uholder.UpdateLayout();
                            await Task.Delay(300);
                            SaveElement(uholder, Path.Combine(dir, $"{lang}-{suffix}.png"));
                        }
                }
                catch (Exception e) { Err($"{lang}-gta", e); }
            // (task 16): "How to play" of every MO2 modlist that has guides (Nova Nights, Atomic): a card, all keys, a search
            foreach (var gsel in Core.Catalog.Items.Where(x => x.Installer != "gta").ToList())
                try
                {
                    var guides = Views.GuideWindow.Entries(Settings, gsel);
                    var firstKey = guides.SelectMany(g => g.Guide.Keys).Select(k => k.Key).FirstOrDefault(k => k.Length > 0);
                    // FUNKYLAUNCHER_SHOTS_GUIDE_MODS="Kiroshi;Defaults": one more card per word, the first mod the search finds
                    var picks = (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_GUIDE_MODS") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select((w, i) => ($"g10d{i + 1}-guide-{gsel.Id}", false, (string?)w));
                    if (guides.Count > 0)
                        foreach (var (suffix, all, search) in new[] { ($"g10-guide-{gsel.Id}", false, (string?)null), ($"g10b-guide-allkeys-{gsel.Id}", true, null), ($"g10c-guide-search-{gsel.Id}", false, firstKey) }.Concat(picks))
                        {
                            if (suffix.StartsWith("g10c") && search == null) continue;
                            var (ub, ubg, uw, uh) = Views.GuideWindow.ForShots(gsel, guides, all, search);
                            var uholder = new System.Windows.Controls.Border { Background = ubg, Child = ub, Width = uw - 16, Height = uh - 40 };
                            uholder.Measure(new Size(uholder.Width, uholder.Height));
                            uholder.Arrange(new Rect(uholder.DesiredSize));
                            uholder.UpdateLayout();
                            await Task.Delay(300);
                            SaveElement(uholder, Path.Combine(dir, $"{lang}-{suffix}.png"));
                        }
                }
                catch (Exception e) { Err($"{lang}-guide-{gsel.Id}", e); }
            // 0.1.23: the "Licenses" window
            try
            {
                var (lb, lbg, lw, lh) = Views.LicensesWindow.ForShots();
                var lholder = new System.Windows.Controls.Border { Background = lbg, Child = lb, Width = lw - 16, Height = lh - 40 };
                lholder.Measure(new Size(lholder.Width, lholder.Height));
                lholder.Arrange(new Rect(lholder.DesiredSize));
                lholder.UpdateLayout();
                await Task.Delay(300);
                SaveElement(lholder, Path.Combine(dir, $"{lang}-g8-licenses.png"));
            }
            catch (Exception e) { Err($"{lang}-licenses", e); }
            // "Mods of the modlist" of Nova Nights and Atomic Nights (the news picture: not all about Cyberpunk)
            foreach (var other in new[] { "starfield", "fallout4" })
                try
                {
                    if (Core.Catalog.Find(other) is not { } om || Services.ModChoices.Items(Settings, om).Count == 0) continue;
                    var (ob, obg, ow, oh) = Views.ModsWindow.ForShots(Settings, om);
                    var oholder = new System.Windows.Controls.Border { Background = obg, Child = ob, Width = ow, Height = oh };
                    oholder.Measure(new Size(oholder.Width, oholder.Height));
                    oholder.Arrange(new Rect(oholder.DesiredSize));
                    oholder.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(oholder, Path.Combine(dir, $"{lang}-g6-mods-window-{other}.png"));
                }
                catch (Exception e) { Err($"{lang}-mods-{other}", e); }
        }
    }

    /// <summary>A shown off-screen window: its content moved into a free element of the window's size, then drawn
    /// (drawing the window itself off-screen cut its right side).</summary>
    /// <summary>shots: a throwaway Nexus login file in the shots data folder with a remembered check result (never the real login).</summary>
    private static void ShotLogin(Services.NexusPremium? result, bool done = false)
    {
        var file = Path.Combine(Core.AppConfig.DataDir, "shots-nexus-login");
        if (done) { Services.NexusPremiumCheck.Forget(); Services.WabbajackService.TestLoginFile = null; return; }
        SafeFile.WriteAllText(file, "shots");
        Services.WabbajackService.TestLoginFile = file;
        Services.NexusPremiumCheck.Forget();
        if (result is { } r) Services.NexusPremiumCheck.Remember(r);
    }

    private async Task SaveWindowBody(Window w, string file, bool keep = false)
    {
        if (w.Content is not FrameworkElement body) return;
        double width = double.IsNaN(w.Width) ? Math.Max(body.ActualWidth, 600) : w.Width;
        w.Content = null;
        var holder = new System.Windows.Controls.Border { Background = w.Background ?? (Brush)FindResource("Bg"), Child = body, Width = width };
        if (!double.IsNaN(w.Height) && w.SizeToContent == SizeToContent.Manual) holder.Height = w.Height;
        holder.Measure(new Size(holder.Width, double.IsNaN(holder.Height) ? double.PositiveInfinity : holder.Height));
        holder.Arrange(new Rect(holder.DesiredSize));
        holder.UpdateLayout();
        await Task.Delay(300);
        SaveElement(holder, file);
        if (keep) { holder.Child = null; w.Content = body; } // the same window is shot again in another state
    }

    private void Save(string file) { PublicDir(this); SaveVisual(this, file, _shotScale); DumpText(this, file); }

    /// <summary>FUNKYLAUNCHER_SHOTS_PUBLICDIR=1 shows the catalog's own install folder
    /// (as a new player sees it) in place of the test data folder, so no folder of our PC gets into a public picture.</summary>
    private static void PublicDir(DependencyObject o)
    {
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_PUBLICDIR") != "1") return;
        var test = Path.Combine(Core.AppConfig.DataDir, "shot-cards", "fallout4-new");
        var pub = Core.Catalog.Find("fallout4")?.DefaultInstallDir ?? @"C:\Games\FunkyPlay-Fallout4";
        for (var k = 0; k < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); k++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(o, k);
            if (c is System.Windows.Controls.TextBox tb && tb.Text.Contains(test, StringComparison.OrdinalIgnoreCase)) tb.Text = tb.Text.Replace(test, pub, StringComparison.OrdinalIgnoreCase);
            else if (c is System.Windows.Controls.TextBlock t && t.Inlines.Count <= 1 && t.Text.Contains(test, StringComparison.OrdinalIgnoreCase)) t.Text = t.Text.Replace(test, pub, StringComparison.OrdinalIgnoreCase);
            PublicDir(c);
        }
    }

    /// <summary>next to each picture, every text drawn on it (one line each) — "file.png.txt" — so a check for Russian
    /// letters on the English screens does not depend on eyes alone. Hidden parts (Collapsed / Hidden) are left out.</summary>
    private static void DumpText(DependencyObject root, string file)
    {
        try
        {
            var lines = new List<string>();
            // where each text is, in the coordinates of the drawn element (the picture is the
            // same element scaled: picture width / "size" width)
            var reference = root is Window rw && rw.Content is Visual rc ? rc : root as Visual;
            var boxes = new List<string>();
            if (reference is FrameworkElement rf) boxes.Add($"size\t{rf.ActualWidth:0.#}\t{rf.ActualHeight:0.#}");
            DependencyObject? at = null;
            void Add(object? o)
            {
                if (o is not string s || s.Trim().Length == 0) return;
                var one = s.Replace((char)13, (char)32).Replace((char)10, (char)124).Trim();
                lines.Add(one);
                if (at is FrameworkElement fe && reference != null && fe.ActualWidth > 0 && fe != reference && fe.IsDescendantOf(reference))
                    try
                    {
                        var r = fe.TransformToAncestor(reference).TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
                        boxes.Add($"{r.X:0.#}\t{r.Y:0.#}\t{r.Width:0.#}\t{r.Height:0.#}\t{one}");
                    }
                    catch { }
            }
            void Walk(DependencyObject d)
            {
                if (d is UIElement u && u.Visibility != Visibility.Visible) return;
                at = d;
                switch (d)
                {
                    case System.Windows.Controls.TextBlock tb: Add(tb.Inlines.Count > 0 ? new System.Windows.Documents.TextRange(tb.ContentStart, tb.ContentEnd).Text : tb.Text); break; // a text built from runs (the GTA intro) too
                    case System.Windows.Controls.TextBox tx: Add(tx.Text); break;
                    case System.Windows.Controls.ContentControl cc: Add(cc.Content); break;
                }
                if (d is FrameworkElement fe) { Add(fe.ToolTip); }
                var n = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0;
                if (n > 0) for (var i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i));
                else foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) Walk(c);
            }
            Walk(root);
            SafeFile.WriteAllLines(file + ".txt", lines.Distinct());
            SafeFile.WriteAllLines(file + ".boxes.txt", boxes);
        }
        catch (Exception e) { SafeFile.WriteAllText(file + ".txt", "dump failed: " + e.Message); }
    }

    /// <summary>An element that sits inside the window (not a free one): drawn through a VisualBrush on the page background,
    /// RenderTargetBitmap of the element itself would draw it at its window offset — an empty picture.</summary>
    private void SaveInPlace(FrameworkElement el, string file)
    {
        const double pad = 12;
        var dpi = VisualTreeHelper.GetDpi(this);
        var w = el.ActualWidth + pad * 2; var h = el.ActualHeight + pad * 2;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Background ?? Brushes.Black, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(el) { Stretch = Stretch.None }, null, new Rect(pad, pad, el.ActualWidth, el.ActualHeight));
        }
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var fs = SafeFile.Create(file))
            enc.Save(fs);
        DumpText(el, file);
    }

    private void SaveElement(FrameworkElement el, string file)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(el.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(el.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bmp.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var fs = SafeFile.Create(file)) enc.Save(fs);
        DumpText(el, file);
    }

    private static void SaveVisual(Window win, string file, double scale = 0)
    {
        if (win.Content is not FrameworkElement root) return;
        root.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(win);
        var sx = scale > 0 ? scale : dpi.DpiScaleX;
        var sy = scale > 0 ? scale : dpi.DpiScaleY;
        var ls = root.LayoutTransform?.Value.M11 ?? 1; // the big-window scale
        var w = (int)Math.Round(root.ActualWidth * ls * sx);
        var h = (int)Math.Round(root.ActualHeight * ls * sy);
        var bmp = new RenderTargetBitmap(w, h, 96 * sx, 96 * sy, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen())
            dc.DrawRectangle(win.Background ?? Brushes.Black, null, new Rect(0, 0, root.ActualWidth * ls, root.ActualHeight * ls));
        bmp.Render(bg);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = SafeFile.Create(file);
        enc.Save(fs);
    }

    // ---- 16.12 shots of "Funky's modlist / Make it yours"
    private Dictionary<string, bool>? _shotChoicesBefore;
    private double? _shotW0;
    private bool _shotFromLevel;
    private string? _shotChoicesFor;

    /// <summary>Shows a modlist's setup page; "custom": two Ultra mods switched on for the shot. null, null: puts the choices back.</summary>
    private (string Tile, string? Old)? _shotVariant;

    private (Core.Modlist M, bool HadDir, string? Dir, bool HadVer, string? Ver, bool Stable, string Fake)? _shotInst;

    private void ShotChoicePage(string? id, bool installed, string pick, bool open, bool narrow, string? version = null, bool ownLists = true)
    {
        if (_shotInst is { } si)
        {
            if (si.HadDir) Settings.InstallDirs[si.M.Id] = si.Dir!; else Settings.InstallDirs.Remove(si.M.Id);
            if (si.HadVer) Settings.InstalledVersions[si.M.Id] = si.Ver!; else Settings.InstalledVersions.Remove(si.M.Id);
            si.M.StableTested = si.Stable;
            try { SafeFile.DeleteDir(si.Fake, true); } catch { }
            _shotInst = null;
        }
        if (_shotW0 is { } w0) { Width = w0; _shotW0 = null; }
        if (id == null || Core.Catalog.Find(id) is not { } m) { ShotBuildPage(null, null); return; }
        // a short path outside AppData, so the folder check has nothing to say on the picture
        var fake = Path.Combine(Core.AppConfig.DataDir, "shot-cards", id);
        _shotInst = (m, Settings.InstallDirs.TryGetValue(id, out var od), od, Settings.InstalledVersions.TryGetValue(id, out var ov), ov, m.StableTested, fake);
        m.StableTested = ShotRealStable ? m.StableTested : true; // the sample shows the line; the catalog says where it is real
        if (installed)
        {
            SafeFile.CreateDir(fake);
            SafeFile.WriteAllText(Path.Combine(fake, "ModOrganizer.exe"), ""); // "installed" = Mod Organizer + the launcher's marker
            Settings.InstallDirs[id] = fake;
            Settings.MarkInstalled(m, fake, version ?? m.Version, notify: false);
            // ownLists false: an old install with no copy of its lists, as most players of it have
            if (ownLists && version != null && version != m.Version && Services.Mo2Profile.IsNexusList(m))
            {
                // an older "Current": its own lists, as its install kept them (here: today's, marked with its version)
                Services.ModlistRollback.SnapshotLists(Settings, m);
                foreach (var f in Directory.GetFiles(Path.Combine(fake, Services.ModlistRollback.ListsName), "*.json"))
                    SafeFile.WriteAllText(f, File.ReadAllText(f).Replace($"\"forMainVersion\": \"{m.Version}\"", $"\"forMainVersion\": \"{version}\""));
            }
        }
        else
        {
            // a new player: an empty folder of its own (the default one may hold this PC's real install, as Fallout 4 does)
            Settings.InstallDirs[id] = fake + "-new";
            Settings.InstalledVersions.Remove(id);
        }
        if (narrow) { _shotW0 = Width; Width = MinWidth; }
        ShotBuildPage(id, null);
        // a new player's "Build it yourself" as the click makes it: the required mods only are saved, so the
        // size and the files on the page are counted from them (put back by the next ShotBuildPage)
        if (pick == "custom" && !installed && Services.ModChoices.CoreOnly(Settings, m) is { } core)
        {
            _shotChoicesFor = id; _shotFromLevel = false;
            _shotChoicesBefore = Settings.ModChoices.TryGetValue(id, out var cb) ? new Dictionary<string, bool>(cb, StringComparer.OrdinalIgnoreCase) : null;
            Services.ModChoices.Save(Settings, m, core.Select(x => (x.Key, x.Value)));
        }
        _setup.ShotChoice(pick, open);
    }

    private void ShotBuildPage(string? id, string? state)
    {
        if (_shotVariant is { } sv)
        {
            if (sv.Old == null) Settings.VariantChoice.Remove(sv.Tile); else Settings.VariantChoice[sv.Tile] = sv.Old;
            _shotVariant = null;
        }
        if (_shotChoicesFor != null)
        {
            if (_shotChoicesBefore == null) Settings.ModChoices.Remove(_shotChoicesFor); else Settings.ModChoices[_shotChoicesFor] = _shotChoicesBefore;
            if (_shotFromLevel) Settings.ChoicesFromLevel.Add(_shotChoicesFor);
            Services.ModChoices.SyncPacks(Settings, Core.Catalog.Find(_shotChoicesFor)!);
            _shotChoicesFor = null; _shotChoicesBefore = null;
        }
        if (id == null || Core.Catalog.Find(id) is not { } m) return;
        if (state == "custom")
        {
            Services.ModChoices.Custom(Settings, m); // a 0.1.30 level becomes choices first, so it comes back after the shot
            _shotChoicesFor = id;
            _shotFromLevel = Settings.ChoicesFromLevel.Remove(id); // the shot shows the player's own change
            _shotChoicesBefore = Settings.ModChoices.TryGetValue(id, out var b) ? new Dictionary<string, bool>(b, StringComparer.OrdinalIgnoreCase) : null;
            var heavy = Services.ModChoices.Items(Settings, m).Where(i => i.Kind == "heavy").Take(2).ToList();
            var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in heavy) map[i.Folder] = true;
            Settings.ModChoices[id] = map;
            Services.ModChoices.SyncPacks(Settings, m);
        }
        // a variant of a tile (Neon Nights 2.51) is shown as the picked one, else the tile shows the other variant
        if (Services.Variants.Has(m))
        {
            _shotVariant = (m.TileId, Settings.VariantChoice.TryGetValue(m.TileId, out var ov) ? ov : null);
            Settings.VariantChoice[m.TileId] = m.Id;
        }
        Select(m);
        _library.ShowGrid();
        _setup.ResetForModlist();
        ShowSetup();
    }

    private async Task ShotBuildListAsync(string dir, string lang)
    {
        if (Core.Catalog.Find("neon-nights") is not { } nn) return;
        var items = Services.ModChoices.Items(Settings, nn);
        var core = items.FirstOrDefault(i => i.Core && i.About.Length > 0);
        var mains = items.Where(i => i.Kind == "main" && !i.Core && i.DefaultOn && i.About.Length > 0 && i.Author.Length > 0).Take(3).ToList();
        var heavy = items.FirstOrDefault(i => i.Kind == "heavy" && i.About.Length > 0) ?? items.FirstOrDefault(i => i.Kind == "heavy");
        var high = items.FirstOrDefault(i => i.Kind == "high" && i.About.Length > 0);
        var rows = new[] { core, mains.ElementAtOrDefault(0), mains.ElementAtOrDefault(1), heavy, mains.ElementAtOrDefault(2), high }.Where(i => i != null).Select(i => i!).ToList();
        var fake = Path.Combine(Core.AppConfig.DataDir, "shot-build", "Neon");
        var hadDir = Settings.InstallDirs.TryGetValue(nn.Id, out var oldDir);
        var hadChoice = Settings.ModChoices.TryGetValue(nn.Id, out var oldChoice);
        try
        {
            foreach (var i in rows.Where(i => i.Kind != "heavy"))
            {
                SafeFile.CreateDir(Path.Combine(fake, "mods", i.Folder));
                SafeFile.WriteAllBytes(Path.Combine(fake, "mods", i.Folder, "sample.archive"), new byte[340 * 1024]);
            }
            Settings.InstallDirs[nn.Id] = fake;
            var off = mains.ElementAtOrDefault(1);
            Settings.ModChoices[nn.Id] = off != null ? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) { [off.Folder] = false } : new();
            var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, nn, rows.Select(i => i.Folder).ToList());
            var holder = new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh };
            holder.Measure(new Size(holder.Width, holder.Height));
            holder.Arrange(new Rect(holder.DesiredSize));
            holder.UpdateLayout();
            await Task.Delay(300);
            SaveElement(holder, Path.Combine(dir, $"{lang}-g6e-mods-list.png"));
            var name = off?.Name ?? "8ug Suit - Archive XL";
            foreach (var (nm, dlg) in new[]
            {
                ("g6f-delete-dialog", Views.Dialog.ForShots(Core.Loc.F("mods.delete.text", Views.ModsWindow.Gb(340L * 1024 * 1024)), Core.Loc.F("mods.delete.ask", name),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Core.Loc.T("mods.delete"), Core.Loc.T("mods.cancel"), danger: true)),
                ("g6g-get-dialog", Views.Dialog.ForShots(Core.Loc.F("build.get.ask", 3, Views.ModsWindow.Gb(2_254_857_830)), Core.Loc.T("build.custom"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes, Core.Loc.T("build.get.yes"), Core.Loc.T("build.get.no"))),
            })
            {
                dlg.Measure(new Size(dlg.Width, double.PositiveInfinity));
                dlg.Arrange(new Rect(dlg.DesiredSize));
                dlg.UpdateLayout();
                await Task.Delay(300);
                SaveElement(dlg, Path.Combine(dir, $"{lang}-{nm}.png"));
            }
        }
        finally
        {
            if (hadDir) Settings.InstallDirs[nn.Id] = oldDir!; else Settings.InstallDirs.Remove(nn.Id);
            if (hadChoice) Settings.ModChoices[nn.Id] = oldChoice!; else Settings.ModChoices.Remove(nn.Id);
            try { SafeFile.DeleteDir(Path.Combine(Core.AppConfig.DataDir, "shot-build"), true); } catch { }
        }
    }

    /// <summary>"Build it yourself" of Starfield "Funky": the list right after opening it, a mod switched on with
    /// what it needs ("needed for X"), the window "goes off with it", the window "they don't work together" (test names: the
    /// data have no such pair yet).</summary>
    /// <summary>The real first files of Starfield "Funky" for a free account: a mod's own archive, then translators' archives.</summary>
    /// <summary>Made-up game folders in the launcher's data (never a real game): new player, a 0.1.30 player, after a switch, a broken switch.</summary>
    private async Task ShotGtaButtonsAsync(string dir, string lang)
    {
        if (Core.Catalog.Find("gta5") is not { } gm) return;
        // another made-up game folder (a mirror of a test game's state files) may be named
        var game = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_GTAGAME") is { Length: > 0 } named ? named : Path.Combine(Core.AppConfig.DataDir, "shot-gta", "switched");
        if (!File.Exists(Path.Combine(game, Services.GtaInstallService.GameExe))) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), "no shot-gta\\switched: run GTABUILDS once\n"); return; }
        Views.GtaWindow.ShotPath = @"D:\Games\Grand Theft Auto V Enhanced";
        Services.GtaInstallService.ShotSizes = new() { ["funky"] = (3_758_096_384, 1_284), ["current"] = (2_684_354_560, 962), ["custom"] = (5_046_586_573, 1_911) };
        const string key = "gta5-build:funky";
        var had = Settings.InstalledVersions.TryGetValue(key, out var was);
        try
        {
            async Task Shot(string name, string? stamp, string? pick = null)
            {
                if (stamp == null) Settings.InstalledVersions.Remove(key); else Settings.InstalledVersions[key] = stamp;
                var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, gm, game, pick);
                var holder = new System.Windows.Controls.Border { Background = gbg, Child = gb, Width = gw, Height = 1500 };
                holder.Measure(new Size(holder.Width, holder.Height));
                holder.Arrange(new Rect(holder.DesiredSize));
                holder.UpdateLayout();
                await Task.Delay(300);
                SaveElement(holder, Path.Combine(dir, $"{lang}-{name}.png"));
            }
            // installed by this launcher: the version it put in is the one in the data now
            await Shot("gta-9a-funky-installed", Services.GtaInstallService.LoadPack("main")?.ListVersion);
            // installed earlier (no version kept)
            await Shot("gta-9b-funky-installed-unknown", null);
            // the data has a newer version than the one in the game
            await Shot("gta-9c-funky-new-version", "0.0.1");
            // the build set aside ("Build it yourself", maybe unfinished) picked
            await Shot("gta-9d-custom-picked", null, Services.GtaInstallService.BuildCustom);

            // every state of the window, one pink main button, no grey one that does nothing
            var root = Path.Combine(Core.AppConfig.DataDir, "shot-gta", "states");
            string State(string name, string? active, params string[] aside)
            {
                var g = Path.Combine(root, name);
                if (Directory.Exists(g)) SafeFile.DeleteDir(g, true);
                SafeFile.CreateDir(Path.Combine(g, "_FunkyPlay"));
                SafeFile.WriteAllText(Path.Combine(g, Services.GtaInstallService.GameExe), "exe");
                SafeFile.WriteAllText(Path.Combine(g, "_FunkyPlay", "installed.txt"), active == null ? "x scripts\n" : "+ scripts\\mod1.dll\n+ dinput8.dll\n");
                if (active != null) SafeFile.WriteAllText(Path.Combine(g, "_FunkyPlay", "active.txt"), active + "\t0");
                foreach (var id in aside)
                {
                    var b = Path.Combine(g, "_FunkyPlay", "builds", id);
                    SafeFile.CreateDir(b);
                    SafeFile.WriteAllText(Path.Combine(b, "installed.txt"), "+ scripts\\mod1.dll\n+ dinput8.dll\n");
                    SafeFile.WriteAllText(Path.Combine(b, "level.txt"), "0");
                }
                return g;
            }
            async Task Win(string name, string g, string? pick, bool fetching = false)
            {
                var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, gm, g, pick, fetching: fetching);
                var holder = new System.Windows.Controls.Border { Background = gbg, Child = gb, Width = gw, Height = 1500 };
                holder.Measure(new Size(holder.Width, holder.Height));
                holder.Arrange(new Rect(holder.DesiredSize));
                holder.UpdateLayout();
                await Task.Delay(300);
                SaveElement(holder, Path.Combine(dir, $"{lang}-{name}.png"));
            }
            const string F = Services.GtaInstallService.BuildFunky, C = Services.GtaInstallService.BuildCustom;
            Settings.InstalledVersions.Remove(key);
            var clean = State("clean-both-aside", null, F, C);
            await Win("gta-10a-clean-funky-aside", clean, F);
            await Win("gta-10b-clean-custom-aside", clean, C);
            var both = State("funky-in-custom-aside", F, C);
            await Win("gta-10c-funky-in-custom-aside-picked", both, C);
            await Win("gta-10d-funky-in-funky-picked", both, F);
            var one = State("funky-in-custom-new", F);
            await Win("gta-10e-custom-not-installed-picked", one, C);
            await Win("gta-10f-installing", one, C, fetching: true);
            var runs = Settings.InstallRuns;
            var hadRun = runs.TryGetValue(gm.Id, out var run);
            runs[gm.Id] = new Services.InstallRun { State = Services.InstallState.Paused, At = DateTime.Now, Percent = 40 };
            try { await Win("gta-10g-paused", one, C); await Win("gta-10h-paused-aside-picked", both, C); }
            finally { if (hadRun) runs[gm.Id] = run!; else runs.Remove(gm.Id); }
        }
        finally
        {
            if (had) Settings.InstalledVersions[key] = was!; else Settings.InstalledVersions.Remove(key);
            Views.GtaWindow.ShotPath = null; Services.GtaInstallService.ShotSizes = null;
        }
    }

    private async Task ShotMeasureAsync(string dir, string lang)
    {
        foreach (var (name, measure) in new[] { ("c1-consent", true), ("c2-statistics-tick", false) })
        {
            var (body, bg, width) = Views.StatsConsentWindow.ForShots(measure);
            var holder = new System.Windows.Controls.Border { Background = bg, Child = body, Width = width };
            holder.Measure(new Size(width, double.PositiveInfinity)); holder.Arrange(new Rect(holder.DesiredSize)); holder.UpdateLayout();
            await Task.Delay(300);
            SaveElement(holder, Path.Combine(dir, $"{lang}-{name}.png"));
        }
        var all = (FrameworkElement)Content;
        var (stats, meas) = (Settings.StatsConsent, Settings.MeasureConsent);
        async Task Shot(string name, double w, double h)
        {
            Width = w; Height = h;
            await Task.Delay(900);
            SaveElement(all, Path.Combine(dir, $"{lang}-{name}.png"));
        }
        try
        {
            NavSettings.IsChecked = true;
            foreach (var (name, on) in new[] { ("c3-settings-off", "no"), ("c3-settings-on", "yes") })
            {
                Settings.StatsConsent = Settings.MeasureConsent = on;
                _settingsView.ShotStats();
                await Shot(name, 1280, 800);
            }
            ShowFeel("neon-nights-251", _ => { });
            NavLibrary.IsChecked = true;
            _library.ShowGrid();
            await Shot("c4-after-game", 1280, 800);
            await Shot("c4n-after-game-narrow", MinWidth, MinHeight);
            NavHome.IsChecked = true;
            await Shot("c4h-after-game-home-narrow", MinWidth, MinHeight);
            OpenModlist("neon-nights-251");
            await Shot("c4p-after-game-page-narrow", MinWidth, MinHeight);
            await Shot("c4p-after-game-page", 1280, 800);
        }
        finally { CornerCard.Visibility = Visibility.Collapsed; CornerCard.Child = null; (Settings.StatsConsent, Settings.MeasureConsent) = (stats, meas); }
    }

    private async Task ShotMatchAsync(string dir, string lang, double dh)
    {
        static Services.HardwareInfo Pc(string gpu, double vram, string cpu, int threads, double ram) => new() { Gpu = gpu, VramGb = vram, Cpu = cpu, Threads = threads, Cores = threads / 2, RamGb = ram };
        // 6 GB is below the least for our games now; Fallout 4's screens show a good card with an old processor
        var older = Pc("NVIDIA GeForce RTX 3070", 8, "Intel(R) Core(TM) i7-4770 CPU @ 3.40GHz", 8, 15.9);
        var laptop = Pc("NVIDIA GeForce RTX 3060 Laptop GPU", 6, "12th Gen Intel(R) Core(TM) i5-12500H", 16, 15.7);
        var strong = Pc("NVIDIA GeForce RTX 4080 Laptop GPU", 12, "13th Gen Intel(R) Core(TM) i7-13700HX", 24, 31.7);
        var unknownCard = Pc("NVIDIA GeForce RTX 9070 Ti SUPER", 16, "AMD Ryzen 7 9800X3D 8-Core Processor", 16, 63.8);
        var old = Pc("NVIDIA GeForce GTX 960", 2, "Intel(R) Core(TM) i5-4460  CPU @ 3.20GHz", 4, 7.9);
        const long Gb = 1L << 30;
        var space = new Views.PcMatchWindow.Space("C:", 210 * Gb, 84 * Gb);
        async Task Body(FrameworkElement b, Brush bg, double w, double h, string name)
        {
            var frame = new System.Windows.Controls.Border { Background = bg, Child = b, Width = w, Height = h };
            frame.Measure(new Size(w, double.IsNaN(h) ? double.PositiveInfinity : h));
            frame.Arrange(new Rect(frame.DesiredSize));
            frame.UpdateLayout();
            await Task.Delay(300);
            SaveElement(frame, Path.Combine(dir, $"{lang}-{name}.png"));
        }
        async Task Win(string id, Services.HardwareInfo hw, string name, bool all = false, Dictionary<string, bool>? mine = null, Views.PcMatchWindow.Space? sp = null, double? width = null, string? gta = null, string[]? only = null)
        {
            var m = Core.Catalog.Find(id)!;
            var model = gta != null ? Services.PcMatch.ForGta(Settings, gta)! : Services.PcMatch.For(Settings, m)!;
            var fit = Services.PcMatch.Of(hw, model.Data, m.PcCheck);
            var (b, bg, w, h) = Views.PcMatchWindow.ForShots(model, hw, fit, mine, sp ?? space, all, width, only);
            await Body(b, bg, w, h, name);
        }
        async Task Page(Action show, string name, double height = 1240)
        {
            Height = height + dh;
            show();
            await Task.Delay(3500);
            Save(Path.Combine(dir, $"{lang}-{name}.png"));
        }
        var fo = Core.Catalog.Find("fallout4")!;
        var had = Settings.AdultAnswer;
        Settings.AdultAnswer = "none"; // the mockups' numbers: a new player without 18+
        try
        {
            void Applied(string id, Services.HardwareInfo hw, bool draft, bool own = true)
            {
                var m = Core.Catalog.Find(id)!;
                var model = Services.PcMatch.For(Settings, m)!;
                var fit = Services.PcMatch.Of(hw, model.Data, m.PcCheck);
                var set = model.Set(fit.G, fit.P);
                Services.PcMatch.Apply(Settings, m, model.Shown(fit.G, fit.P), set, set, "funky", draft, fit.BelowGame);
                if (!draft && own)
                {
                    var two = model.Rows.Where(r => !r.Locked && !r.Auto && r.DefaultOn && set[r.Folder] && model.Rules.GoOffWith(r.Folder, set).Count == 0).Take(2).Select(r => r.Folder).ToHashSet();
                    Services.ModChoices.Save(Settings, m, set.Select(x => (x.Key, x.Value && !two.Contains(x.Key))));
                }
            }
            void Clean(string id) { Settings.PcMatch.Clear(); Settings.CustomDraft.Remove(id); Settings.ModChoices.Remove(id); }
            Clean("fallout4");
            await Page(() => ShotChoicePage("fallout4", false, "funky", false, false), "m1-page-new");
            await Page(() => { ShotChoicePage("fallout4", false, "funky", false, false); Applied("fallout4", older, false); _setup.ShotChoice("custom", false); }, "m2-page-applied");
            await Page(() => { ShotChoicePage("fallout4", false, "funky", false, true); _setup.ShotChoice("custom", false); }, "m2n-page-applied-narrow");
            Clean("fallout4");
            await Page(() => { ShotChoicePage("fallout4", false, "funky", false, false); Applied("fallout4", older, false, own: false); _setup.ShotChoice("custom", false); }, "m9-page-at-once");
            await Page(() => { ShotChoicePage("fallout4", false, "funky", false, true); _setup.ShotChoice("custom", false); }, "m9n-page-at-once-narrow");
            Clean("fallout4");
            await Page(() => { ShotChoicePage("fallout4", false, "funky", false, false); Applied("fallout4", strong, false, own: false); _setup.ShotChoice("funky", false); }, "m9f-page-at-once-full");
            Clean("fallout4");
            await Page(() => { ShotChoicePage("starfield", false, "funky", false, false); Applied("starfield", laptop, false, own: false); _setup.ShotChoice("custom", false); }, "m9b-page-below-game");
            Clean("starfield"); Clean("fallout4");
            await Page(() => ShotChoicePage("fallout4", true, "funky", false, false, "0.1.7"), "m2c-page-installed-other", 1500);
            await Page(() => { Applied("fallout4", older, true); _setup.ShotChoice("custom", false); }, "m2d-page-installed-draft", 1500);
            Clean("fallout4");
            await Page(() => { ShotChoicePage(null, false, "", false, false); ShotBuildPage(null, null); }, "m2z-back", 800);

            Settings.InstallDirs["fallout4"] = Path.Combine(Core.AppConfig.DataDir, "shot-cards", "fallout4-new"); // the same new player as on the page: this PC has the game installed with its older lists
            await Win("fallout4", older, "m3-window");
            var f4 = Services.PcMatch.For(Settings, fo)!;
            var fset = f4.Set(3, 1);
            var up = f4.Rows.First(r => r.DefaultOn && !fset[r.Folder] && f4.Rules.Needs(r.Folder).Count == 0).Folder;
            var down = f4.Rows.First(r => !r.Locked && !r.Auto && fset[r.Folder] && f4.Rules.GoOffWith(r.Folder, fset).Count == 0).Folder;
            await Win("fallout4", older, "m4-window-all", all: true, mine: new() { [up] = true, [down] = false });
            // the marks "turned on / off by you": the search leaves only these two rows
            await Win("fallout4", older, "m4b-window-marks", all: true, mine: new() { [up] = true, [down] = false }, only: new[] { up, down });
            var (lb, lbg, lw, lh) = Views.ModsWindow.ForShots(Settings, fo, custom: true);
            await Body(lb, lbg, lw, lh, "m8-mod-list");
            await Win("fallout4", older, "m3n-window-narrow", width: MinWidth - 20);
            await Win("fallout4", older, "m3s-window-no-space", sp: new("C:", 40 * Gb, 84 * Gb));
            await Win("fallout4", strong, "m3f-window-full");
            await Win("fallout4", unknownCard, "m3g-window-guessed");
            if (Core.Catalog.Find("starfield") != null)
            {
                Settings.InstallDirs["starfield"] = Path.Combine(Core.AppConfig.DataDir, "shot-cards", "starfield-new"); // a new player, not the build on this PC with its older lists
                await Win("starfield", laptop, "m7-window-below-game");
                await Win("starfield", strong, "m7b-window-starfield-full");
            }
            Settings.AdultAnswer = "";
            var with18 = Services.PcMatch.For(Settings, fo)!;
            var (off, stay) = with18.Lighten(with18.Rows.ToDictionary(r => r.Folder, r => r.DefaultOn, StringComparer.OrdinalIgnoreCase), 1, 2);
            var names = off.Select(with18.NameOf).ToList();
            var L = (string k) => Core.Loc.T(k);
            foreach (var (name, body) in new (string, UIElement)[]
            {
                ("m5a-lighten", Views.PcMatchSheets.LightenBody(names, stay.Count, _ => { })),
                ("m5a2-lighten-list", Views.PcMatchSheets.LightenBody(names, stay.Count, _ => { }, open: true)),
                ("m5a3-lighten-nothing", Views.PcMatchSheets.LightenBody(new List<string>(), stay.Count, _ => { })),
                ("m5a4-lighten-fits", Views.PcMatchSheets.LightenBody(new List<string>(), 0, _ => { })),
                ("m5a5-lighten-no-stay", Views.PcMatchSheets.LightenBody(names, 0, _ => { })),
                ("m5b-two-cards", Views.PcMatchSheets.CardsBody(new List<Services.GpuCard> { new("NVIDIA GeForce RTX 3060 Laptop GPU", 6, false), new("AMD Radeon RX 7800 XT", 16, false), new("Intel(R) UHD Graphics", 0.1, true) }, _ => { })),
                ("m5c-unknown", Views.PcMatchSheets.UnknownBody(_ => { })),
                ("m5d-below", Views.PcMatchSheets.BelowBody(old, _ => { })),
                ("m6b-own-set", Views.PcMatchSheets.AskBody(L("match.own"), L("match.own.yes"), L("match.own.no"), _ => { })),
                ("m6c-started", Views.PcMatchSheets.AskBody(L("match.started"), L("match.started.yes"), L("mods.cancel"), _ => { })),
            })
                await Body(Views.PcMatchSheets.Frame(body), (Brush)FindResource("Bg"), 608, double.NaN, name);

            if (Core.Catalog.Find("gta5") is { } gm)
            {
                var game = Path.Combine(Core.AppConfig.DataDir, "shot-gta-match");
                SafeFile.CreateDir(game);
                SafeFile.WriteAllText(Path.Combine(game, Services.GtaInstallService.GameExe), "exe");
                Views.GtaWindow.ShotPath = @"D:\Games\Grand Theft Auto V Enhanced";
                try
                {
                    async Task Gta(string name, string? pick) { var (b, bg, w, h) = Views.GtaWindow.ForShots(Settings, gm, game, pick); await Body(b, bg, w, 1100, name); }
                    await Gta("g1-gta-new", null);
                    var small = new Views.PcMatchWindow.Space("D:", 210 * Gb, 21 * Gb);
                    await Win("gta5", old, "g2-gta-window", sp: small, gta: game);
                    if (Views.GtaModsWindow.ForShots(Settings, game, Path.Combine(Core.AppConfig.DataDir, "shot-gta-dl")) is var (gb, gbg, gw, gh)) await Body(gb, gbg, gw, gh, "g4-gta-mod-list");
                    await Win("gta5", strong, "g2f-gta-window-full", sp: small, gta: game);
                    var model = Services.PcMatch.ForGta(Settings, game)!;
                    var set = model.Set(1, 1);
                    Services.PcMatch.ApplyGta(Settings, 1, set, set, "funky", installed: false);
                    await Gta("g3-gta-applied", Services.GtaInstallService.BuildCustom);
                    Services.PcMatch.Undo(Settings, gm, Services.GtaInstallService.CustomKey);
                }
                finally { Views.GtaWindow.ShotPath = null; }
            }
        }
        finally { Settings.AdultAnswer = had; Height = _shotBaseHeight + dh; }
    }

    private async Task ShotGtaBuildsAsync(string dir, string lang)
    {
        if (Core.Catalog.Find("gta5") is not { } gm) return;
        var root = Path.Combine(Core.AppConfig.DataDir, "shot-gta");
        string Game(string name, params (string Rel, string Text)[] files)
        {
            var g = Path.Combine(root, name);
            if (Directory.Exists(g)) SafeFile.DeleteDir(g, true);
            SafeFile.CreateDir(g);
            SafeFile.WriteAllText(Path.Combine(g, Services.GtaInstallService.GameExe), "exe");
            foreach (var (rel, text) in files)
            {
                SafeFile.CreateDir(Path.GetDirectoryName(Path.Combine(g, rel))!);
                SafeFile.WriteAllText(Path.Combine(g, rel), text);
            }
            return g;
        }
        var mods = Enumerable.Range(1, 40).Select(i => ($"scripts/mod{i}.dll", new string('x', 200_000))).ToList();
        var journal = string.Join("\n", mods.Select(m => "+ " + m.Item1.Replace('/', '\\'))) + "\na args.txt\t-nobattleye\n";
        var fresh = Game("new");
        var legacy = Game("legacy", mods.Append(("_FunkyPlay/installed.txt", journal)).ToArray());
        var shelvedFiles = mods.Select(m => ("_FunkyPlay/builds/current/files/" + m.Item1, m.Item2));
        var switched = Game("switched", mods.Take(30).Append(("_FunkyPlay/installed.txt", string.Join("\n", mods.Take(30).Select(m => "+ " + m.Item1.Replace('/', '\\')))))
            .Concat(shelvedFiles).Append(("_FunkyPlay/active.txt", "funky\t0")).Append(("_FunkyPlay/builds/current/installed.txt", journal))
            .Append(("_FunkyPlay/builds/current/level.txt", "1")).ToArray());
        var pending = Game("pending", mods.Take(10).Append(("_FunkyPlay/installed.txt", string.Join("\n", mods.Take(10).Select(m => "+ " + m.Item1.Replace('/', '\\')))))
            .Concat(shelvedFiles).Append(("_FunkyPlay/builds/current/installed.txt", journal)).Append(("_FunkyPlay/switch.txt", "current\tfunky\tinstall\t0")).ToArray());
        // a player's path and real-looking sizes, not our temp folder and its few MB
        Views.GtaWindow.ShotPath = @"D:\Games\Grand Theft Auto V Enhanced";
        Services.GtaInstallService.ShotSizes = new() { ["funky"] = (3_758_096_384, 1_284), ["current"] = (2_684_354_560, 962), ["custom"] = (5_046_586_573, 1_911) };
        try {
        async Task Window(string game, string? pick, string name, List<string>? cleanNve = null, bool details = false)
        {
            var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, gm, game, pick, cleanNve, details);
            var holder = new System.Windows.Controls.Border { Background = gbg, Child = gb, Width = gw, Height = 1500 };
            holder.Measure(new Size(holder.Width, holder.Height));
            holder.Arrange(new Rect(holder.DesiredSize));
            holder.UpdateLayout();
            await Task.Delay(300);
            SaveElement(holder, Path.Combine(dir, $"{lang}-{name}.png"));
        }
        // Script Hook V goes aside with the build in the game; a build in the game without it
        var shv = new[] { "ScriptHookV.dll", "xinput1_4.dll", "args.txt" };
        var leaving = Game("leaving", mods.Concat(shv.Select(f => (f, "x"))).Append(("_FunkyPlay/active.txt", "current\t0"))
            .Append(("_FunkyPlay/installed.txt", journal + string.Join("\n", shv.Select(f => "+ " + f)))).ToArray());
        await Window(leaving, "funky", "shv-leaves");
        await Window(leaving, "current", "shv-in-current");
        await Window(switched, "funky", "shv-missing");
        await Window(fresh, null, "gta-1-new-player");
        await Window(legacy, null, "gta-2-player-030-current");
        await Window(legacy, Services.GtaInstallService.BuildFunky, "gta-3-player-030-picks-funky", details: true);
        await Window(switched, Services.GtaInstallService.BuildCurrent, "gta-4-funky-in-game-current-aside");
        await Window(pending, null, "gta-5-switch-interrupted");
        // "Restore clean game" with our lines still in NVE's list
        await Window(legacy, null, "gta-7-restore-nve-lines", new List<string> { "<Item>dlcpacks:/xcarpack_01/</Item>", "<Item>dlcpacks:/Real_LA_Peds_Overhaul/</Item>" });
        // the questions and the BattlEye window
        string N(string id) => Core.Loc.T(id switch { "funky" => "build.funky", "current" => "build.current", _ => "build.custom" });
        var dialogs = new[]
        {
            ("gta-8a-ask-switch", Views.Dialog.ForShots(Views.GtaWindow.Cap(Core.Loc.F("gta.sw.ask", Views.GtaWindow.Nom("current"), Views.GtaWindow.Acc("funky"), Services.GtaInstallService.Gb(2_684_354_560), Views.GtaWindow.Cap(Views.GtaWindow.Nom("current")))), N("funky"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes)),
            ("gta-8b-ask-nve", Views.Dialog.ForShots(Core.Loc.T("gta.sw.nve"), N("funky"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)),
            ("gta-8c-missing-files", Views.Dialog.ForShots(Core.Loc.F("gta.sw.missing", 2, "scripts\\EnhancedNativeTrainer.asi\nscripts\\EnhancedNativeTrainer.ini"), Core.Loc.T("gta.sw.missing.title"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Core.Loc.T("gta.sw.missing.yes"), Core.Loc.T("mods.cancel"))),
            ("gta-8d-restore-ask", Views.Dialog.ForShots(Core.Loc.T("gta.restore.ask"), Core.Loc.T("gta.restore"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)),
            ("gta-8e-battleye", Views.Dialog.ForShots(Core.Loc.T("gta.be.text"), Core.Loc.T("gta.be.title"), MessageBoxButton.OK, MessageBoxImage.Warning)),
        };
        foreach (var (nm, dlg) in dialogs)
        {
            dlg.Measure(new Size(dlg.Width, double.PositiveInfinity));
            dlg.Arrange(new Rect(dlg.DesiredSize));
            dlg.UpdateLayout();
            await Task.Delay(300);
            SaveElement(dlg, Path.Combine(dir, $"{lang}-{nm}.png"));
        }
        if (Views.GtaModsWindow.ForShots(Settings, fresh, Path.Combine(root, "downloads-new-player")) is var (mb, mbg, mw, mh))
        {
            var frame = new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh };
            frame.Measure(new Size(frame.Width, frame.Height));
            frame.Arrange(new Rect(frame.DesiredSize));
            frame.UpdateLayout();
            await Task.Delay(300);
            SaveElement(frame, Path.Combine(dir, $"{lang}-gta-6-build-yourself.png"));
        }
        if (Views.GtaModsWindow.ForShots(Settings, fresh, Path.Combine(root, "downloads-new-player"), lower: true) is var (lb, lbg, lw, lh))
        {
            var frame = new System.Windows.Controls.Border { Background = lbg, Child = lb, Width = lw, Height = lh };
            frame.Measure(new Size(frame.Width, frame.Height));
            frame.Arrange(new Rect(frame.DesiredSize));
            frame.UpdateLayout();
            await Task.Delay(300);
            SaveElement(frame, Path.Combine(dir, $"{lang}-gta-6b-build-yourself-lower.png"));
        }
        }
        finally { Views.GtaWindow.ShotPath = null; Services.GtaInstallService.ShotSizes = null; }
    }

    private async Task ShotManualTrAsync(string dir, string lang)
    {
        var items = new List<ManualItem>
        {
            new() { ModName = "Infiltrator 2 - Spacesuit Outfit and Weapon", GameDomain = "starfield", ModId = 8993, FileId = 74604, Size = 250_375_951, ArchiveName = "Infiltrator 2 (ZBB) 8993 2.00.zip" },
            new() { ModName = Core.Loc.F("manual.tr", "Infiltrator 2 - Spacesuit Outfit and Weapon"), GameDomain = "starfield", ModId = 11177, FileId = 44153, Size = 7228, ArchiveName = "Infiltrator 2 Russian Translation-11177.zip", Optional = true },
            new() { ModName = Core.Loc.F("manual.tr", "All Vehicles Have Storage"), GameDomain = "starfield", ModId = 14014, FileId = 53209, Size = 2352, ArchiveName = "All Vehicles Have Storage RUS-14014.7z", Optional = true },
            new() { ModName = Core.Loc.F("manual.tr", "Balanced Ballistics (And Lasers)"), GameDomain = "starfield", ModId = 15473, FileId = 68440, Size = 6716, ArchiveName = "Balanced Ballistics RU 15473.zip", Optional = true },
        };
        var dl = Path.Combine(dir, "_downloads");
        SafeFile.CreateDir(dl);
        var w = new Views.ManualDownloadWindow(items, dl)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false,
        };
        w.Show();
        await Task.Delay(6000);
        await SaveWindowBody(w, Path.Combine(dir, $"{lang}-manual-translators.png"), keep: true);
        // "Support" pressed during the manual download: the chat opens over this window, the queue stays
        try
        {
            // the real "Support" button of the window, pressed twice: one report, attached to the message, nothing sent
            Views.HelpButtons.ReportFolder = Path.Combine(dir, "_report-" + lang);
            SafeFile.CreateDir(Views.HelpButtons.ReportFolder);
            var help = ((System.Windows.Controls.Panel)w.HelpHost.Content).Children.OfType<System.Windows.Controls.Button>().ToList();
            for (var press = 0; press < 2; press++)
            {
                help[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                for (var i = 0; i < 100 && (i < 4 || !help[0].IsEnabled); i++) await Task.Delay(250);
            }
            SafeFile.AppendAllText(Path.Combine(dir, "support-button.txt"), $"{lang}: buttons {help.Count} ({string.Join(", ", help.Select(b => b.Content))}), report attached {Views.SupportChatWindow.HasReport}, "
                + $"files {Directory.GetFiles(Views.HelpButtons.ReportFolder).Length}, manual window open {w.IsVisible}\n");
            await Task.Delay(1500);
            if (Views.SupportChatWindow.Current is { } cw && w.Content is FrameworkElement mb && cw.Content is FrameworkElement cb)
            {
                double W = double.IsNaN(w.Width) ? Math.Max(w.ActualWidth, 1400) : w.Width, H = double.IsNaN(w.Height) ? Math.Max(w.ActualHeight, 900) : w.Height;
                w.Content = null; cw.Content = null;
                var back = new System.Windows.Controls.Border { Background = w.Background ?? (Brush)FindResource("Bg"), Child = mb, Width = W, Height = H };
                var chat = new System.Windows.Controls.Border
                {
                    Background = cw.Background ?? (Brush)FindResource("Bg"), Child = cb, Width = double.IsNaN(cw.Width) ? 560 : cw.Width, Height = double.IsNaN(cw.Height) ? Math.Min(H - 120, 720) : cw.Height,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.7 },
                };
                var g = new System.Windows.Controls.Grid { Width = W, Height = H, Children = { back, chat } };
                g.Measure(new Size(W, H)); g.Arrange(new Rect(0, 0, W, H)); g.UpdateLayout();
                await Task.Delay(300);
                SaveElement(g, Path.Combine(dir, $"{lang}-manual-support-chat.png"));
                g.Children.Clear(); back.Child = null; chat.Child = null; w.Content = mb; cw.Content = cb;
                cw.Close();
            }
        }
        catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-manual-support-chat: {e}\n"); }
        // the statistics consent window, as it opens after the privacy notice
        try
        {
            var (cb2, cbg, cwid) = Views.StatsConsentWindow.ForShots();
            var holder = new System.Windows.Controls.Border { Background = cbg, Child = cb2, Width = cwid };
            holder.Measure(new Size(cwid, double.PositiveInfinity)); holder.Arrange(new Rect(holder.DesiredSize)); holder.UpdateLayout();
            await Task.Delay(300);
            SaveElement(holder, Path.Combine(dir, $"{lang}-stats-consent.png"));
        }
        catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-stats-consent: {e}\n"); }
        w.Close();
    }

    /// <summary>every frame a new player meets on the way to Play in Fallout 4, in order. Throwaway login file,
    /// test folders, sample texts; no real login, download, install or game.</summary>
    /// <summary>("Простая установка"): every new screen for the report to us, RU and EN, numbered in the player's order.</summary>
    /// <summary>the card as the catalog has it ("Tested for stability" only where it is real).</summary>
    private static bool ShotRealStable;

    private async Task ShotAliveAsync(string dir, string lang)
    {
        FrameworkElement Ask(string running, string wanted)
        {
            var (text, yes) = Services.GameAlive.Words(running, wanted);
            return Views.Dialog.ForShots(text, Core.Loc.T("play.alive.title"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, yes, Core.Loc.T("addon.cancel"));
        }
        FrameworkElement Row(CheckItem c) => new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Padding = new Thickness(20), Width = 820, Child = _setup.ShotRow(c) };
        foreach (var (name, el) in new (string, FrameworkElement)[]
        {
            ("7-nowrite-warn", Row(new CheckItem(CheckState.Warning, Core.Loc.T("check.write.game.warn"), Core.Loc.F("check.write.game.warn.hint", @"D:\Games\Fallout 4")))),
            ("8-nowrite-stop", Row(new CheckItem(CheckState.Error, Core.Loc.F("check.write.no", Core.Loc.T("check.write.game")), Core.Loc.F("check.write.game.hint", @"D:\Games\Fallout 4")))),
            ("1-ask", Ask("Fallout 4", "Fallout 4")),
            ("2-ask-other", Ask("Cyberpunk 2077", "Starfield")),
            ("2b-ask-same-game", Ask("Neon Nights", "Runner Nights")),
            ("3-not-closed", Views.Dialog.ForShots(Core.Loc.T("play.alive.fail"), Core.Loc.T("play.alive.title"), MessageBoxButton.OK, MessageBoxImage.Warning)),
            ("4-starting", Views.ScreenToast.MessageForShots("Funky Launcher", Core.Loc.T("play.alive.starting"))),
            ("5-window-gone", Views.ScreenToast.MessageForShots(Core.Loc.T("hang.window.title"), Core.Loc.F("hang.window.text", "Fallout 4"))),
            ("6-mo2", Views.ScreenToast.MessageForShots("Funky Launcher", Core.Loc.T("play.alive.mo2"))),
        })
        {
            el.Measure(new Size(double.IsNaN(el.Width) ? double.PositiveInfinity : el.Width, double.PositiveInfinity));
            el.Arrange(new Rect(el.DesiredSize));
            el.UpdateLayout();
            await Task.Delay(300);
            SaveElement(el, Path.Combine(dir, $"{lang}-alive-{name}.png"));
        }
    }

    private async Task ShotNewTextsAsync(string dir, string lang, double dh)
    {
        if (Core.Catalog.Find("fallout4") is not { } fo) return;
        var L = Core.Loc.T;
        void Err(string what, Exception e) => SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-{what}: {e}\n");
        string F(string n) => Path.Combine(dir, $"{lang}-{n}.png");
        async Task Dlg(string n, FrameworkElement d)
        {
            try { d.Measure(new Size(d.Width, double.PositiveInfinity)); d.Arrange(new Rect(d.DesiredSize)); d.UpdateLayout(); await Task.Delay(300); SaveElement(d, F(n)); }
            catch (Exception e) { Err(n, e); }
        }
        async Task Page(string n, Action show, double h, Action? then = null)
        {
            try { Height = h + dh; show(); await Task.Delay(4000); if (then != null) { then(); await Task.Delay(800); } Save(F(n)); }
            catch (Exception e) { Err(n, e); }
        }
        async Task Win(string n, Window w)
        {
            try
            {
                w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -30000; w.Top = -30000; w.ShowInTaskbar = false; w.ShowActivated = false;
                w.Show(); await Task.Delay(1500); await SaveWindowBody(w, F(n)); w.Close();
            }
            catch (Exception e) { Err(n, e); }
        }
        // the 18+ question already answered "without 18+", so the window has the Nexus login step only
        async Task Before(string n, bool loginAfter, Action<Views.BeforeInstallWindow> act)
        {
            try
            {
                var li = false;
                var (body, w) = Views.BeforeInstallWindow.ForShots(new Views.BeforeInstallWindow.Context
                {
                    S = new Core.Settings { AdultAnswer = "none", AdultAnsweredAt = DateTime.Now }, M = fo, DiskShort = () => null, LoggedIn = () => li,
                    StartLogin = _ => Task.CompletedTask,
                });
                li = loginAfter;
                act(w);
                await Dlg(n, new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Child = body, Width = 688 });
            }
            catch (Exception e) { Err(n, e); }
        }
        var noLogin = Path.Combine(Core.AppConfig.DataDir, "shots-no-login-file");
        SafeFile.Delete(noLogin);
        Services.WabbajackService.TestLoginFile = noLogin;
        try
        {
            // 1-4 "Before installing", the Nexus login line; then all ticked
            await Before("n01-before-login-wabbajack-downloading", false, w => w.ShotLoginNote(Core.Loc.F("before.login.wj", 45)));
            await Before("n02-before-login-wait", false, w => w.ShotLoginNote(L("before.login.wait")));
            await Before("n03-before-login-fail", false, w => w.ShotLoginNote(Core.Loc.F("before.login.fail", "The system cannot find the file specified.")));
            await Before("n04-before-all-set", true, w => w.ShotLoginNote(null));
        }
        finally { Services.WabbajackService.TestLoginFile = null; }
        // 5 the mod list: the lock of a mod the author asks to keep (Neon Nights 2.51, "Build it yourself")
        if (Core.Catalog.Find("neon-nights-251") is { } nn)
            try
            {
                var had = Settings.ModChoices.TryGetValue(nn.Id, out var was);
                if (Services.ModChoices.CoreOnly(Settings, nn) is { } core) Services.ModChoices.Save(Settings, nn, core.Select(x => (x.Key, x.Value)));
                var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, nn, custom: true);
                await Dlg("n05-mods-required-by-author", new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh });
                if (had) Settings.ModChoices[nn.Id] = was!; else Settings.ModChoices.Remove(nn.Id);
            }
            catch (Exception e) { Err("n05", e); }
        // 6 the setup page after the mod list was closed (not installed yet)
        await Page("n06-build-saved", () => { ShotChoicePage("fallout4", false, "custom", false, false); }, 1640, () => _setup.Note(L("build.saved")));
        // 7-8 the question when mods switched on are not on disk, the title names the build in use
        await Dlg("n07-build-get-ask", Views.Dialog.ForShots(Core.Loc.F("build.get.ask", 3, Views.ModsWindow.Gb(2_254_857_830)), L("build.funky"),
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes, L("build.get.yes"), L("build.get.no")));
        // 9-12 the setup page of an installed modlist
        await Page("n09-build-get-running", () => { ShotChoicePage("fallout4", true, "funky", false, false); _setup.ShotIdle(); }, 1640,
            () => _setup.ShotText(L("build.get.running"), "Armorsmith Extended.7z"));
        await Page("n10-build-get-done", () => { ShotChoicePage("fallout4", true, "funky", false, false); _setup.ShotIdle(); }, 1640, () => _setup.ShotText(L("build.get.done"), ""));
        if (lang == "ru") await Page("n11-inst-translations", () => { ShotChoicePage("fallout4", false, "funky", false, false); _setup.ShotIdle(); }, 1640, () => _setup.ShotText(L("inst.tr.deltas"), ""));
        if (lang == "ru") await Page("n12-inst-translations-skipped", () => { ShotChoicePage("fallout4", true, "funky", false, false); _setup.ShotIdle(); }, 1640,
            () => { _setup.ShotDone(); _setup.ShotAppend(Core.Loc.F("inst.tr.skipped", 5)); });
        // 13-15 a file in use
        Settings.ActiveBuild["fallout4"] = Services.SeparateBuild.Funky;
        // the line points at "Restore": the page of a game with paid expansions (Starfield) and a copy of the profile,
        // made only inside the shots' own data folder
        if (Core.Catalog.Find("starfield") is { } sfm)
        {
            await Page("n13-profile-busy", () =>
            {
                ShotChoicePage("starfield", true, "current", false, false);
                // the copy goes into the page's own made-up install folder (removed with it), never into a real one
                var bdir = Services.DlcService.BackupDir(Settings, sfm);
                if (Path.GetFullPath(bdir).StartsWith(Path.GetFullPath(Core.AppConfig.DataDir), StringComparison.OrdinalIgnoreCase))
                {
                    var copy = Path.Combine(bdir, "20261217-2210");
                    SafeFile.CreateDir(copy);
                    SafeFile.WriteAllText(Path.Combine(copy, "funky-dlc.txt"), "shots");
                }
                else Err("n13", new InvalidOperationException("the install folder is outside the shots' data: no copy made, " + bdir));
                _setup.ShotIdle();
            }, 1640, () => _setup.ShowStopped(L("move.busy.profile")));
        }
        foreach (var (n, key) in new[] { ("n14-version-busy", "move.busy.version"), ("n15-play-busy", "move.busy.play") })
            await Page(n, () => { ShotChoicePage("fallout4", true, "funky", false, false); NavLibrary.IsChecked = true; Select(fo); _library.ShowTab("overview"); }, 1100, () => _library.ShotMessage(L(key)));
        Settings.ActiveBuild.Remove("fallout4");
        // 27-28: the variant line and our mod off next to the player's own Audioware
        if (Core.Catalog.Find("neon-nights-251") is { } nn27)
        {
            var tile = nn27.TileId;
            var had27 = Settings.VariantChoice.Remove(tile, out var was27);
            for (var i = 0; i < 40 && Services.Variants.FoundVersion(nn27) == null; i++) await Task.Delay(500);
            await Page("n27-variant-line", () => ShotChoicePage(nn27.Id, false, "funky", false, false), 1640, () => { });
            if (had27) Settings.VariantChoice[tile] = was27!;
            try
            {
                var fv = Services.ModChoices.Items(Settings, nn27).First(i => i.Folder.StartsWith("FunkyVoice ")).Folder;
                Services.ModChoices.AgainstForShots = m => m.Id == nn27.Id ? new Dictionary<string, string> { [fv] = "Audioware 1.12" } : null;
                var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, nn27, new[] { fv });
                await Dlg("n28-our-mod-off-next-to-his", new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh });
            }
            catch (Exception e) { Err("n28", e); }
            finally { Services.ModChoices.AgainstForShots = null; }
        }
        // 16-17 the report summary window (its title is in the window's frame, not on the picture)
        await Win("n17-report-view-none", Views.ReportPreview.Make(null, L("report.view.none")));
        // a usual summary too (the same window was empty for every report)
        await Win("n17b-report-view-summary", Views.ReportPreview.Make(null, "Funky Launcher 0.1.13\r\nWindows 11 · 32 GB RAM · RTX 4070\r\n\r\nNeon Nights 2.51: installed, 514 mods\r\nGame 2.51 found: D:\\SteamLibrary\\steamapps\\common\\Cyberpunk 2077\r\nLast error: none"));
        // 18-20 Settings, the 18+ card
        var (answerWas, atWas) = (Settings.AdultAnswer, Settings.AdultAnsweredAt);
        Settings.AdultAnswer = "full"; Settings.AdultAnsweredAt = new DateTime(2026, 12, 17);
        await Page("n18-settings-adult-full", () => { NavSettings.IsChecked = true; _settingsView.ShowAdult(); }, 1400);
        await Page("n19-settings-adult-asked", () => { NavSettings.IsChecked = true; _settingsView.ShowAdult(); }, 1400, () => _settingsView.ShotAdultAsked());
        await Dlg("n20-adult-on-saves", Views.Dialog.ForShots(L("adult.on.saves"), L("settings.adult"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No));
        (Settings.AdultAnswer, Settings.AdultAnsweredAt) = (answerWas, atWas);
        // 21 the message on the screen after a GTA 5 download in the background
        await Dlg("n21-gta-fetch-done", new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Padding = new Thickness(16), Width = 410,
            Child = Views.ScreenToast.MessageForShots("Funky Launcher", L("gta.fetch.done")) });
        // 22-24 the GTA 5 window, "Keys and settings" and "Mod authors" open; 25-26 "The game did not start" with both parts missing
        if (Core.Catalog.Find("gta5") is { } gm)
        {
            var game = Path.Combine(dir, "_gta-game");
            SafeFile.CreateDir(game);
            foreach (var f in new[] { "GTA5_Enhanced.exe", "PlayGTAV.exe" }) if (!File.Exists(Path.Combine(game, f))) SafeFile.WriteAllText(Path.Combine(game, f), "");
            try
            {
                var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, gm, game, details: true);
                await Dlg("n22-24-gta-keys-and-authors", new System.Windows.Controls.Border { Background = gbg, Child = gb, Width = gw, Height = gh + 1500 }); // tall: the folded parts are low
            }
            catch (Exception e) { Err("n22", e); }
            await Win("n25-26-gta-did-not-start-vc-net", new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, null), null,
                new ProblemDiagnosis(ProblemReason.Unknown, L("gta.problem.none"), Views.ProblemChoice.Report), gta: true, runtimes: ["vcx64", "dotnet48"]));
            // everything there: no cause found, the paragraph stays
            await Win("n25-26b-gta-did-not-start-all-there", new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, null), null,
                new ProblemDiagnosis(ProblemReason.Unknown, L("gta.problem.none"), Views.ProblemChoice.Report), gta: true, runtimes: []));
        }
    }

    private async Task Shot251Async(string dir, string lang, double dh)
    {
        ShotRealStable = true;
        if (Core.Catalog.Find("neon-nights-251") is not { } nn) return;
        void Err(string n, Exception e) => SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-{n}: {e}\n");
        async Task Page(string n, Action show, double h)
        {
            try { Height = h + dh; show(); await Task.Delay(9000); Save(Path.Combine(dir, $"{lang}-{n}.png")); }
            catch (Exception e) { Err(n, e); }
        }
        var rp = Core.Addons.Russian(nn.Id);
        if (rp != null) AddonService.Prefs(Settings, rp).On = lang == "ru";
        Settings.ModlistLang[nn.Id] = lang;
        Settings.ModChoices.Remove(nn.Id);
        // a new player opens the Cyberpunk tile: no variant picked, the launcher picks it by the game it found (nothing forced)
        var tile = nn.TileId;
        var choiceHad = Settings.VariantChoice.Remove(tile, out var choiceWas);
        for (var i = 0; i < 40 && Services.Variants.FoundVersion(nn) == null; i++) await Task.Delay(500); // the game is looked up in the background at start
        var byTile = Services.Variants.Resolve(Settings, Core.Catalog.Find(tile) ?? nn);
        SafeFile.AppendAllText(Path.Combine(dir, "variant.txt"), $"{lang}: game found {Services.Variants.FoundVersion(nn) ?? "none"}, tile opens {byTile.Id}\n");
        await Page("251-00-tile-new-player", () => ShotChoicePage(byTile.Id, false, "funky", false, false), 1640);
        if (choiceHad) Settings.VariantChoice[tile] = choiceWas!;
        await Page("251-01-page-new-player", () => ShotChoicePage(nn.Id, false, "funky", false, false), 1640);
        await Page("251-02-page-build-it-yourself", () => ShotChoicePage(nn.Id, false, "custom", false, false), 1640);
        // the mod list of "Build it yourself" as a new player opens it: the required mods only
        try
        {
            if (Services.ModChoices.CoreOnly(Settings, nn) is { } core) Services.ModChoices.Save(Settings, nn, core.Select(x => (x.Key, x.Value)));
            var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, nn, custom: true);
            var holder = new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh };
            holder.Measure(new Size(holder.Width, holder.Height)); holder.Arrange(new Rect(holder.DesiredSize)); holder.UpdateLayout();
            await Task.Delay(500);
            SaveElement(holder, Path.Combine(dir, $"{lang}-251-03-mod-list-build-it-yourself.png"));
        }
        catch (Exception e) { Err("251-03", e); }
        // our mods in that list: off, each with its description and the author FunkyPlay;
        // and the required ones by their names without our marks
        try
        {
            var items = Services.ModChoices.Items(Settings, nn);
            var only = items.Where(i => i.Folder.StartsWith("Funky")).Take(6).Concat(items.Where(i => i.Core).Take(3)).Select(i => i.Folder).ToList();
            var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, nn, only, custom: true);
            var holder = new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh };
            holder.Measure(new Size(holder.Width, holder.Height)); holder.Arrange(new Rect(holder.DesiredSize)); holder.UpdateLayout();
            await Task.Delay(500);
            SaveElement(holder, Path.Combine(dir, $"{lang}-251-04-mod-list-our-mods.png"));
        }
        catch (Exception e) { Err("251-04", e); }
        Settings.ModChoices.Remove(nn.Id);
        // 18+ inside the modlist: the question before the install, the answer "without 18+", the page after it
        async Task Before(string n, Action<Views.BeforeInstallWindow>? act)
        {
            try
            {
                var (body, w) = Views.BeforeInstallWindow.ForShots(new Views.BeforeInstallWindow.Context
                {
                    S = new Core.Settings(), M = nn, DiskShort = () => null, LoggedIn = () => true, StartLogin = _ => Task.CompletedTask,
                });
                act?.Invoke(w);
                var d = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Child = body, Width = 688 };
                d.Measure(new Size(d.Width, double.PositiveInfinity)); d.Arrange(new Rect(d.DesiredSize)); d.UpdateLayout(); await Task.Delay(300);
                SaveElement(d, Path.Combine(dir, $"{lang}-{n}.png"));
            }
            catch (Exception e) { Err(n, e); }
        }
        await Before("251-05-before-18-question", null);
        await Before("251-06-before-without-18", w => w.ShotAnswer(false));
        var (answerWas, atWas) = (Settings.AdultAnswer, Settings.AdultAnsweredAt);
        Settings.AdultAnswer = "none"; Settings.AdultAnsweredAt = DateTime.Now;
        await Page("251-07-page-without-18", () => ShotChoicePage(nn.Id, false, "funky", false, false), 1640);
        Settings.AdultAnswer = answerWas; Settings.AdultAnsweredAt = atWas;
    }

    private async Task ShotBusyAsync(string dir, string lang, double dh)
    {
        if (Core.Catalog.Find("fallout4") is not { } fo) return;
        // the line goes on after the page has settled (its first checks reset the progress panel: ru-b01 was empty)
        async Task Page(string n, Action show, double h, Action? then = null)
        {
            try { Height = h + dh; show(); await Task.Delay(4000); if (then != null) { then(); await Task.Delay(800); } Save(Path.Combine(dir, $"{lang}-{n}.png")); }
            catch (Exception e) { SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-{n}: {e}\n"); }
        }
        Settings.ActiveBuild["fallout4"] = Services.SeparateBuild.Funky;
        // the paid expansions: the profile could not be put back (the setup page, under the progress bar)
        await Page("b01-profile-busy", () => { ShotChoicePage("fallout4", true, "funky", false, false); _setup.ShotIdle(); }, 1640, () => _setup.ShowStopped(Core.Loc.T("move.busy.profile")));
        // the modlist page (PLAY): the version switch could not finish; PLAY found an unfinished move and a held file
        foreach (var (n, key) in new[] { ("b02-version-busy", "move.busy.version"), ("b03-play-busy", "move.busy.play") })
            await Page(n, () => { ShotChoicePage("fallout4", true, "funky", false, false); NavLibrary.IsChecked = true; Select(fo); _library.ShowTab("overview"); }, 1100, () => _library.ShotMessage(Core.Loc.T(key)));
        Settings.ActiveBuild.Remove("fallout4");
    }

    /// <summary>The real page and the real repair on copies of the modlists' Mod Organizer folders; the game is never started.</summary>
    private async Task ShotMo2Async(string dir, string lang, double dh)
    {
        var log = new System.Text.StringBuilder();
        var broken = new[] { "uibase.dll", "usvfs_x64.dll", "usvfs_x86.dll", "usvfs_proxy_x64.exe", "usvfs_proxy_x86.exe" };
        foreach (var id in new[] { "neon-nights-251", "neon-nights", "fallout4", "starfield" })
        {
            var folder = Path.Combine(Core.AppConfig.DataDir, "mo2", id);
            if (Core.Catalog.Find(id) is not { } m || !Directory.Exists(folder)) { log.AppendLine($"{id}: no test copy"); continue; }
            Settings.InstallDirs[id] = folder;
            Settings.DownloadDirs[id] = Path.Combine(Core.AppConfig.DataDir, "mo2", "downloads");
            Settings.MarkInstalled(m, folder, m.Version, notify: false);
            void Break() { foreach (var f in broken) if (File.Exists(Path.Combine(folder, f))) SafeFile.Delete(Path.Combine(folder, f)); }
            string Say() => string.Join(", ", Services.Mo2Files.Missing(folder));
            Height = 900 + dh;
            NavHome.IsChecked = true; NavLibrary.IsChecked = true; Select(m); _library.ShowTab("overview");
            await Task.Delay(2500);
            log.AppendLine($"{id}: before: [{Say()}]");
            Break();
            var verify = Services.NexusInstallService.Verify(Settings, m).Missing.FirstOrDefault();
            log.AppendLine($"{id}: libraries taken away: [{Say()}]; Verify files, first line: {verify}");
            var work = _library.Mo2WholeAsync(Settings, m);
            await Task.Delay(700);
            Save(Path.Combine(dir, $"{lang}-{id}-1-чиним.png"));
            log.AppendLine($"{id}: before PLAY: {await work}; now [{Say()}]; Verify files, first line: {Services.NexusInstallService.Verify(Settings, m).Missing.FirstOrDefault()}");
            if (id != "neon-nights-251") continue;
            // the archive is not there and there is no internet; then the antivirus words
            Break();
            var was = Core.Catalog.Mo2; var dl = Settings.DownloadDirs[id];
            Core.Catalog.Mo2 = new Core.Mo2Source { Version = "2.5.2", Url = "https://127.0.0.1:1/x.7z", Sha256 = "00" };
            Settings.DownloadDirs[id] = Path.Combine(Core.AppConfig.DataDir, "mo2", "empty");
            log.AppendLine($"{id}: no archive, no internet: {await _library.Mo2WholeAsync(Settings, m)}");
            await Task.Delay(500);
            Save(Path.Combine(dir, $"{lang}-{id}-2-нет-интернета.png"));
            Core.Catalog.Mo2 = was; Settings.DownloadDirs[id] = dl;
            _library.ShotMessage(Core.Loc.T("mo2.fail") + "\n" + Core.Loc.F("mo2.gone", "uibase.dll, usvfs_x64.dll"));
            await Task.Delay(500);
            Save(Path.Combine(dir, $"{lang}-{id}-3-антивирус.png"));
            // "Verify files" on the install page
            Height = 1500 + dh;
            ShowSetup(startVerify: true);
            await Task.Delay(9000);
            Save(Path.Combine(dir, $"{lang}-{id}-4-проверить-файлы.png"));
        }
        SafeFile.WriteAllText(Path.Combine(dir, $"{lang}-mo2.txt"), log.ToString());
    }

    private async Task ShotEasyAsync(string dir, string lang, double dh)
    {
        if (Core.Catalog.Find("fallout4") is not { } fo) return;
        var L = Core.Loc.T;
        void Err(string what, Exception e) => SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-{what}: {e}\n");
        string F(string n) => Path.Combine(dir, $"{lang}-{n}.png");
        async Task Dlg(string n, FrameworkElement d)
        {
            try { d.Measure(new Size(d.Width, double.PositiveInfinity)); d.Arrange(new Rect(d.DesiredSize)); d.UpdateLayout(); await Task.Delay(300); SaveElement(d, F(n)); }
            catch (Exception e) { Err(n, e); }
        }
        async Task Page(string n, Action show, double h, int wait = 3500)
        {
            try { Height = h + dh; show(); await Task.Delay(wait); Save(F(n)); }
            catch (Exception e) { Err(n, e); }
        }
        async Task Win(string n, Window w)
        {
            try
            {
                w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -30000; w.Top = -30000; w.ShowInTaskbar = false; w.ShowActivated = false;
                w.Show();
                await Task.Delay(1500);
                await SaveWindowBody(w, F(n));
                w.Close();
            }
            catch (Exception e) { Err(n, e); }
        }
        // the "Before installing" window with its own settings (nothing of the shots' settings changes)
        async Task Before(string n, Core.Settings s, bool loggedIn, Core.Modlist? m = null, string? disk = null, string? plain = null, string? files = null,
            bool? nexus = null, Action<Views.BeforeInstallWindow>? act = null)
        {
            try
            {
                var (body, w) = Views.BeforeInstallWindow.ForShots(new Views.BeforeInstallWindow.Context
                {
                    S = s, M = m ?? fo, PlainPath = plain, FilesMissing = files, DiskShort = () => disk, LoggedIn = () => loggedIn,
                    StartLogin = _ => Task.CompletedTask, NexusDownloads = nexus,
                });
                act?.Invoke(w);
                await Dlg(n, new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Child = body, Width = 688 });
            }
            catch (Exception e) { Err(n, e); }
        }
        var ruPack = Core.Addons.Russian(fo.Id);
        var ruWas = ruPack != null && AddonService.Prefs(Settings, ruPack).On;
        var langWas = Settings.ModlistLang.TryGetValue(fo.Id, out var lw) ? lw : null;
        if (ruPack != null) AddonService.Prefs(Settings, ruPack).On = lang == "ru";
        Settings.ModlistLang[fo.Id] = lang;
        var hadPick = Settings.ModChoices.Remove(fo.Id, out var oldPick);
        var (answerWas, atWas) = (Settings.AdultAnswer, Settings.AdultAnsweredAt);
        var sel = Selected;
        var noLogin = Path.Combine(Core.AppConfig.DataDir, "shots-no-login-file");
        SafeFile.Delete(noLogin);
        try
        {
            // 1. a new player, not logged in to Nexus: INSTALL is on, the login is a step of the window
            Settings.AdultAnswer = ""; Settings.AdultAnsweredAt = null;
            Services.WabbajackService.TestLoginFile = noLogin;
            Services.NexusPremiumCheck.Forget();
            await Page("e01-page-new-player-no-login", () => ShotChoicePage("fallout4", false, "funky", false, false), 1640, 9000);
            await Page("e01b-page-while-checking", () => _setup.ShotChecking(true), 1640);
            _setup.ShotChecking(false);
            await Before("e02-before-18-question", new Core.Settings(), loggedIn: false);
            await Before("e03-before-full-no-login", new Core.Settings(), loggedIn: false, act: w => w.ShotAnswer(true));
            await Before("e03b-before-full-premium-logged-in", new Core.Settings(), loggedIn: true, act: w => w.ShotAnswer(true));
            await Before("e04-before-without-18", new Core.Settings(), loggedIn: false, act: w => w.ShotAnswer(false));
            await Before("e05-before-path-files-disk", new Core.Settings { AdultAnswer = "full", AdultAnsweredAt = DateTime.Now, NexusAdultShown = true }, loggedIn: true,
                disk: Core.Loc.F("disk.short.line", "C:", 61, 112), plain: @"C:\Games\FunkyPlay-Fallout4", files: "DLCNukaWorld.esm");
            // 2. without Premium: the one explanation, then the "Slow download" window
            ShotLogin(Services.NexusPremium.No);
            await Dlg("e06-no-premium-once", Views.Dialog.ForShots(L("nexus.check.no.install.text"), L("nexus.check.no.title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Information,
                MessageBoxResult.Yes, L("nexus.check.go"), L("manual.relogin")));
            try
            {
                var items = (Core.Addons.Base(fo.Id)?.Mods ?? new()).Where(x => x.Nexus.ModId > 0 && x.Archive.LocalFileName.Length > 0).Take(5)
                    .Select(x => new ManualItem { ModName = Services.ModChoices.CleanName(x.DisplayName.ToString()), GameDomain = x.Nexus.Game, ModId = x.Nexus.ModId, FileId = x.Nexus.FileId,
                        Size = x.Archive.Size, ArchiveName = x.Archive.LocalFileName }).ToList();
                var dl = Path.Combine(dir, "_downloads");
                SafeFile.CreateDir(dl);
                var w = new Views.ManualDownloadWindow(items, dl) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false };
                w.Show();
                await Task.Delay(8000);
                await SaveWindowBody(w, F("e06b-no-premium-slow-download"), keep: true);
                w.Close();
            }
            catch (Exception e) { Err("e06b", e); }
            ShotLogin(Services.NexusPremium.Yes);
            // 3. the install running: "Pause", no connection, paused, going on by itself, Nexus' limit
            await Page("e07-installing-pause-button", () => { ShotChoicePage("fallout4", false, "funky", false, false); _setup.ShotBusy(L("inst.running") + " · 87 / 261", "", 0.37); }, 1640, 6000);
            await Page("e08-network-lost", () => _setup.ShotBusy(L("inst.net.waiting"), Core.Loc.F("addon.net.wait", "5:00", "Unofficial Fallout 4 Patch.7z"), 0.52, net: true), 1640);
            // stopped at 52 %: "Continue" in INSTALL's place, the bar stays on its percent
            var fo4 = Core.Catalog.Find("fallout4")!;
            Services.InstallState.Set(Settings, fo4, Services.InstallState.Paused, null, 0.52);
            _setup.ShotIdle();
            await Page("e09-paused", () => _setup.ShowStopped(Core.Loc.F("inst.paused", _setup.ContinueButtonName())), 1640);
            await Page("e10-goes-on-by-itself", () => _setup.ShotBusy(L("inst.resuming"), "", 0.52), 1640);
            Services.InstallState.Set(Settings, fo4, Services.InstallState.Stopped, null, 0.52);
            _setup.ShotIdle();
            await Page("e10b-goes-on-needs-player", () => _setup.ShowStopped(Core.Loc.F("inst.resume.needs", _setup.ContinueButtonName())), 1640);
            Services.InstallState.Set(Settings, fo4, Services.InstallState.Run, null, 0.52);
            _setup.ShotIdle();
            // Nexus asked to wait: CONTINUE grey until that time (the shot's window is short, so the time is far enough)
            Settings.NexusWaitUntil = DateTime.Now.AddHours(3);
            _setup.ShotIdle();
            await Page("e10c-nexus-limit", () => _setup.ShowStopped(Core.Loc.F("inst.limit.wait", "15:40")), 1640);
            Settings.NexusWaitUntil = null;
            Services.InstallState.Clear(Settings, fo4);
            // 4. the end: "The modlist is installed" and PLAY on the same page
            // a new player's first install: the card he picked is the one in use and marked "Installed"; the voice-over came with it
            Settings.ActiveBuild["fallout4"] = Services.SeparateBuild.Funky;
            await Page("e11-done-play-here", () =>
            {
                ShotChoicePage("fallout4", true, "funky", false, false);
                if (Core.Catalog.Find("fallout4") is { } fm && Services.AddonService.VoicePack(fm) is { } vp)
                    foreach (var x in vp.Mods) SafeFile.CreateDir(Path.Combine(Settings.InstallDir(fm), "mods", x.ModFolder));
                _setup.ShotDone();
            }, 1640, 6000);
            Settings.ActiveBuild.Remove("fallout4");
            // 5. the game did not start: the cause found, or "found no cause" with the report
            await Win("e12-problem-files-missing", new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, null), null,
                LaunchProblem.Diagnose(new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, null), new[] { "Unofficial Fallout 4 Patch", "LooksMenu" })));
            await Win("e12b-problem-no-cause", new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.ClosedEarly, TimeSpan.FromSeconds(6), null), null,
                LaunchProblem.Diagnose(new LaunchReport(LaunchResult.ClosedEarly, TimeSpan.FromSeconds(6), null), Array.Empty<string>())));
            await Win("e12c-problem-crash-report", new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.Crashed, TimeSpan.FromMinutes(4), @"C:\Games\FunkyPlay-Fallout4\crash-2026-12-17.log"), null,
                LaunchProblem.Diagnose(new LaunchReport(LaunchResult.Crashed, TimeSpan.FromMinutes(4), "crash.log"), Array.Empty<string>())));
            // the support chat with a report attached: the line, "View" and "Open the archive"
            try
            {
                var zipShot = Path.Combine(dir, "FunkyLauncher-report-20261217-1640.zip");
                if (!File.Exists(zipShot))
                    using (var fs = SafeFile.Create(zipShot))
                    using (var z = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
                    using (var w = new StreamWriter(z.CreateEntry("summary.txt").Open())) w.Write("ИГРА\nFallout 4\n");
                Views.SupportChatWindow.Open(this, Settings, Selected, L("report.send.text").Replace("{0}", Path.GetFileName(zipShot)), zipShot);
                await Task.Delay(3000);
                if (Views.SupportChatWindow.Current is { } cw)
                {
                    var body = (FrameworkElement)cw.Content;
                    double w = body.ActualWidth, h = body.ActualHeight;
                    cw.Content = null;
                    var holder = new System.Windows.Controls.Border { Background = cw.Background, Child = body, Width = w, Height = h };
                    holder.Measure(new Size(w, h)); holder.Arrange(new Rect(0, 0, w, h)); holder.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(holder, F("e12d-chat-report-open-archive"));
                    holder.Child = null;
                    cw.Close();
                }
            }
            catch (Exception e) { Err("e12d", e); }
            // 6. without 18+: the page (no "Tested for stability"), "Make it yours" with the 18+ mods hidden, Settings with "Change"
            Settings.AdultAnswer = "none"; Settings.AdultAnsweredAt = DateTime.Now;
            await Page("e13-page-without-18", () => ShotChoicePage("fallout4", false, "funky", false, false), 1640, 6000);
            try
            {
                // as a new player opens it from "Build it yourself": the required mods only
                var hadFo = Settings.ModChoices.TryGetValue(fo.Id, out var foWas);
                if (Services.ModChoices.CoreOnly(Settings, fo) is { } foCore) Services.ModChoices.Save(Settings, fo, foCore.Select(x => (x.Key, x.Value)));
                var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, fo, custom: true);
                await Dlg("e14-make-it-yours-18-hidden", new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh });
                if (hadFo) Settings.ModChoices[fo.Id] = foWas!; else Settings.ModChoices.Remove(fo.Id);
            }
            catch (Exception e) { Err("e14", e); }
            if (lang == "ru") await Page("e15b-settings-mod-notices", () => { NavSettings.IsChecked = true; _settingsView.ShowNotices(); }, 1400, 3000);
            if (lang == "ru") await Page("e15d-settings-voice-fix", () => { NavSettings.IsChecked = true; _settingsView.ShowVoiceFix(); }, 1400, 3000);
            await Page("e15-settings-18-answer", () => { NavSettings.IsChecked = true; _settingsView.ShowAdult(); }, 1400, 3000);
            if (lang == "ru") await Dlg("e15c-no-russian-voices", Views.Dialog.ForShots(L("voice.nobase.hint") + "\n\n" + L("voice.nobase.play"), L("voice.nobase"), MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.Yes, L("play.anyway"), L("play.dont")));
            await Dlg("e15b-settings-change-saves", Views.Dialog.ForShots(L("adult.on.saves"), L("settings.adult"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No));
            // 7. GTA V: the window (a test folder of the shots, no real game), "Before installing", the download with "Pause", the reason
            if (Core.Catalog.Find("gta5") is { } gm)
            {
                var game = Path.Combine(dir, "_gta-game");
                SafeFile.CreateDir(game);
                foreach (var f in new[] { "GTA5_Enhanced.exe", "PlayGTAV.exe" }) if (!File.Exists(Path.Combine(game, f))) SafeFile.WriteAllText(Path.Combine(game, f), "");
                async Task Gta(string n, bool fetching = false, string? status = null)
                {
                    try
                    {
                        var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, gm, game, fetching: fetching, status: status);
                        await Dlg(n, new System.Windows.Controls.Border { Background = gbg, Child = gb, Width = gw, Height = gh });
                    }
                    catch (Exception e) { Err(n, e); }
                }
                Services.WabbajackService.TestLoginFile = noLogin;
                await Gta("g01-gta-install-before-login");
                await Before("g02-gta-before-login-disk", new Core.Settings(), loggedIn: false, m: gm, nexus: true,
                    disk: Core.Loc.F("gta.before.space", Services.GtaInstallService.Gb(120L << 30), Services.GtaInstallService.Gb(61L << 30)));
                await Gta("g03-gta-download-pause", fetching: true, status: Core.Loc.F("addon.downloading", 3, 41, "Simple Trainer"));
                Services.InstallState.Set(Settings, gm, Services.InstallState.Paused, "funky|0|" + game);
                await Gta("g04-gta-paused", status: Core.Loc.F("inst.paused", L("setup.resume")));
                Services.InstallState.Clear(Settings, gm);
                await Win("g05-gta-did-not-start", new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, null), null,
                    new ProblemDiagnosis(ProblemReason.Unknown, L("gta.problem.none"), Views.ProblemChoice.Report), gta: true));
            }
            // 8. Starfield and Cyberpunk: a new player's first screen and "Before installing" without 18+
            try
            {
            foreach (var (gid, tag) in new[] { ("starfield", "s-starfield-funky"), ("neon-nights", "c-cyberpunk"), ("neon-nights-251", "c-cyberpunk-251-beta") })
            {
                if (Core.Catalog.Find(gid) is not { } om) continue;
                var orp = Core.Addons.Russian(gid);
                var orpWas = orp != null && AddonService.Prefs(Settings, orp).On;
                var olWas = Settings.ModlistLang.TryGetValue(gid, out var ol) ? ol : null;
                var opHad = Settings.ModChoices.Remove(gid, out var opOld);
                try
                {
                    if (orp != null) AddonService.Prefs(Settings, orp).On = lang == "ru";
                    Settings.ModlistLang[gid] = lang;
                    Settings.AdultAnswer = ""; Settings.AdultAnsweredAt = null;
                    Services.WabbajackService.TestLoginFile = noLogin;
                    Services.NexusPremiumCheck.Forget();
                    await Page(tag + "01-page-new-player-no-login", () => ShotChoicePage(gid, false, "funky", false, false), 1640, 9000);
                    // Cyberpunk: no 18+ in the build (it is an add-on), so the window has no 18+ step: only the Nexus login.
                    // Starfield "Funky": 18+ inside the build, the question first, then the answers as in e03 and e04
                    await Before(tag + "02-before-new-player", new Core.Settings(), loggedIn: false, m: om);
                    if (Services.ModChoices.AdultInBuild(om))
                    {
                        await Before(tag + "03-before-full", new Core.Settings(), loggedIn: false, m: om, act: w => w.ShotAnswer(true));
                        await Before(tag + "04-before-without-18", new Core.Settings(), loggedIn: false, m: om, act: w => w.ShotAnswer(false));
                    }
                    // a player who has Starfield 0.1.4: "Current" (its own 0.1.4 lists, from the launcher's archive), Funky's, Build it yourself
                    if (gid == "starfield")
                    {
                        var abHad = Settings.ActiveBuild.Remove(gid, out var abOld);
                        try { await Page(tag + "05-page-has-0.1.4", () => ShotChoicePage(gid, true, "current", false, false, "0.1.4", ownLists: false), 1640, 9000); }
                        finally { if (abHad) Settings.ActiveBuild[gid] = abOld!; }
                        ShotChoicePage(null, false, "", false, false);
                    }
                }
                finally
                {
                    if (orp != null) AddonService.Prefs(Settings, orp).On = orpWas;
                    if (olWas != null) Settings.ModlistLang[gid] = olWas; else Settings.ModlistLang.Remove(gid);
                    if (opHad) Settings.ModChoices[gid] = opOld!;
                }
            }
            }
            finally { }
        }
        finally
        {
            ShotLogin(null, done: true);
            _setup.ShotIdle();
            ShotChoicePage(null, false, "", false, false);
            Settings.AdultAnswer = answerWas; Settings.AdultAnsweredAt = atWas;
            if (hadPick) Settings.ModChoices[fo.Id] = oldPick!;
            if (ruPack != null) AddonService.Prefs(Settings, ruPack).On = ruWas;
            if (langWas != null) Settings.ModlistLang[fo.Id] = langWas; else Settings.ModlistLang.Remove(fo.Id);
            Height = _shotBaseHeight + dh;
            if (sel != null) Select(sel);
            Settings.Save();
        }
    }

    private async Task ShotNewPlayerAsync(string dir, string lang, double dh)
    {
        if (Core.Catalog.Find("fallout4") is not { } fo) return;
        var L = Core.Loc.T;
        void Err(string what, Exception e) => SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{what}: {e}\n");
        string F(string n) => Path.Combine(dir, $"{lang}-{n}.png");
        async Task Dlg(string n, FrameworkElement d)
        {
            try { d.Measure(new Size(d.Width, double.PositiveInfinity)); d.Arrange(new Rect(d.DesiredSize)); d.UpdateLayout(); await Task.Delay(300); SaveElement(d, F(n)); }
            catch (Exception e) { Err(n, e); }
        }
        async Task Page(string n, Action show, double h, int wait = 3500)
        {
            try { Height = h + dh; show(); await Task.Delay(wait); Save(F(n)); }
            catch (Exception e) { Err(n, e); }
        }
        var ruPack = Core.Addons.Russian(fo.Id);
        var ruWas = ruPack != null && AddonService.Prefs(Settings, ruPack).On;
        var langWas = Settings.ModlistLang.TryGetValue(fo.Id, out var lw) ? lw : null;
        if (ruPack != null) AddonService.Prefs(Settings, ruPack).On = lang == "ru";
        Settings.ModlistLang[fo.Id] = lang;
        var hadPick = Settings.ModChoices.Remove(fo.Id, out var oldPick);
        var sel = Selected;
        var noLogin = Path.Combine(Core.AppConfig.DataDir, "shots-no-login-file");
        SafeFile.Delete(noLogin);
        try
        {
            await Dlg("01-privacy", Views.Dialog.ForShots(L("privacy.notice"), L("settings.privacy"), MessageBoxButton.OK, MessageBoxImage.Information));
            await Page("02-home", () => NavHome.IsChecked = true, 800);
            await Page("03-library", () => { NavLibrary.IsChecked = true; _library.ShowGrid(); }, 800);
            // not logged in to Nexus yet: Install is off, the check list asks for the login
            Services.WabbajackService.TestLoginFile = noLogin;
            Services.NexusPremiumCheck.Forget();
            await Page("04-page-no-login", () => ShotChoicePage("fallout4", false, "funky", false, false), 1640, 9000);
            { var nx = Views.NexusLoginWindow.ForShots(); nx.Width = 700; await Dlg("05-nexus-login-steps", nx); }
            await Page("06-wabbajack-download", () => _setup.ShotText(Core.Loc.F("inst.wj.download", 42), ""), 1640);
            await Page("07-wabbajack-opening", () => _setup.ShotText(L("nexus.login.opening"), ""), 1640);
            await Dlg("08-login-did-not-open", Views.Dialog.ForShots(L("nexus.manual.text"), L("nexus.manual.title"), MessageBoxButton.YesNo, MessageBoxImage.Information,
                MessageBoxResult.Yes, L("nexus.manual.open"), L("nexus.manual.close")));
            ShotLogin(null);
            await Page("09-logged-in-check-running", () => { ShotChoicePage("fallout4", false, "funky", false, false); _setup.ShotText(L("nexus.check.running"), Core.Loc.F("nexus.login.done", _setup.ContinueButtonName())); }, 1640, 6000);
            ShotLogin(Services.NexusPremium.Yes);
            await Page("10a-premium-yes", () => { ShotChoicePage("fallout4", false, "funky", false, false); _setup.ShotText(L("nexus.check.yes"), ""); }, 1640, 6000);
            ShotLogin(Services.NexusPremium.No);
            await Page("10b-free-no", () => { ShotChoicePage("fallout4", false, "funky", false, false); _setup.ShotText(L("nexus.check.no"), ""); }, 1640, 6000);
            await Dlg("10c-free-dialog-after-login", Views.Dialog.ForShots(L("nexus.check.no.login.text"), L("nexus.check.no.title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Information,
                MessageBoxResult.Yes, L("nexus.check.site"), L("manual.relogin")));
            ShotLogin(Services.NexusPremium.Yes);
            await Page("11-page-ready", () => ShotChoicePage("fallout4", false, "funky", false, false), 1640, 6000);
            await Dlg("12-game-files-ask", Views.Dialog.ForShots(Core.Loc.F("files.warn.text", fo.GameVersion, "DLCNukaWorld.esm", fo.Game), L("files.warn.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, L("files.warn.go"), L("files.warn.cancel")));
            await Dlg("13-plain-path", Views.Dialog.ForShots(Core.Loc.F("plainpath.text", lang == "ru" ? @"C:\Игры\Fallout 4 сборка" : @"C:\Games\My Modlist", @"C:\Games\FunkyPlay-Fallout4"), L("check.folder.chars"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes, L("plainpath.yes"), L("plainpath.no")));
            await Dlg("15-disk-short", Views.Dialog.ForShots(Core.Loc.F("disk.short.text", Core.Loc.F("disk.short.line", "C:", 61, 112)), L("disk.short.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, L("disk.short.go"), L("disk.short.cancel")));
            await Page("16-reach-running", () => _setup.ShotText(L("nexus.reach.running"), ""), 1640);
            await Dlg("16b-reach-dialog", Views.Dialog.ForShots(L("nexus.reach.text"), L("nexus.reach.title"), MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning, MessageBoxResult.Yes, L("nexus.reach.again"), L("nexus.reach.go")));
            await Dlg("17-free-dialog-at-install", Views.Dialog.ForShots(L("nexus.check.no.install.text"), L("nexus.check.no.title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Information,
                MessageBoxResult.Yes, L("nexus.check.go"), L("manual.relogin")));
            await Page("18a-preparing", () => _setup.ShotText(L("inst.preparing"), ""), 1640);
            await Page("18b-mo2-download", () => _setup.ShotText(Core.Loc.F("inst.mo2.download", 63), ""), 1640);
            await Page("18c-installing", () => _setup.ShotText(L("inst.running") + " · 87 / 261", L("inst.continue")), 1640);
            await Page("18d-bodyslide", () => _setup.ShotText(L("inst.bodyslide"), L("inst.continue")), 1640);
            if (lang == "ru") await Page("18e-translations", () => _setup.ShotText(L("inst.tr.deltas"), L("inst.continue")), 1640);
            await Page("19-net-wait", () => _setup.ShotText(L("inst.running"), Core.Loc.F("addon.net.wait", "1:45", "Unofficial Fallout 4 Patch.7z")), 1640);
            // free account: the manual window with the first real files of the Fallout 4 list
            try
            {
                var items = (Core.Addons.Base(fo.Id)?.Mods ?? new()).Where(x => x.Nexus.ModId > 0 && x.Archive.LocalFileName.Length > 0).Take(5)
                    .Select(x => new ManualItem { ModName = Services.ModChoices.CleanName(x.DisplayName.ToString()), GameDomain = x.Nexus.Game, ModId = x.Nexus.ModId, FileId = x.Nexus.FileId,
                        Size = x.Archive.Size, ArchiveName = x.Archive.LocalFileName }).ToList();
                var dl = Path.Combine(dir, "_downloads");
                SafeFile.CreateDir(dl);
                var w = new Views.ManualDownloadWindow(items, dl) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false };
                w.Show();
                await Task.Delay(8000);
                await SaveWindowBody(w, F("20-manual-window"), keep: true);
                w.Close();
            }
            catch (Exception e) { Err("20-manual-window", e); }
            await Page("21-manual-left", () => _setup.ShotText(Core.Loc.F("inst.manual", 173, _setup.ContinueButtonName()), ""), 1640);
            // as the real end of a first install, the picked card is the installed one (PLAY, not "Install")
            var activeWas = Settings.ActiveBuild.TryGetValue("fallout4", out var aw) ? aw : null;
            Settings.ActiveBuild["fallout4"] = Services.SeparateBuild.Funky;
            await Page("22-done", () => { ShotChoicePage("fallout4", true, "funky", false, false); _setup.ShotDone(); }, 1640, 6000);
            await Page("22b-done-bodyslide-held", () => { ShotChoicePage("fallout4", true, "funky", false, false); _setup.ShotBodySlide(true); }, 1640, 6000);
            _setup.ShotBodySlide(null);
            if (activeWas == null) Settings.ActiveBuild.Remove("fallout4"); else Settings.ActiveBuild["fallout4"] = activeWas;
            try
            {
                var sw = new Views.SubscribeWindow(this);
                var body = (FrameworkElement)sw.Content;
                sw.Content = null;
                await Dlg("23-subscribe", new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Child = body, Width = sw.Width });
            }
            catch (Exception e) { Err("23-subscribe", e); }
            await Page("24-library-installed", () => { ShotChoicePage("fallout4", true, "funky", false, false); NavLibrary.IsChecked = true; Select(fo); _library.ShowTab("overview"); }, 1000, 5000);
            await Dlg("25-play-version", Views.Dialog.ForShots(Core.Loc.F("play.version.text", fo.Game, "1.10.163", fo.Name, fo.GameVersion), L("play.version.title"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No, L("play.anyway"), L("play.dont")));
            try
            {
                var p = new Views.LaunchProblemWindow(new LaunchReport(LaunchResult.Crashed, TimeSpan.FromMinutes(3), null), null)
                { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false };
                p.Show();
                await Task.Delay(1500);
                await SaveWindowBody(p, F("26-problem-after-crash"));
                p.Close();
            }
            catch (Exception e) { Err("26-problem", e); }
        }
        finally
        {
            ShotLogin(null, done: true);
            ShotChoicePage(null, false, "", false, false);
            if (hadPick) Settings.ModChoices[fo.Id] = oldPick!;
            if (ruPack != null) AddonService.Prefs(Settings, ruPack).On = ruWas;
            if (langWas != null) Settings.ModlistLang[fo.Id] = langWas; else Settings.ModlistLang.Remove(fo.Id);
            Height = _shotBaseHeight + dh;
            if (sel != null) Select(sel);
            Settings.Save();
        }
    }

    private async Task ShotFo4Async(string dir, string lang, double dh)
    {
        if (Core.Catalog.Find("fallout4") is not { } fo) return;
        var sel = Selected;
        void Err(string what, Exception e) => SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{what}: {e}\n");
        // the cards as a player sees them who chose nothing yet (the test settings may keep an earlier "only required")
        var hadPick = Settings.ModChoices.Remove(fo.Id, out var oldPick);
        var hadLevel = Settings.ChoicesFromLevel.Remove(fo.Id);
        // the modlist language as a player of this launcher language has it (the test settings keep the Russian pack off)
        var ruPack = Core.Addons.Russian(fo.Id);
        var ruWas = ruPack != null && AddonService.Prefs(Settings, ruPack).On;
        var langWas = Settings.ModlistLang.TryGetValue(fo.Id, out var lw) ? lw : null;
        if (ruPack != null) AddonService.Prefs(Settings, ruPack).On = lang == "ru";
        Settings.ModlistLang[fo.Id] = lang;
        var first = true;
        foreach (var (name, show) in new (string, Action)[]
        {
            ("f1-cards-new-player", () => ShotChoicePage("fallout4", false, "funky", false, false)),
            ("f2-cards-funky-details", () => ShotChoicePage("fallout4", true, "funky", true, false, "0.1.6")),
            ("f3-cards-current", () => ShotChoicePage("fallout4", true, "current", false, false, "0.1.6")), // a real player has 0.1.6
            // right after installing Funky's modlist (a test folder, not this PC's real install)
            ("f4-done-bodyslide-held", () => { ShotChoicePage("fallout4", true, "current", false, false); _setup.ShotBodySlide(true); }),
            ("f4b-done-bodyslide-notloaded", () => { ShotChoicePage("fallout4", true, "current", false, false); _setup.ShotBodySlide(true, true); }),
            ("f5-done-bodyslide-kept", () => { ShotChoicePage("fallout4", true, "current", false, false); _setup.ShotBodySlide(false); }),
        })
            try
            {
                Height = 1640 + dh; // the Russian "Current" page: language, item names, DLSS, voice-over
                show();
                await Task.Delay(first ? 9000 : 3500); // the first page: the PC check must finish ("All ready")
                first = false;
                Save(Path.Combine(dir, $"{lang}-{name}.png"));
            }
            catch (Exception e) { Err($"{lang}-{name}", e); }
        _setup.ShotBodySlide(null);
        ShotChoicePage(null, false, "", false, false);
        if (hadPick) Settings.ModChoices[fo.Id] = oldPick!;
        if (hadLevel) Settings.ChoicesFromLevel.Add(fo.Id);
        if (ruPack != null) AddonService.Prefs(Settings, ruPack).On = ruWas;
        if (langWas != null) Settings.ModlistLang[fo.Id] = langWas; else Settings.ModlistLang.Remove(fo.Id);
        Height = _shotBaseHeight + dh;
        if (sel != null) Select(sel);
        // its own install folder in the test data, never the player's real one (the sandbox refused C:\Games\FunkyPlay-Fallout4)
        var foShot = System.Text.Json.JsonSerializer.Deserialize<Core.Modlist>(System.Text.Json.JsonSerializer.Serialize(fo))!;
        foShot.DefaultInstallDir = Path.Combine(Core.AppConfig.DataDir, "shot-fo4");
        var hadDir = Settings.InstallDirs.Remove(fo.Id, out var oldDir);
        // the catalog's Fallout 4 too points at the test folder: else it falls back to this PC's real install and its kept lists
        Settings.InstallDirs[fo.Id] = foShot.DefaultInstallDir;
        try { await ShotCustomAsync(dir, lang, foShot); } catch (Exception e) { Err($"{lang}-custom", e); }
        if (hadDir) Settings.InstallDirs[fo.Id] = oldDir!; else Settings.InstallDirs.Remove(fo.Id);
        Settings.Save(); // the test settings as they were (the mod list window saved them on the way)
    }

    private async Task ShotCustomAsync(string dir, string lang, Core.Modlist? list = null)
    {
        if (list == null && Core.Addons.Base("starfield") == null) return;
        var sf = list ?? Core.Catalog.Find("starfield") ?? new Core.Modlist { Id = "starfield", Title = "Nova Nights", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(Core.AppConfig.DataDir, "shot-sf") };
        var hadChoice = Settings.ModChoices.TryGetValue(sf.Id, out var oldChoice);
        async Task Shot(FrameworkElement el, string name)
        {
            el.Measure(new Size(el.Width is > 0 ? el.Width : 1200, double.PositiveInfinity));
            el.Arrange(new Rect(el.DesiredSize));
            el.UpdateLayout();
            await Task.Delay(300);
            SaveElement(el, Path.Combine(dir, $"{lang}-{name}.png"));
        }
        async Task List(IReadOnlyCollection<string>? rows, string name, int skipRows = 0)
        {
            var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, sf, rows, custom: true);
            var frame = new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh };
            if (skipRows > 0)
            {
                // the same full list, scrolled down by whole rows (as the player scrolls)
                frame.Measure(new Size(mw, mh)); frame.Arrange(new Rect(0, 0, mw, mh)); frame.UpdateLayout();
                static System.Windows.Controls.ScrollViewer? Find(DependencyObject o) // the list's own, not the search box's
                {
                    for (var k = 0; k < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); k++)
                    {
                        var c = System.Windows.Media.VisualTreeHelper.GetChild(o, k);
                        if (c is System.Windows.Controls.ScrollViewer { ScrollableHeight: > 0 } v) return v;
                        if (Find(c) is { } f) return f;
                    }
                    return null;
                }
                if (Find(frame) is { Content: System.Windows.Controls.Panel list } sv)
                {
                    var y = 0.0;
                    for (var k = 0; k < skipRows && k < list.Children.Count; k++) y += ((FrameworkElement)list.Children[k]).ActualHeight;
                    sv.ScrollToVerticalOffset(y); frame.UpdateLayout();
                }
            }
            await Shot(frame, name);
        }
        try
        {
            var core = Services.ModChoices.CoreOnly(Settings, sf)!;
            Services.ModChoices.Save(Settings, sf, core.Select(x => (x.Key, x.Value)));
            var items = Services.ModChoices.Items(Settings, sf);
            var rules = Services.ModRules.Of(sf);
            var known = items.Select(i => i.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string Name(string f) => items.FirstOrDefault(i => i.Folder == f)?.Name ?? f;
            // 1: right after opening: the required ones first, the rest off
            await List(null, "c1-custom-opened"); // the real full list, as the player opens it
            await List(null, "c1b-custom-scrolled", 12); // ...scrolled: the last required ones, then the first mods that are off
            // Funky's own set switched on, scrolled past the "18+ hidden" line
            if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_FUNKYSET") is { Length: > 0 } fs)
            {
                Services.ModChoices.Save(Settings, sf, items.Select(i => (i.Folder, i.Core || i.DefaultOn)));
                foreach (var n in fs.Split(',')) await List(null, $"c1c-custom-funky-set-{n}", int.Parse(n));
                Services.ModChoices.Save(Settings, sf, core.Select(x => (x.Key, x.Value)));
            }
            // 2: a mod switched on that needs others that are off: they come along, "needed for X"
            var a = items.Where(i => !i.Core && !i.Locked && !rules.IsAuto(i.Folder) && !i.AdultOnNexus)
                .Select(i => (i, need: rules.Needs(i.Folder).Where(d => known.Contains(d) && !core.GetValueOrDefault(d)).ToList()))
                .OrderByDescending(x => x.need.Count).First();
            Services.ModChoices.Save(Settings, sf, core.Select(x => (x.Key, x.Key == a.i.Folder || x.Value)));
            await List(new[] { a.i.Folder }.Concat(a.need).ToList(), "c2-needed-for");
            // 3: switching off the one it needs: what goes off with it
            var d0 = a.need.First();
            await Shot(Views.Dialog.ForShots(Core.Loc.F("mods.offwith", Name(d0), "• " + Name(a.i.Folder)), Core.Loc.T("mods.offwith.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Core.Loc.T("mods.offwith.yes"), Core.Loc.T("inst.wj.reinstall.no")), "c3-goes-off-with");
            // 4: test names (no such pair in the data)
            if (list == null) await Shot(Views.Dialog.ForShots(Core.Loc.F("mods.conflict", "Mod A", Views.ModsWindow.Quoted("Mod B")), Core.Loc.T("mods.conflict.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Core.Loc.T("mods.conflict.yes"), Core.Loc.T("inst.wj.reinstall.no")), "c4-dont-work-together (test names)");
        }
        finally
        {
            if (hadChoice) Settings.ModChoices[sf.Id] = oldChoice!; else Settings.ModChoices.Remove(sf.Id);
        }
    }

    private async Task ShotStarfieldFunkyAsync(string dir, string lang)
    {
        if (Core.Addons.Base("starfield") == null) return;
        var sf = Core.Catalog.Find("starfield") ?? new Core.Modlist { Id = "starfield", Title = "Nova Nights", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(Core.AppConfig.DataDir, "shot-sf") };
        var items = Services.ModChoices.Items(Settings, sf);
        var adult = items.Where(i => i.AdultOnNexus && i.DefaultOn).Take(3);
        var plain = items.Where(i => !i.AdultOnNexus && i.DefaultOn && !i.Core && i.About.Length > 0).Take(2);
        var off = items.Where(i => !i.DefaultOn && !i.Core).Take(2);
        var rows = adult.Concat(plain).Concat(off).Select(i => i.Folder).ToList();
        var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, sf, rows);
        var holder = new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh };
        holder.Measure(new Size(holder.Width, holder.Height));
        holder.Arrange(new Rect(holder.DesiredSize));
        holder.UpdateLayout();
        await Task.Delay(300);
        SaveElement(holder, Path.Combine(dir, $"{lang}-g6j-starfield-funky-list.png"));
        await ShotDlcAsync(dir, lang, sf);
    }

    /// <summary>the player has Shattered Space, not Terran Armada.
    /// The list with the locked mods, the check row, the offer with the careful mods, the Install page rows, the window before PLAY.</summary>
    private async Task ShotDlcAsync(string dir, string lang, Core.Modlist sf)
    {
        sf.Dlcs = new()
        {
            new Core.RequiredTool { Id = "SS", Name = new Core.LocText { Ru = "Shattered Space", En = "Shattered Space" }, Check = "Data/ShatteredSpace.esm", Optional = true },
            new Core.RequiredTool { Id = "TA", Name = new Core.LocText { Ru = "Terran Armada", En = "Terran Armada" }, Check = "Data/SFBGS050.esm", Optional = true },
        };
        var hadOn = Settings.DlcOn.TryGetValue(sf.Id, out var oldOn);
        Settings.DlcOn[sf.Id] = new() { "SS" };
        // the current lists, not those of a shot's fake install left from the pages before (they have no expansion marks)
        var curWas = Core.Addons.CurrentFor;
        Core.Addons.CurrentFor = sf.Id;
        async Task Shot(FrameworkElement el, string name, double width)
        {
            if (el is not System.Windows.Controls.Border b0 || b0.Width is not > 0)
                el = new System.Windows.Controls.Border { Background = (Brush)FindResource("Bg"), Padding = new Thickness(20), Width = width, Child = el };
            el.Measure(new Size(el.Width, double.PositiveInfinity));
            el.Arrange(new Rect(el.DesiredSize));
            el.UpdateLayout();
            await Task.Delay(300);
            SaveElement(el, Path.Combine(dir, $"{lang}-{name}.png"));
        }
        try
        {
            var items = Services.ModChoices.Items(Settings, sf);
            var rows = items.Where(i => i.DlcNeeded.Length > 0).Take(4).Concat(items.Where(i => i.DlcNeeded.Length == 0 && !i.Core && i.DefaultOn).Take(2)).Select(i => i.Folder).ToList();
            var (mb, mbg, mw, mh) = Views.ModsWindow.ForShots(Settings, sf, rows);
            var holder = new System.Windows.Controls.Border { Background = mbg, Child = mb, Width = mw, Height = mh };
            holder.Measure(new Size(holder.Width, holder.Height));
            holder.Arrange(new Rect(holder.DesiredSize));
            holder.UpdateLayout();
            await Task.Delay(300);
            SaveElement(holder, Path.Combine(dir, $"{lang}-g7a-dlc-locked-list.png"));
            var ta = Services.DlcService.ModsNeeding(sf, "TA");
            await Shot(_setup.ShotCheckRow(new CheckItem(CheckState.Warning, Core.Loc.F("check.dlcs.no", "Terran Armada"), Core.Loc.F("check.dlcs.off", ta))), "g7b-dlc-check-row", 820);
            await Shot(_setup.ShotCheckRow(new CheckItem(CheckState.Warning, Core.Loc.F("check.dlcs.no.many", "Shattered Space, Terran Armada"),
                Core.Loc.F("check.dlcs.off.many", ta + Services.DlcService.ModsNeeding(sf, "SS")))), "g7b2-dlc-check-row-both", 820);
            var boxes = new List<(string Folder, System.Windows.Controls.CheckBox Box)>();
            var extra = Views.SetupView.CarefulPanel(sf, "TA", boxes);
            await Shot(Views.Dialog.ForShots(Core.Loc.F("dlc.offer.text", "Terran Armada", ta), Core.Loc.F("dlc.offer", "Terran Armada", ta),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes, Core.Loc.T("dlc.enable"), Core.Loc.T("addon.cancel"), extra: extra), "g7c-dlc-offer-careful", 608);
            await Shot(Views.Dialog.ForShots(Core.Loc.F("dlc.offer.text", "Terran Armada", ta), Core.Loc.F("dlc.offer", "Terran Armada", ta),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Core.Loc.T("dlc.enable"), Core.Loc.T("dlc.later")), "g7d-dlc-offer-play", 608);
            await Shot(_setup.ShotDlcRows("Terran Armada", ta, "16.12 21:40", sf), "g7e-dlc-install-rows", 820);
            var ss = Services.DlcService.ModsNeeding(sf, "SS");
            await Shot(Views.Dialog.ForShots(Core.Loc.F("dlc.gone.text", "Shattered Space", ss), Core.Loc.T("dlc.gone.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Core.Loc.T("dlc.gone.off"), Core.Loc.T("addon.cancel")), "g7f-dlc-gone-play", 608);
            // both expansions gone at once, the same window
            await Shot(Views.Dialog.ForShots(Core.Loc.F("dlc.gone.text.many", "Shattered Space, Terran Armada", ss + ta), Core.Loc.T("dlc.gone.title.many"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Core.Loc.T("dlc.gone.off"), Core.Loc.T("addon.cancel")), "g7f2-dlc-gone-both", 608);
            // mods switched off in Mod Organizer itself, a mod of the player's left without its master (real names
            // from the data: a mod and the mod it depends on)
            // two real pairs of the Starfield "Funky" modlist
            var pairs = new[] { ("Constellation Followers TGAH Patch", "Mosher_BCCB_TGAH_Patch.esm", "Aurie_TheGangsAllHere.esm"),
                ("Pathfinder - Starfield Extended Patch", "Pathfinder - Starfield Extended Patch.esm", "Pathfinder_f.esm") };
            var names = items.ToDictionary(i => i.Folder, i => i.Name, StringComparer.OrdinalIgnoreCase);
            var list = string.Join("\n", pairs.Select(p => Core.Loc.F("play.masters.line", names.TryGetValue(p.Item1, out var n) ? n : p.Item1, p.Item2, p.Item3)));
            await Shot(Views.Dialog.ForShots(Core.Loc.F("play.masters.text", list), Core.Loc.T("play.masters.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Core.Loc.T("play.masters.off"), Core.Loc.T("addon.cancel")), "g7g-play-masters", 608);
        }
        finally
        {
            if (hadOn) Settings.DlcOn[sf.Id] = oldOn!; else Settings.DlcOn.Remove(sf.Id);
            Core.Addons.CurrentFor = curWas;
        }
    }
}
