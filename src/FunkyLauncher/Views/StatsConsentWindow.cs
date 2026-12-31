// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// the statistics question on the first start and after an update. Two equal buttons, "Allow" and
/// "Not now", nothing pre-chosen; closed without an answer = not answered (nothing is sent, asked again next time).
/// Texts: we, we, we;.
/// </summary>
public sealed class StatsConsentWindow : Window
{
    public bool? Allowed { get; private set; }
    private readonly CheckBox? _measure;

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>Shown when it should be; the answer is saved by Stats.Answer.</summary>
    public static void AskIfNeeded(Window owner, Settings s)
    {
        if (Measurements.ShouldAsk(s))
        {
            // statistics were allowed before there were measurements: a question of its own, once; closed = no
            var q = new StatsConsentWindow(owner, measure: true);
            q.ShowDialog();
            Measurements.SetOn(s, q.Allowed == true);
            return;
        }
        if (!Stats.ShouldAsk(s)) return;
        var w = new StatsConsentWindow(owner);
        w.ShowDialog();
        if (w.Allowed is { } a) Stats.Answer(s, a, w._measure?.IsChecked == true);
    }

    internal static (FrameworkElement Body, Brush Bg, double Width) ForShots(bool measure = false)
    {
        var w = new StatsConsentWindow(null, measure);
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, w.Background, w.Width);
    }

    private StatsConsentWindow(Window? owner, bool measure = false)
    {
        if (owner != null) Owner = owner;
        Title = Loc.T(measure ? "measure.ask.title" : "stats.ask.title");
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Background = R("Bg");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var root = new StackPanel { Margin = new Thickness(28, 24, 28, 22) };
        root.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        // the short text first, the whole list only for those who press "Details"
        var brief = measure ? Loc.T("measure.ask.short") : "";
        root.Children.Add(new TextBlock { Text = brief.Length > 0 ? brief : Loc.T(measure ? "measure.ask.text" : "stats.ask.text"), FontSize = 14.5, LineHeight = 22, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
        if (brief.Length > 0) root.Children.Add(Details(Loc.T("measure.ask.text")));
        root.Children.Add(new TextBlock { Text = Loc.T("stats.ask.small"), FontSize = 12.5, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
        var policy = new TextBlock { Margin = new Thickness(0, 6, 0, 0), FontSize = 12.5 };
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("settings.privacy.link"))) { Foreground = R("Cyan") };
        link.Click += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppConfig.PrivacyUrl) { UseShellExecute = true }); } catch { } };
        policy.Inlines.Add(link);
        root.Children.Add(policy);

        if (!measure)
        {
            // empty at first, works only together with "Allow"
            _measure = new CheckBox { Margin = new Thickness(0, 16, 0, 0), Style = (Style)Application.Current.FindResource("SwitchRowApp") };
            _measure.Content = new TextBlock { Text = Loc.T("measure.tick"), FontSize = 13.5, LineHeight = 20, TextWrapping = TextWrapping.Wrap };
            var more = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("measure.tick.more"))) { Foreground = R("Cyan") };
            more.Click += (_, _) => PlayService.OpenUrl(AppConfig.PrivacyUrl);
            var link2 = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0) };
            link2.Inlines.Add(more);
            root.Children.Add(_measure);
            // the whole list and the policy under "Details", beside the tick and not in it: pressing it never sets the tick
            root.Children.Add(Details(Loc.T("measure.ask.text"), link2));
        }

        // two equal buttons: the same style, the same size, side by side
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 22, 0, 0) };
        Button B(string key, bool allow)
        {
            var b = new Button { Content = Loc.T(key), Style = (Style)Application.Current.FindResource("SecondaryButton"), Height = 44, Margin = new Thickness(allow ? 0 : 6, 0, allow ? 6 : 0, 0) };
            b.Click += (_, _) => { Allowed = allow; Close(); };
            return b;
        }
        buttons.Children.Add(B("stats.allow", true));
        buttons.Children.Add(B(measure ? "measure.deny" : "stats.notnow", false));
        root.Children.Add(buttons);
        Content = root;
    }

    /// <summary>"Details": closed at first; opening it keeps the window's middle where it was.</summary>
    private StackPanel Details(string text, UIElement? last = null)
    {
        var all = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        all.Children.Add(new TextBlock { Text = text, FontSize = 13, LineHeight = 20, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap });
        if (last != null) all.Children.Add(last);
        var open = new Button { Content = Loc.T("measure.ask.more"), Style = (Style)Application.Current.FindResource("LinkButton"), FontSize = 13, Foreground = R("Cyan"), HorizontalAlignment = HorizontalAlignment.Left };
        open.Click += (_, _) =>
        {
            var show = all.Visibility != Visibility.Visible;
            var was = ActualHeight;
            all.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            open.Content = Loc.T(show ? "lib.less" : "measure.ask.more");
            UpdateLayout();
            if (IsVisible) Top = Math.Max(SystemParameters.VirtualScreenTop, Top - (ActualHeight - was) / 2);
        };
        return new StackPanel { Margin = new Thickness(0, 10, 0, 0), Children = { open, all } };
    }
}
