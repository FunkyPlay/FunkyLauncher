// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher;

/// <summary>
/// "How did it run?", a quiet row under the page after a game, then the summary goes.
/// at most once a day for a modlist, counted from when it was shown; its minute runs only while the launcher is on
/// the screen; the launcher is never brought forward for it, no sound; not after an error; three equal answers.
/// </summary>
public partial class MainWindow
{
    /// <summary>How long the card may wait for a minimized launcher before the summary goes without an answer.</summary>
    private static readonly TimeSpan FeelWait = TimeSpan.FromMinutes(30);
    private Action? _feelClose;

    public async Task AfterGameAsync(Measurements.Session one, bool? error)
    {
        try
        {
            var ask = error != true && Measurements.On(Settings) && Measurements.MayAskFeel(Settings, one.Build, DateTime.Now);
            await Measurements.SendAsync(Settings, one, error, ask ? await AskFeelAsync(one.Build) : null);
        }
        catch (Exception e) { AppLog.Write("measure: " + e.GetType().Name); }
    }

    private Task<string?> AskFeelAsync(string build)
    {
        _feelClose?.Invoke(); // the card of the game before: left without an answer
        var answer = new TaskCompletionSource<string?>();
        var shown = TimeSpan.Zero;
        var waited = TimeSpan.Zero;
        var step = TimeSpan.FromSeconds(1);
        var timer = new DispatcherTimer { Interval = step };
        void Done(string? x)
        {
            if (!answer.TrySetResult(x)) return;
            timer.Stop();
            CornerCard.Visibility = Visibility.Collapsed;
            CornerCard.Child = null;
            _feelClose = null;
        }
        timer.Tick += (_, _) =>
        {
            if (IsVisible && WindowState != WindowState.Minimized)
            {
                if (shown == TimeSpan.Zero) Measurements.FeelAsked(Settings, build, DateTime.Now);
                shown += step;
                if (shown.TotalSeconds > 60 && !CornerCard.IsMouseOver) Done(null);
            }
            else if ((waited += step) > FeelWait) Done(null);
        };
        ShowFeel(build, Done);
        _feelClose = () => Done(null);
        timer.Start();
        return answer.Task;
    }

    private void ShowFeel(string build, Action<string?> done)
    {
        CornerCard.Child = FeelCard(build == "gta5" ? "GTA V" : Catalog.Find(build)?.Name ?? "", done);
        CornerCard.Visibility = Visibility.Visible;
        FeelGap();
    }

    /// <summary>The same gap above the row on every page: some pages keep a margin at the bottom, those that scroll as a whole do not.</summary>
    private void FeelGap()
    {
        if (CornerCard.Visibility == Visibility.Visible)
            CornerCard.Margin = new Thickness(4, Page.Content is UserControl { Content: ScrollViewer } ? 26 : 4, 28, 16);
    }

    private static DockPanel FeelCard(string name, Action<string?> done)
    {
        var body = new DockPanel();
        var skip = new Button { Content = Loc.T("measure.feel.skip"), Style = (Style)Application.Current.FindResource("LinkButton"), FontSize = 12, Foreground = (Brush)Application.Current.FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 4, 0) };
        skip.Click += (_, _) => done(null);
        DockPanel.SetDock(skip, Dock.Right);
        body.Children.Add(skip);
        var row = new UniformGrid { Columns = 3, Width = 420 };
        foreach (var x in new[] { "smooth", "stutter", "heavy" })
        {
            var b = new Button { Content = Loc.T("measure.feel." + x), Style = (Style)Application.Current.FindResource("SecondaryButton"), Height = 34, Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(4, 0, 4, 0), FontSize = 12.5 };
            b.Click += (_, _) => done(x);
            row.Children.Add(b);
        }
        DockPanel.SetDock(row, Dock.Right);
        body.Children.Add(row);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -3, 12, -3) };
        texts.Children.Add(new TextBlock { Text = Loc.T("measure.feel"), FontSize = 15, FontWeight = FontWeights.Bold, Foreground = (Brush)Application.Current.FindResource("Text") });
        if (name.Length > 0) texts.Children.Add(new TextBlock { Text = name, FontSize = 11.5, Foreground = (Brush)Application.Current.FindResource("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
        body.Children.Add(texts);
        return body;
    }
}
