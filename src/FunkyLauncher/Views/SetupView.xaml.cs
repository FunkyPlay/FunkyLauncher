// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;
using Microsoft.Win32;

namespace FunkyLauncher.Views;

public partial class SetupView : UserControl
{
    private readonly MainWindow _main;
    private List<CheckItem> _checks = new();
    private bool _checkAgain;
    private CancellationTokenSource? _cts;
    private bool _checking;
    private bool _busy;
    /// <summary>The modlist being installed / checked right now: the page stays on it until the work ends.</summary>
    private Modlist? _busyMl;

    private Modlist Ml => _busy && _busyMl != null ? _busyMl : _main.Selected;

    /// <summary>Something runs on this page (install, update, verify) — for the library to bring the player back here.</summary>
    public bool IsBusy => _busy;
    private bool Installed => _main.Settings.IsInstalled(Ml);
    /// <summary>A modlist folder the launcher did not install — offer "check and use" or "install again", never PLAY.</summary>
    private bool Found => _main.Settings.FoundUnknown(Ml);

    public SetupView(MainWindow main)
    {
        InitializeComponent();
        _main = main;
        // the check texts are built in the language of the moment: a switch during a check runs it again when it ends
        Loc.Changed += () => { ApplyTexts(); if (_checking) _checkAgain = true; else _ = RunChecksAsync(); };
        ResetForModlist();
    }

    /// <summary>Called when another modlist is selected in the library.</summary>
    /// <summary>"Translation credits" opened by the player (folded by default, Advisor + Legal 12.12).</summary>
    private bool _creditsOpen;

    public void ResetForModlist()
    {
        // an install is running: keep its page, its progress bar and its log — the player only looked elsewhere
        if (_busy) { ApplyTexts(); return; }
        FolderBox.Text = _main.Settings.InstallDir(Ml);
        SideScroll.ScrollToTop(); // 12.12 live test: another modlist page opened scrolled down, the folder card hidden
        ProgressPanel.Visibility = Visibility.Collapsed;
        _checks.Clear();
        ApplyTexts();
    }

    private void Back_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => _main.ShowLibraryGrid(); // Advisor 13.12: "‹ Library" leads to the Library

    public void OnShown()
    {
        ApplyTexts();
        if (!_busy) _ = RunChecksAsync();
    }

    /// <summary>"Repair" from the launch-problem window: verify the files right away.</summary>
    public void StartRepair()
    {
        ApplyTexts();
        if (!_busy) _ = VerifyAsync();
    }

    private bool Updating => Installed && _main.Settings.NeedsUpdate(Ml);

    private void ApplyTexts()
    {
        BackLink.Text = "‹ " + Loc.T("lib.title"); // as on the modlist page
        // iOS style (Advisor 11.12): we install the modlist, not the game — the title is "<Modlist>: installation" (ApplyMode),
        // the line under it "Modlist for <game> · version 0.1.3" in the link colour
        var tag = Ml.Tag.ToString();
        var game = tag.IndexOf(" · ", StringComparison.Ordinal) is var gi && gi > 0 ? tag[..gi] : Ml.Game;
        SetupTag.Text = Loc.F("setup.tag", game) + (Ml.Version.Length > 0 ? (Loc.Lang == "en" ? " · version " : " · версия ") + Ml.Version : "");
        Subtitle.Text = Ml.GameLoaders.Count == 0 ? Loc.T("setup.subtitle.none")
            : Loc.F("setup.subtitle", Loc.Count(Ml.GameLoaders.Count, "служебный файл", "служебных файла", "служебных файлов", "small service file", "small service files"));
        CheckTitle.Text = Loc.T("setup.check").ToUpperInvariant();
        RecheckButton.Content = Loc.T("setup.recheck");
        GameFolderButton.Content = Loc.T("setup.gamefolder");
        FolderLabel.Text = Loc.T("setup.folder").ToUpperInvariant();
        NotStartedText.Text = Loc.T("setup.notstarted");
        BrowseButton.Content = Loc.T("setup.browse");
        ShowDownloads();
        // 12.12 (Neon in two tiles): the folder box follows the shown modlist like the line above, so it never keeps
        // another modlist's folder (leaving the box would save that folder for this modlist: the 2.51 beta over Neon 2.5)
        if (!_busy && !FolderBox.IsKeyboardFocusWithin) FolderBox.Text = _main.Settings.InstallDir(Ml);
        NexusButton.Content = Loc.T("setup.nexus.login");
        CancelButton.Content = Loc.T("setup.cancel");
        ContinueHint.Text = Loc.T("inst.continue");
        InstalledText.Text = Loc.T("setup.installed");
        ReinstallButton.Content = Loc.T("setup.reinstall");
        ApplyMode();
    }

    /// <summary>Not installed: big INSTALL. Installed: big VERIFY FILES + small Reinstall.</summary>
    private void ApplyMode()
    {
        var installed = Installed;
        var updating = Updating;
        var found = Found;
        // 0.1.27: an install this launcher started and that stopped — one CONTINUE button, no "someone else's modlist"
        var resume = !installed && !updating && !found && _main.Settings.Interrupted(Ml);
        InstallButton.Content = updating ? Loc.F("setup.update", Ml.Version) : installed ? Loc.T("setup.verify")
            : found ? Loc.T("setup.found.use") : resume ? Loc.T("setup.resume") : Loc.T("setup.install");
        InstalledNote.Visibility = installed || found || resume ? Visibility.Visible : Visibility.Collapsed;
        InstalledText.Text = updating
            // a Nexus-list modlist updates in place (InstallAsync drops the new folder for it); the others go into a new folder
            ? Mo2Profile.IsNexusList(Ml)
                ? Loc.F("setup.update.note.inplace", Ml.Version, _main.Settings.InstallDir(Ml), _main.Settings.InstalledVersion(Ml) ?? "")
                : Loc.F("setup.update.note", Ml.Version, _main.Settings.UpdateDir(Ml), _main.Settings.InstalledVersion(Ml) ?? "")
            : found ? Loc.F("setup.found", _main.Settings.InstallDir(Ml))
            : resume ? Loc.F("setup.resume.note", _main.Settings.InstallDir(Ml))
            : Loc.T("setup.installed");
        InstalledText.TextWrapping = TextWrapping.Wrap;
        // 0.1.27 (Copywriter + Legal 04.12): next to "updates in place" the line about the modlist's own folder reads as
        // a contradiction, and an update changes nothing in the game folder: not shown then
        Subtitle.Visibility = updating && Mo2Profile.IsNexusList(Ml) ? Visibility.Collapsed : Visibility.Visible;
        ReinstallButton.Content = updating ? Loc.T("setup.verify.small") : found ? Loc.T("setup.found.reinstall") : Loc.T("setup.reinstall");
        ReinstallButton.Visibility = (installed || found) && !_busy ? Visibility.Visible : Visibility.Collapsed;
        // installed (and not updating): PLAY is the main action here too; verify becomes a secondary button
        var canPlay = installed && !updating;
        PlayButton.Content = Loc.T("home.play");
        PlayButton.Visibility = canPlay && !_busy ? Visibility.Visible : Visibility.Collapsed;
        // iOS style (mockup 8): one main button with the glow (41, radius 13); the second ones 36, radius 12
        InstallButton.Style = (Style)FindResource(canPlay ? "SecondaryButton" : "MainButton");
        InstallButton.Height = canPlay ? 36 : 41;
        InstallButton.FontSize = canPlay ? 13 : 14.5;
        InstallButton.Margin = new Thickness(0, canPlay ? 8 : 15, 0, 0);
        Glass.SetRadius(InstallButton, canPlay ? 12 : 13);
        // Advisor 11.12: "<Modlist>: installation" before the install, "<Modlist>: check" once it is on the PC
        var name = Ml.Title == Ml.Title.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Ml.Title.ToLowerInvariant()) : Ml.Title;
        PageTitle.Text = Loc.F(canPlay ? "setup.title.check" : "setup.title.install", name);
        SetupTags.Content = HomeView.VariantTags(Ml, 12); // Main 12.12: the variant and "Beta" seen on every screen of the modlist
        SetupTags.Visibility = ((StackPanel)SetupTags.Content).Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // nothing started yet: say so in big letters (a new player after "Install" on the modlist page)
        NotStartedText.Visibility = !installed && !updating && !found && !resume && !_busy && ProgressPanel.Visibility != Visibility.Visible
            ? Visibility.Visible : Visibility.Collapsed;
        var noErrors = _checks.Count > 0 && _checks.All(c => c.State != CheckState.Error);
        InstallButton.IsEnabled = !_busy && Ml.IsReleased && noErrors;
        ReinstallButton.IsEnabled = InstallButton.IsEnabled;
        // already logged in to Nexus (the check list says so): no "Log in" button; when the check list shows the Nexus row with its
        // own "Log in to Nexus" button (mockup 8б), not twice
        NexusButton.Visibility = WabbajackService.IsNexusLoggedIn || _checks.Any(IsNexusRow) ? Visibility.Collapsed : Visibility.Visible;
        // games the launcher finds itself (Starfield outside Steam): the player can show the game folder
        GameFolderButton.Visibility = Mo2Profile.IsNexusList(Ml) && !_busy ? Visibility.Visible : Visibility.Collapsed;
        RenderComposition();
    }

    // ---------- Modlist composition: language and 18+ add-on ----------

    /// <summary>Language picked on this page but not applied yet (installed modlist only).</summary>
    private string? _pendingLang;

    /// <summary>Language the installed modlist has right now: the Russian pack on = "ru".</summary>
    private string AppliedLang(AddonFile ru) => AddonService.Prefs(_main.Settings, ru).On ? "ru" : "en";

    /// <summary>Under "Modlist variant": which game was found and why this variant is picked.</summary>
    private string VariantHint()
    {
        var have = Variants.FoundVersion(Ml);
        if (string.IsNullOrEmpty(have)) return Loc.T(have == null ? "variant.hint.pick" : "variant.hint.nogame");
        if (Variants.For(Ml, have) is not { } fit) return Loc.F("variant.hint.unknown", have);
        if (fit.Id != Ml.Id) return Loc.F("variant.hint.other", have, Variants.Label(fit));
        return Loc.F(Ml.Beta ? "variant.hint.beta" : "variant.hint.fit", have);
    }

    /// <summary>The player switches the variant: remembered for the tile, the page shows that variant (its own folder and packs).</summary>
    private void PickVariant(Modlist v)
    {
        if (_busy || v.Id == Ml.Id) return;
        Variants.Pick(_main.Settings, v);
        AppLog.Write($"variant picked: {v.Id}");
        _pendingLang = null;
        ResetForModlist();
        _ = RunChecksAsync();
    }

    private void RenderComposition()
    {
        var s = _main.Settings;
        var ru = ForThisVersion(Packs(() => Addons.Russian(Ml.Id)));
        var adult = ForThisVersion(Packs(() => Addons.Adult(Ml.Id)));
        var extras = Packs(() => Addons.Extras(Ml.Id).ToList()).Select(x => (x.Kind, Pack: ForThisVersion(x.Pack))).Where(x => x.Pack != null).ToList();
        CompositionPanel.Children.Clear();
        var installed = Installed && !Updating;
        var variants = Catalog.VariantsOf(Ml).Where(x => x.IsReleased).ToList();
        if (ru == null && adult == null && extras.Count == 0 && variants.Count < 2) { CompositionBox.Visibility = ApplyButton.Visibility = Visibility.Collapsed; return; }
        CompositionBox.Visibility = Visibility.Visible;

        CompositionPanel.Children.Add(new TextBlock
        {
            Text = Loc.T("comp.title").ToUpperInvariant(), Style = (Style)FindResource("GroupHead"),
            Margin = new Thickness(0, 0, 0, 10), // iOS style: the group head in capitals, as over the check list
        });

        // Funky 12.12 (Advisor): the modlist level first, right under "Install" (it was the last row, under the credits)
        var highPack = extras.FirstOrDefault(x => x.Kind == "high").Pack;
        var heavyPack = extras.FirstOrDefault(x => x.Kind == "heavy").Pack;
        if (heavyPack != null || highPack != null)
        {
            CompositionPanel.Children.Add(heavyPack != null ? (highPack != null ? GraphicsRow3(heavyPack, highPack) : GraphicsRow(heavyPack)) : GraphicsRow3(null, highPack!));
            if (variants.Count >= 2 || ru != null || adult != null) CompositionPanel.Children.Add(Separator());
        }

        if (variants.Count >= 2)
        {
            // Funky 12.12 (Neon in one tile): which variant this tile installs — picked by the game version, the player can change it
            var row = Row(Loc.T("variant.title"), VariantHint(), out var right, stacked: true);
            var seg = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var v in variants)
            {
                var b = Segment(Variants.Label(v), v.Id == Ml.Id, () => PickVariant(v));
                b.IsEnabled = !_busy;
                seg.Children.Add(b);
            }
            right.Child = new Border { Style = (Style)FindResource("SegmentHost"), Child = seg };
            CompositionPanel.Children.Add(row);
            if (ru != null || adult != null) CompositionPanel.Children.Add(Separator());
        }

        if (ru != null)
        {
            var lang = _pendingLang ?? (installed ? AppliedLang(ru) : s.LangOf(Ml.Id));
            var row = Row(Loc.T("comp.lang"), Loc.T(installed ? "comp.lang.hint.installed" : "comp.lang.hint") + (ru.AiTranslated ? " " + Loc.T("comp.lang.ai") : ""), out var right);
            var seg = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            seg.Children.Add(Segment(Loc.T("comp.lang.ru"), lang == "ru", () => PickLang("ru")));
            seg.Children.Add(Segment(Loc.T("comp.lang.en"), lang == "en", () => PickLang("en")));
            right.Child = new Border { Style = (Style)FindResource("SegmentHost"), Child = seg };
            CompositionPanel.Children.Add(row);
        }

        if (adult != null)
        {
            if (ru != null) CompositionPanel.Children.Add(Separator());
            var on = AddonService.Prefs(s, adult).On;
            // an update keeps 18+ if it is on now (installed with Prefs.On) — the tick shows that (the Fallout 4 chat, 01.12)
            var wanted = installed ? on : Updating ? on || s.AdultWanted.Contains(Ml.Id) : s.AdultWanted.Contains(Ml.Id);
            var row = Row(Loc.T("comp.adult"), Loc.T(installed && on ? "comp.adult.hint.on" : "comp.adult.hint"), out var right);
            var box = new CheckBox { IsChecked = wanted, VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_busy };
            box.Click += (_, _) => AdultClicked(adult, box.IsChecked == true);
            right.Child = box;
            CompositionPanel.Children.Add(row);
        }

        // a Russian voice-over we may only link to: a visible button for the Russian version (not hidden in the description)
        var showLang = ru == null ? "" : (_pendingLang ?? (installed ? AppliedLang(ru) : s.LangOf(Ml.Id)));
        // Funky 12.12 ("and only in the ru version"): the voice-over block only in the Russian launcher with the Russian modlist
        if (Ml.VoiceFile != null && Ml.VoiceLink.StartsWith("https://") && showLang == "ru" && Loc.Lang == "ru")
        {
            CompositionPanel.Children.Add(Separator());
            CompositionPanel.Children.Add(VoiceBlock(Ml.VoiceFile, installed));
        }
        else if (Ml.VoiceLink.StartsWith("https://") && showLang == "ru" && Loc.Lang == "ru")
        {
            CompositionPanel.Children.Add(Separator());
            var row = Row(Loc.T("comp.voice"), Loc.T("voice.dv.sub") + " " + Loc.T("voice.notours"), out var right);
            var b = new Button
            {
                Content = Loc.T("comp.voice.link"), Style = (Style)FindResource("SecondaryButton"),
                Height = 32, Padding = new Thickness(12, 0, 12, 0), FontSize = 13,
            };
            var url = Ml.VoiceLink;
            b.Click += (_, _) => PlayService.OpenUrl(url);
            right.Child = b;
            CompositionPanel.Children.Add(row);
        }

        // Russian names of items from the mods (made on this PC): what it is, who the authors are, and a rebuild button
        if (showLang == "ru" && TranslationService.Spec(Ml) is { } names)
        {
            CompositionPanel.Children.Add(Separator());
            var row = Row(Loc.T("trans.title"), Loc.T("trans.note") + (names.GameType == "starfield" ? " " + Loc.T("trans.note.starfield") : ""), out var right);
            var rebuild = new Button
            {
                Content = Loc.T("trans.rebuild"), Style = (Style)FindResource("SecondaryButton"),
                Height = 32, Padding = new Thickness(12, 0, 12, 0), FontSize = 13,
                IsEnabled = !_busy && installed && _pendingLang == null,
            };
            rebuild.Click += (_, _) => _ = RebuildNamesAsync();
            right.Child = rebuild;
            CompositionPanel.Children.Add(row);
            if (names.Credits.Count > 0)
            {
                // Advisor + Legal 12.12: the credits take several screens and hid the level picker: folded into one line,
                // the whole texts and links inside; "All mods belong to their authors" stays visible
                var inner = new StackPanel { Visibility = _creditsOpen ? Visibility.Visible : Visibility.Collapsed };
                var toggle = new TextBlock { FontSize = 12, Foreground = (Brush)FindResource("Cyan"), Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 6, 0, 0),
                    Text = Loc.T("trans.credits.toggle") + (_creditsOpen ? " ⌄" : " ›") };
                toggle.MouseLeftButtonUp += (_, _) =>
                {
                    _creditsOpen = !_creditsOpen;
                    inner.Visibility = _creditsOpen ? Visibility.Visible : Visibility.Collapsed;
                    toggle.Text = Loc.T("trans.credits.toggle") + (_creditsOpen ? " ⌄" : " ›");
                };
                CompositionPanel.Children.Add(toggle);
                foreach (var c in names.Credits)
                {
                    var line = new TextBlock { FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                    // Advisor 12.12: an installed modlist keeps the credits of its version (the snapshot), older ones had " — " in them
                    line.Inlines.Add(new System.Windows.Documents.Run(Loc.F("trans.credit", c.Mod.Replace(" — ", ", "), c.Author.Replace(" — ", ", "))));
                    if (c.Url.StartsWith("https://"))
                    {
                        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(c.Url)) { Foreground = (Brush)FindResource("Cyan") };
                        var url = c.Url;
                        link.Click += (_, _) => PlayService.OpenUrl(url);
                        line.Inlines.Add(link);
                    }
                    line.Inlines.Add(new System.Windows.Documents.Run("." + Loc.T("trans.credit.tail")));
                    inner.Children.Add(line);
                }
                CompositionPanel.Children.Add(new TextBlock { Text = Loc.T("trans.credits.general"), FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                CompositionPanel.Children.Add(inner);
            }
        }


        foreach (var (kind, pack) in extras)
        {
            if (kind is "high" or "heavy") continue; // the level row is drawn first (Standard / High / Ultra; the 2.51 beta: two)
            if (kind == "voice" && (Loc.Lang != "ru" || showLang != "ru")) continue; // Funky 12.12: the voice-over only in the Russian launcher with the Russian modlist
            CompositionPanel.Children.Add(Separator());
            var on = AddonService.Prefs(s, pack!).On;
            // space on disk: the archive plus what it unpacks to (about the same again), in GB as the cards write it
            var gb = Math.Max(1, (int)Math.Round(pack!.Mods.Sum(x => x.Archive.Size + x.Archives.Sum(p => p.Size)) * 2 / 1e9));
            var row = Row(Loc.T("comp." + kind), Loc.F(Loc.For("comp." + kind + ".hint", Ml.Id), gb), out var right);
            var box = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_busy };
            var p = pack;
            box.Click += (_, _) => _ = ExtraClickedAsync(p, box.IsChecked == true);
            right.Child = box;
            CompositionPanel.Children.Add(row);
            // 0.1.25 (promised to NGC404, 26.11): the author and his support page right under the pack
            foreach (var v in pack.Mods.Where(x => x.Author is { Length: > 0 } && x.Support is { } sup && sup.StartsWith("https://")))
            {
                var vline = new TextBlock { FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                vline.Inlines.Add(new System.Windows.Documents.Run(Loc.F(kind == "voice" ? "voice.credit" : "pack.credit", v.Author!)));
                var vurl = v.Support!;
                var vlink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(vurl.Replace("https://", ""))) { Foreground = (Brush)FindResource("Cyan") };
                vlink.Click += (_, _) => PlayService.OpenUrl(vurl);
                vline.Inlines.Add(vlink);
                CompositionPanel.Children.Add(vline);
                if (kind == "voice") // Legal 12.12: said next to the voice-over, not ours
                    CompositionPanel.Children.Add(new TextBlock { Text = Loc.T("voice.notours"), FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            }
        }

        // 0.1.22 (Funky 24.11): single mods on/off without MO2 — once the modlist is on disk
        if (installed && Mo2Profile.IsNexusList(Ml) && Addons.Order(Ml.Id) != null)
        {
            CompositionPanel.Children.Add(Separator());
            var changed = ModChoices.Of(s, Ml).Count;
            var row = Row(Loc.T("mods.row"), changed > 0 ? Loc.F("mods.row.hint.changed", changed) : Loc.T("mods.row.hint"), out var right);
            var open = new Button
            {
                Content = Loc.T("mods.open"), Style = (Style)FindResource("SecondaryButton"),
                Height = 34, Padding = new Thickness(14, 0, 14, 0), FontSize = 13, IsEnabled = !_busy,
            };
            open.Click += (_, _) => { if (ModsWindow.Show(_main, s, Ml)) RenderComposition(); };
            right.Child = open;
            CompositionPanel.Children.Add(row);
        }

        var pending = installed && ru != null && _pendingLang != null && _pendingLang != AppliedLang(ru);
        ApplyButton.Content = Loc.T("comp.apply");
        ApplyButton.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
        ApplyButton.IsEnabled = !_busy;
    }

    /// <summary>
    /// A pack is made for one modlist version (its mod order and anchors): it is offered only when the catalog's
    /// version — the one installed or about to be installed — matches. Older installs keep what they had.
    /// </summary>
    private AddonFile? ForThisVersion(AddonFile? a)
    {
        if (a == null) return null;
        // 01.12 (the Fallout 4 chat): an update installs the catalog's version — its packs are compared with that version,
        // not the installed one (else RU / High / Ultra / 18+ vanished from an update 0.1.2 → 0.1.3)
        var v = Updating ? Ml.Version : Installed ? _main.Settings.InstalledVersion(Ml) ?? Ml.Version : Ml.Version;
        return a.ForMainVersion.Length == 0 || a.ForMainVersion == v ? a : null;
    }

    /// <summary>A pack of this modlist: while an update is offered — the new version's (not the pinned copy of the installed one).</summary>
    private T Packs<T>(Func<T> get)
    {
        var prev = Addons.CurrentFor;
        Addons.CurrentFor = Updating ? Ml.Id : prev;
        try { return get(); } finally { Addons.CurrentFor = prev; }
    }

    /// <summary>Funky 12.12 (0.1.30), Legal 12.12: DreamVoice. The authors' page opens in the player's own browser, the player
    /// downloads the voice-over there and gives the launcher the file; the launcher checks it and puts it in as their own mod.</summary>
    private FrameworkElement VoiceBlock(VoiceFile v, bool installed)
    {
        var s = _main.Settings;
        var ours = VoiceImport.Ours(Ml);
        var foreign = ours == null && installed ? VoiceImport.Foreign(s, Ml) : null;
        var row = Row(Loc.T("comp.voice"), Loc.T("voice.dv.sub"), out var right, stacked: ours == null && foreign == null);
        var box = new StackPanel();
        // Main 12.12 (the Cyberpunk chat): without the game's own Russian voice pack the game drops the voice-over back to English
        var noBase = VoiceImport.GameFileMissing(Ml);
        // Funky 13.12 (heard it himself): Phantom Liberty speaks Russian without the game's pack too, so a calm note, not a stop
        TextBlock BaseLine() => new() { Text = Loc.T("voice.dv.base"), FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
        if (ours != null)
        {
            // put in by the launcher: a switch, like the other packs
            var check = new CheckBox { IsChecked = ours.On, VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_busy && installed };
            check.Click += (_, _) => VoiceSwitch(check.IsChecked == true);
            right.Child = check;
            var wrap = new StackPanel();
            wrap.Children.Add(row);
            wrap.Children.Add(new TextBlock { Text = Loc.T(ours.On ? "voice.state.on" : "voice.state.off"), FontSize = 12, Foreground = (Brush)FindResource(ours.On ? "BadgeInstalled" : "Muted"), Margin = new Thickness(0, 2, 0, 0) });
            wrap.Children.Add(new TextBlock { Text = Loc.T("voice.dv.after"), FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            if (noBase && ours.On) wrap.Children.Add(BaseLine());
            return wrap;
        }
        if (foreign != null)
        {
            // put in by hand (Mod Organizer): said so, nothing second is offered
            right.Child = new TextBlock { Text = Loc.T("voice.done"), FontSize = 12, Foreground = (Brush)FindResource("BadgeInstalled"), VerticalAlignment = VerticalAlignment.Center };
            if (!noBase) return row;
            var fw = new StackPanel();
            fw.Children.Add(row);
            fw.Children.Add(BaseLine());
            return fw;
        }
        foreach (var k in noBase ? new[] { "voice.notours", "voice.dv.step1", "voice.dv.step2", "voice.dv.step3", "voice.dv.after", "voice.dv.base" } : new[] { "voice.notours", "voice.dv.step1", "voice.dv.step2", "voice.dv.step3", "voice.dv.after" })
            box.Children.Add(new TextBlock { Text = Loc.T(k), FontSize = 12, Foreground = (Brush)FindResource(k.EndsWith("after") || k.EndsWith("notours") ? "Muted" : "Text2"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var page = new Button { Content = Loc.T("comp.voice.link"), Style = (Style)FindResource("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), FontSize = 13, Margin = new Thickness(0, 0, 8, 0) };
        var url = Ml.VoiceLink;
        page.Click += (_, _) => PlayService.OpenUrl(url); // the player's own browser (Legal 12.12: not a launcher window)
        var have = new Button { Content = Loc.T("voice.have"), Style = (Style)FindResource("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), FontSize = 13, IsEnabled = !_busy && installed };
        have.Click += (_, _) => _ = VoiceImportAsync(v);
        buttons.Children.Add(page);
        buttons.Children.Add(have);
        box.Children.Add(buttons);
        right.Child = box;
        return row;
    }

    private async Task VoiceImportAsync(VoiceFile v)
    {
        var s = _main.Settings;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.T("voice.pick.dv"),
            // the archive or the voice-over file itself; a .torrent is not offered
            Filter = Loc.T("voice.pick.filter") + "|*.zip;*.7z;*.rar;*" + System.IO.Path.GetExtension(v.Name),
        };
        if (dlg.ShowDialog(_main) != true) return;
        await VoiceImportFileAsync(v, dlg.FileName);
    }

    private async Task VoiceImportFileAsync(VoiceFile v, string file)
    {
        var s = _main.Settings;
        if (Mo2Blocks(() => VoiceImportFileAsync(v, file))) return;
        BeginBusy();
        ContinueHint.Text = ""; // the voice-over does not continue after a restart: that line is about the modlist install
        try
        {
            ProgressText.Text = Loc.T("voice.working");
            var r = await VoiceImport.ImportAsync(s, Ml, file, _cts!.Token);
            ProgressText.Text = r switch
            {
                VoiceImport.Result.Ok => Loc.T("voice.done"),
                VoiceImport.Result.Updated => Loc.T("voice.updated"),
                _ => Loc.F("voice.wrong", v.ArchiveName),
            };
        }
        catch (OperationCanceledException) { ProgressText.Text = Loc.T("inst.stopped"); }
        catch (Exception ex) { ProgressText.Text = Failure(ex.Message, ex.ToString()); }
        finally { await EndBusyAsync(); }
    }

    private Func<Task>? _retry;

    /// <summary>The MO2 of this modlist is open: say so with "Try again" that repeats the same step (the same picked file).</summary>
    private bool Mo2Blocks(Func<Task> again)
    {
        if (!AddonService.Mo2Running(_main.Settings, Ml)) { RetryButton.Visibility = Visibility.Collapsed; return false; }
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.Text = Loc.T("addon.err.mo2");
        ContinueHint.Text = "";
        _retry = again;
        RetryButton.Content = Loc.T("voice.retry");
        RetryButton.Visibility = Visibility.Visible;
        return true;
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        RetryButton.Visibility = Visibility.Collapsed;
        if (_retry is { } r) { _retry = null; await r(); }
    }

    private void VoiceSwitch(bool on)
    {
        var s = _main.Settings;
        if (Mo2Blocks(() => { VoiceSwitch(on); return Task.CompletedTask; })) { RenderComposition(); return; }
        try { VoiceImport.SetOn(s, Ml, on); }
        catch (Exception ex) { AppLog.Write("voice-over switch: " + ex.Message); }
        RenderComposition();
    }

    private Grid Row(string title, string hint, out Border right) => Row(title, hint, out right, false);

    /// <summary>stacked: the buttons go under the text on the full width (Funky 24.11: three buttons squeezed the text into a column).</summary>
    private Grid Row(string title, string hint, out Border right, bool stacked)
    {
        if (stacked)
        {
            var sg = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            sg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new StackPanel();
            top.Children.Add(new TextBlock { Text = title, FontSize = 13, TextWrapping = TextWrapping.Wrap });
            top.Children.Add(new TextBlock { Text = hint, FontSize = 11, FontWeight = FontWeights.Light, LineHeight = 15.5, Foreground = (Brush)FindResource("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            sg.Children.Add(top);
            right = new Border { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            Grid.SetRow(right, 1);
            sg.Children.Add(right);
            return sg;
        }
        var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        left.Children.Add(new TextBlock { Text = title, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        left.Children.Add(new TextBlock { Text = hint, FontSize = 11, FontWeight = FontWeights.Light, LineHeight = 15.5, Foreground = (Brush)FindResource("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        g.Children.Add(left);
        right = new Border { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(right, 1);
        g.Children.Add(right);
        return g;
    }

    private Border Separator() => new() { Height = 1, Background = (Brush)FindResource("Line"), Margin = new Thickness(0, 12, 0, 12) };

    /// <summary>One half of the Русский / English switch — a real button (mouse-up on a plain Border was lost after the install).</summary>
    private Button Segment(string text, bool selected, Action click)
    {
        var b = new Button
        {
            Content = text, Style = (Style)FindResource(selected ? "SegmentActive" : "SegmentButton"), // style v5: a segment
            Height = 32, MinWidth = 80, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0),
            FontSize = 13, FontWeight = FontWeights.SemiBold, IsEnabled = !_busy, // Design 21.11: the selected (pink) one as bold as the other
        };
        b.Click += (_, _) => click();
        return b;
    }

    private void PickLang(string lang)
    {
        var ru = ForThisVersion(Packs(() => Addons.Russian(Ml.Id)));
        if (Installed && !Updating && ru != null) _pendingLang = lang == AppliedLang(ru) ? null : lang;
        else { _main.Settings.ModlistLang[Ml.Id] = lang; _main.Settings.Save(); }
        RenderComposition();
    }

    private void AdultClicked(AddonFile adult, bool want)
    {
        var s = _main.Settings;
        if (!(Installed && !Updating))
        {
            // before the install: remember the wish; age confirmation and levels come right after the install.
            // During an update an untick also switches the current 18+ off, so the update does not put it back.
            if (want) s.AdultWanted.Add(Ml.Id); else { s.AdultWanted.Remove(Ml.Id); if (Updating) AddonService.Prefs(s, adult).On = false; }
            s.Save();
            RenderComposition();
            return;
        }
        // 0.1.21: switching 18+ off on a started game — saves made with it may lose the character's head (Fallout 4 chat, 24.11)
        if (!want && AddonService.Prefs(s, adult).On
            && Views.Dialog.Show(_main, Loc.T("adult.off.saves"), Ml.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            RenderComposition();
            return;
        }
        // installed: the add-on window asks for the age, levels and installs / switches it off
        new AddonWindow(s, Ml, adult) { Owner = _main }.ShowDialog();
        RenderComposition();
    }

    /// <summary>Video memory, read once in the background (WMI can take a second); null = not known yet.</summary>
    private static double? _vramGb;
    private static bool _vramAsked;

    /// <summary>
    /// 0.1.19 "Full graphics / Light" (Funky 21.11: "a light version — a switch with a recommendation"). Light = the
    /// modlist's heavy pack is off. With 8 GB of video memory or less the light version is recommended — a line and the
    /// option marked; the choice stays the player's and nothing is switched by itself.
    /// </summary>
    private Grid GraphicsRow(AddonFile heavy)
    {
        var s = _main.Settings;
        var full = AddonService.Prefs(s, heavy).On;
        var gb = Math.Max(1, (int)Math.Round(heavy.Mods.Sum(x => x.Archive.Size + x.Archives.Sum(p => p.Size)) * 2 / 1e9));
        if (!_vramAsked)
        {
            _vramAsked = true;
            _ = Task.Run(PcCheck.VramGb).ContinueWith(t => Dispatcher.BeginInvoke(() => { _vramGb = t.Result; RenderComposition(); }),
                TaskContinuationOptions.OnlyOnRanToCompletion);
        }
        var recommendLight = _vramGb is > 0 and <= 8.5; // 8 GB cards report a little over 8
        // Design mock-up state 1: before the install, with ≤ 8 GB and no choice of the player yet, Lightweight is picked in
        // advance (an installed modlist never changes by itself)
        if (recommendLight && full && !(Installed && !Updating) && !s.GraphicsChosen.Contains(Ml.Id))
        {
            AddonService.Prefs(s, heavy).On = full = false;
            s.Save();
        }
        // Design mock-up 21.11: a row under the language; the selected option's hint; with ≤ 8 GB a cyan line and the
        // "RECOMMENDED" badge on the light option (plus a cyan frame while it is not selected)
        var row = Row(Loc.T("gfx.title"), Loc.T(full ? "gfx.full.hint" : "gfx.light.hint"), out var right);
        if (recommendLight && row.Children[0] is StackPanel left)
            left.Children.Add(new TextBlock { Text = Loc.F("gfx.recommend", Math.Round(_vramGb!.Value)), FontSize = 12, Foreground = (Brush)FindResource("Cyan"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        var seg = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        seg.Children.Add(Segment(Loc.T("gfx.full"), full, () => { if (!full) _ = GraphicsPickedAsync(heavy, true, gb); }));
        var lite = Segment(Loc.T("gfx.light"), !full, () => { if (full) _ = GraphicsPickedAsync(heavy, false, gb); });
        if (recommendLight && full) { lite.BorderBrush = (Brush)FindResource("Cyan"); lite.BorderThickness = new Thickness(1.5); }
        if (recommendLight)
        {
            var holder = new Grid();
            holder.Children.Add(lite);
            holder.Children.Add(new Border
            {
                Background = (Brush)FindResource("Cyan"), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -10, 0, 0),
                IsHitTestVisible = false,
                Child = new TextBlock { Text = Loc.T("gfx.badge"), FontSize = 9, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("Bg") },
            });
            seg.Children.Add(holder);
        }
        else seg.Children.Add(lite);
        right.Child = new Border { Style = (Style)FindResource("SegmentHost"), Child = seg };
        return row;
    }

    /// <summary>Installed: asks first (light: the heavy mods go off, files stay; full: they come back, downloaded if missing).</summary>
    private async Task GraphicsPickedAsync(AddonFile heavy, bool full, int gb)
    {
        if (Installed && !Updating && Views.Dialog.Show(_main, full ? Loc.F("gfx.switch.full", gb) : Loc.T("gfx.switch.light"),
                Loc.T("gfx.title"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) != MessageBoxResult.Yes) return;
        _main.Settings.GraphicsChosen.Add(Ml.Id); // the player's own choice: no more picking in advance
        await ExtraClickedAsync(heavy, full);
        if (ProgressText.Text == Loc.T("comp.extra.on") || ProgressText.Text == Loc.T("comp.extra.off"))
            ProgressText.Text = Loc.T(full ? "gfx.done.full" : "gfx.done.light");
    }

    /// <summary>
    /// 0.1.21 (Funky 24.11 via the Cyberpunk chat): three versions — Standard / High / Ultra, Ultra by default.
    /// Ultra = heavy and high on; High = heavy off, high on; Standard = both off. With little video memory a version is
    /// recommended (≤ 6.5 GB Standard, ≤ 8.5 GB High; thresholds to be confirmed by the game chats' measurements).
    /// </summary>
    private Grid GraphicsRow3(AddonFile? heavy, AddonFile high)
    {
        var s = _main.Settings;
        var levels = heavy != null ? 3 : 2; // no heavy pack (Neon 2.51 beta, Funky 12.12): Standard and High only
        var level = heavy != null && AddonService.Prefs(s, heavy).On ? 2 : AddonService.Prefs(s, high).On ? 1 : 0;
        if (!_hwAsked)
        {
            _hwAsked = true;
            var dir = s.InstallDir(Ml);
            _ = Task.Run(() => PcCheck.Read(dir)).ContinueWith(t => Dispatcher.BeginInvoke(() => { _hw = t.Result; RenderComposition(); }),
                TaskContinuationOptions.OnlyOnRanToCompletion);
        }
        // Funky 24.11: not by the video card alone — the weakest part of the PC decides (video memory, RAM, processor, HDD)
        var (recommend, reason) = Recommend(_hw);
        if (recommend is { } r && level > r && !(Installed && !Updating) && !s.GraphicsChosen.Contains(Ml.Id))
        {
            if (heavy != null) AddonService.Prefs(s, heavy).On = r >= 2;
            AddonService.Prefs(s, high).On = r >= 1;
            s.Save();
            level = r;
        }
        string[] keys = { "gfx3.standard", "gfx3.high", "gfx3.ultra" };
        var row = Row(Loc.T("gfx3.title"), Loc.T("gfx3.load") + " " + Loc.T(keys[level] + ".hint"), out var right, stacked: true);
        if (recommend != null && recommend.Value < levels && row.Children[0] is StackPanel left)
            left.Children.Add(new TextBlock { Text = Loc.F("gfx3.recommend", reason, Loc.T(keys[recommend.Value])), FontSize = 12, Foreground = (Brush)FindResource("Cyan"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        var seg = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < levels; i++)
        {
            var target = i;
            var b = Segment(Loc.T(keys[i]), level == i, () => { if (level != target) _ = GraphicsPicked3Async(heavy, high, target, keys[target]); });
            if (recommend == i && level != i) { b.BorderBrush = (Brush)FindResource("Cyan"); b.BorderThickness = new Thickness(1.5); }
            seg.Children.Add(b);
        }
        right.Child = new Border { Style = (Style)FindResource("SegmentHost"), Child = seg };
        return row;
    }

    private static HardwareInfo? _hw;
    private static bool _hwAsked;

    /// <summary>The suggested version (0 Standard, 1 High; null = Ultra is fine) and the weakest part that decided it.
    /// Thresholds are a first guess, to be tuned by the game chats' measurements.</summary>
    private static (int? Level, string Reason) Recommend(HardwareInfo? h)
    {
        if (h == null) return (null, "");
        var parts = new List<(int Level, string Why)>();
        if (h.VramGb > 0) parts.Add((h.VramGb <= 6.5 ? 0 : h.VramGb <= 8.5 ? 1 : 2, Loc.F("gfx3.why.vram", Math.Round(h.VramGb))));
        if (h.RamGb > 0) parts.Add((h.RamGb < 12 ? 0 : h.RamGb < 24 ? 1 : 2, Loc.F("gfx3.why.ram", Math.Round(h.RamGb))));
        if (h.Threads > 0) parts.Add((h.Threads < 8 ? 0 : h.Threads < 12 ? 1 : 2, Loc.F("gfx3.why.cpu", h.Threads)));
        if (h.Ssd == false) parts.Add((1, Loc.T("gfx3.why.hdd")));
        // 0.1.9 (support 025, 26.11): 16 GB of RAM together with an 8 GB card ran out of memory on the full modlist
        // (under 1.2 GB of RAM free, video memory full) — each alone says High, both at once: Standard
        if (h.RamGb is > 0 and < 24 && h.VramGb is > 0 and <= 8.5)
            parts.Add((0, Loc.F("gfx3.why.both", Math.Round(h.RamGb), Math.Round(h.VramGb))));
        if (parts.Count == 0) return (null, "");
        var worst = parts.OrderBy(p => p.Level).First();
        return worst.Level >= 2 ? (null, "") : (worst.Level, worst.Why);
    }

    private async Task GraphicsPicked3Async(AddonFile? heavy, AddonFile high, int level, string key)
    {
        if (Installed && !Updating && Views.Dialog.Show(_main, Loc.F("gfx3.switch", Loc.T(key)),
                Loc.T("gfx.title"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) != MessageBoxResult.Yes) return;
        _main.Settings.GraphicsChosen.Add(Ml.Id);
        // turn off first (nothing to download), then on
        if (heavy != null && level < 2 && AddonService.Prefs(_main.Settings, heavy).On) await ExtraClickedAsync(heavy, false);
        if (level < 1 && AddonService.Prefs(_main.Settings, high).On) await ExtraClickedAsync(high, false);
        if (level >= 1 && !AddonService.Prefs(_main.Settings, high).On) await ExtraClickedAsync(high, true);
        if (heavy != null && level >= 2 && !AddonService.Prefs(_main.Settings, heavy).On) await ExtraClickedAsync(heavy, true);
        ProgressText.Text = Loc.F("gfx3.done", Loc.T(key));
    }

    /// <summary>For --shots (the install guide video): a sample PC for the Standard / High / Ultra hint.</summary>
    internal static void ShotHardware(HardwareInfo h) { _hw = h; _hwAsked = true; }

    /// <summary>For --shots: the graphics row with a test pack and a 6 GB card (the light version recommended).</summary>
    internal Grid ShotGraphicsRow(AddonFile heavy, double vramGb, bool full)
    {
        _vramAsked = true;
        _vramGb = vramGb;
        var s = _main.Settings;
        AddonService.Prefs(s, heavy).On = full;
        var chosen = s.GraphicsChosen.Add(Ml.Id); // the state as drawn, without picking in advance
        try { return GraphicsRow(heavy); }
        finally { if (chosen) s.GraphicsChosen.Remove(Ml.Id); }
    }

    /// <summary>HD planets: before the install only the wish is kept; installed — download / switch on, or switch off.</summary>
    private async Task ExtraClickedAsync(AddonFile hd, bool want)
    {
        var s = _main.Settings;
        if (!(Installed && !Updating))
        {
            AddonService.Prefs(s, hd).On = want;
            s.Save();
            RenderComposition();
            return;
        }
        if (want && !DiskSpace.Confirm(_main, s, Ml, new[] { hd })) { RenderComposition(); return; }
        BeginBusy();
        try
        {
            if (!want) { AddonService.Disable(s, Ml, hd); ProgressText.Text = Loc.T("comp.extra.off"); }
            else
            {
                var progress = new Progress<string>(t => { ProgressText.Text = Loc.T("comp.extra.working"); LogLine.Text = t; });
                var r = await AddonService.InstallAsync(s, Ml, hd, level2: false, progress, _cts!.Token);
                if (r.NeedManual.Count > 0)
                {
                    new ManualDownloadWindow(r.NeedManual, s.DownloadsDir(Ml)) { Owner = _main }.ShowDialog();
                    if (r.NeedManual.Any(i => i.Done)) r = await AddonService.InstallAsync(s, Ml, hd, level2: false, progress, _cts!.Token);
                }
                ProgressText.Text = r.Errors.Count > 0 ? Failure(Loc.F("addon.errors", string.Join(Environment.NewLine, r.Errors)), string.Join(Environment.NewLine, r.Errors.Take(8)))
                    : r.NeedManual.Any(i => !i.Done) ? Loc.F("comp.lang.notdownloaded", r.NeedManual.Count(i => !i.Done))
                    : Loc.T("comp.extra.on");
            }
        }
        catch (OperationCanceledException) { ProgressText.Text = Loc.T("inst.stopped"); }
        catch (Exception ex) { ProgressText.Text = Failure(ex.Message, NetErrors.Describe(ex)); }
        finally { await EndBusyAsync(); }
    }

    /// <summary>The "Rebuild the Russian names" button: the helper runs again (new mods, a new dictionary, a failed first try).</summary>
    private async Task RebuildNamesAsync()
    {
        var s = _main.Settings;
        BeginBusy();
        try
        {
            ProgressText.Text = Loc.T("trans.building");
            var progress = new Progress<string>(t => LogLine.Text = t);
            var r = await TranslationService.BuildAsync(s, Ml, progress, _cts!.Token);
            ProgressText.Text = r.Skipped ? Loc.T("trans.skipped")
                : r.Error != null ? Loc.F("trans.failed", r.Error)
                : Loc.F("trans.done", r.Made);
        }
        catch (OperationCanceledException) { ProgressText.Text = Loc.T("inst.stopped"); }
        catch (Exception ex) { ProgressText.Text = ex.Message; }
        finally { await EndBusyAsync(); }
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var ru = ForThisVersion(Packs(() => Addons.Russian(Ml.Id)));
        if (ru == null || _pendingLang == null) return;
        var lang = _pendingLang;
        if (lang == "ru" && !DiskSpace.Confirm(_main, _main.Settings, Ml, new[] { ru })) return;
        BeginBusy();
        try
        {
            ProgressText.Text = await ApplyLanguageAsync(ru, lang);
            _main.Settings.ModlistLang[Ml.Id] = lang;
            _main.Settings.Save();
            _pendingLang = null;
        }
        catch (Exception ex) { ProgressText.Text = ex.Message; }
        finally { await EndBusyAsync(); }
    }

    /// <summary>"ru": installs (or switches back on) the Russian pack; "en": switches it off. Returns the text to show.</summary>
    private async Task<string> ApplyLanguageAsync(AddonFile ru, string lang)
    {
        var s = _main.Settings;
        if (lang == "en")
        {
            AddonService.Disable(s, Ml, ru);
            return Loc.T("comp.lang.done.en");
        }
        var progress = new Progress<string>(t => { ProgressText.Text = Loc.T("comp.lang.working"); LogLine.Text = t; });
        var r = await AddonService.InstallAsync(s, Ml, ru, level2: false, progress, CancellationToken.None);
        if (r.NeedManual.Count > 0)
        {
            var win = new ManualDownloadWindow(r.NeedManual, s.DownloadsDir(Ml)) { Owner = _main };
            win.ShowDialog();
            if (r.NeedManual.Any(i => i.Done)) r = await AddonService.InstallAsync(s, Ml, ru, level2: false, progress, CancellationToken.None);
        }
        var lines = new List<string> { Loc.F("comp.lang.done.ru", Loc.Translations(r.Installed)) };
        if (r.NeedManual.Count > 0) lines.Add(Loc.F("comp.lang.notdownloaded", r.NeedManual.Count));
        if (r.Errors.Count > 0) lines.Add(Loc.F("addon.errors", string.Join("\n", r.Errors)));
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Right after a successful install or update (Wabbajack removes everything that is not in the modlist):
    /// puts the Russian pack on if Russian is chosen, and opens the 18+ window if the player asked for it.
    /// </summary>
    private async Task AfterInstallAsync()
    {
        var s = _main.Settings;
        var ru = ForThisVersion(Packs(() => Addons.Russian(Ml.Id)));
        if (ru != null)
        {
            var lang = s.LangOf(Ml.Id);
            if (Mo2Profile.IsNexusList(Ml))
                ProgressText.Text = await ApplyLanguageAsync(ru, lang); // mods of the other language stay on disk, switched off
            else
            {
                AddonService.Prefs(s, ru).On = false; // the install just removed the pack's mods
                if (lang == "ru") ProgressText.Text = await ApplyLanguageAsync(ru, "ru");
            }
        }
        // Neon Nights (Wabbajack install wipes extra mods): ticked optional packs go on top again — the Russian
        // voice-over only with the Russian version. Nexus-list modlists got theirs during the install itself.
        if (!Mo2Profile.IsNexusList(Ml))
            foreach (var (kind, pack) in Packs(() => Addons.Extras(Ml.Id).ToList()))
            {
                var p = ForThisVersion(pack);
                if (p == null || !AddonService.Prefs(s, p).On || (kind == "voice" && s.LangOf(Ml.Id) != "ru")) continue;
                var progress = new Progress<string>(t => { ProgressText.Text = Loc.T("comp.extra.working"); LogLine.Text = t; });
                var r = await AddonService.InstallAsync(s, Ml, p, level2: false, progress, CancellationToken.None);
                if (r.NeedManual.Count > 0)
                {
                    new ManualDownloadWindow(r.NeedManual, s.DownloadsDir(Ml)) { Owner = _main }.ShowDialog();
                    if (r.NeedManual.Any(i => i.Done)) await AddonService.InstallAsync(s, Ml, p, level2: false, progress, CancellationToken.None);
                }
            }
        var adult = ForThisVersion(Packs(() => Addons.Adult(Ml.Id)));
        if (adult != null && (s.AdultWanted.Contains(Ml.Id) || AddonService.Prefs(s, adult).On))
        {
            s.AdultWanted.Remove(Ml.Id);
            s.Save();
            new AddonWindow(s, Ml, adult) { Owner = _main }.ShowDialog();
        }
    }

    private async Task RunChecksAsync()
    {
        if (_checking || !Ml.IsReleased) return;
        var checkedId = Ml.Id;
        _checking = true;
        CheckList.Children.Clear();
        CheckList.Children.Add(new TextBlock { Text = Loc.T("check.running"), Foreground = (Brush)FindResource("Muted") });
        InstallButton.IsEnabled = ReinstallButton.IsEnabled = false;
        try
        {
            _checks = await SystemCheck.RunAllAsync(_main.Settings, Ml, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _checks = new List<CheckItem> { new(CheckState.Error, ex.Message) };
        }
        finally
        {
            _checking = false;
        }
        if (_checkAgain) { _checkAgain = false; _ = RunChecksAsync(); return; }
        // Neon in one tile: the check found the game, and the tile now stands for the other variant (2.51 → the beta)
        if (!_busy && Ml.Id != checkedId) { ResetForModlist(); _ = RunChecksAsync(); return; }
        RenderChecks();
        ApplyMode();
        if (Variants.Has(Ml)) RenderComposition(); // the variant row says which game version was found
        _main.RefreshNexus();
    }

    /// <summary>The passed checks are open (the player pressed "Details").</summary>
    private bool _detailsOpen;

    /// <summary>
    /// iOS style (Design mockups 8 and 8б, Advisor 11.12): the summary counts only the checks — "All set" without numbers, or
    /// "Needs fixing: Nexus login, …" by name; the problems first and open, then "Details: 9 checks passed" with the green rows and
    /// the service lines folded under it, then the hints ("Found 2 copies", how the files download) open. A hint is not a check.
    /// </summary>
    private void RenderChecks()
    {
        CheckList.Children.Clear();
        var problems = _checks.Where(c => c.State == CheckState.Error).ToList();
        var passed = _checks.Where(c => c.State == CheckState.Ok).ToList();
        // a hint with words to read stays open; a one-line service note ("Wabbajack will be downloaded") goes under Details
        var hints = _checks.Where(c => c.State == CheckState.Warning && (!string.IsNullOrEmpty(c.Hint) || c.Copies != null || c.Admin != null)).ToList();
        var folded = passed.Concat(_checks.Where(c => c.State == CheckState.Warning && !hints.Contains(c))).ToList();

        CheckSummary.Visibility = _checks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var bad = problems.Count > 0;
        CheckSummary.Background = ThemeColors.Res(bad ? "CheckSummaryBadBg" : "CheckSummaryOkBg");
        CheckSummary.BorderBrush = ThemeColors.Res(bad ? "CheckSummaryBadEdge" : "CheckSummaryOkEdge");
        CheckSummaryText.Foreground = ThemeColors.Res(bad ? "CheckSummaryBadText" : "CheckSummaryOkText");
        CheckSummaryText.Text = bad
            ? "! " + Loc.F("check.needfix", string.Join(", ", problems.Select(c => c.Short ?? c.Title)))
            : "✓ " + Loc.T("check.allset");

        foreach (var c in problems) CheckList.Children.Add(CheckRow(c));
        if (folded.Count > 0)
        {
            var toggle = new Button
            {
                Style = (Style)FindResource("LinkButton"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 11, 0, 4),
                Content = _detailsOpen ? Loc.T("check.details.hide") + "  ▴"
                    : Loc.F("check.details", Loc.Count(passed.Count, "проверка пройдена", "проверки пройдены", "проверок пройдено", "check passed", "checks passed")) + "  ▾",
            };
            toggle.Click += (_, _) => { _detailsOpen = !_detailsOpen; RenderChecks(); };
            CheckList.Children.Add(toggle);
            if (_detailsOpen) foreach (var c in folded) CheckList.Children.Add(CheckRow(c));
        }
        foreach (var c in hints) CheckList.Children.Add(CheckRow(c));
    }

    private bool IsNexusRow(CheckItem c) => c.State == CheckState.Error && c.Title == Loc.T("check.nexus.no");

    private Border CheckRow(CheckItem c)
    {
        if (c.Tool != null || c.Admin != null || c.PickGame || c.Copies != null) return ToolRow(c);
        var error = c.State == CheckState.Error;
        var okState = c.State == CheckState.Ok;
        // a hint: a soft cyan plate, the title in the link colour (mockup 8, "Found 2 copies")
        if (!error && !okState && !string.IsNullOrEmpty(c.Hint)) return Plate(c.Title, c.Hint, null);
        // a row with a thin line under it: a green tick on green 16 %, a cyan "i", an orange "!" (a problem: mockup 8б)
        var icon = new Border
        {
            Width = 19, Height = 19, CornerRadius = new CornerRadius(9.5), Margin = new Thickness(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = ThemeColors.Res(error ? "IssueErrorIconBg" : okState ? "CheckIconOkBg" : "CheckIconInfoBg"),
            Child = new TextBlock
            {
                Text = c.State switch { CheckState.Ok => "✓", CheckState.Warning => "i", _ => "!" },
                FontWeight = FontWeights.Bold, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = error ? ThemeColors.Res("IssueRed") : okState ? (Brush)FindResource("Ok") : (Brush)FindResource("Link"),
            },
        };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = c.Title, FontSize = 12.5, FontWeight = error ? FontWeights.Normal : FontWeights.Light, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(c.Hint))
            texts.Children.Add(new TextBlock { Text = c.Hint, FontSize = 10.5, FontWeight = FontWeights.Light, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Secondary"), Margin = new Thickness(0, 2, 0, 0) });
        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        // the Nexus login: its button right in the row (mockup 8б)
        if (IsNexusRow(c))
        {
            var login = new Button { Content = Loc.T("check.nexus.btn"), Style = (Style)FindResource("QuietButton"), FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_busy };
            login.Click += Nexus_Click;
            DockPanel.SetDock(login, Dock.Right);
            row.Children.Add(login);
        }
        row.Children.Add(texts);
        return new Border
        {
            Padding = new Thickness(0, 9, 0, 9),
            BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = (Brush)FindResource("LineSoft"),
            Child = row,
        };
    }

    /// <summary>A hint plate (mockup 8): cyan 8 % with a 22 % edge, radius 12; the title in the link colour, the text, a button on the right.</summary>
    private Border Plate(string title, string? hint, FrameworkElement? buttons)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Link"), TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(hint))
            texts.Children.Add(new TextBlock { Text = hint, FontSize = 10.5, FontWeight = FontWeights.Light, LineHeight = 15.5, TextWrapping = TextWrapping.Wrap, Foreground = ThemeColors.Res("IssueHintText"), Margin = new Thickness(0, 3, 0, 0) });
        var row = new DockPanel();
        if (buttons != null) { DockPanel.SetDock(buttons, Dock.Right); row.Children.Add(buttons); }
        row.Children.Add(texts);
        return new Border
        {
            Background = ThemeColors.Res("IssueNoticeBg"), BorderBrush = ThemeColors.Res("IssueNoticeEdge"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(13, 11, 13, 11), Margin = new Thickness(0, 9, 0, 0), Child = row,
        };
    }

    /// <summary>0.1.16 (design): a missing required tool, the game not found, the admin flag, several copies — the row with its own
    /// buttons. iOS style: a problem as an orange "!" row (mockup 8б), a notice as a cyan plate (mockup 8).</summary>
    private Border ToolRow(CheckItem c)
    {
        // "several copies found" and the admin flag are notices, not problems
        var notice = c.State != CheckState.Error;
        Button Small(string text, RoutedEventHandler click)
        {
            var b = new Button { Content = text, Style = (Style)FindResource("QuietButton"), FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Right };
            b.Click += click;
            return b;
        }
        var buttons = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        if (c.PickGame)
            buttons.Children.Add(Small(Loc.T("check.game.pickbtn"), (_, _) => GameFolder_Click(this, new RoutedEventArgs())));
        else if (c.Copies is { } copies)
            buttons.Children.Add(Small(Loc.T("check.game.copies.btn"), (_, _) => { if (ChooseCopy(copies)) _ = RunChecksAsync(); }));
        else if (c.Admin is { } flag)
            buttons.Children.Add(Small(Loc.T("admin.flag.fix"), (_, _) =>
            {
                var err = AdminFlag.Remove(flag);
                Views.Dialog.Show(_main, err ?? Loc.T("admin.flag.done"), "Funky Launcher", MessageBoxButton.OK,
                    err == null ? MessageBoxImage.Information : MessageBoxImage.Warning);
                _ = RunChecksAsync();
            }));
        else
            buttons.Children.Add(Small(Loc.T("tool.howto"), (_, _) => { if (ToolHelpWindow.Show(_main, c.Tool!, Ml)) _ = RunChecksAsync(); }));
        // a notice: the cyan plate with its one button (the card head has "Check again")
        if (notice) return Plate(c.Title, c.Hint, buttons);
        buttons.Children.Add(Small(Loc.T("tool.recheck"), (_, _) => _ = RunChecksAsync()));
        // a problem: the orange "!" row with the hint and the buttons (mockup 8б)
        var icon = new Border
        {
            Width = 19, Height = 19, CornerRadius = new CornerRadius(9.5), Margin = new Thickness(0, 1, 11, 0), VerticalAlignment = VerticalAlignment.Top,
            Background = ThemeColors.Res("IssueErrorIconBg"),
            Child = new TextBlock { Text = "!", FontWeight = FontWeights.Bold, FontSize = 10, Foreground = ThemeColors.Res("IssueRed"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = c.Title, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(c.Hint))
            texts.Children.Add(new TextBlock { Text = c.Hint, FontSize = 10.5, FontWeight = FontWeights.Light, LineHeight = 15.5, TextWrapping = TextWrapping.Wrap, Foreground = ThemeColors.Res("IssueHintText"), Margin = new Thickness(0, 3, 0, 0) });
        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(icon);
        row.Children.Add(buttons);
        row.Children.Add(texts);
        return new Border
        {
            Padding = new Thickness(0, 10, 0, 4), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = (Brush)FindResource("LineSoft"), Child = row,
        };
    }

    /// <summary>For --shots: the "REDmod is not installed" row with test data (the PC itself may have REDmod).</summary>
    internal Border ShotToolRow(RequiredTool tool) =>
        ToolRow(new CheckItem(CheckState.Error, Loc.F("check.tool.no", tool.Name), SystemCheck.ToolHint(tool), tool));

    /// <summary>For --shots: the "Run as administrator" row with test data (the button does nothing here).</summary>
    internal Border ShotAdminRow(string exe, string gameExe) =>
        ToolRow(new CheckItem(CheckState.Warning, Loc.F("admin.flag.title", gameExe),
            Loc.T("admin.flag.hint") + "\n" + AdminFlag.Steps(new AdminFlag.Found(exe, true, false)), Admin: new AdminFlag.Found("", false, false)));

    private void Recheck_Click(object sender, RoutedEventArgs e) => _ = RunChecksAsync();

    private void GameFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.F("setup.gamefolder.title", Ml.Game, Ml.GameExe) };
        if (dlg.ShowDialog() != true) return;
        if (!GameFolders.Pick(Ml, dlg.FolderName))
        {
            // 0.1.19: the exe one or two folders deeper (a library folder, "Games") — take that folder by itself
            if (GameFolders.FindBelow(Ml, dlg.FolderName) is { } below && GameFolders.Pick(Ml, below))
                Views.Dialog.Show(_main, Loc.F("setup.gamefolder.below", Ml.GameExe, below), "Funky Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
            else
                Views.Dialog.Show(_main, Loc.F("setup.gamefolder.bad", Ml.GameExe) + GameFolders.Contents(dlg.FolderName), Loc.F("check.game.no", Ml.Game),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        _ = RunChecksAsync();
    }

    /// <summary>Several copies of the game: the player picks one (a button each: folder and version).</summary>
    private bool ChooseCopy(List<FoundGame> copies)
    {
        var win = new Window
        {
            Title = Loc.F("check.game.copies", copies.Count, Ml.Game), Owner = _main, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, MaxWidth = 720,
            Background = (Brush)FindResource("Bg"), Foreground = (Brush)FindResource("Text"),
        };
        var picked = false;
        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        root.Children.Add(new TextBlock { Text = Loc.F("check.game.copies.pick", Ml.Game), FontSize = 15, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        foreach (var g in copies)
        {
            var right = LaunchWatcher.SameGameVersion(g.Version, Ml.GameVersion);
            var b = new Button
            {
                Style = (Style)FindResource(right ? "PrimaryButton" : "SecondaryButton"), Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(14, 8, 14, 8), HorizontalContentAlignment = HorizontalAlignment.Left, Height = double.NaN,
                Content = new TextBlock { Text = $"{g.Dir}\n{Loc.F("check.game.copies.version", g.Version)}", TextWrapping = TextWrapping.Wrap },
            };
            var dir = g.Dir;
            b.Click += (_, _) => { picked = GameFolders.Pick(Ml, dir); win.Close(); };
            root.Children.Add(b);
        }
        win.Content = root;
        win.ShowDialog();
        return picked;
    }

    /// <summary>For --shots: the red "game not found" row (the PC itself may have the game).</summary>
    internal Border ShotGameMissingRow(Modlist ml) =>
        ToolRow(new CheckItem(CheckState.Error, Loc.F("check.game.no", ml.Game), Loc.F("check.game.pick", ml.GameExe), PickGame: true));

    /// <summary>For --shots: "Found 2 copies" with test folders.</summary>
    internal Border ShotCopiesRow(Modlist ml) =>
        ToolRow(new CheckItem(CheckState.Warning, Loc.F("check.game.copies", 2, ml.Game), Loc.F("check.game.copies.hint", @"D:\Games\Starfield", ml.GameVersion),
            Copies: new() { new FoundGame(@"D:\Games\Starfield", ml.GameVersion), new FoundGame(@"E:\Games\Starfield", "1.15.222") }));

    /// <summary>"Mod archives will be saved to: …"; Funky 12.12: when some are already there (the other variant's folder, an
    /// earlier try), how much is on the disk and how much is left to download.</summary>
    private void ShowDownloads()
    {
        var dir = _main.Settings.DownloadsDir(Ml);
        DownloadsText.Text = Loc.F("setup.downloads", dir);
        var ml = Ml; var s = _main.Settings;
        _ = Task.Run(() => Services.DiskSpace.Archives(s, ml)).ContinueWith(t =>
        {
            if (t.IsFaulted || ml.Id != Ml.Id) return;
            const double gb = 1024.0 * 1024 * 1024;
            var get = t.Result.Get;
            AppLog.Write($"archives {ml.Id}: on disk {t.Result.HaveCount} ({t.Result.Have} bytes), to download {get} bytes, {dir}");
            // 12.12 (Nova update): none of the needed archives on disk yet: still say how much will be downloaded
            if (t.Result.HaveCount == 0)
            {
                if (get > 0) DownloadsText.Text = Loc.F("setup.downloads.get", dir, (get >= gb ? (get / gb).ToString("0.#", Loc.Num) + (Loc.Lang == "en" ? " GB" : " ГБ")
                    : Math.Max(1, get / (1024 * 1024)).ToString(Loc.Num) + (Loc.Lang == "en" ? " MB" : " МБ")));
                return;
            }
            // Advisor 12.12: under 1 GB in MB; nothing left: its own line
            string Size(long bytes) => bytes >= gb ? (bytes / gb).ToString("0.#", Loc.Num) + (Loc.Lang == "en" ? " GB" : " ГБ")
                : Math.Max(1, bytes / (1024 * 1024)).ToString(Loc.Num) + (Loc.Lang == "en" ? " MB" : " МБ");
            DownloadsText.Text = Loc.F((s.SharedDownloads(ml) ? "setup.downloads.shared" : "setup.downloads.have") + (get <= 0 ? ".none" : ""), dir,
                Loc.Count(t.Result.HaveCount, "архив", "архива", "архивов", "archive", "archives"), Size(t.Result.Have), Size(get));
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void ApplyFolder(string dir)
    {
        _main.Settings.SetInstallDir(Ml, dir);
        FolderBox.Text = _main.Settings.InstallDir(Ml);
        ShowDownloads();
        _ = RunChecksAsync();
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("setup.folder") };
        if (dlg.ShowDialog() == true) ApplyFolder(dlg.FolderName);
    }

    private void FolderBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (FolderBox.Text.Trim() != _main.Settings.InstallDir(Ml)) ApplyFolder(FolderBox.Text);
    }

    private void Nexus_Click(object sender, RoutedEventArgs e)
    {
        if (!NexusLoginWindow.Ask(_main)) return;
        _main.NexusAsked();
        StartNexusLogin();
    }

    /// <summary>
    /// Nexus login happens in the Wabbajack app. A new player does not have it yet — download it first
    /// (otherwise the "login required" check would block INSTALL forever).
    /// </summary>
    public async void StartNexusLogin()
    {
        if (_busy) return;
        if (WabbajackService.FindGui() == null)
        {
            NexusButton.IsEnabled = InstallButton.IsEnabled = false;
            ProgressPanel.Visibility = Visibility.Visible;
            ProgressPercent.Text = "";
            ContinueHint.Text = ""; // "the install continues next time" is about installing, not this download
            try
            {
                var dl = new Progress<int>(p =>
                {
                    ProgressText.Text = Loc.F("inst.wj.download", p);
                    ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth * p / 100.0;
                });
                await WabbajackService.DownloadAsync(dl, CancellationToken.None);
            }
            catch (Exception ex)
            {
                ProgressText.Text = Failure(Loc.F("inst.failed", ex.Message), NetErrors.Describe(ex));
                NexusButton.IsEnabled = true;
                return;
            }
            NexusButton.IsEnabled = true;
        }
        ProgressText.Text = Loc.T("nexus.login.opening");
        PlayService.OpenWabbajackGui();
        _ = RunChecksAsync();
        WaitForNexusLogin();
    }

    private bool _waitingLogin;

    /// <summary>
    /// After "Log in to Nexus" the player logs in inside Wabbajack. The main window watches the login file and calls
    /// <see cref="NexusChanged"/> the moment it appears — INSTALL lights up by itself, no need to close Wabbajack or click anything.
    /// </summary>
    private void WaitForNexusLogin() => _waitingLogin = !WabbajackService.IsNexusLoggedIn;

    /// <summary>The Nexus login appeared or was removed (from any page): re-run the checks.</summary>
    public void NexusChanged(bool loggedIn)
    {
        if (loggedIn && _waitingLogin)
        {
            _waitingLogin = false;
            if (!_busy) ProgressText.Text = Loc.T("nexus.login.done");
        }
        if (!_busy) _ = RunChecksAsync();
    }

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        if (Updating) _ = InstallAsync(_main.Settings.UpdateDir(Ml));
        else if (Installed || Found) _ = VerifyAsync();
        else _ = InstallAsync();
    }

    private void Play_Click(object sender, RoutedEventArgs e) => _main.PlaySelected();

    private void Reinstall_Click(object sender, RoutedEventArgs e)
    {
        if (Updating) _ = VerifyAsync();
        else _ = InstallAsync();
    }

    private void BeginBusy()
    {
        _busyMl = _main.Selected;
        _busy = true;
        ContinueHint.Text = Loc.T("inst.continue");
        DoneTelegram.Visibility = Visibility.Collapsed;
        DetailsLink.Visibility = DetailsText.Visibility = Visibility.Collapsed;
        _cts = new CancellationTokenSource();
        RecheckButton.IsEnabled = BrowseButton.IsEnabled = FolderBox.IsEnabled = false;
        CancelButton.Visibility = Visibility.Visible;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressPercent.Text = "";
        ProgressFill.Width = 0;
        ProgressFill.Background = new LinearGradientBrush(ThemeColors.Pink, ThemeColors.Cyan, 0); // 0.1.22: the theme colours
        ApplyMode();
    }

    private async Task EndBusyAsync()
    {
        _busy = false;
        var finished = _busyMl;
        _busyMl = null;
        // the player chose another modlist meanwhile: the page now follows it (the finished one keeps its result)
        CancelButton.Visibility = Visibility.Collapsed;
        RecheckButton.IsEnabled = BrowseButton.IsEnabled = FolderBox.IsEnabled = true;
        if (finished != null && finished.Id != _main.Selected.Id) ResetForModlist();
        await RunChecksAsync();
    }

    private Progress<InstallProgress> MakeProgress() => new(p =>
    {
        if (p.Downloaded < 0) { if (!string.IsNullOrWhiteSpace(p.LogLine)) LogLine.Text = p.LogLine; return; } // text only, keep the bar
        ProgressText.Text = p.Total > 0 ? $"{p.Status} · {Loc.F("inst.downloaded", p.Downloaded, p.Total)}" : p.Status;
        var pct = p.Total > 0 ? Math.Min(100, p.Downloaded * 100 / p.Total) : 0;
        ProgressPercent.Text = p.Total > 0 ? pct + "%" : "";
        ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth * pct / 100.0;
        if (!string.IsNullOrWhiteSpace(p.LogLine)) LogLine.Text = p.LogLine;
    });

    private void DoneTelegram_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.TelegramRu); // shown in Russian only

    /// <summary>Shots (guides, 10.12): the progress panel as after a finished install ("Done!").</summary>
    internal void ShotDone()
    {
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.Text = Loc.T("inst.done");
        DoneTelegramText.Text = Loc.T("inst.done.telegram");
        DoneTelegram.Visibility = Loc.Lang == "en" || AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        Dispatcher.BeginInvoke(new Action(FillDone), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void FillDone()
    {
        ProgressPercent.Text = "100%";
        ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth;
        // done: no stale "unpacking…" line and no "you can close, it continues later" under a finished install
        LogLine.Text = "";
        ContinueHint.Text = "";
    }

    /// <param name="updateDir">Update: install the new version into this new folder and keep the current one for rollback.</param>
    /// <summary>
    /// 0.1.19: key game files missing — "Install anyway" / "Cancel" before installing (always allowed; remembered for
    /// this game folder and version). Everything is checked on this PC only.
    /// </summary>
    private async Task<bool> GameFilesOkAsync()
    {
        if (!GameFiles.Has(Ml)) return true;
        GameInfo? game = null;
        try { game = await SystemCheck.FindGameAsync(Ml, CancellationToken.None); } catch { }
        if (game == null) return true; // the install itself says the game is not found
        var r = await Task.Run(() => GameFiles.Check(Ml, game.Path));
        var key = $"{Ml.Id}|{game.Path}|{game.Version}";
        if (r.Missing.Count == 0 || _main.Settings.GameFilesAccepted.Contains(key)) return true;
        if (Views.Dialog.Show(_main, Loc.F("files.warn.text", Ml.GameVersion, GameFiles.Names(r.Missing), Ml.Game), Loc.T("files.warn.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Loc.T("files.warn.go"), Loc.T("files.warn.cancel")) != MessageBoxResult.Yes)
            return false;
        _main.Settings.GameFilesAccepted.Add(key);
        _main.Settings.Save();
        AppLog.Write($"game files: install anyway ({GameFiles.Names(r.Missing)} missing)");
        return true;
    }

    private async Task InstallAsync(string? updateDir = null)
    {
        if (!await GameFilesOkAsync()) return;
        // 0.1.23 (Funky 26.11): a simple path for everyone — non-Latin letters or spaces in the modlist folder break MO2
        // on some PCs, so a first install offers the same drive with a plain folder name (one click)
        if (!Installed && !SystemCheck.IsPlainPath(_main.Settings.InstallDir(Ml)))
        {
            var plain = SystemCheck.PlainSuggestion(_main.Settings.InstallDir(Ml), Ml);
            if (Dialog.Show(_main, Loc.F("plainpath.text", _main.Settings.InstallDir(Ml), plain), Loc.T("check.folder.chars"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes, Loc.T("plainpath.yes"), Loc.T("plainpath.no")) == MessageBoxResult.Yes)
            {
                _main.Settings.SetInstallDir(Ml, plain);
                FolderBox.Text = plain;
            }
        }
        if (!DiskSpace.Confirm(_main, _main.Settings, Ml, update: Installed)) return;
        BeginBusy();
        var firstInstall = !Installed; // an update of an installed modlist is not "the first install"
        if (firstInstall && Ml.Installer != "gta") _main.Settings.MarkStarted(Ml); // 0.1.27: a stop shows CONTINUE, not "someone else's"
        try
        {
            while (true)
            {
                var nexus = Mo2Profile.IsNexusList(Ml);
                if (nexus) updateDir = null; // a Nexus-list modlist updates in place: only changed mods are downloaded again
                var (outcome, code, manual) = nexus
                    ? await NexusInstallService.RunAsync(_main.Settings, Ml, MakeProgress(), _cts!.Token)
                    : await InstallService.RunAsync(_main.Settings, Ml, MakeProgress(), _cts!.Token, updateDir);
                if (outcome == InstallOutcome.NeedsManualDownloads && OpenManualDownloads())
                    continue; // everything was downloaded by hand — run the install again
                var s = _main.Settings;
                if (outcome == InstallOutcome.Success)
                {
                    if (updateDir != null)
                    {
                        // keep the old working version; the new one becomes current
                        s.Previous[Ml.Id] = new PreviousInstall { Dir = s.InstallDir(Ml), Version = s.InstalledVersion(Ml) ?? "" };
                        s.InstallDirs[Ml.Id] = updateDir;
                        FolderBox.Text = updateDir;
                    }
                    s.MarkInstalled(Ml, s.InstallDir(Ml), Ml.Version);
                }
                ProgressText.Text = outcome switch
                {
                    InstallOutcome.Success when updateDir != null => Loc.F("inst.update.done", Ml.Version),
                    InstallOutcome.Success => Loc.T("inst.done"),
                    InstallOutcome.NeedsManualDownloads => Loc.F("inst.manual", manual),
                    InstallOutcome.Cancelled => Loc.T("inst.stopped"),
                    _ when nexus && NexusInstallService.LastErrors.Count > 0 =>
                        Loc.F("addon.errors", string.Join(Environment.NewLine, NexusInstallService.LastErrors.Take(8))),
                    _ => Loc.F("inst.failed", code),
                };
                if (outcome == InstallOutcome.Failed) // 0.1.27: an SSL failure gets plain steps, the raw text goes under "More"
                    ProgressText.Text = Failure(ProgressText.Text, nexus ? string.Join(Environment.NewLine, NexusInstallService.LastErrors.Take(8))
                        : InstallService.LastNetError ?? $"Wabbajack exit code {code}");
                if (outcome == InstallOutcome.Success)
                {
                    FillDone();
                    DoneTelegramText.Text = Loc.T("inst.done.telegram");
                    DoneTelegram.Visibility = Loc.Lang == "en" || AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Russian channel: RU only; none in the Nexus version
                    try { await AfterInstallAsync(); }
                    catch (Exception ex) { ProgressText.Text += "\n" + ex.Message; }
                    if (firstInstall) SubscribeWindow.ShowOnce(_main, Ml.Id); // after a first install, not an update: RU once per modlist, EN once ever
                }
                break;
            }
        }
        catch (GameCheckException ex)
        {
            ProgressText.Text = ex.Message;
        }
        catch (Exception ex)
        {
            ProgressText.Text = Failure(Loc.F("inst.failed", ex.Message), NetErrors.Describe(ex));
        }
        finally
        {
            await EndBusyAsync();
        }
    }

    /// <summary>
    /// 0.1.27: an error for the progress line. A failed secure connection (SSL) shows plain steps and puts the technical
    /// text under "More"; every error goes into the launcher journal, so it is in the error report.
    /// </summary>
    private string Failure(string shown, string raw)
    {
        var text = NetErrors.Friendly(shown, raw, "install");
        var ssl = !ReferenceEquals(text, shown);
        DetailsText.Text = ssl ? raw : "";
        DetailsText.Visibility = Visibility.Collapsed;
        DetailsLinkText.Text = Loc.T("lib.more");
        DetailsLink.Visibility = ssl ? Visibility.Visible : Visibility.Collapsed;
        return text;
    }

    private void Details_Click(object sender, RoutedEventArgs e)
    {
        var open = DetailsText.Visibility != Visibility.Visible;
        DetailsText.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        DetailsLinkText.Text = open ? Loc.T("lib.less") : Loc.T("lib.more");
    }

    /// <summary>Shows the manual download window. True = every missing file is now downloaded.</summary>
    private bool OpenManualDownloads()
    {
        if (Mo2Profile.IsNexusList(Ml))
        {
            var list = NexusInstallService.LastManual;
            if (list.Count == 0) return false;
            var w = new ManualDownloadWindow(list, _main.Settings.DownloadsDir(Ml)) { Owner = _main };
            w.ShowDialog();
            return w.AllDone;
        }
        var file = _main.Settings.ResolveWabbajack(Ml);
        if (file == null) return false;
        var items = ManualQueue.Build(file, _main.Settings.DownloadsDir(Ml));
        if (items.Count == 0) return false;
        var win = new ManualDownloadWindow(items, _main.Settings.DownloadsDir(Ml)) { Owner = _main };
        win.ShowDialog();
        return win.AllDone;
    }

    private async Task VerifyAsync()
    {
        var adopting = Found; // a folder the launcher did not install: it becomes "installed" only if the check passes
        BeginBusy();
        try
        {
            bool ok; int problems, ignored = 0;
            if (Mo2Profile.IsNexusList(Ml))
            {
                var (good, missing) = await Task.Run(() => NexusInstallService.Verify(_main.Settings, Ml));
                ok = good; problems = missing.Count;
                if (!good) LogLine.Text = string.Join(", ", missing.Take(10));
            }
            else (ok, problems, ignored) = await InstallService.VerifyAsync(_main.Settings, Ml, MakeProgress(), _cts!.Token);
            if (ok && adopting) _main.Settings.MarkInstalled(Ml, _main.Settings.InstallDir(Ml), Ml.Version);
            ProgressText.Text = !ok ? Loc.F(adopting ? "inst.found.fail" : "inst.verify.fail", problems)
                : adopting ? Loc.T("inst.found.ok")
                : ignored > 0 ? Loc.F("inst.verify.ok.ignored", ignored)
                : Loc.T("inst.verify.ok");
            if (ok) FillDone();
        }
        catch (OperationCanceledException)
        {
            ProgressText.Text = Loc.T("inst.stopped");
        }
        catch (Exception ex)
        {
            ProgressText.Text = Failure(Loc.F("inst.failed", ex.Message), NetErrors.Describe(ex));
        }
        finally
        {
            await EndBusyAsync();
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();
}
