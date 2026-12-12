// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using Microsoft.Win32;

namespace FunkyLauncher.Services;

/// <summary>
/// №30 + №31 (free since 27.11, Funky): launcher themes — accent and background colours, set in the launcher's own
/// brushes (at start before any window, and live) — and the player's own picture or video behind the home header.
/// The six themes are by Design (24.11). Not in the Nexus version.
/// </summary>
public static class Looks
{
    // style v5 (Design 01.12): a theme changes only its pair of accents (and the window's soft spots); the background is the
    // common v5 one for every theme. OnDark: the text on the main button is white for darker accents (Ocean, Ruby, Cosmos).
    public static readonly Dictionary<string, (string Name, string En, string Pink, string PinkSoft, string Cyan, bool OnDark)> Accents = new()
    {
        ["neon"] = ("Неон", "Neon", "#FF3FD2", "#3A1233", "#7AE8FF", false),
        ["ocean"] = ("Океан", "Ocean", "#3C9DFF", "#10294A", "#5FF0D0", true),
        ["sunset"] = ("Закат", "Sunset", "#FF8A3C", "#40210E", "#FFD166", false),
        ["ruby"] = ("Рубин", "Ruby", "#FF3B5C", "#3F0F1A", "#FFC857", true),
        ["cosmos"] = ("Космос", "Cosmos", "#8B7BFF", "#221C4A", "#7AE8FF", true),
        ["wasteland"] = ("Пустошь", "Wasteland", "#E8C547", "#3A300F", "#7CE38B", false),
    };

    // iOS style (Design 11.12, mockups 5 and 5б): each theme's main-button gradient (also the switches when on), the window's
    // top-right spot, the faint middle spot and the icon of the picked side menu row. Neon and Ocean are Design's exact values;
    // the other themes are worked out the same way from their gradient.
    public static readonly Dictionary<string, (string A, string B)> Fills = new()
    {
        ["neon"] = ("#FF3FD2", "#C77DFF"),
        ["ocean"] = ("#2F8CFF", "#45E0C8"),
        ["sunset"] = ("#FF9A3C", "#FFC94A"),
        ["ruby"] = ("#FF4F6D", "#FF8A4C"),
        ["cosmos"] = ("#8A7BFF", "#7AE8FF"),
        ["wasteland"] = ("#C8D63C", "#5FD36B"),
    };
    private static readonly Dictionary<string, (string SpotA, string SpotC, byte AlphaC, string NavIcon)> Exact = new()
    {
        ["neon"] = ("#C85ADC", "#785AC8", 0x29, "#FF6FE0"),
        ["ocean"] = ("#3C8CF0", "#3CAAC8", 0x24, "#5FB4FF"),
    };

    // backgrounds: "" = the app's own colours (the iOS-style gradient); OLED has no colour spots
    public static readonly Dictionary<string, (string Name, string En, string Bg, string Panel, string Card, string CardActive, string Line)> Bases = new()
    {
        ["dark"] = ("Фон темы", "Theme background", "", "", "", "", ""),
        ["oled"] = ("Чёрный (OLED)", "Black (OLED)", "#000000", "#08080B", "#0E0E12", "#1A1A22", "#1E1E24"),
        ["violet"] = ("Фиолетовый", "Violet", "#0B0712", "#130D1C", "#1A1326", "#261C38", "#2C2240"),
    };

    /// <summary>The text colour on an accent button: white for the darker accents (Design 01.12), null = by brightness.</summary>
    public static Color? OnAccentFor(Color accent)
    {
        foreach (var a in Accents.Values)
            if ((Color)ColorConverter.ConvertFromString(a.Pink) == accent)
                return a.OnDark ? Colors.White : (Color)ColorConverter.ConvertFromString("#12020E");
        return null;
    }

    private static readonly Dictionary<string, Color> Original = new();
    private static Brush? _backdrop;
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    private static string T(string ru, string en) => Loc.Lang == "en" ? en : ru;

    private static void SetBrush(string key, string hex)
    {
        if (Application.Current?.Resources[key] is not SolidColorBrush b) return;
        if (!Original.ContainsKey(key)) Original[key] = b.Color;
        var c = hex.Length > 0 ? (Color)ColorConverter.ConvertFromString(hex) : Original[key];
        Application.Current.Resources[key] = new SolidColorBrush(c); // pages that take the colour dynamically change at once
    }

    private static void Spot(string key, Color? c, byte alpha)
    {
        if (Application.Current == null) return;
        var a = c ?? Colors.Transparent;
        Application.Current.Resources[key] = new GradientStopCollection
        {
            new GradientStop(c == null ? Colors.Transparent : Color.FromArgb(alpha, a.R, a.G, a.B), 0),
            new GradientStop(Color.FromArgb(0, a.R, a.G, a.B), 1),
        };
    }

    /// <summary>Sets the theme's colours (at start before the main window, and after a change).</summary>
    public static void Apply(Settings s)
    {
        if (AppConfig.NexusEdition) return;
        try
        {
            var a = Accents.TryGetValue(s.ThemeAccent, out var x) ? x : Accents["neon"];
            var own = !Accents.ContainsKey(s.ThemeAccent) || s.ThemeAccent == "neon";
            SetBrush("Pink", own ? "" : a.Pink); SetBrush("PinkSoft", own ? "" : a.PinkSoft); SetBrush("Cyan", own ? "" : a.Cyan);
            var b = Bases.TryGetValue(s.ThemeBase, out var y) ? y : Bases["dark"];
            SetBrush("Bg", b.Bg); SetBrush("Panel", b.Panel); SetBrush("Card", b.Card); SetBrush("CardActive", b.CardActive); SetBrush("Line", b.Line);
            // the main window background: the gradient for the theme background, a plain colour for OLED and Violet
            var res = Application.Current!.Resources;
            _backdrop ??= res["WindowBackdrop"] as Brush;
            res["WindowBackdrop"] = b.Bg.Length > 0 ? new SolidColorBrush(C(b.Bg)) : _backdrop;
            // iOS style: the main button, the switches, the picked menu icon and the top-right spot take the theme's colour
            var id = Fills.ContainsKey(s.ThemeAccent) ? s.ThemeAccent : "neon";
            var f = Fills[id];
            Color fa = C(f.A), fb = C(f.B);
            res["PrimaryFill"] = new LinearGradientBrush(new GradientStopCollection { new GradientStop(fa, 0), new GradientStop(fb, 1) },
                new Point(0, 0.41), new Point(1, 0.59));
            (string SpotA, string SpotC, byte AlphaC, string NavIcon) ex = Exact.TryGetValue(id, out var e) ? e : (Hex(Mix(fa, Color.FromRgb(128, 110, 210), 0.25)), Hex(Mix(fb, Color.FromRgb(60, 60, 160), 0.4)), (byte)0x24, Hex(Mix(fa, Colors.White, 0.25)));
            res["NavActiveIcon"] = new SolidColorBrush(C(ex.NavIcon));
            // the window's three soft spots (30 % / 22 % / 14–16 %); the bottom-left blue-violet one is the same for every theme; OLED has none
            var oled = s.ThemeBase == "oled";
            Spot("SpotA", oled ? null : C(ex.SpotA), 0x4D);
            Spot("SpotB", oled ? null : Color.FromRgb(0x5A, 0x6E, 0xE6), 0x38);
            Spot("SpotC", oled ? null : C(ex.SpotC), ex.AlphaC);
        }
        catch (Exception ex) { AppLog.Write("theme: " + ex.Message); }
    }

    /// <summary>The panel in Settings → Look. changed: after any change (the window repaints its pages).</summary>
    public static void Fill(StackPanel root, Settings s, Action<string?> setHomeBg, Action changed)
    {
        root.Children.Clear();
        Brush? B(string key) => Application.Current?.TryFindResource(key) as Brush;
        Style? St(string key) => Application.Current?.TryFindResource(key) as Style;
        // iOS style (Design 11.12, mockup 5): a quiet button (Picture or video…, Back to…), 32 high, radius 10
        Button Btn(string text, Action click)
        {
            var b = new Button { Content = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6), Style = St("QuietButton") };
            b.Click += (_, _) => click();
            return b;
        }
        // a row: the name (13) with an optional small second line on the left, the control on the right; rows split by a white 9 % line
        void Row(string name, string? small, FrameworkElement right, bool line = true)
        {
            if (line) root.Children.Add(new Border { Height = 1, Background = B("LineSoft"), Margin = new Thickness(0, 10, 0, 10) });
            var row = new DockPanel();
            right.VerticalAlignment = VerticalAlignment.Center;
            right.Margin = new Thickness(14, 0, 0, 0);
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock { Text = name, FontSize = 13 });
            if (!string.IsNullOrEmpty(small))
                left.Children.Add(new TextBlock { Text = small, FontSize = 10.7, FontWeight = FontWeights.Light, LineHeight = 15, TextWrapping = TextWrapping.Wrap, Foreground = B("Secondary"), Margin = new Thickness(0, 3, 0, 0) });
            row.Children.Add(left);
            root.Children.Add(row);
        }
        void Set(Action a) { a(); s.Save(); Apply(s); changed(); Fill(root, s, setHomeBg, changed); }

        // the theme: its name under "Theme", the colour tiles on the right (29, radius 9, the theme's own gradient; the picked one in a white ring)
        var tiles = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, a) in Accents)
        {
            var on = s.ThemeAccent == id;
            var f = Fills.TryGetValue(id, out var fill) ? fill : (A: a.Pink, B: a.Cyan);
            var ring = new Border
            {
                Padding = new Thickness(2), CornerRadius = new CornerRadius(11.5), Margin = new Thickness(5, 0, 0, 0), Cursor = System.Windows.Input.Cursors.Hand,
                BorderBrush = on ? Brushes.White : Brushes.Transparent, BorderThickness = new Thickness(1.5), Background = Brushes.Transparent,
                ToolTip = T(a.Name, a.En),
                Child = new Border { Width = 29, Height = 29, CornerRadius = new CornerRadius(9), Background = new LinearGradientBrush(C(f.A), C(f.B), 45) },
            };
            var tid = id;
            ring.MouseLeftButtonUp += (_, _) => Set(() => s.ThemeAccent = tid);
            tiles.Children.Add(ring);
        }
        Row(T("Тема", "Theme"), T(Accents.TryGetValue(s.ThemeAccent, out var cur) ? cur.Name : "Неон", Accents.TryGetValue(s.ThemeAccent, out var cur2) ? cur2.En : "Neon"), tiles, line: false);

        // the background as a segment
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, b) in Bases)
        {
            var bid = id;
            var btn = new Button { Content = T(b.Name, b.En), Height = 27, Padding = new Thickness(10, 0, 10, 0), FontSize = 11.5,
                Style = St(s.ThemeBase == id ? "SegmentActive" : "SegmentButton") };
            btn.Click += (_, _) => Set(() => s.ThemeBase = bid);
            seg.Children.Add(btn);
        }
        Row(T("Фон", "Background"), null, new Border { Style = St("SegmentHost"), Child = seg });
        if (s.ThemeAccent != "neon" || s.ThemeBase != "dark")
        {
            var back = new Button { Content = T("Вернуть стандартную тему", "Back to the standard theme"), Style = St("LinkButton"), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            back.Click += (_, _) => Set(() => { s.ThemeAccent = "neon"; s.ThemeBase = "dark"; });
            root.Children.Add(back);
        }

        // the home wallpaper: what is there now and that a video stays on this PC; the buttons on the right
        var note = T("Видео играет без звука по кругу, файл берётся с твоего ПК и никуда не отправляется.", "A video plays muted in a loop. The file stays on your PC and is sent nowhere.");
        var now = s.HomeBg.Length > 0 ? s.HomeBg : T("Сейчас: обои FunkyPlay.", "Now: the FunkyPlay wallpaper.");
        var buttons = new StackPanel();
        buttons.Children.Add(Btn(T("Картинка или видео…", "Picture or video…"), () =>
        {
            var dlg = new OpenFileDialog { Filter = T("Картинки и видео", "Pictures and videos") + "|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.mp4;*.wmv;*.mov" };
            if (dlg.ShowDialog() != true) return;
            s.HomeBg = dlg.FileName; s.Save(); setHomeBg(s.HomeBg); Fill(root, s, setHomeBg, changed);
        }));
        if (s.HomeBg.Length > 0)
            buttons.Children.Add(Btn(T("Вернуть обои FunkyPlay", "Back to the FunkyPlay wallpaper"), () => { s.HomeBg = ""; s.Save(); setHomeBg(null); Fill(root, s, setHomeBg, changed); }));
        Row(T("Обои на главной", "Home wallpaper"), now + " " + note, buttons);
    }
}
