// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>Small WPF helpers for the modlist tools, in the launcher's look. Texts are RU/EN pairs.</summary>
internal static class Ui
{
    public static string T(string ru, string en) => Loc.Lang == "en" ? en : ru;

    public static Brush Brush(string key, byte r, byte g, byte b) =>
        Application.Current?.TryFindResource(key) as Brush ?? new SolidColorBrush(Color.FromRgb(r, g, b));

    public static Brush Muted => Brush("Muted", 0xA3, 0xA3, 0xB5);
    public static Brush Cyan => Brush("Cyan", 0x3C, 0xE6, 0xFF);
    public static Brush Pink => Brush("Pink", 0xFF, 0x3F, 0xD2);
    /// <summary>iOS style: pink is only the main button; a warning in a panel is amber, a link or a note #9FE9FF (Link).</summary>
    public static Brush Warn => Brush("PcWarning", 0xFF, 0xC8, 0x3C);
    public static Brush TextBrush => Brush("Text", 0xF2, 0xF2, 0xF7);

    public static Brush Secondary => Brush("Secondary", 0xA6, 0xA6, 0xAD);
    public static Brush Text2 => Brush("Text2", 0xD2, 0xD2, 0xDC);
    public static Brush Link => Brush("Link", 0x9F, 0xE9, 0xFF);

    private static Style? St(string key) => Application.Current?.TryFindResource(key) as Style;

    /// <summary>
    /// iOS style: a group head inside a tool panel, small capitals (GroupHead), not a 17 bold title.
    /// For a heading that is the content itself (a vote's question) use <see cref="Heading"/>.
    /// </summary>
    public static TextBlock Title(string text)
    {
        var t = new TextBlock { Text = text.ToUpperInvariant(), TextWrapping = TextWrapping.Wrap, Style = St("GroupHead") };
        t.Margin = new Thickness(0, 10, 0, 8);
        return t;
    }

    /// <summary>A content heading (15, semibold, Text).</summary>
    public static TextBlock Heading(string text) =>
        new() { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = TextBrush, Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap };

    /// <summary>
    /// A text line. iOS style: without a colour it is an explanation, small (12), light and grey (Secondary), as the small
    /// lines on the approved screens; a given colour (Text, Cyan, Pink…) keeps its size and weight.
    /// </summary>
    public static TextBlock Text(string text, double size = 12, Brush? color = null, double top = 0, double bottom = 0) =>
        new()
        {
            Text = text, FontSize = color == null ? Math.Min(size, 12) : size, FontWeight = color == null ? FontWeights.Light : FontWeights.Normal,
            Foreground = color ?? Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, bottom),
            LineHeight = color == null ? 17 : double.NaN,
        };

    /// <summary>
    /// iOS style: the one main action of a panel is the theme pill (PrimaryButton); every other button is the quiet glass one
    /// (QuietButton, 32 high, radius 10, as "Picture or video…" in Settings). A height under 30 keeps a small chip small.
    /// </summary>
    public static Button Button(string text, Action click, bool primary = false, double height = 32)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        if (St(primary ? "PrimaryButton" : "QuietButton") is Style st) b.Style = st;
        if (!primary)
        {
            b.FontWeight = FontWeights.SemiBold;
            if (height < 30) { b.Height = height; b.Padding = new Thickness(10, 0, 10, 0); }
        }
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>
    /// A choice of one (a modlist, a preset, how often…) as a segment, the same as "Background" in Settings → Look: the
    /// picked part is glass, the rest plain; no pink edges.
    /// </summary>
    public static Border Segment(IEnumerable<(string Text, bool On, Action Click)> items, double height = 30)
    {
        var p = new WrapPanel();
        foreach (var (text, on, click) in items)
        {
            var b = new Button { Content = text, Height = height, Padding = new Thickness(12, 0, 12, 0), FontSize = 12.5, Style = St(on ? "SegmentActive" : "SegmentButton") };
            b.Click += (_, _) => click();
            p.Children.Add(b);
        }
        return new Border { Style = St("SegmentHost"), Child = p, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
    }

    /// <summary>"NEON NIGHTS" in the catalog → "Neon Nights" (as on the modlist page and in Settings).</summary>
    public static string Name(string t) =>
        t.Length > 0 && t == t.ToUpperInvariant() && t != t.ToLowerInvariant()
            ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.ToLowerInvariant()) : t;

    /// <summary>A path as Windows shows it: back slashes only (a test data folder may come with "/").</summary>
    public static string ShownPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return path;
        try { return System.IO.Path.GetFullPath(path); } catch { return path.Replace('/', '\\'); }
    }

    public static WrapPanel Row(params UIElement[] items)
    {
        // wraps instead of cutting the last button off in a narrow card ("Sync now" in Settings)
        // a wrapped line gets 6 px of air; the negative bottom keeps a one-line row as tall as before
        var p = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, -6) };
        foreach (var i in items) p.Children.Add(i);
        // also the buttons callers add later; once per child
        var done = new HashSet<FrameworkElement>();
        p.Loaded += (_, _) =>
        {
            foreach (var f in p.Children.OfType<FrameworkElement>())
                if (done.Add(f)) f.Margin = new Thickness(f.Margin.Left, f.Margin.Top, f.Margin.Right, f.Margin.Bottom + 6);
        };
        return p;
    }

    /// <summary>iOS style: a row card inside a panel is the small glass card (radius 17), as the steps on the approved screens.</summary>
    public static Border Card(UIElement child)
    {
        var b = new Border { Child = child, Margin = new Thickness(0, 0, 0, 8) };
        if (St("GlassCardSmall") is Style st) b.Style = st;
        else { b.CornerRadius = new CornerRadius(17); b.Padding = new Thickness(16, 11, 16, 11); }
        return b;
    }

    public static string Size(long bytes) =>
        bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0", Loc.Num) + " " + T("ГБ", "GB")
        : bytes >= 1L << 20 ? (bytes / (double)(1L << 20)).ToString("0.0", Loc.Num) + " " + T("МБ", "MB")
        : $"{Math.Max(1, bytes / 1024)} " + T("КБ", "KB");

    public static string Hours(TimeSpan t) =>
        t.TotalHours >= 1 ? T($"{(int)t.TotalHours} ч {t.Minutes} мин", $"{(int)t.TotalHours} h {t.Minutes} min")
        : T($"{Math.Max(0, t.Minutes)} мин", $"{Math.Max(0, t.Minutes)} min");

    public static bool Ask(string text, string title = "Funky Launcher", string? yes = null, string? no = null, bool danger = false) =>
        Views.Dialog.Show(Application.Current?.MainWindow, text, title, MessageBoxButton.YesNo, MessageBoxImage.Question,
            no != null ? MessageBoxResult.No : MessageBoxResult.None, yes, no, danger) == MessageBoxResult.Yes;

    public static void Info(string text, string title = "Funky Launcher") =>
        Views.Dialog.Show(Application.Current?.MainWindow, text, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public static bool GameRunning(ModlistInfo m)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(m.GameExe);
        return name.Length > 0 && System.Diagnostics.Process.GetProcessesByName(name).Length > 0;
    }
}
