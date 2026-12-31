// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;
using FunkyLauncher.Services;
using Microsoft.Win32;

namespace FunkyLauncher.Views;

public partial class SettingsView : UserControl
{
    private readonly MainWindow _main;

    public SettingsView(MainWindow main)
    {
        InitializeComponent();
        _main = main;
        Loc.Changed += Refresh;
        Refresh();
    }

    /// <summary>A build installed without a .wabbajack file: GTA V (its own installer), the Nexus lists (tests 133).</summary>
    internal static bool NoModlistFile(Modlist m) => m.Installer == "gta" || Services.Mo2Profile.IsNexusList(m);

    public void Refresh()
    {
        var m = _main.Selected;
        PageTitle.Text = Loc.T("settings.title");
        PageSub.Text = Loc.Lang == "en" ? "Everything general for the launcher. A modlist's own settings are on its page." : "Всё общее для лаунчера. Настройки одной сборки: на её странице.";
        // iOS style: group heads in capitals; the modlist file last, "will appear after installation"
        // while there is none, and a line on when to change it
        ModlistLabel.Text = Loc.F("settings.modlist.for", Title(m.Title)).ToUpperInvariant();
        ModlistBrowse.Content = Loc.T("setup.browse");
        var file = _main.Settings.ResolveWabbajack(m);
        ModlistBox.Text = file ?? Loc.T("settings.modlist.later");
        ModlistBox.Foreground = (System.Windows.Media.Brush)FindResource(file == null ? "Secondary" : "Text");
        ModlistHint.Text = Loc.T("settings.modlist.hint");
        // GTA V has no modlist file (its own installer), the card said "will appear after installation" on an installed GTA
        // neither do the builds installed by our Nexus lists (Fallout 4, Starfield)
        ModlistCard.Visibility = NoModlistFile(m) ? Visibility.Collapsed : Visibility.Visible;
        PrivacyLabel.Text = Loc.T("settings.privacy").ToUpperInvariant();
        FillAdult();
        FillNotices();
        FillVoiceFix();
        UpdatesLabel.Text = Loc.T("settings.updates").ToUpperInvariant();
        // themes and the home wallpaper; not in the Nexus version
        LooksLabel.Text = (Loc.Lang == "en" ? "Look" : "Оформление").ToUpperInvariant();
        LooksLabel.Visibility = LooksCard.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        FillTools();
        if (!AppConfig.NexusEdition)
            Services.Looks.Fill(LooksHost, _main.Settings, f => { try { _main.SetHomeBackground(f); } catch { } }, () => _main.RefreshPages());
        NewsCheck.Content = Loc.T("settings.news");
        CatalogTitle.Text = Loc.T("settings.catalog");
        CatalogText.Text = Loc.T("settings.catalog.hint"); // what turning it off means
        NewsCheck.IsChecked = _main.Settings.LoadNews;
        FillStats();
        NewsCheck.Visibility = CatalogCheck.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        // the news come from our site in both languages, so the switch is there in English too (was: the English launcher loads nothing from Telegram (the feed is Russian only) // Nexus version: no Telegram news, no online catalog)
        CatalogCheck.IsChecked = _main.Settings.UpdateCatalog;
        PrivacyText.Text = Loc.T(AppConfig.NexusEdition ? "settings.privacy.text.nexus" : "settings.privacy.text");
        PrivacyLink.Content = Loc.T("settings.privacy.link");
        // launcher betas are free — the launcher only, never modlists
        BetaTitle.Text = Loc.Lang == "en" ? "Get launcher beta versions" : "Получать бета-версии лаунчера";
        BetaCheck.IsChecked = _main.Settings.LauncherBeta;
        BetaCheck.Visibility = BetaText.Visibility = BetaLine.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Nexus version: no self-update
        // Nexus version: the modlist list and the betas are both hidden, so no Updates card
        UpdatesCard.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        BetaText.Text = Loc.Lang == "en"
            ? "A beta comes earlier through the same \"New version\" window on Home and may have bugs. Found one, write to support. Only the launcher itself: modlists and fixes come to everyone at once. Turn it off: the next regular version comes as usual."
            : "Бета приходит раньше в том же окне «Новая версия» на Главной и может быть с ошибками. Нашёл, напиши в поддержку. Только сам лаунчер: сборки и исправления приходят всем сразу. Выключишь: следующая обычная версия придёт как всегда.";
        AboutLabel.Text = Loc.T("settings.about").ToUpperInvariant();
        var ver = Assembly.GetExecutingAssembly().GetName().Version is { } av ? av.ToString(av.Revision > 0 ? 4 : 3) : "0.1.0";
        AboutText.Text = Loc.F("settings.about.text", ver, Catalog.Source switch // words, not "online"
        {
            "online" => Loc.Lang == "en" ? "up to date from the site" : "свежий, с сайта",
            "cache" => Loc.Lang == "en" ? "the last one downloaded" : "последний скачанный",
            _ => Loc.Lang == "en" ? "the one built into the launcher" : "встроенный в лаунчер",
        });
        AboutNotice.Text = Loc.T("settings.about.notice");
        AboutThirdParty.Text = Loc.T("settings.about.thirdparty");
        AboutLinks.Inlines.Clear();
        foreach (var (text, url) in AppConfig.NexusEdition ? Array.Empty<(string, string)>() : new[] { ("🌐 " + Loc.T("site.name"), SiteLinks.Home), (Loc.Lang == "en" && Catalog.DiscordOn ? "💬 Discord" : "✈ Telegram", Loc.Lang == "en" && Catalog.DiscordOn ? Catalog.Social.DiscordEn : SiteLinks.Telegram), ("▶ YouTube", SiteLinks.YouTube) })
        {
            if (Loc.Lang == "en" && text.Contains("Telegram")) continue; // no Telegram in the English launcher
            if (AboutLinks.Inlines.Count > 0) AboutLinks.Inlines.Add(new System.Windows.Documents.Run("     "));
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text)) { Foreground = (System.Windows.Media.Brush)FindResource("Link"), TextDecorations = null };
            link.Click += (_, _) => { try { Services.PlayService.OpenUrl(url); } catch { } };
            AboutLinks.Inlines.Add(link);
        }
        // 0.1.23: full license texts and the source of this version
        AboutLinks.Inlines.Add(new System.Windows.Documents.Run("     "));
        var lic = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("📄 " + Loc.T("lic.title"))) { Foreground = (System.Windows.Media.Brush)FindResource("Link"), TextDecorations = null };
        lic.Click += (_, _) => LicensesWindow.Open(Window.GetWindow(this));
        AboutLinks.Inlines.Add(lic);
    }

    /// <summary>layout: the free tools that belong to Settings — each as a heading and a card like the others.</summary>
    private void FillTools()
    {
        ToolsHost.Children.Clear();
        foreach (var t in Services.Build.BuildTools.Group("settings"))
        {
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = t.Title.ToUpperInvariant(), Style = (Style)FindResource("GroupHead") }); // iOS style: the group head in capitals
            // the tray icon (mockup 5): its switch row says it all, no extra line under the head
            if (t.Id != "tray")
                // one small grey block with the tool's own explanation under it (Ui.Text: 12, light, grey)
                box.Children.Add(new TextBlock { Text = t.Text, Style = (Style)FindResource("SecondaryText"), FontSize = 12, LineHeight = 17, Margin = new Thickness(0, 0, 0, 4) });
            FrameworkElement el;
            try { el = t.Create(); } catch (Exception ex) { el = new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap }; }
            box.Children.Add(el);
            var card = new Border { Style = (Style)FindResource("GlassCard"), Padding = new Thickness(21, 18, 21, 18), Child = box, Tag = t.Id, Margin = new Thickness(0, 0, 0, 14) };
            ToolsHost.Children.Add(card);
        }
    }

    /// <summary>Scrolls to a tool card in Settings (for --shots).</summary>
    public void ShowTool(string id)
    {
        foreach (var c in ToolsHost.Children.OfType<Border>()) if (c.Tag as string == id) { c.BringIntoView(); return; }
    }

    /// <summary>Scrolls to Look (for --shots).</summary>
    public void ShowLooks() => LooksCard.BringIntoView();
    /// <summary>For the shots: the page from the top (the second language pass kept the last scroll).</summary>
    public void ScrollTop() => Scroller.ScrollToTop();
    /// <summary>Shots: the notifications card in view, as with an installed Fallout 4.</summary>
    internal void ShowNotices() { Refresh(); FillNotices(null, Catalog.Items.Where(m => m.Id == "fallout4").ToList()); NoticesCard.BringIntoView(); }
    /// <summary>Shots: the 18+ card in view.</summary>
    internal void ShowAdult() { Refresh(); AdultCard.BringIntoView(); }
    /// <summary>Shots: the card as after "Change".</summary>
    internal void ShotAdultAsked() { FillAdult(Loc.T("settings.adult.asked")); AdultCard.BringIntoView(); }

    /// <summary>the switch of the Russian notifications, shown only with an installed Russian modlist that has them.</summary>
    private void FillNotices(string? status = null, List<Modlist>? shown = null)
    {
        var lists = shown ?? (AppConfig.NexusEdition || Loc.Lang != "ru" ? new List<Modlist>() : ScriptLines.Modlists(_main.Settings));
        NoticesCard.Visibility = lists.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (lists.Count == 0) return;
        NoticesLabel.Text = Loc.T("notices.head").ToUpperInvariant();
        NoticesTitle.Text = Loc.T("notices.switch");
        NoticesText.Text = Loc.T("notices.hint");
        NoticesCheck.IsChecked = _main.Settings.TranslateNotices;
        NoticesStatus.Text = status ?? "";
        NoticesStatus.Visibility = status == null ? Visibility.Collapsed : Visibility.Visible;
        NoticesCredits.Inlines.Clear();
        NoticesCredits.Inlines.Add(Loc.T("notices.credits"));
        var first = true;
        foreach (var x in lists.SelectMany(m => Addons.RuDeltas(m.Id)!.Scripts).DistinctBy(x => x.Page))
        {
            if (!first) NoticesCredits.Inlines.Add(", ");
            first = false;
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(x.Mod)) { Foreground = (System.Windows.Media.Brush)FindResource("Link"), TextDecorations = null };
            link.Click += (_, _) => { try { PlayService.OpenUrl(x.Page); } catch { } };
            NoticesCredits.Inlines.Add(link);
            NoticesCredits.Inlines.Add(Loc.F("notices.author", x.Author));
        }
        NoticesCredits.Inlines.Add(".");
        NoticesCredits.Inlines.Add(Loc.T("notices.ai"));
    }

    /// <summary>Shots.</summary>
    internal void ShowVoiceFix() { Refresh(); FillVoiceFix(null, true); VoiceFixCard.BringIntoView(); }

    /// <summary>"Remove extra tables from DreamVoice", shown only with the voice-over put in and the repair on in the data.</summary>
    private void FillVoiceFix(string? status = null, bool shown = false)
    {
        var lists = Loc.Lang != "ru" ? new List<Modlist>() : VoiceRepair.With().Where(m => m.VoiceFile!.Repair).ToList(); // the Russian window only
        VoiceFixCard.Visibility = shown || lists.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (VoiceFixCard.Visibility != Visibility.Visible) return;
        VoiceFixLabel.Text = Loc.T("voicefix.head").ToUpperInvariant();
        VoiceFixTitle.Text = Loc.T("voicefix.switch");
        VoiceFixText.Text = Loc.T("voicefix.hint");
        VoiceFixCheck.IsChecked = _main.Settings.VoiceFix;
        VoiceFixStatus.Text = status ?? "";
        VoiceFixStatus.Visibility = status == null ? Visibility.Collapsed : Visibility.Visible;
        VoiceFixCredits.Inlines.Clear();
        VoiceFixCredits.Inlines.Add(Loc.T("voicefix.credit"));
        var page = (lists.FirstOrDefault() ?? Catalog.Items.FirstOrDefault(m => m.VoiceFile != null))?.VoiceLink ?? "";
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("comp.voice.link"))) { Foreground = (System.Windows.Media.Brush)FindResource("Link"), TextDecorations = null };
        link.Click += (_, _) => { try { PlayService.OpenUrl(page); } catch { } };
        if (page.Length > 0) VoiceFixCredits.Inlines.Add(link);
    }

    private async void VoiceFix_Changed(object sender, RoutedEventArgs e)
    {
        var s = _main.Settings;
        if (VoiceRepair.With().Any(m => AddonService.Mo2Running(s, m) || BackupService.GameRunning(m))) { FillVoiceFix(Loc.T("notices.busy")); return; }
        var on = VoiceFixCheck.IsChecked == true;
        VoiceFixCheck.IsEnabled = false;
        string? status = null;
        try { await Task.Run(() => VoiceRepair.Choose(s, on)); }
        catch (Exception ex) { AppLog.Write("voice-over switch in settings: " + ex.Message); status = Loc.F("notices.failed", FunkyLauncher.Core.PlayerError.Reason(ex)); }
        finally { VoiceFixCheck.IsEnabled = true; }
        FillVoiceFix(status);
    }

    private async void Notices_Changed(object sender, RoutedEventArgs e)
    {
        var s = _main.Settings;
        var lists = ScriptLines.Modlists(s);
        if (lists.Any(m => AddonService.Mo2Running(s, m) || BackupService.GameRunning(m))) { FillNotices(Loc.T("notices.busy")); return; }
        s.TranslateNotices = NoticesCheck.IsChecked == true;
        s.Save();
        NoticesCheck.IsEnabled = false;
        string? status = null;
        try { await Task.Run(() => { foreach (var m in lists) ScriptLines.Apply(s, m, s.InstallDir(m)); }); }
        catch (Exception ex) { AppLog.Write("script lines: " + ex.Message); status = Loc.F("notices.failed", FunkyLauncher.Core.PlayerError.Reason(ex)); }
        finally { NoticesCheck.IsEnabled = true; }
        FillNotices(status);
    }

    private void Beta_Changed(object sender, RoutedEventArgs e)
    {
        _main.Settings.LauncherBeta = BetaCheck.IsChecked == true;
        _main.Settings.Save();
        Services.AppLog.Write("launcher beta: " + _main.Settings.LauncherBeta);
    }

    private void Privacy_Changed(object sender, RoutedEventArgs e)
    {
        _main.Settings.LoadNews = NewsCheck.IsChecked == true;
        _main.Settings.UpdateCatalog = CatalogCheck.IsChecked == true;
        _main.Settings.Save();
        _main.OnPrivacyChanged();
    }

    /// <summary>the 18+ answer and its date, "Change" (shown once the player has answered).</summary>
    private void FillAdult(string? note = null)
    {
        var s = _main.Settings;
        AdultLabel.Text = Loc.T("settings.adult").ToUpperInvariant();
        AdultChange.Content = Loc.T("before.change");
        AdultChange.Visibility = s.AdultAnswer.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AdultText.Text = note ?? (s.AdultAnswer.Length == 0 ? "" : Loc.F(s.NoAdult ? "settings.adult.none" : "settings.adult.full",
            s.AdultAnsweredAt?.ToString(Loc.Lang == "en" ? "MMM d, yyyy" : "dd.MM.yyyy", System.Globalization.CultureInfo.GetCultureInfo(Loc.Lang == "en" ? "en-US" : "ru-RU")) ?? ""));
        AdultCard.Visibility = s.AdultAnswer.Length > 0 || note != null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>"Change": the answer is forgotten, the next install or check of a modlist asks again. From "without 18+" with a
    /// modlist already installed: first the word about saves (18+ switched on in a started game).</summary>
    private void AdultChange_Click(object sender, RoutedEventArgs e)
    {
        var s = _main.Settings;
        if (s.NoAdult && Catalog.Items.Any(m => s.IsInstalled(m) && ModChoices.AdultInBuild(m))
            && Dialog.Show(_main, Loc.T("adult.on.saves"), Loc.T("settings.adult"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        BeforeInstall.Forget(s);
        FillAdult(Loc.T("settings.adult.asked"));
    }

    /// <summary>the statistics switch, its text with the number, "Delete my data" (only when there is a number).</summary>
    private void FillStats()
    {
        var s = _main.Settings;
        StatsBlock.Visibility = AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        StatsTitle.Text = Loc.T("settings.stats");
        StatsText.Text = Loc.F("settings.stats.hint", s.StatsInstall.Length > 0 ? s.StatsInstall : "-");
        StatsCheck.IsChecked = Stats.On(s);
        MeasureTitle.Text = Loc.T("settings.measure");
        MeasureText.Text = Loc.T("settings.measure.hint") + (Stats.On(s) ? "" : "\n" + Loc.T("settings.measure.off"));
        MeasureCheck.IsChecked = Measurements.On(s);
        MeasureCheck.IsEnabled = Stats.On(s);
        MeasureCheck.ApplyTemplate();
        MeasureTitle.Opacity = Stats.On(s) ? 1 : .45; // the hint stays readable
        if (MeasureCheck.Template?.FindName("Track", MeasureCheck) is UIElement track) track.Opacity = MeasureTitle.Opacity;
        StatsDelete.Content = Loc.T("settings.stats.delete");
        StatsDelete.Visibility = s.StatsInstall.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Stats_Changed(object sender, RoutedEventArgs e)
    {
        Stats.SetOn(_main.Settings, StatsCheck.IsChecked == true);
        if (_main.Settings.MeasureConsent.Length == 0) Measurements.SetOn(_main.Settings, false); // the switch is right here: no window for it later
        FillStats();
    }

    /// <summary>For --shots: the statistics' block as the settings say, scrolled into view.</summary>
    internal void ShotStats() { FillStats(); StatsBlock.BringIntoView(); }

    private void Measure_Changed(object sender, RoutedEventArgs e)
    {
        Measurements.SetOn(_main.Settings, MeasureCheck.IsChecked == true);
        FillStats();
    }

    private async void StatsDelete_Click(object sender, RoutedEventArgs e)
    {
        StatsDelete.IsEnabled = false;
        try { await Stats.ForgetAsync(_main.Settings); } finally { StatsDelete.IsEnabled = true; }
        FillStats();
    }

    private void PrivacyLink_Click(object sender, RoutedEventArgs e) =>
        Services.PlayService.OpenUrl(AppConfig.PrivacyUrl);

    /// <summary>"NOVA NIGHTS" in the catalog → "Nova Nights" (as on the modlist page).</summary>
    private static string Title(string t) =>
        t.Length > 0 && t == t.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.ToLowerInvariant()) : t;

    private void ModlistBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Wabbajack (*.wabbajack)|*.wabbajack" };
        if (dlg.ShowDialog() != true) return;
        _main.Settings.ModlistFiles[_main.Selected.Id] = dlg.FileName;
        _main.Settings.Save();
        Refresh();
    }
}
