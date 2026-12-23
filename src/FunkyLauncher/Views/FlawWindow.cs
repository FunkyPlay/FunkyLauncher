// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FunkyLauncher.Core;
using FunkyLauncher.Services;
using Microsoft.Win32;

namespace FunkyLauncher.Views;

/// <summary>
/// "Report a flaw" window (free, 0.1.15): "What's wrong?" + one screenshot (a file / the clipboard / the last Funky Screen
/// shot), what is sent, a support plate, the consent line, Cancel / Send → "Thanks". Look: the design team's approved
/// mock-up; texts: we + we (Сообщить о недочёте — тексты).
/// </summary>
public sealed class FlawWindow : Window
{
    private static FlawWindow? _open;
    private readonly Settings _s;
    private readonly Modlist _m;
    private readonly TextBox _box;
    private readonly Border _shot;
    private readonly TextBlock _shotHint;
    private readonly TextBlock _status;
    private readonly Button _send;
    private readonly Border _frame;
    private string? _picture;
    /// <summary>0.1.16: "flaw" (a modlist flaw) or "mod" (suggest a mod for the modlist).</summary>
    private string _kind = "flaw";
    private readonly TextBox _modName = Line1(200);
    private readonly TextBox _modUrl = Line1(300);
    private readonly StackPanel _modPanel = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock _whatLabel = Label("", 16);
    private readonly TextBlock _placeholder = new() { FontSize = 13.5, Foreground = ThemeColors.Res("FlawPlaceholder"), Margin = new Thickness(12, 9, 12, 0), IsHitTestVisible = false, TextWrapping = TextWrapping.Wrap };
    private Button? _tabFlaw, _tabMod;
    private readonly TextBlock _sentText = new() { FontSize = 11.5, LineHeight = 17, Foreground = Soft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock _agreeText = new() { FontSize = 10.5, LineHeight = 15.5, Foreground = Small, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 13, 0, 0) };
    private readonly StackPanel _shotBlock = new();
    private Button _addShot = null!;
    private bool _shotOpen;

    private static readonly Brush Line = ThemeColors.Res("FlawLine");
    private static readonly Brush Field = ThemeColors.Res("FlawField"); // style v5: a white veil field
    private static readonly Brush Plate = ThemeColors.Res("FlawPlate");
    private static readonly Brush Soft = ThemeColors.Res("FlawSoft");
    private static readonly Brush Small = ThemeColors.Res("FlawSmall");
    private static readonly Brush Muted = ThemeColors.Res("FlawMuted");

    /// <summary>Opens (or brings forward) the window for the modlist; <paramref name="picture"/> prefills the screenshot.</summary>
    public static void Open(Window? owner, Settings s, Modlist m, string? picture = null)
    {
        if (AppConfig.NexusEdition) return; // Nexus version: no "Report a flaw" (it sends to our server)
        if (_open != null && _open._m.Id != m.Id) { _open.Close(); _open = null; }
        if (_open == null)
        {
            _open = new FlawWindow(s, m);
            LiveWindow.Attach(_open, owner); // over the whole launcher, as the support chat
            _open.Show();
        }
        else { _open.Activate(); if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal; }
        if (picture != null) _open.SetPicture(picture);
    }

    /// <summary>The installed modlist a report is about: the selected one, else the first installed (null = none).</summary>
    public static Modlist? Target(Settings s, Modlist? selected) =>
        selected != null && s.IsInstalled(selected) ? selected : Catalog.Items.FirstOrDefault(x => x.IsReleased && s.IsInstalled(x));

    /// <summary>For --shots: the form and the thank-you screen, not shown on screen.</summary>
    internal static (FrameworkElement Form, FrameworkElement Thanks, Brush Bg, double Width) ForShots(Settings s, Modlist m, string kind = "flaw")
    {
        var w = new FlawWindow(s, m);
        w.SetKind(kind);
        if (kind == "mod") { w._modName.Text = "Appearance Menu Mod"; w._modUrl.Text = "https://www.nexusmods.com/cyberpunk2077/mods/790"; }
        else w.SetPicture(FlawReport.LastShot());
        w.Content = null;
        var t = new FlawWindow(s, m);
        t._kind = kind;
        t._frame.Child = t.Thanks();
        t._frame.Width = 560;
        t.Content = null;
        return (w._frame, t._frame, R("Bg"), 640 + 16);
    }

    /// <summary>A one-line text field in the window's look (the placeholder sits on top).</summary>
    private static TextBox Line1(int max) => new()
    {
        MaxLength = max, Padding = new Thickness(10, 8, 10, 8), FontSize = 13.5, Background = Brushes.Transparent, Foreground = ThemeColors.Res("FlawInputText"),
        BorderThickness = new Thickness(0), CaretBrush = ThemeColors.Res("FlawCaret"),
    };

    private static Border Boxed(TextBox box, string placeholder)
    {
        var ph = new TextBlock { Text = placeholder, FontSize = 13.5, Foreground = ThemeColors.Res("FlawPlaceholder"), Margin = new Thickness(12, 9, 12, 0), IsHitTestVisible = false };
        box.TextChanged += (_, _) => ph.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var g = new Grid();
        g.Children.Add(ph);
        g.Children.Add(box);
        return new Border { Child = g, Margin = new Thickness(0, 7, 0, 0), CornerRadius = new CornerRadius(14), BorderBrush = Line, BorderThickness = new Thickness(1), Background = Field };
    }

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);

    private static Button Btn(string text, bool primary, RoutedEventHandler click, bool small = false)
    {
        var b = new Button
        {
            Content = text, Height = small ? 34 : 42, Padding = new Thickness(small ? 14 : 22, 0, small ? 14 : 22, 0), FontSize = small ? 13 : 15,
            FontWeight = FontWeights.SemiBold, Style = (Style)Application.Current.FindResource(primary ? "PrimaryButton" : "SecondaryButton"),
        };
        b.Click += click;
        return b;
    }

    private FlawWindow(Settings s, Modlist m)
    {
        _s = s; _m = m;
        Title = Loc.T("flaw.title");
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Foreground = ThemeColors.Res("CodeWindowText");
        if (Application.Current.TryFindResource("UiFont") is FontFamily f) FontFamily = f;

        _box = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 80, MaxLength = FlawReport.MaxText,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(10, 8, 10, 8), FontSize = 13.5,
            Background = Brushes.Transparent, Foreground = ThemeColors.Res("FlawInputText"), BorderThickness = new Thickness(0), CaretBrush = ThemeColors.Res("FlawCaret"),
        };
        _shot = new Border { Width = 156, Height = 88, CornerRadius = new CornerRadius(8), BorderBrush = Line, BorderThickness = new Thickness(1), Background = Field, ClipToBounds = true };
        _shotHint = new TextBlock { FontSize = 11, Foreground = Small, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 6, 0, 0), MaxWidth = 156 };
        _status = new TextBlock { FontSize = 12.5, Foreground = R("Pink"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        _send = Btn(Loc.T("flaw.send"), true, async (_, _) => await SendAsync());
        _addShot = Btn(Loc.T("mod.addshot"), false, (_, _) => { _shotOpen = true; ShowShotBlock(); }, small: true);
        _frame = new Border
        {
            Width = 610, Padding = new Thickness(30, 28, 30, 26), Background = ThemeColors.Res("DialogCardBg"), // style v5: #1B1B22, radius 28
            BorderBrush = ThemeColors.Res("FlawCardLine"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(28),
            Margin = new Thickness(8),
        };
        _frame.Child = Form();
        Content = _frame;
        MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is Border or StackPanel or TextBlock && e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        Loaded += (_, _) => _box.Focus();
        Closed += (_, _) => { if (_open == this) _open = null; };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
            else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && !_box.IsKeyboardFocused && ClipboardPicture() is { } p) { SetPicture(p); e.Handled = true; }
        };
    }

    private static TextBlock Label(string text, double top) => new() { Text = text, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, top, 0, 0) };

    /// <summary>Switches the window between "a modlist flaw" and "suggest a mod" (design 0.1.16).</summary>
    private void SetKind(string kind)
    {
        _kind = kind;
        var mod = kind == "mod";
        _modPanel.Visibility = mod ? Visibility.Visible : Visibility.Collapsed;
        _whatLabel.Inlines.Clear();
        _whatLabel.Inlines.Add(new System.Windows.Documents.Run(Loc.T(mod ? "mod.why" : "flaw.what")));
        if (mod) _whatLabel.Inlines.Add(new System.Windows.Documents.Run(" (" + Loc.T("mod.optional") + ")") { Foreground = Muted, FontWeight = FontWeights.Normal });
        _placeholder.Text = Loc.T(mod ? "mod.why.example" : "flaw.example");
        _box.Height = mod ? 52 : 80;
        _sentText.Text = mod ? Loc.T("mod.sent") + "\n" + Loc.T("mod.consider") : Loc.T("flaw.sent");
        _agreeText.Inlines.Clear();
        _agreeText.Inlines.Add(new System.Windows.Documents.Run(Loc.T(mod ? "mod.agree" : "flaw.agree")));
        var legal = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("funkylauncher.com/legal")) { Foreground = R("Cyan") };
        legal.Click += (_, _) => PlayService.OpenUrl("https://funkylauncher.com/legal");
        if (!AppConfig.NexusEdition) _agreeText.Inlines.Add(legal);
        if (mod) _agreeText.Inlines.Add(new System.Windows.Documents.Run("."));
        // a flaw goes with the summary (game, modlist, mods on, the PC): the same line as the chat and "View"
        if (!mod)
        {
            _agreeText.Inlines.Add(new System.Windows.Documents.LineBreak());
            _agreeText.Inlines.Add(new System.Windows.Documents.Run(Loc.T("report.notice") + " "));
            var view = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("report.view"))) { Foreground = R("Cyan") };
            view.Click += async (_, _) => ReportPreview.Show(this, await SummaryAsync());
            _agreeText.Inlines.Add(view);
        }
        _send.Content = Loc.T(mod ? "mod.send" : "flaw.send");
        ShowShotBlock();
        if (_tabFlaw != null && _tabMod != null)
        {
            _tabFlaw.Style = (Style)Application.Current.FindResource(mod ? "SegmentButton" : "SegmentActive"); // style v5: a segment
            _tabMod.Style = (Style)Application.Current.FindResource(mod ? "SegmentActive" : "SegmentButton");
            _tabFlaw.Height = _tabMod.Height = 38;
            _tabFlaw.FontSize = _tabMod.FontSize = 14;
        }
        Status("");
    }

    /// <summary>The screenshot block: always for a flaw; for a mod folded into "＋ Add screenshot" until it is used.</summary>
    private void ShowShotBlock()
    {
        var folded = _kind == "mod" && _picture == null && !_shotOpen;
        _shotBlock.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
        _addShot.Visibility = folded ? Visibility.Visible : Visibility.Collapsed;
    }

    private UIElement Form()
    {
        var root = new StackPanel();
        var head = new TextBlock { FontSize = 23, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        head.Inlines.Add(new System.Windows.Documents.Run(Loc.T("flaw.title")));
        head.Inlines.Add(new System.Windows.Documents.Run(" · " + NiceTitle(_m.Title)) { Foreground = Muted, FontWeight = FontWeights.Normal });
        root.Children.Add(head);
        var tags = HomeView.VariantTags(_m, 11); // which variant the report is about
        if (tags.Children.Count > 0) { tags.HorizontalAlignment = HorizontalAlignment.Left; tags.Margin = new Thickness(0, 6, 0, 0); root.Children.Add(tags); }

        // 0.1.16: two equal buttons in one plate, the chosen one pink (like the language choice on the setup page)
        var tabs = new Grid();
        tabs.ColumnDefinitions.Add(new ColumnDefinition());
        tabs.ColumnDefinitions.Add(new ColumnDefinition());
        _tabFlaw = Btn(Loc.T("flaw.kind.flaw"), true, (_, _) => SetKind("flaw"), small: true);
        _tabMod = Btn(Loc.T("flaw.kind.mod"), false, (_, _) => SetKind("mod"), small: true);
        _tabFlaw.Margin = new Thickness(0, 0, 3, 0); _tabMod.Margin = new Thickness(3, 0, 0, 0);
        _tabFlaw.HorizontalAlignment = _tabMod.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(_tabMod, 1);
        tabs.Children.Add(_tabFlaw);
        tabs.Children.Add(_tabMod);
        root.Children.Add(new Border { Child = tabs, Background = ThemeColors.Res("FlawTabsBg"), CornerRadius = new CornerRadius(13.5), Padding = new Thickness(5.4), Margin = new Thickness(0, 14, 0, 0) });

        _modPanel.Children.Add(Label(Loc.T("mod.name"), 14));
        _modPanel.Children.Add(Boxed(_modName, Loc.T("mod.name.example")));
        _modPanel.Children.Add(Label(Loc.T("mod.url"), 10));
        _modPanel.Children.Add(Boxed(_modUrl, "https://www.nexusmods.com/…"));
        root.Children.Add(_modPanel);

        root.Children.Add(_whatLabel);
        _box.TextChanged += (_, _) => _placeholder.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var field = new Grid();
        field.Children.Add(_placeholder);
        field.Children.Add(_box);
        root.Children.Add(new Border { Child = field, Margin = new Thickness(0, 7, 0, 0), CornerRadius = new CornerRadius(14), BorderBrush = Line, BorderThickness = new Thickness(1), Background = Field });

        _addShot.HorizontalAlignment = HorizontalAlignment.Left;
        _addShot.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(_addShot);
        _shotBlock.Children.Add(Label(Loc.T("flaw.shot"), 16));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(_shot);
        left.Children.Add(_shotHint);
        row.Children.Add(left);
        var buttons = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        void Add(Button b) { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 7); buttons.Children.Add(b); }
        Add(Btn(Loc.T("flaw.file"), false, (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = Loc.T("flaw.pictures") + "|*.png;*.jpg;*.jpeg;*.webp;*.bmp" };
            if (Directory.Exists(FunkyScreen.ShotsDir)) dlg.InitialDirectory = FunkyScreen.ShotsDir;
            if (LiveWindow.OwnDialog(this, () => dlg.ShowDialog(this)) == true) SetPicture(dlg.FileName);
        }, small: true));
        Add(Btn(Loc.T("flaw.paste"), false, (_, _) =>
        {
            if (ClipboardPicture() is { } p) SetPicture(p); else Status(Loc.T("flaw.paste.none"));
        }, small: true));
        Add(Btn(Loc.T("flaw.last"), false, (_, _) =>
        {
            if (FlawReport.LastShot() is { } p) SetPicture(p); else Status(Loc.T("flaw.last.none"));
        }, small: true));
        row.Children.Add(buttons);
        _shotBlock.Children.Add(row);
        root.Children.Add(_shotBlock);
        SetPicture(_picture);

        root.Children.Add(_sentText);

        var plate = new DockPanel();
        var sup = Btn(Loc.T("flaw.support"), false, (_, _) => { PlayService.OpenSupportChat("", _s, _m); Close(); }, small: true);
        DockPanel.SetDock(sup, Dock.Right);
        plate.Children.Add(sup);
        plate.Children.Add(new TextBlock { Text = Loc.T("flaw.support.plate"), FontSize = 12.5, Foreground = ThemeColors.Res("FlawSupportPlateText"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        root.Children.Add(new Border { Child = plate, Background = Plate, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 9, 9), Margin = new Thickness(0, 12, 0, 0) });

        // the consent line next to Send, no tick box (its own text for a mod)
        root.Children.Add(_agreeText);
        root.Children.Add(_status);
        var end = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        var cancel = Btn(Loc.T("flaw.cancel"), false, (_, _) => Close());
        cancel.Margin = new Thickness(0, 0, 12, 0);
        end.Children.Add(cancel);
        end.Children.Add(_send);
        root.Children.Add(end);
        SetKind(_kind);
        return root;
    }

    /// <summary>"NEON NIGHTS" → "Neon Nights" next to the window title (as on the mock-up).</summary>
    private static string NiceTitle(string t) =>
        t.Length > 0 && t == t.ToUpperInvariant() ? string.Join(' ', t.ToLowerInvariant().Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w)) : t;

    private UIElement Thanks()
    {
        var root = new StackPanel();
        var head = new TextBlock { FontSize = 23, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        head.Inlines.Add(new System.Windows.Documents.Run(Loc.T(_kind == "mod" ? "mod.thanks.title" : "flaw.thanks.title")));
        head.Inlines.Add(new System.Windows.Documents.Run("✓") { Foreground = R("Cyan") });
        root.Children.Add(head);
        root.Children.Add(new TextBlock
        {
            Text = Loc.T(_kind == "mod" ? "mod.thanks.text" : "flaw.thanks.text"),
            FontSize = 15, LineHeight = 22, Foreground = ThemeColors.Res("FlawBodyText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 11, 0, 0),
        });
        var end = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        var sup = Btn(Loc.T("flaw.support"), false, (_, _) => { PlayService.OpenSupportChat("", _s, _m); Close(); });
        sup.Margin = new Thickness(0, 0, 12, 0);
        end.Children.Add(sup);
        end.Children.Add(Btn(Loc.T("flaw.done"), true, (_, _) => Close()));
        root.Children.Add(end);
        return root;
    }

    /// <summary>A picture from the clipboard (an image or a copied picture file), saved to a temp PNG.</summary>
    private static string? ClipboardPicture()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
                foreach (var f in Clipboard.GetFileDropList())
                    if (f != null && new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" }.Contains(Path.GetExtension(f).ToLowerInvariant())) return f;
            if (!Clipboard.ContainsImage() || Clipboard.GetImage() is not { } img) return null;
            var file = Path.Combine(Path.GetTempPath(), $"funky-flaw-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            using (var fs = SafeFile.Create(file)) enc.Save(fs);
            return file;
        }
        catch { return null; }
    }

    private void Status(string text)
    {
        _status.Foreground = R("Pink");
        _status.Text = text;
        _status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Shows the picture before it is sent.</summary>
    private void SetPicture(string? file)
    {
        _picture = file != null && File.Exists(file) ? file : null;
        Status("");
        if (_addShot != null) ShowShotBlock();
        _shotHint.Inlines.Clear();
        if (_picture == null)
        {
            _shot.Child = new TextBlock { Text = Loc.T("flaw.noshot"), FontSize = 11.5, Foreground = Small, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return;
        }
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 320; bi.UriSource = new Uri(_picture); bi.EndInit();
            _shot.Child = new Image { Source = bi, Stretch = Stretch.Uniform };
        }
        catch { _shot.Child = null; }
        var drop = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("✕ " + Loc.T("flaw.remove"))) { Foreground = R("Cyan") };
        drop.Click += (_, _) => SetPicture(null);
        _shotHint.Inlines.Add(drop);
    }

    /// <summary>The report's summary without the file list, masked like the report (no user or computer name, hidden mods).</summary>
    private async Task<string> SummaryAsync()
    {
        try
        {
            var game = await SystemCheck.FindGameAsync(_m, CancellationToken.None);
            return await Task.Run(() =>
            {
                var p = ReportSummary.Build(_s, _m, game, Services.Build.Ui.T("окно «Сообщить о недочёте»", "the “Report a flaw” window"), withMods: false);
                ReportMask.Hidden = ReportMask.HiddenNames(_m.Id).Concat(p.HiddenNames).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList();
                return ReportMask.Text(p.Summary);
            });
        }
        catch (Exception ex) { AppLog.Write("flaw: summary failed: " + ex.Message); return ReportSummary.Unknown; }
    }

    private async Task SendAsync()
    {
        if (_kind == "mod")
        {
            if (_modName.Text.Trim().Length == 0) { Status(Loc.T("mod.err.name")); _modName.Focus(); return; }
            if (_modUrl.Text.Trim() is { Length: > 0 } u && !FlawReport.IsNexusUrl(FlawReport.NexusUrl(u))) { Status(Loc.T("mod.err.url")); _modUrl.Focus(); return; }
        }
        else if (_box.Text.Trim().Length == 0 && _picture == null) { Status(Loc.T("flaw.empty")); return; }
        _send.IsEnabled = false;
        _status.Foreground = R("Cyan"); _status.Text = Loc.T("flaw.sending"); _status.Visibility = Visibility.Visible;
        try
        {
            var summary = _kind == "mod" ? null : await SummaryAsync();
            await FlawReport.SendAsync(_s, _m, _box.Text, _picture, CancellationToken.None, _kind, _modName.Text, FlawReport.NexusUrl(_modUrl.Text), summary);
            _frame.Child = Thanks();
            _frame.Width = 560;
        }
        catch (Exception ex) { Status(ex is InvalidOperationException ? ex.Message : Loc.T("flaw.err.notsent") + ex.Message); }
        finally { _send.IsEnabled = true; }
    }
}
