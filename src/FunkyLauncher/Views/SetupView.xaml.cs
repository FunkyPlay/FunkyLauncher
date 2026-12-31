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
    /// <summary>"Translation credits" opened by the player.</summary>
    private bool _creditsOpen;

    /// <summary>the modlist the page was last opened for (the variant switch after the game is found compares with it).</summary>
    internal string ShownId { get; private set; } = "";

    public void ResetForModlist()
    {
        // an install is running: keep its page, its progress bar and its log — the player only looked elsewhere
        if (_busy) { ApplyTexts(); return; }
        ShownId = Ml.Id;
        FolderBox.Text = _main.Settings.InstallDir(Ml);
        SideScroll.ScrollToTop(); // live test: another modlist page opened scrolled down, the folder card hidden
        ProgressPanel.Visibility = Visibility.Collapsed;
        _todo.Clear();
        _checks.Clear();
        ApplyTexts();
    }

    private void Back_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => _main.ShowLibraryGrid(); // "‹ Library" leads to the Library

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
        // iOS style: we install the modlist, not the game — the title is "<Modlist>: installation" (ApplyMode),
        // the line under it "Modlist for <game> · version 0.1.3" in the link colour
        var tag = Ml.Tag.ToString();
        var game = tag.IndexOf(" · ", StringComparison.Ordinal) is var gi && gi > 0 ? tag[..gi] : Ml.Game;
        _tagGame = game;
        ShowTag();
        Subtitle.Text = Ml.GameLoaders.Count == 0 ? Loc.T("setup.subtitle.none")
            : Loc.F("setup.subtitle", Loc.Count(Ml.GameLoaders.Count, "служебный файл", "служебных файла", "служебных файлов", "small service file", "small service files"));
        CheckTitle.Text = Loc.T("setup.check").ToUpperInvariant();
        RecheckButton.Content = Loc.T("setup.recheck");
        GameFolderButton.Content = Loc.T("setup.gamefolder");
        FolderLabel.Text = Loc.T("setup.folder").ToUpperInvariant();
        NotStartedText.Text = Loc.T("setup.notstarted");
        BrowseButton.Content = Loc.T("setup.browse");
        ShowDownloads();
        // (Neon in two tiles): the folder box follows the shown modlist like the line above, so it never keeps
        // another modlist's folder (leaving the box would save that folder for this modlist: the 2.51 beta over Neon 2.5)
        if (!_busy && !FolderBox.IsKeyboardFocusWithin) FolderBox.Text = _main.Settings.InstallDir(Ml);
        NexusButton.Content = Loc.T("setup.nexus.login");
        CancelButton.Content = Loc.T("setup.cancel");
        ContinueHint.Text = Loc.T("inst.continue");
        InstalledText.Text = Loc.T("setup.installed");
        ReinstallButton.Content = Loc.T("setup.reinstall");
        ApplyMode();
    }

    /// <summary>
    /// the name of the button that continues after a failed install, as ApplyMode will show it:
    /// a stopped first install "Continue install", an installed modlist "Reinstall", an update "Update to X". Worked out from
    /// the state, not read from the button, because during the install the button still shows the busy state.
    /// </summary>
    /// <summary>an install or update of this modlist stopped (paused, the Nexus limit, an error) and is not finished.</summary>
    /// <summary>Started and not running now: paused, stopped, waiting out Nexus' limit or cut off.</summary>
    private bool Unfinished => InstallState.Of(_main.Settings, Ml).State is InstallState.Paused or InstallState.Stopped
        || (!_busy && InstallState.Of(_main.Settings, Ml).State == InstallState.Run) || _main.Settings.Interrupted(Ml);

    internal string ContinueButtonName()
    {
        if (Unfinished) return Loc.T("setup.resume"); // after "Pause", the limit or a stop: "Continue"
        if (Updating) return Loc.F("setup.update", Loc.Ver(Ml.Version, _main.Settings.InstalledVersion(Ml)));
        if (Installed) return Loc.T("setup.reinstall");
        if (Found) return Loc.T("setup.found.reinstall");
        return _main.Settings.Interrupted(Ml) ? Loc.T("setup.resume") : Loc.T("setup.install");
    }

    /// <summary>Not installed: big INSTALL. Installed: big VERIFY FILES + small Reinstall.</summary>
    private string _tagGame = "";

    /// <summary>"Modlist for Starfield · version X": X is the picked card's (its installed version for "Current").</summary>
    private void ShowTag()
    {
        if (_tagGame.Length == 0) return; // the texts are not set yet
        var s = _main.Settings;
        var cards = ChoiceShown && Installed;
        var v = TagVersion(cards, Installed, cards && Pick == BuildPick.Current, cards ? SeparateBuild.VersionOf(s, Ml, KindOf(Pick)) : null, s.InstalledVersion(Ml), Ml.Version);
        SetupTag.Text = Loc.F("setup.tag", _tagGame) + (v.Length > 0 ? Loc.F("setup.tag.version", v) : "");
    }

    /// <summary>The version on the page (tests 137): the picked card's own when it is installed; "Current" its installed one;
    /// a card not installed yet the catalog's. Never the "-test" tail.</summary>
    internal static string TagVersion(bool cards, bool installed, bool current, string? cardVersion, string? installedVersion, string catalog)
    {
        var v = cards ? cardVersion ?? (current ? installedVersion ?? catalog : catalog) : catalog;
        return PlayerVersion(v);
    }

    /// <summary>"0.2.0-test" → "0.2.0": the tail is for us.</summary>
    internal static string PlayerVersion(string v) => Loc.Ver(v);

    private void ApplyMode()
    {
        ShowTag();
        var installed = Installed;
        var updating = Updating;
        var found = Found;
        // 0.1.27: an install this launcher started and that stopped — one CONTINUE button, no "someone else's modlist"
        var resume = !installed && !updating && !found && _main.Settings.Interrupted(Ml);
        var unfinished = Unfinished; // paused, stopped or waiting out Nexus' limit
        InstallButton.Content = updating ? Loc.F("setup.update", Loc.Ver(Ml.Version, _main.Settings.InstalledVersion(Ml))) : installed ? Loc.T("setup.verify")
            : found ? Loc.T("setup.found.use") : resume ? Loc.T("setup.resume") : Loc.T("setup.install");
        if (unfinished && !canPlayNow()) InstallButton.Content = Loc.T("setup.resume");
        bool canPlayNow() => installed && !updating;
        InstalledNote.Visibility = installed || found || resume ? Visibility.Visible : Visibility.Collapsed;
        InstalledText.Text = updating
            // a Nexus-list modlist updates in place (InstallAsync drops the new folder for it); the others go into a new folder
            ? Mo2Profile.IsNexusList(Ml)
                ? Loc.F("setup.update.note.inplace", Loc.Ver(Ml.Version, _main.Settings.InstalledVersion(Ml)), _main.Settings.InstallDir(Ml), Loc.Ver(_main.Settings.InstalledVersion(Ml), Ml.Version))
                : Loc.F("setup.update.note", Loc.Ver(Ml.Version, _main.Settings.InstalledVersion(Ml)), _main.Settings.UpdateDir(Ml), Loc.Ver(_main.Settings.InstalledVersion(Ml), Ml.Version))
            : found ? Loc.F("setup.found", _main.Settings.InstallDir(Ml))
            : resume ? Loc.F("setup.resume.note", _main.Settings.InstallDir(Ml))
            : Loc.T("setup.installed");
        InstalledText.TextWrapping = TextWrapping.Wrap;
        // 0.1.27: next to "updates in place" the line about the modlist's own folder reads as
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
        // "<Modlist>: installation" before the install, "<Modlist>: check" once it is on the PC
        var name = Ml.Title == Ml.Title.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Ml.Title.ToLowerInvariant()) : Ml.Title;
        PageTitle.Text = Loc.F(canPlay ? "setup.title.check" : "setup.title.install", name);
        SetupTags.Content = HomeView.VariantTags(Ml, 12); // the variant and "Beta" seen on every screen of the modlist
        SetupTags.Visibility = ((StackPanel)SetupTags.Content).Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // nothing started yet: say so in big letters (a new player after "Install" on the modlist page)
        NotStartedText.Visibility = !installed && !updating && !found && !resume && !_busy && ProgressPanel.Visibility != Visibility.Visible
            ? Visibility.Visible : Visibility.Collapsed;
        var noErrors = _checks.Count > 0 && _checks.All(c => c.State != CheckState.Error);
        // while the check runs INSTALL stays pink and works (a press waits for the check), no second login button
        InstallButton.IsEnabled = !_busy && Ml.IsReleased && (noErrors || _checking) && !NexusWaiting();
        // INSTALL is grey only where it cannot install (no game, wrong version, no expansion…), the reason next to it
        var stops = _checks.Where(c => c.State == CheckState.Error).Select(c => c.Short ?? c.Title).ToList();
        BlockedText.Text = stops.Count > 0 ? Loc.F("setup.blocked", string.Join(", ", stops)) : "";
        BlockedText.Visibility = !_busy && Ml.IsReleased && stops.Count > 0 && !canPlay ? Visibility.Visible : Visibility.Collapsed;
        ReinstallButton.IsEnabled = InstallButton.IsEnabled;
        // already logged in to Nexus (the check list says so): no "Log in" button; when the check list shows the Nexus row with its
        // own "Log in to Nexus" button (mockup 8б), not twice
        NexusButton.Visibility = WabbajackService.IsNexusLoggedIn || _checking || _checks.Any(IsNexusRow) ? Visibility.Collapsed : Visibility.Visible;
        // games the launcher finds itself (Starfield outside Steam): the player can show the game folder
        GameFolderButton.Visibility = Mo2Profile.IsNexusList(Ml) && !_busy ? Visibility.Visible : Visibility.Collapsed;
        LayoutActions(canPlay, installed, updating, found, resume);
        RenderChoice();
        RenderComposition();
    }

    /// <summary>under the cards the big button (40, radius 11), under it "Verify files" and "Reinstall"
    /// side by side (34, radius 9) when the picked modlist is installed. Without the cards: as before.</summary>
    private void LayoutActions(bool canPlay, bool installed, bool updating, bool found, bool resume)
    {
        var cards = ChoiceShown;
        var blocked = SideBlocked;
        SoonText.Text = Loc.T("build.side.note");
        SoonText.Visibility = blocked && !_busy ? Visibility.Visible : Visibility.Collapsed;
        // the build in use was installed beside another one: its saves are one button away
        var take = cards && installed && !blocked && !_busy && KindOf(Pick) == SeparateBuild.Active(_main.Settings, Ml) ? TakeSavesCard.Make(_main, _main.Settings, Ml, ApplyMode) : null;
        TakeSavesHost.Content = take;
        TakeSavesHost.Visibility = take != null ? Visibility.Visible : Visibility.Collapsed;
        // next to a new version only: an update in place, or a new build beside the one he has
        var before = (updating || blocked) && !_busy ? UpdateWarning.For(_main.Settings, Ml, inPlace: !blocked) : null;
        // variant "в": the new build brings our own mods: what changed is read here, before it is installed
        if ((updating || blocked) && !_busy && UpdateWarning.Changes(_main.Settings, Ml) is { } changes) before = before == null ? changes : changes + "\n\n" + before;
        BeforeUpdate.Visibility = before != null ? Visibility.Visible : Visibility.Collapsed;
        BeforeUpdate.Content = before == null ? null : TodoCard.Frame(new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(13, 10, 13, 10),
            Child = new TextBlock { Text = before, FontSize = 11.5, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text2") },
        });
        if (blocked)
        {
            PlayButton.Visibility = ReinstallButton.Visibility = Visibility.Collapsed;
            InstallButton.Content = Loc.T(SeparateBuild.Started(_main.Settings, Ml, KindOf(Pick)) ? "setup.resume" : "setup.install");
            InstallButton.IsEnabled = !_busy && !NexusWaiting();
            InstalledNote.Visibility = Visibility.Collapsed;
        }
        else if (cards && installed && !updating) InstalledNote.Visibility = Visibility.Collapsed; // the "Current" card says it
        // while the install runs, one "Pause" in INSTALL's place (as in GTA V), no grey INSTALL above it
        var running = _busy && CancelButton.Visibility == Visibility.Visible;
        InstallButton.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        if (running)
        {
            CancelButton.Style = (Style)FindResource("MainButton"); CancelButton.Height = 40; CancelButton.FontSize = 15; CancelButton.Margin = new Thickness(0, 4, 0, 0); Glass.SetRadius(CancelButton, 11);
        }
        else
        {
            CancelButton.Style = (Style)FindResource("SecondaryButton"); CancelButton.Height = 36; CancelButton.FontSize = 13; CancelButton.Margin = new Thickness(0, 8, 0, 0); Glass.SetRadius(CancelButton, 12);
        }
        var side = cards && canPlay && !blocked;
        ActionGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        ActionGrid.ColumnDefinitions[1].Width = new GridLength(side ? 8 : 0);
        ActionGrid.ColumnDefinitions[2].Width = side ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumnSpan(InstallButton, side ? 1 : 3);
        Grid.SetRow(ReinstallButton, side ? 0 : 1);
        Grid.SetColumn(ReinstallButton, side ? 2 : 0);
        Grid.SetColumnSpan(ReinstallButton, side ? 1 : 3);
        if (!cards) return;
        void Big(Button b) { b.Style = (Style)FindResource("MainButton"); b.Height = 40; b.FontSize = 15; b.Margin = new Thickness(0, 4, 0, 0); Glass.SetRadius(b, 11); }
        void Small(Button b) { b.Style = (Style)FindResource("SecondaryButton"); b.Height = 34; b.FontSize = 12; b.FontWeight = FontWeights.SemiBold; b.Margin = new Thickness(0, 8, 0, 0); Glass.SetRadius(b, 9); }
        Big(PlayButton);
        if (canPlay && !blocked) Small(InstallButton); else Big(InstallButton);
        Small(ReinstallButton);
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
        return Loc.F("variant.hint.fit", have); // (text 27): one line for the 2.5 and the 2.51 modlists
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

    // ---- 18.12: what is still to download or to do by the player, on cards that stand out (TodoCard)
    private sealed record Todo(string Kind, string Text, string? Button, Func<Task>? Do);
    /// <summary>Left by the last action (translations, mods, the 18+ clothes, downloads by hand). The voice-over is not here: it is
    /// looked up on disk every time, so its card is there when the launcher is opened again.</summary>
    private readonly List<Todo> _todo = new();

    private void AddTodo(Todo t) { _todo.RemoveAll(x => x.Kind == t.Kind); _todo.Add(t); RenderTodo(); }

    private void RenderTodo()
    {
        TodoBelow.Children.Clear();
        if (_busy) return;
        // "variant A", under "✓ The modlist is installed", the whole width, in every game
        void Put(Border b) { b.Margin = new Thickness(0, 12, 0, 0); TodoBelow.Children.Add(b); }
        if (Loc.Lang == "ru" && Installed && !Updating && !SideBlocked && AddonService.VoicePending(_main.Settings, Ml) // the voice-over is for the Russian window
            && ForThisVersion(AddonService.VoicePack(Ml)) is { } voice)
            Put(TodoCard.Make(Loc.T("comp.voice.missing"), Loc.T("comp.voice.missing.hint"), Loc.T("comp.voice.get"), () => _ = ExtraClickedAsync(voice, true)));
        // no Russian voice pack of the game itself: said before PLAY
        if (Loc.Lang == "ru" && Installed && !Updating && !SideBlocked && VoiceImport.SayNoVoice(_main.Settings, Ml))
            Put(TodoCard.Make(Loc.T("voice.nobase"), Loc.T("voice.nobase.hint"), Loc.T("setup.recheck"), RenderComposition));
        // the clothes did not build and the launcher was opened again: the card and "Try again" are still there
        if (Installed && !Updating && !SideBlocked && Mo2Profile.IsNexusList(Ml) && !_main.Settings.NoAdult
            && !_todo.Any(t => t.Kind == "bodyslide") && OnPcBuild.Held(_main.Settings.InstallDir(Ml)))
            Put(TodoCard.Make("", Loc.T(OnPcBuild.NotLoaded(_main.Settings, Ml) ? "inst.bodyslide.notloaded" : "inst.bodyslide.held"), Loc.T("inst.bodyslide.retry"), () => _ = InstallAsync()));
        foreach (var t in _todo)
            Put(TodoCard.Make("", t.Text, t.Button, t.Do == null ? null : () => _ = t.Do()));
    }

    private Todo LangTodo(int left, AddonFile ru) => new("lang", Loc.F("comp.lang.notdownloaded", left), Loc.T("comp.apply"), async () =>
    {
        BeginBusy();
        try { ProgressText.Text = await ApplyLanguageAsync(ru, "ru"); }
        catch (Exception ex) { ProgressText.Text = PlayerError.Say(ex); }
        finally { await EndBusyAsync(); }
    });

    private Todo ModsTodo(int count, long bytes, Func<Task> again) => new("mods", Loc.F("build.get.ask", count, ModsWindow.Gb(bytes)), Loc.T("build.get.yes"), again);

    /// <summary>Shots: a card as the launcher puts it up.</summary>
    internal void ShotTodo(string kind, int count)
    {
        if (kind == "manual")
        {
            InstallState.Set(_main.Settings, Ml, InstallState.Stopped); // as after a real stop: the button says "Continue"
            ApplyMode();
            ManualLeft(count);
            InstallState.Clear(_main.Settings, Ml);
        }
        else if (kind == "lang" && Packs(() => Addons.Russian(Ml.Id)) is { } ru) AddTodo(LangTodo(count, ru));
        else if (kind == "mods") AddTodo(ModsTodo(count, 1_288_490_189, () => Task.CompletedTask));
    }

    /// <summary>The install stopped with files to download by hand: the card names the button that goes on.</summary>
    private void ManualLeft(int count)
    {
        ProgressPanel.Visibility = Visibility.Collapsed; // nothing runs: the card says it all
        AddTodo(new("manual", Loc.F("inst.manual", count, ContinueButtonName()), null, null));
    }

    private void RenderComposition()
    {
        RenderTodo();
        var s = _main.Settings;
        var ru = ForThisVersion(Packs(() => Addons.Russian(Ml.Id)));
        // no separate 18+ add-on where it is in the modlist itself
        var adult = AdultInside ? null : ForThisVersion(Packs(() => Addons.Adult(Ml.Id)));
        var extras = Packs(() => Addons.Extras(Ml.Id).ToList()).Select(x => (x.Kind, Pack: ForThisVersion(x.Pack))).Where(x => x.Pack != null).ToList();
        CompositionPanel.Children.Clear();
        // under a card whose build is not installed yet everything is as for a new player, and what is picked here
        // is that build's (SeparateBuild.Plan), never a change of the build in use
        var side = SideBlocked;
        var sideKind = KindOf(Pick);
        var installed = Installed && !Updating && !side;
        var variants = Catalog.VariantsOf(Ml).Where(x => x.IsReleased).ToList();
        if (ru == null && adult == null && extras.Count == 0 && variants.Count < 2) { CompositionBox.Visibility = ApplyButton.Visibility = Visibility.Collapsed; return; }
        CompositionBox.Visibility = Visibility.Visible;

        if (!ChoiceShown) // with the cards the head "Modlist" is over them already
            CompositionPanel.Children.Add(new TextBlock
            {
                Text = Loc.T("comp.title").ToUpperInvariant(), Style = (Style)FindResource("GroupHead"),
                Margin = new Thickness(0, 0, 0, 10), // iOS style: the group head in capitals, as over the check list
            });

        var showLang = ru == null ? "" : (_pendingLang ?? (installed ? AppliedLang(ru) : side ? SeparateBuild.LangFor(s, Ml, sideKind) : s.LangOf(Ml.Id)));
        // in the English window the
        // Russian / English choice is shown only to a player whose modlist is Russian (so that he can switch it to English)
        var langRow = ru != null && (Loc.Lang == "ru" || showLang == "ru" || installed && AppliedLang(ru) == "ru");
        var top = CompositionPanel.Children.Count;
        if (variants.Count >= 2)
        {
            // (Neon in one tile): which variant this tile installs — picked by the game version, the player can change it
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
            if (langRow || (adult != null && !ChoiceShown)) CompositionPanel.Children.Add(Separator());
        }

        if (langRow)
        {
            var lang = showLang;
            var row = Row(Loc.T("comp.lang"), Loc.T(installed ? "comp.lang.hint.installed" : "comp.lang.hint") + (ru!.AiTranslated ? " " + Loc.T("comp.lang.ai") : ""), out var right);
            var seg = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            seg.Children.Add(Segment(Loc.T("comp.lang.ru"), lang == "ru", () => PickLang("ru")));
            seg.Children.Add(Segment(Loc.T("comp.lang.en"), lang == "en", () => PickLang("en")));
            right.Child = new Border { Style = (Style)FindResource("SegmentHost"), Child = seg };
            CompositionPanel.Children.Add(row);
        }

        if (adult != null && !ChoiceShown) // with the cards the question is in the picked card
        {
            if (langRow) CompositionPanel.Children.Add(Separator());
            var on = AddonService.Prefs(s, adult).On;
            // an update keeps 18+ if it is on now (installed with Prefs.On) — the tick shows that
            var wanted = installed ? on : side ? SeparateBuild.AdultFor(s, Ml, sideKind) : Updating ? on || s.AdultWanted.Contains(Ml.Id) : s.AdultWanted.Contains(Ml.Id);
            var row = Row(Loc.T("comp.adult"), Loc.T(installed && on ? "comp.adult.hint.on" : "comp.adult.hint"), out var right);
            var box = new CheckBox { IsChecked = wanted, VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_busy };
            box.Click += (_, _) => AdultClicked(adult, box.IsChecked == true);
            right.Child = box;
            CompositionPanel.Children.Add(row);
        }

        // a Russian voice-over we may only link to: a visible button for the Russian version (not hidden in the description)
        // ("and only in the ru version"): the voice-over block only in the Russian launcher with the Russian modlist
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
        if (showLang == "ru" && Loc.Lang == "ru" && Packs(() => TranslationService.Spec(Ml)) is { } names)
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
                // we +: the credits take several screens and hid the level picker: folded into one line,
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
                    // an installed modlist keeps the credits of its version (the snapshot), older ones had " — " in them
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
            if (kind == "voice" && (Loc.Lang != "ru" || showLang != "ru")) continue; // the voice-over only in the Russian launcher with the Russian modlist
            CompositionPanel.Children.Add(Separator());
            var on = side ? SeparateBuild.PackOn(s, Ml, sideKind, pack!) : AddonService.Prefs(s, pack!).On;
            // space on disk: the archive plus what it unpacks to (about the same again), in GB as the cards write it
            var bytes = pack!.Mods.Sum(x => x.Archive.Size + x.Archives.Sum(p => p.Size));
            var gb = Math.Max(1, (int)Math.Round(bytes * 2 / 1e9));
            // the voice-over and DLSS say what they download, in
            // the units of "To download" (their archives are counted there); HD planets keep the space on disk
            // a voice-over already in the mods folder is not "in To download"
            var row = Row(Loc.T("comp." + kind), kind == "voice" && AddonService.OnDisk(s, Ml, pack) ? Loc.T("voice.done") : kind is "voice" or "upscaling"
                ? Loc.F(Loc.For("comp." + kind + ".hint", Ml.Id), ModsWindow.Gb(bytes))
                : Loc.F(Loc.For("comp." + kind + ".hint", Ml.Id), gb), out var right);
            var box = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_busy };
            var p = pack;
            box.Click += (_, _) => _ = ExtraClickedAsync(p, box.IsChecked == true);
            right.Child = box;
            CompositionPanel.Children.Add(row);
            // 0.1.25: the author and his support page right under the pack
            foreach (var v in pack.Mods.Where(x => x.Author is { Length: > 0 } && x.Support is { } sup && sup.StartsWith("https://")))
            {
                var vline = new TextBlock { FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                vline.Inlines.Add(new System.Windows.Documents.Run(Loc.F(kind == "voice" ? "voice.credit" : "pack.credit", v.Author!)));
                var vurl = v.Support!;
                var vlink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(vurl.Replace("https://", ""))) { Foreground = (Brush)FindResource("Cyan") };
                vlink.Click += (_, _) => PlayService.OpenUrl(vurl);
                vline.Inlines.Add(vlink);
                CompositionPanel.Children.Add(vline);
                if (kind == "voice") // said next to the voice-over, not ours
                    CompositionPanel.Children.Add(new TextBlock { Text = Loc.T("voice.notours"), FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            }
        }

        // saves set aside (a put-back, a removed profile, a deleted previous version) are never deleted; the player finds them here, in every game
        if (installed && DlcService.SetAsideDir(s, Ml) is { } aside)
        {
            CompositionPanel.Children.Add(Separator());
            var arow = Row(Loc.T("dlc.aside.title"), Loc.T(Ml.Mo2LocalSaves ? "dlc.aside.hint" : "dlc.aside.hint.game"), out var aright);
            var open = new Button { Content = Loc.T("dlc.aside.open"), Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), FontSize = 13 };
            open.Click += (_, _) => PlayService.OpenFolder(aside);
            aright.Child = open;
            CompositionPanel.Children.Add(arow);
        }
        // an expansion found in the game whose mods are off — offered, never switched on by itself;
        // and "put it back as it was" while a copy made before such a change is there
        if (installed && !Updating && Mo2Profile.IsNexusList(Ml) && DlcService.All(Ml).Count > 0)
        {
            foreach (var d in DlcService.Offer(s, Ml))
            {
                CompositionPanel.Children.Add(Separator());
                var drow = Row(Loc.F("dlc.offer", d.Name, d.Mods), Loc.T("dlc.offer.hint"), out var dright);
                var go = new Button { Content = Loc.T("dlc.enable"), Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), FontSize = 13, IsEnabled = !_busy };
                var id = d.Id;
                go.Click += (_, _) => _ = EnableDlcAsync(id);
                dright.Child = go;
                CompositionPanel.Children.Add(drow);
            }
            if (DlcService.LastBackup(s, Ml) is { } copy)
            {
                CompositionPanel.Children.Add(Separator());
                var when = Directory.GetCreationTime(copy).ToString("dd.MM HH:mm");
                var urow = Row(Loc.T("dlc.undo.title"), Loc.F("dlc.undo.hint", when), out var uright);
                var back = new Button { Content = Loc.T("dlc.undo"), Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), FontSize = 13, IsEnabled = !_busy };
                back.Click += (_, _) => UndoDlc();
                uright.Child = back;
                CompositionPanel.Children.Add(urow);
            }
        }

        // 0.1.22: single mods on/off without MO2 — once the modlist is on disk
        if (installed && Mo2Profile.IsNexusList(Ml) && Addons.Order(Ml.Id) != null && !ModChoices.HasChoice(Ml))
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

        // a row left out above must not leave its line at the top, nor an empty box
        while (CompositionPanel.Children.Count > top && CompositionPanel.Children[top] is FrameworkElement { Tag: "line" }) CompositionPanel.Children.RemoveAt(top);
        if (CompositionPanel.Children.Count == top) CompositionBox.Visibility = Visibility.Collapsed;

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
        // an update installs the catalog's version — its packs are compared with that version,
        // not the installed one (else RU / High / Ultra / 18+ vanished from an update 0.1.2 → 0.1.3)
        var v = NewLists ? Ml.Version : Installed ? _main.Settings.InstalledVersion(Ml) ?? Ml.Version : Ml.Version;
        return a.ForMainVersion.Length == 0 || a.ForMainVersion == v ? a : null;
    }

    /// <summary>under a
    /// card whose build is not installed yet the page shows the new version's lists, not those of the build he has.</summary>
    private bool NewLists => Updating || SideBlocked;

    private bool AdultInside => Packs(() => ModChoices.AdultInBuild(Ml));

    /// <summary>A pack of this modlist: while an update is offered — the new version's (not the pinned copy of the installed one).</summary>
    private T Packs<T>(Func<T> get)
    {
        var prev = Addons.CurrentFor;
        Addons.CurrentFor = NewLists ? Ml.Id : prev;
        try { return get(); } finally { Addons.CurrentFor = prev; }
    }

    /// <summary>(0.1.30),: DreamVoice. The authors' page opens in the player's own browser, the player
    /// downloads the voice-over there and gives the launcher the file; the launcher checks it and puts it in as their own mod.</summary>
    private FrameworkElement VoiceBlock(VoiceFile v, bool installed)
    {
        var s = _main.Settings;
        var ours = VoiceImport.Ours(Ml);
        var foreign = ours == null && installed ? VoiceImport.Foreign(s, Ml) : null;
        var row = Row(Loc.T("comp.voice"), Loc.T("voice.dv.sub"), out var right, stacked: ours == null && foreign == null);
        var box = new StackPanel();
        // without the game's own Russian voice pack the game drops the voice-over back to English
        var noBase = VoiceImport.GameFileMissing(Ml);
        // (heard it himself): Phantom Liberty speaks Russian without the game's pack too, so a calm note, not a stop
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
            if (v.Repair)
            {
                var orig = !s.VoiceFix;
                wrap.Children.Add(new TextBlock { Text = Loc.T(orig ? "voice.dv.original" : "voice.dv.fixed"), FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) });
                var back = new Button { Content = Loc.T(orig ? "voice.dv.tofix" : "voice.dv.toorig"), Style = (Style)FindResource("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = !_busy && installed };
                back.Click += (_, _) => _ = VoiceOriginalAsync(!orig);
                wrap.Children.Add(back);
            }
            // the author's name (the row above) and page stay also once it is put in; the player's own browser
            var by = new TextBlock { Text = Loc.T("comp.voice.link"), FontSize = 12, Foreground = (Brush)FindResource("Link"), Cursor = System.Windows.Input.Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            var site = Ml.VoiceLink;
            by.MouseLeftButtonUp += (_, _) => PlayService.OpenUrl(site);
            wrap.Children.Add(by);
            return wrap;
        }
        if (foreign != null)
        {
            // put in by hand (Mod Organizer): said so, nothing second is offered
            right.Child = new TextBlock { Text = Loc.T("voice.done"), FontSize = 12, Foreground = (Brush)FindResource("BadgeInstalled"), VerticalAlignment = VerticalAlignment.Center };
            var fw = new StackPanel();
            fw.Children.Add(row);
            if (noBase) fw.Children.Add(BaseLine());
            return fw;
        }
        foreach (var k in noBase ? new[] { "voice.notours", "voice.dv.step1", "voice.dv.step2", "voice.dv.step3", "voice.dv.after", "voice.dv.base" } : new[] { "voice.notours", "voice.dv.step1", "voice.dv.step2", "voice.dv.step3", "voice.dv.after" })
            box.Children.Add(new TextBlock { Text = Loc.T(k), FontSize = 12, Foreground = (Brush)FindResource(k.EndsWith("after") || k.EndsWith("notours") ? "Muted" : "Text2"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var page = new Button { Content = Loc.T("comp.voice.link"), Style = (Style)FindResource("SecondaryButton"), Height = 32, Padding = new Thickness(12, 0, 12, 0), FontSize = 13, Margin = new Thickness(0, 0, 8, 0) };
        var url = Ml.VoiceLink;
        page.Click += (_, _) => PlayService.OpenUrl(url); // the player's own browser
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
            // opens where the player's download is (a test can name its own folder)
            InitialDirectory = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_PICK_DIR") is { Length: > 0 } t && System.IO.Directory.Exists(t) ? t : KnownFolders.Downloads,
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
        catch (Exception ex) { ProgressText.Text = Failure(PlayerError.Say(ex), ex.ToString()); }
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

    private async Task VoiceOriginalAsync(bool original)
    {
        var s = _main.Settings;
        if (Mo2Blocks(() => VoiceOriginalAsync(original))) return;
        BeginBusy();
        try { ProgressText.Text = Loc.T("voice.working"); await Task.Run(() => VoiceRepair.Choose(s, !original)); ProgressText.Text = Loc.T(original ? "voice.dv.original" : "voice.dv.fixed"); }
        catch (Exception ex) { ProgressText.Text = PlayerError.Say(ex); }
        finally { await EndBusyAsync(); }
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

    /// <summary>stacked: the buttons go under the text on the full width.</summary>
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

    // ---- 16.12:
    // "Funky's modlist", "Current" (only when a modlist is installed), "Build it yourself", one under another

    private enum BuildPick { Funky, Current, Custom }
    private BuildPick? _pick;
    private string? _pickFor;
    private bool _hwOpen; // "Details" open: never remembered between starts

    private BuildPick Pick
    {
        get
        {
            if (_pickFor != Ml.Id) { _pickFor = Ml.Id; _pick = null; _hwOpen = false; }
            var installed = Installed;
            if (_pick is { } p && (p != BuildPick.Current || installed)) return p;
            if (installed) return SeparateBuild.Active(_main.Settings, Ml) switch { SeparateBuild.Funky => BuildPick.Funky, SeparateBuild.Custom => BuildPick.Custom, _ => BuildPick.Current };
            return ModChoices.Custom(_main.Settings, Ml) ? BuildPick.Custom : BuildPick.Funky;
        }
    }

    private bool ChoiceShown => ModChoices.HasChoice(Ml);

    private static string KindOf(BuildPick p) => p switch { BuildPick.Funky => SeparateBuild.Funky, BuildPick.Custom => SeparateBuild.Custom, _ => SeparateBuild.Current };

    /// <summary>a modlist is installed and the picked build is not: "Install" puts it into its own folder, the build
    /// the player has stays as it is (SeparateBuild).</summary>
    private bool SideBlocked => ChoiceShown && Installed && !SeparateBuild.Installed(_main.Settings, Ml, KindOf(Pick));

    private static SolidColorBrush Rgb(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));

    /// <summary>
    /// a modlist whose 18+ is a pack of its own (Neon Nights 2.50, an old Starfield
    /// "Current") asks about 18+ inside the picked card, as the modlists with 18+ inside, instead of an "18+ add-on" switch row.
    /// Only the place changes: the same state (the pack's own switch, the wish before the install) and the same click
    /// (<see cref="AdultClicked"/>: the age window, the saves warning). The age answer of other modlists is never read here,
    /// so an installed modlist keeps its 18+ as it was.
    /// </summary>
    /// <summary>whether 18+ shows as on: installed — the pack's own switch; a build not installed yet — its plan; an update —
    /// on now or wished; a new install — the wish made on this page. Never the age answer of another modlist.</summary>
    internal static bool AdultTicked(Settings s, Modlist m, AddonFile adult, bool installed, string? sideKind, bool updating)
    {
        var on = AddonService.Prefs(s, adult).On;
        return installed ? on : sideKind != null ? SeparateBuild.AdultFor(s, m, sideKind) : updating ? on || s.AdultWanted.Contains(m.Id) : s.AdultWanted.Contains(m.Id);
    }

    /// <summary>the 18+ question is in the card (a pack of its own beside the cards), not a switch row.</summary>
    internal static bool AdultInCard(Modlist m) => !ModChoices.AdultInBuild(m) && ModChoices.HasChoice(m) && Addons.Adult(m.Id) is { Mods.Count: > 0 };

    private void AdultQuestion(Panel card)
    {
        if (AdultInside || ForThisVersion(Packs(() => Addons.Adult(Ml.Id))) is not { } adult) return;
        var s = _main.Settings;
        var side = SideBlocked;
        var installed = Installed && !Updating && !side;
        var wanted = AdultTicked(s, Ml, adult, installed, side ? KindOf(Pick) : null, Updating);
        card.Children.Add(new TextBlock { Text = Loc.T("before.age.title"), FontSize = 11.5, Foreground = (Brush)FindResource("Secondary"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        Button Option(string text, bool selected, bool want)
        {
            var b = new Button
            {
                Content = (selected ? "✓ " : "") + text, Style = (Style)FindResource(selected ? "MainButton" : "SecondaryButton"), Height = 28, FontSize = 11,
                FontWeight = FontWeights.SemiBold, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 4), IsEnabled = !_busy,
            };
            Glass.SetRadius(b, 14);
            b.Click += (_, e) => { e.Handled = true; if (want != wanted) { AdultClicked(adult, want); RenderChoice(); } };
            return b;
        }
        row.Children.Add(Option(Loc.T("before.age.full.title"), wanted, true));
        row.Children.Add(Option(Loc.T("before.age.none"), !wanted, false));
        card.Children.Add(row);
    }

    private void RenderChoice()
    {
        ChoicePanel.Children.Clear();
        if (!ChoiceShown) { ChoicePanel.Visibility = Visibility.Collapsed; return; }
        ChoicePanel.Visibility = Visibility.Visible;
        var installed = Installed;
        var pick = Pick;
        ChoicePanel.Children.Add(new TextBlock { Text = Loc.T("build.label").ToUpperInvariant(), Style = (Style)FindResource("GroupHead"), Margin = new Thickness(0, 18, 0, 0) });
        ChoicePanel.Children.Add(new TextBlock { Text = Loc.T("build.title"), FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
        if (!installed)
            ChoicePanel.Children.Add(new TextBlock { Text = Loc.T("build.hint"), FontSize = 11, FontWeight = FontWeights.Light, Foreground = (Brush)FindResource("Secondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        var match = MatchState();
        var rec = Recommended(match);
        var cards = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        ChoicePanel.Children.Add(cards);

        // "Recommended" is the first card. Pressed, it matches the mods to this PC; matched, it is the picked one
        if (match.Has)
        {
            void Press()
            {
                if (rec) return;
                if (Waiting(match) && Pick != match.On) PickBuild(match.On, matched: true); // the set still waits for its install
                else _ = MatchAsync();
            }
            var body = new StackPanel();
            body.Children.Add(PcMatchSheets.Recommend(CardHead(Loc.T("match.rec"), null, rec, false), PcMatchSheets.RecommendText(rec ? match.Record : null, rec ? match.Said : null, match.Mine),
                rec, rec && match.Said is { Full: false }, match.Record != null, !_busy, () => _ = MatchAsync(), match.CanUndo ? MatchUndo : null));
            if (rec && match.Said is { BelowGame: true }) body.Children.Add(PcMatchSheets.Amber(Loc.T("match.belowgame"), onPink: true));
            if (rec) AdultQuestion(body);
            cards.Children.Add(Card(body, rec, Press));
        }

        // Funky's modlist: the name and, where there are test results, "Tested for stability" with the PC behind "Details"
        var funky = new StackPanel();
        var st = _main.Settings;
        funky.Children.Add(CardHead(Loc.T("build.funky"), null, pick == BuildPick.Funky && !rec, installed && SeparateBuild.Installed(st, Ml, SeparateBuild.Funky)));
        // the player said "no 18+": the card says so under its name
        if (st.NoAdult && AdultInside)
            funky.Children.Add(new TextBlock { Text = Loc.T("build.noadult.line"), FontSize = 11.5, Foreground = (Brush)FindResource("Secondary"), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
        // the variant "without 18+" is not tested on the shared test yet: no "Tested for stability" for it
        if (Ml.StableTested && !(st.NoAdult && AdultInside))
        {
            var line = new Grid { Margin = new Thickness(0, 3, 0, 0), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(new TextBlock { Text = "✓ " + Loc.T("build.stable"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Rgb(0xFF, 0x8F, 0xE0, 0xB0), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            var link = new TextBlock { Text = Loc.T(_hwOpen ? "build.less" : "build.more") + (_hwOpen ? " ▴" : " ▾"), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Rgb(0xFF, 0x7F, 0xD8, 0xFF), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(link, 1);
            line.Children.Add(link);
            // opens or closes only: the card's own click (pick) never gets it
            line.MouseLeftButtonUp += (_, e) => { e.Handled = true; _hwOpen = !_hwOpen; RenderChoice(); };
            funky.Children.Add(line);
            if (_hwOpen)
            {
                var hw = new StackPanel();
                foreach (var key in new[] { "build.cpu", "build.gpu", "build.ram" })
                {
                    var t = new TextBlock { FontSize = 10, MinHeight = 18, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 2, 0, 2) };
                    t.Inlines.Add(new System.Windows.Documents.Run(Loc.T(key) + ": ") { Foreground = Rgb(0xFF, 0xA9, 0xA5, 0xB8) });
                    t.Inlines.Add(new System.Windows.Documents.Run(Loc.T(key + ".v")) { Foreground = Brushes.White });
                    hw.Children.Add(t);
                }
                funky.Children.Add(new Border { BorderBrush = Rgb(0x24, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1.5, 0, 0, 0), Padding = new Thickness(8, 0, 0, 0), Margin = new Thickness(0, 4, 0, 0), Child = hw });
            }
        }
        if (!rec && match is { Record: not null, On: BuildPick.Funky }) funky.Children.Add(CardText(PcMatchSheets.Caption(match.Mine)));
        if (pick == BuildPick.Funky && !rec) AdultQuestion(funky);
        cards.Children.Add(Card(funky, pick == BuildPick.Funky && !rec, () => PickBuild(BuildPick.Funky)));

        // Current: the modlist the player has now, as it is
        if (installed && SeparateBuild.Installed(st, Ml, SeparateBuild.Current))
        {
            var cur = new StackPanel();
            var name = Ml.Title == Ml.Title.ToUpperInvariant() ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Ml.Title.ToLowerInvariant()) : Ml.Title;
            cur.Children.Add(CardHead(Loc.T("build.current"), (name + " " + Loc.Ver(SeparateBuild.VersionOf(st, Ml, SeparateBuild.Current))).Trim(), pick == BuildPick.Current, true));
            cur.Children.Add(CardText(Loc.T("build.current.text")));
            if (match is { Record: not null, On: BuildPick.Current }) cur.Children.Add(CardText(PcMatchSheets.Caption(match.Mine)));
            if (pick == BuildPick.Current) AdultQuestion(cur);
            cards.Children.Add(Card(cur, pick == BuildPick.Current, () => PickBuild(BuildPick.Current)));
        }

        // Build it yourself: the text on the left, "Open the mod list" on the right
        var mine = new Grid();
        mine.ColumnDefinitions.Add(new ColumnDefinition());
        mine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel();
        left.Children.Add(CardHead(Loc.T("build.custom"), null, pick == BuildPick.Custom && !rec, installed && SeparateBuild.Installed(st, Ml, SeparateBuild.Custom)));
        left.Children.Add(CardText(match is { Record: not null, Said: null, On: BuildPick.Custom } ? PcMatchSheets.Caption(match.Mine) : Loc.T("build.custom.text")));
        if (pick == BuildPick.Custom && !rec) AdultQuestion(left);
        mine.Children.Add(left);
        var open = new Button
        {
            Content = Loc.T("build.custom.open") + " ›", Style = (Style)FindResource("SecondaryButton"), Height = 28, FontSize = 10, FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_busy,
        };
        Glass.SetRadius(open, 14);
        // the button on this card is "Build it yourself" too: a new player sees the required
        // mods only, not Funky's set (the card was not picked before, so the list opened with 234 of 244 on)
        open.Click += (_, e) => { e.Handled = true; if (!Installed) PickBuild(BuildPick.Custom); _ = OpenModListAsync(); };
        Grid.SetColumn(open, 1);
        mine.Children.Add(open);
        cards.Children.Add(Card(mine, pick == BuildPick.Custom && !rec, () => PickBuild(BuildPick.Custom)));
    }

    // ---------------------------------------------------------------- 28.12: "Match to my PC"

    /// <summary>What the page shows of it: is there a table, the last match, on which card, how many mods the player changed since.</summary>
    private (bool Has, PcMatch.Record? Record, BuildPick On, int Mine, bool CanUndo, PcMatchSheets.Result? Said) MatchState()
    {
        var s = _main.Settings;
        if (AppConfig.NexusEdition || PcMatch.Ready(Ml.Id) == null) return default;
        try
        {
            var installed = Installed;
            // "Build it yourself" is there already (or its install began) and another card is picked: there is no build to match
            if (installed && SideBlocked && !CustomDraftMode) return default;
            // a set waiting for the install of "Build it yourself" next to the installed build comes first: it is the last thing done
            if (installed && CustomDraftMode && PcMatch.Get(s, PcMatch.DraftKey(Ml)) is { } d)
            {
                var dm = s.CustomDraft.TryGetValue(Ml.Id, out var draft) ? MatchModel(true) : null;
                return (true, d, BuildPick.Custom, dm != null ? PcMatch.Mine(d, draft!, dm).Count : 0, PcMatch.CanUndo(s, PcMatch.DraftKey(Ml), true), dm != null ? PcMatchSheets.Result.For(dm, d, draft!) : null);
            }
            if (PcMatch.Get(s, Ml.Id) is not { } r) return (true, null, default, 0, false, null);
            var on = installed ? SeparateBuild.Active(s, Ml) switch { SeparateBuild.Funky => BuildPick.Funky, SeparateBuild.Custom => BuildPick.Custom, _ => BuildPick.Current }
                : ModChoices.Custom(s, Ml) ? BuildPick.Custom : BuildPick.Funky;
            var undo = PcMatch.CanUndo(s, Ml.Id, installed);
            // only lightened in place: the caption names a set, and this is none
            if (r.Level == 0) return (true, null, on, 0, undo, null);
            if (MatchModel(false) is not { } m) return (true, r, on, 0, undo, null);
            var now = m.Rows.ToDictionary(x => x.Folder, x => x.On, StringComparer.OrdinalIgnoreCase);
            // the result only while the set waits for its install; in an installed build the button lightens, as before
            var said = installed ? null : PcMatchSheets.Result.For(m, r, now);
            if (said is { Full: true } && r.Before == null) undo = false; // Funky's modlist before and after: nothing to restore
            return (true, r, on, PcMatch.Mine(r, now, m).Count, undo, said);
        }
        catch (Exception ex) { AppLog.Write("match: " + ex.Message); return default; }
    }

    /// <summary>A matched set waits for its install (an installed build is one of the other cards again).</summary>
    private static bool Waiting((bool Has, PcMatch.Record? Record, BuildPick On, int Mine, bool CanUndo, PcMatchSheets.Result? Said) match) =>
        match is { Has: true, Record: not null, Said: not null };

    /// <summary>The card "Recommended" is the picked one.</summary>
    private bool Recommended((bool Has, PcMatch.Record? Record, BuildPick On, int Mine, bool CanUndo, PcMatchSheets.Result? Said) match) =>
        Waiting(match) && Pick == match.On;

    /// <summary>The mods of this modlist with their steps: of the build in use, or by the catalog's lists for a new one.</summary>
    private PcMatch.Model? MatchModel(bool forNew)
    {
        if (!forNew) return PcMatch.For(_main.Settings, Ml);
        var prev = Addons.CurrentFor;
        Addons.CurrentFor = Ml.Id;
        try { return PcMatch.For(_main.Settings, Ml); }
        finally { Addons.CurrentFor = prev; }
    }

    private bool _matching;

    private async Task MatchAsync()
    {
        if (_busy || _matching) return;
        var s = _main.Settings;
        // the picked build is installed: only what is safe in a started game
        // goes off in the build in use. Else the whole set, for the install.
        var installed = Installed;
        var side = installed && SideBlocked;
        _matching = true;
        try
        {
            if (installed && !side && (BackupService.GameRunning(Ml) || AddonService.Mo2Running(s, Ml)))
            {
                Views.Dialog.Show(_main, Loc.T(BackupService.GameRunning(Ml) ? "shader.running" : "addon.err.mo2"), Loc.T("match.button"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (MatchModel(side) is not { } model) return;
            var ml = Ml;
            if (await PcMatchSheets.FitAsync(_main, model, Ml.PcCheck, s.InstallDir(Ml)) is not { } hw || ml != Ml || _busy) return;
            if (installed && !side) { MatchLighten(model, hw.Fit); return; }
            var key = side ? PcMatch.DraftKey(Ml) : Ml.Id;
            var draft = s.CustomDraft.GetValueOrDefault(Ml.Id);
            Dictionary<string, bool>? now = side ? draft : model.Rows.ToDictionary(r => r.Folder, r => r.On, StringComparer.OrdinalIgnoreCase);
            var rec = PcMatch.Get(s, key);
            // an own set that no match made: asked before it is replaced
            var own = rec == null && (side ? draft is { Count: > 0 } : ModChoices.Custom(s, Ml) && !OnlyCore(now!, model));
            var a = PcMatchWindow.Straight(model, hw.Fit);
            var atOnce = PcMatch.AtOnce(hw.Fit, rec != null, own, installed, !installed && MatchSpace(a.On, false) is { Short: true });
            if (!atOnce)
            {
                if (PcMatchWindow.Show(_main, model, hw.Hw, hw.Fit, rec != null && now != null ? PcMatch.Mine(rec, now, model) : null, on => MatchSpace(on, side)) is not { } picked) return;
                a = picked;
            }
            if (own && !PcMatchSheets.Ask(_main, Loc.T("match.own"), Loc.T("match.own.yes"), Loc.T("match.own.no"))) return;
            var was = Pick;
            if (side && a.IsFull(model)) { PickBuild(BuildPick.Funky); return; } // everything: this is Funky's modlist, the draft stays as it was
            PcMatch.Apply(s, Ml, a.Level, a.Set, a.On, KindOf(was), side, hw.Fit.BelowGame);
            _pick = !side && a.IsFull(model) ? BuildPick.Funky : BuildPick.Custom;
            if (!atOnce) Note(Loc.T("build.saved")); // at once: the row above the cards says it
            ApplyMode();
            SizeAgain();
        }
        catch (Exception ex) { Views.Dialog.Show(_main, PlayerError.Say(ex), Loc.T("match.button"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { _matching = false; }
    }

    /// <summary>"Build it yourself" as the click on its card makes it (the required mods only) is no set of the player's own.</summary>
    private static bool OnlyCore(Dictionary<string, bool> now, PcMatch.Model model) => model.Rows.All(r => r.Locked || r.Auto || !now[r.Folder]);

    private void MatchLighten(PcMatch.Model model, PcMatch.Fit fit)
    {
        var s = _main.Settings;
        var (off, stay) = model.Lighten(model.Rows.ToDictionary(r => r.Folder, r => r.On, StringComparer.OrdinalIgnoreCase), fit.G, fit.P);
        if (!PcMatchSheets.Lighten(_main, off.Select(model.NameOf).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList(), stay.Count)) return;
        PcMatch.Lighten(s, Ml, off, KindOf(Pick));
        Note(Loc.T("build.saved"));
        ApplyMode();
    }

    private void MatchUndo()
    {
        if (_busy) return;
        var s = _main.Settings;
        var installed = Installed;
        var key = installed && CustomDraftMode && PcMatch.Get(s, PcMatch.DraftKey(Ml)) != null ? PcMatch.DraftKey(Ml) : Ml.Id;
        try
        {
            if (installed && key == Ml.Id && BackupService.GameRunning(Ml)) throw new PlayerError(Loc.T("shader.running"));
            var pick = PcMatch.Undo(s, Ml, key);
            if (!installed || key != Ml.Id) _pick = pick switch { SeparateBuild.Funky => BuildPick.Funky, SeparateBuild.Custom => BuildPick.Custom, SeparateBuild.Current => BuildPick.Current, _ => null };
            Note(Loc.T("build.saved"));
            ApplyMode();
            SizeAgain();
        }
        catch (Exception ex) { Views.Dialog.Show(_main, PlayerError.Say(ex), Loc.T("match.undo"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    /// <summary>What the install of this set takes on the disk: the same count as the install's own.</summary>
    private PcMatchWindow.Space? MatchSpace(Dictionary<string, bool> on, bool side)
    {
        var s = _main.Settings;
        var prev = Addons.CurrentFor;
        var had = s.ModChoices.GetValueOrDefault(Ml.Id);
        var dir = s.InstallDirs.GetValueOrDefault(Ml.Id);
        try
        {
            s.ModChoices[Ml.Id] = on; // only for the count, put back below, nothing is saved
            if (side) { Addons.CurrentFor = Ml.Id; s.InstallDirs[Ml.Id] = SeparateBuild.NewDir(s, Ml, SeparateBuild.Custom); }
            return MatchSpaceOf(DiskSpace.Needs(s, Ml), s.InstallDir(Ml));
        }
        catch (Exception ex) { AppLog.Write("match, disk: " + ex.Message); return null; }
        finally
        {
            Addons.CurrentFor = prev;
            if (had == null) s.ModChoices.Remove(Ml.Id); else s.ModChoices[Ml.Id] = had;
            if (side) { if (dir == null) s.InstallDirs.Remove(Ml.Id); else s.InstallDirs[Ml.Id] = dir; }
        }
    }

    /// <summary>The drive that is short, else the one the modlist goes to.</summary>
    internal static PcMatchWindow.Space? MatchSpaceOf(IReadOnlyDictionary<string, long> needs, string installDir)
    {
        var all = needs.Where(x => x.Value > 0).Select(x => { var (free, name) = SystemCheck.FreeSpace(x.Key); return (Root: x.Key, Space: new PcMatchWindow.Space(name, free, x.Value + DiskSpace.Reserve)); }).ToList();
        if (all.Count == 0) return null;
        var home = DiskSpace.Root(installDir);
        return all.OrderBy(x => x.Space.Free < x.Space.Need ? 0 : x.Root.Equals(home, StringComparison.OrdinalIgnoreCase) ? 1 : 2).First().Space;
    }

    /// <summary>For the shots: which card is picked and whether "Details" is open.</summary>
    internal void ShotChoice(string pick, bool open)
    {
        _ = Pick; // resets the state for this modlist first
        _pick = pick switch { "funky" => BuildPick.Funky, "custom" => BuildPick.Custom, "current" => BuildPick.Current, _ => null };
        _hwOpen = open;
        ApplyMode();
        SizeAgain();
    }

    /// <param name="matched">Back to the card "Recommended": its set stays.</param>
    private void PickBuild(BuildPick p, bool matched = false)
    {
        if (_busy) return;
        var match = MatchState();
        if (!matched && Waiting(match) && (p == BuildPick.Custom || p == BuildPick.Funky && match.On == BuildPick.Funky))
        {
            // from "Recommended" to another card: each card is what its text says
            var s = _main.Settings;
            if (p == BuildPick.Funky) { s.PcMatch.Remove(Ml.Id); s.Save(); }
            else if (!PcMatch.Leave(s, Ml, Installed ? PcMatch.DraftKey(Ml) : Ml.Id) && !Installed && ModChoices.CoreOnly(s, Ml) is { } only)
                ModChoices.Save(s, Ml, only.Select(x => (x.Key, x.Value)));
            _pick = p;
            ApplyMode();
            SizeAgain();
            return;
        }
        if (p == Pick) return;
        _pick = p;
        // an installed build is put in use right away (its folder, its mod choices); PLAY starts it
        var kind = KindOf(p);
        if (Installed && kind != SeparateBuild.Active(_main.Settings, Ml) && SeparateBuild.Installed(_main.Settings, Ml, kind))
        {
            try { SeparateBuild.Switch(_main.Settings, Ml, kind); }
            catch (Exception ex) { ProgressText.Text = PlayerError.Say(ex); }
            _main.RefreshNexus();
        }
        // a new player: "Funky's modlist" is Funky's set again (the choices from the mod list are dropped)
        if (p == BuildPick.Funky && !Installed && ModChoices.Custom(_main.Settings, Ml)) { _ = FunkyPickedAsync(); return; }
        // a new player's "Build it yourself" starts from the required mods only
        if (p == BuildPick.Custom && !Installed && !ModChoices.Custom(_main.Settings, Ml))
            if (ModChoices.CoreOnly(_main.Settings, Ml) is { } core) ModChoices.Save(_main.Settings, Ml, core.Select(x => (x.Key, x.Value)));
        ApplyMode();
        SizeAgain();
    }

    private Border Card(UIElement content, bool selected, Action pick)
    {
        var b = new Border
        {
            Child = content, CornerRadius = new CornerRadius(14), Padding = selected ? new Thickness(13, 10, 13, 10) : new Thickness(14, 11, 14, 11),
            Margin = new Thickness(0, 0, 0, 8), Cursor = System.Windows.Input.Cursors.Hand,
            Background = selected ? Rgb(0x33, 0xF0, 0x4F, 0xD6) : Rgb(0x12, 0xFF, 0xFF, 0xFF),
            BorderBrush = selected ? Rgb(0xFF, 0xFF, 0x45, 0xD0) : Rgb(0x21, 0xFF, 0xFF, 0xFF),
            BorderThickness = new Thickness(selected ? 2 : 1),
        };
        b.MouseLeftButtonUp += (_, _) => pick(); // a button inside handles its own click (WPF marks it handled), so it never picks
        return b;
    }

    private FrameworkElement CardHead(string title, string? version, bool selected, bool installedTag)
    {
        var w = new WrapPanel();
        w.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        if (version is { Length: > 0 })
            w.Children.Add(new TextBlock { Text = version, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Rgb(0xFF, 0xD9, 0xD5, 0xE6), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        Border Tag(string text, Brush bg, Brush fg) => new()
        {
            Background = bg, CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "✓ " + text, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = fg },
        };
        if (selected) w.Children.Add(Tag(Loc.T("build.selected"), Rgb(0xFF, 0xFF, 0x45, 0xD0), Brushes.White));
        if (installedTag) w.Children.Add(Tag(Loc.T("build.installed"), Rgb(0x40, 0x50, 0xC8, 0x8C), Rgb(0xFF, 0x8F, 0xE0, 0xB0)));
        return w;
    }

    private TextBlock CardText(string t) => new()
    {
        Text = t, FontSize = 11, FontWeight = FontWeights.Light, Foreground = Rgb(0xFF, 0xB3, 0xAF, 0xC2), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
    };

    private async Task FunkyPickedAsync()
    {
        var s = _main.Settings;
        try { ModChoices.Save(s, Ml, Array.Empty<(string, bool)>()); s.PcMatch.Remove(Ml.Id); s.Save(); }
        catch (Exception ex) { Views.Dialog.Show(_main, PlayerError.Say(ex), Loc.T("build.funky"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        ApplyMode();
        SizeAgain();
        await GetMissingAsync();
    }

    private async Task OpenModListAsync()
    {
        // a player who has another build ("Current" 0.1.4): "Build it yourself" is chosen by the catalog's lists
        // (the new build's), kept as a draft for its install; the build in use and its MO2 profile stay as they are
        if (CustomDraftMode)
        {
            // the card is picked once the list is saved, not by opening it and closing it again
            if (Waiting(MatchState())) PickBuild(BuildPick.Custom); // the list is the player's own set, not the matched one
            if (!ShowCustomDraft()) return;
            PickBuild(BuildPick.Custom);
            Note(Loc.T("build.saved"));
            ApplyMode();
            return;
        }
        if (!ModsWindow.Show(_main, _main.Settings, Ml, custom: _pick == BuildPick.Custom)) return;
        Note(Loc.T("build.saved"));
        if (!Installed) _pick = ModChoices.Custom(_main.Settings, Ml) ? BuildPick.Custom : BuildPick.Funky;
        ApplyMode();
        SizeAgain();
        await GetMissingAsync();
    }

    /// <summary>the window's title names the build in use, in the words of its card.</summary>
    internal string BuildTitle() => Loc.T(ModChoices.Custom(_main.Settings, Ml) ? "build.custom" : "build.funky");

    /// <summary>a mod switched on that is not on disk is downloaded (asked first, with the size).</summary>
    private async Task GetMissingAsync()
    {
        var s = _main.Settings;
        if (!(Installed && !Updating)) return; // before the install the choice only says what the install downloads
        var mods = AddonService.ModsDir(s, Ml);
        var packs = new List<AddonFile>();
        if (Mo2Profile.IsNexusList(Ml) && Addons.Base(Ml.Id) is { } main) packs.Add(main);
        foreach (var kind in ModChoices.Kinds(Ml))
            if (Addons.OfKind(Ml.Id, kind) is { } p && AddonService.Prefs(s, p).On) packs.Add(p);
        var missing = packs.Select(p => (Pack: p, Mods: AddonService.Wanted(s, Ml, p, true).Where(x => x.Install.Type != "bundled" && !AddonService.IsCurrent(mods, x)).ToList()))
            .Where(x => x.Mods.Count > 0).ToList();
        var count = missing.Sum(x => x.Mods.Count);
        if (count == 0) return;
        var bytes = missing.SelectMany(x => x.Mods).Sum(x => x.Archive.Size + x.Archives.Sum(a => a.Size));
        if (Views.Dialog.Show(_main, Loc.F("build.get.ask", count, ModsWindow.Gb(bytes)), BuildTitle(), MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.Yes, Loc.T("build.get.yes"), Loc.T("build.get.no")) != MessageBoxResult.Yes)
        {
            AddTodo(ModsTodo(count, bytes, GetMissingAsync)); // "Later": it stays in sight
            return;
        }
        if (!DiskSpace.Confirm(_main, s, Ml, missing.Select(x => x.Pack))) return;
        BeginBusy();
        try
        {
            var progress = new UiProgress<string>(t => { ProgressText.Text = Loc.T("build.get.running"); LogLine.Text = t; });
            var errors = new List<string>();
            var left = new List<ManualItem>();
            foreach (var (pack, _) in missing)
            {
                AddonService.NewRun("mods switched on " + pack.AddonId);
                var r = await AddonService.InstallAsync(s, Ml, pack, level2: true, progress, _cts!.Token);
                if (r.NeedManual.Count > 0)
                {
                    new ManualDownloadWindow(r.NeedManual, s.DownloadsDir(Ml)) { Owner = _main }.ShowDialog();
                    if (r.NeedManual.Any(i => i.Done)) r = await AddonService.InstallAsync(s, Ml, pack, level2: true, progress, _cts!.Token);
                }
                errors.AddRange(r.Errors);
                left.AddRange(r.NeedManual.Where(i => !i.Done));
            }
            ProgressText.Text = errors.Count > 0 ? Failure(Loc.F("addon.errors", string.Join(Environment.NewLine, errors)), string.Join(Environment.NewLine, errors.Take(8)))
                : left.Count > 0 ? "" : Loc.T("build.get.done");
            if (left.Count > 0) AddTodo(ModsTodo(left.Count, left.Sum(i => i.Size), GetMissingAsync)); // not "translations"
        }
        catch (OperationCanceledException) { ProgressText.Text = Loc.T("inst.stopped"); }
        catch (Exception ex) { ProgressText.Text = Failure(PlayerError.Say(ex), NetErrors.Describe(ex)); }
        finally { await EndBusyAsync(); }
    }

    private Border Separator() => new() { Tag = "line", Height = 1, Background = (Brush)FindResource("Line"), Margin = new Thickness(0, 12, 0, 12) };

    /// <summary>One half of the Русский / English switch — a real button (mouse-up on a plain Border was lost after the install).</summary>
    private Button Segment(string text, bool selected, Action click)
    {
        var b = new Button
        {
            Content = text, Style = (Style)FindResource(selected ? "SegmentActive" : "SegmentButton"), // style v5: a segment
            Height = 32, MinWidth = 80, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0),
            FontSize = 13, FontWeight = FontWeights.SemiBold, IsEnabled = !_busy, // the selected (pink) one as bold as the other
        };
        b.Click += (_, _) => click();
        return b;
    }

    private void PickLang(string lang)
    {
        if (SideBlocked) { SeparateBuild.Plan(Ml, KindOf(Pick)).Lang = lang; RenderComposition(); return; } // the new build's, not Current's
        var ru = ForThisVersion(Packs(() => Addons.Russian(Ml.Id)));
        if (Installed && !Updating && ru != null) _pendingLang = lang == AppliedLang(ru) ? null : lang;
        else { _main.Settings.ModlistLang[Ml.Id] = lang; _main.Settings.Save(); }
        RenderComposition();
    }

    private void AdultClicked(AddonFile adult, bool want)
    {
        var s = _main.Settings;
        if (SideBlocked) { SeparateBuild.Plan(Ml, KindOf(Pick)).Adult = want; RenderComposition(); return; }
        if (!(Installed && !Updating))
        {
            // before the install: remember the wish; age confirmation and levels come right after the install.
            // During an update an untick also switches the current 18+ off, so the update does not put it back.
            if (want) s.AdultWanted.Add(Ml.Id); else { s.AdultWanted.Remove(Ml.Id); if (Updating) AddonService.Prefs(s, adult).On = false; }
            s.Save();
            RenderComposition();
            return;
        }
        // 0.1.21: switching 18+ off on a started game — saves made with it may lose the character's head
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

    /// <summary>HD planets: before the install only the wish is kept; installed — download / switch on, or switch off.</summary>
    private async Task ExtraClickedAsync(AddonFile hd, bool want)
    {
        var s = _main.Settings;
        if (SideBlocked) { SeparateBuild.Plan(Ml, KindOf(Pick)).Packs[hd.AddonId] = want; RenderComposition(); return; }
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
                var progress = new UiProgress<string>(t => { ProgressText.Text = Loc.T("comp.extra.working"); LogLine.Text = t; });
                AddonService.NewRun("pack " + hd.AddonId);
                var r = await AddonService.InstallAsync(s, Ml, hd, level2: false, progress, _cts!.Token);
                if (r.NeedManual.Count > 0)
                {
                    new ManualDownloadWindow(r.NeedManual, s.DownloadsDir(Ml)) { Owner = _main }.ShowDialog();
                    if (r.NeedManual.Any(i => i.Done)) r = await AddonService.InstallAsync(s, Ml, hd, level2: false, progress, _cts!.Token);
                }
                ProgressText.Text = r.Errors.Count > 0 ? Failure(Loc.F("addon.errors", string.Join(Environment.NewLine, r.Errors)), string.Join(Environment.NewLine, r.Errors.Take(8)))
                    : r.NeedManual.Any(i => !i.Done) ? ""
                    : Loc.T("comp.extra.on");
                // the voice-over has its own card (VoicePending); it was "translations not downloaded" for any pack
                if (!AddonService.IsVoice(Ml, hd) && r.NeedManual.Where(i => !i.Done).ToList() is { Count: > 0 } left)
                    AddTodo(ModsTodo(left.Count, left.Sum(i => i.Size), () => ExtraClickedAsync(hd, true)));
            }
        }
        catch (OperationCanceledException) { ProgressText.Text = Loc.T("inst.stopped"); }
        catch (Exception ex) { ProgressText.Text = Failure(PlayerError.Say(ex), NetErrors.Describe(ex)); }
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
            var progress = new UiProgress<string>(t => LogLine.Text = t);
            var r = await TranslationService.BuildAsync(s, Ml, progress, _cts!.Token);
            ProgressText.Text = r.Skipped ? Loc.T("trans.skipped")
                : r.Error != null ? Loc.F("trans.failed", r.Error)
                : Loc.F("trans.done", r.Made);
        }
        catch (OperationCanceledException) { ProgressText.Text = Loc.T("inst.stopped"); }
        catch (Exception ex) { ProgressText.Text = PlayerError.Say(ex); }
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
            // the language first: the profile is written by it (our Russian folders stayed on after "English")
            var was = _main.Settings.ModlistLang.TryGetValue(Ml.Id, out var old) ? old : null;
            _main.Settings.ModlistLang[Ml.Id] = lang;
            TranslationDeltaService.Forget();
            try { ProgressText.Text = await ApplyLanguageAsync(ru, lang); }
            catch { if (was == null) _main.Settings.ModlistLang.Remove(Ml.Id); else _main.Settings.ModlistLang[Ml.Id] = was; throw; }
            _main.Settings.Save();
            _pendingLang = null;
            SeparatorSwitch.Apply(_main.Settings, Ml); // our separators take the names of the new language
        }
        catch (Exception ex) { ProgressText.Text = PlayerError.Say(ex); }
        finally { await EndBusyAsync(); }
    }

    /// <summary>"ru": installs (or switches back on) the Russian pack; "en": switches it off. Returns the text to show.</summary>
    private async Task<string> ApplyLanguageAsync(AddonFile ru, string lang)
    {
        var s = _main.Settings;
        if (lang == "en")
        {
            var had = AddonService.Prefs(s, ru).On;
            AddonService.Disable(s, Ml, ru);
            AddonService.RenameForLanguage(s, Ml);
            return had ? Loc.T("comp.lang.done.en") : ""; // an English install had no translations, nothing to say
        }
        AddonService.RenameForLanguage(s, Ml);
        var progress = new UiProgress<string>(t => { ProgressText.Text = Loc.T("comp.lang.working"); LogLine.Text = t; });
        AddonService.NewRun("pack " + ru.AddonId);
        TranslationService.Last = null;
        var r = await AddonService.InstallAsync(s, Ml, ru, level2: false, progress, CancellationToken.None);
        // the translators' archives our translations need go into the same window (a switch to Russian without Premium)
        var translators = Mo2Profile.IsNexusList(Ml) ? TranslatorsToOffer() : new List<ManualItem>();
        if (r.NeedManual.Count + translators.Count > 0)
        {
            var list = r.NeedManual.Concat(translators).ToList();
            var win = new ManualDownloadWindow(list, s.DownloadsDir(Ml)) { Owner = _main };
            win.ShowDialog();
            foreach (var i in translators.Where(i => !i.Done)) _translatorsSkipped.Add(i.ArchiveName);
            if (list.Any(i => i.Done)) r = await AddonService.InstallAsync(s, Ml, ru, level2: false, progress, CancellationToken.None);
        }
        var lines = new List<string> { Loc.F("comp.lang.done.ru", Loc.Translations(r.Installed)) };
        if (Mo2Profile.IsNexusList(Ml) && TranslationDeltaService.LastSkipped > 0) lines.Add(Loc.F("inst.tr.skipped", TranslationDeltaService.LastSkipped));
        if (TranslationService.Last?.Error is { } names) lines.Add(Loc.F("trans.failed", names)); // never "done" in silence
        if (r.NeedManual.Count > 0) AddTodo(LangTodo(r.NeedManual.Count, ru));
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
            var done = ProgressText.Text; // "✓ The modlist is installed" and what is said under it stay; the language line goes below
            if (Mo2Profile.IsNexusList(Ml))
                ProgressText.Text = (done + "\n" + await ApplyLanguageAsync(ru, lang)).TrimEnd('\n'); // mods of the other language stay on disk, switched off
            else
            {
                AddonService.Prefs(s, ru).On = false; // the install just removed the pack's mods
                if (lang == "ru") ProgressText.Text = done + "\n" + await ApplyLanguageAsync(ru, "ru");
            }
        }
        // Neon Nights (Wabbajack install wipes extra mods): ticked optional packs go on top again — the Russian
        // voice-over only with the Russian version. Nexus-list modlists got theirs during the install itself.
        if (!Mo2Profile.IsNexusList(Ml))
            foreach (var (kind, pack) in Packs(() => Addons.Extras(Ml.Id).ToList()))
            {
                var p = ForThisVersion(pack);
                if (p == null || !AddonService.Prefs(s, p).On || (kind == "voice" && s.LangOf(Ml.Id) != "ru")) continue;
                var progress = new UiProgress<string>(t => { ProgressText.Text = Loc.T("comp.extra.working"); LogLine.Text = t; });
                AddonService.NewRun("pack " + p.AddonId);
                var r = await AddonService.InstallAsync(s, Ml, p, level2: false, progress, CancellationToken.None);
                if (r.NeedManual.Count > 0)
                {
                    new ManualDownloadWindow(r.NeedManual, s.DownloadsDir(Ml)) { Owner = _main }.ShowDialog();
                    if (r.NeedManual.Any(i => i.Done)) await AddonService.InstallAsync(s, Ml, p, level2: false, progress, CancellationToken.None);
                }
            }
        var adult = AdultInside ? null : ForThisVersion(Packs(() => Addons.Adult(Ml.Id)));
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
        CheckSummary.Visibility = Visibility.Collapsed; // not the last modlist's verdict while this one is checked
        CheckList.Children.Clear();
        CheckList.Children.Add(new TextBlock { Text = Loc.T("check.running"), Foreground = (Brush)FindResource("Muted") });
        ReinstallButton.IsEnabled = false;
        if (!_busy) ApplyMode(); // INSTALL as it is while checking, no "Log in" button under it
        try
        {
            // (support #1137): an archives folder left from a deleted build is let go before the check warns about it
            if (!_busy && _main.Settings.FreeDownloads(Ml)) ShowDownloads();
            _checks = await SystemCheck.RunAllAsync(_main.Settings, Ml, CancellationToken.None);
            if (DlcService.All(Ml).Count > 0 && checkedId == Ml.Id) RenderComposition(); // an expansion found or gone
        }
        catch (Exception ex)
        {
            _checks = new List<CheckItem> { new(CheckState.Error, PlayerError.Say(ex)) };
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
    /// iOS style: the summary counts only the checks — "All set" without numbers, or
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
            : "✓ " + Loc.T(AllSetKey(Mo2Profile.IsNexusList(Ml), WabbajackService.IsNexusLoggedIn));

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

    private bool IsNexusRow(CheckItem c) => c.State != CheckState.Ok && c.Title == Loc.T("check.nexus.no"); // a hint, not a stop

    private Border CheckRow(CheckItem c)
    {
        if (c.Tool != null || c.Admin != null || c.PickGame || c.Copies != null) return ToolRow(c);
        var error = c.State == CheckState.Error;
        var okState = c.State == CheckState.Ok;
        // a hint: a soft cyan plate, the title in the link colour (mockup 8, "Found 2 copies"); the Nexus login keeps its row
        if (!error && !okState && !string.IsNullOrEmpty(c.Hint) && !IsNexusRow(c)) return Plate(c.Title, c.Hint, null);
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

    /// <summary>For --shots (stage 1): any check row with test data.</summary>
    internal Border ShotCheckRow(CheckItem c) => CheckRow(c);

    /// <summary>For --shots: the "Run as administrator" row with test data (the button does nothing here).</summary>
    internal Border ShotAdminRow(string exe, string gameExe) =>
        ToolRow(new CheckItem(CheckState.Warning, Loc.F("admin.flag.title", gameExe),
            Loc.T("admin.flag.hint") + "\n" + AdminFlag.Steps(new AdminFlag.Found(exe, true, false)), Admin: new AdminFlag.Found("", false, false)));

    private async void Recheck_Click(object sender, RoutedEventArgs e)
    {
        await RunChecksAsync();
        // "Check again" is the player's click, so the Nexus login is checked again too (one file),
        // e.g. after buying Premium on the same account
        if (!_busy && Mo2Profile.IsNexusList(Ml) && WabbajackService.IsNexusLoggedIn)
        {
            NexusPremiumCheck.Forget();
            await CheckNexusLoginAsync(afterLogin: false, quiet: true);
            _main.RefreshNexus();
        }
    }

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
    internal Border ShotRow(CheckItem c) => CheckRow(c);
    internal Border ShotGameMissingRow(Modlist ml) =>
        ToolRow(new CheckItem(CheckState.Error, Loc.F("check.game.no", ml.Game), Loc.F("check.game.pick", ml.GameExe), PickGame: true));

    /// <summary>For --shots: "Found 2 copies" with test folders.</summary>
    internal Border ShotCopiesRow(Modlist ml) =>
        ToolRow(new CheckItem(CheckState.Warning, Loc.F("check.game.copies", 2, ml.Game), Loc.F("check.game.copies.hint", @"D:\Games\Starfield", ml.GameVersion),
            Copies: new() { new FoundGame(@"D:\Games\Starfield", ml.GameVersion), new FoundGame(@"E:\Games\Starfield", "1.15.222") }));

    /// <summary>"Mod archives will be saved to: …"; when some are already there (the other variant's folder, an
    /// earlier try), how much is on the disk and how much is left to download.</summary>
    private void ShowDownloads()
    {
        var ask = ++_sizeAsk; // a slower, older count never writes over the newer one
        var dir = _main.Settings.DownloadsDir(Ml);
        DownloadsText.Text = Loc.F("setup.downloads", dir);
        var ml = Ml; var s = _main.Settings;
        _ = Task.Run(() => Services.DiskSpace.Archives(s, ml)).ContinueWith(t =>
        {
            if (t.IsFaulted || ml.Id != Ml.Id || ask != _sizeAsk) return;
            const double gb = 1024.0 * 1024 * 1024;
            var get = t.Result.Get;
            AppLog.Write($"archives {ml.Id}: on disk {t.Result.HaveCount} ({t.Result.Have} bytes), to download {get} bytes, {dir}");
            // an installed build with nothing to update downloads nothing; archives deleted after
            // the install must not bring back "To download 56 GB" — only where the archives are kept
            if (DownloadsSizeHidden(s.IsInstalled(ml), s.IsInstalled(ml) && s.NeedsUpdate(ml), get)) return;
            // (Nova update): none of the needed archives on disk yet: still say how much will be downloaded
            if (t.Result.HaveCount == 0)
            {
                if (get > 0) DownloadsText.Text = Loc.F("setup.downloads.get", dir, (get >= gb ? (get / gb).ToString("0.#", Loc.Num) + (Loc.Lang == "en" ? " GB" : " ГБ")
                    : Math.Max(1, get / (1024 * 1024)).ToString(Loc.Num) + (Loc.Lang == "en" ? " MB" : " МБ")));
                return;
            }
            // under 1 GB in MB; nothing left: its own line
            string Size(long bytes) => bytes >= gb ? (bytes / gb).ToString("0.#", Loc.Num) + (Loc.Lang == "en" ? " GB" : " ГБ")
                : Math.Max(1, bytes / (1024 * 1024)).ToString(Loc.Num) + (Loc.Lang == "en" ? " MB" : " МБ");
            DownloadsText.Text = Loc.F((s.SharedDownloads(ml) ? "setup.downloads.shared" : "setup.downloads.have") + (get <= 0 ? ".none" : ""), dir,
                Loc.Count(t.Result.HaveCount, "архив", "архива", "архивов", "archive", "archives"), Size(t.Result.Have), Size(get));
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private int _sizeAsk;

    /// <summary>other mods are chosen before the install: "To download" is counted again.</summary>
    private void SizeAgain() { if (!Installed && !_busy) ShowDownloads(); }

    /// <summary>no "to download" size on the page of an installed build that has no update (tests 132).</summary>
    internal static bool DownloadsSizeHidden(bool installed, bool updating, long get) => installed && !updating && get > 0;

    private void ApplyFolder(string dir)
    {
        _main.Settings.SetInstallDir(Ml, dir);
        _main.Settings.FreeDownloads(Ml); // the archives follow the new folder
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
                var dl = new UiProgress<int>(p =>
                {
                    ProgressText.Text = Loc.F("inst.wj.download", p);
                    ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth * p / 100.0;
                });
                await WabbajackService.DownloadAsync(dl, CancellationToken.None);
            }
            catch (Exception ex)
            {
                ProgressText.Text = Failure(PlayerError.Say(ex), NetErrors.Describe(ex));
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
    internal void WaitForNexusLogin() => _waitingLogin = !WabbajackService.IsNexusLoggedIn;

    /// <summary>The Nexus login appeared or was removed (from any page): re-run the checks.</summary>
    public void NexusChanged(bool loggedIn)
    {
        if (loggedIn && _waitingLogin)
        {
            _waitingLogin = false;
            if (!_busy) ProgressText.Text = Loc.F("nexus.login.done", ContinueButtonName());
            if (!_busy) _ = CheckAfterLoginAsync();
        }
        if (!_busy) _ = RunChecksAsync();
    }

    /// <summary>right after the player's login, the check says whether files will download by themselves.</summary>
    private async Task CheckAfterLoginAsync()
    {
        await CheckNexusLoginAsync(afterLogin: true);
        _main.RefreshNexus();
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        // pressed while the check runs: wait for it; it found a stop (no game…), INSTALL turns grey with the reason and nothing starts
        if (_checking)
        {
            InstallButton.IsEnabled = false;
            while (_checking) await Task.Delay(200);
            ApplyMode();
            if (!InstallButton.IsEnabled) return;
        }
        if (SideBlocked) _ = InstallSeparateAsync();
        else if (Updating)
        {
            // an update in place that changes the set of mods to our own (the place of "Current" was taken, or it is
            // "Build it yourself"): the player is told first and can cancel
            if (SeparateBuild.CrossesOwnMods(_main.Settings, Ml) && Dialog.Show(_main, Loc.T("update.ownmods.ask"), Loc.T("update.ownmods.title"), MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No, Loc.T("gta.update"), Loc.T("inst.wj.reinstall.no")) != MessageBoxResult.Yes) return;
            _ = InstallAsync(_main.Settings.UpdateDir(Ml));
        }
        else if (Installed || Found) _ = VerifyAsync();
        else _ = InstallAsync();
    }

    private void Play_Click(object sender, RoutedEventArgs e) => _main.PlaySelected();

    /// <summary>the picked build into its own folder next to the one the player has. Big game files both hold
    /// byte for byte are shared (hard links), the rest is this build's own copy. Stopped at any step: the build the player had is
    /// in use again as it was, the card shows CONTINUE.</summary>
    private bool _spaceChecked;

    /// <summary>Installed, and "Build it yourself" is not: its mod list is a draft by the catalog's lists.</summary>
    private bool CustomDraftMode => Installed && ChoiceShown && !SeparateBuild.Installed(_main.Settings, Ml, SeparateBuild.Custom)
        && !SeparateBuild.Started(_main.Settings, Ml, SeparateBuild.Custom);

    private bool ShowCustomDraft()
    {
        var s = _main.Settings;
        var prev = Addons.CurrentFor;
        Addons.CurrentFor = Ml.Id; // the catalog's lists, not the pinned ones of the installed build
        try
        {
            var start = CustomStart(s, Ml);
            // a copy of the settings with the draft as the choice: the window reads it, nothing of it is saved
            var copy = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(s))!;
            copy.ModChoices.Remove(Ml.Id);
            if (start != null)
            {
                var diff = ModChoices.Items(copy, Ml).Where(i => !i.Core && i.DlcNeeded.Length == 0 && start.TryGetValue(i.Folder, out var on) && on != i.DefaultOn)
                    .ToDictionary(i => i.Folder, i => start[i.Folder], StringComparer.OrdinalIgnoreCase);
                if (diff.Count > 0) copy.ModChoices[Ml.Id] = diff;
            }
            return ModsWindow.Show(_main, copy, Ml, custom: true, draft: d => { s.CustomDraft[Ml.Id] = d; s.Save(); });
        }
        finally { Addons.CurrentFor = prev; }
    }

    /// <summary>What "Build it yourself" installs with, by the catalog's lists (tests 138): the player's draft, else the required
    /// mods only, else (no "core" list) the full set.</summary>
    internal static Dictionary<string, bool>? CustomStart(Settings s, Modlist m)
    {
        var prev = Addons.CurrentFor;
        Addons.CurrentFor = m.Id;
        try
        {
            if (s.CustomDraft.TryGetValue(m.Id, out var d) && d.Count > 0) return new Dictionary<string, bool>(d, StringComparer.OrdinalIgnoreCase);
            return ModChoices.CoreOnly(s, m);
        }
        finally { Addons.CurrentFor = prev; }
    }

    private async Task InstallSeparateAsync()
    {
        var s = _main.Settings;
        var kind = KindOf(Pick);
        var dir = SeparateBuild.NewDir(s, Ml, kind);
        // "Build it yourself" starts from the required mods only; the player switches the rest on in the mod list
        // (no "core" list yet: the player's choices as they are, the full set)
        // by the catalog's lists (CustomStart), never the pinned ones of the build the player has; the player's draft first
        var choices = kind == SeparateBuild.Custom && !SeparateBuild.Started(s, Ml, kind)
            ? CustomStart(s, Ml) ?? (s.ModChoices.TryGetValue(Ml.Id, out var c) ? new Dictionary<string, bool>(c, StringComparer.OrdinalIgnoreCase) : null) : null;
        if (kind == SeparateBuild.Custom) s.CustomDraft.Remove(Ml.Id);
        SeparateBuild.Begin(s, Ml, kind, dir, choices);
        try
        {
            // what it really takes on the disk, with the shared files and without (another disk), before anything starts
            var root = Path.GetPathRoot(Path.GetFullPath(dir)) ?? "C:\\";
            var full = DiskSpace.Needs(s, Ml).Where(x => x.Key.Equals(root, StringComparison.OrdinalIgnoreCase)).Sum(x => x.Value);
            var twinRoot = SeparateBuild.Twin(s, Ml)?.Invoke("") is { } tw ? Path.GetPathRoot(tw) : null;
            var shared = string.Equals(twinRoot, root, StringComparison.OrdinalIgnoreCase) ? SeparateBuild.Shareable(s, Ml) : 0;
            var real = Math.Max(0, full - shared);
            var free = new DriveInfo(root).AvailableFreeSpace;
            const long Gb = 1L << 30;
            string G(long b) => ((b + Gb / 2) / Gb).ToString();
            AppLog.Write($"build: {Ml.Id} {kind} into {dir}: about {G(full)} GB, shared {G(shared)} GB, free {G(free)} GB");
            if (free < real + 2 * Gb)
            {
                Dialog.Show(_main, Loc.F("build.side.nospace", root.TrimEnd('\\'), G(real), G(free)), Loc.T("disk.short.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                SeparateBuild.Back(s, Ml);
                ApplyMode();
                return;
            }
            if (Dialog.Show(_main, Loc.F("build.side.space", dir, G(real)), Loc.T("build.side.title"), MessageBoxButton.YesNo, MessageBoxImage.Question,
                    MessageBoxResult.Yes, Loc.T("setup.install"), Loc.T("inst.wj.reinstall.no")) != MessageBoxResult.Yes)
            {
                SeparateBuild.Back(s, Ml);
                ApplyMode();
                return;
            }
            FolderBox.Text = dir;
            AddonService.LinkTwin = SeparateBuild.Twin(s, Ml);
            AddonService.LinkedBytes = 0;
            _spaceChecked = true;
            try { await InstallAsync(); }
            finally { AddonService.LinkTwin = null; _spaceChecked = false; }
            AppLog.Write($"build: {Ml.Id} {kind}: {G(AddonService.LinkedBytes)} GB shared with the other build");
        }
        catch (Exception ex) { ProgressText.Text = PlayerError.Say(ex); }
        finally
        {
            if (Installed) SeparateBuild.Finished(s, Ml);
            else SeparateBuild.Back(s, Ml); // stopped: the build the player had, CONTINUE on the card
            FolderBox.Text = s.InstallDir(Ml);
            ApplyMode();
        }
    }

    private void Reinstall_Click(object sender, RoutedEventArgs e)
    {
        if (Updating) _ = VerifyAsync();
        else _ = InstallAsync();
    }

    private void BeginBusy()
    {
        _busyMl = _main.Selected;
        _busy = true;
        _todo.Clear(); // a new action: what it leaves is said at its end
        ContinueHint.Text = Loc.T("inst.continue");
        DoneTelegram.Visibility = Visibility.Collapsed;
        LogLine.Text = "";
        ProgressText.ClearValue(TextBlock.ForegroundProperty);
        DetailsLink.Visibility = DetailsText.Visibility = Visibility.Collapsed;
        _cts = new CancellationTokenSource();
        RecheckButton.IsEnabled = BrowseButton.IsEnabled = FolderBox.IsEnabled = false;
        CancelButton.Visibility = Visibility.Visible;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressPercent.Text = "";
        ProgressFill.Width = 0;
        _lastPct = 0;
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
        if (ProgressText.Text.Length == 0) ProgressPanel.Visibility = Visibility.Collapsed; // a card says it, no empty bar
        RenderTodo();
        await RunChecksAsync();
    }

    /// <summary>how far the running install got (0..1), kept for the bar after "Pause" or the limit.</summary>
    private double _lastPct;

    /// <summary>a stopped install (paused, the limit, waiting for the player): the line, and the bar on
    /// the percent it had reached, not empty.</summary>
    /// <summary>The green line over the check list when nothing stops the install: a Nexus modlist without the login yet says
    /// the PC is ready and the login is left (not "All set").</summary>
    internal static string AllSetKey(bool nexusList, bool loggedIn) => nexusList && !loggedIn ? "check.allset.nologin" : "check.allset";

    private System.Windows.Threading.DispatcherTimer? _waitTimer;

    /// <summary>Nexus asked to wait (its limit): until that time INSTALL / CONTINUE is grey (the install goes on by itself
    /// then); at that time the page is drawn again and the button works.</summary>
    internal bool NexusWaiting() => NexusWaitingAt(_main.Settings, DateTime.Now, this);

    internal static bool NexusWaitingAt(Settings s, DateTime now, SetupView? page = null)
    {
        if (s.NexusWaitUntil is not { } until || until <= now) return false;
        if (page != null && page._waitTimer == null)
        {
            page._waitTimer = new System.Windows.Threading.DispatcherTimer { Interval = until - now + TimeSpan.FromSeconds(1) };
            page._waitTimer.Tick += (_, _) => { page._waitTimer?.Stop(); page._waitTimer = null; page.ApplyMode(); };
            page._waitTimer.Start();
        }
        return true;
    }

    internal void ShowStopped(string text)
    {
        ProgressPanel.Visibility = Visibility.Visible;
        DoneTelegram.Visibility = Visibility.Collapsed;
        ProgressText.Text = text;
        ProgressText.ClearValue(TextBlock.ForegroundProperty);
        LogLine.Text = "";
        ContinueHint.Text = "";
        var part = InstallState.PercentOf(_main.Settings, Ml);
        ProgressPercent.Text = part > 0 ? $"{(int)(part * 100)}%" : "";
        Dispatcher.BeginInvoke(new Action(() => ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth * part), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private UiProgress<InstallProgress> MakeProgress() => new(p =>
    {
        if (p.Downloaded < 0) { if (!string.IsNullOrWhiteSpace(p.LogLine)) LogLine.Text = p.LogLine; NetLook(); return; } // text only, keep the bar
        ProgressText.Text = p.Total > 0 ? $"{p.Status} · {Loc.F("inst.downloaded", p.Downloaded, p.Total)}" : p.Status;
        NetLook();
        var pct = p.Total > 0 ? Math.Min(100, p.Downloaded * 100 / p.Total) : 0;
        if (p.Total > 0) _lastPct = pct / 100.0;
        ProgressPercent.Text = p.Total > 0 ? pct + "%" : "";
        ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth * pct / 100.0;
        if (!string.IsNullOrWhiteSpace(p.LogLine)) LogLine.Text = p.LogLine;
    });

    /// <summary>(sketch "Если пропал интернет"): while the connection is gone the title says so in orange, the line under it
    /// says the install goes on by itself; the bar stays where it was.</summary>
    private void NetLook()
    {
        if (AddonService.NetworkDown && _busy)
        {
            ProgressText.Text = Loc.T("inst.net.waiting");
            ProgressText.Foreground = (Brush)FindResource("PcWarning");
        }
        else ProgressText.ClearValue(TextBlock.ForegroundProperty);
    }

    private void DoneTelegram_Click(object sender, RoutedEventArgs e) => PlayService.OpenUrl(Catalog.TelegramRu); // shown in Russian only

    /// <summary>Shots: the progress panel with a status line and the line under it.</summary>
    /// <summary>a short answer on a page where the progress panel may be folded (before an install): it must show.</summary>
    internal void Note(string text)
    {
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.ClearValue(TextBlock.ForegroundProperty);
        ProgressText.Text = text;
        LogLine.Text = "";
        ApplyMode();
        ContinueHint.Text = ""; // not "the install goes on": none is running
    }

    /// <summary>Shots: a line under the progress text, as after a finished install.</summary>
    internal void ShotAppend(string line) => ProgressText.Text += "\n" + line;

    internal void ShotText(string status, string log)
    {
        ProgressPanel.Visibility = Visibility.Visible;
        DoneTelegram.Visibility = Visibility.Collapsed;
        ProgressText.Text = status;
        LogLine.Text = log;
        ProgressPercent.Text = "";
        ContinueHint.Text = "";
        ProgressFill.Width = 0;
    }

    /// <summary>Shots: the page while installing: "Pause", the bar, "you can close the launcher"; net = no connection (orange).</summary>
    internal void ShotBusy(string status, string log, double part, bool net = false)
    {
        ShotText(status, log);
        _busy = true;
        ApplyMode();
        CancelButton.Visibility = Visibility.Visible;
        CancelButton.Content = Loc.T("inst.pause");
        ContinueHint.Text = Loc.T("inst.continue");
        ProgressPercent.Text = $"{(int)(part * 100)}%";
        if (net) ProgressText.Foreground = (Brush)FindResource("PcWarning"); else ProgressText.ClearValue(TextBlock.ForegroundProperty);
        Dispatcher.BeginInvoke(new Action(() => ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth * part), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Shots: back to the page at rest after <see cref="ShotBusy"/>.</summary>
    /// <summary>--shots: the page while the check runs: INSTALL as it is, no second login button.</summary>
    internal void ShotChecking(bool on)
    {
        _checking = on;
        if (on)
        {
            CheckSummary.Visibility = Visibility.Collapsed;
            CheckList.Children.Clear();
            CheckList.Children.Add(new TextBlock { Text = Loc.T("check.running"), Foreground = (Brush)FindResource("Muted") });
        }
        else RenderChecks();
        ApplyMode();
    }

    internal void ShotIdle()
    {
        _busy = false;
        CancelButton.Visibility = Visibility.Collapsed;
        CancelButton.Content = Loc.T("setup.cancel");
        ProgressText.ClearValue(TextBlock.ForegroundProperty);
        ApplyMode();
        RenderComposition(); // what a shot laid down after the page opened (a profile copy) shows up
    }

    /// <summary>Shots: the progress panel as after a finished install ("Done!").</summary>
    internal void ShotDone()
    {
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.Text = Loc.T("inst.done");
        ProgressText.Foreground = (Brush)FindResource("Ok"); // as the real end (green, the modlist's name, PLAY here)
        LogLine.Text = $"{Ml.Title}, {Ml.Game}";
        DoneTelegramText.Text = Loc.T("inst.done.telegram");
        DoneTelegram.Visibility = Loc.Lang == "en" || AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible;
        Dispatcher.BeginInvoke(new Action(FillDone), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>the 18+ clothes did not build — the line and "Try again" (the install and the shots use this one).</summary>
    private void BodySlideFailed(bool heldAdult, bool notLoaded = false)
    {
        AddTodo(new("bodyslide", Loc.T(!heldAdult ? "inst.bodyslide.kept" : notLoaded ? "inst.bodyslide.notloaded" : "inst.bodyslide.held"), Loc.T("inst.bodyslide.retry"), () => InstallAsync()));
    }

    /// <summary>Shots: "Done" with the BodySlide failure line; null takes the line and the button away again.</summary>
    internal void ShotBodySlide(bool? heldAdult, bool notLoaded = false)
    {
        _todo.Clear();
        RenderTodo();
        ShotDone();
        if (heldAdult is { } h) BodySlideFailed(h, notLoaded);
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
    /// <summary>
    /// what the player still has to do before the install, in one
    /// window (<see cref="BeforeInstallWindow"/>): the 18+ question, the Nexus login, "18+ on Nexus", a path with non-Latin letters
    /// (0.1.23), missing game files (0.1.19) and low disk space. Nothing left: no window. False = closed, nothing is installed.
    /// </summary>
    private async Task<bool> BeforeInstallAsync(bool auto = false)
    {
        var s = _main.Settings;
        string? missing = null, key = null;
        if (GameFiles.Has(Ml))
        {
            GameInfo? game = null;
            try { game = await SystemCheck.FindGameAsync(Ml, CancellationToken.None); } catch { }
            if (game != null) // not found: the install itself says so
            {
                var r = await Task.Run(() => GameFiles.Check(Ml, game.Path));
                key = $"{Ml.Id}|{game.Path}|{game.Version}";
                if (r.Missing.Count > 0 && !s.GameFilesAccepted.Contains(key)) missing = GameFiles.Names(r.Missing);
            }
        }
        var plain = !Installed && !SystemCheck.IsPlainPath(s.InstallDir(Ml)) ? SystemCheck.PlainSuggestion(s.InstallDir(Ml), Ml) : null;
        var installed = Installed;
        var ok = BeforeInstallWindow.Ask(_main, auto, new BeforeInstallWindow.Context
        {
            S = s, M = Ml, PlainPath = plain, FilesMissing = missing, FilesKey = key,
            // a separate build counted its shared files already
            DiskShort = () =>
            {
                if (_spaceChecked) return null;
                try { var sh = DiskSpace.Check(s, Ml, null, installed); return sh.Count == 0 ? null : DiskSpace.Describe(sh); }
                catch (Exception ex) { AppLog.Write("disk check failed: " + ex.Message); return null; }
            },
            StartLogin = OpenNexusLoginAsync,
        });
        FolderBox.Text = s.InstallDir(Ml);
        if (!ok && auto)
        {
            AppLog.Write("before installing: the unfinished install needs the player first, it waits for the button");
            ShowStopped(Loc.F("inst.resume.needs", ContinueButtonName()));
            return false;
        }
        if (!ok) AppLog.Write("before installing: the window was closed, nothing is installed");
        RenderComposition(); // the 18+ answer may have changed the modlist
        return ok;
    }

    /// <summary>"Log in" in the "Before installing" window: Wabbajack (downloaded first for a new player) opens on its login.</summary>
    private async Task OpenNexusLoginAsync(IProgress<int> progress)
    {
        if (WabbajackService.FindGui() == null) await WabbajackService.DownloadAsync(progress, CancellationToken.None);
        _main.NexusAsked();
        PlayService.OpenWabbajackGui();
    }

    /// <summary>
    /// where the 18+
    /// pack is part of the modlist and some of its mods are wanted, every install and update asks first. A warning, not a choice
    /// of mods: "Cancel" stops the install. The same window says how to let Nexus give the adult files (else the install stops
    /// halfway: Nexus does not give them to an account with adult content hidden).
    /// </summary>

    /// <summary>one install at a time. The buttons stay live while the questions and the login check before it
    /// run, and "Повторить" pressed twice started two installs at once.</summary>
    private bool _installing;

    private async Task InstallAsync(string? updateDir = null, bool auto = false)
    {
        if (_installing || _busy) { AppLog.Write($"install {Ml.Id}: already running, the second press is ignored"); return; }
        _installing = true;
        try { await InstallOnceAsync(updateDir, auto); }
        finally { _installing = false; }
    }

    /// <summary>the modlist's lists are known and no archive is left to download (Mod Organizer comes from its own page).</summary>
    internal static bool NothingFromNexus(Settings s, Modlist m)
    {
        try { return Mo2Profile.IsNexusList(m) && Addons.Base(m.Id) is { Mods.Count: > 0 } && DiskSpace.FilesToGet(s, m) == 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private async Task InstallOnceAsync(string? updateDir, bool auto)
    {
        // Nexus asked to wait (its limit): not before its time
        if (_main.Settings.NexusWaitUntil is { } until && until > DateTime.Now)
        {
            ShowStopped(Loc.F("inst.limit.wait", until.ToString("HH:mm")));
            return;
        }
        // the 18+ question, the Nexus login, "18+ on Nexus", the folder path, the game files and the
        // disk space in one window, only what is not done yet; closed = nothing is installed. Continued by itself at the launcher's
        // start: no window pops up; if something needs the player, the page says so and waits for the button.
        if (!await BeforeInstallAsync(auto)) return;
        // the folder was changed in an older launcher or in that window: the archives go with it
        if (updateDir == null && _main.Settings.FreeDownloads(Ml)) ShowDownloads();
        // Wabbajack's install over the player's own install erases what is not in the list; ask first, Cancel by default
        var overOwn = false;
        if (!Mo2Profile.IsNexusList(Ml) && Ml.Installer != "gta" && updateDir == null && !_main.Settings.Interrupted(Ml)
            && InstallService.HoldsModlist(_main.Settings.InstallDir(Ml)))
        {
            if (!InstallService.OwnInstall(_main.Settings, Ml)) { ProgressText.Text = Loc.T("inst.wj.overinstall"); return; }
            if (Dialog.Show(_main, Loc.T("inst.wj.reinstall.text"), Loc.T("inst.wj.reinstall.title"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                    MessageBoxResult.No, Loc.T("inst.wj.reinstall.yes"), Loc.T("inst.wj.reinstall.no")) != MessageBoxResult.Yes) return;
            overOwn = true;
        }
        // (Cyberpunk 2.51 test): every mod is already here: Nexus is not asked and no test file is downloaded
        var asked = Ml;
        if (!await Task.Run(() => NothingFromNexus(_main.Settings, asked)))
        {
            if (!await NexusReachableAsync()) return; // stage 1: seconds, not 8.5 minutes on the first file
            if (!await CheckNexusLoginAsync(afterLogin: false, quiet: auto)) return; // the login checked before the install, not after 325 files
        }
        BeginBusy();
        // this install goes on by itself at the next start of the launcher until it ends, is paused or
        // stops for a reason the player has to fix (not for a separate build: its stop brings the player's build back)
        var tracked = !_spaceChecked;
        if (tracked) InstallState.Set(_main.Settings, Ml, InstallState.Run, updateDir);
        _pausing = false;
        CancelButton.Content = Loc.T("inst.pause");
        var firstInstall = !Installed; // an update of an installed modlist is not "the first install"
        // a reinstall of "Current" stays its own version (it is no update)
        var keepVersion = Installed && !Updating ? _main.Settings.InstalledVersion(Ml) : null;
        _translatorsSkipped.Clear(); // a new install asks for the translators' archives again
        if (firstInstall && Ml.Installer != "gta") _main.Settings.MarkStarted(Ml); // 0.1.27: a stop shows CONTINUE, not "someone else's"
        var statsUpd = keepVersion == null && Installed; // statistics: an update of an installed modlist
        Stats.Send(statsUpd ? "update_start" : "install_start", Ml.Id);
        InstallOutcome? statsLast = null;
        try
        {
            while (true)
            {
                var nexus = Mo2Profile.IsNexusList(Ml);
                if (nexus) updateDir = null; // a Nexus-list modlist updates in place: only changed mods are downloaded again
                var (outcome, code, manual) = nexus
                    ? await NexusInstallService.RunAsync(_main.Settings, Ml, MakeProgress(), _cts!.Token)
                    : await InstallService.RunAsync(_main.Settings, Ml, MakeProgress(), _cts!.Token, updateDir, overOwn);
                _lastInstallOk = outcome == InstallOutcome.Success; // the expansion's mods stay only after a full install
                statsLast = outcome;
                if (outcome == InstallOutcome.NeedsManualDownloads && OpenManualDownloads())
                    continue; // everything was downloaded by hand — run the install again
                // only translators' archives are missing (a free account): the same window, can be skipped;
                // anything downloaded there: the install runs again and puts those translations in
                if (outcome == InstallOutcome.Success && nexus && TranslatorsToOffer().Count > 0 && OpenManualDownloads())
                    continue;
                var s = _main.Settings;
                if (tracked) InstallState.After(s, Ml, outcome, _pausing, nexus && AddonService.RateLimited && !_pausing, updateDir, _lastPct);
                if (tracked && nexus && AddonService.RateLimited && !_pausing) _main.ResumeAfterLimit(); // goes on by itself after Nexus' time
                if (_reloginAfter) { ProgressText.Text = Loc.F("inst.relogin", ContinueButtonName()); break; } // a new Nexus login first
                if (outcome == InstallOutcome.Success)
                {
                    if (updateDir != null)
                    {
                        // keep the old working version; the new one becomes current
                        s.Previous[Ml.Id] = new PreviousInstall { Dir = s.InstallDir(Ml), Version = s.InstalledVersion(Ml) ?? "" };
                        s.InstallDirs[Ml.Id] = updateDir;
                        FolderBox.Text = updateDir;
                    }
                    s.MarkInstalled(Ml, s.InstallDir(Ml), updateDir == null && keepVersion is { Length: > 0 } kv ? kv : Ml.Version);
                }
                ProgressText.Text = outcome switch
                {
                    InstallOutcome.Success when updateDir != null => Loc.F("inst.update.done", Loc.Ver(Ml.Version)),
                    InstallOutcome.Success => Loc.T("inst.done"),
                    InstallOutcome.NeedsManualDownloads => "", // the card (ManualLeft)
                    InstallOutcome.Cancelled when _pausing => Loc.F("inst.paused", ContinueButtonName()),
                    InstallOutcome.Cancelled => Loc.T("inst.stopped"),
                    // stage 1: an outdated login and the Nexus limit — one plain line, then the other errors if any
                    _ when nexus && AddonService.LoginExpired =>
                        Loc.F("inst.login.expired", AddonService.LoginExpiredFiles, ContinueButtonName()) + OtherErrors("addon.err.expired"),
                    _ when nexus && AddonService.RateLimited =>
                        Loc.F("inst.limit.wait", (s.NexusWaitUntil ?? DateTime.Now + InstallState.LimitWait).ToString("HH:mm")) + OtherErrors("addon.err.limit"),
                    // no connection to Nexus' file server — one plain line instead of a list of files
                    _ when nexus && AddonService.NetworkDownFiles > 0 && NexusInstallService.LastErrors.Count == AddonService.NetworkDownFiles =>
                        Loc.F("inst.net.down", AddonService.NetworkDownFiles, ContinueButtonName()),
                    _ when nexus && NexusInstallService.LastErrors.Count > 0 =>
                        Loc.F("addon.errors", string.Join(Environment.NewLine, NexusInstallService.LastErrors.Take(8))),
                    _ => Loc.F("inst.failed", code),
                };
                // (the report's summary): the last problem, as the player saw it
                if (outcome is not InstallOutcome.Success and not InstallOutcome.Cancelled)
                    ReportSummary.Problem(_main.Settings, Ml, updateDir != null ? Services.Build.Ui.T("обновление сборки", "modlist update") : Services.Build.Ui.T("установка", "install"), ProgressText.Text);
                if (outcome == InstallOutcome.Failed) // 0.1.27: an SSL failure gets plain steps, the raw text goes under "More"
                    ProgressText.Text = Failure(ProgressText.Text, nexus ? string.Join(Environment.NewLine, NexusInstallService.LastErrors.Take(8))
                        : InstallService.LastNetError ?? $"Wabbajack exit code {code}");
                // translations that could not be put in: those mods stay English, the modlist works
                // with a Russian pack the line comes after it (ApplyLanguageAsync): only then the number is the real one
                if (outcome == InstallOutcome.Success && nexus && TranslationDeltaService.LastSkipped > 0
                    && ForThisVersion(Packs(() => Addons.Russian(Ml.Id))) == null)
                    ProgressText.Text += "\n" + Loc.F("inst.tr.skipped", TranslationDeltaService.LastSkipped);
                // the 18+ clothes did not build: the first time the 18+ pack stays off, a rebuild keeps the old clothes
                if (outcome == InstallOutcome.Success && nexus && OnPcBuild.Last is { Failed: true } bs) BodySlideFailed(bs.HeldAdult, OnPcBuild.NotLoaded(s, Ml));
                // installed without the voice-over (not downloaded): it plays; the card under the line says it
                if (outcome == InstallOutcome.NeedsManualDownloads) ManualLeft(manual);
                // (the Starfield test): the journal says how the install ended
                AppLog.Write($"install {Ml.Id}: {outcome}{(code != 0 ? $", code {code}" : "")}{(manual > 0 ? $", {manual} to download by hand" : "")}"
                    + (outcome == InstallOutcome.Success && AddonService.VoicePending(s, Ml) ? ", the voice-over is not downloaded" : ""));
                if (outcome == InstallOutcome.Success)
                {
                    // a new player's first install is the card he picked ("Funky's modlist" or "Make it
                    // yours"), marked "Installed" there; "Current" stays for a modlist installed before the cards or an older version
                    if (firstInstall && ModChoices.HasChoice(Ml) && !s.ActiveBuild.ContainsKey(Ml.Id))
                    {
                        s.ActiveBuild[Ml.Id] = ModChoices.Custom(s, Ml) ? SeparateBuild.Custom : SeparateBuild.Funky;
                        s.Save();
                        ApplyMode();
                    }
                    // (sketch 4): "✓ The modlist is installed" in green, PLAY right on this page
                    ProgressText.Foreground = (Brush)FindResource("Ok");
                    FillDone();
                    LogLine.Text = $"{Ml.Title}, {Ml.Game}";
                    DoneTelegramText.Text = Loc.T("inst.done.telegram");
                    DoneTelegram.Visibility = Loc.Lang == "en" || AppConfig.NexusEdition ? Visibility.Collapsed : Visibility.Visible; // Russian channel: RU only; none in the Nexus version
                    try { await AfterInstallAsync(); }
                    catch (Exception ex) { ProgressText.Text += "\n" + PlayerError.Say(ex); }
                    LogLine.Text = ""; // "Building the Russian names…" stayed under "You can play" after they were built
                    // the subscribe window never covers PLAY: it waits for the next start of the launcher, after the first PLAY
                    if (firstInstall && !AppConfig.NexusEdition) { _main.Settings.SubscribePending.Add(Ml.Id); _main.Settings.Save(); }
                }
                break;
            }
            if (statsLast == InstallOutcome.Success) Stats.Send(statsUpd ? "update_done" : "install_done", Ml.Id);
            else Stats.Send("install_error", Ml.Id, Stats.Step(statsUpd, statsLast == InstallOutcome.Cancelled ? "cancel" : statsLast == InstallOutcome.NeedsManualDownloads ? "manual" : "install"));
        }
        catch (GameCheckException ex)
        {
            Stats.Send("install_error", Ml.Id, Stats.Step(statsUpd, "check"));
            if (tracked) InstallState.Set(_main.Settings, Ml, InstallState.Stopped, updateDir);
            ProgressText.Text = ex.Message;
            ReportSummary.Problem(_main.Settings, Ml, Services.Build.Ui.T("проверка перед установкой", "the check before installing"), ex.Message);
        }
        catch (Exception ex)
        {
            Stats.Send("install_error", Ml.Id, Stats.Step(statsUpd, Stats.StepOf(ex)));
            if (tracked) InstallState.Set(_main.Settings, Ml, InstallState.Stopped, updateDir);
            ProgressText.Text = Failure(PlayerError.Say(ex), NetErrors.Describe(ex));
            ReportSummary.Problem(_main.Settings, Ml, "установка", ex.Message);
        }
        finally
        {
            CancelButton.Content = Loc.T("setup.cancel");
            await EndBusyAsync();
        }
        if (_reloginAfter)
        {
            // (support #581): the player asked for a new Nexus login in the manual window: Wabbajack's old login is
            // forgotten and the usual login starts (in Wabbajack); once the launcher sees it, INSTALL downloads by itself
            _reloginAfter = false;
            Relogin();
        }
    }

    /// <summary>forget Wabbajack's login and start the usual login (only once the player agreed to log in now).</summary>
    private void Relogin()
    {
        if (!NexusLoginWindow.Ask(_main)) return;
        try { WebProfile.ForgetWabbajackLogin(); } catch (Exception ex) { AppLog.Write("nexus: could not forget the login: " + ex.Message); }
        NexusPremiumCheck.Forget();
        _main.RefreshNexus();
        _main.NexusAsked();
        StartNexusLogin();
    }

    /// <summary>
    /// the Nexus login check — one small file of this modlist through Wabbajack, after the
    /// player's click (Log in, Install). Says the result on the page; false = the player chose not to go on now.
    /// </summary>
    private async Task<bool> CheckNexusLoginAsync(bool afterLogin, bool quiet = false)
    {
        if (!Mo2Profile.IsNexusList(Ml) || !WabbajackService.IsNexusLoggedIn) return true;
        var known = NexusPremiumCheck.Current;
        NexusPremium r;
        if (known != NexusPremium.Unknown) r = known;
        else
        {
            ProgressPanel.Visibility = Visibility.Visible;
            ProgressPercent.Text = "";
            ContinueHint.Text = "";
            ProgressText.Text = Loc.T("nexus.check.running");
            NexusButton.IsEnabled = InstallButton.IsEnabled = false;
            try { r = await NexusPremiumCheck.CheckAsync(_main.Settings, Ml, CancellationToken.None); }
            catch (Exception ex) { AppLog.Write("Nexus login check: " + ex.Message); r = NexusPremium.Failed; }
            finally { NexusButton.IsEnabled = true; ApplyMode(); }
        }
        switch (r)
        {
            case NexusPremium.Yes:
                ProgressText.Text = Loc.T("nexus.check.yes");
                return true;
            case NexusPremium.Failed:
                ProgressText.Text = Loc.T("nexus.check.failed");
                return true;
            case NexusPremium.Expired:
                // stage 1: Wabbajack's login is outdated (401): every file would fail, so a new login first
                ProgressText.Text = Loc.T("nexus.check.expired");
                if (quiet) return true;
                if (Dialog.Show(_main, Loc.T("nexus.check.expired.text"), Loc.T("nexus.check.expired.title"), MessageBoxButton.YesNo,
                        MessageBoxImage.Warning, MessageBoxResult.Yes, Loc.T("manual.relogin"), Loc.T("addon.cancel")) == MessageBoxResult.Yes)
                    Relogin();
                return false;
            case NexusPremium.No:
                ProgressText.Text = Loc.T("nexus.check.no");
                if (quiet) return true;
                // "Slow download" is explained once; "Log in again" stays in the manual window for a
                // player with Premium whose login is not the right one
                if (_main.Settings.NoPremiumExplained) { AppLog.Write("Nexus login without Premium: explained before, not asked again"); return true; }
                _main.Settings.NoPremiumExplained = true;
                _main.Settings.Save();
                if (afterLogin)
                {
                    // the same step: the free account's own login, on the site in the launcher's browser (the manual window uses it)
                    var a = Dialog.Show(_main, Loc.T("nexus.check.no.login.text"), Loc.T("nexus.check.no.title"), MessageBoxButton.YesNoCancel,
                        MessageBoxImage.Information, MessageBoxResult.Yes, Loc.T("nexus.check.site"), Loc.T("manual.relogin"));
                    if (a == MessageBoxResult.Yes) OpenNexusSiteLogin();
                    else if (a == MessageBoxResult.No) Relogin();
                    return true;
                }
                var b = Dialog.Show(_main, Loc.T("nexus.check.no.install.text"), Loc.T("nexus.check.no.title"), MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Information, MessageBoxResult.Yes, Loc.T("nexus.check.go"), Loc.T("manual.relogin"));
                if (b == MessageBoxResult.No) { Relogin(); return false; }
                return b == MessageBoxResult.Yes;
            default:
                return true; // nothing to check (every file downloaded already)
        }
    }

    /// <summary>
    /// Stage 1: on "Install", a short check that Nexus answers (only modlists whose mods come from
    /// Nexus). No answer: say so at once — check again, go on anyway, or cancel.
    /// </summary>
    private async Task<bool> NexusReachableAsync()
    {
        if (Ml.Game.Contains("Sims", StringComparison.OrdinalIgnoreCase)) return true; // CurseForge, not Nexus
        while (true)
        {
            ProgressPanel.Visibility = Visibility.Visible;
            ProgressPercent.Text = "";
            ContinueHint.Text = "";
            ProgressText.Text = Loc.T("nexus.reach.running");
            NexusButton.IsEnabled = InstallButton.IsEnabled = false;
            bool ok;
            try { ok = await PreInstall.NexusReachableAsync(CancellationToken.None); }
            finally { NexusButton.IsEnabled = true; ApplyMode(); }
            if (ok) { ProgressText.Text = ""; return true; }
            // no question any more: the install starts and waits for the connection by itself
            AppLog.Write("Nexus connection check: no answer, the install starts and waits for the connection");
            ProgressText.Text = "";
            return true;
        }
    }

    /// <summary>Stage 1: the errors of the run other than the lines of one reason (its line is said above them).</summary>
    private static string OtherErrors(string key)
    {
        var tail = Loc.F(key, "");
        var rest = NexusInstallService.LastErrors.Where(e => !e.EndsWith(tail, StringComparison.Ordinal)).Take(8).ToList();
        return rest.Count == 0 ? "" : "\n\n" + Loc.F("addon.errors", string.Join(Environment.NewLine, rest));
    }

    /// <summary>the Nexus site's login page in the launcher's own browser (the same profile as the manual download window).</summary>
    private void OpenNexusSiteLogin()
    {
        if (AppConfig.NexusEdition) return;
        try { new BrowserWindow(NexusSiteLogin) { Owner = _main }.Show(); }
        catch (Exception ex) { AppLog.Write("nexus: the site login did not open: " + ex.Message); PlayService.OpenUrl(NexusSiteLogin); }
    }

    private const string NexusSiteLogin = "https://users.nexusmods.com/auth/sign_in";

    /// <summary>"Log in again" was pressed in the manual download window of this install.</summary>
    private bool _reloginAfter;
    private bool _lastInstallOk;
    private bool _dlcRunning;

    /// <summary>the player agreed to switch on the mods of an expansion found in the game. A copy of the profile
    /// (lists, INIs, saves) first, then the usual install downloads only what is missing and rebuilds our plugins; only a full
    /// install keeps the new profile, anything less puts the copy back (nothing half on).</summary>
    /// <summary>The careful mods of an expansion: apart under the question, unticked, each with its reason; null when none.</summary>
    internal static StackPanel? CarefulPanel(Modlist m, string id, List<(string Folder, CheckBox Box)> boxes)
    {
        var careful = DlcService.Careful(m, id);
        if (careful.Count == 0) return null;
        var extra = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        extra.Children.Add(new TextBlock { Text = Loc.T("dlc.careful"), FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        foreach (var (folder, title, why) in careful)
        {
            var row = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
            var cb = new CheckBox { Content = title, IsChecked = false, FontSize = 13 };
            row.Children.Add(cb);
            if (why.Length > 0) row.Children.Add(new TextBlock { Text = why, FontSize = 12, FontWeight = FontWeights.Light, TextWrapping = TextWrapping.Wrap, Opacity = 0.8, Margin = new Thickness(22, 1, 0, 0) });
            extra.Children.Add(row);
            boxes.Add((folder, cb));
        }
        return extra;
    }

    /// <summary>--shots: the two expansion rows of the Install page (found: switch on; the copy: put back) with sample values.</summary>
    /// <summary>rows of this page as they are drawn (title, hint, a button), for states hard to reach.</summary>
    internal FrameworkElement ShotRows(params (string Title, string Hint, string? Button)[] rows)
    {
        var p = new StackPanel();
        foreach (var (title, hint, button) in rows)
        {
            if (p.Children.Count > 0) p.Children.Add(Separator());
            var row = Row(title, hint, out var right);
            if (button != null) right.Child = new Button { Content = button, Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), FontSize = 13 };
            p.Children.Add(row);
        }
        return p;
    }

    internal FrameworkElement ShotDlcRows(string name, int mods, string when, Modlist? m = null)
    {
        var p = new StackPanel();
        var drow = Row(Loc.F("dlc.offer", name, mods), Loc.T("dlc.offer.hint"), out var dright);
        dright.Child = new Button { Content = Loc.T("dlc.enable"), Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), FontSize = 13 };
        p.Children.Add(drow);
        p.Children.Add(Separator());
        var urow = Row(Loc.T("dlc.undo.title"), Loc.F("dlc.undo.hint", when), out var uright);
        uright.Child = new Button { Content = Loc.T("dlc.undo"), Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), FontSize = 13 };
        p.Children.Add(urow);
        p.Children.Add(Separator());
        var arow = Row(Loc.T("dlc.aside.title"), Loc.T((m ?? Ml).Mo2LocalSaves ? "dlc.aside.hint" : "dlc.aside.hint.game"), out var aright);
        aright.Child = new Button { Content = Loc.T("dlc.aside.open"), Style = (Style)FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(14, 0, 14, 0), FontSize = 13 };
        p.Children.Add(arow);
        return p;
    }

    public async Task EnableDlcAsync(string id)
    {
        var s = _main.Settings;
        if (_busy || _dlcRunning || !Installed) return;
        if (AddonService.Mo2Running(s, Ml)) { ProgressText.Text = Loc.T("addon.err.mo2"); return; }
        var name = DlcService.NameOf(Ml, id);
        // mods with quests or scripts are better switched on in a new game — apart, unticked, with the reason
        var boxes = new List<(string Folder, CheckBox Box)>();
        var extra = CarefulPanel(Ml, id, boxes);
        if (Dialog.Show(_main, Loc.F("dlc.offer.text", name, DlcService.ModsNeeding(Ml, id)), Loc.F("dlc.offer", name, DlcService.ModsNeeding(Ml, id)),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes, Loc.T("dlc.enable"), Loc.T("addon.cancel"), extra: extra) != MessageBoxResult.Yes) return;
        _dlcRunning = true;
        _lastInstallOk = false;
        DlcService.Pending? pending = null;
        try
        {
            pending = DlcService.BeginEnable(s, Ml, id, boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Folder));
            await InstallAsync();
        }
        finally
        {
            if (pending != null)
            {
                string? failed = null;
                try { DlcService.EndEnable(s, Ml, pending, _lastInstallOk); }
                catch (Exception ex) { AppLog.Write("dlc: could not put the copy back: " + ex.Message); failed = DlcService.MoveErrorText(ex, "move.busy.profile"); }
                // not "the modlist stayed as it was" when the profile could not be put back
                if (failed != null) ProgressText.Text = failed;
                else if (!_lastInstallOk) ProgressText.Text = Loc.T("dlc.enable.back");
            }
            _dlcRunning = false;
            RenderComposition();
        }
    }

    private void UndoDlc()
    {
        var s = _main.Settings;
        if (_busy) return;
        ProgressPanel.Visibility = Visibility.Visible; // on a page with no install shown the panel is folded, the answer must show
        if (AddonService.Mo2Running(s, Ml)) { ProgressText.Text = Loc.T("addon.err.mo2"); return; }
        try { ProgressText.Text = DlcService.Undo(s, Ml) ? Loc.T("dlc.undo.done") : ""; }
        catch (Exception ex) { AppLog.Write("dlc undo: " + ex.Message); ShowStopped(DlcService.MoveErrorText(ex, "move.busy.profile")); } // the panel may be folded here, the line must show
        RenderComposition();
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

    /// <summary>translators' archives skipped in this install are not asked for again (that mod stays in English).</summary>
    private readonly HashSet<string> _translatorsSkipped = new(StringComparer.OrdinalIgnoreCase);
    private List<ManualItem> TranslatorsToOffer() =>
        TranslationDeltaService.LastManual.Where(i => !_translatorsSkipped.Contains(i.ArchiveName)).ToList();

    /// <summary>Shows the manual download window. True = every missing file is now downloaded.</summary>
    private bool OpenManualDownloads()
    {
        if (Mo2Profile.IsNexusList(Ml))
        {
            // the mods' own files first, then the translators' archives (RU+) the player has not skipped yet
            var list = NexusInstallService.LastManual.Concat(TranslatorsToOffer()).ToList();
            if (list.Count == 0) return false;
            var w = new ManualDownloadWindow(list, _main.Settings.DownloadsDir(Ml)) { Owner = _main, CanRelogin = true };
            w.ShowDialog();
            _reloginAfter = w.ReloginAsked;
            foreach (var i in list.Where(i => i.Optional && !i.Done)) _translatorsSkipped.Add(i.ArchiveName);
            return w.AllDone && (NexusInstallService.LastManual.Count > 0 || w.AnyOptionalDone);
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
        // the check left nothing in the journal, so nobody could tell from a report whether it ran and how it ended
        var name = $"verify files {Ml.Id}";
        AppLog.Write($"{name}: started, {_main.Settings.InstallDir(Ml)}{(adopting ? ", a folder the launcher did not install" : "")}");
        try
        {
            bool ok; int problems, ignored = 0;
            // an older installed version whose lists are neither on disk nor in the history is never checked
            // against the newer version's lists (that would call its own mods wrong): said plainly, nothing is changed
            if (Mo2Profile.IsNexusList(Ml) && ModlistRollback.ListsUnknown(_main.Settings, Ml)
                && !await ModlistRollback.FillMissingListsAsync(_main.Settings, Ml, _cts!.Token))
            {
                ProgressText.Text = Loc.F("inst.verify.nolists", Loc.Ver(_main.Settings.InstalledVersion(Ml)));
                AppLog.Write($"{name}: not checked, the lists of the installed version are unknown");
                return;
            }
            if (Mo2Profile.IsNexusList(Ml))
            {
                var (good, missing, count) = await Task.Run(() => NexusInstallService.Verify(_main.Settings, Ml));
                ok = good; problems = missing.Count;
                AppLog.Write($"{name}: {NexusInstallService.VerifyLine(count, missing)}");
                if (!good) LogLine.Text = string.Join(", ", missing.Take(10));
            }
            else
            {
                (ok, problems, ignored) = await InstallService.VerifyAsync(_main.Settings, Ml, MakeProgress(), _cts!.Token);
                AppLog.Write($"{name}: {(ok ? "ok" : "problems")}, files that differ {problems}, changed by playing {ignored}");
            }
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
            AppLog.Write($"{name}: stopped by the player");
        }
        catch (Exception ex)
        {
            ProgressText.Text = Failure(PlayerError.Say(ex), NetErrors.Describe(ex));
            AppLog.Write($"{name}: failed, {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            await EndBusyAsync();
        }
    }

    /// <summary>"Pause" was pressed (an install): it stops, keeps what is downloaded and does not go on by itself.</summary>
    private bool _pausing;

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _pausing = Equals(CancelButton.Content, Loc.T("inst.pause"));
        if (_pausing) AppLog.Write($"install {Ml.Id}: paused by the player");
        _cts?.Cancel();
    }

    /// <summary>
    /// the launcher was closed (or the PC restarted) in the middle of an install or an update: at the next
    /// start it goes on by itself. Not after "Pause", not while the game runs, not before Nexus' limit is over, never a window: if
    /// something needs the player (the Nexus login, the 18+ question), the page says so and waits for the button.
    /// </summary>
    internal async Task ResumeAsync()
    {
        var s = _main.Settings;
        var (kind, dir) = InstallState.Of(s, Ml);
        if (kind != InstallState.Run || _busy) return;
        AppLog.Write($"install {Ml.Id}: unfinished, continued by itself at the launcher's start");
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.Text = Loc.T("inst.resuming");
        if (Updating) await InstallAsync(Mo2Profile.IsNexusList(Ml) ? null : dir ?? s.UpdateDir(Ml), auto: true);
        else if (!Installed) await InstallAsync(auto: true);
        else InstallState.Clear(s, Ml); // installed meanwhile (an older launcher, by hand): nothing to go on with
    }
}
