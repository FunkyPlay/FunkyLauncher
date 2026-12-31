// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>"A new Funky Launcher is out": what changed, Update / Later. Update downloads, swaps and restarts.</summary>
public sealed class UpdateWindow : Window
{
    private readonly MainWindow _main;
    private readonly LauncherUpdate.Release _r;
    private readonly TextBlock _status;
    private readonly ProgressBar _bar;
    private readonly Button _update;
    private readonly Button _later;
    private readonly Button _manual;

    public UpdateWindow(MainWindow main, LauncherUpdate.Release r)
    {
        _main = main;
        _r = r;
        Owner = main;
        Title = "Funky Launcher";
        // iOS style: a glass sheet 560 wide (+ room for its shadow) over the dimmed, blurred launcher
        Width = 560 + 48;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var root = new StackPanel { Margin = new Thickness(32, 29, 32, 23) };
        // the head: the F mark, the title and the current version under it, the round × on the right
        var head = new DockPanel();
        var close = new Button
        {
            Content = "\u2715", Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 11, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Top,
            Style = (Style)Application.Current.FindResource("SecondaryButton"), Background = ThemeColors.Res("SheetClose"), BorderBrush = Brushes.Transparent,
            Foreground = ThemeColors.Res("SheetCloseText"), ToolTip = Loc.T("update.later"), Margin = new Thickness(12, 0, 0, 0),
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        var mark = new Border
        {
            Width = 43, Height = 43, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/FunkyLauncher;component/Assets/icon.png"))),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = ThemeColors.Pink, BlurRadius = 9, ShadowDepth = 3, Direction = 270, Opacity = 0.35 },
        };
        DockPanel.SetDock(mark, Dock.Left);
        head.Children.Add(mark);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = Loc.F("update.title", r.Version), FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        titles.Children.Add(new TextBlock { Text = Loc.F("update.current", AppConfig.Version), FontSize = 12.5, FontWeight = FontWeights.Light, Foreground = ThemeColors.Res("Secondary"), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
        head.Children.Add(titles);
        root.Children.Add(head);
        root.Children.Add(new Border { Height = 1, Background = ThemeColors.Res("SheetDivider"), Margin = new Thickness(0, 19, 0, 16) });
        var notes = NotesFor(r.Notes, Loc.Lang);
        if (notes.Length > 0)
        {
            root.Children.Add(new TextBlock { Text = Loc.T("update.notes"), FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = ThemeColors.Res("Secondary"), Margin = new Thickness(0, 0, 0, 8) });
            root.Children.Add(new Border
            {
                // the notes in a soft inner glass panel (white 6 %, white 10 % edge), not a card of the old style
                Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 12, 16, 12),
                Child = new ScrollViewer
                {
                    MaxHeight = 260,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new TextBlock { Text = notes, FontSize = 13.5, FontWeight = FontWeights.Light, LineHeight = 21, Foreground = ThemeColors.Res("UpdateNotesText"), TextWrapping = TextWrapping.Wrap },
                },
            });
        }
        _bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 16, 0, 0), Minimum = 0, Maximum = 1, Visibility = Visibility.Collapsed };
        root.Children.Add(_bar);
        _status = new TextBlock { FontSize = 13, Foreground = (Brush)Application.Current.FindResource("Cyan"), Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        root.Children.Add(_status);

        // the buttons share the width equally (as the subscribe sheet); one pink button: "Update"
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-4.5, 20, -4.5, 0) };
        Button Make(string label, bool primary)
        {
            var b = new Button
            {
                Content = label, Height = 39, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(4.5, 0, 4.5, 0), FontSize = 13.5,
                Style = (Style)Application.Current.FindResource(primary ? "MainButton" : "SecondaryButton"),
            };
            Glass.SetRadius(b, 12);
            return b;
        }
        _manual = Make(Loc.T("update.manual"), false);
        _manual.Visibility = Visibility.Collapsed;
        _manual.Click += (_, _) => { PlayService.OpenUrl(LauncherUpdate.DownloadUrl); Close(); };
        _later = Make(Loc.T("update.later"), false);
        _later.Click += (_, _) => Close();
        _update = Make(Loc.T("update.now"), true);
        _update.IsDefault = true;
        _update.Click += async (_, _) => await UpdateAsync();
        buttons.Children.Add(_manual);
        buttons.Children.Add(_later);
        buttons.Children.Add(_update);
        root.Children.Add(buttons);
        Content = Dialog.Card(root, main is { IsLoaded: true }, dense: true);
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape && _later.IsEnabled) Close(); };
        MouseLeftButtonDown += (_, e) => { try { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove(); } catch { } };

        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_UPDATE_AUTO") == "1") // test hook: press "Update" by itself
            ContentRendered += async (_, _) => await UpdateAsync();
    }

    /// <summary>
    /// Release notes are written in both languages ("Что нового …" then "What's new …"): show the player's part,
    /// without its own heading (the window already says "What's new:").
    /// </summary>
    public static string NotesFor(string notes, string lang)
    {
        var lines = notes.Replace("\r", "").Split('\n').ToList();
        // "### Что нового", "**What's new**", "What's new in 0.2": the heading whatever marks it has
        static string Bare(string l) => l.Trim().TrimStart('#', '*', ' ');
        int Head(string word) => lines.FindIndex(l => Bare(l).StartsWith(word, StringComparison.OrdinalIgnoreCase));
        var (ru, en) = (Head("Что нового"), Head("What's new"));
        var from = lang == "en" ? en : ru;
        if (from >= 0)
        {
            // only this section, up to the next heading, a line across or the other language
            // (the Russian window went on with "## EN" and an English line)
            var other = lang == "en" ? ru : en;
            var to = lines.FindIndex(from + 1, l => l.TrimStart().StartsWith('#') || l.Trim() == "---");
            if (to < 0) to = lines.Count;
            if (other > from) to = Math.Min(to, other);
            lines = lines.GetRange(from + 1, to - from - 1);
        }
        return string.Join("\n", lines).Trim();
    }

    /// <summary>For --shots: the window with a status line (stage 1: "an install is running").</summary>
    internal void ShotSay(string text) => Say(text);

    private void Say(string text)
    {
        _status.Text = text;
        _status.Visibility = Visibility.Visible;
    }

    private async Task UpdateAsync()
    {
        if (Catalog.Items.Any(m => m.IsReleased && BackupService.GameRunning(m))) { Say(Loc.T("update.gamerunning")); return; }
        if (_main.InstallRunning) { Say(Loc.T("update.installing")); return; } // stage 1: the update restarts the launcher
        var exe = LauncherUpdate.SelfUpdatableExe();
        if (exe == null || _r.ExeUrl == null || _r.ShaUrl == null)
        {
            PlayService.OpenUrl(LauncherUpdate.DownloadUrl);
            Close();
            return;
        }
        _update.IsEnabled = _later.IsEnabled = false;
        _bar.Visibility = Visibility.Visible;
        Say(Loc.F("update.downloading", 0));
        try
        {
            var progress = new UiProgress<double>(p => { _bar.Value = p; Say(Loc.F("update.downloading", (int)(p * 100))); });
            await LauncherUpdate.InstallAsync(_r, exe, progress, CancellationToken.None);
            Say(Loc.T("update.restart"));
            _main.ExitForUpdate();
        }
        catch (Exception ex)
        {
            _bar.Visibility = Visibility.Collapsed;
            Say(Loc.F("update.error", ex.Message));
            _later.IsEnabled = true;
            _manual.Visibility = Visibility.Visible;
        }
    }
}
