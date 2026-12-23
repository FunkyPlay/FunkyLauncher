// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher;

public partial class MainWindow
{
    /// <summary>the manual window on the author's page as it is (looked at only, nothing
    /// pressed), then the whole way on our own small copy of that page on this PC, every button of it, right and wrong.</summary>
    private async Task ShotSiteAsync(string dir, string lang)
    { if (lang != "ru") return; // the Russian voice-over's page: the Russian window only
        void Say(string t) => SafeFile.AppendAllText(Path.Combine(dir, "site.txt"), $"{lang} {t}\n");
        Views.ManualDownloadWindow Win(List<ManualItem> items, string dl) => new(items, dl)
        { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false };
        // the browser is a window of its own and is not in the drawn picture: its own picture is laid in its place
        async Task Shot(Views.ManualDownloadWindow w, string n)
        {
            var host = w.WebHost;
            System.Windows.Controls.Image? over = null;
            if (host.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().FirstOrDefault() is { CoreWebView2: { } core })
            {
                using var ms = new MemoryStream();
                await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, ms);
                ms.Position = 0;
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit(); bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit();
                over = new System.Windows.Controls.Image { Source = bmp, Stretch = Stretch.Fill };
                host.Children.Add(over);
            }
            await SaveWindowBody(w, Path.Combine(dir, $"{lang}-{n}.png"), keep: true);
            if (over != null) host.Children.Remove(over);
        }
        Task<string> Js(Views.ManualDownloadWindow w, string js) =>
            w.WebHost.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().First().CoreWebView2.ExecuteScriptAsync(js);
        async Task Until(Func<bool> ok, string what, int sec = 20)
        {
            for (var i = 0; i < sec * 5 && !ok(); i++) await Task.Delay(200);
            Say($"{(ok() ? "ok  " : "FAIL")} {what}");
        }
        string Texts(Views.ManualDownloadWindow w)
        {
            var l = new List<string> { w.StatusText.Text };
            void Walk(DependencyObject o)
            {
                if (o is TextBlock t) l.Add(t.Text);
                foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) Walk(c);
            }
            Walk((DependencyObject)w.Content);
            return string.Join(" | ", l);
        }
        try
        {
            var pack = AddonService.VoicePack(Catalog.Find("starfield")!)!.Mods[0];
            ManualItem Item(int k, string url, long size) => new()
            {
                ArchiveName = pack.Archives[k].LocalFileName, Size = size, Url = url, ModName = $"{pack.DisplayName} ({k + 1}/3)",
#if !BEFORE
                PageRow = pack.Archives[k].PageRow, SkipFile = pack.SkipFile, PageMark = pack.PageMark,
#endif
            };
            var real = Win(Enumerable.Range(0, 3).Select(k => Item(k, pack.Url!, pack.Archives[k].Size)).ToList(), Path.Combine(dir, $"_dl-real-{lang}"));
            if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") != "queue") // the author's site is not opened without need
            {
                real.Show();
                await Task.Delay(12000);
                await Shot(real, "site-1-real-page");
                real.Close();
            }

            // our own copy: the same rows and buttons; the wait is 2 s; the files are 5000 bytes
            var port = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); port.Start();
            var at = $"http://localhost:{((System.Net.IPEndPoint)port.LocalEndpoint).Port}/"; port.Stop();
            using var web = new System.Net.HttpListener(); web.Prefixes.Add(at); web.Start();
            var html = "<meta charset=utf-8><body style='background:#2b2b2b;color:#ddd;font:15px Arial;padding:30px'><h2>Starfield \"Русская озвучка\" (наша копия для проверки)</h2>" +
                string.Concat(new[] { ("Starfield_RUS.rar", "Starfield DLC"), ("Starfield.part1.rar", "Часть 1"), ("Starfield.part2.rar", "Часть 2"), ("Starfield.part3.rar", "Часть 3") }.Select((f, i) =>
                    $"<pg-file data-name='{f.Item1}'><div class='file-download-box-min' style='{(i == 0 ? "display:none" : "")};padding:10px;margin:6px 0;background:#444;cursor:pointer' onclick=\"this.style.display='none';this.nextSibling.style.display=''\">⌄ {f.Item2}</div>" +
                    $"<div class='js-download-box' style='{(i == 0 ? "" : "display:none")};background:#444;margin:6px 0;padding:16px'><b>{f.Item2}</b><br>{f.Item1}<br><br>" +
                    "<div class=file-download-box-footer style='display:none'><button onclick='tor(this)'>скачать торрент</button><button class=dropdown-toggle onclick=\"this.nextSibling.style.display=''\">⌄</button><span style='display:none'><button onclick='file(this)'>скачать файл</button></span></div>" +
                    "<div class=set><button>Скачать c авторизацией</button> <button onclick='wait(this)'>Скачать без авторизации</button></div></div></pg-file>")) +
                "<script>const F=b=>b.closest('pg-file');function wait(b){const s=b.parentNode;s.style.display='none';setTimeout(()=>{F(b).querySelector('.file-download-box-footer').style.display=''},2000)}" +
                "function tor(b){const a=document.createElement('a');a.href='data:application/x-bittorrent;base64,'+btoa('d4:infod6:lengthi1ee');a.download=F(b).dataset.name+'.torrent';a.click()}" +
                "function file(b){location.replace('/f/'+F(b).dataset.name)}" +
                "function press(n,t){const b=[...document.querySelector('pg-file[data-name=\"'+n+'\"]').querySelectorAll('button,.file-download-box-min')].find(x=>x.textContent.trim()==t);b.click();return 1}</script>";
            _ = Task.Run(async () =>
            {
                while (web.IsListening)
                    try
                    {
                        var c = await web.GetContextAsync();
                        var name = c.Request.Url!.AbsolutePath;
                        var body = name.StartsWith("/f/") ? new byte[5000] : System.Text.Encoding.UTF8.GetBytes(html);
                        c.Response.ContentType = name.StartsWith("/f/") ? "application/octet-stream" : "text/html; charset=utf-8";
                        if (name.StartsWith("/f/")) c.Response.AddHeader("Content-Disposition", $"attachment; filename=\"{name[3..]}\"");
                        c.Response.ContentLength64 = body.Length;
                        if (name.StartsWith("/f/")) { await c.Response.OutputStream.WriteAsync(body.AsMemory(0, 2500)); await c.Response.OutputStream.FlushAsync(); await Task.Delay(4000); await c.Response.OutputStream.WriteAsync(body.AsMemory(2500)); }
                        else await c.Response.OutputStream.WriteAsync(body);
                        c.Response.Close();
                    }
                    catch { if (!web.IsListening) return; }
            });
            var dl = Path.Combine(dir, $"_dl-copy-{lang}");
            var items = Enumerable.Range(0, 3).Select(k => Item(k, at, 5000)).ToList();
            var w = Win(items, dl);
            w.Show();
            const string P1 = "Starfield.part1.rar";
            string Press(string n, string t) => $"press('{n}','{t}')";
            await Task.Delay(5000);
            await Shot(w, "site-2-step1");
            await Until(() => w.TiredOnScreen, "before the download: \"Tired?\" is shown");
            await Js(w, Press(P1, "⌄ Часть 1")); await Task.Delay(1800); await Shot(w, "site-3-step2");
            await Js(w, Press(P1, "Скачать без авторизации")); await Task.Delay(4200); await Shot(w, "site-4-step3-arrow");
            await Js(w, Press(P1, "скачать торрент")); await Task.Delay(2500); await Shot(w, "site-5-torrent-pressed");
            Say("after the torrent: " + Texts(w));
            Say("in the folder: " + (Directory.Exists(dl) ? string.Join(", ", Directory.GetFiles(dl).Select(f => Path.GetFileName(f) + " " + new FileInfo(f).Length)) : "nothing"));
#if !BEFORE
            await Until(() => Texts(w).Contains(Loc.T("manual.site.torrent")), "the torrent is refused in plain words");
            await Js(w, "file(document.querySelector('pg-file[data-name=\"Starfield_RUS.rar\"] button'))");
            await Until(() => Texts(w).Contains(Loc.F("manual.site.wrong", "Starfield_RUS.rar", P1)), "Starfield_RUS.rar is refused in plain words");
            await Shot(w, "site-6-wrong-file");
            await Js(w, Press(P1, "⌄")); await Task.Delay(1800); await Shot(w, "site-7-step3-file");
            await Js(w, Press(P1, "скачать файл")); await Task.Delay(1500); await Until(() => !w.TiredOnScreen, "while saving: \"Tired?\" is hidden", 3); await Shot(w, "site-8-saving");
            await Js(w, Press(P1, "скачать файл"));
            await Until(() => w.StatusText.Text.Contains(Loc.F("manual.site.busy", P1)) || items[0].Done, "pressed twice: the first one goes on");
            await Until(() => items[0].Done, "part 1 is taken");
            await Until(() => w.TiredOnScreen, "saved: \"Tired?\" is back"); await Shot(w, "site-9-saved");
            await Until(() => Texts(w).Contains(Loc.F("manual.pg.s1", "Часть 2")), "the window goes on to part 2");
            await Task.Delay(2500);
            await Js(w, "file(document.querySelector('pg-file[data-name=\"Starfield.part1.rar\"] button'))");
            await Until(() => Texts(w).Contains(Loc.F("manual.site.already", P1, "Starfield.part2.rar")), "part 1 again: already downloaded");
            await Js(w, "file(document.querySelector('pg-file[data-name=\"Starfield.part3.rar\"] button'))");
            await Until(() => items[2].Done, "part 3 pressed before part 2: taken as part 3");
            await Until(() => Texts(w).Contains(Loc.F("manual.pg.s1", "Часть 2")), "the window still asks for part 2");
            await Task.Delay(2500);
            await Js(w, "file(document.querySelector('pg-file[data-name=\"Starfield.part2.rar\"] button'))");
            await Until(() => items.All(i => i.Done), "part 2 is taken, all three are there");
            Say("in the folder: " + string.Join(", ", Directory.GetFiles(dl).Select(f => Path.GetFileName(f) + " " + new FileInfo(f).Length)));
#endif
            try { w.Close(); } catch { }
            web.Stop();
        }
        catch (Exception e) { Say("ERROR " + e); }
    }

    /// <summary>--shots: every "still to download, do it
    /// yourself" block in all games, at the launcher's usual window size. FUNKYLAUNCHER_SHOTS_TODO=1.</summary>
    private async Task ShotTodoAsync(string dir, string lang, double dh)
    {
        void Err(string what, Exception e) => SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-{what}: {e}\n");
        string P(string n) => Path.Combine(dir, $"{lang}-{n}.png");
        async Task Page(string n, Action show, Action? then = null, double h = 760)
        {
            try { Height = h + dh; show(); await Task.Delay(4000); then?.Invoke(); await Task.Delay(900); Save(P(n)); }
            catch (Exception e) { Err(n, e); }
        }
        // the two Cyberpunk modlists side by side: Home, the Library, their own pages, the smallest window
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") is "runner" or "1")
        {
            var sel = Settings.SelectedId; var wide = Width;
            await Page("run-1-home", () => { NavLibrary.IsChecked = true; NavHome.IsChecked = true; _home.Refresh(); }, null, 1000);
            await Page("run-2-library", () => { NavHome.IsChecked = true; NavLibrary.IsChecked = true; _library.ShowGrid(); }, null, 1240);
            foreach (var id in new[] { "neon-nights", "neon-nights-251" })
                if (Catalog.Find(id) is { } cm)
                {
                    await Page($"run-3-page-{id}", () => { Select(cm); _library.ShowTab("overview"); _library.ShowDetails(); }, null, 1300);
                    await Page($"run-4-setup-{id}", () => ShotChoicePage(id, false, "funky", false, false), null, 1300);
                }
            Width = MinWidth;
            await Page("run-5-home-small-window", () => { NavLibrary.IsChecked = true; NavHome.IsChecked = true; _home.Refresh(); }, null, 1000);
            Width = wide; Settings.SelectedId = sel;
            if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") == "runner") return;
        }
        // before a new version: the line about Place Doors Yourself (0.1.4 with the mod), the same without it
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") is "doors" or "1")
        {
            var wide = Width;
            foreach (var (tag, has, narrow) in new[] { ("with", true, false), ("with-narrow", true, true), ("without", false, false) })
            {
                await Page($"doors-{tag}", () =>
                {
                    ShotChoicePage("starfield", true, "funky", false, narrow, "0.1.4", ownLists: false);
                    var d = Path.Combine(Settings.InstallDirs["starfield"], "mods", UpdateWarning.DoorsMod);
                    if (has) SafeFile.CreateDir(d);
                    _setup.ShotChoice("funky", false);
                }, null, 1300);
            }
            // the same player after "Funky's modlist" went in beside: "Take the saves from the current modlist"
            foreach (var (tag, narrow) in new[] { ("offer", false), ("offer-narrow", true), ("done", false), ("part", false) })
            {
                string? old = null;
                await Page($"saves-{tag}", () =>
                {
                    ShotChoicePage("starfield", true, "funky", false, narrow);
                    var side = Settings.InstallDirs["starfield"]; old = side + "-old";
                    SafeFile.CreateDir(Path.Combine(old, "profiles", "FunkyPlay", "saves"));
                    foreach (var f in new[] { "ModOrganizer.exe", Core.Settings.MarkerName }) SafeFile.WriteAllText(Path.Combine(old, f), "{}");
                    if (tag != "done") for (var i = 1; i <= 14; i++) SafeFile.WriteAllText(Path.Combine(old, "profiles", "FunkyPlay", "saves", $"Save{i}.sfs"), "x");
                    Settings.ActiveBuild["starfield"] = SeparateBuild.Funky; Settings.BuildDirs["starfield"] = new() { [SeparateBuild.Current] = old };
                    if (tag is "done" or "part")
                    {
                        var (text, bad) = Views.TakeSavesCard.Outcome(tag == "done" ? new(14, [], "") : new(12, ["Save3", "Save9"], Loc.Lang == "en" ? "the file is in use" : "файл занят другой программой"));
                        Views.TakeSavesCard.Say("starfield", text, bad);
                    }
                    _setup.ShotChoice("funky", false);
                }, null, 1300);
                if (tag == "offer") await Page("saves-offer-library", () => { Select(Catalog.Find("starfield")!); _library.ShowTab("saves"); }, null, 1100);
                Views.TakeSavesCard.Forget("starfield"); Settings.ActiveBuild.Remove("starfield"); Settings.BuildDirs.Remove("starfield");
                if (old != null && Directory.Exists(old)) SafeFile.DeleteDir(old, true);
            }
            ShotChoicePage(null, false, "funky", false, false); Width = wide;
            if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") == "doors") return;
        }
        // GTA V on Home, in the Library, its page and its window
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") is "queue" or "1" && Catalog.Find("gta5") is { } qg)
        {
            var sel = Settings.SelectedId; var had = Settings.InstallDirs.TryGetValue(GtaInstallService.GameKey, out var wasGame);
            var game = Path.Combine(AppConfig.DataDir, "shot-gta", "aside");
            SafeFile.CreateDir(Path.Combine(game, "_FunkyPlay", "builds", "funky"));
            SafeFile.WriteAllText(Path.Combine(game, GtaInstallService.GameExe), "exe");
            try
            {
                foreach (var (tag, aside) in new[] { ("new", false), ("aside", true) })
                {
                    var journal = Path.Combine(game, "_FunkyPlay", "builds", "funky", "installed.txt");
                    if (aside) SafeFile.WriteAllText(journal, "+ a.asi\n"); else if (File.Exists(journal)) SafeFile.Delete(journal);
                    foreach (var f in new[] { "ScriptHookV.dll", "xinput1_4.dll", "args.txt" }) // as in the real set-aside build
                    {
                        var kept = Path.Combine(game, "_FunkyPlay", "builds", "funky", "files", f);
                        SafeFile.CreateDir(Path.GetDirectoryName(kept)!); SafeFile.WriteAllText(kept, "x");
                    }
                    Settings.InstallDirs[GtaInstallService.GameKey] = game;
                    await Page($"gta-1-home-{tag}", () => { NavLibrary.IsChecked = true; NavHome.IsChecked = true; _home.Refresh(); }, null, 1000);
                    await Page($"gta-2-library-{tag}", () => { NavHome.IsChecked = true; NavLibrary.IsChecked = true; _library.ShowGrid(); }, null, 1640);
                    await Page($"gta-3-page-{tag}", () => { Select(qg); _library.ShowTab("overview"); }, null, 1000);
                    Views.GtaWindow.ShotPath = @"D:\Games\Grand Theft Auto V Enhanced";
                    var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, qg, game, GtaInstallService.BuildFunky);
                    var holder = new Border { Background = gbg, Child = gb, Width = gw, Height = gh };
                    holder.Measure(new Size(gw, gh)); holder.Arrange(new Rect(holder.DesiredSize)); holder.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(holder, P($"gta-4-window-{tag}"));
                }
            }
            catch (Exception e) { Err("gta-aside", e); }
            finally { Views.GtaWindow.ShotPath = null; Settings.SelectedId = sel; if (had) Settings.InstallDirs[GtaInstallService.GameKey] = wasGame!; else Settings.InstallDirs.Remove(GtaInstallService.GameKey); }
            if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") == "queue") { await ShotSiteAsync(dir, lang); return; }
        }
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SHOTS_TODO") == "site") { await ShotSiteAsync(dir, lang); return; }
        foreach (var id in new[] { "starfield", "fallout4", "neon-nights", "neon-nights-251" })
        {
            if (Catalog.Find(id) is not { } m || AddonService.VoicePack(m) is not { } v) continue;
            var had = Settings.ModlistLang.TryGetValue(id, out var was);
            var on = AddonService.Prefs(Settings, v).On;
            Settings.ModlistLang[id] = "ru"; AddonService.Prefs(Settings, v).On = true;
            Settings.ActiveBuild[id] = SeparateBuild.Funky; // as after the first install of "Funky's modlist"
            void Show() => ShotChoicePage(id, true, "funky", false, false);
            await Page($"todo-voice-{id}-installed", Show, () => { _setup.ShotIdle(); _setup.ShotDone(); });
            await Page($"todo-voice-{id}-opened-again", Show);
            if (id == "starfield") await Page($"todo-voice-{id}-whole-page", Show, () => { _setup.ShotIdle(); _setup.ShotDone(); }, 1640);
            AddonService.Prefs(Settings, v).On = on;
            Settings.ActiveBuild.Remove(id);
            if (had) Settings.ModlistLang[id] = was!; else Settings.ModlistLang.Remove(id);
        }
        // Cyberpunk, the Russian version, no Russian voices in the game: the card on the page and the question before PLAY
        foreach (var id in new[] { "neon-nights", "neon-nights-251" })
        {
            var had = Settings.ModlistLang.TryGetValue(id, out var was);
            var on = Addons.Russian(id) is { } ru && AddonService.Prefs(Settings, ru).On;
            if (Addons.Russian(id) is { } r) AddonService.Prefs(Settings, r).On = true;
            Settings.ModlistLang[id] = "ru"; Settings.ActiveBuild[id] = SeparateBuild.Funky;
            VoiceImport.MissingForShots = true;
            await Page($"todo-novoice-{id}", () => ShotChoicePage(id, true, "funky", false, false), () => { _setup.ShotIdle(); _setup.ShotDone(); });
            // the voice-over's block, the whole page: not put in yet; put in and put right; the author's original
            await Page($"todo-voiceblock-{id}-new", () => ShotChoicePage(id, true, "funky", false, false), null, 1640);
            if (Catalog.Find(id)?.VoiceFile is { } vf)
            {
                var own = Services.Build.OwnMods.List(id);
                var e = new Services.Build.OwnMods.Entry { Name = vf.ModName, Added = DateTime.Now, From = "voice" };
                own.Add(e);
                VoiceImport.MissingForShots = false;
                await Page($"todo-voiceblock-{id}-fixed", () => ShotChoicePage(id, true, "funky", false, false), null, 1640);
                Settings.VoiceFix = false;
                await Page($"todo-voiceblock-{id}-original", () => ShotChoicePage(id, true, "funky", false, false), null, 1640);
                Settings.VoiceFix = true;
                own.Remove(e);
            }
            VoiceImport.MissingForShots = false;
            if (Addons.Russian(id) is { } r2) AddonService.Prefs(Settings, r2).On = on;
            Settings.ActiveBuild.Remove(id);
            if (had) Settings.ModlistLang[id] = was!; else Settings.ModlistLang.Remove(id);
        }
        Settings.ActiveBuild["fallout4"] = SeparateBuild.Funky;
        void Fo() => ShotChoicePage("fallout4", true, "funky", false, false);
        void FoNew() => ShotChoicePage("fallout4", false, "funky", false, false);
#if BEFORE
        await Page("todo-manual-left", FoNew, () => _setup.ShotText(Loc.F("inst.manual", 3, Loc.T("setup.resume")), ""));
        await Page("todo-translations-left", Fo, () => _setup.ShotText(Loc.F("comp.lang.notdownloaded", 2), ""));
#else
        await Page("todo-manual-left", FoNew, () => _setup.ShotTodo("manual", 3));
        await Page("todo-translations-left", Fo, () => { _setup.ShotDone(); _setup.ShotTodo("lang", 2); });
        await Page("todo-mods-left", Fo, () => _setup.ShotTodo("mods", 4));
#endif
        await Page("todo-bodyslide", Fo, () => _setup.ShotBodySlide(true));
        _setup.ShotBodySlide(null);
        ShotChoicePage(null, false, "funky", false, false);
        Settings.ActiveBuild.Remove("fallout4");
        // GTA V: Script Hook V not there yet (a new player), and NVE's list that waits for the player's lines
        if (Catalog.Find("gta5") is { } gm)
            try
            {
                var game = Path.Combine(AppConfig.DataDir, "shot-gta", "todo");
                SafeFile.CreateDir(game);
                Settings.DownloadDirs["gta5"] = Path.Combine(game, "no-archives"); // a new player has not downloaded anything
                SafeFile.WriteAllText(Path.Combine(game, GtaInstallService.GameExe), "exe");
                Views.GtaWindow.ShotPath = @"D:\Games\Grand Theft Auto V Enhanced";
                foreach (var (n, nve) in new (string, List<string>?)[] { ("todo-gta-script-hook", null), ("todo-gta-nve-lines", new() { "<Item>dlcpacks:/funkycars/</Item>" }) })
                {
                    var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, gm, game, GtaInstallService.BuildFunky, nve);
                    var holder = new Border { Background = gbg, Child = gb, Width = gw, Height = gh };
                    holder.Measure(new Size(gw, gh)); holder.Arrange(new Rect(holder.DesiredSize)); holder.UpdateLayout();
                    await Task.Delay(300);
                    SaveElement(holder, P(n));
                }
            }
            catch (Exception e) { Err("gta", e); }
            finally { Views.GtaWindow.ShotPath = null; }
    }
}
