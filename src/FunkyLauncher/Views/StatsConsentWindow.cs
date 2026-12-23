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

    private static Brush R(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>Shown when it should be; the answer is saved by Stats.Answer.</summary>
    public static void AskIfNeeded(Window owner, Settings s)
    {
        if (!Stats.ShouldAsk(s)) return;
        var w = new StatsConsentWindow(owner);
        w.ShowDialog();
        if (w.Allowed is { } a) Stats.Answer(s, a);
    }

    internal static (FrameworkElement Body, Brush Bg, double Width) ForShots()
    {
        var w = new StatsConsentWindow(null);
        var body = (FrameworkElement)w.Content;
        w.Content = null;
        return (body, w.Background, w.Width);
    }

    private StatsConsentWindow(Window? owner)
    {
        if (owner != null) Owner = owner;
        Title = Loc.T("stats.ask.title");
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Background = R("Bg");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Foreground = ThemeColors.Res("CodeWindowText");

        var root = new StackPanel { Margin = new Thickness(28, 24, 28, 22) };
        root.Children.Add(new TextBlock { Text = Loc.T("stats.ask.title"), FontSize = 22, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        root.Children.Add(new TextBlock { Text = Loc.T("stats.ask.text"), FontSize = 14.5, LineHeight = 22, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
        root.Children.Add(new TextBlock { Text = Loc.T("stats.ask.small"), FontSize = 12.5, Foreground = R("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
        var policy = new TextBlock { Margin = new Thickness(0, 6, 0, 0), FontSize = 12.5 };
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("settings.privacy.link"))) { Foreground = R("Cyan") };
        link.Click += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppConfig.PrivacyUrl) { UseShellExecute = true }); } catch { } };
        policy.Inlines.Add(link);
        root.Children.Add(policy);

        // two equal buttons: the same style, the same size, side by side
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 22, 0, 0) };
        Button B(string key, bool allow)
        {
            var b = new Button { Content = Loc.T(key), Style = (Style)Application.Current.FindResource("SecondaryButton"), Height = 44, Margin = new Thickness(allow ? 0 : 6, 0, allow ? 6 : 0, 0) };
            b.Click += (_, _) => { Allowed = allow; Close(); };
            return b;
        }
        buttons.Children.Add(B("stats.allow", true));
        buttons.Children.Add(B("stats.notnow", false));
        root.Children.Add(buttons);
        Content = root;
    }
}
